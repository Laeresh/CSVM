using System;
using System.Linq;
using CSVM.Mech3;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The designed blocks a world lays by rule, over each biome's shipped tiles with every share at 1.</summary>
public class GeneratedSetPiecesTests
{
    private readonly ITestOutputHelper _output;

    public GeneratedSetPiecesTests(ITestOutputHelper output) => _output = output;

    [Theory]
    [InlineData("appalachia", false, SetPieceKind.Dam, 1)]
    [InlineData("appalachia", false, SetPieceKind.Dam, 2)]
    [InlineData("islands", false, SetPieceKind.Harbour, 1)]
    [InlineData("islands", false, SetPieceKind.Harbour, 2)]
    [InlineData("desert", true, SetPieceKind.Harbour, 1)]
    [InlineData("desert", true, SetPieceKind.Harbour, 7)]
    public void ABlockStandsOnLegalGroundOfItsOwn(string biome, bool coast, SetPieceKind kind, int seed)
    {
        var tiles = Everywhere(biome);
        var g = GeneratedWorld.Solve(tiles, seed, null, coast)!;
        var piece = Assert.Single(g.SetPieces);
        Assert.Equal(kind, piece.Kind);
        Assert.Empty(g.Pinned);
        int border = GeneratedWorld.BorderCells(tiles.Profile!);
        TileSolverTests.AssertLinksMatch(g.Solved.Cells, GeneratedWorld.ChunksPerSide, border, tiles);
        var inner = new Rect2(g.Centre, Vector2.Zero).Grow(g.HalfExtent - (border * tiles.CellMetres));
        Assert.True(inner.Encloses(piece.Box), $"{piece.Box} leaves {inner}");
        Assert.DoesNotContain(g.Pads, p => piece.Box.Grow(p.Radius).HasPoint(new Vector2(p.Position.X, p.Position.Z)));
        MixedBiomes.AssertApart(g, _output, 0);

        // The river, the rail and their earthworks keep off the block.
        for (int k = 0; g.Lines is { } lines && k < 32 * 32; k++)
        {
            var p = piece.Box.Position + (new Vector2(k % 32, k / 32) / 31f * piece.Box.Size);
            Assert.False(lines.Near(p.X, p.Y, 0f), $"a line runs through the {kind} at {p}");
        }

        // A saved grid gives the same world with no draw of its own.
        var again = GeneratedWorld.Solve(Everywhere(biome), seed, null, coast, g.Saved)!;
        Assert.Equal((piece.Tile, piece.Rotation, piece.Box), again.SetPieces.Select(p => (p.Tile, p.Rotation, p.Box)).Single());
        Assert.Equal(g.HeightAt(piece.Box.GetCenter().X, piece.Box.GetCenter().Y), again.HeightAt(piece.Box.GetCenter().X, piece.Box.GetCenter().Y));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TheDamHoldsItsLakeInsideItsBlock(int seed)
    {
        var tiles = Everywhere("appalachia");
        var (g, t) = (GeneratedWorld.Solve(tiles, seed)!, tiles.Profile!.SetPieces);
        var dam = Assert.Single(g.SetPieces);
        var lake = Assert.Single(g.Lines!.Lakes);
        float low = g.Centre.X - g.HalfExtent, top = g.Centre.Y - g.HalfExtent;
        var box = new Rect2(low + (lake.I0 * g.Spacing), top + (lake.J0 * g.Spacing), (lake.Cols - 1) * g.Spacing, (lake.Rows - 1) * g.Spacing);
        Assert.True(dam.Box.Encloses(box), $"the lake {box} leaves the block {dam.Box}");
        Assert.True(lake.Wet.Count(w => w) * g.Spacing * g.Spacing > 0.7e6f, "the lake is too small");

        // Water stands behind the wall and none before it.
        var (behind, below) = (dam.At(t.DamLineX, t.DamLineZ - 150f), dam.At(t.DamLineX, t.DamLineZ + 150f));
        Assert.NotNull(g.Lines.LakeAt(behind.X, behind.Y));
        Assert.Null(g.Lines.LakeAt(below.X, below.Y));
        Assert.True(g.HeightAt(behind.X, behind.Y) < lake.Level - 20f);
    }

    [Theory]
    [InlineData("islands", false, 1)]
    [InlineData("islands", false, 2)]
    [InlineData("desert", true, 1)]
    public void TheHarbourHasLevelGroundBehindOpenWater(string biome, bool coast, int seed)
    {
        var g = GeneratedWorld.Solve(Everywhere(biome), seed, null, coast)!;
        var harbour = Assert.Single(g.SetPieces);
        var deck = Enumerable.Range(0, 60).Select(k => harbour.At(576f + (k % 10 * 100f), 1088f + (k / 10 * 50f))).Select(p => g.HeightAt(p.X, p.Y)).ToList();
        Assert.True(deck.Max() - deck.Min() < 1.5f && deck.Min() > 2f, $"the apron runs from {deck.Min()} to {deck.Max()}");
        for (int k = 0; k < 60; k++)
        {
            var p = harbour.At(576f + (k % 10 * 100f), 200f + (k / 10 * 130f));
            Assert.True(g.HeightAt(p.X, p.Y) < -4f, $"shallow water at {p}");
            Assert.False(g.LagoonAt(p.X, p.Y), $"a reef closes the harbour at {p}");
        }
    }

    // The biome's shipped tiles, with each kind of block its profile names a tile for on every seed.
    private static SeamTiles Everywhere(string biome)
    {
        var p = BiomeProfile.Named(biome)!;
        return MixedBiomes.Tiles(biome, p with
        {
            SetPieces = p.SetPieces with { DamShare = p.SetPieces.DamTile.Length > 0 ? 1 : 0, HarbourShare = p.SetPieces.HarbourTiles.Count > 0 ? 1 : 0 },
        });
    }
}
