using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// A generated world's rail line, a line of kind Rail on the line layer (<see cref="GeneratedLines"/>), laid beside the river
/// on the profile's rail keys. It keeps one bank and takes each water gap's bench. It crosses the river only where two
/// gaps' benches lie on opposite banks, inside the later gap. Its grade and curves are limited, and its ground is graded to a
/// formation clear of every line's water. Each creek it crosses is bridged; river crossings and deep cuts are left as
/// unbuilt spans, and sidings as data, on hash layer 850. Module entry: docs/architecture/Mech3.md on src/Mech3/GeneratedRail.cs.
/// </summary>
public sealed class GeneratedRail
{
    /// <summary>Metres between a siding's track and the main line's, and the run of the turnout onto it at each end.</summary>
    public const float SidingOffset = 4.5f, Turnout = 60f;

    /// <summary>Metres past the formation's edge a tree or stone keeps off: about the toe of a low embankment.</summary>
    public const float Shoulder = 6f;

    /// <summary>Metres past the formation's edge the drawn embankment or cut slope reaches (<see cref="GeneratedTrack"/>).</summary>
    public const float Skirt = 38f;

    // Metres between the line's points, as the water lines'.
    private const float Step = 16f;

    // The side of the index's cells, metres.
    private const float CellMetres = 128f;

    // A cut is graded flat this far past the formation's edge. So every corner of a 64 m ground quad holding the formation
    // is cut, and no ground stands over the bed.
    private const float CutCore = 96f;

    // The ground under the formation lies this far below it, so the drawn bed stands on it.
    private const float Sink = 0.3f;

    // The river's line is averaged over this many metres either way into the rail's axis, so the rail ignores the meanders.
    private const float AxisMetres = 400f;

    // The clearance the rail needs is held over this many metres either way, then averaged over as many: long tangents.
    private const float HoldMetres = 300f;

    // The run over which the rail crosses from one bank to the other, centred on its gap.
    private const float CrossMetres = 800f;

    // What a gap passed off its bench costs. Deep cut costs the sum of squared metres past 3 m a point.
    private const float OffBenchCost = 1500f;

    // Metres over the river's water the viaduct carries the line at the crossing, and its span's least and most length.
    private const float ViaductAbove = 18f, ViaductMin = 150f, ViaductMax = 400f;

    // The depth under the formation an open route's viaduct reaches somewhere along it, metres: the kit's springing and a
    // short pier. There an arch reads as a bridge, not as an arcade standing on the ground.
    private const float ViaductDeep = 25f;

    // The most metres of viaduct and tunnel an open route may need. Land that asks more, or a viaduct deeper than the kit's piers reach, lays no rail.
    private const float OpenSpansMost = 1200f;

    // The passes of a three-point mean that round an open route's changes of grade into vertical curves of about 200 m.
    private const int VerticalPasses = 40;

    // Metres over the water through a gap, and how far inside the gap floor's edge the formation's edge keeps. The inset
    // lets the 64 m ground carry the bench without notching the wall.
    private const float GapAbove = 6f, GapInset = 48f;

    // The share of seeds whose line may cut through a ridge nose where the river loops, and the shortest chord tried.
    private const float TunnelShare = 0.67f, ChordMin = 600f, ChordMax = 4000f;

    // A chord's least and most run under a third of the tunnel depth, metres. The eased grade lengthens the drawn span\r
    // by up to 300 m, so the most keeps a tunnel under 1.5 km.
    private const float TunnelMin = 300f, TunnelMax = 1150f;

    // Metres the ground is clamped under the formation's height out from its middle: past every 64 m quad holding it.
    private const float ClampMetres = 92f;

    // How far inside the border block the line stops, metres.
    private const float EndMargin = 200f;

    // Metres past a line's water edge a cut keeps off entirely, and where it is whole again.
    private const float WaterInner = 8f, WaterOuter = 32f;

    // The same for a fill. A raised ground corner tilts every 64 m triangle it shares, so a fill keeps a diagonal off the
    // water. The formation stands on its drawn embankment there.
    private const float FillInner = 64f, FillOuter = 96f;

    private readonly GeneratedWorld.Grid _grid;
    private readonly GeneratedLines _lines;
    private readonly BiomeProfile.LineTune _t;
    private readonly List<GeneratedLines.LinePoint> _points = new();
    private readonly List<Span> _viaducts = new();
    private readonly List<Span> _tunnels = new();
    private readonly List<Bridge> _bridges = new();
    private readonly List<Siding> _sidings = new();
    private readonly Dictionary<(int, int), List<int>> _cells = new();

    private GeneratedRail(GeneratedWorld.Grid grid, GeneratedLines lines, BiomeProfile.LineTune tune)
    {
        _grid = grid;
        _lines = lines;
        _t = tune;
    }

    /// <summary>The line itself: each point's Water is the formation's height, its Width the formation's, its Floor and Gap
    /// the river's beside it. It runs downstream as the river does.</summary>
    public GeneratedLines.Line Line { get; private set; } = null!;

    /// <summary>Where the line crosses the river, a viaduct's place, left unbuilt.</summary>
    public IReadOnlyList<Span> Viaducts => _viaducts;

    /// <summary>Where the line runs deeper than the tunnel depth under the ground, a tunnel's place, left unbuilt.</summary>
    public IReadOnlyList<Span> Tunnels => _tunnels;

    /// <summary>Each creek crossing's bridge.</summary>
    public IReadOnlyList<Bridge> Bridges => _bridges;

    /// <summary>The short parallel spurs on straight level reaches, where towns can stand.</summary>
    public IReadOnlyList<Siding> Sidings => _sidings;

    /// <summary>Half the formation's width, metres.</summary>
    public float HalfWidth => 0.5f * _t.RailFormation;

    // Metres from the middle the earthwork reaches: a cut reaches farther than a fill (CutCore).
    private float Reach => HalfWidth + Math.Max(_t.RailCore, CutCore) + _t.RailEase;

    /// <summary>Whether metres <paramref name="along"/> the line fall in a viaduct's or a tunnel's span, where no track is drawn.</summary>
    public bool Unbuilt(float along) => _viaducts.Concat(_tunnels).Any(s => along >= s.From && along <= s.To);

    /// <summary>The siding beside metres <paramref name="along"/> the line on <paramref name="side"/>, null where none is.</summary>
    public Siding? SidingAt(float along, float side) =>
        _sidings.Cast<Siding?>().FirstOrDefault(s => along >= s!.Value.From && along <= s.Value.To && MathF.Sign(side) == s.Value.Side);

