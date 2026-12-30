using System.Collections.Generic;
using System.Text;
using CSVM.Display;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Weapons;
using CSVM.UI.Boards;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Hud;

/// <summary>
/// The per-pane targeting HUD, built on every human pane in every flight session; <c>--vs</c>
/// players mark each other through it. It draws the pilot's sticky selection
/// (<see cref="Selected"/>) in the original's shape, brackets gated on the SELECTED GUN's reach
/// (<see cref="GunReaches"/>) and the label below. Off screen it draws the edge marker, whose
/// placement and clock bearing are <see cref="EdgeMarker"/>'s. Colour is the decoded
/// <c>Target::GetColor</c> (<see cref="MarkerColor"/>), and the fallback with no selection is
/// <see cref="TrackedHostile"/>. F16 or <c>--debug-markers</c> (<see cref="MarkAll"/>) widens it
/// to every live aircraft with a full identity string (<see cref="DebugTag"/>).
/// Decode: <see href="../../../../docs/org/targeting.md">org/targeting.md</see>.
/// </summary>
public sealed partial class TargetHud : Control
{
    /// <summary>Extra metres of authored gun range that keep the brackets on once they are on.
    /// Remake-only rule: the original re-runs its gate every frame with no memory. That strobes
    /// the box on a target sitting exactly at the reach boundary.</summary>
    public const float BracketHysteresis = 50f;

    /// <summary>This HUD's frame-callback priority, above every flight rig's default 0.
    /// ⚠ Keep it above them. An aeroplane writes its interpolated drawn pose inside its own
    /// callback, and the spyglass aims at the target's node: a HUD that ran first aimed at the new
    /// simulation pose on a frame with a physics step and at last frame's drawn pose on one
    /// without, and the picture stepped with the target in a turn.</summary>
    public const int AfterFlightRigs = 1;

    /// <summary>The least sonic or flash wash weight that hides the marker: the first the original's
    /// 32-level software blend paints any wash colour at. Remake-only rule: docs/org/targeting.md
    /// "Under a blinding wash".</summary>
    public const float BlindingFloor = 1f / 32f;

    /// <summary>Which pane this draws in (0-based), the identity <see cref="OwnTeam"/> falls
    /// back to with no aircraft bound.</summary>
    public int PlayerIndex;

    /// <summary>The pool whose registered aircraft the hostile tracker scans. Null leaves
    /// the tracker off; set, <see cref="UpdateHostile"/> re-selects the nearest live AI aircraft
    /// every frame, so a runtime spawn (generators) is picked up and a downed hostile drops
    /// without extra plumbing.</summary>
    public ProjectilePool? HostilePool;

    /// <summary><c>--debug-markers</c> at launch, <see cref="UI.Overlays.DebugMarkerToggle"/>'s F16 in
    /// flight: mark EVERY live aircraft in <see cref="HostilePool"/> instead of the single nearest
    /// hostile, red for a hostile team, blue for this pane's own side, each with its tag and slant
    /// range. A watching aid while the AI is being worked on (which of six planes is the one that
    /// flew off), off by default and never a gameplay feature: the shipped marker is one hostile.
    /// </summary>
    public bool MarkAll;

    /// <summary>A race pane's pilot labels. Every other live race pilot in <see cref="HostilePool"/>
    /// carries the marker's name line (<see cref="TargetPool.AircraftDisplayName"/>) in the friendly
    /// colour, on screen or at the edge. None of them is a target, so none takes brackets or the
    /// spyglass. Off everywhere but a race session.</summary>
    public bool RaceMarks;

    /// <summary>A Capture the Flag pane's passive marks, set by <c>FlagRuntime</c> and drawn while
    /// <see cref="Utils.FlagMarksSetting"/> is on. The flags and bases <see cref="Modes.FlagMarkers.Passive"/>
    /// keeps take a tag in their side's colour, read off <see cref="Own"/>'s objective feed. The
    /// selection is left to its own marker.</summary>
    public bool FlagMarks;

    /// <summary>This pane's own aircraft: the side every team test here runs against
    /// (<see cref="OwnTeam"/>), and the plane excluded from <see cref="MarkAll"/>'s sweep. Null
    /// marks everything the pool lists, which is what the suite wants and what a pane with no
    /// aircraft of its own (a spectator) should see.</summary>
    public FlightController? Own;

    /// <summary>The live per-zone fog band (near, far) the spyglass's range gate is derived from,
    /// or null on a pane with no weather bound, where the gate is its 2000 m cap alone.</summary>
    public System.Func<Vector2>? FogRange;

    /// <summary>The weight of this pane's sonic or flash wash this frame (<c>ScreenFlash.BlindingFor</c>,
    /// smoke excluded). Null on a pane with none bound, which is never blinded.</summary>
    public System.Func<float>? WashWeight;

    /// <summary>The hostile and destructive-objective colour, the decoded (200,0,0) in the HUD
    /// palette's desaturation.</summary>
    internal static readonly Color HudRed = new(1f, 0.55f, 0.55f);

    /// <summary>The friendly-target colour. In the decode a friendly is GREEN, not blue
    /// (docs/org/targeting.md "Colour"). This is its (0,255,0) in the HUD palette's desaturation, as
    /// <see cref="HudRed"/> is (200,0,0).</summary>
    internal static readonly Color HudGreen = new(0.6f, 1f, 0.6f);

    /// <summary>The label block's line pitch in reference pixels, for a caller sizing a surface
    /// the block is drawn into.</summary>
    internal static readonly float LabelPitchRef = RefLabelPitch;

    /// <summary>The step between two edge tags on one bearing, in reference pixels.</summary>
    internal static readonly float StaggerStepRef = RefStaggerStep;

    // 1440p reference metrics, scaled by HudMetrics.
    private const float RefOnScreenLift = 22f; // gap above a plane's own projected point
    private const float RefStaggerStep = 18f;  // --debug-markers: gap between two edge tags on one bearing

    // The off-screen marker's own decoded pixels (docs/org/spyglass.md). The arrowhead sits 20
    // back along the bearing and 5 to each side (0x006035e4 / 0x006036bc). Its label takes the
    // same 3-pixel gap a box's label does below the anchor in the pane's upper half (0x006035d0),
    // and 45 above it in the lower half (0x006082d4), which is three label lines.
    private const float RefHeadLen = 20f;
    private const float RefHeadHalf = 5f;
    private const float RefEdgeLabelUp = 45f;
    private const float RefShaftWidth = 2f;    // remake-only rule: the original draws a 1 px line sprite

    // The spyglass disc's own label rule: the three lines plus their 3-pixel gap must still fit
    // under the disc's bottom or the block flips above its top (0x006082d8 and the literal 0x2d).
    private const float RefDiscLabelBlock = 48f;
    private const float RefDiscRimWidth = 2f;  // remake-only rule, like the shaft: the original's is a 1 px circle
    private const int DiscSegments = 48;

    // The lead marker's own pixels, remake-only like the marker itself: the circle, its rim, and the
    // dotted line's dash, gap and width.
    private const float RefLeadRadius = 9f;
    private const float RefLeadRim = 2f;
    private const float RefLeadDash = 3f;
    private const float RefLeadGap = 9f;
    private const float RefLeadLine = 1.5f;
    private const float LeadFillAlpha = 0.25f;
    private const float LeadRimAlpha = 0.85f;
    private const float LeadLineAlpha = 0.3f;
    private const float LeadLineEdgeAlpha = 0.15f;

