using System;
using System.Linq;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The trestles that carry the Plains' town road over the river (<see cref="GeneratedTrestles"/>), on seeds 1 to 24.
/// Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedTrestlesTests
{
    /// <summary>The town road never lies in the river off a trestle's deck. A world whose road stays on one side has none.</summary>
    [Fact]
    public void TheTownRoadCrossesTheRiverOnATrestle()
    {
        int bridged = 0;
        foreach (var g in GeneratedTownRoadsTests.Worlds.Value)
        {
            AssertCrosses(g);
            bridged += g.Trestles.Count;
        }
        Assert.True(bridged >= 8, $"{bridged} worlds with a trestle");
    }

    /// <summary>A trestle's level deck lies 4 m over the river from bank to bank, and its piles reach the bed. The deck meets the
    /// ground where the road's picture ends. Each of its bays stands in the world as a model that breaks.</summary>
    [Fact]
    public void ATrestleStandsOnTheBedAndMeetsTheRoad()
    {
        foreach (var g in GeneratedTownRoadsTests.Worlds.Value)
            AssertStands(g);
    }

    internal static void AssertCrosses(GeneratedWorld.Grid g)
    {
        const float Q = GeneratedWorld.MeshMetres;
        bool wet = false;
        foreach (var (ex, ez, alongZ) in g.TownRoad)
        {
            var a = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent) + (new Vector2(ex, ez) * Q);
            for (float s = 0f; s < Q && g.Lines != null; s += 4f)
            {
                var p = a + ((alongZ ? Vector2.Down : Vector2.Right) * s);
                if (g.Lines.WaterAt(p.X, p.Y) == null)
                    continue;
                wet = true;
                var over = alongZ ? g.TrestleAt(ex - 1, ez, 1, 0) : g.TrestleAt(ex, ez - 1, 0, 1);
                Assert.True(over != null && over.OffMiddle(p) < over.Half, $"seed {g.Seed}: the town road lies in the river at {p}");
            }
        }
        Assert.Equal(wet ? 1 : 0, g.Trestles.Count);
    }

    internal static void AssertStands(GeneratedWorld.Grid g)
    {
        foreach (var b in g.Trestles)
        {
            foreach (var piece in b.Pieces)
            {
                var at = b.Start + (b.Along * piece.Along);
                Assert.True(b.Deck + piece.Y - 1.5f < g.HeightAt(at.X, at.Y), $"seed {g.Seed}: the piles at {at} hang");
                Assert.Contains(g.Objects, o => o.Name == piece.Model && o.Origin && new Vector2(o.Position.X, o.Position.Z).DistanceTo(at) < 0.01f);
                Assert.False(GeneratedModels.Stands(piece.Model));
                if (g.Lines!.WaterAt(at.X, at.Y) is { } water)
                {
                    Assert.Equal("trestle_bay", piece.Model);
                    Assert.InRange(b.Deck - water, 3.99f, 4.5f);
                }
            }
            foreach (float foot in new[] { b.From, b.To })
            {
                var at = b.Start + (b.Along * foot);
                float off = MathF.Min(MathF.Abs(foot - b.Pieces.Where(p => p.Model == "trestle_bay").Min(p => p.Along) + (0.5f * SetPieceKit.TrestleBay)),
                    MathF.Abs(foot - b.Pieces.Where(p => p.Model == "trestle_bay").Max(p => p.Along) - (0.5f * SetPieceKit.TrestleBay)));
                float deck = b.Deck - (off * SetPieceKit.TrestleDrop / SetPieceKit.TrestleBay);
                Assert.True(MathF.Abs(deck - g.HeightAt(at.X, at.Y)) < 0.35f, $"seed {g.Seed}: the deck meets the road {deck - g.HeightAt(at.X, at.Y)} m off the ground at {at}");
            }
        }
    }
}