    /// <summary>Whether a world point lies on the rail's bed: the formation and its shoulder, a siding's beside it. Not over a tunnel.</summary>
    public bool OnBed(float x, float z)
    {
        if (Nearest(x, z, HalfWidth + Shoulder + SidingOffset) is not { } n)
        {
            return false;
        }
        // A loop, not Any: this is asked per tree, and a capturing lambda allocates on every call.
        foreach (var s in _tunnels)
        {
            if (n.Point.Along >= s.From && n.Point.Along <= s.To)
            {
                return false;
            }
        }
        return n.Distance <= HalfWidth + Shoulder + (SidingAt(n.Point.Along, n.Side) != null ? SidingOffset : 0f);
    }

    /// <summary>Whether the rail's earthwork comes within <paramref name="margin"/> metres of a world point.</summary>
    public bool Near(float x, float z, float margin) => Nearest(x, z, Reach + margin) is { } n && n.Distance - Reach < margin;

    /// <summary>The line's point nearest a world point, folded as the ground is: the distance, and the side, +1 right
    /// looking downstream. Null past <paramref name="within"/>, or past the earthwork's reach.</summary>
    public GeneratedLines.Nearby? Nearest(float x, float z, float within)
    {
        var q = _lines.Fold(x, z);
        if (!_cells.TryGetValue(((int)MathF.Floor(q.X / CellMetres), (int)MathF.Floor(q.Y / CellMetres)), out var list))
        {
            return null;
        }
        GeneratedLines.Nearby? best = null;
        foreach (int k in list)
        {
            var n = Project(k, q);
            best = n.Distance <= within && (best == null || n.Distance < best.Value.Distance) ? n : best;
        }
        return best;
    }

    /// <summary>Lays the rail beside the river of <paramref name="lines"/> and grades the solved heights <paramref name="h"/>
    /// to its formation. Null where the seed lays none (rail_share), there is no river, or the river's inner run is too short.</summary>
    internal static GeneratedRail? Lay(GeneratedWorld.Grid grid, GeneratedLines lines, ParallelRidges ridges, BiomeProfile.LineTune tune, IReadOnlyList<Rect2> held, float[] h)
    {
        if (lines.River is not { } river || tune.RailShare <= 0d || grid.Hash(grid.Seed, 0, 850) >= tune.RailShare)
        {
            return null;
        }
        var rail = new GeneratedRail(grid, lines, tune);
        return rail.Plan(river, ridges, h) ? rail : null;
    }

    /// <summary>Lays a rail across open country with no river (<see cref="RailRoute"/>) and grades the solved heights
    /// <paramref name="h"/> to its formation. A wash it crosses is bridged, a fill deeper than a viaduct's springing is a
    /// viaduct's span. Null where every route is barred or needs more than OpenSpansMost of viaduct and tunnel.</summary>
    internal static GeneratedRail? LayOpen(GeneratedWorld.Grid grid, GeneratedLines lines, BiomeProfile.LineTune tune, float[] h)
    {
        if (RailRoute.Plan(grid, lines, tune, h, grid.HalfExtent - grid.BorderMetres - EndMargin) is not { } route)
        {
            return null;
        }
        var rail = new GeneratedRail(grid, lines, tune);
        return rail.PlanOpen(route, h) ? rail : null;
    }

    // The radius of the circle through three points, metres; infinite on a straight.
    internal static float Radius(Vector2 a, Vector2 b, Vector2 c)
    {
        float area2 = MathF.Abs((b - a).Cross(c - a));
        return area2 < 1e-4f ? float.PositiveInfinity : a.DistanceTo(b) * b.DistanceTo(c) * c.DistanceTo(a) / (2f * area2);
    }

    // The smallest function over y whose step to a neighbour never exceeds `rise` a metre: the grade limit, raising only.
    private static void Limit(float[] y, IReadOnlyList<float> along, float rise)
    {
        for (int k = 1; k < y.Length; k++)
        {
            y[k] = Math.Max(y[k], y[k - 1] - (rise * (along[k] - along[k - 1])));
        }
        for (int k = y.Length - 2; k >= 0; k--)
        {
            y[k] = Math.Max(y[k], y[k + 1] - (rise * (along[k + 1] - along[k])));
        }
    }

    // A moving mean over `w` points either way, the window shrinking at the ends.
    private static float[] Mean(float[] v, int w)
    {
        var o = new float[v.Length];
        for (int k = 0; k < v.Length; k++)
        {
            int a = Math.Max(0, k - w), b = Math.Min(v.Length - 1, k + w);
            float sum = 0f;
            for (int m = a; m <= b; m++)
            {
                sum += v[m];
            }
            o[k] = sum / (b - a + 1);
        }
        return o;
    }

    // Per river point, 1 in a gap's water and easing to 0 over 300 m of the river either side.
    private static float[] GapWeight(IReadOnlyList<GeneratedLines.LinePoint> rp)
    {
        var inGap = rp.Where(q => q.Gap).Select(q => q.Along).ToArray();
        return rp.Select(q => inGap.Length == 0 ? 0f : 1f - Mathf.SmoothStep(0f, 300f, inGap.Min(a => MathF.Abs(a - q.Along)))).ToArray();
    }

    // Metres down the river the line crosses it, just below the gap's water. The line takes the gap on one bank and its
    // crossing whole on the far side. The crossing is in the gap itself where the run ends too soon after it.
    private static float CrossingBelow(IReadOnlyList<GeneratedLines.LinePoint> rp, GeneratedLines.WaterGap gap, float end)
    {
        float below = rp.Where(q => q.Gap && MathF.Abs(q.Along - gap.Along) < 1500f).Select(q => q.Along).DefaultIfEmpty(gap.Along).Max();
        float c = below + (0.5f * CrossMetres) + 50f;
        return c + (0.5f * CrossMetres) < end ? c : gap.Along;
    }

    private static Vector2 Direction(IReadOnlyList<Vector2> p, int k) => (p[Math.Min(k + 1, p.Count - 1)] - p[Math.Max(k - 1, 0)]).Normalized();

    private static float Heading(Vector2 d) => Mathf.RadToDeg(MathF.Atan2(d.Y, d.X));

