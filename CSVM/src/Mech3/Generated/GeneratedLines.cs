using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// A generated world's lines (<see cref="BiomeProfile.LineTune"/>): world-space polylines with a kind. Each point carries a
/// width, a water height and a valley floor width, which placers, lanes and missions read back. On a ridge-and-valley world
/// the river follows valleys regraded to drain its way and turns through water gaps it cuts (<see cref="ParallelRidges.Cut"/>),
/// fed by creeks. On a world with breaks it runs down their floor. The grid carves each line's bed and draws its bed
/// ribbon over the ground. Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedLines.cs.
/// </summary>
public sealed class GeneratedLines
{
    // Metres between a line's points, a quarter of the mesh's quad.
    private const float Step = 16f;

    // The side of the index's cells, metres.
    private const float CellMetres = 128f;

    // Metres a valley wall holds over a dam's level, wider than a rail embankment's top.
    private const float WallHold = 96f;

    // The side of the squares BedOrWithin keeps a clearance for; it divides CellMetres.
    private const float ClearMetres = 32f;

    // A ribbon part's side within a 64 m quad, metres; a quad splits into Parts x Parts of them.
    private const int Parts = 4;

    // An edge sheet's width over its height (appalachia_gravel_edge: 256 x 64, its HD 1024 x 256).
    private const float EdgeAspect = 4f;

    // A lake's bare rim: metres it rises over the water, and grid samples from the water it may lie.
    private const float ShoreRise = 2.5f;
    private const int ShoreSamples = 3;

    // A dam's creek starts this far downstream of the wall's line and swings this far off its way. The way is searched on
    // squares of WayMetres, where WayRise metres of ground above its start double a metre's cost, to a line WayFall lower.
    private const float DamFoot = 60f, DamCreekSwing = 45f, WayMetres = 64f, WayRise = 3f, WayFall = 2f;

    // Its bed lies level this far past the water, half a ground quad's diagonal. In a narrower one the quads' slopes stand
    // through the water.
    private const float DamCreekChannel = 45f;

    // TUNE. Metres a creek's head widens over where it springs inside the map.
    private const float SpringMetres = 240f;

    private readonly GeneratedWorld.Grid _grid;
    private readonly ParallelRidges? _field;
    private readonly BiomeProfile.LineTune _t;
    private readonly IReadOnlyList<Rect2> _held;
    private readonly float _fall;
    private readonly float _middle;
    private readonly float _inner;

    // The river's valleys (array index of the lower ridge) and each floor's rise along the strike, which replaces the fall.
    private readonly Dictionary<int, Func<float, float>> _valleys = new();
    private readonly List<Course> _courses = new();
    private readonly List<Line> _lines = new();
    private readonly List<WaterGap> _gaps = new();
    private readonly List<GapPlan> _gapPlans = new();
    private readonly Dictionary<(int, int), List<(int Line, int Segment)>> _cells = new();
    private readonly List<Lake> _lakes = new();
    // The box a dam's creek starts in, by line: the one held box its bed is cut into.
    private readonly Dictionary<int, Rect2> _own = new();
    private readonly SquareCache<(float Edge, float Faded)> _clearance;

    private GeneratedLines(GeneratedWorld.Grid grid, ParallelRidges? ridges, BiomeProfile.LineTune tune, IReadOnlyList<Rect2> held)
    {
        _grid = grid;
        _clearance = new SquareCache<(float Edge, float Faded)>(grid, ClearMetres, Clearance);
        _field = ridges;
        _t = tune;
        _held = held;
        _fall = grid.Profile.ParallelRidges.FloorFall;
        _middle = grid.HalfExtent - (0.5f * grid.BorderMetres);
        _inner = grid.HalfExtent - grid.BorderMetres;
    }

    /// <summary>What a line is: the river, a creek feeding it or running off the map, or the rail line (<see cref="Rail"/>).</summary>
    public enum LineKind
    {
        River,
        Creek,
        Rail,
    }

    /// <summary>The rail line along the river, null where none was laid. It is not one of <see cref="All"/>, which hold water.</summary>
    public GeneratedRail? Rail { get; private set; }

    /// <summary>Every line laid, the river first, then the creeks.</summary>
    public IReadOnlyList<Line> All => _lines;

    /// <summary>The river, null where none was laid.</summary>
    public Line? River => _lines.Find(l => l.Kind == LineKind.River);

    /// <summary>Where a line crosses a ridge: the water gaps, in order down the river.</summary>
    public IReadOnlyList<WaterGap> Gaps => _gaps;

    /// <summary>The lakes flooded (<see cref="Flood"/>), none until a caller floods one.</summary>
    public IReadOnlyList<Lake> Lakes => _lakes;

    /// <summary>The metres any line's carve reaches from its middle; past it no line changes the ground.</summary>
    internal float Reach => (0.5f * _t.WidthMax * (1f + _t.WidthSwing)) + _t.ChannelMetres + _t.BankMetres;

    // The ridge field the river is planned over. Only the river's paths read it; a world with no ridges lays no river.
    private ParallelRidges Ridges => _field ?? throw new InvalidOperationException("no ridge field under the river");