    // The selected target's marker: the original's own absolute pixel constants (0x00607a0c /
    // 0x00607a14 / 0x00607a10 and FUN_004574d0's label anchor). They are read at the 1440p
    // reference and scaled by HudMetrics like every other CSVM HUD element. The original never
    // scales its box. Scaling it is the remake-only rule docs/org/targeting.md records, because
    // 20 x 16 fixed pixels is nearly invisible on a modern display.
    private const float RefBracketHalfW = 10f;
    private const float RefBracketHalfH = 8f;
    private const float RefBracketArm = 4f;
    private const float RefBracketWidth = 2f;  // remake-only rule: the original draws 1 px line sprites
    private const float RefLabelGap = 3f;      // anchor = box bottom + 3
    private const float RefLabelPitch = 15f;   // the three lines' spacing
    private const float RefLabelBlock = 33f;   // the flip-above test: box bottom + 33 must still fit
    private const float RefLabelAbove = 30f;   // flipped, the block starts box top − 30

    private static readonly Color HudBlue = new(0.55f, 0.78f, 1f);

    // The lead marker's own colour, a neutral grey so it never reads as a target's marker.
    private static readonly Color LeadGray = new(0.78f, 0.78f, 0.78f);

    // Its dark edge, drawn around the grey rim and under the dotted line.
    private static readonly Color LeadEdge = new(0.12f, 0.12f, 0.12f);

    // The label's size, the chrome type scale's marker rung in the 1440p reference. The decoded
    // 15-pixel pitch below is what bounds it: a larger rung runs the three lines into each other.
    private static readonly float RefMarkerFont = ChromeType.InReference(ChromeSize.Label, HudMetrics.ReferenceHeight);

    private static readonly Color Shadow = new(0f, 0f, 0f, 0.75f);

    private readonly List<string> _labelLines = new();  // rebuilt per draw
    private readonly List<WorldMark> _drawn = new();    // rebuilt per draw
    private readonly Vector2[] _discPoints = new Vector2[DiscSegments];  // the mask, refilled per draw
    private readonly Vector2[] _discUvs = new Vector2[DiscSegments];

    private readonly AimCandidateSet _hostileScan = new(); // rebuilt per frame, aircraft list only
    private readonly List<(TargetRef Target, bool Friendly)> _marks = new(); // --debug-markers
    private readonly List<FlightController> _racePilots = new(); // RaceMarks, refilled per draw
    private readonly List<AimCandidate> _flagSites = new(); // FlagMarks, refilled per draw

    private Camera3D _camera = null!;
    private SpyglassView? _spyglass;
    private FlightController? _hostile;
    private string _hostileTag = "AI";
    private bool _bracketed;   // last frame's gate answer, for the hysteresis
    private object? _heldSubject;  // what the spyglass is holding, the clone at +0x20c
    private float _heldRadius;     // that subject's framing radius, measured once per hold
    private bool _marksInWorld;
    private (int? Armor, int Hull)? _read;  // what _readLine says, so a steady reading formats nothing
    private int _readStep;
    private string _readLine = "";

    /// <summary>This pane's own world pose, fed every frame by FlightController, the tracked
    /// hostile's clock bearing reads off it.</summary>
    public Vector3 PlanePos { get; set; }

    /// <summary>This pane's own nose heading, 0 = north (−Z), see <see cref="PlanePos"/>.</summary>
    public float HeadingDeg { get; set; }

    /// <summary>The pose this pane's aeroplane is DRAWN at, the render-interpolated one the chase
    /// camera follows. The spyglass eye stands on it and, for an aircraft target, rolls with it.
    /// ⚠ Not <see cref="PlanePos"/>'s sim pose. The picture's aim point comes off the same
    /// interpolation. An eye quantised to the physics tick against it is the shake
    /// <see cref="TargetPool.TryRenderPosition"/> keeps out of the markers.</summary>
    public Transform3D RenderPose { get; set; } = Transform3D.Identity;

    /// <summary>Whether this pane's spyglass is armed, <see cref="Spyglass.DefaultOn"/> at level
    /// load; the pilot's toggle flips it and every other gate is re-answered every frame regardless
    /// of it.</summary>
    public bool SpyglassOn { get; set; } = Spyglass.DefaultOn;

    /// <summary>Whether the flat draw keeps the selection's box, edge arrow and lead marker without
    /// text: the None HUD mode outside the cockpit (<c>FlightHud.SetHudMode</c>). Set, no
    /// label, other marker or spyglass is drawn, while selection, the hostile tracker and the bracket
    /// gate still run.</summary>
    public bool Textless { get; set; }

    /// <summary>Whether a sonic or flash wash blinds the pilot (<see cref="Blinds"/>). Set, the
    /// selection's box, label, lead marker and spyglass are not drawn, flat or in the headset. The
    /// selection, its gates and every other marker run on.</summary>
    public bool Blinded => WashWeight is { } weight && Blinds(weight());

    /// <summary>Whether a stereo session draws this pane's markers in the world
    /// (<see cref="XrMarkers"/>). Set, this control draws none, and the hostile tracker still runs.
    /// The stereo host then answers the spyglass's gates and shows its picture on the head ring.</summary>
    public bool MarksInWorld
    {
        get => _marksInWorld;
        set
        {
            _marksInWorld = value;
            if (_spyglass != null)
            {
                _spyglass.Headset = value;
            }
        }
    }

    /// <summary>Whether the round picture is up this frame, which is also what moves the anchor,
    /// the shaft's start and the label. Answered by <see cref="UpdateSpyglass"/>.</summary>
    public bool DiscShown { get; private set; }

    /// <summary>Whether the picture's own viewport is rendering, which <see cref="DiscShown"/>
    /// alone does not say: a pane with no scale yet shows the gate open and the viewport idle.
    /// Read by the suite.</summary>
    public bool PictureLive => _spyglass is { Live: true };

    /// <summary>This pane's picture, or null on a HUD built without one. Read by the suite, which
    /// pins where its eye stands and what its camera is allowed to draw.</summary>
    public SpyglassView? Picture => _spyglass;

    /// <summary>This pane's tracked AI hostile, or null with none in the pool. Read by the
    /// suite; the fallback marker draws off the same field.</summary>
    public FlightController? TrackedHostile => _hostile;

    /// <summary>The pilot's own sticky selection, or null on a pane with no
    /// <see cref="TargetSelection"/> bound (a spectator, a suite rig). The shipped marker.</summary>
    public TargetRef? Selected => Own?.Targeting.Selection?.Current;

    /// <summary>Whether the brackets are currently drawn around <see cref="Selected"/>, the gun's
    /// reach gate plus its hysteresis, re-answered every <see cref="_Process"/>. Read by the
    /// suite.</summary>
    public bool Bracketed => _bracketed;

    /// <summary>The side this pane is on: <see cref="Own"/>'s <see cref="FlightController.Team"/>
    /// field, falling back to the pilot-index derivation only with no aircraft bound.
    /// ⚠ Read the FIELD. Deriving <c>AimAssist.TeamOfPilot(PlayerIndex)</c> is right for P1 by
    /// coincidence and wrong once a mission sets teams (under Instant Action and <c>--coop</c> every
    /// human is team 1), which is the wingman-in-the-marker bug.</summary>
    public int OwnTeam => Own?.Team ?? AimAssist.TeamOfPilot(PlayerIndex);

    /// <summary>Binds this pane's own camera (the marker projects through it) and, when
    /// <paramref name="pool"/> is non-null, the hostile tracker. Add to the HUD canvas;
    /// <see cref="PlanePos"/>/<see cref="HeadingDeg"/> every frame, nothing else needs feeding.
    /// One per human pane, in EVERY flight session; it draws nothing until a hostile
    /// exists, so an AI-free session's HUD output is unchanged.</summary>
    public static TargetHud Build(int playerIndex, Camera3D camera, ProjectilePool pool)
    {
        var hud = new TargetHud
        {
            PlayerIndex = playerIndex,
            _camera = camera,
            HostilePool = pool,
            MouseFilter = MouseFilterEnum.Ignore,
            FocusMode = FocusModeEnum.None,
            ProcessPriority = AfterFlightRigs,
        };
        // The picture hangs on the HUD control itself, so it lives inside this pane's viewport and
        // renders this pane's world; it is idle until a target is off screen and inside the gate.
        hud._spyglass = SpyglassView.Build(camera, Display.SplitScreen.OwnAirframeLayer(playerIndex));
        hud.AddChild(hud._spyglass);
        return hud;
    }

