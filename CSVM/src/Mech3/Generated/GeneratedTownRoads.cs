using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// The gravel road between a survey grid's towns: which of its tracks, and of the roads that carry them over the rail,
/// are it. It is the cheapest tree over them that joins the towns, a turn and a rail crossing costing extra. It draws on no stream, and lays no way a track does not already run.
/// In a town, <see cref="Streets"/> lays side streets along the rows of houses that stand off its two tracks.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/Generated/GeneratedTownRoads.cs.
/// </summary>
internal static class GeneratedTownRoads
{
    // A building whose door lies this near a track's middle stands on it, as the stores and the elevators do.
    internal const float DoorReach = 10f;

    // TUNE. What a turn and a crossing of the rail cost a way, in metres of road.
    private const float TurnCost = 800f, CrossCost = 1600f;

    // TUNE. Metres of front yard between a door and its side street, and how far past a row's end the street may turn.
    private const float FrontYard = 3f, Detour = 60f;

    // Metres a side street keeps off a building, and runs on over the paint it joins.
    private const float WallKeep = 0.5f, Lap = 0.8f;

    // Metres from a town's crossing its junction's gravel is still whole, where a street's own begins.
    private const float Mouth = 8f;

    // A side street's corner, tighter than a country road's.
    private static readonly BiomeProfile.RoadTune Turns = new() { Width = 0f, TurnRadius = 12f, JunctionRadius = 0f, Keep = 0f, Sliver = 0f, Texture = string.Empty };

    /// <summary>The town road's ways on <paramref name="g"/>: quad sides, each by its low corner and whether it runs along z,
    /// and <see cref="GeneratedWorld.Grid.Roads"/> by index. A town no track joins to another has none.</summary>
    internal static (HashSet<(int Ex, int Ez, bool AlongZ)> Sides, HashSet<int> Roads) Lay(GeneratedWorld.Grid g)
    {
        var sides = new HashSet<(int, int, bool)>();
        var over = new HashSet<int>();
        int w = g.Quads + 1;
        var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
        int Corner(Vector2 p) => ((int)MathF.Round((p.Y - low.Y) / GeneratedWorld.MeshMetres) * w) + (int)MathF.Round((p.X - low.X) / GeneratedWorld.MeshMetres);
        var roads = new Dictionary<int, List<(int To, int Road)>>();
        for (int i = 0; i < g.Roads.Count; i++)
        {
            int a = Corner(g.Roads[i].Line[0]), b = Corner(g.Roads[i].Line[^1]);
            foreach (var (from, to) in new[] { (a, b), (b, a) })
                (roads.TryGetValue(from, out var at) ? at : roads[from] = new()).Add((to, i));
        }

        // The ways out of a corner: where each leads, whether it runs along z, its cost, and its road or -1 for a track.
        IEnumerable<(int To, bool AlongZ, float Cost, int Road)> Ways(int c)
        {
            int ex = c % w, ez = c / w;
            if (g.TrackAt(ex, ez - 1, 0, 1))
                yield return (c + 1, false, GeneratedWorld.MeshMetres, -1);
            if (g.TrackAt(ex - 1, ez - 1, 0, 1))
                yield return (c - 1, false, GeneratedWorld.MeshMetres, -1);
            if (g.TrackAt(ex - 1, ez, 1, 0))
                yield return (c + w, true, GeneratedWorld.MeshMetres, -1);
            if (g.TrackAt(ex - 1, ez - 1, 1, 0))
                yield return (c - w, true, GeneratedWorld.MeshMetres, -1);
            foreach (var (to, road) in roads.GetValueOrDefault(c) ?? new())
                yield return (to, to % w == ex, g.Roads[road].Line.Zip(g.Roads[road].Line.Skip(1), (p, q) => p.DistanceTo(q)).Sum() + CrossCost, road);
        }

        var towns = g.Settlements.Where(s => s.IsTown).Select(s => Corner(s.Centre)).ToList();
        while (towns.Count > 1)
        {
            var joined = new HashSet<int> { towns[0] };
            towns.RemoveAt(0);
            while (Nearest(joined, towns, Ways) is { } way)
            {
                foreach (var (from, to, alongZ, road) in way)
                {
                    joined.Add(from);
                    joined.Add(to);
                    if (road >= 0)
                        over.Add(road);
                    else
                        sides.Add((Math.Min(from, to) % w, Math.Min(from, to) / w, alongZ));
                }
                towns.RemoveAll(joined.Contains);
            }
        }
        return (sides, over);
    }

