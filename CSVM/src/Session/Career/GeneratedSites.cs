using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A <see cref="SiteCatalogue"/> filled from a generated world's solved ground, the generated
/// counterpart of <see cref="CareerDirector.HarvestSites"/>. Its patrol routes are flight lanes joined from the
/// tiles' path pieces (<see cref="Join"/>), one per <see cref="RouteCells"/> window of the solved middle.
/// Each point flies <see cref="Clear"/> of its own ground. Its ground candidates are the lane points that stand on flat, non-rock
/// ground by the placer's own <see cref="GroundPlacer.Fits"/>.
/// It has no mission starts and no zeppelins, so no sortie is near a mooring.
/// </summary>
public static class GeneratedSites
{
    /// <summary>The side of the square window of tile cells one patrol route takes its lanes from.</summary>
    public const int RouteCells = 3;

    /// <summary>The cells between neighbouring route windows, so neighbouring routes share a cell row.</summary>
    public const int RouteStepCells = 2;

    /// <summary>The shortest lane network one route may fly, metres.</summary>
    public const float MinRouteMetres = 3000f;

    /// <summary>Metres a lane flies over the highest ground within <see cref="LaneLook"/> of each of its points.</summary>
    public const float LaneClearance = 150f;

    /// <summary>How far round a lane point the ground counts toward its height, metres: over half the longest leg the tool writes.</summary>
    public const float LaneLook = 160f;

    /// <summary>The steepest climb between lane points, rise per metre. A point is raised so the climb to the next starts early.</summary>
    public const float LaneGrade = 0.25f;

    /// <summary>How far a lane point wanders from its tile's path, metres, along x and z and in height.</summary>
    public const float LaneWander = 500f;

    /// <summary>The wander noise's widest lattice step, metres; two finer octaves join it.</summary>
    public const float WanderMetres = 3000f;

    /// <summary>The longest leg between lane points, metres: <see cref="Clear"/>'s look round a point bounds its legs' ground.</summary>
    public const float MaxLeg = 320f;

    /// <summary>The least distance between a route's leading points, metres (x, z): a patrol's first wave spawns on them in order.</summary>
    public const float LeadSpacing = 800f;

    /// <summary>The tile a strike pins: the flat base <c>desert_tiles.py</c> writes.</summary>
    public const string BaseTile = "base-flat";

    /// <summary>How far from a pinned base's middle its strike candidates stand, metres: inside the
    /// flat pad <c>desert_tiles.py</c> writes, about 650 m in radius.</summary>
    public const float BaseRadius = 600f;

    /// <summary>The generated desert's catalogue for <paramref name="seed"/>, over the same solve
    /// the world build lays, with <paramref name="contract"/>'s <see cref="PinsFor"/> and a sea along
    /// -z when <paramref name="coast"/>. Throws when no desert tile set fits, which the caller reports.</summary>
    public static SiteCatalogue Desert(int seed, Contract? contract = null, bool coast = false)
    {
        var tiles = SeamTiles.LoadDesert();
        return GeneratedWorld.Solve(tiles, seed, PinsFor(contract, tiles, coast), coast) is { } grid
            ? From(grid)
            : throw new InvalidOperationException("no desert tile set fits the generated world");
    }

    /// <summary>The tiles a generated world pins for <paramref name="contract"/>: a strike's flat
    /// base, turned and placed inside the repeated border by draws from the contract's seed. With
    /// <paramref name="coast"/> it stands landward of the coast cells. None for another job or a set without the base.
    /// The world build and the catalogue both solve with these.</summary>
    public static IReadOnlyList<TileSolver.Pin> PinsFor(Contract? contract, SeamTiles? tiles, bool coast = false)
    {
        int tile = tiles?.Tiles.Select(t => t.Name).ToList().IndexOf(BaseTile) ?? -1;
        if (contract?.Job != JobType.Strike || tile < 0)
        {
            return Array.Empty<TileSolver.Pin>();
        }
        var dice = CareerDice.For(contract.Seed, "generated base");
        int rotation = dice.Range(0, 0, 3);
        var (width, depth) = tiles!.SizeOf(tile, rotation);
        int border = GeneratedWorld.BorderCells, n = GeneratedWorld.ChunksPerSide;
        int low = coast ? border + GeneratedWorld.CoastCells : border;
        return new[] { new TileSolver.Pin(tile, rotation, dice.Range(1, border, n - border - width), dice.Range(2, low, n - border - depth)) };
    }

