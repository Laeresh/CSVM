using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// Farmsteads, grain towns, pirate bases and fly-through barns laid on a world's survey grid, as generated-model
/// objects in world space. Towns stand at section crossings and barns in open ground with a clear approach. A
/// farmstead stands at a field corner by a section track, a lane leading in; a pirate base is a derelict farm with camp
/// props. Yards, a barn's apron and a town's building quads draw the profile's gravel; counts are the profile's
/// <see cref="BiomeProfile.SettlementTune"/>.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/GeneratedSettlements.cs.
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

    // Each model's half footprint (x, z) in its own frame, its near mesh's box; a derelict variant's is its intact one's.
    private static readonly Dictionary<string, Vector2> Halves = new(StringComparer.Ordinal)
    {
        ["barn"] = new(6.0f, 12.4f),
        ["big_barn"] = new(20f, 24.65f),
        ["crate"] = new(0.6f, 0.6f),
        ["crate_stack"] = new(2.5f, 1.15f),
        ["dump_drums"] = new(2.1f, 2.2f),
        ["dump_stack"] = new(2.5f, 1.65f),
        ["dump_tarp"] = new(2.95f, 2.6f),
        ["elevator_concrete"] = new(10.5f, 3.5f),
        ["elevator_timber"] = new(8f, 6f),
        ["grain_bin"] = new(2.9f, 2.9f),
        ["house"] = new(4.9f, 3.9f),
        ["store_a"] = new(3.7f, 7.15f),
        ["store_b"] = new(3.7f, 8.45f),
        ["store_c"] = new(4.2f, 8.95f),
        ["tent_bell"] = new(2.6f, 2.6f),
        ["tent_wall"] = new(2.2f, 2.5f),
        ["town_house_a"] = new(4.3f, 5.3f),
        ["town_house_b"] = new(4.4f, 4.7f),
        ["windmill"] = new(1.6f, 2.6f),
    };

    private static readonly (int X, int Z)[] Axes = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    // A farm's plans in the yard's frame: the house, barn and windmill (a side-on one faces +u), then its bins' places in
    // order. Each keeps the lane at u = 64 clear out to v = 64, and the back of the yard clear for a base.
    private static readonly ((string Model, float U, float V, bool Side)[] Buildings, (float U, float V)[] Bins)[] FarmPlans =
    {
        // The house by the track, the barn across the lane, the windmill behind the house, the bins in a row.
        (new[] { ("house", 36f, 22f, false), ("barn", 96f, 42f, false), ("windmill", 44f, 54f, false) },
            new[] { (70f, 80f), (77.5f, 80f), (85f, 80f), (92.5f, 80f) }),
        // The barn across the back at the lane's head, the windmill across the lane from the house, the bins in an L.
        (new[] { ("house", 36f, 24f, false), ("barn", 64f, 100f, false), ("windmill", 96f, 30f, false) },
            new[] { (92f, 60f), (99.5f, 60f), (107f, 60f), (107f, 67.5f) }),
        // The house across the lane, the barn side-on at the left facing the yard, the bins in a square behind.
        (new[] { ("house", 92f, 24f, false), ("barn", 30f, 80f, true), ("windmill", 104f, 54f, false) },
            new[] { (72f, 96f), (79.5f, 96f), (72f, 103.5f), (79.5f, 103.5f) }),
    };

    /// <summary>A model's half footprint (x, z) in its own frame, front along +z.</summary>
    public static Vector2 HalfOf(string model) => Halves[GeneratedModels.BaseOf(model)];

    /// <summary>Whether <paramref name="model"/> is one a settlement lays, with a footprint <see cref="HalfOf"/> knows.</summary>
    public static bool Lays(string model) => Halves.ContainsKey(GeneratedModels.BaseOf(model));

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
            TownModels(g, objects, f, rng);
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
            float reach = HalfOf("big_barn").Y + s.BarnApproach;
            var approach = f.Box(-30f, -reach, 30f, reach);
            if (claims.Any(c => c.Intersects(approach)) || !site.Fits(f, -1, -1, 1, 1, s.SettleSlope)
                || (tries < BarnTries / 2 && !site.Open(f, -1, -1, 1, 1)) || !site.Approach(f, reach, HalfOf("big_barn").Y))
                continue;
            site.Clear(f, -1, -1, 1, 1);
            claims.Add(barn);
            claims.Add(approach);
            laid.Add(new Settlement(Barn, f.O, approach, ToV(v)));
            objects.Add(Model(g, "big_barn", f, 0f, 0f, v));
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

    // Whether a tracked quad side passes within metres of a world point.
    internal static bool TrackNear(GeneratedWorld.Grid g, Vector2 p, float metres)
    {
        var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
        int cx = (int)MathF.Floor((p.X - low.X) / Q), cz = (int)MathF.Floor((p.Y - low.Y) / Q);
        int reach = (int)MathF.Ceiling(metres / Q) + 1;
        for (int qz = cz - reach; qz <= cz + reach; qz++)
        {
            for (int qx = cx - reach; qx <= cx + reach; qx++)
            {
                // The high-x and high-z sides only, so each side is read once.
                if (g.TrackAt(qx, qz, 1, 0) && Distance(p, low + (new Vector2(qx + 1, qz) * Q), low + (new Vector2(qx + 1, qz + 1) * Q)) < metres)
                    return true;
                if (g.TrackAt(qx, qz, 0, 1) && Distance(p, low + (new Vector2(qx, qz + 1) * Q), low + (new Vector2(qx + 1, qz + 1) * Q)) < metres)
                    return true;
            }
        }
        return false;
    }

    // TrackNear for many points on one grid: each quad's window of tracked sides is read from the grid once, then
    // only those sides are measured. Same sides, same sums, so the same answer.
    internal static Func<Vector2, float, bool> TrackNearCached(GeneratedWorld.Grid g)
    {
        var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
        var windows = new Dictionary<(int, int, int), List<(Vector2 A, Vector2 B)>>();
        return (p, metres) =>
        {
            int cx = (int)MathF.Floor((p.X - low.X) / Q), cz = (int)MathF.Floor((p.Y - low.Y) / Q);
            int reach = (int)MathF.Ceiling(metres / Q) + 1;
            if (!windows.TryGetValue((cx, cz, reach), out var sides))
            {
                windows[(cx, cz, reach)] = sides = new List<(Vector2, Vector2)>();
                for (int qz = cz - reach; qz <= cz + reach; qz++)
                {
                    for (int qx = cx - reach; qx <= cx + reach; qx++)
                    {
                        if (g.TrackAt(qx, qz, 1, 0))
                            sides.Add((low + (new Vector2(qx + 1, qz) * Q), low + (new Vector2(qx + 1, qz + 1) * Q)));
                        if (g.TrackAt(qx, qz, 0, 1))
                            sides.Add((low + (new Vector2(qx, qz + 1) * Q), low + (new Vector2(qx + 1, qz + 1) * Q)));
                    }
                }
            }
            foreach (var (a, b) in sides)
            {
                if (Distance(p, a, b) < metres)
                    return true;
            }
            return false;
        };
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

    // One of the farm plans, mirrored or not, round a yard whose lane runs in at u = 64. A pirate base adds tents and
    // crates at the back.
    private static void FarmModels(GeneratedWorld.Grid g, List<GeneratedWorld.PlacedObject> objects, Frame f, bool mirror, bool derelict, bool pirate,
        Random rng)
    {
        string D(string model) => derelict ? model + "_derelict" : model;
        float U(float u) => mirror ? 128f - u : u;
        var front = Neg(f.V);
        var (buildings, places) = FarmPlans[rng.Next(FarmPlans.Length)];
        foreach (var (model, u, v, side) in buildings)
            objects.Add(Model(g, D(model), f, U(u), v, side ? (mirror ? Neg(f.U) : f.U) : front));
        int bins = rng.Next(2, 5);
        for (int b = 0; b < bins; b++)
            objects.Add(Model(g, D("grain_bin"), f, U(places[b].U), places[b].V, front));
        if (!pirate)
            return;
        foreach (var (model, u, v) in new[]
        {
            ("tent_wall", 20f, 104f), ("tent_wall", 32f, 104f), ("tent_bell", 48f, 112f), ("crate_stack", 96f, 108f),
            ("crate_stack", 104f, 116f), ("crate", 88f, 116f), ("crate", 112f, 104f), ("crate", 90f, 100f),
        })
            objects.Add(Model(g, model, f, U(u), v, front));
    }

    // A town in one of three plans round the crossing, u along the main street and v across it. Every plan stands one
    // timber elevator by the track, the landmark the career's sites name.
    private static void TownModels(GeneratedWorld.Grid g, List<GeneratedWorld.PlacedObject> objects, Frame f, Random rng)
    {
        var street = Neg(f.V);
        string[] stores = { "store_a", "store_b", "store_c" };
        void Row(int count, Func<int, float> u, Func<int, float> v, (int X, int Z) facing, bool houses)
        {
            for (int k = 0; k < count; k++)
            {
                string model = houses ? (rng.Next(2) == 0 ? "town_house_a" : "town_house_b") : stores[rng.Next(3)];
                objects.Add(Model(g, model, f, u(k), v(k), facing));
            }
        }
        void Elevators(float u)
        {
            objects.Add(Model(g, "elevator_timber", f, u, -13f, f.V));
            // Its painted name is the town's, hashed from the crossing so the settlements' stream draws no more.
            int name = (int)(unchecked((uint)(((int)MathF.Round(f.O.X / Q) * 73856093) ^ ((int)MathF.Round(f.O.Y / Q) * 19349663) ^ (g.Seed * 83492791))) % GeneratedModels.ElevatorNames);
            if (rng.Next(2) == 0)
                objects.Add(Model(g, name == 0 ? "elevator_concrete" : $"elevator_concrete_{name + 1}", f, u + 26f, -11f, f.V));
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
        var half = HalfOf(model);
        float heading = Mathf.RadToDeg(MathF.Atan2(-facing.X, facing.Z));
        return new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, model, new Vector3(p.X, g.HeightAt(p.X, p.Y), p.Y),
            heading, Math.Max(half.X, half.Y));
    }

    private static float Distance(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float t = Math.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f);
        return p.DistanceTo(a + (ab * t));
    }

    /// <summary>One settlement: its kind, its middle and the ground it claims (a barn's covers its approach). Its front is
    /// the way a farm's house or a barn's passage faces. A farm's lane is the quad side it lays.</summary>
    public readonly record struct Settlement(string Kind, Vector2 Centre, Rect2 Area, Vector2 Front, (int Qx, int Qz, int Dx, int Dz) Lane = default);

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
        public bool Approach(Frame f, float reach, float inside)
        {
            float w = HalfOf("big_barn").X;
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
