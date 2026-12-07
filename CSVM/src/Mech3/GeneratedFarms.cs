using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// Valley farms on a ridge-and-valley world (PLAN-appalachia-biome F15), laid on their own seeded stream after the coal
/// towns. Each valley floor line is farmed in a chain of blocks, each side, whose end sides lie on the floor's normals.
/// A block is cut into strips of varied width across the valley, filled with fields of the profile's field grounds or
/// pasture and hedged. A lane runs along the floor, and a farmstead stands up a lane from it. Plots are
/// convex outlines the ground mesh cuts along (<see cref="GeneratedWorld"/>); module entry docs/architecture/Mech3.md.
/// </summary>
public static class GeneratedFarms
{
    // TUNE. Metres between the samples a strip's ground is tested at, along and across it.
    private const float Step = 16f;

    // Metres between a lane's samples, under a creek's width.
    private const float LaneStep = 4f;

    // Metres between the valley floor line's points (ParallelRidges.ValleyLine).
    private const float FloorStep = 64f;

    // Metres a field keeps past a base pad's apron (1.15 times its radius).
    private const float PadKeepMetres = 20f;

    // The tangent a field's ground may rise past MaxSlope between the samples its strips were laid on, read every 8 m inside it.
    private const float SlopeGrace = 0.02f;

    // The most an end side may lean along the floor per metre across it: tan 31 degrees.
    private const float MaxSkew = 0.6f;

    // The farmstead's yard in its own frame (x from, x to, z from, z to), front along +z toward the valley floor. It holds
    // the FARMSTEAD parts' boxes in farms.py, the bank barn's ramp at the back.
    private static readonly (float X0, float X1, float Z0, float Z1) Yard = (-38f, 38f, -68f, 28f);

    // Each farmstead part's reach from its point, metres, for the placed object's radius.
    private static readonly Dictionary<string, float> Reaches = new(StringComparer.Ordinal)
    {
        ["farmhouse"] = 9f,
        ["bank_barn"] = 16f,
        ["springhouse"] = 4f,
        ["pump_trough"] = 2f,
        ["silo"] = 4f,
        ["corn_crib"] = 5f,
        ["wagon_shed"] = 7f,
        ["chicken_house"] = 5f,
        ["fence_split"] = 12f,
        ["fence_wire"] = 12f,
    };

    /// <summary>What a plot grows: pasture, a field ground by <see cref="GeneratedWorld.Field"/>'s numbering, a lane, a hedge between
    /// strips or a farmstead's yard.</summary>
    public enum Crop
    {
        Pasture,
        WheatRipe,
        WheatYoung,
        Fallow,
        Stubble,
        Corn,
        Hay,
        Lane,
        Hedge,
        Yard,

        /// <summary>A camp's packed dirt (<see cref="GeneratedCamps"/>), drawn as a yard is in the camps' own ground.</summary>
        Dirt,
    }

    /// <summary>Lays the farm blocks along <paramref name="g"/>'s valley floors and appends their farmsteads to
    /// <paramref name="objects"/>, keeping off the plots in <paramref name="keeps"/>. Draws on its own seeded stream, so
    /// nothing else the grid lays moves.</summary>
    internal static List<Farm> Lay(GeneratedWorld.Grid g, List<GeneratedWorld.PlacedObject> objects, IReadOnlyList<Plot> keeps, IReadOnlyList<Plot> paths)
    {
        var t = g.Profile.Farms;
        var rng = new Random(unchecked((g.Seed * 7919) + 67));
        var taken = new PlotIndex();
        foreach (var keep in keeps)
            taken.Add(keep);
        foreach (var path in paths)
            taken.AddCrossable(path);
        var blocks = new List<Farm>();
        int farmsteads = 0;
        foreach (var valley in g.ValleyLines)
        {
            foreach (float side in new[] { 1f, -1f })
            {
                // The first farmstead of a chain comes early, so a short valley still holds one.
                float since = t.FarmsteadSpacing * (float)rng.NextDouble();
                Vector2? lane = null;
                var floor = valley.Floor;
                for (int i = 1; i + 3 < floor.Count;)
                {
                    int j = Math.Min(i + Math.Max(2, (int)MathF.Round(Mathf.Lerp(t.BlockMin, t.BlockMax, (float)rng.NextDouble()) / FloorStep)), floor.Count - 2);
                    bool farmstead = since >= t.FarmsteadSpacing && farmsteads < t.FarmsMax;
                    // Where no block fits, two half blocks try the stretch, so smaller infill farms the floor between.
                    var tries = j - i >= 4 ? new[] { (i, j), (i, (i + j) / 2), ((i + j) / 2, j) } : new[] { (i, j) };
                    bool laid = false;
                    since += (j - i) * FloorStep;
                    foreach (var (a, b) in tries)
                    {
                        if (laid)
                            break;
                        var block = LayBlock(g, floor, a, b, side, rng, taken, farmstead, ref lane);
                        if (block == null)
                            continue;
                        laid = b - a == j - i;
                        blocks.Add(block);
                        if (block.Models.Count > 0)
                        {
                            farmsteads++;
                            objects.AddRange(block.Models);
                            since = 0f;
                            farmstead = false;
                        }
                    }
                    i = j;
                }
            }
        }

        // Each field's sides open to the meadow, once every plot is laid; a rim fades the meadow in over those alone.
        var all = new PlotIndex();
        foreach (var plot in blocks.SelectMany(b => b.Plots).Concat(paths))
            all.Add(plot);
        return blocks.ConvertAll(b => b with { Plots = b.Plots.Select(p => p.Field ? p with { Open = OpenSides(p, all) } : p).ToList() });
    }

