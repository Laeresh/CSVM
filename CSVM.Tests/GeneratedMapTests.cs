using System;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using CSVM.UI.Campaign;
using Xunit;

namespace CSVM.Tests;

/// <summary>The generated world's map (<see cref="GeneratedMap"/>). These pin what keys a tile's cached picture, where a
/// placed tile lands on the map, and the briefing's window over it. Engine-free; no cache is read.</summary>
[Trait("Tier", "Quick")]
public class GeneratedMapTests
{
    private static readonly SeamTiles Desert = TileSolverTests.Desert;

    /// <summary>A placement reads its tile turned, as the world's chunks do. A quarter turn carries sample (i, j) of the
    /// turned tile to (j, last - i) of the unturned one.</summary>
    [Fact]
    public void APlacementReadsItsTileTurned()
    {
        int s = Desert.Samples, last = s - 1, q = Desert.Quads;
        for (int tile = 0; tile < Desert.Tiles.Count; tile += 17)
        {
            // A multi-cell tile's heights cover its whole box, not one cell.
            if (Desert.SizeOf(tile, 0) != (1, 1))
            {
                continue;
            }

            var flat = GeneratedMap.CellOf(Desert, new TileSolver.Placement(tile, 0));
            var turned = GeneratedMap.CellOf(Desert, new TileSolver.Placement(tile, 1));
            Assert.Equal(Desert.Tiles[tile].Heights, flat.Heights);
            Assert.Equal(Desert.Tiles[tile].Ground, flat.Ground);
            for (int j = 0; j < s; j++)
            {
                for (int i = 0; i < s; i++)
                {
                    Assert.Equal(flat.Heights[((last - i) * s) + j], turned.Heights[(j * s) + i]);
                }
            }

            Assert.Equal(flat.Ground[(q - 1) * q], turned.Ground[0]);
        }
    }

    /// <summary>A picture's key is what it shows. The same ground keys alike; a turn of an uneven tile or another texture
    /// set keys apart. The texture set's key reads the HD flag and every byte.</summary>
    [Fact]
    public void ATilePictureIsKeyedByItsGroundAndTextures()
    {
        string textures = GeneratedMap.TexturesKey(false, new[] { new byte[] { 1, 2, 3 }, null });
        int uneven = Enumerable.Range(0, Desert.Tiles.Count).First(t =>
            !GeneratedMap.CellOf(Desert, new(t, 0)).Heights.SequenceEqual(GeneratedMap.CellOf(Desert, new(t, 1)).Heights));
        string Key(int rotation, string set)
        {
            var (heights, ground) = GeneratedMap.CellOf(Desert, new TileSolver.Placement(uneven, rotation));
            return GeneratedMap.TileKey(heights, ground, set);
        }

        Assert.Equal(Key(0, textures), Key(0, textures));
        Assert.NotEqual(Key(0, textures), Key(1, textures));
        Assert.NotEqual(Key(0, textures), Key(0, GeneratedMap.TexturesKey(true, new[] { new byte[] { 1, 2, 3 }, null })));
        Assert.NotEqual(textures, GeneratedMap.TexturesKey(false, new[] { new byte[] { 1, 2, 4 }, null }));
        Assert.NotEqual(textures, GeneratedMap.TexturesKey(false, new[] { new byte[] { 1, 2, 3 }, Array.Empty<byte>() }));
        Assert.NotEqual(GeneratedMap.MapKey(1, new[] { "a", "b" }), GeneratedMap.MapKey(2, new[] { "a", "b" }));
        Assert.NotEqual(GeneratedMap.MapKey(1, new[] { "a", "b" }), GeneratedMap.MapKey(1, new[] { "b", "a" }));
        var hut = new GeneratedWorld.PlacedObject("node", "hut", new Godot.Vector3(10f, 0f, 20f), 0f, 8f);
        Assert.NotEqual(GeneratedMap.MapKey(1, new[] { "a" }), GeneratedMap.MapKey(1, new[] { "a" }, new[] { hut }));
        Assert.NotEqual(GeneratedMap.MapKey(1, new[] { "a" }, new[] { hut }), GeneratedMap.MapKey(1, new[] { "a" }, new[] { hut with { Heading = 90f } }));
        Assert.NotEqual(GeneratedMap.MapKey(1, new[] { "a" }, null, new[] { 120f, 130f }), GeneratedMap.MapKey(1, new[] { "a" }, null, new[] { 120f, 131f }));
        Assert.NotEqual(GeneratedMap.MapKey(1, new[] { "a" }, null, null, "{\"tone\":1}"), GeneratedMap.MapKey(1, new[] { "a" }, null, null, "{\"tone\":2}"));
    }

