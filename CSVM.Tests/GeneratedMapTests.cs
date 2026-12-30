using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Generated;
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

    /// <summary>The map lays the world's own grounds and tracks over the tile pictures. A plains seed's tiles are all one
    /// prairie. On its map at least three field grounds each cover a share, and its tracks and yards show. Each draws a
    /// colour apart from every other and from the prairie. The desert lays none, so its map is left as it was.</summary>
    [Fact]
    public void TheMapSeparatesTheGroundsTheWorldLays()
    {
        const int W = 512;
        var plains = SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, "plains.json")), BiomeProfile.Named("plains"));
        var grid = GeneratedWorld.Solve(plains, 1)!;
        var means = LaidMeans(grid);
        var prairie = means[grid.Profile.Grounds.Sand.Texture];
        byte[] px = Flat(prairie, W);
        GeneratedMap.Lay(px, W, grid, means);

        // Over one flat prairie every prairie-tiled pixel of a class draws the same colour, so one pixel stands for it.
        // A track's pixels, whose line covers them whole, are a class of their own.
        var extent = GeneratedMap.ExtentOf(grid);
        float pixel = extent.Size.X / W;
        var count = new Dictionary<string, int>();
        var colour = new Dictionary<string, (int R, int G, int B)>();
        for (int k = 0; k < W * W; k++)
        {
            float x = extent.Position.X + (((k % W) + 0.5f) * pixel), z = extent.Position.Y + (((k / W) + 0.5f) * pixel);
            int qx = (int)((x - extent.Position.X) / GeneratedWorld.MeshMetres), qz = (int)((z - extent.Position.Y) / GeneratedWorld.MeshMetres);
            string? key = GeneratedMap.RoadDistance(grid, x, z) <= 0.5f * pixel ? "track" : GeneratedMap.LaidGround(grid, x, z);
            if (key != null && grid.TileGroundAt(qx, qz) == GeneratedWorld.Ground.Sand)
            {
                count[key] = count.GetValueOrDefault(key) + 1;
                colour[key] = (px[3 * k], px[(3 * k) + 1], px[(3 * k) + 2]);
            }
        }

        var shown = count.Where(c => c.Value >= W * W / 100 || c.Key is "track" or GeneratedMap.YardKey).Select(c => (c.Key, Colour: colour[c.Key])).ToList();
        static int Apart((int R, int G, int B) a, (int R, int G, int B) b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
        var flat = ((int)(byte)(prairie.R * 255f), (int)(byte)(prairie.G * 255f), (int)(byte)(prairie.B * 255f));
        Assert.True(shown.Count(s => s.Key is not ("track" or GeneratedMap.YardKey)) >= 3, $"{shown.Count} laid grounds cover 1% of the map");
        Assert.Contains(shown, s => s.Key == "track");
        Assert.Contains(shown, s => s.Key == GeneratedMap.YardKey);
        for (int i = 0; i < shown.Count; i++)
        {
            Assert.True(Apart(shown[i].Colour, flat) >= 24, $"{shown[i]} beside the prairie's {flat}");
            for (int j = i + 1; j < shown.Count; j++)
            {
                Assert.True(Apart(shown[i].Colour, shown[j].Colour) >= 24, $"{shown[i]} beside {shown[j]}");
            }
        }

        var desert = GeneratedWorld.Solve(Desert, 1)!;
        byte[] sand = Flat(means[grid.Profile.Grounds.Sand.Texture], W);
        byte[] laidSand = (byte[])sand.Clone();
        GeneratedMap.Lay(laidSand, W, desert, LaidMeans(desert));
        Assert.Equal(sand, laidSand);
    }

    /// <summary>The islands' map draws its sea by the world's waterline. With a blended beach that is ground under y = 0,
    /// whatever its quad's kind. The open sea takes the profile's sea colour and the water by the coast its shallow
    /// colour. The land stays as it was.</summary>
    [Fact]
    public void TheIslandsSeaDrawsDeepToShallow()
    {
        const int W = 512;
        var islands = SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, "islands.json")), BiomeProfile.Named("islands"));
        var grid = GeneratedWorld.Solve(islands, 1)!;
        Assert.True(grid.Profile.BeachBlend > 0f);
        byte[] px = Flat(new Godot.Color(0.5f, 0.5f, 0.5f), W);
        byte[] before = (byte[])px.Clone();
        GeneratedMap.DrawSea(px, W, grid);

        var map = grid.Profile.Map;
        static (byte, byte, byte) Rgb(IReadOnlyList<float> l)
        {
            var c = new Godot.Color(l[0], l[1], l[2]);
            return ((byte)c.R8, (byte)c.G8, (byte)c.B8);
        }

        var extent = GeneratedMap.ExtentOf(grid);
        float pixel = extent.Size.X / W;
        var seen = new HashSet<string>();
        for (int k = 0; k < W * W; k++)
        {
            float x = extent.Position.X + (((k % W) + 0.5f) * pixel), z = extent.Position.Y + (((k / W) + 0.5f) * pixel);
            var drawn = (px[3 * k], px[(3 * k) + 1], px[(3 * k) + 2]);
            if (grid.HeightAt(x, z) >= 0f)
            {
                Assert.Equal((before[3 * k], before[(3 * k) + 1], before[(3 * k) + 2]), drawn);
                seen.Add("land");
            }
            else if (grid.Shallowness(x, z) is var s && (s == 0f || s == 1f))
            {
                Assert.Equal(Rgb(s == 0f ? map.SeaColour : map.ShallowColour), drawn);
                seen.Add(s == 0f ? "deep" : "shallow");
            }
        }

        Assert.Equal(new[] { "deep", "land", "shallow" }, seen.Order());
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

    /// <summary>LaidGround casts a field crop to its Field. So the six field crops form one block with Field's numbers
    /// and no other crop.</summary>
    [Fact]
    public void FieldCropsShareFieldNumbers()
    {
        var fields = Enum.GetValues<GeneratedWorld.Field>().Where(f => f != GeneratedWorld.Field.None).ToList();
        foreach (var field in fields)
        {
            Assert.Equal((int)field, (int)Enum.Parse<GeneratedFarms.Crop>(field.ToString()));
        }

        var block = Enum.GetValues<GeneratedFarms.Crop>().Where(c => c >= GeneratedFarms.Crop.WheatRipe && c <= GeneratedFarms.Crop.Hay);
        Assert.Equal(fields.Select(f => f.ToString()).OrderBy(n => n), block.Select(c => c.ToString()).OrderBy(n => n));
    }

    // The mean colour of every ground picture the map reads for a grid, from the repo's own textures.
    private static Dictionary<string, Godot.Color> LaidMeans(GeneratedWorld.Grid grid)
    {
        var g = grid.Profile.Grounds;
        return GeneratedMap.LaidFiles(grid.Profile).Concat(new[] { g.Sand.Texture, g.Scrub.Texture, g.Rock.Texture, g.Paved.Texture }).Distinct()
            .Select(f => (f, GeneratedMap.MeanOf(File.ReadAllBytes(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_ground", f + ".png.bin")))))
            .Where(m => m.Item2 != null).ToDictionary(m => m.f, m => m.Item2!.Value);
    }

    private static byte[] Flat(Godot.Color c, int w) =>
        Enumerable.Range(0, w * w * 3).Select(k => (byte)((k % 3 == 0 ? c.R : k % 3 == 1 ? c.G : c.B) * 255f)).ToArray();
}