    /// <summary>Whether a sonic or flash wash at <paramref name="washWeight"/> hides the marker: at or
    /// above <see cref="BlindingFloor"/>, so for as long as the wash shows.</summary>
    public static bool Blinds(float washWeight) => washWeight >= BlindingFloor;

    /// <summary>The nearest live hostile AI aircraft in <paramref name="scan"/>, or null. Pure
    /// over the candidate snapshot: live (a crashed plane is listed but not live), an
    /// AI-piloted <see cref="FlightController"/> (the human pane's hostile class: another
    /// human is a VS opponent, never a hostile here), and the engine's team gate (either side
    /// neutral rejects the pair).</summary>
    public static FlightController? NearestHostile(Vector3 ownPos, int ownTeam, AimCandidateSet scan)
    {
        FlightController? best = null;
        float bestD2 = float.MaxValue;
        foreach (var c in scan.Vehicles)
        {
            if (!c.Live || c.Team == AimAssist.NeutralTeam || ownTeam == AimAssist.NeutralTeam
                || c.Team == ownTeam)
                continue;
            if (c.Source is not FlightController { IsHumanPiloted: false } fc)
                continue;
            float d2 = ownPos.DistanceSquaredTo(c.Position);
            if (d2 < bestD2)
            {
                bestD2 = d2;
                best = fc;
            }
        }

        return best;
    }

    /// <summary>Every live aircraft in <paramref name="scan"/>, wrapped as a <see cref="TargetRef"/>
    /// and paired with whether it is on <paramref name="ownTeam"/> (<c>--debug-markers</c>),
    /// skipping <paramref name="own"/>. The team test is the plain identity one, not the assist's: a
    /// neutral aircraft is nobody's friend, so a debugging overlay marks it hostile rather than
    /// letting it vanish. The <see cref="TargetRef"/> wrapping is what lets <see cref="DebugTag"/>
    /// read health/armor as optional fields.</summary>
    public static void CollectMarks(int ownTeam, object? own, AimCandidateSet scan,
        List<(TargetRef Target, bool Friendly)> into)
    {
        foreach (var c in scan.Vehicles)
        {
            if (!c.Live || ReferenceEquals(c.Source, own))
                continue;
            if (c.Source is not FlightController fc)
                continue;
            var dmg = fc.Damage;
            var cls = TargetRef.Classify(AimTargetKind.Vehicle, live: true, c.Team, ownTeam)
                ?? TargetClass.Enemy;
            var target = TargetRef.ForAircraft(c, cls, fc.Name,
                fc.Stats is { } stats ? PlaneRoster.PlaneDisplayName(stats) : null,
                dmg == null ? null : TargetRef.Fraction(dmg.WholeHealth, dmg.WholeHealthMax),
                dmg == null ? null : TargetRef.Fraction(dmg.WholeArmor, dmg.WholeArmorMax));
            into.Add((target, c.Team == ownTeam && c.Team != AimAssist.NeutralTeam));
        }
    }

    /// <summary>Every live race pilot in <paramref name="scan"/> but <paramref name="own"/>, the ones
    /// <see cref="RaceMarks"/> labels: a human-piloted aircraft carrying the session's race flag. An
    /// AI aircraft is left to the hostile marker and the target cycle, which still reach it.</summary>
    public static void CollectRacePilots(object? own, AimCandidateSet scan, List<FlightController> into)
    {
        foreach (var c in scan.Vehicles)
        {
            if (c.Live && !ReferenceEquals(c.Source, own)
                && c.Source is FlightController { Modes.Racing: true, IsHumanPiloted: true } pilot)
            {
                into.Add(pilot);
            }
        }
    }

    /// <summary>A marked plane's current AI mode in the ENGINE's own vocabulary
    /// (<see cref="AiModeMachine.NameOf"/>: patrol / pursue / lay off / evade / evasive maneuver /
    /// stunned / avoid crash), or empty for anything without a mode machine (a human seat, or an
    /// AI flying bare orders). <c>--debug-markers</c> only; the shipped marker carries a tag and a
    /// bearing, nothing about the other pilot's state.</summary>
    public static string ModeSuffix(FlightController plane) =>
        plane.Pilot?.Machine is { } machine ? $"  {AiModeMachine.NameOf(machine.Mode)}" : "";

    /// <summary>The marker tag for a hostile: the controller name's first '_'-segment,
    /// uppercased ("ai1_player_fury" reads "AI1"), "AI" when the name yields nothing.</summary>
    public static string HostileTag(string name)
    {
        int cut = name.IndexOf('_');
        string head = cut > 0 ? name.Substring(0, cut) : name;
        return head.Length > 0 ? head.ToUpperInvariant() : "AI";
    }

    /// <summary>The tracked hostile's tag: the pilot's name where its seat gives one, else
    /// <see cref="HostileTag"/> of the node name. A bot then reads by its callsign, as on the name
    /// line.</summary>
    public static string TrackedTag(FlightController plane) =>
        plane.PilotName is { Length: > 0 } callsign ? callsign : HostileTag(plane.Name);

    /// <summary><c>--debug-markers</c>' own tag: <c>AI1 Fury 640 m H78 A91 pursue</c>. The one
    /// marker that keeps the FULL identity string rather than the shipped marker's plane-type-alone
    /// label, plus the plane type, the slant range, health then armor as whole percentages with no
    /// percent sign, and <paramref name="modeSuffix"/>.
    /// ⚠ Omit health or armor where the source carries no figure; never default it. <c>H100</c> for
    /// a turret with no health model is a number the game does not have.</summary>
    public static string DebugTag(string identity, in TargetRef target, float rangeM, string modeSuffix)
    {
        var tag = new StringBuilder(identity);
        if (target.DisplayName is { Length: > 0 } name)
        {
            tag.Append(' ').Append(name);
        }

        tag.Append(' ').Append(ChromeType.Metres(rangeM));
        if (target.Health is { } health)
        {
            tag.Append(" H").Append(Mathf.RoundToInt(health * 100f));
        }

        if (target.Armor is { } armor)
        {
            tag.Append(" A").Append(Mathf.RoundToInt(armor * 100f));
        }

        tag.Append(modeSuffix);
        return tag.ToString();
    }

    /// <summary>The marker's colour, <c>Target::GetColor</c> (<c>FUN_004a5f40</c>) verbatim: an
    /// objective is red for the four destructive categories and blue for every other one, and
    /// anything without a category is red when the teams differ and both are non-zero, green
    /// otherwise.
    /// ⚠ A friendly is GREEN. Blue is the non-destructive objective (protect, escort).</summary>
    public static Color MarkerColor(in TargetRef target, int ownTeam)
    {
        if (target.CategoryId != CategoryId.None)
        {
            return IsDestructive(target.CategoryId) ? HudRed : HudBlue;
        }

        return target.Team != ownTeam && target.Team != AimAssist.NeutralTeam
            && ownTeam != AimAssist.NeutralTeam
            ? HudRed
            : HudGreen;
    }

