using System;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using CSVM.Session.Career;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>A train's route (<see cref="Train.Route"/>) over solved grids of each biome with a rail. Engine-free; 180 solves, so
/// release tier.</summary>
[Trait("Tier", "Release")]
public class TrainRouteTests
{
    private readonly ITestOutputHelper _out;

    public TrainRouteTests(ITestOutputHelper output) => _out = output;

    /// <summary>Over seeds 1 to 60 of each biome with a rail, every route's ends are line ends at the inner square or sidings' middles.
    /// They lie at least the shortest route apart with no unbuilt span between them. Reports how many worlds get a route.</summary>
    [Fact]
    public void EveryRouteRunsBuiltTrackBetweenStops()
    {
        foreach (string biome in new[] { "appalachia", "plains", "desert" })
        {
            int railed = 0, routed = 0;
            var tiles = SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, biome + ".json")), BiomeProfile.Named(biome)!);
            for (int seed = 1; seed <= 60; seed++)
            {
                var grid = GeneratedWorld.Solve(tiles, seed)!;
                if (grid.Lines?.Rail is not { } rail)
                {
                    Assert.Null(Train.Route(grid, (ulong)seed));
                    continue;
                }
                railed++;
                float inner = grid.HalfExtent - grid.BorderMetres;
                var inside = rail.Line.Points.Where(p => Math.Max(MathF.Abs(p.At.X - grid.Centre.X), MathF.Abs(p.At.Y - grid.Centre.Y)) <= inner).ToList();
                var gaps = rail.Viaducts.Concat(rail.Tunnels).Where(s => s.Pieces == null).ToList();
                var route = Train.Route(grid, (ulong)seed);
                _out.WriteLine($"{biome} {seed}: line {rail.Line.Points[^1].Along:0} m, inside {inside[0].Along:0}-{inside[^1].Along:0}, "
                    + $"sidings {string.Join(" ", rail.Sidings.Select(s => $"{0.5f * (s.From + s.To):0}"))}, "
                    + $"unbuilt {string.Join(" ", gaps.Select(s => $"{s.From:0}-{s.To:0}"))}, route {(route is { } r ? $"{r.From:0}->{r.To:0}" : "none")}");
                if (route is not var (from, to))
                    continue;
                routed++;
                foreach (float end in new[] { from, to })
                    Assert.True(end == inside[0].Along || end == inside[^1].Along || rail.Sidings.Any(s => end == 0.5f * (s.From + s.To)), $"{biome} {seed}: {end:0} m is no stop");
                Assert.True(MathF.Abs(to - from) >= Train.ShortestRoute, $"{biome} {seed}: route {from:0} to {to:0} m is short");
                Assert.DoesNotContain(gaps, s => s.To >= Math.Min(from, to) && s.From <= Math.Max(from, to));
            }
            _out.WriteLine($"{biome}: {routed} of {railed} railed worlds get a route");
            Assert.True(routed > 0, $"no {biome} world gets a route");
        }
    }
}
