using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// Farmsteads, grain towns, pirate bases and fly-through barns laid on a world's survey grid, as generated-model
/// objects in world space. Towns stand at section crossings and barns in open ground with a clear approach. A
/// farmstead stands at a field corner by a section track, a lane leading in; a pirate base is a derelict farm with camp
/// props. Yards, a barn's apron and a town's building quads draw the profile's gravel; counts are the profile's
/// <see cref="BiomeProfile.SettlementTune"/>.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedSettlements.cs.
/// </summary>
public static class GeneratedSettlements
{
    /// <summary>The kinds a <see cref="Settlement"/> is. <see cref="Works"/> is a set piece's works, which only the career's sites offer.</summary>
    public const string Farm = "farm", Derelict = "derelict", Base = "base", Town = "town", Barn = "barn", Works = "works";

    private const float Q = GeneratedWorld.MeshMetres;

    // TUNE. Towns keep this far apart, about two sections, so they spread over the map.
    private const float TownSpacing = 3200f;

    // TUNE. Tries at a fly-through barn site; the first half wants prairie under it, the rest clears a field.
    private const int BarnTries = 600;

    // TUNE. A street lamp's metres off the main street's middle, past the track's paint and short of the stores' fronts.
    // The metres a lamp keeps clear of a model's reach, of a track's middle, the rail's, and a runway or a strip's approach.
    private const float StreetLampOff = 5f, LampKeep = 1f, LampTrackKeep = 4f, LampRailKeep = 8f, LampRunwayKeep = 60f;

    // Remake-only rule: a generated camp has no original counterpart. A camp lamp's metres past its building's reach.
    private const float CampLampOff = 3f;

    // Remake-only rule: a generated runway has no original counterpart. The shortest straight run of paved quads read as a runway: the
    // airfield's is 20, its apron 8 and its taxiway 2. Then the metres an edge light stands in from the paving's edge, on
    // the runway paint's 5 m verge, and its glow's height.
    private const int RunwayQuads = 12;
    private const float RunwayLightInset = 3f, RunwayLightHigh = 0.5f;

    // The buildings a camp's lamp stands by first, in the kits' order; then any other of its buildings.
    private static readonly HashSet<string> CampLampBy = new(StringComparer.Ordinal) { "tent_bell", "tent_wall", "cookhouse", "bunkhouse" };

    // Every model a settlement's kits hold, intact.
    private static readonly HashSet<string> Laid = GeneratedKits.YardFarms.Values.SelectMany(k => k.Models)
        .Concat(GeneratedKits.YardCamps.Values.SelectMany(k => k).Select(p => p.Model)).Concat(GeneratedKits.Barns.Values)
        .Concat(GeneratedKits.StreetTowns.Values.SelectMany(k => k.Models)).ToHashSet(StringComparer.Ordinal);

    private static readonly (int X, int Z)[] Axes = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    // TUNE. The main street's lamps, metres along it from the crossing, about 30 m apart past the stores.
    private static readonly float[] StreetLamps = { -40f, -10f, 20f, 50f, 80f, 110f };

    /// <summary>Whether <paramref name="model"/> is one a settlement's kit holds.</summary>
    public static bool Lays(string model) => Laid.Contains(GeneratedModels.BaseOf(model));

