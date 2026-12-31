using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A <see cref="SiteCatalogue"/> filled from a generated world's solved ground, the generated
/// counterpart of <see cref="CareerDirector.HarvestSites"/>. Its patrol routes are flight lanes joined from the
/// tiles' path pieces (<see cref="Join"/>), one per <see cref="RouteCells"/> window of the solved middle.
/// Each point flies <see cref="Clear"/> of its own ground. Its ground candidates are the lane points that stand on flat, non-rock
/// ground by the placer's own <see cref="GroundPlacer.Fits"/>.
/// It has no mission starts. Its zeppelins are the borrowed chapter's records, each re-placed on a lane route of its own (A20).
/// </summary>
public static class GeneratedSites
{
    /// <summary>The side of the square window of tile cells one patrol route takes its lanes from.</summary>
    public const int RouteCells = 3;

    /// <summary>The cells between neighbouring route windows, so neighbouring routes share a cell row.</summary>
    public const int RouteStepCells = 2;

    /// <summary>The shortest lane network one route may fly, metres.</summary>
    public const float MinRouteMetres = 3000f;

    /// <summary>How far round a lane point the ground counts toward its height, metres: over half the longest leg the tool writes.</summary>
    public const float LaneLook = 160f;

    /// <summary>The steepest climb between lane points, rise per metre. A point is raised so the climb to the next starts early.</summary>
    public const float LaneGrade = 0.25f;

    /// <summary>How far a lane point wanders from its tile's path, metres, along x and z and in height.</summary>
    public const float LaneWander = 500f;

    /// <summary>The wander noise's widest lattice step, metres; two finer octaves join it.</summary>
    public const float WanderMetres = 3000f;

    /// <summary>The longest leg between lane points, metres: <see cref="Clear"/>'s look round a point bounds its legs' ground.</summary>
    public const float MaxLeg = 320f;

    /// <summary>The leg between valley lane points, metres: every other point of a valley line, whose points lie 64 m apart.</summary>
    public const float ValleyStep = 128f;

    /// <summary>How far round a valley lane point the ground counts toward its height, metres: half a <see cref="ValleyStep"/>.
    /// With the vertex <see cref="Clear"/> adds it reads 128 m, inside half the narrowest floor and half a gap's floor.</summary>
    public const float ValleyLook = 64f;

    /// <summary>How far a waypoint patrol's leg may stray from a valley world's lanes, metres. It is half the narrowest
    /// valley floor (600 m), so a leg near a lane stays over its floor.</summary>
    public const float LegReach = 300f;

    /// <summary>How far from the valley point nearest a gap a pass's lane starts its curve onto the link, metres. A right-angle
    /// curve then turns no tighter than 280 m, three times the AI's tightest turn.</summary>
    public const float PassCurve = 400f;

    /// <summary>Valley points a pass's lane runs on along the floor past its curve, about a kilometre.</summary>
    public const int PassArm = 8;

    /// <summary>Metres a valley lane's dead end is lifted: a patrol turning back there sank 80 m in the turn.</summary>
    public const float EndLift = 100f;

    /// <summary>How many of a route's leading points run along one lane: a patrol's first wave spawns on them in order.</summary>
    public const int Wave = 3;

    /// <summary>The tile a strike pins: the 3 x 2 cell airfield <c>desert_tiles.py</c> writes, its runway north of its middle.</summary>
    public const string BaseTile = "airfield";

    /// <summary>How far from a pinned base's middle its strike candidates stand, metres. The level pad
    /// <c>desert_tiles.py</c> writes reaches at least 640 m from the airfield's middle.</summary>
    public const float BaseRadius = 600f;

    /// <summary>How far round each point of a zeppelin's route its ground counts, metres. It reaches past a hull's
    /// length and the corner a slow hull cuts at a turn.</summary>
    public const float HullLook = 400f;

    /// <summary>How far round a zeppelin's start its ground counts, metres. It reaches past the hookup cone's mouth
    /// aft of the gang's moored hull, so the approach clears the mesas.</summary>
    public const float MooringLook = 1000f;

    /// <summary>The metres a ground site keeps off an open rail's earthwork (<see cref="GeneratedRail.Near"/>): a strike target's half footprint and more.</summary>
    public const float RailClear = 40f;

    /// <summary>The least distance between two zeppelins' starts, metres, so a client's hull never stands in the gang's.</summary>
    public const float HullSpacing = 3000f;

    /// <summary>The landmark kind a grain town's elevator is named by, its timber elevator's middle.</summary>
    public const string ElevatorKind = "elevator";

    /// <summary>The model a town's elevator landmark stands at: every town has one, half of them a concrete one beside it.</summary>
    public const string ElevatorModel = "elevator_timber";

    /// <summary>TUNE. The radius of the circuit round an elevator, metres. It lies past a town's 128 m half-width, so a
    /// patrol flies round the town.</summary>
    public const float ElevatorRing = 500f;

    /// <summary>The landmark kinds of a rail's built set pieces: a viaduct at its deck's middle, a tunnel at each portal's face.
    /// A sortie's own loop is built under a third kind, which names no landmark.</summary>
    public const string ViaductKind = "viaduct", PortalKind = "portal", LoopKind = "loop";

    /// <summary>The landmark kinds of a river outside a valley world. They are a road trestle, at its deck's middle, and the
    /// river's lane, at its head.</summary>
    public const string TrestleKind = "trestle", RiverKind = "river";

    /// <summary>TUNE. The reach round a trestle's middle whose bays a strike must bring down, metres: three or four of them.</summary>
    public const float TrestleSpan = 28f;

    /// <summary>TUNE. How far from a sortie's loop the lane point its link leaves may lie, metres.</summary>
    public const float LoopReach = 3000f;

    /// <summary>TUNE. The radius of the circuit round a set piece, metres. Its 20 legs of about 126 m turn 18 degrees a point.</summary>
    public const float SetPieceRing = 400f;

    /// <summary>How near a hideout a valley route passes, metres. A hideout keeps about 300 m off its floor's line, and a
    /// route's points lie a <see cref="ValleyStep"/> apart.</summary>
    public const float HideoutReach = LegReach + ValleyStep;

    /// <summary>The length of a hideout's own route along its floor, metres, past <see cref="MinRouteMetres"/>.</summary>
    public const float HideoutRoute = 3300f;

    /// <summary>How far from a set piece's span end its works stand, metres: a tunnel's vent house stands about 100 m off.</summary>
    public const float WorksReach = 150f;

    /// <summary>The sharpest turn at a valley route's point, degrees. A floor bending more is eased (<see cref="Eased"/>).</summary>
    public const float ValleyTurn = 30f;

    /// <summary>The kind a set piece's landmark and its works' site carry.</summary>
    public static string KindOf(SetPieceKind piece) => piece.ToString().ToLowerInvariant();

    /// <summary>The set piece a landmark's or a site's <paramref name="kind"/> names, or null for any other.</summary>
    public static SetPieceKind? PieceOf(string? kind) =>
        Enum.GetValues<SetPieceKind>().Where(p => KindOf(p) == kind).Select(p => (SetPieceKind?)p).FirstOrDefault();

