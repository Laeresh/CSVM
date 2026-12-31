using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace CSVM.Mech3.Generated;

/// <summary>
/// A biome's pre-built 1 km tiles, read from the file its offline tool writes
/// (<c>data/generated_tiles/desert_tiles.py</c>). Each tile holds its heights, the ground of each
/// quad and the seam name of each edge, walked +x, +z, -x, -z. A name is the edge's corners in
/// walk order (basin <c>L</c>, mesa <c>H</c>), <c>w</c> for an arroyo, a crossing's tenths: <c>LLw7</c>.
/// Edges meet when one's name is the other's <see cref="Reverse"/>; each name is pinned to one height
/// profile, so meeting tiles join without a step. A multi-cell tile covers its footprint's box and
/// names a seam per outer unit edge (<see cref="Tile"/>), and it turns as one box.
/// </summary>
public sealed class SeamTiles
{
    private static readonly Dictionary<string, SeamTiles> Loaded = new(StringComparer.Ordinal);

    private SeamTiles(float cellMetres, int samples, int quads, IReadOnlyList<Tile> tiles, BiomeProfile? profile)
    {
        CellMetres = cellMetres;
        Samples = samples;
        Quads = quads;
        Tiles = tiles;
        Profile = profile;
    }

    /// <summary>A tile's side, metres.</summary>
    public float CellMetres { get; }

    /// <summary>Height samples along a tile's side, both edges included.</summary>
    public int Samples { get; }

    /// <summary>Ground quads along a tile's side.</summary>
    public int Quads { get; }

    public IReadOnlyList<Tile> Tiles { get; }

    /// <summary>The biome profile the set is laid with, read from beside it. Null for a set parsed without one, which
    /// <see cref="GeneratedWorld"/> does not lay.</summary>
    public BiomeProfile? Profile { get; }

    /// <summary>Reads <paramref name="biome"/>'s shipped set, <c>&lt;biome&gt;.json</c> beside its profile, through Godot so an
    /// exported build finds it in the pck. Null, and an error logged, when the biome is unknown or its set missing or bad.</summary>
    public static SeamTiles? Load(string biome)
    {
        if (BiomeProfile.Named(biome) is not { } profile)
        {
            Utils.Log.Error("world", $"generated world: no biome '{biome}', the known are {string.Join(", ", BiomeProfile.Known)}");
            return null;
        }
        string path = $"{BiomeProfile.Folder}/{profile.Biome}.json";
        // One instance per shipped set, as BiomeProfile.Named keeps its profiles, so GeneratedWorld.Solve can know it again.
        // A lab's Apply replaces the profile, and the set is read anew for it.
        lock (Loaded)
        {
            if (Loaded.TryGetValue(path, out var known) && ReferenceEquals(known.Profile, profile))
            {
                return known;
            }
        }
        var tiles = LoadFile(path, profile);
        if (tiles != null)
        {
            lock (Loaded)
            {
                Loaded[path] = tiles;
            }
        }
        return tiles;
    }