    /// <summary>What a pilot who senses in steps of <paramref name="step"/> percent reads of an enemy
    /// (<see cref="PilotBonus.StatusStep"/>): its armor, null without such a pool, and its hull. Each is
    /// rounded up, so only an empty pool reads 0. Null at step 0, off a red marker, and for a source with
    /// no health figure. Remake-only.</summary>
    public static (int? Armor, int Hull)? Reading(in TargetRef target, int ownTeam, int step)
    {
        if (step <= 0 || target.Health is not { } hull || MarkerColor(target, ownTeam) != HudRed)
        {
            return null;
        }

        // The slack keeps a share that only rounding lifted over a step on that step.
        int Read(float share) => Mathf.CeilToInt(((share * 100f) - 0.01f) / step) * step;
        return (target.Armor is { } armor ? Read(armor) : null, Read(hull));
    }

    /// <summary>The marker's line for a <see cref="Reading"/>, each figure marked as rough above a step of 1.</summary>
    public static string ReadingLine((int? Armor, int Hull) reading, int step)
    {
        string rough = step > 1 ? "~" : "";
        string hull = $"{rough}{reading.Hull}%";
        return reading.Armor is { } armor
            ? Lines.Format("hud.target_armor_hull", $"{rough}{armor}%", hull)
            : Lines.Format("hud.target_hull", hull);
    }

    /// <summary>Whether <see cref="LeadMark"/> marks this target: everything except the blue
    /// objective of <see cref="MarkerColor"/>. Its category asks for something other than damage,
    /// a Danger Zone to fly through or a site to protect. A target with no category always leads.
    /// </summary>
    public static bool Leads(in TargetRef target) =>
        target.CategoryId == CategoryId.None || IsDestructive(target.CategoryId);

    /// <summary>The bracket gate's arithmetic (<c>FUN_004574d0</c>): solve the aim assist's lead
    /// intercept, accept only inside the weapon's authored <paramref name="range"/>. No intercept
    /// (a target outrunning the round) is no brackets, at any distance.
    /// ⚠ Measure the reach along the MUZZLE VELOCITY: the round's speed along the intercept
    /// direction PLUS the plane's. The assist's own range gate uses the round speed alone.
    /// ⚠ Brackets UNDER the gun's reach, never past it; the inverse was proposed and declined, do not flip it.</summary>
    public static bool GunReaches(Vector3 muzzle, Vector3 shooterVel, float speed, float range,
        Vector3 targetPos, Vector3 targetVel)
    {
        if (!AimAssist.TryIntercept(muzzle, speed, targetPos, targetVel - shooterVel,
                out var dir, out float t))
        {
            return false;
        }

        float reach = (dir * speed + shooterVel).Length() * t;
        return reach <= range;
    }

    /// <summary>The lead marker's world point: where the target and a round fired along this shot's
    /// intercept meet. The round's own world path carries the shooter's velocity, as the pipper's ray
    /// does, so the pipper laid on this point fires along the intercept. Null with no intercept or past
    /// <paramref name="range"/>, measured as <see cref="GunReaches"/> measures it. Remake-only
    /// (docs/org/aim-assist.md "The lead marker").</summary>
    public static Vector3? LeadPoint(Vector3 muzzle, Vector3 shooterVel, float speed, float range,
        Vector3 targetPos, Vector3 targetVel)
    {
        if (!AimAssist.TryIntercept(muzzle, speed, targetPos, targetVel - shooterVel,
                out var dir, out float t)
            || (dir * speed + shooterVel).Length() * t > range)
        {
            return null;
        }

        return targetPos + (targetVel * t);
    }

    /// <summary>The marker's label lines, top to bottom (<c>FUN_004579e0</c>): the category, the name, and
    /// <paramref name="bearing"/>, null on screen. A <paramref name="reading"/> of its damage follows the
    /// name, in the slot an absent bearing leaves free.
    /// ⚠ <paramref name="keepSlots"/> holds an empty category SLOT under a box, since the original's lines
    /// sit at fixed offsets. Closing that gap puts an aircraft's name into its silhouette. At the screen
    /// edge there is no box.</summary>
    public static void LabelLines(in TargetRef target, string? bearing, List<string> into,
        bool keepSlots = true, string reading = "")
    {
        string category = target.CategoryLine;
        if (category.Length > 0 || keepSlots)
        {
            into.Add(category);
        }

        if (target.DisplayName is { Length: > 0 } name)
        {
            into.Add(name);
        }

        if (reading.Length > 0)
        {
            into.Add(reading);
        }

        if (bearing is { Length: > 0 })
        {
            into.Add(bearing);
        }
    }

    /// <summary>The arrowhead's three points at <paramref name="tip"/>: the point itself, then the
    /// two base corners <see cref="RefHeadLen"/> back along <paramref name="dir"/> and
    /// <see cref="RefHeadHalf"/> to each side, at scale <paramref name="s"/>. Fixed size, so an
    /// arrow's visible length is its shaft's (docs/org/spyglass.md "The arrow").</summary>
    public static (Vector2 Point, Vector2 Left, Vector2 Right) ArrowHead(Vector2 tip, Vector2 dir,
        float s)
    {
        var back = tip - dir * (RefHeadLen * s);
        var perp = new Vector2(-dir.Y, dir.X) * (RefHeadHalf * s);
        return (tip, back + perp, back - perp);
    }

    /// <summary>The off-screen label block's anchor. Its x is the marker anchor's, and its y is 3
    /// pixels down in the pane's upper half or 45 up in the lower one. With <paramref name="disc"/>
    /// the block measures against the picture: 3 below its bottom, or 45 above its top where the
    /// block would fall off the pane. The picture's radius takes the player's
    /// <paramref name="discScale"/>, the gaps do not. There is no back-off along the arrow's direction
    /// (docs/org/spyglass.md "The label anchor").</summary>
    public static Vector2 EdgeLabelAnchor(Vector2 anchor, float paneHeight, float s,
        bool disc = false, float discScale = 1f)
    {
        if (!disc)
        {
            return new Vector2(anchor.X,
                anchor.Y + ((anchor.Y <= paneHeight * 0.5f ? RefLabelGap : -RefEdgeLabelUp) * s));
        }

        float bottom = anchor.Y + DiscRadius(s, discScale);
        if (bottom + (RefDiscLabelBlock * s) <= paneHeight)
        {
            return new Vector2(anchor.X, bottom + (RefLabelGap * s));
        }

        // ⚠ Do not fold the growth into one sum. At some scales the two orders differ by an ulp.
        // The growth term is exactly 0 at 100%, which keeps the decoded placement.
        float growth = DiscRadius(s, discScale) - DiscRadius(s);
        return new Vector2(anchor.X, anchor.Y - ((Spyglass.RefRadius + RefEdgeLabelUp) * s) - growth);
    }

    /// <summary>Where the arrow's shaft starts: the marker anchor, or the disc's rim along the
    /// bearing once the picture is up (<c>0x0049e2ae</c>). With the picture up, the shaft starts at
    /// its edge and does not cross it.</summary>
    public static Vector2 ShaftTail(Vector2 anchor, Vector2 dir, float s, bool disc, float discScale = 1f) =>
        disc ? anchor + (dir * DiscRadius(s, discScale)) : anchor;

    /// <summary>The disc's radius in pane pixels at HUD scale <paramref name="s"/> and the player's
    /// <paramref name="discScale"/> (<see cref="HudMetrics.SpyglassScale"/>). ⚠ Keep the factor
    /// multiplied last: at 1 every placement is then bit for bit the unscaled one.</summary>
    public static float DiscRadius(float s, float discScale = 1f) => Spyglass.RefRadius * s * discScale;