    /// <summary>Lays the settlements on <paramref name="g"/>'s survey grid, appending their models to <paramref name="objects"/>
    /// and clearing their yards. Draws on its own seeded stream, so nothing else the grid lays moves.</summary>
    internal static List<Settlement> Lay(GeneratedWorld.Grid g, List<GeneratedWorld.PlacedObject> objects)
    {
        var laid = new List<Settlement>();
        var s = g.Profile.Settlements;
        var rng = new Random(unchecked((g.Seed * 7919) + 47));
        int n = g.Quads, border = (int)MathF.Round(g.BorderMetres / Q);
        int[] Sections(IReadOnlyList<(int Edge, int Level)> lines) =>
            lines.Where(l => l.Level == 2 && l.Edge > border && l.Edge < n - border).Select(l => l.Edge).ToArray();
        var xs = Sections(g.SurveyX);
        var zs = Sections(g.SurveyZ);
        var claims = new List<Rect2>();
        var site = new Site(g, border);

        // Towns at section crossings, the main street on one section track, stores on one side, the elevator across.
        var crossings = xs.SelectMany(x => zs.Select(z => (X: x, Z: z))).OrderBy(_ => rng.Next()).ToList();
        int towns = Count(rng, s.TownsMin, s.TownsMax);
        foreach (var (ex, ez) in crossings)
        {
            if (laid.Count(l => l.Kind == Town) >= towns)
                break;
            var (u, v) = Pick(rng);
            var f = new Frame(site.Corner(ex, ez), u, v);
            var area = f.Box(-128f, -128f, 128f, 128f);
            if (laid.Any(l => l.Kind == Town && l.Centre.DistanceTo(f.O) < TownSpacing) || claims.Any(c => c.Intersects(area))
                || !site.Fits(f, -2, -2, 2, 2, s.TownSlope) || !Enumerable.Range(-2, 4).All(a => site.Tracked(f, a, 0, Neg(v))))
                continue;
            // The lot clears to bare prairie, and only the quads a building stands on take gravel.
            site.Clear(f, -2, -2, 2, 2, gravel: false);
            claims.Add(area);
            laid.Add(new Settlement(Town, f.O, area, ToV(u)));
            int first = objects.Count;
            TownModels(g, objects, f, GeneratedKits.Pick(GeneratedKits.StreetTowns, s.TownKits, rng), rng);
            foreach (var o in objects.Skip(first))
                site.Gravel(new Vector2(o.Position.X, o.Position.Z), o.Radius);
        }

        // Fly-through barns in open ground, their passage along a grid axis, their approach clear both ends.
        int barns = Count(rng, s.BarnsMin, s.BarnsMax);
        for (int tries = 0; tries < BarnTries && laid.Count(l => l.Kind == Barn) < barns; tries++)
        {
            int cx = rng.Next(border + 8, n - border - 8), cz = rng.Next(border + 8, n - border - 8);
            var (u, v) = Pick(rng);
            var f = new Frame(site.Corner(cx, cz), u, v);
            var barn = f.Box(-25f, -25f, 25f, 25f);
            string model = GeneratedKits.Pick(GeneratedKits.Barns, s.BarnKits, rng);
            var half = GeneratedModels.FootingOf(model)!.Half;
            float reach = half.Y + s.BarnApproach;
            var approach = f.Box(-30f, -reach, 30f, reach);
            if (claims.Any(c => c.Intersects(approach)) || !site.Fits(f, -1, -1, 1, 1, s.SettleSlope)
                || (tries < BarnTries / 2 && !site.Open(f, -1, -1, 1, 1)) || !site.Approach(f, reach, half))
                continue;
            site.Clear(f, -1, -1, 1, 1);
            claims.Add(barn);
            claims.Add(approach);
            laid.Add(new Settlement(Barn, f.O, approach, ToV(v)));
            objects.Add(Model(g, model, f, 0f, 0f, v));
        }

        // Farmsteads: per section, a yard of 2 x 2 quads in a field's corner on a section line where its track runs.
        var bx = new List<int> { border };
        bx.AddRange(xs);
        bx.Add(n - border);
        var bz = new List<int> { border };
        bz.AddRange(zs);
        bz.Add(n - border);
        var farms = new List<(Frame F, bool Mirror, (int, int, int, int) Lane)>();
        for (int j = 0; j + 1 < bz.Count; j++)
        {
            for (int i = 0; i + 1 < bx.Count; i++)
            {
                var spots = new List<Frame>();
                foreach (var (line, x) in new[] { (bx[i], 1), (bx[i + 1], -1) })
                {
                    if (xs.Contains(line))
                        spots.AddRange(Spots(g.SurveyZ, bz[j], bz[j + 1], e => new Frame(site.Corner(line, e), (0, 0), (x, 0))));
                }
                foreach (var (line, z) in new[] { (bz[j], 1), (bz[j + 1], -1) })
                {
                    if (zs.Contains(line))
                        spots.AddRange(Spots(g.SurveyX, bx[i], bx[i + 1], e => new Frame(site.Corner(e, line), (0, 0), (0, z))));
                }
                int want = (int)s.FarmsPerSection + (rng.NextDouble() < s.FarmsPerSection - (int)s.FarmsPerSection ? 1 : 0);
                foreach (var spot in spots.OrderBy(_ => rng.Next()).ToList())
                {
                    if (want <= 0)
                        break;
                    // Each spot is two frames, the yard to either side of the quarter-quarter line along the section line.
                    foreach (var u in rng.Next(2) == 0 ? new[] { 1, -1 } : new[] { -1, 1 })
                    {
                        var along = spot.V.X != 0 ? (0, u) : (u, 0);
                        var f = new Frame(spot.O, along, spot.V);
                        var yard = f.Box(0f, 0f, 128f, 128f);
                        if (claims.Any(c => c.Intersects(yard)) || !site.Fits(f, 0, 0, 2, 2, s.SettleSlope)
                            || !site.Tracked(f, 0, 0, Neg(f.V)) || !site.Tracked(f, 1, 0, Neg(f.V)))
                            continue;
                        site.Clear(f, 0, 0, 2, 2);
                        claims.Add(yard.Grow(32f));
                        var (lx, lz) = site.QuadOf(f, 0, 0);
                        g.LayTrack(lx, lz, f.U.X, f.U.Z);
                        farms.Add((f, rng.Next(2) == 0, (lx, lz, f.U.X, f.U.Z)));
                        want--;
                        break;
                    }
                }
            }
        }

        // A derelict share, drought farms first; pirate bases at some derelict farms.
        var rank = farms.Select(farm => rng.NextDouble() - (g.Scour(farm.F.At(64f, 64f).X, farm.F.At(64f, 64f).Y) >= 0f ? s.DroughtLean : 0.0)).ToList();
        int derelicts = (int)MathF.Round((float)s.DerelictShare * farms.Count);
        var derelict = Enumerable.Range(0, farms.Count).OrderBy(k => rank[k]).Take(derelicts).ToHashSet();
        var bases = derelict.OrderBy(_ => rng.Next()).Take(Count(rng, s.BasesMin, s.BasesMax)).ToHashSet();
        for (int k = 0; k < farms.Count; k++)
        {
            var (f, mirror, lane) = farms[k];
            string kind = bases.Contains(k) ? Base : derelict.Contains(k) ? Derelict : Farm;
            FarmModels(g, objects, f, mirror, kind != Farm, kind == Base, rng);
            laid.Add(new Settlement(kind, f.At(64f, 64f), f.Box(0f, 0f, 128f, 128f), ToV(Neg(f.V)), lane));
        }
        return laid;
    }

