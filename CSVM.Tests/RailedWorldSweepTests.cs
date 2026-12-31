using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>Seeds 1 to 60 of the Plains, the desert and the desert's coast, each world solved once. Engine-free; 180 solves,
/// so release tier.</summary>
[Trait("Tier", "Release")]
public class OpenRouteSweepTests
{
    private readonly ITestOutputHelper _out;

    public OpenRouteSweepTests(ITestOutputHelper output) => _out = output;

    /// <summary>About two inland worlds in three lay a rail, no span is left unbuilt, and every built viaduct holds
    /// <see cref="GeneratedViaductTests"/>' rules over dry ground. Each route runs built track between stops, and the train
    /// table lists every routed world, <see cref="SetPieceWorlds"/> every world with a block. On seeds 1 to 20 every railed world holds the open route's rules.</summary>
    [Fact]
    public void EveryOpenRouteWorldHolds()
    {
        // A table row swept neither here nor in AppalachiaSweepTests would go unchecked.
        Assert.Equal(new[] { ("appalachia", false), ("plains", false), ("desert", false), ("desert", true) }, TrainWorlds.Rows);
        int viaducts = 0;
        foreach (var (biome, coast) in new[] { ("plains", false), ("desert", false), ("desert", true) })
        {
            var tiles = RailedWorlds.Tiles(biome);
            string name = $"{biome}{(coast ? " coast" : string.Empty)}";
            int railed = 0, roads = 0;
            var routed = new List<int>();
            var blocks = new List<(SetPieceKind Kind, int Seed)>();
            for (int seed = 1; seed <= 60; seed++)
            {
                var g = GeneratedWorld.Solve(tiles, seed, coast: coast)!;
                blocks.AddRange(g.SetPieces.Select(p => (p.Kind, seed)));
                roads += GeneratedPortRoadTests.AssertRoad(g, $"{name} {seed}") ? 1 : 0;
                GeneratedOpenRailTests.AssertNoSpanUnbuilt(g, $"{name} {seed}");
                if (RailedWorlds.AssertRoute(g, seed, $"{name} {seed}", _out))
                {
                    routed.Add(seed);
                }
                if (g.Lines?.Rail == null)
                {
                    continue;
                }
                railed++;
                if (g.Lines.Rail.Viaducts.Any(s => s.Pieces != null))
                {
                    GeneratedViaductTests.Check(g);
                    viaducts++;
                }
                if (seed > 20)
                {
                    continue;
                }
                GeneratedOpenRailTests.AssertGeometry(g);
                GeneratedOpenRailTests.AssertDry(g);
                GeneratedOpenRailTests.AssertPads(g);
                GeneratedOpenRailTests.AssertUnburied(g);
                GeneratedOpenRailTests.AssertWashes(g);
                GeneratedOpenRailTests.AssertViaducts(g, biome, coast);
                GeneratedOpenRailTests.AssertSidings(g);
                GeneratedOpenRailTests.AssertSites(g);
                GeneratedOpenRailTests.AssertMirrors(g);
            }
            _out.WriteLine($"{name}: {routed.Count} of {railed} railed worlds get a route, {roads} have a road from the port");
            Assert.True(!coast || roads >= 8, $"{roads} {name} worlds have a road from the port");
            Assert.True(coast || railed is >= 34 and <= 47, $"{biome}: {railed} of 60 worlds lay a rail");
            Assert.True(routed.Count > 0, $"no {name} world gets a route");
            RailedWorlds.AssertTableRow(biome, coast, routed, _out);
            SetPieceWorldsTests.AssertRows(biome, coast, blocks, _out);
        }
        Assert.True(viaducts >= 20, $"{viaducts} open-route worlds build a viaduct");
    }
}

/// <summary>The rules a railed world's release sweep holds it to, so each sweep solves a world once and asks them all of
/// it. The checks themselves are the layer test classes' helpers.</summary>
internal static class RailedWorlds
{
    /// <summary>The Appalachia seeds that take the viaduct and tunnel rules, from 1.</summary>
    internal const int ArchedSeeds = 40;