    /// <summary>The generated <paramref name="biome"/>'s solve for <paramref name="seed"/>, the same the world build lays,
    /// with <paramref name="contract"/>'s <see cref="PinsFor"/> and a sea along -z when <paramref name="coast"/>.
    /// The contract's saved grid is laid instead where it has one. Its catalogue is <see cref="From"/>. Throws when no
    /// tile set of the biome fits, which the caller reports.</summary>
    public static GeneratedWorld.Grid Solve(string biome, int seed, Contract? contract = null, bool coast = false)
    {
        var tiles = SeamTiles.Load(biome);
        return GeneratedWorld.Solve(tiles, seed, PinsFor(contract, tiles, coast, seed), coast, contract?.Generated?.Grid)
            ?? throw new InvalidOperationException($"no {biome} tile set fits the generated world");
    }

    /// <summary><paramref name="mission"/> with its start, its enemies not taking off and its third parties raised to at least <see cref="Clear"/> over
    /// <paramref name="grid"/>'s ground. Every zeppelin is raised over its ground within <see cref="HullLook"/>. The generator's floor is an
    /// absolute height, and the desert's hills rise past it. A hunt's navy hull is re-placed off the mooring, over ground of its own.</summary>
    public static MissionSpec Lift(MissionSpec mission, GeneratedWorld.Grid grid)
    {
        ArgumentNullException.ThrowIfNull(mission);
        var probe = new GridProbe(grid);
        Vector3 Up(Vector3 p, float look = LaneLook) => new(p.X, MathF.Max(p.Y, Clear(probe, p.X, p.Z, grid.Profile.LaneClearance, look)), p.Z);
        ZeppelinSite? Hull(ZeppelinSite? z) => z is { } site ? site with { Position = Up(site.Position, HullLook) } : null;
        return mission with
        {
            PlayerStart = Up(mission.PlayerStart),
            // A plane taking off stands on its strip.
            Enemies = mission.Enemies.Select(e => e.TakeOff != null ? e : e with { Position = Up(e.Position) }).ToList(),
            ThirdParties = mission.ThirdParties.Select(e => e with { Position = Up(e.Position) }).ToList(),
            Zeppelin = Hull(mission.Zeppelin),
            Client = Hull(mission.Client),
            EnemyZeppelin = Hull(mission.EnemyZeppelin),
        };
    }

    /// <summary>The tiles a generated world pins for <paramref name="contract"/>: a strike's flat
    /// base, turned and placed inside the repeated border by draws from the contract's seed. With
    /// <paramref name="coast"/> it stands landward of the coast cells. Over an archipelago it fills the block of land
    /// <see cref="GeneratedWorld.StrikeBlock"/> holds for the <paramref name="world"/> seed, else the contract's own world seed.
    /// None for another job, a set without the base, or an archipelago with no world seed. None for a strike on a set piece,
    /// whose world the base would change. The world build and the catalogue both solve with these.</summary>
    public static IReadOnlyList<TileSolver.Pin> PinsFor(Contract? contract, SeamTiles? tiles, bool coast = false, int? world = null)
    {
        int tile = tiles?.Tiles.Select(t => t.Name).ToList().IndexOf(BaseTile) ?? -1;
        if (contract?.Job != JobType.Strike || contract.Generated?.Piece != null || tile < 0)
        {
            return Array.Empty<TileSolver.Pin>();
        }
        var dice = CareerDice.For(contract.Seed, "generated base");
        int rotation = dice.Range(0, 0, 3);
        var (width, depth) = tiles!.SizeOf(tile, rotation);
        var profile = tiles.Profile!;
        if (GeneratedWorld.LayoutOf(profile, coast) == BiomeProfile.Archipelago)
        {
            if ((world ?? contract.Generated?.Seed) is not { } seed)
            {
                return Array.Empty<TileSolver.Pin>();
            }

            // The drawn turn, or the next, whichever lies along the block.
            var block = GeneratedWorld.StrikeBlock(seed, profile);
            rotation = (width, depth) == (block.Cols, block.Rows) ? rotation : (rotation + 1) % 4;
            return new[] { new TileSolver.Pin(tile, rotation, block.Col, block.Row) };
        }
        int border = GeneratedWorld.BorderCells(profile), n = GeneratedWorld.ChunksPerSide;
        int low = coast ? border + profile.Sea.CoastCells : border;
        return new[] { new TileSolver.Pin(tile, rotation, dice.Range(1, border, n - border - width), dice.Range(2, low, n - border - depth)) };
    }