    /// <summary>The street lamps: a cast-iron <c>street_lamp</c> along each town's main street, each side in turn, and a
    /// <c>pole_lamp</c> at each coal town's places (<see cref="GeneratedCoalTowns.Lamps"/>). A place is kept only on dry ground
    /// clear of every model, track, rail, lane, runway, pad and strip approach. Pure geometry on the laid grid: no stream
    /// draws more, and a world stands the same lamps every launch.</summary>
    internal static List<GeneratedWorld.PlacedObject> Lamps(GeneratedWorld.Grid g)
    {
        var trackNear = TrackNearCached(g);
        var lanes = g.Farms.SelectMany(f => f.Plots).Where(p => p.Crop == GeneratedFarms.Crop.Lane).ToList();
        float approach = g.Profile.Camps.ApproachMetres;
        bool Clear(Vector2 p) => g.UnbuiltAt(p.X, p.Y, LampKeep) && !g.WaterAt(p.X, p.Y) && !g.PadAt(p.X, p.Y) && !g.PavedNear(p.X, p.Y, LampRunwayKeep)
            && !trackNear(p, LampTrackKeep) && !(g.Lines?.OnBed(p.X, p.Y) ?? false) && g.Lines?.Rail?.Nearest(p.X, p.Y, LampRailKeep) == null
            && !lanes.Exists(l => l.Holds(p.X, p.Y)) && !g.Camps.Any(c => c.Strip is { } s && s.Outside(p, c.Overrun + approach) < LampRunwayKeep);
        GeneratedWorld.PlacedObject Lamp(string model, Vector2 p, float heading) => new(SeamTiles.TileObject.ModelKind, model,
            new Vector3(p.X, g.HeightAt(p.X, p.Y), p.Y), heading, GeneratedModels.FootingOf(model)!.Reach);
        var lamps = new List<GeneratedWorld.PlacedObject>();
        foreach (var town in g.Settlements.Where(s => s.Kind == Town))
        {
            var across = town.Front.Orthogonal();
            for (int k = 0; k < StreetLamps.Length; k++)
            {
                var p = town.Centre + (town.Front * StreetLamps[k]) + (across * (k % 2 == 0 ? StreetLampOff : -StreetLampOff));
                if (Clear(p))
                    lamps.Add(Lamp("street_lamp", p, 0f));
            }
        }
        foreach (var town in g.CoalTowns)
        {
            // Its arm out over the street, toward the track, as the town's buildings face.
            float heading = HeadingTo(-town.Up);
            lamps.AddRange(GeneratedCoalTowns.Lamps(town, 0.5f * g.Profile.Roads.Width, p => lanes.Exists(l => l.Holds(p.X, p.Y))).Where(Clear).Select(p => Lamp("pole_lamp", p, heading)));
        }
        static Vector2 Xz(GeneratedWorld.PlacedObject o) => new(o.Position.X, o.Position.Z);
        var camps = g.Camps.Select(c => c.Models).Concat(g.Settlements.Where(s => s.Kind == Base)
            .Select(s => (IReadOnlyList<GeneratedWorld.PlacedObject>)g.Objects.Where(o => s.Area.HasPoint(Xz(o))).ToList()));
        foreach (var models in camps)
        {
            // One pole lamp a camp, on the first clear side of a building, its arm out over the yard.
            var spot = models.OrderBy(m => CampLampBy.Contains(GeneratedModels.BaseOf(m.Name)) ? 0 : 1)
                .SelectMany(m => Axes.Select(a => new Vector2(a.X, a.Z)).Select(a => (At: Xz(m) + (a * (m.Radius + CampLampOff)), Arm: a)))
                .FirstOrDefault(c => Clear(c.At));
            if (spot.Arm != Vector2.Zero)
                lamps.Add(Lamp("pole_lamp", spot.At, HeadingTo(spot.Arm)));
        }
        return lamps;

        // The heading that turns a model's local +Z (a lamp's arm) onto a world (x, z) direction: h stands it at Basis(Up, -h).
        static float HeadingTo(Vector2 d) => Mathf.RadToDeg(MathF.Atan2(-d.X, d.Y));
    }

