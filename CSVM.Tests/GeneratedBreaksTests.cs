using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Mech3.Generated;
using Xunit;

namespace CSVM.Tests;

/// <summary>The Plains' breaks as a drainage: a floor that water could run down from one map edge to the other.</summary>
[Trait("Tier", "Quick")]
public class GeneratedBreaksTests
{
    /// <summary>On every seed with breaks the floor's middle never stands a metre over the ground upstream or over the
    /// floor's level. It lies under that level by no more than the river's bed and a metre.</summary>
    [Fact]
    public void TheBreaksFloorFallsFromOneMapEdgeToTheOther() => FloorFalls(3, 1, 2, 7, 15);

    /// <summary><see cref="TheBreaksFloorFallsFromOneMapEdgeToTheOther"/> on seeds 1 to 24. Release tier: it solves every world.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TheBreaksFloorFallsOverManySeeds() => FloorFalls(15, Enumerable.Range(1, 24).ToArray());

    private static void FloorFalls(int withBreaks, params int[] seeds)
    {
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        int cut = 0;
        Parallel.ForEach(seeds, new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed =>
        {
            var g = GeneratedWorld.Solve(plains, seed)!;
            var middle = g.BreaksMiddle(64f);
            Assert.Equal(g.BreaksDepth > 0f, middle.Count > 0);
            if (middle.Count == 0)
            {
                return;
            }
            System.Threading.Interlocked.Increment(ref cut);
            Assert.True(middle[0].Floor - middle[^1].Floor > 10f, $"seed {seed}: the floor falls {middle[0].Floor - middle[^1].Floor} m");
            float low = float.MaxValue, bed = g.Profile.Lines.Depth + g.Profile.Lines.Freeboard;
            foreach (var (at, floor) in middle)
            {
                float y = g.HeightAt(at.X, at.Y);
                Assert.True(y <= low + bed + 1f, $"seed {seed}: the floor stands {y - low} m over the ground upstream at {at}");
                Assert.InRange(y - floor, -1f - bed, 1f);
                low = MathF.Min(low, y);
            }
        });
        Assert.Equal(withBreaks, cut);
    }
}