    /// <summary>Each mesh quad (qz * quads + qx) a plot's bounds reach, grown by <paramref name="grow"/> metres, with the
    /// plots there; with <paramref name="only"/> just that kind's.</summary>
    internal static Dictionary<int, Plot[]> Index(GeneratedWorld.Grid g, IReadOnlyList<Farm> farms, float grow = 0f, Crop? only = null)
    {
        var on = new Dictionary<int, List<Plot>>();
        float q = GeneratedWorld.MeshMetres, x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        foreach (var plot in farms.SelectMany(f => f.Plots).Where(p => only == null || p.Crop == only))
        {
            var b = plot.Bounds.Grow(grow);
            for (int qz = (int)MathF.Floor((b.Position.Y - z0) / q); qz <= (int)MathF.Floor((b.End.Y - z0) / q); qz++)
            {
                for (int qx = (int)MathF.Floor((b.Position.X - x0) / q); qx <= (int)MathF.Floor((b.End.X - x0) / q); qx++)
                {
                    int k = (qz * g.Quads) + qx;
                    (on.TryGetValue(k, out var list) ? list : on[k] = new List<Plot>()).Add(plot);
                }
            }
        }
        return on.ToDictionary(e => e.Key, e => e.Value.ToArray());
    }

    /// <summary>A lane plot <paramref name="half"/> metres either side of the segment from <paramref name="a"/> to <paramref name="b"/>.</summary>
    internal static Plot Segment(Vector2 a, Vector2 b, float half)
    {
        var d = (b - a).Normalized();
        var n = new Vector2(-d.Y, d.X) * half;
        return Plot.Of(new[] { a - n, b - n, b + n, a + n }, Crop.Lane, Colors.White, d);
    }

    // Per side of a plot, whether two of three points 6 m past it lie in no plot. A narrower gap to the next plot takes no
    // rim, so the meadow between draws as a clean straight margin.
    private static bool[] OpenSides(Plot p, PlotIndex all) => Enumerable.Range(0, p.Corners.Length).Select(k =>
    {
        var a = p.Corners[k];
        var d = p.Corners[(k + 1) % p.Corners.Length] - a;
        var outward = new Vector2(d.Y, -d.X).Normalized() * 6f;
        return new[] { 0.25f, 0.5f, 0.75f }.Count(f => !all.Holds(a + (d * f) + outward, 0f)) >= 2;
    }).ToArray();