    /// <summary>The catalogue over <paramref name="grid"/>: lanes joined from its tiles' path pieces over its solved middle,
    /// inside the border strip the map edge repeats. A grid with a pinned base offers ground only on the base.</summary>
    public static SiteCatalogue From(GeneratedWorld.Grid grid, CareerTunes? tunes = null)
    {
        ArgumentNullException.ThrowIfNull(grid);
        float inner = grid.HalfExtent - grid.BorderMetres;
        var area = new Rect2(GeneratedWorld.Centre.X - inner, GeneratedWorld.Centre.Y - inner, 2f * inner, 2f * inner);
        float Wander(float x, float z, int channel) => LaneWander * Math.Clamp((grid.Noise(x, z, WanderMetres, channel) - 0.5f) / 0.15f, -1f, 1f);
        return Build(grid.Paths, new GridProbe(grid), grid.RockAt, area, tunes, grid.Pinned,
            p => new Vector3(Wander(p.X, p.Y, 4), Wander(p.X, p.Y, 5), Wander(p.X, p.Y, 6)));
    }

    /// <summary>The routes over <paramref name="area"/> (x, z) joined from <paramref name="paths"/>, and the route points
    /// <paramref name="ground"/> finds flat enough for the largest strike target and <paramref name="rock"/> calls no rock.
    /// With <paramref name="bases"/>, the ground candidates are instead points within <see cref="BaseRadius"/> of a base's middle.
    /// Each joined point moves by <paramref name="wander"/>'s (x, z) and lifts by its third value, never under its clearance.</summary>
    public static SiteCatalogue Build(IReadOnlyList<Vector2[]> paths, IGroundProbe ground, Func<float, float, bool> rock, Rect2 area, CareerTunes? tunes = null,
        IReadOnlyList<Rect2>? bases = null, Func<Vector2, Vector3>? wander = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(rock);
        tunes ??= CareerTunes.Default;
        var (points, links) = Join(paths);
        var lift = wander == null ? new float[points.Count] : Wander(points, links, wander);
        var nets = new List<AiNet>();
        float window = RouteCells * GeneratedWorld.ChunkMetres, step = RouteStepCells * GeneratedWorld.ChunkMetres;
        for (int bz = 0; (bz * step) + window <= area.Size.Y + 1f; bz++)
        {
            for (int bx = 0; (bx * step) + window <= area.Size.X + 1f; bx++)
            {
                var box = new Rect2(area.Position.X + (bx * step), area.Position.Y + (bz * step), window, window);
                if (Route(points, links, lift, box, ground) is { } route)
                {
                    nets.Add(new AiNet { Id = nets.Count, Name = $"gen_lane_{bx}_{bz}", Nodes = route.Nodes, Edges = route.Edges });
                }
            }
        }

        // A base's candidates ride a net of their own, one point per catalogue spacing cell, so none collapses.
        int lanes = nets.Count;
        bases ??= Array.Empty<Rect2>();
        const float spacing = SiteCatalogue.CandidateSpacing;
        foreach (var site in bases)
        {
            var middle = site.GetCenter();
            var at = new List<AiNetNode>();
            for (float z = (MathF.Floor((middle.Y - BaseRadius) / spacing) + 0.5f) * spacing; z <= middle.Y + BaseRadius; z += spacing)
            {
                for (float x = (MathF.Floor((middle.X - BaseRadius) / spacing) + 0.5f) * spacing; x <= middle.X + BaseRadius; x += spacing)
                {
                    if (new Vector2(x, z).DistanceTo(middle) <= BaseRadius)
                    {
                        at.Add(new AiNetNode(new Vector3(x, Clear(ground, x, z), z), Array.Empty<float>()));
                    }
                }
            }
            nets.Add(new AiNet { Id = nets.Count, Name = $"gen_base_{nets.Count - lanes}", Nodes = at, Edges = new List<(int, int)>() });
        }

        float footprint = MissionGenerator.TargetPrefabs.Max(p => GroundPlacer.Footprint(p, tunes));
        bool OnBase(GroundCandidate c) => bases.Count == 0 || bases.Any(b => new Vector2(c.X, c.Z).DistanceTo(b.GetCenter()) <= BaseRadius);
        return SiteCatalogue.Build(nets, Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>())
            .WithGround(c => OnBase(c) && !rock(c.X, c.Z) && GroundPlacer.Fits(c.X, c.Z, footprint, ground, tunes) != null);
    }

