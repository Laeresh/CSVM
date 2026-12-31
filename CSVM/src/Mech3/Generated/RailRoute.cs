using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// The plan of a rail across open country, along no river (<see cref="BiomeProfile.LineTune.OpenRoute"/>). It runs between
/// two opposite map edges as long tangents joined by broad curves through its waypoints, and on square to each border
/// block's mirror. A least-cost path over a 128 m lattice finds the corridor, off held boxes, the sea and the beach. Its
/// corners become the waypoints, moved to the cheapest earthwork, viaducts, washes and river crossings under <see cref="GeneratedRail"/>'s
/// grade. A profile may ask seeded bends of a straighter route. Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/RailRoute.cs.
/// </summary>
internal static class RailRoute
{
    /// <summary>Metres of fill under the formation past which the line stands on a viaduct, not an embankment. There an
    /// arch's feet are buried no more than the kit allows (<see cref="SetPieceKit.Spring"/> less <see cref="SetPieceKit.MaxBury"/>).</summary>
    internal const float SpanDepth = SetPieceKit.Spring - SetPieceKit.MaxBury;

    /// <summary>The deepest ground under a viaduct the kit can stand on: the springing over its tallest pier.</summary>
    internal const float SpanMost = SetPieceKit.Spring + 32f;

    /// <summary>A wash's weight (<see cref="GeneratedWorld.Grid.Bed"/>) over which the line crosses on a bridge: its floor.
    /// The rest of the swale is crossed on a low fill.</summary>
    internal const float WashBed = 0.8f;

    /// <summary>The longest run of deep ground a viaduct carries the line over, metres; the line descends into a wider basin.</summary>
    internal const float SpanLongest = 1500f;

    // The lattice the corridor is found on, metres.
    private const float Cell = 128f;

    // The straight run the line keeps before each border block's mirror, metres. It turns square at a corner on the map
    // edge and runs on square to the mirror, so it meets its own image.
    private const float Lead = 200f;

    // How far a seeded bend's waypoint may move off its seeded place to find cheaper ground, metres.
    private const float Tether = 500f;

    // Metres between the points a route is judged at.
    private const float Sample = 64f;

    // The half-window of the grade profile's running mean, metres: the profile follows the land's longer swells.
    private const float Window = 320f;

    // A route's cost per metre: its length, then a cut's and a fill's squared depth over these units. Then a viaduct, a
    // wash bridge, a viaduct the kit cannot build, and ground the line may not touch.
    private const float CutUnit = 16f, FillUnit = 25f, ViaductCost = 100f, WashCost = 3f, TooDeep = 1000f, Barred = 1e4f;

    // The most waypoints a route takes.
    private const int Waypoints = 8;

    // What each waypoint costs, so a bend must save its own length in earthwork: about 2 km of open line.
    private const float WaypointCost = 2000f;

    /// <summary>The routes to try in turn, each as points every 16 m between the border block's mirrors on opposite sides.
    /// None where every route crosses barred ground. The heights <paramref name="h"/> are the solved ground's samples. The
    /// cheapest comes first, with seeded bends before it where <see cref="BiomeProfile.LineTune.RailBends"/> asks them.</summary>
    internal static List<List<Vector2>> Plan(GeneratedWorld.Grid grid, GeneratedLines lines, BiomeProfile.LineTune t, float[] h)
    {
        float inner = grid.HalfExtent - grid.BorderMetres;
        // Both axes are tried, the seed's first, so it keeps a tie.
        var refined = new List<(List<Vector2> Points, float Cost, bool AlongX)>();
        foreach (bool alongX in grid.Hash(grid.Seed, 5, 850) < 0.5f ? new[] { true, false } : new[] { false, true })
        {
            if (Corridor(grid, lines, t, h, inner, alongX) is not { } corridor)
            {
                continue;
            }
            // Only the shapes within reach of the cheapest unrefined one are refined.
            var starts = Simplified(corridor).Select(s => (Points: s, Cost: Cost(grid, lines, t, h, s, inner, alongX) + (WaypointCost * (s.Count - 2)))).ToList();
            float cheapest = starts.Min(s => s.Cost);
            foreach (var (start, _) in starts.Where(s => s.Cost <= (2f * cheapest) + 20000f))
            {
                var route = Refine(grid, lines, t, h, inner, alongX, start, null);
                refined.Add((route.Points, route.Cost, alongX));
            }
        }
        // The cheapest first, bent where the profile asks; the dearer ones follow in case the line cannot take it.
        var routes = new List<List<Vector2>>();
        foreach (var (points, _, alongX) in refined.OrderBy(r => r.Cost))
        {
            if (routes.Count == 0 && Bent(grid, lines, t, h, inner, alongX, points) is { } bent)
            {
                routes.Add(bent);
            }
            if (Path(grid, lines, t, h, alongX, points) is { } plain)
            {
                routes.Add(plain);
            }
        }
        return routes;
    }

