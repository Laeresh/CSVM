using System;
using System.IO;
using System.Linq;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>G18: a ridge-and-valley world's routes run down its valleys and through its water gaps, below the crests and never
/// through a rail tunnel. Its set pieces are landmarks with circuits, and their works and its hideouts sites a strike names. Its coal towns are towns a strike or a ground defence can name. Its hulls keep the tile lanes.</summary>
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

        // A strike on a hideout, a set piece's works and a town, a ground defence and a patrol each build a loop of their own.
        Contract Of(JobType job, int s) => new(0, job, EmployerKind.Broker, 3, 0, 0, 0, (ulong)s, "C2");
        var sorties = Enumerable.Range(1, 60).Select(s => Of(JobType.Strike, s)).Concat(Enumerable.Range(1, 3).SelectMany(s => new[] { Of(JobType.GroundDefence, s), Of(JobType.Patrol, s) }))
            .Select(c => MissionGenerator.Generate(c, sites, 1)).OfType<MissionSpec>().Select(m => MissionGenerator.WithLoop(m, sites)).ToList();
        var loops = sorties.Where(m => m.Loop != null).ToList();
        Assert.All(new[] { GeneratedSettlements.Base, GeneratedSettlements.Works, GeneratedSettlements.Town }, kind => Assert.Contains(loops, m => m.Settlement?.Kind == kind));
        Assert.Contains(loops, m => m.Job == JobType.GroundDefence);
        Assert.Contains(loops, m => m.Job == JobType.Patrol);
        Assert.All(loops, m => Assert.All(m.Enemies.Where(e => e.Wave == EnemyWave.Initial), e => Assert.Equal(MissionGenerator.LoopNet, e.Route)));

        Assert.True(sites.Routes.Count >= 8, $"seed {seed}: only {sites.Routes.Count} routes");
        var circuits = sites.Landmarks.Where(l => l.Route != null).Select(l => l.Route).Append(MissionGenerator.LoopNet).ToHashSet();
        Assert.All(sites.Routes, r => Assert.True(r.Net.StartsWith("gen_valley_", StringComparison.Ordinal) || circuits.Contains(r.Net), $"seed {seed}: {r.Net}"));
        Assert.Equal(GeneratedSites.LegReach, sites.LegReach);
        Assert.All(points.Concat(loops.SelectMany(m => m.Loop!.Points)), p =>
        {
            float clear = GeneratedSites.Clear(probe, p.X, p.Z, profile.ValleyClearance, GeneratedSites.ValleyLook);
            Assert.True(p.Y >= clear - 0.01f && p.Y < crest, $"seed {seed}: {p} against its clearance {clear:0} and the highest crest {crest:0}");
        });

        // A lane is a line whose dead ends are lifted. No route bends more than ValleyTurn at a point.
        foreach (var r in sites.Routes)
        {
            for (int k = 0; k < r.Points.Count; k++)
            {
                var ends = r.Edges.Where(e => e.A == k || e.B == k).Select(e => e.A == k ? e.B : e.A).ToList();
                var p = r.Points[k];
                // A circuit's ring meets its link, and its link the lane, at a junction of three.
                Assert.True(ends.Count is 1 or 2 || (ends.Count == 3 && circuits.Contains(r.Net)), $"seed {seed}: {r.Net} point {k} has {ends.Count} edges");
                if (ends.Count == 1)
                {
                    float clear = GeneratedSites.Clear(probe, p.X, p.Z, profile.ValleyClearance, GeneratedSites.ValleyLook);
                    Assert.True(p.Y >= clear + GeneratedSites.EndLift - 0.01f, $"seed {seed}: {r.Net} dead end {p} under {clear + GeneratedSites.EndLift:0}");
                }
                else if (ends.Count == 2)
                {
                    var (a, b) = (r.Points[ends[0]], r.Points[ends[1]]);
                    float turn = GeneratedSites.Turn(new Vector2(a.X, a.Z), new Vector2(p.X, p.Z), new Vector2(b.X, b.Z));
                    Assert.True(turn <= GeneratedSites.ValleyTurn + 0.01f, $"seed {seed}: {r.Net} turns {turn:0} degrees at {p}");
                }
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
            Assert.All(sites.Routes.Concat(loops.Select(m => m.Loop!)).SelectMany(r => r.Edges.Select(e => (r.Points[e.A], r.Points[e.B]))), e => Assert.False(Crosses(new Vector2(e.Item1.X, e.Item1.Z), new Vector2(e.Item2.X, e.Item2.Z), c, d), $"seed {seed}: a lane crosses the tunnel at {e.Item1}"));
        }

        // Each built viaduct and portal is a landmark whose circuit loops: its ring's points all join two or more.
        var rail = grid.Lines.Rail!;
        Assert.Equal(rail.Viaducts.Count(s => s.Pieces != null) + rail.Faces.Count, sites.Landmarks.Count(l => l.Kind is GeneratedSites.ViaductKind or GeneratedSites.PortalKind));
        Assert.All(sites.Landmarks, l => Assert.Contains(sites.Routes, r => r.Net == l.Route));
        Assert.Equal(rail.Viaducts.Concat(rail.Tunnels).Count(s => s.Pieces != null), sites.Settlements.Count(s => s.Kind == GeneratedSettlements.Works));

        // A route passes within reach of every hideout.
        Assert.All(sites.Settlements.Where(s => s.Kind == GeneratedSettlements.Base), s => Assert.Contains(points, p => new Vector2(p.X - s.Position.X, p.Z - s.Position.Z).Length() < GeneratedSites.HideoutReach));

        // A strike draws a hideout on some contract seeds and a set piece's works on others.
        var drawn = Enumerable.Range(1, 60).Select(s => MissionGenerator.SettlementFor(new Contract(0, JobType.Strike, EmployerKind.Broker, 3, 0, 0, 0, (ulong)s, "C2"), sites)?.Kind).ToHashSet();
        Assert.Contains(GeneratedSettlements.Works, drawn);
        Assert.Contains(GeneratedSettlements.Base, drawn);

        // Every coal town and lumber camp is a town. A hull's route flies level, clear of the ground within MooringLook of its start.
        // The built world raises it over what lies under it (CareerDirector.ClearRoutes, career-zeppelin-heights).
        Assert.Equal(grid.CoalTowns.Count + grid.Camps.Count(c => c.Kind == GeneratedCamps.Lumber), sites.Settlements.Count(s => s.Kind == GeneratedSettlements.Town));
        Assert.All(sites.Zeppelins, z => Assert.True(z.Route!.Points.All(p => MathF.Abs(p.Y - z.Position.Y) < 0.01f)
            && z.Position.Y >= GeneratedSites.Clear(probe, z.Position.X, z.Position.Z, profile.LaneClearance, GeneratedSites.MooringLook) - 0.01f, $"seed {seed}: {z.Node} low"));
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