    /// <summary>The side streets of <paramref name="g"/>'s survey towns, one along each row of buildings whose doors open on no
    /// track. They are dirt, or gravel in a town the town road reaches. There gravel also runs along each of the town's
    /// dirt tracks as far as a door or a side street stands on it.</summary>
    internal static List<GeneratedRoads.Road> Streets(GeneratedWorld.Grid g)
    {
        var streets = new List<GeneratedRoads.Road>();
        if (g.Profile.Roads.Width <= 0f)
            return streets;
        foreach (var town in g.Settlements.Where(s => s.IsTown))
        {
            var buildings = g.Objects.Where(o => GeneratedModels.FootingOf(o.Name) != null && town.Area.HasPoint(new Vector2(o.Position.X, o.Position.Z))).ToList();
            var walls = buildings.ConvertAll(GeneratedFences.Footprint);
            var (qx, qz) = GeneratedMap.QuadOf(g, town.Centre.X + 1f, town.Centre.Y + 1f);
            bool gravel = g.TownCorner(qx, qz, false, false);
            float half = gravel ? GeneratedWorld.TownStreetHalf : 0.5f * g.Profile.Roads.Width;
            int first = streets.Count;
            foreach (var row in buildings.Where(b => !GeneratedSettlements.TrackNear(g, Door(b), DoorReach))
                .GroupBy(b => (Facing: Facing(b), Depth: MathF.Round(new Vector2(b.Position.X, b.Position.Z).Dot(Facing(b))))))
            {
                streets.AddRange(Street(g, town.Centre, row.Key.Facing, row.Select(Door).ToList(), walls, half));
            }
            if (!gravel)
                continue;
            var onto = buildings.Select(Door).Concat(streets.Skip(first).SelectMany(s => new[] { s.Line[0], s.Line[^1] })).Select(p => p - town.Centre).ToList();
            foreach (var arm in new[] { Vector2.Right, Vector2.Left, Vector2.Down, Vector2.Up })
            {
                float far = onto.Where(p => MathF.Abs(p.Cross(arm)) < DoorReach).Select(p => p.Dot(arm)).DefaultIfEmpty(0f).Max();
                // Before the side streets, whose mouths draw over it.
                if (far > Mouth && Edge(g, town.Centre + (arm * far), arm.Orthogonal()) == GeneratedWorld.TrackHalf - Lap)
                    streets.Insert(first, Way(half, town.Centre + (arm * Mouth), town.Centre + (arm * (far + half))).Rounded(false, true));
            }
        }
        return streets;
    }

    /// <summary>The middle of a building's front, which its local +Z faces.</summary>
    internal static Vector2 Door(GeneratedWorld.PlacedObject o) =>
        new Vector2(o.Position.X, o.Position.Z) + (Facing(o) * GeneratedModels.FootingOf(o.Name)!.Z1);

    // The way a building's front faces, a grid axis.
    private static Vector2 Facing(GeneratedWorld.PlacedObject o)
    {
        float h = Mathf.DegToRad(o.Heading);
        return new Vector2(-MathF.Sin(h), MathF.Cos(h)).Round();
    }

