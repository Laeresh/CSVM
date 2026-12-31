using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// The section tracks that go down through the breaks, over their floor and up the other side. Each follows its survey line and
/// is graded into the ground, in a cutting at the rim and on a fill at the wall's foot. The cheapest share of the lines
/// that cross the breaks is opened, never two next to each other. A descent meets the river at its bed's level, so its
/// track fords it. It draws on no stream.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedDescents.cs.
/// </summary>
internal static class GeneratedDescents
{
    // TUNE. The slope a cutting's or a fill's side stands at. The mesh is 64 m, so a steeper one would show as one facet.
    private const float SideSlope = 0.25f;

    // Quads past the breaks' last carved ground a descent may start its grade in.
    private const int Approach = 12;

    // Metres past the river's edge no ground is moved: a mesh quad's diagonal, or a corner raised on the bank would lift the bed.
    private const float BedKeep = 1.42f * GeneratedWorld.MeshMetres;

    // TUNE. The most metres of a descent may lie in the river. A line more aslant would run down it.
    private const float WetMost = 200f;

    // TUNE. Metres of earth a quad of road costs as much as, so a short way through is cheaper than a long one.
    private const float QuadCost = 1f;

    // Quads from a descent within which a track that stops short of it is run on.
    private const int Short = 6;

    // Metres a descent's ground may move and count as unmoved.
    private const float Unmoved = 0.25f;

    /// <summary>The descents of <paramref name="g"/>, graded into its ground. Empty where the profile opens none or the seed has no
    /// breaks. Called once the lines and the pads are laid, before anything else reads the ground.</summary>
    internal static List<Descent> Lay(GeneratedWorld.Grid g)
    {
        var tune = g.Profile.Breaks;
        var ways = new List<Descent>();
        if (tune.CrossingShare <= 0f || g.BreaksDepth <= 0f)
            return ways;
        foreach (bool alongZ in new[] { true, false })
        {
            foreach (var (edge, _) in (alongZ ? g.SurveyX : g.SurveyZ).Where(l => l.Level == 2))
                ways.AddRange(Plan(g, alongZ, edge));
        }
        // In order down the breaks, so a descent's neighbours stand beside it here.
        var middle = g.BreaksMiddle(GeneratedWorld.MeshMetres).ConvertAll(m => m.At);
        ways = ways.OrderBy(w => Enumerable.Range(0, middle.Count).MinBy(k => middle[k].DistanceSquaredTo(w.Middle))).ToList();
        int want = (int)MathF.Ceiling(tune.CrossingShare * ways.Count);
        var open = new List<int>();
        foreach (int k in Enumerable.Range(0, ways.Count).OrderBy(k => ways[k].Work))
        {
            if (open.Count < want && !open.Exists(o => Math.Abs(o - k) < 2 || ways[o].Reach.Intersects(ways[k].Reach)))
                open.Add(k);
        }
        var laid = open.Order().Select(k => ways[k]).ToList();
        foreach (var way in laid)
            g.Reshape(way.Reach, (x, z, h) => ByRiver(g, new Vector2(x, z)) ? h : way.Grade(new Vector2(x, z), h), true);
        return laid;
    }

