using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using Godot;

namespace CSVM.Session.Career;

/// <summary>A point under a route where a ground target may go. Only x and z are known on the
/// ground; <paramref name="Altitude"/> is the route's own flying height there. The placer finds the
/// ground height and refuses water, slopes and clutter in the built world.</summary>
public readonly record struct GroundCandidate(float X, float Z, float Altitude, string Net);

/// <summary>Where a zeppelin starts in some mission of the chapter, and the net it flies. Its hull
/// node, the mission folder whose record it is and the record's authored team name name the record.
/// A generated world's site carries its own <paramref name="Route"/>, flown in place of the record's net (A20).</summary>
public readonly record struct ZeppelinSite(Vector3 Position, float YawDeg, string Net, string Node = "", string Mission = "", string? Team = null, RouteSite? Route = null);

/// <summary>A place on a generated world a mission can name (PLAN-generated-biomes B10). It has a kind, a middle and its
/// foot's radius, or an elevator's circuit's. <paramref name="Route"/> names the route circling it, if one does.</summary>
public readonly record struct LandmarkSite(string Kind, Vector3 Position, float Radius, string? Route = null);

/// <summary>A flat base pad on a generated world a strike's buildings may stand on (PLAN-generated-biomes C15). It has a size,
/// a middle on the level ground, the radius that ground is level to, and the height a flight clears it at.</summary>
public readonly record struct PadSite(GeneratedWorld.PadSize Size, Vector3 Position, float Radius, float Altitude);

/// <summary>A settlement on a generated world a strike or a ground defence can name: a grain town or a pirate base
/// (<see cref="GeneratedSettlements.Town"/>, <see cref="GeneratedSettlements.Base"/>). It has its middle on the ground, the
/// radius its models stand within, and the height a flight clears it at. A site with a landing strip offers it as
/// <paramref name="Strip"/>, its <see cref="GeneratedCamps.Strip.B"/> the end its planes take off toward.</summary>
public readonly record struct SettlementSite(string Kind, Vector3 Position, float Radius, float Altitude, GeneratedCamps.Strip? Strip = null);

/// <summary>Where a rescue's pickup can land: the site at the height a flight clears it. Its ground holds a run on the
/// heading (<see cref="Pickup.HeadingFor"/>).</summary>
public readonly record struct PickupSite(Vector3 Position, float HeadingDeg);

/// <summary>A train's run on a generated world's rail (<see cref="Train.Route"/>). It holds its tail's start and its head's end in metres
/// along the line, and where each lies on the ground.</summary>
public readonly record struct TrainRun(float From, float To, Vector3 Start, Vector3 End);

/// <summary>One patrol route the generator can fly a patrol along: a fixed net, its points and
/// its edges, and its total edge length in metres.</summary>
public sealed record RouteSite(string Net, int NetId, IReadOnlyList<Vector3> Points, IReadOnlyList<(int A, int B)> Edges, float Length)
{
    /// <summary>The mean of the route's points, which area queries measure from.</summary>
    public Vector3 Centre => Points.Aggregate(Vector3.Zero, (sum, p) => sum + p) / Points.Count;
}

/// <summary>
/// The places on one chapter world a generated sortie can use: fixed patrol nets, ground
/// candidates under them, mission spawns and zeppelin starts. It is harvested at runtime from
/// data the remake already reads, and never committed. Terrain is not judged here. Sea, land and flat ground are checked
/// when the placer puts a target into the built world.
/// </summary>
public sealed class SiteCatalogue
{
    /// <summary>Ground candidates closer than this, in metres, collapse into one.</summary>
    public const float CandidateSpacing = 400f;

    /// <summary>The Fortune Hunters' Pandora: its hull node in every world's gamez, and the node its
    /// campaign records name.</summary>
    public const string PandoraNode = "piratezep";

    /// <summary>The Pandora's trapeze hook, on its hookup crane: where a plane hangs, in every world.</summary>
    public const string TrapezeNode = "pzhookpoint";

