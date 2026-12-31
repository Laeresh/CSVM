using System;
using System.Linq;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>A train's cars stand on the line (<see cref="Train.PoseOf"/>) across a curve, a grade and appalachia seed 1's rail.
/// A dead locomotive stops the train. Engine-free.</summary>
[Trait("Tier", "Quick")]
public class TrainTests
{
    // A car's rear end and length along its own +X, a loaded hopper's box.
    private const float X0 = -6.2f, Length = 12.4f;

    private readonly ITestOutputHelper _out;

    public TrainTests(ITestOutputHelper output) => _out = output;

    /// <summary>On a quarter circle of 200 m rising 2 %, each car's rear end stands on the crest. Its nose lies within the chord's
    /// shortfall of the crest, and its middle within the arc's sag.</summary>
    [Fact]
    public void CarsLieOnTheLineAcrossACurveAndAGrade()
    {
        const float radius = 200f, grade = 0.02f;
        var points = Enumerable.Range(0, 315).Select(i =>
        {
            float along = i, a = along / radius;
            return new GeneratedLines.LinePoint(new Vector2(radius * MathF.Sin(a), radius * (1f - MathF.Cos(a))), 100f + (grade * along), 8f,
                new Vector2(MathF.Cos(a), MathF.Sin(a)), along, 0f, false);
        }).ToList();
        var line = new GeneratedLines.Line(0, GeneratedLines.LineKind.River, points, -1, 0f);
        for (float back = 10f; back < 290f; back += 7.3f)
        {
            var pose = Train.PoseOf(line, back + Length, back, X0);
            AssertOn(line, pose * new Vector3(X0, 0f, 0f), back, 0.001f);
            AssertOn(line, pose * new Vector3(X0 + Length, 0f, 0f), back + Length, 0.01f);
            AssertOn(line, pose * new Vector3(X0 + (0.5f * Length), 0f, 0f), back + (0.5f * Length), 0.12f);
            Assert.True(pose.Basis.Y.Normalized().Y > 0.999f, $"a car at {back:0} m leans");
        }
    }

    /// <summary>Appalachia seed 1's rail crosses a built viaduct and a built tunnel. The coal train run over its whole line stands
    /// every car's ends on the crest.</summary>
    [Fact]
    public void TheTrainRunsSeedOnesWholeLine()
    {
        var rail = ParallelRidgesTests.SeedOne.Value.Lines!.Rail!;
        var line = rail.Line;
        float end = line.Points[^1].Along;
        _out.WriteLine($"line {end:0} m; viaducts {string.Join(", ", rail.Viaducts.Select(s => $"{s.From:0}-{s.To:0}{(s.Pieces != null ? " built" : "")}"))}; "
            + $"tunnels {string.Join(", ", rail.Tunnels.Select(s => $"{s.From:0}-{s.To:0}{(s.Pieces != null ? " built" : "")}"))}");
        Assert.Contains(rail.Viaducts, s => s.Pieces != null);
        Assert.Contains(rail.Tunnels, s => s.Pieces != null);

        float[] lengths = { 23.2f, 12.4f, 12.4f, 12.4f, 13f, 10f };
        float train = lengths.Sum() + (Train.Coupling * (lengths.Length - 1));
        for (float head = train; head <= end; head = Train.Advance(head, end, 20f))
        {
            float front = head;
            foreach (float length in lengths)
            {
                var pose = Train.PoseOf(line, front, front - length, -0.5f * length);
                AssertOn(line, pose * new Vector3(-0.5f * length, 0f, 0f), front - length, 0.001f);
                AssertOn(line, pose * new Vector3(0.5f * length, 0f, 0f), front, 0.05f);
                front -= length + Train.Coupling;
            }
            if (head == end)
                break;
        }
    }

    /// <summary>A dead locomotive couples no car, so the train runs no metre the next step; a dead car stops only those behind it.
    /// The head never runs past the route's end, either way along the line.</summary>
    [Fact]
    public void ADeadLocomotiveStopsTheTrain()
    {
        Assert.Equal(0, Train.Coupled(new[] { true, false, false }, 3));
        Assert.Equal(2, Train.Coupled(new[] { false, false, true, false }, 4));
        Assert.Equal(1, Train.Coupled(new[] { false, false, true, false }, 1));
        Assert.Equal(3, Train.Coupled(new[] { false, false, false }, 3));
        Assert.Equal(90f, Train.Advance(100f, 50f, 10f));
        Assert.Equal(50f, Train.Advance(55f, 50f, 10f));
        Assert.Equal(60f, Train.Advance(50f, 60f, 15f));
    }

