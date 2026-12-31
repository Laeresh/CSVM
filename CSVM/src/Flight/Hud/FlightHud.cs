using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Bindings;
using CSVM.Display;
using CSVM.Flight.Airframe;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.UI.Boards;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Hud;

/// <summary>One rendered frame of everything the pilot HUD draws from. Passed by <c>in</c> and
/// never as a class: this feed runs once per rendered frame per aircraft, so it must allocate
/// nothing. The fields are the aircraft's STATE, not the readouts' values. Composing "stalling",
/// "crashed" and the rest into text and dial positions is <see cref="FlightHud"/>'s own job, which
/// is what lets that mapping be asserted with no Godot control in the process.</summary>
public struct FlightHudState
{
    /// <summary>The drawn world position: the marker HUDs' own pose feed, and the altimeter's
    /// source through <c>Y</c>.</summary>
    public Vector3 Position;

    /// <summary>Nose heading, 0 = north, 90 = east, the compass tape and both marker HUDs.</summary>
    public float HeadingDeg;

    /// <summary>Airspeed in m/s; the speedometer and the text line convert to mph.</summary>
    public float SpeedMps;

    /// <summary>Throttle 0..1, as the text line's percentage.</summary>
    public float Throttle;

    /// <summary>The lever the pilot commands, 0..1, which the live <see cref="Throttle"/> slews
    /// towards. The throttle plate's knob.</summary>
    public float ThrottleCommand;

    /// <summary>Frozen at the impact point waiting for a respawn.</summary>
    public bool Crashed;

    /// <summary>The airframe is pinned by the weapon lab.</summary>
    public bool Held;

    /// <summary>A board is up and the whole simulation is halted.</summary>
    public bool Halted;

    /// <summary>The flight model's own stall warning, before the crashed/halted/held gates.</summary>
    public bool StallWarned;

    /// <summary>How far into the stall the airframe is, for the warning lamp's ramp: the wing's
    /// available lift as a multiple of weight (FlightModel.AvailableLoadFactor).</summary>
    public float AvailableLoadFactor;

    /// <summary>The flight model is actually stalled, not merely warning.</summary>
    public bool Stalled;

    /// <summary>Whether the approach table's <c>auto</c> row currently passes for this aircraft
    /// (<c>LandingApproachRuntime.AutoLandOffered</c>), so the auto-land button
    /// does something right now.</summary>
    public bool AutoLandOffered;

    /// <summary>Whether the offered auto-land button leaves the area instead (<c>FlightController.AutoLandLeaves</c>).</summary>
    public bool AutoLandLeaves;

    /// <summary>Whether the respawn button would actually bring this pilot back right now, copied
    /// from <c>FlightController.RespawnOffered</c>. It is false out of lives, after a final
    /// campaign crash, in a race's final run, and for a held seat. A prompt naming a control that does nothing is the same defect as a
    /// prompt naming the wrong control.</summary>
    public bool RespawnOffered;

    /// <summary>Wall seconds this frame: the damage flash counts down on wall time, so a halted
    /// session does not burn the flash off while nothing is drawn.</summary>
    public float WallDt;

    /// <summary>Sim seconds this frame, which the pipper's range smoother runs on so a scripted
    /// capture stays frame-rate independent.</summary>
    public float SimDt;

    /// <summary>The damage ledger's summary line, or null/empty for no DMG line.</summary>
    public string? DamageSummary;

    /// <summary>The stunt run's status line, supplied only when there is no run HUD to carry
    /// it (see <see cref="FlightHud.NeedsStuntStatusLine"/>); null otherwise.</summary>
    public string? StuntStatusLine;

    /// <summary>The live loadout the two weapon gauges read their ammo from; null draws neither.</summary>
    public Loadout? Loadout;

    /// <summary>Fire control's gun-group cursor, as the gun gauge's selected slot.</summary>
    public int GunSelect;

    /// <summary>Fire control's pylon cursor, as the missile gauge's selected slot.</summary>
    public int PylonSelect;

    /// <summary>The nitro gauge's feed: shown only with the injector installed, the boost needle
    /// on the flag, the charge needle on the tank fraction.</summary>
    public bool NitroInstalled;
    public bool NitroBoosting;
    public float NitroChargeFrac;

    /// <summary>The gun group the pipper marks, or null to hide it, the caller resolves this,
    /// since reaching a muzzle's world pose costs engine interop no other rig should pay.</summary>
    public GunGroup? ReticleGun;

    /// <summary>That group's muzzle midpoint, where its fire converges.</summary>
    public Vector3 ReticleOrigin;

    /// <summary>The aircraft's nose axis, which the pipper marks rather than any assisted line.</summary>
    public Vector3 ReticleNose;

    /// <summary>The aircraft's own velocity, which a fired round inherits.</summary>
    public Vector3 InheritedVelocity;

    /// <summary>The aircraft's own orientation (<c>FlightModel.Attitude</c>), never the camera's:
    /// the artificial horizon reads this, not <c>PlaneBuilder.HeadPitchOffsetRad</c> or any
    /// look-around the pilot has applied.</summary>
    public Basis Attitude;

    /// <summary>The pose the aircraft is DRAWN at this frame, interpolated between sim steps, which
    /// the chase camera and the aircraft's own node both sit on. The spyglass eye stands here;
    /// everything the gauges read stays on the sim pair above.</summary>
    public Transform3D RenderPose;
}

/// <summary>Everything one pane draws for its pilot: the heading tape, the cockpit dials and their
/// two weapon gauges, the gun pipper, the stunt and targeting marker HUDs, the font-test overlay,
/// the message stack, the auto-dock prompt and the flight text block. Fed one
/// <see cref="FlightHudState"/> per rendered frame; nothing
/// outside this class writes any of those readouts. Constraints and the draw order: this module's
/// entry in docs/architecture.md.</summary>
public sealed class FlightHud
{
    /// <summary>The original's heading tape at the top of the screen. Null if the chapter's
    /// texture archive lacks the compass textures.</summary>
    public CompassTape? Compass;

    /// <summary>CSVM's own heading tape, drawn in <see cref="Compass"/>'s place while
    /// <see cref="InstrumentsSetting"/> is New. Null if its art is missing from the build, which
    /// leaves the original's tape up.</summary>
    public HeadingTape? Tape;

    /// <summary>The artificial horizon at the bottom centre, with or without its heading ring
    /// (<see cref="HorizonGaugeSetting"/>). Null if its art is missing from the build.</summary>
    public HorizonGauge? Horizon;

    /// <summary>The original's cockpit dials (altimeter / speedometer / damage display) rebuilt
    /// from the plane's own gauges subtree. Optional.</summary>
    public GaugeCluster? Gauges;

    /// <summary>The commanded lever as a plate beside the speedometer, a remake-only readout.
    /// Null when its SVGs are missing from the build.</summary>
    public ThrottlePlate? ThrottlePlate;

    /// <summary>The <c>--hud-font-test</c> bitmap-font verification overlay, drawn over everything
    /// so it scales with the pane. Null unless the flag is set.</summary>
    public HudFontTest? FontTest;

    /// <summary>The gun aiming reticle: the game's pipper at the selected group's ballistic impact
    /// point. Null when the plane carries no firable gun, or the reticle texture was absent.</summary>
    public ImpactReticle? Reticle;

    /// <summary>The stunt run HUD: run status, intro and completion banners, zone-cleared flash.
    /// Null in free flight. The zone MARKER is the targeting HUD's, since a zone is an objective.
    /// </summary>
    public StuntRunHud? StuntRun;

    /// <summary>The targeting HUD: the pilot's sticky selection, the tracked-hostile fallback and
    /// <c>--debug-markers</c>. Built for every human pane in every flight session.</summary>
    public TargetHud? TargetHud;