    /// <summary>The node a zeppelin's hangar launches fighters from, the generators' <c>origin</c>.</summary>
    public const string CargoBayNode = "cargobay";

    /// <summary>Instant Action's zeppelin, authored by every world's <c>IA1</c>: the client's hull where a
    /// world has no friendly or cargo record of its own. Every zeppelin assault's target.</summary>
    public const string ClientFallbackNode = "multiplayer1zep";

    /// <summary>How near two hulls' record starts lie when they share one berth, metres. C5's M02 Arcadia and M03 cargozep2
    /// start 1.6 m apart at the terminal tower.</summary>
    public const float BerthMetres = 10f;

    // A leg is sampled this often, metres, against the lanes it must follow.
    private const float LegSample = 100f;

    private (Vector2 A, Vector2 B)[]? _lanes;

    private SiteCatalogue(IReadOnlyList<RouteSite> routes, IReadOnlyList<GroundCandidate> candidates, IReadOnlyList<SpawnPoint> spawns, IReadOnlyList<ZeppelinSite> zeppelins,
        IReadOnlyList<LandmarkSite>? landmarks = null, IReadOnlyList<PadSite>? pads = null, IReadOnlyList<SettlementSite>? settlements = null,
        IReadOnlyList<PickupSite>? pickups = null, float? legReach = null)
    {
        LegReach = legReach;
        Routes = routes;
        GroundCandidates = candidates;
        Spawns = spawns;
        Zeppelins = zeppelins;
        Landmarks = landmarks ?? Array.Empty<LandmarkSite>();
        Pads = pads ?? Array.Empty<PadSite>();
        Settlements = settlements ?? Array.Empty<SettlementSite>();
        Pickups = pickups ?? Array.Empty<PickupSite>();
        Mooring = MooringOf(zeppelins, spawns);
        Client = ClientOf(zeppelins);
        Assault = zeppelins.Where(z => z.Node.Equals(ClientFallbackNode, StringComparison.OrdinalIgnoreCase)).Cast<ZeppelinSite?>().FirstOrDefault();
        Cargo = CargoOf(zeppelins) ?? Assault;
    }

    /// <summary>The ground targets a scenario's target or asset marker may name, the generator's dumps then its flak battery. The
    /// placer stands each on ground that fits (<see cref="GroundPlacer"/>).</summary>
    public static IReadOnlyList<string> TargetIds { get; } = MissionGenerator.TargetPrefabs.Append(MissionGenerator.FlakPrefab).ToArray();

    public IReadOnlyList<RouteSite> Routes { get; }

    public IReadOnlyList<GroundCandidate> GroundCandidates { get; }

    public IReadOnlyList<SpawnPoint> Spawns { get; }

    public IReadOnlyList<ZeppelinSite> Zeppelins { get; }

    /// <summary>A generated world's landmarks, its volcano first where it has one; empty on a chapter's world.</summary>
    public IReadOnlyList<LandmarkSite> Landmarks { get; }

    /// <summary>A generated world's flat base pads, the large first; empty on a chapter's world.</summary>
    public IReadOnlyList<PadSite> Pads { get; }

    /// <summary>A generated world's towns and pirate bases, in the order the world laid them; empty on a chapter's world.</summary>
    public IReadOnlyList<SettlementSite> Settlements { get; }

    /// <summary>How far a waypoint patrol's leg may stray from the routes' lanes, metres (<see cref="Follows"/>): a valley world's,
    /// so its legs run down the valleys. Null where a leg flies straight anywhere.</summary>
    public float? LegReach { get; }

    /// <summary>A generated world's loop builder: a loop round a point, named, joined to the nearest route, or null where
    /// none joins. Null on a chapter's world (<see cref="MissionGenerator.WithLoop"/>).</summary>
    public Func<Vector3, string, RouteSite?>? Loop { get; private init; }

    /// <summary>A generated world's train route builder: a run for a contract's seed, null where its rail gives none. Null on a world
    /// with no rail (<see cref="GeneratedSites.From"/>).</summary>
    public Func<ulong, TrainRun?>? Train { get; private init; }

