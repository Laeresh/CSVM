using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// Farms along the lines the profile names (<see cref="Lines"/>), laid on their own seeded stream after the coal
/// towns. Each line is farmed in a chain of blocks, each side, whose end sides lie on the line's normals. The rules call
/// the line a valley's floor, whatever its kind. A block is cut into strips of varied width across it, filled with fields
/// of the profile's field grounds or pasture and hedged. A lane runs along it, and a farmstead stands up a lane from it.
/// Plots are convex outlines the ground mesh cuts along (<see cref="GeneratedWorld"/>); module entry docs/architecture/Mech3.md.
/// </summary>
public static class GeneratedFarms
{
    // TUNE. Metres between the samples a strip's ground is tested at, along and across it.
    private const float Step = 16f;

    // Metres between a lane's samples, under a creek's width.
    private const float LaneStep = 4f;

    // Metres between a followed line's points, as a valley's floor has them (ParallelRidges.ValleyLine).
    private const float FloorStep = 64f;

    // Metres a field keeps past a base pad's apron (1.15 times its radius).
    private const float PadKeepMetres = 20f;

    // The tangent a field's ground may rise past MaxSlope between the samples its strips were laid on, read every 8 m inside it.
    private const float SlopeGrace = 0.02f;

    // The most an end side may lean along the floor per metre across it: tan 31 degrees.
    private const float MaxSkew = 0.6f;

    // The farmstead's yard in its own frame (x from, x to, z from, z to), front along +z toward the valley floor. It holds
    // every GeneratedKits.Farmsteads kit, the bank barn's ramp at the back.
    private static readonly (float X0, float X1, float Z0, float Z1) Yard = (-38f, 38f, -68f, 28f);

    private static readonly HashSet<string> Laid = GeneratedKits.Farmsteads.Values.SelectMany(k => k).Select(p => p.Model).ToHashSet(StringComparer.Ordinal);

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

    /// <summary>The lines farms may follow, by the name <c>farms.lines</c> gives a kind. Each has what a profile needs for
    /// its worlds to hold one, as a test and in words, and the lines of a world. A line's points lie <see cref="FloorStep"/>
    /// apart, each at the height of the low ground there, over which a field's height is measured.</summary>
    internal static IReadOnlyDictionary<string, (Func<BiomeProfile, bool> Held, string Needs, Func<GeneratedWorld.Grid, IEnumerable<IReadOnlyList<Vector3>>> Of)> Lines { get; } =
        new Dictionary<string, (Func<BiomeProfile, bool>, string, Func<GeneratedWorld.Grid, IEnumerable<IReadOnlyList<Vector3>>>)>(StringComparer.Ordinal)
        {
            ["valley_floors"] = (p => p.ParallelRidges.SeedShare > 0, "parallel ridges", g => g.ValleyLines.Select(v => v.Floor)),
            ["rivers"] = (p => p.ParallelRidges.SeedShare > 0 && p.Lines.SeedShare > 0 && p.Lines.RailRoute != BiomeProfile.LineTune.OpenRoute,
                "parallel ridges and lines on the river route", g => g.Lines?.River is { } river
                    ? new[] { Walk(river, 0f, river.Points[^1].Along, p => p.Water) } : Array.Empty<IReadOnlyList<Vector3>>()),
            ["rails"] = (p => p.Lines.SeedShare > 0 && p.Lines.RailShare > 0 && (p.ParallelRidges.SeedShare > 0 || p.Lines.RailRoute == BiomeProfile.LineTune.OpenRoute),
                "a rail share, on the open route or beside a river", RailLines),
            ["section_lines"] = (p => p.Fields.SeedShare > 0, "a survey grid", SectionLines),
        };

    /// <summary>Whether <paramref name="model"/> is one a valley farmstead's kit holds.</summary>
    internal static bool Lays(string model) => Laid.Contains(GeneratedModels.BaseOf(model));

