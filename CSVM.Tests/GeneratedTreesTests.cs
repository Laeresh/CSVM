using System;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Shelterbelts and farmstead trees on the Plains' survey grid (<see cref="GeneratedTrees"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedTreesTests
{
    private const float Q = GeneratedWorld.MeshMetres;

    /// <summary>No tree stands near a track, on a pad, in a town or a barn's approach, or inside a model's footprint. A belt
    /// tree stands in a row beside a section line or a farmstead's yard. Dead trees stand only in derelict yards. The desert stands none.</summary>
    [Fact]
    public void TreesKeepClearAndFollowTheirLines()
    {
        Assert.Empty(GeneratedTrees.Place(GeneratedWorld.Solve(TileSolverTests.Desert, 1)!));
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "plains.json")), BiomeProfile.Named("plains"));
        foreach (int seed in new[] { 1, 2, 3 })
        {
            var g = GeneratedWorld.Solve(plains, seed)!;
            var t = g.Profile.Trees;
            var trees = GeneratedTrees.Place(g);
            Assert.Equal(trees, GeneratedTrees.Place(g));
            Assert.Contains(trees, x => x.Species == GeneratedTrees.Species.Cedar);
            Assert.Contains(trees, x => x.Species == GeneratedTrees.Species.Dead);
            var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
            var sections = g.SurveyX.Where(l => l.Level == 2).Select(l => low.X + (l.Edge * Q)).ToList();
            var sectionsZ = g.SurveyZ.Where(l => l.Level == 2).Select(l => low.Y + (l.Edge * Q)).ToList();
            var farms = g.Settlements.Where(s => s.Kind is GeneratedSettlements.Farm or GeneratedSettlements.Derelict or GeneratedSettlements.Base).ToList();
            var others = g.Settlements.Where(s => s.Kind is GeneratedSettlements.Town or GeneratedSettlements.Barn).ToList();
            var models = g.Objects.Where(o => o.Kind == SeamTiles.TileObject.ModelKind).ToList();
            float reach = t.OffsetMetres + (t.RowsMax * t.RowMetres) + 1f;
            foreach (var tree in trees)
            {
                var p = new Vector2(tree.At.X, tree.At.Z);
                Assert.False(GeneratedSettlements.TrackNear(g, p, 5.9f), $"seed {seed}: a tree on a track at {p}");
                Assert.False(g.PadAt(p.X, p.Y), $"seed {seed}: a tree on a pad at {p}");
                Assert.DoesNotContain(others, s => s.Area.HasPoint(p));
                Assert.DoesNotContain(models, o => p.DistanceTo(new Vector2(o.Position.X, o.Position.Z)) < GeneratedSettlements.HalfOf(o.Name).X);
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
