using System;
using System.Collections.Generic;
using CSVM.Mech3;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>
/// Moves the cockpit controls a model pack adds to the interior (<see cref="SceneBuilder.AddPackControls"/>): stick
/// or yoke, pedals, throttle, nitro handle and trigger. Each turns about its own origin from the pose the file gives
/// it. Remake-only, since no original interior has any. The stick and pedals settle at the control surfaces' own
/// rate, so both move as one linkage. Names and axes: docs/formats/model-packs.md, "Added cockpit controls".
/// </summary>
public sealed class CockpitControlAnimator
{
    // How far each control turns at full input, in radians. TUNE: fitted to the space the eleven cockpits leave.
    private const float StickAft = 0.19f;
    private const float StickForward = 0.08f;
    private const float StickSide = 0.16f;
    private const float ColumnAft = 0.13f;
    private const float ColumnForward = 0.07f;
    private const float WheelTurn = 0.90f;
    private const float PedalPush = 0.18f;
    private const float ThrottleIdle = 0.45f;
    private const float ThrottleFull = -0.45f;
    private const float NitroPull = 0.70f;
    private const float TriggerPull = 0.22f;

    // A finger or a hand on a handle is quicker than a surface in the wind. Per second.
    private const float HandPerSec = 14f;

    private static readonly Dictionary<string, Func<CockpitControlAnimator, Basis>> Turns = new(StringComparer.OrdinalIgnoreCase)
    {
        ["control_stick"] = c => About(Vector3.Right, c.Pull(StickAft, StickForward)) * About(Vector3.Back, c._roll * StickSide),
        ["control_column"] = c => About(Vector3.Right, c.Pull(ColumnAft, ColumnForward)),
        ["control_wheel"] = c => About(Vector3.Back, c._roll * WheelTurn),
        ["control_pedal_left"] = c => About(Vector3.Right, -c._yaw * PedalPush),
        ["control_pedal_right"] = c => About(Vector3.Right, c._yaw * PedalPush),
        ["control_throttle"] = c => About(Vector3.Right, Mathf.Lerp(ThrottleIdle, ThrottleFull, c._throttle)),
        ["control_nitro"] = c => About(Vector3.Right, c._nitro * NitroPull),
        ["control_trigger"] = c => About(Vector3.Right, c._trigger * TriggerPull),
    };

    private readonly List<(Node3D Node, Basis Still, Func<CockpitControlAnimator, Basis> Turn)> _controls = new();
    private float _pitch;
    private float _roll;
    private float _yaw;
    private float _throttle;
    private float _nitro;
    private float _trigger;

    private CockpitControlAnimator()
    {
    }

    /// <summary>Collects the controls below <paramref name="interior"/>, or null where it has none.</summary>
    public static CockpitControlAnimator? Build(Node3D? interior)
    {
        var animator = new CockpitControlAnimator();
        void Collect(Node node)
        {
            foreach (var child in node.GetChildren())
            {
                if (child is Node3D n && Turns.TryGetValue(n.Name.ToString(), out var turn))
                    animator._controls.Add((n, n.Basis, turn));
                Collect(child);
            }
        }

        if (interior != null)
            Collect(interior);
        if (animator._controls.Count == 0)
            return null;
        animator.Apply();
        return animator;
    }

    /// <summary>Steps every control toward the input and poses it. Skip while crashed or paused.</summary>
    /// <param name="throttle">The live lever, 0 to 1, which slews behind the commanded one.</param>
    public void Advance(double delta, in FlightInput input, float throttle, bool trigger)
    {
        float linkage = Mathf.Exp(-ControlSurfaceMix.SmoothPerSec * (float)delta), hand = Mathf.Exp(-HandPerSec * (float)delta);
        Approach(ref _pitch, Mathf.Clamp(input.Pitch, -1f, 1f), linkage);
        Approach(ref _roll, Mathf.Clamp(input.Roll, -1f, 1f), linkage);
        Approach(ref _yaw, Mathf.Clamp(input.Yaw, -1f, 1f), linkage);
        Approach(ref _nitro, input.Boost ? 1f : 0f, hand);
        Approach(ref _trigger, trigger ? 1f : 0f, hand);
        _throttle = Mathf.Clamp(throttle, 0f, 1f);
        Apply();
    }

    /// <summary>Snaps every control back to rest (respawn).</summary>
    public void Reset()
    {
        _pitch = _roll = _yaw = _throttle = _nitro = _trigger = 0f;
        Apply();
    }

    private static Basis About(Vector3 axis, float angle) => new(axis, angle);

    private static void Approach(ref float value, float target, float decay) => value = target + ((value - target) * decay);

    // Pitch + is a pull, which brings the grip aft.
    private float Pull(float aft, float forward) => _pitch * (_pitch > 0f ? aft : forward);

    private void Apply()
    {
        foreach (var (node, rest, turn) in _controls)
            node.Basis = rest * turn(this);
    }
}