    // One block on floor points i to j of a valley, on the given side; null where no field fits.
    private static Farm? LayBlock(GeneratedWorld.Grid g, IReadOnlyList<Vector3> floor, int i, int j, float side, Random rng, PlotIndex taken,
        bool farmstead, ref Vector2? laneEnd)
    {
        var t = g.Profile.Farms;
        Vector2 P(int k) => new(floor[k].X, floor[k].Z);
        Vector2 Dir(int k) => (P(Math.Min(k + 1, floor.Count - 1)) - P(Math.Max(k - 1, 0))).Normalized();
        var along = (P(j) - P(i)).Normalized();
        var frame = new Frame(P(i), along, new Vector2(-along.Y, along.X) * side);
        float len = (P(j) - P(i)).Length();
        float Spine(float u) => Mathf.Lerp(floor[i].Y, floor[j].Y, Math.Clamp(u / len, 0f, 1f));

        // The end sides lie on the floor's normals at the block's ends, so the next block's first side is this one's last.
        float EndSkew(Vector2 d)
        {
            var n = new Vector2(-d.Y, d.X) * side;
            float nv = n.Dot(frame.Side);
            return nv > 0.3f ? n.Dot(frame.Along) / nv : 0f;
        }
        float s0 = EndSkew(Dir(i)), s1 = EndSkew(Dir(j));
        // A block whose end leans further draws its strips as diamonds; the infill tries its halves, straighter frames.
        if (MathF.Abs(s0) > MaxSkew || MathF.Abs(s1) > MaxSkew)
            return null;
        var sides = new List<(float U, float Skew)> { (0f, s0) };
        for (float u = 0f; ;)
        {
            float r = (float)rng.NextDouble();
            u += t.StripMin + ((t.StripMax - t.StripMin) * r * r);
            if (len - u < t.StripMin)
                break;
            float wander = ((2f * (float)rng.NextDouble()) - 1f) * t.StripWander * t.StripMin / t.Reach;
            sides.Add((u, Mathf.Lerp(s0, s1, u / len) + wander));
        }
        sides.Add((len, s1));
        if (sides.Count < 2)
            return null;
        // The strips bend together at a node every bend_step metres across the valley, each node shifted along the floor
        // by up to strip_bend. The shift eases to nothing at the end sides, which the neighbouring blocks share.
        var nodes = new float[(int)MathF.Ceiling((t.Reach + Yard.Z1 + 64f) / Math.Max(t.BendStep, 1f)) + 2];
        for (int n = 1; n < nodes.Length && t.StripBend > 0f; n++)
            nodes[n] = ((2f * (float)rng.NextDouble()) - 1f) * t.StripBend;
        float Bend(float v)
        {
            float f = Math.Clamp(v / Math.Max(t.BendStep, 1f), 0f, nodes.Length - 1.001f);
            int n = (int)f;
            return Mathf.Lerp(nodes[n], nodes[n + 1], f - n);
        }
        float Side(int k, float v) => sides[k].U + (sides[k].Skew * v) + (MathF.Sin(MathF.PI * sides[k].U / len) * Bend(v));
        float bendStep = t.StripBend > 0f ? t.BendStep : 0f;

        // A strip side holds a hedge on a share of the sides and on the block's first; the lane's side is set aside.
        int laneSide = farmstead && sides.Count > 2 ? Enumerable.Range(1, sides.Count - 2).MinBy(k => MathF.Abs(sides[k].U - (0.5f * len))) : -1;
        var hedged = Enumerable.Range(0, sides.Count).Select(k => k == 0 || (k < sides.Count - 1 && k != laneSide && rng.NextDouble() < t.HedgeShare)).ToArray();
        // The first side's hedge lies wholly in this block, as the last block's fields reach the line they share.
        float Inset(int k) => k == laneSide ? 0.5f * t.LaneWidth : hedged[k] ? (k == 0 ? t.HedgeWidth : 0.5f * t.HedgeWidth) : 0f;

        // The valley lane runs along the floor through the block, at the first offset where its whole length is open.
        float w = 0.5f * t.LaneWidth, road = -1f;
        for (float v = w; v <= 200f && road < 0f; v += 8f)
        {
            // A coarse pass on the line first: most offsets fail on it, and only a passing one pays for the lane's width.
            bool open = true;
            for (float u = 0f; u <= len && open; u += 2f * Step)
                open = Arable(g, frame.World(u + (Mathf.Lerp(s0, s1, u / len) * v), v), Spine(u), taken, slopes: false, crossing: true);
            for (float u = 0f; u <= len && open; u += LaneStep)
                open = Open(g, frame.World(u + (Mathf.Lerp(s0, s1, u / len) * v), v), frame.Side * w, Spine(u), taken, crossing: true);
            // The ends where the lane's corners lie, on the skewed end sides and past the last step.
            foreach (int k in new[] { 0, sides.Count - 1 })
                open = open && Open(g, frame.World(Side(k, v), v), 0.5f * (frame.World(Side(k, v + w), v + w) - frame.World(Side(k, v - w), v - w)), Spine(sides[k].U), taken, crossing: true);
            road = open ? v : -1f;
        }
        float start = road >= 0f ? road + w : 0f;

        var runs = Runs(g, frame, Spine, sides.Count - 1, Side, Inset, 0f, taken);
        // Fields lie either side of the valley lane, its band left clear.
        for (int k = 0; k < runs.Length && road >= 0f; k++)
            runs[k] = Cut(runs[k], road - w, road + w);
        if (runs.All(r => r.Count == 0))
            return null;

        // The farmstead stands above the lane side's two strips, at the top of their fields, facing down the valley side.
        var front = -frame.Side;
        var x = new Vector2(front.Y, -front.X);
        Vector2? yard = null;
        float vy = 0f;
        if (laneSide > 0)
        {
            float top = new[] { laneSide - 1, laneSide }.Where(k => runs[k].Count > 0).Select(k => runs[k].Max(r => r.To)).DefaultIfEmpty(-1f).Max();
            for (float v = top + 30f; top > 0f && v >= Math.Max(top - 150f, start + 80f) && yard == null; v -= 24f)
            {
                if (YardFits(g, frame.World(Side(laneSide, v), v), front, Spine(sides[laneSide].U), taken))
                    (yard, vy) = (frame.World(Side(laneSide, v), v), v);
            }
            if (yard == null)
                (hedged[laneSide], laneSide) = (true, -1);
        }
        if (yard is { } middle)
        {
            // The yard's ground leaves the strips it crosses.
            for (int k = 0; k < runs.Length; k++)
            {
                if (Side(k + 1, vy) > Side(laneSide, vy) + Yard.X0 - 8f && Side(k, vy) < Side(laneSide, vy) + Yard.X1 + 8f)
                    runs[k] = Cut(runs[k], vy - Yard.Z1 - 8f, vy - Yard.Z0 + 8f);
            }
            taken.Add(Plot.Of(new[] { middle + (x * (Yard.X0 - 10f)) + (front * (Yard.Z0 - 10f)), middle + (x * (Yard.X1 + 10f)) + (front * (Yard.Z0 - 10f)),
                middle + (x * (Yard.X1 + 10f)) + (front * (Yard.Z1 + 10f)), middle + (x * (Yard.X0 - 10f)) + (front * (Yard.Z1 + 10f)) }, Crop.Lane, Colors.White, front));
        }

        var plots = new List<Plot>();
        Fields(t, g.Profile.Fields, frame, runs, Side, Inset, bendStep, rng, plots);
        // A sharp bend fans a block's sides across its neighbour's between the samples; a field that would overlap one goes.
        // So does one whose skewed corner reaches past the samples onto ground no field takes, or that holds rock or water
        // between them.
        var kept = new List<Plot>();
        foreach (var field in plots)
        {
            bool corners = field.Corners.All(c => Arable(g, c + ((field.Middle - c).Normalized() * 0.5f), Spine((c - frame.Origin).Dot(frame.Along)), taken, slopes: true));
            if (corners && !taken.Overlaps(field) && !kept.Any(k => Overlap(k, field))
                && !AnyInside(field, q => g.WaterAt(q.X, q.Y) || (g.Face?.RockAt(q.X, q.Y) ?? g.RockAt(q.X, q.Y)) || Slope(g, q) > t.MaxSlope + SlopeGrace))
                kept.Add(field);
        }
        plots = kept;
        if (plots.Count == 0)
            return null;
        if (yard is { } ground)
        {
            plots.Add(Plot.Of(new[] { ground + (x * Yard.X0) + (front * Yard.Z0), ground + (x * Yard.X1) + (front * Yard.Z0), ground + (x * Yard.X1) + (front * Yard.Z1),
                ground + (x * Yard.X0) + (front * Yard.Z1) }, Crop.Yard, Colors.White, front));
        }
        for (int k = 0; k < sides.Count; k++)
        {
            if (!hedged[k])
                continue;
            var spans = (k > 0 ? runs[k - 1] : new List<(float From, float To)>()).Concat(k < runs.Length ? runs[k] : new List<(float From, float To)>());
            float Line(float v) => Side(k, v) + (k == 0 ? 0.5f * t.HedgeWidth : 0f);
            foreach (var (from, to) in road >= 0f ? Cut(Merge(spans).ToList(), road - w, road + w) : Merge(spans))
            {
                // The fields' samples stop short of the hedge's line, so it keeps only its stretches whose line and edges are open ground.
                float? open = null;
                for (float v = from; v <= to + LaneStep; v += LaneStep)
                {
                    // Nor one of the block's own fields: a field may run across an unhedged side's bend.
                    var at = frame.World(Line(v), v);
                    bool here = v <= to && !plots.Any(f => f.Field && f.Depth(at.X, at.Y) > t.HedgeWidth)
                        && new[] { 0f, -0.5f, 0.5f }.All(d => Arable(g, frame.World(Line(v) + (d * t.HedgeWidth), v), Spine(sides[k].U), taken, slopes: false));
                    if (here)
                        open ??= v;
                    else if (open is { } o && v - LaneStep - o >= Step)
                        plots.AddRange(Strips(frame, Line, o, v - LaneStep, 0.5f * t.HedgeWidth, Crop.Hedge, new Color(0.62f * t.HedgeTone, 0.76f * t.HedgeTone, 0.52f * t.HedgeTone), bendStep));
                    if (!here)
                        open = null;
                }
            }
        }

        // The lanes: the floor's along the block, a link from the last block's, and a farmstead's down to the floor's.
        if (road >= 0f)
        {
            var a = frame.World(Side(0, road), road);
            plots.Add(Plot.Of(new[] { frame.World(Side(0, road - w), road - w), frame.World(Side(sides.Count - 1, road - w), road - w),
                frame.World(Side(sides.Count - 1, road + w), road + w), frame.World(Side(0, road + w), road + w) }, Crop.Lane, Colors.White, frame.Along));
            if (laneEnd is { } end && (a - end).Length() is > 1f and < 160f && Clear(g, end, a, w, Spine(0f), taken))
                plots.Add(Segment(end, a, w));
            laneEnd = frame.World(Side(sides.Count - 1, road), road);
        }
        else
        {
            laneEnd = null;
        }
        var models = new List<GeneratedWorld.PlacedObject>();
        if (yard is { } y)
        {
            float laneTop = vy - Yard.Z1, laneLow = laneTop;
            // From past the yard's kept margin down, to the floor's lane or as far as the ground is open.
            for (float v = laneTop - 12f; v >= start - w && Open(g, frame.World(Side(laneSide, v), v), frame.Along * w, Spine(sides[laneSide].U), taken); v -= LaneStep)
                laneLow = v;
            if (laneTop - laneLow >= Step)
                plots.AddRange(Strips(frame, v => Side(laneSide, v), laneLow, laneTop, w, Crop.Lane, Colors.White, bendStep));

            // The farmstead's parts at their FARMSTEAD offsets, mirrored on some farms, the house in one of its two paints.
            float heading = Mathf.RadToDeg(MathF.Atan2(-front.X, front.Y));
            float mirror = rng.Next(2) == 0 ? 1f : -1f;
            string house = rng.Next(2) == 0 ? "farmhouse" : "farmhouse_2";
            models = GeneratedModels.Complexes["farmstead"].Select(p =>
            {
                var pos = y + (x * mirror * p.Offset.X) + (front * p.Offset.Y);
                string model = p.Model == "farmhouse" ? house : p.Model;
                return new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, model, new Vector3(pos.X, g.HeightAt(pos.X, pos.Y), pos.Y), heading, Reaches[p.Model]);
            }).ToList();
        }
        // A lane's checks sample its line; a short piece whose corner still reaches a creek's bed goes.
        plots.RemoveAll(p => p.Crop == Crop.Lane && p.Corners.Any(c =>
        {
            var q = c + ((p.Middle - c).Normalized() * 0.5f);
            return g.WaterAt(q.X, q.Y) || (g.Lines?.OnBed(q.X, q.Y) ?? false);
        }));
        foreach (var plot in plots)
            taken.Add(plot);
        float reach = plots.Max(p => p.Corners.Max(c => frame.Across(c))) + (yard != null ? Math.Max(0f, vy - Yard.Z0 - plots.Max(p => p.Corners.Max(c => frame.Across(c)))) : 0f);
        return new Farm(frame.Origin, frame.Along, frame.Side, Math.Min(0f, Math.Min(Side(0, reach), sides[0].U)), Math.Max(len, Side(sides.Count - 1, reach)), reach,
            plots, yard, front, models);
    }

    // Each strip's open runs (from, to), metres across the valley from the floor line. A run is a stretch whose samples
    // across the strip are all arable and whose strip is at least half its narrowest width wide.
    private static List<(float From, float To)>[] Runs(GeneratedWorld.Grid g, Frame frame, Func<float, float> spine, int strips, Func<int, float, float> side,
        Func<int, float> inset, float start, PlotIndex taken)
    {
        var t = g.Profile.Farms;
        var runs = new List<(float From, float To)>[strips];
        for (int k = 0; k < strips; k++)
        {
            runs[k] = new List<(float, float)>();
            float? from = null, last = null;
            for (float v = start; v <= t.Reach; v += Step)
            {
                float u0 = side(k, v) + inset(k), u1 = side(k + 1, v) - inset(k + 1);
                // Past the valley side's foot nothing more is farmed.
                var mid = frame.World(0.5f * (u0 + u1), v);
                if (g.HeightAt(mid.X, mid.Y) - spine(0.5f * (u0 + u1)) > t.FloorAbove + 12f)
                    break;
                int n = Math.Max(1, (int)MathF.Ceiling((u1 - u0) / Step));
                bool ok = u1 - u0 >= 0.5f * t.StripMin;
                for (int s = 0; s <= n && ok; s++)
                {
                    float u = Mathf.Lerp(u0, u1, (float)s / n);
                    ok = Arable(g, frame.World(u, v), spine(u), taken, slopes: true);
                }
                if (ok)
                {
                    from ??= v;
                    last = v;
                }
                else if (from != null)
                {
                    runs[k].Add((from.Value, last!.Value));
                    from = null;
                }
            }
            if (from != null)
                runs[k].Add((from.Value, last!.Value));
            runs[k].RemoveAll(r => r.To - r.From < 0.5f * t.FieldMin);
        }
        return runs;
    }

    // Each run cut into fields of a seeded crop and tone. Their ends slant, the run's outer ends pulled inward, so the
    // strips stop at different depths and a block's outline is ragged.
    private static void Fields(BiomeProfile.FarmTune t, BiomeProfile.FieldTune fields, Frame frame, List<(float From, float To)>[] runs, Func<int, float, float> side, Func<int, float> inset,
        float bendStep, Random rng, List<Plot> plots)
    {
        for (int k = 0; k < runs.Length; k++)
        {
            float U(int e, float v) => e == 0 ? side(k, v) + inset(k) : side(k + 1, v) - inset(k + 1);
            foreach (var (from, to) in runs[k])
            {
                var cuts = new List<float> { from };
                for (float a = from; to - a >= 1.5f * t.FieldMin;)
                {
                    a += Mathf.Lerp(t.FieldMin, t.FieldMax, (float)rng.NextDouble());
                    cuts.Add(to - a < t.FieldMin ? to : a);
                    if (cuts[^1] >= to)
                        break;
                }
                if (cuts[^1] < to)
                    cuts.Add(to);
                // Each cut a line v = e + tilt * (u - u at the strip's middle), the first and last pulled inside the run.
                var tilts = cuts.Select(_ => t.EndTilt * ((2f * (float)rng.NextDouble()) - 1f)).ToArray();
                // A cut within 8 m of a bend node, its slant counted, moves onto the node and runs straight across. No piece
                // is then a sliver, and none spans a node. The run's own ends move only inward.
                for (int c = 0; c < cuts.Count && bendStep > 0f; c++)
                {
                    float node = MathF.Round(cuts[c] / bendStep) * bendStep;
                    bool inward = c == 0 ? node >= cuts[c] : c < cuts.Count - 1 || node <= cuts[c];
                    if (inward && MathF.Abs(cuts[c] - node) < (MathF.Abs(tilts[c]) * (U(1, cuts[c]) - U(0, cuts[c]))) + 8f)
                        (cuts[c], tilts[c]) = (node, 0f);
                }
                float At(int c, int e)
                {
                    float shift = c == 0 ? MathF.Abs(tilts[c]) * 0.5f * (U(1, cuts[c]) - U(0, cuts[c])) : c == cuts.Count - 1 ? -MathF.Abs(tilts[c]) * 0.5f * (U(1, cuts[c]) - U(0, cuts[c])) : 0f;
                    float e0 = cuts[c] + shift, v = e0, middle = 0.5f * (U(0, cuts[c]) + U(1, cuts[c]));
                    for (int it = 0; it < 3; it++)
                        v = e0 + (tilts[c] * (U(e, v) - middle));
                    return v;
                }
                for (int c = 0; c + 1 < cuts.Count; c++)
                {
                    float a0 = At(c, 0), a1 = At(c, 1), b0 = At(c + 1, 0), b1 = At(c + 1, 1);
                    if (b0 - a0 < 0.4f * t.FieldMin || b1 - a1 < 0.4f * t.FieldMin)
                        continue;
                    var crop = rng.NextDouble() < t.PastureShare ? Crop.Pasture : (Crop)GeneratedWorld.FieldKind(fields, rng.NextDouble(), rng.NextDouble);
                    float tone = 1f - (t.ToneSpread * (float)rng.NextDouble());
                    // A pasture greens the meadow's picture it draws in; the others keep their own colour.
                    var colour = crop == Crop.Pasture ? new Color(0.86f * t.PastureTone * tone, 0.96f * t.PastureTone * tone, 0.72f * t.PastureTone * tone) : new Color(tone, tone, tone);
                    // One piece between each pair of bend nodes, so each piece's sides lie on its stretch of the bent sides.
                    var at = new List<(float E0, float E1)> { (a0, a1) };
                    for (float v = bendStep > 0f ? (MathF.Floor(Math.Max(a0, a1) / bendStep) + 1f) * bendStep : float.MaxValue; v < Math.Min(b0, b1) - 0.5f; v += bendStep)
                        at.Add((v, v));
                    at.Add((b0, b1));
                    // The pieces share one picture: rows along the whole field's first side, so no node shows a seam.
                    var rows = (frame.World(side(k, b0), b0) - frame.World(side(k, a0), a0)).Normalized();
                    for (int e = 0; e + 1 < at.Count; e++)
                    {
                        var (p0, p1) = at[e];
                        var (q0, q1) = at[e + 1];
                        plots.Add(Plot.Of(new[] { frame.World(U(0, p0), p0), frame.World(U(1, p1), p1), frame.World(U(1, q1), q1), frame.World(U(0, q0), q0) }, crop, colour, rows));
                    }
                }
            }
        }
    }

    // The ground's slope at a point, a tangent, read over 16 m each way.
    private static float Slope(GeneratedWorld.Grid g, Vector2 p)
    {
        float dx = g.HeightAt(p.X + 8f, p.Y) - g.HeightAt(p.X - 8f, p.Y), dz = g.HeightAt(p.X, p.Y + 8f) - g.HeightAt(p.X, p.Y - 8f);
        return MathF.Sqrt((dx * dx) + (dz * dz)) / 16f;
    }

    // Whether any point every 8 m inside a plot is one `bad` marks.
    private static bool AnyInside(Plot plot, Func<Vector2, bool> bad)
    {
        var b = plot.Bounds;
        for (float z = b.Position.Y + 4f; z < b.End.Y; z += 8f)
        {
            for (float x = b.Position.X + 4f; x < b.End.X; x += 8f)
            {
                if (plot.Depth(x, z) > 0f && bad(new Vector2(x, z)))
                    return true;
            }
        }
        return false;
    }

    // Whether two convex plots overlap by more than 5 cm, past rounding: a separating axis among either's sides, else overlap.
    private static bool Overlap(Plot a, Plot b)
    {
        if (!a.Bounds.Intersects(b.Bounds))
            return false;
        foreach (var (p, q) in new[] { (a, b), (b, a) })
        {
            for (int k = 0; k < p.Corners.Length; k++)
            {
                int e = k;
                if (q.Corners.All(c => p.Inside(e, c.X, c.Y) < 0.05f))
                    return false;
            }
        }
        return true;
    }

    // A run list with the stretch from a to b taken out.
    private static List<(float From, float To)> Cut(List<(float From, float To)> runs, float a, float b) =>
        runs.SelectMany(r => r.To <= a || r.From >= b ? new[] { r } : new[] { (r.From, a), (b, r.To) }.Where(s => s.Item2 - s.Item1 >= Step)).ToList();

    // Overlapping spans joined.
    private static IEnumerable<(float From, float To)> Merge(IEnumerable<(float From, float To)> spans)
    {
        (float From, float To)? open = null;
        foreach (var s in spans.OrderBy(s => s.From))
        {
            if (open is { } o && s.From <= o.To + Step)
            {
                open = (o.From, Math.Max(o.To, s.To));
                continue;
            }
            if (open != null)
                yield return open.Value;
            open = s;
        }
        if (open != null)
            yield return open.Value;
    }

    // A plot `half` metres either side of a strip side's line from v0 to v1.
    private static Plot Strip(Frame frame, Func<float, float> u, float v0, float v1, float half, Crop crop, Color tone) =>
        Plot.Of(new[] { frame.World(u(v0) - half, v0), frame.World(u(v0) + half, v0), frame.World(u(v1) + half, v1), frame.World(u(v1) - half, v1) }, crop, tone,
            (frame.World(u(v1), v1) - frame.World(u(v0), v0)).Normalized());

    // Strip's plots from v0 to v1, broken at each bend node between, so each piece follows its stretch of a bent side.
    private static IEnumerable<Plot> Strips(Frame frame, Func<float, float> u, float v0, float v1, float half, Crop crop, Color tone, float step)
    {
        var cuts = new List<float> { v0 };
        for (float v = step > 0f ? (MathF.Floor(v0 / step) + 1f) * step : float.MaxValue; v < v1 - 1f; v += step)
        {
            if (v > v0 + 1f)
                cuts.Add(v);
        }
        cuts.Add(v1);
        for (int c = 0; c + 1 < cuts.Count; c++)
            yield return Strip(frame, u, cuts[c], cuts[c + 1], half, crop, tone);
    }


    // Whether the open ground holds a link lane from a to b, its ends aside, as they touch the lanes they join.
    private static bool Clear(GeneratedWorld.Grid g, Vector2 a, Vector2 b, float half, float spine, PlotIndex taken)
    {
        float length = (b - a).Length();
        for (float d = 8f; d <= length - 8f; d += LaneStep)
        {
            if (!Open(g, a.Lerp(b, d / length), (b - a).Orthogonal() / length * half, spine, taken))
                return false;
        }
        return true;
    }

    // Whether a lane's whole width is open at a point on its line, `across` reaching from the line to one edge.
    private static bool Open(GeneratedWorld.Grid g, Vector2 p, Vector2 across, float spine, PlotIndex taken, bool crossing = false) =>
        Arable(g, p, spine, taken, false, crossing) && Arable(g, p + across, spine, taken, false, crossing) && Arable(g, p - across, spine, taken, false, crossing);

    // Whether a farmstead's yard fits round its middle: its ground open and rising no more than the yard's rise.
    private static bool YardFits(GeneratedWorld.Grid g, Vector2 middle, Vector2 front, float spine, PlotIndex taken)
    {
        var t = g.Profile.Farms;
        var x = new Vector2(front.Y, -front.X);
        float lo = float.MaxValue, hi = float.MinValue;
        // Each lattice runs to its far side, which the 8 m step alone would miss, so no edge reaches into kept ground.
        for (float a = Yard.X0; a < Yard.X1 + 8f; a += 8f)
        {
            for (float b = Yard.Z0; b < Yard.Z1 + 8f; b += 8f)
            {
                var p = middle + (x * Math.Min(a, Yard.X1)) + (front * Math.Min(b, Yard.Z1));
                if (!Arable(g, p, spine, taken, slopes: false))
                    return false;
                float y = g.HeightAt(p.X, p.Y);
                (lo, hi) = (Math.Min(lo, y), Math.Max(hi, y));
            }
        }
        return hi - lo <= t.YardRise;
    }

    // Whether a field may lie at a world point: in the map's inner square, off water, beds, rail, pads, pins, rock, towns
    // and earlier plots. A field (slopes) also needs gentle ground near the floor line, outside the woodlots. The cheap
    // tests go first, the look through the lines' index last.
    private static bool Arable(GeneratedWorld.Grid g, Vector2 p, float spine, PlotIndex taken, bool slopes, bool crossing = false)
    {
        var t = g.Profile.Farms;
        float inner = g.HalfExtent - g.BorderMetres - GeneratedWorld.MeshMetres;
        if (MathF.Abs(p.X - g.Centre.X) > inner || MathF.Abs(p.Y - g.Centre.Y) > inner || g.WaterAt(p.X, p.Y) || taken.Holds(p, 1f, crossing)
            || g.HeightAt(p.X, p.Y) - spine > t.FloorAbove + (slopes ? 0f : t.YardRise))
            return false;
        if (slopes)
        {
            if (Slope(g, p) > t.MaxSlope
                || (g.Profile.Forest.WoodlotShare > 0f && ForestCover.Woodlot(g.Profile.Forest, (uint)g.Seed, p.X, p.Y) > 0.5f))
                return false;
        }
        if (g.PadAt(p.X, p.Y) || g.Pads.Any(pad => new Vector2(pad.Position.X - p.X, pad.Position.Z - p.Y).Length() < (1.15f * pad.Radius) + PadKeepMetres)
            || g.Pinned.Any(b => b.Grow(60f).HasPoint(p)) || (g.Face?.RockAt(p.X, p.Y) ?? g.RockAt(p.X, p.Y)))
            return false;
        int qx = (int)MathF.Floor((p.X - g.Centre.X + g.HalfExtent) / GeneratedWorld.MeshMetres), qz = (int)MathF.Floor((p.Y - g.Centre.Y + g.HalfExtent) / GeneratedWorld.MeshMetres);
        if (g.YardAt(qx, qz) || g.CoalTowns.Any(town => town.Bounds.Grow(t.TownKeep).HasPoint(p) && town.Distance(p) < t.TownKeep))
            return false;
        // The water's bed and edge in one look through the lines' index, then the rail. Near's carve margin would keep
        // fields a river's whole regraded bank away.
        return g.Lines is not { } lines
            || (!lines.BedOrWithin(p.X, p.Y, t.LineKeep) && !(lines.Rail?.Within(p.X, p.Y, lines.Rail.HalfWidth + t.LineKeep) ?? false));
    }

    // Metres from a world point to a farmstead's yard, 0 inside it.
    private static float YardDistance(Vector2 p, Vector2 middle, Vector2 x, Vector2 front)
    {
        var q = p - middle;
        float a = q.Dot(x), b = q.Dot(front);
        float da = Math.Max(Math.Max(Yard.X0 - a, a - Yard.X1), 0f), db = Math.Max(Math.Max(Yard.Z0 - b, b - Yard.Z1), 0f);
        return MathF.Sqrt((da * da) + (db * db));
    }

    // A block's frame: u along the valley floor from the origin, v across it away from the floor line.
    private readonly record struct Frame(Vector2 Origin, Vector2 Along, Vector2 Side)
    {
        public Vector2 World(float u, float v) => Origin + (Along * u) + (Side * v);

        public float Across(Vector2 p) => (p - Origin).Dot(Side);
    }

    /// <summary>A field, a lane or a hedge: a convex outline wound counter-clockwise in (x, z), and what it grows. Its
    /// ground's colour is multiplied by <see cref="Tone"/>, and its picture's rows run along <see cref="Rows"/>.</summary>
    public sealed record Plot(Vector2[] Corners, Crop Crop, Color Tone, Vector2 Rows)
    {
        /// <summary>Per side, whether the meadow lies past it rather than another plot; null on a plot that is no field.</summary>
        public bool[]? Open { get; init; }

        /// <summary>The world box holding the outline.</summary>
        public Rect2 Bounds { get; } = Corners.Skip(1).Aggregate(new Rect2(Corners[0], Vector2.Zero), (r, c) => r.Expand(c));

        /// <summary>Whether the plot is a field, which a soft edge frays onto the meadow round it.</summary>
        public bool Field => Crop < Crop.Lane;

        /// <summary>The outline's middle, through which a lane's centreline runs along <see cref="Rows"/>.</summary>
        public Vector2 Middle => Corners.Aggregate(Vector2.Zero, (s, c) => s + c) / Corners.Length;

        /// <summary>A plot over <paramref name="corners"/>, wound counter-clockwise whichever way they came.</summary>
        public static Plot Of(Vector2[] corners, Crop crop, Color tone, Vector2 rows)
        {
            float area = 0f;
            for (int k = 0; k < corners.Length; k++)
                area += corners[k].Cross(corners[(k + 1) % corners.Length]);
            return new Plot(area < 0f ? corners.Reverse().ToArray() : corners, crop, tone, rows);
        }

        /// <summary>How far inside side <paramref name="k"/> a world point lies, metres: 0 on it, negative outside.</summary>
        public float Inside(int k, float x, float z)
        {
            var a = Corners[k];
            var d = (Corners[(k + 1) % Corners.Length] - a).Normalized();
            return d.Cross(new Vector2(x, z) - a);
        }

        /// <summary>How far inside the outline a world point lies, its nearest side's <see cref="Inside"/>: negative outside.</summary>
        public float Depth(float x, float z)
        {
            float d = float.MaxValue;
            for (int k = 0; k < Corners.Length; k++)
                d = Math.Min(d, Inside(k, x, z));
            return d;
        }

        /// <summary>Whether a world point lies inside the outline.</summary>
        public bool Holds(float x, float z) => Bounds.Grow(0.01f).HasPoint(new Vector2(x, z)) && Depth(x, z) >= -0.01f;
    }

    /// <summary>One farm block. Its frame runs <see cref="Along"/> the valley floor and <see cref="Side"/> away from it, from
    /// <see cref="Origin"/> on the floor line, <see cref="From"/> to <see cref="To"/> along and <see cref="Reach"/> across.
    /// It holds its fields, hedges and lanes, and where it has a farmstead the yard's middle, its front and the models.</summary>
    public sealed record Farm(Vector2 Origin, Vector2 Along, Vector2 Side, float From, float To, float Reach, IReadOnlyList<Plot> Plots,
        Vector2? Yard, Vector2 Front, IReadOnlyList<GeneratedWorld.PlacedObject> Models)
    {
        /// <summary>The block's fields.</summary>
        public IEnumerable<Plot> Fields => Plots.Where(p => p.Field);

        /// <summary>Whether a world point lies within <paramref name="grow"/> metres of the block, its yard included.</summary>
        public bool Reaches(Vector2 p, float grow)
        {
            var q = p - Origin;
            float u = q.Dot(Along), v = q.Dot(Side);
            return u >= From - grow && u <= To + grow && v >= -grow && v <= Reach + grow;
        }

        /// <summary>Metres from a world point to the farmstead's yard, 0 inside it; the largest float on a block with none.</summary>
        public float YardDistance(Vector2 p) => Yard is { } y ? GeneratedFarms.YardDistance(p, y, new Vector2(Front.Y, -Front.X), Front) : float.MaxValue;
    }

    // The plots laid so far by 64 m cell, so a block keeps off its neighbours' fields, lanes and yards.
    private sealed class PlotIndex
    {
        private readonly Dictionary<(int, int), List<Plot>> _cells = new();

        // The ways a valley lane may cross, though nothing else lies on them.
        private readonly HashSet<Plot> _crossable = new(ReferenceEqualityComparer.Instance);

        public void AddCrossable(Plot plot)
        {
            Add(plot);
            _crossable.Add(plot);
        }

        public void Add(Plot plot)
        {
            var b = plot.Bounds;
            for (int cz = (int)MathF.Floor(b.Position.Y / 64f); cz <= (int)MathF.Floor(b.End.Y / 64f); cz++)
            {
                for (int cx = (int)MathF.Floor(b.Position.X / 64f); cx <= (int)MathF.Floor(b.End.X / 64f); cx++)
                    (_cells.TryGetValue((cx, cz), out var list) ? list : _cells[(cx, cz)] = new List<Plot>()).Add(plot);
            }
        }

        public bool Overlaps(Plot plot)
        {
            var b = plot.Bounds;
            for (int cz = (int)MathF.Floor(b.Position.Y / 64f); cz <= (int)MathF.Floor(b.End.Y / 64f); cz++)
            {
                for (int cx = (int)MathF.Floor(b.Position.X / 64f); cx <= (int)MathF.Floor(b.End.X / 64f); cx++)
                {
                    if (_cells.TryGetValue((cx, cz), out var list) && list.Any(q => Overlap(q, plot)))
                        return true;
                }
            }
            return false;
        }

        public bool Holds(Vector2 p, float margin, bool crossing = false) =>
            _cells.TryGetValue(((int)MathF.Floor(p.X / 64f), (int)MathF.Floor(p.Y / 64f)), out var list)
            && list.Any(q => q.Depth(p.X, p.Y) > -margin && !(crossing && _crossable.Contains(q)));
    }
}