    /// <summary>The catalogue over <paramref name="grid"/>: lanes joined from its tiles' path pieces over its solved middle,
    /// inside the border strip the map edge repeats. A grid with a pinned base offers ground only on the base.
    /// <paramref name="hulls"/> are the borrowed chapter's zeppelin records, re-placed over the grid (<see cref="Build"/>).</summary>
    public static SiteCatalogue From(GeneratedWorld.Grid grid, CareerTunes? tunes = null, IEnumerable<ZeppelinSite>? hulls = null)
    {
        ArgumentNullException.ThrowIfNull(grid);
        float inner = grid.HalfExtent - grid.BorderMetres;
        var area = new Rect2(grid.Centre.X - inner, grid.Centre.Y - inner, 2f * inner, 2f * inner);
        float Wander(float x, float z, int channel) => LaneWander * Math.Clamp((grid.Noise(x, z, WanderMetres, channel) - 0.5f) / 0.15f, -1f, 1f);
        var towns = grid.Settlements.Where(s => s.Kind == GeneratedSettlements.Town).ToList();
        var elevators = towns.SelectMany(t => grid.Objects.Where(o => o.Name == ElevatorModel && t.Area.HasPoint(new Vector2(o.Position.X, o.Position.Z))).Take(1))
            .Select(o => new GeneratedWorld.Landmark(ElevatorKind, o.Position, ElevatorRing, 0f));
        // An open rail's earthwork is often too shallow to read as carved or rock, so its formation and cuttings refuse ground sites too.
        var rail = grid.Profile.Lines.RailRoute == BiomeProfile.LineTune.OpenRoute ? grid.Lines?.Rail : null;
        bool Refused(float x, float z) => grid.RockAt(x, z) || (rail?.Near(x, z, RailClear) ?? false);
        // A coal town is a town a strike or a ground defence can name, its circle the box round its buildings and heaps.
        // A hideout is a pirate base a strike names as the Plains' are, and a lumber camp a town; each circle is round its buildings.
        var settlements = grid.Settlements.Concat(grid.CoalTowns.Select(t => new GeneratedSettlements.Settlement(GeneratedSettlements.Town, t.Bounds.GetCenter(), t.Bounds, t.Up)))
            .Concat(grid.Camps.Select(c => new GeneratedSettlements.Settlement(c.Kind == GeneratedCamps.Hideout ? GeneratedSettlements.Base : GeneratedSettlements.Town,
                c.Bounds.GetCenter(), c.Bounds, c.Front))).ToList();
        var (valleys, passes) = grid.Profile.ValleyClearance > 0f && grid.ValleyLines.Count > 0 ? ValleyPaths(grid) : (null, null);
        var marks = grid.Landmarks.Concat(elevators).ToList();
        if (valleys != null && grid.Lines?.Rail is { } built)
        {
            // A valley world's built viaduct and portals are landmarks with circuits, and each one's works a strike's site.
            marks.AddRange(built.Viaducts.Where(s => s.Pieces != null).Select(s => new GeneratedWorld.Landmark(ViaductKind, (s.Start + s.End) / 2f, SetPieceRing, 0f))
                .Concat(built.Faces.Select(f => new GeneratedWorld.Landmark(PortalKind, new Vector3(f.At.X, f.Y, f.At.Y), SetPieceRing, 0f))));
            settlements.AddRange(Works(built, grid.HeightAt));
        }

        foreach (var b in grid.Trestles)
        {
            // Its middle bays, over the water, are the site a strike names; the box's half diagonal is the site's reach.
            marks.Add(new GeneratedWorld.Landmark(TrestleKind, new Vector3(b.Middle.X, b.Deck, b.Middle.Y), ElevatorRing, 0f));
            settlements.Add(new GeneratedSettlements.Settlement(GeneratedSettlements.Works, b.Middle, new Rect2(b.Middle, Vector2.Zero).Grow(TrestleSpan / MathF.Sqrt(2f)), Vector2.Zero));
        }

        // A set piece is a landmark at its works' middle. Its works are a site of its own kind, which only a job about it names.
        // A fort's guns stand among its works, so the job that names it takes them too.
        foreach (var piece in grid.SetPieces)
        {
            string kind = KindOf(piece.Kind);
            var works = grid.Objects.Where(o => o.Kind == SeamTiles.TileObject.ModelKind && piece.Box.HasPoint(new Vector2(o.Position.X, o.Position.Z))
                && (SetPieceKit.WorksOf(piece.Kind).Contains(o.Name) || (piece.Kind == SetPieceKind.Fort && GeneratedModels.RigOf(o.Name) != null))).ToList();
            var middle = piece.Box.GetCenter();
            if (works.Count > 0)
            {
                settlements.Add(WorksOf(works, kind));
                middle = settlements[^1].Centre;
            }

            marks.Add(new GeneratedWorld.Landmark(kind, new Vector3(middle.X, grid.HeightAt(middle.X, middle.Y), middle.Y), valleys != null ? SetPieceRing : ElevatorRing, 0f));
        }

        var catalogue = Build(grid.Paths, new GridProbe(grid), Refused, area, grid.Profile.LaneClearance, tunes, grid.Pinned,
            p => new Vector3(Wander(p.X, p.Y, 4), Wander(p.X, p.Y, 5), Wander(p.X, p.Y, 6)), hulls, marks, grid.Pads,
            settlements, valleys, grid.Profile.ValleyClearance, passes, valleys == null ? RiverPath(grid, area) : null);
        if (grid.Lines?.Rail != null)
        {
            catalogue = catalogue.WithTrain(seed => Train.Run(grid, seed, (tunes ?? CareerTunes.Default).TrainRunMostMinutes * 60f * Train.Speed));
        }

        var strips = grid.Camps.Where(c => c.Strip != null).ToList();
        if (strips.Count == 0)
        {
            return catalogue;
        }

        // A hideout's site offers its strip, found again by the middle Build placed it at.
        return catalogue.WithSettlements(catalogue.Settlements.Select(s => s.Kind == GeneratedSettlements.Base
            && strips.FirstOrDefault(c => new Vector2(s.Position.X, s.Position.Z).DistanceTo(c.Bounds.GetCenter()) < 1f) is { } camp
            ? s with { Strip = Departing(grid, camp.Strip!.Value) } : s));
    }

    /// <summary>The river's stretch a patrol flies down, a point every half <see cref="MaxLeg"/>. It lies in a square of four tile
    /// cells round the trestle, or round the river's point nearest the map's middle. Null on a world with no river.</summary>
    public static Vector2[]? RiverPath(GeneratedWorld.Grid grid, Rect2 area)
    {
        ArgumentNullException.ThrowIfNull(grid);
        if (grid.Lines?.River is not { } river)
        {
            return null;
        }

        var on = river.Points.Select(p => p.At).Where(area.HasPoint).ToList();
        if (on.Count == 0)
        {
            return null;
        }

        var middle = grid.Trestles.Count > 0 ? grid.Trestles[0].Middle : on.MinBy(p => p.DistanceSquaredTo(area.GetCenter()));
        const float side = (RouteCells + 1) * GeneratedWorld.ChunkMetres;
        var window = new Rect2(middle, Vector2.Zero).Grow(side / 2f);
        window.Position = window.Position.Clamp(area.Position, area.End - window.Size);
        var path = new List<Vector2>();
        foreach (var p in on.Where(window.HasPoint))
        {
            if (path.Count == 0 || path[^1].DistanceTo(p) >= MaxLeg / 2f)
            {
                path.Add(p);
            }
        }

        return Eased(path.ToArray());
    }

    /// <summary><paramref name="strip"/> turned so its <see cref="GeneratedCamps.Strip.B"/> is the end whose departure the
    /// ground rises least over. The ground is read every 50 m out to 1,300 m.</summary>
    public static GeneratedCamps.Strip Departing(GeneratedWorld.Grid grid, GeneratedCamps.Strip strip)
    {
        ArgumentNullException.ThrowIfNull(grid);
        float Rise(Vector3 end, Vector2 way) => Enumerable.Range(1, 26).Max(k => (grid.HeightAt(end.X + (way.X * k * 50f), end.Z + (way.Y * k * 50f)) - end.Y) / (k * 50f));
        return Rise(strip.A, -strip.Along) < Rise(strip.B, strip.Along) ? strip with { A = strip.B, B = strip.A } : strip;
    }