    /// <summary>The runway edge lights, as glow points in world space. One stands mid-way along each long side of a runway quad
    /// that borders unpaved ground, so the taxiway's mouth and apron stand none. A runway is a straight run of at least
    /// <see cref="RunwayQuads"/> paved quads, either way. Pure geometry on the laid grid, as <see cref="Lamps"/>.</summary>
    internal static List<Vector3> RunwayLights(GeneratedWorld.Grid g)
    {
        int n = g.Quads;
        const float q = GeneratedWorld.MeshMetres;
        float x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        bool Paved(int a, int b) => a >= 0 && b >= 0 && a < n && b < n && g.GroundAt(a, b) == GeneratedWorld.Ground.Paved;
        var lights = new List<Vector3>();
        // Each line of quads along x, then along z, walked once: a paved run as long as a runway lights its sides.
        foreach (var (da, db) in new[] { (1, 0), (0, 1) })
        {
            for (int line = 0; line < n; line++)
            {
                for (int k = 0; k < n;)
                {
                    int end = k;
                    while (end < n && Paved((da * end) + (db * line), (db * end) + (da * line)))
                        end++;
                    for (int j = k; end - k >= RunwayQuads && j < end; j++)
                    {
                        int a = (da * j) + (db * line), b = (db * j) + (da * line);
                        foreach (int side in new[] { -1, 1 })
                        {
                            var (sa, sb) = (db * side, da * side);
                            if (Paved(a + sa, b + sb))
                                continue;
                            var p = new Vector2(x0 + ((a + 0.5f) * q), z0 + ((b + 0.5f) * q)) + (new Vector2(sa, sb) * ((0.5f * q) - RunwayLightInset));
                            lights.Add(new Vector3(p.X, g.HeightAt(p.X, p.Y) + RunwayLightHigh, p.Y));
                        }
                    }
                    k = end + 1;
                }
            }
        }
        return lights;
    }