    /// <summary>The original's HUD message stack, where a kill line lands. Built and parented by
    /// <see cref="Attach"/>, so every human pane has one; the session posts into it.</summary>
    public HudMessages? MessageStack;

    /// <summary>The career captain's order d-pad, null until <see cref="AttachOrderPad"/> builds it for
    /// a seat that gives orders.</summary>
    public OrderPadHud? OrderPadHud;

    /// <summary>A downed career captain's relaunch offer and spare plane list, null until
    /// <see cref="AttachRelaunch"/> builds it.</summary>
    public RelaunchHud? RelaunchHud;

    /// <summary>The original's auto-dock prompt, the centred line of its own the offer stands on.
    /// Built and parented by <see cref="Attach"/>, so every human pane has one; this feeds it the
    /// wording each frame.</summary>
    public PromptLine? AutoDock;

    /// <summary>The respawn prompt a crashed pilot reads, on the same centred footing.
    /// ⚠ Parented to the MESSAGE layer by <see cref="Attach"/>, never the HUD layer: the crash
    /// camera hides the HUD outright, and this is the one prompt whose whole audience is sitting in
    /// that hidden state.</summary>
    public PromptLine? CrashPrompt;

    /// <summary>The auto-land line this pane draws while the approach table's <c>auto</c> row
    /// passes, from <see cref="ComposeAutoLandPrompt"/> over the seat's own bindings, recomposed
    /// whenever the seat's active device moves. Empty draws no line, which is what an unbound
    /// auto-land reads as. <see cref="AutoDock"/> is where it lands, never the text block.</summary>
    public ControlLine AutoLandPrompt = ControlLine.Plain(AutoLandFallback);

    /// <summary>The respawn line this pane draws while its pilot sits at the crash, from
    /// <see cref="ComposeRespawnPrompt"/> over the seat's own bindings, recomposed on the same
    /// handover. Empty until a seat composes it, and for a seat whose active device has no
    /// <c>Respawn</c> binding at all. <see cref="CrashPrompt"/> is where it lands.</summary>
    public ControlLine RespawnPrompt = ControlLine.Empty;

    /// <summary>The auto-land line in remake-only wording for a button that leaves the area, from
    /// <see cref="ComposeLeavePrompt"/>, drawn in <see cref="AutoLandPrompt"/>'s place.</summary>
    public ControlLine LeavePrompt = ControlLine.Empty;

    // The pipper's placement and smoothing are decoded (docs/org/aim-assist.md "What the pipper
    // follows"); no TUNE left in them.
    private const float ReticleFlightTime = 0.5f;      // s of flight the pipper marks
    private const float ReticleDefaultSpeed = 860f;    // m/s used when no weapon def resolves
    private const float ReticleAccel = 894.07996f;     // m/s² the smoother's rate builds at
    private const float ReticleRatePerGap = 1.9848576f; // rate ceiling per metre of remaining gap
    private const float ReticleFarGap = 900f;          // m past which the ceiling is flat
    private const float ReticleFarRate = 1788.1599f;   // m/s that flat ceiling
    // What the prompt reads when the message table is empty, so a data-less rig still says the offer
    // is live. Plain English, not the shipped wording, which only the message table carries.
    private const string AutoLandFallback = "AUTO-LAND AVAILABLE";
    private const string AutoLandFallbackTemplate = AutoLandFallback + " - %1";
    private const string AutoLandPressKey = "MSG_PRESS_AUTOLAND";  // "Press %1 to autodock"
    private const string AutoLandClickKey = "MSG_CLICK_AUTOLAND";  // the mouse-button wording
    private const float DamageFlashTime = 2.5f;        // s the text block shows the impact line
    private const float AglRayLength = 1000f;          // m the altimeter's down ray reaches
    // Remake-only display stand-ins, not decoded. The layout preview's dials read them with no plane
    // flying: about 1,000 ft and 200 mph, so both needles stand on their faces.
    private const float PreviewAltitudeM = 300f;
    private const float PreviewSpeedMps = 90f;

    private static readonly Vector2 TextMargin = new(16, 10);

    // The text block's size, the chrome type scale's status readout rung in the HUD's 1440p reference.
    private static readonly float RefTextFont = ChromeType.InReference(ChromeSize.Readout, HudMetrics.ReferenceHeight);

    private readonly List<float> _gunGaugeSlots = new();
    private readonly List<float> _missileGaugeSlots = new();
    private readonly List<string> _textLines = new(); // reused across frames; ComposeTextLines' return

    private Label? _text;                        // the flight text block; never on an AI rig, built by Attach or a Minimal step
    private CanvasLayer? _canvas;                // Attach's HUD layer, where a Minimal step builds the text block late
    private int _textSlot;                       // the text block's place in that layer's draw order
    private bool _textBlockOption;               // TextBlockEnabled as Attach read it: the text block in Full
    private HudMode _hudMode = HudMode.Full;     // SetHudMode: the outside views' HUD mode
    private HudLayout? _layout;                  // SetHudLayout: where the dials, tape and plate stand; null is the original's place
    private bool _layoutEditing;                 // OpenLayoutEditor: the editor stands over this pane
    private bool _shown = true;                  // SetVisible: off in a cutscene and in photo mode
    private bool _instrumentsShown = true;       // SetInstrumentsVisible: off under --debug-spectate
    private bool _spectatorView;                 // SetSpectatorView: on while a race pane spectates
    private bool _leaveOffered;                  // DrawAutoDock: a leave offer stands, which a spectator's view keeps up
    private bool _cockpitView;                   // the cockpit interior is on the screen this frame
    private (bool OwnTape, bool Gauge, bool Ring) _instruments; // FollowInstruments: the two instrument options
    private bool _throttlePlateShown;            // SetThrottlePlateShown: the Game Options box, off by default
    private float _textScale = -1f;              // last applied HudMetrics scale (window and pane)
    private float _textLeft = -1f;               // last applied reading-box left edge (0 at 16:9)
    private float _damageFlash;                  // s left on the impact line
    private string _damageFlashText = "";
    private float _reticleDist = ReticleDefaultSpeed * ReticleFlightTime; // m, the pipper's smoothed range
    private float _reticleRate;                  // m/s the pipper's range is currently closing at

    // The gungauge / missilegauge state, pushed to GaugeCluster each frame. Persistent objects
    // mutated in place (the belt-fraction lists too) so the readout costs no per-frame allocation.
    // Null until Bind runs, and only for a system the plane actually carries.
    private GaugeCluster.WeaponGauge? _gunGauge;
    private GaugeCluster.WeaponGauge? _missileGauge;

    /// <summary>Whether a pilot pane in the Full HUD mode builds the flight text block, read by every
    /// <see cref="Attach"/>, so it reaches each splitscreen pane alike. Off in a shipped default,
    /// since the original draws no such readout, and off under <c>--det</c>, which reads no saved
    /// option. ⚠ No screen writes this. The options file's <c>flightTextBlock</c> key and
    /// <c>--hud-text</c> are its two sources, both read once at boot. Minimal shows the block
    /// whatever this says, and None hides it.</summary>
    public static bool TextBlockEnabled { get; set; }

    /// <summary>What the layout editor's preview draws with no plane flying: level flight due north at
    /// <see cref="PreviewAltitudeM"/> and <see cref="PreviewSpeedMps"/>, half throttle, nitro charged.</summary>
    public static FlightHudState PreviewState => new()
    {
        Position = new Vector3(0f, PreviewAltitudeM, 0f),
        SpeedMps = PreviewSpeedMps,
        ThrottleCommand = 0.5f,
        AvailableLoadFactor = GaugeCluster.StallWarnLoadFactor,
        Attitude = Basis.Identity,
        RenderPose = Transform3D.Identity,
        NitroInstalled = true,
        NitroChargeFrac = 1f,
    };