    /// <summary>A ridge-and-valley world's valley lanes: each valley line's floor, a point every <see cref="ValleyStep"/>. Each
    /// water gap adds a pass, a lane of its own. It runs a valley arm on each side and curves from it onto a link straight
    /// through the gap. A pass has no junction, so no follower turns harder than its curves.</summary>
    public static (List<Vector2[]> Floors, List<Vector2[]> Passes) ValleyPaths(GeneratedWorld.Grid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var floors = grid.ValleyLines.Select(v => v.Floor.Where((_, k) => k % 2 == 0 || k == v.Floor.Count - 1).Select(p => new Vector2(p.X, p.Z)).ToArray()).ToList();

        // Two floors meeting end to end are one line, so the easing reaches the bend where they meet.
        for (int a = 0; a < floors.Count; a++)
        {
            for (int b = a + 1; b < floors.Count; b++)
            {
                var (f, g) = (floors[a], floors[b]);
                var both = f[^1].DistanceTo(g[0]) < 0.5f ? f.Concat(g.Skip(1)) : f[^1].DistanceTo(g[^1]) < 0.5f ? f.Concat(g.Reverse().Skip(1))
                    : f[0].DistanceTo(g[^1]) < 0.5f ? g.Concat(f.Skip(1)) : f[0].DistanceTo(g[0]) < 0.5f ? g.Reverse().Concat(f.Skip(1)) : null;
                if (both != null)
                {
                    (floors[a], b) = (both.ToArray(), a);
                    floors.RemoveAt(floors.IndexOf(g));
                }
            }
        }

        floors = floors.Select(Eased).ToList();
        var passes = new List<Vector2[]>();
        if (grid.ParallelRidges is not { } field || grid.Lines is not { } lines)
        {
            return (floors, passes);
        }

        foreach (var gap in lines.Gaps)
        {
            if (Side(1f) is { } a && Side(-1f) is { } b)
            {
                passes.Add(Eased(a.Concat(b.AsEnumerable().Reverse().Skip(1)).ToArray()));
            }

            // From the arm's far end along the floor, round a curve cut across the corner, then straight to the gap.
            List<Vector2>? Side(float side)
            {
                var mouth = floors.SelectMany((f, l) => f.Select((p, i) => (l, i, p))).Where(m => side * (m.p - gap.At).Dot(field.Across) > 0f)
                    .Select(m => ((int L, int I, Vector2 P)?)m).MinBy(m => m!.Value.P.DistanceSquaredTo(gap.At));
                if (mouth is not var (l, i, p))
                {
                    return null;
                }

                var floor = floors[l];
                int d = floor.Length - 1 - i >= i ? 1 : -1;
                int bend = i;
                while (bend + d >= 0 && bend + d < floor.Length && floor[bend].DistanceTo(p) < PassCurve)
                {
                    bend += d;
                }

                int end = Math.Clamp(bend + (d * PassArm), 0, floor.Length - 1);
                var on = p + ((gap.At - p).Normalized() * MathF.Min(floor[bend].DistanceTo(p), 0.5f * p.DistanceTo(gap.At)));
                var lane = new List<Vector2>();
                for (int k = end; k != bend; k -= d)
                {
                    lane.Add(floor[k]);
                }

                // A quadratic curve with the corner as its control point, tangent to the floor and to the link.
                int n = Math.Max(1, (int)MathF.Ceiling((floor[bend].DistanceTo(p) + on.DistanceTo(p)) / ValleyStep));
                lane.AddRange(Enumerable.Range(0, n + 1).Select(k => (float)k / n).Select(s => (floor[bend] * (1f - s) * (1f - s)) + (p * 2f * s * (1f - s)) + (on * s * s)));
                lane.AddRange(Steps(on, gap.At).Skip(1));
                return lane;
            }
        }

        return (floors, passes);

        static IEnumerable<Vector2> Steps(Vector2 from, Vector2 to)
        {
            int n = Math.Max(1, (int)MathF.Ceiling(from.DistanceTo(to) / ValleyStep));
            return Enumerable.Range(0, n + 1).Select(k => from.Lerp(to, (float)k / n));
        }
    }

    /// <summary><paramref name="floor"/> with each step longer than <see cref="ValleyStep"/> split evenly, then each point turning more
    /// than <see cref="ValleyTurn"/> pulled toward its neighbours' middle until none does. The ends stay.</summary>
    public static Vector2[] Eased(Vector2[] floor)
    {
        ArgumentNullException.ThrowIfNull(floor);
        var p = new List<Vector2>(floor.Take(1));
        for (int k = 1; k < floor.Length; k++)
        {
            int n = Math.Max(1, (int)MathF.Ceiling((floor[k - 1].DistanceTo(floor[k]) / ValleyStep) - 0.01f));
            p.AddRange(Enumerable.Range(1, n).Select(j => floor[k - 1].Lerp(floor[k], (float)j / n)));
        }

        // A bound on the rounds, which a sharp bend needs a few dozen of; the release tier asserts the turn over every route.
        for (int round = 0, eased = 1; eased > 0 && round < 256; round++)
        {
            eased = 0;
            for (int k = 1; k < p.Count - 1; k++)
            {
                if (Turn(p[k - 1], p[k], p[k + 1]) > ValleyTurn)
                {
                    p[k] = (0.5f * p[k]) + (0.25f * (p[k - 1] + p[k + 1]));
                    eased++;
                }
            }
        }

        return p.ToArray();
    }

    /// <summary>The degrees a path turns at <paramref name="b"/> between the legs from <paramref name="a"/> and to <paramref name="c"/>.</summary>
    public static float Turn(Vector2 a, Vector2 b, Vector2 c) => Mathf.RadToDeg(MathF.Abs((b - a).AngleTo(c - b)));