    /// <summary>The formation's heights over the ground <paramref name="g"/> sampled every <paramref name="step"/> metres.
    /// It follows the ground's running mean, held to <paramref name="grade"/> both ways. A sample of low
    /// <paramref name="weight"/>, or with ground more than <see cref="SpanDepth"/> under it, does not pull it down. A
    /// bridge or a viaduct carries the line there. It never falls under <paramref name="low"/>.</summary>
    internal static float[] Profile(float[] g, float[] weight, float[] low, float step, float grade)
    {
        int w = Math.Max(1, (int)(Window / step)), longest = (int)(SpanLongest / step);
        var y = Mean(g, weight, w);
        var k = new float[g.Length];
        for (int round = 0; round < 6; round++)
        {
            // Deep ground a viaduct can span stops pulling the line down; a basin wider than that still does.
            for (int i = 0, start = -1; i <= g.Length; i++)
            {
                bool deep = i < g.Length && g[i] < y[i] - SpanDepth;
                start = deep && start < 0 ? i : start;
                if (!deep && start >= 0)
                {
                    for (int m = start; m < i; m++)
                    {
                        k[m] = i - start <= longest ? 0.02f : 1f;
                    }
                    start = -1;
                }
                if (i < g.Length && !deep)
                {
                    k[i] = 1f;
                }
            }
            for (int i = 0; i < g.Length; i++)
            {
                k[i] *= weight[i];
            }
            y = Both(Mean(g, k, w), grade * step);
        }
        for (int i = 0; i < y.Length; i++)
        {
            y[i] = Math.Max(y[i], low[i]);
        }
        return Raise(y, grade * step);
    }

    /// <summary>The ground <paramref name="g"/> under the points <paramref name="p"/> as the grade should follow it: past the
    /// map's inner square, the ground at its edge. The border block's own relief would otherwise lift or sink the grade
    /// kilometres into the map.</summary>
    internal static float[] HeldAtEdge(GeneratedWorld.Grid grid, IReadOnlyList<Vector2> p, float[] g)
    {
        float inner = grid.HalfExtent - grid.BorderMetres;
        bool In(int k) => Math.Max(MathF.Abs(p[k].X - grid.Centre.X), MathF.Abs(p[k].Y - grid.Centre.Y)) <= inner;
        int first = Enumerable.Range(0, p.Count).FirstOrDefault(In), last = Enumerable.Range(0, p.Count).LastOrDefault(In);
        return g.Select((v, k) => k < first ? g[first] : k > last ? g[last] : v).ToArray();
    }

    /// <summary>The heights raised until no step between neighbours, <paramref name="rise"/> apart in height at most, is steeper.</summary>
    internal static float[] Raise(float[] y, float rise)
    {
        var o = (float[])y.Clone();
        for (int i = 1; i < o.Length; i++)
        {
            o[i] = Math.Max(o[i], o[i - 1] - rise);
        }
        for (int i = o.Length - 2; i >= 0; i--)
        {
            o[i] = Math.Max(o[i], o[i + 1] - rise);
        }
        return o;
    }