    // Each run of the points 0 to count - 1 over which `inside` holds, first to last.
    private static List<(int From, int To)> Runs(int count, Func<int, bool> inside)
    {
        var runs = new List<(int, int)>();
        for (int k = 0, start = -1; k <= count; k++)
        {
            bool on = k < count && inside(k);
            start = on && start < 0 ? k : start;
            if (!on && start >= 0)
            {
                runs.Add((start, k - 1));
                start = -1;
            }
        }
        return runs;
    }

    private GeneratedLines.Nearby Project(int k, Vector2 q)
    {
        var (a, b) = (_points[k], _points[k + 1]);
        var along = b.At - a.At;
        float f = along.LengthSquared() > 0f ? Math.Clamp((q - a.At).Dot(along) / along.LengthSquared(), 0f, 1f) : 0f;
        var p = GeneratedLines.At(Line, Mathf.Lerp(a.Along, b.Along, f)) with { At = a.At.Lerp(b.At, f) };
        return new GeneratedLines.Nearby(Line, p, q.DistanceTo(p.At), along.Cross(q - a.At) > 0f ? 1f : -1f);
    }

    private bool Plan(GeneratedLines.Line river, ParallelRidges ridges, float[] h)
    {
        var rp = river.Points;
        float inner = _grid.HalfExtent - _grid.BorderMetres - EndMargin;
        bool Inside(Vector2 p) => Math.Max(MathF.Abs(p.X - _grid.Centre.X), MathF.Abs(p.Y - _grid.Centre.Y)) <= inner;

        // The river's longest run inside the border block, which the rail follows.
        int a0 = 0, best = -1;
        for (int k = 0, start = -1; k <= rp.Count; k++)
        {
            bool inside = k < rp.Count && Inside(rp[k].At);
            start = inside && start < 0 ? k : start;
            if (!inside && start >= 0)
            {
                (a0, best) = k - start > best ? (start, k - start) : (a0, best);
                start = -1;
            }
        }
        int n = best;
        if (n < 64)
        {
            return false;
        }

        // The axis: the river averaged over AxisMetres either way, and its normal toward the +1 side.
        int wa = (int)(AxisMetres / Step);
        var axis = new Vector2[n];
        for (int k = 0; k < n; k++)
        {
            int w = Math.Min(wa, Math.Min(k, n - 1 - k));
            var sum = Vector2.Zero;
            for (int m = k - w; m <= k + w; m++)
            {
                sum += rp[a0 + m].At;
            }
            axis[k] = sum / ((2 * w) + 1);
        }
        // Through a gap the axis is the river itself, so the bench is measured from its water.
        var gapWeight = GapWeight(rp);
        for (int k = 0; k < n; k++)
        {
            axis[k] = axis[k].Lerp(rp[a0 + k].At, gapWeight[a0 + k]);
        }
        var tangent = axis.Select((_, k) => (axis[Math.Min(k + 4, n - 1)] - axis[Math.Max(k - 4, 0)]).Normalized()).ToArray();
        var normals = tangent.Select(d => new Vector2(-d.Y, d.X)).ToArray();

        // The distance each point needs on a bank to clear the water abeam of it, held and averaged over equal windows. A
        // mean of maxima over a window no wider than theirs never falls below the need at its middle.
        int wh = (int)(HoldMetres / Step);
        float[] Clearance(int bank)
        {
            var need = new float[n];
            for (int k = 0; k < n; k++)
            {
                float most = (0.5f * rp[a0 + k].Width) + _t.RailClear;
                for (int m = Math.Max(0, k - 40); m <= Math.Min(n - 1, k + 40); m++)
                {
                    var o = rp[a0 + m].At - axis[k];
                    if (MathF.Abs(o.Dot(tangent[k])) <= 48f)
                    {
                        most = Math.Max(most, (bank * o.Dot(normals[k])) + (0.5f * rp[a0 + m].Width) + _t.RailClear);
                    }
                }
                need[k] = most;
            }
            return Mean(need.Select((_, k) => need.Skip(Math.Max(0, k - wh)).Take(Math.Min(n - 1, k + wh) - Math.Max(0, k - wh) + 1).Max()).ToArray(), wh);
        }
        var clear = new[] { Clearance(-1), Clearance(1) };

        // Through a gap the line keeps to the floor's wall side, GapInset inside its edge. It runs on the bench on the bench's
        // bank, else on the narrow side. The gap weight eases it in over 300 m of the gap's water.
        int Bank(GeneratedLines.WaterGap g) => GeneratedLines.At(river, g.Along).Direction.Cross(MathF.Sign(g.Bench) * ridges.Along) > 0f ? 1 : -1;
        for (int k = 0; k < n; k++)
        {
            float w = gapWeight[a0 + k];
            if (w <= 0f || _lines.Gaps.Count == 0)
            {
                continue;
            }
            var g = _lines.Gaps.MinBy(q => MathF.Abs(q.Along - rp[a0 + k].Along));
            for (int s = 0; s < 2; s++)
            {
                float edge = ((2 * s) - 1) == Bank(g) ? MathF.Abs(g.Bench) : _t.GapFloor - MathF.Abs(g.Bench);
                float want = Math.Max(edge - HalfWidth - GapInset, (0.5f * rp[a0 + k].Width) + 30f);
                clear[s][k] = Mathf.Lerp(clear[s][k], want, w);
            }
        }

        // The bank of each reach between gaps, +1 right looking downstream. The line changes bank once, just below a gap, on a
        // viaduct. The reaches take the banks cheapest in deep cut and in gaps passed off their bench.
        var gaps = _lines.Gaps.Where(g => g.Along > rp[a0].Along + CrossMetres && g.Along < rp[a0 + n - 1].Along - CrossMetres).OrderBy(g => g.Along).ToList();
        int ReachOf(int k) => gaps.Count(g => rp[a0 + k].Along > g.Along);
        var cost = new float[gaps.Count + 1, 2];
        for (int k = 0; k < n; k++)
        {
            for (int s = 0; s < 2; s++)
            {
                var q = axis[k] + (normals[k] * ((2 * s) - 1) * clear[s][k]);
                float cut = Math.Max(_lines.Ground(h, q.X, q.Y) - rp[a0 + k].Water - _t.RailAbove - 3f, 0f);
                cost[ReachOf(k), s] += cut * cut;
            }
        }
        int Side(int c, int r) => ((c >> r) & 1) == 1 ? 1 : -1;
        int Changes(int c) => Enumerable.Range(0, gaps.Count).Count(j => Side(c, j) != Side(c, j + 1));
        int pick = Enumerable.Range(0, 1 << (gaps.Count + 1)).Where(c => gaps.Count == 0 || Changes(c) == 1).MinBy(c =>
        {
            float sum = Enumerable.Range(0, gaps.Count + 1).Sum(r => cost[r, (Side(c, r) + 1) / 2]);
            for (int j = 0; j < gaps.Count; j++)
            {
                sum += Side(c, j) != Bank(gaps[j]) ? OffBenchCost : 0f;
            }
            return sum;
        });
        int crossed = Enumerable.Range(0, gaps.Count).Where(j => Side(pick, j) != Side(pick, j + 1)).DefaultIfEmpty(-1).First();
        float crossing = crossed < 0 ? rp[a0 + (n / 2)].Along : CrossingBelow(rp, gaps[crossed], rp[a0 + n - 1].Along);
        int sideBefore = Side(pick, 0), sideAfter = crossed < 0 ? -sideBefore : Side(pick, gaps.Count);
        var offset = Enumerable.Range(0, n).Select(k =>
        {
            int side = rp[a0 + k].Along < crossing ? sideBefore : sideAfter;
            return side * clear[(side + 1) / 2][k];
        }).ToArray();
        // The crossing: two arcs a tenth over the radius limit. The line meets the water as squarely as its curves allow, so
        // the viaduct's span stays short.
        float radius = 1.1f * _t.RailRadius;
        int Near(float a) => Enumerable.Range(0, n).MinBy(k => MathF.Abs(rp[a0 + k].Along - a));
        float lateral = Math.Min(MathF.Abs(offset[Near(crossing + 400f)] - offset[Near(crossing - 400f)]), 1.6f * radius);
        float span = 2f * radius * MathF.Sin(MathF.Acos(1f - (lateral / (2f * radius))));
        int cs = Near(crossing - (0.5f * span)), ce = Near(crossing + (0.5f * span));
        float cFrom = offset[cs], cTo = offset[ce];
        for (int k = cs; k <= ce; k++)
        {
            float x = Math.Clamp(rp[a0 + k].Along - rp[a0 + cs].Along, 0f, span);
            float d = Math.Abs(cTo - cFrom);
            float rise = x <= 0.5f * span ? radius - MathF.Sqrt(Math.Max((radius * radius) - (x * x), 0f)) : d - (radius - MathF.Sqrt(Math.Max((radius * radius) - ((span - x) * (span - x)), 0f)));
            offset[k] = cFrom + (MathF.Sign(cTo - cFrom) * Math.Clamp(rise, 0f, d));
        }
        var raw = Enumerable.Range(0, n).Select(k => axis[k] + (normals[k] * offset[k])).ToList();
        if (_grid.Hash(0, 4, 850) < TunnelShare)
        {
            Shortcut(raw, rp, a0, crossing, h);
        }
        var (even, from0) = GeneratedLines.Even(raw);
        var source = from0.Select(f => a0 + f).ToList();
        var p = Ease(even, source, gapWeight, crossing);
        (p, source) = Resample(p, source);
        int count = p.Count;

        // The grade: the target height over the river beside each point. It is never under the floor height, a creek's
        // clearance, the gap's bench height or the viaduct's. It is held to the grade limit both ways and eased into curves.
        var alongs = new float[count];
        for (int k = 1; k < count; k++)
        {
            alongs[k] = alongs[k - 1] + p[k].DistanceTo(p[k - 1]);
        }
        var low = source.Select(s => rp[s].Water + Math.Max(_t.RailAboveMin, GapAbove * gapWeight[s])
            + (crossed >= 0 && MathF.Abs(rp[s].Along - crossing) < 250f ? ViaductAbove : 0f)).ToArray();
        var draft = new GeneratedLines.Line(_lines.All.Count, GeneratedLines.LineKind.Rail,
            p.Select((q, k) => new GeneratedLines.LinePoint(q, 0f, _t.RailFormation, Direction(p, k), alongs[k], rp[source[k]].Floor, rp[source[k]].Gap)).ToList(), -1, 0f);
        var creekCrossings = new List<(GeneratedLines.Line Creek, float Along, float CreekAlong)>();
        foreach (var creek in _lines.All.Where(l => l.Kind == GeneratedLines.LineKind.Creek))
        {
            foreach (var (_, ar, ac) in GeneratedLines.Crossings(draft, creek))
            {
                var at = GeneratedLines.At(creek, ac);
                creekCrossings.Add((creek, ar, ac));
                for (int k = 0; k < count; k++)
                {
                    low[k] = MathF.Abs(alongs[k] - ar) < 64f ? Math.Max(low[k], at.Water + _t.RailBridgeClear) : low[k];
                }
            }
        }
        var y = source.Select((s, k) => Math.Max(rp[s].Water + _t.RailAbove, low[k])).ToArray();
        Limit(y, alongs, _t.RailGrade);
        y = Mean(y, 6);
        for (int k = 0; k < count; k++)
        {
            y[k] = Math.Max(y[k], low[k]);
        }
        Limit(y, alongs, _t.RailGrade);
        for (int k = 0; k < count; k++)
        {
            _points.Add(draft.Points[k] with { Water = y[k] });
        }
        Line = draft with { Points = _points };
        Index();

        // The viaduct: the crossing out to where the earthwork may stand off the water. It goes on while the line stands
        // more than 6 m over the ground, from ViaductMin to ViaductMax long.
        if (crossed >= 0)
        {
            var mid = GeneratedLines.At(river, crossing);
            int km = Enumerable.Range(0, count).MinBy(k => p[k].DistanceSquaredTo(mid.At));
            bool Wet(int k) => _lines.DistanceTo(river, p[k].X, p[k].Y) < (0.5f * rp[source[k]].Width) + WaterInner;
            bool High(int k) => y[k] - _lines.Ground(h, p[k].X, p[k].Y) > 6f;
            int ks = km, ke = km;
            while (ks > 0 && Wet(ks - 1))
            {
                ks--;
            }
            while (ke < count - 1 && Wet(ke + 1))
            {
                ke++;
            }

            // On over high ground, a step each way in turn, while the span is shorter than ViaductMax.
            for (bool grew = true; grew && alongs[ke] - alongs[ks] + Step <= ViaductMax;)
            {
                grew = false;
                if (ks > 0 && High(ks - 1))
                {
                    (ks, grew) = (ks - 1, true);
                }
                if (ke < count - 1 && High(ke + 1) && alongs[ke] - alongs[ks] + Step <= ViaductMax)
                {
                    (ke, grew) = (ke + 1, true);
                }
            }
            while (alongs[ke] - alongs[ks] < ViaductMin && (ks > 0 || ke < count - 1))
            {
                (ks, ke) = (Math.Max(ks - 1, 0), Math.Min(ke + 1, count - 1));
            }
            _viaducts.Add(SpanOf(ks, ke, mid.Water, mid.Width));
        }

        AddTunnels(p, y, alongs, h);
        Grade(h);
        foreach (var (creek, along, creekAlong) in creekCrossings.Where(c => !Unbuilt(c.Along)))
        {
            AddBridge(creek, along, creekAlong);
        }
        LaySidings();
        return true;
    }

