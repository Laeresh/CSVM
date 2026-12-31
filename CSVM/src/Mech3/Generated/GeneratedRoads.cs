using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// Roads planned on a graph of nodes and links (<see cref="Network"/>), drawn as ribbons of convex ground pieces. The ground
/// mesh cuts them as it cuts a farm's plots, so a road lies on whatever ground a biome has. A chain of links through
/// two-link nodes is one road. At a node of three or more links the two nearest opposite run through, each other a spur
/// flared onto their edge. A corner rounds on an arc of the profile's turn radius; a link between headed nodes eases as a
/// cubic Bezier. Nothing here knows what a road serves; module entry docs/architecture/Mech3.md.
/// </summary>
public static class GeneratedRoads
{
    // The most a road turns within one piece, radians: about 6 degrees.
    private const float PieceTurn = 0.1f;

    // Metres between the samples of a spur's flare.
    private const float FlareStep = 0.5f;

    /// <summary>The roads of <paramref name="net"/>: the through roads first, then the spurs, so a spur's mouth lies under its
    /// through road wherever the two overlap. A link's free end lying on a road of <paramref name="onto"/>, planned before,
    /// is a spur's mouth on it too.</summary>
    public static List<Road> Plan(Network net, BiomeProfile.RoadTune tune, IReadOnlyList<Road>? onto = null)
    {
        var nodes = net.Nodes;
        var links = net.Links;
        var at = nodes.Select(_ => new List<int>()).ToArray();
        for (int l = 0; l < links.Count; l++)
        {
            at[links[l].A].Add(l);
            at[links[l].B].Add(l);
        }
        int Other(int l, int n) => links[l].A == n ? links[l].B : links[l].A;
        Vector2 Out(int n, int l) => (nodes[Other(l, n)].At - nodes[n].At).Normalized();
        // The link a road arriving by `l` leaves `n` by: the other of two, or the other of the through pair at a junction.
        int? Next(int n, int l)
        {
            if (at[n].Count == 2)
                return at[n][0] == l ? at[n][1] : at[n][0];
            if (at[n].Count < 3)
                return null;
            var pair = at[n].SelectMany(a => at[n].Where(b => b > a).Select(b => (a, b))).MinBy(p => Out(n, p.a).Dot(Out(n, p.b)));
            return pair.a == l ? pair.b : pair.b == l ? pair.a : null;
        }

        var done = new bool[links.Count];
        var walks = new List<List<int>>();
        void Walk(int n, int l)
        {
            var seq = new List<int> { n };
            while (!done[l])
            {
                done[l] = true;
                n = Other(l, n);
                seq.Add(n);
                if (Next(n, l) is not { } next)
                    break;
                l = next;
            }
            walks.Add(seq);
        }
        for (int n = 0; n < nodes.Count; n++)
        {
            foreach (int l in at[n].Where(l => !done[l] && Next(n, l) == null))
                Walk(n, l);
        }
        // A closed loop has no end; it starts at its first node.
        for (int l = 0; l < links.Count; l++)
        {
            if (!done[l])
                Walk(links[l].A, l);
        }

        Road? Onto(Vector2 p) => onto?.FirstOrDefault(r => Distance(r.Line, p) < 0.05f);
        bool Spur(List<int> w, int end) => at[w[end]].Count >= 3 || (at[w[end]].Count == 1 && Onto(nodes[w[end]].At) != null);
        var ordered = walks.OrderBy(w => Spur(w, 0) || Spur(w, w.Count - 1)).ToList();
        var roads = new List<Road>();
        float w0 = 0.5f * tune.Width;
        foreach (var walk in ordered)
        {
            // A spur leaves its junction on its own link's way; the junction's heading is its through road's.
            var line = Centreline(walk.Select((n, i) => (i == 0 || i == walk.Count - 1) && at[n].Count >= 3 ? nodes[n] with { Heading = null } : nodes[n]).ToList(),
                tune.TurnRadius, w0);
            var half = Enumerable.Repeat(w0, line.Count).ToList();
            // A spur's mouth flares onto its through road, whose road came before it.
            foreach (int end in new[] { 0, walk.Count - 1 }.Where(e => Spur(walk, e)))
            {
                var through = roads.FirstOrDefault(r => r.Line.Any(p => p.DistanceSquaredTo(nodes[walk[end]].At) < 1e-4f)) ?? Onto(nodes[walk[end]].At);
                if (through == null || tune.JunctionRadius <= 0f)
                    continue;
                if (end > 0)
                {
                    line.Reverse();
                    Flare(line, half, through, w0, tune.JunctionRadius);
                    line.Reverse();
                    half.Reverse();
                }
                else
                {
                    Flare(line, half, through, w0, tune.JunctionRadius);
                }
            }
            Unfold(line, half);
            var along = new float[line.Count];
            along[0] = nodes[walk[0]].Along;
            for (int i = 1; i < line.Count; i++)
                along[i] = along[i - 1] + line[i].DistanceTo(line[i - 1]);
            roads.Add(new Road(line.ToArray(), along, half.ToArray()));
        }
        return roads;
    }