    /// <summary>Parses a tile file's text, laid with <paramref name="profile"/>, no file IO and no engine call. Throws on a
    /// tile whose grids are the wrong size.</summary>
    public static SeamTiles Parse(string json, BiomeProfile? profile = null)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        int samples = root.GetProperty("height_samples").GetInt32();
        int quads = root.GetProperty("ground_quads").GetInt32();
        var tiles = new List<Tile>();
        foreach (var t in root.GetProperty("tiles").EnumerateArray())
        {
            string name = t.GetProperty("name").GetString()!;
            var cells = t.TryGetProperty("cells", out var c)
                ? c.EnumerateArray().Select(p => (X: p[0].GetInt32(), Z: p[1].GetInt32())).ToArray()
                : new[] { (X: 0, Z: 0) };
            if (cells.Length == 0 || cells.Any(p => p.X < 0 || p.Z < 0) || cells.Distinct().Count() != cells.Length)
            {
                throw new FormatException($"tile {name}: a footprint needs distinct cells at x, z >= 0");
            }
            int width = cells.Max(p => p.X) + 1, depth = cells.Max(p => p.Z) + 1;
            var edges = t.GetProperty("edges").EnumerateArray().Select(e => e.GetString()!).ToArray();
            var heights = t.GetProperty("heights").EnumerateArray().Select(h => h.GetSingle()).ToArray();
            string ground = t.GetProperty("ground").GetString()!;

            // Each cell's four sides in walk order, a seam on an outer side and null where the footprint continues.
            var sides = new string?[width * depth * 4];
            int k = 0;
            foreach (var (x, z) in cells)
            {
                for (int side = 0; side < 4; side++)
                {
                    var (dx, dz) = Step(side);
                    if (!cells.Contains((x + dx, z + dz)))
                    {
                        sides[(((z * width) + x) * 4) + side] = k < edges.Length ? edges[k] : null;
                        k++;
                    }
                }
            }
            int per = samples - 1;
            if (heights.Length != ((width * per) + 1) * ((depth * per) + 1) || ground.Length != width * depth * quads * quads || k != edges.Length)
            {
                throw new FormatException($"tile {name}: {heights.Length} heights, {ground.Length} ground quads, {edges.Length} edges for {k} outer edges of {cells.Length} cells");
            }
            var g = new byte[ground.Length];
            for (int q = 0; q < g.Length; q++)
            {
                g[q] = (byte)(ground[q] - '0');
            }
            float cell = root.GetProperty("cell_metres").GetSingle();
            var objects = t.TryGetProperty("objects", out var o) ? o.EnumerateArray().Select(ReadObject).ToArray() : Array.Empty<TileObject>();
            if (objects.Any(b => b.X < 0f || b.Z < 0f || b.X > width * cell || b.Z > depth * cell))
            {
                throw new FormatException($"tile {name}: an object stands outside its {width} x {depth} cell box");
            }
            tiles.Add(new Tile(name, edges, t.GetProperty("weight").GetSingle(), heights, g)
            {
                Cells = cells,
                Width = width,
                Depth = depth,
                Sides = sides,
                Objects = objects,
                Paints = t.TryGetProperty("paint", out var pt) ? pt.EnumerateArray().Select(ReadPaint).ToArray() : Array.Empty<TilePaint>(),
                Paths = t.TryGetProperty("paths", out var pp)
                    ? pp.EnumerateArray().Select(l => l.EnumerateArray().Select(q => (X: q[0].GetSingle(), Z: q[1].GetSingle())).ToArray()).ToArray()
                    : Array.Empty<(float X, float Z)[]>(),
            });
        }
        return new SeamTiles(root.GetProperty("cell_metres").GetSingle(), samples, quads, tiles, profile);
    }

    /// <summary>The cell step across <paramref name="side"/>: +x, +z, -x, -z.</summary>
    public static (int Dx, int Dz) Step(int side) => (((side % 4) + 4) % 4) switch
    {
        0 => (1, 0),
        1 => (0, 1),
        2 => (-1, 0),
        _ => (0, -1),
    };

    /// <summary>The seam name an edge shows its neighbour, who walks it the other way. The corners
    /// swap, and a crossing at d tenths reads at 10 - d (<c>LH3</c> to <c>HL7</c>).</summary>
    public static string Reverse(string seam)
    {
        char last = seam[^1];
        return seam.Length > 2 && char.IsAsciiDigit(last)
            ? $"{seam[1]}{seam[0]}{seam[2..^1]}{(char)('0' + 10 - (last - '0'))}"
            : $"{seam[1]}{seam[0]}{seam[2..]}";
    }

    /// <summary>Edge <paramref name="side"/> of cell (<paramref name="dx"/>, <paramref name="dz"/>)
    /// of tile <paramref name="tile"/> turned <paramref name="rotation"/> quarter turns toward +z,
    /// the cell counted in the turned footprint's box. Null where the footprint continues across it
    /// or the cell is not in the footprint.</summary>
    public string? EdgeOf(int tile, int rotation, int side, int dx = 0, int dz = 0)
    {
        var t = Tiles[tile];
        Turn(t.Width - 1, t.Depth - 1, rotation, ref dx, ref dz);
        return dx < 0 || dz < 0 || dx >= t.Width || dz >= t.Depth ? null : t.Sides[(((dz * t.Width) + dx) * 4) + Mod4(side - rotation)];
    }

    /// <summary>The cells along x and z of <paramref name="tile"/>'s box turned
    /// <paramref name="rotation"/> quarter turns.</summary>
    public (int Width, int Depth) SizeOf(int tile, int rotation)
    {
        var t = Tiles[tile];
        return Mod4(rotation) % 2 == 0 ? (t.Width, t.Depth) : (t.Depth, t.Width);
    }

    /// <summary>The cells <paramref name="tile"/> turned <paramref name="rotation"/> quarter turns
    /// covers, counted in its turned box.</summary>
    public IEnumerable<(int Dx, int Dz)> CellsOf(int tile, int rotation)
    {
        var (width, depth) = SizeOf(tile, rotation);
        for (int dz = 0; dz < depth; dz++)
        {
            for (int dx = 0; dx < width; dx++)
            {
                int x = dx, z = dz;
                Turn(Tiles[tile].Width - 1, Tiles[tile].Depth - 1, rotation, ref x, ref z);
                if (Tiles[tile].Cells.Contains((x, z)))
                {
                    yield return (dx, dz);
                }
            }
        }
    }

    /// <summary>The height at sample (<paramref name="i"/> along x, <paramref name="j"/> along z)
    /// of <paramref name="tile"/> turned <paramref name="rotation"/> quarter turns, over its whole box.</summary>
    public float HeightOf(int tile, int rotation, int i, int j)
    {
        var t = Tiles[tile];
        int per = Samples - 1;
        Turn(t.Width * per, t.Depth * per, rotation, ref i, ref j);
        return t.Heights[(j * ((t.Width * per) + 1)) + i];
    }

    /// <summary>The ground of quad (<paramref name="a"/>, <paramref name="b"/>) of
    /// <paramref name="tile"/> turned <paramref name="rotation"/> quarter turns, over its whole box.</summary>
    public byte GroundOf(int tile, int rotation, int a, int b)
    {
        var t = Tiles[tile];
        Turn((t.Width * Quads) - 1, (t.Depth * Quads) - 1, rotation, ref a, ref b);
        return t.Ground[(b * t.Width * Quads) + a];
    }

    /// <summary>The objects of <paramref name="tile"/> turned <paramref name="rotation"/> quarter turns, placed in
    /// metres from the turned box's low corner, their headings turned with the box.</summary>
    public IEnumerable<TileObject> ObjectsOf(int tile, int rotation)
    {
        var t = Tiles[tile];
        foreach (var o in t.Objects)
        {
            var (x, z) = TurnPoint(t, CellMetres, rotation, o.X, o.Z);
            yield return o with { X = x, Z = z, Heading = (((o.Heading + (90f * Mod4(rotation))) % 360f) + 360f) % 360f };
        }
    }

    /// <summary>The path pieces of <paramref name="tile"/> turned <paramref name="rotation"/> quarter turns.
    /// Each is a polyline from a port on an outer edge to its piece's hub, in metres from the turned box's low corner.</summary>
    public IEnumerable<(float X, float Z)[]> PathsOf(int tile, int rotation)
    {
        var t = Tiles[tile];
        return t.Paths.Select(line => line.Select(p => TurnPoint(t, CellMetres, rotation, p.X, p.Z)).ToArray());
    }

    /// <summary>A point <paramref name="x"/>, <paramref name="z"/> metres from the low corner of the unturned box of <paramref name="tile"/>,
    /// in the box turned <paramref name="rotation"/> quarter turns, as <see cref="ObjectsOf"/> turns an object.</summary>
    public (float X, float Z) Turned(int tile, int rotation, float x, float z) => TurnPoint(Tiles[tile], CellMetres, rotation, x, z);

    /// <summary>A point <paramref name="x"/>, <paramref name="z"/> metres from the low corner of <paramref name="tile"/>'s box
    /// turned <paramref name="rotation"/> quarter turns, in the unturned box: the inverse of the turn <see cref="ObjectsOf"/> makes.</summary>
    public (float X, float Z) Unturn(int tile, int rotation, float x, float z)
    {
        var (w, d) = SizeOf(tile, rotation);
        float width = w * CellMetres, depth = d * CellMetres;
        for (int k = 0; k < Mod4(rotation); k++)
        {
            (x, z) = (z, width - x);
            (width, depth) = (depth, width);
        }
        return (x, z);
    }

    private static SeamTiles? LoadFile(string path, BiomeProfile profile)
    {
        if (!Godot.FileAccess.FileExists(path))
        {
            Utils.Log.Error("world", $"generated world: {path} not found");
            return null;
        }
        try
        {
            return Parse(Encoding.UTF8.GetString(Godot.FileAccess.GetFileAsBytes(path)), profile);
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            Utils.Log.Error("world", $"generated world: {path} unreadable: {e.Message}");
            return null;
        }
    }

    private static TileObject ReadObject(JsonElement o) => new(
        o.GetProperty("kind").GetString()!,
        o.GetProperty("name").GetString()!,
        o.GetProperty("x").GetSingle(),
        o.GetProperty("z").GetSingle(),
        o.TryGetProperty("heading", out var h) ? h.GetSingle() : 0f,
        o.TryGetProperty("radius", out var r) ? r.GetSingle() : TileObject.DefaultRadius,
        o.TryGetProperty("chapter", out var c) ? c.GetString() : null);

    private static TilePaint ReadPaint(JsonElement p)
    {
        var r = p.GetProperty("rect").EnumerateArray().Select(v => v.GetSingle()).ToArray();
        return new TilePaint(p.GetProperty("texture").GetString()!, r[0], r[1], r[2], r[3])
        {
            Chapter = p.TryGetProperty("chapter", out var c) ? c.GetString() : null,
            UAlongZ = p.TryGetProperty("u", out var u) && u.GetString() == "z",
            Repeat = p.TryGetProperty("repeat", out var m) ? m.GetSingle() : TilePaint.DefaultRepeat,
            Overlay = p.TryGetProperty("overlay", out var o) && o.GetBoolean(),
            Across = p.TryGetProperty("across", out var a) ? (a[0].GetSingle(), a[1].GetSingle()) : null,
        };
    }

    // A quarter turn carries (x, z) to (depth - z, x) in a box depth metres deep, then the box's sides swap.
    private static (float X, float Z) TurnPoint(Tile t, float cell, int rotation, float x, float z)
    {
        float w = t.Width * cell, d = t.Depth * cell;
        for (int k = 0; k < Mod4(rotation); k++)
        {
            (x, z) = (d - z, x);
            (w, d) = (d, w);
        }
        return (x, z);
    }

    private static int Mod4(int k) => ((k % 4) + 4) % 4;

    // Maps an index in the turned box back to the unturned one; lastI and lastJ are the unturned
    // box's last indices. A quarter turn carries (u, v) to (1 - v, u), so +x becomes +z, the next side.
    private static void Turn(int lastI, int lastJ, int rotation, ref int i, ref int j)
    {
        int r = Mod4(rotation);
        // The turned box's last index along x; each undone turn swaps the axes back.
        var (w, d) = r % 2 == 0 ? (lastI, lastJ) : (lastJ, lastI);
        for (int k = 0; k < r; k++)
        {
            (i, j) = (j, w - i);
            (w, d) = (d, w);
        }
    }

    /// <summary>One pre-built tile as the tool wrote it, unturned. Its <see cref="Weight"/> is how
    /// often the solver picks it relative to the others, and 0 places it only where pinned. Its
    /// <see cref="Edges"/> hold a seam per outer unit edge, cell by cell, sides in walk order.</summary>
    public sealed record Tile(string Name, IReadOnlyList<string> Edges, float Weight, float[] Heights, byte[] Ground)
    {
        /// <summary>The footprint, (x, z) cells from its box's low corner; one cell for a basic tile.</summary>
        public IReadOnlyList<(int X, int Z)> Cells { get; init; } = new[] { (0, 0) };

        /// <summary>The box's cells along x.</summary>
        public int Width { get; init; } = 1;

        /// <summary>The box's cells along z.</summary>
        public int Depth { get; init; } = 1;

        /// <summary>What stands on the tile, unturned; none on most tiles.</summary>
        public IReadOnlyList<TileObject> Objects { get; init; } = Array.Empty<TileObject>();

        /// <summary>The textures laid over the tile's paved quads, unturned, in the order they draw.</summary>
        public IReadOnlyList<TilePaint> Paints { get; init; } = Array.Empty<TilePaint>();

        /// <summary>The AI path pieces, unturned: polylines (x, z) from a port to a hub; none on an all-mesa tile.</summary>
        public IReadOnlyList<(float X, float Z)[]> Paths { get; init; } = Array.Empty<(float X, float Z)[]>();

        // Each box cell's four sides, (z * Width + x) * 4 + side: an outer seam, else null.
        internal string?[] Sides { get; init; } = Array.Empty<string?>();
    }

    /// <summary>One object a tile places: a chapter node by name (<see cref="NodeKind"/>), or one of our own
    /// generated models (<see cref="ModelKind"/>). It stands at (<see cref="X"/>, <see cref="Z"/>) metres from the box's low corner. It is turned
    /// <see cref="Heading"/> degrees from +x toward +z, the way a tile turns. Strike targets keep clear of the
    /// ground <see cref="Radius"/> covers. A tile stores the name only, never the game's geometry. A node comes from
    /// <see cref="Chapter"/>'s world, or the borrowed chapter's when it is null.</summary>
    public sealed record TileObject(string Kind, string Name, float X, float Z, float Heading, float Radius, string? Chapter = null)
    {
        /// <summary>The kind that copies a node of the borrowed chapter by its name.</summary>
        public const string NodeKind = "node";

        /// <summary>The kind that stands one of <see cref="GeneratedModels.Names"/>, destructible.</summary>
        public const string ModelKind = "model";

        /// <summary>The radius an object without one covers, metres.</summary>
        public const float DefaultRadius = 20f;
    }

    /// <summary>A texture laid over the paved quads inside the rectangle <see cref="X0"/>..<see cref="X1"/>,
    /// <see cref="Z0"/>..<see cref="Z1"/> (metres in the unturned box). The UVs are measured from the low corner in the
    /// tile's own frame, one repeat per <see cref="Repeat"/> metres, so the markings turn with the tile.
    /// The texture's u runs along x, or along z where <see cref="UAlongZ"/>. A tile stores the name, never the pixels.</summary>
    public sealed record TilePaint(string Texture, float X0, float Z0, float X1, float Z1)
    {
        /// <summary>Metres a repeat spans when a paint names none: one 64 m ground quad.</summary>
        public const float DefaultRepeat = 64f;

        /// <summary>The chapter whose texture archive holds <see cref="Texture"/>; the borrowed chapter's where null.</summary>
        public string? Chapter { get; init; }

        public bool UAlongZ { get; init; }

        public float Repeat { get; init; } = DefaultRepeat;

        /// <summary>Whether it draws as an overlay pass over the paint under it, as an alpha decal does.</summary>
        public bool Overlay { get; init; }

        /// <summary>The span of the texture's v the rectangle's width takes, where set; else v repeats as u does.
        /// It crops a strip texture's own sand verges, so the paving reads tarmac to its edge.</summary>
        public (float From, float To)? Across { get; init; }

        /// <summary>Whether the unturned point lies inside the rectangle.</summary>
        public bool Covers(float x, float z) => x >= X0 && x <= X1 && z >= Z0 && z <= Z1;

        /// <summary>The texture coordinate at an unturned point.</summary>
        public Godot.Vector2 Uv(float x, float z)
        {
            float along = UAlongZ ? (z - Z0) / Repeat : (x - X0) / Repeat;
            float c = UAlongZ ? x - X0 : z - Z0, width = UAlongZ ? X1 - X0 : Z1 - Z0;
            float across = Across is var (from, to) ? from + (c / width * (to - from)) : c / Repeat;
            return new Godot.Vector2(along, across);
        }
    }
}