    /// <summary>The side, in pixels, the picture renders at for a disc at HUD scale
    /// <paramref name="s"/> and the player's <paramref name="discScale"/>. It is 0 on a pane with no
    /// scale yet. The factor is multiplied last, as in <see cref="DiscRadius"/>.</summary>
    public static int DiscSide(float s, float discScale = 1f) =>
        s > 0f ? Mathf.Max(1, Mathf.RoundToInt(Spyglass.RefWindow * s * discScale)) : 0;

    /// <summary>The on-screen label block's anchor: 3 under the box's bottom, or 30 over its top
    /// where the block would pass <paramref name="paneHeight"/>. The box's height takes the player's
    /// <paramref name="bracketScale"/>, the gaps do not.</summary>
    public static Vector2 InViewLabelAnchor(Vector2 at, float paneHeight, float s, float bracketScale = 1f)
    {
        // ⚠ Add the growth last, as EdgeLabelAnchor does: it is exactly 0 at 100%, which keeps the
        // decoded placement bit for bit.
        float growth = BracketHalfH(s, bracketScale) - BracketHalfH(s);
        float below = at.Y + ((RefBracketHalfH + RefLabelGap) * s) + growth;
        return new Vector2(at.X, at.Y + ((RefBracketHalfH + RefLabelBlock) * s) + growth <= paneHeight
            ? below
            : at.Y - ((RefBracketHalfH + RefLabelAbove) * s) - growth);
    }

    /// <summary>The box's half height in pane pixels at HUD scale <paramref name="s"/> and the
    /// player's <paramref name="bracketScale"/> (<see cref="HudMetrics.BracketScale"/>). ⚠ Keep the
    /// factor multiplied last: at 1 the box is then bit for bit the unscaled one.</summary>
    public static float BracketHalfH(float s, float bracketScale = 1f) => RefBracketHalfH * s * bracketScale;

    /// <summary>The box's half width, the factor multiplied last as in <see cref="BracketHalfH"/>.</summary>
    public static float BracketHalfW(float s, float bracketScale = 1f) => RefBracketHalfW * s * bracketScale;

    /// <summary>The box's arm length, the factor multiplied last as in <see cref="BracketHalfH"/>.</summary>
    public static float BracketArm(float s, float bracketScale = 1f) => RefBracketArm * s * bracketScale;

    public override void _Process(double delta)
    {
        // Track the pane (resizable window / splitscreen layout) and repaint every frame.
        Position = Vector2.Zero;
        Size = GetViewportRect().Size;
        UpdateHostile();
        UpdateBrackets();
        StepSpyglass();
        QueueRedraw();
    }

    /// <summary>The marked target's lead point at this frame's drawn poses, or null where the marker
    /// is off or has nothing to mark. The target is the one <see cref="WorldMarks"/> marks: the
    /// selection, and the nearest hostile only with nothing selected, since that one changes
    /// whenever another plane comes closer. A selection <see cref="Leads"/> refuses marks nothing.
    /// It is solved on the simulation poses and moved by the target's draw offset, so it holds
    /// still against the drawn target. Read by the suite.</summary>
    public (Vector3 Lead, Vector3 Target)? LeadMark()
    {
        if (Blinded || Own is not { Targeting.LeadMarker: true } own)
        {
            return null;
        }

        object source;
        Vector3 pos, vel;
        if (Selected is { Source: { } selected } target)
        {
            if (!Leads(target))
            {
                return null;
            }

            (source, pos, vel) = (selected, target.Position, target.Velocity);
        }
        else if (GodotObject.IsInstanceValid(_hostile) && _hostile is { InPlay: true } hostile
            && hostile.IsInsideTree())
        {
            (source, pos, vel) = (hostile, hostile.WorldPosition, hostile.WorldVelocity);
        }
        else
        {
            return null;
        }

        if (own.LeadPointFor(pos, vel) is not { } lead)
        {
            return null;
        }

        var at = TargetPool.TryRenderPosition(source, out var render) ? render : pos;
        return (lead + (at - pos), at);
    }

    /// <summary>Re-answers the bracket gate for this frame's selection: the selected gun's reach
    /// (<see cref="FlightController.GunReachesTarget"/>), widened by
    /// <see cref="BracketHysteresis"/> while the brackets are already on. Called every
    /// <see cref="_Process"/>; public so the suite drives it without pumping frames. Kept out of
    /// <see cref="_Draw"/> deliberately, a hysteresis that advanced per repaint would depend on how
    /// often the pane redraws.</summary>
    public void UpdateBrackets()
    {
        var target = Selected;
        bool next = Own != null && target is { } t
            && Own.GunReachesTarget(t.Position, t.Velocity,
                _bracketed ? BracketHysteresis : 0f);
        if (next != _bracketed && target is { } shown)
        {
            // The transitions only, like UpdateHostile's: a steady chase inside gun range stays
            // quiet, and the line is what makes the range gate readable without a screenshot.
            Utils.Log.Info("flight",
                $"targeting hud: P{PlayerIndex + 1} brackets {(next ? "on" : "off")} {shown.DisplayName} at {PlanePos.DistanceTo(shown.Position):0} m");
        }

        _bracketed = next;
    }

    /// <summary>Re-selects this pane's tracked hostile from the pool's live aircraft roster:
    /// nearest live AI aircraft to <see cref="PlanePos"/>, null with none. Called every
    /// <see cref="_Process"/>; public so the suite drives it without pumping frames. Logs the
    /// acquire/lose transitions only, so a steady chase stays quiet.</summary>
    public void UpdateHostile()
    {
        FlightController? next = null;
        if (HostilePool != null)
        {
            _hostileScan.Clear();
            HostilePool.CollectAircraft(_hostileScan);
            next = NearestHostile(PlanePos, OwnTeam, _hostileScan);
        }
        if (ReferenceEquals(next, _hostile))
            return;
        if (next != null)
        {
            _hostileTag = TrackedTag(next);
            Utils.Log.Info("flight",
                $"targeting hud: P{PlayerIndex + 1} tracking {next.Name} at {PlanePos.DistanceTo(next.WorldPosition):0} m");
        }
        else
        {
            // The tag was cached at acquire, so a freed hostile is never dereferenced here.
            Utils.Log.Info("flight", $"targeting hud: P{PlayerIndex + 1} lost {_hostileTag}");
        }
        _hostile = next;
    }

    /// <summary>Re-answers whether the round picture is up for <paramref name="target"/> at
    /// <paramref name="at"/>, and aims it when it is. It is up while armed, off screen, and inside
    /// <see cref="Spyglass.RangeGate"/> for this pane's fog band, wider while the subject is held.
    /// The framing radius is measured once per hold. The picture renders
    /// <paramref name="side"/> texels square, or the disc's size on this pane with none given.
    /// Public so the suite and the stereo host drive it.</summary>
    public bool UpdateSpyglass(in TargetRef target, Vector3 at, bool offScreen, int side = 0)
    {
        bool held = _heldSubject != null && ReferenceEquals(_heldSubject, target.Source);
        float gate = Spyglass.RangeGate(FogRange?.Invoke() ?? Vector2.Zero, held);
        if (!SpyglassOn || !offScreen || PlanePos.DistanceTo(at) > gate)
        {
            ReleaseSpyglass();
            return false;
        }

        if (!held)
        {
            _heldSubject = target.Source;
            _heldRadius = FramingRadius(target);
        }

        DiscShown = true;
        if (side <= 0)
        {
            side = DiscSide(Size.Y <= 0f ? 0f : HudMetrics.Scale(this), HudMetrics.SpyglassScale);
        }

        if (_spyglass != null && side > 0)
        {
            // The eye stands on the DRAWN pose, never the sim one the gates above read: an eye
            // quantised to the physics tick shakes against the frame around it. The roll is the
            // original's aircraft case alone, every other class is watched level.
            _spyglass.Aim(
                Spyglass.Pose(RenderPose.Origin, at, RenderPose.Basis,
                    target.Source is FlightController),
                Spyglass.FovDeg(_heldRadius, PlanePos.DistanceTo(at)),
                side);
        }

        return true;
    }