    // The street past a row's doors, joined to a track through the town's centre by the shortest way clear of every wall. It
    // runs on along the row to the cross street, or turns to the street the row faces. Empty where neither is clear. Places
    // are metres along the row, and toward the street it faces, from the centre.
    private static List<GeneratedRoads.Road> Street(GeneratedWorld.Grid g, Vector2 centre, Vector2 facing, List<Vector2> doors, List<Rect2> walls, float half)
    {
        var along = facing.Orthogonal();
        Vector2 At(float a, float b) => centre + (along * a) + (facing * b);
        float line = doors.Max(d => (d - centre).Dot(facing)) + FrontYard + half, from = doors.Min(d => (d - centre).Dot(along)), to = doors.Max(d => (d - centre).Dot(along));
        var ways = new List<List<GeneratedRoads.Road>>();
        if (from * to > 0f && Edge(g, At(0f, line), along) is { } cross)
            ways.Add(new() { Way(half, At(MathF.Sign(to) * cross, line), At(to > 0f ? to : from, line)).Rounded(false, true) });
        for (float a = from - Detour; a <= to + Detour; a += 2f)
        {
            if (Edge(g, At(a, 0f), facing) is not { } edge)
                continue;
            float side = MathF.Sign(line);
            ways.Add(a >= from && a <= to
                ? new() { Way(half, At(from, line), At(to, line)).Rounded(true, true), Way(half, At(a, side * edge), At(a, line - (side * (half - Lap)))) }
                : new() { Way(half, At(a, side * edge), At(a, line), At(a > to ? from : to, line)).Rounded(false, true) });
        }
        bool Clear(GeneratedRoads.Road road) => !Points(road).Any(p => walls.Exists(w => w.Grow(half + WallKeep).HasPoint(p)));
        return ways.Where(w => w.TrueForAll(Clear)).MinBy(w => w.Sum(r => r.Along[^1] - r.Along[0])) ?? new();
    }

    // Metres from the middle of a track at a place on it a street across it starts, lapping its paint. Null where no track
    // runs there. Only gravel's paint reaches a metre past a track's.
    private static float? Edge(GeneratedWorld.Grid g, Vector2 p, Vector2 across) => !GeneratedSettlements.TrackNear(g, p, 0.1f) ? null
        : (GeneratedSettlements.TrackNear(g, p + across, 0.5f) ? GeneratedWorld.TownStreetHalf : GeneratedWorld.TrackHalf) - Lap;

    // A road of an even half width through two or three points, rounded at the middle one.
    private static GeneratedRoads.Road Way(float half, params Vector2[] through)
    {
        var net = new GeneratedRoads.Network();
        foreach (var p in through)
            net.Add(p);
        for (int k = 1; k < through.Length; k++)
            net.Link(k - 1, k);
        var road = GeneratedRoads.Plan(net, Turns)[0];
        return road with { Half = road.Half.Select(_ => half).ToArray() };
    }

    // A road's centreline every metre.
    private static IEnumerable<Vector2> Points(GeneratedRoads.Road road) => road.Line.Zip(road.Line.Skip(1))
        .SelectMany(s => Enumerable.Range(0, (int)s.First.DistanceTo(s.Second) + 2).Select(k => s.First.MoveToward(s.Second, k)));

    // The cheapest way from any joined corner to any of the towns, its steps from the town back, or null where none leads.
    // A state is a corner and the axis it was reached along, since a turn costs. Equal costs settle by the state's index.
    private static List<(int From, int To, bool AlongZ, int Road)>? Nearest(HashSet<int> joined, List<int> towns, Func<int, IEnumerable<(int To, bool AlongZ, float Cost, int Road)>> ways)
    {
        var best = new Dictionary<int, float>();
        var by = new Dictionary<int, (int State, int Road)>();
        var queue = new PriorityQueue<int, (float, int)>();
        foreach (int c in joined)
        {
            foreach (int s in new[] { c * 2, (c * 2) + 1 })
            {
                best[s] = 0f;
                queue.Enqueue(s, (0f, s));
            }
        }
        while (queue.TryDequeue(out int state, out var cost))
        {
            if (cost.Item1 > best[state])
                continue;
            if (towns.Contains(state / 2))
            {
                var steps = new List<(int, int, bool, int)>();
                for (; by.TryGetValue(state, out var last); state = last.State)
                    steps.Add((last.State / 2, state / 2, state % 2 == 1, last.Road));
                return steps;
            }
            foreach (var (to, alongZ, metres, road) in ways(state / 2))
            {
                int next = (to * 2) + (alongZ ? 1 : 0);
                float total = cost.Item1 + metres + (alongZ == (state % 2 == 1) ? 0f : TurnCost);
                if (total < best.GetValueOrDefault(next, float.PositiveInfinity))
                {
                    best[next] = total;
                    by[next] = (state, road);
                    queue.Enqueue(next, (total, next));
                }
            }
        }
        return null;
    }
}
