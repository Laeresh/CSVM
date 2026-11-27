using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Mech3;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The shipped desert tile set and the solver that lays it out
/// (<see cref="SeamTiles"/>, <see cref="TileSolver"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class TileSolverTests
{
    /// <summary>The shipped desert tiles, read from the repo.</summary>
    internal static readonly SeamTiles Desert = SeamTiles.Parse(File.ReadAllText(DesertPath));

    /// <summary>Every seam name the set uses, from either side.</summary>
    private static readonly string[] Seams = Desert.Tiles.SelectMany(t => t.Edges)
        .SelectMany(e => new[] { e, SeamTiles.Reverse(e) }).Distinct().ToArray();

    private static string DesertPath => Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "desert.json");

    /// <summary>A crossing's position flips with the walk, and reversing twice gives the name back.</summary>
    [Fact]
    public void ReverseSwapsCornersAndMirrorsTheCrossing()
    {
        Assert.Equal("HL7", SeamTiles.Reverse("LH3"));
        Assert.Equal("LLw3", SeamTiles.Reverse("LLw7"));
        Assert.Equal("HH", SeamTiles.Reverse("HH"));
        Assert.All(Seams, s => Assert.Equal(s, SeamTiles.Reverse(SeamTiles.Reverse(s))));
    }

    /// <summary>Any two turned tile cells whose seams match have the same heights along that edge, so
    /// the solver's match is a join without a step. Multi-cell tiles count each outer unit edge.</summary>
    [Fact]
    public void MatchingSeamsMeetAtOneHeight()
    {
        int per = Desert.Samples - 1;
        var units = Enumerable.Range(0, Desert.Tiles.Count)
            .SelectMany(t => Enumerable.Range(0, 4).SelectMany(r => Desert.CellsOf(t, r).Select(c => (T: t, R: r, c.Dx, c.Dz))))
            .ToList();
        var westBy = units.Where(u => Desert.EdgeOf(u.T, u.R, 2, u.Dx, u.Dz) != null)
            .ToLookup(u => Desert.EdgeOf(u.T, u.R, 2, u.Dx, u.Dz)!);
        int pairs = 0;
        foreach (var a in units)
        {
            if (Desert.EdgeOf(a.T, a.R, 0, a.Dx, a.Dz) is not { } east)
            {
                continue;
            }
            // a's +x edge against b's -x edge.
            foreach (var b in westBy[SeamTiles.Reverse(east)])
            {
                pairs++;
                for (int j = 0; j <= per; j++)
                {
                    Assert.Equal(Desert.HeightOf(a.T, a.R, (a.Dx * per) + per, (a.Dz * per) + j), Desert.HeightOf(b.T, b.R, b.Dx * per, (b.Dz * per) + j));
                }
            }
        }
        Assert.Contains(units, u => Desert.Tiles[u.T].Cells.Count > 1);
        Assert.True(pairs > 1000, $"only {pairs} matching pairs");
    }

    /// <summary>A footprint turns as one box: its cells, outer seams, heights and ground all read
    /// where a quarter turn toward +z carries them. A hand-made L of three cells.</summary>
    [Fact]
    public void TurnedFootprintsReadCorrectly()
    {
        // Height i + 10 j at sample (i, j) of a 2 x 2 box of 2-sample cells, one ground quad per cell.
        string heights = string.Join(",", Enumerable.Range(0, 25).Select(k => (k % 5) + (10 * (k / 5))));
        var set = SeamTiles.Parse("{\"cell_metres\":1024,\"height_samples\":3,\"ground_quads\":1,\"tiles\":[{\"name\":\"ell\","
            + "\"cells\":[[0,0],[1,0],[0,1]],\"edges\":[\"e0\",\"e1\",\"e2\",\"e3\",\"e4\",\"e5\",\"e6\",\"e7\"],"
            + $"\"weight\":1,\"heights\":[{heights}],\"ground\":\"0123\"}}]}}");

        // Unturned outer edges: (0, 0) -x e0, -z e1; (1, 0) +x e2, +z e3, -z e4; (0, 1) +x e5, +z e6, -x e7.
        Assert.Equal("e2", set.EdgeOf(0, 0, 0, 1, 0));
        Assert.Null(set.EdgeOf(0, 0, 2, 1, 0));
        Assert.Null(set.EdgeOf(0, 0, 0, 1, 1));

        // A quarter turn carries cell (x, z) to (1 - z, x) and side k to k + 1.
        Assert.Equal(new[] { (0, 0), (1, 0), (1, 1) }, set.CellsOf(0, 1).OrderBy(c => c).ToArray());
        Assert.Equal("e2", set.EdgeOf(0, 1, 1, 1, 1));
        Assert.Equal("e7", set.EdgeOf(0, 1, 3, 0, 0));
        Assert.Null(set.EdgeOf(0, 1, 3, 1, 1));
        Assert.Null(set.EdgeOf(0, 1, 0, 0, 1));
        Assert.Equal(0f, set.HeightOf(0, 1, 4, 0));
        Assert.Equal(4f, set.HeightOf(0, 1, 4, 4));
        Assert.Equal(40f, set.HeightOf(0, 1, 0, 0));
        Assert.Equal(0, set.GroundOf(0, 1, 1, 0));
        Assert.Equal(2, set.GroundOf(0, 1, 0, 0));

        // A half turn carries cell (0, 0)'s -x edge to cell (1, 1)'s +x.
        Assert.Equal("e0", set.EdgeOf(0, 2, 0, 1, 1));
        Assert.Equal(44f, set.HeightOf(0, 2, 0, 0));
        Assert.Equal((2, 2), set.SizeOf(0, 3));
    }

    /// <summary>Every four seams that agree at their corners name some turned tile. A cell whose
    /// neighbours are placed then always has a fit, so the solver never runs into a dead end.</summary>
    [Fact]
    public void EveryCornerPatternHasATile()
    {
        var have = new HashSet<string>();
        for (int t = 0; t < Desert.Tiles.Count; t++)
        {
            for (int r = 0; r < 4 && Desert.Tiles[t].Cells.Count == 1; r++)
            {
                have.Add(string.Join(",", Enumerable.Range(0, 4).Select(s => Desert.EdgeOf(t, r, s))));
            }
        }
        foreach (var e0 in Seams)
        {
            foreach (var e1 in Seams.Where(s => s[0] == e0[1]))
            {
                foreach (var e2 in Seams.Where(s => s[0] == e1[1]))
                {
                    foreach (var e3 in Seams.Where(s => s[0] == e2[1] && s[1] == e0[0]))
                    {
                        Assert.Contains($"{e0},{e1},{e2},{e3}", have);
                    }
                }
            }
        }
    }

    /// <summary>A solved grid matches every pair of neighbours and, at the border, the copies the
    /// map-edge continuation repeats beside it. A seed gives the same grid every time.</summary>
    [Fact]
    public void ASolveMatchesNeighboursAndTheRepeatedBorder()
    {
        const int n = 8;
        const int repeat = 2;
        var placed = TileSolver.Solve(Desert, n, 4, repeat).Cells;
        AssertLinksMatch(placed, n, repeat);
        Assert.Equal(placed, TileSolver.Solve(Desert, n, 4, repeat).Cells);
        Assert.NotEqual(placed, TileSolver.Solve(Desert, n, 5, repeat).Cells);
        Assert.True(placed.Select(p => p.Tile).Distinct().Count() > 3, "the solve used almost one tile");

        // The links cover the border: cell 0's -x edge meets the copy of cell 1 the repeat lays past it.
        Assert.Contains((1, 0, 0, 2), TileSolver.Links(n, repeat));
    }

    /// <summary>A pinned base keeps its place and turn, covers its footprint's cells with its own
    /// parts, and meets every neighbour. The same seed and pins give the same grid.</summary>
    [Fact]
    public void APinnedTileStaysWhereItWasPinned()
    {
        const int n = 16;
        const int repeat = 2;
        int tile = BaseTile();
        for (int rotation = 0; rotation < 4; rotation++)
        {
            var pins = new[] { new TileSolver.Pin(tile, rotation, 5, 7) };
            var solved = TileSolver.Solve(Desert, n, 10 + rotation, repeat, pins);
            Assert.Equal(pins, solved.Pins);
            foreach (var (dx, dz) in Desert.CellsOf(tile, rotation))
            {
                Assert.Equal(new TileSolver.Placement(tile, rotation, dx, dz), solved.Cells[((7 + dz) * n) + 5 + dx]);
            }
            Assert.Equal(4, solved.Cells.Count(p => p.Tile == tile));
            AssertLinksMatch(solved.Cells, n, repeat);
            Assert.Equal(solved.Cells, TileSolver.Solve(Desert, n, 10 + rotation, repeat, pins).Cells);
        }
    }

    /// <summary>A pin that cannot stand (in the repeated border, or on another pin) moves until the
    /// grid solves. The moved pins still meet every neighbour.</summary>
    [Fact]
    public void AnUnsolvablePinLayoutMovesItsPins()
    {
        const int n = 16;
        const int repeat = 2;
        int tile = BaseTile();
        foreach (var pins in new[]
        {
            new[] { new TileSolver.Pin(tile, 0, 0, 0) },
            new[] { new TileSolver.Pin(tile, 0, 6, 6), new TileSolver.Pin(tile, 1, 7, 7) },
        })
        {
            var solved = TileSolver.Solve(Desert, n, 3, repeat, pins);
            Assert.NotEqual(pins, solved.Pins);
            Assert.All(solved.Pins, p => Assert.InRange(p.Col, repeat, n - repeat - 2));
            Assert.All(solved.Pins, p => Assert.InRange(p.Row, repeat, n - repeat - 2));
            Assert.Equal(4 * pins.Length, solved.Cells.Count(p => p.Tile == tile));
            AssertLinksMatch(solved.Cells, n, repeat);
        }
    }

    /// <summary>A weight-0 tile is placed only where pinned. The upper mesas are laid after the fill.
    /// Every cell they leave keeps the tile the set without multi-cell tiles lays there. They show
    /// only all-mesa outer seams, and every link still matches.</summary>
    [Fact]
    public void AnUnpinnedSolveIgnoresTheBaseAndOverlaysUpperMesas()
    {
        var root = JsonNode.Parse(File.ReadAllText(DesertPath))!;
        var tiles = root["tiles"]!.AsArray();
        foreach (var t in tiles.Where(t => t!["cells"] != null).ToList())
        {
            tiles.Remove(t);
        }
        var basic = SeamTiles.Parse(root.ToJsonString());
        int overlaid = 0;
        for (int seed = 1; seed <= 8; seed++)
        {
            // By name: the coast tiles after the base move down one index in the set without it.
            var placed = TileSolver.Solve(Desert, 16, seed, 2).Cells;
            var fill = TileSolver.Solve(basic, 16, seed, 2).Cells;
            AssertLinksMatch(placed, 16, 2);
            for (int c = 0; c < placed.Length; c++)
            {
                var tile = Desert.Tiles[placed[c].Tile];
                Assert.True(tile.Weight > 0f, $"seed {seed}: {tile.Name} unpinned");
                if (tile.Cells.Count == 1)
                {
                    Assert.Equal((basic.Tiles[fill[c].Tile].Name, fill[c].Rotation), (tile.Name, placed[c].Rotation));
                    continue;
                }
                overlaid++;
                Assert.All(Enumerable.Range(0, 4), s => Assert.True(Desert.EdgeOf(placed[c].Tile, placed[c].Rotation, s, placed[c].Dx, placed[c].Dz) is null or "HH"));
            }
        }
        Assert.True(overlaid > 0, "no upper mesa over eight seeds");
    }

    /// <summary>A world without sea bars every coast tile, so it lays the grid the set without coasts lays. The
    /// tiles after the coast tiles move index, so placements compare by name and turn.</summary>
    [Fact]
    public void AWorldWithoutSeaIsTheGridItWas()
    {
        var root = JsonNode.Parse(File.ReadAllText(DesertPath))!;
        var tiles = root["tiles"]!.AsArray();
        foreach (var t in tiles.Where(t => t!["edges"]!.AsArray().Any(e => e!.GetValue<string>().Contains('S'))).ToList())
        {
            tiles.Remove(t);
        }
        var landlocked = SeamTiles.Parse(root.ToJsonString());
        Assert.True(Desert.Tiles.Count > landlocked.Tiles.Count + 100);
        for (int seed = 1; seed <= 3; seed++)
        {
            var placed = TileSolver.Solve(Desert, 16, seed, 2, null, GeneratedWorld.SeaAllowed(Desert, seed, false)).Cells;
            Assert.Equal(TileSolver.Solve(landlocked, 16, seed, 2).Cells.Select(p => (landlocked.Tiles[p.Tile].Name, p.Rotation)),
                placed.Select(p => (Desert.Tiles[p.Tile].Name, p.Rotation)));
            Assert.Equal(0, GeneratedWorld.Solve(Desert, seed)!.WaterQuads);
        }
    }

    /// <summary>A coastal solve lays open sea in the -z border strip and keeps every sea corner within the
    /// coast cells, every link matching. The coast varies: across seeds the sea reaches past the first coast row.</summary>
    [Fact]
    public void ACoastalSolveKeepsTheSeaInItsZone()
    {
        const int n = GeneratedWorld.ChunksPerSide;
        int repeat = GeneratedWorld.BorderCells, open = Desert.Tiles.Select(t => t.Name).ToList().IndexOf(GeneratedWorld.OpenSea);
        bool Sea(int tile) => Desert.Tiles[tile].Edges.Any(e => e.Contains('S'));
        int reached = 0;
        for (int seed = 1; seed <= 8; seed++)
        {
            var placed = TileSolver.Solve(Desert, n, seed, repeat, null, GeneratedWorld.SeaAllowed(Desert, seed, true)).Cells;
            AssertLinksMatch(placed, n, repeat);
            for (int c = 0; c < placed.Length; c++)
            {
                int row = c / n;
                if (row < repeat)
                    Assert.Equal(open, placed[c].Tile);
                else if (row >= repeat + GeneratedWorld.CoastCells)
                    Assert.False(Sea(placed[c].Tile), $"seed {seed}: a sea corner in row {row}");
            }
            reached = Math.Max(reached, Enumerable.Range(0, placed.Length).Where(c => Sea(placed[c].Tile)).Max(c => c / n));

            // The laid depths: in range, folded as the map edge repeats, and no column a lone inlet or headland.
            var depth = GeneratedWorld.SeaDepths(seed);
            Assert.All(depth, d => Assert.InRange(d, 0, GeneratedWorld.CoastCells - 1));
            Assert.Equal((depth[repeat], depth[n - repeat]), (depth[0], depth[n]));
            for (int i = 1; i < n; i++)
            {
                Assert.InRange(depth[i], Math.Min(depth[i - 1], depth[i + 1]), Math.Max(depth[i - 1], depth[i + 1]));
            }
        }
        Assert.True(reached > repeat, $"the sea never left the first coast row ({reached})");
    }

    // The 2 x 2 flat base, the pin these tests reason about; a strike pins the airfield (GeneratedSites.BaseTile).
    private static int BaseTile() => Desert.Tiles.Select(t => t.Name).ToList().IndexOf("base-flat");

    // Every pair of edges that meet carries matching seams, and an inner edge joins the same turned tile's next cell.
    private static void AssertLinksMatch(TileSolver.Placement[] placed, int n, int repeat)
    {
        foreach (var (a, sa, b, sb) in TileSolver.Links(n, repeat))
        {
            var (pa, pb) = (placed[a], placed[b]);
            string? ea = Desert.EdgeOf(pa.Tile, pa.Rotation, sa, pa.Dx, pa.Dz), eb = Desert.EdgeOf(pb.Tile, pb.Rotation, sb, pb.Dx, pb.Dz);
            if (ea == null || eb == null)
            {
                var (sx, sz) = SeamTiles.Step(sa);
                Assert.True(ea == null && eb == null && pa.Tile == pb.Tile && pa.Rotation == pb.Rotation && pb.Dx == pa.Dx + sx && pb.Dz == pa.Dz + sz,
                    $"cells {a} and {b}: {pa} against {pb}");
                continue;
            }
            Assert.Equal(SeamTiles.Reverse(ea), eb);
        }
    }
}
