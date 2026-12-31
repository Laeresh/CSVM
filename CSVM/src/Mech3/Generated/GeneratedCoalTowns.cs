using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// Coal towns at a generated world's rail sidings (PLAN-appalachia-biome F14), generated-model objects in world space laid
/// on their own stream. Each stands in its siding's frame. The mine's tipple stands over the siding, its other parts
/// away from the line, with hoppers on the siding. The depot and water tower stand by the track, the store and church above
/// them, and rows of company houses up the slope. Spoil heaps lie past the works, raised into the ground's heights and
/// drawn in the profile's waste ground, with counts from <see cref="BiomeProfile.CoalTownTune"/>.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedCoalTowns.cs.
/// </summary>
public static class GeneratedCoalTowns
{
    /// <summary>TUNE. The edge of the cells a heap's quads are cut into, each corner lifted onto the heap.</summary>
    public const float HeapCutMetres = 8f;

    private const float Q = GeneratedWorld.MeshMetres;

    // A heap's quads are cut finer (HeapCutMetres). A building keeps a quad's diagonal more off a heap's foot, so it stands
    // on no cut quad.
    private const float MeshReach = 1.4143f * Q;

    // TUNE. Metres a heap's foot keeps off the rail's middle, past the 92 m inside which the rail's grade holds the ground.
    private const float HeapRail = 100f;

    // TUNE. Metres a building keeps off the main line's middle and a river's or creek's edge; metres between footprints.
    private const float RailKeep = 8f, WaterKeep = 20f, Gap = 2f;

    // TUNE. Metres a building and a heap's surroundings keep off a pinned box, and off a place another placer laid.
    private const float PinKeep = 30f, HeapPinKeep = 60f;

    // TUNE. The house rows' first front edge up from the siding, their pitch up the slope and along it, the most a row holds.
    private const float RowFront = 76f, RowPitch = 28f, HousePitch = 15f;

    private const int RowMost = 16;

    // TUNE. Metres past the siding's far end a row may run, so rows the mine shortens keep their houses.
    private const float RowReach = 240f;

    // TUNE. Metres of open ground along the siding between the mine's innermost part and the first house.
    private const float WorksKeep = 40f;

    // TUNE. The main street: metres of slack past the road's keep either side, and its most rise or fall a metre along.
    // Then the metres past a house's sides its middle is read over.
    private const float StreetSlack = 1f, StreetSlope = 0.25f, StreetReach = 4f;

    // TUNE. A pole lamp's metres down the slope off a front, then off the main street's road edge. Then the houses of a
    // row between two lamps.
    private const float LampFront = 3f, LampEdge = 1.5f;
    private const int LampEvery = 4;

    // TUNE. Metres a tipple's foot may stand over the ground off the formation's crest, its concrete pad's height.
    private const float FootDrop = 0.5f;

    // TUNE. Ground under a tipple's foot lying lower is filled to the rail's graded level, PadSink under the formation. No
    // vertex is raised more than PadFill.
    private const float PadSink = 0.3f, PadFill = 6f;

    // The tipple's own feet in its frame: the house's legs, the gallery's bents, the slate conveyor's bents and its tower.
    // Each is built from y = 0, the siding's level, so a foot off the crest the track draws needs ground at that level.
    private static readonly Vector2[] TippleFeet = Enumerable.Range(-3, 7).SelectMany(k => new[] { -7f, -2.3f, 2.3f, 7f }.Select(z => new Vector2(8f * k, z)))
        .Concat(new[] { -17f, -28f, -39f, -50f, -61f }.Select(z => new Vector2(-8f, z)))
        .Concat(new[] { new Vector2(38.75f, -12.5f), new Vector2(54f, -22f), new Vector2(58f, -22f) }).ToArray();

    /// <summary>Lays the coal towns at <paramref name="rail"/>'s sidings and appends their models to <paramref name="objects"/>.
    /// Their spoil heaps rise in <paramref name="g"/>'s heights and draw in the waste ground. Draws on its own seeded stream,
    /// so nothing else the grid lays moves.</summary>
    internal static List<Town> Lay(GeneratedWorld.Grid g, GeneratedRail rail, List<GeneratedWorld.PlacedObject> objects)
    {
        var t = g.Profile.CoalTowns;
        var rng = new Random(unchecked((g.Seed * 7919) + 61));
        int want = rng.Next(t.TownsMin, Math.Max(t.TownsMin, t.TownsMax) + 1);
        var towns = new List<Town>();
        foreach (int k in Enumerable.Range(0, rail.Sidings.Count).OrderBy(_ => rng.Next()).ToList())
        {
            if (towns.Count >= want)
                break;
            var heights = g.SaveHeights();
            if (LayTown(g, rail, k, GeneratedKits.Pick(GeneratedKits.CoalTowns, t.Kits, rng), rng) is not { } town)
            {
                g.RestoreHeights(heights);
            }
            else
            {
                towns.Add(town);
                objects.AddRange(town.Models);
            }
        }
        return towns;
    }