    /// <summary>Runs each survey track that stops short of a descent on to it, over the sides of its cutting or fill. The grading
    /// is what stopped it.</summary>
    internal static void Meet(GeneratedWorld.Grid g)
    {
        foreach (var way in g.Descents)
        {
            foreach (var (edge, _) in (way.AlongZ ? g.SurveyZ : g.SurveyX).Where(l => l.Level > 0 && l.Edge > way.From && l.Edge < way.From + way.Level.Length - 1))
            {
                foreach (int sign in new[] { 1, -1 })
                {
                    var on = way.Corner(edge - way.From);
                    var step = (way.AlongZ ? Vector2.Right : Vector2.Down) * (sign * GeneratedWorld.MeshMetres);
                    // The quad side from the j-th corner out to the next.
                    (int, int, int, int) Side(int j)
                    {
                        int q = sign > 0 ? way.Edge + j : way.Edge - 1 - j;
                        return way.AlongZ ? (q, edge - 1, 0, 1) : (edge - 1, q, 1, 0);
                    }
                    bool Tracked(int j) => Side(j) is var (qx, qz, dx, dz) && g.TrackAt(qx, qz, dx, dz);
                    float Height(int j) => on + (step * j) is var p ? g.HeightAt(p.X, p.Y) : 0f;
                    int to = Enumerable.Range(0, Short + 1).FirstOrDefault(Tracked, -1);
                    if (to <= 0 || Enumerable.Range(0, to).Any(j => MathF.Abs(Height(j + 1) - Height(j)) > (SideSlope * GeneratedWorld.MeshMetres) + 0.1f))
                        continue;
                    for (int j = 0; j < to; j++)
                    {
                        var (qx, qz, dx, dz) = Side(j);
                        g.LayTrack(qx, qz, dx, dz);
                    }
                }
            }
        }
    }

    // The descents a section line could take, one for each place it crosses the breaks' middle.
    private static IEnumerable<Descent> Plan(GeneratedWorld.Grid g, bool alongZ, int edge)
    {
        const float Q = GeneratedWorld.MeshMetres;
        int border = (int)MathF.Round(g.BorderMetres / Q), n = g.Quads;
        float slope = g.Profile.Fields.TrackSlope, band = g.Profile.Breaks.BandMetres, floor = g.Profile.Breaks.FloorMetres;
        var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
        Vector2 At(int q) => low + ((alongZ ? new Vector2(edge, q) : new Vector2(q, edge)) * Q);
        // Whether a track may run from corner q to the next, as LayFields rules.
        bool Tracks(int q) => (alongZ ? new[] { (edge - 1, q), (edge, q) } : new[] { (q, edge - 1), (q, edge) })
            .All(s => g.SettleClear(s.Item1, s.Item2) && g.QuadSlope(s.Item1, s.Item2) <= slope);
        if (edge <= border + 2 || edge >= n - border - 2)
            yield break;
        for (int c = border; c < n - border; c++)
        {
            float off = g.BreaksOff(At(c));
            if (MathF.Sign(off) == MathF.Sign(g.BreaksOff(At(c + 1))) || MathF.Abs(off) > floor)
                continue;
            // Out to the last ground within the band no track may cross, then the approach.
            int first = c, last = c + 1;
            for (int q = c; q > border && MathF.Abs(g.BreaksOff(At(q))) < band; q--)
                first = Tracks(q - 1) ? first : q - 1;
            for (int q = c; q < n - border && MathF.Abs(g.BreaksOff(At(q))) < band; q++)
                last = Tracks(q) ? last : q + 1;
            int from = first - Approach, to = last + Approach;
            if (from <= border || to >= n - border)
                continue;
            var ground = Enumerable.Range(from, to - from + 1).Select(q => g.HeightAt(At(q).X, At(q).Y)).ToArray();
            bool Fixed(int k) => k == 0 || k == ground.Length - 1 || ByRiver(g, At(from + k));
            if (Level(ground, Enumerable.Range(0, ground.Length).Where(Fixed).ToList(), g.Profile.Breaks.CrossingGrade * Q) is not { } level)
                continue;
            while (from < first && MathF.Abs(level[0] - ground[0]) < Unmoved && MathF.Abs(level[1] - ground[1]) < Unmoved)
                (from, level, ground) = (from + 1, level[1..], ground[1..]);
            while (to > last && MathF.Abs(level[^1] - ground[^1]) < Unmoved && MathF.Abs(level[^2] - ground[^2]) < Unmoved)
                (to, level, ground) = (to - 1, level[..^1], ground[..^1]);
            var way = new Descent(alongZ, edge, from, low, level, level.Zip(ground, (y, h) => MathF.Abs(y - h)).ToArray());
            int wet = Enumerable.Range(0, 4 * (level.Length - 1)).Select(k => At(from).Lerp(At(to), k / (4f * (level.Length - 1)))).Count(p => g.Lines?.WaterAt(p.X, p.Y) != null);
            if (wet * Q / 4f <= WetMost && Enumerable.Range(0, level.Length).All(k => Open(g, At(from + k), way.Moved[k])))
                yield return way;
        }
    }