    /// <summary>Whether the caller should compute a pipper feed at all. Resolving the selected
    /// group's muzzle midpoint reads a world transform per barrel, which an aircraft drawing no
    /// reticle must not pay every rendered frame.</summary>
    public bool DrawsReticle => Reticle != null;

    /// <summary>Whether there is a text block on screen to fill: one is built and the visibility pass
    /// shows it. The lines it composes cost real work to gather: the damage ledger's summary walks
    /// and joins every hurt zone. A pane with no shown text block must not be asked for them.</summary>
    public bool DrawsTextBlock => _text is { Visible: true };

    /// <summary>Whether the stunt run's status line has to come through
    /// <see cref="FlightHudState.StuntStatusLine"/>: only where there is a text block to hold it
    /// and no run HUD, which normally carries it instead.</summary>
    public bool NeedsStuntStatusLine => DrawsTextBlock && StuntRun == null;

    /// <summary>The outside views' HUD mode, see <see cref="SetHudMode"/>.</summary>
    public HudMode HudMode => _hudMode;

    /// <summary>The HUD layout the dials, tape and plate stand by, see <see cref="SetHudLayout"/>.</summary>
    public HudLayout? Layout => _layout;

    /// <summary>Whether the HUD layout editor stands over this pane, see <see cref="OpenLayoutEditor"/>.</summary>
    public bool LayoutEditing => _layoutEditing;

    /// <summary>Whether the layout editor can open over this pane. Its HUD layer is built and shown, and
    /// no cutscene, photo mode or spectator's view has taken the HUD off.</summary>
    public bool CanHostLayoutEditor => _canvas is { Visible: true } && _shown && !_spectatorView;

    /// <summary>Whether the pane shows a spectator's view, see <see cref="SetSpectatorView"/>.</summary>
    public bool SpectatorView => _spectatorView;

    /// <summary>The throttle plate switch, see <see cref="SetThrottlePlateShown"/>.</summary>
    public bool ThrottlePlateShown => _throttlePlateShown;

    /// <summary>Height over ground from the last <see cref="StepAgl"/>, or
    /// <see cref="float.MaxValue"/> where the ray reached nothing (or there are no dials to hold
    /// it). The flight telemetry line reads it back out.</summary>
    public float AglMeters => Gauges?.AglMeters ?? float.MaxValue;

    // Whether the HUD mode shows the text block in an outside view: the option's own answer in
    // Full, always in Minimal, never in None.
    private bool TextBlockInMode => _hudMode == HudMode.Minimal || (_hudMode == HudMode.Full && _textBlockOption);

    /// <summary>The altimeter's LOW ALT ray, decoupled from <see cref="Gauges"/>: height above
    /// whatever it hits, or <see cref="float.MaxValue"/> off a clear ray. Static so CSVM.Tests
    /// (FlightHudMappingTests) can drive it off a synthetic <see cref="IWorldQuery"/> with no
    /// dial Control in the process.</summary>
    public static float ComputeAgl(IWorldQuery world, Vector3 position, Godot.Collections.Array<Rid>? exclude) =>
        world.Ray(position, position + Vector3.Down * AglRayLength, CollisionLayers.WorldAndAircraft,
            exclude, out var report)
            ? position.Y - report.Position.Y
            : float.MaxValue;

    /// <summary>Whether the STALL lamp should light: the flight model's own warning, gated off
    /// while the plane is crashed, halted or pinned by the weapon lab (a held plane sits at 0 m/s,
    /// below every stall speed, but it is pinned, not stalling). Static so CSVM.Tests
    /// (FlightHudMappingTests) can assert the gate directly.</summary>
    public static bool ComputeStallWarning(in FlightHudState state) =>
        !state.Crashed && !state.Halted && !state.Held && state.StallWarned;

    /// <summary>Whether the auto-dock prompt should stand this frame: the approach table's offer,
    /// gated off while the plane is crashed, halted or pinned by the weapon lab, none of which can
    /// answer the offer. Whether there is WORDING to draw is <see cref="AutoLandPrompt"/>'s. Static
    /// so CSVM.Tests can assert the gate directly.</summary>
    public static bool ShowsAutoLandPrompt(in FlightHudState state) =>
        !state.Held && !state.Crashed && !state.Halted && state.AutoLandOffered;

    /// <summary>Whether the respawn prompt should stand this frame: a crashed pilot the button can
    /// still bring back, with no board up over the wreck. The two prompts are exclusive by these
    /// gates, which is why they share a footing. Whether there is WORDING to draw is
    /// <see cref="RespawnPrompt"/>'s. Static so CSVM.Tests can assert the gate directly.</summary>
    public static bool ShowsRespawnPrompt(in FlightHudState state) =>
        state.Crashed && !state.Halted && state.RespawnOffered;

    /// <summary>The speedometer's mph conversion. Static so CSVM.Tests can assert it as a number
    /// rather than through a formatted string.</summary>
    public static float MphFromSpeedMps(float speedMps) => speedMps * 2.23694f;

    /// <summary>The altimeter's feet conversion off the drawn world Y. Static so CSVM.Tests can
    /// assert it as a number rather than through a formatted string.</summary>
    public static float FeetFromWorldY(float y) => y * 3.28084f;

    /// <summary>The auto-land prompt for a seat holding <paramref name="bindings"/>: the message
    /// table's own wording with the control of the seat's active <paramref name="side"/> in the
    /// <c>%1</c> slot, "Click" for a mouse button and "Press" otherwise, and empty when nothing is
    /// bound (docs/formats/anim-definitions/cutscenes.md). Which binding a side names, and the
    /// fallback to the other side, belong to <see cref="ActiveDevice.PromptBinding"/>; what draws in
    /// the slot, words or a glyph, belongs to <see cref="ControlLine"/>.</summary>
    public static ControlLine ComposeAutoLandPrompt(Messages? strings, IReadOnlyList<Binding> bindings,
        bool readsKeyboard, DeviceSide side, bool onStick = false)
    {
        if (ActiveDevice.PromptBinding(bindings, side, readsKeyboard, onStick) is not { } binding)
        {
            return ControlLine.Empty;
        }

        string key = binding.Control.Kind == ControlKind.Mouse ? AutoLandClickKey : AutoLandPressKey;
        string template = strings?.Get(key) ?? key;
        return ControlLine.Compose(template == key ? AutoLandFallbackTemplate : template, binding);
    }

    /// <summary>The respawn prompt for a seat holding <paramref name="bindings"/>, in remake-only
    /// wording. The control of the seat's active <paramref name="side"/> fills the <c>%1</c> slot,
    /// "Click" for a mouse button and "Press" otherwise. It is empty when nothing that side can
    /// reach is bound. Which binding a side names, and the fallback to the other side, belong to
    /// <see cref="ActiveDevice.PromptBinding"/>.</summary>
    public static ControlLine ComposeRespawnPrompt(IReadOnlyList<Binding> bindings, bool readsKeyboard,
        DeviceSide side, bool onStick = false, string? press = null, string? click = null)
    {
        if (ActiveDevice.PromptBinding(bindings, side, readsKeyboard, onStick) is not { } binding)
        {
            return ControlLine.Empty;
        }

        return ControlLine.Compose(
            binding.Control.Kind == ControlKind.Mouse ? click ?? RespawnClickTemplate : press ?? RespawnPressTemplate, binding);
    }


