using System;
using CSVM.Flight.Airframe;
using CSVM.Mech3.Files;
using Godot;

namespace CSVM.Flight.Ai;

/// <summary>Plays one library maneuver's step program as <see cref="FlightInput"/> values,
/// <c>Next</c> each sim step until <see cref="Done"/>. Steps are TARGET ATTITUDES in degrees
/// composed onto the entry frame, or fixed stick values for the two corkscrew steps. A step ends
/// once its time is up AND its attitude is reached. The steering, the lever and the output stage
/// are the original's (docs/org/aiControlLaw.md, "The maneuver executor").
/// ⚠ Do not tighten <see cref="GiveUpS"/>. The original has no limit, so a slow airframe flies a
/// long maneuver.</summary>
public sealed class ManeuverExecutor
{
    /// <summary>"Attitude reached": the HALF angle of the rotation left to the step's target,
    /// radians, so about 17 degrees of rotation.</summary>
    public const float CaptureHalfAngleRad = 0.15f;

    /// <summary>Seconds past its duration a step waits for its attitude before the program is dropped.
    /// ⚠ Not the original's. A slow-rolling airframe can circle a target attitude for good, which
    /// would leave its pilot out of the fight. The longest wait that ends by itself is 19 s.</summary>
    // shortcut: ends the autogyro's and Warhawk's jinking early, remove when a recording of the
    // original shows what those two do there.
    public const float GiveUpS = 25f;

    /// <summary>How far <see cref="PredictedPath"/> carries the aircraft per step, metres, decoded
    /// (<c>FUN_004201a0</c>, the float at <c>0x006036a0</c> and the same value pushed at
    /// <c>0x0042045a</c>): 240 mph in m/s. A selection-time estimate only, never flown.</summary>
    public const float PredictedStepM = 107.2896f;

    // Below this on both the pitch and the roll part of the error, only the rudder is left to do.
    private const float RudderOnly = 0.05f;

    // The least deflection asked for on the axis with the largest error, before scaling.
    private const float LeastDeflection = 0.05f;

    private Basis _reference = Basis.Identity;
    private bool _begun;
    private float _stepElapsed;

    /// <summary><paramref name="mirrored"/> flies every step's attitude to the other side.</summary>
    public ManeuverExecutor(Maneuver maneuver, bool mirrored = false)
    {
        if (maneuver.IsStub)
            throw new ArgumentException($"'{maneuver.Name}' is a stub (no steps) and cannot be flown");
        Maneuver = maneuver;
        Mirrored = mirrored;
    }

    public Maneuver Maneuver { get; }

    /// <summary>Whether the program flies left for right. A step's fixed stick values keep their side,
    /// as the original's mirror turns the attitudes alone (<c>FUN_0045f770</c>).</summary>
    public bool Mirrored { get; }

    /// <summary>The step currently being flown; == <c>Maneuver.Steps.Count</c> once done.</summary>
    public int StepIndex { get; private set; }

    /// <summary>True once every step has run. <see cref="Next"/> then holds level in the entry
    /// frame; the owner (D11's state machine) is expected to switch input sources.</summary>
    public bool Done => StepIndex >= Maneuver.Steps.Count;

    /// <summary>Seconds left on the running step's own duration, zero before the first
    /// <see cref="Next"/>. A program cut short leaves its pilot this wait before the next one.</summary>
    public float StepRemainingS =>
        _begun && !Done ? Mathf.Max(0f, Maneuver.Steps[StepIndex].DurationS - _stepElapsed) : 0f;

    /// <summary>The program's predicted flight path from <paramref name="pos"/> at
    /// <paramref name="attitude"/>: one <see cref="PredictedStepM"/> segment per step along that
    /// step's own target forward, chained, the last point being the program's predicted end. This
    /// is what the maneuver library's altitude veto reads, so it composes the same steps onto the
    /// same entry frame <see cref="Next"/> flies rather than modelling the aircraft.</summary>
    public static Vector3[] PredictedPath(Maneuver maneuver, Vector3 pos, Basis attitude, bool mirrored = false)
    {
        var reference = ReferenceFrame(maneuver, attitude);
        var path = new Vector3[maneuver.Steps.Count];
        var at = pos;
        for (int i = 0; i < path.Length; i++)
        {
            at -= TargetBasis(reference, maneuver.Steps[i], mirrored).Z * PredictedStepM;
            path[i] = at;
        }
        return path;
    }