    /// <summary>The path pieces joined into one network, with a point per distinct position to half a metre.
    /// So two tiles' pieces meet at their shared port, and spokes sharing a tail share its points.</summary>
    public static (List<Vector2> Points, List<HashSet<int>> Links) Join(IEnumerable<Vector2[]> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var points = new List<Vector2>();
        var links = new List<HashSet<int>>();
        var ids = new Dictionary<(int, int), int>();
        foreach (var line in paths)
        {
            int last = -1;
            foreach (var p in line)
            {
                var key = ((int)MathF.Round(p.X * 2f), (int)MathF.Round(p.Y * 2f));
                if (!ids.TryGetValue(key, out int id))
                {
                    ids[key] = id = points.Count;
                    points.Add(p);
                    links.Add(new HashSet<int>());
                }
                if (last >= 0 && last != id)
                {
                    links[last].Add(id);
                    links[id].Add(last);
                }
                last = id;
            }
        }
        return (points, links);
    }

    /// <summary>The height a lane flies at over (x, z): <see cref="LaneClearance"/> over the highest ground, or sea level.
    /// The ground is read at the chunk mesh's 64 m vertices within <see cref="LaneLook"/> and one more, which bound any leg's ground.</summary>
    public static float Clear(IGroundProbe ground, float x, float z)
    {
        ArgumentNullException.ThrowIfNull(ground);
        const float vertex = GeneratedWorld.MeshMetres;
        float top = 0f;
        for (float vz = MathF.Floor((z - LaneLook) / vertex) * vertex; vz <= z + LaneLook + vertex; vz += vertex)
        {
            for (float vx = MathF.Floor((x - LaneLook) / vertex) * vertex; vx <= x + LaneLook + vertex; vx += vertex)
            {
                top = MathF.Max(top, ground.Sample(vx, vz)?.Height ?? 0f);
            }
        }
        return top + LaneClearance;
    }

    // Moves every point by the wander at its own position, so welded ports stay one point, and returns each point's
    // lift. A leg the move stretches past MaxLeg is split at its unmoved middle first, so Clear still bounds its ground.
    private static float[] Wander(List<Vector2> points, List<HashSet<int>> links, Func<Vector2, Vector3> wander)
    {
        var home = new List<Vector2>(points);
        Vector2 Moved(Vector2 p)
        {
            var w = wander(p);
            return p + new Vector2(w.X, w.Y);
        }

        var todo = new Stack<(int A, int B)>(Enumerable.Range(0, links.Count).SelectMany(a => links[a].Where(b => b > a).Select(b => (a, b))));
        while (todo.Count > 0)
        {
            var (a, b) = todo.Pop();
            if (Moved(home[a]).DistanceTo(Moved(home[b])) <= MaxLeg)
            {
                continue;
            }
            int m = home.Count;
            home.Add((home[a] + home[b]) / 2f);
            links.Add(new HashSet<int> { a, b });
            links[a].Remove(b);
            links[b].Remove(a);
            links[a].Add(m);
            links[b].Add(m);
            todo.Push((a, m));
            todo.Push((m, b));
        }

        points.Clear();
        points.AddRange(home.Select(Moved));
        return home.Select(p => wander(p).Z).ToArray();
    }