    /// <summary>The leave prompt for a seat holding the auto-land <paramref name="bindings"/>, worded and
    /// filled as <see cref="ComposeRespawnPrompt"/> is.</summary>
    public static ControlLine ComposeLeavePrompt(IReadOnlyList<Binding> bindings, bool readsKeyboard,
        DeviceSide side, bool onStick = false) =>
        ComposeRespawnPrompt(bindings, readsKeyboard, side, onStick, LeavePressTemplate, LeaveClickTemplate);

    /// <summary>The gun gauge's selected-slot readout: the SELECTED firable group's ammo and short
    /// weapon name and the belt fraction per firable group (<paramref name="slotsOut"/>, cleared
    /// and refilled, the reused instance list a live gauge pushes each frame). Static and
    /// Loadout-free so CSVM.Tests (FlightHudMappingTests) can drive it off bare
    /// <see cref="GunGroup"/>s with no bound plane.</summary>
    public static GunGaugeReadout ComputeGunGauge(IReadOnlyList<GunGroup> firableGuns, int gunSel, List<float> slotsOut)
    {
        slotsOut.Clear();
        GunGroup? selected = null;
        int firable = firableGuns.Count;
        // Indexed, here and in ComputeMissileGauge: a foreach over the interface allocates its enumerator every frame.
        for (int i = 0; i < firable; i++)
        {
            var g = firableGuns[i];
            slotsOut.Add(g.Capacity > 0 ? (float)g.Ammo / g.Capacity : 0f);
            if (i == gunSel)
            {
                selected = g;
            }
        }
        int selectedIndex = firable > 0 ? Mathf.Clamp(gunSel, 0, firable - 1) : 0;
        return new GunGaugeReadout(firable, selectedIndex, selected?.Ammo ?? 0, selected?.Weapon.Name ?? "");
    }

    /// <summary>The missile gauge's selected-slot readout: the SELECTED pylon's rounds are its OWN,
    /// per-pylon (the original's Warhawk gauge shows BOOM 3, not a 24-round sum across pylons).
    /// ⚠ <paramref name="slotsOut"/> is indexed by PYLON NUMBER, not position in the compacted
    /// <paramref name="hardpoints"/> list, a partial stock fit leaves gaps at the unfitted
    /// physical positions. Static so CSVM.Tests can drive it off bare <see cref="Hardpoint"/>s.</summary>
    public static MissileGaugeReadout ComputeMissileGauge(IReadOnlyList<Hardpoint> hardpoints, int pylonSelect,
        List<float> slotsOut)
    {
        if (hardpoints.Count == 0)
        {
            return default;
        }
        int sel = Mathf.Clamp(pylonSelect, 0, hardpoints.Count - 1);
        var selectedHp = hardpoints[sel];
        slotsOut.Clear();
        for (int i = 0; i < GaugeCluster.HardpointRingSize; i++)
        {
            slotsOut.Add(0f);
        }
        for (int i = 0; i < hardpoints.Count; i++)
        {
            var h = hardpoints[i];
            slotsOut[h.Index - 1] = h.Capacity > 0 ? (float)h.Ammo / h.Capacity : 0f;
        }
        return new MissileGaugeReadout(true, selectedHp.Index - 1, selectedHp.Ammo, selectedHp.Weapon.Name);
    }

    /// <summary>Frees <paramref name="node"/> when it has no parent and answers null, or answers it
    /// unchanged. A parented node belongs to whatever holds it.</summary>
    public static T? Loose<T>(T? node, bool freeNow)
        where T : Node
    {
        if (node == null || !GodotObject.IsInstanceValid(node) || node.GetParent() != null)
        {
            return node;
        }
        if (freeNow)
        {
            node.Free();
        }
        else
        {
            node.QueueFree();
        }
        return null;
    }

    /// <summary>Builds the parts that need no game data and attaches them to <paramref name="canvas"/>,
    /// the layout editor's flight-less preview and the HUD suites' panes. Nothing binds or steps them,
    /// so each is processing-off and draws as built.</summary>
    public FlightHud AttachBare(CanvasLayer canvas)
    {
        Compass = new CompassTape { ProcessMode = Node.ProcessModeEnum.Disabled };
        Tape = HeadingTape.Build();
        Horizon = HorizonGauge.Build();
        Gauges = new GaugeCluster { ProcessMode = Node.ProcessModeEnum.Disabled };
        ThrottlePlate = ThrottlePlate.Build();
        Reticle = new ImpactReticle { ProcessMode = Node.ProcessModeEnum.Disabled };
        TargetHud = new TargetHud { ProcessMode = Node.ProcessModeEnum.Disabled };
        foreach (var part in new Control?[] { Tape, Horizon, ThrottlePlate })
        {
            if (part != null)
            {
                part.ProcessMode = Node.ProcessModeEnum.Disabled;
            }
        }

        Attach(canvas, canvas, null, null);
        return this;
    }

    /// <summary>One pilot pane's compass, heading tape, horizon gauge, dial cluster and throttle plate,
    /// built from <paramref name="planeName"/>'s gauges subtree in <paramref name="planes"/> and the
    /// chapter's HUD textures. A flight and the layout editor's preview build them here alike.</summary>
    public void BuildReadouts(GameZ planes, TextureArchive textures, string planeName, IReadOnlyList<DestroyablePart> parts)
    {
        Compass = CompassTape.Build(textures);
        Tape = HeadingTape.Build();
        Horizon = HorizonGauge.Build();
        Gauges = GaugeCluster.Build(planes, planeName, textures, parts);
        ThrottlePlate = ThrottlePlate.Build();
    }

    /// <summary>Builds the parts the layout editor's flight-less preview places, attaches them to
    /// <paramref name="canvas"/> and draws <see cref="PreviewState"/>. With <paramref name="plane"/>
    /// the instruments build as a flight builds them, the weapon gauges reading its stock fit full.
    /// Without it, or where its data fails, the compass and dials are blank. Every part steps
    /// itself, so it stands in the slot <see cref="SetHudLayout"/> gives it.</summary>
    public FlightHud AttachPreview(CanvasLayer canvas, PreviewPlane? plane)
    {
        if (plane == null || !BuildPreviewReadouts(plane))
        {
            Tape = HeadingTape.Build();
            Horizon = HorizonGauge.Build();
            ThrottlePlate = ThrottlePlate.Build();
        }

        // ⚠ Do not let a bare compass or cluster step, where the data built none. Neither has art, and
        // a stepped bare tape draws from null textures.
        Compass ??= new CompassTape { ProcessMode = Node.ProcessModeEnum.Disabled };
        Gauges ??= new GaugeCluster { ProcessMode = Node.ProcessModeEnum.Disabled };

        Reticle = new ImpactReticle { ProcessMode = Node.ProcessModeEnum.Disabled };
        TargetHud = new TargetHud { ProcessMode = Node.ProcessModeEnum.Disabled };
        Attach(canvas, canvas, null, null);
        Draw(PreviewState);
        return this;
    }