    /// <summary>The routes over <paramref name="area"/> (x, z) joined from <paramref name="paths"/>, and the route points
    /// <paramref name="ground"/> finds flat enough for the largest strike target and <paramref name="rock"/> calls no rock. With
    /// <paramref name="bases"/>, they are points within <see cref="BaseRadius"/> of a base's middle. Each joined point moves by <paramref name="wander"/>'s (x, z)
    /// and lifts by its third value, never under its <see cref="Clear"/> at the <paramref name="clearance"/>. Of <paramref name="hulls"/>, one record per hull node keeps its name, mission and team, placed
    /// from the tile lanes and the ground alone. It names <paramref name="landmarks"/> with a route circling each, and offers <paramref name="pads"/> and
    /// <paramref name="settlements"/>' towns and pirate bases. With <paramref name="valleys"/> the routes are joined from those, unmoved, at <paramref name="valleyClearance"/>, each of <paramref name="passes"/> and the <paramref name="river"/> one more.</summary>
    public static SiteCatalogue Build(IReadOnlyList<Vector2[]> paths, IGroundProbe ground, Func<float, float, bool> rock, Rect2 area, float clearance,
        CareerTunes? tunes = null, IReadOnlyList<Rect2>? bases = null, Func<Vector2, Vector3>? wander = null, IEnumerable<ZeppelinSite>? hulls = null,
        IReadOnlyList<GeneratedWorld.Landmark>? landmarks = null, IReadOnlyList<GeneratedWorld.Pad>? pads = null,
        IReadOnlyList<GeneratedSettlements.Settlement>? settlements = null, IReadOnlyList<Vector2[]>? valleys = null, float valleyClearance = 0f,
        IReadOnlyList<Vector2[]>? passes = null, Vector2[]? river = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(rock);
        tunes ??= CareerTunes.Default;
        var (points, links) = Join(paths);
        var lift = wander == null ? new float[points.Count] : Wander(points, links, wander);
        var nets = Windows(points, links, lift, area, ground, clearance, LaneLook, "gen_lane");

        // A base's candidates ride a net of their own, one point per catalogue spacing cell, so none collapses.
        bases ??= Array.Empty<Rect2>();
        var zeppelins = hulls == null ? new List<ZeppelinSite>() : Hulls(nets, hulls, ground, bases, clearance);
        if (valleys != null)
        {
            // The hulls keep their level routes over the ridges: a valley's lanes are lines, and a hull's follower needs loops.
            var (floor, along) = Join(valleys);
            nets = Windows(floor, along, new float[floor.Count], area, ground, valleyClearance, ValleyLook, "gen_valley", EndLift);
            foreach (var pass in passes ?? Array.Empty<Vector2[]>())
            {
                var (at, on) = Join(new[] { pass });
                if (Route(at, on, new float[at.Count], area, ground, valleyClearance, ValleyLook, EndLift) is { } route)
                {
                    nets.Add(new AiNet { Id = nets.Count, Name = $"gen_valley_pass_{nets.Count}", Nodes = route.Nodes, Edges = route.Edges });
                }
            }

            // A hideout no route reaches, its floor cut off by a window that kept a longer lane, gets its floor's stretch as a route.
            foreach (var camp in (settlements ?? Array.Empty<GeneratedSettlements.Settlement>()).Where(s => s.Kind == GeneratedSettlements.Base))
            {
                if (nets.Any(n => n.Nodes.Any(p => new Vector2(p.Position.X, p.Position.Z).DistanceTo(camp.Centre) < HideoutReach)))
                {
                    continue;
                }

                var line = valleys.MinBy(f => f.Min(p => p.DistanceTo(camp.Centre)))!;
                // The stretch grows both ways along the floor inside the area until it is HideoutRoute long.
                int i = Array.IndexOf(line, line.MinBy(p => p.DistanceTo(camp.Centre))), lo = i, hi = i;
                for (float length = 0f; length < HideoutRoute;)
                {
                    bool down = lo > 0 && area.HasPoint(line[lo - 1]), up = hi < line.Length - 1 && area.HasPoint(line[hi + 1]);
                    if (!down && !up)
                    {
                        break;
                    }

                    length += down && (!up || i - lo <= hi - i) ? line[lo].DistanceTo(line[--lo]) : line[hi].DistanceTo(line[++hi]);
                }

                var (at, on) = Join(new[] { line[lo..(hi + 1)] });
                if (Route(at, on, new float[at.Count], area, ground, valleyClearance, ValleyLook, EndLift) is { } route)
                {
                    nets.Add(new AiNet { Id = nets.Count, Name = $"gen_valley_base_{nets.Count}", Nodes = route.Nodes, Edges = route.Edges });
                }
            }
        }

        int lanes = nets.Count;
        const float spacing = SiteCatalogue.CandidateSpacing;
        foreach (var site in bases)
        {
            var middle = site.GetCenter();
            var at = new List<AiNetNode>();
            for (float z = (MathF.Floor((middle.Y - BaseRadius) / spacing) + 0.5f) * spacing; z <= middle.Y + BaseRadius; z += spacing)
            {
                for (float x = (MathF.Floor((middle.X - BaseRadius) / spacing) + 0.5f) * spacing; x <= middle.X + BaseRadius; x += spacing)
                {
                    if (new Vector2(x, z).DistanceTo(middle) <= BaseRadius)
                    {
                        at.Add(new AiNetNode(new Vector3(x, Clear(ground, x, z, clearance), z), Array.Empty<float>()));
                    }
                }
            }
            nets.Add(new AiNet { Id = nets.Count, Name = $"gen_base_{nets.Count - lanes}", Nodes = at, Edges = new List<(int, int)>() });
        }

        // After the hulls and the bases, so their places and names stand as on a world without landmarks.
        var named = new List<LandmarkSite>();
        foreach (var mark in landmarks ?? Array.Empty<GeneratedWorld.Landmark>())
        {
            // Several towns each name an elevator, and a world may have several portals, so those circuits are numbered; the one volcano's is not.
            string name = mark.Kind is ElevatorKind or PortalKind ? $"gen_{mark.Kind}_{named.Count(n => n.Kind == mark.Kind)}" : "gen_" + mark.Kind;
            bool piece = PieceOf(mark.Kind) != null;
            var circuit = lanes == 0 ? null
                : mark.Kind is GeneratedWorld.VolcanoKind or ElevatorKind or TrestleKind || (piece && valleys == null) ? Circuit(nets.Take(lanes).ToList(), mark, ground, clearance, nets.Count, name)
                : (piece || mark.Kind is ViaductKind or PortalKind) && valleys != null ? Circuit(nets.Take(lanes).ToList(), mark, ground, valleyClearance, nets.Count, name, valley: true)
                : null;
            if (circuit != null)
            {
                nets.Add(circuit);
            }

            named.Add(new LandmarkSite(mark.Kind, mark.Position, mark.Radius, circuit?.Name));
        }

        if (river != null)
        {
            var (at, on) = Join(new[] { river });
            if (Route(at, on, new float[at.Count], area, ground, clearance, LaneLook, EndLift) is { } lane)
            {
                nets.Add(new AiNet { Id = nets.Count, Name = "gen_" + RiverKind, Nodes = lane.Nodes, Edges = lane.Edges });
                named.Add(new LandmarkSite(RiverKind, new Vector3(river[0].X, ground.Sample(river[0].X, river[0].Y)?.Height ?? 0f, river[0].Y), 0f, "gen_" + RiverKind));
            }
        }

        // A landmark's pad (96 m on the islands) holds a few buildings. A caldera's floor is crater rock, which the ground
        // rule below refuses, so it is offered from its pad radius alone.
        PadSite Offer(GeneratedWorld.PadSize size, float x, float z, float radius) =>
            new(size, new Vector3(x, ground.Sample(x, z)?.Height ?? 0f, z), radius, Clear(ground, x, z, clearance));
        var offered = (pads ?? Array.Empty<GeneratedWorld.Pad>()).Select(p => Offer(p.Size, p.Position.X, p.Position.Z, p.Radius))
            .Concat(bases.Select(b => Offer(GeneratedWorld.PadSize.Large, b.GetCenter().X, b.GetCenter().Y, BaseRadius)))
            .Concat((landmarks ?? Array.Empty<GeneratedWorld.Landmark>()).Where(l => l.PadRadius > 0f)
                .Select(l => Offer(GeneratedWorld.PadSize.Small, l.Position.X, l.Position.Z, l.PadRadius)))
            .ToList();

        // A settlement's models stand within its claimed square, so its circle is the square's half diagonal.
        var towns = (settlements ?? Array.Empty<GeneratedSettlements.Settlement>())
            .Where(s => s.Kind is GeneratedSettlements.Town or GeneratedSettlements.Base or GeneratedSettlements.Works || PieceOf(s.Kind) != null)
            .Select(s => new SettlementSite(s.Kind, new Vector3(s.Centre.X, ground.Sample(s.Centre.X, s.Centre.Y)?.Height ?? 0f, s.Centre.Y),
                s.Area.Size.Length() / 2f, Clear(ground, s.Centre.X, s.Centre.Y, clearance)));

        float footprint = MissionGenerator.TargetPrefabs.Max(p => GroundPlacer.Footprint(p, tunes));
        bool OnBase(GroundCandidate c) => bases.Count == 0 || bases.Any(b => new Vector2(c.X, c.Z).DistanceTo(b.GetCenter()) <= BaseRadius);
        var catalogue = SiteCatalogue.Build(nets, Array.Empty<SpawnPoint>(), zeppelins)
            .WithGround(c => OnBase(c) && !rock(c.X, c.Z) && GroundPlacer.Fits(c.X, c.Z, footprint, ground, tunes) != null)
            .WithLandmarks(named)
            .WithPads(offered)
            .WithSettlements(towns)
            // A rescue lands on a pad whose ground holds a pickup's run.
            .WithPickups(offered.Select(p => Pickup.HeadingFor(p.Position, ground, tunes) is { } heading
                ? new PickupSite(p.Position with { Y = p.Altitude }, heading) : (PickupSite?)null).OfType<PickupSite>());

        // A sortie's own loop is built as a set piece's circuit is, round its target and joined to the nearest lane.
        var joined = nets.Take(lanes).ToList();
        float height = valleys != null ? valleyClearance : clearance;
        int id = nets.Count;
        // A loop that would fly higher than every lane, over a ridge from the nearest valley, is not built.
        float top = joined.Count == 0 ? 0f : joined.Max(n => n.Nodes.Max(p => p.Position.Y));
        RouteSite? Loop(Vector3 at, string name) => joined.Count == 0 ? null : SiteCatalogue.Build(
            new[] { Circuit(joined, new GeneratedWorld.Landmark(LoopKind, at, SetPieceRing, 0f), ground, height, id, name, valley: true, lowLink: true) },
            Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>()).Routes[0] is { } loop && loop.Points.Max(p => p.Y) <= top ? loop : null;
        catalogue = catalogue.WithLoop(Loop);
        return valleys == null ? catalogue : catalogue.WithLegReach(LegReach);
    }