    /// <summary>Drops the picture and forgets what it was holding, so the next engage re-measures
    /// its framing radius and takes the narrower gate. Idempotent, called on every frame the disc
    /// is down.</summary>
    public void ReleaseSpyglass()
    {
        DiscShown = false;
        _heldSubject = null;
        _heldRadius = 0f;
        _spyglass?.Idle();
    }

    /// <summary>Where the selection's marker stands on this pane, the placement <see cref="_Draw"/>
    /// draws it at before any disc inset, or null with nothing selected. Read by the suite.</summary>
    public EdgeMarker.Placement? SelectedPlacement() =>
        Selected is { Source: not null } target ? Place(target, out _, out _, out _) : null;

    public override void _Draw()
    {
        // A draw can land before _Process has sized this pane.
        float s = Size.Y <= 0f ? 0f : HudMetrics.Scale(this);
        if (s <= 0f || MarksInWorld)
            return;
        var font = ChromeType.Face(this);
        int markerFont = MarkerFontSize(s);
        _drawn.Clear();
        WorldMarks(_drawn);
        if (Textless)
            _drawn.RemoveAll(static m => m.Style != WorldMarkStyle.Selected);
        foreach (var mark in _drawn)
        {
            if (mark.Style == WorldMarkStyle.Selected)
            {
                DrawSelected(font, mark, s, markerFont);
            }
            else
            {
                DrawOpponent(font, mark.At, mark.Color, mark.Tag, s, markerFont, mark.Stagger);
            }
        }

        if (LeadMark() is { } lead)
        {
            DrawLead(lead.Lead, lead.Target, s);
        }
    }

    /// <summary>Appends every marker this HUD draws this frame to <paramref name="into"/>, in draw
    /// order. That is the selection, then the debug overlay, which replaces the rest. Without it come
    /// the race pilots and, with nothing selected, the hostile fallback. The flat draw projects the
    /// list through this pane's camera; a stereo session places it in the world.</summary>
    public void WorldMarks(List<WorldMark> into)
    {
        // The shipped marker, drawn in BOTH modes unlike the hostile tracker below: --debug-markers
        // replaces that tracker but not this, so brackets, label and debug string draw in one frame
        // (the c1-flight-kill golden).
        bool selected = false;
        if (Selected is { Source: not null } target)
        {
            // At the source's render pose, like --debug-markers. The candidate's own Position is the
            // gun's physics pose, a fly-by shake through a camera on the render pose. The gate in
            // UpdateBrackets stays on the physics pose.
            var pos = TargetPool.TryRenderPosition(target.Source, out var render) ? render : target.Position;
            if (!Blinded)
            {
                into.Add(new WorldMark(WorldMarkStyle.Selected, pos, MarkerColor(target, OwnTeam), ReadingOf(target), target,
                    _bracketed, 0));
            }

            // Set while blinded too, so the hostile fallback never stands in for the hidden marker.
            selected = true;
        }

        // --debug-markers: every live aircraft at once, red hostile / blue own side, each with
        // its slant range. Replaces the single-hostile marker below rather than stacking on it,
        // so the tracked one is not drawn twice in two colours.
        if (MarkAll && HostilePool != null)
        {
            _marks.Clear();
            CollectMarks(OwnTeam, Own, _hostileScan, _marks);
            int stagger = 0;
            foreach (var (mark, friendly) in _marks)
            {
                if (mark.Source is not FlightController plane
                    || !GodotObject.IsInstanceValid(plane) || !plane.IsInsideTree())
                    continue;
                var at = plane.GlobalPosition;
                into.Add(new WorldMark(WorldMarkStyle.Tagged, at, friendly ? HudBlue : HudRed,
                    DebugTag(HostileTag(mark.Name), mark, PlanePos.DistanceTo(at), ModeSuffix(plane)),
                    default, false, stagger++));
            }

            return;
        }

        if (RaceMarks && HostilePool != null)
        {
            _racePilots.Clear();
            CollectRacePilots(Own, _hostileScan, _racePilots);
            int stagger = 0;
            foreach (var pilot in _racePilots)
            {
                if (!GodotObject.IsInstanceValid(pilot) || !pilot.IsInsideTree())
                    continue;
                var at = TargetPool.TryRenderPosition(pilot, out var render) ? render : pilot.GlobalPosition;
                into.Add(new WorldMark(WorldMarkStyle.Tagged, at, HudGreen,
                    TargetPool.AircraftDisplayName(pilot, OwnTeam) ?? pilot.Name, default, false, stagger++));
            }
        }

        if (FlagMarks && Utils.FlagMarksSetting.Drawn && Own?.Targeting.Objectives is { } feed)
        {
            AddFlagMarks(feed, into);
        }

        // The tracked AI hostile, a FALLBACK: a pilot who has a selection marks that one target and
        // nothing else, so this draws only where no selection exists at all. The validity guard
        // covers a hostile freed between UpdateHostile's scan and this draw.
        if (!selected && GodotObject.IsInstanceValid(_hostile) && _hostile is { InPlay: true } hostile
            && hostile.IsInsideTree())
            into.Add(new WorldMark(WorldMarkStyle.Tagged, hostile.GlobalPosition, HudRed, _hostileTag, default, false, 0));
    }

    /// <summary>The marker label's font size at scale <paramref name="s"/>, the player's marker text
    /// multiplier included.</summary>
    internal static int MarkerFontSize(float s) =>
        Mathf.Max(1, Mathf.RoundToInt(RefMarkerFont * s * HudMetrics.MarkerTextScale));

    /// <summary>Draws a marker on view at <paramref name="at"/> into <paramref name="into"/>. A
    /// selection takes its box and label block, the block flipping above the box where it would
    /// pass <paramref name="paneHeight"/>. Any other marker takes a tag just above the point.
    /// <paramref name="lines"/> is the caller's scratch list.</summary>
    internal static void DrawInView(CanvasItem into, Font font, in WorldMark mark, Vector2 at,
        float paneHeight, float s, int fontSize, List<string> lines, float bracketScale)
    {
        lines.Clear();
        if (mark.Style != WorldMarkStyle.Selected)
        {
            DrawTag(into, font, at + new Vector2(0f, -RefOnScreenLift * s), mark.Tag, mark.Color, fontSize);
            return;
        }

        if (mark.Boxed)
        {
            DrawBrackets(into, at, mark.Color, s, bracketScale);
        }

        LabelLines(mark.Target, null, lines, reading: mark.Tag);
        DrawLabelBlock(into, font, InViewLabelAnchor(at, paneHeight, s, bracketScale), lines, mark.Color, s, fontSize);
    }

    /// <summary>The label an off-view marker carries, top to bottom. A selection's is its label block
    /// with the clock line and no empty slots; any other marker's is one line of tag and bearing.</summary>
    internal static void EdgeLines(in WorldMark mark, int clockHour, List<string> into)
    {
        if (mark.Style == WorldMarkStyle.Selected)
        {
            LabelLines(mark.Target, Lines.Format("hud.clock", clockHour), into, keepSlots: false, mark.Tag);
            return;
        }

        into.Add(EdgeTag(mark.Tag, clockHour));
    }