    /// <summary>Where a rescue's pickup can land, each screened for its run; empty where none was measured.</summary>
    public IReadOnlyList<PickupSite> Pickups { get; }

    /// <summary>Where the gang's zeppelin moors here (zeppelin-travel decision 13), one of its zeppelin
    /// records: a Pandora record first, then a friendly one, then any. Of those, the one nearest the
    /// mean of the mission starts, the first harvested on a tie. Null on a world with no record.</summary>
    public ZeppelinSite? Mooring { get; }

    /// <summary>The hull a client defence guards (phase 4 B16). It is the first harvested record authored
    /// <c>"ally"</c>, else the first cargo hull not authored <c>"enemy"</c>, else
    /// <see cref="ClientFallbackNode"/>. Never a Pandora; null on a world with none.</summary>
    public ZeppelinSite? Client { get; }

    /// <summary>The hull a zeppelin assault brings down (phase 4 B12): <see cref="ClientFallbackNode"/>,
    /// which every world's <c>IA1</c> arms with three cannons a side. Null on a world without its record.</summary>
    public ZeppelinSite? Assault { get; }

    /// <summary>The transport a cargo raid boards (phase 4 B11). It is a cargo hull authored <c>"enemy"</c>, else one not
    /// authored <c>"ally"</c>, else <see cref="Assault"/>'s hull. Among those, one not moored at a berth
    /// (<see cref="BerthMetres"/>) and then the highest record flies (G65), the first harvested on a tie.
    /// An ally's cargo hull is a client's, never a raid's.</summary>
    public ZeppelinSite? Cargo { get; }

    /// <summary>
    /// The catalogue of already-read data. A net with a trailer is dropped: its points are offsets
    /// carried around a moving target, not places. A net with fewer than two points is no route.
    /// Ground candidates are the fixed nets' points, one per <see cref="CandidateSpacing"/> cell.
    /// </summary>
    public static SiteCatalogue Build(IEnumerable<AiNet> nets, IEnumerable<SpawnPoint> spawns, IEnumerable<ZeppelinSite> zeppelins)
    {
        var routes = new List<RouteSite>();
        var candidates = new List<GroundCandidate>();
        var cells = new HashSet<(int, int)>();
        foreach (var net in nets.OrderBy(n => n.Id))
        {
            if (net.Trailer != null || net.Nodes.Count < 2)
            {
                continue;
            }

            var points = net.Nodes.Select(n => n.Position).ToList();
            float length = net.Edges
                .Where(e => e.A >= 0 && e.B >= 0 && e.A < points.Count && e.B < points.Count)
                .Sum(e => points[e.A].DistanceTo(points[e.B]));
            routes.Add(new RouteSite(net.Name, net.Id, points, net.Edges, length));
            foreach (var p in points)
            {
                var cell = ((int)MathF.Floor(p.X / CandidateSpacing), (int)MathF.Floor(p.Z / CandidateSpacing));
                if (cells.Add(cell))
                {
                    candidates.Add(new GroundCandidate(p.X, p.Z, p.Y, net.Name));
                }
            }
        }

        return new SiteCatalogue(routes, candidates, spawns.ToList(), zeppelins.ToList());
    }

    /// <summary>Harvests a chapter: its nets from <paramref name="chapter"/>, and from each named
    /// mission scope its player start and its zeppelins. A mission scope missing a file adds
    /// nothing rather than failing the catalogue.</summary>
    public static SiteCatalogue Harvest(ZrdrSet chapter, IEnumerable<(string Name, ZrdrSet Zrdr)> missions)
    {
        var spawns = new List<SpawnPoint>();
        var zeppelins = new List<ZeppelinSite>();
        foreach (var (name, mission) in missions)
        {
            if (SpawnPoints.LoadPlayerInit(mission) is { } start)
            {
                spawns.Add(start.Spawn);
            }

            try
            {
                zeppelins.AddRange(Mech3.Files.Zeppelins.Load(mission).Select(z => new ZeppelinSite(z.Position, z.YawDeg, z.Net, z.Node, name, z.Team)));
            }
            catch (IOException)
            {
                // A mission scope without a zeppelins file has none to offer.
            }
        }

        return Build(AiNets.Load(chapter), spawns, zeppelins);
    }