    /// <summary>The path pieces joined into one network, with a point per distinct position to half a metre.
    /// So two tiles' pieces meet at their shared port, and spokes sharing a tail share its points.</summary>
    public static (List<Vector2> Points, List<HashSet<int>> Links) Join(IEnumerable<Vector2[]> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var points = new List<Vector2>();
        var links = new List<HashSet<int>>();
        var ids = new Dictionary<(int, int), int>();
        foreach (var line in paths)
        {
            int last = -1;
            foreach (var p in line)
            {
                var key = ((int)MathF.Round(p.X * 2f), (int)MathF.Round(p.Y * 2f));
                if (!ids.TryGetValue(key, out int id))
                {
                    ids[key] = id = points.Count;
                    points.Add(p);
                    links.Add(new HashSet<int>());
                }
                if (last >= 0 && last != id)
                {
                    links[last].Add(id);
                    links[id].Add(last);
                }
                last = id;
            }
        }
        return (points, links);
    }

    /// <summary>The height a lane flies at over (x, z): <paramref name="clearance"/>, the biome's lane clearance, over the highest
    /// ground, or sea level. The ground is read at the chunk mesh's 64 m vertices within <paramref name="look"/> and one more, which bound any leg's ground.</summary>
    public static float Clear(IGroundProbe ground, float x, float z, float clearance, float look = LaneLook)
    {
        ArgumentNullException.ThrowIfNull(ground);
        const float vertex = GeneratedWorld.MeshMetres;
        float top = 0f;
        for (float vz = MathF.Floor((z - look) / vertex) * vertex; vz <= z + look + vertex; vz += vertex)
        {
            for (float vx = MathF.Floor((x - look) / vertex) * vertex; vx <= x + look + vertex; vx += vertex)
            {
                top = MathF.Max(top, ground.Sample(vx, vz)?.Height ?? 0f);
            }
        }
        return top + clearance;
    }

    // Each borrowed record, one per hull node, re-placed on a lane route of loops alone, the lowest-lying first. Its route
    // flies level at the record's own height, or higher to clear the ground within MooringLook of its start. A hull moored
    // there is approached over it. A route near a pinned base, or a start within HullSpacing of one
    // already placed, is passed over.
    private static List<ZeppelinSite> Hulls(List<AiNet> lanes, IEnumerable<ZeppelinSite> borrowed, IGroundProbe ground, IReadOnlyList<Rect2> bases, float clearance)
    {
        bool NearBase(Vector3 p) => bases.Any(b => new Vector2(Math.Clamp(p.X, b.Position.X, b.End.X), Math.Clamp(p.Z, b.Position.Y, b.End.Y)).DistanceTo(new Vector2(p.X, p.Z)) < HullLook);
        var open = new List<(AiNet Net, int Start, float Level)>();
        foreach (var net in lanes)
        {
            // A dead end would turn a flying hull about, off the lane its height was cleared over.
            if (Enumerable.Range(0, net.Nodes.Count).Any(i => net.Edges.Count(e => e.A == i || e.B == i) < 2) || net.Nodes.Any(n => NearBase(n.Position)))
            {
                continue;
            }
            var clear = net.Nodes.Select(n => Clear(ground, n.Position.X, n.Position.Z, clearance, HullLook)).ToList();
            open.Add((net, clear.IndexOf(clear.Min()), clear.Max()));
        }

        var placed = new List<ZeppelinSite>();
        foreach (var hull in borrowed.DistinctBy(z => z.Node.ToUpperInvariant()))
        {
            foreach (var (net, start, _) in open.OrderBy(o => o.Level))
            {
                var at = net.Nodes[start].Position;
                if (placed.Any(z => new Vector2(z.Position.X - at.X, z.Position.Z - at.Z).Length() < HullSpacing))
                {
                    continue;
                }
                // The career's one height rule raises a flown route in the built world (KeelClearance.Rise).
                float y = MathF.Max(Clear(ground, at.X, at.Z, clearance, MooringLook), hull.Position.Y);
                var (a, b) = net.Edges.First(e => e.A == start || e.B == start);
                var points = net.Nodes.Select(n => n.Position with { Y = y }).ToList();
                float length = net.Edges.Sum(e => points[e.A].DistanceTo(points[e.B]));
                string name = "gen_zep" + net.Name["gen_lane".Length..];
                placed.Add(hull with
                {
                    Position = at with { Y = y },
                    YawDeg = MissionGenerator.HeadingTo(at, net.Nodes[a == start ? b : a].Position),
                    Net = name,
                    Route = new RouteSite(name, net.Id, points, net.Edges, length),
                });
                break;
            }
        }
        return placed;
    }

