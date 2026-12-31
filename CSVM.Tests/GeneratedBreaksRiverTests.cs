using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The river down a world's breaks (<see cref="BiomeProfile.LineTune.BreaksRiver"/>): its course, its threads of
/// water between sandbars, and the open rail that crosses it. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedBreaksRiverTests
{
    /// <summary>Every world with breaks has a river on their floor from mirror to mirror, falling all the way, and no other
    /// world has one. Nothing is built or farmed on its bed. The rail passes over its water on a bridge or a viaduct.</summary>
    [Fact]
    public void TheRiverRunsDownTheBreaks() => Holds(1, 2, 7, 38);

    /// <summary><see cref="TheRiverRunsDownTheBreaks"/> on seeds 1 to 40. Release tier: it solves every world.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TheRiverHoldsOverManySeeds() => Holds(Enumerable.Range(1, 40).ToArray());

    /// <summary>The water covers part of the bed in one thread or two, and lies on the bed with no gap under it.</summary>
    [Fact]
    public void TheWaterWindsBetweenBars()
    {
        var g = Solve(7);
        var river = g.Lines!.River!;
        var wet = GeneratedWater.Build(g).Values.SelectMany(p => p.Vertices).Where(v => v.Depth.Y > 0f).ToList();
        Assert.All(wet, v => Assert.InRange(v.Position.Y - g.HeightAt(v.Position.X, v.Position.Z), -0.5f, 1.2f));
        // Where across the bed each row of the ribbon is wet, by its seconds from the source.
        var rows = wet.GroupBy(v => v.Uv.X).Select(r => r.Select(v => v.Uv.Y).Distinct().OrderBy(o => o).ToList()).ToList();
        Assert.True(rows.Count > 0.95f * river.Points.Count, $"{rows.Count} of {river.Points.Count} rows hold water");
        float share = rows.Average(r => (float)r.Count) / 25f;
        Assert.InRange(share, 0.2f, 0.7f);
        int split = rows.Count(r => r.Zip(r.Skip(1), (a, b) => b - a).Any(gap => gap > 8f));
        Assert.InRange(split, rows.Count / 10, rows.Count * 9 / 10);
    }

    private static GeneratedWorld.Grid Solve(int seed) => GeneratedWorld.Solve(
        SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains")), seed)!;

    private static void Holds(params int[] seeds) => Parallel.ForEach(seeds, new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed =>
    {
        var g = Solve(seed);
        var river = g.Lines?.River;
        Assert.Equal(g.BreaksDepth > 0f, river != null);
        if (river == null)
        {
            return;
        }
        var t = g.Profile.Lines;
        var middle = g.BreaksMiddle(16f);
        float mirror = g.HalfExtent - (0.5f * g.BorderMetres);
        float Out(Vector2 p) => Math.Max(MathF.Abs(p.X - g.Centre.X), MathF.Abs(p.Y - g.Centre.Y));
        Assert.All(new[] { river.Points[0], river.Points[^1] }, p => Assert.InRange(mirror - Out(p.At), 0f, 32f));
        Assert.True(river.Points[0].Water - river.Points[^1].Water > 8f, $"seed {seed}: the river does not fall");
        Assert.All(river.Points.Zip(river.Points.Skip(1)), p => Assert.True(p.Second.Water <= p.First.Water, $"seed {seed}: the water rises at {p.Second.At}"));
        Assert.All(river.Points, p => Assert.InRange(p.Width, t.WidthMin * (1f - t.WidthSwing), t.WidthMax * (1f + t.WidthSwing)));
        Assert.All(river.Points.Where((_, k) => k % 8 == 0), p => Assert.True(
            middle.Min(m => m.At.DistanceTo(p.At)) < g.Profile.Breaks.FloorMetres - (0.5f * p.Width), $"seed {seed}: the river leaves the breaks' floor at {p.At}"));

        // No earthwork stands in the water, and nothing is farmed or built on the bed.
        foreach (var p in river.Points)
        {
            foreach (float off in new[] { -0.45f, 0f, 0.45f })
            {
                var q = p.At + (p.Direction.Orthogonal() * off * p.Width);
                Assert.True(g.HeightAt(q.X, q.Y) < p.Water, $"seed {seed}: ground dams the river at {q}");
            }
        }
        const float Quad = GeneratedWorld.MeshMetres;
        int quads = (int)(2f * g.HalfExtent / Quad);
        for (int k = 0; k < quads * quads; k++)
        {
            var at = g.Centre + new Vector2(((k % quads) + 0.5f) * Quad, ((k / quads) + 0.5f) * Quad) - new Vector2(g.HalfExtent, g.HalfExtent);
            Assert.False(g.FieldAt(k % quads, k / quads) != GeneratedWorld.Field.None && g.Lines!.OnLineBed(at.X, at.Y), $"seed {seed}: a field on the bed at {at}");
        }
        Assert.All(g.Pads, p => Assert.False(g.Lines!.OnLineBed(p.Position.X, p.Position.Z), $"seed {seed}: a pad on the bed at {p.Position}"));
        Assert.All(g.Settlements.Select(s => s.Centre), p => Assert.False(g.Lines!.OnLineBed(p.X, p.Y), $"seed {seed}: a farm or a town stands on the bed at {p}"));

        if (g.Lines!.Rail is { } rail)
        {
            Assert.All(rail.Line.Points.Where(q => g.Lines.WaterAt(q.At.X, q.At.Y) != null), q => Assert.True(
                rail.Unbuilt(q.Along) || rail.Bridges.Any(b => q.Along >= b.From && q.Along <= b.To), $"seed {seed}: the rail meets the river off a bridge at {q.At}"));
        }
    });
}