    /// <summary>Builds the text block and parents every readout onto <paramref name="canvas"/> in
    /// the shipped draw order. The flight node still owns <paramref name="versusStatus"/> and
    /// <paramref name="scoreboard"/>, threaded through because their z-order slots sit INSIDE this
    /// order. ⚠ <paramref name="messages"/> takes the message stack and must be a layer of its own.
    /// The crash camera hides the HUD layer, and the original shows the stack over that cut.</summary>
    public void Attach(CanvasLayer canvas, CanvasLayer messages, Node? versusStatus, Node? scoreboard)
    {
        _canvas = canvas;
        _textSlot = canvas.GetChildCount();
        _textBlockOption = TextBlockEnabled;
        if (TextBlockInMode)
        {
            BuildTextBlock();
        }
        if (Compass != null)
            canvas.AddChild(Compass);
        if (Tape != null)
            canvas.AddChild(Tape);
        if (Gauges != null)
            canvas.AddChild(Gauges);
        if (ThrottlePlate != null)
            canvas.AddChild(ThrottlePlate);
        if (Horizon != null)
            canvas.AddChild(Horizon);
        if (Reticle != null)
            canvas.AddChild(Reticle); // gun aiming pipper, over the dials, under the text/marker
        if (StuntRun != null)
            canvas.AddChild(StuntRun); // stunt run status + banners, drawn on top of the dials
        MessageStack = new HudMessages
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            FocusMode = Control.FocusModeEnum.None,
        };
        messages.AddChild(MessageStack); // the kill/mission message stack, top centre over the dials
        CrashPrompt = new PromptLine
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            FocusMode = Control.FocusModeEnum.None,
        };
        messages.AddChild(CrashPrompt); // the respawn prompt, under the crash notice it answers
        AutoDock = new PromptLine
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            FocusMode = Control.FocusModeEnum.None,
        };
        canvas.AddChild(AutoDock); // the auto-dock prompt, centred below the message stack
        if (versusStatus != null)
            canvas.AddChild(versusStatus); // versus match status line
        if (TargetHud != null)
            canvas.AddChild(TargetHud); // targeting HUD: selected target / --debug-markers
        if (scoreboard != null)
            canvas.AddChild(scoreboard); // end-of-run results, drawn over everything
        if (FontTest != null)
            canvas.AddChild(FontTest); // --hud-font-test: the bitmap-font proof overlay
        FollowInstruments();
    }

    /// <summary>The order d-pad, built onto the HUD layer the first time it is asked for. Null on a pane
    /// <see cref="Attach"/> never reached.</summary>
    public OrderPadHud? AttachOrderPad()
    {
        if (OrderPadHud == null && _canvas != null)
        {
            OrderPadHud = new OrderPadHud
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                FocusMode = Control.FocusModeEnum.None,
            };
            _canvas.AddChild(OrderPadHud);
            ApplyVisibility();
        }

        return OrderPadHud;
    }

    /// <summary>The relaunch offer, built onto the message stack's layer the first time it is asked
    /// for: the crash camera hides the HUD layer. Null on a pane <see cref="Attach"/> never reached.</summary>
    public RelaunchHud? AttachRelaunch()
    {
        if (RelaunchHud == null && MessageStack?.GetParent() is { } messages)
        {
            RelaunchHud = new RelaunchHud
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                FocusMode = Control.FocusModeEnum.None,
            };
            messages.AddChild(RelaunchHud);
            ApplyVisibility();
        }

        return RelaunchHud;
    }

    /// <summary>Frees every readout assembly built that <see cref="Attach"/> never parented, and
    /// drops the reference. An aircraft removed before its first frame in the tree leaves all
    /// of them loose, and no canvas teardown reaches a node with no parent.</summary>
    public void DiscardUnattached(bool freeNow)
    {
        Compass = Loose(Compass, freeNow);
        Tape = Loose(Tape, freeNow);
        Horizon = Loose(Horizon, freeNow);
        Gauges = Loose(Gauges, freeNow);
        ThrottlePlate = Loose(ThrottlePlate, freeNow);
        Reticle = Loose(Reticle, freeNow);
        StuntRun = Loose(StuntRun, freeNow);
        TargetHud = Loose(TargetHud, freeNow);
        FontTest = Loose(FontTest, freeNow);
    }

    /// <summary>Binds the two weapon gauges to their persistent state, only for a system this
    /// plane actually carries, which is what the two counts decide.</summary>
    public void BindWeaponGauges(int firableGunCount, int hardpointCount)
    {
        if (Gauges == null)
        {
            return;
        }
        if (firableGunCount > 0)
        {
            _gunGauge = new GaugeCluster.WeaponGauge { Slots = _gunGaugeSlots };
            Gauges.GunGauge = _gunGauge;
        }
        if (hardpointCount > 0)
        {
            _missileGauge = new GaugeCluster.WeaponGauge { Slots = _missileGaugeSlots };
            Gauges.MissileGauge = _missileGauge;
        }
    }

    /// <summary>One rendered frame of the whole pilot HUD.</summary>
    public void Draw(in FlightHudState state)
    {
        if (Compass != null)
            Compass.HeadingDeg = state.HeadingDeg;
        var attitude = GaugeCluster.HorizonAngles(state.Attitude);
        var bearing = TargetBearing(state.Position);
        if (Tape != null)
        {
            Tape.HeadingDeg = state.HeadingDeg;
            Tape.Target = bearing;
        }
        if (Horizon != null)
        {
            Horizon.Attitude = attitude;
            Horizon.HeadingDeg = state.HeadingDeg;
            Horizon.Target = bearing;
        }
        if (TargetHud != null)
        {
            TargetHud.PlanePos = state.Position;
            TargetHud.HeadingDeg = state.HeadingDeg;
            TargetHud.RenderPose = state.RenderPose;   // where the spyglass eye stands, and its roll
        }
        float mph = MphFromSpeedMps(state.SpeedMps);
        float ft = FeetFromWorldY(state.Position.Y);
        if (Gauges != null)
        {
            Gauges.SpeedMph = mph;
            Gauges.AltitudeFt = ft;
            Gauges.StallWarning = ComputeStallWarning(in state);
            Gauges.AvailableLoadFactor = state.AvailableLoadFactor;
            Gauges.NitroInstalled = state.NitroInstalled;
            Gauges.NitroBoosting = state.NitroBoosting;
            Gauges.NitroChargeFrac = state.NitroChargeFrac;
            Gauges.HeadingDeg = state.HeadingDeg;
            (Gauges.HorizonPitchRad, Gauges.HorizonRollRad) = attitude;
        }
        if (ThrottlePlate != null)
            ThrottlePlate.Lever = state.ThrottleCommand;
        // Feeds the weapon gauges (if built) and the text readout (if built), both draw from the
        // live loadout, so this runs whenever there is one, independent of the dial cluster.
        UpdateWeaponGauges(in state);
        // Points the gun pipper at 0.5 s of the selected group's flight, on the nose axis.
        UpdateReticle(in state);
        DrawAutoDock(ShowsAutoLandPrompt(in state), state.AutoLandLeaves);
        if (CrashPrompt != null)
        {
            CrashPrompt.Prompt = ShowsRespawnPrompt(in state) ? RespawnPrompt : ControlLine.Empty;
        }
        UpdateTextBlock(in state, mph, ft);
    }

    /// <summary>Show or hide everything this pane draws for its pilot: the dial cluster, the
    /// compass tape, the reticle, the text block and the marker/target HUD. A cutscene hides the
    /// lot, and so does photo mode, since instruments belonging to an aircraft you are looking at
    /// from outside are noise in a picture (BL-429).
    /// ⚠ Not what <c>--debug-spectate</c> wants: that mode keeps the marker HUD
    /// deliberately, so it calls <see cref="SetInstrumentsVisible"/> instead.</summary>
    public void SetVisible(bool visible)
    {
        _shown = visible;
        ApplyVisibility();
    }

    /// <summary>Show or hide the two COCKPIT readouts alone, leaving the marker HUDs and the text
    /// block where they are. The instruments belong to an aircraft nobody is flying under
    /// <c>--debug-spectate</c>, while the marker HUD is the whole point of that mode.</summary>
    public void SetInstrumentsVisible(bool visible)
    {
        _instrumentsShown = visible;
        ApplyVisibility();
    }

    /// <summary>A spectator's view: every readout and the message stack off, the stunt run HUD
    /// and a leave offer's auto-dock line alone left up. A race pane spectating keeps its race clock that way. <see cref="SetVisible"/>
    /// still hides the run HUD too.</summary>
    public void SetSpectatorView(bool on)
    {
        _spectatorView = on;
        ApplyVisibility();
    }

    /// <summary>The auto-dock line alone: <see cref="Draw"/>'s, and a race spectator's whose full draw stops with its
    /// aeroplane gone. <paramref name="leaves"/> words it as leaving.</summary>
    public void DrawAutoDock(bool offered, bool leaves)
    {
        if (AutoDock == null)
            return;
        AutoDock.Prompt = !offered ? ControlLine.Empty : leaves ? LeavePrompt : AutoLandPrompt;
        if (_leaveOffered != (offered && leaves))
        {
            _leaveOffered = offered && leaves;
            ApplyVisibility();
        }
    }

    /// <summary>The Game Options throttle plate switch, live mid-flight. The plate is built for every
    /// pilot pane and drawn only while this is on, so an unticked box changes no pixel.</summary>
    public void SetThrottlePlateShown(bool on)
    {
        _throttlePlateShown = on;
        ApplyVisibility();
    }

    /// <summary>Follows the Instruments and Horizon Gauge options (<see cref="InstrumentsSetting"/>,
    /// <see cref="HorizonGaugeSetting"/>), every frame. They choose the heading tape and the gauge. No tape
    /// draws while the gauge carries its ring.</summary>
    public void FollowInstruments()
    {
        var now = (InstrumentsSetting.OwnDrawn && Tape != null, HorizonGaugeSetting.Drawn && Horizon != null,
            HorizonGaugeSetting.Ring && Horizon != null);
        if (_instruments == now)
        {
            return;
        }

        _instruments = now;
        ApplyVisibility();
    }

    /// <summary>The outside views' HUD mode (<see cref="HudModeSetting"/>), followed every frame.
    /// Full draws every part. Minimal takes the dials, tape and
    /// plate off and shows the text block, built here the first time. None leaves the pipper, the
    /// lead marker, the messages and the prompts. The cockpit view ignores it, as
    /// <see cref="SetCockpitView"/> rules.</summary>
    public void SetHudMode(HudMode mode)
    {
        if (_hudMode == mode)
        {
            return;
        }
        _hudMode = mode;
        if (_text == null && _canvas != null && TextBlockInMode)
        {
            BuildTextBlock();
        }
        ApplyVisibility();
    }

    /// <summary>The HUD layout (<see cref="HudLayoutSetting"/>, placed by <see cref="HudLayoutPlacement"/>),
    /// followed every frame. Null is the original's placement, which moves no pixel. It applies in the
    /// outside views; the cockpit view draws none of the three.</summary>
    public void SetHudLayout(HudLayout? layout)
    {
        if (ReferenceEquals(_layout, layout))
        {
            return;
        }

        _layout = layout;
        if (Gauges != null)
            Gauges.Layout = layout;
        if (Compass != null)
            Compass.Layout = layout;
        if (Tape != null)
            Tape.Layout = layout;
        if (Horizon != null)
            Horizon.Layout = layout;
        if (ThrottlePlate != null)
        {
            ThrottlePlate.Layout = layout;
            ThrottlePlate.QueueRedraw();   // the plate repaints only on a lever or size change
        }
    }

    /// <summary>Parents <paramref name="editor"/> over this pane's HUD. The dials, tape and plate then
    /// show whatever the mode, the view and the plate's box say, so every element can be placed.</summary>
    public void OpenLayoutEditor(Control editor)
    {
        _layoutEditing = true;
        _canvas?.AddChild(editor);
        ApplyVisibility();
    }

    /// <summary>Takes <paramref name="editor"/> off this pane and gives the parts their own visibility back.</summary>
    public void CloseLayoutEditor(Control editor)
    {
        _layoutEditing = false;
        if (_canvas != null && editor.GetParent() == _canvas)
        {
            _canvas.RemoveChild(editor);
        }

        ApplyVisibility();
    }

    /// <summary>Posts <paramref name="kind"/>'s line (<see cref="HudLayoutSetting.Line"/>) into this
    /// pane's message stack, the answer to a saved layout edit.</summary>
    public void PostHudLayout(HudLayoutKind kind) =>
        MessageStack?.Post(HudLayoutSetting.Line(kind), HudMessages.Side.Neutral);

    /// <summary>Posts <paramref name="mode"/>'s line (<see cref="HudModeSetting.Line"/>) into this
    /// pane's message stack, the answer to one press of the HUD mode step.</summary>
    public void PostHudMode(HudMode mode) => MessageStack?.Post(HudModeSetting.Line(mode), HudMessages.Side.Neutral);

    /// <summary>Whether the cockpit interior is on the screen this frame. Its own panel carries
    /// the dials, so the screen-space dials, the compass tape and the text block come off while it
    /// is. The pipper and the marker HUDs stay, since the panel has no counterpart for them. It is keyed
    /// to the frame's pose, the rule the interior itself follows. A look-behind or a held
    /// numpad view therefore brings the overlay back with the outside camera. Independent of the three
    /// switches above: leaving the cockpit never overrides a cutscene's or photo mode's hide.</summary>
    public void SetCockpitView(bool cockpitView)
    {
        if (_cockpitView == cockpitView)
        {
            return;
        }
        _cockpitView = cockpitView;
        ApplyVisibility();
    }

    /// <summary>The altimeter's LOW ALT feed: one ray straight down per physics frame, through the
    /// same world+aircraft mask and self-exclusion every other aircraft query uses.</summary>
    public void StepAgl(IWorldQuery world, Vector3 position, Godot.Collections.Array<Rid>? exclude)
    {
        if (Gauges == null)
        {
            return;
        }
        Gauges.AglMeters = ComputeAgl(world, position, exclude);
    }

    /// <summary>Raises the impact line on the text block for <see cref="DamageFlashTime"/>
    /// seconds. A second hit restarts the window rather than queueing behind it.</summary>
    public void Flash(string text)
    {
        _damageFlashText = text;
        _damageFlash = DamageFlashTime;
    }

    /// <summary>Counts the flash down by <paramref name="wallDt"/> and returns the impact line to
    /// show this frame, or null once it is spent. Wall time, not sim time, so a halted session
    /// does not burn the window off while nothing is drawn; halted or crashed also freezes the
    /// countdown outright rather than merely hiding the line. Public so CSVM.Tests
    /// (FlightHudMappingTests) can drive the countdown with no text Control in the process.</summary>
    public string? AdvanceDamageFlash(float wallDt, bool halted, bool crashed)
    {
        if (halted || crashed || _damageFlash <= 0f)
        {
            return null;
        }
        _damageFlash -= wallDt;
        return _damageFlashText;
    }

    /// <summary>Blinks the damage dial's struck zone, the readout half of one hit landing.</summary>
    public void OnPartDamage(string part) => Gauges?.OnPartDamage(part);

    /// <summary>Back to a healthy airframe's readouts: the dial blink timers cleared and no impact
    /// line pending. What a respawn calls.</summary>
    public void Reset()
    {
        Gauges?.Reset();
        _damageFlash = 0f;
    }

    /// <summary>The flight text block's lines in the shipped order: speed/altitude/throttle, then
    /// whichever of the stall, damage flash, damage summary, stunt status and paused lines apply.
    /// Neither prompt is one of them; each is its own centred line (<see cref="AutoDock"/>,
    /// <see cref="CrashPrompt"/>). Returns the reused instance list, valid until the next call.
    /// Public so CSVM.Tests can assert the ordering with no text Control in the process, off the
    /// numbers <see cref="MphFromSpeedMps"/> and <see cref="FeetFromWorldY"/> already expose.</summary>
    public List<string> ComposeTextLines(in FlightHudState state, float mph, float ft, bool wide)
    {
        _textLines.Clear();
        string speedAlt = Lines.Format("hud.speed_alt", mph, ft);
        string throttle = Lines.Format("hud.throttle", state.Throttle * 100);
        if (wide)
        {
            _textLines.Add(speedAlt);
            _textLines.Add(throttle);
        }
        else
        {
            _textLines.Add($"{speedAlt}   {throttle}");
        }
        if (!state.Held && state.Stalled)
            _textLines.Add(Lines.Text("hud.stalled"));
        if (AdvanceDamageFlash(state.WallDt, state.Halted, state.Crashed) is { } flashLine)
            _textLines.Add(flashLine);
        if (state.DamageSummary is { Length: > 0 } dmgSummary)
            _textLines.Add(Lines.Format("hud.damage", dmgSummary));
        // Fallback only: stunt run status normally lives in the run HUD.
        if (state.StuntStatusLine is { } stuntStatus)
            _textLines.Add(stuntStatus);
        if (state.Halted)
            _textLines.Add(Lines.Text("hud.paused"));   // the board's own menu says the rest
        return _textLines;
    }

    // Test-only: what a frame actually PUT ON SCREEN, rather than ComposeTextLines' return, which
    // a caller could compute correctly and never route to this control. Kept beside it rather than
    // hoisted, the same SA1202 trade FlightController.AutoLandPressed makes.