    // The lane route passing nearest the ring, joined to a ring round the landmark's foot, so a patrol on it flies past.
    // Ring and link legs stay within MaxLeg and each point clears its own ground, as a lane's do. The lane's points lead.
    // A valley circuit's legs keep to ValleyStep at the valley look and are graded as a lane's. Its ring, round
    // the landmark or over it, is the one whose highest point flies lowest. So it keeps off the ridges where it can.
    private static AiNet Circuit(List<AiNet> lanes, GeneratedWorld.Landmark mark, IGroundProbe ground, float clearance, int id, string name, bool valley = false, bool lowLink = false)
    {
        var middle = new Vector2(mark.Position.X, mark.Position.Z);
        float look = valley ? ValleyLook : LaneLook, step = valley ? ValleyStep : MaxLeg, radius = mark.Radius;
        int Count(float r) => Math.Max(8, (int)MathF.Ceiling(Mathf.Tau * r / step));
        if (valley)
        {
            // Rings of the full and three quarters radius, round the foot or passing over it on eight sides.
            var foot = middle;
            float Top(Vector2 c, float r) => Enumerable.Range(0, Count(r)).Max(k => Clear(ground, c.X + (r * MathF.Sin(Mathf.Tau * k / Count(r))), c.Y + (r * MathF.Cos(Mathf.Tau * k / Count(r))), clearance, look));
            (middle, radius) = new[] { radius, 0.75f * radius }.SelectMany(r => Enumerable.Range(-1, 9)
                .Select(j => (j < 0 ? foot : foot + (new Vector2(MathF.Sin(Mathf.Tau * j / 8), MathF.Cos(Mathf.Tau * j / 8)) * r), r))).MinBy(c => Top(c.Item1, c.r));
        }

        int count = Count(radius); float Flat(Vector3 p) => new Vector2(p.X, p.Z).DistanceTo(middle);
        var lane = lanes.MinBy(n => n.Nodes.Min(p => Flat(p.Position)))!;
        int? pick = null;
        if (lowLink)
        {
            // A sortie's loop links from the lane point within LoopReach whose link flies lowest. So the link keeps off the spurs.
            float Over(Vector2 a)
            {
                var b = middle + ((a - middle).Normalized() * radius);
                int n = Math.Max(1, (int)MathF.Ceiling(a.DistanceTo(b) / step));
                return Enumerable.Range(0, n + 1).Select(k => a.Lerp(b, (float)k / n)).Max(q => Clear(ground, q.X, q.Y, clearance, look));
            }

            var best = lanes.SelectMany(n => Enumerable.Range(0, n.Nodes.Count).Where(i => n.Edges.Count(e => e.A == i || e.B == i) > 1 && Flat(n.Nodes[i].Position) < LoopReach)
                .Select(i => (Net: n, Node: i, At: new Vector2(n.Nodes[i].Position.X, n.Nodes[i].Position.Z))))
                .Select(c => (c.Net, c.Node, Top: Over(c.At), Length: c.At.DistanceTo(middle))).OrderBy(c => c.Top).ThenBy(c => c.Length).FirstOrDefault();
            if (best.Net != null)
            {
                (lane, pick) = (best.Net, best.Node);
            }
        }

        var nodes = new List<AiNetNode>(lane.Nodes);
        var edges = new List<(int A, int B)>(lane.Edges);
        AiNetNode At(Vector2 p) => new(new Vector3(p.X, Clear(ground, p.X, p.Y, clearance, look), p.Y), Array.Empty<float>());
        int first = nodes.Count;
        for (int k = 0; k < count; k++)
        {
            float a = Mathf.Tau * k / count;
            nodes.Add(At(middle + (new Vector2(MathF.Sin(a), MathF.Cos(a)) * radius)));
            edges.Add((first + k, first + ((k + 1) % count)));
        }

        // A valley lane's link leaves a point the lane runs through, so no dead end turns onto it.
        int from = pick ?? Enumerable.Range(0, first).Where(i => !valley || edges.Count(e => e.A == i || e.B == i) > 1).MinBy(i => Flat(nodes[i].Position));
        int to = Enumerable.Range(first, count).MinBy(i => nodes[i].Position.DistanceTo(nodes[from].Position));
        var a0 = new Vector2(nodes[from].Position.X, nodes[from].Position.Z);
        var b0 = new Vector2(nodes[to].Position.X, nodes[to].Position.Z);
        int legs = Math.Max(1, (int)MathF.Ceiling(a0.DistanceTo(b0) / step)), last = from;
        for (int k = 1; k < legs; k++)
        {
            nodes.Add(At(a0.Lerp(b0, (float)k / legs)));
            edges.Add((last, nodes.Count - 1));
            last = nodes.Count - 1;
        }

        edges.Add((last, to));
        if (valley)
        {
            var height = nodes.Select(n => n.Position.Y).ToArray();
            Grade(height, edges, k => new Vector2(nodes[k].Position.X, nodes[k].Position.Z));
            nodes = nodes.Select((n, k) => n with { Position = n.Position with { Y = height[k] } }).ToList();

            // The ring's points lead, so a patrol's first wave starts on the ring and flies round the landmark.
            var order = Enumerable.Range(first, count).Concat(Enumerable.Range(0, first)).Concat(Enumerable.Range(first + count, nodes.Count - first - count)).ToList();
            var at = new int[nodes.Count];
            for (int k = 0; k < order.Count; k++)
            {
                at[order[k]] = k;
            }

            nodes = order.Select(k => nodes[k]).ToList();
            edges = edges.Select(e => (at[e.A], at[e.B])).ToList();
        }

        return new AiNet { Id = id, Name = name, Nodes = nodes, Edges = edges };
    }

    // Raises points so no climb along an edge is steeper than LaneGrade, the run read between the points' (x, z).
    private static void Grade(float[] height, IReadOnlyList<(int A, int B)> edges, Func<int, Vector2> at)
    {
        for (bool raised = true; raised;)
        {
            raised = false;
            foreach (var (a, b) in edges)
            {
                float run = at(a).DistanceTo(at(b)) * LaneGrade;
                if (height[a] < height[b] - run - 0.01f || height[b] < height[a] - run - 0.01f)
                {
                    (height[a], height[b]) = (MathF.Max(height[a], height[b] - run), MathF.Max(height[b], height[a] - run));
                    raised = true;
                }
            }
        }
    }

    // Each built span's works as a site a strike names: the destructible pieces within WorksReach of its ends.
    private static IEnumerable<GeneratedSettlements.Settlement> Works(GeneratedRail rail, Func<float, float, float> ground)
    {
        var works = rail.ViaductModels(ground).Concat(rail.TunnelModels(ground)).Where(o => !GeneratedModels.Stands(o.Name)).ToList();
        foreach (var s in rail.Viaducts.Concat(rail.Tunnels).Where(s => s.Pieces != null))
        {
            var near = works.Where(o => new[] { s.Start, s.End }.Any(e => new Vector2(o.Position.X - e.X, o.Position.Z - e.Z).Length() < WorksReach)).ToList();
            if (near.Count > 0)
            {
                yield return WorksOf(near, GeneratedSettlements.Works);
            }
        }
    }