    // Whether a track or a road joining two passes within metres of a world point. The town road counts as nearer by the
    // metres its paint reaches past a track's. So what keeps off a track keeps as far off its edge.
    internal static bool TrackNear(GeneratedWorld.Grid g, Vector2 p, float metres)
    {
        foreach (var (a, b, wide) in TracksAbout(g, p, metres))
        {
            if (Distance(p, a, b) < metres + wide)
                return true;
        }
        return false;
    }

    // TrackNear for many points on one grid: each quad's window of tracks is read from the grid once, then
    // only those are measured. Same tracks, same sums, so the same answer.
    internal static Func<Vector2, float, bool> TrackNearCached(GeneratedWorld.Grid g)
    {
        var windows = new Dictionary<(int, int, int), List<(Vector2 A, Vector2 B, float Wide)>>();
        return (p, metres) =>
        {
            var (qx, qz) = GeneratedMap.QuadOf(g, p.X, p.Y);
            var key = (qx, qz, WindowOf(metres));
            if (!windows.TryGetValue(key, out var tracks))
                windows[key] = tracks = TracksAbout(g, p, metres).ToList();
            foreach (var (a, b, wide) in tracks)
            {
                if (Distance(p, a, b) < metres + wide)
                    return true;
            }
            return false;
        };
    }

    // The quads either side of a point's own that a track within metres of it may lie on.
    private static int WindowOf(float metres) => (int)MathF.Ceiling((metres + GeneratedWorld.TownRoadHalf - GeneratedWorld.TrackHalf) / Q) + 1;

    // Each tracked quad side and road segment in the window of quads about a point's, and the metres it reaches past a track's.
    private static IEnumerable<(Vector2 A, Vector2 B, float Wide)> TracksAbout(GeneratedWorld.Grid g, Vector2 p, float metres)
    {
        var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
        var (cx, cz) = GeneratedMap.QuadOf(g, p.X, p.Y);
        int reach = WindowOf(metres);
        for (int qz = cz - reach; qz <= cz + reach; qz++)
        {
            for (int qx = cx - reach; qx <= cx + reach; qx++)
            {
                // The high-x and high-z sides only, so each side is read once.
                if (g.TrackAt(qx, qz, 1, 0))
                    yield return (low + (new Vector2(qx + 1, qz) * Q), low + (new Vector2(qx + 1, qz + 1) * Q), g.TrackHalfAt(qx, qz, 1, 0) - GeneratedWorld.TrackHalf);
                if (g.TrackAt(qx, qz, 0, 1))
                    yield return (low + (new Vector2(qx, qz + 1) * Q), low + (new Vector2(qx + 1, qz + 1) * Q), g.TrackHalfAt(qx, qz, 0, 1) - GeneratedWorld.TrackHalf);
            }
        }
        var window = new Rect2(low + (new Vector2(cx - reach, cz - reach) * Q), new Vector2(1f, 1f) * ((2 * reach) + 1) * Q);
        foreach (var road in g.Roads)
        {
            for (int k = 0; k + 1 < road.Line.Length; k++)
            {
                if (new Rect2(road.Line[k], Vector2.Zero).Expand(road.Line[k + 1]).Grow(1f).Intersects(window))
                    yield return (road.Line[k], road.Line[k + 1], road.Half[k] - GeneratedWorld.TrackHalf);
            }
        }
    }