    // The open route's line from its planned points. It is graded over its washes on bridges, levelled at its sidings and
    // carried over deep ground on a viaduct. Its tunnels, earthwork and sidings follow as the river's line has them.
    private bool PlanOpen(List<Vector2> p, float[] h)
    {
        int count = p.Count;
        var alongs = new float[count];
        for (int k = 1; k < count; k++)
        {
            alongs[k] = alongs[k - 1] + p[k].DistanceTo(p[k - 1]);
        }
        var g = p.Select(q => _lines.Ground(h, q.X, q.Y)).ToArray();
        var bed = p.Select(q => _grid.Bed(q.X, q.Y)).ToArray();
        var washes = Runs(count, k => bed[k] > RailRoute.WashBed);

        // A wash's bridge stands its clearance and a girder's depth over the wash's floor.
        var low = new float[count];
        foreach (var (ks, ke) in washes)
        {
            float floor = Enumerable.Range(ks, ke - ks + 1).Min(k => g[k]) + _t.RailBridgeClear + 1.5f;
            for (int k = ks; k <= ke; k++)
            {
                low[k] = floor;
            }
        }
        var y = RailRoute.Profile(g, bed.Select(b => b > RailRoute.WashBed ? 0.05f : 1f).ToArray(), low, Step, _t.RailGrade);
        var level = LevelSidings(p, alongs, g, y, washes);
        // A vertical curve at each change of grade: the drawn ground's samples cannot follow a sharp sag, which would bury the track.
        for (int pass = 0; pass < VerticalPasses; pass++)
        {
            var was = (float[])y.Clone();
            for (int k = 1; k + 1 < count; k++)
            {
                y[k] = level.Any(r => k >= r.From && k <= r.To) ? was[k] : (was[k - 1] + was[k] + was[k + 1]) / 3f;
            }
        }
        Limit(y, alongs, _t.RailGrade);

        // A run standing more than a viaduct's depth over the ground, ViaductDeep at its deepest and two bays long, is a
        // viaduct's span. Its grade runs straight from end to end, as the kit's bays need.
        var spans = Runs(count, k => y[k] - g[k] > RailRoute.SpanDepth)
            .Where(r => alongs[r.To] - alongs[r.From] >= (2f * SetPieceKit.Pitch) + (2f * SetPieceKit.AbutmentBack)
                && Enumerable.Range(r.From, r.To - r.From + 1).Max(k => y[k] - g[k]) >= ViaductDeep).ToList();
        foreach (var (ks, ke) in spans)
        {
            for (int k = ks + 1; k < ke; k++)
            {
                y[k] = Mathf.Lerp(y[ks], y[ke], (alongs[k] - alongs[ks]) / (alongs[ke] - alongs[ks]));
            }
        }
        for (int k = 0; k < count; k++)
        {
            _points.Add(new GeneratedLines.LinePoint(p[k], y[k], _t.RailFormation, Direction(p, k), alongs[k], 0f, false));
        }
        Line = new GeneratedLines.Line(_lines.All.Count, GeneratedLines.LineKind.Rail, _points, -1, 0f);
        Index();
        foreach (var (ks, ke) in spans)
        {
            var under = Enumerable.Range(ks, ke - ks + 1).ToList();
            float deep = under.Count(k => y[k] - g[k] >= ViaductDeep) * Step;
            _viaducts.Add(SpanOf(ks, ke, under.Min(k => g[k]), deep));
        }
        AddTunnels(p, y, alongs, h);
        if (_viaducts.Concat(_tunnels).Sum(s => s.To - s.From) > OpenSpansMost || _viaducts.Any(v => MathF.Max(v.Start.Y, v.End.Y) - v.Water > RailRoute.SpanMost))
        {
            return false;
        }
        foreach (var (ks, ke) in washes.Where(r => !Unbuilt(alongs[r.From]) && !Unbuilt(alongs[r.To])))
        {
            AddWashBridge(alongs[ks], alongs[ke]);
        }
        Grade(h);
        LaySidings();
        return true;
    }

