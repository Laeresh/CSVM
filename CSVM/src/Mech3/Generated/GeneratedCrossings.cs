using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// The rule for where a road may cross a rail is <see cref="Fits"/>, which every road planner asks. The survey grid's
/// tracks run on over an open rail by <see cref="Lay"/>. A track stops short of the rail's earthwork on both sides, and
/// a road of the profile's <c>roads</c> group joins the two ends. It keeps to the section line, turns to cross the rail
/// square, and turns back. Where no crossing is legal on the line it runs beside the rail to the nearest one.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedCrossings.cs.
/// </summary>
internal static class GeneratedCrossings
{
    // TUNE. Metres from the rail's middle a road by the rail runs: twice a road's width past the bed's shoulder. A road
    // turning onto a level crossing rounds clear of the bed.
    internal const float RailSide = 24f;

    // TUNE. The most a crossing's ground may stand off the formation, metres.
    private const float LevelHold = 1f;

    // The most a road's way may lean along the rail it crosses, as their directions' product: about 6 degrees off square.
    private const float SquareDot = 0.1f;

    // Metres along the rail and out from RailSide a road beside it takes to turn onto a crossing. The Plains' 25 m radius
    // needs it. Then the metres past the section line such a road starts, since the line may meet the rail at a slant.
    // Last the metres from the rail's middle it runs.
    private const float TurnLead = 40f, LineLead = 90f, Beside = RailSide + TurnLead;

    // TUNE. Metres between the nodes beside the rail, the farthest a crossing may lie from the section line along the rail,
    // and between the places tried.
    private const float NodeStep = 45f, Detour = 400f, TryStep = 8f;

    /// <summary>Whether a road <paramref name="half"/> metres a side may cross the rail square at metres <paramref name="along"/> it.
    /// It crosses off a siding, a bridge, a viaduct and a tunnel. From one <see cref="RailSide"/> to the other its ground
    /// lies on the formation's level, off water and every line's bed, and is <paramref name="open"/>.</summary>
    internal static bool Fits(GeneratedWorld.Grid g, GeneratedRail rail, float along, float half, Func<Vector2, bool> open)
    {
        if (Enumerable.Range(-6, 13).Any(d => rail.Unbuilt(along + (d * RailSide / 6f)))
            || rail.Sidings.Any(k => along > k.From - RailSide && along < k.To + RailSide)
            || rail.Bridges.Any(k => along > k.From - RailSide && along < k.To + RailSide))
            return false;
        var on = GeneratedLines.At(rail.Line, along);
        var n = Normal(on.Direction) * RailSide;
        return Walk(on.At + n, on.At - n, 4f, 0f, (_, _) => half, p => !(MathF.Abs(g.HeightAt(p.X, p.Y) - on.Water) > LevelHold
            || g.WaterAt(p.X, p.Y) || g.Lines!.OnLineBed(p.X, p.Y) || !open(p)));
    }

    /// <summary>Whether a planned road runs on <paramref name="open"/> ground, and square to the rail wherever it lies on the bed
    /// or shoulder. Its middle and edges are read every 4 m.</summary>
    internal static bool Runs(GeneratedWorld.Grid g, GeneratedRoads.Road road, Func<Vector2, bool> open)
    {
        for (int i = 0; i + 1 < road.Line.Length; i++)
        {
            var (p, q) = (road.Line[i], road.Line[i + 1]);
            float len = p.DistanceTo(q);
            if (len < 0.01f)
                continue;
            var dir = (q - p) / len;
            if (!Walk(p, q, MathF.Min(4f, len), 0.01f, (_, t) => Mathf.Lerp(road.Half[i], road.Half[i + 1], t),
                at => g.Lines?.Rail is { } rail && OnRail(rail, at) ? Square(rail, at, dir) : open(at)))
                return false;
        }
        return true;
    }

    /// <summary>Whether each point read from <paramref name="a"/> to <paramref name="b"/> passes <paramref name="open"/>. It reads
    /// every <paramref name="step"/> metres to <paramref name="slack"/> past b, on the middle line and half(d, t) either
    /// side. Here d is the metres along, t the share of the way, at most 1.</summary>
    internal static bool Walk(Vector2 a, Vector2 b, float step, float slack, Func<float, float, float> half, Func<Vector2, bool> open)
    {
        float len = a.DistanceTo(b);
        var n = (b - a).Orthogonal() / len;
        for (float d = 0f; d <= len + slack; d += step)
        {
            float t = MathF.Min(d / len, 1f);
            var (c, side) = (a.Lerp(b, t), n * half(d, t));
            if (!open(c) || !open(c + side) || !open(c - side))
                return false;
        }
        return true;
    }