    // One route over a window: the longest connected part of the lanes inside it, its dead ends pruned when the loops
    // left are long enough. Its points run junctions first, nearest the middle first, then Spread pulls the leading ones apart.
    private static (List<AiNetNode> Nodes, List<(int A, int B)> Edges)? Route(List<Vector2> points, List<HashSet<int>> links, float[] lift, Rect2 box, IGroundProbe ground)
    {
        bool Inside(int i) => points[i].X > box.Position.X && points[i].X < box.End.X && points[i].Y > box.Position.Y && points[i].Y < box.End.Y;
        float Length(HashSet<int> set) => set.Sum(i => links[i].Where(n => n > i && set.Contains(n)).Sum(n => points[i].DistanceTo(points[n])));
        var seen = new HashSet<int>();
        HashSet<int>? best = null;
        float bestLength = 0f;
        for (int start = 0; start < points.Count; start++)
        {
            if (!Inside(start) || !seen.Add(start))
            {
                continue;
            }
            var part = new HashSet<int> { start };
            var todo = new Stack<int>(part);
            while (todo.Count > 0)
            {
                foreach (int n in links[todo.Pop()].Where(n => Inside(n) && seen.Add(n)))
                {
                    part.Add(n);
                    todo.Push(n);
                }
            }
            float length = Length(part);
            if (length > bestLength)
            {
                (best, bestLength) = (part, length);
            }
        }
        if (best == null || bestLength < MinRouteMetres)
        {
            return null;
        }

        var core = new HashSet<int>(best);
        while (core.FirstOrDefault(i => links[i].Count(core.Contains) < 2, -1) is int end and >= 0)
        {
            core.Remove(end);
        }
        var keep = Length(core) >= MinRouteMetres ? core : best;
        var middle = box.GetCenter();
        var order = Spread(keep.OrderBy(i => links[i].Count(keep.Contains) == 2 ? 1 : 0).ThenBy(i => points[i].DistanceSquaredTo(middle)).ToList(), points);
        var index = order.Select((p, k) => (p, k)).ToDictionary(e => e.p, e => e.k);
        var edges = order.SelectMany(i => links[i].Where(n => keep.Contains(n) && index[n] > index[i]).Select(n => (index[i], index[n]))).ToList();

        // Each point clears its own ground, plus its wander's lift when upward. Then it is raised so no climb to a
        // neighbour is steeper than LaneGrade.
        var height = order.Select(i => Clear(ground, points[i].X, points[i].Y) + MathF.Max(lift[i], 0f)).ToArray();
        for (bool raised = true; raised;)
        {
            raised = false;
            foreach (var (a, b) in edges)
            {
                float run = points[order[a]].DistanceTo(points[order[b]]) * LaneGrade;
                if (height[a] < height[b] - run - 0.01f || height[b] < height[a] - run - 0.01f)
                {
                    (height[a], height[b]) = (MathF.Max(height[a], height[b] - run), MathF.Max(height[b], height[a] - run));
                    raised = true;
                }
            }
        }
        return (order.Select((i, k) => new AiNetNode(new Vector3(points[i].X, height[k], points[i].Y), Array.Empty<float>())).ToList(), edges);
    }

    // The order reshuffled from the first start whose leading three lie LeadSpacing apart, else the start spreading them most.
    // Only the node order changes: the follower seats on the nearest node and walks the edges.
    private static List<int> Spread(List<int> order, List<Vector2> points)
    {
        const int wave = 3;
        float Apart(int start)
        {
            var lead = Spread(order, points, start, wave);
            return lead.SelectMany((a, k) => lead.Skip(k + 1).Select(b => points[a].DistanceTo(points[b]))).DefaultIfEmpty(0f).Min();
        }

        int start = order.FirstOrDefault(s => Apart(s) >= LeadSpacing, -1) is int first and >= 0 ? first : order.MaxBy(Apart);
        return Spread(order, points, start, order.Count);
    }

    // Count points of the order from start, each next the order's first at least LeadSpacing from every one before, else the farthest.
    private static List<int> Spread(List<int> order, List<Vector2> points, int start, int count)
    {
        var rest = new List<int>(order);
        var gap = order.ToDictionary(i => i, _ => float.MaxValue);
        var spread = new List<int>();
        for (int next = start; ; next = rest.FirstOrDefault(i => gap[i] >= LeadSpacing, -1) is int apart and >= 0 ? apart : rest.MaxBy(i => gap[i]))
        {
            spread.Add(next);
            rest.Remove(next);
            if (spread.Count == count || rest.Count == 0)
            {
                return spread;
            }
            foreach (int i in rest)
            {
                gap[i] = MathF.Min(gap[i], points[i].DistanceTo(points[next]));
            }
        }
    }

    // The solved grid as the placer reads ground: its sea quads are water, and a footprint meeting the
    // ground a tile object covers is occupied.
    private sealed class GridProbe : IGroundProbe
    {
        private readonly GeneratedWorld.Grid _grid;

        public GridProbe(GeneratedWorld.Grid grid)
        {
            _grid = grid;
        }

        public GroundSample? Sample(float x, float z) => new GroundSample(_grid.HeightAt(x, z), _grid.WaterAt(x, z));

        public bool Occupied(float x, float z, float radius) =>
            _grid.Objects.Any(o => new Vector2(o.Position.X - x, o.Position.Z - z).Length() < radius + o.Radius);
    }
}