    // A site of a kind over its works, its area the box round their reach.
    private static GeneratedSettlements.Settlement WorksOf(IEnumerable<GeneratedWorld.PlacedObject> works, string kind)
    {
        var box = works.Select(o => new Rect2(o.Position.X, o.Position.Z, 0f, 0f).Grow(o.Radius)).Aggregate((a, b) => a.Merge(b));
        return new GeneratedSettlements.Settlement(kind, box.GetCenter(), box, Vector2.Zero);
    }

    // Moves every point by the wander at its own position, so welded ports stay one point, and returns each point's
    // lift. A leg the move stretches past MaxLeg is split at its unmoved middle first, so Clear still bounds its ground.
    private static float[] Wander(List<Vector2> points, List<HashSet<int>> links, Func<Vector2, Vector3> wander)
    {
        var home = new List<Vector2>(points);
        Vector2 Moved(Vector2 p)
        {
            var w = wander(p);
            return p + new Vector2(w.X, w.Y);
        }

        var todo = new Stack<(int A, int B)>(Enumerable.Range(0, links.Count).SelectMany(a => links[a].Where(b => b > a).Select(b => (a, b))));
        while (todo.Count > 0)
        {
            var (a, b) = todo.Pop();
            if (Moved(home[a]).DistanceTo(Moved(home[b])) <= MaxLeg)
            {
                continue;
            }
            int m = home.Count;
            home.Add((home[a] + home[b]) / 2f);
            links.Add(new HashSet<int> { a, b });
            links[a].Remove(b);
            links[b].Remove(a);
            links[a].Add(m);
            links[b].Add(m);
            todo.Push((a, m));
            todo.Push((m, b));
        }

        points.Clear();
        points.AddRange(home.Select(Moved));
        return home.Select(p => wander(p).Z).ToArray();
    }

    // A route per RouteCells window of the area, each window RouteStepCells on from the last, named by its place.
    private static List<AiNet> Windows(List<Vector2> points, List<HashSet<int>> links, float[] lift, Rect2 area, IGroundProbe ground, float clearance, float look, string name,
        float endLift = 0f)
    {
        var nets = new List<AiNet>();
        float window = RouteCells * GeneratedWorld.ChunkMetres, step = RouteStepCells * GeneratedWorld.ChunkMetres;
        for (int bz = 0; (bz * step) + window <= area.Size.Y + 1f; bz++)
        {
            for (int bx = 0; (bx * step) + window <= area.Size.X + 1f; bx++)
            {
                var box = new Rect2(area.Position.X + (bx * step), area.Position.Y + (bz * step), window, window);
                if (Route(points, links, lift, box, ground, clearance, look, endLift) is { } route)
                {
                    nets.Add(new AiNet { Id = nets.Count, Name = $"{name}_{bx}_{bz}", Nodes = route.Nodes, Edges = route.Edges });
                }
            }
        }

        return nets;
    }

    // One route over a window: the longest connected part of the lanes inside it, its dead ends pruned when the loops
    // left are long enough. Its points run junctions first, nearest the middle first, then Lead walks the leading ones along a lane.
    private static (List<AiNetNode> Nodes, List<(int A, int B)> Edges)? Route(List<Vector2> points, List<HashSet<int>> links, float[] lift, Rect2 box, IGroundProbe ground,
        float clearance, float look, float endLift = 0f)
    {
        bool Inside(int i) => points[i].X > box.Position.X && points[i].X < box.End.X && points[i].Y > box.Position.Y && points[i].Y < box.End.Y;
        float Length(HashSet<int> set) => set.Sum(i => links[i].Where(n => n > i && set.Contains(n)).Sum(n => points[i].DistanceTo(points[n])));
        var seen = new HashSet<int>();
        HashSet<int>? best = null;
        float bestLength = 0f;
        for (int start = 0; start < points.Count; start++)
        {
            if (!Inside(start) || !seen.Add(start))
            {
                continue;
            }
            var part = new HashSet<int> { start };
            var todo = new Stack<int>(part);
            while (todo.Count > 0)
            {
                foreach (int n in links[todo.Pop()].Where(n => Inside(n) && seen.Add(n)))
                {
                    part.Add(n);
                    todo.Push(n);
                }
            }
            float length = Length(part);
            if (length > bestLength)
            {
                (best, bestLength) = (part, length);
            }
        }
        if (best == null || bestLength < MinRouteMetres)
        {
            return null;
        }

        var core = new HashSet<int>(best);
        while (core.FirstOrDefault(i => links[i].Count(core.Contains) < 2, -1) is int end and >= 0)
        {
            core.Remove(end);
        }
        var keep = Length(core) >= MinRouteMetres ? core : best;
        var middle = box.GetCenter();
        var order = Lead(keep.OrderBy(i => links[i].Count(keep.Contains) == 2 ? 1 : 0).ThenBy(i => points[i].DistanceSquaredTo(middle)).ToList(), links);
        var index = order.Select((p, k) => (p, k)).ToDictionary(e => e.p, e => e.k);
        var edges = order.SelectMany(i => links[i].Where(n => keep.Contains(n) && index[n] > index[i]).Select(n => (index[i], index[n]))).ToList();

        // Each point clears its own ground, plus its wander's lift when upward. Then it is raised so no climb to a
        // neighbour is steeper than LaneGrade.
        var height = order.Select((i, k) => Clear(ground, points[i].X, points[i].Y, clearance, look) + MathF.Max(lift[i], 0f)
            + (edges.Count(e => e.Item1 == k || e.Item2 == k) == 1 ? endLift : 0f)).ToArray();
        Grade(height, edges, k => points[order[k]]);
        return (order.Select((i, k) => new AiNetNode(new Vector3(points[i].X, height[k], points[i].Y), Array.Empty<float>())).ToList(), edges);
    }

    // The order with its first points walked along one lane from its first junction, as a chapter net's nodes run.
    // So the first wave spawns as a group on one leg.
    private static List<int> Lead(List<int> order, List<HashSet<int>> links)
    {
        var keep = order.ToHashSet();
        var lead = new List<int> { order[0] };
        while (lead.Count < Wave && links[lead[^1]].Where(n => keep.Contains(n) && !lead.Contains(n)).DefaultIfEmpty(-1).Min() is int next and >= 0)
        {
            lead.Add(next);
        }

        return lead.Concat(order.Except(lead)).ToList();
    }

    // The solved grid as the placer reads ground: its sea quads are water. A footprint meeting paving, a
    // designed block or the ground a tile object covers is occupied.
    private sealed class GridProbe : IGroundProbe
    {
        private readonly GeneratedWorld.Grid _grid;

        public GridProbe(GeneratedWorld.Grid grid)
        {
            _grid = grid;
        }

        public GroundSample? Sample(float x, float z) => new GroundSample(_grid.HeightAt(x, z), _grid.WaterAt(x, z));

        public bool Occupied(float x, float z, float radius) =>
            _grid.PavedNear(x, z, radius) || _grid.SetPieces.Any(s => s.Box.Grow(radius).HasPoint(new Vector2(x, z))) || _grid.Objects.Any(o => new Vector2(o.Position.X - x, o.Position.Z - z).Length() < radius + o.Radius);
    }
}