    /// <summary>On the quarter circle each truck of a car turns to the track's tangent under it, the two to opposite sides. On a
    /// straight neither turns.</summary>
    [Fact]
    public void TrucksSwivelToTheTrackUnderThem()
    {
        const float radius = 200f;
        var line = Curve(radius);
        float back = 100f, front = back + Length;
        var pose = Train.PoseOf(line, front, back, X0);
        var yaws = new[] { X0 + 2.6f, X0 + Length - 2.6f }.Select(x =>
        {
            float along = back + (x - X0), yaw = Train.Swivel(line, pose, along, 1);
            var axis = pose.Basis * new Basis(Vector3.Up, yaw) * Vector3.Right;
            var t = GeneratedLines.At(line, along).At - GeneratedLines.At(line, along - 0.5f).At;
            float off = Mathf.RadToDeg(Mathf.Abs(new Vector2(axis.X, axis.Z).AngleTo(t)));
            Assert.True(off < 0.3f, $"the truck at {x:0.0} m stands {off:0.00} degrees off the track");
            return yaw;
        }).ToArray();
        Assert.True(yaws[0] * yaws[1] < 0f && MathF.Abs(yaws[0]) > 0.01f, $"the trucks turn {yaws[0]:0.000} and {yaws[1]:0.000} rad");
        var straight = Curve(1e7f);
        Assert.Equal(0f, Train.Swivel(straight, Train.PoseOf(straight, front, back, X0), back + 2f, 1), 3);
    }

    /// <summary>The locomotive's rods follow the crank. None moves at rest or a whole turn on. The coupling rod circles at the crank's
    /// radius, the crosshead slides only along its guide, and the main rod keeps its length.</summary>
    [Fact]
    public void TheRodsFollowTheCrank()
    {
        var (centre, head) = (new Vector2(4.45f, 0.7f), new Vector2(6.35f, 1.15f));
        foreach (float crank in new[] { 0f, MathF.PI / 2f })
        {
            var pin0 = centre + (Train.CrankRadius * new Vector2(MathF.Cos(crank), MathF.Sin(crank)));
            float length = pin0.DistanceTo(head);
            foreach (float turn in new[] { 0f, MathF.Tau })
            {
                var still = Train.Crank(centre, head, crank, turn);
                Assert.True(still.Rod.Length() < 1e-4f && MathF.Abs(still.Head) < 1e-4f && MathF.Abs(Mathf.AngleDifference(0f, still.Main)) < 1e-4f, $"at {turn:0.00} rad");
            }
            for (float turn = 0.1f; turn < MathF.Tau; turn += 0.37f)
            {
                var (rod, dx, main) = Train.Crank(centre, head, crank, turn);
                var pin = pin0 + rod;
                Assert.Equal(Train.CrankRadius, pin.DistanceTo(centre), 4);
                Assert.Equal(length, pin.DistanceTo(head + new Vector2(dx, 0f)), 4);
                var rest = pin0 - head;
                Assert.Equal((pin - head - new Vector2(dx, 0f)).Angle(), rest.Angle() + main, 4);
            }
        }
    }

    // A quarter circle of the given radius, flat, one point a metre.
    private static GeneratedLines.Line Curve(float radius) =>
        new(0, GeneratedLines.LineKind.River, Enumerable.Range(0, 315).Select(i =>
        {
            float a = i / radius;
            return new GeneratedLines.LinePoint(new Vector2(radius * MathF.Sin(a), radius * (1f - MathF.Cos(a))), 100f, 8f,
                new Vector2(MathF.Cos(a), MathF.Sin(a)), i, 0f, false);
        }).ToList(), -1, 0f);

    // The point stands on the crest over metres `along` of the line, within `tolerance` metres.
    private static void AssertOn(GeneratedLines.Line line, Vector3 point, float along, float tolerance)
    {
        var p = GeneratedLines.At(line, along);
        var want = new Vector3(p.At.X, p.Water + GeneratedTrack.CrestHeight, p.At.Y);
        Assert.True(point.DistanceTo(want) <= tolerance, $"at {along:0.0} m the car stands {point.DistanceTo(want):0.000} m off the crest");
    }
}