    /// <summary>The samples of a cubic Bezier from <paramref name="a"/> heading <paramref name="ha"/> to <paramref name="b"/>
    /// heading <paramref name="hb"/>, its handles a third of the chord. It is one piece where it runs straight, else one
    /// each <see cref="PieceTurn"/> it turns.</summary>
    public static Vector2[] Ease(Vector2 a, Vector2 ha, Vector2 b, Vector2 hb) => Bezier(a, a + (ha * a.DistanceTo(b) / 3f), b - (hb * a.DistanceTo(b) / 3f), b);

    /// <summary>Where an <see cref="Ease"/> from <paramref name="from"/> heading <paramref name="heading"/> joins the line
    /// from <paramref name="lineAt"/> on <paramref name="lineDir"/>, turning no tighter than <paramref name="radius"/>. The
    /// answer is the fewest metres along the line, a multiple of 8 up to <paramref name="most"/>; null where none does.</summary>
    public static float? Join(Vector2 from, Vector2 heading, Vector2 lineAt, Vector2 lineDir, float radius, float most)
    {
        for (float l = 0f; l <= most; l += 8f)
        {
            var to = lineAt + (lineDir * l);
            if (to.DistanceTo(from) < 1f && heading.Dot(lineDir) > 0.999f)
                return l;
            if ((to - from).Dot(lineDir) > 0f && (to - from).Dot(heading) > 0f && MinRadius(Ease(from, heading, to, lineDir)) >= radius)
                return l;
        }
        return null;
    }

    /// <summary>The tightest radius a polyline turns on, metres, by each three neighbouring samples' circle.</summary>
    public static float MinRadius(IReadOnlyList<Vector2> line)
    {
        float least = float.MaxValue;
        for (int i = 1; i + 1 < line.Count; i++)
        {
            Vector2 a = line[i - 1], b = line[i], c = line[i + 1];
            float area2 = MathF.Abs((b - a).Cross(c - a));
            if (area2 > 1e-6f)
                least = Math.Min(least, a.DistanceTo(b) * b.DistanceTo(c) * c.DistanceTo(a) / (2f * area2));
        }
        return least;
    }

