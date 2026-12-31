using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Generated;

/// <summary>
/// The dirt road from a harbour inland to its world's fort or ruin. A least-cost search over a lattice runs out from both
/// ends of the port's back street on dry open ground. It climbs and turns as a loaded truck can. A fort or ruin first
/// looks for ground this search <see cref="Reaches"/>. Once all of them stand, <see cref="Lay"/> draws the road to the
/// nearer one and evens the ground along it. Module entry: docs/architecture/Mech3.md on
/// src/Mech3/GeneratedPortRoad.cs.
/// </summary>
internal sealed class GeneratedPortRoad
{
    // The lattice, metres. Then the metres a road runs straight out of the yard and in to a front.
    private const float Cell = 32f, Straight = 64f;

    // TUNE. The most a road may cost: its metres, more on slopes. Then the slope the ground is evened to along the road, and
    // the steepest 16 m left of it.
    private const float Farthest = 9000f, Evened = 0.12f, Steepest = 0.2f;

    // TUNE. What a cell costs over its length: per unit of the ground's slope, and on the steepest climb. Then for each step
    // of the heading turned, and beside ground no road may take.
    private const float SlopeCost = 2f, ClimbCost = 1f, TurnCost = 0.3f, EdgeCost = 3f;

    // TUNE. Metres a road keeps off pins, pads' outposts and models. Then the most a round of evening cuts or fills. The
    // last two are the metres beside the road that move whole, over a mesh quad's diagonal, and where the rest fades out.
    private const float Keep = 12f, MostCut = 6f, CutWhole = 92f, CutFade = 230f;

    // The rounds of evening tried before a pitch counts as too steep.
    private const int CutPasses = 6;

    // The headings a step may turn, of the sixteen: 45 degrees at most, a radius over the lattice's cell.
    private const int MostTurn = 2;

    // TUNE. The steepest step of the search. The second is tried where no road over the first can be drawn.
    private static readonly float[] Grades = { 0.15f, 0.12f };

    // The rounds of smoothing tried on the lattice's way, the roundest first.
    private static readonly int[] Smoothings = { 12, 8, 5, 3, 2 };

    // The sixteen ways to step, by their angle.
    private static readonly (int X, int Z)[] Steps =
        { (1, 0), (2, 1), (1, 1), (1, 2), (0, 1), (-1, 2), (-1, 1), (-2, 1), (-1, 0), (-2, -1), (-1, -1), (-1, -2), (0, -1), (1, -2), (1, -1), (2, -1) };

    private readonly GeneratedWorld.Grid _g;
    private readonly SetPiece _port;
    private readonly Vector2 _low;
    private readonly int _n;

    // By cell and heading.
    private readonly float[] _cost;
    private readonly int[] _from;

    // Floods the lattice from both street ends as far as a road may go.
    private GeneratedPortRoad(GeneratedWorld.Grid g, SetPiece port, float grade)
    {
        (_g, _port) = (g, port);
        // Six kilometres past the block each way, about as far as a road over hills gets for Farthest.
        _n = (int)((port.Box.Size.X + (2f * 6000f)) / Cell);
        _low = port.Box.GetCenter() - (Vector2.One * 0.5f * _n * Cell);
        _cost = new float[_n * _n * Steps.Length];
        _from = new int[_cost.Length];
        Array.Fill(_cost, float.PositiveInfinity);
        Array.Fill(_from, -1);
        var height = new float[_n * _n];
        var read = new bool[_n * _n];
        var queue = new PriorityQueue<int, float>();
        foreach (var (end, way) in StreetEnds(port))
        {
            int at = (CellOf(end + (way * Straight)) * Steps.Length) + HeadingOf(way);
            _cost[at] = 0f;
            queue.Enqueue(at, 0f);
        }
        while (queue.TryDequeue(out int at, out float spent))
        {
            if (spent > _cost[at])
                continue;
            var (k, heading) = Math.DivRem(at, Steps.Length);
            int x = k % _n, z = k / _n;
            for (int turn = -MostTurn; turn <= MostTurn; turn++)
            {
                int way = (heading + turn + Steps.Length) % Steps.Length;
                var (dx, dz) = Steps[way];
                if (x + dx < 2 || z + dz < 2 || x + dx > _n - 3 || z + dz > _n - 3)
                    continue;
                int to = k + (dz * _n) + dx;
                float metres = Cell * MathF.Sqrt((dx * dx) + (dz * dz)), climb = MathF.Abs(Ground(to) - Ground(k)) / (grade * metres);
                // A long step passes between two cells, which it may not cut across.
                if (!(climb <= 1f) || (Math.Abs(dx * dz) == 2 && !float.IsFinite(Ground(k + (dz / 2 * _n) + (dx / 2)) + Ground(to - (dz / 2 * _n) - (dx / 2)))))
                    continue;
                var slope = new Vector2(Ground(to + 1) - Ground(to - 1), Ground(to + _n) - Ground(to - _n)) / (2f * Cell);
                float beside = slope.IsFinite() ? SlopeCost * slope.Length() : EdgeCost;
                float next = spent + (metres * (1f + beside + (ClimbCost * climb * climb))) + (Cell * TurnCost * Math.Abs(turn));
                int state = (to * Steps.Length) + way;
                if (next >= _cost[state] || next > Farthest)
                    continue;
                (_cost[state], _from[state]) = (next, at);
                queue.Enqueue(state, next);
            }
        }

        // The ground's height at a cell, NaN where no road may lie. Read once, and only where the search comes.
        float Ground(int k)
        {
            if (!read[k])
            {
                read[k] = true;
                var p = PointOf(k);
                height[k] = Open(p) ? _g.HeightAt(p.X, p.Y) : float.NaN;
            }
            return height[k];
        }
    }