    // Whether the line may not run over a world point: the sea or its beach, or a held box and its margin.
    internal static bool Barring(GeneratedWorld.Grid grid, GeneratedLines lines, float[] h, Vector2 p) =>
        lines.Ground(h, p.X, p.Y) < grid.Profile.BeachTop + 2f || lines.Guard(lines.Fold(p.X, p.Y)) < 1f;

    // A route's points every 16 m from mirror to mirror. Null where it crosses barred ground, or where `broad` and a curve
    // falls short of the profile's least radius.
    private static List<Vector2>? Path(GeneratedWorld.Grid grid, GeneratedLines lines, BiomeProfile.LineTune t, float[] h, bool alongX, List<Vector2> points, bool broad = false) =>
        Shape(points, t, Axis(alongX), Reach(grid), out float shortfall) is { } path && !(broad && shortfall > 0f) && !path.Any(p => Barring(grid, lines, h, p))
            ? GeneratedLines.Even(path).Points : null;

    // The land's route with the profile's seeded bends where it has fewer corners. They are waypoints at even steps along the
    // axis on alternate sides. Each is refined to the cheapest ground within Tether of its place. Null where none is wanted or it is barred.
    private static List<Vector2>? Bent(GeneratedWorld.Grid grid, GeneratedLines lines, BiomeProfile.LineTune t, float[] h, float inner, bool alongX, List<Vector2> land)
    {
        int bends = t.RailBends - (grid.Hash(grid.Seed, 7, 850) < 0.5f ? 1 : 0);
        if (bends <= 0 || land.Count - 2 >= bends)
        {
            return null;
        }
        var across = alongX ? new Vector2(0f, 1f) : new Vector2(1f, 0f);
        float side = grid.Hash(grid.Seed, 8, 850) < 0.5f ? -1f : 1f;
        var seeded = new List<Vector2> { land[0] };
        for (int i = 1; i <= bends; i++)
        {
            float f = ((float)i / (bends + 1)) + (0.08f * (grid.Hash(grid.Seed, 10 + i, 850) - 0.5f));
            float off = side * (i % 2 == 0 ? -1f : 1f) * Mathf.Lerp(700f, 1400f, grid.Hash(grid.Seed, 20 + i, 850));
            seeded.Add(land[0].Lerp(land[^1], f) + (across * off));
        }
        seeded.Add(land[^1]);
        var route = Refine(grid, lines, t, h, inner, alongX, seeded, seeded);
        return Path(grid, lines, t, h, alongX, route.Points, true);
    }

    // The unit axis the line runs along, from its first map edge to its last.
    private static Vector2 Axis(bool alongX) => alongX ? new Vector2(1f, 0f) : new Vector2(0f, 1f);

    // Metres from the map edge to the border block's mirror.
    private static float Reach(GeneratedWorld.Grid grid) => 0.5f * grid.BorderMetres;

    // The mean of the raised and the lowered heights: within the grade both ways, about the heights themselves.
    private static float[] Both(float[] y, float rise)
    {
        var up = Raise(y, rise);
        var down = Raise(y.Select(v => -v).ToArray(), rise);
        return up.Select((u, i) => 0.5f * (u - down[i])).ToArray();
    }

    // A weighted running mean over w samples either way, the window shrinking at the ends.
    private static float[] Mean(float[] v, float[] weight, int w)
    {
        int n = v.Length;
        var sum = new double[n + 1];
        var mass = new double[n + 1];
        for (int i = 0; i < n; i++)
        {
            sum[i + 1] = sum[i] + (weight[i] * v[i]);
            mass[i + 1] = mass[i] + weight[i];
        }
        var o = new float[n];
        for (int i = 0; i < n; i++)
        {
            int a = Math.Max(0, i - w), b = Math.Min(n, i + w + 1);
            double m = mass[b] - mass[a];
            o[i] = m > 1e-6 ? (float)((sum[b] - sum[a]) / m) : v[i];
        }
        return o;
    }