    // Levels the line over up to SidingsMax sites where LaySidings will look for sidings. Each is a straight reach clear of
    // washes and deep ground, rising no more than the ruling grade end to end. Each is set to its mean height; the reaches are returned.
    private List<(int From, int To)> LevelSidings(List<Vector2> p, float[] alongs, float[] g, float[] y, List<(int From, int To)> washes)
    {
        int count = p.Count, ease = (int)(200f / Step);
        float end = alongs[^1];
        var picks = new List<(float Slope, int From, int To)>();
        for (int k = ease + 4; k < count; k += 4)
        {
            float length = Mathf.Lerp(_t.SidingMin, _t.SidingMax, _grid.Hash(_grid.Seed, 3 + k, 850));
            float from = alongs[k], to = from + length + (2f * Turnout);
            int km = Array.FindIndex(alongs, a => a >= to);
            if (to > end - 400f || from < 400f || km < 0 || km + ease >= count)
            {
                continue;
            }
            bool straight = Enumerable.Range(k, km - k + 1).All(m => m < 4 || m + 4 >= count || Radius(p[m - 4], p[m], p[m + 4]) > 1500f);
            bool clear = !washes.Any(w => alongs[w.To] > from - 300f && alongs[w.From] < to + 300f)
                && !Enumerable.Range(Math.Max(0, k - ease), Math.Min(count, km + ease + 1) - Math.Max(0, k - ease)).Any(m => y[m] - g[m] > 10f);
            float slope = MathF.Abs(y[km] - y[k]) / (to - from);
            if (straight && clear && slope <= _t.RailGrade)
            {
                picks.Add((slope, k, km));
            }
        }
        var laid = new List<int>();
        var reaches = new List<(int From, int To)>();
        // Reaches under half the grade first, up to the most sidings; steeper ones only to make up the fewest.
        foreach (var (slope, k, km) in picks.OrderBy(q => q.Slope))
        {
            if (laid.Count >= (slope <= 0.5f * _t.RailGrade ? _t.SidingsMax : _t.SidingsMin))
            {
                break;
            }
            if (laid.Any(m => MathF.Abs(alongs[m] - alongs[k]) < 2000f))
            {
                continue;
            }
            float level = Enumerable.Range(k, km - k + 1).Average(m => y[m]);
            for (int m = 0; m < count; m++)
            {
                // The line is held within the grade's cone of the level reach, which keeps it within the grade throughout.
                float off = _t.RailGrade * (m < k ? alongs[k] - alongs[m] : m > km ? alongs[m] - alongs[km] : 0f);
                y[m] = Math.Clamp(y[m], level - off, level + off);
            }
            laid.Add(k);
            reaches.Add((k, km));
        }
        return reaches;
    }