#pragma warning disable SA1201, SA1202
    internal string? DrawnText => _text?.Text;

    internal Label? TextBlock => _text;

    // The respawn prompt's own wording. Respawn is this port's action, so the install's table
    // carries no row for it. The shape is that table's all the same: a control name or a control
    // glyph fills the %1.
    private static string RespawnPressTemplate => Lines.Text("hud.respawn_press");

    private static string LeaveClickTemplate => Lines.Text("hud.leave_click");

    private static string LeavePressTemplate => Lines.Text("hud.leave_press");

    private static string RespawnClickTemplate => Lines.Text("hud.respawn_click");

#pragma warning restore SA1201, SA1202

    // Where a round of `weapon` fired from `origin` along `forward` (carrying `inheritVel`, the
    // plane's velocity) sits after travelling `distance` m of path, Ballistics.March, the SAME
    // integration ProjectilePool steps each round with, so the reticle and the rounds agree.
    private static Vector3 BallisticImpactPoint(WeaponDef weapon, Vector3 origin, Vector3 forward,
        Vector3 inheritVel, float distance)
    {
        // A fixed integration step rather than the sim's: no weapon a gun group can resolve carries
        // ACCELERATION or GRAVITY (the four accelerating defs of the 48 are rockets and a glide
        // bomb), so every marched round is a straight line, on which the step size cannot move the
        // endpoint, and a fixed step keeps the reticle from twitching with the frame rate.
        const float dt = 1f / 120f;
        return Ballistics.March(weapon, origin, forward, inheritVel, distance, dt);
    }

    // The selected target's direction from the aircraft on the heading tape's scale, and the colour its
    // brackets wear. Null with nothing selected.
    private (float Deg, Color Ink)? TargetBearing(Vector3 from) =>
        TargetHud is { Blinded: false, Selected: { } target }
            ? (CompassTape.ReadingDeg(target.Position - from), TargetHud.MarkerColor(target, TargetHud.OwnTeam))
            : null;

    // ⚠ Keep the text block at the slot Attach gave it, also when a Minimal step builds it late. It
    // draws under every readout Attach parented after it.
    private void BuildTextBlock()
    {
        // Sized with its first line of text by UpdateTextBlock, which reads the window it is drawn in.
        var text = new Label { Position = TextMargin };
        text.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.4f));
        text.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.7f));
        text.AddThemeConstantOverride("shadow_offset_y", 2);
        _text = text;
        _canvas!.AddChild(text);
        _canvas.MoveChild(text, Mathf.Min(_textSlot, _canvas.GetChildCount() - 1));
    }

    // The preview's instruments from the plane's data, false with a warning where it falls short. Only
    // the plane's own data is guarded: a failure there leaves the preview blank, never broken.
    private bool BuildPreviewReadouts(PreviewPlane plane)
    {
        if (plane.Planes.FindByName(plane.Name) == null)
        {
            Log.Warn("flight", $"hud layout preview: no '{plane.Name}' in the planes, so the dials stay blank");
            return false;
        }

        try
        {
            var parts = PlaneStats.Load(plane.Zrdr, plane.Name).DestroyableParts;
            var fit = StockLoadouts.Load().ForModel(plane.Name);
            var weapons = WeaponDefs.Load(plane.Zrdr);
            BuildReadouts(plane.Planes, plane.Textures, plane.Name, parts);
            if (fit != null)
            {
                FillPreviewGauges(fit, weapons);
            }

            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException or IOException
            or System.Text.Json.JsonException or FormatException or ArgumentException)
        {
            Log.Warn("flight", $"hud layout preview: '{plane.Name}' did not build ({e.Message}), so the dials stay blank");
            DiscardUnattached(freeNow: true);
            return false;
        }
    }

    // The weapon gauges as a flight shows the stock fit full, with the first gun group and the first
    // fitted pylon selected. The belt lists are filled as ComputeGunGauge and ComputeMissileGauge fill them.
    private void FillPreviewGauges(LoadoutDef fit, WeaponDefs weapons)
    {
        var guns = fit.Guns.Where(g => !g.Turret).ToList();
        var hp = fit.Hardpoints;
        var pylons = Enumerable.Range(0, hp?.Count ?? 0)
            .Where(i => !string.Equals(hp!.Stock[i], LoadoutChoice.None, StringComparison.OrdinalIgnoreCase)).ToList();
        BindWeaponGauges(guns.Count, pylons.Count);
        if (_gunGauge != null && weapons.Get(guns[0].WeaponId ?? StockLoadouts.GunWeaponId(guns[0].Caliber, guns[0].Ammo)) is { } gun)
        {
            _gunGauge.Type = gun.Name;
            _gunGauge.Count = Loadout.GunCapacity(guns[0], gun);
            _gunGaugeSlots.AddRange(guns.Select(_ => 1f));
        }

        if (_missileGauge != null && weapons.Get(hp!.Stock[pylons[0]]) is { } rocket)
        {
            _missileGauge.Selected = Loadout.PylonFillOrder[pylons[0]] - 1;
            _missileGauge.Type = rocket.Name;
            _missileGauge.Count = Loadout.PylonRounds(hp, pylons[0], rocket);
            _missileGaugeSlots.AddRange(Enumerable.Repeat(0f, GaugeCluster.HardpointRingSize));
            foreach (int i in pylons)
            {
                _missileGaugeSlots[Loadout.PylonFillOrder[i] - 1] = 1f;
            }
        }
    }

    // The switches composed onto each node. The cockpit view takes the overlay off and the spectate
    // switch the instruments. The spectator's view takes all but the run HUD and a leave offer's auto-dock line, and the session-level
    // hide takes everything. The HUD mode thins the overlay and the markers outside the cockpit only.
    private void ApplyVisibility()
    {
        bool readouts = _shown && !_spectatorView;
        bool overlay = readouts && !_cockpitView;
        // The layout editor shows what it places in any mode and view; false, it changes nothing.
        bool dials = (overlay && _hudMode == HudMode.Full) || (readouts && _layoutEditing);
        bool tape = dials && (!_instruments.Ring || _layoutEditing);
        if (Gauges != null)
            Gauges.Visible = dials && _instrumentsShown;
        if (ThrottlePlate != null)
            ThrottlePlate.Visible = dials && _instrumentsShown && (_throttlePlateShown || _layoutEditing);
        if (Reticle != null)
            Reticle.Visible = readouts && _instrumentsShown;
        if (Compass != null)
            Compass.Visible = tape && !_instruments.OwnTape;
        if (Tape != null)
            Tape.Visible = tape && _instruments.OwnTape;
        if (Horizon != null)
            Horizon.Visible = dials && _instrumentsShown && (_instruments.Gauge || _layoutEditing);
        if (_text != null)
            _text.Visible = overlay && TextBlockInMode;
        if (StuntRun != null)
            StuntRun.Visible = _shown;
        if (TargetHud != null)
        {
            TargetHud.Visible = readouts;
            TargetHud.Textless = HudModeSetting.Textless(_hudMode, _cockpitView);
        }
        if (MessageStack != null)
            MessageStack.Visible = readouts; // screen-space, so the cockpit panel does not replace it
        if (OrderPadHud != null)
            OrderPadHud.Visible = readouts; // a control prompt, which no cockpit panel carries
        if (AutoDock != null)
            AutoDock.Visible = readouts || (_shown && _leaveOffered);   // a message, not an instrument; a spectator may still leave
        if (CrashPrompt != null)
            CrashPrompt.Visible = readouts; // a cutscene and photo mode take it; the crash cut cannot
        if (RelaunchHud != null)
            RelaunchHud.Visible = readouts; // the crash prompt's twin, shown over the crash cut
    }

    // Feeds the two cockpit weapon gauges from the same live ammo the firing code draws down. With
    // `--infinite-ammo` the counters sit at capacity, so the gauges read full.
    private void UpdateWeaponGauges(in FlightHudState state)
    {
        if (state.Loadout is not { } loadout)
        {
            return;
        }

        var gun = ComputeGunGauge(loadout.FirableGuns, state.GunSelect, _gunGaugeSlots);
        if (_gunGauge != null)
        {
            _gunGauge.Selected = gun.Selected;
            _gunGauge.Count = gun.Ammo;
            _gunGauge.Type = gun.Type;
        }

        var missile = ComputeMissileGauge(loadout.Hardpoints, state.PylonSelect, _missileGaugeSlots);
        if (missile.HasHardpoints && _missileGauge != null)
        {
            _missileGauge.Selected = missile.Selected;
            _missileGauge.Count = missile.Ammo;
            _missileGauge.Type = missile.Type;
        }
    }

    // Points the gun pipper where the original points it: at the selected gun group's muzzle
    // midpoint, offset by ReticleFlightTime seconds of the round's flight, rate-smoothed. Decode:
    // docs/org/aim-assist.md "What the pipper follows".
    // ⚠ It marks the plane's NOSE axis, never the aim assist's line, the assist stays invisible
    // by design; do not make the pipper follow the assisted line instead.
    private void UpdateReticle(in FlightHudState state)
    {
        if (Reticle == null)
        {
            return;
        }
        // Hidden while crashed (the airframe is gone), a stale pipper must not hang in the sky,
        // and when there is nothing to aim, both of which arrive as a null group.
        if (state.ReticleGun is not { } sel)
        {
            Reticle.Active = false;
            return;
        }
        var origin = state.ReticleOrigin;

        // No weapon a gun group can resolve carries ACCELERATION or GRAVITY, so the straight line
        // IS the round's path (see Ballistics.cs).
        var inheritVel = state.InheritedVelocity;
        var nose = state.ReticleNose;
        float speed = sel.Weapon.Velocity ?? ReticleDefaultSpeed;
        var offset = (nose * speed + inheritVel) * ReticleFlightTime;
        float target = offset.Length();
        if (target < 1e-3f)
        {
            _reticleRate = 0f;
            Reticle.Active = false;
            return;
        }
        // Shares the rounds' own integration rather than growing a second copy of it.
        var marched = BallisticImpactPoint(sel.Weapon, origin, nose, inheritVel, target);
        // The range smoother: the closing rate builds at ReticleAccel, capped by the gap that is
        // left (so it eases in rather than overshooting), then the pipper sits at the smoothed
        // range along the same direction.
        var toward = marched - origin;
        float reach = toward.Length();
        if (reach < 1e-3f)
        {
            _reticleRate = 0f;
            Reticle.Active = false;
            return;
        }
        float gap = Mathf.Abs(_reticleDist - reach);
        float cap = gap >= ReticleFarGap ? ReticleFarRate : gap * ReticleRatePerGap;
        _reticleRate = Mathf.Min(_reticleRate + state.SimDt * ReticleAccel, cap);
        _reticleDist = Mathf.MoveToward(_reticleDist, reach, _reticleRate * state.SimDt);
        Reticle.ImpactPoint = origin + toward / reach * _reticleDist;
        Reticle.Active = true;
    }

    private void UpdateTextBlock(in FlightHudState state, float mph, float ft)
    {
        if (_text == null || !TextBlockInMode)
        {
            return;
        }
        // The text grows with the window and shrinks with a splitscreen pane, like every other HUD
        // element (HudMetrics); its margin follows the pane alone. Re-applied only on a change.
        float scale = HudMetrics.Scale(_text);
        float paneFactor = HudMetrics.PaneFactor(_text);
        // ⚠ x measures from the reading box, not the pane. On a wide full-screen view this block
        // would otherwise stand a screen away from its dials. The box's left edge is 0 at 16:9
        // and under, and in any split pane.
        float left = HudMetrics.ReadingBox(_text).Position.X;
        if (!Mathf.IsEqualApprox(scale, _textScale) || !Mathf.IsEqualApprox(left, _textLeft))
        {
            _textScale = scale;
            _textLeft = left;
            _text.AddThemeFontSizeOverride("font_size", Mathf.Max(8, Mathf.RoundToInt(RefTextFont * scale)));
            _text.Position = new Vector2(left + (TextMargin.X * paneFactor), TextMargin.Y * paneFactor);
        }
        // A splitscreen pane is WIDER than tall, so a height-scaled line would run into the
        // top-centre compass tape, ComposeTextLines' wide flag splits the throttle off.
        _text.Text = string.Join("\n", ComposeTextLines(in state, mph, ft, wide: paneFactor < 1f));
    }

    /// <summary>One frame's gun-gauge readout: how many firable groups exist, which belt index the
    /// arrow targets, and the selected group's ammo and short weapon name for the dial face.</summary>
    public readonly struct GunGaugeReadout
    {
        public GunGaugeReadout(int firableCount, int selected, int ammo, string type)
        {
            FirableCount = firableCount;
            Selected = selected;
            Ammo = ammo;
            Type = type;
        }

        public int FirableCount { get; }

        public int Selected { get; }

        public int Ammo { get; }

        public string Type { get; }
    }

    /// <summary>One frame's missile-gauge readout: whether the loadout carries any hardpoint at
    /// all, and the SELECTED pylon's belt index, ammo and short weapon name for the dial face.
    /// Default (<c>HasHardpoints</c> false) when the loadout carries none.</summary>
    public readonly struct MissileGaugeReadout
    {
        public MissileGaugeReadout(bool hasHardpoints, int selected, int ammo, string type)
        {
            HasHardpoints = hasHardpoints;
            Selected = selected;
            Ammo = ammo;
            Type = type;
        }

        public bool HasHardpoints { get; }

        public int Selected { get; }

        public int Ammo { get; }

        public string Type { get; }
    }

    /// <summary>A plane whose data the layout editor's preview builds its instruments from. Its stats and
    /// weapons load from <c>Zrdr</c>, its dials from <c>Planes</c> and a chapter's <c>Textures</c>.</summary>
    public sealed record PreviewPlane(GameZ Planes, TextureArchive Textures, ZrdrSet Zrdr, string Name);
}