    // The quarter-quarter lines strictly between two section lines, each a farm spot on the section line.
    private static IEnumerable<Frame> Spots(IReadOnlyList<(int Edge, int Level)> lines, int lo, int hi, Func<int, Frame> at) =>
        lines.Where(l => l.Level < 2 && l.Edge > lo + 1 && l.Edge < hi - 1).Select(l => at(l.Edge));

    private static int Count(Random rng, int min, int max) => max <= 0 ? 0 : rng.Next(min, Math.Max(min, max) + 1);

    // A street or passage axis and the side across it, both grid axes.
    private static ((int X, int Z) U, (int X, int Z) V) Pick(Random rng)
    {
        var u = Axes[rng.Next(4)];
        var v = rng.Next(2) == 0 ? (-u.Z, u.X) : (u.Z, -u.X);
        return (u, v);
    }

    private static (int X, int Z) Neg((int X, int Z) a) => (-a.X, -a.Z);

    private static Vector2 ToV((int X, int Z) a) => new(a.X, a.Z);

    // One of the profile's farm kits, mirrored or not, round a yard whose lane runs in at u = 64. A pirate base adds a camp
    // kit at the back.
    private static void FarmModels(GeneratedWorld.Grid g, List<GeneratedWorld.PlacedObject> objects, Frame f, bool mirror, bool derelict, bool pirate,
        Random rng)
    {
        var s = g.Profile.Settlements;
        string D(string model) => derelict ? model + "_derelict" : model;
        float U(float u) => mirror ? 128f - u : u;
        var front = Neg(f.V);
        var farm = GeneratedKits.Pick(GeneratedKits.YardFarms, s.FarmKits, rng);
        foreach (var (model, u, v, side) in farm.Buildings)
            objects.Add(Model(g, D(model), f, U(u), v, side ? (mirror ? Neg(f.U) : f.U) : front));
        int bins = rng.Next(2, 5);
        for (int b = 0; b < bins; b++)
            objects.Add(Model(g, D(farm.Bin), f, U(farm.Bins[b].U), farm.Bins[b].V, front));
        if (!pirate)
            return;
        foreach (var (model, u, v) in GeneratedKits.Pick(GeneratedKits.YardCamps, s.BaseKits, rng))
            objects.Add(Model(g, model, f, U(u), v, front));
    }