    // A tunnel: each run with more than the tunnel depth of ground over the grade. It reaches out to its portals, where
    // the cut is a third of that.
    private void AddTunnels(IReadOnlyList<Vector2> p, float[] y, float[] alongs, float[] h)
    {
        int count = p.Count;
        var depth = p.Select((q, k) => _lines.Ground(h, q.X, q.Y) - y[k]).ToArray();
        for (int k = 0; k < count; k++)
        {
            if (depth[k] <= _t.RailTunnelDepth || _viaducts.Concat(_tunnels).Any(s => alongs[k] >= s.From && alongs[k] <= s.To))
            {
                continue;
            }
            int ks = k, ke = k;
            while (ks > 0 && depth[ks - 1] > _t.RailTunnelDepth / 3f)
            {
                ks--;
            }
            while (ke < count - 1 && depth[ke + 1] > _t.RailTunnelDepth / 3f)
            {
                ke++;
            }
            _tunnels.Add(SpanOf(ks, ke, 0f, 0f));
        }
    }

    // A bridge over the wash met from `from` to `to` metres along the line, in whole spans with the earthwork's margin either
    // side. As a creek's bridge, it takes a span more at an end whose ground lies more than 4 m under the formation.
    private void AddWashBridge(float from, float to)
    {
        float end = Line.Points[^1].Along, mid = 0.5f * (from + to);
        int spans = Math.Max(2, (int)MathF.Ceiling((to - from + (2f * WaterInner) + 4f) / _t.RailSpan));
        float half = 0.5f * spans * _t.RailSpan;
        (from, to) = (Math.Max(mid - half, 0f), Math.Min(mid + half, end));
        bool Low(float a) => a > 0f && a < end && GeneratedLines.At(Line, a) is var q && _grid.HeightAt(q.At.X, q.At.Y) < q.Water - 4f;
        for (int k = 0; k < 3 && Low(from); k++)
        {
            from = Math.Max(from - _t.RailSpan, 0f);
        }
        for (int k = 0; k < 3 && Low(to); k++)
        {
            to = Math.Min(to + _t.RailSpan, end);
        }
        _bridges.Add(new Bridge(-1, from, to, (int)MathF.Round((to - from) / _t.RailSpan)));
    }

    // Where the river loops out and back, the line may leave it on a straight chord through the ridge nose between. The
    // chord holds one run of TunnelMin to TunnelMax metres under the tunnel depth. It keeps clear of water, pins and the
    // viaduct's crossing, and the chord saving the most is taken.
    private void Shortcut(List<Vector2> raw, IReadOnlyList<GeneratedLines.LinePoint> rp, int a0, float crossing, float[] h)
    {
        var river = _lines.River!;
        int n = raw.Count;
        var path = new float[n];
        for (int k = 1; k < n; k++)
        {
            path[k] = path[k - 1] + raw[k].DistanceTo(raw[k - 1]);
        }
        (int I, int K, float Saved) best = (-1, -1, 0f);
        for (int i = 0; i < n; i += 8)
        {
            for (int k = i + 16; k < n; k += 8)
            {
                float chord = raw[i].DistanceTo(raw[k]), saved = path[k] - path[i] - chord;
                if (chord < ChordMin || chord > ChordMax || saved < 0.2f * chord || saved <= best.Saved
                    || MathF.Abs(rp[a0 + i].Along - crossing) < CrossMetres || MathF.Abs(rp[a0 + k].Along - crossing) < CrossMetres
                    || (rp[a0 + i].Along < crossing) != (rp[a0 + k].Along < crossing))
                {
                    continue;
                }
                if (Chord(raw[i], raw[k], rp[a0 + i].Water + _t.RailAbove, Math.Max(rp[a0 + k].Water, rp[a0 + i].Water - (_t.RailGrade * chord)) + _t.RailAbove, river, h))
                {
                    best = (i, k, saved);
                }
            }
        }
        if (best.I < 0)
        {
            return;
        }
        for (int m = best.I + 1; m < best.K; m++)
        {
            raw[m] = raw[best.I].Lerp(raw[best.K], (path[m] - path[best.I]) / (path[best.K] - path[best.I]));
        }
    }

    // Whether a straight chord from a to b, graded from ya to yb, holds one tunnel run and nothing else deep. It must keep off
    // the water and pins.
    private bool Chord(Vector2 a, Vector2 b, float ya, float yb, GeneratedLines.Line river, float[] h)
    {
        int steps = (int)(a.DistanceTo(b) / Step);
        // Runs deeper than a third of the tunnel depth, where its portals stand: exactly one, reaching the full depth.
        int runs = 0, run = 0, longest = 0;
        bool deep = false;
        for (int s = 0; s <= steps; s++)
        {
            float f = (float)s / steps;
            var q = a.Lerp(b, f);
            float cover = _lines.Ground(h, q.X, q.Y) - Mathf.Lerp(ya, yb, f);
            if (cover > _t.RailTunnelDepth / 3f)
            {
                runs += run == 0 ? 1 : 0;
                run++;
                longest = Math.Max(longest, run);
                deep |= cover > _t.RailTunnelDepth;
            }
            else
            {
                run = 0;
            }
        }
        if (runs != 1 || !deep || longest * Step < TunnelMin || longest * Step > TunnelMax)
        {
            return false;
        }
        for (int s = 0; s <= steps; s += 2)
        {
            var q = a.Lerp(b, (float)s / steps);
            if (_lines.Guard(_lines.Fold(q.X, q.Y)) < 1f || (_lines.NearestOn(river, q.X, q.Y) is { } r && r.Distance < (0.5f * r.Point.Width) + 60f))
            {
                return false;
            }
        }
        return true;
    }