    /// <summary>The search from <paramref name="g"/>'s harbour over the ground as it stands. Null in a world with none, or where the
    /// profile's roads have no width.</summary>
    internal static GeneratedPortRoad? From(GeneratedWorld.Grid g) => From(g, Grades[0]);

    /// <summary>The road to the nearer fort or ruin of <paramref name="g"/> a road reaches, its ground evened, or null where none is
    /// reached.</summary>
    internal static GeneratedRoads.Road? Lay(GeneratedWorld.Grid g)
    {
        var pieces = g.SetPieces.Where(s => s.Kind is SetPieceKind.Fort or SetPieceKind.Ruin).ToList();
        foreach (float grade in Grades.Where(_ => pieces.Count > 0))
        {
            if (From(g, grade) is not { } port)
                return null;
            foreach (var piece in pieces.Where(port.Reaches).OrderBy(s => port._cost[port.Arrival(s)]))
            {
                if (port.To(piece) is { } road)
                    return road;
            }
        }
        if (g.SetPieces.Any(s => s.Kind == SetPieceKind.Harbour))
            Log.Info("world", $"generated world: seed {g.Seed} has no road from its harbour");
        return null;
    }

    /// <summary>Whether the search comes to the ground before a piece's front, heading in.</summary>
    internal bool Reaches(SetPiece piece) =>
        new Rect2(_low, Vector2.One * _n * Cell).Grow(-2f * Cell).HasPoint(Front(piece, Straight)) && float.IsFinite(_cost[Arrival(piece)]);

    private static GeneratedPortRoad? From(GeneratedWorld.Grid g, float grade) =>
        g.Profile.Roads.Width > 0f && g.SetPieces.FirstOrDefault(s => s.Kind == SetPieceKind.Harbour) is { } port ? new GeneratedPortRoad(g, port, grade) : null;

    // Where the back street ends, each with the way out of the yard.
    private static IEnumerable<(Vector2 End, Vector2 Way)> StreetEnds(SetPiece port)
    {
        var (low, high) = SetPieceKit.BackStreetEnds;
        foreach (var (end, side) in new[] { (low, -1f), (high, 1f) })
            yield return (port.At(end.X, end.Y), port.At(end.X + side, end.Y) - port.At(end.X, end.Y));
    }

    // The point `off` metres before the middle of a piece's front, and the way in there.
    private static Vector2 Front(SetPiece piece, float off) => piece.At(0.5f * piece.Size.X, piece.Size.Y + off);

    private static Vector2 In(SetPiece piece) => Front(piece, 0f) - Front(piece, 1f);

    private static int HeadingOf(Vector2 way) => Enumerable.Range(0, Steps.Length).MaxBy(k => new Vector2(Steps[k].X, Steps[k].Z).Normalized().Dot(way));

    // The cheapest state before a piece's front that needs no sharper turn to head in than a step's.
    private int Arrival(SetPiece piece)
    {
        int k = CellOf(Front(piece, Straight)) * Steps.Length, heading = HeadingOf(In(piece));
        return Enumerable.Range(-MostTurn, (2 * MostTurn) + 1).Select(t => k + ((heading + t + Steps.Length) % Steps.Length)).MinBy(s => _cost[s]);
    }

    // The road over the lattice's way to a piece's front, rounded as far as the ground lets it.
    private GeneratedRoads.Road? To(SetPiece piece)
    {
        var way = new List<Vector2>();
        for (int s = Arrival(piece); s >= 0; s = _from[s])
            way.Add(PointOf(s / Steps.Length));
        way.Reverse();
        var (start, out_) = StreetEnds(_port).MinBy(e => (e.End + (e.Way * Straight)).DistanceTo(way[0]));
        way[0] = start + (out_ * Straight);
        way[^1] = Front(piece, Straight);
        way.Insert(0, start);
        way.Add(Front(piece, -8f));
        foreach (int rounds in Smoothings)
        {
            var line = way.ToArray();
            for (int r = 0; r < rounds; r++)
            {
                var last = line.ToArray();
                for (int i = 1; i + 1 < line.Length; i++)
                    line[i] = (0.5f * last[i]) + (0.25f * (last[i - 1] + last[i + 1]));
            }
            var net = new GeneratedRoads.Network();
            int at = net.Add(start, out_);
            // Every second point, or the lattice's steps would show in the headings.
            for (int i = 2; i + 2 < line.Length; i += 2)
            {
                int next = net.Add(line[i], (line[i + 1] - line[i - 1]).Normalized());
                net.Link(at, next);
                at = next;
            }
            net.Link(at, net.Add(line[^1], In(piece)));
            var road = GeneratedRoads.Plan(net, _g.Profile.Roads)[0];
            // The street's own last bays stand at the road's start, and the piece's at its end.
            if (GeneratedRoads.MinRadius(road.Line) >= _g.Profile.Roads.TurnRadius
                && GeneratedCrossings.Runs(_g, road, p => p.DistanceTo(start) < Straight || piece.Box.Grow(Keep).HasPoint(p) || Open(p)) && Even(road))
                return road.Rounded(false, true);
        }
        return null;
    }