    /// <summary>Each cell of the solved desert lands on the map where its middle's world position does. Cells run row by
    /// row from the low x, low z corner, the north-up map's top left.</summary>
    [Fact]
    public void EachCellLandsUnderItsWorldPosition()
    {
        var grid = GeneratedWorld.Solve(Desert, 1)!;
        int n = GeneratedWorld.ChunksPerSide, pixels = n * GeneratedMap.TilePixels;
        Assert.Equal(n * n, grid.Placements.Count);
        for (int cell = 0; cell < grid.Placements.Count; cell++)
        {
            float x = GeneratedMap.Extent.Position.X + ((cell % n) + 0.5f) * GeneratedWorld.ChunkMetres;
            float z = GeneratedMap.Extent.Position.Y + ((cell / n) + 0.5f) * GeneratedWorld.ChunkMetres;
            var (px, py) = GeneratedMap.CellPixel(cell, n);
            var (mx, my) = GeneratedMap.MapPixel(x, z, pixels);
            Assert.Equal(px + (GeneratedMap.TilePixels / 2f), mx, 3);
            Assert.Equal(py + (GeneratedMap.TilePixels / 2f), my, 3);
        }
    }

    /// <summary>Every biome's map covers its own grid, corner to corner, at any seed. The islands lay over C3's 16 km area
    /// (-16384..0), the rest about a 12 km chapter's middle.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void EveryBiomesMapCoversItsGrid()
    {
        Assert.Contains("islands", BiomeProfile.Known);
        foreach (string biome in BiomeProfile.Known)
        {
            var tiles = SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, biome + ".json")), BiomeProfile.Named(biome));
            foreach (int seed in new[] { 1, 977 })
            {
                var grid = GeneratedWorld.Solve(tiles, seed)!;
                var extent = GeneratedMap.ExtentOf(grid);
                Assert.Equal(grid.Centre - new Godot.Vector2(grid.HalfExtent, grid.HalfExtent), extent.Position);
                Assert.Equal(2f * grid.HalfExtent, extent.Size.X);
                Assert.Equal(2f * grid.HalfExtent, extent.Size.Y);
                Assert.Equal((0f, 0f), GeneratedMap.MapPixel(extent, extent.Position.X, extent.Position.Y, 1024));
                Assert.Equal((1024f, 1024f), GeneratedMap.MapPixel(extent, extent.End.X, extent.End.Y, 1024));
                var expected = biome == "islands" ? new Godot.Rect2(-16384f, -16384f, 16384f, 16384f) : new Godot.Rect2(-14336f, -14336f, 16384f, 16384f);
                Assert.Equal(expected, extent);
            }
        }
    }

    /// <summary>The briefing's chart fills the sheet's chart frame at one scale about the world's middle, as the page
    /// places it. A point projects through the window to the frame pixel the cropped map draws it at.</summary>
    [Fact]
    public void TheChartWindowMatchesItsCroppedMap()
    {
        var (map, chart) = CareerSortieDraft.GeneratedChart("c2map", "map.png");
        Assert.Equal("c2map", map.Bitmap);
        Assert.Equal(map, CareerSortieDraft.OnSheet(map));
        Assert.Equal((float)map.Clip.X0, chart.X);
        Assert.Equal((float)map.Clip.Y0, chart.Y);
        Assert.Equal(GeneratedMap.Extent.Size.X, map.World.Width, 0);
        var crop = chart.Crop!.Value;
        Assert.Equal(1024f, crop.Width, 0);
        Assert.Equal((float)map.Clip.Width / map.Clip.Height, crop.Width / crop.Height, 2);
        Assert.InRange(crop.Y, 0f, 1024f - crop.Height);

        var centre = GeneratedMap.Extent.GetCenter();
        foreach (var (x, z) in new[] { (centre.X, centre.Y), (centre.X - 5000f, centre.Y - 6000f), (centre.X + 7000f, centre.Y + 3000f) })
        {
            Assert.True(map.TryProject(x, z, out var at));
            var (mx, my) = GeneratedMap.MapPixel(x, z, 1024);
            Assert.InRange(at.X - (chart.X + ((mx - crop.X) / crop.Width * chart.Width)), -1f, 1f);
            Assert.InRange(at.Y - (chart.Y + ((my - crop.Y) / crop.Height * chart.Height)), -1f, 1f);
        }

        Assert.False(map.TryProject(centre.X, centre.Y - 8150f, out _));
    }

    /// <summary>An island grid's extent sits off the default world's. The chart crops about the grid's own, so a point
    /// lands on the frame pixel the cropped map draws it at.</summary>
    [Fact]
    public void TheChartFollowsAGridsOwnExtent()
    {
        var shifted = new Godot.Rect2(GeneratedMap.Extent.Position + new Godot.Vector2(2000f, -1500f), GeneratedMap.Extent.Size);
        var (map, chart) = CareerSortieDraft.GeneratedChart("c2map", "map.png", shifted);
        var crop = chart.Crop!.Value;
        var centre = shifted.GetCenter();
        foreach (var (x, z) in new[] { (centre.X, centre.Y), (centre.X - 5000f, centre.Y + 4000f) })
        {
            Assert.True(map.TryProject(x, z, out var at));
            var (mx, my) = GeneratedMap.MapPixel(shifted, x, z, 1024);
            Assert.InRange(at.X - (chart.X + ((mx - crop.X) / crop.Width * chart.Width)), -1f, 1f);
            Assert.InRange(at.Y - (chart.Y + ((my - crop.Y) / crop.Height * chart.Height)), -1f, 1f);
        }
    }
}
