using System;
using System.Linq;
using CSVM.Mech3;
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

    // The point stands on the crest over metres `along` of the line, within `tolerance` metres.
    private static void AssertOn(GeneratedLines.Line line, Vector3 point, float along, float tolerance)
    {
        var p = GeneratedLines.At(line, along);
        var want = new Vector3(p.At.X, p.Water + GeneratedTrack.CrestHeight, p.At.Y);
        Assert.True(point.DistanceTo(want) <= tolerance, $"at {along:0.0} m the car stands {point.DistanceTo(want):0.000} m off the crest");
    }
}