    /// <summary>The bracket box: six line sprites forming a <c>[ ]</c> pair around the projected
    /// point. It is 20 x 16 reference pixels with 4-pixel arms (<c>0x00607a0c</c>/<c>0x00607a14</c>/
    /// <c>0x00607a10</c>). Fixed size, scaled for resolution by <paramref name="s"/> and by the
    /// player's <paramref name="bracketScale"/>, never by range. The line width and the shadow's
    /// offset keep the HUD scale alone.</summary>
    internal static void DrawBrackets(CanvasItem into, Vector2 at, Color color, float s, float bracketScale)
    {
        // The same drop shadow the arrow and the tags carry, so the box stays readable over sky.
        Brackets(into, at + new Vector2(1.5f, 1.5f) * s, Shadow, s, bracketScale);
        Brackets(into, at, color, s, bracketScale);
    }

    /// <summary>The label lines stacked downward from <paramref name="anchor"/> at the original's
    /// 15-pixel pitch, each centred on it. The anchor is the block's first LINE, our text centred
    /// vertically on its point where the original's sits on a baseline. That is the one place this
    /// geometry is ours rather than measured.</summary>
    internal static void DrawLabelBlock(CanvasItem into, Font font, Vector2 anchor, List<string> lines,
        Color color, float s, int fontSize)
    {
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Length == 0)
            {
                continue;   // a blank slot draws nothing and still holds its place
            }