    /// <summary>Where <paramref name="town"/>'s pole lamps would stand, in world (x, z): before the store and the church.
    /// Along the main street where <paramref name="paved"/> finds it laid, every two house pitches between the houses. They
    /// stand LampEdge off its upper edge, the road <paramref name="half"/> wide either side. Then, in each other row, between
    /// a house and the next, from its second house and every <see cref="LampEvery"/>th after. The placer keeps those on
    /// clear ground (<see cref="GeneratedSettlements.Lamps"/>).</summary>
    internal static IEnumerable<Vector2> Lamps(Town town, float half, Func<Vector2, bool> paved)
    {
        Vector2 World(float u, float v) => town.Origin + (town.Along * u) + (town.Up * v);
        foreach (var m in town.Models.Where(m => GeneratedModels.BaseOf(m.Name) is "company_store" or "church"))
        {
            var q = new Vector2(m.Position.X, m.Position.Z) - town.Origin;
            yield return World(q.Dot(town.Along), q.Dot(town.Up) - Foot(m.Name).Z1 - LampFront);
        }
        var street = new List<Vector2>();
        if (town.Street.Count >= 2)
        {
            // The rows' houses stand on one grid a pitch apart, so a lamp midway between two slots stands between houses.
            float first = town.Rows[0][0].GetCenter().X + (0.5f * HousePitch);
            foreach (float u in Enumerable.Range(-RowMost, 2 * RowMost).Select(k => first + (2f * HousePitch * k)).Where(u => u > town.Street[0].X && u < town.Street[^1].X))
            {
                float v = Middle(town.Street, u);
                if (paved(World(u, v)))
                    street.Add(World(u, v + half + LampEdge));
            }
        }
        for (int r = 0; r < town.Rows.Count; r++)
        {
            var row = town.Rows[r];
            for (int k = 1; k < row.Count && !(r == 1 && street.Count > 0); k += LampEvery)
            {
                var (a, b) = (row[k], row[Math.Min(k + 1, row.Count - 1)]);
                yield return World(0.5f * (a.GetCenter().X + b.GetCenter().X), Math.Min(a.Position.Y, b.Position.Y) - LampFront);
            }
        }
        foreach (var p in street)
            yield return p;
    }

    // The main street's middle at u along, between its stations.
    private static float Middle(IReadOnlyList<Vector2> street, float u)
    {
        int i = Math.Clamp(street.Count(s => s.X <= u) - 1, 0, street.Count - 2);
        return Mathf.Lerp(street[i].Y, street[i + 1].Y, Math.Clamp((u - street[i].X) / (street[i + 1].X - street[i].X), 0f, 1f));
    }

    // The heap cut's corner nearest a world point. The map's low corner lies on that lattice.
    private static Vector2 Corner(Vector2 p) => (p / HeapCutMetres).Round() * HeapCutMetres;