    // A town of a kit's models in one of three plans round the crossing, u along the main street and v across it. Every
    // plan stands one of its elevator by the track, the landmark the career's sites name.
    private static void TownModels(GeneratedWorld.Grid g, List<GeneratedWorld.PlacedObject> objects, Frame f, GeneratedKits.StreetTown kit, Random rng)
    {
        var street = Neg(f.V);
        void Row(int count, Func<int, float> u, Func<int, float> v, (int X, int Z) facing, bool houses)
        {
            for (int k = 0; k < count; k++)
            {
                string model = houses ? kit.Houses[rng.Next(kit.Houses.Length)] : kit.Stores[rng.Next(kit.Stores.Length)];
                objects.Add(Model(g, model, f, u(k), v(k), facing));
            }
        }
        void Elevators(float u)
        {
            objects.Add(Model(g, kit.Elevator, f, u, -13f, f.V));
            // Its painted name is the town's, hashed from the crossing so the settlements' stream draws no more.
            int name = (int)(unchecked((uint)(((int)MathF.Round(f.O.X / Q) * 73856093) ^ ((int)MathF.Round(f.O.Y / Q) * 19349663) ^ (g.Seed * 83492791))) % (uint)kit.Painted.Length);
            if (rng.Next(2) == 0)
                objects.Add(Model(g, kit.Painted[name], f, u + 26f, -11f, f.V));
        }
        switch (rng.Next(3))
        {
            case 0:
                // Stores along one side, a few past the cross street, houses behind; the elevators across the street.
                Row(rng.Next(4, 8), k => 20f + (10f * k), _ => 15f, street, false);
                Row(rng.Next(1, 4), k => -20f - (10f * k), _ => 15f, street, false);
                Row(rng.Next(3, 6), k => 14f + (16f * k), _ => 50f, street, true);
                Elevators(30f);
                Row(rng.Next(2, 4), k => -24f - (16f * k), _ => -50f, f.V, true);
                break;
            case 1:
                // Stores facing each other along the main street, houses behind both rows; the elevators past the cross street.
                Row(rng.Next(4, 7), k => 20f + (10f * k), _ => 15f, street, false);
                Row(rng.Next(3, 6), k => 20f + (10f * k), _ => -15f, f.V, false);
                Row(rng.Next(3, 6), k => 14f + (16f * k), _ => 50f, street, true);
                Row(rng.Next(2, 4), k => 14f + (16f * k), _ => -50f, f.V, true);
                Elevators(-60f);
                break;
            default:
                // Stores in an L round the corner, along the main street and up the cross street, houses in the corner's lot.
                Row(rng.Next(4, 7), k => 20f + (10f * k), _ => 15f, street, false);
                Row(rng.Next(3, 6), _ => 15f, k => 32f + (10f * k), Neg(f.U), false);
                Row(rng.Next(3, 5), k => 40f + (16f * k), _ => 50f, street, true);
                Elevators(40f);
                Row(rng.Next(2, 4), k => -24f - (16f * k), _ => -50f, f.V, true);
                break;
        }
    }