    /// <summary>Lays the farm blocks along <paramref name="g"/>'s lines of the profile's kinds and appends their farmsteads to
    /// <paramref name="objects"/>, off the ground taken before them (<see cref="TakenGround"/>). Draws on its own seeded
    /// stream, so nothing else the grid lays moves.</summary>
    internal static List<Farm> Lay(GeneratedWorld.Grid g, List<GeneratedWorld.PlacedObject> objects)
    {
        var t = g.Profile.Farms;
        var rng = new Random(unchecked((g.Seed * 7919) + 67));
        var taken = new PlotIndex();
        foreach (var keep in g.Taken.Kept)
            taken.Add(keep);
        foreach (var path in g.Taken.Crossed)
            taken.AddCrossable(path);
        var blocks = new List<Farm>();
        int farmsteads = 0;
        foreach (var floor in t.Lines.SelectMany(kind => Lines[kind].Of(g)))
        {
            foreach (float side in new[] { 1f, -1f })
            {
                // The first farmstead of a chain comes early, so a short line still holds one.
                float since = t.FarmsteadSpacing * (float)rng.NextDouble();
                (Vector2 At, Vector2 Heading, float Along)? lane = null;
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
        foreach (var plot in blocks.SelectMany(b => b.Plots).Concat(g.Taken.Crossed))
            all.Add(plot);
        return blocks.ConvertAll(b => b with { Plots = b.Plots.Select(p => p.Field ? p with { Open = OpenSides(p, all) } : p).ToList() });
    }

    /// <summary>Each mesh quad (qz * quads + qx) a plot's bounds reach, grown by <paramref name="grow"/> metres, with the
    /// plots there; with <paramref name="only"/> just that kind's.</summary>
    internal static Dictionary<int, Plot[]> Index(GeneratedWorld.Grid g, IReadOnlyList<Farm> farms, float grow = 0f, Crop? only = null) =>
        Index(g, farms.SelectMany(f => f.Plots).Where(p => only == null || p.Crop == only), grow);

    /// <inheritdoc cref="Index(GeneratedWorld.Grid, IReadOnlyList{Farm}, float, Crop?)"/>
    internal static Dictionary<int, Plot[]> Index(GeneratedWorld.Grid g, IEnumerable<Plot> plots, float grow = 0f)
    {
        var on = new Dictionary<int, List<Plot>>();
        float q = GeneratedWorld.MeshMetres, x0 = g.Centre.X - g.HalfExtent, z0 = g.Centre.Y - g.HalfExtent;
        foreach (var plot in plots)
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
        return Plot.Of(new GeneratedRoads.Piece(a, b, n, n, half, half, 0f, a.DistanceTo(b), half));
    }

    // Whether two convex plots overlap by more than 5 cm, past rounding: a separating axis among either's sides, else overlap.
    internal static bool Overlap(Plot a, Plot b)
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

    // What of a field or hedge lies past either edge of each road piece reaching into it. A field keeps only its largest
    // part, at least a quarter of it and as wide as a sliver or half its own width. A hedge keeps each part over a quarter.
    internal static IEnumerable<Plot> GiveWay(Plot f, IEnumerable<Plot> roads, BiomeProfile.RoadTune rt)
    {
        if (f.Crop is Crop.Yard or Crop.Lane or Crop.Dirt)
            return new[] { f };
        var parts = roads.Aggregate((IEnumerable<Plot>)new[] { f }, (fs, lane) => fs.SelectMany(q =>
        {
            if (!Overlap(lane, q))
                return new[] { q };
            var c = lane.Road!.Corners;
            float Past(Vector2 a, Vector2 b, Vector2 p) => (b - a).Normalized().Cross(a - p) - rt.Keep;
            // The second side's part leaves out the first's, as a widening piece's edges meet past its end.
            var right = Keep(q.Corners, p => Past(c[0], c[1], p));
            var left = Keep(Keep(q.Corners, p => Past(c[2], c[3], p)), p => -Past(c[0], c[1], p));
            return new[] { right, left }.Where(k => k.Length >= 3 && Area(k) > 1f).Select(k => Plot.Of(k, q.Crop, q.Tone, q.Rows));
        }).ToList()).ToList();
        if (parts.Count == 1 && ReferenceEquals(parts[0], f))
            return parts;
        float area = Area(f.Corners);
        if (!f.Field)
            return parts.Where(p => Area(p.Corners) >= 0.25f * area);
        var main = parts.MaxBy(p => Area(p.Corners));
        return main != null && Area(main.Corners) >= 0.25f * area && Width(main.Corners) >= Math.Min(rt.Sliver, 0.5f * Width(f.Corners)) ? new[] { main } : Array.Empty<Plot>();
    }

    /// <summary>The farms' lanes as roads, each chain of pieces meeting end to end, their half width the profile's.</summary>
    internal static List<GeneratedRoads.Road> Roads(IEnumerable<Farm> farms, float half)
    {
        var roads = new List<GeneratedRoads.Road>();
        foreach (var farm in farms)
        {
            var line = new List<Vector2>();
            foreach (var piece in farm.Plots.Select(p => p.Road).Append(null))
            {
                if (piece == null || (line.Count > 0 && line[^1].DistanceTo(piece.A) > 1e-3f))
                {
                    if (line.Count >= 2)
                        roads.Add(new GeneratedRoads.Road(line.ToArray(), new float[line.Count], Enumerable.Repeat(half, line.Count).ToArray()));
                    line.Clear();
                }
                if (piece == null)
                    continue;
                if (line.Count == 0)
                    line.Add(piece.A);
                line.Add(piece.B);
            }
        }
        return roads;
    }

    /// <summary>The farms with each field and hedge given way to <paramref name="roads"/>, their rims read anew.</summary>
    internal static List<Farm> GiveWay(IReadOnlyList<Farm> farms, IReadOnlyList<Plot> roads, BiomeProfile.RoadTune rt)
    {
        var all = new PlotIndex();
        foreach (var plot in farms.SelectMany(b => b.Plots).Concat(roads))
            all.Add(plot);
        return farms.Select(b => roads.Any(r => r.Bounds.Intersects(b.Plots.Aggregate(b.Plots[0].Bounds, (s, p) => s.Merge(p.Bounds))))
            ? b with { Plots = b.Plots.SelectMany(p => GiveWay(p, roads.Where(r => r.Bounds.Intersects(p.Bounds)), rt)).Select(p => p.Field && p.Open == null ? p with { Open = OpenSides(p, all) } : p).ToList() }
            : b).ToList();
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

    // Points every FloorStep along a line from one distance to another, each at the height `height` gives.
    private static IReadOnlyList<Vector3> Walk(GeneratedLines.Line line, float from, float to, Func<GeneratedLines.LinePoint, float> height)
    {
        var points = new List<Vector3>();
        for (float along = from; along <= to; along += FloorStep)
        {
            var p = GeneratedLines.At(line, along);
            points.Add(new Vector3(p.At.X, height(p), p.At.Y));
        }
        return points;
    }

    // The rail between its viaducts, tunnels and bridges, which nothing is farmed along. Its floor is the lower of the ground
    // past its earthwork on either side, as the formation lies in a cut or on a fill.
    private static IEnumerable<IReadOnlyList<Vector3>> RailLines(GeneratedWorld.Grid g)
    {
        if (g.Lines?.Rail is not { } rail)
            yield break;
        float Ground(GeneratedLines.LinePoint p)
        {
            var off = p.Direction.Orthogonal() * rail.Reach;
            return Math.Min(g.HeightAt(p.At.X + off.X, p.At.Y + off.Y), g.HeightAt(p.At.X - off.X, p.At.Y - off.Y));
        }
        float from = 0f, end = rail.Line.Points[^1].Along;
        foreach (var (start, stop) in rail.Viaducts.Concat(rail.Tunnels).Select(s => (s.From, s.To)).Concat(rail.Bridges.Select(b => (b.From, b.To))).Append((end, end)).OrderBy(s => s.Item1))
        {
            yield return Walk(rail.Line, from, start, Ground);
            from = Math.Max(from, stop);
        }
    }

    // The survey grid's section lines inside the map's border, on the ground at each quad's corner.
    private static IEnumerable<IReadOnlyList<Vector3>> SectionLines(GeneratedWorld.Grid g)
    {
        int border = (int)MathF.Round(g.BorderMetres / GeneratedWorld.MeshMetres);
        Vector3 Corner(int i, int j)
        {
            float x = g.Centre.X - g.HalfExtent + (i * GeneratedWorld.MeshMetres), z = g.Centre.Y - g.HalfExtent + (j * GeneratedWorld.MeshMetres);
            return new Vector3(x, g.HeightAt(x, z), z);
        }
        IEnumerable<IReadOnlyList<Vector3>> Across(IEnumerable<(int Edge, int Level)> lines, Func<int, int, Vector3> at) =>
            lines.Where(l => l.Level == 2 && l.Edge > border && l.Edge < g.Quads - border)
                .Select(l => Enumerable.Range(border, g.Quads - (2 * border) + 1).Select(q => at(l.Edge, q)).ToList());
        return Across(g.SurveyX, Corner).Concat(Across(g.SurveyZ, (edge, q) => Corner(q, edge)));
    }

    // One block on floor points i to j of a line, on the given side; null where no field fits.
    private static Farm? LayBlock(GeneratedWorld.Grid g, IReadOnlyList<Vector3> floor, int i, int j, float side, Random rng, PlotIndex taken,
        bool farmstead, ref (Vector2 At, Vector2 Heading, float Along)? laneEnd)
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
        float Inset(int k) => k == laneSide ? 0.5f * g.Profile.Roads.Width : hedged[k] ? (k == 0 ? t.HedgeWidth : 0.5f * t.HedgeWidth) : 0f;

        // The valley lane runs along the floor through the block, at the first offset where its whole length is open.
        var rt = g.Profile.Roads;
        float w = 0.5f * rt.Width, road = -1f;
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
            taken.Add(YardPlot(middle, front, 10f, Crop.Lane));
        }

        // The farmstead's lane runs from past the yard's kept margin down, to the floor's lane or as far as the ground is open.
        float laneTop = vy - Yard.Z1, laneLow = laneTop;
        for (float v = laneTop - 12f; yard != null && v >= start - w && Open(g, frame.World(Side(laneSide, v), v), frame.Along * w, Spine(sides[laneSide].U), taken); v -= LaneStep)
            laneLow = v;
        var (lanes, next) = road >= 0f ? Lanes(g, frame, Side, sides.Count - 1, len, road, laneEnd, yard != null && laneTop - laneLow >= Step ? (laneSide, laneLow, laneTop) : null,
            bendStep, Spine(0f), taken) : (new List<Plot>(), null);
        var plots = new List<Plot>();
        Fields(t, g.Profile.Fields, frame, runs, Side, Inset, bendStep, rng, plots);
        // A sharp bend fans a block's sides across its neighbour's between the samples; a field that would overlap one goes.
        // So does one whose skewed corner reaches past the samples onto ground no field takes, or that holds rock or water
        // between them.
        var kept = new List<Plot>();
        foreach (var field in plots)
        {
            bool corners = field.Corners.All(c => Arable(g, c + ((field.Middle - c).Normalized() * 0.5f), Spine((c - frame.Origin).Dot(frame.Along)), taken, slopes: true));
            if (corners && !taken.Overlaps(field) && !g.Taken.Survey.Overlaps(field) && !kept.Any(k => Overlap(k, field))
                && !AnyInside(field, q => g.WaterAt(q.X, q.Y) || Rock(g, q) || Slope(g, q) > t.MaxSlope + SlopeGrace))
                kept.Add(field);
        }
        plots = kept;
        if (plots.Count == 0)
            return null;
        if (yard is { } ground)
        {
            plots.Add(YardPlot(ground, front, 0f, Crop.Yard));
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

        // The later blocks read the ground the straight lanes took: the floor's band, a straight link from the last block's
        // end and the farmstead's strips. So every block is laid as before, and only the drawn lanes and the plots under them
        // change.
        var footprint = new List<Plot>(plots);
        if (road >= 0f)
        {
            var a = frame.World(Side(0, road), road);
            footprint.Add(Plot.Of(new[] { frame.World(Side(0, road - w), road - w), frame.World(Side(sides.Count - 1, road - w), road - w),
                frame.World(Side(sides.Count - 1, road + w), road + w), frame.World(Side(0, road + w), road + w) }, Crop.Lane, Colors.White, frame.Along));
            if (laneEnd is { } end && (a - end.At).Length() is > 1f and < 160f && Clear(g, new[] { end.At, a }, w, Spine(0f), taken))
                footprint.Add(Segment(end.At, a, w));
        }
        if (yard != null && laneTop - laneLow >= Step)
            footprint.AddRange(Strips(frame, v => Side(laneSide, v), laneLow, laneTop, w, Crop.Lane, Colors.White, bendStep));

        // A field or hedge between the floor line and the valley lane, shallower across than a sliver, goes: the lane is
        // the block's edge there.
        if (road >= 0f)
            plots.RemoveAll(p => p.Crop is not (Crop.Yard or Crop.Lane) && p.Corners.Max(frame.Across) <= road && p.Corners.Max(frame.Across) - p.Corners.Min(frame.Across) < rt.Sliver);
        plots = plots.SelectMany(f => GiveWay(f, lanes.Concat(taken.Drawn(f.Bounds)), rt)).ToList();
        plots.AddRange(lanes);
        laneEnd = next;
        var models = new List<GeneratedWorld.PlacedObject>();
        if (yard is { } y)
        {
            // The kit's parts at their offsets, mirrored on some farms, a farmhouse in one of its two paints.
            float heading = Mathf.RadToDeg(MathF.Atan2(-front.X, front.Y));
            var kit = GeneratedKits.Pick(GeneratedKits.Farmsteads, t.Kits, rng);
            float mirror = rng.Next(2) == 0 ? 1f : -1f;
            string house = rng.Next(2) == 0 ? "farmhouse" : "farmhouse_2";
            models = kit.Select(p =>
            {
                var pos = y + (x * mirror * p.Offset.X) + (front * p.Offset.Y);
                string model = p.Model == "farmhouse" ? house : p.Model;
                return new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, model, new Vector3(pos.X, g.HeightAt(pos.X, pos.Y), pos.Y), heading, GeneratedModels.FootingOf(p.Model)!.Reach);
            }).ToList();
        }
        // A lane's checks sample its line; a short piece whose corner still reaches a creek's bed goes.
        bool Wet(Plot p) => p.Crop == Crop.Lane && p.Corners.Any(c =>
        {
            var q = c + ((p.Middle - c).Normalized() * 0.5f);
            return g.WaterAt(q.X, q.Y) || (g.Lines?.OnBed(q.X, q.Y) ?? false);
        });
        plots.RemoveAll(Wet);
        footprint.RemoveAll(Wet);
        foreach (var plot in footprint)
            taken.Add(plot);
        foreach (var lane in plots.Where(p => p.Road != null))
            taken.AddDrawn(lane);
        float reach = footprint.Max(p => p.Corners.Max(c => frame.Across(c))) + (yard != null ? Math.Max(0f, vy - Yard.Z0 - footprint.Max(p => p.Corners.Max(c => frame.Across(c)))) : 0f);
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

    private static bool Rock(GeneratedWorld.Grid g, Vector2 p) => g.Face?.RockAt(p.X, p.Y) ?? g.RockAt(p.X, p.Y);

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

    // An outline's area, positive wound counter-clockwise, taken about its first corner.
    private static float Area(Vector2[] c) => 0.5f * Enumerable.Range(1, Math.Max(0, c.Length - 2)).Sum(k => (c[k] - c[0]).Cross(c[k + 1] - c[0]));

    // A convex outline's narrowest width: the least, over its sides, of its farthest corner from that side's line.
    private static float Width(Vector2[] c) => Enumerable.Range(0, c.Length).Where(k => c[k].DistanceTo(c[(k + 1) % c.Length]) > 0.01f)
        .Select(k => (c[(k + 1) % c.Length] - c[k]).Normalized() is var d ? c.Max(p => MathF.Abs(d.Cross(p - c[k]))) : 0f).DefaultIfEmpty(0f).Min();

    // The part of a convex outline where the linear `f` is at least 0.
    private static Vector2[] Keep(Vector2[] corners, Func<Vector2, float> f)
    {
        var kept = new List<Vector2>();
        for (int i = 0; i < corners.Length; i++)
        {
            var (a, b) = (corners[i], corners[(i + 1) % corners.Length]);
            float fa = f(a), fb = f(b);
            if (fa >= 0f)
                kept.Add(a);
            if ((fa > 0f && fb < 0f) || (fa < 0f && fb > 0f))
                kept.Add(a.Lerp(b, fa / (fa - fb)));
        }
        // A corner on the line is kept once: a side of a few millimetres has no trustworthy inward normal.
        return kept.Where((c, i) => c.DistanceTo(kept[(i + 1) % kept.Count]) > 0.05f).ToArray();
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


    // A block's lanes as one road network, through lanes first, and the floor lane's end for the next block. The floor's
    // lane runs along the block, eased in from the last block's end where the ground between is open. The farmstead's
    // lane (side, low, top) climbs a strip side to its yard. Where it reaches the floor's lane clear of the eased start and
    // the block's end, it joins with a flared mouth.
    private static (List<Plot> Lanes, (Vector2 At, Vector2 Heading, float Along)? End) Lanes(GeneratedWorld.Grid g, Frame frame, Func<int, float, float> side, int last,
        float len, float road, (Vector2 At, Vector2 Heading, float Along)? from, (int Side, float Low, float Top)? spur, float bendStep, float spine, PlotIndex taken)
    {
        var rt = g.Profile.Roads;
        float w = 0.5f * rt.Width, eased = 0f;
        var net = new GeneratedRoads.Network();
        var a = frame.World(side(0, road), road);
        int at = -1;
        bool linked = false;
        if (from is { } end && a.DistanceTo(end.At) < 160f
            && GeneratedRoads.Join(end.At, end.Heading, a, frame.Along, rt.TurnRadius, 0.4f * len) is { } l
            && Clear(g, GeneratedRoads.Ease(end.At, end.Heading, a + (frame.Along * l), frame.Along), w, spine, taken))
        {
            linked = true;
            at = net.Add(end.At, end.Heading, end.Along);
            eased = l;
            if (l > 0f)
            {
                int to = net.Add(a + (frame.Along * l), frame.Along);
                net.Link(at, to);
                at = to;
            }
        }
        at = at >= 0 ? at : net.Add(a, frame.Along);
        int junction = -1;
        if (spur is { } s && s.Low < road + LaneStep && side(s.Side, road) is var ju && ju > eased + w + rt.JunctionRadius && ju < len - w - rt.JunctionRadius)
        {
            junction = net.Add(frame.World(ju, road), frame.Along);
            net.Link(at, junction);
            at = junction;
        }
        net.Link(at, net.Add(frame.World(side(last, road), road), frame.Along));
        if (spur is { } up)
        {
            float low = junction >= 0 ? road : up.Low;
            int node = junction >= 0 ? junction : net.Add(frame.World(side(up.Side, low), low));
            // A node at each bend of the strip side it climbs.
            for (float v = bendStep > 0f ? (MathF.Floor(low / bendStep) + 1f) * bendStep : float.MaxValue; v < up.Top - 1f; v += bendStep)
            {
                if (v <= low + 1f)
                    continue;
                int bend = net.Add(frame.World(side(up.Side, v), v));
                net.Link(node, bend);
                node = bend;
            }
            net.Link(node, net.Add(frame.World(side(up.Side, up.Top), up.Top)));
        }
        var roads = GeneratedRoads.Plan(net, rt);
        // A floor lane's end no eased start meets rounds off on open ground. Where an earlier block, rock,
        // water or the survey lies past it, it lies along the block's end side instead.
        bool Free(GeneratedRoads.Road r, bool start)
        {
            var (p, d) = start ? (r.Line[0], (r.Line[0] - r.Line[1]).Normalized()) : (r.Line[^1], (r.Line[^1] - r.Line[^2]).Normalized());
            var n = new Vector2(-d.Y, d.X);
            return new[] { d, (d + n).Normalized(), (d - n).Normalized() }.Select(o => p + (o * w))
                .All(q => !taken.Holds(q, 0f) && !g.Taken.Survey.Holds(q, 0f) && !g.WaterAt(q.X, q.Y) && !Rock(g, q));
        }
        bool round0 = !linked && Free(roads[0], true), round1 = Free(roads[0], false);
        roads[0] = roads[0].Rounded(round0, round1);
        GeneratedRoads.Piece Capped(GeneratedRoads.Piece p, int k, bool start)
        {
            float v = frame.Across(start ? p.A : p.B);
            var s = frame.World(side(k, v + 1f), v + 1f) - frame.World(side(k, v), v);
            float c = s.Dot(new Vector2(-p.Dir.Y, p.Dir.X));
            if (MathF.Abs(c) < 0.5f * s.Length())
                return p;
            return start ? p with { SideA = s * (p.HalfA / c) } : p with { SideB = s * (p.HalfB / c) };
        }
        var floor = roads[0].Pieces(w).ToList();
        if (!round0)
            floor[0] = Capped(floor[0], 0, true);
        if (!round1)
            floor[^1] = Capped(floor[^1], last, false);
        int tip = round1 ? 5 : 1;
        return (floor.Concat(roads.Skip(1).SelectMany(r => r.Pieces(w))).Select(Plot.Of).ToList(), (roads[0].Line[^tip], frame.Along, roads[0].Along[^tip]));
    }

    // Whether the open ground holds a lane along `line`, its first and last 8 m aside, as they touch the lanes they join.
    private static bool Clear(GeneratedWorld.Grid g, IReadOnlyList<Vector2> line, float half, float spine, PlotIndex taken)
    {
        float total = 0f, run = 0f, d = 8f;
        for (int i = 1; i < line.Count; i++)
            total += line[i - 1].DistanceTo(line[i]);
        for (int i = 1; i < line.Count; i++)
        {
            float seg = line[i - 1].DistanceTo(line[i]);
            for (; d <= run + seg && d <= total - 8f; d += LaneStep)
            {
                if (!Open(g, line[i - 1].Lerp(line[i], (d - run) / seg), (line[i] - line[i - 1]).Orthogonal() / seg * half, spine, taken))
                    return false;
            }
            run += seg;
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
        return hi - lo <= t.YardRise && !g.Taken.Survey.Overlaps(YardPlot(middle, front, 0f, Crop.Yard));
    }

    // A yard's outline round its middle, each side out by `grow` metres.
    private static Plot YardPlot(Vector2 middle, Vector2 front, float grow, Crop crop)
    {
        var x = new Vector2(front.Y, -front.X);
        return Plot.Of(new[] { middle + (x * (Yard.X0 - grow)) + (front * (Yard.Z0 - grow)), middle + (x * (Yard.X1 + grow)) + (front * (Yard.Z0 - grow)),
            middle + (x * (Yard.X1 + grow)) + (front * (Yard.Z1 + grow)), middle + (x * (Yard.X0 - grow)) + (front * (Yard.Z1 + grow)) }, crop, Colors.White, front);
    }

    // Whether a field may lie at a world point: in the map's inner square, off water, beds, rail, pads, pins, rock, places
    // and earlier plots. Nor may it lie on the survey grid's fields or tracks. A field (slopes) also needs gentle ground
    // near the floor line, outside the woodlots. The cheap tests go first, the look through the lines' index last.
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
            || g.Pinned.Any(b => b.Grow(60f).HasPoint(p)) || Rock(g, p))
            return false;
        int qx = (int)MathF.Floor((p.X - g.Centre.X + g.HalfExtent) / GeneratedWorld.MeshMetres), qz = (int)MathF.Floor((p.Y - g.Centre.Y + g.HalfExtent) / GeneratedWorld.MeshMetres);
        if (g.YardAt(qx, qz) || g.Taken.Near(p, t.TownKeep) || g.Taken.Survey.Holds(p, 0f))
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

    /// <summary>A farmstead as either layout laid it, so one rule stands a fence or a tree at both.
    /// The yard's <see cref="Frame"/>, the world's for a survey yard, holds <see cref="Area"/>, <see cref="Front"/> (its way
    /// out) and <see cref="Gate"/>. <see cref="Centre"/> is the yard's middle in the world.</summary>
    internal readonly record struct Farmstead(string Kind, Vector2 Centre, Transform2D Frame, Rect2 Area, Vector2 Front, Vector2 Gate, bool Fenced,
        IReadOnlyList<Plot> Plots)
    {
        /// <summary>Whether it is neither derelict nor a pirate base.</summary>
        public bool Living => Kind == GeneratedSettlements.Farm;

        /// <summary>A survey grid's farmstead, its gate where its lane leaves the yard.</summary>
        public static Farmstead Of(GeneratedWorld.Grid g, GeneratedSettlements.Settlement s)
        {
            var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
            var (qx, qz, dx, dz) = s.Lane;
            var gate = low + (new Vector2(qx + Math.Max(dx, 0), qz + Math.Max(dz, 0)) * GeneratedWorld.MeshMetres);
            return new Farmstead(s.Kind, s.Centre, Transform2D.Identity, s.Area, s.Front, gate, g.Profile.Settlements.Fences, Array.Empty<Plot>());
        }

        /// <summary>A valley block's farmstead, whose lane climbs to the middle of its front.</summary>
        public static Farmstead Of(GeneratedWorld.Grid g, Farm f) =>
            new(GeneratedSettlements.Farm, f.Yard!.Value, new Transform2D(new Vector2(f.Front.Y, -f.Front.X), f.Front, f.Yard.Value),
                new Rect2(Yard.X0, Yard.Z0, Yard.X1 - Yard.X0, Yard.Z1 - Yard.Z0), new Vector2(0f, 1f), new Vector2(0f, Yard.Z1), g.Profile.Farms.Fences, f.Plots);

        /// <summary>A placed model in the yard's frame.</summary>
        public GeneratedWorld.PlacedObject Local(GeneratedWorld.PlacedObject o)
        {
            var at = new Vector2(o.Position.X, o.Position.Z) * Frame;
            return o with { Position = new Vector3(at.X, o.Position.Y, at.Y), Heading = o.Heading - Mathf.RadToDeg(Frame.Rotation) };
        }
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
        // Each side's unit direction, which Inside reads for every sample.
        private readonly Vector2[] _sides = Enumerable.Range(0, Corners.Length).Select(k => (Corners[(k + 1) % Corners.Length] - Corners[k]).Normalized()).ToArray();

        /// <summary>Per side, whether the meadow lies past it rather than another plot; null on a plot that is no field.</summary>
        public bool[]? Open { get; init; }

        /// <summary>The road piece a lane plot draws, whose picture runs along the road; null on any other plot.</summary>
        public GeneratedRoads.Piece? Road { get; init; }

        /// <summary>The world box holding the outline.</summary>
        public Rect2 Bounds { get; } = Corners.Skip(1).Aggregate(new Rect2(Corners[0], Vector2.Zero), (r, c) => r.Expand(c));

        /// <summary>Whether the plot is a field, which a soft edge frays onto the meadow round it.</summary>
        public bool Field => Crop < Crop.Lane;

        /// <summary>The outline's middle, through which a lane's centreline runs along <see cref="Rows"/>.</summary>
        public Vector2 Middle => Corners.Aggregate(Vector2.Zero, (s, c) => s + c) / Corners.Length;

        /// <summary>A lane's picture at a point: metres along it, and metres across from its centreline.</summary>
        public (float Along, float Across) Lane(Vector2 p) => Road?.Map(p) ?? (Rows.Dot(p), Rows.Cross(p - Middle));

        /// <summary>Signed metres from a lane's centreline at a point, linear, so the ground cuts along its zero.</summary>
        public float Centre(Vector2 p) => Road?.Side(p) ?? Rows.Cross(p - Middle);

        /// <summary>A lane plot over a road piece.</summary>
        public static Plot Of(GeneratedRoads.Piece piece) => Of(piece.Corners, Crop.Lane, Colors.White, piece.Dir) with { Road = piece };

        /// <summary>A plot over <paramref name="corners"/>, wound counter-clockwise whichever way they came.</summary>
        public static Plot Of(Vector2[] corners, Crop crop, Color tone, Vector2 rows)
        {
            float area = 0f;
            // Taken about the first corner: far from the origin a small piece's area drowns in float rounding.
            for (int k = 1; k + 1 < corners.Length; k++)
                area += (corners[k] - corners[0]).Cross(corners[k + 1] - corners[0]);
            return new Plot(area < 0f ? corners.Reverse().ToArray() : corners, crop, tone, rows);
        }

        /// <summary>How far inside side <paramref name="k"/> a world point lies, metres: 0 on it, negative outside.</summary>
        public float Inside(int k, float x, float z)
        {
            return _sides[k].Cross(new Vector2(x, z) - Corners[k]);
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

    /// <summary>Plots by 64 m cell. A block keeps off its neighbours' fields, lanes and yards by one, and every valley feature
    /// off the survey grid's by another (<see cref="TakenGround.Survey"/>).</summary>
    internal sealed class PlotIndex
    {
        private readonly Dictionary<(int, int), List<Plot>> _cells = new();

        // The ways a valley lane may cross, though nothing else lies on them.
        private readonly HashSet<Plot> _crossable = new(ReferenceEqualityComparer.Instance);

        // The lanes as drawn, which may leave the straight lanes' ground; a later block's fields give way to them.
        private readonly Dictionary<(int, int), List<Plot>> _drawn = new();

        public void AddDrawn(Plot lane)
        {
            var b = lane.Bounds;
            for (int cz = (int)MathF.Floor(b.Position.Y / 64f); cz <= (int)MathF.Floor(b.End.Y / 64f); cz++)
            {
                for (int cx = (int)MathF.Floor(b.Position.X / 64f); cx <= (int)MathF.Floor(b.End.X / 64f); cx++)
                    (_drawn.TryGetValue((cx, cz), out var list) ? list : _drawn[(cx, cz)] = new List<Plot>()).Add(lane);
            }
        }

        public IEnumerable<Plot> Drawn(Rect2 b)
        {
            var seen = new HashSet<Plot>(ReferenceEqualityComparer.Instance);
            var near = new List<Plot>();
            for (int cz = (int)MathF.Floor(b.Position.Y / 64f); cz <= (int)MathF.Floor(b.End.Y / 64f); cz++)
            {
                for (int cx = (int)MathF.Floor(b.Position.X / 64f); cx <= (int)MathF.Floor(b.End.X / 64f); cx++)
                {
                    if (_drawn.TryGetValue((cx, cz), out var list))
                        near.AddRange(list.Where(l => l.Bounds.Intersects(b) && seen.Add(l)));
                }
            }
            return near;
        }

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

        // A loop, not Any: this is asked per tree, and a capturing lambda allocates on every call.
        public bool Holds(Vector2 p, float margin, bool crossing = false)
        {
            if (!_cells.TryGetValue(((int)MathF.Floor(p.X / 64f), (int)MathF.Floor(p.Y / 64f)), out var list))
                return false;
            foreach (var q in list)
            {
                if (q.Depth(p.X, p.Y) > -margin && !(crossing && _crossable.Contains(q)))
                    return true;
            }
            return false;
        }
    }
}
