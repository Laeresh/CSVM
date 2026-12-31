using System;
using System.Linq;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;

namespace CSVM.Tests;

public class GeneratedRoadsTests
{
    private static readonly BiomeProfile.RoadTune Tune = new() { Width = 7f, TurnRadius = 25f, JunctionRadius = 8f, Keep = 0f, Sliver = 40f, Texture = "t" };

    [Fact]
    public void ASharpCornerRoundsOnTheTurnRadiusAndItsRibbonRunsWithoutASeam()
    {
        var net = new GeneratedRoads.Network();
        int a = net.Add(new Vector2(0f, 0f)), b = net.Add(new Vector2(200f, 0f)), c = net.Add(new Vector2(60f, 140f));
        net.Link(a, b);
        net.Link(b, c);
        var road = Assert.Single(GeneratedRoads.Plan(net, Tune));
        Assert.True(GeneratedRoads.MinRadius(road.Line) >= Tune.TurnRadius * 0.97f, $"turns on {GeneratedRoads.MinRadius(road.Line):0.0} m");
        Assert.Equal(new Vector2(0f, 0f), road.Line[0]);
        Assert.Equal(new Vector2(60f, 140f), road.Line[^1]);
        Seamless(road.Pieces(3.5f).ToArray());
    }

    [Fact]
    public void ATJunctionRunsThroughAndFlaresItsSpurOntoTheEdge()
    {
        var net = new GeneratedRoads.Network();
        int west = net.Add(new Vector2(-100f, 0f)), mid = net.Add(Vector2.Zero), east = net.Add(new Vector2(100f, 0f)), north = net.Add(new Vector2(0f, 100f));
        net.Link(west, mid);
        net.Link(mid, east);
        net.Link(mid, north);
        var roads = GeneratedRoads.Plan(net, Tune);
        Assert.Equal(2, roads.Count);
        var (through, spur) = (roads[0], roads[1]);
        Assert.Equal(new Vector2(-100f, 0f), through.Line[0]);
        Assert.Equal(new Vector2(100f, 0f), through.Line[^1]);
        Assert.Equal(Vector2.Zero, spur.Line[0]);
        Seamless(through.Pieces(3.5f).ToArray());
        Seamless(spur.Pieces(3.5f).ToArray());
        // The mouth is w + r wide on the through road's edge, the spur its own width from r metres past it.
        int edge = Array.FindLastIndex(spur.Line, p => p.Y <= 3.5f);
        Assert.Equal(3.5f + 8f, spur.Half[edge], 2);
        Assert.All(spur.Line.Select((p, i) => (p, i)).Where(s => s.p.Y >= 3.5f + 8f), s => Assert.Equal(3.5f, spur.Half[s.i], 3));
        Assert.True(spur.Half.Zip(spur.Half.Skip(1)).All(h => h.Second <= h.First + 1e-4f), "the flare narrows away from the junction");
    }

    [Fact]
    public void ASpurBendingAtItsMouthKeepsEveryFlarePieceConvex()
    {
        var net = new GeneratedRoads.Network();
        int west = net.Add(new Vector2(-100f, 0f), Vector2.Right), mid = net.Add(Vector2.Zero, Vector2.Right), east = net.Add(new Vector2(100f, 0f), Vector2.Right);
        int bend = net.Add(new Vector2(2f, 9f)), top = net.Add(new Vector2(60f, 120f));
        net.Link(west, mid);
        net.Link(mid, east);
        net.Link(mid, bend);
        net.Link(bend, top);
        var spur = GeneratedRoads.Plan(net, Tune)[1];
        Seamless(spur.Pieces(3.5f).ToArray());
    }

    [Fact]
    public void ALinkEndingOnAnEarlierRoadFlaresOntoItAndAFreeEndRoundsOff()
    {
        var lane = new GeneratedRoads.Road(new[] { new Vector2(-100f, 0f), new Vector2(100f, 0f) }, new[] { 0f, 200f }, new[] { 3.5f, 3.5f });
        var net = new GeneratedRoads.Network();
        net.Link(net.Add(new Vector2(10f, 120f)), net.Add(new Vector2(10f, 0f)));
        var spur = Assert.Single(GeneratedRoads.Plan(net, Tune, new[] { lane }));
        Assert.Equal(new Vector2(10f, 0f), spur.Line[^1]);
        Assert.Equal(3.5f + 8f, spur.Half[^1], 2);
        var round = spur.Rounded(true, false);
        Assert.Equal(spur.Line.Length + 4, round.Line.Length);
        Assert.InRange(round.Line[0].DistanceTo(spur.Line[0]), 3.4f, 3.5f);
        Assert.True(round.Half[0] < 1f, "the tip narrows to a sixth of the width");
        Seamless(round.Pieces(3.5f).ToArray());
    }

    [Fact]
    public void HeadedNodesEaseOntoALineWithinTheTurnRadius()
    {
        var from = new Vector2(0f, 0f);
        var at = new Vector2(0f, 20f);
        float l = Assert.NotNull(GeneratedRoads.Join(from, Vector2.Right, at, Vector2.Right, Tune.TurnRadius, 200f));
        var line = GeneratedRoads.Ease(from, Vector2.Right, at + (Vector2.Right * l), Vector2.Right);
        Assert.True(GeneratedRoads.MinRadius(line) >= Tune.TurnRadius);
        Assert.True(GeneratedRoads.MinRadius(GeneratedRoads.Ease(from, Vector2.Right, at + (Vector2.Right * (l - 8f)), Vector2.Right)) < Tune.TurnRadius, "the join is the shortest that holds");
    }

    // Each piece is convex and shares its end corners with the next, where both map to the same picture point.
    private static void Seamless(GeneratedRoads.Piece[] pieces)
    {
        Assert.NotEmpty(pieces);
        foreach (var p in pieces)
        {
            var c = p.Corners;
            for (int k = 0; k < 4; k++)
                Assert.True((c[(k + 1) % 4] - c[k]).Cross(c[(k + 2) % 4] - c[(k + 1) % 4]) > -1e-4f, "a piece is convex");
        }
        for (int i = 0; i + 1 < pieces.Length; i++)
        {
            var (a, b) = (pieces[i].Corners, pieces[i + 1].Corners);
            foreach (var (end, start) in new[] { (a[1], b[0]), (a[2], b[3]) })
            {
                Assert.True(end.DistanceTo(start) < 1e-3f, $"piece {i} meets the next at {end} and {start}");
                var (u0, v0) = pieces[i].Map(end);
                var (u1, v1) = pieces[i + 1].Map(start);
                Assert.Equal(u0, u1, 2);
                Assert.Equal(v0, v1, 2);
            }
        }
    }
}
