using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// The generated world's map, north (-z) up. Each placed tile renders top-down once, as it lies turned, from the
/// player's ground textures. Its picture is cached in user data under a hash of what it shows. The map lays the pictures
/// out by the solved grid's placements, with the world-scale tone over them, and is cached too. A tile renders turned
/// rather than its picture being turned, so the baked sun stays where the world's is. It draws as Original mode draws
/// the ground, texture times baked shade, with no fog, and stays in user data, never in the repo.
/// </summary>
public static class GeneratedMap
{
    /// <summary>The folder under Godot's user folder the tile and map images are cached in.</summary>
    public const string CacheFolder = "generated_maps";

    /// <summary>A tile's image edge in pixels: a 16 km world maps to 1024 px.</summary>
    public const int TilePixels = 64;

    /// <summary>What <see cref="LaidGround"/> names for a yard's gravel, drawn in the profile's yard colour
    /// (<see cref="BiomeProfile.MapTune.YardColour"/>) rather than a picture's.</summary>
    internal const string YardKey = "map:yard";

    // Bump when the render's look changes, so every cached picture renders again.
    private const int RenderVersion = 3;

    // The first three grounds by GeneratedWorld.Ground's codes, the two edge overlays, paving, then the sea's flat
    // colour. Water's code (3) and paving's (4) share the overlays' slots, so their quads go to Sea and PavedSlot.
    private const int ScrubEdge = 3, RockEdge = 4, PavedSlot = 5, Sea = 6;

    private static readonly (int Dx, int Dz)[] Sides = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    private static string? _cacheRoot;

    /// <summary>The world a map over a 12 km chapter covers (<see cref="GeneratedWorld.Centre"/>), x and z from its low corner,
    /// which is the map's top left. A grid's own is <see cref="ExtentOf"/>.</summary>
    public static Rect2 Extent => ExtentOf(GeneratedWorld.Centre);

    /// <summary>The folder the tile and map images are cached in, null set back to <see cref="CacheFolder"/>. Only a suite sets it.</summary>
    [AllowNull]
    internal static string CacheRoot
    {
        get => _cacheRoot ?? Path.Combine(OS.GetUserDataDir(), CacheFolder);
        set => _cacheRoot = value;
    }

    /// <summary>A suite's pictures in place of a render of that many tiles, which its run has no renderer for; null renders.</summary>
    internal static Func<int, List<Image>?>? RenderStandIn { get; set; }

    /// <summary>The world <paramref name="grid"/>'s map covers, about its chapter's middle.</summary>
    public static Rect2 ExtentOf(GeneratedWorld.Grid grid) => ExtentOf(grid.Centre);

    /// <summary>One placed cell's heights and quad grounds as it lies turned; a multi-cell tile's cell reads its own part of the box. ⚠ Keep it the map's only read of the tile
    /// set's format, so a change of tile shape touches this method alone.</summary>
    public static (float[] Heights, byte[] Ground) CellOf(SeamTiles tiles, TileSolver.Placement placed)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        int s = tiles.Samples, q = tiles.Quads;
        var heights = new float[s * s];
        var ground = new byte[q * q];
        for (int j = 0; j < s; j++)
        {
            for (int i = 0; i < s; i++)
            {
                heights[(j * s) + i] = tiles.HeightOf(placed.Tile, placed.Rotation, (placed.Dx * (s - 1)) + i, (placed.Dz * (s - 1)) + j);
            }
        }

        for (int b = 0; b < q; b++)
        {
            for (int a = 0; a < q; a++)
            {
                ground[(b * q) + a] = tiles.GroundOf(placed.Tile, placed.Rotation, (placed.Dx * q) + a, (placed.Dz * q) + b);
            }
        }