    // Cuts the ground's humps along a road and fills its dips. The strip is broad, so the hillside keeps its fall across the
    // road. False, and nothing moved, where that takes too much or a pitch stays too steep.
    private bool Even(GeneratedRoads.Road road)
    {
        var on = new List<(Vector2 At, float Along)>();
        for (int i = 0; i + 1 < road.Line.Length; i++)
        {
            int parts = (int)MathF.Ceiling(road.Line[i].DistanceTo(road.Line[i + 1]) / 16f);
            for (int k = 0; k < parts; k++)
                on.Add((road.Line[i].Lerp(road.Line[i + 1], (float)k / parts), Mathf.Lerp(road.Along[i], road.Along[i + 1], (float)k / parts)));
        }
        var saved = _g.SaveHeights();
        var box = on.Aggregate(new Rect2(on[0].At, Vector2.Zero), (r, p) => r.Expand(p.At)).Grow(CutFade);
        // The mesh's corners take only a part of what the line asks, so what is left is asked again.
        for (int pass = 0; pass < CutPasses; pass++)
        {
            var height = on.ConvertAll(p => _g.HeightAt(p.At.X, p.At.Y));
            // Midway between the lowest line over the ground and the highest under it that climb no steeper: the least earth moved.
            var cut = Enumerable.Range(0, on.Count).Select(k => (0.5f * (Enumerable.Range(0, on.Count).Max(q => height[q] - (Evened * MathF.Abs(on[q].Along - on[k].Along)))
                + Enumerable.Range(0, on.Count).Min(q => height[q] + (Evened * MathF.Abs(on[q].Along - on[k].Along))))) - height[k]).ToArray();
            if (cut.Any(c => MathF.Abs(c) > MostCut))
                break;
            _g.Reshape(box, (x, z, h) =>
            {
                var p = new Vector2(x, z);
                int near = Enumerable.Range(0, on.Count).MinBy(k => on[k].At.DistanceSquaredTo(p));
                float share = 1f - Mathf.SmoothStep(CutWhole, CutFade, on[near].At.DistanceTo(p));
                // What stands there was set on the ground as it was, on any mesh quad this sample is a corner of.
                return share <= 0f || h < _g.Profile.BeachTop || !_g.StandsClear(x, z, CutWhole) || _g.Pads.Any(pad => new Vector2(pad.Position.X - x, pad.Position.Z - z).Length() < (1.15f * pad.Radius) + CutWhole)
                    || _g.SetPieces.Any(s => s != _port && s.Box.Grow(GeneratedWorld.MeshMetres).HasPoint(p)) || (_g.Lines?.Near(x, z, CutWhole) ?? false)
                    ? h : h + (share * cut[near]);
            });
            if (GeneratedCrossings.Gentle(_g, road, Steepest))
                return true;
        }
        _g.RestoreHeights(saved);
        return false;
    }

    // Whether a road may lie on a world point. The port's own block is held ground, low and beside the sea, so only the sea,
    // rock and what stands there bar it.
    private bool Open(Vector2 p)
    {
        float inner = _g.HalfExtent - _g.BorderMetres - Cell;
        if (MathF.Abs(p.X - _g.Centre.X) > inner || MathF.Abs(p.Y - _g.Centre.Y) > inner || _g.PadAt(p.X, p.Y))
            return false;
        if (_port.Box.Grow(Keep).HasPoint(p))
            return !_g.WaterAt(p.X, p.Y) && !_g.RockAt(p.X, p.Y) && _g.StandsClear(p.X, p.Y, Keep);
        return _g.OpenAt(p.X, p.Y, Keep) && !(_g.Lines?.Near(p.X, p.Y, 0f) ?? false) && !_g.Taken.Near(p, Keep) && !_g.Taken.Survey.Holds(p, 0f);
    }

    private int CellOf(Vector2 p) => ((int)MathF.Round((p.Y - _low.Y) / Cell) * _n) + (int)MathF.Round((p.X - _low.X) / Cell);

    private Vector2 PointOf(int k) => _low + (new Vector2(k % _n, k / _n) * Cell);
}