    // The cheapest path over the lattice from the map edge at -inner to the one at +inner along the axis. Each step costs
    // its length, more over a wash, and the square of the climb past the grade. Null where every path is barred.
    private static List<Vector2>? Corridor(GeneratedWorld.Grid grid, GeneratedLines lines, BiomeProfile.LineTune t, float[] h, float inner, bool alongX)
    {
        int n = (int)MathF.Floor(2f * inner / Cell) + 1;
        float span = (n - 1) * Cell;
        Vector2 At(int a, int b)
        {
            var o = new Vector2(-0.5f * span + (a * Cell), -0.5f * span + (b * Cell));
            return grid.Centre + (alongX ? o : new Vector2(o.Y, o.X));
        }
        var ground = new float[n * n];
        var extra = new float[n * n];
        for (int b = 0; b < n; b++)
        {
            for (int a = 0; a < n; a++)
            {
                var p = At(a, b);
                ground[(b * n) + a] = lines.Ground(h, p.X, p.Y);
                extra[(b * n) + a] = Barring(grid, lines, h, p) ? Barred : lines.Wash(p, GeneratedRail.WaterInner) > WashBed ? WashCost : 0f;
            }
        }
        var cost = Enumerable.Repeat(float.MaxValue, n * n).ToArray();
        var from = Enumerable.Repeat(-1, n * n).ToArray();
        var queue = new PriorityQueue<int, float>();
        for (int b = 0; b < n; b++)
        {
            cost[b * n] = extra[b * n];
            queue.Enqueue(b * n, cost[b * n]);
        }
        var moves = new (int A, int B)[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1), (2, 1), (2, -1), (1, 2), (1, -2), (-1, 2), (-1, -2), (-2, 1), (-2, -1) };
        while (queue.TryDequeue(out int k, out float c))
        {
            if (c > cost[k])
            {
                continue;
            }
            int a = k % n, b = k / n;
            foreach (var (da, db) in moves)
            {
                int a2 = a + da, b2 = b + db;
                if (a2 < 0 || b2 < 0 || a2 >= n || b2 >= n)
                {
                    continue;
                }
                int k2 = (b2 * n) + a2;
                float d = Cell * MathF.Sqrt((da * da) + (db * db));
                float climb = Math.Max(MathF.Abs(ground[k2] - ground[k]) - (t.RailGrade * d), 0f);
                float next = c + (d / Cell * (1f + extra[k2])) + (climb * climb / 9f);
                if (next < cost[k2])
                {
                    (cost[k2], from[k2]) = (next, k);
                    queue.Enqueue(k2, next);
                }
            }
        }
        int end = Enumerable.Range(0, n).Select(b => (b * n) + n - 1).MinBy(k => cost[k]);
        if (cost[end] >= Barred)
        {
            return null;
        }
        var path = new List<Vector2>();
        for (int k = end; k >= 0; k = from[k])
        {
            path.Add(At(k % n, k / n));
        }
        path.Reverse();
        return path;
    }

    // The corridor's ends with none, then one and up to Waypoints of its corners, each the point farthest off the line so far.
    private static IEnumerable<List<Vector2>> Simplified(List<Vector2> path)
    {
        var keep = new List<int> { 0, path.Count - 1 };
        yield return keep.Select(k => path[k]).ToList();
        for (int round = 0; round < Waypoints; round++)
        {
            (int At, float Off) far = (-1, 0f);
            for (int s = 0; s + 1 < keep.Count; s++)
            {
                for (int k = keep[s] + 1; k < keep[s + 1]; k++)
                {
                    float off = Off(path[keep[s]], path[keep[s + 1]], path[k]);
                    far = off > far.Off ? (k, off) : far;
                }
            }
            if (far.At < 0 || far.Off < 2f * Cell)
            {
                yield break;
            }
            keep.Add(far.At);
            keep.Sort();
            yield return keep.Select(k => path[k]).ToList();
        }
    }

    // The distance from p to the segment a-b.
    private static float Off(Vector2 a, Vector2 b, Vector2 p)
    {
        var d = b - a;
        float f = d.LengthSquared() > 0f ? Math.Clamp((p - a).Dot(d) / d.LengthSquared(), 0f, 1f) : 0f;
        return p.DistanceTo(a + (f * d));
    }

    // The route moved point by point, in halving steps, while its cost falls. The ends move along their edges. The waypoints
    // keep inside the square short of the square leads, and within Tether of their anchors where given.
    private static (List<Vector2> Points, float Cost) Refine(GeneratedWorld.Grid grid, GeneratedLines lines, BiomeProfile.LineTune t, float[] h, float inner, bool alongX, List<Vector2> start, List<Vector2>? anchors)
    {
        var p = start.ToList();
        var across = alongX ? new Vector2(0f, 1f) : new Vector2(1f, 0f);
        float Clamp(float v, float edge) => Math.Clamp(v, -edge, edge);
        Vector2 Bound(Vector2 q, int i)
        {
            if (anchors != null && i > 0 && i < p.Count - 1)
            {
                q = new Vector2(Math.Clamp(q.X, anchors[i].X - Tether, anchors[i].X + Tether), Math.Clamp(q.Y, anchors[i].Y - Tether, anchors[i].Y + Tether));
            }
            var o = q - grid.Centre;
            bool end = i == 0 || i == p.Count - 1;
            float side = end ? inner - 600f : inner - 400f, ahead = end ? inner : inner - 400f;
            o = alongX ? new Vector2(Clamp(o.X, ahead), Clamp(o.Y, side)) : new Vector2(Clamp(o.X, side), Clamp(o.Y, ahead));
            // The ends stay on their map edges.
            if (end)
            {
                float edge = i == 0 ? -inner : inner;
                o = alongX ? new Vector2(edge, o.Y) : new Vector2(o.X, edge);
            }
            return grid.Centre + o;
        }
        for (int i = 0; i < p.Count; i++)
        {
            p[i] = Bound(p[i], i);
        }
        float cost = Cost(grid, lines, t, h, p, inner, alongX);
        foreach (float step in new[] { 640f, 320f, 160f })
        {
            for (bool moved = true; moved;)
            {
                moved = false;
                for (int i = 0; i < p.Count; i++)
                {
                    var dirs = i == 0 || i == p.Count - 1 ? new[] { across, -across } : new[] { Vector2.Right, Vector2.Left, Vector2.Down, Vector2.Up };
                    foreach (var d in dirs)
                    {
                        var was = p[i];
                        p[i] = Bound(was + (step * d), i);
                        float c = p[i] == was ? float.MaxValue : Cost(grid, lines, t, h, p, inner, alongX);
                        if (c < cost - 1f)
                        {
                            (cost, moved) = (c, true);
                        }
                        else
                        {
                            p[i] = was;
                        }
                    }
                }
            }
        }
        return (p, cost + (WaypointCost * (p.Count - 2)));
    }

    // A route's cost along its shaped line, judged every Sample metres against the grade profile it would take.
    private static float Cost(GeneratedWorld.Grid grid, GeneratedLines lines, BiomeProfile.LineTune t, float[] h, List<Vector2> points, float inner, bool alongX)
    {
        if (Shape(points, t, Axis(alongX), Reach(grid), out float shortfall) is not { } path)
        {
            return float.MaxValue;
        }
        var even = GeneratedLines.Even(path).Points;
        int stride = (int)(Sample / 16f);
        var q = even.Where((_, k) => k % stride == 0).ToArray();
        var g = q.Select(p => lines.Ground(h, p.X, p.Y)).ToArray();
        var wash = q.Select(p => lines.Wash(p, GeneratedRail.WaterInner)).ToArray();
        var y = Profile(HeldAtEdge(grid, q, g), wash.Select(b => b > WashBed ? 0.05f : 1f).ToArray(), new float[g.Length], Sample, t.RailGrade);
        float sum = 1e4f * shortfall;
        for (int k = 0; k < q.Length; k++)
        {
            float cut = Math.Max(g[k] - y[k], 0f), fill = Math.Max(y[k] - g[k], 0f);
            float c = 1f + (cut * cut / CutUnit) + (cut > t.RailTunnelDepth ? TooDeep : 0f) + (fill > SpanDepth ? (fill > SpanMost ? TooDeep : ViaductCost) : fill * fill / FillUnit);
            c += (wash[k] > WashBed ? WashCost : 0f) + (Barring(grid, lines, h, q[k]) ? Barred : 0f);
            // A line along the world's rim reads as no line across it, so the outer band costs three lengths more.
            float off = MathF.Abs(alongX ? q[k].Y - grid.Centre.Y : q[k].X - grid.Centre.X);
            c += 3f * Mathf.SmoothStep(0.5f * inner, 0.8f * inner, off);
            sum += c * Sample;
        }
        return sum;
    }

    // The polyline through the points as tangents and circular curves, as points no more than 8 m apart on a curve. Its ends
    // are corners on the map edges, from which it runs on square `reach` metres to the mirror. Each corner's curve takes the profile's curve radius, less where its legs are short. Shortfall is the metres of radius
    // short of the least allowed, summed; null where a corner has no room at all.
    private static List<Vector2>? Shape(List<Vector2> route, BiomeProfile.LineTune t, Vector2 axis, float reach, out float shortfall)
    {
        var points = new List<Vector2> { route[0] - (axis * reach) };
        points.AddRange(route);
        points.Add(route[^1] + (axis * reach));
        shortfall = 0f;
        int n = points.Count;
        var tangent = new float[n];
        var radius = new float[n];
        var half = new float[n];
        for (int i = 1; i + 1 < n; i++)
        {
            var (u, v) = ((points[i] - points[i - 1]).Normalized(), (points[i + 1] - points[i]).Normalized());
            half[i] = 0.5f * MathF.Acos(Math.Clamp(u.Dot(v), -1f, 1f));
            if (half[i] < 0.004f)
            {
                continue;
            }
            float room = Math.Min(Room(points, i - 1, i), Room(points, i + 1, i));
            if (room <= 0f)
            {
                return null;
            }
            float tan = MathF.Tan(half[i]);
            tangent[i] = Math.Min(t.RailCurve * tan, room);
            radius[i] = tangent[i] / tan;
            shortfall += Math.Max(t.RailRadius - radius[i], 0f);
        }
        var path = new List<Vector2> { points[0] };
        for (int i = 1; i + 1 < n; i++)
        {
            if (tangent[i] <= 0f)
            {
                path.Add(points[i]);
                continue;
            }
            var (u, v) = ((points[i] - points[i - 1]).Normalized(), (points[i + 1] - points[i]).Normalized());
            var a = points[i] - (u * tangent[i]);
            float sign = u.Cross(v) > 0f ? 1f : -1f;
            var centre = a + (sign * radius[i] * new Vector2(-u.Y, u.X));
            float turn = 2f * half[i];
            int steps = Math.Max(2, (int)MathF.Ceiling(turn * radius[i] / 8f));
            for (int s = 0; s <= steps; s++)
            {
                path.Add(centre + (a - centre).Rotated(sign * turn * s / steps));
            }
        }
        path.Add(points[n - 1]);
        return path;
    }

    // The room for corner i's curve on its leg to neighbour j. Between two corners it is half the leg; toward a mirror it is
    // the whole leg less the straight lead.
    private static float Room(List<Vector2> points, int j, int i)
    {
        float leg = points[i].DistanceTo(points[j]);
        return j == 0 || j == points.Count - 1 ? leg - Lead : 0.5f * leg;
    }
}