    /// <summary>Metres from a point to a polyline.</summary>
    internal static float Distance(IReadOnlyList<Vector2> line, Vector2 p)
    {
        float least = line.Count == 1 ? line[0].DistanceTo(p) : float.MaxValue;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            var ab = line[i + 1] - line[i];
            float t = ab.LengthSquared() > 0f ? Math.Clamp((p - line[i]).Dot(ab) / ab.LengthSquared(), 0f, 1f) : 0f;
            least = Math.Min(least, (line[i] + (ab * t)).DistanceTo(p));
        }
        return least;
    }

    // The centreline through a walk's nodes. A headed node keeps its heading; an end takes its link's. Any other node is a
    // corner, cut back on each link as far as an arc of `radius` needs, at most half the link. A Bezier keeping to that
    // arc rounds it. A link between its ends' cut points eases from one heading to the other.
    private static List<Vector2> Centreline(List<Node> walk, float radius, float half)
    {
        // A corner with too little link either side to round on twice the half width goes, or its ribbon would fold.
        for (int i = 1; i + 1 < walk.Count; i++)
        {
            Vector2 a = walk[i - 1].At, b = walk[i].At, c = walk[i + 1].At;
            float turn = MathF.Abs((b - a).AngleTo(c - b));
            if (walk[i].Heading == null && turn > 0.01f && 0.5f * Math.Min(a.DistanceTo(b), b.DistanceTo(c)) / MathF.Tan(0.5f * Math.Min(turn, 2.97f)) < 2f * half)
                walk.RemoveAt(i--);
        }
        int n = walk.Count;
        var d = Enumerable.Range(0, n - 1).Select(i => (walk[i + 1].At - walk[i].At).Normalized()).ToArray();
        var len = Enumerable.Range(0, n - 1).Select(i => walk[i].At.DistanceTo(walk[i + 1].At)).ToArray();
        // Each waypoint: a place, a heading, and its handle into the next waypoint (0: a third of the chord).
        var points = new List<(Vector2 At, Vector2 Heading, float Handle)>();
        for (int i = 0; i < n; i++)
        {
            var link = i < n - 1 ? d[i] : d[i - 1];
            if (walk[i].Heading is { } pinned)
            {
                points.Add((walk[i].At, pinned.Dot(link) < 0f ? -pinned : pinned, 0f));
                continue;
            }
            if (i == 0 || i == n - 1)
            {
                points.Add((walk[i].At, link, 0f));
                continue;
            }
            float turn = Math.Min(d[i - 1].AngleTo(d[i]) is var a ? MathF.Abs(a) : 0f, 2.97f);
            if (turn < 0.01f)
            {
                points.Add((walk[i].At, (d[i - 1] + d[i]).Normalized(), 0f));
                continue;
            }
            float cut = Math.Min(radius * MathF.Tan(0.5f * turn), 0.5f * Math.Min(len[i - 1], len[i]));
            float r = cut / MathF.Tan(0.5f * turn), sign = MathF.Sign(d[i - 1].Cross(d[i]));
            // The arc in parts of at most a quarter turn, each a cubic with handles 4/3 tan(part / 4) of the radius.
            int parts = (int)MathF.Ceiling(turn / (0.5f * MathF.PI));
            float part = turn / parts, handle = 4f / 3f * MathF.Tan(0.25f * part) * r;
            var start = walk[i].At - (d[i - 1] * cut);
            var centre = start + (new Vector2(-d[i - 1].Y, d[i - 1].X) * sign * r);
            for (int k = 0; k <= parts; k++)
            {
                var heading = d[i - 1].Rotated(sign * part * k);
                points.Add((centre - (new Vector2(-heading.Y, heading.X) * sign * r), heading, k < parts ? handle : 0f));
            }
        }
        var line = new List<Vector2> { points[0].At };
        for (int k = 0; k + 1 < points.Count; k++)
        {
            var (a, ha, h) = points[k];
            var (b, hb, _) = points[k + 1];
            float chord = a.DistanceTo(b);
            if (chord < 1e-3f)
                continue;
            float handle = h > 0f ? h : chord / 3f;
            line.AddRange(Bezier(a, a + (ha * handle), b - (hb * handle), b).Skip(1));
        }
        return line;
    }

    // A cubic Bezier's samples: its ends where it runs straight, else one each PieceTurn it turns.
    private static Vector2[] Bezier(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
    {
        Vector2 At(float t)
        {
            float s = 1f - t;
            return (s * s * s * p0) + (3f * s * s * t * p1) + (3f * s * t * t * p2) + (t * t * t * p3);
        }
        var probe = Enumerable.Range(0, 17).Select(k => At(k / 16f)).ToArray();
        float turn = 0f;
        for (int k = 1; k + 1 < probe.Length; k++)
            turn += MathF.Abs((probe[k] - probe[k - 1]).AngleTo(probe[k + 1] - probe[k]));
        int count = turn < 0.01f ? 1 : Math.Max(2, (int)MathF.Ceiling(turn / PieceTurn));
        return Enumerable.Range(0, count + 1).Select(k => At((float)k / count)).ToArray();
    }

    // A spur's line, starting at its junction, sampled every FlareStep metres while within reach of the through road. Its
    // half width widens as a curb return of `r` metres would: w + r on the through edge, w from r metres past it.
    private static void Flare(List<Vector2> line, List<float> half, Road through, float w, float r)
    {
        float Edge(Vector2 p) => Distance(through.Line, p) - through.Half.Min();
        var dense = new List<Vector2> { line[0] };
        int i = 1;
        for (bool past = false; i < line.Count && !past; i++)
        {
            float seg = line[i - 1].DistanceTo(line[i]);
            int steps = Math.Max(1, (int)MathF.Ceiling(seg / FlareStep));
            for (int s = 1; s <= steps && !past; s++)
            {
                dense.Add(line[i - 1].Lerp(line[i], (float)s / steps));
                past = Edge(dense[^1]) >= r + FlareStep;
            }
            // Past the flare the link runs on to its own end in one piece.
            if (past && dense[^1].DistanceTo(line[i]) > 1e-3f)
                dense.Add(line[i]);
        }
        dense.AddRange(line.Skip(i));
        // Through the flare the line runs straight, or its wide pieces' mitred ends would cross on a bend.
        int k = dense.FindIndex(p => Edge(p) >= r);
        for (int j = 1; j < k; j++)
        {
            var chord = dense[k] - dense[0];
            dense[j] = dense[0] + (chord * Math.Clamp((dense[j] - dense[0]).Dot(chord) / chord.LengthSquared(), 0f, 1f));
        }
        line.Clear();
        line.AddRange(dense);
        half.Clear();
        foreach (var p in line)
        {
            float x = Edge(p);
            half.Add(x <= 0f ? w + r : x >= r ? w : w + r - MathF.Sqrt((r * r) - ((r - x) * (r - x))));
        }
    }

    // Drops each inner sample whose turn is too sharp for the pieces either side to hold its mitre, so no piece folds.
    private static void Unfold(List<Vector2> line, List<float> half)
    {
        for (int i = 1; i + 1 < line.Count; i++)
        {
            float turn = MathF.Abs((line[i] - line[i - 1]).AngleTo(line[i + 1] - line[i]));
            if (Math.Min(line[i - 1].DistanceTo(line[i]), line[i].DistanceTo(line[i + 1])) < (2f * half[i] * MathF.Tan(0.5f * Math.Min(turn, 2.5f))) + 0.05f)
            {
                line.RemoveAt(i);
                half.RemoveAt(i);
                i = Math.Max(0, i - 2);
            }
        }
    }

    /// <summary>A node: its place, the heading a road keeps through it if pinned, and the metres along a road starting there.</summary>
    public readonly record struct Node(Vector2 At, Vector2? Heading, float Along);

    /// <summary>A road's nodes and links. A node may pin the road's heading through it. It may also give the metres along a road
    /// starting there begins at, so a road laid in parts keeps its picture running.</summary>
    public sealed class Network
    {
        private readonly List<Node> _nodes = new();
        private readonly List<(int A, int B)> _links = new();

        internal IReadOnlyList<Node> Nodes => _nodes;

        internal IReadOnlyList<(int A, int B)> Links => _links;

        /// <summary>A node at <paramref name="at"/>, its index.</summary>
        public int Add(Vector2 at, Vector2? heading = null, float along = 0f)
        {
            _nodes.Add(new Node(at, heading?.Normalized(), along));
            return _nodes.Count - 1;
        }

        /// <summary>A link between nodes <paramref name="a"/> and <paramref name="b"/>.</summary>
        public void Link(int a, int b) => _links.Add((a, b));
    }

    /// <summary>A planned road: its centreline samples, the metres along at each and the half width at each.</summary>
    public sealed record Road(Vector2[] Line, float[] Along, float[] Half)
    {
        /// <summary>The road with each end asked for rounded off: it runs on past the end, narrowing on a half circle.</summary>
        public Road Rounded(bool start, bool end)
        {
            var (line, along, half) = (Line.ToList(), Along.ToList(), Half.ToList());
            // Four samples of each quarter circle, the tip held at a sixth of the width so no piece is a point.
            var cap = new[] { 20f, 40f, 60f, 80f }.Select(Mathf.DegToRad).Select(a => (Out: MathF.Sin(a), Wide: MathF.Cos(a))).ToArray();
            if (end && line.Count >= 2)
            {
                var (p, d, h, s) = (line[^1], (line[^1] - line[^2]).Normalized(), half[^1], along[^1]);
                foreach (var (o, wide) in cap)
                {
                    line.Add(p + (d * h * o));
                    half.Add(h * wide);
                    along.Add(s + (h * o));
                }
            }
            if (start && line.Count >= 2)
            {
                var (p, d, h, s) = (line[0], (line[0] - line[1]).Normalized(), half[0], along[0]);
                foreach (var (o, wide) in cap)
                {
                    line.Insert(0, p + (d * h * o));
                    half.Insert(0, h * wide);
                    along.Insert(0, s - (h * o));
                }
            }
            return new Road(line.ToArray(), along.ToArray(), half.ToArray());
        }

        /// <summary>The road's ribbon, one convex piece between each pair of samples, their shared ends mitred.</summary>
        public IEnumerable<Piece> Pieces(float half)
        {
            var sides = new Vector2[Line.Length];
            for (int i = 0; i < Line.Length; i++)
            {
                var d0 = (Line[i] - Line[Math.Max(i - 1, 0)]).Normalized();
                var d1 = (Line[Math.Min(i + 1, Line.Length - 1)] - Line[i]).Normalized();
                var d = (i == 0 ? d1 : i == Line.Length - 1 ? d0 : d0 + d1).Normalized();
                var n = new Vector2(-d.Y, d.X);
                // The mitre keeps the width square to each piece; past 60 degrees a turn it is held.
                float cos = Math.Max(n.Dot(new Vector2(-d1.Y, d1.X)), 0.5f);
                sides[i] = n * (Half[i] / cos);
            }
            for (int i = 0; i + 1 < Line.Length; i++)
            {
                if (Line[i].DistanceTo(Line[i + 1]) > 1e-3f)
                    yield return new Piece(Line[i], Line[i + 1], sides[i], sides[i + 1], Half[i], Half[i + 1], Along[i], Along[i + 1], half);
            }
        }
    }

    /// <summary>One convex piece of a ribbon from centreline sample <see cref="A"/> to <see cref="B"/>. Its ends reach
    /// <see cref="SideA"/> and <see cref="SideB"/> either way, <see cref="HalfA"/> and <see cref="HalfB"/> metres square to it.
    /// Its picture runs <see cref="AlongA"/> to <see cref="AlongB"/> metres along, and across it as a road <see cref="Half"/>
    /// metres a side, a flare's widening squeezed in.</summary>
    public sealed record Piece(Vector2 A, Vector2 B, Vector2 SideA, Vector2 SideB, float HalfA, float HalfB, float AlongA, float AlongB, float Half)
    {
        /// <summary>The outline, wound counter-clockwise in (x, z).</summary>
        public Vector2[] Corners => new[] { A - SideA, B - SideB, B + SideB, A + SideA };

        /// <summary>The chord's way, from <see cref="A"/> to <see cref="B"/>.</summary>
        public Vector2 Dir => (B - A).Normalized();

        /// <summary>Signed metres from the chord, positive to the left; linear, so the mesh may cut along its zero.</summary>
        public float Side(Vector2 p) => Dir.Cross(p - A);

        /// <summary>The picture's metres along the road and across it from the centreline at a point. Along runs 0 to 1 between
        /// the two mitred ends, so neighbouring pieces agree on their shared end.</summary>
        public (float Along, float Across) Map(Vector2 p)
        {
            float da = SideA.Normalized().Cross(p - A), db = SideB.Normalized().Cross(p - B);
            float t = MathF.Abs(da - db) > 1e-6f ? Math.Clamp(da / (da - db), 0f, 1f) : 0f;
            return (Mathf.Lerp(AlongA, AlongB, t), Side(p) * Half / Mathf.Lerp(HalfA, HalfB, t));
        }
    }
}
