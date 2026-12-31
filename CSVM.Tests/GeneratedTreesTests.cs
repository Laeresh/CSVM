using System;
using System.IO;
using System.Linq;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Shelterbelts and farmstead trees on the Plains' survey grid (<see cref="GeneratedTrees"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedTreesTests
{
    private const float Q = GeneratedWorld.MeshMetres;

    private static readonly SeamTiles Plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));

    // Plains world 1, solved once for this class's tests, which xunit runs one at a time.
    private static readonly Lazy<GeneratedWorld.Grid> One = new(() => GeneratedWorld.Solve(Plains, 1)!);

    /// <summary>No tree stands near a track, on a pad, in a town or a barn's approach, or inside a model's footprint. A belt
    /// tree stands in a row beside a section line or a farmstead's yard. Dead trees stand only in derelict yards. The desert stands none.</summary>
    [Fact]
    public void TreesKeepClearAndFollowTheirLines() => TreesHold(1);

    /// <summary><see cref="TreesKeepClearAndFollowTheirLines"/> on seeds 1 to 3. Release tier. Seed 1 alone stands cedars,
    /// dead trees in derelict yards and over a thousand belt trees.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void TreesKeepClearAndFollowTheirLinesOverManySeeds() => TreesHold(1, 2, 3);

    /// <summary>A section belt's rows are planted, not ruled: a tree's distance off its line strays well beyond the old
    /// sub-metre jitter about its row.</summary>
    [Fact]
    public void BeltRowsAreNotRuledLines()
    {
        var g = One.Value;
        var t = g.Profile.Trees;
        float low = g.Centre.X - g.HalfExtent, reach = t.OffsetMetres + (t.RowsMax * t.RowMetres);
        var lines = g.SurveyX.Where(l => l.Level == 2).Select(l => low + (l.Edge * Q)).ToList();
        var farms = g.Settlements.Select(s => s.Area.Grow(60f)).ToList();
        var residuals = GeneratedTrees.Place(g)
            .Select(x => new Vector2(x.At.X, x.At.Z))
            .Where(p => !farms.Any(f => f.HasPoint(p)))
            .SelectMany(p => lines.Select(x => MathF.Abs(p.X - x)).Where(d => d <= reach))
            .Select(d => ((((d - t.OffsetMetres + (t.RowMetres / 2f)) % t.RowMetres) + t.RowMetres) % t.RowMetres) - (t.RowMetres / 2f))
            .ToList();
        Assert.True(residuals.Count > 1000, $"only {residuals.Count} belt trees");
        float mean = residuals.Average();
        float sd = MathF.Sqrt(residuals.Average(r => (r - mean) * (r - mean)));
        Assert.True(sd > 1.0f, $"belt rows read as ruled lines: residual sd {sd:0.00} m");
    }

    private static void TreesHold(params int[] seeds)
    {
        Assert.Empty(GeneratedTrees.Place(GeneratedWorld.Solve(TileSolverTests.Desert, 1)!));
        foreach (int seed in seeds)
        {
            var g = seed == 1 ? One.Value : GeneratedWorld.Solve(Plains, seed)!;
            var t = g.Profile.Trees;
            var trees = GeneratedTrees.Place(g);
            // SequenceEqual, not Assert.Equal: xunit's collection compare took seconds over the thousands of trees.
            Assert.True(trees.SequenceEqual(GeneratedTrees.Place(g)), $"seed {seed}: a second placing differs");
            Assert.Contains(trees, x => x.Species == GeneratedTrees.Species.Outer);
            Assert.Contains(trees, x => x.Species == GeneratedTrees.Species.Dead);
            var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
            var sections = g.SurveyX.Where(l => l.Level == 2).Select(l => low.X + (l.Edge * Q)).ToList();
            var sectionsZ = g.SurveyZ.Where(l => l.Level == 2).Select(l => low.Y + (l.Edge * Q)).ToList();
            var farms = g.Settlements.Where(s => s.Kind is GeneratedSettlements.Farm or GeneratedSettlements.Derelict or GeneratedSettlements.Base).ToList();
            var others = g.Settlements.Where(s => s.Kind is GeneratedSettlements.Town or GeneratedSettlements.Barn).ToList();
            // Each model's half-width read once, not once per tree.
            var models = g.Objects.Where(o => o.Kind == SeamTiles.TileObject.ModelKind && GeneratedSettlements.Lays(o.Name))
                .Select(o => (At: new Vector2(o.Position.X, o.Position.Z), Half: GeneratedModels.FootingOf(o.Name)!.Half.X)).ToList();
            float reach = t.OffsetMetres + (t.RowsMax * t.RowMetres) + 1f;
            foreach (var tree in trees)
            {
                var p = new Vector2(tree.At.X, tree.At.Z);
                Assert.False(GeneratedSettlements.TrackNear(g, p, 5.9f), $"seed {seed}: a tree on a track at {p}");
                Assert.False(g.PadAt(p.X, p.Y), $"seed {seed}: a tree on a pad at {p}");
                Assert.DoesNotContain(others, s => s.Area.HasPoint(p));
                Assert.DoesNotContain(models, o => p.DistanceTo(o.At) < o.Half);
                var yard = farms.Where(f => f.Area.HasPoint(p)).ToList();
                if (yard.Count > 0)
                {
                    Assert.Equal(tree.Species == GeneratedTrees.Species.Dead, yard[0].Kind != GeneratedSettlements.Farm);
                    continue;
                }
                Assert.NotEqual(GeneratedTrees.Species.Dead, tree.Species);
                bool onSection = sections.Any(x => MathF.Abs(p.X - x) <= reach) || sectionsZ.Any(z => MathF.Abs(p.Y - z) <= reach);
                bool byYard = farms.Any(f => f.Area.Grow(30f).HasPoint(p));
                Assert.True(onSection || byYard, $"seed {seed}: a belt tree at {p} beside no line or yard");
            }
        }
    }
}