            DrawTag(into, font, anchor + new Vector2(0f, i * RefLabelPitch * s), lines[i], color,
                fontSize);
        }
    }

    /// <summary>The arrow the original draws: a shaft from <paramref name="tail"/> out to the tip,
    /// carrying the apparent length, and the fixed head on the tip's end. Both take the drop shadow
    /// the box and the tags carry, so the arrow stays readable over sky.</summary>
    internal static void DrawArrow(CanvasItem into, Vector2 tip, Vector2 tail, Vector2 dir, float s, Color color)
    {
        var (point, left, right) = ArrowHead(tip, dir, s);
        var off = new Vector2(1.5f, 1.5f) * s;
        float w = Mathf.Max(1f, RefShaftWidth * s);
        // The canvas item's own calls, as MarkerDraw.Text, so a suite's frame can draw the arrow.
        var item = into.GetCanvasItem();
        RenderingServer.CanvasItemAddLine(item, tail + off, point + off, Shadow, w, antialiased: true);
        RenderingServer.CanvasItemAddPolygon(item, new[] { point + off, left + off, right + off }, new[] { Shadow });
        RenderingServer.CanvasItemAddLine(item, tail, point, color, w, antialiased: true);
        RenderingServer.CanvasItemAddPolygon(item, new[] { point, left, right }, new[] { color });
    }

    // The target's framing radius: half the diagonal of its merged mesh box, which is what holds a
    // banking aeroplane whole in the picture where half its widest span would clip the wingtips. A
    // meshless or detached subject measures zero, and Spyglass.FovDeg then takes its 3 degrees.
    private static float FramingRadius(in TargetRef target)
    {
        if (target.Source is not Node3D node || !GodotObject.IsInstanceValid(node)
            || !node.IsInsideTree())
        {
            return 0f;
        }

        return Flight.Camera.OrbitCamera.MergedAabb(node).Size.Length() * 0.5f;
    }

    private static string EdgeTag(string tag, int clockHour) => $"{tag}  {Lines.Format("hud.clock", clockHour)}";

    // The four rows the original draws RED (docs/org/targeting.md "Colour").
    private static bool IsDestructive(CategoryId id) =>
        id is CategoryId.Destroy or CategoryId.Disable or CategoryId.DisableEngines or CategoryId.Damage;

    private static void Brackets(CanvasItem into, Vector2 at, Color color, float s, float bracketScale)
    {
        float hw = BracketHalfW(s, bracketScale), hh = BracketHalfH(s, bracketScale), arm = BracketArm(s, bracketScale);
        float w = Mathf.Max(1f, RefBracketWidth * s);
        for (int side = 0; side < 2; side++)
        {
            float x = side == 0 ? at.X - hw : at.X + hw;
            var inward = new Vector2(side == 0 ? arm : -arm, 0f);
            var top = new Vector2(x, at.Y - hh);
            var bottom = new Vector2(x, at.Y + hh);
            // The canvas item's own line, as MarkerDraw.Text, so a suite's frame can draw the box.
            var item = into.GetCanvasItem();
            RenderingServer.CanvasItemAddLine(item, top, bottom, color, w, antialiased: true);
            RenderingServer.CanvasItemAddLine(item, top, top + inward, color, w, antialiased: true);
            RenderingServer.CanvasItemAddLine(item, bottom, bottom + inward, color, w, antialiased: true);
        }
    }

    private static void DrawTag(CanvasItem into, Font font, Vector2 center, string text, Color color, int fontSize)
    {
        float w = font.GetStringSize(text, HorizontalAlignment.Left, -1f, fontSize).X;
        float h = font.GetHeight(fontSize);
        var p = new Vector2(center.X - w / 2f, center.Y - h / 2f + font.GetAscent(fontSize));
        MarkerDraw.Text(into, font, p + Vector2.One, text, fontSize, Shadow);
        MarkerDraw.Text(into, font, p, text, fontSize, color);
    }

    // The flag and base sites FlagMarkers.Passive keeps for this pane, each as a tag reading its
    // category line by side. The site the pilot has selected draws as the selection alone.
    private void AddFlagMarks(System.Action<List<AimCandidate>> feed, List<WorldMark> into)
    {
        _flagSites.Clear();
        feed(_flagSites);
        bool carrying = false;
        foreach (var c in _flagSites)
        {
            carrying |= c.Source is ObjectiveSite { Side: { } held } && CarriedHere(held);
        }

        var selected = Selected?.Source;
        int stagger = 0;
        foreach (var c in _flagSites)
        {
            if (c.Source is not ObjectiveSite { Side: { } side } site || ReferenceEquals(site, selected)
                || Modes.FlagMarkers.MarkerOf(site.Node) is not { } marker)
            {
                continue;
            }

            bool friendly = AimAssist.Friendly(OwnTeam, side.Team);
            if (Modes.FlagMarkers.Passive(marker.Marker, friendly, carrying, carriesThisFlag: CarriedHere(side)))
            {
                into.Add(new WorldMark(WorldMarkStyle.Tagged, c.Position, friendly ? HudGreen : HudRed,
                    site.CategoryFor(OwnTeam) ?? site.DisplayName, default, false, stagger++));
            }
        }
    }

    private bool CarriedHere(SiteSide side) => side.Carrier != null && ReferenceEquals(side.Carrier, Own);

    // The spyglass gate off this frame's selection, kept beside the bracket gate rather than in
    // _Draw. Both latch, and a latch that advanced per repaint would depend on how often the pane
    // redraws. A hidden pane (a dead pilot, a cut scene) holds nothing and renders nothing, and
    // neither does a textless or a blinded one.
    private void StepSpyglass()
    {
        // ⚠ Do not release here under a headset: the stereo host answers the gate later in the
        // frame. A release each frame would drop the held subject and its wider gate.
        if (MarksInWorld)
        {
            return;
        }

        if (!Visible || Textless || Blinded || Selected is not { Source: not null } sel
            || !GodotObject.IsInstanceValid(_camera))
        {
            ReleaseSpyglass();
            return;
        }

        var at = TargetPool.TryRenderPosition(sel.Source, out var render)
            ? render
            : sel.Position;
        var placed = EdgeMarker.Resolve(_camera.UnprojectPosition(at),
            _camera.IsPositionBehind(at), Size);
        UpdateSpyglass(sel, at, !placed.OnScreen);
    }

    // Drawn at the source's render pose, like --debug-markers. The candidate's own Position is the
    // physics pose the gun solves to, and projecting it through a camera on the render pose shakes.
    // The gate in UpdateBrackets stays on the physics pose.
    private EdgeMarker.Placement Place(in TargetRef target, out Vector3 pos, out Vector2 sp, out bool behind)
    {
        if (!TargetPool.TryRenderPosition(target.Source, out pos))
        {
            pos = target.Position;
        }

        behind = _camera.IsPositionBehind(pos);
        sp = _camera.UnprojectPosition(pos);
        return EdgeMarker.Resolve(sp, behind, Size);
    }

    // The selected target's marker. On screen it is the label block under the box the gun's reach
    // gates. Off screen it is the edge marker with that block and the clock bearing, and no box.
    // The FUN_004574d0 label anchor is computed from the box whether or not the box is drawn, so an
    // out-of-range target's label does not move.
    // ⚠ The clock line is the OFF-SCREEN case only: the Kestrel shot shows an on-screen target
    // with its name alone.
    private void DrawSelected(Font font, in WorldMark mark, float s, int fontSize)
    {
        var pos = mark.At;
        var color = mark.Color;
        bool behind = _camera.IsPositionBehind(pos);
        var sp = _camera.UnprojectPosition(pos);
        var placed = EdgeMarker.Resolve(sp, behind, Size);
        if (placed.OnScreen)
        {
            if (!Textless)
                DrawInView(this, font, mark, sp, Size.Y, s, fontSize, _labelLines, HudMetrics.BracketScale);
            else if (mark.Boxed)
                DrawBrackets(this, sp, color, s, HudMetrics.BracketScale);
            return;
        }

        // Off screen: the edge marker's arrow from the anchor out to the tip, and the block above or
        // below it, the tag broken onto its own lines the way HUD.png shows. With the picture up
        // all three measure against the disc instead, which is half a window further in.
        bool disc = DiscShown;
        float discScale = HudMetrics.SpyglassScale;
        float radius = DiscRadius(s, discScale);
        if (disc)
        {
            placed = EdgeMarker.Resolve(sp, behind, Size, radius);
            DrawDisc(placed.Anchor, radius, color, s);
        }

        DrawArrow(this, placed.Tip, ShaftTail(placed.Anchor, placed.Dir, s, disc, discScale), placed.Dir, s, color);
        if (Textless)
            return;
        _labelLines.Clear();
        EdgeLines(mark, EdgeMarker.ClockHour(PlanePos, HeadingDeg, pos), _labelLines);
        var label = EdgeLabelAnchor(placed.Anchor, Size.Y, s, disc, discScale);
        // The decoded anchor leaves room for three lines above the marker. A reading under a category makes four.
        if (_labelLines.Count > 3 && label.Y < placed.Anchor.Y)
        {
            label.Y -= RefLabelPitch * s;
        }

        DrawLabelBlock(this, font, label, _labelLines, color, s, fontSize);
    }

    // The selection's damage line for this pane's pilot, empty for one who senses none.
    private string ReadingOf(in TargetRef target)
    {
        int step = Own?.Bonus.StatusStep ?? 0;
        var read = Reading(target, OwnTeam, step);
        if (read != _read || step != _readStep)
        {
            (_read, _readStep) = (read, step);
            _readLine = read is { } known ? ReadingLine(known, step) : "";
        }

        return _readLine;
    }

    // The lead marker: a circle with a faint fill on the intercept, and a dotted line from its rim to
    // the target. Drawn only while the intercept is in view, since an edge arrow already points there.
    private void DrawLead(Vector3 lead, Vector3 target, float s)
    {
        if (_camera.IsPositionBehind(lead))
        {
            return;
        }

        var center = _camera.UnprojectPosition(lead);
        if (!new Rect2(Vector2.Zero, Size).HasPoint(center))
        {
            return;
        }

        var color = LeadGray;
        float radius = RefLeadRadius * s;
        float rim = Mathf.Max(1f, RefLeadRim * s);
        DrawCircle(center, radius, new Color(color, LeadFillAlpha));
        // The dark edge outside the grey rim is what lifts the marker off a fog-grey sky.
        DrawArc(center, radius + rim, 0f, Mathf.Tau, DiscSegments, new Color(LeadEdge, LeadRimAlpha), rim, antialiased: true);
        DrawArc(center, radius, 0f, Mathf.Tau, DiscSegments, new Color(color, LeadRimAlpha), rim, antialiased: true);
        if (_camera.IsPositionBehind(target))
        {
            return;
        }

        var toTarget = _camera.UnprojectPosition(target) - center;
        if (toTarget.Length() <= radius)
        {
            return;
        }

        // Short dots on wide gaps, which DrawDashedLine cannot draw: its gap is always its dash.
        var dir = toTarget.Normalized();
        var from = center + (dir * (radius + rim));
        var to = center + toTarget;
        float line = Mathf.Max(1f, RefLeadLine * s);
        float dash = Mathf.Max(1f, RefLeadDash * s);
        float step = dash + Mathf.Max(1f, RefLeadGap * s);
        float length = from.DistanceTo(to);
        for (float d = 0f; d < length; d += step)
        {
            var a = from + (dir * d);
            var b = from + (dir * Mathf.Min(d + dash, length));
            DrawLine(a, b, new Color(LeadEdge, LeadLineEdgeAlpha), line + (2f * rim), antialiased: true);
            DrawLine(a, b, new Color(color, LeadLineAlpha), line, antialiased: true);
        }
    }

    // The picture itself: the viewport's texture masked to a circle of that radius at that centre,
    // ringed in the marker's own colour. The mask is a polygon rather than a shader, so it costs
    // one draw call and needs no material on the HUD control (the original blits a pre-cut round
    // sprite).
    private void DrawDisc(Vector2 center, float radius, Color color, float s)
    {
        for (int i = 0; i < DiscSegments; i++)
        {
            float a = Mathf.Tau * i / DiscSegments;
            var unit = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            _discPoints[i] = center + (unit * radius);
            _discUvs[i] = (unit + Vector2.One) * 0.5f;
        }

        if (_spyglass?.GetTexture() is { } picture)
        {
            DrawColoredPolygon(_discPoints, Colors.White, _discUvs, picture);
        }

        float w = Mathf.Max(1f, RefDiscRimWidth * s);
        var off = new Vector2(1.5f, 1.5f) * s;
        DrawArc(center + off, radius, 0f, Mathf.Tau, DiscSegments, Shadow, w, antialiased: true);
        DrawArc(center, radius, 0f, Mathf.Tau, DiscSegments, color, w, antialiased: true);
    }

    /// <summary>One tracked hostile's marker: on screen, its tag floats just above the projected
    /// point; off screen (or behind), the edge marker's arrow + "N o'clock" bearing,
    /// <see cref="EdgeMarker"/>'s placement, plus the <paramref name="stagger"/> step
    /// <c>--debug-markers</c> needs when several planes share one bearing.</summary>
    private void DrawOpponent(Font font, Vector3 pos, Color color, string tag, float s, int fontSize,
        int stagger = 0)
    {
        bool behind = _camera.IsPositionBehind(pos);
        Vector2 sp = _camera.UnprojectPosition(pos);
        var placed = EdgeMarker.Resolve(sp, behind, Size);
        if (placed.OnScreen)
        {
            DrawTag(this, font, sp + new Vector2(0f, -RefOnScreenLift * s), tag, color, fontSize);
            return;
        }
        DrawArrow(this, placed.Tip, placed.Anchor, placed.Dir, s, color);
        // Several planes on one bearing put their tags on the same pixel (--debug-markers marks
        // six at once); step each one along the screen edge so all of them stay readable.
        var along = new Vector2(-placed.Dir.Y, placed.Dir.X) * (stagger * RefStaggerStep * s);
        DrawTag(this, font, EdgeLabelAnchor(placed.Anchor, Size.Y, s) + along,
            EdgeTag(tag, EdgeMarker.ClockHour(PlanePos, HeadingDeg, pos)), color, fontSize);
    }
}