    /// <summary>Whether a road climbs no steeper than <paramref name="slope"/>, read every 16 m or less.</summary>
    internal static bool Gentle(GeneratedWorld.Grid g, GeneratedRoads.Road road, float slope)
    {
        for (int i = 0; i + 1 < road.Line.Length; i++)
        {
            var (p, q) = (road.Line[i], road.Line[i + 1]);
            int steps = (int)MathF.Ceiling(p.DistanceTo(q) / 16f);
            var h = Enumerable.Range(0, steps + 1).Select(k => p.Lerp(q, (float)k / steps)).Select(c => g.HeightAt(c.X, c.Y)).ToArray();
            if (h.Zip(h.Skip(1)).Any(e => MathF.Abs(e.Second - e.First) > slope * p.DistanceTo(q) / steps))
                return false;
        }
        return true;
    }

    /// <summary>Whether a point lies on the rail's bed or within its shoulder of the middle.</summary>
    internal static bool OnRail(GeneratedRail rail, Vector2 p) => rail.OnBed(p.X, p.Y) || rail.Within(p.X, p.Y, rail.HalfWidth + GeneratedRail.Shoulder);

    /// <summary>The roads joining <paramref name="g"/>'s survey tracks over an open rail. Each joins a stretch of a survey line that the
    /// earthwork alone keeps from a track, with a track at both its ends. A stretch no road joins is left as it is. No
    /// stream is drawn on. Empty where the profile's roads have no width.</summary>
    internal static List<GeneratedRoads.Road> Lay(GeneratedWorld.Grid g)
    {
        var roads = new List<GeneratedRoads.Road>();
        if (g.Profile.Roads.Width <= 0f || g.Lines?.Rail is not { } rail)
            return roads;
        int n = g.Quads, border = (int)MathF.Round(g.BorderMetres / GeneratedWorld.MeshMetres);
        var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
        foreach (bool alongX in new[] { true, false })
        {
            foreach (var (edge, _) in (alongX ? g.SurveyX : g.SurveyZ).Where(l => l.Level > 0 && l.Edge > border && l.Edge < n - border))
            {
                bool Tracked(int q) => alongX ? g.TrackAt(edge - 1, q, 1, 0) : g.TrackAt(q, edge - 1, 0, 1);
                bool Held(int q) => alongX ? g.RailNear(edge - 1, q) || g.RailNear(edge, q) : g.RailNear(q, edge - 1) || g.RailNear(q, edge);
                Vector2 At(int q) => low + ((alongX ? new Vector2(edge, q) : new Vector2(q, edge)) * GeneratedWorld.MeshMetres);
                for (int q = border + 1; q < n - border; q++)
                {
                    if (Tracked(q) || !Tracked(q - 1))
                        continue;
                    int from = q;
                    while (q < n - border && !Tracked(q) && Held(q))
                        q++;
                    // A track's picture runs its x as z rises across a line along z, so such a line is walked from its high end.
                    if (q < n - border && Tracked(q) && (alongX ? Join(g, rail, At(q), At(from)) : Join(g, rail, At(from), At(q))) is { } road)
                        roads.Add(road);
                }
            }
        }
        return roads;
    }

    /// <summary>A joining road's ribbon, its picture <paramref name="half"/> metres a side. <see cref="GeneratedRoads.Road.Pieces"/>
    /// draws a road's last sample at twice its width. The other biomes' drawn roads hold that, so only these roads are put
    /// right.</summary>
    internal static IEnumerable<GeneratedRoads.Piece> Ribbon(GeneratedRoads.Road road, float half)
    {
        var pieces = road.Pieces(half).ToArray();
        pieces[^1] = pieces[^1] with { SideB = pieces[^1].SideB.Normalized() * pieces[^1].HalfB };
        return pieces;
    }

