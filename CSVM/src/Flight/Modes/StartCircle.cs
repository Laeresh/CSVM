using System;
using Godot;

namespace CSVM.Flight.Modes;

/// <summary>One seat's place on a race's start circle. Its GO pose is a point and a look-at one unit
/// ahead. The count's walk turns about the centre.</summary>
public readonly record struct StartCirclePlace(Vector3 Pos, Vector3 LookAt, Vector3 Centre);

/// <summary>
/// A race's flying start (#606), a remake-only rule. The circle is level and tangent to the course's
/// start pose, with its centre to the left. The opening count walks every seat round it to its own
/// place at GO (<see cref="StartCount.WalkPose"/>). Seat 0 takes the start pose itself and the others
/// stand evenly spaced behind it, so the field is apart at GO. Every machine computes the same places
/// from the same start, seat and seat count.
/// </summary>
public static class StartCircle
{
    /// <summary>Remake-only rule: the circle's radius, metres. TUNE at the controls.</summary>
    public const float RadiusM = 300f;

    /// <summary>Remake-only rule: the least height above the ground under the circle, metres. A
    /// circle any lower is lifted whole.</summary>
    public const float ClearanceM = 60f;

    private const int GroundSamples = 16;

    /// <summary>Every seat's place round the circle tangent to the start at <paramref name="startPos"/>
    /// facing <paramref name="startLookAt"/>. <paramref name="groundAt"/> answers the ground's height
    /// under a point, or null.</summary>
    public static StartCirclePlace[] Places(Vector3 startPos, Vector3 startLookAt, int seats, Func<Vector3, float?>? groundAt = null)
    {
        var nose = startLookAt - startPos;
        var left = new Vector3(nose.X, 0f, nose.Z).Normalized().Rotated(Vector3.Up, Mathf.Pi / 2f);
        var centre = startPos + (left * RadiusM);
        var radial = startPos - centre;
        float lift = 0f;
        for (int k = 0; groundAt != null && k < GroundSamples; k++)
        {
            var at = centre + radial.Rotated(Vector3.Up, Mathf.Tau * k / GroundSamples);
            if (groundAt(at) is { } ground)
            {
                lift = Mathf.Max(lift, ground + ClearanceM - at.Y);
            }
        }

        var up = Vector3.Up * lift;
        var places = new StartCirclePlace[seats];
        for (int i = 0; i < seats; i++)
        {
            // Behind seat 0 along the left turn, which runs counter-clockwise seen from above.
            float angle = -Mathf.Tau * i / seats;
            var pos = (i == 0 ? startPos : centre + radial.Rotated(Vector3.Up, angle)) + up;
            places[i] = new StartCirclePlace(pos, pos + (i == 0 ? nose : nose.Rotated(Vector3.Up, angle)), centre + up);
        }

        return places;
    }
}