        return (heights, ground);
    }

    /// <summary>The cache key of a tile's picture: its turned heights and grounds, the texture set's key and the render's
    /// version and size. Two placements showing the same ground share one picture.</summary>
    public static string TileKey(float[] heights, byte[] ground, string textures)
    {
        ArgumentNullException.ThrowIfNull(heights);
        ArgumentNullException.ThrowIfNull(ground);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(BitConverter.GetBytes(RenderVersion));
        hash.AppendData(BitConverter.GetBytes(TilePixels));
        hash.AppendData(MemoryMarshal.AsBytes(heights.AsSpan()));
        hash.AppendData(ground);
        hash.AppendData(Encoding.UTF8.GetBytes(textures ?? string.Empty));
        return Hex(hash);
    }

    /// <summary>The key of the ground pictures a render reads: whether they are the HD set, and each file's bytes, a
    /// missing file counted as empty. A regenerated texture renders every tile again.</summary>
    public static string TexturesKey(bool hd, IEnumerable<byte[]?> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(BitConverter.GetBytes(hd));
        foreach (var file in files)
        {
            hash.AppendData(BitConverter.GetBytes(file?.Length ?? -1));
            hash.AppendData(file ?? Array.Empty<byte>());
        }

        return Hex(hash);
    }

    /// <summary>The key of a world's map: its seed, which the tone reads, and every cell's picture key in order. The
    /// tile objects drawn over the pictures join it, and the drawn heights at the chunks' vertices the hill shade reads.
    /// So does the biome profile's JSON, whose tone, sea colour and bed shade the map draws, so a lab's retune draws anew.</summary>
    public static string MapKey(int seed, IEnumerable<string> tileKeys, IEnumerable<GeneratedWorld.PlacedObject>? objects = null, float[]? heights = null,
        string? profile = null)
    {
        ArgumentNullException.ThrowIfNull(tileKeys);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(BitConverter.GetBytes(RenderVersion));
        hash.AppendData(BitConverter.GetBytes(seed));
        hash.AppendData(MemoryMarshal.AsBytes((heights ?? Array.Empty<float>()).AsSpan()));
        hash.AppendData(Encoding.UTF8.GetBytes(profile ?? string.Empty));
        foreach (string key in tileKeys)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(key));
        }

        foreach (var o in objects ?? Array.Empty<GeneratedWorld.PlacedObject>())
        {
            hash.AppendData(Encoding.UTF8.GetBytes($"{o.Kind}:{o.Name}:{o.Position.X:R}:{o.Position.Z:R}:{o.Heading:R}:{o.Radius:R}"));
        }

        return Hex(hash);
    }

    /// <summary>The top-left pixel of cell <paramref name="cell"/> on the map. Cell 0 is the low x, low z corner, the
    /// map's top left, and a row runs along x.</summary>
    public static (int X, int Y) CellPixel(int cell, int perSide) => (cell % perSide * TilePixels, cell / perSide * TilePixels);

    /// <summary>The map pixel a world point falls on, for a map <paramref name="pixels"/> wide over <see cref="Extent"/>.</summary>
    public static (float X, float Y) MapPixel(float x, float z, int pixels) => MapPixel(Extent, x, z, pixels);

    /// <summary>The map pixel a world point falls on, for a map <paramref name="pixels"/> wide over <paramref name="extent"/>
    /// (a grid's <see cref="ExtentOf"/>).</summary>
    public static (float X, float Y) MapPixel(Rect2 extent, float x, float z, int pixels) =>
        ((x - extent.Position.X) / extent.Size.X * pixels, (z - extent.Position.Y) / extent.Size.Y * pixels);

    /// <summary>Writes the map of <paramref name="biome"/> solved for <paramref name="seed"/> (with the sea when
    /// <paramref name="coast"/>, round <paramref name="pins"/>) to <paramref name="path"/>, rendering what the cache lacks.
    /// False, with the reason logged, when there is no tile set or no renderer.</summary>
    public static bool Dump(string biome, int seed, string path, bool coast = false, IReadOnlyList<TileSolver.Pin>? pins = null)
    {
        if (MapOf(biome, seed, coast, pins) is not { File: var file })
        {
            Log.Error("world", $"--dump-generated-map: no map for {biome}{(coast ? GeneratedWorld.CoastSuffix : "")} seed {seed}");
            return false;
        }

        string target = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target, overwrite: true);
        Log.Info("world", $"--dump-generated-map: wrote {target}");
        return true;
    }

    /// <summary>The map of <paramref name="biome"/> solved for any <paramref name="seed"/> (with the sea when
    /// <paramref name="coast"/>, round <paramref name="pins"/>): its cached file and the world window it covers. The window
    /// is the grid's own (<see cref="ExtentOf(GeneratedWorld.Grid)"/>). A world point lands on <see cref="MapPixel(Rect2, float, float, int)"/>.
    /// Null, logged, with no tile set or no renderer. ⚠ As <see cref="RenderTiles"/>, only from a frame or a deferred call.</summary>
    public static (string File, Rect2 Extent)? MapOf(string biome, int seed, bool coast = false, IReadOnlyList<TileSolver.Pin>? pins = null)
    {
        var tiles = SeamTiles.Load(biome);
        return GeneratedWorld.Solve(tiles, seed, pins, coast) is { } grid
            && (Ensure(tiles!, grid) ?? (RenderTiles(tiles!, grid) ? Ensure(tiles!, grid) : null)) is { } file ? (file, ExtentOf(grid)) : null;
    }

    /// <summary>The cached map file of <paramref name="grid"/>, laid from the cached tile pictures where the cache lacks it.
    /// Null where a tile's picture is missing (<see cref="RenderTiles"/>), or logged where the cache takes no file. It renders
    /// nothing, so it runs on any thread.</summary>
    public static string? Ensure(SeamTiles tiles, GeneratedWorld.Grid grid)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        ArgumentNullException.ThrowIfNull(grid);
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        var (folder, hd) = GroundFolder();
        var (cells, files) = CellsOf(tiles, grid);
        var laid = LaidFiles(grid.Profile).Select(f => (Name: f, Bytes: PackedPictures.ReadPicture($"{folder}{f}.png.bin"))).ToList();
        var keys = cells.ConvertAll(c => c.Key);
        var (drawn, tile) = VertexHeights(grid, cells.ConvertAll(c => c.Heights), tiles.Samples, tiles.Quads);
        // The lines' own drawing joins the key, so a course that keeps the ground's heights still draws anew.
        string lines = grid.Lines == null ? string.Empty : string.Join(";", grid.Lines.All.Select(l => FormattableString.Invariant($"{l.Kind}:{l.Points.Count}:{l.Points[^1].Along:R}:{l.Points[^1].Water:R}")));
        // So do the plots and roads Lay paints, so a changed field or road plan draws anew.
        string plots = string.Join(";", grid.Farms.SelectMany(f => f.Plots).Select(p => $"{p.Crop}:{string.Join(",", p.Corners.Select(c => FormattableString.Invariant($"{c.X:R},{c.Y:R}")))}"))
            + string.Join(";", grid.Roads.SelectMany(r => r.Line).Select(c => FormattableString.Invariant($"{c.X:R},{c.Y:R}"))) + string.Join(";", grid.TownRoad.Order());
        string file = Path.Combine(CacheRoot, $"{grid.Profile.Biome}_{grid.Seed}_{MapKey(grid.Seed, keys, grid.Objects, drawn, grid.Profile.ToJson() + lines + plots + TexturesKey(hd, laid.Select(l => l.Bytes)))}.png");
        if (File.Exists(file))
        {
            Log.Info("world", $"generated map: seed {grid.Seed} cached at {file}, keyed in {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms");
            return file;
        }

        var (images, missing) = Pictures(cells);
        if (missing.Count > 0)
        {
            return null;
        }

        long assembled = System.Diagnostics.Stopwatch.GetTimestamp();
        int side = GeneratedWorld.ChunksPerSide * TilePixels;
        var map = Image.CreateEmpty(side, side, false, Image.Format.Rgb8);
        for (int cell = 0; cell < keys.Count; cell++)
        {
            var (x, y) = CellPixel(cell, GeneratedWorld.ChunksPerSide);
            map.BlitRect(images[keys[cell]], new Rect2I(0, 0, TilePixels, TilePixels), new Vector2I(x, y));
        }

        var means = new Dictionary<string, Color>();
        foreach (var (name, bytes) in GroundFiles(grid.Profile).Zip(files).Concat(laid))
        {
            if (MeanOf(bytes) is { } mean)
            {
                means[name] = mean;
            }
        }

        byte[] px = map.GetData();
        Lay(px, side, grid, means);
        map.SetData(side, side, false, Image.Format.Rgb8, px);
        Tone(map, grid, drawn, tile);
        Mark(map, grid.Objects, ExtentOf(grid));
        if (grid.Lines is { } drawnLines)
        {
            Draw(map, drawnLines, ExtentOf(grid), grid.Profile.Map.SeaColour);
        }

        if (!Save(map, file))
        {
            return null;
        }

        Log.Info("world", $"generated map: seed {grid.Seed}, {images.Count} tile pictures of {keys.Count} cells, keys and cache {System.Diagnostics.Stopwatch.GetElapsedTime(start, assembled).TotalMilliseconds:0} ms, assembled in {System.Diagnostics.Stopwatch.GetElapsedTime(assembled).TotalMilliseconds:0} ms, to {file}");
        return file;
    }

    /// <summary>Renders the tile pictures of <paramref name="grid"/> the cache lacks into it, so <see cref="Ensure"/> can lay the
    /// map. False where none is missing, or logged where they cannot render or the cache takes no file. ⚠ Do not call it inside
    /// the launch's own setup, only from a frame or a deferred call. A render there reads back black, which is refused.</summary>
    public static bool RenderTiles(SeamTiles tiles, GeneratedWorld.Grid grid)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        ArgumentNullException.ThrowIfNull(grid);
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        var (cells, files) = CellsOf(tiles, grid);
        var missing = Pictures(cells).Missing;
        if (missing.Count == 0 || Render(missing, files, tiles, grid.Profile) is not { } shots
            || !missing.Zip(shots).All(m => Save(m.Second, TileFile(m.First.Key))))
        {
            return false;
        }

        Log.Info("world", $"generated map: seed {grid.Seed}, {missing.Count} tile pictures rendered in {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms");
        return true;
    }

    /// <summary>Every ground picture <see cref="LaidGround"/> can name for <paramref name="profile"/>: the field, scoured
    /// and camp dirt grounds, each once.</summary>
    internal static IReadOnlyList<string> LaidFiles(BiomeProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var g = profile.Grounds;
        return new[] { g.WheatRipe?.Texture, g.WheatYoung?.Texture, g.Fallow?.Texture, g.Stubble?.Texture, g.Corn?.Texture, g.Hay?.Texture,
            g.Scoured?.Texture, profile.Camps.DirtTexture }
            .Where(f => !string.IsNullOrEmpty(f)).Select(f => f!).Distinct().ToList();
    }

    /// <summary>The ground the world lays over its tiles at a world point. That is a farm plot's crop or camp dirt, a
    /// survey field (scoured on a drought), or a yard's gravel (<see cref="YardKey"/>). Null where the tile's own ground
    /// draws, as on a pasture, hedge or lane plot, whose track <see cref="RoadDistance"/> reads.</summary>
    internal static string? LaidGround(GeneratedWorld.Grid grid, float x, float z)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var p = grid.Profile;
        var g = p.Grounds;
        return grid.LaidAt(x, z) switch
        {
            GeneratedFarms.Crop.Yard => YardKey,
            GeneratedFarms.Crop.Dirt => p.Camps.DirtTexture,
            // A field crop shares Field's numbering.
            >= GeneratedFarms.Crop.WheatRipe and <= GeneratedFarms.Crop.Hay and var crop =>
                grid.ScouredAt(x, z) ? g.Scoured?.Texture : FieldGround(g, (GeneratedWorld.Field)crop),
            _ => null,
        };
    }

    /// <summary>Metres from a world point to the nearest track the world draws there. That is a survey track along a side
    /// of the point's quad, a road joining two on it, or a lane plot's centreline. The town road is measured from where
    /// a track in its middle would end. Infinity where none is.</summary>
    internal static float RoadDistance(GeneratedWorld.Grid grid, float x, float z)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var (qx, qz) = QuadOf(grid, x, z);
        float x0 = grid.Centre.X - grid.HalfExtent + (qx * GeneratedWorld.MeshMetres), z0 = grid.Centre.Y - grid.HalfExtent + (qz * GeneratedWorld.MeshMetres);
        float best = float.PositiveInfinity;
        foreach (var (dx, dz) in Sides)
        {
            if (grid.TrackAt(qx, qz, dx, dz))
            {
                float d = dx > 0 ? x0 + GeneratedWorld.MeshMetres - x : dx < 0 ? x - x0 : dz > 0 ? z0 + GeneratedWorld.MeshMetres - z : z - z0;
                best = Math.Min(best, Math.Max(0f, d + GeneratedWorld.TrackHalf - grid.TrackHalfAt(qx, qz, dx, dz)));
            }
        }

        if (grid.RoadsOn(qx, qz).Length > 0)
        {
            best = Math.Min(best, grid.Roads.Min(r => Math.Max(0f, GeneratedRoads.Distance(r.Line, new Vector2(x, z)) + GeneratedWorld.TrackHalf - r.Half.Max())));
        }

        return grid.PlotAt(x, z) is { Crop: GeneratedFarms.Crop.Lane } lane ? Math.Min(best, MathF.Abs(lane.Centre(new Vector2(x, z)))) : best;
    }

    // The quad holding a world point.
    internal static (int Qx, int Qz) QuadOf(GeneratedWorld.Grid grid, float x, float z) =>
        ((int)MathF.Floor((x - grid.Centre.X + grid.HalfExtent) / GeneratedWorld.MeshMetres), (int)MathF.Floor((z - grid.Centre.Y + grid.HalfExtent) / GeneratedWorld.MeshMetres));

    /// <summary>Recolours an RGB8 map of <paramref name="grid"/>, <paramref name="w"/> pixels a side. It recolours where the
    /// world lays a ground (<see cref="LaidGround"/>) or draws a track (<see cref="RoadDistance"/>). Each such pixel
    /// scales by the laid colour over the tile ground's mean, so the picture's grain and shade stay. A picture's colour
    /// is its mean in <paramref name="means"/>, a yard's and a track's the profile's map colours; a ground missing there
    /// is left.</summary>
    internal static void Lay(byte[] px, int w, GeneratedWorld.Grid grid, IReadOnlyDictionary<string, Color> means)
    {
        ArgumentNullException.ThrowIfNull(px);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(means);
        var files = GroundFiles(grid.Profile);
        var map = grid.Profile.Map;
        var yard = new Color(map.YardColour[0], map.YardColour[1], map.YardColour[2]);
        var road = new Color(map.RoadColour[0], map.RoadColour[1], map.RoadColour[2]);
        var extent = ExtentOf(grid);
        float pixel = extent.Size.X / w, half = Math.Max(0.5f * grid.Profile.Roads.Width, 0.5f * pixel);

        // A quad that holds no plot, outline, run-in, scour or track lays one ground over all of it, read once at its middle.
        int n = grid.Quads;
        var state = new byte[n * n];
        var once = new string?[n * n];
        for (int y = 0; y < w; y++)
        {
            float z = extent.Position.Y + ((y + 0.5f) * pixel);
            for (int x = 0; x < w; x++)
            {
                float wx = extent.Position.X + ((x + 0.5f) * pixel);
                var (qx, qz) = QuadOf(grid, wx, z);
                qx = Math.Clamp(qx, 0, n - 1);
                qz = Math.Clamp(qz, 0, n - 1);
                int q = (qz * n) + qx;
                if (state[q] == 0)
                {
                    state[q] = Mixed(grid, qx, qz) ? (byte)2 : (byte)1;
                    once[q] = state[q] == 1 ? LaidGround(grid, extent.Position.X + ((qx + 0.5f) * GeneratedWorld.MeshMetres), extent.Position.Y + ((qz + 0.5f) * GeneratedWorld.MeshMetres)) : null;
                }

                string? laid = state[q] == 1 ? once[q] : LaidGround(grid, wx, z);
                float cover = state[q] == 1 ? 0f : Math.Clamp(1f + ((half - RoadDistance(grid, wx, z)) / pixel), 0f, 1f);
                int slot = grid.TileGroundAt(qx, qz) switch
                {
                    GeneratedWorld.Ground.Sand => 0,
                    GeneratedWorld.Ground.Scrub => 1,
                    GeneratedWorld.Ground.Rock => 2,
                    GeneratedWorld.Ground.Paved => PavedSlot,
                    _ => -1,
                };
                if ((laid == null && cover <= 0f) || slot < 0 || !means.TryGetValue(files[slot], out var from))
                {
                    continue;
                }

                var to = laid == YardKey ? yard : laid != null && means.TryGetValue(laid, out var mean) ? mean : from;
                to = to.Lerp(road, cover);
                int k = ((y * w) + x) * 3;
                px[k] = Scale(px[k], to.R, from.R);
                px[k + 1] = Scale(px[k + 1], to.G, from.G);
                px[k + 2] = Scale(px[k + 2], to.B, from.B);
            }
        }
    }

    // The sea over the assembled map wherever the world reads water. The tile pictures draw the seabed under y = 0, and
    // the sea takes no land tone. It lightens toward the shallow colour as the world's sea tint does near the coast.
    internal static void DrawSea(byte[] px, int w, GeneratedWorld.Grid grid)
    {
        ArgumentNullException.ThrowIfNull(px);
        ArgumentNullException.ThrowIfNull(grid);
        var extent = ExtentOf(grid);
        var tune = grid.Profile.Map;
        var deep = new Color(tune.SeaColour[0], tune.SeaColour[1], tune.SeaColour[2]);
        var shallow = new Color(tune.ShallowColour[0], tune.ShallowColour[1], tune.ShallowColour[2]);
        for (int y = 0; y < w; y++)
        {
            float z = extent.Position.Y + ((y + 0.5f) * extent.Size.Y / w);
            for (int x = 0; x < w; x++)
            {
                float wx = extent.Position.X + ((x + 0.5f) * extent.Size.X / w);
                if (!SeaAt(grid, wx, z))
                {
                    continue;
                }

                var c = deep.Lerp(shallow, grid.Shallowness(wx, z));
                int k = ((y * w) + x) * 3;
                (px[k], px[k + 1], px[k + 2]) = ((byte)c.R8, (byte)c.G8, (byte)c.B8);
            }
        }
    }

    /// <summary>Whether the map draws sea at a world point, by the world's waterline. With a blended beach a water quad
    /// rising over y = 0 draws as beach, so only ground under 0 is sea. Otherwise every water quad is sea too.</summary>
    internal static bool SeaAt(GeneratedWorld.Grid grid, float x, float z)
    {
        ArgumentNullException.ThrowIfNull(grid);
        return grid.Profile.BeachBlend > 0f ? grid.HeightAt(x, z) < 0f : grid.WaterAt(x, z);
    }

    /// <summary>A ground picture's mean colour, each pixel weighted by its alpha, so an edge strip reads as what it
    /// paints. Null for bytes that do not decode or are wholly clear.</summary>
    internal static Color? MeanOf(byte[]? png)
    {
        if (png == null || (PngImage.Decode(png)?.Rgba ?? Unpacked(png)) is not { } rgba)
        {
            return null;
        }

        double r = 0, g = 0, b = 0, a = 0;
        for (int k = 0; k < rgba.Length; k += 4)
        {
            double alpha = rgba[k + 3];
            r += rgba[k] * alpha;
            g += rgba[k + 1] * alpha;
            b += rgba[k + 2] * alpha;
            a += alpha;
        }

        return a > 0 ? new Color((float)(r / a / 255), (float)(g / a / 255), (float)(b / a / 255)) : null;

        // A release's packed copy (TexturePack), decompressed to RGBA.
        static byte[]? Unpacked(byte[] bytes)
        {
            if (BlockCompression.Unpack(bytes) is not { } image)
            {
                return null;
            }
            image.Decompress();
            image.ClearMipmaps();
            image.Convert(Image.Format.Rgba8);
            return image.GetData();
        }
    }

    // The folder the ground pictures are read from, and whether it is the HD set.
    private static (string Folder, bool Hd) GroundFolder()
    {
        bool hd = Extraction.HdTextures.Current.Count > 0;
        return ($"{GeneratedWorld.TextureFolder}/{(hd ? "hd/" : "")}", hd);
    }

    // The grid's cells in order, each with its picture's key, and the ground pictures a render reads. ⚠ Key a cell nowhere else:
    // a picture cached under another key is never found.
    private static (List<(string Key, float[] Heights, byte[] Ground)> Cells, List<byte[]?> Files) CellsOf(SeamTiles tiles, GeneratedWorld.Grid grid)
    {
        var (folder, hd) = GroundFolder();
        var files = GroundFiles(grid.Profile).Select(f => PackedPictures.ReadPicture($"{folder}{f}.png.bin")).ToList();
        string textures = TexturesKey(hd, files);
        var cells = grid.Placements.Select(p => CellOf(tiles, p)).Select(c => (TileKey(c.Heights, c.Ground, textures), c.Heights, c.Ground)).ToList();
        return (cells, files);
    }

    // The cells' cached pictures by key, and the cells whose picture the cache lacks, each picture once.
    private static (Dictionary<string, Image> Cached, List<(string Key, float[] Heights, byte[] Ground)> Missing) Pictures(
        IEnumerable<(string Key, float[] Heights, byte[] Ground)> cells)
    {
        var cached = new Dictionary<string, Image>();
        var missing = new List<(string Key, float[] Heights, byte[] Ground)>();
        foreach (var cell in cells.DistinctBy(c => c.Key))
        {
            if (Load(TileFile(cell.Key)) is { } picture)
            {
                cached[cell.Key] = picture;
            }
            else
            {
                missing.Add(cell);
            }
        }

        return (cached, missing);
    }

    // Writes a picture into the cache; false, logged, where the folder takes no file.
    private static bool Save(Image image, string file)
    {
        try
        {
            Directory.CreateDirectory(CacheRoot);
            File.WriteAllBytes(file, image.SavePngToBuffer());
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("world", $"generated map: the cache takes no file, so no map is drawn ({e.Message})");
            return false;
        }
    }

    private static string TileFile(string key) => Path.Combine(CacheRoot, $"tile_{key}.png");

    private static string Hex(IncrementalHash hash) => Convert.ToHexString(hash.GetHashAndReset())[..16].ToLowerInvariant();

    private static Image? Load(string file)
    {
        if (!File.Exists(file))
        {
            return null;
        }

        var image = new Image();
        if (image.LoadPngFromBuffer(File.ReadAllBytes(file)) != Error.Ok || image.GetWidth() != TilePixels || image.GetHeight() != TilePixels)
        {
            return null;
        }

        image.Convert(Image.Format.Rgb8);
        return image;
    }

    // Every missing picture in one off-screen pass: the tiles laid out as an atlas under one orthographic camera.
    private static List<Image>? Render(IReadOnlyList<(string Key, float[] Heights, byte[] Ground)> missing, IReadOnlyList<byte[]?> files, SeamTiles tiles,
        BiomeProfile profile)
    {
        if (RenderStandIn is { } standIn)
        {
            return standIn(missing.Count);
        }

        if (DisplayServer.GetName() == "headless" || Engine.GetMainLoop() is not SceneTree tree)
        {
            Log.Warn("world", $"generated map: no renderer, so no tile pictures; a windowed run renders them");
            return null;
        }

        var materials = Materials(files, profile);
        int cols = (int)Math.Ceiling(Math.Sqrt(missing.Count));
        float metres = tiles.CellMetres;
        var view = new SubViewport
        {
            Size = new Vector2I(cols * TilePixels, cols * TilePixels),
            OwnWorld3D = true,
            Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        var camera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal,
            Size = cols * metres,
            Near = 1f,
            Far = 20000f,
            Current = true,
            Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.ClearColor },
        };
        view.AddChild(camera);
        for (int k = 0; k < missing.Count; k++)
        {
            view.AddChild(new MeshInstance3D
            {
                Mesh = TileMesh(missing[k].Heights, missing[k].Ground, tiles.Samples, tiles.Quads, metres, materials),
                Position = new Vector3(k % cols * metres, 0f, k / cols * metres),
            });
        }

        tree.Root.AddChild(view);
        try
        {
            float middle = cols * metres / 2f;
            camera.LookAtFromPosition(new Vector3(middle, 10000f, middle), new Vector3(middle, 0f, middle), Vector3.Forward);

            // A render outside the frame loop reaches no transform flush, so every pose is pushed first.
            foreach (var node in view.GetChildren().OfType<Node3D>())
            {
                node.ForceUpdateTransform();
            }

            view.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
            RenderingServer.ForceDraw();
            RenderingServer.ForceDraw();
            var image = view.GetTexture()?.GetImage();
            image?.Convert(Image.Format.Rgb8);

            // A render the engine was not ready for reads back black, and a cached black tile would stay.
            if (image == null || image.IsEmpty() || image.GetData().All(b => b == 0))
            {
                Log.Warn("world", $"generated map: the tile render read back black, so nothing is cached");
                return null;
            }

            return missing.Select((_, k) => image.GetRegion(new Rect2I(k % cols * TilePixels, k / cols * TilePixels, TilePixels, TilePixels))).ToList();
        }
        finally
        {
            tree.Root.RemoveChild(view);
            view.Free();
        }
    }

    // The biome's ground pictures in slot order (see ScrubEdge): sand, scrub, rock, the two edge overlays, paving.
    private static string[] GroundFiles(BiomeProfile profile)
    {
        var g = profile.Grounds;
        return new[] { g.Sand.Texture, g.Scrub.Texture, g.Rock.Texture, g.Scrub.Edge!, g.Rock.Edge!, g.Paved.Texture };
    }

    // One unshaded material per ground and overlay: the texture times the vertex shade, decoded from sRGB as the world's is.
    // Then the sea's flat colour.
    private static Material?[] Materials(IReadOnlyList<byte[]?> files, BiomeProfile profile)
    {
        var shaders = new[] { false, true }.Select(edge => new Shader { Code = ShaderCode(edge) }).ToArray();
        var sea = profile.Map.SeaColour;
        return files.Select(Material? (bytes, k) =>
        {
            if (PackedPictures.DecodePicture(bytes) is not { } image)
            {
                Log.Warn("world", $"generated map: no readable {GroundFiles(profile)[k]}, its quads draw nothing");
                return null;
            }

            image.GenerateMipmaps();
            var material = new ShaderMaterial { Shader = shaders[k is ScrubEdge or RockEdge ? 1 : 0] };
            material.SetShaderParameter("albedo_tex", TextureUpload.CreateColor(image));
            return material;
        }).Append(new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(sea[0], sea[1], sea[2]) }).ToArray();
    }

    // The overlay blends over the ground with no depth test: a top-down heightfield hides nothing from the camera.
    // Its v is clamped half a texel in, so the opaque shared side never wraps onto the clear one.
    private static string ShaderCode(bool edge) => $$"""
        shader_type spatial;
        render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled{{(edge ? ", blend_mix, depth_test_disabled, depth_draw_never" : "")}};
        uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
        void fragment() {
            vec2 uv = UV;
            {{(edge ? "float half_texel = 0.5 / float(textureSize(albedo_tex, 0).y); uv.y = clamp(uv.y, half_texel, 1.0 - half_texel);" : "")}}
            vec3 c = COLOR.rgb;
            vec3 shade = mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
            vec4 tex = texture(albedo_tex, uv);
            ALBEDO = tex.rgb * shade;
            {{(edge ? "ALPHA = tex.a;" : "")}}
        }
        """;

    // One tile at the world's 64 m quads in tile-local metres, each quad on its ground. A quad is edged where a
    // neighbour inside the tile is rock or scrub. Shade is the chunks' baked corner shade under the world's fixed sun.
    private static ArrayMesh TileMesh(float[] h, byte[] ground, int samples, int quads, float metres, Material?[] materials)
    {
        int stride = (samples - 1) / quads;
        float step = metres / quads;
        float Height(int a, int b) => h[(Math.Clamp(b, 0, quads) * stride * samples) + (Math.Clamp(a, 0, quads) * stride)];
        Color Shade(int a, int b)
        {
            float g = ShadeAt(Height, a, b, quads, step);
            return new Color(g, g, g);
        }

        var surfaces = new SurfaceTool?[materials.Length];
        void Quad(int surface, int a, int b, Func<Vector3, int, int, Vector2> uv)
        {
            if (materials[surface] == null)
            {
                return;
            }

            if (surfaces[surface] is not { } st)
            {
                st = surfaces[surface] = new SurfaceTool();
                st.Begin(Mesh.PrimitiveType.Triangles);
            }

            // Corners (x0,z0), (x0,z1), (x1,z1), (x1,z0), split low corner to high as the chunks are.
            (int A, int B)[] corners = { (a, b), (a, b + 1), (a + 1, b + 1), (a + 1, b) };
            foreach (int c in new[] { 0, 1, 2, 0, 2, 3 })
            {
                var (ca, cb) = corners[c];
                var v = new Vector3(ca * step, Height(ca, cb), cb * step);
                st.SetColor(Shade(ca, cb));
                st.SetUV(uv(v, ca - a, cb - b));
                st.AddVertex(v);
            }
        }

        for (int b = 0; b < quads; b++)
        {
            for (int a = 0; a < quads; a++)
            {
                var kind = (GeneratedWorld.Ground)ground[(b * quads) + a];
                float repeat = kind == GeneratedWorld.Ground.Rock ? GeneratedWorld.CliffMetresPerRepeat : GeneratedWorld.MetresPerRepeat;
                Quad(kind switch { GeneratedWorld.Ground.Water => Sea, GeneratedWorld.Ground.Paved => PavedSlot, _ => (int)kind }, a, b, (v, _, _) => new Vector2(v.X / repeat, v.Z / repeat));
                foreach (var (dx, dz) in Sides)
                {
                    int na = a + dx, nb = b + dz;
                    if (na < 0 || nb < 0 || na >= quads || nb >= quads)
                    {
                        continue;
                    }

                    var next = (GeneratedWorld.Ground)ground[(nb * quads) + na];
                    int edge = next == GeneratedWorld.Ground.Rock && kind != GeneratedWorld.Ground.Rock ? RockEdge
                        : next == GeneratedWorld.Ground.Scrub && kind == GeneratedWorld.Ground.Sand ? ScrubEdge
                        : -1;
                    if (edge >= 0)
                    {
                        Quad(edge, a, b, (v, fx, fz) => new Vector2((dx != 0 ? v.Z : v.X) / GeneratedWorld.MetresPerRepeat,
                            dx > 0 ? fx : dx < 0 ? 1 - fx : dz > 0 ? fz : 1 - fz));
                    }
                }
            }
        }

        var mesh = new ArrayMesh();
        for (int k = 0; k < surfaces.Length; k++)
        {
            if (surfaces[k] is { } st)
            {
                st.Commit(mesh);
                mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, materials[k]);
            }
        }

        return mesh;
    }

    // Each tile object as a dark disc of its radius over the assembled map, never inside a tile picture. An object
    // may cross a cell's edge, and the pictures stay shared between placements of the same ground.
    private static void Mark(Image map, IReadOnlyList<GeneratedWorld.PlacedObject> objects, Rect2 extent)
    {
        int w = map.GetWidth();
        var ink = Color.Color8(62, 52, 42);
        foreach (var o in objects)
        {
            var (px, py) = MapPixel(extent, o.Position.X, o.Position.Z, w);
            float r = Math.Max(1f, o.Radius * w / extent.Size.X);
            for (int y = (int)MathF.Floor(py - r); y <= (int)MathF.Ceiling(py + r); y++)
            {
                for (int x = (int)MathF.Floor(px - r); x <= (int)MathF.Ceiling(px + r); x++)
                {
                    if (x >= 0 && y >= 0 && x < w && y < w && new Vector2(x + 0.5f - px, y + 0.5f - py).Length() <= r)
                    {
                        map.SetPixel(x, y, ink);
                    }
                }
            }
        }
    }

    // Each line's water over the assembled map in the sea's colour, folded at the border as the ground is. A line narrower
    // than a pixel draws a pixel wide, its edge eased over one.
    private static void Draw(Image map, GeneratedLines lines, Rect2 extent, IReadOnlyList<float> water)
    {
        int w = map.GetWidth();
        float pixel = extent.Size.X / w;
        var ink = new Color(water[0], water[1], water[2]);
        for (int y = 0; y < w; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float wx = extent.Position.X + ((x + 0.5f) * pixel), wz = extent.Position.Y + ((y + 0.5f) * pixel);
                if (lines.NearestBank(wx, wz) is not { } n)
                {
                    continue;
                }
                float half = Math.Max(0.5f * n.Point.Width, 0.6f * pixel), cover = Math.Clamp(1f + ((half - n.Distance) / pixel), 0f, 1f);
                if (cover > 0f)
                {
                    map.SetPixel(x, y, map.GetPixel(x, y).Lerp(ink, cover));
                }
            }
        }
        if (lines.Rail is { } rail)
        {
            DrawRail(map, rail, extent);
        }
    }

    // The rail line as a map's railway: a dark line a pixel wide on a pale edge, broken where a tunnel runs.
    private static void DrawRail(Image map, GeneratedRail rail, Rect2 extent)
    {
        int w = map.GetWidth();
        float pixel = extent.Size.X / w;
        var dark = new Color(0.12f, 0.1f, 0.09f);
        var pale = new Color(0.86f, 0.83f, 0.76f);
        for (int y = 0; y < w; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float wx = extent.Position.X + ((x + 0.5f) * pixel), wz = extent.Position.Y + ((y + 0.5f) * pixel);
                if (rail.Nearest(wx, wz, 2f * pixel) is not { } n || rail.Tunnels.Any(s => n.Point.Along >= s.From && n.Point.Along <= s.To))
                {
                    continue;
                }
                var c = map.GetPixel(x, y).Lerp(pale, Math.Clamp(2f - (n.Distance / pixel), 0f, 1f) * 0.7f);
                map.SetPixel(x, y, c.Lerp(dark, Math.Clamp(1.1f - (n.Distance / pixel), 0f, 1f)));
            }
        }
    }

    // The chunks' baked corner shade under the world's fixed sun at vertex (a, b) of a heightfield. Its vertices run
    // 0..last a side, step metres apart, differenced one-sided at its edge.
    private static float ShadeAt(Func<int, int, float> height, int a, int b, int last, float step)
    {
        int a0 = Math.Max(a - 1, 0), a1 = Math.Min(a + 1, last), b0 = Math.Max(b - 1, 0), b1 = Math.Min(b + 1, last);
        float dx = (height(a1, b) - height(a0, b)) / ((a1 - a0) * step);
        float dz = (height(a, b1) - height(a, b0)) / ((b1 - b0) * step);
        float shade = Math.Clamp(new Vector3(-dx, 1f, -dz).Normalized().Dot(GeneratedWorld.SunDir) / GeneratedWorld.SunDir.Y, 0f, 1f);
        return GeneratedWorld.ShadeFloor + ((1f - GeneratedWorld.ShadeFloor) * shade);
    }

    // The grid's drawn heights, swell and hills on, and the placed tiles' own at every chunk vertex. They run row by row
    // from the low x, low z corner; neighbouring cells write the same tile height along a shared edge.
    private static (float[] Drawn, float[] Tile) VertexHeights(GeneratedWorld.Grid grid, List<float[]> cells, int samples, int quads)
    {
        int n = grid.Quads + 1, per = GeneratedWorld.ChunksPerSide, stride = (samples - 1) / quads, gridStride = (int)(GeneratedWorld.MeshMetres / grid.Spacing);
        var drawn = new float[n * n];
        var tile = new float[n * n];
        for (int b = 0; b < n; b++)
        {
            for (int a = 0; a < n; a++)
            {
                int col = Math.Min(a / quads, per - 1), row = Math.Min(b / quads, per - 1);
                drawn[(b * n) + a] = grid.At(a * gridStride, b * gridStride);
                tile[(b * n) + a] = cells[(row * per) + col][((b - (row * quads)) * stride * samples) + ((a - (col * quads)) * stride)];
            }
        }

        return (drawn, tile);
    }

    // The world-scale tone and hue over the assembled map, read at the chunks' vertices and blended between them. The
    // hill shade too: each tile picture bakes its own heights' shade, so a vertex scales by the drawn shade over it.
    // Then the untoned sea over the same pixels.
    private static void Tone(Image map, GeneratedWorld.Grid grid, float[] drawn, float[] tile)
    {
        int n = grid.Quads, w = map.GetWidth();
        float step = 2f * grid.HalfExtent / n;
        float x0 = grid.Centre.X - grid.HalfExtent, z0 = grid.Centre.Y - grid.HalfExtent;
        var extent = ExtentOf(grid);
        var at = new (float Tone, float Hue)[(n + 1) * (n + 1)];
        for (int j = 0; j <= n; j++)
        {
            for (int i = 0; i <= n; i++)
            {
                var (tone, hue) = GeneratedWorld.ToneAt(grid, x0 + (i * step), z0 + (j * step));
                float relief = ShadeAt((a, b) => drawn[(b * (n + 1)) + a], i, j, n, step) / ShadeAt((a, b) => tile[(b * (n + 1)) + a], i, j, n, step);
                at[(j * (n + 1)) + i] = (tone * relief, hue);
            }
        }

        byte[] px = map.GetData();
        float per = (float)n / w;
        for (int y = 0; y < w; y++)
        {
            float v = ((y + 0.5f) * per) - 0.5f;
            int j = Math.Clamp((int)MathF.Floor(v), 0, n - 1);
            float fv = Math.Clamp(v - j, 0f, 1f);
            float bz = extent.Position.Y + ((y + 0.5f) * extent.Size.Y / w);
            for (int x = 0; x < w; x++)
            {
                float u = ((x + 0.5f) * per) - 0.5f;
                int i = Math.Clamp((int)MathF.Floor(u), 0, n - 1);
                float fu = Math.Clamp(u - i, 0f, 1f);
                var (t00, h00) = at[(j * (n + 1)) + i];
                var (t10, h10) = at[(j * (n + 1)) + i + 1];
                var (t01, h01) = at[((j + 1) * (n + 1)) + i];
                var (t11, h11) = at[((j + 1) * (n + 1)) + i + 1];
                // The pictures draw no plants, so a channel's bed shows as a shade, read per pixel.
                float bed = 1f - (grid.Profile.Map.BedShade * grid.Bed(extent.Position.X + ((x + 0.5f) * extent.Size.X / w), bz));
                float tone = Mathf.Lerp(Mathf.Lerp(t00, t10, fu), Mathf.Lerp(t01, t11, fu), fv) * bed;
                float hue = Mathf.Lerp(Mathf.Lerp(h00, h10, fu), Mathf.Lerp(h01, h11, fu), fv);
                int k = ((y * w) + x) * 3;
                px[k] = (byte)Math.Clamp(px[k] * tone, 0f, 255f);
                px[k + 1] = (byte)Math.Clamp(px[k + 1] * tone * (1f - (0.4f * hue)), 0f, 255f);
                px[k + 2] = (byte)Math.Clamp(px[k + 2] * tone * (1f - hue), 0f, 255f);
            }
        }

        DrawSea(px, w, grid);
        map.SetData(w, w, false, Image.Format.Rgb8, px);
    }

    private static byte Scale(byte value, float to, float from) => (byte)Math.Clamp(value * to / Math.Max(from, 1f / 255f), 0f, 255f);

    // Whether a quad's laid ground or track can vary across it, so its pixels are read one by one.
    private static bool Mixed(GeneratedWorld.Grid grid, int qx, int qz) =>
        grid.PlotsOn(qx, qz) != null || grid.RoadsOn(qx, qz).Length > 0 || grid.Outline(qx, qz) != null || grid.GravelAt(qx, qz) || grid.RunIn(qx, qz) != null
        || (grid.Drought && grid.FieldAt(qx, qz) != GeneratedWorld.Field.None) || Sides.Any(s => grid.TrackAt(qx, qz, s.Dx, s.Dz));

    private static string? FieldGround(BiomeProfile.GroundNames g, GeneratedWorld.Field field) => field switch
    {
        GeneratedWorld.Field.WheatRipe => g.WheatRipe?.Texture,
        GeneratedWorld.Field.WheatYoung => g.WheatYoung?.Texture,
        GeneratedWorld.Field.Fallow => g.Fallow?.Texture,
        GeneratedWorld.Field.Stubble => g.Stubble?.Texture,
        GeneratedWorld.Field.Corn => g.Corn?.Texture,
        GeneratedWorld.Field.Hay => g.Hay?.Texture,
        _ => null,
    };

    private static Rect2 ExtentOf(Vector2 centre)
    {
        float side = GeneratedWorld.ChunksPerSide * GeneratedWorld.ChunkMetres;
        return new Rect2(centre.X - (side / 2f), centre.Y - (side / 2f), side, side);
    }
}
