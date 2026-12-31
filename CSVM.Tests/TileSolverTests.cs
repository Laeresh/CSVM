using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The shipped desert tile set and the solver that lays it out
/// (<see cref="SeamTiles"/>, <see cref="TileSolver"/>). Engine-free.</summary>
[Trait("Tier", "Quick")]
public class TileSolverTests
{
    /// <summary>The shipped desert tiles, read from the repo with the desert's profile.</summary>
    internal static readonly SeamTiles Desert = SeamTiles.Parse(File.ReadAllText(DesertPath), BiomeProfile.Named("desert"));

    /// <summary>The shipped island tiles, read from the repo with the islands' profile.</summary>
    internal static readonly SeamTiles Islands = SeamTiles.Parse(
        File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "islands.json")), BiomeProfile.Named("islands"));

    /// <summary>Every seam name the set uses, from either side.</summary>
    private static readonly string[] Seams = Desert.Tiles.SelectMany(t => t.Edges)
        .SelectMany(e => new[] { e, SeamTiles.Reverse(e) }).Distinct().ToArray();

    /// <summary>The shipped desert's profile, which <see cref="Desert"/> is laid with.</summary>
    internal static BiomeProfile DesertProfile => Desert.Profile!;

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
    /// coast cells, every link matching. The sea varies: across seeds it reaches past the first coast row.</summary>
    [Fact]
    public void ACoastalSolveKeepsTheSeaInItsZone()
    {
        const int n = GeneratedWorld.ChunksPerSide;
        int repeat = GeneratedWorld.BorderCells(DesertProfile), open = Desert.Tiles.Select(t => t.Name).ToList().IndexOf(GeneratedWorld.OpenSea);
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
                else if (row >= repeat + DesertProfile.Sea.CoastCells)
                    Assert.False(Sea(placed[c].Tile), $"seed {seed}: a sea corner in row {row}");
            }
            reached = Math.Max(reached, Enumerable.Range(0, placed.Length).Where(c => Sea(placed[c].Tile)).Max(c => c / n));
        }
        Assert.True(reached > repeat, $"the sea never left the first coast row ({reached})");
    }

    /// <summary>The laid sea corners fold as the map edge repeats. Nothing stands one corner wide, no cell holds two
    /// opposite corners alone, and there is no lake or island. Bays and headlands reach 3 km past each other on most maps.</summary>
    [Fact]
    public void TheSeaCornersDrawBaysWithoutNotches()
    {
        const int n = GeneratedWorld.ChunksPerSide;
        int border = GeneratedWorld.BorderCells(DesertProfile), inland = border + DesertProfile.Sea.CoastCells, deep = 0;
        for (int seed = 1; seed <= 200; seed++)
        {
            var sea = GeneratedWorld.SeaCorners(seed, DesertProfile);
            for (int r = 0; r <= n; r++)
            {
                Assert.Equal((sea[border, r], sea[n - border, r]), (sea[0, r], sea[n, r]));
                Assert.All(Enumerable.Range(0, n + 1), i => Assert.Equal(r <= border || (r < inland && sea[i, r]), sea[i, r]));
                for (int i = 1; i < n && r > border && r < inland; i++)
                {
                    Assert.False(sea[i - 1, r] != sea[i, r] && sea[i + 1, r] != sea[i, r], $"seed {seed}: corner {i},{r} one wide across x");
                    Assert.False(sea[i, r - 1] != sea[i, r] && sea[i, r + 1] != sea[i, r], $"seed {seed}: corner {i},{r} one wide across z");
                    Assert.False(sea[i, r] == sea[i + 1, r + 1] && sea[i + 1, r] == sea[i, r + 1] && sea[i, r] != sea[i + 1, r], $"seed {seed}: cell {i},{r} two opposite corners");
                }
            }
            Assert.Equal(0, Pieces(sea, true));
            Assert.Equal(0, Pieces(sea, false));
            var reach = Enumerable.Range(0, n + 1).Select(i => Enumerable.Range(0, n + 1).Last(r => sea[i, r])).ToArray();
            deep += reach.Max() - reach.Min() >= 3 ? 1 : 0;
        }
        Assert.True(deep > 100, $"only {deep} of 200 maps hold a bay or headland 3 km deep");
    }

    /// <summary>An archipelago's sea covers the border and its margin. Inside, nothing stands one corner wide, no cell holds two
    /// opposite corners alone, and there is no lake. The land share stands in two or more islands, one holding the airfield's
    /// block whole. The count may fall short where a bump finds no room, and the noise may raise one islet more.</summary>
    [Fact]
    public void TheIslandCornersLayAnArchipelago()
    {
        const int n = GeneratedWorld.ChunksPerSide;
        var p = Islands.Profile!;
        int lo = GeneratedWorld.BorderCells(p) + p.Sea.MarginCells + 1, hi = n - lo, target = (int)Math.Round(p.Sea.LandShare * (n + 1) * (n + 1));
        var (bx, bz) = GeneratedWorld.StrikeCorners;
        for (int seed = 1; seed <= 200; seed++)
        {
            var sea = GeneratedWorld.IslandCorners(seed, p);
            for (int r = 0; r <= n; r++)
            {
                for (int i = 0; i <= n; i++)
                {
                    bool inside = i >= lo && i <= hi && r >= lo && r <= hi;
                    Assert.True(inside || sea[i, r], $"seed {seed}: land at {i},{r} in the border");
                    if (!inside)
                        continue;
                    Assert.False(sea[i - 1, r] != sea[i, r] && sea[i + 1, r] != sea[i, r], $"seed {seed}: corner {i},{r} one wide across x");
                    Assert.False(sea[i, r - 1] != sea[i, r] && sea[i, r + 1] != sea[i, r], $"seed {seed}: corner {i},{r} one wide across z");
                }
            }
            for (int r = lo - 1; r <= hi; r++)
            {
                for (int i = lo - 1; i <= hi; i++)
                    Assert.False(sea[i, r] == sea[i + 1, r + 1] && sea[i + 1, r] == sea[i, r + 1] && sea[i, r] != sea[i + 1, r], $"seed {seed}: cell {i},{r} two opposite corners");
            }
            Assert.Equal(0, Pieces(sea, true));
            Assert.True(sea.Cast<bool>().Count(s => !s) >= target, $"seed {seed}: less land than its share");
            Assert.InRange(LandPieces(sea), 2, p.Sea.IslandsMax + 1);
            bool Holds(int w, int h) => Enumerable.Range(0, n + 2 - h).Any(r => Enumerable.Range(0, n + 2 - w)
                .Any(i => Enumerable.Range(r, h).All(b => Enumerable.Range(i, w).All(a => !sea[a, b]))));
            Assert.True(Holds(bx, bz) || Holds(bz, bx), $"seed {seed}: no island holds the airfield's block");
        }
    }

    /// <summary>An island world solves over its archipelago, every link matching, its border cells the open sea, with land
    /// in it.</summary>
    [Fact]
    public void AnIslandWorldSolvesItsArchipelago()
    {
        const int n = GeneratedWorld.ChunksPerSide;
        int repeat = GeneratedWorld.BorderCells(Islands.Profile!), open = Islands.Tiles.Select(t => t.Name).ToList().IndexOf(GeneratedWorld.OpenSea);
        for (int seed = 1; seed <= 8; seed++)
        {
            var placed = TileSolver.Solve(Islands, n, seed, repeat, null, GeneratedWorld.SeaAllowed(Islands, seed, false)).Cells;
            AssertLinksMatch(placed, n, repeat, Islands);
            for (int c = 0; c < placed.Length; c++)
            {
                int row = c / n, col = c % n;
                if (row < repeat || col < repeat || row >= n - repeat || col >= n - repeat)
                    Assert.Equal(open, placed[c].Tile);
            }
            Assert.Contains(placed, q => !Islands.Tiles[q.Tile].Edges.Any(e => e.Contains('S')));
        }
    }

    /// <summary>An island's land stands higher in its all-land cells than on its shore cells, the coastal plain rising inland.
    /// Every plain seam variant turns up, so no one edge repeats along every cell.</summary>
    [Fact]
    public void AnIslandsLandRisesInlandAndItsPlainEdgesVary()
    {
        var seams = new HashSet<string>();
        for (int seed = 1; seed <= 4; seed++)
        {
            var g = GeneratedWorld.Solve(Islands, seed)!;
            int per = Islands.Samples - 1;
            double[] sum = new double[2], count = new double[2];
            for (int c = 0; c < g.Placements.Count; c++)
            {
                var edges = Islands.Tiles[g.Placements[c].Tile].Edges;
                seams.UnionWith(edges.Where(e => e.StartsWith("LL", StringComparison.Ordinal)));
                int inland = edges.Any(e => e.Contains('S')) ? 0 : 1;
                for (int k = 0; k <= per * per; k += 7)
                {
                    float h = g.At(((c % GeneratedWorld.ChunksPerSide) * per) + (k % per), ((c / GeneratedWorld.ChunksPerSide) * per) + (k / per));
                    if (h > 0.5f)
                    {
                        sum[inland] += h;
                        count[inland]++;
                    }
                }
            }
            Assert.True(sum[1] / count[1] > (sum[0] / count[0]) + 40, $"seed {seed}: inland {sum[1] / count[1]:0} m, shore {sum[0] / count[0]:0} m");
        }
        Assert.Equal(new[] { "LL", "LLa", "LLb" }, seams.Order(StringComparer.Ordinal));
    }

    /// <summary>An island world's highlands meet the sea in cliffs. On every seed a highland shore has land 100 m up within
    /// 128 m of the waterline, and no steep highland quad is beach. The desert lays no highland.</summary>
    [Fact]
    public void AnIslandsHighlandsMeetTheSeaInCliffs()
    {
        for (int seed = 1; seed <= 4; seed++)
        {
            var g = GeneratedWorld.Solve(Islands, seed)!;
            float Metres(int i, float centre) => centre - g.HalfExtent + (i * g.Spacing);
            int cliffs = 0;
            for (int i = 4; i < g.Samples - 4; i += 2)
            {
                for (int j = 4; j < g.Samples - 4; j += 2)
                {
                    bool shore = g.At(i, j) > 0.5f && new[] { g.At(i + 2, j), g.At(i - 2, j), g.At(i, j + 2), g.At(i, j - 2) }.Any(h => h <= 0.5f);
                    if (!shore || g.Highland(Metres(i, g.Centre.X), Metres(j, g.Centre.Y)) <= 0f)
                        continue;
                    float top = 0f;
                    for (int k = 0; k < 25; k++)
                        top = Math.Max(top, g.At(i + (2 * (k % 5)) - 4, j + (2 * (k / 5)) - 4));
                    cliffs += top >= 100f ? 1 : 0;
                }
            }
            Assert.True(cliffs > 0, $"seed {seed}: no highland cliff");
            for (int q = 0; q < g.Quads * g.Quads; q++)
            {
                int qx = q % g.Quads, qz = q / g.Quads;
                var h = new[] { g.At(qx * 2, qz * 2), g.At((qx * 2) + 2, qz * 2), g.At(qx * 2, (qz * 2) + 2), g.At((qx * 2) + 2, (qz * 2) + 2) };
                float mx = g.Centre.X - g.HalfExtent + ((qx + 0.5f) * GeneratedWorld.MeshMetres), mz = g.Centre.Y - g.HalfExtent + ((qz + 0.5f) * GeneratedWorld.MeshMetres);
                if (h.Max() - h.Min() > g.Profile.RockSlope * GeneratedWorld.MeshMetres && g.Highland(mx, mz) > 0f)
                    Assert.NotEqual(GeneratedWorld.Ground.Beach, g.GroundAt(qx, qz));
            }
        }
        var desert = GeneratedWorld.Solve(Desert, 1, null, true)!;
        Assert.All(Enumerable.Range(0, 64), k => Assert.Equal(0f, desert.Highland(desert.Centre.X + (k * 97f) - 3000f, desert.Centre.Y + (k * 131f % 6000f) - 3000f)));
    }

    /// <summary>An island world's volcanic cones stand on land with no highland round their feet. Some seeds carry an active
    /// volcano, its landmark the vent in a rock crater below the rim, and others none. The desert lays no cone.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void AnIslandsConesStandOffHighlandsAndSomeSeedsCarryAVolcano()
    {
        var v = Islands.Profile!.Volcanoes;
        int volcanoes = 0, pads = 0;
        for (int seed = 1; seed <= 8; seed++)
        {
            var g = GeneratedWorld.Solve(Islands, seed)!;
            // A large pad (C15) may take the only land a cone fits on.
            Assert.InRange(g.Landmarks.Count, g.Pads.Any(p => p.Size == GeneratedWorld.PadSize.Large) ? 0 : 1, v.Cones);
            foreach (var l in g.Landmarks)
            {
                Assert.False(g.WaterAt(l.Position.X, l.Position.Z), $"seed {seed}: {l.Kind} at {l.Position} in the sea");
                Assert.InRange(l.Position.Y, v.Summit - v.CraterDepth - 1f, v.Summit + 1f);
                for (int k = 1; k <= 64; k++)
                {
                    float r = l.Radius * (k <= 32 ? 0.5f : 1f);
                    Assert.Equal(0f, g.Highland(l.Position.X + (r * MathF.Cos(k * MathF.PI / 16f)), l.Position.Z + (r * MathF.Sin(k * MathF.PI / 16f))));
                }
            }
            foreach (var pad in g.Landmarks.Where(l => l.Kind == GeneratedWorld.ConeKind))
            {
                // Level across 100 m by the career's placement rule, so C13 can stand a base there.
                var ring = Enumerable.Range(0, 16).Select(k => g.HeightAt(pad.Position.X + (50f * MathF.Cos(k * MathF.PI / 8f)), pad.Position.Z + (50f * MathF.Sin(k * MathF.PI / 8f)))).Append(pad.Position.Y).ToList();
                Assert.True(pad.PadRadius >= 50f && ring.Max() - ring.Min() <= 100f * MathF.Tan(CareerTunes.Default.Sortie.MaxPlacementSlopeDeg * MathF.PI / 180f), $"seed {seed}: pad rises {ring.Max() - ring.Min():0.0} m");
                pads++;
            }
            if (g.Volcano is not { } volcano)
            {
                continue;
            }
            Assert.Equal(0f, volcano.PadRadius);
            volcanoes++;
            Assert.Equal(GeneratedWorld.VolcanoKind, volcano.Kind);
            Assert.Equal(v.Summit - v.CraterDepth, volcano.Position.Y, 1f);
            Assert.True(g.RockAt(volcano.Position.X, volcano.Position.Z) && g.CraterAt(volcano.Position.X, volcano.Position.Z), $"seed {seed}: the crater is not rock");
            Assert.True(g.HeightAt(volcano.Position.X + v.CraterMetres + 16f, volcano.Position.Z) > volcano.Position.Y + 60f, $"seed {seed}: no rim");
        }
        Assert.InRange(volcanoes, 1, 7);
        Assert.True(pads > 0);
        Assert.Empty(GeneratedWorld.Solve(Desert, 1)!.Landmarks);
        Assert.Empty(GeneratedWorld.Solve(Desert, 1, null, true)!.Landmarks);
    }

    /// <summary>Some island seeds lay a reef and others none. A lagoon is a world field, never on the corners
    /// <see cref="GeneratedWorld.TidyIslands"/> settles. Every lagoon point lies under the sea and joins the map's edge through
    /// it. None lies on a highland, whose coasts are cliffs. The desert lays none.</summary>
    [Fact]
    [Trait("Tier", "Release")]
    public void SomeIslandSeedsLayAReefWhoseLagoonIsOpenSea()
    {
        int reefs = 0;
        for (int seed = 1; seed <= 8; seed++)
        {
            var g = GeneratedWorld.Solve(Islands, seed)!;
            int n = g.Quads + 1, lagoon = 0;
            float X(int a) => g.Centre.X - g.HalfExtent + (a * GeneratedWorld.MeshMetres);
            float Z(int b) => g.Centre.Y - g.HalfExtent + (b * GeneratedWorld.MeshMetres);
            // The sea's mesh vertices joined to the map's edge through 4-neighbours.
            var open = new bool[n, n];
            var todo = new Stack<(int A, int B)>(Enumerable.Range(0, n).SelectMany(k => new[] { (k, 0), (k, n - 1), (0, k), (n - 1, k) }));
            while (todo.Count > 0)
            {
                var (a, b) = todo.Pop();
                if (a < 0 || b < 0 || a >= n || b >= n || open[a, b] || g.HeightAt(X(a), Z(b)) > 0f)
                    continue;
                open[a, b] = true;
                todo.Push((a + 1, b));
                todo.Push((a - 1, b));
                todo.Push((a, b + 1));
                todo.Push((a, b - 1));
            }
            for (int b = 0; b < n; b++)
            {
                for (int a = 0; a < n; a++)
                {
                    if (!g.LagoonAt(X(a), Z(b)))
                        continue;
                    lagoon++;
                    Assert.True(open[a, b], $"seed {seed}: a lagoon point at ({X(a)}, {Z(b)}) is cut off from the open sea");
                    Assert.True(g.Highland(X(a), Z(b)) == 0f, $"seed {seed}: a lagoon on a highland at ({X(a)}, {Z(b)})");
                }
            }
            reefs += lagoon > 100 ? 1 : 0;
        }
        Assert.InRange(reefs, 1, 7);
        var desert = GeneratedWorld.Solve(Desert, 1, null, true)!;
        Assert.All(Enumerable.Range(0, 64), k => Assert.False(desert.LagoonAt(desert.Centre.X + (k * 97f) - 3000f, desert.Centre.Y + (k * 131f % 6000f) - 6000f)));
    }

    // Every pair of edges that meet carries matching seams, and an inner edge joins the same turned tile's next cell.
    internal static void AssertLinksMatch(TileSolver.Placement[] placed, int n, int repeat, SeamTiles? tiles = null)
    {
        var set = tiles ?? Desert;
        foreach (var (a, sa, b, sb) in TileSolver.Links(n, repeat))
        {
            var (pa, pb) = (placed[a], placed[b]);
            string? ea = set.EdgeOf(pa.Tile, pa.Rotation, sa, pa.Dx, pa.Dz), eb = set.EdgeOf(pb.Tile, pb.Rotation, sb, pb.Dx, pb.Dz);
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

    // How many islands: land corners joined through 4-neighbours.
    private static int LandPieces(bool[,] sea)
    {
        int n = sea.GetLength(0), count = 0;
        var seen = new bool[n, n];
        for (int k = 0; k < n * n; k++)
        {
            if (sea[k % n, k / n] || seen[k % n, k / n])
                continue;
            count++;
            var todo = new Stack<(int I, int R)>();
            todo.Push((k % n, k / n));
            while (todo.Count > 0)
            {
                var (i, r) = todo.Pop();
                if (i < 0 || r < 0 || i >= n || r >= n || seen[i, r] || sea[i, r])
                    continue;
                seen[i, r] = true;
                todo.Push((i + 1, r));
                todo.Push((i - 1, r));
                todo.Push((i, r + 1));
                todo.Push((i, r - 1));
            }
        }
        return count;
    }
    // Corners of one kind (sea or land) not joined through 4-neighbours to the open sea's row 0 or the inland's last row.
    private static int Pieces(bool[,] sea, bool kind)
    {
        int n = sea.GetLength(0), from = kind ? 0 : n - 1;
        var joined = new bool[n, n];
        var todo = new Stack<(int I, int R)>(Enumerable.Range(0, n).Select(i => (i, from)));
        while (todo.Count > 0)
        {
            var (i, r) = todo.Pop();
            if (i < 0 || r < 0 || i >= n || r >= n || joined[i, r] || sea[i, r] != kind)
                continue;
            joined[i, r] = true;
            todo.Push((i + 1, r));
            todo.Push((i - 1, r));
            todo.Push((i, r + 1));
            todo.Push((i, r - 1));
        }
        return Enumerable.Range(0, n * n).Count(k => sea[k % n, k / n] == kind && !joined[k % n, k / n]);
    }

    // The 2 x 2 flat base, the pin these tests reason about; a strike pins the airfield (GeneratedSites.BaseTile).
    private static int BaseTile() => Desert.Tiles.Select(t => t.Name).ToList().IndexOf("base-flat");
}