    /// <summary>One sim step's stick and throttle, off the lever the pilot holds. The first call
    /// captures the entry frame: the level entry-heading frame, or the full entry attitude when the
    /// maneuver is <c>relative</c>. At most one step ends per call.</summary>
    public FlightInput Next(FlightModel model, float dt, float throttle = 1f, float skillFactor = 1f)
    {
        if (!_begun)
        {
            _begun = true;
            _reference = ReferenceFrame(Maneuver, model.Attitude);
        }

        float lever = AiControlLaw.Throttle(model, AiControlLaw.StaticAimSpeed, throttle, dt, AiLawParams.Cruise);
        var step = Done ? default : Maneuver.Steps[StepIndex];
        float pitch, yaw, roll, halfAngle = 0f;
        if (step.Extra is { Count: >= 3 } stick && (stick[0] != 0f || stick[1] != 0f || stick[2] != 0f))
        {
            // A step with stick values of its own flies them for its duration, whatever the attitude.
            (pitch, yaw, roll) = (stick[0], stick[1], stick[2]);
        }
        else
        {
            var target = Done ? _reference : TargetBasis(_reference, step, Mirrored);
            var q = (model.Attitude.Orthonormalized().Inverse() * target).GetRotationQuaternion();
            if (q.W < 0f)
                q = -q; // the short way round
            (pitch, yaw, roll) = Steer(q);
            halfAngle = Mathf.Atan2(new Vector3(q.X, q.Y, q.Z).Length(), q.W);
        }

        // Half a frame of slack, so an accumulated float clock ends a step on the nearest frame.
        // Without it a step ends one frame late, because 60 x 1/60f sums just under 1.0.
        if (!Done && halfAngle < CaptureHalfAngleRad && _stepElapsed + (0.5f * dt) >= step.DurationS)
        {
            StepIndex++;
            _stepElapsed = 0f;
        }
        else if (!Done && _stepElapsed > step.DurationS + GiveUpS)
        {
            StepIndex = Maneuver.Steps.Count;
        }
        _stepElapsed += dt;
        return AiControlLaw.Output(model.Stats, pitch, yaw, roll, lever, skillFactor);
    }

    // The stick for the rotation still to fly, in the body frame. It banks the target nose
    // direction overhead and pulls once it is there, as the steering law does. Roll alone follows
    // when only the bank is off, and rudder alone when only the heading is.
    private static (float Pitch, float Yaw, float Roll) Steer(Quaternion q)
    {
        var p = AiLawParams.Cruise;
        float pitch = 0f, yaw = 0f, roll = 0f;
        if (Mathf.Abs(q.X) < RudderOnly && Mathf.Abs(q.Z) < RudderOnly)
        {
            yaw = q.Y;
        }
        else
        {
            var nose = q * Vector3.Forward;
            float bx = nose.X, by = nose.Y;
            float h = Mathf.Sqrt((bx * bx) + (by * by));
            if (nose.Z > 0f)
            {
                // Behind: a full error, pulled straight over the top when it is dead astern.
                (bx, by) = h == 0f ? (bx, 1f) : (bx / h, by / h);
                h = 1f;
            }
            if (by < 0f)
                bx = h < p.FlipSpeed ? -bx : bx < 0f ? -1f : 1f;
            roll = -bx;
            if (Mathf.Abs(bx) < p.CrossDeadband)
            {
                pitch = by;
                if (Mathf.Abs(by) < p.LevelDeadband)
                    roll = q.Z;
            }
        }

        float ap = Mathf.Abs(pitch), ay = Mathf.Abs(yaw), ar = Mathf.Abs(roll);
        if (ay > ap && ay > ar)
            yaw = AtLeast(yaw);
        else if (ap > ar && ap > ay)
            pitch = AtLeast(pitch);
        else if (ar > ap && ar > ay)
            roll = AtLeast(roll);
        return (pitch, yaw, roll);
    }

    private static float AtLeast(float v) => Mathf.Sign(v) * Mathf.Max(Mathf.Abs(v), LeastDeflection);

    // The frame the steps compose onto: the full entry attitude for a `relative` program, the
    // level entry-heading frame otherwise, which is the original's own pair of branches.
    private static Basis ReferenceFrame(Maneuver maneuver, Basis attitude)
    {
        var att = attitude.Orthonormalized();
        return maneuver.Relative
            ? att
            : new Basis(Vector3.Up, Mathf.DegToRad(AiPilot.HeadingDegOf(-att.Z)));
    }

    // The step's target attitude in the world frame: entry frame · yaw · pitch · roll. In degrees
    // on the body axes: pitch +up about X, yaw +left about Y, roll +left about Z.
    // Mirrored, the yaw and the roll change sign together, which is the exact left/right reflection
    // of the whole attitude (docs/org/aiPilot.md).
    private static Basis TargetBasis(Basis reference, ManeuverStep step, bool mirrored)
    {
        float side = mirrored ? -1f : 1f;
        return reference
            * new Basis(Vector3.Up, Mathf.DegToRad(side * step.YawDeg))
            * new Basis(Vector3.Right, Mathf.DegToRad(step.PitchDeg))
            * new Basis(Vector3.Back, Mathf.DegToRad(side * step.RollDeg));
    }
}