    private static bool ByRiver(GeneratedWorld.Grid g, Vector2 p) =>
        g.Lines?.River is { } river && g.Lines.NearestOn(river, p.X, p.Y) is { } near && near.Distance < (0.5f * near.Point.Width) + BedKeep;

    // The road's level at each corner, no steeper than `rise` metres a quad and the least off the ground anywhere. The `held`
    // corners keep the ground's. Null where they lie too far apart in height for the grade.
    private static float[]? Level(float[] ground, List<int> held, float rise)
    {
        var all = Enumerable.Range(0, ground.Length).ToList();
        if (held.Exists(a => held.Exists(b => MathF.Abs(ground[a] - ground[b]) > (rise * Math.Abs(a - b)) + 0.01f)))
            return null;
        // Halfway between the lowest road over the ground and the highest under it.
        return all.ConvertAll(q => 0.5f * (all.Max(k => ground[k] - (rise * Math.Abs(q - k))) + all.Min(k => ground[k] + (rise * Math.Abs(q - k)))))
            .Select((y, q) => MathF.Min(MathF.Max(y, held.Max(k => ground[k] - (rise * Math.Abs(q - k)))), held.Min(k => ground[k] + (rise * Math.Abs(q - k))))).ToArray();
    }

    // Whether a descent may pass a corner whose ground it moves `moved` metres: off pads, held ground, paving and the rail's bed.
    private static bool Open(GeneratedWorld.Grid g, Vector2 p, float moved)
    {
        float side = GeneratedWorld.MeshMetres + (moved / SideSlope);
        return !g.Pads.Any(a => new Vector2(a.Position.X, a.Position.Z).DistanceTo(p) < (1.3f * a.Radius) + side) && !g.HeldNear(p, side)
            && !g.PavedNear(p.X, p.Y, side) && !(g.Lines?.Rail?.Near(p.X, p.Y, side) ?? false);
    }

    /// <summary>One descent: its survey line, by whether it runs along z and its quad edge, and its first quad corner along it.
    /// Then its road's level at each corner from there on, and the metres that moves the ground.</summary>
    internal sealed record Descent(bool AlongZ, int Edge, int From, Vector2 Low, float[] Level, float[] Moved)
    {
        /// <summary>What it costs to build: the metres of earth it moves at each corner, and its length.</summary>
        internal float Work => Moved.Sum(m => m + QuadCost);

        /// <summary>The middle of its line.</summary>
        internal Vector2 Middle => 0.5f * (Corner(0) + Corner(Level.Length - 1));

        /// <summary>The box its grading reaches.</summary>
        internal Rect2 Reach => new Rect2(Corner(0), Vector2.Zero).Expand(Corner(Level.Length - 1)).Grow(GeneratedWorld.MeshMetres + (Moved.Max() / SideSlope));

        /// <summary>The world point of its corner <paramref name="k"/>.</summary>
        internal Vector2 Corner(int k) => Low + ((AlongZ ? new Vector2(Edge, From + k) : new Vector2(From + k, Edge)) * GeneratedWorld.MeshMetres);

        /// <summary>The graded height of a world point that stood at <paramref name="h"/>. It lies no higher than a cutting's side over
        /// the road, and no lower than a fill's under it.</summary>
        internal float Grade(Vector2 p, float h)
        {
            var off = (p - Corner(0)) / GeneratedWorld.MeshMetres;
            float along = AlongZ ? off.Y : off.X, t = Math.Clamp(along, 0f, Level.Length - 1.001f);
            int k = (int)t;
            float road = Mathf.Lerp(Level[k], Level[k + 1], t - k);
            float side = SideSlope * GeneratedWorld.MeshMetres * new Vector2(AlongZ ? off.X : off.Y, along - Math.Clamp(along, 0f, Level.Length - 1)).Length();
            return Math.Clamp(h, road - side, road + side);
        }
    }
}