    // The rail eased round any bend tighter than the radius limit, its ends fixed, then pushed back off the water. Each
    // pass smooths only the points near a tight bend.
    private List<Vector2> Ease(List<Vector2> p, List<int> source, float[] gapWeight, float crossing)
    {
        var river = _lines.River!;
        for (int round = 0; round < 4; round++)
        {
            for (int pass = 0; pass < 400; pass++)
            {
                var tight = new bool[p.Count];
                bool any = false;
                for (int k = 4; k + 4 < p.Count; k++)
                {
                    if (Radius(p[k - 4], p[k], p[k + 4]) < 1.02f * _t.RailRadius)
                    {
                        any = true;
                        for (int m = Math.Max(2, k - 12); m <= Math.Min(p.Count - 3, k + 12); m++)
                        {
                            tight[m] = true;
                        }
                    }
                }
                if (!any)
                {
                    break;
                }
                p = p.Select((q, k) => tight[k] ? (p[k - 2] + p[k - 1] + q + p[k + 1] + p[k + 2]) / 5f : q).ToList();
            }
            if (round == 3)
            {
                break;
            }

            // Where easing pulled the rail onto the water's clearance, push it back out, eased over 200 m either way.
            var push = new Vector2[p.Count];
            bool pushed = false;
            for (int k = 0; k < p.Count; k++)
            {
                var near = _lines.NearestOn(river, p[k].X, p[k].Y);
                float want = (0.5f * river.Points[source[k]].Width) + _t.RailClear - 4f;
                if (near is { } nn && nn.Distance < want && gapWeight[source[k]] <= 0f && MathF.Abs(river.Points[source[k]].Along - crossing) > (0.5f * CrossMetres) + 100f)
                {
                    push[k] = (p[k] - nn.Point.At).Normalized() * (want - nn.Distance + 4f);
                    pushed = true;
                }
            }
            if (!pushed)
            {
                break;
            }
            int ease = (int)(200f / Step);
            p = p.Select((q, k) =>
            {
                var most = Vector2.Zero;
                for (int m = Math.Max(0, k - ease); m <= Math.Min(p.Count - 1, k + ease); m++)
                {
                    var s = push[m] * (1f - ((float)Math.Abs(k - m) / (ease + 1)));
                    most = s.LengthSquared() > most.LengthSquared() ? s : most;
                }
                return q + most;
            }).ToList();
        }
        return p;
    }

    // The eased points resampled every Step metres, each keeping the river point its nearest source came from.
    private (List<Vector2>, List<int>) Resample(List<Vector2> p, List<int> source)
    {
        var (even, from) = GeneratedLines.Even(p);
        return (even, from.Select(f => source[f]).ToList());
    }

    private Span SpanOf(int ks, int ke, float water, float width)
    {
        var (a, b) = (_points[ks], _points[ke]);
        return new Span(a.Along, b.Along, new Vector3(a.At.X, a.Water, a.At.Y), new Vector3(b.At.X, b.Water, b.At.Y), Heading(a.Direction), Heading(b.Direction), water, width);
    }

    // Puts each segment into every cell within the earthwork's reach of it, a siding's offset beyond.
    private void Index()
    {
        float reach = Reach + SidingOffset;
        for (int s = 0; s + 1 < _points.Count; s++)
        {
            var (a, b) = (_points[s].At, _points[s + 1].At);
            int x0 = (int)MathF.Floor((Math.Min(a.X, b.X) - reach) / CellMetres), x1 = (int)MathF.Floor((Math.Max(a.X, b.X) + reach) / CellMetres);
            int z0 = (int)MathF.Floor((Math.Min(a.Y, b.Y) - reach) / CellMetres), z1 = (int)MathF.Floor((Math.Max(a.Y, b.Y) + reach) / CellMetres);
            for (int cz = z0; cz <= z1; cz++)
            {
                for (int cx = x0; cx <= x1; cx++)
                {
                    if (!_cells.TryGetValue((cx, cz), out var list))
                    {
                        _cells[(cx, cz)] = list = new List<int>();
                    }
                    list.Add(s);
                }
            }
        }
    }

    // 1 away from the unbuilt spans. It eases to 0 over 32 m outside a viaduct, so its ground is left alone. It eases over
    // 32 m inside a tunnel, so the cut runs whole to the portal.
    private float Keep(float along)
    {
        float keep = 1f;
        foreach (var s in _viaducts)
        {
            keep *= Mathf.SmoothStep(0f, 32f, Math.Max(s.From - along, along - s.To));
        }
        foreach (var s in _tunnels)
        {
            keep *= Mathf.SmoothStep(-32f, 0f, Math.Max(s.From - along, along - s.To));
        }
        // A wash's bridge stands over the wash as it is, so no fill dams it.
        foreach (var b in _bridges)
        {
            keep *= b.Creek < 0 ? Mathf.SmoothStep(0f, 32f, Math.Max(b.From - along, along - b.To)) : 1f;
        }
        return keep;
    }

    // Cuts and fills the heights to the formation, flat RailCore past its edge (CutCore in a cut), easing back over RailEase. Never within
    // a line's water and its margin, a held box, or an unbuilt span.
    private void Grade(float[] h)
    {
        int n = _grid.Samples;
        float flat = HalfWidth + _t.RailCore;
        System.Threading.Tasks.Parallel.For(0, n, j =>
        {
            for (int i = 0; i < n; i++)
            {
                float x = _grid.Centre.X - _grid.HalfExtent + (i * _grid.Spacing), z = _grid.Centre.Y - _grid.HalfExtent + (j * _grid.Spacing);
                if (Nearest(x, z, Reach) is not { } near)
                {
                    continue;
                }
                int k = (j * n) + i;
                bool cut = h[k] > near.Point.Water - Sink;
                float target = near.Point.Water - Sink, core = cut ? HalfWidth + CutCore : flat;
                float w = (1f - Mathf.SmoothStep(core, core + _t.RailEase, near.Distance)) * Keep(near.Point.Along);
                float guard = _lines.Guard(_lines.Fold(x, z));
                // Beside the viaduct a fill comes nearer the river, as its approach embankments must, but never nearer a creek.
                bool abutment = !cut && _viaducts.Any(s => near.Point.Along > s.From - 300f && near.Point.Along < s.To + 300f)
                    && _lines.All.All(l => l.Kind != GeneratedLines.LineKind.Creek || _lines.DistanceTo(l, x, z) > FillOuter + 20f);
                w *= (cut ? _lines.WaterGuard(x, z, WaterInner, WaterOuter) : abutment ? _lines.WaterGuard(x, z, WaterOuter, FillInner) : _lines.WaterGuard(x, z, FillInner, FillOuter)) * guard;
                h[k] += (target - h[k]) * w;

                // No ground stands over the formation outside a tunnel's depth: every quad holding the formation is cut under it.
                if (near.Distance < ClampMetres && guard >= 1f && !_tunnels.Any(s => near.Point.Along > s.From + CutCore && near.Point.Along < s.To - CutCore))
                {
                    h[k] = Math.Min(h[k], target);
                }
            }
        });
    }

