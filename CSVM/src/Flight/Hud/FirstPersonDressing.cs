using System;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Weapons;
using Godot;

namespace CSVM.Flight.Hud;

/// <summary>What one pilot's own aircraft wears in a first-person view, applied frame by frame to the
/// pose the camera actually took. It is the body hide (<see cref="Visibility"/>), the interior's
/// render pass (<see cref="Pass"/>) and the authored panel's needles (<see cref="Panel"/>). The
/// screen-space cluster comes off while that panel is on the screen. Every external pose takes it
/// all off again, a held look-behind included. Every part is null on a rig built no interior, an AI
/// aircraft or a lab plane, which then dresses nothing. Decode: docs/org/cameraViews.md.</summary>
public sealed class FirstPersonDressing
{
    private readonly FlightHud _hud;

    // The interior is on the screen this frame, which is what the panel's needles are driven on.
    private bool _panelShown;

    /// <summary>Dresses the pilot whose screen-space instruments <paramref name="hud"/> draws.</summary>
    public FirstPersonDressing(FlightHud hud)
    {
        ArgumentNullException.ThrowIfNull(hud);
        _hud = hud;
    }

    /// <summary>The per-mode hiding of the pilot's own aircraft (interior in, body out; Nose also
    /// drops markers and dontmove).</summary>
    public CockpitVisibility? Visibility { get; set; }

    /// <summary>The authored instrument panel inside the interior, or a body cockpit's transplanted
    /// one: needles and lamps, driven off the same readings the screen-space cluster draws.</summary>
    public CockpitGauges? Panel { get; set; }

    /// <summary>What the pass takes out of the plane model. That is the <c>cockpit1</c> subtree as the plane builder
    /// returned it, or a flat body cockpit's transplanted panel (<see cref="Body"/>).</summary>
    public Node3D? Interior { get; set; }

    /// <summary>A flat body cockpit as the pass draws it, its twins under the panel
    /// (<see cref="Mech3.Scene.PlaneBuilder.FlatBody"/>). Null for every other cockpit.</summary>
    public Mech3.Scene.FlatBodyTwins? Body { get; set; }

    /// <summary>The eye in the aircraft's frame, the <c>cockpit_camera</c> marker, which the pass's
    /// origin stands on.</summary>
    public Vector3 Eye { get; set; }

    /// <summary>The interior's own render pass, which takes <see cref="Interior"/> out of the plane
    /// model and draws it at the origin. Null under <c>--no-cockpit-pass</c>, when the interior
    /// renders in the main world instead.</summary>
    public CockpitOverlay? Pass { get; set; }

    /// <summary>The interior's placement under the stereo path, which draws it in the main world
    /// from the XR origin's frame. Null outside that path and whenever <see cref="Pass"/> holds the
    /// interior.</summary>
    public XrCockpit? Stereo { get; set; }

    /// <summary>Hangs the stereo copy of an underwing store in <see cref="Stereo"/> and has <see cref="Visibility"/> take
    /// the store itself out of the pilot's pane. Null outside a stereo seat.</summary>
    public StereoStoreHanger? StoreHanger => Stereo == null ? null : HangStore;

    /// <summary>The lights and propeller discs copied onto the interior, kept on their originals'
    /// visibility and spin while the interior is drawn.</summary>
    public CockpitReseat? Reseat { get; set; }

    /// <summary>Builds <see cref="Pass"/> on <paramref name="parent"/> over <see cref="Interior"/>, with
    /// <see cref="Body"/>'s twins when it is set, from the session's <paramref name="sun"/> and
    /// <paramref name="env"/>. Null for a rig built no interior.</summary>
    public CockpitOverlay? BuildPass(Node parent, DirectionalLight3D? sun, Godot.Environment? env) =>
        Pass = Interior is not { } interior ? null
            : Body is { } body ? CockpitOverlay.BuildBody(parent, interior, body.Eye, body.Twins, Visibility, sun, env)
            : CockpitOverlay.Build(parent, interior, Eye, sun, env);

    /// <summary>One frame's dressing for <paramref name="selected"/> under the pose the frame took.
    /// <paramref name="firstPersonPose"/> is that pose, not the selection, so a held look-behind
    /// brings the body back. The pass follows the drawn attitude and the airframe's wobble, and
    /// mirrors <paramref name="pool"/>'s live muzzle flashes.</summary>
    public void Show(PilotViewMode selected, bool firstPersonPose, Basis drawn, CameraController camera,
        Vector3 shakeRotation, ProjectilePool? pool)
    {
        Visibility?.Apply(selected, firstPersonPose);
        // Same rule, so the panel is driven exactly on the frames it is on the screen. A body
        // cockpit's transplanted panel counts once it carries a dial; with none the cluster stays.
        var shown = CockpitVisibility.Rules(selected, firstPersonPose, Visibility?.BodyCockpit ?? false);
        SetPanel(shown.Interior || (shown.Transplant && Panel != null));
        if (shown.Interior)
            Reseat?.Sync();
        // After the hide, so the pass shows exactly the frames the interior itself does.
        Pass?.Sync(drawn, camera, shakeRotation, pool?.ActiveMuzzleLights());
    }

    /// <summary>Takes every first-person part off for an outside vantage. That is a static camera
    /// cut, or an episode that owns the camera. <paramref name="selected"/> is the view the pilot
    /// keeps selected underneath.</summary>
    public void Leave(PilotViewMode selected)
    {
        Visibility?.Apply(selected, firstPerson: false);
        Pass?.Deactivate();
        SetPanel(false);
    }

    /// <summary>Drives the panel's needles off this frame's cluster readings, on the frames the
    /// interior is on the screen. Called after the HUD's own feed, so the needles show this frame's
    /// readings rather than trailing the screen-space dials by one.</summary>
    public void DriveNeedles()
    {
        if (_panelShown && Panel != null && _hud.Gauges is { } readings)
            Panel.Apply(readings);
    }

    // The interior's on-screen frames drive two things together. The authored panel's needles
    // move, and the screen-space cluster comes off so the panel is not doubled by it.
    private void SetPanel(bool shown)
    {
        _panelShown = shown;
        _hud.SetCockpitView(shown);
    }

    private bool HangStore(Node3D copy, Node3D pylon, Node3D store)
    {
        if (Stereo?.Hang(copy, pylon) != true)
            return false;
        Visibility?.Reseat(store);
        return true;
    }
}
