using System;
using System.Linq;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The section tracks' ways down through the Plains' breaks (<see cref="GeneratedDescents"/>), on seeds 1 to 24.
/// Engine-free.</summary>
[Trait("Tier", "Quick")]
public class GeneratedDescentsTests
{
    private const float Q = GeneratedWorld.MeshMetres;

    /// <summary>Every world with breaks has at least two and none without. Each carries a track from end to end, no steeper than
    /// the profile's grade, with its cuttings' and fills' sides gentle enough for the mesh. None meets another's earthwork.</summary>
    [Fact]
    public void ATrackGoesDownThroughTheBreaksAndUpAgain()
    {
        foreach (var g in GeneratedTownRoadsTests.Worlds.Value)
            AssertWays(g);
    }

    /// <summary>A descent crosses the river rather than run down it, and leaves its bed at its level, so the water still covers it.</summary>
    [Fact]
    public void ADescentFordsTheRiverOnItsBed()
    {
        foreach (var g in GeneratedTownRoadsTests.Worlds.Value)
            AssertFords(g);
    }

    /// <summary>A survey track that meets a descent's cutting or fill runs on to its road where the ground lets it.</summary>
    [Fact]
    public void ACrossingTrackRunsOnToTheDescent()
    {
        int met = 0, shy = 0;
        foreach (var g in GeneratedTownRoadsTests.Worlds.Value)
        {
            foreach (var way in g.Descents)
            {
                foreach (var (edge, _) in (way.AlongZ ? g.SurveyZ : g.SurveyX).Where(l => l.Level > 0 && l.Edge > way.From && l.Edge < way.From + way.Level.Length - 1))
                {
                    bool Tracked(int off) => way.AlongZ ? g.TrackAt(way.Edge + off, edge, 0, -1) : g.TrackAt(edge, way.Edge + off, -1, 0);
                    foreach (var outward in new[] { Enumerable.Range(0, 7), Enumerable.Range(1, 7).Select(k => -k) })
                    {
                        met += Tracked(outward.First()) ? 1 : 0;
                        shy += !Tracked(outward.First()) && outward.Any(Tracked) ? 1 : 0;
                    }
                }
            }
        }
        Assert.True(met >= 30 && shy <= met / 8, $"{met} tracks meet a descent, {shy} stop short");
    }

    internal static void AssertWays(GeneratedWorld.Grid g)
    {
        Assert.True(g.BreaksDepth > 0f ? g.Descents.Count >= 2 : g.Descents.Count == 0, $"seed {g.Seed}: {g.Descents.Count} descents");
        foreach (var way in g.Descents)
        {
            var side = (way.AlongZ ? Vector2.Right : Vector2.Down) * Q;
            for (int k = 0; k < way.Level.Length; k++)
            {
                var at = way.Corner(k);
                Assert.True(MathF.Abs(g.HeightAt(at.X, at.Y) - way.Level[k]) < 0.01f, $"seed {g.Seed}: the ground at {at} lies off its road");
                foreach (var p in new[] { at - side, at + side })
                    Assert.True(MathF.Abs(g.HeightAt(p.X, p.Y) - way.Level[k]) < 0.251f * Q, $"seed {g.Seed}: a wall by the road at {at}");
                if (k + 1 == way.Level.Length)
                    continue;
                Assert.True(MathF.Abs(way.Level[k + 1] - way.Level[k]) <= (g.Profile.Breaks.CrossingGrade * Q) + 0.01f, $"seed {g.Seed}: too steep at {at}");
                int q = way.From + k;
                Assert.True(way.AlongZ ? g.TrackAt(way.Edge, q, -1, 0) : g.TrackAt(q, way.Edge, 0, -1), $"seed {g.Seed}: no track at {at}");
            }
            Assert.All(g.Descents.Where(o => o != way), o => Assert.False(o.Reach.Intersects(way.Reach)));
        }
    }

    internal static void AssertFords(GeneratedWorld.Grid g)
    {
        foreach (var way in g.Descents)
        {
            var (a, b) = (way.Corner(0), way.Corner(way.Level.Length - 1));
            int steps = (int)(a.DistanceTo(b) / 4f);
            var wet = Enumerable.Range(0, steps).Select(k => a.MoveToward(b, 4f * k)).Where(p => g.Lines!.WaterAt(p.X, p.Y) != null).ToList();
            Assert.InRange(wet.Count * 4f, 40f, 220f);
            foreach (var p in wet)
            {
                float deep = g.Lines!.WaterAt(p.X, p.Y)!.Value - g.HeightAt(p.X, p.Y);
                Assert.True(MathF.Abs(deep - g.Profile.Lines.Depth) < 0.3f, $"seed {g.Seed}: the ford at {p} lies {deep} m under the water");
            }
        }
    }
}