    internal static SeamTiles Tiles(string biome) =>
        SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, biome + ".json")), BiomeProfile.Named(biome)!);

    /// <summary>A train's route on the world, if any: its ends are line ends at the inner square or sidings' middles. They lie
    /// at least the shortest route apart with no unbuilt span between them. A world with no rail gives none.</summary>
    internal static bool AssertRoute(GeneratedWorld.Grid grid, int seed, string world, ITestOutputHelper output)
    {
        if (grid.Lines?.Rail is not { } rail)
        {
            Assert.Null(Train.Route(grid, (ulong)seed));
            return false;
        }
        float inner = grid.HalfExtent - grid.BorderMetres;
        var inside = rail.Line.Points.Where(p => Math.Max(MathF.Abs(p.At.X - grid.Centre.X), MathF.Abs(p.At.Y - grid.Centre.Y)) <= inner).ToList();
        var gaps = rail.Viaducts.Concat(rail.Tunnels).Where(s => s.Pieces == null).ToList();
        var route = Train.Route(grid, (ulong)seed);
        output.WriteLine($"{world}: line {rail.Line.Points[^1].Along:0} m, inside {inside[0].Along:0}-{inside[^1].Along:0}, "
            + $"sidings {string.Join(" ", rail.Sidings.Select(s => $"{0.5f * (s.From + s.To):0}"))}, "
            + $"unbuilt {string.Join(" ", gaps.Select(s => $"{s.From:0}-{s.To:0}"))}, route {(route is { } r ? $"{r.From:0}->{r.To:0}" : "none")}");
        if (route is not var (from, to))
        {
            return false;
        }
        foreach (float end in new[] { from, to })
        {
            Assert.True(end == inside[0].Along || end == inside[^1].Along || rail.Sidings.Any(s => end == 0.5f * (s.From + s.To)), $"{world}: {end:0} m is no stop");
        }
        Assert.True(MathF.Abs(to - from) >= Train.ShortestRoute, $"{world}: route {from:0} to {to:0} m is short");
        Assert.DoesNotContain(gaps, s => s.To >= Math.Min(from, to) && s.From <= Math.Max(from, to));
        return true;
    }

    /// <summary><see cref="TrainWorlds"/>' row lists exactly the <paramref name="routed"/> seeds of 1 to its
    /// <see cref="TrainWorlds.Seeds"/>. The fresh row prints as code, to paste over the table on drift.</summary>
    internal static void AssertTableRow(string biome, bool coast, IEnumerable<int> routed, ITestOutputHelper output)
    {
        var fresh = routed.Where(s => s <= TrainWorlds.Seeds).ToList();
        var listed = TrainWorlds.WorldsOf(biome).Where(w => w.Coast == coast).Select(w => w.Seed).ToList();
        output.WriteLine($"        (\"{biome}\", {(coast ? "true" : "false")}, new[] {{ {string.Join(", ", fresh)} }}),");
        Assert.True(fresh.SequenceEqual(listed), $"TrainWorlds' {biome}{(coast ? " coast" : string.Empty)} row differs from the solved worlds; paste the printed row over it");
    }

    /// <summary>Solves Appalachia's <paramref name="seed"/> and holds the rail rules every seed takes: no span unbuilt and the
    /// route's stops. Seeds to <see cref="ArchedSeeds"/> also hold the viaduct rules, both abutments off the river, and the
    /// tunnel rules on the world applied over the hand-built one. Returns whether it routes a train and builds a tunnel.</summary>
    internal static (GeneratedWorld.Grid World, bool Routed, bool Tunnel) Appalachia(int seed, ITestOutputHelper output)
    {
        var g = GeneratedWorld.Solve(Tiles("appalachia"), seed)!;
        bool tunnel = false;
        if (seed <= ArchedSeeds)
        {
            var (_, ground) = GeneratedTunnelTests.Applied(seed, solved: g);
            var rail = g.Lines!.Rail!;
            tunnel = rail.Tunnels.Any(s => s.Pieces != null);
            output.WriteLine(GeneratedTunnelTests.Check(g, ground));
            output.WriteLine(GeneratedViaductTests.Check(g));
            Assert.True(rail.Viaducts.Any(s => s.Pieces != null && GeneratedViaductTests.Carries(g, s)), $"appalachia {seed}: no viaduct stands off the river");
        }
        GeneratedOpenRailTests.AssertNoSpanUnbuilt(g, $"appalachia {seed}");
        return (g, AssertRoute(g, seed, $"appalachia {seed}", output), tunnel);
    }
}