    // A bridge over the creek met `along` the line, in whole spans. It spans the creek's water as it slants under the toe of a
    // low embankment, and the margin the earthwork keeps off it either side.
    private void AddBridge(GeneratedLines.Line creek, float along, float creekAlong)
    {
        var c = GeneratedLines.At(creek, creekAlong);
        var d = GeneratedLines.At(Line, along).Direction;
        float sine = Math.Max(MathF.Abs(d.Cross(c.Direction)), 0.4f), cosine = MathF.Abs(d.Dot(c.Direction));
        float toe = HalfWidth + (1.5f * (_t.RailBridgeClear + 3f));
        float length = ((c.Width + (2f * toe * cosine)) / sine) + (2f * WaterInner) + 4f;
        int spans = Math.Max(2, (int)MathF.Ceiling(length / _t.RailSpan));
        float half = 0.5f * spans * _t.RailSpan, end = Line.Points[^1].Along;
        float from = Math.Max(along - half, 0f), to = Math.Min(along + half, end);

        // A span more at an end whose ground lies more than 4 m under the formation, up to three. No skirt hangs over a hole.
        bool Low(float a) => a > 0f && a < end && GeneratedLines.At(Line, a) is var q && _grid.HeightAt(q.At.X, q.At.Y) < q.Water - 4f;
        for (int k = 0; k < 3 && Low(from); k++)
        {
            from = Math.Max(from - _t.RailSpan, 0f);
        }
        for (int k = 0; k < 3 && Low(to); k++)
        {
            to = Math.Min(to + _t.RailSpan, end);
        }
        _bridges.Add(new Bridge(creek.Id, from, to, (int)MathF.Round((to - from) / _t.RailSpan)));
    }
    // The sidings on straight level reaches away from the gaps, bridges and spans, at least 2 km apart. Each lies on the
    // side away from the river.
    private void LaySidings()
    {
        int want = _t.SidingsMin + (int)(_grid.Hash(_grid.Seed, 2, 850) * (_t.SidingsMax - _t.SidingsMin + 1));
        var p = _points;
        float end = p[^1].Along;
        var picks = new List<(float Rank, float From, float Length)>();
        for (int k = 0; k < p.Count; k += 4)
        {
            float length = Mathf.Lerp(_t.SidingMin, _t.SidingMax, _grid.Hash(_grid.Seed, 3 + k, 850));
            float from = p[k].Along, to = from + length + (2f * Turnout);
            if (to > end - 200f || from < 200f)
            {
                continue;
            }
            var run = p.Where(q => q.Along >= from && q.Along <= to).ToList();
            bool level = run.Zip(run.Skip(1), (a, b) => MathF.Abs(b.Water - a.Water) / Math.Max(b.Along - a.Along, 1f)).All(g => g < 0.002f);
            bool straight = run.Count > 8 && Enumerable.Range(4, run.Count - 8).All(m => Radius(run[m - 4].At, run[m].At, run[m + 4].At) > 1500f);
            bool clear = !run.Any(q => q.Gap) && !_bridges.Any(b => b.To > from - 200f && b.From < to + 200f)
                && !_viaducts.Concat(_tunnels).Any(s => s.To > from - 300f && s.From < to + 300f);
            if (level && straight && clear)
            {
                picks.Add((_grid.Hash(_grid.Seed, 1000 + k, 850), from, length));
            }
        }
        foreach (var (_, from, length) in picks.OrderBy(q => q.Rank))
        {
            if (_sidings.Count >= want)
            {
                break;
            }
            if (_sidings.Any(s => MathF.Abs(s.From - from) < 2000f))
            {
                continue;
            }
            float to = from + length + (2f * Turnout), mid = 0.5f * (from + to);
            var at = GeneratedLines.At(Line, mid);
            // Away from the river; on open country to the seed's side, where GeneratedTrack stands its poles.
            var near = _lines.River is { } river ? _lines.NearestOn(river, at.At.X, at.At.Y) : null;
            int side = _lines.River == null ? (_grid.Hash(_grid.Seed, 6, 850) < 0.5f ? -1 : 1) : near is { } r ? (at.At - r.Point.At).Dot(new Vector2(-at.Direction.Y, at.Direction.X)) > 0f ? 1 : -1 : 1;
            var off = at.At + (new Vector2(-at.Direction.Y, at.Direction.X) * side * SidingOffset);
            _sidings.Add(new Siding(from, to, side, new Vector3(off.X, at.Water, off.Y), Heading(at.Direction), length));
        }
        _sidings.Sort((a, b) => a.From.CompareTo(b.From));
    }

    /// <summary>A stretch of the line left unbuilt: metres along from and to, and its ends (a tunnel's portals) at the
    /// formation's height. Each end has the line's heading in degrees from world x toward z. A viaduct's also carries the
    /// river's water height and width at the crossing; a tunnel's are 0.</summary>
    public readonly record struct Span(float From, float To, Vector3 Start, Vector3 End, float StartHeading, float EndHeading, float Water, float Width);

    /// <summary>A creek bridge: the creek's line id, metres along the rail from and to, and its count of equal spans.</summary>
    public readonly record struct Bridge(int Creek, float From, float To, int Spans);

    /// <summary>A siding: metres along the main line from and to, its turnouts included, and its side, +1 right looking downstream.
    /// Then its middle at the formation's height, its heading in degrees from world x toward z, and its straight length.</summary>
    public readonly record struct Siding(float From, float To, int Side, Vector3 Middle, float Heading, float Length);
}