    /// <summary>The routes whose centre lies within <paramref name="radius"/> metres of
    /// <paramref name="centre"/> on the ground plane.</summary>
    public IEnumerable<RouteSite> RoutesNear(Vector3 centre, float radius) =>
        Routes.Where(r => Flat(r.Centre, centre) <= radius * radius);

    /// <summary>The ground candidates within <paramref name="radius"/> metres of
    /// <paramref name="centre"/> on the ground plane.</summary>
    public IEnumerable<GroundCandidate> CandidatesNear(Vector3 centre, float radius) =>
        GroundCandidates.Where(c => Flat(new Vector3(c.X, 0, c.Z), centre) <= radius * radius);

    /// <summary>This catalogue with only the ground candidates <paramref name="keep"/> accepts.</summary>
    public SiteCatalogue WithGround(Func<GroundCandidate, bool> keep) =>
        new(Routes, GroundCandidates.Where(keep).ToList(), Spawns, Zeppelins, Landmarks, Pads, Settlements, Pickups, LegReach) { Loop = Loop, Train = Train };

    /// <summary>This catalogue naming <paramref name="landmarks"/>.</summary>
    public SiteCatalogue WithLandmarks(IEnumerable<LandmarkSite> landmarks) =>
        new(Routes, GroundCandidates, Spawns, Zeppelins, landmarks.ToList(), Pads, Settlements, Pickups, LegReach) { Loop = Loop, Train = Train };

    /// <summary>This catalogue offering <paramref name="pads"/>.</summary>
    public SiteCatalogue WithPads(IEnumerable<PadSite> pads) =>
        new(Routes, GroundCandidates, Spawns, Zeppelins, Landmarks, pads.ToList(), Settlements, Pickups, LegReach) { Loop = Loop, Train = Train };

    /// <summary>This catalogue offering <paramref name="settlements"/>.</summary>
    public SiteCatalogue WithSettlements(IEnumerable<SettlementSite> settlements) =>
        new(Routes, GroundCandidates, Spawns, Zeppelins, Landmarks, Pads, settlements.ToList(), Pickups, LegReach) { Loop = Loop, Train = Train };

    /// <summary>This catalogue offering <paramref name="pickups"/>.</summary>
    public SiteCatalogue WithPickups(IEnumerable<PickupSite> pickups) =>
        new(Routes, GroundCandidates, Spawns, Zeppelins, Landmarks, Pads, Settlements, pickups.ToList(), LegReach) { Loop = Loop, Train = Train };

    /// <summary>This catalogue building each sortie's own loop with <paramref name="loop"/>.</summary>
    public SiteCatalogue WithLoop(Func<Vector3, string, RouteSite?> loop) =>
        new(Routes, GroundCandidates, Spawns, Zeppelins, Landmarks, Pads, Settlements, Pickups, LegReach) { Loop = loop, Train = Train };

    /// <summary>This catalogue building each train contract's run with <paramref name="train"/>.</summary>
    public SiteCatalogue WithTrain(Func<ulong, TrainRun?> train) =>
        new(Routes, GroundCandidates, Spawns, Zeppelins, Landmarks, Pads, Settlements, Pickups, LegReach) { Loop = Loop, Train = train };

    /// <summary>This catalogue with its waypoint legs held within <paramref name="metres"/> of its lanes.</summary>
    public SiteCatalogue WithLegReach(float metres) =>
        new(Routes, GroundCandidates, Spawns, Zeppelins, Landmarks, Pads, Settlements, Pickups, metres) { Loop = Loop, Train = Train };

