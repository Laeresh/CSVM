using System;
using CSVM.Bindings;
using CSVM.Flight.Camera;
using CSVM.Flight.Modes;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>What a session wires into the seat that flies one aircraft. That is the devices that
/// fly it, where its HUD draws, its pause key and the shared pause, and the view it starts in. It
/// also holds the session's own answers to four process-wide controls. A seat nobody sits at
/// (an AI, a suite's bare rig) leaves the actions null and the pause off.</summary>
public sealed class SeatWiring
{
    /// <summary>The gamepad devices that fly THIS plane (splitscreen). Null, the single-player
    /// default, means every connected pad flies it. In splitscreen each player is bound to its own
    /// device so P2's stick never moves P1.</summary>
    public int[]? PadDevices { get; set; }

    /// <summary>Whether the keyboard flies this plane. Single player and splitscreen P1: true;
    /// P2-P4 are pad-only (there is one keyboard).</summary>
    public bool UseKeyboard { get; set; } = true;

    /// <summary>While this answers true the seat's keyboard and mouse read idle, as a pad-only
    /// seat's do. A chat line being typed holds the keys, so its letters fly nothing.</summary>
    public Func<bool>? KeyboardHeld { get; set; }

    /// <summary>Where the HUD <see cref="CanvasLayer"/> is parented. Null (single player) keeps it
    /// a child of the aircraft, i.e. the main viewport. Splitscreen sets the player's SubViewport;
    /// a headset sets the HUD panel's surface.</summary>
    public Node? HudParent { get; set; }

    /// <summary>Whether P / gamepad-Start reads on this rig at all. True for every human rig,
    /// splitscreen included, since the freeze halts the shared simulation for everyone. False for
    /// AI rigs and the suites' bare test rigs, which have no pause key to read.</summary>
    public bool AllowPause { get; set; } = true;

    /// <summary>Splitscreen pause bookkeeping, the SAME instance on every rig. Any player's Start/P
    /// can pause everyone, but only <see cref="PauseState.OwnerPlayerIndex"/> can resume. Null only
    /// on the suites' bare rigs, where <see cref="AllowPause"/> is false too.</summary>
    public PauseState? PauseState { get; set; }

    /// <summary>The view mode this pilot starts in (<c>--view=cockpit</c>/<c>=nose</c>). The live
    /// value is the camera's once the aircraft is set up, because the cycle key changes it; this
    /// only seeds it.</summary>
    public PilotViewMode PinnedViewMode { get; set; } = PilotViewMode.Chase;

    /// <summary>What <see cref="InputAction.ToggleGraphicsMode"/> does: the launcher's live switch,
    /// which is process-wide rather than this plane's. Null leaves the action inert.</summary>
    public Action? ToggleGraphicsMode { get; set; }

    /// <summary>What <see cref="InputAction.CycleHudMode"/> does: the step of the process-wide
    /// <see cref="Utils.HudModeSetting"/> across every local pane. Null leaves the action inert.</summary>
    public Action? CycleHudMode { get; set; }

    /// <summary>What <see cref="InputAction.EditHudLayout"/> does: the HUD layout editor opened over
    /// this seat's pane. Null leaves the action inert.</summary>
    public Action<FlightController>? EditHudLayout { get; set; }

    /// <summary>What <see cref="InputAction.RecenterHeadset"/> does, and under a headset Look Center
    /// and Look Back too: the VR seat's recenter. Null, in every flat session, leaves it inert.</summary>
    public Action? RecenterHeadset { get; set; }

    /// <summary>Where this seat's four flight orders go, set by a career sortie on its captain. Null
    /// elsewhere, where the order actions read nothing and held Y takes no d-pad direction.</summary>
    public Action<FlightOrder>? FlightOrdered { get; set; }
}