    /// <summary>The point <paramref name="along"/> metres down <paramref name="line"/> from its source, its water height,
    /// width and direction interpolated between its points.</summary>
    public static LinePoint At(Line line, float along)
    {
        ArgumentNullException.ThrowIfNull(line);
        var p = line.Points;
        int lo = 0, hi = p.Count - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            (lo, hi) = p[mid].Along <= along ? (mid, hi) : (lo, mid);
        }
        float span = p[hi].Along - p[lo].Along;
        return Lerp(p[lo], p[hi], span > 0f ? Math.Clamp((along - p[lo].Along) / span, 0f, 1f) : 0f);
    }

    /// <summary>Where two lines cross or meet: each place, and the metres along each.</summary>
    public static IReadOnlyList<(Vector2 At, float AlongA, float AlongB)> Crossings(Line a, Line b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var found = new List<(Vector2, float, float)>();
        for (int i = 0; i + 1 < a.Points.Count; i++)
        {
            for (int j = 0; j + 1 < b.Points.Count; j++)
            {
                var (p, r) = (a.Points[i].At, a.Points[i + 1].At - a.Points[i].At);
                var (q, s) = (b.Points[j].At, b.Points[j + 1].At - b.Points[j].At);
                float den = r.Cross(s);
                if (MathF.Abs(den) < 1e-6f)
                {
                    continue;
                }
                float u = (q - p).Cross(s) / den, v = (q - p).Cross(r) / den;
                if (u >= 0f && u <= 1f && v >= 0f && v <= 1f)
                {
                    found.Add((p + (u * r), a.Points[i].Along + (u * r.Length()), b.Points[j].Along + (v * s.Length())));
                }
            }
        }
        if (a.Into == b.Id && found.Count == 0)
        {
            found.Add((a.Points[^1].At, a.Points[^1].Along, a.IntoAlong));
        }
        return found;
    }

    /// <summary>Whether a line's carve or drawn bed, or the rail's earthwork, comes within <paramref name="margin"/> metres of a world point.</summary>
    public bool Near(float x, float z, float margin) =>
        (Nearest(x, z, margin + Reach) is { } n && n.Distance - (0.5f * n.Point.Width) - Carved(n.Line) < margin) || (Rail?.Near(x, z, margin) ?? false);

    /// <summary>Whether a world point lies on a line's drawn bed, its water and fade, in a lake or its
    /// rim, or on the rail's bed.</summary>
    public bool OnBed(float x, float z) => OnLineBed(x, z) || (Rail?.OnBed(x, z) ?? false);

    /// <summary>Whether a world point lies on a line's drawn bed, its water and fade, or in a lake or on its rim: <see cref="OnBed"/> but
    /// the rail's.</summary>
    public bool OnLineBed(float x, float z) =>
        NearestEdge(x, z, true) is { Past: <= 0f } || InLake(x, z);

    /// <summary>The water's height at a world point: a lake's level, else the height of the line whose water covers it.
    /// Null on dry ground.</summary>
    public float? WaterAt(float x, float z) =>
        LakeAt(x, z)?.Level ?? (NearestEdge(x, z, false) is { Past: <= 0f } n ? n.At.Point.Water : null);

    /// <summary>The lake holding a world point, by the grid sample nearest it; null where none does.</summary>
    public Lake? LakeAt(float x, float z)
    {
        foreach (var lake in _lakes)
        {
            int i = (int)MathF.Round((x - _grid.Centre.X + _grid.HalfExtent) / _grid.Spacing) - lake.I0;
            int j = (int)MathF.Round((z - _grid.Centre.Y + _grid.HalfExtent) / _grid.Spacing) - lake.J0;
            if (i >= 0 && j >= 0 && i < lake.Cols && j < lake.Rows && lake.Wet[(j * lake.Cols) + i])
            {
                return lake;
            }
        }
        return null;
    }

    /// <summary>Floods the valley behind a dam at <paramref name="dam"/> to <paramref name="level"/>. The dam is a point of the river, or with
    /// <paramref name="ownValley"/> one of a set piece's valley. The lake is every grid sample under the level joined to the valley just upstream of the dam's line. A line's
    /// own water above the level stays the line's, so the river enters at the lake's head. The dam's line runs across the
    /// course out to where the ground passes the level and holds it (<see cref="WallHold"/>). The lake is added to <see cref="Lakes"/> and returned.</summary>
    public Lake Flood(LinePoint dam, float level, bool ownValley = false)
    {
        int n = _grid.Samples;
        float x0 = _grid.Centre.X - _grid.HalfExtent, z0 = _grid.Centre.Y - _grid.HalfExtent, sp = _grid.Spacing;
        var across = new Vector2(-dam.Direction.Y, dam.Direction.X);
        float Out(float sign) => Wall(dam.At, across * sign, 0.5f * dam.Width, level, 4000f) + 64f;
        float left = Out(-1f), right = Out(1f);
        Vector2 Sample(int i, int j) => new(x0 + (i * sp), z0 + (j * sp));
        bool Open(int i, int j)
        {
            var p = Sample(i, j);
            var o = p - dam.At;
            float a = o.Dot(across);
            if ((MathF.Abs(o.Dot(dam.Direction)) < 0.75f * sp && a > -left && a < right) || Blocked(p) || _grid.HeightAt(p.X, p.Y) >= level)
            {
                return false;
            }
            // A line's water at or over the level is its own, not the lake's.
            return NearestIndexed(p.X, p.Y, Reach) is not { } line || line.Distance > (0.5f * line.Point.Width) + Fade(line) || line.Point.Water < level;
        }
        var start = ownValley ? dam.At - (96f * dam.Direction) : At(River ?? throw new InvalidOperationException("no river to dam"), dam.Along - 96f).At;
        var wet = new bool[n * n];
        var queue = new Queue<(int, int)>();
        int si = (int)MathF.Round((start.X - x0) / sp), sj = (int)MathF.Round((start.Y - z0) / sp);
        if (si >= 0 && sj >= 0 && si < n && sj < n && Open(si, sj))
        {
            wet[(sj * n) + si] = true;
            queue.Enqueue((si, sj));
        }
        while (queue.Count > 0)
        {
            var (i, j) = queue.Dequeue();
            foreach (var (a, b) in new[] { (i + 1, j), (i - 1, j), (i, j + 1), (i, j - 1) })
            {
                if (a >= 0 && b >= 0 && a < n && b < n && !wet[(b * n) + a] && Open(a, b))
                {
                    wet[(b * n) + a] = true;
                    queue.Enqueue((a, b));
                }
            }
        }
        int iLo = n, iHi = -1, jLo = n, jHi = -1;
        for (int k = 0; k < wet.Length; k++)
        {
            if (wet[k])
            {
                (iLo, iHi, jLo, jHi) = (Math.Min(iLo, k % n), Math.Max(iHi, k % n), Math.Min(jLo, k / n), Math.Max(jHi, k / n));
            }
        }
        int cols = Math.Max(iHi - iLo + 1, 0), rows = Math.Max(jHi - jLo + 1, 0);
        var kept = new bool[cols * rows];
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < cols; i++)
            {
                kept[(j * cols) + i] = wet[((j + jLo) * n) + i + iLo];
            }
        }
        var lake = new Lake(level, dam, left + right, iLo, jLo, cols, rows, kept);
        _lakes.Add(lake);
        return lake;
    }

    /// <summary>The nearest line to a world point, folded at the border as the ground is. It gives the point on it, the
    /// distance and the side, +1 right looking downstream. Null where no line lies within <paramref name="within"/>.</summary>
    public Nearby? Nearest(float x, float z, float within = float.MaxValue)
    {
        if (within <= Reach)
        {
            return NearestIndexed(x, z, within);
        }
        Nearby? best = null;
        var q = Fold(x, z);
        foreach (var line in _lines)
        {
            for (int k = 0; k + 1 < line.Points.Count; k++)
            {
                float d = Distance(line, k, q);
                best = d <= within && (best == null || d < best.Value.Distance) ? Project(line, k, q) : best;
            }
        }
        return best;
    }

    /// <summary>The line whose water's edge is nearest a world point within <see cref="Reach"/>, or that covers it deepest.
    /// A creek runs on to its river's middle, so at its mouth <see cref="Nearest"/> names the creek out in the river.</summary>
    public Nearby? NearestBank(float x, float z) => NearestEdge(x, z, false)?.At;

    /// <summary>The distance from a world point, folded, to <paramref name="line"/>, metres.</summary>
    public float DistanceTo(Line line, float x, float z)
    {
        ArgumentNullException.ThrowIfNull(line);
        var q = Fold(x, z);
        float best = float.MaxValue;
        for (int k = 0; k + 1 < line.Points.Count; k++)
        {
            best = Math.Min(best, Distance(line, k, q));
        }
        return best;
    }

    /// <summary>A dam's place: the point of <paramref name="line"/> where the valley is narrowest <paramref name="rise"/>
    /// metres above the water. It reads every 256 m, out of the gaps and the border block. Width is that span across the
    /// course, read off the solved ground.</summary>
    public (LinePoint Point, float Width) Narrowest(Line line, float rise = 30f)
    {
        ArgumentNullException.ThrowIfNull(line);
        float Span(LinePoint p)
        {
            var side = new Vector2(-p.Direction.Y, p.Direction.X);
            return Wall(p.At, side, 0.5f * p.Width, p.Water + rise, 3000f) + Wall(p.At, -side, 0.5f * p.Width, p.Water + rise, 3000f);
        }
        return line.Points.Where((p, k) => k % 16 == 0 && !p.Gap && !Blocked(p.At) && !line.Points.Any(q => q.Gap && MathF.Abs(q.Along - p.Along) < 600f))
            .DefaultIfEmpty(line.Points[line.Points.Count / 2]).Select(p => (p, Span(p))).MinBy(n => n.Item2);
    }

    /// <summary>Plans the lines of <paramref name="grid"/>, kept off the <paramref name="held"/> boxes. Over its
    /// <paramref name="ridges"/> it plans the river and cuts its gaps. That runs before the heights solve, so the gaps and
    /// the regrade (<see cref="Fall"/>) show in the ground. On a profile whose river takes the breaks (<c>river_source</c>)
    /// it runs down their floor. A rail across open country (<c>rail_route</c>) needs no river. Null where the seed lays neither.</summary>
    internal static GeneratedLines? Plan(GeneratedWorld.Grid grid, ParallelRidges? ridges, BiomeProfile.LineTune tune, IReadOnlyList<Rect2> held)
    {
        if (grid.Hash(grid.Seed, 0, 800) >= tune.SeedShare)
        {
            return null;
        }
        bool open = tune.RailRoute == BiomeProfile.LineTune.OpenRoute;
        bool breaks = tune.RiverSource == BiomeProfile.LineTune.BreaksRiver && grid.BreaksDepth > 0f, valleys = !open && ridges != null;
        // The open rail's own roll, so a world that lays no line keeps its ground exactly.
        if (!breaks && !valleys && !(open && GeneratedRail.Rolled(grid, tune)))
        {
            return null;
        }
        var lines = new GeneratedLines(grid, ridges, tune, held);
        if (breaks)
        {
            lines.PlanBreaksRiver();
        }
        else if (valleys)
        {
            lines.PlanRiver();
        }
        return lines;
    }

    // A course resampled every Step metres along it, keeping its ends, and the point of the course each sample came from.
    internal static (List<Vector2> Points, List<int> From) Even(List<Vector2> points)
    {
        var even = new List<Vector2> { points[0] };
        var from = new List<int> { 0 };
        float carry = 0f;
        for (int k = 1; k < points.Count; k++)
        {
            var (a, b) = (points[k - 1], points[k]);
            float len = a.DistanceTo(b);
            for (float f = Step - carry; f < len; f += Step)
            {
                even.Add(a.Lerp(b, f / len));
                from.Add(f < 0.5f * len ? k - 1 : k);
            }
            carry = len <= 0f ? carry : (carry + len) % Step;
        }
        if (even[^1].DistanceTo(points[^1]) > 1f)
        {
            even.Add(points[^1]);
            from.Add(points.Count - 1);
        }
        return (even, from);
    }

    /// <summary>A test whether a world point lies under <paramref name="metres"/> of any of <paramref name="lines"/>, as
    /// <see cref="DistanceTo"/> reads it, through a segment index built once. A search that asks many points uses it.</summary>
    internal Func<float, float, bool> WithinOf(IReadOnlyList<Line> lines, float metres)
    {
        var cells = new Dictionary<(int, int), List<(Line Line, int Segment)>>();
        foreach (var line in lines)
        {
            for (int s = 0; s + 1 < line.Points.Count; s++)
            {
                var (a, b) = (line.Points[s].At, line.Points[s + 1].At);
                int x0 = (int)MathF.Floor((Math.Min(a.X, b.X) - metres) / CellMetres), x1 = (int)MathF.Floor((Math.Max(a.X, b.X) + metres) / CellMetres);
                int z0 = (int)MathF.Floor((Math.Min(a.Y, b.Y) - metres) / CellMetres), z1 = (int)MathF.Floor((Math.Max(a.Y, b.Y) + metres) / CellMetres);
                for (int cz = z0; cz <= z1; cz++)
                {
                    for (int cx = x0; cx <= x1; cx++)
                    {
                        if (!cells.TryGetValue((cx, cz), out var list))
                        {
                            cells[(cx, cz)] = list = new List<(Line, int)>();
                        }
                        list.Add((line, s));
                    }
                }
            }
        }
        return (x, z) =>
        {
            var q = Fold(x, z);
            return cells.TryGetValue(((int)MathF.Floor(q.X / CellMetres), (int)MathF.Floor(q.Y / CellMetres)), out var list)
                && list.Exists(c => Distance(c.Line, c.Segment, q) < metres);
        };
    }

    /// <summary>A line's point nearest a world point, folded, through the index; null past its reach.</summary>
    internal Nearby? NearestOn(Line line, float x, float z)
    {
        var q = Fold(x, z);
        Nearby? best = null;
        if (!_cells.TryGetValue(((int)MathF.Floor(q.X / CellMetres), (int)MathF.Floor(q.Y / CellMetres)), out var list))
        {
            return null;
        }
        foreach (var (l, k) in list)
        {
            if (l != line.Id)
            {
                continue;
            }
            float d = Distance(line, k, q);
            best = best == null || d < best.Value.Distance ? Project(line, k, q) : best;
        }
        return best;
    }

    /// <summary>Whether valley <paramref name="v"/> (the array index of its lower ridge) is regraded to the river's fall.</summary>
    internal bool Regraded(int v) => _valleys.ContainsKey(v);

    /// <summary>The floor's own rise at a world point in place of the ridge field's <paramref name="fall"/>, less the
    /// <paramref name="swell"/> over the river's valleys. A river valley rises along its course as the river's water does,
    /// blended into its neighbours across each ridge's crest. Elsewhere it is the fall unchanged.</summary>
    internal float Fall(float x, float z, float fall, float swell)
    {
        if (_valleys.Count == 0)
        {
            return fall;
        }
        var o = Ridges.Folded(x, z);
        float s = o.Dot(Ridges.Along), t = o.Dot(Ridges.Across);
        var (lo, hi) = Ridges.Bracket(s, t);
        if (!_valleys.ContainsKey(lo) && !_valleys.ContainsKey(lo - 1) && !_valleys.ContainsKey(hi))
        {
            return fall;
        }
        float bLo = 1f - Mathf.SmoothStep(0f, _t.RegradeMetres, t - Ridges.Line(lo, s));
        float bHi = 1f - Mathf.SmoothStep(0f, _t.RegradeMetres, Ridges.Line(hi, s) - t);
        float Blend(Func<int, float> f)
        {
            float mid = f(lo);
            return mid + (((0.5f * (f(lo - 1) + mid)) - mid) * bLo) + (((0.5f * (mid + f(hi))) - mid) * bHi);
        }
        return Blend(v => _valleys.TryGetValue(v, out var rise) ? rise(s) : _fall * s) - (Blend(v => _valleys.ContainsKey(v) ? 1f : 0f) * swell);
    }

    /// <summary>Lays each planned line's water from the solved heights <paramref name="h"/> and carves its bed into them,
    /// the river first, then the creeks over the carved river. Each metre taken out is added to <paramref name="carved"/>.
    /// A world with no course planned only grades its open rail (<see cref="GeneratedRail.LayOpen"/>), so it may get a null <paramref name="carved"/>.</summary>
    internal void Carve(float[] h, float[] carved)
    {
        CarveCourses(_courses.Where(c => c.Kind == LineKind.River).ToList(), h, carved);
        CarveCourses(_courses.Where(c => c.Kind == LineKind.Creek).ToList(), h, carved);
        if (_field != null)
        {
            // A dam's creek last: its way reads the carved ground and the other lines' water.
            int planned = _courses.Count;
            PlanDamCreeks(h);
            CarveCourses(_courses.Skip(planned).ToList(), h, carved);
        }
        foreach (var gap in _gapPlans)
        {
            var river = River!;
            int at = Nearest(river, gap.Crossing);
            _gaps.Add(new WaterGap(river.Id, gap.Ridge, river.Points[at].Along, gap.Crossing, gap.Drop, gap.Cut, gap.Bench));
        }
        // The rail is graded last, over the carved beds, so its earthwork can keep off their water.
        Rail = _t.RailRoute == BiomeProfile.LineTune.OpenRoute ? GeneratedRail.LayOpen(_grid, this, _t, h) : GeneratedRail.Lay(_grid, this, Ridges, _t, _held, h);
    }

    /// <summary>Whether the ground at a world point is a water gap's wall, which the grid draws as rock where it is steep.</summary>
    internal bool Rock(float x, float z)
    {
        if (_gapPlans.Count == 0)
        {
            return false;
        }
        var o = Ridges.Folded(x, z);
        float s = o.Dot(Ridges.Along), t = o.Dot(Ridges.Across);
        foreach (var g in _gapPlans)
        {
            float ds = MathF.Abs(s - g.Cut.Along), floor = 0.5f * g.Cut.FloorWidth, ramp = g.Cut.HalfWidth - g.Cut.FloorWidth;
            if (ds > floor - 20f && ds < floor + ramp + 60f && MathF.Abs(t - Ridges.Line(g.RidgeArray, s)) < 700f)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Adds the bed ribbon over one 64 m ground quad to <paramref name="mesh"/> at priority 1. The water's width draws
    /// in <paramref name="bed"/>, fading out over the bank in <paramref name="bank"/>. Corners and normals are the
    /// quad's in BuildChunk's order. Its parts split low corner to high as the quad does, so the ribbon lies on the ground.
    /// A track that fords the river draws on the bed: the bed is cut where each of <paramref name="fords"/> is 0, and
    /// <paramref name="ford"/> paints each piece.</summary>
    internal void AddBed(GameZMesh mesh, Vector3[] corners, Vector3[] normals, Func<Vector3, Vector3, Color> colour, int bed, int bank,
        IReadOnlyList<Func<Vector3, float>> fords, Action<GameZPolygon> ford)
    {
        var low = corners[0];
        float size = corners[2].X - low.X, part = size / Parts;
        if (NearestIndexed(low.X + (0.5f * size), low.Z + (0.5f * size), (0.71f * size) + Reach) is not { } near
            || near.Distance > (0.71f * size) + (0.5f * near.Point.Width) + Fade(near))
        {
            return;
        }
        Vector3 Point(float fx, float fz)
        {
            // The quad's own triangles, split from its low corner to its high one, so the height is the ground's.
            float h = fz >= fx ? corners[0].Y + (fx * (corners[2].Y - corners[1].Y)) + (fz * (corners[1].Y - corners[0].Y))
                : corners[0].Y + (fx * (corners[3].Y - corners[0].Y)) + (fz * (corners[2].Y - corners[3].Y));
            return new Vector3(low.X + (fx * size), h, low.Z + (fz * size));
        }
        Vector3 Normal(Vector3 p)
        {
            float fx = (p.X - low.X) / size, fz = (p.Z - low.Z) / size;
            return normals[0].Lerp(normals[3], fx).Lerp(normals[1].Lerp(normals[2], fx), fz).Normalized();
        }
        for (int b = 0; b < Parts; b++)
        {
            for (int a = 0; a < Parts; a++)
            {
                float cx = low.X + ((a + 0.5f) * part), cz = low.Z + ((b + 0.5f) * part);
                if (NearestIndexed(cx, cz, Reach) is not { } n || n.Distance > (0.71f * part) + (0.5f * n.Point.Width) + Fade(n))
                {
                    continue;
                }
                float hw = 0.5f * n.Point.Width, fade = Fade(n);
                var line = n.Line;
                // The bank's edge stays off a steep wall, where its fade would smear down the slope.
                bool steep = Normal(Point((a + 0.5f) / Parts, (b + 0.5f) / Parts)).Y < 0.9f;
                float f0 = (float)a / Parts, f1 = (float)(a + 1) / Parts, g0 = (float)b / Parts, g1 = (float)(b + 1) / Parts;
                foreach (var tri in new[] { new[] { (f0, g0), (f0, g1), (f1, g1) }, new[] { (f0, g0), (f1, g1), (f1, g0) } })
                {
                    var v = tri.Select(c => Point(c.Item1, c.Item2)).Select(p => (P: p, S: Signed(line, p.X, p.Z))).ToList();
                    // The bank sheet is the bed texture's top quarter, so the bed picks up at the sheet's last row and the join shows no break.
                    Vector2 Bed((Vector3 P, float S) c) => new(BankU(line, c.P, fade), (1f + ((hw - MathF.Abs(c.S)) / fade)) / EdgeAspect);
                    var across = Clip(Clip(v, s => s + hw), s => hw - s);
                    // The picture mirrors at the middle, which bars leave dry: a piece over it would smear, so it is cut there.
                    var pieces = _t.BraidShare > 0f ? new[] { Clip(across, s => s), Clip(across, s => -s) } : new[] { across };
                    foreach (var cut in fords)
                        pieces = pieces.SelectMany(p => new[] { Clip(p, c => cut(c.P)), Clip(p, c => -cut(c.P)) }).ToArray();
                    foreach (var piece in pieces)
                    {
                        if (Emit(mesh, piece, bed, colour, Normal, Bed) is { } laid)
                            ford(laid);
                    }
                    if (steep)
                        continue;
                    Emit(mesh, Clip(Clip(v, s => s + hw + fade), s => -s - hw), bank, colour, Normal, c => new Vector2(BankU(line, c.P, fade), 1f + ((c.S + hw) / fade)));
                    Emit(mesh, Clip(Clip(v, s => s - hw), s => hw + fade - s), bank, colour, Normal, c => new Vector2(BankU(line, c.P, fade), 1f - ((c.S - hw) / fade)));
                }
            }
        }
    }

    /// <summary>The height a lake's bare rim reaches up to round (<paramref name="x"/>, <paramref name="z"/>), or null away
    /// from every lake's shore and below its dam. Ground under it is the lake's bed or its rim.</summary>
    internal float? ShoreTop(float x, float z)
    {
        foreach (var lake in _lakes)
        {
            int i = (int)MathF.Round((x - _grid.Centre.X + _grid.HalfExtent) / _grid.Spacing) - lake.I0;
            int j = (int)MathF.Round((z - _grid.Centre.Y + _grid.HalfExtent) / _grid.Spacing) - lake.J0;
            if (i < -ShoreSamples || j < -ShoreSamples || i >= lake.Cols + ShoreSamples || j >= lake.Rows + ShoreSamples
                || (new Vector2(x, z) - lake.Dam.At).Dot(lake.Dam.Direction) > 0f)
            {
                continue;
            }
            for (int b = Math.Max(j - ShoreSamples, 0); b <= Math.Min(j + ShoreSamples, lake.Rows - 1); b++)
            {
                for (int a = Math.Max(i - ShoreSamples, 0); a <= Math.Min(i + ShoreSamples, lake.Cols - 1); a++)
                {
                    if (lake.Wet[(b * lake.Cols) + a])
                    {
                        return lake.Level + ShoreRise;
                    }
                }
            }
        }
        return null;
    }

    /// <summary>1 clear of every line's water, 0 within <paramref name="inner"/> metres past a line's edge, easing between
    /// that and <paramref name="outer"/>. What the rail's earthwork keeps off, so it never dams a line.</summary>
    internal float WaterGuard(float x, float z, float inner, float outer)
    {
        var q = Fold(x, z);
        var best = new Dictionary<int, Nearby>();
        foreach (var (l, k) in Candidates(q))
        {
            float d = Distance(_lines[l], k, q);
            if (!best.TryGetValue(l, out var was) || d < was.Distance)
            {
                best[l] = Project(_lines[l], k, q);
            }
        }
        float keep = 1f;
        foreach (var n in best.Values)
        {
            float edge = 0.5f * n.Point.Width;
            keep *= Mathf.SmoothStep(edge + inner, edge + outer, n.Distance);
        }
        return keep;
    }

    /// <summary>The weight of the wash an open rail bridges at a world point. It is 1 within <paramref name="margin"/>
    /// metres of a line's water, else the grid's dry one (<see cref="GeneratedWorld.Grid.Bed"/>).</summary>
    internal float Wash(Vector2 p, float margin) => NearestEdge(p.X, p.Y, false) is { } n && n.Past < margin ? 1f : _grid.Bed(p.X, p.Y);

    /// <summary><see cref="OnBed"/>, or within <paramref name="margin"/> metres of a line's water, from one look through the index.
    /// A 32 m square whose clearance passes the margin and every fade skips the look.</summary>
    internal bool BedOrWithin(float x, float z, float margin)
    {
        var q = Fold(x, z);
        var square = ((int)MathF.Floor(q.X / ClearMetres), (int)MathF.Floor(q.Y / ClearMetres));
        var (edge, faded) = _clearance[square];
        bool line = (edge < margin && NearestEdge(x, z, false) is { } n && n.Past < margin) || (faded <= 0f && NearestEdge(x, z, true) is { Past: <= 0f });
        return line || InLake(x, z) || (Rail?.OnBed(x, z) ?? false);
    }

    // A world point folded into the grid as the ridge field folds it, as a world point. With no ridges, as the ground's noise folds.
    internal Vector2 Fold(float x, float z) => _grid.Centre + (_field?.Folded(x, z)
        ?? new Vector2(GeneratedWorld.FoldBorder(x - _grid.Centre.X, _grid.HalfExtent, _grid.BorderMetres), GeneratedWorld.FoldBorder(z - _grid.Centre.Y, _grid.HalfExtent, _grid.BorderMetres)));

    // Fold's inverse on one axis: the grid offset short of the border block's middle that folds to `offset`, or with `far`
    // its mirror past it. Past what the rounded fold reaches, the middle itself.
    internal float Unfold(float offset, bool far)
    {
        float round = _field?.Round ?? 0f, d = _middle - MathF.Abs(offset);
        float u = d >= round ? d : MathF.Sqrt(2f * round * Math.Max(d - (0.5f * round), 0f));
        return MathF.CopySign(far ? _middle + u : _middle - u, offset);
    }

    // Whether a grid offset lies in the border block, where Unfold has a far side.
    internal bool InBorder(float offset) => MathF.Abs(offset) > _inner;

    // Whether a world point lies in the border block, where the field and the lines are mirrored.
    internal bool Blocked(Vector2 p) => Math.Max(MathF.Abs(p.X - _grid.Centre.X), MathF.Abs(p.Y - _grid.Centre.Y)) > _inner;

    // 0 within a held box and half the pin margin, 1 past the margin. The box `but` holds nothing off.
    internal float Guard(Vector2 q, Rect2? but = null)
    {
        float keep = 1f;
        foreach (var box in _held)
        {
            if (box == but)
            {
                continue;
            }
            float d = Outside(box, q);
            keep *= Mathf.SmoothStep(0.5f * _t.PinMargin, _t.PinMargin, d);
        }
        return keep;
    }

    // A per-sample field at a world point, bilinear between the grid's samples.
    internal float Ground(float[] h, float x, float z)
    {
        int n = _grid.Samples;
        float u = Math.Clamp((x - _grid.Centre.X + _grid.HalfExtent) / _grid.Spacing, 0f, n - 1.001f), v = Math.Clamp((z - _grid.Centre.Y + _grid.HalfExtent) / _grid.Spacing, 0f, n - 1.001f);
        int a = (int)u, b = (int)v, k = (b * n) + a;
        float fu = u - a, fv = v - b;
        float lo = h[k] + ((h[k + 1] - h[k]) * fu), hi = h[k + n] + ((h[k + n + 1] - h[k + n]) * fu);
        return lo + ((hi - lo) * fv);
    }

    // One polygon at priority 1 over a clipped piece, each corner a vertex of its own. Null where nothing is left to draw.
    private static GameZPolygon? Emit(GameZMesh mesh, List<(Vector3 P, float S)> piece, int material, Func<Vector3, Vector3, Color> colour, Func<Vector3, Vector3> normal, Func<(Vector3 P, float S), Vector2> uv)
    {
        if (piece.Count < 3 || material < 0)
        {
            return null;
        }
        var poly = new GameZPolygon
        {
            MaterialIndex = material,
            Priority = 1,
            UvCoords = new List<Vector2>(piece.Count),
            VertexColors = new List<Color>(piece.Count),
            NormalIndices = new List<int>(piece.Count),
        };
        foreach (var c in piece)
        {
            var (p, n) = (c.P, normal(c.P));
            mesh.Vertices.Add(p);
            mesh.Normals.Add(n);
            poly.VertexIndices.Add(mesh.Vertices.Count - 1);
            poly.NormalIndices.Add(mesh.Vertices.Count - 1);
            poly.UvCoords.Add(uv(c));
            poly.VertexColors.Add(colour(p, n));
        }
        mesh.Polygons.Add(poly);
        return poly;
    }

    // The part of a convex piece where `keep` of its value is 0 or above, cut along each edge crossing 0.
    private static List<(Vector3 P, float S)> Clip(List<(Vector3 P, float S)> piece, Func<float, float> keep) => Clip(piece, c => keep(c.S));

    private static List<(Vector3 P, float S)> Clip(List<(Vector3 P, float S)> piece, Func<(Vector3 P, float S), float> keep)
    {
        var kept = new List<(Vector3, float)>(piece.Count + 1);
        for (int k = 0; k < piece.Count; k++)
        {
            var (p, q) = (piece[k], piece[(k + 1) % piece.Count]);
            float vp = keep(p), vq = keep(q);
            if (vp >= 0f)
            {
                kept.Add(p);
            }
            if ((vp >= 0f) != (vq >= 0f))
            {
                float f = vp / (vp - vq);
                kept.Add((p.P.Lerp(q.P, f), Mathf.Lerp(p.S, q.S, f)));
            }
        }
        return kept;
    }

    private static LinePoint Lerp(LinePoint a, LinePoint b, float f) =>
        new(a.At.Lerp(b.At, f), Mathf.Lerp(a.Water, b.Water, f), Mathf.Lerp(a.Width, b.Width, f), a.Direction.Lerp(b.Direction, f).Normalized(),
            Mathf.Lerp(a.Along, b.Along, f), Mathf.Lerp(a.Floor, b.Floor, f), f < 0.5f ? a.Gap : b.Gap);

    // The nearest of a line's points to a world point.
    private static int Nearest(Line line, Vector2 q)
    {
        int best = 0;
        for (int k = 1; k < line.Points.Count; k++)
        {
            best = line.Points[k].At.DistanceSquaredTo(q) < line.Points[best].At.DistanceSquaredTo(q) ? k : best;
        }
        return best;
    }

    // Metres from a point to the segment from a to b.
    private static float Segment(Vector2 p, Vector2 a, Vector2 b)
    {
        var d = b - a;
        float f = d.LengthSquared() > 0f ? Math.Clamp((p - a).Dot(d) / d.LengthSquared(), 0f, 1f) : 0f;
        return p.DistanceTo(a + (d * f));
    }

    // Project's distance alone, by the same arithmetic, so a search builds the point only for the nearest.
    private static float Distance(Line line, int k, Vector2 q)
    {
        var (a, b) = (line.Points[k].At, line.Points[k + 1].At);
        var along = b - a;
        float f = along.LengthSquared() > 0f ? Math.Clamp((q - a).Dot(along) / along.LengthSquared(), 0f, 1f) : 0f;
        return q.DistanceTo(a.Lerp(b, f));
    }

    // The point on segment k of a line nearest q, its distance and side.
    private static Nearby Project(Line line, int k, Vector2 q)
    {
        var (a, b) = (line.Points[k], line.Points[k + 1]);
        var along = b.At - a.At;
        float f = along.LengthSquared() > 0f ? Math.Clamp((q - a.At).Dot(along) / along.LengthSquared(), 0f, 1f) : 0f;
        var p = Lerp(a, b, f);
        return new Nearby(line, p, q.DistanceTo(p.At), along.Cross(q - a.At) > 0f ? 1f : -1f);
    }

    // Metres from a box to a point outside it along the farther axis, 0 inside. A margin round a box is a square, as the
    // ridge field holds it.
    private static float Outside(Rect2 box, Vector2 q) =>
        Math.Max(Math.Max(Math.Max(box.Position.X - q.X, q.X - box.End.X), Math.Max(box.Position.Y - q.Y, q.Y - box.End.Y)), 0f);

    private static Vector2 Direction(IReadOnlyList<Vector2> p, int k) => (p[Math.Min(k + 1, p.Count - 1)] - p[Math.Max(k - 1, 0)]).Normalized();

    // 1 on a gap's crossing, easing to 0 over 300 m either side of it, so the river narrows into its gaps.
    private static float Narrowing(List<bool> gapAt, int k)
    {
        int reach = (int)(300f / Step), best = int.MaxValue;
        for (int m = Math.Max(0, k - reach); m <= Math.Min(gapAt.Count - 1, k + reach); m++)
        {
            best = gapAt[m] ? Math.Min(best, Math.Abs(m - k)) : best;
        }
        return best == int.MaxValue ? 0f : 1f - Mathf.SmoothStep(0f, reach, best);
    }

    // A moving mean of the points: TurnMetres wide at a turn, narrowing to a quad's width over four times that. The ends stay.
    private static List<Vector2> Smooth(List<Vector2> p, List<int> turns, float metres)
    {
        int wide = (int)(metres / Step), narrow = 4;
        var o = new List<Vector2>(p.Count);
        for (int k = 0; k < p.Count; k++)
        {
            int near = turns.Count == 0 ? int.MaxValue : turns.Min(t => Math.Abs(t - k));
            float taper = Math.Clamp(1f - ((float)(near - wide) / (3 * Math.Max(wide, 1))), 0f, 1f);
            int w = Math.Min(narrow + (int)MathF.Round(Math.Max(wide - narrow, 0) * taper), Math.Min(k, p.Count - 1 - k));
            var sum = Vector2.Zero;
            for (int m = k - w; m <= k + w; m++)
            {
                sum += p[m];
            }
            o.Add(sum / ((2 * w) + 1));
        }
        return o;
    }

    // The carved bed reaches past the water: the river's channel and bank, a creek's swale, a dam's creek's channel too.
    private float Carved(Line line) => line.Kind == LineKind.River ? _t.ChannelMetres + _t.BankMetres : _t.SwaleMetres + (_own.ContainsKey(line.Id) ? DamCreekChannel : 0f);

    // The drawn bed's fade past the water. A creek narrower than its planned least width fades in proportion, so a slope's
    // narrow stream draws no wide gravel strip.
    private float Fade(Nearby n) => n.Line.Kind == LineKind.River ? _t.FadeMetres
        : _t.CreekFadeMetres * Math.Min(1f, n.Point.Width / Math.Max(_t.CreekWidthMin, 1f));

    // The world point at s along the strike and t across it.
    private Vector2 World(float s, float t) => _grid.Centre + (s * Ridges.Along) + (t * Ridges.Across);

    private float H(int k, int layer) => _grid.Hash(_grid.Seed, k, layer);

    // The signed distance from a world point, folded, to a line through the index: above 0 to the right looking downstream.
    // A point past the index's reach reads as far off.
    private float Signed(Line line, float x, float z) => NearestOn(line, x, z) is { } b ? b.Distance * b.Side : 1e4f;

    // The bank edge's U runs down the line, its 4:1 sheet at the texel size its V has across the fade, so nothing streaks.
    private float BankU(Line line, Vector3 p, float fade) => (NearestOn(line, p.X, p.Z)?.Point.Along ?? 0f) / (EdgeAspect * fade);

    private IEnumerable<(int Line, int Segment)> Candidates(Vector2 q) =>
        _cells.TryGetValue(((int)MathF.Floor(q.X / CellMetres), (int)MathF.Floor(q.Y / CellMetres)), out var list) ? list : Enumerable.Empty<(int, int)>();

    // Floors under the metres from any point of a 32 m square (folded) to a line's water edge, and to its fade's edge.
    // Each is a segment's distance from the square's middle, less the half diagonal and the wider half width (and fade).
    private (float Edge, float Faded) Clearance((int X, int Z) square)
    {
        var middle = new Vector2((square.X + 0.5f) * ClearMetres, (square.Z + 0.5f) * ClearMetres);
        if (!_cells.TryGetValue(((int)MathF.Floor(middle.X / CellMetres), (int)MathF.Floor(middle.Y / CellMetres)), out var list))
            return (float.MaxValue, float.MaxValue);
        float edge = float.MaxValue, faded = float.MaxValue;
        foreach (var (l, k) in list)
        {
            var (a, b) = (_lines[l].Points[k], _lines[l].Points[k + 1]);
            float d = Segment(middle, a.At, b.At) - (ClearMetres * 0.7072f) - (0.5f * Math.Max(a.Width, b.Width));
            // Fade's widest for the line: a creek's grows with its width up to the creek fade.
            (edge, faded) = (Math.Min(edge, d), Math.Min(faded, d - (_lines[l].Kind == LineKind.River ? _t.FadeMetres : _t.CreekFadeMetres)));
        }
        return (edge, faded);
    }

    // Whether a world point lies in a lake or on its bare rim.
    private bool InLake(float x, float z) => LakeAt(x, z) != null || (ShoreTop(x, z) is { } top && _grid.HeightAt(x, z) < top);

    // The nearest line through the index, which holds every segment within Reach of each cell.
    private Nearby? NearestIndexed(float x, float z, float within)
    {
        var q = Fold(x, z);
        Nearby? best = null;
        // The cell's list itself, not Candidates: this is called per tree, and an IEnumerable boxes its enumerator.
        if (!_cells.TryGetValue(((int)MathF.Floor(q.X / CellMetres), (int)MathF.Floor(q.Y / CellMetres)), out var list))
        {
            return null;
        }
        foreach (var (l, k) in list)
        {
            float d = Distance(_lines[l], k, q);
            best = d <= within && (best == null || d < best.Value.Distance) ? Project(_lines[l], k, q) : best;
        }
        return best;
    }

    // The line a point lies least past the edge of, and the metres past it, below 0 inside. The edge is the water's, or
    // with `bed` the drawn bed's. Called per tree, so it allocates nothing.
    private (Nearby At, float Past)? NearestEdge(float x, float z, bool bed)
    {
        var q = Fold(x, z);
        (Nearby At, float Past)? best = null;
        if (!_cells.TryGetValue(((int)MathF.Floor(q.X / CellMetres), (int)MathF.Floor(q.Y / CellMetres)), out var list))
        {
            return null;
        }
        foreach (var (l, k) in list)
        {
            if (Distance(_lines[l], k, q) > Reach)
            {
                continue;
            }
            var n = Project(_lines[l], k, q);
            float past = n.Distance - (0.5f * n.Point.Width) - (bed ? Fade(n) : 0f);
            best = best == null || past < best.Value.Past ? (n, past) : best;
        }
        return best;
    }

    // Puts line k's segments into every cell within Reach of them.
    private void Index(int k)
    {
        var line = _lines[k];
        for (int s = 0; s + 1 < line.Points.Count; s++)
        {
            var (a, b) = (line.Points[s].At, line.Points[s + 1].At);
            int x0 = (int)MathF.Floor((Math.Min(a.X, b.X) - Reach) / CellMetres), x1 = (int)MathF.Floor((Math.Max(a.X, b.X) + Reach) / CellMetres);
            int z0 = (int)MathF.Floor((Math.Min(a.Y, b.Y) - Reach) / CellMetres), z1 = (int)MathF.Floor((Math.Max(a.Y, b.Y) + Reach) / CellMetres);
            for (int cz = z0; cz <= z1; cz++)
            {
                for (int cx = x0; cx <= x1; cx++)
                {
                    if (!_cells.TryGetValue((cx, cz), out var list))
                    {
                        _cells[(cx, cz)] = list = new List<(int, int)>();
                    }
                    list.Add((k, s));
                }
            }
        }
    }

    // Settles the courses' water over the ground as it stands, then cuts their beds into it.
    private void CarveCourses(List<Course> courses, float[] h, float[] carved)
    {
        if (courses.Count == 0)
        {
            return;
        }
        int first = _lines.Count;
        foreach (var course in courses)
        {
            _lines.Add(Settle(course, h));
            if (course.Own is { } own)
            {
                _own[_lines.Count - 1] = own;
            }
        }
        for (int k = first; k < _lines.Count; k++)
        {
            Index(k);
        }
        int n = _grid.Samples;
        System.Threading.Tasks.Parallel.For(0, n, j =>
        {
            for (int i = 0; i < n; i++)
            {
                float x = _grid.Centre.X - _grid.HalfExtent + (i * _grid.Spacing), z = _grid.Centre.Y - _grid.HalfExtent + (j * _grid.Spacing);
                float cut = Cut(x, z, h[(j * n) + i], first);
                h[(j * n) + i] -= cut;
                carved[(j * n) + i] += cut;
            }
        });
    }

    // The metres the lines laid from `first` on take out of the ground at a world point: each line's bed, the deepest. A
    // held box and half its margin are never cut, but by the creek that starts in it.
    private float Cut(float x, float z, float ground, int first)
    {
        var q = Fold(x, z);
        if (!_cells.ContainsKey(((int)MathF.Floor(q.X / CellMetres), (int)MathF.Floor(q.Y / CellMetres))))
        {
            return 0f;
        }
        var seen = new Dictionary<int, Nearby>();
        foreach (var (l, k) in Candidates(q))
        {
            if (l < first)
            {
                continue;
            }
            float d = Distance(_lines[l], k, q);
            if (!seen.TryGetValue(l, out var was) || d < was.Distance)
            {
                seen[l] = Project(_lines[l], k, q);
            }
        }
        float cut = 0f, keep = Guard(q);
        foreach (var n in seen.Values)
        {
            bool river = n.Line.Kind == LineKind.River, dammed = _own.TryGetValue(n.Line.Id, out var own);
            float edge = (0.5f * n.Point.Width) + (river ? _t.ChannelMetres : dammed ? DamCreekChannel : 0f), run = river ? _t.BankMetres : _t.SwaleMetres;
            float bed = n.Point.Water - (river ? _t.Depth : _t.CreekDepth);
            cut = Math.Max(cut, Math.Max(ground - bed, 0f) * (1f - Mathf.SmoothStep(edge, edge + run, n.Distance)) * (dammed ? Guard(q, own) : keep));
        }
        return cut;
    }

    // A creek's width by its water's grade. Down a slope it narrows to the profile's slope width, so the trees close over
    // it. On a floor it keeps its planned width. The grade is read over 128 m and the narrowing eased over about 200 m.
    private List<float> SlopeWidths(Course c, float[] water)
    {
        int count = water.Length;
        if (_t.CreekSlopeWidth <= 0f || count < 2)
            return c.Widths;
        var steep = new float[count];
        for (int k = 0; k < count; k++)
        {
            int a = Math.Max(0, k - 4), b = Math.Min(count - 1, k + 4);
            float run = c.Points[a].DistanceTo(c.Points[b]);
            steep[k] = run > 0f ? Mathf.SmoothStep(0.25f * _t.CreekSlopeGrade, _t.CreekSlopeGrade, (water[a] - water[b]) / run) : 0f;
        }
        var widths = new List<float>(count);
        int last = -1;
        for (int k = 0; k < count; k++)
        {
            int a = Math.Max(0, k - 6), b = Math.Min(count - 1, k + 6);
            float share = 0f;
            for (int m = a; m <= b; m++)
                share += steep[m];
            share /= b - a + 1;
            last = share >= 0.5f ? k : last;
            widths.Add(Mathf.Lerp(c.Widths[k], Math.Min(_t.CreekSlopeWidth, c.Widths[k]), share));
        }
        // It widens once below its last steep stretch. Above that a bench between two steps keeps the narrow width, so a toe
        // whose grade swings draws no stream that widens and narrows again. A floor's riffles further down stay as eased.
        for (int k = last - 1; k >= 0; k--)
            widths[k] = Math.Min(widths[k], widths[k + 1]);
        return widths;
    }

    // A planned course's water from the ground: under its lowest bank by the freeboard, never rising downstream. It is
    // level in the border block, so the mirrored course meets itself. A creek ends at its stem's water and never falls below it.
    private Line Settle(Course c, float[] h)
    {
        int count = c.Points.Count;
        var raw = new float[count];
        bool river = c.Kind == LineKind.River;
        for (int k = 0; k < count; k++)
        {
            var d = Direction(c.Points, k);
            var side = new Vector2(-d.Y, d.X);
            float hw = 0.5f * c.Widths[k], low = float.MaxValue;
            foreach (float off in river ? new[] { 0f, hw, hw + 32f, -hw, -hw - 32f } : new[] { 0f, hw + 16f, -hw - 16f })
            {
                var p = c.Points[k] + (off * side);
                low = Math.Min(low, Ground(h, p.X, p.Y));
            }
            raw[k] = low - (river ? _t.Freeboard : 0.5f * _t.Freeboard);
        }
        var water = new float[count];
        float level = float.MaxValue;
        for (int k = 0; k < count; k++)
        {
            level = Math.Min(level, raw[k]);
            water[k] = level;
        }
        float mouth = float.MinValue;
        if (c.Into >= 0)
        {
            var stem = _lines[c.Into];
            mouth = stem.Points[Nearest(stem, c.Points[^1])].Water;
            for (int k = 0; k < count; k++)
            {
                water[k] = Math.Max(water[k], mouth);
            }
            water[^1] = mouth;
        }
        // Each run of points in the border block lies at the run's lowest water, the mouth's where the run ends the line.
        for (int k = 0; k < count;)
        {
            int end = k;
            while (end < count && Blocked(c.Points[end]))
            {
                end++;
            }
            float run = end == count && c.Into >= 0 ? mouth : end > k ? water[end - 1] : 0f;
            for (int m = k; m < end; m++)
            {
                water[m] = run;
            }
            k = Math.Max(end, k + 1);
        }
        var widths = river ? c.Widths : SlopeWidths(c, water);
        float along = 0f;
        var points = new List<LinePoint>(count);
        for (int k = 0; k < count; k++)
        {
            along += k > 0 ? c.Points[k].DistanceTo(c.Points[k - 1]) : 0f;
            points.Add(new LinePoint(c.Points[k], water[k], widths[k], Direction(c.Points, k), along, c.Floors[k], c.Gaps[k]));
        }
        float intoAlong = c.Into >= 0 ? _lines[c.Into].Points[Nearest(_lines[c.Into], c.Points[^1])].Along : 0f;
        return new Line(_lines.Count, c.Kind, points, c.Into, intoAlong);
    }

    // Whether valley v's floor middle at s lies within `limit` metres of the grid's centre on both axes.
    private bool Within(int v, float s, float limit)
    {
        var o = World(s, Ridges.FloorAt(v, s).Middle) - _grid.Centre;
        return MathF.Abs(o.X) <= limit && MathF.Abs(o.Y) <= limit;
    }

    // From s, valley v's floor middle followed 64 m at a time in `dir` while it stays short of the fold's middle. So a
    // line's open end crosses the border block to where the mirror meets it.
    private float Extend(int v, float s, float dir)
    {
        while (MathF.Abs(s) < 1.5f * _middle && Within(v, s + (64f * dir), _middle - 16f))
        {
            s += 64f * dir;
        }
        return s;
    }

    // The longest run of s, 64 m apart, over which valley v's floor middle lies inside the border block.
    private (float A, float B) Inside(int v)
    {
        float span = 1.5f * _middle, best = -1f, a = 0f, b = 0f;
        float? start = null;
        for (float s = -span; s <= span + 64f; s += 64f)
        {
            bool inside = s <= span && Within(v, s, _inner - 64f);
            if (inside && start == null)
            {
                start = s;
            }
            else if (!inside && start != null)
            {
                if (s - 64f - start.Value > best)
                {
                    (best, a, b) = (s - 64f - start.Value, start.Value, s - 64f);
                }
                start = null;
            }
        }
        return (a, b);
    }

    // The river's course over the ridge field: valleys in turn, each crossed into the next through a gap.
    private void PlanRiver()
    {
        int valleys = Ridges.Count - 1;
        var inside = Enumerable.Range(0, valleys).Select(Inside).ToArray();
        float Length(int v) => inside[v].B - inside[v].A;
        int want = Math.Clamp(_t.GapsMin + (int)(H(1, 801) * (_t.GapsMax - _t.GapsMin + 1)), _t.GapsMin, Math.Max(_t.GapsMin, _t.GapsMax));
        bool up0 = H(2, 801) < 0.5f;
        int dir0 = H(3, 801) < 0.5f ? 1 : -1;

        // Every run of valleys long enough, the most gaps first and the longest first, each in the seed's sense and then the
        // others. The first whose gaps all clear the held boxes is the course; failing that, the first.
        var options = Enumerable.Range(1, want).Reverse()
            .SelectMany(n => Enumerable.Range(0, Math.Max(valleys - n, 0)).Where(v => Enumerable.Range(v, n + 1).All(k => Length(k) >= _t.ReachMin))
                .OrderByDescending(v => Enumerable.Range(v, n + 1).Sum(Length)).Select(v => (Gaps: n, First: v)))
            .SelectMany(o => new[] { (o.Gaps, o.First, up0, dir0), (o.Gaps, o.First, up0, -dir0), (o.Gaps, o.First, !up0, dir0), (o.Gaps, o.First, !up0, -dir0) })
            .ToList();
        if (options.Count == 0)
        {
            return;
        }
        var plans = options.Select(o => Whole(Lay(inside, o.Item1, o.Item2, o.Item3, o.Item4)));
        // Beside a dam's block a course would be pushed up a flank, so one whose valleys all pass it by goes first. Of
        // those the longest with the most gaps that keeps clear of the border goes before the rest.
        var dams = _grid.SetPieces.Where(p => p.Kind == SetPieceKind.Dam).Select(p => p.Box).ToList();
        var plan = dams.Count == 0 ? default : plans.Where(p => p.Shortfall == 0f && Passes(p) && Clears(p))
            .OrderByDescending(p => p.Seq.Length).ThenByDescending(p => p.Ends.Zip(p.Starts, (b, a) => MathF.Abs(b - a)).Sum()).FirstOrDefault();
        plan = plan.Seq != null ? plan : plans.FirstOrDefault(p => p.Shortfall == 0f && Passes(p));
        plan = plan.Seq != null ? plan : plans.FirstOrDefault(p => p.Shortfall == 0f);
        plan = plan.Seq != null ? plan : plans.First();
        var (seq, dirs, starts, ends, ats, benches) = (plan.Seq, plan.Dirs, plan.Starts, plan.Ends, plan.At, plan.Benches);
        int gaps = seq.Length - 1;
        for (int k = 0; k < gaps; k++)
        {
            int r = Math.Max(seq[k], seq[k + 1]);
            var cut = Ridges.Cut(Ridges.IndexOf(r), ats[k], _t.GapFloor, _t.GapSlope);
            float drop = Mathf.Lerp(_t.RapidMin, _t.RapidMax, H(30 + k, 801));
            _gapPlans.Add(new GapPlan(Ridges.IndexOf(r), r, cut, World(ends[k], Ridges.Line(r, ends[k])), drop, benches[k] * ((0.5f * cut.FloorWidth) + _t.GapOffset)));
        }

        // Levels: a pool falling gently along each reach, a rapid dropping at each gap. On average over the river's valleys
        // they sit where the field's own fall put the floors. So a hold easing the field to nothing moves them least.
        var length = Enumerable.Range(0, gaps + 1).Select(k => MathF.Abs(ends[k] - starts[k])).ToArray();
        var top = new float[gaps + 1];
        for (int k = 1; k <= gaps; k++)
        {
            top[k] = top[k - 1] - (_t.PoolFall * length[k - 1]) - _gapPlans[k - 1].Drop;
        }
        float rise = MathF.Abs(_fall);
        float Level(int k, float s)
        {
            float c = Math.Clamp(s, Math.Min(starts[k], ends[k]), Math.Max(starts[k], ends[k]));
            return top[k] - (_t.PoolFall * MathF.Abs(c - starts[k])) + (rise * MathF.Abs(s - c));
        }
        var departures = Enumerable.Range(0, gaps + 1)
            .SelectMany(k => Enumerable.Range(0, (int)((inside[seq[k]].B - inside[seq[k]].A) / 64f) + 1).Select(m => inside[seq[k]].A + (m * 64f)).Select(s => Level(k, s) - (_fall * s)))
            .ToList();
        float anchor = departures.Count > 0 ? departures.Average() : 0f;
        for (int k = 0; k <= gaps; k++)
        {
            int reach = k;
            _valleys[seq[k]] = s => Level(reach, s) - anchor;
        }

        // The course: each reach down its valley's middle, swinging on wide floors, then straight across through the gap.
        var points = new List<Vector2>();
        var gapAt = new List<bool>();
        var turns = new List<int>();
        for (int k = 0; k <= gaps; k++)
        {
            int v = seq[k];
            float s0 = starts[k], s1 = ends[k], len = MathF.Abs(s1 - s0);
            int steps = Math.Max(1, (int)(len / Step));
            for (int m = 0; m <= steps; m++)
            {
                float s = s0 + ((s1 - s0) * m / steps);
                var (mid, floor) = Ridges.FloorAt(v, s);
                float taper = Mathf.SmoothStep(0f, 800f, Math.Min(MathF.Abs(s - s0), MathF.Abs(s1 - s)));
                float swing = Math.Min(_t.MeanderMost, _t.Meander * 0.5f * floor) * taper * Math.Clamp((_grid.Fbm(s, v * 977f, _t.MeanderMetres, 80, 2) - 0.5f) / 0.15f, -1f, 1f);
                points.Add(World(s, mid + swing));
                gapAt.Add(false);
            }
            if (k < gaps)
            {
                float s = ends[k], from = Ridges.FloorAt(v, s).Middle, to = Ridges.FloorAt(seq[k + 1], s).Middle;
                turns.Add(points.Count - 1);
                int steps2 = Math.Max(1, (int)(MathF.Abs(to - from) / Step));
                for (int m = 1; m < steps2; m++)
                {
                    points.Add(World(s, from + ((to - from) * m / steps2)));
                    gapAt.Add(true);
                }
                turns.Add(points.Count);
            }
        }
        var (even, source) = Even(Clearing(Smooth(points, turns, _t.TurnMetres)));
        (points, gapAt) = (even, source.Select(k => gapAt[k]).ToList());
        var widths = points.Select((_, k) => Mathf.Lerp(_t.WidthMin, _t.WidthMax, (float)k / Math.Max(points.Count - 1, 1))
            * Mathf.Lerp(1f, _t.GapNarrow, Narrowing(gapAt, k))
            * (1f + (_t.WidthSwing * Math.Clamp((_grid.Fbm(k * Step, 4111f, Math.Max(_t.WidthMetres, 1f), 80, 2) - 0.5f) / 0.15f, -1f, 1f)))).ToList();
        var floors = points.Select((p, k) => gapAt[k] ? _t.GapFloor : FloorWidth(p)).ToList();
        _courses.Add(new Course(LineKind.River, points, widths, floors, gapAt, -1));
        PlanCreeks(seq, starts, ends, inside, points);

        // A plan with its first and last reach run on off the map, the last the other way where it would be too short.
        (int[] Seq, int[] Dirs, float[] Starts, float[] Ends, float[] At, int[] Benches, float Shortfall) Whole((int[] Seq, int[] Dirs, float[] Starts, float[] Ends, float[] At, int[] Benches, float Shortfall) p)
        {
            int k = p.Seq.Length - 1, v = p.Seq[k];
            p.Dirs[k] = (p.Dirs[k] > 0 ? inside[v].B - p.Starts[k] : p.Starts[k] - inside[v].A) >= 1000f ? p.Dirs[k] : -p.Dirs[k];
            p.Ends[k] = Extend(v, p.Dirs[k] > 0 ? inside[v].B : inside[v].A, p.Dirs[k]);
            p.Starts[0] = Extend(p.Seq[0], p.Starts[0], -p.Dirs[0]);
            return p;
        }

        // Whether every gap lies inside the map and neither end runs along the border block's mirror. The border's fold breaks
        // a gap's bed there, and a slanting end presses the rail beside it onto the mirror.
        bool Clears((int[] Seq, int[] Dirs, float[] Starts, float[] Ends, float[] At, int[] Benches, float Shortfall) p)
        {
            bool Inner(Vector2 q) => Math.Max(MathF.Abs(q.X - _grid.Centre.X), MathF.Abs(q.Y - _grid.Centre.Y)) < _grid.HalfExtent - _grid.BorderMetres;
            bool Leaves(int v, float end, float dir) => Inner(World(end - (dir * _grid.BorderMetres), Ridges.FloorAt(v, end - (dir * _grid.BorderMetres)).Middle));
            int last = p.Seq.Length - 1;
            return Enumerable.Range(0, last).All(k => Inner(World(p.Ends[k], Ridges.Line(Math.Max(p.Seq[k], p.Seq[k + 1]), p.Ends[k]))))
                && Leaves(p.Seq[0], p.Starts[0], -p.Dirs[0]) && Leaves(p.Seq[last], p.Ends[last], p.Dirs[last]);
        }

        // Whether each reach's valley middle keeps the lines' margin from every dam's block.
        bool Passes((int[] Seq, int[] Dirs, float[] Starts, float[] Ends, float[] At, int[] Benches, float Shortfall) p) =>
            dams.Count == 0 || Enumerable.Range(0, p.Seq.Length).All(k =>
            {
                int steps = (int)(MathF.Abs(p.Ends[k] - p.Starts[k]) / 64f) + 1;
                return Enumerable.Range(0, steps + 1).Select(m => Mathf.Lerp(p.Starts[k], p.Ends[k], (float)m / steps))
                    .Select(at => World(at, Ridges.FloorAt(p.Seq[k], at).Middle)).All(q => dams.TrueForAll(b => Outside(b, q) >= _t.PinMargin + Reach));
            });
    }

    // The river's course down the breaks, mirror to mirror: control points on alternate sides of their floor, each with a
    // width, joined by Bezier curves. Its ends lie on the middle and run along it, so it meets its image at each mirror.
    private void PlanBreaksRiver()
    {
        var middle = _grid.BreaksMiddle(Step).Select(m => m.At).ToList();
        float floor = 2f * _grid.Profile.Breaks.FloorMetres, most = Math.Min(_t.MeanderMost, _t.Meander * 0.5f * floor);
        int last = middle.Count - 1, bends = Math.Max(1, (int)(2f * last * Step / _t.MeanderMetres));
        int first = H(0, 802) < 0.5f ? 0 : 1;
        var knots = Enumerable.Range(0, bends + 1).Select(i =>
        {
            bool end = i == 0 || i == bends;
            int k = end ? i * last / bends : (int)((i + (0.5f * (H(i, 803) - 0.5f))) * last / bends);
            float off = end ? 0f : most * Mathf.Lerp(0.35f, 1f, H(i, 804)) * ((i + first) % 2 == 0 ? 1f : -1f);
            float width = Mathf.Lerp(_t.WidthMin, _t.WidthMax, (float)i / bends) * (1f + (_t.WidthSwing * ((2f * H(i, 805)) - 1f)));
            return (At: middle[k] + (Direction(middle, k).Orthogonal() * off), Width: width, Middle: k);
        }).ToList();
        var ats = knots.Select(q => q.At).ToList();
        Vector2 Tangent(int i) => i == 0 || i == bends ? Direction(middle, knots[i].Middle) : Direction(ats, i);

        var points = new List<Vector2> { ats[0] };
        var widths = new List<float> { knots[0].Width };
        for (int i = 0; i < bends; i++)
        {
            var (a, b) = (knots[i], knots[i + 1]);
            // Handles longer than a third of the chord round a bend out, as a slow river's are.
            float chord = a.At.DistanceTo(b.At), handle = 0.4f * chord;
            int steps = Math.Max(1, (int)(chord / (0.5f * Step)));
            for (int m = 1; m <= steps; m++)
            {
                float f = (float)m / steps;
                points.Add(a.At.BezierInterpolate(a.At + (handle * Tangent(i)), b.At - (handle * Tangent(i + 1)), b.At, f));
                widths.Add(Mathf.Lerp(a.Width, b.Width, Mathf.SmoothStep(0f, 1f, f)));
            }
        }
        var (even, from) = Even(points);
        _courses.Add(new Course(LineKind.River, even, from.Select(k => widths[k]).ToList(), even.Select(_ => floor).ToList(), even.Select(_ => false).ToList(), -1));
    }

    // A course of `gaps` gaps over the valleys' inner runs, from valley `first` up or down the valleys, flowing `dir` first.
    // It gives each reach's ends and each gap's place along the strike and bench side. Shortfall is the metres its worst
    // gap misses clearing the held boxes or its shoulders.
    private (int[] Seq, int[] Dirs, float[] Starts, float[] Ends, float[] At, int[] Benches, float Shortfall) Lay((float A, float B)[] inside, int gaps, int first, bool up, int dir)
    {
        var seq = Enumerable.Range(0, gaps + 1).Select(k => up ? first + k : first + gaps - k).ToArray();
        var dirs = new int[gaps + 1];
        var starts = new float[gaps + 1];
        var ends = new float[gaps + 1];
        var ats = new float[gaps];
        var benches = new int[gaps];
        float worst = 0f;
        dirs[0] = dir;
        starts[0] = dir > 0 ? inside[seq[0]].A : inside[seq[0]].B;
        for (int k = 0; k < gaps; k++)
        {
            int va = seq[k], vb = seq[k + 1], r = Math.Max(va, vb);
            float lo = Math.Max(inside[va].A, inside[vb].A) + _t.EndMargin, hi = Math.Min(inside[va].B, inside[vb].B) - _t.EndMargin;
            float Avail(int d) => d > 0 ? hi - starts[k] : starts[k] - lo;
            dirs[k] = Avail(dirs[k]) >= 2000f || Avail(-dirs[k]) < Avail(dirs[k]) ? dirs[k] : -dirs[k];
            bool turn = H(10 + k, 801) < _t.TurnShare;
            float avail = Math.Max(Avail(dirs[k]), 0f), from = turn ? 0.55f : 0.3f, to = turn ? 1f : 0.6f;

            // The lowest crest in the window with a full ridge 1500 m either side. Where every site is blocked, the whole
            // reach, then the least blocked site.
            float best = float.MaxValue, at = starts[k] + (dirs[k] * 0.5f * (from + to) * avail), shortfall = 0f;
            foreach (var (a, b) in new[] { (from, to), (0.05f, 1f) })
            {
                for (float f = a; f <= b && best >= 1e6f; f += 32f / Math.Max(avail, 32f))
                {
                    float s = starts[k] + (dirs[k] * f * avail), shoulder = Math.Min(Ridges.CrestHeight(r, s - 1500f), Ridges.CrestHeight(r, s + 1500f));
                    float miss = Math.Max(Shortfall(va, vb, s), _grid.Profile.ParallelRidges.HeightMin - shoulder);
                    float score = Ridges.CrestHeight(r, s) + (miss > 0f ? 1e6f + (10f * miss) : 0f);
                    (best, at, shortfall) = score < best ? (score, s, miss) : (best, at, shortfall);
                }
            }
            worst = Math.Max(worst, shortfall);
            benches[k] = H(20 + k, 801) < 0.5f ? 1 : -1;
            ats[k] = at;
            ends[k] = at - (benches[k] * _t.GapOffset);
            starts[k + 1] = ends[k];
            dirs[k + 1] = turn ? -dirs[k] : dirs[k];
        }
        return (seq, dirs, starts, ends, ats, benches, worst);
    }

    // The valley floor's width at a world point.
    private float FloorWidth(Vector2 p)
    {
        var o = Ridges.Folded(p.X, p.Y);
        float s = o.Dot(Ridges.Along), t = o.Dot(Ridges.Across);
        return Ridges.FloorAt(Ridges.Bracket(s, t).Lo, s).Floor;
    }

    // How many metres too near a held box or an earlier gap a crossing from valley a to b at s comes; 0 when clear. The
    // cut's walls, out to their foot along the strike either side, keep the ridge field's gap margin off a box too.
    private float Shortfall(int a, int b, float s)
    {
        var ridge = _grid.Profile.ParallelRidges;
        float walls = (0.5f * _t.GapFloor) + (1.5f * (ridge.HeightMax + ridge.HeightVary) / _t.GapSlope);
        float from = Ridges.FloorAt(a, s).Middle, to = Ridges.FloorAt(b, s).Middle, worst = 0f;
        for (float f = 0f; f <= 1f; f += 0.05f)
        {
            foreach (var (off, margin) in new[] { (0f, _t.PinMargin + Reach + 400f), (-walls, ridge.GapMargin + 64f), (walls, ridge.GapMargin + 64f) })
            {
                var p = World(s + off, Mathf.Lerp(from, to, f));
                worst = _held.Aggregate(worst, (w, box) => Math.Max(w, margin - Outside(box, p)));
            }
        }
        int index = Ridges.IndexOf(Math.Max(a, b));
        return Ridges.Gaps.Where(g => g.Index == index).Aggregate(worst, (w, g) => Math.Max(w, g.HalfWidth + 1000f - MathF.Abs(g.Along - s)));
    }

    // The points pushed across the strike out of each held box and its margin and carve. A course passes each box on one
    // side, the side most of its nearby points already lie on. The push eases in and out over 800 m and twice its own
    // metres, so the course bends round the box and never steps.
    private List<Vector2> Clearing(List<Vector2> points)
    {
        float clear = _t.PinMargin + Reach;
        foreach (var box in _held)
        {
            float side = points.Where(p => Outside(box, p) < clear).Sum(p => (p - box.GetCenter()).Dot(Ridges.Across)) >= 0f ? 1f : -1f;
            var need = points.Select(p =>
            {
                float d = 0f;
                while (d < 5000f && Outside(box, p + (side * d * Ridges.Across)) < clear)
                {
                    d += 8f;
                }
                return d;
            }).ToArray();
            if (need.All(d => d == 0f))
            {
                continue;
            }
            int ease = (int)((800f + (2f * need.Max())) / Step);
            points = points.Select((p, k) =>
            {
                float push = 0f;
                for (int m = Math.Max(0, k - ease); m <= Math.Min(need.Length - 1, k + ease); m++)
                {
                    push = Math.Max(push, need[m] * (1f - ((float)Math.Abs(k - m) / ease)));
                }
                return p + (side * push * Ridges.Across);
            }).ToList();
        }
        return points;
    }

    // The creeks: down each valley the river leaves or uses only in part, into the river or off the map. Then down the
    // deepest hollows on the river's valleys' flanks.
    // Metres out from `at` along `dir`, from `from`, to where the ground passes `level` and holds it for WallHold metres.
    // A rail embankment beside the water passes the level but is no valley wall, so the search runs on over it.
    private float Wall(Vector2 at, Vector2 dir, float from, float level, float most)
    {
        float d = from;
        for (float held = 0f; d < most && held < WallHold; d += 16f)
        {
            var q = at + (dir * d);
            held = _grid.HeightAt(q.X, q.Y) >= level ? held + 16f : 0f;
        }
        return d < most ? d - WallHold : d;
    }

    private void PlanCreeks(int[] seq, float[] starts, float[] ends, (float A, float B)[] inside, List<Vector2> river)
    {
        for (int v = 0; v < inside.Length; v++)
        {
            int k = Array.IndexOf(seq, v);
            if (k < 0)
            {
                // Down its own fall, off the map at its low end.
                if (inside[v].B - inside[v].A >= _t.CreekMin)
                {
                    bool down = _fall > 0f;
                    AddCreek(v, Extend(v, down ? inside[v].B : inside[v].A, down ? 1f : -1f), Extend(v, down ? inside[v].A : inside[v].B, down ? -1f : 1f), -1, null);
                }
                continue;
            }
            float lo = Math.Min(starts[k], ends[k]), hi = Math.Max(starts[k], ends[k]);
            // A part of a river valley past a turn into a gap drains back to the turn.
            if (lo - inside[v].A >= _t.CreekMin && ((k > 0 && starts[k] == lo) || (k < seq.Length - 1 && ends[k] == lo)))
            {
                AddCreek(v, Extend(v, inside[v].A, -1f), lo, 0, river);
            }
            if (inside[v].B - hi >= _t.CreekMin && ((k > 0 && starts[k] == hi) || (k < seq.Length - 1 && ends[k] == hi)))
            {
                AddCreek(v, Extend(v, inside[v].B, 1f), hi, 0, river);
            }
        }
        PlanHollows(seq, starts, ends, river);
    }

    // A creek down valley v's middle from s0 to s1, into line `into` (its last point the stem's nearest) or off the map.
    private void AddCreek(int v, float s0, float s1, int into, List<Vector2>? stem)
    {
        int steps = Math.Max(2, (int)(MathF.Abs(s1 - s0) / Step));
        var points = new List<Vector2>(steps + 2);
        for (int m = 0; m <= steps; m++)
        {
            float s = s0 + ((s1 - s0) * m / steps);
            var (mid, floor) = Ridges.FloorAt(v, s);
            float swing = Math.Min(0.5f * _t.MeanderMost, _t.Meander * 0.25f * floor) * Math.Clamp((_grid.Fbm(s, (v * 977f) + 500f, 0.6f * _t.MeanderMetres, 80, 2) - 0.5f) / 0.15f, -1f, 1f);
            swing *= Mathf.SmoothStep(0f, 600f, MathF.Abs(s1 - s));
            points.Add(World(s, mid + swing));
        }
        // A dam's block fills the valley's floor and the way round it climbs a ridge, so the creek springs below it.
        int spring = _grid.SetPieces.Where(p => p.Kind == SetPieceKind.Dam).Select(d => points.FindLastIndex(p => Outside(d.Box, p) < _t.PinMargin + Reach) + 1).DefaultIfEmpty().Max();
        points.RemoveRange(0, spring);
        if (points.Count * Step < _t.CreekMin)
        {
            return;
        }
        if (stem != null)
        {
            points.Add(stem.MinBy(p => p.DistanceSquaredTo(points[^1])));
        }
        points = Clearing(Smooth(points, new List<int>(), 0f));
        Finish(points, into, spring: spring > 0);
    }

    // The deepest hollows on the river's valleys' flanks, each a short creek from its head down its axis and across the
    // floor into the river.
    private void PlanHollows(int[] seq, float[] starts, float[] ends, List<Vector2> river)
    {
        var picks = new List<(float Rank, int Valley, int Ridge, bool Lower, int Cell, float Head)>();
        var t = _grid.Profile.ParallelRidges;
        for (int k = 0; k < seq.Length; k++)
        {
            int v = seq[k];
            float lo = Math.Min(starts[k], ends[k]) + 800f, hi = Math.Max(starts[k], ends[k]) - 800f;
            foreach (bool lower in new[] { true, false })
            {
                int r = lower ? v : v + 1;
                bool steep = lower == (Ridges.SteepSign > 0);
                for (int cell = (int)MathF.Floor(lo / t.RavineMetres); cell <= (int)MathF.Floor(hi / t.RavineMetres); cell++)
                {
                    var (s, depth, head) = Ridges.HollowAxis(r, steep, cell, 0f);
                    if (s < lo || s > hi || depth < 1f || Ridges.CrestHeight(r, s) < t.HeightMin * 0.8f)
                    {
                        continue;
                    }
                    picks.Add((depth * (steep ? t.RavineSteep : 1f), v, r, lower, cell, head));
                }
            }
        }
        var laid = new List<Vector2>();
        foreach (var p in picks.OrderByDescending(p => p.Rank))
        {
            if (laid.Count >= _t.HollowCreeks)
            {
                break;
            }
            bool steep = p.Lower == (Ridges.SteepSign > 0);
            var points = new List<Vector2>();
            for (float u = p.Head + 0.1f; u <= 1f; u += 0.04f)
            {
                var (s, _, _) = Ridges.HollowAxis(p.Ridge, steep, p.Cell, 0f);
                var v = Ridges.Valley(p.Valley, p.Valley + 1, s);
                float k = MathF.Sqrt(1f + ((p.Lower ? v.LeanLo : v.LeanHi) * (p.Lower ? v.LeanLo : v.LeanHi)));
                float run = p.Lower ? v.RunLo : v.RunHi, d = u * run / k;
                s = Ridges.HollowAxis(p.Ridge, steep, p.Cell, d).S;
                v = Ridges.Valley(p.Valley, p.Valley + 1, s);
                points.Add(World(s, p.Lower ? v.LineLo + (d * k) : v.LineHi - (d * k)));
            }
            if (points.Count < 4 || laid.Any(l => l.DistanceTo(points[^1]) < 1500f) || _held.Any(b => points.Any(q => Outside(b, q) < _t.PinMargin + Reach)))
            {
                continue;
            }
            var mouth = river.MinBy(q => q.DistanceSquaredTo(points[^1]));
            int steps = Math.Max(1, (int)(points[^1].DistanceTo(mouth) / Step));
            var toe = points[^1];
            for (int m = 1; m <= steps; m++)
            {
                points.Add(toe.Lerp(mouth, (float)m / steps));
            }
            laid.Add(toe);
            Finish(Smooth(points, new List<int>(), 0f), 0, hollow: true);
        }
    }

    // The creek below each dam. It runs from the wall's foot down the middle of the block's own valley. From there it takes
    // the lowest way over the open ground to the nearest line or off the map.
    private void PlanDamCreeks(float[] h)
    {
        var t = _grid.Profile.SetPieces;
        foreach (var dam in _grid.SetPieces.Where(p => p.Kind == SetPieceKind.Dam))
        {
            float side = dam.Size.Y;
            var (foot, mouth) = (dam.At(t.DamLineX, t.DamLineZ + DamFoot), dam.At(t.DamLineX, side));
            if (WayToWater(h, dam.Box, mouth + ((mouth - foot).Normalized() * WayMetres), Ground(h, foot.X, foot.Y)) is not { } way)
            {
                Utils.Log.Info("world", $"generated world: seed {_grid.Seed} has no way from its dam to a river, no creek");
                continue;
            }
            var (points, _) = Even(way.Points.Prepend(mouth).Prepend(foot).ToList());
            points = Smooth(points, Enumerable.Range(0, points.Count).ToList(), 0.5f * _t.TurnMetres);
            // It wanders on the valley's floor as the other creeks do, but holds its ends.
            points = points.Select((p, k) =>
            {
                var d = Direction(points, k);
                float ease = Mathf.SmoothStep(0f, 300f, Step * Math.Min(k, points.Count - 1 - k));
                return p + (DamCreekSwing * ease * Math.Clamp((_grid.Fbm(Step * k, 7321f, 0.4f * _t.MeanderMetres, 80, 2) - 0.5f) / 0.15f, -1f, 1f) * new Vector2(-d.Y, d.X));
            }).ToList();
            Finish(points, way.Into, own: dam.Box);
        }
    }

    // The cheapest way over open ground from `from` to the cell of a lower line, and that line, or off the map (-1). Ground
    // above `start`, the wall's foot, is what a creek would cut through, so it costs its height squared. Null where held
    // boxes shut every way.
    private (List<Vector2> Points, int Into)? WayToWater(float[] h, Rect2 own, Vector2 from, float start)
    {
        (int, int) CellOf(Vector2 p) => ((int)MathF.Floor(p.X / WayMetres), (int)MathF.Floor(p.Y / WayMetres));
        Vector2 Middle((int X, int Z) c) => new((c.X + 0.5f) * WayMetres, (c.Z + 0.5f) * WayMetres);
        float Out(Vector2 p) => Math.Max(MathF.Abs(p.X - _grid.Centre.X), MathF.Abs(p.Y - _grid.Centre.Y));
        var ends = new Dictionary<(int, int), (int Line, float Water, float Bed)>();
        foreach (var line in _lines)
        {
            float bed = line.Kind == LineKind.River ? _t.Depth : _t.CreekDepth;
            foreach (var p in line.Points)
            {
                ends.TryAdd(CellOf(p.At), (line.Id, p.Water, p.Water - bed));
            }
        }
        // A line too high to join has the rail beside it, so the way keeps off its banks where it can.
        var banks = ends.Where(e => e.Value.Water >= start - WayFall)
            .SelectMany(e => Enumerable.Range(0, 81).Select(k => (e.Key.Item1 + (k % 9) - 4, e.Key.Item2 + (k / 9) - 4))).ToHashSet();
        float clear = _t.PinMargin + _t.CreekWidthMax + _t.SwaleMetres;
        var (first, best, back, queue) = (CellOf(from), new Dictionary<(int, int), (float Cost, float Low)>(), new Dictionary<(int, int), (int, int)>(), new PriorityQueue<(int, int), float>());
        best[first] = (0f, start);
        queue.Enqueue(first, 0f);
        while (queue.TryDequeue(out var at, out float cost))
        {
            if (cost > best[at].Cost)
            {
                continue;
            }
            bool leaves = Out(Middle(at)) > _middle - WayMetres;
            // A line higher than the start or a dip on the way would stand its water over them. It is no end, and no way crosses it.
            bool line = ends.TryGetValue(at, out var into), joins = line && into.Water < start - WayFall && into.Bed < best[at].Low + 1.5f;
            if (line && !joins)
            {
                continue;
            }
            if (joins || leaves)
            {
                var points = new List<Vector2>();
                if (!joins)
                {
                    // Out to the border block's middle, where the mirrored ground meets itself.
                    var o = Middle(at) - _grid.Centre;
                    points.Add(_grid.Centre + (MathF.Abs(o.X) > MathF.Abs(o.Y) ? new Vector2(MathF.CopySign(_middle, o.X), o.Y) : new Vector2(o.X, MathF.CopySign(_middle, o.Y))));
                }
                for (var c = at; c != first; c = back[c])
                {
                    points.Add(Middle(c));
                }
                points.Add(from);
                points.Reverse();
                return (points, joins ? into.Line : -1);
            }
            for (int k = 0; k < 9; k++)
            {
                var next = (at.Item1 + (k % 3) - 1, at.Item2 + (k / 3) - 1);
                var p = Middle(next);
                if (k == 4 || _held.Any(box => Outside(box, p) < (box == own ? 1f : clear)))
                {
                    continue;
                }
                float ground = Ground(h, p.X, p.Y), over = Math.Max(ground - start, 0f) / WayRise, there = cost + (Middle(at).DistanceTo(p) * (1f + (over * over)) * (banks.Contains(next) ? 4f : 1f));
                if (!best.TryGetValue(next, out var was) || there < was.Cost)
                {
                    (best[next], back[next]) = ((there, Math.Min(best[at].Low, ground)), at);
                    queue.Enqueue(next, there);
                }
            }
        }
        return null;
    }

    // A creek course resampled evenly, its width growing toward its mouth. One feeding the river ends on it,
    // wherever a box's detour moved its last point. A creek that still comes near a held box is not laid, but `own`, the
    // dam's block it starts in. A dam's creek keeps one width, the water let through. One that springs inside the map opens
    // from nothing over SpringMetres.
    private void Finish(List<Vector2> points, int into, bool hollow = false, Rect2? own = null, bool spring = false)
    {
        if (into >= 0)
        {
            var end = points[^1];
            var mouth = _courses[into].Points.MinBy(p => p.DistanceSquaredTo(end));
            if (mouth.DistanceTo(end) > 1f)
            {
                int steps = (int)MathF.Ceiling(mouth.DistanceTo(end) / Step);
                points.AddRange(Enumerable.Range(1, steps).Select(m => end.Lerp(mouth, (float)m / steps)));
            }
        }
        var (even, _) = Even(points);
        if (even.Count < 3 || _held.Any(box => box != own && even.Any(p => Outside(box, p) < _t.PinMargin + _t.CreekWidthMax + _t.SwaleMetres)))
        {
            return;
        }
        float top = hollow ? _t.CreekWidthMin + 4f : _t.CreekWidthMax;
        var widths = even.Select((_, k) => Mathf.Lerp(own != null ? top : _t.CreekWidthMin, top, (float)k / (even.Count - 1)) * (spring ? Math.Min((k * Step / SpringMetres) + 0.05f, 1f) : 1f)).ToList();
        _courses.Add(new Course(LineKind.Creek, even, widths, even.Select(FloorWidth).ToList(), even.Select(_ => false).ToList(), into, own));
    }

    /// <summary>A line's point: its world (x, z), water height, width and downstream direction. Then its metres from the
    /// source, the valley floor's width there, and whether it is in a gap.</summary>
    public readonly record struct LinePoint(Vector2 At, float Water, float Width, Vector2 Direction, float Along, float Floor, bool Gap);

    /// <summary>A line's point nearest a world point: its distance, and its side, +1 right of the line looking downstream.</summary>
    public readonly record struct Nearby(Line Line, LinePoint Point, float Distance, float Side);

    /// <summary>A water gap: the river's line and metres down it, the ridge it crosses and the crossing's world (x, z). Then
    /// the water's drop through it and the cut (<see cref="ParallelRidges.Gap"/>). Bench is the metres along the strike from
    /// the river's middle to the floor's far edge on its wide side, signed by that side.</summary>
    public readonly record struct WaterGap(int Line, int Ridge, float Along, Vector2 At, float Drop, ParallelRidges.Gap Cut, float Bench);

    // A gap the river crosses: ridge index and array index, the cut, the crossing's middle and the rapid's drop. Bench is
    // the metres along the strike from the crossing to the gap floor's far edge, signed by its side.
    private readonly record struct GapPlan(int Ridge, int RidgeArray, ParallelRidges.Gap Cut, Vector2 Crossing, float Drop, float Bench);

    /// <summary>A line: its points every 16 m from the source, and the line it flows into and how far down that one. A
    /// line leaving the map flows into -1.</summary>
    public sealed record Line(int Id, LineKind Kind, IReadOnlyList<LinePoint> Points, int Into, float IntoAlong);

    /// <summary>A lake at <see cref="Level"/> behind a dam across the river at <see cref="Dam"/>, its line
    /// <see cref="Span"/> metres long. Which grid samples it holds: <see cref="Wet"/>, row by row, over the
    /// <see cref="Cols"/> by <see cref="Rows"/> samples from (<see cref="I0"/>, <see cref="J0"/>).</summary>
    public sealed record Lake(float Level, LinePoint Dam, float Span, int I0, int J0, int Cols, int Rows, bool[] Wet);

    // A course before its water is laid.
    private sealed record Course(LineKind Kind, List<Vector2> Points, List<float> Widths, List<float> Floors, List<bool> Gaps, int Into, Rect2? Own = null);

    /// <summary>A memo of one value per <c>square</c>-metre square over a grid, filled on first read. A square off the grid
    /// is computed each time. Lock-free: racing readers compute the same value, and either write stands.</summary>
    internal sealed class SquareCache<T>
    {
        private readonly System.Runtime.CompilerServices.StrongBox<T>?[] _cells;
        private readonly int _x0, _z0, _side;
        private readonly Func<(int X, int Z), T> _fill;

        public SquareCache(GeneratedWorld.Grid grid, float square, Func<(int X, int Z), T> fill)
        {
            _x0 = (int)MathF.Floor((grid.Centre.X - grid.HalfExtent) / square) - 1;
            _z0 = (int)MathF.Floor((grid.Centre.Y - grid.HalfExtent) / square) - 1;
            _side = (int)MathF.Ceiling(2f * grid.HalfExtent / square) + 3;
            _cells = new System.Runtime.CompilerServices.StrongBox<T>?[_side * _side];
            _fill = fill;
        }

        public T this[(int X, int Z) square]
        {
            get
            {
                int i = square.X - _x0, j = square.Z - _z0;
                if ((uint)i >= (uint)_side || (uint)j >= (uint)_side)
                    return _fill(square);
                return (_cells[(j * _side) + i] ??= new System.Runtime.CompilerServices.StrongBox<T>(_fill(square))).Value!;
            }
        }

        public void Clear() => Array.Clear(_cells);
    }
}
