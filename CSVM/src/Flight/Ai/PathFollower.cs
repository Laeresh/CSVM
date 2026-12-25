using System.Collections.Generic;
using Godot;

namespace CSVM.Flight.Ai;

/// <summary>
/// The engine's SECOND movement law: a placed vehicle driven along an authored waypoint path
/// instead of through <see cref="Airframe.FlightModel"/>. The two are exclusive, and the dispatcher picks
/// between them before any flight law runs, so nothing here is a steering input. Reaching the final
/// leg's steering target clears <see cref="Following"/>, which is the handoff back to the flight
/// model. Pure state and maths, so a test drives it with no engine. Decode and constants:
/// <c>docs/org/flightModel.md</c>, "The scripted-path follower".
/// </summary>
public sealed class PathFollower
{
    /// <summary>Ground speed held on every leg but the last: 40 mph, exactly.</summary>
    public const float TaxiSpeed = 17.8816f;

    /// <summary>Acceleration on the final leg, replacing the fixed taxi speed. Read out of the
    /// binary but not identified as any authored quantity.</summary>
    public const float FinalLegAcceleration = 4.0302024f;

    /// <summary>Heading error normaliser, 3/pi: error is divided by 60 degrees and clamped to
    /// +/-1, so 60 degrees or more of error turns at a full radian per second.</summary>
    public const float HeadingErrorNormaliser = 0.95492965f;

    /// <summary>Reciprocal of 110 mph, the speed the final leg's climb term is measured in.</summary>
    public const float ClimbSpeedInverse = 0.020335784f;

    /// <summary>Fraction of 110 mph (44 mph) the speed must pass before the final leg's target
    /// starts rising.</summary>
    public const float ClimbSpeedFraction = 0.4f;

    /// <summary>Metres of target altitude per unit of speed over that fraction. Read out of the
    /// binary but not identified as any authored quantity.</summary>
    public const float ClimbGain = 83.3f;

    /// <summary>How far from the waypoint BEHIND the final leg its steering target sits, measured
    /// along the leg: the vehicle flies the runway heading out to that point, and reaching it,
    /// not the last waypoint, is the handoff. ⚠ On a run whose final leg is shorter than this the
    /// vehicle flies past its last waypoint, which is what gives an airfield launch its climb-out
    /// (docs/org/flightModel.md "The scripted-path follower").</summary>
    public const float FinalLegOvershoot = 300f;

    /// <summary>Remaining distance along the leg direction, to the steering target, at which the
    /// leg is finished.</summary>
    public const float LegAdvanceDistance = 5f;

    /// <summary>The ride height movement classes other than 0 and 4 take. The aircraft classes take
    /// their own box's (<see cref="RideHeight"/>).</summary>
    public const float OtherClassRideHeight = 0.2f;

    /// <summary>What the handoff adds to the velocity's Y, m/s: FUN_0048a110's one kick to the flight model on reaching the
    /// last waypoint of an aircraft-class run.</summary>
    public const float HandoffUpwardSpeed = 1f;

    /// <summary>The lever a handoff leaves open, as a surface launch opens it.</summary>
    public const float HandoffThrottle = 1f;

    private readonly IReadOnlyList<Vector3> _waypoints;

    /// <summary>Starts a follower at a pose, on the leg into waypoint 1. It begins
    /// <see cref="Following"/> and, unless released, <see cref="Frozen"/>: that is the state a
    /// spawner with a path in its record leaves a vehicle in.</summary>
    public PathFollower(IReadOnlyList<Vector3> waypoints, Vector3 position, float heading)
    {
        _waypoints = waypoints;
        Position = position;
        Heading = heading;
        Speed = TaxiSpeed;
        Leg = 1;
        Following = true;
        Frozen = true;
    }

    /// <summary>Where the vehicle is. The caller writes it onto whatever it is driving.</summary>
    public Vector3 Position { get; private set; }

    /// <summary>Yaw in radians, Godot's own convention: forward is -Z at heading 0.</summary>
    public float Heading { get; private set; }

    /// <summary>Current ground speed. Held at <see cref="LegSpeed"/> until the final leg.</summary>
    public float Speed { get; private set; }

    /// <summary>The speed held on every leg but the last: <see cref="TaxiSpeed"/>, the original's. A rescue's pickup flies
    /// its approach faster.</summary>
    public float LegSpeed { get; set; } = TaxiSpeed;

    /// <summary>The pitch the aircraft is drawn at for the whole run, radians. A generator launch
    /// holds its first leg's; 0 is level.</summary>
    public float DrawnPitch { get; init; }

    /// <summary>The direction the aircraft's nose points in: <see cref="Heading"/> at the constant
    /// <see cref="DrawnPitch"/>. Only the motion climbs. Decode: docs/org/flightModel.md, "The
    /// scripted-path follower".</summary>
    public Vector3 DrawnNose => Along(Heading, DrawnPitch);

