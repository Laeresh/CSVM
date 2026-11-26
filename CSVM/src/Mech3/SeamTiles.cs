using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace CSVM.Mech3;

/// <summary>
/// A biome's pre-built 1 km tiles, read from the file its offline tool writes
/// (<c>data/generated_tiles/desert_tiles.py</c>). Each tile holds its heights, the ground of each
/// quad and the seam name of each edge, walked +x, +z, -x, -z. Two edges meet when one's name is the
/// other's <see cref="Reverse"/>. The tool pins each seam name to one height profile, so meeting
/// tiles join without a step. Pure data, so the solver and its rules unit-test.
/// </summary>
public sealed class SeamTiles
{
    /// <summary>The shipped desert set, read through Godot so an exported build finds it in the pck.</summary>
    public const string DesertPath = "res://data/generated_tiles/desert.json";

    private SeamTiles(float cellMetres, int samples, int quads, IReadOnlyList<Tile> tiles)
    {
        CellMetres = cellMetres;
        Samples = samples;
        Quads = quads;
        Tiles = tiles;
    }

    /// <summary>A tile's side, metres.</summary>
    public float CellMetres { get; }

    /// <summary>Height samples along a tile's side, both edges included.</summary>
    public int Samples { get; }

    /// <summary>Ground quads along a tile's side.</summary>
    public int Quads { get; }

    public IReadOnlyList<Tile> Tiles { get; }

    /// <summary>Reads the shipped desert set. Null, and an error logged, when it is missing or bad.</summary>
    public static SeamTiles? LoadDesert()
    {
        if (!Godot.FileAccess.FileExists(DesertPath))
        {
            Utils.Log.Error("world", $"generated world: {DesertPath} not found");
            return null;
        }
        try
        {
            return Parse(Encoding.UTF8.GetString(Godot.FileAccess.GetFileAsBytes(DesertPath)));
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            Utils.Log.Error("world", $"generated world: {DesertPath} unreadable: {e.Message}");
            return null;
        }
    }

    /// <summary>Parses a tile file's text, no file IO and no engine call. Throws on a tile whose
    /// grids are the wrong size.</summary>
    public static SeamTiles Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        int samples = root.GetProperty("height_samples").GetInt32();
        int quads = root.GetProperty("ground_quads").GetInt32();
        var tiles = new List<Tile>();
        foreach (var t in root.GetProperty("tiles").EnumerateArray())
        {
            var edges = new string[4];
            int k = 0;
            foreach (var e in t.GetProperty("edges").EnumerateArray())
            {
                edges[k++] = e.GetString()!;
            }
            var heights = new float[samples * samples];
            int n = 0;
            foreach (var h in t.GetProperty("heights").EnumerateArray())
            {
                heights[n++] = h.GetSingle();
            }
            string ground = t.GetProperty("ground").GetString()!;
            string name = t.GetProperty("name").GetString()!;
            if (n != heights.Length || ground.Length != quads * quads || k != 4)
            {
                throw new FormatException($"tile {name}: {n} heights, {ground.Length} ground quads, {k} edges");
            }
            var g = new byte[ground.Length];
            for (int q = 0; q < g.Length; q++)
            {
                g[q] = (byte)(ground[q] - '0');
            }
            tiles.Add(new Tile(name, edges, t.GetProperty("weight").GetSingle(), heights, g));
        }
        return new SeamTiles(root.GetProperty("cell_metres").GetSingle(), samples, quads, tiles);
    }

    /// <summary>The seam name an edge shows its neighbour: the corners in the other order.</summary>
    public static string Reverse(string seam) => $"{seam[1]}{seam[0]}{seam[2..]}";

    /// <summary>Edge <paramref name="side"/> of tile <paramref name="tile"/> turned
    /// <paramref name="rotation"/> quarter turns toward +z.</summary>
    public string EdgeOf(int tile, int rotation, int side) => Tiles[tile].Edges[((side - rotation) % 4 + 4) % 4];

    /// <summary>The height at sample (<paramref name="i"/> along x, <paramref name="j"/> along z)
    /// of <paramref name="tile"/> turned <paramref name="rotation"/> quarter turns.</summary>
    public float HeightOf(int tile, int rotation, int i, int j)
    {
        Turn(Samples - 1, rotation, ref i, ref j);
        return Tiles[tile].Heights[(j * Samples) + i];
    }

    /// <summary>The ground of quad (<paramref name="a"/>, <paramref name="b"/>) of
    /// <paramref name="tile"/> turned <paramref name="rotation"/> quarter turns.</summary>
    public byte GroundOf(int tile, int rotation, int a, int b)
    {
        Turn(Quads - 1, rotation, ref a, ref b);
        return Tiles[tile].Ground[(b * Quads) + a];
    }

    // Maps an index in the turned tile back to the unturned one. A quarter turn carries (u, v) to
    // (1 - v, u), so +x becomes +z, the edge order's next side.
    private static void Turn(int last, int rotation, ref int i, ref int j)
    {
        for (int r = 0; r < ((rotation % 4) + 4) % 4; r++)
        {
            (i, j) = (j, last - i);
        }
    }

    /// <summary>One pre-built tile as the tool wrote it, unturned. <see cref="Weight"/> is how often
    /// the solver picks it relative to the others.</summary>
    public sealed record Tile(string Name, IReadOnlyList<string> Edges, float Weight, float[] Heights, byte[] Ground);
}