    // One cut cell's step along the crest: x, z or the cells' diagonal, whichever lies nearest the axis. The cut draws a
    // crest on those lines exactly, so it stays straight.
    private static Vector2 CrestStep(Vector2 axis) =>
        new[] { new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) }.MaxBy(s => MathF.Abs(axis.Dot(s.Normalized()))) * HeapCutMetres;

    // A building or car stands by its file's origin, which its footprint is about.
    private static GeneratedModels.Footing Foot(string model) => GeneratedModels.FootingOf(model)!;

    // One town of a kit's models at siding k, or null where its works, depot, houses or a heap find no room. Lay restores the heights then.
    private static Town? LayTown(GeneratedWorld.Grid g, GeneratedRail rail, int k, GeneratedKits.CoalTown kit, Random rng)
    {
        var t = g.Profile.CoalTowns;
        var s = rail.Sidings[k];
        var d = new Vector2(MathF.Cos(Mathf.DegToRad(s.Heading)), MathF.Sin(Mathf.DegToRad(s.Heading)));
        var plan = new Plan(g, rail, new Vector2(s.Middle.X, s.Middle.Z), d, new Vector2(-d.Y, d.X) * s.Side, s.Middle.Y);
        float half = 0.5f * s.Length;
        int o = plan.O;

        // The mine: the tipple near the siding's outer end, its slate conveyor running on past the end. Its middle track lies
        // on the siding, else on the main line with the siding under its uphill track, the first keeping its feet grounded.
        // The headframe and powerhouse stand at the generator's offsets up toward the ridge, the vent house and portal beside.
        float ut = o * (half - 30f);
        var mine = GeneratedKits.Mines[kit.Mine];
        float? found = new[] { 0f, -GeneratedRail.SidingOffset }.Cast<float?>().FirstOrDefault(v => plan.Tipple(mine[0].Model, ut, v!.Value));
        if (found is not { } vt)
            return null;
        // The headframe, where the coal comes up, takes the waste ground beside the tipple's.
        if (!mine.Skip(1).All(p => plan.Building(p.Model, ut + (o * p.Offset.X), vt - p.Offset.Y, t.WorksRise, apart: false, works: p == mine[1])))
            return null;
        _ = new[] { 100f, 130f }.Any(v => plan.Building(kit.Vent, ut - (o * 60f), vt + v, t.WorksRise));
        _ = new[] { 150f, 180f, 210f }.Any(v => plan.Building(kit.Portal, ut - (o * 20f), vt + v, t.WorksRise));
        // The rows begin WorksKeep inward of the mine's innermost part, so no house stands among the works.
        float inward = plan.Footprints.Max(f => MathF.Max(-o * f.Position.X, -o * f.End.X)) + WorksKeep;

        // Hoppers: loaded under the tipple, a string of empties waiting inward of it, on some sidings an engine at their head.
        // The cars stand coupled; the engine's tender meets the last car and its pilot faces on down the siding.
        float pitch = Foot(kit.Empty).X1 - Foot(kit.Empty).X0 - GeneratedModels.CouplerOverlap;
        foreach (float x in new[] { -pitch, 0f, pitch })
            plan.Car(kit.Loaded, ut + (o * x));
        float at = ut - (o * 2f * pitch);
        for (int n = rng.Next(3, 7); n > 0 && MathF.Abs(at) < half - 7f; n--, at -= o * pitch)
            plan.Car(kit.Empty, at);
        float engine = at + (o * pitch) - (o * (Foot(kit.Empty).X1 - Foot(kit.Engine).X0 - GeneratedModels.CouplerOverlap));
        if (rng.Next(2) == 0 && MathF.Abs(engine) < half - 13f)
            plan.Car(kit.Engine, engine, reverse: o > 0);

        // By the track, a metre off its bed: the depot and the water tower. Above them on the street, the store and church.
        float bed = rail.HalfWidth + GeneratedRail.Shoulder + 1f;
        if (!new[] { 25f, 60f, -5f }.Any(u => plan.Building(kit.Depot, -o * u, bed + Foot(kit.Depot).Z1, t.Rise)))
            return null;
        _ = new[] { half - 20f, half - 50f }.Any(u => plan.Building(kit.WaterTower, -o * u, bed + Foot(kit.WaterTower).Z1, t.Rise));
        _ = new[] { 0f, 30f, -30f, 60f }.Any(u => plan.Building(kit.Store, -o * u, 34f + Foot(kit.Store).Z1, t.Rise));
        _ = new[] { 60f, 95f, 130f, -40f }.Any(u => plan.Building(kit.Church, -o * u, 36f + Foot(kit.Church).Z1, t.Rise));

        // Rows of one house apiece, each bending up or down the slope to keep its first house's height, along the contour.
        // The second row stands clear of the main street along the first's backs.
        int rows = rng.Next(t.RowsMin, Math.Max(t.RowsMin, t.RowsMax) + 1), houses = 0;
        float edge = (0.5f * g.Profile.Roads.Width) + GeneratedCamps.StreetKeep + StreetSlack;
        var laid = new List<IReadOnlyList<Rect2>>();
        for (int r = 0; r < rows; r++)
        {
            var row = new List<Rect2>();
            string model = kit.Houses[rng.Next(kit.Houses.Length)];
            float vr = RowFront + (r * RowPitch) + Foot(model).Z1;
            float? level = null;
            int placed = 0;
            for (float tu = 10f - half; tu <= half + RowReach && placed < RowMost; tu += HousePitch)
            {
                var slot = plan.Box(model, -o * tu, vr);
                if (MathF.Min(-o * slot.Position.X, -o * slot.End.X) < inward)
                    continue;
                float lowest = r == 1 && laid[0].Count > 0 ? Street(laid[0], slot.Position.X - StreetReach, slot.End.X + StreetReach, edge) + edge + Foot(model).Z1 : float.MinValue;
                var tries = new[] { 0f, -4f, 4f, -8f, 8f, -12f, 12f }.Select(dv => Math.Max(vr + dv, lowest)).Distinct();
                if (level is { } h)
                    tries = tries.OrderBy(v => MathF.Abs(plan.Ground(-o * tu, v) - h));
                foreach (float v in tries)
                {
                    if (plan.Building(model, -o * tu, v, t.Rise))
                    {
                        level ??= plan.Ground(-o * tu, v);
                        row.Add(plan.Footprints[^1]);
                        placed++;
                        break;
                    }
                }
            }
            houses += placed;
            laid.Add(row);
        }
        if (houses < 4)
            return null;

        // The main street's stations every half a house pitch along the first two rows, from end to end.
        var street = new List<Vector2>();
        if (laid.Count > 1 && laid[0].Count > 0)
        {
            float u0 = laid[0].Concat(laid[1]).Min(f => f.Position.X), u1 = laid[0].Concat(laid[1]).Max(f => f.End.X);
            int n = Math.Max(1, (int)MathF.Round(2f * (u1 - u0) / HousePitch));
            for (int i = 0; i <= n; i++)
                street.Add(new Vector2(u0 + ((u1 - u0) * i / n), Street(laid[0], u0 + ((u1 - u0) * i / n), u0 + ((u1 - u0) * i / n), edge)));
        }

        // The heaps past the works, the first nearest the conveyor's dump tower, which smokes.
        var tower = new Vector2(ut + (o * 56f), vt + 22f);
        var heaps = new List<Heap>();
        int want = rng.Next(t.HeapsMin, Math.Max(t.HeapsMin, t.HeapsMax) + 1);
        var spots = new List<Vector2>();
        for (float a = -60f; a <= 420f; a += 30f)
        {
            for (float v = 60f; v <= 420f; v += 30f)
                spots.Add(new Vector2(ut + (o * a), v));
        }
        spots = spots.OrderBy(p => p.DistanceTo(tower) + (40f * (float)rng.NextDouble())).ToList();
        for (int h = 0; h < want; h++)
        {
            // One draw for both, so every heap keeps the tip's slope.
            float size = (float)rng.NextDouble();
            float radius = Mathf.Lerp(t.HeapRadiusMin, t.HeapRadiusMax, size), height = Mathf.Lerp(t.HeapHeightMin, t.HeapHeightMax, size);
            float reach = rng.NextDouble() < t.RidgeShare ? radius * Mathf.Lerp(0.8f, 1.5f, (float)rng.NextDouble()) : 0f;
            float turn = Mathf.DegToRad(Mathf.Lerp(-25f, 25f, (float)rng.NextDouble()));
            var step = CrestStep(new Vector2((d.X * MathF.Cos(turn)) - (d.Y * MathF.Sin(turn)), (d.X * MathF.Sin(turn)) + (d.Y * MathF.Cos(turn))));
            int steps = (int)MathF.Round(reach / step.Length());
            foreach (var spot in spots)
            {
                // The top and the crest's ends on the cut's corners, so the drawn ground comes to the heap's point or crest.
                var c = Corner(plan.World(spot.X, spot.Y));
                var heap = new Heap(c - (step * steps), c + (step * steps), radius, height);
                if (heaps.All(e => Apart(e, heap)) && plan.HeapFits(heap))
                {
                    heaps.Add(heap);
                    break;
                }
            }
        }
        if (heaps.Count == 0)
            return null;

        // The heaps' quads kept clear, and coal waste under the works' buildings. The grid lifts the heaps once every town is laid.
        plan.Culm(heaps);
        // The first crest's middle is a cut corner, where the drawn top stands the heap's height over the ground.
        var top = 0.5f * (heaps[0].A + heaps[0].B);
        return new Town(k, plan.Origin, d, plan.Up, plan.Models, heaps, new Vector3(top.X, g.HeightAt(top.X, top.Y) + heaps[0].Height, top.Y),
            plan.Footprints, g.Profile.CoalTowns.ForestClear)
        { Rows = laid, Street = street };
    }

    // The highest the main street's middle runs from u0 to u1 along. It keeps edge metres over every back of the row
    // below, falling StreetSlope a metre along off each. Past the row's ends it runs on level.
    private static float Street(IReadOnlyList<Rect2> below, float u0, float u1, float edge)
    {
        float lo = below.Min(f => f.Position.X), hi = below.Max(f => f.End.X);
        (u0, u1) = (Math.Clamp(u0, lo, hi), Math.Clamp(u1, lo, hi));
        return below.Max(f => f.End.Y - (StreetSlope * Math.Max(0f, Math.Max(f.Position.X - u1, u0 - f.End.X)))) + edge;
    }

    // Whether two heaps' feet keep apart.
    private static bool Apart(Heap a, Heap b) => Segment(a.A, a.B, b.A, b.B) > a.Radius + b.Radius + 20f;

    // The least distance between two segments, sampled finely enough for a heap's ridge.
    private static float Segment(Vector2 a0, Vector2 a1, Vector2 b0, Vector2 b1) =>
        Enumerable.Range(0, 17).Min(i => Heap.ToSegment(a0.Lerp(a1, i / 16f), b0, b1));

    /// <summary>A spoil heap: its crest from <see cref="A"/> to <see cref="B"/> (one point for a cone). Its foot lies
    /// <see cref="Radius"/> metres out from the crest, which stands <see cref="Height"/> metres over the ground beneath.</summary>
    public readonly record struct Heap(Vector2 A, Vector2 B, float Radius, float Height)
    {
        /// <summary>Metres a world point stands raised by the heap: the full height on the crest, none at the foot. The fall
        /// is a little steeper near the top, as a tipped cone's is.</summary>
        public float LiftAt(Vector2 p)
        {
            float x = ToSegment(p, A, B) / Radius;
            return x >= 1f ? 0f : Height * MathF.Pow(1f - x, 1.15f);
        }

        /// <summary>The mesh quads (qx, qz) of <paramref name="g"/> the heap's foot reaches into, which its cut draws, or
        /// those reached <paramref name="past"/> metres beyond the foot.</summary>
        public IEnumerable<(int Qx, int Qz)> Quads(GeneratedWorld.Grid g, float past = 0f)
        {
            var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
            var b = new Rect2(A, Vector2.Zero).Expand(B).Grow(Radius + past);
            for (int qz = (int)MathF.Floor((b.Position.Y - low.Y) / Q); qz <= (int)MathF.Floor((b.End.Y - low.Y) / Q); qz++)
            {
                for (int qx = (int)MathF.Floor((b.Position.X - low.X) / Q); qx <= (int)MathF.Floor((b.End.X - low.X) / Q); qx++)
                {
                    // Half a quad's diagonal past the foot from its middle: any part of it may lie inside.
                    if (ToSegment(low + (new Vector2(qx + 0.5f, qz + 0.5f) * Q), A, B) < Radius + past + (0.7072f * Q))
                        yield return (qx, qz);
                }
            }
        }

        /// <summary>Metres a world point stands inside the heap's coal waste, which reaches a cell (<see cref="HeapCutMetres"/>)
        /// past the foot; negative outside it.</summary>
        public float Ring(Vector2 p) => Radius + HeapCutMetres - ToSegment(p, A, B);

        internal static float ToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float len = ab.LengthSquared();
            return p.DistanceTo(len <= 0f ? a : a + (ab * Math.Clamp((p - a).Dot(ab) / len, 0f, 1f)));
        }
    }

    /// <summary>One coal town at a siding: the siding's index, its middle and the frame there. <see cref="Along"/> follows the
    /// siding and <see cref="Up"/> leaves the main line uphill. Then the models it placed and its heaps, the
    /// first smoking at <see cref="Smoke"/>. Its buildings' footprints are in that frame (u along, v up).</summary>
    public sealed record Town(int Siding, Vector2 Origin, Vector2 Along, Vector2 Up, IReadOnlyList<GeneratedWorld.PlacedObject> Models,
        IReadOnlyList<Heap> Heaps, Vector3 Smoke, IReadOnlyList<Rect2> Footprints, float Clear) : TakenGround.IPlace
    {
        /// <inheritdoc/>
        public bool IsTown => true;

        /// <summary>Each row of company houses up from the siding, nearest first: its houses' footprints in the frame, along it.</summary>
        public IReadOnlyList<IReadOnlyList<Rect2>> Rows { get; init; } = Array.Empty<IReadOnlyList<Rect2>>();

        /// <summary>The main street's middle along the first row's backs, its stations in the frame by u; empty in a town of one row.</summary>
        public IReadOnlyList<Vector2> Street { get; init; } = Array.Empty<Vector2>();

        /// <summary>The siding's heading, degrees from world x toward z.</summary>
        public float Heading => Mathf.RadToDeg(MathF.Atan2(Along.Y, Along.X));

        /// <summary>The world box holding every footprint and heap foot, grown by the forest's clearing and its fray.</summary>
        public Rect2 Bounds { get; } = Footprints.Select(f => new Rect2(Origin + (Along * f.Position.X) + (Up * f.Position.Y), Vector2.Zero)
                .Expand(Origin + (Along * f.End.X) + (Up * f.Position.Y)).Expand(Origin + (Along * f.Position.X) + (Up * f.End.Y)).Expand(Origin + (Along * f.End.X) + (Up * f.End.Y)))
            .Concat(Heaps.Select(h => new Rect2(h.A, Vector2.Zero).Expand(h.B).Grow(h.Radius)))
            .Aggregate((a, b) => a.Merge(b)).Grow(Clear + 40f);

        /// <summary>Metres from a world point to the nearest building footprint or heap foot, 0 inside one.</summary>
        public float Distance(Vector2 p)
        {
            var q = p - Origin;
            float u = q.Dot(Along), v = q.Dot(Up), best = float.MaxValue;
            foreach (var f in Footprints)
            {
                float du = Math.Max(Math.Max(f.Position.X - u, u - f.End.X), 0f), dv = Math.Max(Math.Max(f.Position.Y - v, v - f.End.Y), 0f);
                best = Math.Min(best, MathF.Sqrt((du * du) + (dv * dv)));
            }
            foreach (var h in Heaps)
                best = Math.Min(best, Math.Max(Heap.ToSegment(p, h.A, h.B) - h.Radius, 0f));
            return best;
        }
    }

    // A town being planned in its siding's frame: u along the siding from its middle, v away from the main line. Buildings
    // face the track. A model's +x then runs along O times u.
    private sealed class Plan
    {
        private readonly GeneratedWorld.Grid _g;
        private readonly GeneratedRail _rail;
        private readonly Vector2 _along;
        private readonly float _y, _face;

        // The footprints of the works' buildings, which take the coal waste ground.
        private readonly List<Rect2> _works = new();

        public Plan(GeneratedWorld.Grid g, GeneratedRail rail, Vector2 origin, Vector2 along, Vector2 up, float y)
        {
            (_g, _rail, Origin, _along, Up, _y) = (g, rail, origin, along, up, y);
            // The heading whose +z is -up: the front toward the track.
            _face = Mathf.RadToDeg(MathF.Atan2(up.X, -up.Y));
            O = new Vector2(MathF.Cos(Mathf.DegToRad(_face)), MathF.Sin(Mathf.DegToRad(_face))).Dot(along) > 0f ? 1 : -1;
        }

        public Vector2 Origin { get; }

        public Vector2 Up { get; }

        public int O { get; }

        public List<GeneratedWorld.PlacedObject> Models { get; } = new();

        public List<Rect2> Footprints { get; } = new();

        public Vector2 World(float u, float v) => Origin + (_along * u) + (Up * v);

        public float Ground(float u, float v)
        {
            var p = World(u, v);
            return _g.HeightAt(p.X, p.Y);
        }

        // The tipple at (u, v) over the siding and the main line, on the siding's level. A foot on either track's crest stands
        // on the ballast the track draws. Any other needs ground within its pad's height below and the works' rise above.
        public bool Tipple(string model, float u, float v)
        {
            var box = Box(model, u, v);
            float crest = _rail.HalfWidth, level = _y - PadSink;
            var low = new Vector2(_g.Centre.X - _g.HalfExtent, _g.Centre.Y - _g.HalfExtent);
            var feet = new List<Vector2>();
            foreach (var foot in TippleFeet)
            {
                var p = World(u + (O * foot.X), v - foot.Y);
                float across = v - foot.Y;
                if (MathF.Abs(across) <= crest || MathF.Abs(across + GeneratedRail.SidingOffset) <= crest)
                    continue;
                if (!Clear(p, false) || _g.HeightAt(p.X, p.Y) > _y + _g.Profile.CoalTowns.WorksRise)
                    return false;
                feet.Add(p);
            }

            // Its floors and conveyor span ground no foot stands on, which may be taken or a wash.
            for (float x = box.Position.X; x <= box.End.X; x += 4f)
            {
                for (float y = box.Position.Y; y <= box.End.Y; y += 4f)
                {
                    if (World(x, y) is var p && (Taken(p) || !_g.UnbuiltAt(p.X, p.Y, Gap)))
                        return false;
                }
            }

            // The pad: each quad under a foot standing too high is filled to the yard's level. A vertex rising more than
            // PadFill refuses the tipple.
            var quads = feet.Where(p => _g.HeightAt(p.X, p.Y) < _y - FootDrop)
                .Select(p => new Rect2(low + (new Vector2(MathF.Floor((p.X - low.X) / Q), MathF.Floor((p.Y - low.Y) / Q)) * Q), new Vector2(Q, Q)))
                .Distinct().ToList();
            foreach (var q in quads)
            {
                if (new[] { q.Position, q.End, new Vector2(q.Position.X, q.End.Y), new Vector2(q.End.X, q.Position.Y) }.Any(c => level - _g.HeightAt(c.X, c.Y) > PadFill))
                    return false;
            }
            foreach (var q in quads)
                _g.Reshape(q.Grow(0.5f), (_, _, h) => Math.Max(h, level));
            if (feet.Any(p => _g.HeightAt(p.X, p.Y) < _y - FootDrop))
                return false;
            Add(model, u, v, _y, _face, box);
            _works.Add(box);
            return true;
        }

        // A car on the siding at u, standing on its rails.
        public void Car(string model, float u, bool reverse = false)
        {
            var p = World(u, 0f);
            Models.Add(new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, model, new Vector3(p.X, _y, p.Y),
                Mathf.RadToDeg(MathF.Atan2(_along.Y, _along.X)) + (reverse ? 180f : 0f), Foot(model).Half.X, Origin: true));
        }

        // A building facing the track at (u, v), if its footprint is clear and rises no more than rise metres. Unless it is
        // a part of the mine, whose files meet, it keeps apart from the others. Its lowest point rests on the ground, as
        // GeneratedWorld.Stand rests a model. The works take the coal waste ground.
        public bool Building(string model, float u, float v, float rise, bool apart = true, bool works = false)
        {
            var box = Box(model, u, v);
            if (apart && Footprints.Any(f => f.Intersects(box.Grow(Gap))))
                return false;
            float lo = float.MaxValue, hi = float.MinValue;
            int nu = (int)MathF.Ceiling(box.Size.X / 4f), nv = (int)MathF.Ceiling(box.Size.Y / 4f);
            for (int j = 0; j <= nv; j++)
            {
                for (int i = 0; i <= nu; i++)
                {
                    var p = World(box.Position.X + (box.Size.X * i / nu), box.Position.Y + (box.Size.Y * j / nv));
                    if (!Clear(p, true))
                        return false;
                    float h = _g.HeightAt(p.X, p.Y);
                    (lo, hi) = (Math.Min(lo, h), Math.Max(hi, h));
                }
            }
            if (hi - lo > rise)
                return false;
            Add(model, u, v, lo, _face, box);
            if (works)
                _works.Add(box);
            return true;
        }

        // Whether a heap's foot keeps off the rail, the water, rock, pads, pins and the map's edge, and a quad's diagonal off
        // every footprint. Its ground must lie near level, so the heap stands out of it.
        public bool HeapFits(Heap heap)
        {
            float keep = heap.Radius + MeshReach;
            if (Footprints.Any(f => Corners(f).Any(c => Heap.ToSegment(c, heap.A, heap.B) < keep)
                || Heap.ToSegment(World(f.GetCenter().X, f.GetCenter().Y), heap.A, heap.B) < keep))
                return false;
            float lo = float.MaxValue, hi = float.MinValue;
            var bounds = new Rect2(heap.A, Vector2.Zero).Expand(heap.B).Grow(heap.Radius + 24f);
            for (float z = bounds.Position.Y; z <= bounds.End.Y; z += 16f)
            {
                for (float x = bounds.Position.X; x <= bounds.End.X; x += 16f)
                {
                    var p = new Vector2(x, z);
                    float r = Heap.ToSegment(p, heap.A, heap.B) - heap.Radius;
                    if (r > 24f)
                        continue;
                    if (!Clear(p, false) || _rail.Nearest(x, z, HeapRail) != null || _g.Pinned.Any(b => b.Grow(HeapPinKeep).HasPoint(p)) || _g.Taken.Near(p, HeapPinKeep)
                        || (_g.Lines is { } lines && lines.NearestBank(x, z) is { } n && n.Line.Kind != GeneratedLines.LineKind.Rail && n.Distance - (0.5f * n.Point.Width) < 40f))
                        return false;
                    if (r <= 0f)
                    {
                        float h = _g.HeightAt(x, z);
                        (lo, hi) = (Math.Min(lo, h), Math.Max(hi, h));
                    }
                }
            }
            // The ground under it spreads less than half its height, so a slope never swallows its uphill flank.
            if (hi - lo > 0.5f * heap.Height)
                return false;

            // Its quads are cut and cleared, so none may hold a survey field or a track, which the samples above could step over.
            if (heap.Quads(_g).Any(q => _g.FieldAt(q.Qx, q.Qz) != GeneratedWorld.Field.None || new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.Any(s => _g.TrackAt(q.Qx, q.Qz, s.Item1, s.Item2)) || _g.RoadsOn(q.Qx, q.Qz).Length > 0))
                return false;

            // No crest end in a hollow deeper than a quarter of its height under the ground beside the foot, so it reads as a heap.
            var side = (heap.A == heap.B ? Vector2.Right : (heap.B - heap.A).Normalized()).Orthogonal() * (heap.Radius + 20f);
            return new[] { heap.A, heap.B }.All(e => (0.5f * (_g.HeightAt(e.X + side.X, e.Y + side.Y) + _g.HeightAt(e.X - side.X, e.Y - side.Y))) - _g.HeightAt(e.X, e.Y) <= 0.25f * heap.Height);
        }

        // Yards the quads a heap cuts, so no tree or stone stands on them. They stay ungravelled: the cut draws
        // the waste to the heap's foot. Under the tipple and headframe only the middle's quad is gravelled, so the waste stays off the houses.
        public void Culm(List<Heap> heaps)
        {
            foreach (var (qx, qz) in heaps.SelectMany(h => h.Quads(_g)).Distinct().OrderBy(m => m))
                _g.Yard(qx, qz, gravel: false);
            var low = new Vector2(_g.Centre.X - _g.HalfExtent, _g.Centre.Y - _g.HalfExtent);
            foreach (var c in _works.Select(f => World(f.GetCenter().X, f.GetCenter().Y)))
            {
                int qx = (int)MathF.Floor((c.X - low.X) / Q), qz = (int)MathF.Floor((c.Y - low.Y) / Q);

                // A quad draws one gravel and its neighbours' spill, so none within two quads of a farm's yard (Grid.WasteAt).
                if (!Enumerable.Range(0, 25).Any(k => _g.GravelAt(qx + (k % 5) - 2, qz + (k / 5) - 2) && !_g.WasteAt(qx + (k % 5) - 2, qz + (k / 5) - 2)))
                    _g.Yard(qx, qz, waste: true);
            }
        }

        // A model's footprint in the frame, facing the track from (u, v).
        public Rect2 Box(string model, float u, float v)
        {
            var b = Foot(model);
            float u0 = O > 0 ? u + b.X0 : u - b.X1;
            return new Rect2(u0, v - b.Z1, b.X1 - b.X0, b.Z1 - b.Z0);
        }

        // Whether a world point is inside the map's inner square, off water, rock, pads, the places taken and the survey's fields
        // and tracks. It is off washes, landforms and standing models too (Grid.UnbuiltAt).
        // A building also keeps off pins, the rail's beds and the water's edge. The sidings keep the coal towns apart.
        private bool Clear(Vector2 p, bool building)
        {
            float inner = _g.HalfExtent - _g.BorderMetres - Q;
            if (MathF.Abs(p.X - _g.Centre.X) > inner || MathF.Abs(p.Y - _g.Centre.Y) > inner || _g.WaterAt(p.X, p.Y) || _g.PadAt(p.X, p.Y)
                || (_g.Face?.RockAt(p.X, p.Y) ?? _g.RockAt(p.X, p.Y)) || Taken(p)
                || !_g.UnbuiltAt(p.X, p.Y, Gap))
                return false;
            if (!building)
                return true;
            return !(_g.Lines?.OnBed(p.X, p.Y) ?? false) && _rail.Nearest(p.X, p.Y, RailKeep) == null && !_g.Pinned.Any(b => b.Grow(PinKeep).HasPoint(p))
                && !(_g.Lines?.NearestBank(p.X, p.Y) is { } n && n.Line.Kind != GeneratedLines.LineKind.Rail && n.Distance - (0.5f * n.Point.Width) < WaterKeep);
        }

        private bool Taken(Vector2 p) => _g.Taken.Near(p, PinKeep) || _g.Taken.Survey.Holds(p, 0f);

        private IEnumerable<Vector2> Corners(Rect2 f) => new[]
        {
            World(f.Position.X, f.Position.Y), World(f.End.X, f.Position.Y), World(f.Position.X, f.End.Y), World(f.End.X, f.End.Y),
        };

        private void Add(string model, float u, float v, float y, float heading, Rect2 box)
        {
            var p = World(u, v);
            Models.Add(new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, model, new Vector3(p.X, y, p.Y), heading,
                Foot(model).Reach, Origin: true));
            Footprints.Add(box);
        }
    }
}