    /// <summary>Whether a straight leg from <paramref name="from"/> to <paramref name="to"/> stays within <see cref="LegReach"/> of
    /// some route's lane, read every 100 m on the ground plane. Always where there is no reach.</summary>
    public bool Follows(Vector3 from, Vector3 to)
    {
        if (LegReach is not { } reach)
        {
            return true;
        }

        _lanes ??= Routes.SelectMany(r => r.Edges.Select(e => (new Vector2(r.Points[e.A].X, r.Points[e.A].Z), new Vector2(r.Points[e.B].X, r.Points[e.B].Z)))).Distinct().ToArray();
        var (a, b) = (new Vector2(from.X, from.Z), new Vector2(to.X, to.Z));
        int n = Math.Max(1, (int)MathF.Ceiling(a.DistanceTo(b) / LegSample));
        for (int k = 0; k <= n; k++)
        {
            var p = a.Lerp(b, (float)k / n);
            if (!_lanes.Any(l => Off(p, l.A, l.B) <= reach))
            {
                return false;
            }
        }

        return true;
    }

    private static ZeppelinSite? MooringOf(IReadOnlyList<ZeppelinSite> zeppelins, IReadOnlyList<SpawnPoint> spawns)
    {
        if (zeppelins.Count == 0)
        {
            return null;
        }

        var home = spawns.Count == 0 ? Vector3.Zero : spawns.Aggregate(Vector3.Zero, (sum, s) => sum + s.Position) / spawns.Count;
        return zeppelins
            .OrderBy(z => z.Node.Equals(PandoraNode, StringComparison.OrdinalIgnoreCase) ? 0 : string.Equals(z.Team, "ally", StringComparison.OrdinalIgnoreCase) ? 1 : 2)
            .ThenBy(z => Flat(z.Position, home))
            .First();
    }

    private static ZeppelinSite? ClientOf(IReadOnlyList<ZeppelinSite> zeppelins)
    {
        bool Is(ZeppelinSite z, string team) => string.Equals(z.Team, team, StringComparison.OrdinalIgnoreCase);
        var hulls = zeppelins.Where(z => !z.Node.Equals(PandoraNode, StringComparison.OrdinalIgnoreCase)).ToList();
        int Rank(ZeppelinSite z) => Is(z, "ally") ? 0
            : z.Node.Contains("cargo", StringComparison.OrdinalIgnoreCase) && !Is(z, "enemy") ? 1
            : z.Node.Equals(ClientFallbackNode, StringComparison.OrdinalIgnoreCase) ? 2 : 3;
        return hulls.Where(z => Rank(z) < 3).OrderBy(Rank).Cast<ZeppelinSite?>().FirstOrDefault();
    }

    private static ZeppelinSite? CargoOf(IReadOnlyList<ZeppelinSite> zeppelins)
    {
        bool Is(ZeppelinSite z, string team) => string.Equals(z.Team, team, StringComparison.OrdinalIgnoreCase);
        // G65: a hull starting where another hull's record also starts is moored at a berth (C5's terminal tower).
        bool Berthed(ZeppelinSite z) => zeppelins.Any(o => o.Node != z.Node && o.Position.DistanceTo(z.Position) < BerthMetres);
        var cargo = zeppelins.Where(z => z.Node.Contains("cargo", StringComparison.OrdinalIgnoreCase) && !Is(z, "ally")).ToList();
        return cargo.OrderBy(z => Is(z, "enemy") ? 0 : 1).ThenBy(Berthed).ThenByDescending(z => z.Position.Y).Cast<ZeppelinSite?>().FirstOrDefault();
    }

    private static float Flat(Vector3 a, Vector3 b) => ((a.X - b.X) * (a.X - b.X)) + ((a.Z - b.Z) * (a.Z - b.Z));

    // The distance from p to the segment a-b.
    private static float Off(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float len = ab.LengthSquared();
        return p.DistanceTo(len > 0f ? a + (ab * Math.Clamp((p - a).Dot(ab) / len, 0f, 1f)) : a);
    }
}