    // The road from track end a to track end b along their line, or null where none runs. Straight where the rail keeps clear or
    // is met square. Else over the legal crossing the least way off the line, and by its middle, so a rail beside the line
    // is crossed once. Where both ends lie on one side it passes the rail by without crossing.
    private static GeneratedRoads.Road? Join(GeneratedWorld.Grid g, GeneratedRail rail, Vector2 a, Vector2 b)
    {
        float half = 0.5f * g.Profile.Roads.Width, len = a.DistanceTo(b);
        var dir = (b - a) / len;
        bool Open(Vector2 p) => !(g.RockAt(p.X, p.Y) || g.PadAt(p.X, p.Y) || g.PavedNear(p.X, p.Y, half) || g.WaterAt(p.X, p.Y) || g.Lines!.OnLineBed(p.X, p.Y));
        GeneratedRoads.Road? Drawn(List<(Vector2 At, Vector2 Heading)> between) => Plan(g, a, b, between) is { } road && Runs(g, road, Open) && Gentle(g, road, g.Profile.Fields.TrackSlope) ? road : null;

        // The first and last places the line runs within RailSide of the rail.
        var near = Enumerable.Range(0, (int)(len / 4f) + 1).Select(k => a + (dir * 4f * k)).Select(p => rail.Nearest(p.X, p.Y, RailSide)).OfType<GeneratedLines.Nearby>().ToList();
        if (near.Count == 0)
            return Drawn(new());
        float from = near[0].Point.Along, to = near[^1].Point.Along, mid = 0.5f * (from + to), side = near[0].Side;
        List<(Vector2 At, Vector2 Heading)> Way(float turn, float beyond, params (Vector2 At, Vector2 Heading)[] middle) =>
            Nodes(rail, from, turn, side).Concat(middle).Concat(Nodes(rail, to, turn, beyond).Select(n => (n.At, -n.Heading)).Reverse()).ToList();
        if (side == near[^1].Side)
        {
            var on = GeneratedLines.At(rail.Line, mid);
            var past = Way(mid, side);
            return Drawn(past.Count > 0 ? past : new() { (on.At + (Normal(on.Direction) * side * Beside), on.Direction * (on.Direction.Dot(dir) < 0f ? -1f : 1f)) });
        }
        if (MathF.Abs(GeneratedLines.At(rail.Line, mid).Direction.Dot(dir)) < SquareDot && Fits(g, rail, mid, half, Open) && Drawn(new()) is { } straight)
            return straight;
        float Off(float along) => Math.Max(0f, Math.Max(Math.Min(from, to) - along, along - Math.Max(from, to)));
        int reach = (int)((Detour + (0.5f * MathF.Abs(to - from))) / TryStep);
        foreach (float along in Enumerable.Range(-reach, (2 * reach) + 1).Select(k => mid + (k * TryStep)).OrderBy(Off).ThenBy(c => MathF.Abs(c - mid)))
        {
            if (!Fits(g, rail, along, half, Open))
                continue;
            var on = GeneratedLines.At(rail.Line, along);
            var over = Normal(on.Direction) * -side;
            if (Drawn(Way(along, -side, (on.At - (over * RailSide), over), (on.At + (over * RailSide), over))) is { } road)
                return road;
        }
        return null;
    }

    // Nodes beside the rail on `side`, NodeStep or less apart, with their headings. They run from its metres `line`, where a
    // section line reaches it, to its metres `turn`. The first stands LineLead past the line, the last TurnLead short of
    // the turn.
    private static List<(Vector2 At, Vector2 Heading)> Nodes(GeneratedRail rail, float line, float turn, float side)
    {
        float way = MathF.Sign(turn - line), run = MathF.Abs(turn - line) - LineLead - TurnLead;
        if (run < 0f)
            return new();
        int steps = (int)MathF.Ceiling(run / NodeStep);
        return Enumerable.Range(0, steps + 1).Select(k => GeneratedLines.At(rail.Line, line + (way * (LineLead + (run * k / Math.Max(1, steps))))))
            .Select(on => (on.At + (Normal(on.Direction) * side * Beside), on.Direction * way)).ToList();
    }

    // The road from a to b through the nodes between, leaving their line and coming back onto it no tighter than the turn
    // radius. Null where the line leaves no room to. Its metres along are a track's at both ends, stretched to the whole
    // repeats nearest its length. So its picture runs on from the one track into the other.
    private static GeneratedRoads.Road? Plan(GeneratedWorld.Grid g, Vector2 a, Vector2 b, List<(Vector2 At, Vector2 Heading)> between)
    {
        var tune = g.Profile.Roads;
        var dir = (b - a).Normalized();
        Vector2? Meet(Vector2 from, Vector2 heading, Vector2 end, Vector2 way)
        {
            float most = (end - from).Dot(way);
            var foot = end - (way * most);
            return GeneratedRoads.Join(from, heading, foot, way, tune.TurnRadius, most) is { } metres ? foot + (way * metres) : null;
        }
        if (between.Count > 0)
        {
            if (Meet(between[0].At, -between[0].Heading, a, -dir) is not { } off || Meet(between[^1].At, between[^1].Heading, b, dir) is not { } back)
                return null;
            between = between.Prepend((off, dir)).Append((back, dir)).ToList();
        }
        var net = new GeneratedRoads.Network();
        int last = net.Add(a, dir);
        foreach (var (at, heading) in between.Append((b, dir)))
        {
            int next = net.Add(at, heading);
            net.Link(last, next);
            last = next;
        }
        var road = GeneratedRoads.Plan(net, tune)[0];
        const float Repeat = GeneratedWorld.TrackMetresPerRepeat;
        float start = MathF.Abs(dir.X) > 0.5f ? a.X : a.Y, straight = a.DistanceTo(b), length = road.Along[^1];
        float stretch = (dir.X + dir.Y) * (straight + (Repeat * MathF.Round((length - straight) / Repeat))) / length;
        return road with { Along = road.Along.Select(s => start + (s * stretch)).ToArray() };
    }

    private static bool Square(GeneratedRail rail, Vector2 at, Vector2 dir) => rail.Nearest(at.X, at.Y, 30f) is { } n && MathF.Abs(dir.Dot(n.Point.Direction)) < SquareDot;

    private static Vector2 Normal(Vector2 direction) => new(-direction.Y, direction.X);
}
