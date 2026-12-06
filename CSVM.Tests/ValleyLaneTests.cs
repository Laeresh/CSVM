using System;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>G18: a ridge-and-valley world's routes run down its valleys and through its water gaps, below the crests and never
/// through a rail tunnel. Its coal towns are towns a strike or a ground defence can name. Its hulls keep the tile lanes.</summary>
[Trait("Tier", "Release")]
public class ValleyLaneTests
{
    private static readonly ZeppelinSite[] Borrowed =
    {
        new(new Vector3(1e5f, 0f, 1e5f), 0f, "M2Pandora", SiteCatalogue.PandoraNode, "M02"),
        new(new Vector3(-1e5f, 0f, -1e5f), 0f, "IAZep", SiteCatalogue.ClientFallbackNode, CareerDirector.HostMission),
    };

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(7)]
    public void TheRoutesFlyDownTheValleysAndThroughTheGaps(int seed)
    {
        var profile = BiomeProfile.Named("appalachia")!;
        var tiles = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "appalachia.json")), profile);
        var grid = GeneratedWorld.Solve(tiles, seed)!;
        var sites = GeneratedSites.From(grid, hulls: Borrowed);
        var probe = new Probe(grid);
        float crest = grid.RidgeLines.SelectMany(r => r.Crest).Max(p => p.Y);
        var points = sites.Routes.SelectMany(r => r.Points).ToList();

        Assert.True(sites.Routes.Count >= 8, $"seed {seed}: only {sites.Routes.Count} routes");
        Assert.All(sites.Routes, r => Assert.StartsWith("gen_valley_", r.Net, StringComparison.Ordinal));
        Assert.Equal(GeneratedSites.LegReach, sites.LegReach);
        Assert.All(points, p =>
        {
            float clear = GeneratedSites.Clear(probe, p.X, p.Z, profile.ValleyClearance, GeneratedSites.ValleyLook);
            Assert.True(p.Y >= clear - 0.01f && p.Y < crest, $"seed {seed}: {p} against its clearance {clear:0} and the highest crest {crest:0}");
        });

        // A lane is a line whose dead ends are lifted. A pass's curve and link, off the floor's own points, bend at most 30 degrees a point.
        var floor = GeneratedSites.ValleyPaths(grid).Floors.SelectMany(f => f).ToList();
        foreach (var r in sites.Routes)
        {
            for (int k = 0; k < r.Points.Count; k++)
            {
                var ends = r.Edges.Where(e => e.A == k || e.B == k).Select(e => e.A == k ? e.B : e.A).ToList();
                var p = r.Points[k];
                Assert.True(ends.Count is 1 or 2, $"seed {seed}: {r.Net} point {k} has {ends.Count} edges");
                if (ends.Count == 1)
                {
                    float clear = GeneratedSites.Clear(probe, p.X, p.Z, profile.ValleyClearance, GeneratedSites.ValleyLook);
                    Assert.True(p.Y >= clear + GeneratedSites.EndLift - 0.01f, $"seed {seed}: {r.Net} dead end {p} under {clear + GeneratedSites.EndLift:0}");
                }
                else if (r.Net.Contains("_pass_", StringComparison.Ordinal) && !floor.Any(f => f.DistanceTo(new Vector2(p.X, p.Z)) < 0.5f))
                {
                    var (a, b) = (r.Points[ends[0]], r.Points[ends[1]]);
                    float turn = Mathf.RadToDeg(MathF.Abs(new Vector2(p.X - a.X, p.Z - a.Z).AngleTo(new Vector2(b.X - p.X, b.Z - p.Z))));
                    Assert.True(turn <= 30f, $"seed {seed}: {r.Net} turns {turn:0} degrees at {p}");                }
            }
        }

        // Each water gap inside the routes' reach has a route through it.
        float inner = grid.HalfExtent - grid.BorderMetres - GeneratedWorld.ChunkMetres;
        foreach (var gap in grid.Lines!.Gaps.Where(g => MathF.Max(MathF.Abs(g.At.X - grid.Centre.X), MathF.Abs(g.At.Y - grid.Centre.Y)) < inner))
        {
            Assert.Contains(points, p => new Vector2(p.X, p.Z).DistanceTo(gap.At) < GeneratedSites.ValleyStep);
        }

        // No lane crosses a tunnel's bore, the middle of the span between its portals.
        foreach (var tunnel in grid.Lines.Rail?.Tunnels ?? Array.Empty<GeneratedRail.Span>())
        {
            var (a, b) = (new Vector2(tunnel.Start.X, tunnel.Start.Z), new Vector2(tunnel.End.X, tunnel.End.Z));
            var (c, d) = (a.Lerp(b, 0.15f), a.Lerp(b, 0.85f));
            Assert.All(sites.Routes.SelectMany(r => r.Edges.Select(e => (r.Points[e.A], r.Points[e.B]))), e => Assert.False(Crosses(new Vector2(e.Item1.X, e.Item1.Z), new Vector2(e.Item2.X, e.Item2.Z), c, d), $"seed {seed}: a lane crosses the tunnel at {e.Item1}"));
        }

        // Every coal town and lumber camp is a town; the hulls fly level over the ridges, clear of the ground within HullLook of their routes.
        Assert.Equal(grid.CoalTowns.Count + grid.Camps.Count(c => c.Kind == GeneratedCamps.Lumber), sites.Settlements.Count(s => s.Kind == GeneratedSettlements.Town));
        Assert.All(sites.Zeppelins, z => Assert.True(z.Route!.Points.All(p => p.Y >= GeneratedSites.Clear(probe, p.X, p.Z, profile.LaneClearance, GeneratedSites.HullLook) - 0.01f), $"seed {seed}: {z.Node} low"));
    }

    private static bool Crosses(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        var (r, s) = (b - a, d - c);
        float den = r.Cross(s);
        if (MathF.Abs(den) < 1e-6f)
        {
            return false;
        }

        float u = (c - a).Cross(s) / den, v = (c - a).Cross(r) / den;
        return u >= 0f && u <= 1f && v >= 0f && v <= 1f;
    }

    private sealed class Probe : IGroundProbe
    {
        private readonly GeneratedWorld.Grid _grid;

        public Probe(GeneratedWorld.Grid grid) => _grid = grid;

        public GroundSample? Sample(float x, float z) => new GroundSample(_grid.HeightAt(x, z), _grid.WaterAt(x, z));

        public bool Occupied(float x, float z, float radius) => false;
    }
}