    // A model at (u, v) in the frame, its front (+z) facing the grid axis given.
    private static GeneratedWorld.PlacedObject Model(GeneratedWorld.Grid g, string model, Frame f, float u, float v, (int X, int Z) facing)
    {
        var p = f.At(u, v);
        float heading = Mathf.RadToDeg(MathF.Atan2(-facing.X, facing.Z));
        return new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, model, new Vector3(p.X, g.HeightAt(p.X, p.Y), p.Y),
            heading, GeneratedModels.FootingOf(model)!.Reach);
    }

    private static float Distance(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float t = Math.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f);
        return p.DistanceTo(a + (ab * t));
    }

    /// <summary>One settlement: its kind, its middle and the ground it claims (a barn's covers its approach). Its front is
    /// the way a farm's house or a barn's passage faces. A farm's lane is the quad side it lays.</summary>
    public readonly record struct Settlement(string Kind, Vector2 Centre, Rect2 Area, Vector2 Front, (int Qx, int Qz, int Dx, int Dz) Lane = default)
        : TakenGround.IPlace
    {
        /// <inheritdoc/>
        public Rect2 Bounds => Area;

        /// <inheritdoc/>
        public bool IsTown => Kind == Town;

        /// <inheritdoc/>
        public float Distance(Vector2 p) => p.DistanceTo(p.Clamp(Area.Position, Area.End));
    }

    // A layout frame on the grid: an origin on a quad corner, u along a grid axis and v across it, in metres.
    private readonly record struct Frame(Vector2 O, (int X, int Z) U, (int X, int Z) V)
    {
        public Vector2 At(float u, float v) => O + (ToV(U) * u) + (ToV(V) * v);

        public Rect2 Box(float u0, float v0, float u1, float v1)
        {
            var a = At(u0, v0);
            var b = At(u1, v1);
            return new Rect2(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
        }
    }

    // The grid read for settling: quads in a frame, whether they fit, and the approach to a barn.
    private sealed class Site
    {
        private readonly GeneratedWorld.Grid _g;
        private readonly int _border;
        private readonly Vector2 _low;

        public Site(GeneratedWorld.Grid g, int border) =>
            (_g, _border, _low) = (g, border, new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent));

        public Vector2 Corner(int ex, int ez) => _low + (new Vector2(ex, ez) * Q);

        public (int Qx, int Qz) QuadOf(Frame f, int iu, int iv)
        {
            var p = f.At((iu + 0.5f) * Q, (iv + 0.5f) * Q) - _low;
            return ((int)MathF.Floor(p.X / Q), (int)MathF.Floor(p.Y / Q));
        }

        // Every quad from (iu0, iv0) up to (iu1, iv1) in the frame is inside the border, clear and no steeper than slope.
        public bool Fits(Frame f, int iu0, int iv0, int iu1, int iv1, float slope) => Quads(f, iu0, iv0, iu1, iv1).All(q =>
            q.Qx >= _border && q.Qz >= _border && q.Qx < _g.Quads - _border && q.Qz < _g.Quads - _border
            && !_g.YardAt(q.Qx, q.Qz) && _g.SettleClear(q.Qx, q.Qz) && _g.QuadSlope(q.Qx, q.Qz) <= slope);

        // No field on any of the quads: open prairie.
        public bool Open(Frame f, int iu0, int iv0, int iu1, int iv1) =>
            Quads(f, iu0, iv0, iu1, iv1).All(q => _g.FieldAt(q.Qx, q.Qz) == GeneratedWorld.Field.None);

        public void Clear(Frame f, int iu0, int iv0, int iu1, int iv1, bool gravel = true)
        {
            foreach (var (qx, qz) in Quads(f, iu0, iv0, iu1, iv1))
                _g.Yard(qx, qz, gravel);
        }

        // Gravels the yard quads a footprint of the given radius round p reaches.
        public void Gravel(Vector2 p, float radius)
        {
            var a = (p - _low - new Vector2(radius, radius)) / Q;
            var b = (p - _low + new Vector2(radius, radius)) / Q;
            for (int qz = (int)MathF.Floor(a.Y); qz <= (int)MathF.Floor(b.Y); qz++)
            {
                for (int qx = (int)MathF.Floor(a.X); qx <= (int)MathF.Floor(b.X); qx++)
                {
                    if (_g.YardAt(qx, qz))
                        _g.Yard(qx, qz);
                }
            }
        }

        public bool Tracked(Frame f, int iu, int iv, (int X, int Z) side)
        {
            var (qx, qz) = QuadOf(f, iu, iv);
            return _g.TrackAt(qx, qz, side.X, side.Z);
        }

        // A barn's approach along v from its middle, 40 m across, out to reach: clear ground no higher than 4 m over the
        // barn's floor. No track comes within 8 m of a sample, so none crosses under the barn either.
        public bool Approach(Frame f, float reach, Vector2 half)
        {
            var (w, inside) = (half.X, half.Y);
            var low = new[] { (-w, -inside), (w, -inside), (-w, inside), (w, inside) }.Min(c => _g.HeightAt(f.At(c.Item1, c.Item2).X, f.At(c.Item1, c.Item2).Y));
            for (float t = -reach; t <= reach; t += 16f)
            {
                foreach (float a in new[] { -20f, 0f, 20f })
                {
                    var p = f.At(a, t);
                    var (qx, qz) = ((int)MathF.Floor((p.X - _low.X) / Q), (int)MathF.Floor((p.Y - _low.Y) / Q));
                    if (qx < _border || qz < _border || qx >= _g.Quads - _border || qz >= _g.Quads - _border || !_g.SettleClear(qx, qz)
                        || _g.HeightAt(p.X, p.Y) > low + 4f || TrackNear(_g, p, 8f))
                        return false;
                }
            }
            return true;
        }

        private IEnumerable<(int Qx, int Qz)> Quads(Frame f, int iu0, int iv0, int iu1, int iv1)
        {
            for (int iv = iv0; iv < iv1; iv++)
            {
                for (int iu = iu0; iu < iu1; iu++)
                    yield return QuadOf(f, iu, iv);
            }
        }
    }

}
