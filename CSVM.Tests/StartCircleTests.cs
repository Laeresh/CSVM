using System;
using System.Linq;
using CSVM.Flight.Modes;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// A race's flying start (#606): every seat's place on the start circle, and the count's walk round
/// it on rails to that place at GO.
/// </summary>
public class StartCircleTests
{
    private const float Dt = 1f / 60f;
    private static readonly Vector3 Start = new(100f, 400f, -200f);
    private static readonly Vector3 StartLookAt = Start + new Vector3(0.6f, 0f, -0.8f);

    [Fact]
    public void Seat_zero_takes_the_start_and_the_field_stands_apart_round_the_circle()
    {
        var places = StartCircle.Places(Start, StartLookAt, 6);
        Assert.Equal(6, places.Length);
        Assert.Equal(Start, places[0].Pos);
        Assert.True(places[0].LookAt.IsEqualApprox(StartLookAt));
        float chord = 2f * StartCircle.RadiusM * Mathf.Sin(Mathf.Pi / 6f);
        foreach (var place in places)
        {
            var radial = place.Pos - place.Centre;
            Assert.Equal(StartCircle.RadiusM, radial.Length(), 2);
            Assert.Equal(Start.Y, place.Pos.Y, 3);
            // Nose along the circle, turning toward its centre's side.
            var nose = place.LookAt - place.Pos;
            Assert.Equal(0f, nose.Dot(radial), 2);
            Assert.True(Vector3.Up.Cross(radial).Dot(nose) > 0f, "the field turns left round the circle");
            Assert.True(places.Where(other => other != place).All(other => other.Pos.DistanceTo(place.Pos) > chord - 0.1f));
        }
    }

    [Fact]
    public void The_circle_lifts_whole_clear_of_the_ground_under_it()
    {
        Func<Vector3, float?> ridge = at => at.X < -300f ? Start.Y + 20f : null;
        var places = StartCircle.Places(Start, StartLookAt, 3, ridge);
        float lift = 20f + StartCircle.ClearanceM;
        Assert.All(places, place => Assert.Equal(Start.Y + lift, place.Pos.Y, 3));
        Assert.All(places, place => Assert.Equal(Start.Y + lift, place.Centre.Y, 3));
        Assert.Equal(Start.Y, StartCircle.Places(Start, StartLookAt, 3, _ => Start.Y - 500f)[0].Pos.Y, 3);
    }

    [Fact]
    public void The_walk_runs_round_the_circle_banked_and_ends_level_on_the_place_bit_for_bit()
    {
        const float speed = 60f;
        var place = StartCircle.Places(Start, StartLookAt, 4)[2];
        var attitude = Basis.LookingAt(place.LookAt - place.Pos, Vector3.Up);
        var count = new StartCount();
        count.Begin(StartCount.Opening(2f));
        var last = count.WalkPose(place.Pos, attitude, speed, place.Centre);
        bool banked = false;
        while (count.Running)
        {
            count.Advance(Dt);
            var (at, walk) = count.WalkPose(place.Pos, attitude, speed, place.Centre);
            if (!count.Running)
            {
                Assert.True(at == place.Pos && walk == attitude, "GO is the place exactly");
                break;
            }

            Assert.Equal(StartCircle.RadiusM, (at - place.Centre).Length(), 2);
            Assert.Equal(speed * Dt, at.DistanceTo(last.Position), 2);
            var nose = -walk.Z;
            Assert.True(nose.Dot((at - last.Position).Normalized()) > 0.999f, "nose along the walk");
            // Wings banked into the turn: the plane's up leans toward the centre.
            float lean = walk.Y.Dot((place.Centre - at).Normalized());
            Assert.True(lean > -1e-4f, "never banked away from the turn");
            banked |= lean > 0.4f;
            last = (at, walk);
        }

        Assert.True(banked, "the walk banks for its turn");
        Assert.True(last.Attitude.Y.Dot(Vector3.Up) > 0.999f, "level on the step before GO");
    }
}