    /// <summary>The velocity the handoff gives the flight model: the run's speed along its motion and the
    /// <see cref="HandoffUpwardSpeed"/> kick.</summary>
    public Vector3 HandoffVelocity => (MotionDirection * Speed) + (Vector3.Up * HandoffUpwardSpeed);

    /// <summary>The velocity <see cref="Position"/> is integrated by, m/s, which is the engine's
    /// own object velocity field and not <see cref="Speed"/>: it carries the turn scaling below,
    /// so a vehicle cornering hard is led less as well as moving slower. Zero while frozen or
    /// finished, the state a placed vehicle waits in.</summary>
    public Vector3 Velocity { get; private set; }

    /// <summary>The waypoint being flown toward. The last one is the final leg.</summary>
    public int Leg { get; private set; }

    /// <summary>Whether the path still owns this vehicle. It goes false once, on reaching the final
    /// leg's steering target, and that is the handoff to the flight model. ⚠ A separate flag from
    /// <see cref="Frozen"/>: folding the two together cannot express "placed and waiting", which is
    /// what most authored path vehicles spend a mission in.</summary>
    public bool Following { get; private set; }

    /// <summary>Whether the vehicle is held at its first waypoint. A frozen follower neither moves
    /// nor completes; the mission goal's release clears it.</summary>
    public bool Frozen { get; set; }

    /// <summary>Height added to the waypoint the vehicle steers at. An aircraft's is half its model's
    /// stored box (<see cref="Airframe.FlightController.RideHeight"/>). ⚠ Never fit it to the drawn
    /// wheels. The box is not centred on the origin, so the original stands some airframes clear of
    /// the ground and some in it.</summary>
    public float RideHeight { get; init; }

    /// <summary>The pitch of the vehicle's motion, radians, positive climbing: the bearing to the
    /// steering target's height, which is what lifts a launch on its final leg.</summary>
    public float Pitch { get; private set; }

    /// <summary>Whether the vehicle is on its last leg, where it accelerates and climbs out.</summary>
    public bool OnFinalLeg => Leg >= _waypoints.Count - 1;

    /// <summary>The point the vehicle is steering at this instant: the leg's waypoint raised by the
    /// ride height, or, on the final leg, the point <see cref="FinalLegOvershoot"/> along the leg
    /// from the waypoint behind, raised with speed.</summary>
    public Vector3 SteerTarget
    {
        get
        {
            var target = _waypoints[Leg] + (Vector3.Up * RideHeight);
            if (!OnFinalLeg)
            {
                return target;
            }

            var behind = _waypoints[Leg - 1];
            target = behind + (Direction(behind, target) * FinalLegOvershoot);
            float over = (Speed * ClimbSpeedInverse) - ClimbSpeedFraction;
            if (over > 0f)
            {
                target.Y += over * ClimbGain;
            }

            return target;
        }
    }

    // ⚠ Never level this: HandoffVelocity is built from it and would lose the climb. The aircraft is
    // drawn along DrawnNose.
    private Vector3 MotionDirection => Along(Heading, Pitch);

    /// <summary>One tick. A frozen or finished follower does nothing at all, which is what leaves a
    /// placed vehicle sitting on its first waypoint until a goal releases it.</summary>
    public void Step(float dt)
    {
        if (!Following || Frozen || dt <= 0f)
        {
            Velocity = Vector3.Zero;
            return;
        }

        var target = SteerTarget;
        var to = target - Position;
        float error = Mathf.Wrap(Mathf.Atan2(-to.X, -to.Z) - Heading, -Mathf.Pi, Mathf.Pi);
        float turn = Mathf.Clamp(error * HeadingErrorNormaliser, -1f, 1f);
        Heading = Mathf.Wrap(Heading + (turn * dt), -Mathf.Pi, Mathf.Pi);
        Speed = OnFinalLeg ? Speed + (FinalLegAcceleration * dt) : LegSpeed;

        // It barely advances while turning hard: a full-rate turn stops the vehicle dead, which is
        // what keeps a taxiing aeroplane on the tarmac through a corner. The motion is pitched at
        // the target's height over the horizontal distance to it, the yaw being the heading.
        Pitch = Mathf.Atan2(to.Y, new Vector2(to.X, to.Z).Length());
        Velocity = MotionDirection * (Speed * (1f - Mathf.Abs(turn)));
        Position += Velocity * dt;

        // The finish is measured to the steering target along the leg, so a final leg ends at its
        // overshoot point and not at the last waypoint.
        if ((target - Position).Dot(Direction(_waypoints[Leg - 1], target)) > LegAdvanceDistance)
        {
            return;
        }

        if (OnFinalLeg)
        {
            Following = false;
        }
        else
        {
            Leg++;
        }
    }

    private static Vector3 Along(float heading, float pitch) =>
        new(-Mathf.Sin(heading) * Mathf.Cos(pitch), Mathf.Sin(pitch), -Mathf.Cos(heading) * Mathf.Cos(pitch));

    private static Vector3 Direction(Vector3 from, Vector3 to)
    {
        var leg = to - from;
        return leg.LengthSquared() > 0f ? leg.Normalized() : Vector3.Forward;
    }
}
