using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Bindings;
using CSVM.Effects;
using CSVM.Flight.Ai;
using CSVM.Flight.Audio;
using CSVM.Flight.Camera;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Sticks;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>How far a seat's controls are held back while the world flies on around an ending the
/// player watches out. The two settings differ only in the stick. Both swallow the discrete
/// flight commands, and only <see cref="All"/> also takes the aeroplane's attitude away.
/// ⚠ Neither is a halt. Physics, the wreck's fall, weapons already in the air and the cameras
/// all carry on, which is the point.</summary>
public enum FlightControlHold
{
    /// <summary>Nothing is held; the seat answers everything.</summary>
    None,

    /// <summary>Every discrete flight command (the two triggers, the weapon selectors, respawn)
    /// is swallowed. No crash-cam timer brings the pilot back. The stick and the throttle still
    /// fly the aeroplane.</summary>
    CommandsOnly,

    /// <summary>The above, and the stick reads neutral over the lever the pilot left, so the
    /// aeroplane flies on as trimmed.</summary>
    All,
}

/// <summary>
/// The flying aircraft. It polls the seat's devices into a <see cref="FlightModel"/>, applies the
/// result to this node's transform, then drives the camera and the pilot HUD.
/// The controls are in docs/controls.md, and the collaborators in this module's entry in
/// docs/architecture.md.
/// Hitting terrain or a building crashes the plane: explosion, airframe hidden, frozen at the
/// impact point. The seat's own Respawn control, which its crash prompt names, brings it back.
/// ⚠ P (or gamepad Start) halts the WHOLE simulation, not just this plane; see
/// <see cref="Pause"/>.
/// </summary>
public partial class FlightController : Node3D
{
    /// <summary><c>weapons.gunAmmoCap</c> (config.json) default: 0 = off, full stock gun capacity.
    /// A positive value caps every firable gun group's load to that many rounds, a testing knob for
    /// the low-ammo cases (chiefly the on-empty group hand-off) that thousands of stock rounds make
    /// tedious to reach. Capped at each group's real capacity; the gauge reads full at the cap.</summary>
    public const int GunAmmoCapDefault = 0;

    /// <summary><c>weapons.ordnanceCap</c> (config.json) default: 0 = off, full stock pylon load,
    /// the same knob as <see cref="GunAmmoCapDefault"/>, for hardpoints instead of gun groups.</summary>
    public const int OrdnanceCapDefault = 0;

    /// <summary>Own-plane sound, if the sound archive was found (add as a child too).</summary>
    public FlightAudio? Audio;

    /// <summary>The positional twin of <see cref="Audio"/>, carried by an AI-flown aircraft instead
    /// of it: engine loops on 3D emitters, culled by distance. Never both, own-ship audio is
    /// non-positional by design, and a rig with a person in it takes <see cref="Audio"/>.</summary>
    public AiEngineAudio? EngineAudio;

    /// <summary>The weapon half of that positional pair, again carried by an AI-flown aircraft
    /// instead of <see cref="Audio"/>: the gun loop and the dry cue on 3D emitters, culled by each
    /// cue's own authored audible distance. Separate from <see cref="EngineAudio"/> because that
    /// component's contract is the engine slots alone.</summary>
    public AiWeaponAudio? WeaponAudio;

    /// <summary>The visible aircraft model (a child of this node); hidden while crashed.</summary>
    public Node3D? PlaneModel;

    /// <summary>The wobble oscillators and the pivot they turn, the node the assembler hung
    /// <see cref="PlaneModel"/> under. Null when no rig assembly ran (parked lab planes).</summary>
    public PlaneShake? Shake;
    public Node3D? ShakePivot;

    /// <summary>Spins the plane's propeller/rotor blur discs; advanced each frame,
    /// throttle-scaled. Null if the model has no propeller nodes.</summary>
    public PropAnimator? Props;

    /// <summary>Flashes the plane's wingtip flares on the original's 1.5 s cycle; advanced
    /// each frame. Null if the model has no wing-flare nodes.</summary>
    public WingLightBlinker? WingLights;

    /// <summary>The exhaust smoke a commanded lever ahead of the live one streams; advanced on
    /// each sim step, the clock the lever slews on. Null if the model has no exhaust nodes.</summary>
    public ExhaustSmoke? ExhaustSmoke;

    /// <summary>The chapter-authored pale speed wisps spawned ahead of this aircraft; one private
    /// instance per rendered player view.</summary>
    public SpeedCue? SpeedCue;

    /// <summary>The enhanced presentation's wind streaks around this pane's camera, drawn over the
    /// authored wisps above; null on the faithful path. One instance per rendered player view.</summary>
    public WindStreaks? WindStreaks;

    /// <summary>Deflects the plane's ailerons/elevators/rudders with stick input;
    /// advanced each frame. Null if the model has no control-surface nodes.</summary>
    public ControlSurfaceAnimator? Surfaces;

    /// <summary>The airframe collision boxes (fuselage/wings/tail), swept along each
    /// physics frame's motion so wingtips and tail collide with obstacles. Null falls
    /// back to the center-ray-only test.</summary>
    public PlaneCollider? Collider;

    /// <summary>The airframe's physics body on the aircraft collision layer, built in
    /// <c>_Ready</c> from <see cref="Collider"/>'s own boxes: what a projectile ray or another
    /// plane's sweep strikes. This plane's own queries exclude it (<see cref="AircraftBody.ExcludeSelf"/>).
    /// Null when no collider boxes could be derived, the plane is then unhittable.</summary>
    public AircraftBody? Body;

    /// <summary>Per-part hit points from the vehicle def's destroyable_parts.
    /// When set, collisions below the crash threshold damage the struck
    /// part and the plane flies on; null means any hit crashes.</summary>
    public PlaneDamage? Damage;

    /// <summary>The livery this aircraft's model was painted with, set once by whichever assembler
    /// built it. Read back by an airframe swap that needs to carry a captured rig's own scheme
    /// onto the rig it rebuilds (docs/formats/anim-definitions/cutscenes.md).</summary>
    public PaintScheme? Scheme;

    /// <summary>Whether this aircraft was built under the ShippedSkins reading. That is a roster
    /// spawn on a team other than the player's, which draws no default pattern of its own. Its own
    /// def's authored livery still reaches it. A swap has to carry this alongside
    /// <see cref="Scheme"/>. A captured rig resolved this way and painted nothing is not "no scheme
    /// carried". The rebuild must not fall back to this pilot's own default livery either.</summary>
    public bool ShippedSkins;

    /// <summary>The painter that composited <see cref="Scheme"/> onto this aircraft's skins, null
    /// when it flies the bare shipped textures. Exposed so a swap suite can read the actual
    /// painted output a rebuild carries, rather than comparing the scheme record alone.</summary>
    public PlanePainter? Painter;

    /// <summary>Applies a plane collision's health damage to the struck world node, returning true
    /// iff it was a <c>WeaponOrCollideHit</c> destructible (the 44 facades/windows/agyrobus), in
    /// which case the object breaks and the plane flies THROUGH it. EVERY destructible takes the
    /// damage; the return value is the plane's fate alone. Wired to
    /// <c>AnimRuntime.CollideDamageAt</c>; null (a viewer/static build with no world runtime)
    /// makes every collision solid and harmless.</summary>
    public System.Func<Node?, float, bool>? CollideDamageSink;

    /// <summary>The session's race flag, stamped on every aircraft a race session builds. Its body
    /// then never sits on the aircraft layer, so no sweep, ray or round finds it and no two
    /// aircraft ram. A human pilot carrying it is also off every target cycle. Set before the
    /// node enters the tree; docs/architecture/Flight.md has the rest of race presence.</summary>
    public bool Racing;

    /// <summary>Plays a named effect def at a world point through the session's world-effects
    /// runtime, the survivable graze's authored <c>touchdown_*</c> reaction. Same sink shape
    /// as <c>ProjectilePool.EffectSink</c>; null (no world, or a build with no effects runtime)
    /// leaves the scrape's sound without its sparks/dust/splash.</summary>
    public System.Action<string, Vector3>? GrazeEffectSink;

    /// <summary>The graze family's def vector, the session's ONE <c>touchdown_*</c> table
    /// (<c>WorldEffectsFactory.TouchdownDefs</c>), indexed by the scraped material's surface id by
    /// the same cascade <see cref="CrashDefs"/> uses. Null on a build with no world-effects runtime,
    /// which leaves a scrape with neither its def nor its bark, exactly as the original leaves it
    /// when the vector cannot answer, because the sound is authored inside the def.</summary>
    public SurfaceDefTable? TouchdownDefs;

    /// <summary>Visible damage: torn-skin pdpanel flips + the authored damage-stage anims
    /// (panel burns, fuel leak, heavy prop1 trail), driven from the data's injure_anims
    /// thresholds through the rig runtime. Optional.</summary>
    public DamageVisuals? Visuals;

    /// <summary>This plane's stock loadout bound to its model, the gun groups (with independent
    /// ammo counters) + hardpoints the firing code draws from. Null disables weapons.</summary>
    public Loadout? Loadout;

    /// <summary>The shared world's projectile/effect pool guns and hardpoints fire into. Null
    /// disables weapons.</summary>
    public ProjectilePool? Projectiles;

    /// <summary>The FLYOUT-model rockets mounted under the wings, one per loaded pylon, hidden as
    /// each pylon's ammo depletes. Rides the plane; null when nothing could be mounted (viewer, or a
    /// chapter gamez lacking the prototype roots).</summary>
    public PylonOrdnance? Ordnance;

    /// <summary>The world's smoke screens, which a <c>SMOKE_SCREEN</c> pylon lays into instead of
    /// spawning a round. Null in a session that runs no screens (the weapon lab, a suite): the
    /// weapon then still spends its ammo and lays nothing.</summary>
    public SmokeScreens? SmokeScreens;

    /// <summary>--infinite-ammo: guns/hardpoints fire without depleting (frictionless testing).</summary>
    public bool InfiniteAmmo;

    /// <summary>--ammo=N: overrides both <c>weapons.gunAmmoCap</c> and <c>weapons.ordnanceCap</c> at
    /// rig build, so the low-ammo start survives <c>--det</c> (which drops config.json entirely).
    /// Null when the flag was absent, falls through to the config.json knobs.</summary>
    public int? AmmoCapOverride;

    /// <summary>--fire: hold the gun trigger down (scripted screenshot / soak runs), as a scripted
    /// hold profile does for flight input.</summary>
    public bool AutoFire;

    /// <summary>--fire-rockets: hold the rocket trigger down (scripted screenshot / soak runs).
    /// Unlike a human pull (one rocket per press), this auto-repeats at the launch cooldown.</summary>
    public bool AutoFireRockets;

    /// <summary>Forces <see cref="AutoLandPressed"/> true, the way <see cref="AutoFire"/> forces the
    /// gun trigger: a suite's twin for the auto-land button, with no live key or pad to press.</summary>
    public bool AutoLand;

    /// <summary>A seat flown elsewhere: its owner's auto-land button as the owner last reported it.
    /// The only press such a seat has, since no key or pad on this machine is its.</summary>
    public bool RemoteAutoLand;

    /// <summary>Holds the nitro command down, the way <see cref="AutoLand"/> holds the auto-land
    /// button: a suite's twin for the N key, so a rig built the way a session builds one can reach
    /// the engage edge through the production step instead of calling the animation runtime itself.
    /// A held command is what the original's own arm reads, so holding it is not a shortcut past
    /// the state machine.</summary>
    public bool AutoNitro;

    /// <summary>Whether <c>LandingApproachRuntime</c>'s auto row currently passes for this
    /// aircraft, fed once a frame by the session that owns the trigger. Drives the HUD prompt.</summary>
    public bool AutoLandOffered;

    /// <summary>--gun-select=N: the gun selector's initial firable group (0-based; 0 = the first
    /// group, the default). Only one gun group fires at a time. A headless testing hook so a scripted
    /// run can fire one group in isolation; interactively the selector cycles with F3 / gamepad D-pad Right.</summary>
    public int InitialGunSelect;

    /// <summary>This airframe's DESTROY def, the anim slot the original starts the instant health
    /// reaches zero (<c>fury-fury</c>, <c>player-player</c>), where <see cref="CrashDefs"/> is the
    /// GROUND-IMPACT slot. Set alongside <see cref="CrashRuntime"/>; null leaves a kill with no
    /// wreck at all, which is what hiding the airframe on the death frame used to look like.</summary>
    public string? DestroyDef;

    /// <summary>Whether <see cref="DestroyDef"/> takes the hull over itself (an <c>ObjectMotion</c>
    /// on <c>MAIN_ROOT_NODE</c>, with its own bounce landing), true on all eleven airframe defs,
    /// false on <c>player</c>. It says who LANDS the wreck, not who flies it: every dead hull flies
    /// itself until the def's <c>Callback 15</c>. Derived by <c>EffectCatalogue.FliesOwnHull</c>.</summary>
    public bool DestroyDefFliesWreck;

    /// <summary>The stunt run, when flying --stunt: danger-zone gate
    /// detection, tested against the plane each physics frame. Set, the respawn control splits: a
    /// tap keeps completed zones and the running clock (<see cref="ReturnToLastZone"/>), a hold
    /// reruns it (<see cref="Rerun"/>). Null in free flight.</summary>
    public StuntMission? Stunt;

    /// <summary>The count <see cref="Rerun"/> opens a fresh run with, or null for none.
    /// ⚠ Never set under <c>--det</c>: a scripted run must stay byte-identical.</summary>
    public IReadOnlyList<StartCountPhase>? RerunCount;

    /// <summary>This pane's Danger Zone camera: one latched photograph per marker per run, stepped
    /// from <see cref="SimStep"/> beside the run itself. Null in free flight and on every rig with
    /// no pane of its own to photograph.</summary>
    public StuntCapture? StuntShots;

    /// <summary>The eye both Danger Zone writers photograph this pilot through, posed ahead of the
    /// aircraft rather than at the pilot's view. Null on every rig with no pane of its own.</summary>
    public DangerZonePhotograph? Photograph;

    /// <summary>The end-of-run results overlay: splits + total + best-time on
    /// AllComplete. Added to the HUD canvas last (drawn over the marker/dials); wakes itself on
    /// the run's RunCompleted. Null in free flight and in Instant Action, whose pilot flies on past
    /// the finish. A bare <see cref="Control"/> because the board is UI's own type, which the
    /// flight layer holds and attaches but never names.</summary>
    public Control? Scoreboard;

    /// <summary>The per-pane match status line, <c>--vs</c> only: the match timer/K-D/leader line.
    /// Added to the HUD canvas; fed nothing per frame, it pulls VersusMatch's own live
    /// state.</summary>
    public VersusStatusLine? VersusStatusLine;

    /// <summary>The time-attack race this plane is one seat of, or null flying solo. Set, a
    /// rerun of this pilot's run is taken only while <see cref="StuntRace.MayStartRun"/>, and any
    /// respawn only while <see cref="StuntRace.MayRespawn"/>. Once
    /// the race has ended, R is a new window for every pilot through <see cref="RerunRace"/>.</summary>
    public StuntRace? Race;

    /// <summary>Reruns the race as a new window in place; the session does the work, since it owns
    /// every player's plane. An Instant Action race is restarted instead, as every Instant Action
    /// mission is. Invoked when a player presses R on the shared results board.</summary>
    public Action? RerunRace;

    /// <summary>What <see cref="InputAction.ToggleGraphicsMode"/> does, set by the session for a
    /// seat somebody sits at: the launcher's live switch, which is process-wide rather than this
    /// plane's. Null leaves the action inert, as on an AI or a suite's bare rig.</summary>
    public Action? ToggleGraphicsMode;

    /// <summary>What <see cref="InputAction.CycleHudMode"/> does, set by the session for a seat
    /// somebody sits at: the step of the process-wide <see cref="Utils.HudModeSetting"/> across every
    /// local pane. Null leaves the action inert, as on an AI or a suite's bare rig.</summary>
    public Action? CycleHudMode;

    /// <summary>What <see cref="InputAction.EditHudLayout"/> does, set by the session for a seat
    /// somebody sits at: the HUD layout editor opened over this seat's pane. Null leaves the action
    /// inert, as on an AI or a suite's bare rig.</summary>
    public Action<FlightController>? EditHudLayout;

    /// <summary>What <see cref="InputAction.RecenterHeadset"/> does, and under a headset
    /// <see cref="InputAction.LookCenter"/> and <see cref="InputAction.LookBack"/> too: the VR seat's
    /// recenter, set by the session for the seat the headset flies. Null, in every flat session,
    /// leaves the action inert.</summary>
    public Action? RecenterHeadset;

    /// <summary>Where this seat's four flight orders go, set by a career sortie on its captain. Null
    /// elsewhere, where the order actions read nothing and held Y takes no d-pad direction.</summary>
    public Action<FlightOrder>? FlightOrdered;

    /// <summary>The dogfight this plane is one seat of, or null outside <c>--vs</c>. Set, once
    /// <see cref="VersusMatch.Completed"/> any player's R goes to <see cref="RestartMatch"/>
    /// instead of "respawn me", checked before the crash branch. That is the R-ownership rule
    /// <see cref="Race"/>/<see cref="RerunRace"/> follow. The board waits out the end's hold, in
    /// which the world flies on and <see cref="RestartMatch"/> does nothing.</summary>
    public VersusMatch? Match;

    /// <summary><c>--debug-scores</c>: this seat reads Display Scores as held for the whole run. It is
    /// the scripted twin of holding Tab, for a shot of the scores table.</summary>
    public bool DebugHoldScores;

    /// <summary>Restarts the whole match (the session owns every player's plane, so it does the
    /// work): scores and clock reset, every plane respawns. Invoked when a player presses R on the
    /// dogfight results board.</summary>
    public Action? RestartMatch;

    /// <summary>Run at the end of every <see cref="Respawn"/>, once the new pose stands, for what
    /// the seat's assembler owes a fresh airframe beyond the reset here. A bot seat starts its AI
    /// pilot over on it. Null, the default, adds nothing, and a mission AI keeps its orders through
    /// a respawn.</summary>
    public Action? Respawned;

    /// <summary>Splitscreen pause bookkeeping, the SAME instance on every rig, assigned by
    /// <c>GameSession</c> the way <see cref="Match"/> is. Any player's Start/P here can pause
    /// everyone, but only <see cref="PauseState.OwnerPlayerIndex"/> can resume. It is null only on
    /// the suites' bare rigs. <see cref="AllowPause"/> is false there too, so <see cref="Pause"/>
    /// never fires and the null is never read.</summary>
    public PauseState? PauseState;

    /// <summary>0-based player index, this plane's seat in the race and its pane, and the
    /// identity a round it fired carries (<c>ProjectilePool.Spawn</c>'s shooter id).</summary>
    public int PlayerIndex;

    /// <summary>This pilot's target selection, or null for a seat that
    /// does no targeting (every AI rig, and the suites' bare rigs). Set by
    /// <c>HumanFlightAdapter</c> on each human pane; <see cref="TargetInput"/> feeds it every
    /// frame. Read <c>Targeting.Current</c> for the selected target, that is the property the
    /// marker, Track Target's camera and any later AI-order consumer are meant to read.</summary>
    public TargetSelection? Targeting;

    /// <summary>Whether a person is flying this plane. Gates the gun aim assist
    /// (B6): true runs <see cref="AimAssist"/> as normal, false takes the muzzle axis
    /// unassisted, the same fallback a barrel with no slot already uses. Defaults true; the AI
    /// spawner sets it false. It is the original's human-versus-AI split (`FUN_004b6530`'s
    /// else-branch), not "pane 1 only".</summary>
    public bool IsHumanPiloted = true;

    /// <summary>This pilot's chance to bail out of a down, <c>constitution_chance</c> at its rating,
    /// set by the session as the AI spawns. A person's rig ignores it (<see cref="BailedOut"/>).</summary>
    public float BailChance;

    /// <summary>The remake-only leading aim assist: each gun round leaves along this shot's own
    /// intercept, then the shipped scatter (<see cref="AimAssist.FireDirection"/>). Off is the
    /// original's lagging slot. Read per shot, so a pause apply takes effect on the next round.</summary>
    public bool LeadingAimAssist;

    /// <summary>The remake-only lead marker: this pane's <see cref="TargetHud"/> marks the tracked
    /// hostile's intercept for the selected gun group (<see cref="LeadPointFor"/>). Read per frame.</summary>
    public bool LeadMarker;

    /// <summary>A Dogfight's bot seat: AI-piloted (<see cref="IsHumanPiloted"/> false) but standing in
    /// a person's seat, so its contacts take a person's rule (<see cref="TakesPersonsContactRule"/>).
    /// Set by the seat assembler on every machine; world AI never sets it.</summary>
    public bool IsBotSeat;

    /// <summary>This plane's carried turret gunners: built by the rig assembler from the
    /// vehicle def's <c>turrets</c> block against <c>ai.zrd</c>, ticked from <see cref="SimStep"/>
    /// (so a crash silences them), and collected into every shooter's aim-assist candidate set
    /// through <see cref="ProjectilePool.CollectTurrets"/>. Empty on the six turretless airframes.</summary>
    public TurretController[] Turrets = Array.Empty<TurretController>();

    /// <summary>The non-player input source: set (with <see cref="IsHumanPiloted"/> false), it
    /// replaces the keyboard/pad read each sim step, the way a scripted hold profile does for
    /// scripted runs, collision, weapons, damage and crash downstream are byte-for-byte the
    /// player's path. ⚠ The FLIGHT MODEL is the one exception: construction selects the AI force
    /// path off this same split (<see cref="FlightModel.UsesAiForcePath"/>).</summary>
    public AiPilot? Pilot;

    /// <summary>Somebody else's machine owns this airframe. Set, the sim step takes the pose out
    /// of this buffer instead of running <see cref="FlightModel"/>. Every rule that would move the
    /// aeroplane locally is off with it, named at <see cref="RemoteOwned"/>. Being shot, damaged,
    /// heard, marked and crashed all stay live. The buffer's presence IS the ownership, so the two
    /// cannot disagree. A session fills it from received aircraft-state messages.</summary>
    public Net.RemotePoseBuffer? RemotePoses;

    /// <summary>Set, every projectile strike on this airframe is offered here first. A true
    /// answer means the round was dealt with elsewhere and nothing is spent locally. A networked
    /// session uses it to send the shooter's claim to the machine that owns the victim, which is
    /// the only one that applies damage. Unset (a mission, splitscreen, every AI rig), each hit
    /// lands where it always did.</summary>
    public Func<AircraftHit, bool>? HitRouter;

    /// <summary>The nitro boost lifecycle. <see cref="NitroSystem.Installed"/> is the build's
    /// (the hangar's nitrous engine pick, or the AI spawn's roster flag); the command arm, the
    /// AI maneuver arm, the tank and the animation edges run from <see cref="SimStep"/>.</summary>
    public NitroSystem Nitro = new();

    /// <summary>The Enhanced-only headlight. Only a seat flown here switches it from its controls; a
    /// remote seat's switch arrives in its samples, and an AI never touches it.</summary>
    public Headlight Headlight = new();

    /// <summary>The flown tank, burned by <see cref="ReadKeyboard"/> and refilled at every spawn.
    /// Only the human lever path touches it, which is the original's player-only gate; a pilot-flown
    /// aircraft leaves it full. Nitro burns nothing here: the burn reads the lever, not the boost
    /// flag.</summary>
    public FuelTank Fuel = new();

    /// <summary>Where the human pilots are, as one snapshot per call, the seam the flight model's
    /// far-field plant is selected on (<see cref="FlightModel.FarFieldPlant"/>). The session binds
    /// the same snapshot every other "who is nearest" consumer reads. Null (every rig built without
    /// a session) leaves the distance at zero, which keeps that rig on near-field aerodynamics.
    /// ⚠ Set on AI rigs. A human rig's nearest human is itself, so the distance is always 0.</summary>
    public Func<IReadOnlyList<Vector3>>? HumanPositions;

    /// <summary>The world's destructibles, when this session has a world runtime, the aim assist's
    /// third candidate list (an approximation of the original's `targets.zrd`
    /// `MStructList`). Null in every build with no world (the weapon lab, the suites), which costs
    /// the scan nothing: that pass simply iterates an empty list.</summary>
    public DestructibleRegistry? Destructibles;

    /// <summary>The mission's surface vehicles, when this session built any, on the SAME candidate
    /// list the aircraft roster feeds (`VehicleList`, docs/org/aim-assist.md "The four lists": the
    /// decoded list holds "aircraft and AI ground/sea vehicles"), never the structure or turret one.
    /// Null in every build with no world or no hull spawned, which costs the scan nothing.</summary>
    public ISurfaceVehicles? SurfaceVehicles;

    /// <summary>Draw the collision probe, the swept ray plus the airframe boxes the
    /// crash test sweeps each physics frame, in green (red on the impact frame).</summary>
    public bool DebugCollision;

    /// <summary>The gamepad devices that fly THIS plane (splitscreen). Null, the
    /// single-player default, means every connected pad flies it (see <see cref="PadPressed"/>).
    /// In splitscreen each player is bound to its own device so P2's stick never moves P1.</summary>
    public int[]? PadDevices;

    /// <summary>Whether the keyboard flies this plane. Single player and splitscreen P1: true;
    /// P2–P4 are pad-only (there is one keyboard).</summary>
    public bool UseKeyboard = true;

    /// <summary>While this answers true the seat's keyboard and mouse read idle, as a pad-only
    /// seat's do. A chat line being typed holds the keys, so its letters fly nothing.</summary>
    public Func<bool>? KeyboardHeld;

    /// <summary>Where the HUD <see cref="CanvasLayer"/> is parented. Null (single player) keeps it
    /// a child of this node, i.e. the main viewport. Splitscreen sets the player's SubViewport so
    /// the dials/compass draw in that player's pane only. A headset sets the HUD panel's surface.</summary>
    public Node? HudParent;

    /// <summary>Whether P / gamepad-Start reads on this rig at all. True for every human rig,
    /// splitscreen included: the freeze halts the shared simulation for everyone
    /// regardless of who pressed it, and <see cref="PauseState"/> is what keeps a second player
    /// from stealing the resume. False for AI rigs and the suites' bare test rigs, which have no
    /// pause key to read.</summary>
    public bool AllowPause = true;

    /// <summary>Debug/testing (--debug-scoreboard): force-complete the stunt run on the first
    /// physics frame so the results scoreboard renders deterministically for a screenshot. No
    /// effect without a stunt run.</summary>
    public bool DebugCompleteStunt;

    /// <summary>The view mode this pilot starts in (<c>--view=cockpit</c>/<c>=nose</c>); Chase, the
    /// default, is exactly today's behaviour. The live value is the camera's
    /// (<see cref="CameraController.ViewMode"/>) once <see cref="Setup"/> has run, because the
    /// cycle key changes it; this field only seeds it.</summary>
    public PilotViewMode PinnedViewMode = PilotViewMode.Chase;

    /// <summary>Out of lives: this pilot stays crashed for the rest of the mission, and neither R
    /// nor <see cref="Rule"/>'s timer brings it back. The session hands its pane to a
    /// <see cref="SpectatorCamera"/> and the others fly on. Set by
    /// the session's own lives ledger (<c>InstantActionRuntime.NotifyPilotDown</c>), never from
    /// here; this node holds no mission state and decides no rule.</summary>
    public bool Spectating;

    /// <summary>This pilot's crash is final for the mission: a campaign human whose aircraft is
    /// lost. Neither R nor <see cref="Rule"/>'s timer brings the wreck back, and no
    /// prompt offers it. Set by the campaign director, never from here; <c>--no-crash-loss</c>
    /// leaves it unset.</summary>
    public bool CrashIsFinal;

    /// <summary>The living aircraft an out-of-lives Dogfight pilot watches in chase view, or null
    /// to hold the crash camera. Picked by the session (<see cref="VersusMatch.NextWatched"/>).</summary>
    public FlightController? Watching;

    /// <summary>How far this seat's controls are held back while the world flies on, see
    /// <see cref="FlightControlHold"/>. Set by the session's own director around an ending the
    /// player watches out, never from here; an aircraft nobody holds is unaffected.</summary>
    public FlightControlHold ControlHold;

    internal const float ThrottleRate = 0.5f;    // full sweep in 2 s, the commanded and the live lever alike
    // Spawn throttle/speed come from the mission's PLAYER_INIT via Setup (docs/formats/spawns.md).
    // ⚠ These two are only the no-mission fallback (labs, tests, AI rigs), and they are the OLD
    // placeholder, deliberately: the original gives an AI aircraft min(plane_speed_max, fd_speed),
    // which is decoded but not landed, so moving them to the player's 18 m/s would be a third
    // invented answer rather than that rule (docs/org/flightModel.md, "What this changes" #13).
    private const float FallbackSpawnThrottle = 0.5f;
    private const float FallbackSpawnSpeed = 53.6f;
    private const float CarrierDropThrottle = 0.1f;

    // The speed a cutscene's re-placement flies out at, along the placed nose. The original writes
    // it straight into the vehicle's velocity at the re-placing callback, as the placed rotation's
    // own forward axis times this literal (docs/formats/anim-definitions/cutscenes.md).
    private const float ReplacedSpeed = 53.6448f;
    private const float UnderMapY = 0f;        // C1 terrain sits at y≈100+; below this we're lost
    // How often the under-map backstop may write a line. Not a tuned quantity: it exists only so a
    // stuck aircraft's per-frame resets read as a rate and a count rather than a flood of lines.
    private const float UnderMapReportInterval = 1f;
    // ANIM_STATE's RUNNING, the value AnimRuntime.AnimStateOf reports while an instance is live.
    private const int AnimRunning = 2;
    private const float DebugFinishStagger = 1.5f; // s between players' forced finishes (--debug-scoreboard in a race)

    private const float GrazeReactionInterval = 1.5f; // s between graze reactions, NOT a tuned value:
                                                      // the touchdown defs stop their own puffer at
                                                      // ANIMATION_OFFSET 1.5, so this is one whole authored
                                                      // reaction per scrape rather than a restart per frame
    private const float PropIdleSpin = 0.4f;    // blur discs still turn at zero throttle (windmilling)

    // Everything this pane draws for its pilot. Always present, so no site has to ask whether
    // there is a HUD: an aircraft with no readouts built simply has a module that draws nothing.
    private readonly FlightHud _pilotHud = new();
    // Which state this aircraft is in and what moves it between them, including the spawn timers.
    // Every transition below reports what it did and this node performs it (Decision 7).
    private readonly AircraftLifecycle _lifecycle = new();
    private readonly SweepCadence _sweep = new();    // the original's alternate-step sweep and its carried motion
    private readonly AimCandidateSet _aimCandidates = new(); // rebuilt once per fire call (B4/B5)
    private readonly AiWeaponsDrive _aiWeapons;    // the AI gunner and rocketeer's per-tick drive
    private readonly RandomNumberGenerator _aimRng = Rng.Stream(Rng.Weapons); // the assist's 1° launch scatter
    // A stunt run's respawn split, start count and tap return; this aircraft performs its answers.
    private readonly StuntRunControl _run = new();
    // AutoRespawnDue as a delegate built once: an instance method group would allocate one per call.
    private readonly Func<float, bool> _autoRespawnDue;
    // CrashRuntime as a deferred read, so the propeller slot forces an armed rig only on a change.
    private readonly Func<AnimRuntime?> _rigOnDemand;

    // This seat's keymap and every reader of its devices, polled once per rendered frame.
    private readonly SeatControls _controls;
    // Contact detection over the world seam below: the hull sweep, the probes and the centre ray.
    private readonly AircraftContactSweep _contactSweep;
    // The pad haptics for this seat, routed to the same devices the bindings above read. A
    // splitscreen pane therefore rumbles its own pilot's controller and no other. The shot total is
    // what turns the carried gunners' running counters into a fired-this-tick edge.
    private readonly PadRumble _rumble;
    private int _turretShots;

    // The unsplit respawn control's press: set once it has respawned, cleared when it reads up.
    // ⚠ Never a level read. A held press would place the aeroplane again on every step it stays
    // down, each a fresh pick of the dogfight's rotation.
    private bool _respawnPressTaken;

    // The message table this seat's control prompts take their wording from, null on a rig built
    // with none (which then reads the prompt's own data-less stand-in).
    private Messages? _strings;

    private FlightModel _model = null!;
    private CameraController? _cam;              // null on an AI rig, no view rides this plane
    private bool _deathCamera;                   // the pilot's own destruction holds the view; the
                                                 // one camera that keeps writing while crashed,
                                                 // since it re-aims at the falling wreck
    private FlightController? _watchedPrev;      // the aircraft last frame's spectating view held
    private Camera3D? _viewCamera;
    private CanvasLayer? _hudCanvas;             // the whole HUD layer; ApplyHudCanvas hides it (the
                                                 // original's crash camera shows no HUD, footage);
                                                 // never built on an AI rig
    private bool _staticCamera;                  // a crash or death camera holds the view (ApplyHudCanvas)
    private CanvasLayer? _messageCanvas;         // the message stack's own layer, which the crash
                                                 // hide above deliberately leaves up
    private Vector3 _spawnPos;
    private (Vector3 Pos, Vector3 LookAt)? _grantedPlacement; // a granted pose, armed by RespawnAt
    private Basis _spawnAttitude;
    private float _spawnThrottle = FallbackSpawnThrottle;
    private float _spawnSpeed = FallbackSpawnSpeed;
    private float _throttle;                     // the live lever (+0x128), slewing toward the next
    private float _throttleSetting;              // the commanded lever (+0x124) the controls write
    private float _leverGap;                     // commanded minus live, read before this step's slew
    private double _sinceTelemetry;
    private float _sinceUnderMapReport;          // s since the under-map backstop last reported
    private int _underMapResets;                 // its running count, which is how a loop reads
    private WarningShotCue? _warningShots;       // the incoming-fire shield's shipped accumulator
    private CanopyHoleCue? _canopyHoles;         // the canopy-glass cue's decoded cadence
    private System.Random? _canopyRng;           // built on the first round that lands, not at Setup
    private FlightInput _lastInput;              // this physics frame's stick input (drives the surfaces)
    // s until auto-rematch on a finished race (scripted hold runs only). Not the lifecycle's
    // respawn timer: this one belongs to a results board, which no aircraft state reaches.
    private float _autoRerunIn = AircraftLifecycle.AutoRespawnDelay;

    /// <summary>When set (from <see cref="FlightControllerBuild.HoldSegments"/>), replaces keyboard
    /// input for automated screenshot/demo runs: each segment holds its input for its duration
    /// (seconds of sim time), the last holds forever, and a respawn restarts the sequence
    /// (<see cref="ScriptedInputSource.Reset"/>). Such runs are unattended, so a crash
    /// auto-respawns after a short pause.</summary>
    private (FlightInput Input, float Duration)[]? _holdSegments;

    // A stick the caller supplied outright (FlightControllerBuild.InputSource), ahead of every
    // other arm.
    private IFlightInputSource? _suppliedInputSource;
    private (bool All, bool Team) _chatPrev;     // previous frame's two chat keys (edge detection)
    private bool _graphicsTogglePrev;            // previous frame's ToggleGraphicsMode state (edge detection)
    private bool _hudModePrev;                   // previous frame's CycleHudMode state (edge detection)
    private bool _hudEditPrev;                   // previous frame's EditHudLayout state (edge detection)
    private bool _recenterPrev;                  // previous frame's RecenterHeadset state (edge detection)
    private bool _headlightPrev;                 // previous frame's headlight switch (edge detection)
    private XrChase? _headset;                   // Headset's backing field, handed to each camera Setup builds
    // The built parent, pose and visibility of every node the death defs play on, captured before
    // the first crash. That covers the airframe, the wreck and the adopted eject pilot. A
    // RESET_STATE re-poses only what it names, so Respawn undoes the rest from this. Bound with the
    // rest of the crash rig.
    private IReadOnlyList<(Node3D Node, Node3D? Parent, Transform3D RestPose, bool Visible)>? _crashRestStates;
    private AnimRuntime? _crashRuntime;          // the bound rig; reached through CrashRuntime, which forces the build below
    private Node3D? _crashAnchor;                // the rig's `player` anchor, bound with it
    private Node3D? _viewCameraProxy;            // the rig-local `camera1`; see EnsureViewCameraProxy
    private Action? _pendingCrashRig;            // a rig armed but not built yet; see ArmPendingCrashRig
    private IWorldQuery? _worldQuery;             // the sweep/ray seam; bound in Bind, lazy for bare test rigs
    private AircraftContactResolver? _contacts;   // the contact rules; lazy, over the same seam
    private IFlightInputSource? _inputSource;     // which stick flies this aircraft; bound in Bind, lazy for bare test rigs
    private AssistedState _assisted;             // the Assisted law's carry; default on spawn, hold and a scheme switch
    private float _grazeReactionCooldown;        // s left before the next touchdown_* reaction
    private int _projectileHitsLogged;           // verification breadcrumb: the first few hits log
    private int _cannonHitsLogged;               // the same for the cannon cues; see LogsCannonHit
    private FireControl? _fire;                  // the fire-control state machine; built in _Ready with the loadout
    private GunGroup[] _firableGuns = Array.Empty<GunGroup>(); // the firable gun groups in _fire's slot order (muzzle nodes, live ammo)
    private GunAimSlot[][] _aimSlots = Array.Empty<GunAimSlot[]>(); // per _firableGuns group, one slot per muzzle, B2's assist state
    private bool _aimLoggedFirst;                // verification breadcrumb: the assist's first snap logs once
    private bool _aimListsLogged;                // verification breadcrumb: the candidate list sizes log once
    private bool _groundBlowLoggedFirst;         // verification breadcrumb: ground blow's first repelling hit
    private bool _gunLoopOn;                     // the firing loop sound is currently playing
    private bool _aiNitroArmed;                  // the current AI nitro maneuver already engaged
    private bool[] _gunLoggedFirst = Array.Empty<bool>(); // verification breadcrumb: each group logs its first live round once
    private int _rocketsLaunched;                // verification breadcrumb: the first few launches log their pylon
    private int? _team;                          // Team's backing field, null until overridden (B7)
    private int? _localPlayer;                   // LocalPlayer's backing field, null until set
    private bool _held;                          // Held's backing field, the airframe is pinned (weapon lab)
    private bool _cameraOwned;                   // CameraOwned's backing field, the lab's free camera has the view
    private bool _orbitPrev;                    // edge detection for entering the orbit (halt or hold)
    private bool _reseedOrbit;                   // the free camera handed the view back; re-seed from where it left it
    private bool _heldPinned;                    // the pinned pose below is valid (captured on the first held step)
    private Vector3 _heldPos;                    // the pinned position, re-applied through the model every held step
    private Basis _heldAttitude;                 // the pinned attitude, ditto

    // The sim advances on the 60 Hz physics tick while rendering runs at the display rate, so
    // drawing the raw sim pose stutters the plane against the smoothly-moving chase camera at
    // any render rate above 60 fps, in proportion to speed. SimStep records the last two sim
    // poses; _Process draws between them at the physics interpolation fraction. Realtime clock
    // only, a parent-driven (fixed-dt) clock draws the exact sim pose, keeping scripted
    // captures byte-identical.
    private Transform3D _simPrev = Transform3D.Identity;
    private Transform3D _simCurr = Transform3D.Identity;
    private Transform3D _renderPose = Transform3D.Identity; // the pose actually drawn this frame
    // Where the aircraft stood when a cutscene began staging it (StageAt), and the flag that it is
    // being staged at all. ResumeAt replaces the pose with the one the cutscene re-places the pilot
    // at, and raises the flag below so the hand-back moves the flight model too.
    private Transform3D? _stagedFrom;
    private bool _resumePlaced;
    // The model's own speed and throttle the instant staging began, captured alongside
    // _stagedFrom: Held pins both at zero for every step it holds (its own contract, shared with
    // the weapon lab), so a hand-back naming no re-placement has nothing else to resume them from.
    private float? _stagedSpeed;
    private float? _stagedThrottle;
    private string? _nodeName;    // NodeName's copy, dropped on a rename and on leaving the tree

    public FlightController()
    {
        Renamed += () => _nodeName = null;
        _controls = new SeatControls(() => PadDevices, () => LocalPlayer, () => PlayerIndex, ComposeControlPrompts);
        _rumble = new PadRumble(() => PadDevices, _controls.Profile.Device);
        _rigOnDemand = () => CrashRuntime;
        _contactSweep = new AircraftContactSweep(() => World);
        _autoRespawnDue = AutoRespawnDue;
        Look = new SeatLook(_controls.Seat, _controls.PadHalf, Mouse);
        // A leaving screen seeds the pause edge from the hands as they are now. The read polls this
        // frame's devices first rather than answering from a stale snapshot.
        Pause = new SeatPause(() =>
        {
            PollInput();
            return _controls.Seat.Held(InputAction.Pause);
        });
        Dressing = new FirstPersonDressing(_pilotHud);
        TargetInput = new SeatTargeting(this, _controls.Seat, _controls.KeyHalf, _controls.PadHalf);
        Acquisition = new GunnerAcquisition(this, () => new AcquiringShooter(
            ShooterId: PlayerIndex,
            Team: Team,
            Position: WorldPosition,
            Forward: NoseDirection,
            AttackRange: Pilot?.Machine?.AttackRange ?? 2000f,   // a machine's own unset default
            StructBias: Stats?.AiStructBias ?? 0f,
            Pools: Projectiles,
            Structures: Destructibles,
            Loadout: Loadout,
            Rocketeer: Pilot?.Rocketeer,
            InfiniteAmmo: InfiniteAmmo));
        _aiWeapons = new AiWeaponsDrive(Acquisition);
    }

    /// <summary>Raised once per crash, at <see cref="Crash"/>: (victim <see cref="PlayerIndex"/>,
    /// killer shooter id). Null for terrain, mid-air, an unowned round or any other crash cause. A
    /// fact report, not a score, this node knows no match rules; the session subscribes and scores
    /// when a match exists. Respawn emits nothing.</summary>
    public event Action<int, int?>? Downed;

    /// <summary>Raised on a press of Chat to Everyone (false) or Chat to Team (true) by a seat that
    /// reads the keyboard. Only a network session listens, which is the original's own gate.</summary>
    public event Action<bool>? ChatAsked;

    /// <summary>Raised on every ground impact this aircraft performs, the fresh crash and a
    /// shot-down wreck's own landing alike. That is what the original's crash notice is posted off.
    /// The <see cref="Downed"/> event is the death report and fires once; this fires per
    /// impact.</summary>
    public event Action<FlightController>? GroundImpact;

    /// <summary>Raised whenever <see cref="Inert"/> flips, with this aircraft, the seam a
    /// session-level roster (the E16 voice dispatch's speaker list) mirrors the state into, since
    /// nothing outside this node polls it.</summary>
    public event Action<FlightController>? InertChanged;

    /// <summary>Raised on every projectile hit that moved this plane's damage state without
    /// destroying it (the destroying hit reports through <see cref="Downed"/> instead), carrying
    /// the round's shooter as <see cref="Downed"/> carries its killer, null for a round nobody
    /// owns. The E16 voice runtime reads the whole-vehicle summary off it for the DI distress
    /// tiers and the player's WA-HighDmg crossing, and the shooter for the ally distress line.
    /// Terrain grazes do not raise it; the decoded distress sites are the combat hit path's.</summary>
    public event Action<FlightController, int?>? DamageApplied;

    /// <summary>Raised once per round this aircraft puts into the world, with the weapon, the
    /// muzzle point and the direction the round was given. That direction is the assist's answer,
    /// not the barrel's axis. A carried turret's rounds come through <see cref="ReportWeaponFired"/> and
    /// raise it too. A networked session sends the event; nothing else subscribes, so a round is
    /// spawned here exactly as before.</summary>
    public event Action<WeaponDef, Vector3, Vector3>? WeaponFired;

    /// <summary>This aircraft's team, everywhere "is this hostile" is asked reads this instead of
    /// deriving a team from <see cref="PlayerIndex"/> (shooter ids are not team ids). Unset, it
    /// falls back to <see cref="AimAssist.TeamOfPilot"/>, so free flight and <c>--vs</c> keep every
    /// pane on its own team; a mission builder sets it to a fixed team explicitly.</summary>
    public int Team
    {
        get => _team ?? AimAssist.TeamOfPilot(PlayerIndex);
        set => _team = value;
    }

    /// <summary>Which of this machine's own players flies this seat, from 0, or -1 for a seat flown
    /// elsewhere. It names the keymap file and decides who reads the flight sticks.
    /// ⚠ Never read <see cref="PlayerIndex"/> for either: a network guest's own player stands behind
    /// the host's seat. Unset, it is <see cref="PlayerIndex"/>, as in every session with no roster.
    /// </summary>
    public int LocalPlayer
    {
        get => _localPlayer ?? PlayerIndex;
        set => _localPlayer = value;
    }

    /// <summary>The roster cohort this aircraft is counted in (the <c>aiv</c> block's <c>group</c>,
    /// the original's vehicle <c>+0x388</c>), or null for an aircraft no group counts: a free-flight
    /// or wave spawn, and a human rig until a 967 capture swap hands it the captured aircraft's.
    /// A mission's <c>DEDG</c> walk reads it off the human rig alone; the AI members are counted
    /// off their roster plans.</summary>
    public int? Group { get; set; }

    /// <summary>This aircraft carries the mission's objective marker (the roster block's own
    /// <c>aiv</c> slot 37, the original's entity <c>+0x4d</c>), so its ordinary candidate sorts
    /// ahead of every enemy on the Enemy cycle instead of a second synthetic one standing beside
    /// it. ⚠ Stamped at the spawn, never derived here: the aeroplane is the marker, which is what
    /// gives it the wake and death gate for free (docs/org/targeting.md).</summary>
    public bool ObjectiveTarget { get; set; }

    /// <summary>The resolved label half of that marker's line 1 (slot 38, "Bomber"), or null where
    /// the block authors none, which is every shipped block but one.</summary>
    public string? ObjectiveTypeLabel { get; set; }

    /// <summary>The resolved category half of that marker's line 1 (slot 39, "Follow"), or
    /// null.</summary>
    public string? ObjectiveCategory { get; set; }

    /// <summary>The name line a pane on a given team reads on this aircraft's marker while a mode
    /// tags it. Null falls back to <see cref="PilotName"/>, then the airframe's own name. A flag
    /// carrier is the one tag (docs/org/multiplayer-ctf.md "Markers").</summary>
    public Func<int, string>? MarkerName { get; set; }

    /// <summary>The marker's name line for a human pilot in a network session, co-op included. It is
    /// the seat's callsign, or "Unknown" for a nameless player (docs/org/targeting.md). Null
    /// everywhere else,
    /// which keeps the airframe's own name.</summary>
    public string? PilotName { get; set; }

    /// <summary>The weapon lab's hold: the airframe holds its pose while everything else in the
    /// session keeps running (props, guns, rounds, world sim). ⚠ NOT the P halt
    /// (<see cref="GameClock.Halted"/>), which stops the whole clock. Clearing it un-pins the
    /// airframe at zero speed; <see cref="PlaceHeld"/> moves the pin.</summary>
    public bool Held
    {
        get => _held;
        set
        {
            _held = value;
            if (!value)
            {
                _heldPinned = false;   // a later re-hold pins wherever the plane is then
            }
        }
    }

    /// <summary>Current throttle (0-1), the live flight model's own value, exposed so the rig
    /// assembler and the suites can read the lever, after <see cref="Setup"/> has already placed
    /// the plane at its spawn throttle.</summary>
    public float Throttle => _model.Throttle;

    /// <summary>How many times <see cref="Respawn"/> has run on this aircraft, the one in
    /// <see cref="Setup"/> included. The suites read it to tell a handoff from a respawn.</summary>
    public int RespawnCount { get; private set; }

    /// <summary>The pylon the hardpoint selector points at, or -1 before fire control is built.
    /// </summary>
    public int SelectedPylon => _fire?.SelectedPylon ?? -1;

    /// <summary>Seconds left on this aircraft's engine-dead timer, zero when the engine runs. The
    /// choker's one observable, since nothing else on that path changes (see
    /// <see cref="TryChokeEngine"/>).</summary>
    public float EngineDeadRemainingS => _model.EngineDeadRemainingS;

    /// <summary>The share of thrust the engine delivers, the flight model's own
    /// (<see cref="FlightModel.ThrustScale"/>); only a career sortie's damaged engine lowers it.</summary>
    public float ThrustScale
    {
        get => _model.ThrustScale;
        set => _model.ThrustScale = value;
    }

    /// <summary>This aircraft's propeller slot: the spinning discs or the stopped blade, and the two
    /// definitions its airframe names for them. The engine-out edges, the death routine and every
    /// spawn write it; read <see cref="PropellerSlot.Stopped"/> for which holds it.</summary>
    public PropellerSlot Propellers { get; } = new();

    /// <summary>The desktop mouse this seat holds while it flies, and the virtual cursor standing in
    /// for the OS one for as long as it does. Idle on every seat that never takes it
    /// (<see cref="SeatMouse.Allowed"/>), which the build resolves once per session.</summary>
    public SeatMouse Mouse { get; } = new();

    /// <summary>This seat's start count: the figures, the walk to the spawn pose and the held
    /// controls before GO. Idle until <see cref="BeginStartCount"/> starts it.</summary>
    public StartCount StartCount => _run.Count;

    /// <summary>This seat's look controls, read once a frame into the one head every view is
    /// placed by. It also holds the run's scripted twins and the Auto Head Turn option.</summary>
    public SeatLook Look { get; }

    /// <summary>This seat's pause key, the screens that silence it and the network sheet that
    /// stands over a running flight. ⚠ P (or gamepad Start) halts the WHOLE simulation, not just
    /// this plane; the shared <see cref="PauseState"/> decides who may resume.</summary>
    public SeatPause Pause { get; }

    /// <summary>What this pilot's own aircraft wears in a first-person view: the body hide, the
    /// interior pass and the panel's needles. Every part is null on a rig built no interior.</summary>
    public FirstPersonDressing Dressing { get; }

    /// <summary>This seat's targeting input: the per-frame scan into <see cref="Targeting"/>, the
    /// targeting keys, the spyglass toggle and <c>--target=</c>. It holds the sub-part and objective
    /// feeds a session binds. Stepped on the rendered frame of a human seat with a selection.</summary>
    public SeatTargeting TargetInput { get; }

    /// <summary>Whether this seat's scores table stands in its pane. Display Scores is held in a race
    /// or a Dogfight, the modes that keep scores. The results board, the pause sheet and photo mode are
    /// all down. The chat lines step aside for it, as the original's handler hides them.</summary>
    public bool ScoresShown => IsHumanPiloted && (Race != null || Match != null)
        && Race is not { Ended: true } && Match is not { Completed: true }
        && !Pause.Silenced && !Pause.SheetOverFlight
        && (DebugHoldScores || _controls.Seat.Held(InputAction.DisplayScores));

    /// <summary>The AI gunner's target acquisition: the decoded hold and the four-pool sweep behind
    /// it. Stepped from the sim step before the guns, which fire on the target it leaves on
    /// <see cref="AiGunner.Target"/>.</summary>
    public GunnerAcquisition Acquisition { get; }

    /// <summary>The Auto Head Turn option this seat flies under, or null for the scripted default;
    /// the pause's preferences write it live (<see cref="SeatLook.AutoHeadTurn"/>).</summary>
    public bool? AutoHeadTurn
    {
        get => Look.AutoHeadTurn;
        set => Look.AutoHeadTurn = value;
    }

    /// <summary>The session's feed of zeppelin sub-parts this seat's target cycle offers
    /// (<see cref="SeatTargeting.SubParts"/>).</summary>
    public Action<List<AimCandidate>>? TargetSubParts
    {
        get => TargetInput.SubParts;
        set => TargetInput.SubParts = value;
    }

    /// <summary>The session's feed of objectives this seat's target cycle offers
    /// (<see cref="SeatTargeting.Objectives"/>).</summary>
    public Action<List<AimCandidate>>? TargetObjectives
    {
        get => TargetInput.Objectives;
        set => TargetInput.Objectives = value;
    }

    /// <summary>The target <c>--target=</c> names for this seat's first selection
    /// (<see cref="SeatTargeting.InitialTarget"/>).</summary>
    public string? InitialTarget
    {
        get => TargetInput.InitialTarget;
        set => TargetInput.InitialTarget = value;
    }

    /// <summary>The two propeller defs this airframe names, spin then stop, which its crash rig binds
    /// beside the death defs (<see cref="PropellerSlot.SpinAnim"/>).</summary>
    public string[] PropellerAnims => new[] { Propellers.SpinAnim, Propellers.StopAnim };

    /// <summary>The view this pilot has selected, live. Falls back to <see cref="PinnedViewMode"/>
    /// before <see cref="Setup"/> has built a camera, and reads Chase on an AI rig, which has
    /// none.</summary>
    public PilotViewMode ViewMode => _cam?.ViewMode ?? PinnedViewMode;

    /// <summary>Whether this pilot is in one of the two first-person views, the session's feed for
    /// the anim data's <c>PLAYER_1ST_PERSON</c> condition (id 120).</summary>
    public bool FirstPersonView => PilotView.IsFirstPerson(ViewMode);

    /// <summary>Whether this pilot has the full Cockpit view (mode 6) selected, the half of
    /// <see cref="FirstPersonView"/> that draws an interior. Nose (mode 7) reads false. A held
    /// look-behind leaves a first-person selection where it is, so the effective view is the
    /// selected one (<see cref="PilotView.Effective"/>).</summary>
    public bool CockpitView => ViewMode == PilotViewMode.Cockpit;

    /// <summary>The one head every view of this pilot's aircraft is placed by, or null on an AI rig,
    /// which has no camera. Read by the suites: the angles it has settled at and the elevation floor
    /// the last placed frame handed it are what say which view's law ran.</summary>
    public HeadLook? Head => _cam?.Head;

    /// <summary>This pilot's camera controller, or null on an AI rig. The VR seat reads what its
    /// writes ask of the headset's origin (<see cref="CameraController.TakeXrWrite"/>).</summary>
    public CameraController? CameraControl => _cam;

    /// <summary>The VR chase this seat's headset flies, or null on a flat seat (the default). The
    /// session sets it on the seat the headset flies, and the camera then takes the VR forms of the
    /// views (<see cref="CameraController.Headset"/>).</summary>
    public XrChase? Headset
    {
        get => _headset;
        set
        {
            _headset = value;
            if (_cam != null)
            {
                _cam.Headset = value;
            }
        }
    }

    /// <summary>This airframe's stats, the flight model's own copy (jittered for an AI spawn, so it
    /// is the plane's data and not the cached def's). Read for the airframe's DISPLAY NAME
    /// (<c>PlaneRoster.PlaneDisplayName</c> → <c>Fury</c>) by the targeting pool's label pass. Null
    /// before <see cref="Setup"/> has bound a flight model, which is a bare suite rig; a caller
    /// that wants a name falls back to the node's.</summary>
    public PlaneStats? Stats => _model?.Stats;

    /// <summary>Whether the pilot got out of the last down, decided once just before
    /// <see cref="Downed"/> fires, so the death cry and the career's result read one fact. The rule
    /// is <see cref="AircraftLifecycle.Bails"/>, rolled on <see cref="Rng.Bail"/>.</summary>
    public bool BailedOut { get; private set; }

    /// <summary>The weapon whose round brought down the last down, set just before
    /// <see cref="Downed"/> fires as <see cref="BailedOut"/> is; null for a crash or a remote kill.
    /// The career's weapon-kill bonus reads it beside the killer.</summary>
    public WeaponDef? KillingWeapon { get; private set; }

    /// <summary>This pane's HUD message stack, where the session posts the kill line. Null until
    /// <c>_Ready</c> has built the HUD, and on every AI rig, which builds none.</summary>
    public HudMessages? MessageStack => _pilotHud.MessageStack;

    /// <summary>The data-driven crash: a per-player <see cref="AnimRuntime"/> bound to this plane's
    /// scoped crash subtree, advancing itself in its own <c>_Process</c>. Plays the compiled crash
    /// def the struck surface selects; see this module's entry in docs/architecture.md. Bound by
    /// <c>WorldEffectsFactory</c> through <see cref="BindCrashRig"/> for every flown plane; null
    /// only when the crash program/scene were unavailable, and the plane then just hides.</summary>
    public AnimRuntime? CrashRuntime
    {
        get
        {
            EnsureCrashRig();
            return _crashRuntime;
        }
    }

    /// <summary>The node the crash definition anchors to (its <c>player</c> anim-root), passed to
    /// <see cref="AnimRuntime.Play"/> on a crash. Bound with <see cref="CrashRuntime"/>.</summary>
    public Node3D? CrashAnchor
    {
        get
        {
            EnsureCrashRig();
            return _crashAnchor;
        }
    }

    /// <summary>Whether this aircraft's crash rig has been armed but not yet built, a spawn that
    /// handed the build to a frame-budgeted pump. Observation only: every reader of the rig itself
    /// forces the build, so nothing outside the pump has to ask.</summary>
    public bool CrashRigPending => _pendingCrashRig != null;

    /// <summary>The crash-def vector the struck surface id indexes, the original's own selection
    /// mechanism (see <see cref="SurfaceDefTable"/>). Built from the bound crash program, so it
    /// knows which slots name a def this install actually ships. The selection is
    /// <see cref="AircraftLifecycle"/>'s, which holds the table; null when no crash rig was
    /// built, and the plane then just hides on a crash.</summary>
    public SurfaceDefTable? CrashDefs
    {
        get
        {
            EnsureCrashRig();
            return _lifecycle.CrashDefs;
        }
    }

    /// <summary>The def the last <see cref="Crash"/> selected off <see cref="CrashDefs"/>,
    /// <c>player_crash_*</c> on a human rig, <c>ai_crash_*</c> on an AI plane, null before any
    /// crash or when no crash rig was built. The prefix names the family, so a suite (or a log
    /// reader, the CRASH line prints the same value as <c>def=</c>) can pin which family
    /// fired.</summary>
    public string? LastCrashDef => _lifecycle.LastCrashDef;

    /// <summary>This seat's respawn rule: its crash timer, the wait for Fire Guns, who places the
    /// return and whether R works in flight. Chosen by the session's mode and tightened by its
    /// wire, never from here; an airframe swap carries it to the new aircraft.</summary>
    public RespawnRule Rule
    {
        get => _lifecycle.Rule;
        set => _lifecycle.Rule = value;
    }

    /// <summary>How long a crash holds this pane's crash camera (<see cref="AircraftLifecycle.CrashCameraSeconds"/>).</summary>
    public float CrashCameraSeconds => _lifecycle.CrashCameraSeconds;

    /// <summary>Whether this plane is crashed, frozen at the impact, airframe hidden, waiting
    /// for respawn. The fact the session (and the in-engine suites) read; only Respawn clears it.</summary>
    public bool Crashed => _lifecycle.Crashed;

    /// <summary>Whether this aircraft's hull is spent and its destroy def is playing, true from
    /// the kill, through the fall, and on past the ground impact until respawn. <see cref="Crashed"/>
    /// covers a live aircraft flown into terrain as well; this is the shot-down half alone.</summary>
    public bool Destroyed => _lifecycle.Destroyed;

    /// <summary>Whether the wreck is still falling under the flight model. True from the kill until
    /// the destroy def's <c>Callback 15</c> hands the hull to the anim, or until it lands and runs
    /// its ground-impact def, whichever the airframe authors.</summary>
    public bool WreckFalling => _lifecycle.WreckFalling;

    /// <summary>Whether R, pad Y or the armed timer would bring this pilot back once crashed. The
    /// crashed step and the HUD's respawn prompt both read this one answer, so the prompt cannot
    /// offer a respawn the step refuses.</summary>
    public bool RespawnOffered => !Spectating && !CrashIsFinal && !CommandsHeld && !RaceRefusesRespawn;

    /// <summary>An aircraft that has been BUILT but held completely out of the session, not
    /// stepped, drawn, collidable, hittable, or a targeting candidate. The original's wave
    /// sequencer builds waves 2-4 this way (docs/formats/instant-action.md "The ace and the
    /// waves"); <see cref="Activate"/> is CSVM's inverse.
    /// ⚠ Do not park an inert aircraft far away instead of flagging it. It would still tick,
    /// collide and cost a frame; every consumer reads <see cref="InPlay"/> instead.</summary>
    public bool Inert
    {
        get => _lifecycle.Inert;
        set
        {
            if (!_lifecycle.SetInert(value))
                return;
            // Going live is flight's own resume/skip re-entry point: a cutscene's skip or its
            // natural handoff clears Inert on the same frame the button that ended it can still be
            // down, and a cutscene takes any key or pad button.
            if (!value)
                _controls.ArmReentryLatch();
            else
                StopPositionalLoops();
            ApplyPresence();
            InertChanged?.Invoke(this);
        }
    }

    /// <summary>Inert under a cutscene's AI park (code 913) rather than deactivated: the aircraft is
    /// still in the mission, so an objective walk counts it. The cutscene host sets it beside
    /// <see cref="Inert"/> and clears it at the reveal, or when a swap hides the aircraft.</summary>
    public bool Parked
    {
        get => _lifecycle.Parked;
        set => _lifecycle.SetParked(value);
    }

    /// <summary>Out of the mission the way the original's dead byte reads: inert with no cutscene
    /// park behind it. ⚠ DEDG and TRAVELERS count by this, never by <see cref="Inert"/>, or the
    /// wing-walk capture wipes the parked bomber's group out mid-cutscene.</summary>
    public bool Deactivated => _lifecycle.Deactivated;

    /// <summary>Whether this aircraft is present in the session as a real object: neither crashed
    /// nor <see cref="Inert"/>. The single "is it there" test every roster reads, the aim assist's
    /// vehicle/turret candidate lists, the projectile pool's proximity fuse and blast pass, the D12
    /// ranking's standing-target check, the HUD hostile tracker and the E11 wave-clear walk. A
    /// consumer that tests <see cref="Crashed"/> alone silently sees inert aircraft.</summary>
    public bool InPlay => _lifecycle.InPlay;

    /// <summary>Whether a weapon may reach this aircraft: in play and not <see cref="Racing"/>. The
    /// body's layer and the projectile pool's fuse, blast and tangler walks read it.</summary>
    public bool Shootable => InPlay && !Racing;

    /// <summary>Another machine flies this airframe and this one only shows it
    /// (<see cref="RemotePoses"/>). While set the sim step reads no device and runs no
    /// <see cref="FlightModel"/> step, no ground-blow probe and no nearest-human fill. Nor any
    /// collision sweep or contact response, fire control or under-map respawn, since each of those
    /// would move a pose whose owner is elsewhere. What hangs off the aeroplane is untouched: it
    /// is hit, damaged, heard, drawn, marked and crashed exactly as a local one is.</summary>
    public bool RemoteOwned => RemotePoses != null;

    /// <summary>Whether a person's contact rule decides this plane's contacts: the airframe sweep, no
    /// doom on a world contact, and the bounce. True for a person and for a bot seat, whose hull
    /// equals a person's in the same plane. World AI keeps the decoded rule.
    /// ⚠ Contact only. A bot keeps the AI force path, AI shakes, its wreck and the entity cut, all of
    /// which still read <see cref="IsHumanPiloted"/>.</summary>
    public bool TakesPersonsContactRule => IsHumanPiloted || IsBotSeat;

    /// <summary>The flight model's world position, the plane as a SIM value, not a node transform
    /// (the node lags it by the render interpolation). What another plane's aim assist aims at.</summary>
    public Vector3 WorldPosition => _model.Position;

    /// <summary>The flight model's world velocity, m/s, the assist's intercept solve needs it, and
    /// so does the shooter's own subtraction to relative velocity.</summary>
    public Vector3 WorldVelocity => _model.VelocityDir * _model.Speed;

    /// <summary>The nose axis off the SIM attitude (the render half may hold an interpolated
    /// frame), what the AI gunner's quick-draw cones project fore and aft from.</summary>
    public Vector3 NoseDirection => -_model.Attitude.Z;

    /// <summary>The whole SIM attitude, body→world, nose −Z and up +Y. Roll is part of the answer:
    /// the landings trigger measures the aircraft against an approach node's own orientation, and
    /// a rolled aircraft is off that approach by the roll as much as by the heading.</summary>
    public Basis Attitude => _model.Attitude;

    /// <summary>Another vantage owns this pane's camera: while set, this controller writes NOTHING
    /// to it (no chase, no fixed view, no orbit, <see cref="SnapCamera"/> a no-op), and clearing it
    /// re-seeds the orbit from where that vantage left the eye so the hand-back does not jump.
    /// ⚠ It also silences the arm re-asserting the first-person visibility rules, so every caller
    /// owes this aircraft's visibility through <see cref="SetViewedFromOutside"/> at BOTH edges,
    /// beside this flag and never instead of it, or a cockpit seat keeps a hidden airframe.</summary>
    public bool CameraOwned
    {
        get => _cameraOwned;
        set
        {
            if (_cameraOwned && !value)
            {
                _reseedOrbit = true;
            }
            _cameraOwned = value;
        }
    }

    /// <summary>A cutscene's presentation has this pane, set by the cutscene host beside
    /// <see cref="CameraOwned"/>. While set, the keyboard seat hides the desktop pointer it does
    /// not hold, so no cursor stands over the film. A halt still hands the pointer to the board.
    /// </summary>
    public bool InCutscene { get; set; }

    /// <summary>This pane's pilot HUD, for the one assembler that builds its readouts and the one
    /// debug mode that hides its instruments. Internal, not public: nothing outside this assembly
    /// draws on a live aircraft, and the per-frame feed is this node's alone.</summary>
    internal FlightHud PilotHud => _pilotHud;

    /// <summary>The node's <c>Name</c> as a string, held between renames. Every pane's target pool
    /// names every aircraft on every rendered frame, and each Godot read is a fresh string plus a
    /// finalizable StringName. ⚠ Only held inside the tree: Godot raises <c>Renamed</c> for an
    /// in-tree rename alone, so off the tree this reads <c>Name</c> each time.</summary>
    internal string NodeName => IsInsideTree() ? _nodeName ??= Name : Name;

    // The sweep/ray seam: set in Bind, and lazy here too so a bare test rig that never binds
    // still gets one (GetWorld3D() only needs tree membership, which Bind does not gate).
    private IWorldQuery World => _worldQuery ??= new GodotWorldQuery(this);

    // The decoded contact rules, over the same seam: what a contact costs, whether this plane
    // survives it, and how far out of the surface it has to be pushed.
    private AircraftContactResolver Contacts => _contacts ??= new AircraftContactResolver(World);

    // Both holds swallow the discrete commands, so every command read tests this rather than one
    // named setting. Only the stick asks which of the two it is.
    private bool CommandsHeld => EffectiveHold != FlightControlHold.None;

    // Whether the keyboard reaches this seat's controls this frame: a keyboard seat whose keys no
    // chat line is holding.
    private bool KeyboardFlies => UseKeyboard && KeyboardHeld?.Invoke() != true;

    // The director's hold, widened to the whole seat while a network pause sheet is up.
    private FlightControlHold EffectiveHold => Pause.SheetOverFlight ? FlightControlHold.All : ControlHold;

    // The solo scoreboard's end: it shows over the finish pose and takes R as a rerun. Keyed on the
    // board itself rather than a flag of its own. The board is what these rules belong to.
    // ⚠ Instant Action builds no scoreboard. Its pilot flies on through the ending's hold as the
    // original's does, so a finished run there must not stop the aircraft.
    private bool SoloBoardHolds => Stunt is { AllComplete: true } && Race == null && Scoreboard != null;

    // Whether the respawn control splits into a tap and a hold. A seat whose return somebody else
    // grants keeps the one press it asks with.
    private bool StuntRespawnSplits => Stunt != null && Rule.Placement is not ReturnPlacement.AskHost;

    // A race's final run, which offers no respawn of any kind.
    private bool RaceRefusesRespawn => Race is { MayRespawn: false };

    // Which stick flies this aircraft: set in Bind, and lazy here too so a bare test rig that
    // never binds still gets one, off whichever of _holdSegments/Pilot it already set (Decision 8,
    // no suite mutates either after stepping starts.
#pragma warning disable SA1202 // kept beside World, its seam counterpart, ahead of the public method below
    private IFlightInputSource InputSource => _inputSource ??= ResolveInputSource();

    /// <summary>The raw lever/surface command last written into <see cref="_lastInput"/>, the value
    /// <see cref="StepWreckFall"/> replays unchanged for a dead hull: internal so a suite can
    /// assert it is bit-identical across the death handover rather than inferring the freeze from
    /// the wreck's retained speed alone.</summary>
    internal FlightInput LastCommand => _lastInput;

    /// <summary>The last two sim poses the rendered frame draws between, for a suite that reads
    /// whether they advance or stand still.</summary>
    internal (Transform3D Prev, Transform3D Curr) SimPoses => (_simPrev, _simCurr);

    /// <summary>Whether the last step flew the far-field speed-hold plant
    /// (<see cref="FlightModel.FarFieldPlant"/>), for a suite to read off a session's aircraft.
    /// </summary>
    internal bool FarFieldPlant => _model != null && _model.FarFieldPlant;

    // The Assisted law's carry, for a suite that checks when the seat hands it a fresh one.
    internal AssistedState AssistedStateForTest => _assisted;

    // Whether this seat's stick flies through the Assisted law, gated on the seat's own profile. An
    // AI or remote seat never reads the keyboard arm. The person check keeps an AI seat's held
    // stick off the assist whatever its profile says.
    private bool Assisted => IsHumanPiloted && ControlScheme == Bindings.ControlScheme.Assisted;

    // A remote airframe is a pose that arrives late, never a stick that arrives late. It takes no
    // arm at all: a neutral hold answers any incidental read, and no device is touched. That wins
    // over a supplied stick, whose pose is not this machine's to write.
    private IFlightInputSource ResolveInputSource() =>
        RemoteOwned ? new ScriptedInputSource(new[] { (default(FlightInput), 0f) })
        : _suppliedInputSource
        ?? (_holdSegments != null ? new ScriptedInputSource(_holdSegments)
        : Pilot != null ? new PilotInputSource(this)
        : new KeyboardInputSource(this));

    /// <summary>The direction an ordnance round leaves along, which the player and the AI decide
    /// differently in the original (docs/org/ordnanceTypes.md, "Who aims ordnance, and who does
    /// not"): a human's comes from the aircraft's own basis axis, negated, or taken as-is for a
    /// <c>REAR</c> weapon, with the mount giving the spawn position alone; an AI's is the mount's
    /// clamped aim in world space. Null keeps the mount's own axis, which is what an AI with no
    /// rocketeer to clamp an aim has. No ordnance round of either shooter is aim-assisted.</summary>
    public static Vector3? OrdnanceLaunchDir(bool humanPiloted, Basis planeBasis, bool rear,
        Vector3? mountAimWorld) =>
        humanPiloted ? (rear ? planeBasis.Z : -planeBasis.Z) : mountAimWorld;
#pragma warning restore SA1202

    /// <summary>Wires the flight model and (for a piloted view) the chase camera, then spawns.
    /// <paramref name="camera"/> is null on an AI rig: no camera write below runs.
    /// <paramref name="cockpitCameraOffset"/> is this rig's authored <c>cockpit_camera</c> marker
    /// (<see cref="Mech3.PlaneBuilder.CockpitCameraOffset"/>), origin for callers with no first
    /// person view. <paramref name="spawnThrottle"/>/<paramref name="spawnSpeed"/> are the
    /// mission's PLAYER_INIT values, defaulted for callers with none, and persist across respawns.</summary>
    public void Setup(FlightModel model, Camera3D? camera, CamParams camParams,
        Vector3 spawnPos, Vector3 spawnLookAt,
        float spawnThrottle = FallbackSpawnThrottle, float spawnSpeed = FallbackSpawnSpeed,
        Vector3 cockpitCameraOffset = default)
    {
        _model = model;
        Propellers.Bind(model.Stats);
        _viewCamera = camera;
        _cam = camera != null
            ? new CameraController(camera, camParams, _controls.Seat.Held, Look.PinnedView, PinnedViewMode, cockpitCameraOffset)
            : null;
        // C22: the idle branch of the shared head-look law, set once here, since Head lives for
        // the controller's whole life and _model (captured by the closure) is reassigned by every
        // respawn, not replaced.
        if (_cam != null)
        {
            _cam.Head.IdleAim = AutoheadTarget;
            _cam.Head.TargetOffset = PadlockOffset;
            _cam.Headset = _headset;
            // The options file remembers one zoom, this machine's first player's. The other panes
            // open at the near end, though the option still keeps theirs through the resets.
            if (IsHumanPiloted && LocalPlayer == 0)
                _cam.RememberZoom();
        }
        _spawnPos = spawnPos;
        _spawnAttitude = AimAttitude(spawnPos, spawnLookAt, Basis.Identity);
        _spawnThrottle = spawnThrottle;
        _spawnSpeed = spawnSpeed;
        _warningShots = new WarningShotCue(model.Stats.WarningShotMax,
            model.Stats.WarningShotDissipation, model.Stats.WarningShotInterval);
        _canopyHoles = new CanopyHoleCue();
        Respawn();
    }

    public override void _Ready()
    {
        // Only a seat that may take the mouse is handed input events at all. The AI rigs sharing
        // this node, and every seat in a scripted run, then cost nothing per motion event.
        SetProcessInput(Mouse.Allowed);
        // No HUD on an AI rig: a CanvasLayer draws over the whole window wherever its Node3D
        // parent sits, so an AI plane building one would paint its telemetry over the player's view.
        if (IsHumanPiloted)
        {
            // Explicit rather than Godot's implicit default of 1: the sun wash draws just above this
            // (UI.Boards.HudLayers.SunWash), so the HUD's own layer is deliberate, not incidental.
            var canvas = new CanvasLayer { Layer = UI.Boards.HudLayers.Hud };
            _hudCanvas = canvas;
            canvas.Name = "hud";
            // ⚠ The message stack takes a layer of its own, never the HUD's. The crash camera hides
            // the HUD outright, and the original's stack is up over that cut, showing the crash
            // notice the impact posted.
            var messages = new CanvasLayer { Layer = UI.Boards.HudLayers.Hud, Name = "hud_messages" };
            _messageCanvas = messages;
            // The two board-adjacent readouts this node still owns take their z-order slots inside
            // the pilot HUD's own order, so they are handed to it rather than added around it.
            _pilotHud.Attach(canvas, messages, VersusStatusLine, Scoreboard);
            // Splitscreen parents the HUD into this player's SubViewport so it draws in that pane
            // only (and scales off the pane's height); single player keeps it on this node.
            (HudParent ?? this).AddChild(canvas);
            (HudParent ?? this).AddChild(messages);
        }
        if (DebugCollision)
            _contactSweep.ShowProbe(this);
        // The airframe's physics body, riding this node's transform; own queries pass
        // Body.ExcludeSelf so it never collides with itself.
        if (Collider != null)
        {
            Body = new AircraftBody(this, Collider);
            AddChild(Body);
            // ⚠ Register even an INERT plane: ApplyPresence keeps it off the aircraft layer, not
            // exclusion from this roster (the pool's fuse/blast passes walk it and read InPlay).
            Projectiles?.RegisterAircraft(Body);
        }
        // Setup's Respawn ran before this node was in the tree, so Body did not exist to switch
        // off then: re-assert an inert airframe's presence now that it does.
        ApplyPresence();
        SnapCamera();

        // One firing-state slot per firable gun group (turrets excluded, built inert).
        if (Loadout != null)
        {
            var firable = new List<GunGroup>();
            foreach (var g in Loadout.FirableGuns)
            {
                firable.Add(g);
            }
            _firableGuns = firable.ToArray();
            int n = _firableGuns.Length;
            // --ammo=N wins over weapons.gunAmmoCap so the knob survives --det, which drops config.json.
            int gunCap = AmmoCapOverride ?? Config.GetInt("weapons.gunAmmoCap", GunAmmoCapDefault);
            if (gunCap > 0)
            {
                foreach (var g in _firableGuns)
                {
                    g.Capacity = Mathf.Min(g.Capacity, gunCap);
                    g.Ammo = g.Capacity;
                }
            }
            // weapons.ordnanceCap / --ammo=N: the pylon equivalent of the gun cap above, same pattern.
            int ordnanceCap = AmmoCapOverride ?? Config.GetInt("weapons.ordnanceCap", OrdnanceCapDefault);
            if (ordnanceCap > 0)
            {
                foreach (var h in Loadout.Hardpoints)
                {
                    h.Capacity = Mathf.Min(h.Capacity, ordnanceCap);
                    h.Ammo = h.Capacity;
                }
            }
            // The state machine sees the loadout through its node-free slot views; --gun-select
            // (0-based group index, clamped) seeds its cursor.
            _fire = new FireControl(_firableGuns, Loadout.Hardpoints,
                AutoFireRockets, InfiniteAmmo, InitialGunSelect, Loadout.PylonStepOrder);
            _gunLoggedFirst = new bool[n];

            // One aim-assist slot per muzzle, seeded to "no assist" (both directions local
            // forward), the original's slots start unused and the forget pass alone would reach
            // the same state, this just skips the wait.
            double aimNow = GameClock.Current?.Time ?? 0.0;
            _aimSlots = new GunAimSlot[n][];
            for (int gi = 0; gi < n; gi++)
            {
                var slots = new GunAimSlot[_firableGuns[gi].MuzzleCount];
                for (int mi = 0; mi < slots.Length; mi++)
                {
                    slots[mi] = new GunAimSlot
                    {
                        Active = true,
                        Smoothed = AimAssist.LocalForward,
                        Target = AimAssist.LocalForward,
                        LastUpdate = aimNow,
                    };
                }
                _aimSlots[gi] = slots;
            }

            _pilotHud.BindWeaponGauges(n, Loadout.Hardpoints.Count);
        }
    }

    /// <summary>Rerun this plane's own run: fresh clock and every zone incomplete, then the
    /// respawn below at the start, behind <see cref="RerunCount"/> where one is set. A plane with
    /// no stunt run is simply respawned. Every rerun of a run comes through here: the solo
    /// board's R, the session's rerun and a held respawn. A race refuses it outside its window.</summary>
    public void Rerun()
    {
        if (Race is { MayStartRun: false })
            return;
        Stunt?.Reset();
        StuntShots?.Reset();
        Respawn();
        if (RerunCount is { } count)
            BeginStartCount(count);
    }

    /// <summary>Starts a start count of <paramref name="phases"/> on this seat now, from the spawn
    /// pose a respawn just set. The aircraft goes to the walk's first point and rides it to that
    /// pose at GO. Until then the controls are held and the run clock stands at zero. A race
    /// begins every seat on one step for a shared opening count.</summary>
    public void BeginStartCount(IReadOnlyList<StartCountPhase> phases)
    {
        _run.BeginCount(phases);
        PlaceOnStartWalk();
        _simPrev = _simCurr;
        _sweep.Reset();
        Stunt?.Relocated();
        if (_cam != null && IsInsideTree())
            SnapCamera();
    }

    /// <summary>Moves this seat's running count on by <paramref name="seconds"/>, the share of a
    /// network race's opening its host already counted. The next step writes the walk from there.
    /// </summary>
    public void CatchUpStartCount(float seconds) => _run.CatchUpCount(seconds);

    /// <summary>A stunt run's tap of respawn: back on the route through the zone cleared last,
    /// heading on the way the pilot left it. It flies at the spawn speed, and the zones and the
    /// clock are kept. With no zone cleared it is the plain respawn at the start. It repairs,
    /// restocks and refuels as <see cref="Respawn"/> does, but keeps the nitro charge of the clear,
    /// so it is offered only where that respawn is.</summary>
    public void ReturnToLastZone()
    {
        _run.ArmReturn(Stunt);
        Respawn();
    }

    /// <summary>Back to the spawn pose at half throttle with a repaired airframe: the crash
    /// respawn (R), and the session's per-plane reset for a rematch. A pose
    /// <see cref="ReturnToLastZone"/> armed is taken instead, once. Leaves the stunt run alone, a
    /// mid-run crash deliberately keeps its zones and clock.</summary>
    public void Respawn()
    {
        // Read before anything reads the spawn pose, so the whole reset below lands on the new
        // point. The dogfight rotates a downed seat away from the one it was camped at. A granted
        // pose is taken instead of asked for, so it cannot run a rotation of its own.
        var placed = _grantedPlacement ?? (Rule.Placement as ReturnPlacement.Rotation)?.Place();
        _grantedPlacement = null;
        if (placed is { } placement)
        {
            _spawnPos = placement.Pos;
            _spawnAttitude = AimAttitude(placement.Pos, placement.LookAt, _spawnAttitude);
        }
        var zoneReturn = _run.TakeReturn();
        var (placePos, placeAttitude) = zoneReturn is { } back ? (back.Pos, back.Attitude) : (_spawnPos, _spawnAttitude);
        Stunt?.Relocated();  // the jump to the new pose is no flight through any gate
        _run.CancelCount(); // a count's walk would drag the aircraft off the pose placed here
        _lifecycle.Respawn();
        (_inputSource as ScriptedInputSource)?.Reset(); // scripted hold sequences restart from the spawn
        RemotePoses?.Clear();  // the received history describes an aeroplane that is no longer there
        _lastInput = default;
        Pilot?.ClearStun();  // a fresh airframe never wakes up with its pilot's hands still off
        _model.ClearChoke(); // nor with the last airframe's engine still choked
        WingLights?.Reset(); // flares off; the cycle restarts from this spawn
        Surfaces?.Reset();   // control surfaces back to neutral
        Damage?.Reset();     // every part back to full HP
        _canopyHoles?.Reset(); // pristine glass, which is what reset_bulletholes does at spawn
        _warningShots?.Reset(); // and a fresh airframe's shield, which the constructor arms
        _pilotHud.Reset();   // damage-dial blink timers cleared, no impact line pending
        Visuals?.Reset();    // torn panels off, healthy twins back, smoke trail cleared
        Shake?.Reset();      // the crash's wobble stops with the airframe it rocked
        if (ShakePivot != null)
            ShakePivot.Rotation = Shake?.Rotation ?? Vector3.Zero;
        RestockWeapons();    // full ammo, dry warnings re-armed; the shared pool's rounds fly on
        // ⚠ The field, not the forcing property: a rig that is still armed has never played
        // anything, so there is nothing here to undo, and asking for it would build the whole rig
        // on the frame an aeroplane is placed, which is the frame the deferral exists to spare.
        if (_crashRuntime != null)
        {
            // Hard-stop the played def and re-hide the wreck (its RESET_STATE). Then put back what no
            // reset event names: the flung pieces, the rotor, and an eject cut short on the seat.
            _crashRuntime.ResetToBaseState();
            if (_crashRestStates != null)
                foreach (var (node, parent, rest, vis) in _crashRestStates)
                {
                    if (parent != null && node.GetParent() != parent)
                        AnimRuntime.Reparent(node, parent);
                    // ⚠ Only a pose the rig itself wrote. A rig built mid-flight snapshots the
                    // control surfaces deflected, and their own animator owns them.
                    if (_crashRuntime.HasPosed(node))
                        node.Transform = rest;
                    node.Visible = vis;
                }
        }
        _sweep.Reset();
        _grazeReactionCooldown = 0f;
        _staticCamera = false;   // flying again
        ApplyHudCanvas();
        // ⚠ An INERT airframe must stay off-screen and off the aircraft layer through a respawn too.
        // Setup() calls Respawn before _Ready builds the body, so this is also that first assertion.
        ApplyPresence();
        SetLever(_spawnThrottle);
        _controls.CentreKeys();  // a fresh airframe spawns with the stick centred
        _assisted = default;     // and the assist primes afresh from it
        // The original tops the tank up where it places the aircraft, from the def-derived capacity.
        Fuel.Capacity = Stats?.FuelCapacity ?? 0f;
        Fuel.Fill();
        RespawnCount++;

        // ⚠ The backing field here, never CrashRuntime. Asking would build a still-armed rig on the
        // placement frame. First setup precedes the rig, so the assembler spins the discs later.
        Propellers.Respawned(_crashRuntime, PlaneModel);
        // A fresh engine has no in-flight plume, and no charge left over from the last airframe.
        ExhaustSmoke?.Reset();
        Nitro.Reset();
        // A tap's return keeps the tank the zone's clear left, so a return is no nitro refill.
        if (zoneReturn?.NitroCharge is { } charge)
            Nitro.RestoreCharge(charge);
        _aiNitroArmed = false;
        SpeedCue?.Reset();
        WindStreaks?.Reset();
        _model.Reset(placePos, placeAttitude, _spawnSpeed, _throttle);
        _simPrev = _simCurr = _renderPose = new Transform3D(_model.Attitude, _model.Position);
        GlobalTransform = _simCurr;
        if (_cam != null && IsInsideTree())
            SnapCamera();
        Respawned?.Invoke();
    }

    /// <summary>The same return, at a pose this machine did not choose: the placement a match's
    /// host granted this seat. The grant is consumed by the one <see cref="Respawn"/> it arms, so
    /// a later return on this seat asks its <see cref="Rule"/>'s placement again as usual.</summary>
    public void RespawnAt(Vector3 pos, Vector3 lookAt)
    {
        _grantedPlacement = (pos, lookAt);
        Respawn();
    }

    /// <summary>A multiplayer rearm base's restore, in flight. Every part is back to full health and
    /// armour with the damage stages off, and every gun group and pylon back to its full load. The
    /// selected pylon is kept, as the gun pick always is. Nothing else about the flight changes.
    /// Decode: docs/org/multiplayer-rearm.md.</summary>
    public void Rearm()
    {
        int pylon = _fire?.SelectedPylon ?? -1;
        Damage?.Reset();
        Visuals?.Reset();
        RestockWeapons();
        if (pylon >= 0)
        {
            _fire?.SelectPylon(pylon);
        }
    }

    /// <summary>The first spawn's propellers, for the assemblers that attach the crash rig after
    /// <see cref="Setup"/> has already respawned without one. The same silent, instant
    /// <see cref="PropellerSlot.SpinAnim"/> every later <see cref="Respawn"/> plays
    /// (docs/org/ordnanceTypes.md).</summary>
    public void SpinPropsAtSpawn()
    {
        if (PlaneModel is { } model && CrashRuntime is { } rig)
            Propellers.Spin(rig, model);
    }

    /// <summary>Opens this spawn's collision-free window, and with
    /// <paramref name="carrierDrop"/> the longer ground-blow damping a dropped aircraft needs so it
    /// does not fight the fall it was launched into. The rules are
    /// <see cref="AircraftLifecycle.ArmSpawnTimers"/>'s.</summary>
    public void ArmSpawnTimers(bool carrierDrop = false) => _lifecycle.ArmSpawnTimers(carrierDrop);

    /// <summary>Hands this aircraft a crash rig that is not built yet, to be completed by the
    /// caller's pump or by the first reader of the rig, whichever comes first. Null disarms it.
    /// ⚠ The delegate must be the whole remaining build: a reader gets no second chance, and an
    /// aeroplane whose damage model is reachable while its rig is not would take a kill with no
    /// wreck (docs/org/vehicleDamage.md).</summary>
    public void ArmPendingCrashRig(Action? finish) => _pendingCrashRig = finish;

    /// <summary>Builds an armed crash rig now, if one is still pending. Called by every accessor of
    /// the rig and at the head of both damage intakes and the ground contact, so an aircraft is
    /// never shot at, crashed or destroyed in a state where its rig cannot be reached. Clears the
    /// arming BEFORE running the build, because the build itself reads those accessors.</summary>
    public void EnsureCrashRig()
    {
        if (_pendingCrashRig is not { } finish)
        {
            return;
        }
        _pendingCrashRig = null;
        finish();
    }

    /// <summary>Binds this plane's crash rig: the runtime its crash and destroy defs play on, the
    /// def vector a struck surface indexes, and their anchor. Also the built-state snapshot a
    /// respawn restores. One call rather than four assignments, so a rig cannot be
    /// half-bound.</summary>
    public void BindCrashRig(AnimRuntime runtime, SurfaceDefTable? defs, Node3D? anchor,
        IReadOnlyList<(Node3D Node, Node3D? Parent, Transform3D RestPose, bool Visible)>? restStates)
    {
        _crashRuntime = runtime;
        _crashAnchor = anchor;
        _lifecycle.CrashDefs = defs;
        _crashRestStates = restStates;
    }

    /// <summary>Builds this rig's own <c>camera1</c>, the node the canopy-hole overlay poses
    /// AT_NODE, and hands it back. The answer is null on an AI rig, which draws no canopy, and a
    /// second call is free. The proxy follows the pilot's view camera, so each splitscreen pane's
    /// overlay sits in front of its eye. ⚠ Must exist before the rig binds. A crash runtime
    /// resolves a name over its bind scope alone, so the world's <c>camera1</c> is invisible to it.
    /// <c>PoseChannel.AtNode</c> answers a miss by posing at the origin without a word.</summary>
    public Node3D? EnsureViewCameraProxy()
    {
        if (_viewCameraProxy != null || !IsHumanPiloted)
            return _viewCameraProxy;
        var proxy = new Node3D { Name = CanopyHoleCue.ViewCameraNode };
        proxy.SetMeta(AnimRuntime.NameMeta, CanopyHoleCue.ViewCameraNode);
        AddChild(proxy);
        _viewCameraProxy = proxy;
        return proxy;
    }

    /// <summary>Runs one of the five <c>cockpit_bulletholes</c> defs through this plane's rig and
    /// answers how many instances it started (docs/org/weaponFire.md for what the two sequences
    /// draw). Public for the suites, which open a hole without a gun.
    /// ⚠ The def's own <c>Sound</c> events are silent on a human rig. Its runtime carries
    /// <c>SoundHandledElsewhere</c>, so <c>FlightAudio.OnWindowHit</c> stays the one source and the
    /// cue is not doubled.</summary>
    public int OpenCanopyHole(int hole)
    {
        if (PlaneModel is not { } model || CrashRuntime is not { } rig)
            return 0;
        // applyReset: false, the same rule every rig play follows. A RESET_STATE here would put the
        // already-open holes back behind the glass, which is reset_bulletholes' job at spawn.
        return rig.Play($"bullet{hole}", model, applyReset: false).Count;
    }

    /// <summary><c>--canopy-holes=</c>: opens the first <paramref name="count"/> glass holes as the
    /// aircraft spawns. It goes through the cue's own ledger and the same defs a landed round opens
    /// them with, so a scripted shot catches struck glass. Answers the anim instances
    /// started.</summary>
    public int PresetCanopyHoles(int count)
    {
        if (!IsHumanPiloted || _canopyHoles == null)
            return 0;
        int drew = 0;
        for (int hole = 1; hole <= count && hole <= CanopyHoleCue.HoleCount; hole++)
            if (_canopyHoles.ForceOpen(hole))
                drew += OpenCanopyHole(hole);
        Log.Info("weapons", $"canopy holes preset P{PlayerIndex + 1} open={count} closed={_canopyHoles.ClosedCount} drew={drew}");
        return drew;
    }

    /// <summary>The inverse of building inert, the original's teleport-then-reactivate. It re-homes
    /// this aircraft at <paramref name="pos"/>, facing <paramref name="lookAt"/>, and respawns it.
    /// <see cref="Respawn"/> restores speed, airframe and ammo and spins the propellers, so a wave
    /// arrives flying. On an aircraft already in play it is that teleport-and-reset.</summary>
    // ⚠ Never reseat the patrol walk here. The original's activation writes no net field
    // (FUN_004b0f40), so a woken or teleported aircraft walks on from its spawn seat.
    public void Activate(Vector3 pos, Vector3 lookAt, Vector3? launchVelocity = null,
        bool carrierDrop = false, float? launchThrottle = null)
    {
        _spawnPos = pos;
        _spawnAttitude = AimAttitude(pos, lookAt, _spawnAttitude);
        Inert = false;
        ArmSpawnTimers(carrierDrop);
        Respawn();
        if (launchVelocity is { } velocity)
            _model.SetVelocity(velocity);
        // A launch dictates the lever the aircraft leaves on: a carrier drop nearly closes it,
        // a take-off run opens it. Written past the smoothing so the first step runs at it.
        float? lever = carrierDrop ? CarrierDropThrottle : launchThrottle;
        if (lever is { } opened)
        {
            SetLever(opened);
            _model.Throttle = opened;
            if (Pilot != null)
                Pilot.Throttle = opened;
            ExhaustSmoke?.Reset();
        }
    }

    /// <summary>`WARP_VEHICLE`'s plain waypoint (<c>FUN_00493fb0</c>): put this aeroplane at
    /// <paramref name="pos"/> yawed to <paramref name="headingDeg"/>, flying at
    /// <paramref name="speed"/> along the placed nose.
    /// ⚠ Not <see cref="Activate"/>: the warp writes a pose and a velocity and nothing else, so
    /// damage, ammo, fuel and the INERT bit all survive it. C4/M02 warps Blacke while he is still
    /// deactivated, and activating him here would put the boss up at mission start.</summary>
    public void WarpTo(Vector3 pos, float headingDeg, float speed)
    {
        // The roster block's own yaw convention (CampaignRoster's Forward), which is the one the
        // authored angle is written in: the shipped points sit within a few degrees of the aiv
        // spawn yaw of the aircraft they move.
        var attitude = new Basis(Vector3.Up, Mathf.DegToRad(headingDeg));
        _spawnPos = pos;
        _spawnAttitude = attitude;
        _model.Reset(pos, attitude, speed, _model.Throttle);
        _simPrev = _simCurr = _renderPose = new Transform3D(_model.Attitude, _model.Position);
        GlobalTransform = _simCurr;
        _sweep.Reset(); // a warp is a teleport too; the carried origin must not span it
        if (_cam != null && IsInsideTree())
            SnapCamera();
    }

    /// <summary>Hands a held aircraft back to the flight model where it stands, at
    /// <paramref name="velocity"/>, with the lever at <paramref name="throttle"/> or the spawn lever.
    /// This is the scripted-path handoff, where the original only clears the path flag
    /// (<c>FUN_0048a110</c>). No respawn, no propeller start and no spawn grace.
    /// <paramref name="reseatWalk"/> is the generator run's reseat. A roster path vehicle keeps the
    /// walk its placement seated (docs/org/aiPilot.md).</summary>
    public void ReleaseHeld(Vector3 velocity, float? throttle = null, bool reseatWalk = true)
    {
        float lever = throttle ?? _spawnThrottle;
        Held = false;
        _model.SetVelocity(velocity);
        SetLever(lever);
        _model.Throttle = lever;
        if (Pilot != null)
            Pilot.Throttle = lever;
        ExhaustSmoke?.Reset();
        if (reseatWalk)
            Pilot?.Patrol?.Reseat();
    }

    /// <summary>Weapon lab: pin the held airframe at <paramref name="pos"/> with its nose on
    /// <paramref name="lookAt"/>, at zero speed, click-to-place and <c>--weapon-target=</c>. Goes
    /// through the same <see cref="FlightModel.Reset"/> + <see cref="SnapCamera"/> pair
    /// <see cref="Respawn"/> uses. Sets the pin whether or not <see cref="Held"/> is on.</summary>
    public void PlaceHeld(Vector3 pos, Vector3 lookAt)
    {
        // Clicking the plane's own position keeps the attitude it already has.
        _heldAttitude = AimAttitude(pos, lookAt, _model.Attitude);
        _heldPos = pos;
        _heldPinned = true;
        _model.Reset(_heldPos, _heldAttitude, 0f, 0f);
        SetLever(0f);
        _simPrev = _simCurr = _renderPose = new Transform3D(_model.Attitude, _model.Position);
        GlobalTransform = _simCurr;
        // A held airframe is re-placed rather than flown, so the pair above is collapsed and the
        // frame callback skips its own interpolation for it. Hand the drawing to the session's
        // pose book instead, which is what carries an aeroplane down a scripted taxi path.
        RenderPoses.Record(this);
        if (_cam != null && IsInsideTree())
            SnapCamera();
    }

    /// <summary>An intro cutscene's own aircraft motion: draw this airframe at
    /// <paramref name="pose"/> while it is out of flight, or null to hand it back the pose it held
    /// when the staging began. The animation runtime owns the pose, so this writes it rather than
    /// deriving one; <see cref="Inert"/> keeps the aircraft out of play throughout, and the model's
    /// visibility is re-asserted on every call because a respawn resets it.
    /// Decode: docs/formats/anim-definitions/cutscenes.md.</summary>
    public void StageAt(Transform3D? pose)
    {
        if (pose is { } staged)
        {
            // The model itself, before the first held step pins it at zero: captured once, the
            // same way _stagedFrom is, so a hand-back naming no re-placement still resumes on the
            // airspeed and power the aircraft actually held rather than on stall.
            if (_stagedFrom == null)
            {
                _stagedSpeed = _model.Speed;
                _stagedThrottle = _model.Throttle;
            }

            _stagedFrom ??= GlobalTransform;
            GlobalTransform = staged;
            if (ShakePivot != null)
            {
                ShakePivot.Visible = true;
            }

            if (PlaneModel != null)
            {
                PlaneModel.Visible = true;
            }

            return;
        }

        if (_stagedFrom is not { } home)
        {
            return;
        }

        _stagedFrom = null;
        GlobalTransform = home;
        _simPrev = _simCurr = _renderPose = home;
        // The sweep's carried origin is where the last flown step entered, before the staging: a
        // drop that hands back 250 m on would otherwise sweep from the trigger through the drop
        // site and put the aeroplane back there on the contact (CM18's Devil's Horn).
        _sweep.Reset();
        // A re-placement moves the flight model as well as the drawn pose: the pin the held steps
        // re-assert is what the aeroplane flies out of once the hold clears.
        if (_resumePlaced)
        {
            _resumePlaced = false;
            _heldPos = home.Origin;
            _heldAttitude = home.Basis;
            _heldPinned = true;
            _model.Reset(_heldPos, _heldAttitude, ReplacedSpeed, _model.Throttle);
        }
        else if (_stagedSpeed is { } speed)
        {
            // No definition named a re-placement, so the model resumes on the airspeed and power
            // it held before staging began rather than on the zero Held pinned it at.
            _heldPos = home.Origin;
            _heldAttitude = home.Basis;
            _heldPinned = true;
            _model.Reset(_heldPos, _heldAttitude, speed, _stagedThrottle ?? 0f);
            _stagedSpeed = null;
            _stagedThrottle = null;
        }

        ApplyPresence();
    }

    /// <summary>The re-placement a cutscene's own callback authors: the aeroplane flies out of
    /// <paramref name="pose"/> rather than out of where <see cref="StageAt"/> found it, at the
    /// original's own release speed along the placed nose. Applied at the hand-back, because the
    /// hold zeroes the model's speed on every step it runs.
    /// Decode: docs/formats/anim-definitions/cutscenes.md.</summary>
    public void ResumeAt(Transform3D pose)
    {
        _stagedFrom = pose.Orthonormalized();
        _resumePlaced = true;
        // A definition that raises its handoff BEFORE this code (CM06's unhook) has already had
        // the aeroplane handed back, so there is no later hand-back to defer to: place it now, the
        // way the original writes the pose the instant the code lands.
        if (!Held)
        {
            StageAt(null);
        }
    }

    /// <summary>Hand this aircraft's own visibility to an outside vantage, or take it back. An
    /// episode owns the camera for its whole length, which silences the per-frame arm that
    /// re-asserts the first-person rules, so both edges are written here instead: presenting draws
    /// the airframe and takes the interior pass off the screen, and the hand-back puts back the
    /// rules for the view this pilot still has selected.</summary>
    public void SetViewedFromOutside(bool on)
    {
        if (on)
        {
            LeaveFirstPerson();
            return;
        }

        // ⚠ A crashed pilot keeps the crash cut's own exit from first person: _Process writes
        // nothing to the camera while crashed, so a restore here would hold the interior over the
        // crash camera until the respawn.
        if (Crashed || _cam == null)
        {
            return;
        }

        // The selection, not a frame's pose: a held numpad key or a look-behind is not something a
        // hand-back can read, and the pilot's own view is what the episode owes them back.
        Dressing.Show(_cam.ViewMode, _cam.FirstPerson, _renderPose.Basis, _cam, Shake?.Rotation ?? Vector3.Zero, Projectiles);
    }

    /// <summary>Weapon lab: point the gun selector at a firable gun group (0-based, clamped),
    /// the programmatic twin of F3 / D-pad Right, which only cycles. Interactively that cycle still
    /// wins the next time it is pressed; <see cref="InitialGunSelect"/> is the _Ready-time
    /// equivalent and cannot be re-applied once the rig is built.</summary>
    public void SelectGunGroup(int index) => _fire?.SelectGunGroup(index);

    /// <summary>Weapon lab: point the hardpoint selector at a pylon (0-based, clamped), the
    /// programmatic twin of F5. Unlike F5 this lands on an EMPTY pylon too (the lab picks a mount to
    /// look at, not a mount to fire); the firing path's own armed scan still advances off it when
    /// the trigger is pulled.</summary>
    public void SelectPylon(int index) => _fire?.SelectPylon(index);

    /// <summary>Photo mode's forward onto <see cref="FlightHud.SetVisible"/>: the session drives it
    /// per rig and holds no HUD of its own.</summary>
    public void SetPilotHudVisible(bool visible) => _pilotHud.SetVisible(visible);

    /// <summary>A spectating pane's HUD (<see cref="FlightHud.SetSpectatorView"/>), up over a wreck
    /// too. A stunt run HUD names the racer <paramref name="watchedRacer"/> answers.</summary>
    public void SetSpectatorHud(bool on, Func<Racer?>? watchedRacer = null)
    {
        _pilotHud.SetSpectatorView(on);
        if (_pilotHud.StuntRun is { } runHud)
            runHud.WatchedRacer = on ? watchedRacer : null;
        ApplyHudCanvas();
    }

    /// <summary>Photo mode takes this pane: the pause key goes silent until
    /// <see cref="EndPhotoMode"/> (<see cref="SeatPause.BeginPhotoMode"/>).</summary>
    public void BeginPhotoMode() => Pause.BeginPhotoMode();

    /// <summary>Photo mode hands this pane back, seeding the pause key's edge so the Escape that
    /// left it does not also unpause (<see cref="SeatPause.EndPhotoMode"/>).</summary>
    public void EndPhotoMode() => Pause.EndPhotoMode();

    /// <summary>The pause's options leaf stands over this flight: the pause key goes silent until
    /// <see cref="EndPauseLeaf"/> (<see cref="SeatPause.BeginPauseLeaf"/>).</summary>
    public void BeginPauseLeaf() => Pause.BeginPauseLeaf();

    /// <summary>The options leaf is gone, seeding the pause key's edge so the Escape that left it
    /// does not also resume the mission (<see cref="SeatPause.EndPauseLeaf"/>).</summary>
    public void EndPauseLeaf() => Pause.EndPauseLeaf();

    /// <summary>The HUD layout editor stands over this session: the pause key goes silent until
    /// <see cref="EndHudEditor"/> (<see cref="SeatPause.BeginHudEditor"/>).</summary>
    public void BeginHudEditor() => Pause.BeginHudEditor();

    /// <summary>The HUD layout editor is gone, seeding the pause key's edge so the Escape that left
    /// it does not also pause (<see cref="SeatPause.EndHudEditor"/>).</summary>
    public void EndHudEditor() => Pause.EndHudEditor();

    /// <summary>The decoded bracket gate for the targeting marker (<c>FUN_004574d0</c>): whether the
    /// SELECTED gun group could reach an intercept inside the weapon's authored <c>RANGE</c>. That,
    /// not a HUD distance constant, is the original's threshold, so the marker is weapon-dependent.
    /// With no gun group resolvable the original never rejects, and neither does this.
    /// <paramref name="margin"/> is the hysteresis: zero to turn the brackets on,
    /// <see cref="TargetHud.BracketHysteresis"/> to keep them on.</summary>
    public bool GunReachesTarget(Vector3 targetPos, Vector3 targetVel, float margin = 0f)
    {
        if (SelectedGun() is not { } sel)
        {
            return true;
        }

        float speed = sel.Weapon.Velocity ?? ProjectilePool.DefaultVelocity;
        float range = sel.Weapon.Range ?? 0f;
        return TargetHud.GunReaches(sel.MuzzleMidpoint(), _model.VelocityDir * _model.Speed, speed,
            range + margin, targetPos, targetVel);
    }

    /// <summary>Where the lead marker stands for a target at <paramref name="targetPos"/>, the selected
    /// gun group's intercept (<see cref="TargetHud.LeadPoint"/>). It is null with no gun group, with no
    /// intercept, and with the intercept past the group's <c>RANGE</c>.</summary>
    public Vector3? LeadPointFor(Vector3 targetPos, Vector3 targetVel)
    {
        if (SelectedGun() is not { } sel)
        {
            return null;
        }

        return TargetHud.LeadPoint(sel.MuzzleMidpoint(), WorldVelocity,
            sel.Weapon.Velocity ?? ProjectilePool.DefaultVelocity, sel.Weapon.Range ?? 0f, targetPos, targetVel);
    }

    /// <summary>--crash[=frame]: forces this player's crash outside any live collision. No struck
    /// body by default, so the selection cascade takes its null-material arm and resolves slot 0
    /// (<c>player_crash_default</c>) however the plane is posed. <paramref name="killer"/> lets
    /// <c>--debug-scoreboard --vs</c> show a real, attributed kill. <paramref name="struckBody"/>
    /// lets a suite pass a real <see cref="SceneBuilder.SurfaceIdMeta"/> stamp instead.</summary>
    public void DebugForceCrash(int? killer = null, Node? struckBody = null)
    {
        // An INERT wave-parked plane is not in the fight; --crash sweeps every spawned AI plane.
        if (InPlay)
            Crash(_model.Position, "debug-crash", "test", struckBody, killer);
    }

    /// <summary>One projectile hit on this plane: maps it to the data part and spends the weapon's
    /// ARMOR_DAMAGE/HEALTH_DAMAGE through <see cref="PlaneDamage.Apply"/>, the decoded flow, see
    /// docs/org/vehicleDamage.md. Exhausted whole-vehicle health downs the plane through
    /// <see cref="Crash"/>, as a fatal contact does. No cooldown: every round counts.
    /// <paramref name="shooter"/> carries into <see cref="Downed"/> as the killer.
    /// <paramref name="damageScale"/>: 1 for a direct round, the blast falloff share otherwise.</summary>
    public void TakeProjectileHit(WeaponDef weapon, Vector3 impact, string colliderPart, int shooter,
        float damageScale = 1f)
    {
        if (!InPlay)
            return;
        // An armed rig is built before the first round lands, not on the kill: the damage stages
        // this hit may cross play out of it, and its wreck is what the hull becomes.
        EnsureCrashRig();
        // The attacker queue (FUN_004b9770): whoever just shot this pilot goes to the END of the
        // queue `Next Enemy/Objective` walks backwards. The gate is a shooter on a DIFFERENT,
        // non-zero team, so a friendly-fire round records nothing.
        if (Targeting != null && Projectiles?.RigOfShooter(shooter) is { } attacker
            && attacker.Team != Team && attacker.Team != AimAssist.NeutralTeam
            && Team != AimAssist.NeutralTeam)
        {
            Targeting.RecordAttacker(attacker);
        }
        // The incoming-fire cues, gated as the original gates them: a CANNON round (0x004b9e7e) on
        // the pilot's own aeroplane. ⚠ Never dispatch these from the contact path, where a scrape
        // is "I hit something" rather than "I was shot" and would make both readings wrong.
        bool absorbed = weapon.IsCannon && IsHumanPiloted && OnCannonHit();
        // Runs even with no damage data, so a plane nothing tracks HP for still visibly takes fire.
        // ⚠ Ahead of the absorb return on purpose: the original's own shake kick (0x004b9d26) sits
        // ahead of the arm, so an absorbed round still rocks the airframe.
        RoundTakenShake(weapon, impact, damageScale);
        // The pad's half of the same event. Two effects, not one: the original splits a gun round
        // from everything else and gives each its own damage edge (docs/org/input.md).
        if (IsHumanPiloted)
        {
            float took = (weapon.ArmorDamage ?? 0f) * damageScale;
            _rumble.Play(weapon.Caliber.HasValue
                ? PadRumble.CannonHit(took)
                : PadRumble.OrdnanceHit(took));
        }
        // The shield took it: the damage pair is discarded where the original zeroes it
        // (0x004b9ea4) and returns, so nothing below this line runs, no armour spend, no hit
        // marker, no kill test.
        if (absorbed)
            return;
        if (Damage == null)
            return;
        // The sim pose, not GlobalTransform: the render half may hold an interpolated frame.
        var pose = new Transform3D(_model.Attitude, _model.Position);
        var localImpact = pose.AffineInverse() * impact;
        string dataPart = PlaneDamage.MapStruckPart(colliderPart, localImpact);
        // The steady-hand roll reads the pools the hit arrives at, so they are taken before the
        // spend moves them (docs/org/aiControlLaw.md, "The roll itself").
        float poolArmorBefore = Damage.WholeArmor, poolHealthBefore = Damage.WholeHealth;
        // Apply's answer is the struck zone, not the geometric guess: it may redirect a dead-zone
        // hit to a survivor (docs/org/vehicleDamage.md).
        var state = SpendDamage(dataPart,
            (weapon.HealthDamage ?? 0f) * damageScale, (weapon.ArmorDamage ?? 0f) * damageScale);
        string struckPart = state?.Def.Name ?? dataPart;

        if (_projectileHitsLogged < 6)
        {
            _projectileHitsLogged++;
            string zone = state != null
                ? Log.Format($"armor={state.Armor:0.0}/{state.Def.MaxArmor:0} hp={state.Hp:0.0}/{state.Def.MaxHp:0} ")
                : string.Empty;
            Log.Info("weapons", $"shot hit P{PlayerIndex + 1} ({colliderPart}→{struckPart}): {weapon.Id} {zone}hull={Damage.WholeHealth:0.0}/{Damage.WholeHealthMax:0}");
        }

        // The decoded kill rule: whole-vehicle health current at or below zero (never a part
        // flag), reachable through the zone-less overflow, so it is tested on every hit.
        if (Damage.IsDestroyed)
        {
            Log.Info("weapons", $"vehicle health exhausted ({struckPart} last), shot down by {weapon.Id}");
            Destroy(impact, $"gunfire ({weapon.Id})", colliderPart,
                killer: shooter != ProjectilePool.NoShooter ? shooter : null, weapon);
            return;
        }
        DamageApplied?.Invoke(this, shooter != ProjectilePool.NoShooter ? shooter : null);
        if (!IsHumanPiloted && Pilot?.Machine is { } machine)
        {
            machine.NotifyDamage((weapon.ArmorDamage ?? 0f) * damageScale,
                (weapon.HealthDamage ?? 0f) * damageScale, poolArmorBefore, poolHealthBefore);
        }
        // Only a pilot reads the impact line, so an AI hit builds no string for it.
        if (IsHumanPiloted)
        {
            _pilotHud.Flash(state != null
                ? $"⚠ HIT {struckPart.ToUpperInvariant()} {state.Fraction * 100f:0}%"
                : $"⚠ HIT HULL {Damage.SummaryHealthFraction * 100f:0}%");
        }
    }

    /// <summary>The death its owner reported over the wire, played out here. It runs the same
    /// <see cref="DestroyDef"/>, wreck and camera cut a locally decided kill runs, at this
    /// machine's own pose. The <paramref name="killer"/> value is the shooter id the owner named,
    /// null for a death with nobody to charge. The <see cref="Downed"/> event still fires. A session that
    /// scores only the seats it owns keeps that from being reported back.</summary>
    public void TakeRemoteDeath(int? killer) =>
        Destroy(_model.Position, "a remote kill", "center", killer);

    /// <summary>Plays the damage stages off this copy's ledger once its owner's numbers have been
    /// mirrored into it, as a local intake does after its spend. A copy out of play shows nothing,
    /// since its wreck is already playing and its respawn resets it. A ledger full again after
    /// <paramref name="wasFull"/> false is a restore, which takes the stages off. With
    /// <paramref name="zonesMirrored"/> false, the zones' stages stand where they are. Answers
    /// whether this was a restore.</summary>
    public bool ShowRemoteDamage(bool wasFull, bool zonesMirrored)
    {
        if (Damage is not { } damage || !InPlay)
            return false;
        // A stage crossed while the rig is still pending is marked done with nothing played.
        EnsureCrashRig();
        if (damage.IsFull)
        {
            if (wasFull)
                return false;
            Visuals?.Reset();
            return true;
        }

        if (zonesMirrored)
        {
            foreach (var zone in damage.Zones)
                Visuals?.OnPartDamage(zone.Def.Name, zone.HealthFraction);
        }

        Visuals?.OnHullDamage(damage.SummaryHealthFraction);
        return false;
    }

    /// <summary>Reports one round fired by something this aircraft carries, a turret's gun, whose
    /// spawn this node does not perform. The turret spawns as it always did; this is only how the
    /// round reaches <see cref="WeaponFired"/> so a networked session can send it.</summary>
    public void ReportWeaponFired(WeaponDef weapon, Vector3 origin, Vector3 direction) =>
        WeaponFired?.Invoke(weapon, origin, direction);

    /// <summary>The AI stun's entry for a struck aircraft (decoded: <c>FUN_004200d0</c>; a
    /// <c>SONIC</c>/<c>FLASH</c> burst passes <see cref="DisablingIntensity"/>'s stun seconds, the
    /// smoke screen <c>smokescreen_stun_interval</c>). The original's victim guards live here: never
    /// a human (their half is the screen wash, no control is touched), never a dead or inert
    /// airframe, never an aircraft with no AI pilot; the <c>+0xf8</c> byte is not modelled on our
    /// side. Returns whether the pilot was stunned. Re-entrant: see <see cref="AiPilot.Stun"/>.</summary>
    public bool TryStunPilot(float seconds)
    {
        if (IsHumanPiloted || !InPlay || Pilot is not { } pilot || seconds <= 0f)
            return false;
        pilot.Stun(seconds);
        return true;
    }

    /// <summary>The choker's entry for a struck aircraft (decoded: <c>FUN_004b1690</c> under
    /// <c>FUN_004b9bc0</c>'s <c>TANGLER</c> branch; the seconds come from
    /// <see cref="TanglerChoke.Duration"/>). Unlike the stun this hits a human exactly as it hits an
    /// AI, because the original's choker branch has no player guard: the engine is a mechanical
    /// system and nobody is told about it, least of all the AI. Returns whether the engine is now
    /// dead. Re-entrant, and extend-only: see <see cref="FlightModel.ChokeEngine"/>.</summary>
    public bool TryChokeEngine(float seconds)
    {
        if (!InPlay || seconds <= 0f)
            return false;
        bool wasDead = _model.EngineDead;
        _model.ChokeEngine(seconds);
        if (!wasDead && _model.EngineDead)
            Log.Info("weapons", $"engine choked on P{PlayerIndex + 1} for {seconds:0.0} s");
        // On the choking frame, as the original's edge sits inside the mask setter itself rather
        // than on the next step.
        SyncPropSlot();
        return _model.EngineDead;
    }

    /// <summary>The receiving half of a plane-versus-plane ram: the striker's decoded
    /// pair spent through this plane's own ledger, the flow a projectile hit uses.
    /// ⚠ Do not suppress the struck plane hitting back. Each aircraft sweeps itself, so both
    /// resolve the contact; that is the original's behaviour, not a double-count. A remote airframe
    /// takes nothing here, because its owner's own sweep resolves its half.</summary>
    public void TakeCollisionHit(float armorDamage, float healthDamage, Vector3 impact, int striker)
    {
        if (!InPlay || Damage == null || RemoteOwned)
            return;
        EnsureCrashRig();
        var pose = new Transform3D(_model.Attitude, _model.Position);
        string dataPart = PlaneDamage.MapStruckPart("center", pose.AffineInverse() * impact);
        var state = SpendDamage(dataPart, healthDamage, armorDamage);
        string struckPart = state?.Def.Name ?? dataPart;
        Log.Info("flight",
            $"rammed P{PlayerIndex + 1} by P{striker + 1} ({struckPart}): a={armorDamage:0.0} h={healthDamage:0.0} hull={Damage.WholeHealth:0.0}/{Damage.WholeHealthMax:0}");
        if (Damage.IsDestroyed)
        {
            Log.Info("flight", $"vehicle health exhausted ({struckPart} last), rammed by P{striker + 1}");
            Destroy(impact, "collision", "center", null);
        }
    }

    /// <summary>Arms this plane's own collision-free window, the other half of a ram's grace pair:
    /// the caller arms its own side and calls this on the struck rig so neither re-resolves the
    /// overlap they are still in. Kept off <see cref="TakeCollisionHit"/> itself because that
    /// method's test callers exercise the receiving half alone, with no ram and no grace to arm.</summary>
    public void ArmCollisionGrace() => _lifecycle.ArmCollisionGrace();

    /// <summary>One session-simulation flight step: input, flight model, collision, weapons and
    /// the stunt clock.</summary>
    public void SimStep(float dt)
    {
        // An inert airframe takes no step at all, no stunt clock, no input, no flight
        // model, no collision sweep, no weapons. Guarded here rather than in the session's loop so
        // every caller (the session simulation or a focused suite) honours it in one place.
        if (Inert)
            return;

        // A remote airframe reads no device at all. The stick that flies it is on another machine,
        // and what crosses the wire is the pose it produced, not the controls behind it.
        if (!RemoteOwned)
            PollInput();

        // The receive clock runs through a death too, because the owner keeps sending. A sample
        // stamped on a stopped clock would read as the sender's clock racing ahead of this one.
        if (RemoteOwned)
            RemotePoses?.Advance(dt);

        // The stunt clock starts at GO and stops only at AllComplete or with a halted GameClock. It
        // runs through the crash freeze, a remake-only rule: a crash costs the run the seconds it
        // spends frozen. A start count holds it at zero.
        _run.StepClock(Stunt, Crashed, RemoteOwned, dt);

        // The incoming-fire block's own tick, one interval feeding both cues: the shield charges or
        // drains on the sim clock, and an interval that closed with a hit is what may open a hole.
        TickIncomingFire(dt);

        // Race players finish STAGGERED by index, exercising the real one-finishes-while-others-fly
        // path instead of four identical totals landing on frame one.
        if (DebugCompleteStunt && !_run.Counting && Stunt is { AllComplete: false }
            && (Race == null || Stunt.Elapsed >= PlayerIndex * DebugFinishStagger))
            Stunt.DebugCompleteAll(Race != null ? PlayerIndex * 2f : 0f);

        // ⚠ The rematch shortcuts are NOT read here; a results board halts the clock, so this step
        // never runs while one is up. PollResultsShortcuts reads them off the rendered frame. An
        // ended match with no board up yet flies on, as the original's does through its end wait.
        if (Match is { Completed: true } && PauseState is { Ended: true })
        {
            _simPrev = _simCurr;   // hold the pose, no stale pair left to interpolate
            return;
        }

        if (Race is { Ended: true })
            return;

        if (SoloBoardHolds)
        {
            _simPrev = _simCurr;   // hold the finish pose, no stale pair left to interpolate
            return;
        }
        _autoRerunIn = AircraftLifecycle.AutoRespawnDelay; // re-armed while the run is live

        if (_run.StepCount(dt) is { } cue)
        {
            StepStartCount(cue, dt);
            return;
        }

        if (Crashed)
        {
            // ⚠ Refused here, not by clearing AutoRespawnAfter, which R overrides. The HUD prompt
            // reads the same answer. A hull that dies inside a hold keeps falling.
            if (!RespawnOffered)
            {
                // Otherwise the race would wait on this wreck's run until the final run's cap.
                if (RaceRefusesRespawn)
                    Stunt?.Stop();
                StepWreckFall(dt);
                return;
            }
            // A stunt run splits the button, and the crash cam's own timer takes the tap's return.
            if (!RemoteOwned && StuntRespawnSplits)
            {
                if (!Perform(_run.StepCrashed(RespawnPressed(), dt, _autoRespawnDue)))
                    StepWreckFall(dt);
                return;
            }
            // A remote wreck flies again when its owner's spawn says so, never on a button or a
            // timer here.
            bool pressed = !RemoteOwned && RespawnPressed();
            if (!RemoteOwned
                && (pressed || _lifecycle.TickAutoRespawn(dt, _holdSegments != null, FirePressed)))
            {
                // The press that skips the crash camera is spent here, so its hold does not respawn
                // the aeroplane it places again in flight.
                _respawnPressTaken |= pressed;
                // In a match the placement is granted, not taken: the ask goes out and the
                // aeroplane stays down until the answer places it.
                if (Rule.Placement is ReturnPlacement.AskHost host)
                    host.Ask();
                else
                    Respawn();
                return;
            }
            // The one thing a dead aircraft still does: fall. No input, no weapons, no stunt
            // clock, only the hull, on its way to its ground-impact def.
            StepWreckFall(dt);
            return;
        }

        // Only a step that reads the controls measures a gap; a held or wholly held seat reads none.
        _leverGap = 0f;

        // Weapon lab: a HELD airframe skips input/model/collision and re-asserts its pinned pose
        // instead; weapons/gauges/telemetry below run exactly as in flight, through _model.Reset.
        if (RemoteOwned)
        {
            StepRemotePose(dt);
        }
        else if (_held)
        {
            if (!_heldPinned)
            {
                _heldPos = _model.Position;
                _heldAttitude = _model.Attitude;
                _heldPinned = true;
            }
            _model.Reset(_heldPos, _heldAttitude, 0f, 0f);
            SetLever(0f);        // the throttle ramp is input-driven and no input is read while held
            _lastInput = default; // control surfaces sit neutral
            _assisted = default;  // a held seat is placed, so the assist primes where it is let go
        }
        else
        {
            // A wholly held seat's stick centres over its lever, through the assist under Assisted.
            // The aeroplane flies on as trimmed, not held still or cut to idle. The narrower hold
            // leaves the stick and the throttle exactly as the pilot works them.
            var input = EffectiveHold == FlightControlHold.All
                ? Steered(new FlightInput { Throttle = _throttle }, dt)
                : InputSource.Read(dt);
            // ⚠ Leave now if a held respawn inside that read began a start count. Flying on would
            // step and sweep from the walk's first point, which can stand inside structure.
            if (_run.CountRunning)
                return;
            // Read AFTER the input: R respawns inside it, and a sweep from the pose before that
            // respawn would run the whole way to the spawn point and strike whatever lies between.
            var entered = _model.Position;       // the position this step enters with
            // The response is absent for 1.5 s, then AI terms run at 15% for 1 s.
            // Keep the probe off too, so the log records response rather than an inert hit.
            bool groundBlowReady = IsHumanPiloted || !_lifecycle.CollisionGraceActive;
            if (groundBlowReady)
                ProbeGroundBlow(ref input);  // reads the pose this step ENTERED with, as the original does
            input.AiGroundBlowScale = !groundBlowReady ? -1f
                : _lifecycle.PostDropGroundBlowActive ? 0.15f : 1f;
            input.NearestHumanDistSqM = NearestHumanDistSqM();
            AdvanceNitro(dt);
            input.Boost = Nitro.Boosting;
            _lastInput = input;
            _grazeReactionCooldown -= dt;
            // The original sweeps on every other step and carries the skipped step's motion into
            // the next sweep, so the sweep from `prev` covers two steps of motion after a skipped
            // one. Every contact it resolves spends the pair; nothing else gates the spend.
            bool onSweepStep = _sweep.Advance(entered, out var prev);
            _lifecycle.TickTimers(dt);
            // A danger-zone run writes the pose off its ribbon in place of the physics, the
            // original's state-5 bypass (FUN_004897c0); the sweep below still runs, as its does.
            if (!IsHumanPiloted && Pilot is { RailPose: { } rail } onRails)
                _model.Reset(rail.Origin, rail.Basis, onRails.RailSpeed, _throttle);
            else
                _model.Step(input, dt);

            // The engine-out timer ran down inside that step, so the restart edge is read here.
            // ⚠ Never on a spent hull. The death routine put the still blade there to stay, and
            // its timer expiring must not spin a wreck's discs back up.
            if (!Destroyed)
                SyncPropSlot();

            // The airframe boxes sweep along the carried motion; the center ray stays as an
            // anti-tunnelling backstop (AircraftContactSweep).
            var to = _model.Position;
            var step = to - prev;
            // ⚠ The grace window suppresses the SWEEP, not just the damage: while it is live this
            // plane has no collision at all (obj+0xAC, docs/org/flightModel.md).
            bool sweeping = onSweepStep && !_lifecycle.CollisionGraceActive;
            ContactReport contact = default;
            Node? hitBody = null;
            ContactConditions striker = default;
            // A person's rule sweeps the airframe hulls. World AI sweeps its def's collision probes,
            // the original's single origin point, so its wings clip a slot the hull cannot pass.
            // A bot takes the hulls, which the un-embed test reads after a contact.
            bool hit = false;
            if (sweeping)
            {
                striker = Striking();
                hit = _contactSweep.Detect(prev, to, _model.Attitude, in striker, out contact, out hitBody);
            }
            // No contact means the boxes cleared the whole motion, which is where they are drawn.
            _contactSweep.DrawProbe(prev, to, hit, contact.StopFraction, _model.Attitude, Collider?.Parts);
            // The decoded contact: the resolver decides it whole (both parties' damage off one
            // severity cosine, then this plane's fate), and what comes back is performed here.
            if (hit)
            {
                var outcome = Contacts.Resolve(in contact, striker,
                    new ContactEffects(this, hitBody, in contact, prev, step));
                PerformContact(in outcome, in contact, hitBody);
                if (outcome.Fate == ContactFate.Crash)
                {
                    Crash(contact.Impact, contact.ColliderName, contact.Part, hitBody);
                    return;
                }
            }
        }

        _simPrev = _simCurr;
        _simCurr = _renderPose = new Transform3D(_model.Attitude, _model.Position);
        GlobalTransform = _simCurr;

        // The dynamic chase radius advances on the sim step, not the render frame: the transient's
        // speed lag must see one cadence, and the authored relaxation rate is per real second,
        // which this clock is. A crash or halt stops the calls, holding the radius where it stands.
        _cam?.UpdateDynamics(dt, _model.Speed);

        // ⚠ The smoke belongs on this clock, never on the rendered frame. The gap it charges from
        // closes only inside this step, so a frame carrying none would charge it twice. Past the
        // pose write above, so the plume emits at this step's pose.
        ExhaustSmoke?.Update(dt, _leverGap);

        // The AI gunner picks this tick's target, trigger and lead BEFORE the fire step reads them.
        // Only an AI flown here runs it. A remote AI's gunner would draw from the AI stream, and
        // its shots arrive as events.
        if (!IsHumanPiloted && !RemoteOwned && Pilot is { Gunner: { } aiGunner } aiPilot)
        {
            _aiWeapons.Step(aiPilot, aiGunner, new AiWeaponsShooter(PlayerIndex, WorldPosition,
                WorldVelocity, _model.Attitude, Projectiles != null ? _fire : null, SelectedGun(),
                Loadout, InfiniteAmmo), dt);
        }

        // Weapons: poll the raw held controls, let FireControl decide (selector edges, fire
        // clocks, ammo draw-down, cues), then perform its outcome against the pool and audio.
        // Off for a remote airframe, whose rounds come from its owner's fire events.
        if (_fire != null && !RemoteOwned)
        {
            // The weapon lab flips these on the public fields at runtime (bank switch, toggles;
            // GameSession also sets InfiniteAmmo post-_Ready), mirror them into the machine.
            _fire.AutoFireRockets = AutoFireRockets;
            _fire.InfiniteAmmo = InfiniteAmmo;
            var fireInputs = _controls.Selectors(CommandsHeld);
            // A null pool could spawn nothing, feed the triggers as released so no ammo is
            // decided away on rounds that could never fire. An AI pilot's gunner IS its
            // trigger; without one the raw controls (--fire's AutoFire included) decide.
            fireInputs.FireHeld = Projectiles != null
                && (!IsHumanPiloted && Pilot?.Gunner is { } g ? g.WantsFire : FirePressed());
            fireInputs.RocketHeld = Projectiles != null
                && (!IsHumanPiloted && Pilot?.Rocketeer is { } r ? r.WantsFire : RocketFirePressed());
            // The assist's forget + catch-up pass (docs/org/aim-assist.md "Per frame"), ticked on
            // the PRE-shot state; must run before a round out this frame restamps last-update.
            if (IsHumanPiloted)
            {
                double aimNow = GameClock.Current?.Time ?? 0.0;
                for (int gi = 0; gi < _aimSlots.Length; gi++)
                {
                    AimAssist.Tick(_aimSlots[gi], aimNow, dt,
                        _model.Stats.StickyBulletForgetInterval, _model.Stats.StickyBulletCatchupRate);
                }
            }
            ApplyFireOutcome(_fire.Step(dt, fireInputs));
        }
        Ordnance?.Update(InfiniteAmmo);   // hide a pylon's mounted rocket the moment it fired its last

        // The carried turret gunners: each tracks and fires on its own, into the same
        // shared pool, under this pilot's shooter id. The crash branch above already returned,
        // so a downed host's gunners take no further ticks.
        int turretShots = 0;

        // ⚠ Silent on a remote airframe: its gunner runs on the machine that owns it. Those
        // rounds arrive here as fire events, so running it here too would double every burst.
        if (!RemoteOwned)
        {
            foreach (var turret in Turrets)
            {
                turret.SimStep(dt);
                turretShots += turret.ShotsFired;
            }
        }

        // The original rumbles for the pilot's OWN gunner alone. Its turret effect is gated on the
        // firing turret belonging to the player's aeroplane, and every round restarts the loop.
        if (turretShots != _turretShots)
        {
            _turretShots = turretShots;
            if (IsHumanPiloted)
                _rumble.Play(RumbleEvent.TurretFire);
        }

        // The plane wobble: overspeed drive plus this tick's fire/hit kicks, written as a
        // visual-only rotation to the pivot the model hangs under. Physics, aim and the camera
        // read this node's transform, which the pivot sits below, never the wobble.
        float speedRatio = _model.Speed / Mathf.Max(1f, _model.Stats.FdSpeed);
        // The original's per-frame update drives the camera block for the player alone. Anyone
        // else rocks to the middle aishake def, past its own higher gate (0x0048d1e9).
        if (!IsHumanPiloted && speedRatio > EffectCatalogue.AiOverspeedShakeRatio)
            PlayAiShake(EffectCatalogue.AiShakeAnim);
        if (Shake != null)
        {
            Shake.SetSpeedRatio(IsHumanPiloted ? speedRatio : 0f,
                buffet: GraphicsMode.Enhanced && _cam?.Headset == null);
            Shake.Advance(dt);
            if (ShakePivot != null)
                ShakePivot.Rotation = Shake.Rotation;
        }

        // The pad's overspeed rattle rides the same gate the wobble's authored min_speed puts on
        // it, past the plane's rated maximum. It stops on its own once the dive ends.
        if (IsHumanPiloted)
            _rumble.Overspeed(speedRatio > 1f, GameClock.Current?.Time ?? 0.0);

        // Stunt run: the gate tests, and a course's touch volumes, against this frame's committed position.
        Stunt?.Update(_model.Position, Body?.BoundRadius ?? 0f);
        _run.NoteClears(Stunt?.CompletedCount ?? 0, Nitro.Charge, Nitro.Boosting);

        // The camera latch reads the same committed position, after the run's own test, so a
        // photograph and the zone it completes land on one frame.
        StuntShots?.Update(_model.Position);

        // height over ground for the altimeter's LOW ALT warning: one ray straight
        // down per physics frame (world + map-edge extension colliders)
        _pilotHud.StepAgl(World, _model.Position, Body?.ExcludeSelf);

        // Backstop if the swept ray ever misses. A HELD plane is exempt: the lab parked it there,
        // and a respawn would fling it off its target. A remote one too, since its placement is
        // the host's to make.
        _sinceUnderMapReport += dt;
        if (!_held && !RemoteOwned && _model.Position.Y < UnderMapY)
        {
            // ⚠ Rate-limited rather than one line per reset. An aircraft stuck under the map trips
            // this every physics frame, so an ungated print is one console write per frame per
            // plane (docs/verification.md PERF-23); the running count is what says it is a loop.
            _underMapResets++;
            if (_sinceUnderMapReport >= UnderMapReportInterval)
            {
                _sinceUnderMapReport = 0f;
                var under = _model.Position;
                Log.Warn("flight", $"under-map backstop: {Name} (P{PlayerIndex + 1}) below y={UnderMapY:0} at ({under.X:0},{under.Y:0},{under.Z:0}), respawned to its spawn; {_underMapResets} reset(s) so far");
            }
            Respawn();
        }

        _sinceTelemetry += dt;
        if (_sinceTelemetry >= 1.0)
        {
            _sinceTelemetry = 0;
            // ⚠ Ask the filter before formatting or emitting. Every live aircraft crosses this
            // boundary on the same sim step, so an unasked line puts one console write per
            // aircraft inside a single physics tick (docs/verification.md PERF-23).
            if (Log.ConsoleShows("flight", Log.Level.Debug))
            {
                var p = _model.Position;
                var rates = _model.PhysicalBodyRates;
                // path = climb/dive angle of the flight path; nose = the attitude's pitch;
                // wv = wing verticality |up·Y| (1 level/inverted, 0 knife-edge), the nose-chase factor
                float path = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(_model.VelocityDir.Y, -1f, 1f)));
                float nose = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(-_model.Attitude.Z.Y, -1f, 1f)));
                float wv = Mathf.Abs(_model.Attitude.Y.Dot(Vector3.Up));
                string agl = _pilotHud.AglMeters < float.MaxValue
                    ? Log.Format($" agl={_pilotHud.AglMeters:0}")
                    : "";
                Log.Debug("flight", $"telemetry pos=({p.X:0},{p.Y:0},{p.Z:0}) spd={_model.Speed:0.0} m/s thr={_model.Throttle:0.00} rates=({rates.X:0.00},{rates.Y:0.00},{rates.Z:0.00}) path={path:0}° nose={nose:0}° wv={wv:0.00}{agl}");
            }
        }
    }

    /// <summary>Relative mouse travel, the only reading a captured pointer still gives. Banked for
    /// the stick's virtual cursor and for head-look alike, and only while this seat holds the
    /// mouse. A session that never takes the mouse banks nothing here.</summary>
    public override void _Input(InputEvent @event) => Mouse.Moved(@event);

    /// <summary>Gives the desktop mouse back on the way out. ⚠ Do not drop this. A session left
    /// through the pause board's EXIT tears the seat down without a halt of its own. The menu
    /// behind it would then come up with a pointer nothing hands back.</summary>
    public override void _ExitTree()
    {
        Mouse.Release();
        _nodeName = null;
    }

    public override void _Process(double delta)
    {
        using var _ = ProcessSiteCost.Enter(ProcessSite.Flight);
        PollInput();
        var clock = GameClock.Current;
        if (!Inert)
            PollResultsShortcuts((float)delta);
        // ⚠ Ahead of the inert return, for a rig that HAS a pause key. --debug-spectate flags
        // every human rig inert (GameSession.ApplyDebugSpectate), so swallowing the key here
        // leaves a spectated session with no way to halt the picture at all.
        bool halted = false;
        if (AllowPause || !Inert)
            halted = PollPauseAndHalt(clock);
        PollGraphicsModeToggle();
        PollHudModeCycle();
        PollRecenterHeadset();
        // ⚠ Ahead of the inert return as well. A seat flagged inert mid-session must give the
        // pointer back, and this is the only frame that would notice.
        StepMouseCapture(halted || Pause.SheetOverFlight);
        // Ahead of the inert return too: a downed pilot watching the field still talks to it.
        if (!halted && !Pause.SheetOverFlight)
            PollChatKeys();
        PollFlightOrders(halted, clock?.FrameDt ?? (float)delta);
        // Nothing left to draw, animate, interpolate or point a camera at while inert.
        if (Inert)
        {
            Headlight.Show(this, PlaneModel, false);
            return;
        }
        var (cycleKey, cyclePad) = StepHeadlight((float)delta, halted);

        // ⚠ A halt does NOT orbit: a board's cursor keys ARE the orbit keys, so the free look
        // lives behind its Photo Mode row instead (BL-429, docs/architecture.md). The weapon lab's
        // hold keeps its own orbit, seeded on the edge so entering it never jumps.
        bool orbiting = Held;
        if ((orbiting && !_orbitPrev) || _reseedOrbit)
        {
            _reseedOrbit = false;
            _cam?.SeedOrbit(_model.Position);
        }
        _orbitPrev = orbiting;
        // Plane state, animators, audio ramps, is sim time, so it freezes and scales with it.
        float simDt = clock?.FrameDt ?? (float)delta;
        if (!orbiting)
        {
            // Draw the plane between its last two sim poses, a wreck still falling included. Skipped
            // once the crash rig owns the hull: the sim pair is stale from there.
            // ⚠ The fraction is the session-wide one, never the engine's raw reading.
            if ((clock == null || !clock.ParentDriven) && (!Crashed || WreckFalling))
            {
                _renderPose = _simPrev.InterpolateWith(_simCurr, RenderPoses.Fraction);
                GlobalTransform = _renderPose;
            }
        }
        if (CameraOwned || _cam == null)
        {
            // The lab's free camera has the view, every camera write here would fight it,
            // and an AI rig has no camera at all.
            Look.CutAway();
        }
        else if (orbiting)
        {
            // The orbit camera runs on wall time on purpose: a held airframe is a stopped subject
            // with the world still running, and the point is to look around it.
            Look.CutAway();
            var (yawIn, pitchIn, zoomIn) = _controls.Orbit(KeyboardFlies);
            _cam.Orbit((float)delta, _model.Position, yawIn, pitchIn, zoomIn);
        }
        else if (halted)
        {
            // ⚠ Never write the camera on a halted frame. A board's menu cursor reads the same
            // WASD/arrows/left stick the orbit does, so choosing a menu row would swing the view.
            // Writing nothing leaves the menu over the still frame the board appeared on.
        }
        else if (Crashed)
        {
            // The crash camera holds the pose Crash() cut to, except the DEATH camera, which is
            // stepped to keep the falling wreck framed. A spent pilot watches a living aircraft.
            Look.CutAway();
            var watched = Spectating && Watching is { } w && IsInstanceValid(w) && !w.Crashed ? w : null;
            if (watched != null)
            {
                _cam.Watch(simDt, watched.GlobalTransform, !ReferenceEquals(watched, _watchedPrev));
            }
            else if (_deathCamera)
            {
                StepDeathView();
            }

            _watchedPrev = watched;
        }
        else
        {
            if (!Pause.SheetOverFlight)
                _cam.StepViewKeys(cycleKey, _controls.KeyHalf.Held(InputAction.SelectChaseView), cyclePad,
                    _controls.PadHalf.Held(InputAction.SelectChaseView), FlybyDown());
            // The zoom pair (BL-433), never while orbiting: the weapon lab's held orbit reads the
            // same two actions for its dolly (SeatControls.Orbit).
            _cam.UpdateZoom(simDt);
            // The enhanced presentation's FOV widening, stepped whichever view draws this frame.
            // Rated max speed is the airframe's own fd_speed, the scale every authored speed
            // figure is quoted on.
            _cam.StepEnhancedCues(_model.Speed / Mathf.Max(1f, _model.Stats.FdSpeed), _model.Boosting, simDt);
            // Default to the external FOV global; the FirstPerson arm below overrides it, so a
            // look-behind while SELECTED Cockpit/Nose gets the first-person FOV back on release.
            _cam.RestoreExternalFov();
            bool firstPersonPose = false;
            var logged = CameraView.Chase;
            if (_cam.FlybyActive)
            {
                // Above every held pose on purpose: the flyby is a camera the aeroplane was put
                // into, not a pose held over the pilot's selection, so nothing overrides it while
                // it runs. Sim time, so the pass survives a frame-rate change and a halt freezes it.
                _cam.FlybyView((float)(clock?.Time ?? 0.0), _renderPose, _model.Speed,
                    World, Body?.ExcludeSelf);
                logged = CameraView.Flyby;
            }
            else if (_cam.FirstPerson)
            {
                // Rigid at cockpit_camera (wobble inherited), the mode's own FOV, aimed by the
                // head. Look-back stays IN the cockpit, the head snapped to dead astern while held,
                // as the original does. This arm therefore sits above the look-behind cut below.
                _cam.StepHead(simDt, !Pause.SheetOverFlight && _cam.BackActive()
                    ? new HeadLookInput(0f, -1f, 0f, 0f, false, ForceSnap: true)
                    : Look.Read(Pause.SheetOverFlight), HeadLook.FirstPersonElevationFloor);
                _cam.FirstPersonView(_renderPose, simDt, ControlScheme == Bindings.ControlScheme.Assisted);
                _cam.ApplyFirstPersonFov();
                firstPersonPose = true;
                logged = _cam.ViewMode == PilotViewMode.Nose ? CameraView.Nose : CameraView.Cockpit;
            }
            else if (!Pause.SheetOverFlight && _cam.BackActive())
            {
                _cam.BackView(simDt, _renderPose);
                logged = CameraView.Back;
            }
            else
            {
                // The one head on the chase floor: the numpad, centre key and mouse swing this view,
                // and so does the stick in free-look. Otherwise the stick swings the finished chase
                // pose absolutely (CameraController.PadSwing).
                _cam.StepHead(simDt, Look.Read(Pause.SheetOverFlight, chase: true), HeadLook.ChaseElevationFloor);
                // A headset's chase takes no swing: the player's own head is the look-around.
                var swing = _cam.Headset == null
                    ? Look.StepChase(simDt, Pause.SheetOverFlight, !_cam.Head.PadRates)
                    : default;
                // Fed simDt, not wall time, so a scripted flight capture stays frame-rate
                // independent; fed the DRAWN pose, same rule as the rigid views above.
                _cam.Chase(simDt, _renderPose.Origin, _renderPose.Basis, swing.X, swing.Y,
                    ControlScheme == Bindings.ControlScheme.Assisted);
                logged = swing.Swinging ? CameraView.PadLook
                    : _cam.Head.Settled ? CameraView.Chase : CameraView.Look;
            }
            if (logged is not (CameraView.Chase or CameraView.Look or CameraView.PadLook))
                Look.CutAway();
            // Keyed to the pose this frame actually took, not to the selection, a look-behind
            // puts the camera outside the aircraft and must bring its body back while held.
            Dressing.Show(_cam.ViewMode, firstPersonPose, _renderPose.Basis, _cam, Shake?.Rotation ?? Vector3.Zero, Projectiles);
            _cam.LogView(logged, _model.Position, _model.Attitude);
        }

        SyncViewCameraProxy();

        // heading of the nose: 0 = north (−Z), 90 = east (+X), shared by the compass and the marker
        var nose = -_model.Attitude.Z;
        float headingDeg = CompassTape.ReadingDeg(nose);
        // Player target selection: rebuild-then-input, the original's own order, the
        // per-frame candidate pass runs first and a handler then steps the list it just built.
        if (Targeting != null && IsHumanPiloted)
        {
            TargetInput.Step(Targeting, new TargetingFrame(Projectiles, SurfaceVehicles, Team,
                _model.Position, _model.Attitude, SelectedOrdnance(), InPlay, PlayerIndex,
                _pilotHud.TargetHud), simDt);
        }
        _pilotHud.Draw(BuildHudState((float)delta, simDt, halted, headingDeg));
        Dressing.DriveNeedles();
        if (!halted && !Crashed)
        {
            float speedFrac = _model.Speed / _model.Stats.FdSpeed;
            // Zones where the airframe resolves them, the hull pair where it does not: the two
            // arms the decoded damage-state test itself has, so nothing here picks between them.
            float healthFrac = Damage?.WorstHealthFraction ?? 1f;
            // One drive for both paths: the original runs ONE per-frame routine for the player and
            // every AI vehicle, so the two must never read the airframe differently.
            var engineDrive = EngineAudioCurves.DriveFrom(_model, _model.Boosting);
            // Keyed to the SELECTED view (D31), not the per-frame pose the camera actually took,
            // the original's swap is a camera-mode gate, and a held numpad key or look-behind is a
            // pose, not a mode change (⚠ table row 2 traces the analogous head-look case).
            Audio?.Update(simDt, engineDrive, speedFrac, healthFrac, _model.EngineDead,
                EngineAudioCurves.SelectsCockpitLoop(ViewMode));
            EngineAudio?.Update(simDt, engineDrive, speedFrac, healthFrac, _model.EngineDead);
            if (SpeedCue != null && _viewCamera != null)
            {
                var cameraPos = _viewCamera.GlobalPosition;
                SpeedCue.Update(simDt, _model.Position, _model.Attitude, cameraPos.Y,
                    HeightAboveWorldGround(cameraPos), ViewportAspect(_viewCamera));
            }
            // The enhanced streak field over those wisps. LoadFactorDemand is the pre-clamp
            // demand, an instrument reading with no force term behind it, which is what this is.
            WindStreaks?.Update(simDt, _model.VelocityDir * _model.Speed, speedFrac,
                _model.LoadFactorDemand);
        }

        // Spin the propeller/rotor blur discs: they keep turning even at idle (windmilling)
        // and speed up with throttle. Frozen while crashed or paused (a still disc reads
        // the same at any angle, and freezing it keeps screenshots deterministic).
        Props?.Advance(simDt, Crashed || halted ? 0f : PropIdleSpin + (1f - PropIdleSpin) * _model.Throttle);

        // Frozen while paused (so a screenshot catches a fixed state) and while crashed.
        if (!Crashed && !halted)
        {
            WingLights?.Advance(simDt);
            Surfaces?.Advance(simDt, _lastInput, IsHumanPiloted,
                _model.ReverseAuthorityAt(_model.Speed));
            // damage-stage trails need no per-frame feed: the rig runtime's emitters follow
            // their pdpN/prop1 host nodes themselves
        }
    }

    /// <summary>Drops this aircraft's roster registrations and takes down its HUD layers, any readout
    /// never attached to them, and its speed cue. With <paramref name="freeNow"/> set, those detached nodes are freed in place rather than
    /// at the frame's end. ⚠ Do not queue them at a session's own teardown. The in-engine suites run inside one
    /// frame, so that queue never flushes and every session's HUD and cue puffers outlive it.</summary>
    internal void DetachRosterBindings(ProjectilePool pool, bool freeNow)
    {
        if (Body != null)
            pool.UnregisterAircraft(Body);
        // A rolled-back aircraft never ran _Ready, so no canvas holds the readouts built for it.
        _pilotHud.DiscardUnattached(freeNow);
        VersusStatusLine = FlightHud.Loose(VersusStatusLine, freeNow);
        Scoreboard = FlightHud.Loose(Scoreboard, freeNow);
        if (_hudCanvas != null && GodotObject.IsInstanceValid(_hudCanvas))
        {
            Discard(_hudCanvas, freeNow);
            _hudCanvas = null;
        }
        if (_messageCanvas != null && GodotObject.IsInstanceValid(_messageCanvas))
        {
            Discard(_messageCanvas, freeNow);
            _messageCanvas = null;
        }
        SpeedCue?.Dispose(freeNow);
        SpeedCue = null;
        if (WindStreaks is { } streaks && GodotObject.IsInstanceValid(streaks))
            Discard(streaks, freeNow);
        WindStreaks = null;
        Race?.Remove(PlayerIndex);
        Race = null;
        SmokeScreens = null;
        PauseState = null;
        TargetInput.SubParts = null;
        TargetInput.Objectives = null;

        static void Discard(Node node, bool freeNow)
        {
            node.GetParent()?.RemoveChild(node);
            if (freeNow)
                node.Free();
            else
                node.QueueFree();
        }
    }

    /// <summary>Whether static world geometry blocks the segment, the turret gunners' cached
    /// line-of-sight test. World layer only: another aircraft in the way is not cover, which is
    /// also why <see cref="AircraftContactSweep.HitWorld"/> (world + aircraft) is not reused here.</summary>
    internal bool WorldBlocksLine(Vector3 from, Vector3 to) =>
        World.Ray(from, to, CollisionLayers.World, null, out _);

    /// <summary>Whether this plane's hulls, held at <paramref name="attitude"/> and swept down the straight,
    /// meet static world geometry. A stunt race bot's course lines are fitted with it, since rays pass
    /// between thin structures a wing strikes.</summary>
    internal bool WorldBlocksHulls(Vector3 from, Vector3 to, Basis attitude) =>
        Collider != null && World.Sweep(Collider.Parts, new Transform3D(attitude, from), to - from, CollisionLayers.World, null, out _);

    /// <summary>The static world body the segment strikes first, and where, or null on a clear
    /// line. A stunt race bot reads it for the structures across a zone's route.</summary>
    internal (Node Body, Vector3 At)? WorldStruckAlong(Vector3 from, Vector3 to) =>
        World.Ray(from, to, CollisionLayers.World, null, out var report) && report.Collider is { } body
            ? (body, report.Position) : null;

    /// <summary>What blocks the AI's avoid-crash lookahead along the segment, the static world or
    /// another aircraft, never this plane's own body, as the struck body's name, or null for a
    /// clear path. Not <see cref="WorldBlocksLine"/>; decode: docs/org/aiPilot.md, "What the ray
    /// can hit".
    /// ⚠ Do not widen this to a swept sphere. Tried and reverted 2026-08-16: it detects far more
    /// but changes no outcome, and detection was never the bottleneck (same doc).</summary>
    internal string? AvoidCrashBlocksLine(Vector3 from, Vector3 to)
    {
        if (!World.Ray(from, to, CollisionLayers.WorldAndAircraft, Body?.ExcludeSelf, out var report))
            return null;
        // The name is the diagnostic: a block on "a5/col" is terrain, one on
        // "ai6_player_bhawk/airframe" is the aircraft case the decode says this ray also covers.
        return report.Collider is { } body
            ? $"{body.GetParent()?.Name}/{body.Name}"
            : "unnamed";
    }

    // Degrees between two vectors, 180 when either is degenerate (an unmeasurable
    // aspect reads as the worst case rather than as zero).
    private static float AngleBetweenDeg(Vector3 a, Vector3 b) =>
        a.LengthSquared() < 1e-6f || b.LengthSquared() < 1e-6f
            ? 180f
            : Mathf.RadToDeg(Mathf.Acos(Mathf.Clamp(a.Normalized().Dot(b.Normalized()), -1f, 1f)));

    // The struck body's numeric surface id (SceneBuilder.SurfaceIdMeta,
    // stamped on every collider), or null when there is no struck body, the headless
    // `--crash` force, which is the original's null-material arm and so resolves slot 0.
    // The weapon IMPACT table is read at this same id (ProjectilePool.SurfaceIdOf),
    // which answers `0` where this answers null, because that path has no null to carry.
    private static int? SurfaceIdOf(Node? hitBody) =>
        hitBody != null && hitBody.HasMeta(SceneBuilder.SurfaceIdMeta)
            ? hitBody.GetMeta(SceneBuilder.SurfaceIdMeta).AsInt32()
            : null;

    // The attitude facing from one point to another. A zero-length aim, which LookingAt cannot
    // take, answers the attitude the caller keeps instead.
    private static Basis AimAttitude(Vector3 from, Vector3 to, Basis keep)
    {
        var dir = to - from;
        return dir.LengthSquared() > 1e-6f ? Basis.LookingAt(dir.Normalized(), Vector3.Up) : keep;
    }

    // N / gamepad X, the nitro command (the original's MSG_CMD_NITROUS "Use Nitro-Booster").
    // A level read: the command arm engages on pressed-or-held and ignores it otherwise.
    private bool NitroPressed() => AutoNitro || ReadLatched(InputAction.Nitro);

    // The nitro lifecycle for this step, in the original's order: the command arm (human key,
    // or the AI's nitro-flagged maneuver), then the tank, then the edges the flag produced.
    // Every human pilot takes the player's arms (shake, loop, animation): plan Decision 3.
    private void AdvanceNitro(float dt)
    {
        bool engineOut = _model.EngineDead;
        // The step opens by clearing last step's edges, so the arms below can raise this step's
        // and the reads at the bottom still see them.
        Nitro.BeginStep();
        if (IsHumanPiloted)
            Nitro.HumanCommand(NitroPressed(), engineOut, dt);
        else if (Pilot?.Machine?.Executor is { Maneuver.Nitro: true })
        {
            // One engage per maneuver, the way the maneuver starter fires SetNitro(1) once.
            if (!_aiNitroArmed)
                Nitro.AiSet(true, engineOut, dt);
            _aiNitroArmed = true;
        }
        else
        {
            _aiNitroArmed = false;
            Nitro.AiSet(false, engineOut, dt);
        }
        Nitro.Advance(dt, engineOut);

        if (Nitro.EngagedThisTick)
        {
            if (IsHumanPiloted)
            {
                Shake?.NitroEngaged();
                _rumble.Play(RumbleEvent.NitroStart);
            }
            else
            {
                PlayAiShake(EffectCatalogue.AiShakeAnim);
            }
            // Play, not PlayWithin. The def's anchor NAME ("warhawk") never resolves in this
            // per-plane index, as with spinprops/stopprops. Play falls back to PlaneModel; PlayWithin does not.
            if (PlaneModel != null)
                CrashRuntime?.Play("nitro_boost", PlaneModel, applyReset: false);
            Log.Debug("flight", $"nitro engaged charge={Nitro.Charge:0.0}");
        }
        if (Nitro.ReleasedThisTick && PlaneModel != null && CrashRuntime != null)
        {
            // Unscoped Stop is safe here: this runtime is bound to this one aircraft only
            // (WorldEffectsFactory.BuildFlightCrashRuntime), so every live instance it holds is
            // already this plane's own.
            CrashRuntime.Stop("nitro_boost");
            CrashRuntime.Play("nitro_decay", PlaneModel, applyReset: false);
            Log.Debug("flight", $"nitro released charge={Nitro.Charge:0.0}");
        }
        // The re-engage stays refused until the decay INSTANCE ends, which is what the original's
        // completion callback clears its handle on, so the lockout is the def's own length whatever
        // the def says. Never on the releasing tick: nothing completes before it has started.
        else if (Nitro.DecayAnimPlaying
                 && (CrashRuntime is not { } decayRig
                     || decayRig.AnimStateOf("nitro_decay") != AnimRunning))
        {
            Nitro.DecayFinished();
        }

        if (IsHumanPiloted && Audio != null)
        {
            if (Nitro.BoostAnimAlive)
                Audio.StartNitroLoop();
            else
                Audio.StopNitroLoop();
        }
        // An AI's loop is positional and keyed, not a sustain: the state machine refreshes it only
        // on the ticks something calls it, which is the engage and the releases after the maneuver.
        else if (!IsHumanPiloted)
            EngineAudio?.RefreshNitroLoop(Nitro.LoopRefreshedThisTick, dt);
    }

    // The AI half of a shake: one of the three `*_aishake` defs on the aircraft's own node. A
    // person at the controls gets the camera block instead.
    // ⚠ Refuse while ANY of the three runs, not just this one. The original keeps one handle per
    // vehicle for all three (FUN_00473430's `+0x6ec`), so a rocking aircraft ignores every request.
    private void PlayAiShake(string anim)
    {
        if (PlaneModel == null || CrashRuntime is not { } rig)
            return;
        foreach (var running in EffectCatalogue.AiShakeAnims)
        {
            if (rig.AnimStateOf(running) == AnimRunning)
                return;
        }
        rig.Play(anim, PlaneModel, applyReset: false);
    }

    // The shake one round taken kicks (FUN_004b9bc0, docs/org/shakes.md "What a round taken
    // kicks"). A person gets a camera block sized by the round, anyone else an aishake def. The
    // camera half reads the flags in the original's order: CANNON, HIGH_EXPLOSIVE, SHAKES_CAMERA.
    // A splash share's burst distance is the falloff inverted.
    private void RoundTakenShake(WeaponDef weapon, Vector3 impact, float damageScale)
    {
        if (!IsHumanPiloted)
        {
            float distanceSq = damageScale < 1f
                ? (1f - damageScale) * (weapon.ImpactProximitySqM ?? 0f)
                : (impact - _model.Position).LengthSquared();
            PlayAiShake(EffectCatalogue.AiShakeForHit(weapon.HighExplosive, distanceSq));
            return;
        }
        if (weapon.IsCannon)
            Shake?.BulletHit(weapon.Caliber ?? 0, weapon.HighExplosive);
        else if (weapon.ShakesCamera && !weapon.HighExplosive)
            Shake?.ExplosionAt(damageScale);
        else
            Shake?.MissileHit((weapon.ArmorDamage ?? 0f) * damageScale,
                (weapon.HealthDamage ?? 0f) * damageScale, weapon.HighExplosive);
    }

    // The slot's engine-out edges, off the model's own state, so the choke, its extension and its
    // expiry all reach the same call.
    private void SyncPropSlot() => Propellers.Sync(_model.EngineDead, PlaneModel, _rigOnDemand);

    // Space / gamepad B, the gun trigger (caller drives the fire-rate clock);
    // `--fire` holds it down for unattended runs, and stays outside the latch because no re-entry
    // press put it down. Gamepad B is also the menu's Back, so a pause-sheet dismiss reaches here.
    private bool FirePressed() => AutoFire || ReadLatched(InputAction.FireGuns);

    // F / gamepad A, the rocket trigger. One discrete pull launches one rocket (holding
    // does NOT auto-repeat; only the 1.0 s cooldown gates it), and `--fire-rockets` auto-repeats
    // for unattended runs. ⚠ Gamepad A must not also respawn: PadPressed is a level read, so a
    // button still held when the plane goes live fires a rocket on the spawn frame, the same
    // shape the latch below also catches, since it arms wherever flight regains input.
    private bool RocketFirePressed() => ReadLatched(InputAction.FireRockets);

    // One discrete command through the seat's re-entry latch and this seat's hold (SeatControls.Command).
    private bool ReadLatched(InputAction action) => _controls.Command(action, CommandsHeld);

#pragma warning disable SA1202
    // The two triggers' own readings, for the suite that drives the cutscene-to-flight and
    // pause-to-flight boundaries: a headless run holds no button down, so the suite supplies the
    // reading and the production read is what answers it. Kept beside the button reads they belong
    // with rather than hoisted for SA1202's sake, the same trade made elsewhere here.
    internal bool RocketTriggerReadsForTest(bool buttonDown)
    {
        HoldActionForTest(InputAction.FireRockets, buttonDown);
        return RocketFirePressed();
    }

    internal bool GunTriggerReadsForTest(bool buttonDown)
    {
        HoldActionForTest(InputAction.FireGuns, buttonDown);
        return FirePressed();
    }

    // The --lever= schedule on a rig a suite assembled itself rather than through the roster. That
    // is the only way to reach the flag's own path, since a headless run holds no digit down. The times
    // run from this call, not from the rig's first step, so a suite need not count what it has
    // already stepped.
    internal void ScheduleLeverForTest(IReadOnlyList<(float At, float Lever)> steps) =>
        _controls.ScheduleLever(steps);

    // This tick's reading for one action, stored over a real poll (SeatControls.StoreForTest). The
    // next SimStep in the same rendered frame reuses it rather than polling over it.
    internal void HoldActionForTest(InputAction action, bool held)
    {
        PollInput();
        _controls.StoreForTest(action, held);
    }

    // The tick's two halves as a suite supplies them (SeatControls.ObserveForTest). A headless run
    // holds down no key and no stick, so the seat's device memory has nothing else to follow.
    internal void ObserveDeviceForTest(IDeviceState keyboardSide, IDeviceState padSide)
    {
        PollInput();
        _controls.ObserveForTest(keyboardSide, padSide);
    }

    // One event through this seat's own rumble. A suite reaches the gate the shipped event sites
    // share without staging a shot landing, a launch or a contact.
    internal void RumbleForTest(RumbleEvent ev) => _rumble.Play(ev);

    // A / gamepad left-stick click, the auto-land button, read live by
    // LandingApproachRuntime.Tick() so a press lands in the same frame it happens. Kept beside the
    // other button reads rather than hoisted for SA1202's sake, the same trade made elsewhere here.
    internal bool AutoLandPressed()
    {
        if (RemoteOwned)
            return AutoLand || RemoteAutoLand;
        PollInput();    // read from outside this node's own tick, so it resolves its own frame
        return AutoLand || ReadLatched(InputAction.AutoLand);
    }

    // The selector readings for the suite that drives the shipped keys and the pad's tap/hold
    // button against a real seat. A headless run holds nothing down, so the suite supplies the
    // tick's two device sides and the production reads answer them.
    internal FireInputs SelectorInputsForTest() => _controls.Selectors(CommandsHeld);

    // The other discrete buttons' readings, for the suite that holds a stick button on each row: the
    // flyby view's and the throttle's. The targeting rows answer on TargetInput itself.
    internal bool FlybyDownForTest() => FlybyDown();

    internal float? RequestedThrottleForTest() => _controls.RequestedThrottle();
#pragma warning restore SA1202

    // This frame's pilot-HUD feed. The pipper's inputs are resolved HERE and only where there is a
    // reticle to draw: a muzzle midpoint reads one world transform per barrel, which every aircraft
    // drawing no reticle would otherwise pay every rendered frame.
    private FlightHudState BuildHudState(float wallDt, float simDt, bool halted, float headingDeg)
    {
        GunGroup? reticleGun = null;
        Vector3 reticleOrigin = default;
        Vector3 reticleNose = default;
        Vector3 inheritedVelocity = default;
        if (_pilotHud.DrawsReticle && !Crashed && Loadout != null && _fire != null
            && SelectedGun() is { } sel)
        {
            reticleGun = sel;
            reticleOrigin = sel.MuzzleMidpoint();
            reticleNose = -GlobalTransform.Basis.Orthonormalized().Z;
            inheritedVelocity = _model.VelocityDir * _model.Speed;
        }
        return new FlightHudState
        {
            Position = _model.Position,
            HeadingDeg = headingDeg,
            SpeedMps = _model.Speed,
            Throttle = _model.Throttle,
            ThrottleCommand = _throttleSetting,
            Crashed = Crashed,
            Held = _held,
            Halted = halted,
            StallWarned = _model.IsStallWarned(),
            AvailableLoadFactor = _model.AvailableLoadFactor,
            Stalled = _model.isStalled(),
            AutoLandOffered = AutoLandOffered,
            RespawnOffered = RespawnOffered,
            WallDt = wallDt,
            SimDt = simDt,
            DamageSummary = _pilotHud.DrawsTextBlock ? Damage?.Summary() : null,
            StuntStatusLine = Stunt != null && _pilotHud.NeedsStuntStatusLine ? Stunt.StatusLine() : null,
            Loadout = Loadout,
            GunSelect = _fire?.GunSel ?? 0,
            PylonSelect = _fire?.SelectedPylon ?? 0,
            NitroInstalled = Nitro.Installed,
            NitroBoosting = Nitro.Boosting,
            NitroChargeFrac = Nitro.ChargeFraction,
            ReticleGun = reticleGun,
            ReticleOrigin = reticleOrigin,
            ReticleNose = reticleNose,
            InheritedVelocity = inheritedVelocity,
            Attitude = Attitude,
            RenderPose = _renderPose,
        };
    }

    // Pushes InPlay into the two facts the engine can only hold as state:
    // whether the airframe is drawn, and whether its body sits on the aircraft collision layer
    // (so a ray, a sweep or a hit test can find it). Everything else consults the flag. Called by
    // Respawn and by _Ready, the two points where the pieces that
    // carry the state come (back) into existence.
    private void ApplyPresence()
    {
        // ⚠ Hide the pivot, never the model root: that root is the airframe's own archive node and
        // its visibility is the ACTIVE bit a hookup definition reads.
        // Decode: docs/formats/anim-definitions/cutscenes.md.
        if (ShakePivot != null)
            ShakePivot.Visible = InPlay;
        // The crash paths hide the airframe itself, which is a death state rather than presence;
        // coming back into play is what undoes it.
        if (PlaneModel != null && InPlay)
            PlaneModel.Visible = true;
        // A race keeps every body off the layer for the whole session. That one rule stops a ram from
        // either side of the pair, and the contact resolver never learns of it.
        Body?.SetHittable(Shootable);
    }

    // The selected firable gun group, the one the trigger fires. Null with no fire control, no
    // group at the selected index, or no muzzle on it. The pipper, the bracket gate and the AI
    // gunner all read this one answer.
    private GunGroup? SelectedGun()
    {
        if (_fire == null || _fire.GunSel < 0 || _fire.GunSel >= _firableGuns.Length)
        {
            return null;
        }
        var g = _firableGuns[_fire.GunSel];
        return g.Muzzles.Count > 0 ? g : null;
    }

    // The ordnance the hardpoint selector points at, or null with no fit, no fire control or no
    // pylon. What the Non-Aircraft cycle's torpedo gate reads (TargetPool.Rebuild), on every
    // per-frame rebuild. Switching off the torpedo therefore drops the zeppelin parts from that
    // cycle on the next pass. The re-resolve moves a selected part to the head rather than holding
    // it.
    // The gun selector can never open the gate: no gun in this install authors LOCK_ON.
    private WeaponDef? SelectedOrdnance()
    {
        if (Loadout is not { Hardpoints.Count: > 0 } fit || _fire == null)
        {
            return null;
        }

        int pylon = _fire.SelectedPylon;
        return pylon >= 0 && pylon < fit.Hardpoints.Count ? fit.Hardpoints[pylon].Weapon : null;
    }

    // One gun round's launch direction: the per-muzzle aim assist through
    // AimAssist.FireDirection, which restamps this barrel's slot so the forget timer
    // runs from the last SHOT. ⚠ Gated on IsHumanPiloted, not pane 1, every CSVM
    // pane is a human pilot, so every pane is assisted. An AI plane's round leaves along the
    // gunner's lead instead; a gunner-less AI and a barrel with no slot fall back to the muzzle
    // axis.
    private Vector3 AssistedGunDirection(WeaponDef weapon, int gi, int mi, Node3D muzzle,
        Basis planeBasis, Vector3 inheritVel, double now)
    {
        var muzzleXf = muzzle.GlobalTransform;
        if (!IsHumanPiloted)
        {
            return Pilot?.Gunner is { WantsFire: true } gunner
                ? gunner.ShotDirection(muzzleXf.Origin)
                : -muzzleXf.Basis.Z.Normalized();
        }
        var slots = gi >= 0 && gi < _aimSlots.Length ? _aimSlots[gi] : null;
        if (slots == null || mi < 0 || mi >= slots.Length)
        {
            return -muzzleXf.Basis.Z.Normalized();
        }
        float range = weapon.Range ?? 0f;
        var scan = new AimScan
        {
            MuzzlePosition = muzzleXf.Origin,
            ShooterVelocity = inheritVel,
            // Alignment is measured against the PLANE's nose, not this muzzle's axis, the engine
            // scores every candidate against the airframe's own forward row.
            Forward = -planeBasis.Z,
            Team = Team,
            Speed = weapon.Velocity ?? ProjectilePool.DefaultVelocity,
            RangeSquared = range * range,
            ConeCos = AimAssist.WeaponConeCos(weapon),
            DistFactor = _model.Stats.StickyBulletDistFactor,
            Self = this,
        };
        var dir = AimAssist.FireDirection(ref slots[mi], scan, _aimCandidates, planeBasis, now,
            _model.Stats.StickyBulletInaccuracy, _aimRng, out var found, LeadingAimAssist);
        if (found.Found && !_aimLoggedFirst)
        {
            _aimLoggedFirst = true; // verification breadcrumb: the assist found something, once
            Log.Info("weapons", $"gun aim assist: P{PlayerIndex + 1} snapped onto {found.Kind} (score {found.Score:0.000}, {found.TimeOfFlight * (weapon.Velocity ?? ProjectilePool.DefaultVelocity):0} m out)");
        }
        return dir;
    }

    // Performs one FireControl.Step's decisions against the engine: spawns
    // the commanded rounds from their live muzzle nodes (with the plane's inherited velocity),
    // launches the commanded rocket, mirrors the loop-sound state onto FlightAudio
    // (started every wanted frame, StartGunLoop only rebuilds when the name changes, which is how
    // a mid-burst group switch swaps the loop), and sounds the dry cues. The first-round-per-group
    // and first-launches breadcrumbs log here, print throttles, not fire-control state.
    private void ApplyFireOutcome(FireOutcome outcome)
    {
        var inheritVel = _model.VelocityDir * _model.Speed;
        // Built ONCE for this tick's rounds, not per barrel: the same four lists feed every muzzle.
        if (outcome.GunShots.Count > 0 && Projectiles != null)
        {
            _aimCandidates.Clear();
            // A racer's rounds reach no aircraft, so its assist must not bend them toward one.
            if (!Racing)
                Projectiles.CollectAircraft(_aimCandidates);
            SurfaceVehicles?.CollectVehicles(_aimCandidates);
            Projectiles.CollectTurrets(_aimCandidates);
            Projectiles.CollectFusedOrdnance(_aimCandidates);
            if (Destructibles != null)
            {
                _aimCandidates.AddStructures(Destructibles);
            }
            if (!_aimListsLogged)
            {
                _aimListsLogged = true; // verification breadcrumb: WHICH lists this build actually feeds
                // The nearest structure's range comes with the count on purpose: a registry whose
                // anchors carried no world transform would report its full count and sit at the
                // world origin, i.e. be silently untargetable, and the count alone would not show it.
                float nearest = float.MaxValue;
                foreach (var s in _aimCandidates.Structures)
                {
                    nearest = Mathf.Min(nearest, s.Position.DistanceTo(_model.Position));
                }
                string nearestPart = _aimCandidates.Structures.Count > 0
                    ? Log.Format($", nearest structure {nearest:0} m")
                    : string.Empty;
                Log.Info("weapons", $"gun aim assist: candidates vehicles={_aimCandidates.Vehicles.Count} turrets={_aimCandidates.Turrets.Count} structures={_aimCandidates.Structures.Count} ordnance={_aimCandidates.Ordnance.Count}{nearestPart}");
            }
        }
        var planeBasis = GlobalTransform.Basis.Orthonormalized();
        double aimNow = GameClock.Current?.Time ?? 0.0;
        foreach ((int gi, int mi) in outcome.GunShots)
        {
            var g = _firableGuns[gi];
            var muzzle = g.Muzzles[mi];
            var aimDir = AssistedGunDirection(g.Weapon, gi, mi, muzzle, planeBasis, inheritVel, aimNow);
            Projectiles!.Spawn(g.Weapon, muzzle.GlobalTransform, inheritVel, PlayerIndex, muzzle, aimDir, Team);
            // The assisted direction, not the barrel's. Every other machine spawns the round this
            // machine decided on rather than re-running a scan against its own world.
            WeaponFired?.Invoke(g.Weapon, muzzle.GlobalPosition, aimDir);
            // One of three effects by calibre, each restarted per round. The original's loop is
            // infinite and its own timer stops it 0.3 s after the last shot.
            if (IsHumanPiloted)
            {
                // The firing buzz is the player's alone. The original's AI twin of it sits inside
                // the player branch (0x004b6e13), so it never plays.
                Shake?.FireBullet(g.Weapon.Caliber ?? 0f);
                _rumble.Play(PadRumble.GunFire(g.Weapon.Caliber ?? 0f));
            }
            if (!_gunLoggedFirst[gi])
            {
                _gunLoggedFirst[gi] = true;   // verification breadcrumb: which groups actually fire
                string muzzles = string.Join(", ", g.Muzzles.Select(m => $"{AnimRuntime.NameOf(m)} {PlaneFramed(m.GlobalPosition)}"));
                Log.Info("weapons", $"gun group {gi + 1} ({g.Mount}, {g.Weapon.Caliber ?? 0}-cal {g.Weapon.Id}) firing on {Name} from {muzzles}");
            }
        }
        if (outcome.RocketPylon >= 0)
        {
            var hp = Loadout!.Hardpoints[outcome.RocketPylon];
            var rocketAim = OrdnanceLaunchDir(IsHumanPiloted, planeBasis, hp.Weapon.Rear,
                !IsHumanPiloted && Pilot?.Rocketeer is { } launcher ? launcher.LaunchDirWorld : null);
            // The round's target, the second half of `ProjectilePool.SteeringStepRuns`'s gate: a
            // human's own selection, an AI's gunner quarry. A LOCK_ON round holding none never
            // sheds its inherited launch velocity.
            object? launchTarget = IsHumanPiloted ? Targeting?.Current?.Source : Pilot?.Gunner?.Target;
            // A SMOKE_SCREEN weapon spawns no round: the original's launch branch builds a world
            // object carrying the weapon's TIME instead, and skips the spawn that would have
            // played the FIRE row's sound and animation. Ammo and the fire clock are already spent.
            if (hp.Weapon.SmokeScreenTime is { } screenTime)
            {
                SmokeScreens?.Lay(this, screenTime);
            }
            else
            {
                Projectiles!.Spawn(hp.Weapon, hp.Pylon.GlobalTransform, inheritVel, PlayerIndex, hp.Pylon,
                    rocketAim, Team, launchTarget);
            }
            // Sent for a smoke launch too, so every other machine lays the screen behind its copy.
            // A missing aim vector takes the spawn's own fallback, so another machine's round
            // leaves down the direction this one gave it.
            WeaponFired?.Invoke(hp.Weapon, hp.Pylon.GlobalPosition,
                rocketAim ?? -hp.Pylon.GlobalTransform.Basis.Z.Normalized());
            // After the spawn branch, so a SMOKE_SCREEN launch rumbles too. The cue hangs on the
            // pylon firing, where the original hangs it, not on a round appearing.
            if (IsHumanPiloted)
                _rumble.Play(PadRumble.Launch(hp.Weapon.Torpedo, hp.Weapon.Rear));
            if (_rocketsLaunched < 12)
            {
                _rocketsLaunched++;
                Log.Info("weapons", $"rocket: {Name} launched {hp.Weapon.Id} ({hp.Weapon.Name}) from pylon{hp.Index} {PlaneFramed(hp.Pylon.GlobalPosition)}, {(InfiniteAmmo ? "∞" : hp.Ammo.ToString(CultureInfo.InvariantCulture))} left on that pylon");
            }
        }
        // Exactly one of the two is built per rig, so both lines run and the null one no-ops: a pilot
        // hears their own guns flat, and every other aircraft's come from where it is.
        if (outcome.GunLoopWanted)
        {
            _gunLoopOn = true;
            Audio?.StartGunLoop(outcome.GunLoopSound);
            WeaponAudio?.StartGunLoop(outcome.GunLoopSound);
        }
        else
        {
            StopGunLoop();
        }
        if (outcome.GunDryCue)
        {
            Audio?.PlayEmptyClip();
            WeaponAudio?.PlayEmptyClip();
        }
        if (outcome.RocketDryCue)
        {
            Audio?.PlayEmptyClip();
            WeaponAudio?.PlayEmptyClip();
            Log.Info("weapons", $"rocket: {Name} dry pull, all pylons empty, empty-clip cue");
        }
    }

    // A launch point in the airframe's own frame, the one rig.json and --dump-markers use.
    private string PlaneFramed(Vector3 world)
    {
        var p = PlaneModel?.ToLocal(world) ?? ToLocal(world);
        return Log.Format($"({p.X:0.00},{p.Y:0.00},{p.Z:0.00})");
    }

    // Every slot back to its full load, the fire clocks and dry warnings reset, the gun loop off.
    // ⚠ Never clear Projectiles here: it is the session's one shared pool, every pilot's rounds.
    private void RestockWeapons()
    {
        if (Loadout == null)
        {
            return;
        }
        // The loadout-wide top-up covers the inert turret groups too, and runs even before _Ready
        // has built the state machine (Setup's pre-tree Respawn). FireControl.Refill re-tops its
        // own slots with the same values and resets the machine (clocks, cursors, dry warnings).
        foreach (var g in Loadout.Guns)
        {
            g.Ammo = g.Capacity;
        }
        foreach (var h in Loadout.Hardpoints)
        {
            h.Ammo = h.Capacity;
        }
        _fire?.Refill();
        StopGunLoop();
    }

    private void StopGunLoop()
    {
        if (!_gunLoopOn)
            return;
        _gunLoopOn = false;
        Audio?.StopGunLoop();
        WeaponAudio?.StopGunLoop();
    }

    // One spend through the ledger, the core every hit shares. A struck zone plays its stage and
    // blinks its dial; the hull's stages run always, even for a zone-less spend.
    // Answers the zone Apply settled on, which may be a redirect (docs/org/vehicleDamage.md).
    private PlaneDamage.PartState? SpendDamage(string zone, float healthDamage, float armorDamage)
    {
        var state = Damage!.Apply(zone, healthDamage, armorDamage);
        if (state != null)
        {
            Visuals?.OnPartDamage(state.Def.Name, state.HealthFraction);
            _pilotHud.OnPartDamage(state.Def.Name); // damage dial: hit zone blinks 5 s
        }

        Visuals?.OnHullDamage(Damage.SummaryHealthFraction);
        return state;
    }

    // Ground blow's probe (docs/org/flightModel.md "Ground blow"): a ray along the nose
    // whose nearest hit FlightModel turns into a control-response bias.
    // ⚠ The mask is CollisionLayers.World, the decoded emitter rule, do not add an
    // aircraft mask. ⚠ Skipped while the AI pilot is stunned; do not lift either gate.
    private void ProbeGroundBlow(ref FlightInput input)
    {
        float elev = _model.Stats.GroundBlowElev;
        if (elev <= 0f)
            return;
        if (!IsHumanPiloted && (!_model.UsesAiForcePath || Pilot?.IsStunned == true))
            return;
        var from = _model.Position;
        if (!World.Ray(from, from - _model.Attitude.Z * elev, CollisionLayers.World, null, out var report))
            return;
        input.GroundBlowNormal = report.Normal;
        input.GroundBlowDistM = from.DistanceTo(report.Position);
        if (!_groundBlowLoggedFirst && _model.Attitude.Z.Dot(input.GroundBlowNormal) > 0f)
        {
            _groundBlowLoggedFirst = true;   // verification breadcrumb: the probe reaches real geometry
            // The facing test comes with it: a hit that fails it is inert and must not read as "working".
            string what = report.Collider is { } body
                ? $"{body.GetParent()?.Name}/{body.Name}" : "?";
            Log.Info("flight", $"ground blow: first repelling hit on {what} at {input.GroundBlowDistM:0} m of {elev:0} (facing {_model.Attitude.Z.Dot(input.GroundBlowNormal):0.00})");
        }
    }

    // Squared HORIZONTAL range to the nearest human pilot, the quantity the flight model's
    // far-field branch is selected on. The original measures Δx² + Δz² against its single player;
    // this reads every human, so flight targets always use the nearest human pilot.
    // ⚠ No seam bound means no human is known, and 0 keeps the aircraft near-field.
    private float NearestHumanDistSqM()
    {
        if (HumanPositions?.Invoke() is not { Count: > 0 } humans)
            return 0f;
        var here = _model.Position;
        float best = float.MaxValue;
        for (int i = 0; i < humans.Count; i++)
        {
            float dx = humans[i].X - here.X;
            float dz = humans[i].Z - here.Z;
            float d = (dx * dx) + (dz * dz);
            if (d < best)
                best = d;
        }

        return best;
    }

    // Vertical clearance over static world collision only. Unlike AircraftContactSweep.HitWorld,
    // another aircraft below the camera is not ground for speed_cue's NODE_NEAR_GROUND gate.
    private float HeightAboveWorldGround(Vector3 from)
    {
        var to = from + Vector3.Down * 1000f;
        return World.Ray(from, to, CollisionLayers.World, null, out var report)
            ? from.Y - report.Position.Y
            : float.MaxValue;
    }

    // The shape of the pane this pilot actually sees. A splitscreen pane spreads the speed cue by
    // its own width, not the whole window's. A camera out of tree, or one whose viewport
    // has no height yet, reads the authored 4:3, which spreads nothing.
    private float ViewportAspect(Camera3D camera)
    {
        var size = camera.GetViewport()?.GetVisibleRect().Size ?? Vector2.Zero;
        return size.Y > 0f ? size.X / size.Y : SpeedCue.AuthoredAspect;
    }

    // The explosion boom the chosen crash def authors, which FlightAudio
    // plays because the crash runtime renders effects and never sound: `player_crash_dirt`
    // Sounds `snd_exp_ground_a` itself, `player_crash_water`'s `snd_exp_water_a`
    // sits one level down in the `plane_big_splash` it calls, and the fallback
    // `player_crash_default` Sounds only `plane_destroy_sg`, already played by
    // FlightAudio.OnCrash, so it layers no surface boom at all.
    private void PlayCrashBoom(string? crashDef)
    {
        switch (crashDef)
        {
            // The AI family authors the same surface booms (ai_crash_dirt Sounds snd_exp_ground_a
            // itself; ai_crash_water's snd_exp_water_a rides the plane_big_splash it calls), so
            // both prefixes take the same arm.
            case EffectCatalogue.CrashDefPrefix + "water":
            case EffectCatalogue.AiCrashDefPrefix + "water":
                Audio?.OnWaterExplosion();
                break;
            case EffectCatalogue.CrashDefPrefix + "dirt":
            case EffectCatalogue.AiCrashDefPrefix + "dirt":
                Audio?.OnGroundExplosion();
                break;
        }
    }

    /// <summary>The DEATH event: whole-vehicle health has reached zero. Starts the airframe's own
    /// <see cref="DestroyDef"/> and leaves the wreck VISIBLE, the surface-indexed
    /// <see cref="CrashDefs"/> family belongs to the wreck's ground contact, and playing it here is
    /// what deleted the fall, the burning wreck and the parachute (org/vehicleDamage.md).</summary>
    private void Destroy(Vector3 at, string hitName, string part, int? killer, WeaponDef? weapon = null)
    {
        // The transition decides; everything below performs what it reported.
        var death = _lifecycle.Destroy(CrashRuntime != null ? DestroyDef : null, killer);
        if (!death.Occurred)
            return;
        Body?.SetHittable(false);       // a dead plane soaks no rounds and blocks no sweep
        if (death.EndFlightSystems)
            EndFlightSystems();
        string? destroyDef = death.DestroyDef;
        if (destroyDef != null)
        {
            // The dead hull flies itself from here; the def's own Callback 15 stops it, at 3.0 s on
            // the ten AI airframes and at once on `player`. ⚠ Wire all three seams before Play, or
            // the untimed player def raises them into nothing (docs/org/vehicleDamage.md).
            CrashRuntime!.WreckVelocity = () => _model.VelocityDir * _model.Speed;
            CrashRuntime.StopWreckFlying = StopWreckFlying;
            // Code 15's other half: the stages the hull was wearing end with it. Both AI stage anims
            // are LOOP -1 with NO authored exit, so nothing else can reach them and a survivor emits
            // forever at the node the wreck left behind.
            CrashRuntime.StopDamageStages = () => Visuals?.DamageEffectStop?.Invoke();
            // Code 3, the first event of either destroy arm: the pilot loses the view they chose.
            // Bound on every rig and raised by none but the human def, so the aeroplane whose
            // camera this is is always the one dying.
            CrashRuntime.ResetPilotView = () => _cam?.ResetToChase();
            // The airburst, the pilot's chute and (on the eleven airframe defs) the wreck's own
            // launch: this plane's parts detaching, not a world destructible's.
            using (PerfSample.Scope(PerfSite.PartDetach))
            {
                CrashRuntime.Play(destroyDef, CrashAnchor, applyReset: false);
            }
        }
        else if (PlaneModel != null)
        {
            // No destroy def bound: nothing authored can end this airframe, so hide it outright
            // rather than leave a pristine hull hanging in the air.
            PlaneModel.Visible = false;
        }
        if (death.CutCamera)
            CutToDeathView();
        Log.Info("flight",
            $"DESTROYED by {hitName} ({part}) def={destroyDef ?? "-"} wreck={(death.WreckFalling ? "falling (flight model)" : "handed over on the kill frame")} lands={(DestroyDefFliesWreck ? "anim (bounce sequence)" : "ground-impact def")} pos=({_model.Position.X:0},{_model.Position.Y:0},{_model.Position.Z:0}) spd={_model.Speed:0} m/s");
        if (death.Downed)
            ReportDown(death.Killer, destroyed: true, weapon);
    }

    // ⚠ Roll every down, a person's too, so the stream's draw order does not hang on who flies.
    private void ReportDown(int? killer, bool destroyed, WeaponDef? weapon = null)
    {
        KillingWeapon = weapon;
        BailedOut = AircraftLifecycle.Bails(IsHumanPiloted, destroyed, Rng.Stream(Rng.Bail).Randf(), BailChance);
        Downed?.Invoke(PlayerIndex, killer);
    }

    // The destroy def takes the hull over, and no frame draws it after this. The node goes back
    // on its simulation pose, which is where the anim carries the wreck on from.
    private void StopWreckFlying()
    {
        _lifecycle.StopWreckFall();
        _renderPose = _simCurr;
        GlobalTransform = _simCurr;
    }

    // Everything an aircraft stops doing the moment it is out of the fight, whether it died in the
    // air or struck the world. Runs exactly once per death: the gun loop would otherwise keep
    // playing under the wreck, since nothing else calls StopGunLoop while the plane is crashed.
    private void EndFlightSystems()
    {
        StopGunLoop();
        Audio?.StopNitroLoop();
        Audio?.OnCrash();
        // An AI aircraft's loops end here and stay ended: the animation's own authored sound
        // events are what is audible from now on, and no wreck respawns to restart them.
        StopPositionalLoops();
        // The engine wind-down cue layers over the explosion, replacing the loops' abrupt cut with
        // snd_propstop.
        Audio?.OnEngineStop();
        // ⚠ Keep the visual wind-down beside the cue. They are two halves of one event, and a
        // caller raising one alone would spin a dead aeroplane's propeller over snd_propstop. The
        // original's death routine runs it here too (docs/org/ordnanceTypes.md).
        Propellers.Stop(PlaneModel, _rigOnDemand);
        // No plume survives a dead engine.
        ExhaustSmoke?.Reset();
        SpeedCue?.Reset();
        WindStreaks?.Reset();
    }

    // Every world-positioned loop this aircraft owns, stopped now. A downed or inert host takes no
    // further tick, so a turret's unexpired lease or a held gun loop would sound until the session ends.
    // The next live tick restarts whatever is still wanted.
    private void StopPositionalLoops()
    {
        foreach (var turret in Turrets)
            turret.Voice?.Stop();
        EngineAudio?.Stop();
        WeaponAudio?.Stop();
    }

    // The authored crash camera: hard-cut to the static elevated vantage and hide the HUD, both
    // straight off the original's crash footage. Written once, and _Process writes nothing to the
    // camera while crashed, so the pose holds until respawn.
    private void CutToCrashView(Vector3 at)
    {
        if (!CameraOwned)
            _cam?.CrashView(at, _model.VelocityDir, World, Body?.ExcludeSelf);
        HideHudForStaticCamera();
    }

    // The DEATH camera, the destruction's own framing rather than the ground impact's: a spot
    // chosen once out of the death_* fields and held while the wreck falls past it. Unlike the
    // crash cut this one is stepped every frame, because it re-aims at a moving wreck.
    private void CutToDeathView()
    {
        if (CameraOwned || _cam == null)
            return;
        _deathCamera = true;
        _cam.EnterDeathView();
        StepDeathView();
        HideHudForStaticCamera();
    }

    // One stepped frame of the death camera, off the drawn pose so it tracks the wreck exactly the
    // way every other per-frame camera write does.
    private void StepDeathView()
    {
        _cam?.DeathView(_renderPose, _model.Speed, World, Body?.ExcludeSelf);
        _cam?.LogView(CameraView.Death, _model.Position, _model.Attitude);
    }

    // What every static camera owes the screen: no HUD (the original's crash and death footage
    // shows none) and no first-person dressing, since all of them are outside vantages.
    private void HideHudForStaticCamera()
    {
        _staticCamera = true;
        ApplyHudCanvas();
        LeaveFirstPerson();
    }

    // The HUD layer's one rule: down under a static camera, but for a spectator's view. That
    // stays up over a wreck and over a held aeroplane's crash alike.
    private void ApplyHudCanvas()
    {
        if (_hudCanvas != null)
            _hudCanvas.Visible = !_staticCamera || _pilotHud.SpectatorView;
    }

    // The crash camera is an external vantage, so the first-person hiding comes off with the cut.
    // ⚠ Not something _Process can do for us: it writes nothing to the camera while crashed, so
    // the last flying frame's state would stand for the whole crash. The interior lives OUTSIDE
    // PlaneModel under the overlay pass, which is why hiding the airframe does not take it with it.
    private void LeaveFirstPerson() => Dressing.Leave(_cam?.ViewMode ?? PilotViewMode.Chase);

    // The dead hull flying itself, on the same model it flew alive: the original gates nothing in
    // the integrator on death (docs/org/flightModel.md, "A destroyed hull flies the same model").
    // ⚠ The commands FREEZE rather than neutralise: death stops the AI think, so nothing writes the
    // command vector and the integrator reads its last value. A default input here would be ours.
    // Runs until Callback 15 takes the hull over, so a wreck reaching the ground first still gets
    // its crash def, as the original's does.
    private void StepWreckFall(float dt)
    {
        if (!WreckFalling)
            return;
        var prev = _model.Position;
        // The stick freezes, the range does not: the original re-tests the far-field boundary every
        // step regardless of what is flying the aircraft, so a wreck drifting past it switches too.
        var falling = _lastInput;
        falling.NearestHumanDistSqM = NearestHumanDistSqM();
        _model.Step(falling, dt);
        if (_model.Position.Y < UnderMapY)
        {
            _lifecycle.StopWreckFall();   // lost under the map; nothing left to strike
            return;
        }
        if (_contactSweep.HitWorld(prev, _model.Position, Body?.ExcludeSelf, out var impact, out var hitName, out var hitBody))
        {
            Crash(impact, hitName, "center", hitBody);
            return;
        }
        _simPrev = _simCurr;
        _simCurr = _renderPose = new Transform3D(_model.Attitude, _model.Position);
        GlobalTransform = _simCurr;
    }

    // One step of a start count. The aircraft is placed on the walk, and no input is read. Nothing
    // is flown, swept or fired, so a walk through structure resolves no contact. On the GO step the
    // walk answers the spawn pose itself. ⚠ Keep the input read out; held controls act after GO.
    private void StepStartCount(StartCountCue cue, float dt)
    {
        _simPrev = _simCurr;
        PlaceOnStartWalk();
        _cam?.UpdateDynamics(dt, _model.Speed);
        if (cue != StartCountCue.None)
            Audio?.OnStartCount(cue);
    }

    // The crash cam's auto-respawn timer, one tick, handed to the run control as _autoRespawnDue.
    private bool AutoRespawnDue(float dt) => _lifecycle.TickAutoRespawn(dt, _holdSegments != null, FirePressed);

    // The stunt run control's answer, performed: a hold reruns, a tap returns. True when it acted.
    private bool Perform(StuntRunCall call)
    {
        if (call == StuntRunCall.Rerun)
            Rerun();
        else if (call == StuntRunCall.Return)
            ReturnToLastZone();
        return call != StuntRunCall.None;
    }

    // The count's walk written onto the flight model: the reset a respawn makes, at the spawn speed
    // and the lever the respawn set. The GO step so leaves exactly the state a respawn leaves.
    private void PlaceOnStartWalk()
    {
        var (pos, attitude) = _run.WalkPose(_spawnPos, _spawnAttitude, _spawnSpeed);
        _model.Reset(pos, attitude, _spawnSpeed, _throttle);
        _lastInput = default;
        _simCurr = _renderPose = new Transform3D(_model.Attitude, _model.Position);
        GlobalTransform = _simCurr;
    }

    // The whole of a remote airframe's motion: this step's answer from the received history,
    // written onto the flight model in place of an integration. The sender's own lever and stick
    // come with it, for the gauges, the propeller and the control-surface animator.
    // ⚠ A starved buffer writes nothing at all. Holding the last pose is the honest answer; an
    // unwritten sample would otherwise snap the aeroplane to an origin nobody sent.
    private void StepRemotePose(float dt)
    {
        if (RemotePoses is not { } received)
            return;
        _lifecycle.TickTimers(dt);
        if (!received.TrySample(out var pose))
            return;
        SetLever(pose.Throttle);
        _model.Reset(pose.Position, new Basis(pose.Attitude), pose.Velocity.Length(), pose.Throttle);
        // After the reset, which rebuilds the direction from the attitude. A sideslipping
        // aeroplane is not flying where its nose points, and the owner already measured that.
        _model.SetVelocity(pose.Velocity);
        _model.Boosting = pose.Nitro;
        Headlight.On = pose.Headlight;
        _lastInput = new FlightInput
        {
            Roll = pose.Aileron,
            Pitch = pose.Elevator,
            Yaw = pose.Rudder,
            Throttle = pose.Throttle,
            Boost = pose.Nitro,
        };
    }

    /// <summary>The GROUND-IMPACT event: a live aircraft flown into the world, or a
    /// <see cref="Destroy"/>ed wreck reaching it. Plays the surface-indexed
    /// <see cref="CrashDefs"/> slot, which is where that family belongs.</summary>
    private void Crash(Vector3 impact, string hitName, string part, Node? hitBody, int? killer = null)
    {
        // A ground contact can be the first thing that ever happens to an aeroplane, so the rig is
        // forced here too rather than only on the damage intakes.
        EnsureCrashRig();
        // The original's selection: index by the struck material's surface id, falling back to
        // slot 0 (player_crash_default) for most of the ground (id 0 is ~98% of every chapter).
        int? surfaceId = SurfaceIdOf(hitBody);
        // The transition decides, including the guard and which of the four effects below are due;
        // everything after this line performs what it reported.
        var landing = _lifecycle.Crash(surfaceId, killer);
        if (!landing.Occurred)
            return;
        // The original has no crash effect of its own. A ground impact runs the same contact effect
        // every other contact does, and a fatal one is always past its heavy edge.
        if (IsHumanPiloted)
            _rumble.Play(RumbleEvent.ContactHeavy);
        string? crashDef = landing.CrashDef;
        if (PlaneModel != null)
            PlaneModel.Visible = false; // the airframe is gone; HUD prompts for respawn
        Body?.SetHittable(false);       // a crashed plane soaks no rounds and blocks no sweep
        if (landing.EndFlightSystems)
            EndFlightSystems();
        PlayCrashBoom(crashDef);
        if (CrashRuntime != null && crashDef != null)
        {
            // Plays the compiled def; see this module's entry in docs/architecture.md.
            // ⚠ Never seed an inherited velocity here: the `player_crash_*` defs this path plays
            // inherit none in the original, and only a `Callback 16` can arm one anyway.
            using (PerfSample.Scope(PerfSite.PartDetach))
            {
                CrashRuntime.Play(crashDef, CrashAnchor, applyReset: false);
            }
        }
        // ⚠ Not on a wreck landing: the cut and the report both belong to the kill, seconds
        // earlier, and re-cutting here would swing the camera off the fall it was framing.
        if (landing.CutCamera)
            CutToCrashView(impact);
        string surface = surfaceId is { } sid
            ? $"{sid}/{SurfaceRegistry.NameForId(sid) ?? "?"}"
            : "none";
        // A mid-air's ASPECT (diagnostic): which AI rule should have prevented it depends entirely
        // on whether the two met head-on, overtaking or side-on, and no crash line carries that.
        if (hitBody is AircraftBody struckAir)
        {
            var mine = _model.VelocityDir;
            var theirs = struckAir.Rig.WorldVelocity;
            var los = struckAir.Rig.WorldPosition - _model.Position;
            Log.Info("flight",
                $"midair aspect: into {hitName}, tracks {AngleBetweenDeg(mine, theirs):0}° apart (0 = same heading, 180 = head-on), line of sight {AngleBetweenDeg(mine, los):0}° off own track, spd mine={_model.Speed:0} theirs={theirs.Length():0} m/s");
        }
        Log.Info("flight",
            $"CRASH into {hitName} ({part}) surface={surface} def={crashDef ?? "-"} wreck={landing.WreckLanding} impact=({impact.X:0},{impact.Y:0},{impact.Z:0}) pos=({_model.Position.X:0},{_model.Position.Y:0},{_model.Position.Z:0}) spd={_model.Speed:0} m/s, waiting for respawn");
        if (landing.Downed)
            ReportDown(landing.Killer, destroyed: false);
        // After the death report, so the crash notice reads above the kill line that death posted.
        // That is the order the original's two routines run in.
        GroundImpact?.Invoke(this);
    }

    // Resolves this seat's named actions, at most once per rendered frame (SeatControls.Poll).
    // Whichever read asks first pays for it, which is why there is no fixed call site.
    // ⚠ The order layer is off while crashed, where held Y is the respawn and nothing else.
    private void PollInput()
    {
        _controls.OrderLayer = FlightOrdered != null && !Crashed;
        _controls.Poll(IsHumanPiloted, KeyboardFlies);
    }

#pragma warning disable SA1202 // kept beside the poll that calls it, which suites bypass to give an order
    /// <summary>The captain gives <paramref name="order"/>: its d-pad shows it, then
    /// <see cref="FlightOrdered"/> takes it.</summary>
    internal void GiveFlightOrder(FlightOrder order)
    {
        _pilotHud.AttachOrderPad()?.Pad.Give(order);
        FlightOrdered?.Invoke(order);
    }

    /// <summary>Whether the seat holds <paramref name="action"/> now, read raw through a crash and the
    /// director's hold. A career relaunch list reads a downed captain so, edge-detecting it.</summary>
    internal bool HoldsThroughHold(InputAction action)
    {
        PollInput();
        return _controls.Seat.Held(action);
    }
#pragma warning restore SA1202

    // The four flight orders' edges and the d-pad held up by the order layer, beside the chat keys.
    // Read only on a seat a career sortie takes orders from, never crashed, over a halt or in an
    // ending's hold. The edges still track there.
    private void PollFlightOrders(bool halted, float dt)
    {
        if (FlightOrdered == null)
            return;
        bool live = !Crashed && InPlay && !halted && !Pause.SheetOverFlight && !Pause.Silenced && !CommandsHeld;
        _pilotHud.AttachOrderPad()?.Pad.Advance(dt, live && _controls.OrderLayer && _controls.PadHalf.Held(InputAction.Respawn), _controls.PadHalf.Held);
        if (_controls.OrderPressed(live) is { } order)
            GiveFlightOrder(order);
    }

    // Every control prompt this pane draws, over the bindings of the side the seat is reading. Run
    // at construction and again on each handover, rather than per frame: the wording is a string
    // build over the message table, and it only moves when a binding or the side does.
    private void ComposeControlPrompts()
    {
        var side = _controls.Profile.Device.Side;
        bool onStick = _controls.Profile.Device.OnStick;
        _pilotHud.AutoLandPrompt = FlightHud.ComposeAutoLandPrompt(
            _strings, FlightKeymap.Bindings(InputAction.AutoLand), UseKeyboard, side, onStick);
        _pilotHud.RespawnPrompt = FlightHud.ComposeRespawnPrompt(
            FlightKeymap.Bindings(InputAction.Respawn), UseKeyboard, side, onStick);
    }

    // The two chat commands, edge-read off the keyboard half alone: typing a line takes a keyboard,
    // so a pad-only seat opens none. While a line is open the keys read idle and no edge fires.
    private void PollChatKeys()
    {
        if (ChatAsked == null)
            return;
        bool all = _controls.KeyHalf.Held(InputAction.ChatEveryone);
        bool team = _controls.KeyHalf.Held(InputAction.ChatTeam);
        if (all && !_chatPrev.All)
            ChatAsked(false);
        else if (team && !_chatPrev.Team)
            ChatAsked(true);
        _chatPrev = (all, team);
    }

    // R and pad Y while a results board is up: the direct route to the board's Restart item, and
    // the hold harness's automatic one. Read off the rendered frame on wall time, since the board
    // halts the clock and a sim-dt timer under a halt would never fire.
    private void PollResultsShortcuts(float delta)
    {
        if (Match is { Completed: true })
        {
            if (RespawnPressed())
                RestartMatch?.Invoke();
            return;
        }
        if (Race is { Ended: true })
        {
            bool autoRematch = _holdSegments != null && PlayerIndex == 0
                && (_autoRerunIn -= delta) <= 0f;
            if (RespawnPressed() || autoRematch)
                RerunRace?.Invoke();
            return;
        }
        if (SoloBoardHolds && RespawnPressed())
            Rerun();   // the solo board takes R as a fresh run, distinct from a mid-run respawn
    }

    private bool RespawnPressed() => ReadLatched(InputAction.Respawn);

    // The graphics-mode action's edge, polled beside the pause so it works over a halted sim too.
    // ⚠ Silent under photo mode and the options leaf, whose pages own the keyboard.
    private void PollGraphicsModeToggle()
    {
        bool down = ToggleGraphicsMode != null && !Pause.Silenced
            && _controls.Seat.Held(InputAction.ToggleGraphicsMode);
        if (down && !_graphicsTogglePrev)
            ToggleGraphicsMode!();
        _graphicsTogglePrev = down;
    }

    // The headlight's switch, read beside the view cycle it shares the pad button with, then its beam.
    // Only a seat flown here switches; a remote seat's comes in its samples. Silent over a halt and
    // wherever photo mode or the options leaf own the keyboard. Answers the two cycle levels.
    private (bool CycleKey, bool CyclePad) StepHeadlight(float dt, bool halted)
    {
        var keys = _controls.KeyHalf;
        var pad = _controls.PadHalf;
        var read = Headlight.Read(keys.Held(InputAction.CycleCockpitViews), keys.Held(InputAction.Headlight),
            pad.Held(InputAction.CycleCockpitViews), pad.Held(InputAction.Headlight), dt);
        bool flips = read.Switch && IsHumanPiloted && !RemoteOwned && !halted && !Pause.SheetOverFlight && !Pause.Silenced;
        if (flips && !_headlightPrev)
        {
            Headlight.On = !Headlight.On;
            Log.Debug("flight", $"headlight P{PlayerIndex + 1} {(Headlight.On ? "on" : "off")}");
        }

        _headlightPrev = flips;
        Headlight.Show(this, PlaneModel, Headlight.On && GraphicsMode.Enhanced && !Crashed && !Destroyed);
        return (read.CycleKey, read.CyclePad);
    }

#pragma warning disable SA1202
    // One rendered frame of the headlight as a suite drives it, after the device sides are supplied.
    internal (bool CycleKey, bool CyclePad) StepHeadlightForTest(float dt) => StepHeadlight(dt, false);
#pragma warning restore SA1202

    // The HUD mode step's and layout editor's edges, polled beside the graphics switch. Silent where
    // photo mode, the options leaf or the editor own the keyboard. Every frame the pane then takes the
    // process-wide mode and layout, which an options apply, the editor or another seat may have moved.
    private void PollHudModeCycle()
    {
        bool down = CycleHudMode != null && !Pause.Silenced
            && _controls.Seat.Held(InputAction.CycleHudMode);
        if (down && !_hudModePrev)
            CycleHudMode!();
        _hudModePrev = down;
        _pilotHud.SetHudMode(Utils.HudModeSetting.Current);
        bool edit = EditHudLayout != null && !Pause.Silenced
            && _controls.Seat.Held(InputAction.EditHudLayout);
        if (edit && !_hudEditPrev)
            EditHudLayout!(this);
        _hudEditPrev = edit;
        _pilotHud.SetHudLayout(Hud.HudLayoutEditor.Active());
    }

#pragma warning disable SA1202
    // One frame's HUD mode step as a suite drives it, after HoldActionForTest has stored the press.
    // Kept beside the poll it drives rather than hoisted for SA1202's sake.
    internal void PollHudModeCycleForTest() => PollHudModeCycle();
#pragma warning restore SA1202

    // The recenter's edge, polled beside the graphics switch so it works over a halted sim too.
    // Silent where the options pages own the keyboard. Under a headset Look Forward and Look Behind
    // recenter as well, since the head turns by itself there. The right-stick click is the one
    // recenter a standard pad reaches.
    private void PollRecenterHeadset()
    {
        var seat = _controls.Seat;
        bool down = RecenterHeadset != null && !Pause.Silenced
            && (seat.Held(InputAction.RecenterHeadset)
                || (_headset != null && (seat.Held(InputAction.LookCenter) || seat.Held(InputAction.LookBack))));
        if (down && !_recenterPrev)
            RecenterHeadset!();
        _recenterPrev = down;
    }

    // One frame of the pause key, and what its edges ask of this seat. Returns the clock's halt.
    private bool PollPauseAndHalt(GameClock? clock)
    {
        // ⚠ A bot seat polls too. Held by the sheet, its pilot would go unread and the race stall.
        var frame = Pause.Poll(AllowPause, _controls.Seat.Held(InputAction.Pause), PauseState, PlayerIndex,
            clock, unmanned: RemoteOwned || !IsHumanPiloted);
        // The engine/whine/rattle loops hold their sample position through the halt; the
        // one-shots already in flight are left to play out.
        if (frame.HaltChanged)
            Audio?.SetPaused(frame.Halted);
        if (frame.BoardCleared)
            _controls.ArmReentryLatch();
        return frame.Halted;
    }

#pragma warning disable SA1202
    // One frame of the pause poll for the suite that drives the pause-to-flight boundary: a
    // headless rig renders no frame, so nothing calls _Process and the halt-clearing edge would
    // never run. Kept beside the poll it drives rather than hoisted for SA1202's sake.
    internal bool PollPauseForTest(GameClock? clock) => PollPauseAndHalt(clock);
#pragma warning restore SA1202

    // The whole seat, since nothing ships on the pad for it: a pad or stick control here is one the
    // player bound themselves.
    private bool FlybyDown() => _controls.Seat.Held(InputAction.FlybyView);

    // Internal rather than private: IFlightInputSource.cs's PilotInputSource calls this to keep
    // the body where it always lived, rather than hoisting it for SA1202's sake. The scripted hold
    // sequence's own body lives on ScriptedInputSource now, which needs no such wrapper.
#pragma warning disable SA1202
    // The AI pilot's throttle is the desired lever (+0x124); like keyboard input, its live
    // flight-model lever (+0x128) must traverse at 0.5/s. Carrier launch seeds both at 0.1,
    // then the AI may immediately request full power without erasing the visible settling ramp.
    internal FlightInput NextPilotInput(float dt)
    {
        // The mode machine's two host seams, the obstacle probe (D11 avoid crash) and the nitro
        // cull, are this node's own state. They are wired lazily, so a machine assigned after spawn
        // still gets them, and never overwrite what a test injected.
        if (Pilot!.Machine is { } machine)
        {
            // Copied each step, not at spawn, since a suite flips IsBotSeat on a flying controller.
            machine.IsBotSeat = IsBotSeat;
            if (IsInsideTree())
            {
                machine.ProbeBlocked ??= AvoidCrashBlocksLine;
                // The maneuver picker's injector cull: a nitro-flagged entry is drawable only on an
                // aircraft that can actually boost.
                machine.NitroUsable ??= () => Nitro.Installed && !_model.EngineDead;
            }
        }
        // A bot seat alone steers on its ready torpedo's lead and launches it only in reach; every
        // other AI keeps the decoded law.
        if (Pilot!.Rocketeer is { } rocketeer)
            rocketeer.IsBotSeat = IsBotSeat;
        Pilot!.TorpedoLeadSpeed = IsBotSeat && GunnerAcquisition.ReadyGasbagPylon(Loadout, Pilot.Rocketeer, InfiniteAmmo) is { } torpedo
            ? torpedo.Weapon.Velocity ?? ProjectilePool.DefaultVelocity
            : null;
        var input = Pilot!.Next(_model, dt);
        _throttleSetting = input.Throttle;
        _leverGap = _throttleSetting - _throttle;
        _throttle = Mathf.MoveToward(_throttle, _throttleSetting, ThrottleRate * dt);
        input.Throttle = _throttle;
        return input;
    }
#pragma warning restore SA1202

#pragma warning disable SA1202
    // Internal rather than private: PilotInputSource/KeyboardInputSource (IFlightInputSource.cs)
    // call this and its sibling above to keep each body exactly where it always lived among the
    // other sim-step helpers, rather than hoisting it for SA1202's sake.
    internal FlightInput ReadKeyboard(float dt)
    {
        // The live respawn, read only where the mission does not count (Rule.LiveRespawn). This
        // body runs on a flying aircraft alone, since SimStep leaves through its crashed branch.
        // That branch's own read is what brings a crashed pilot back.
        if (StuntRespawnSplits)
        {
            if (Rule.LiveRespawn && !RaceRefusesRespawn)
                Perform(_run.StepLive(RespawnPressed(), dt));
            else
                _run.StepLiveRefused(dt); // the button is not read where the pin refuses it
        }
        else
        {
            // One respawn per press, on either half. A press the pin refused is not spent, so the
            // gate below stays the pin's alone.
            bool down = _controls.PadHalf.Held(InputAction.Respawn) || _controls.KeyHalf.Held(InputAction.Respawn);
            if (!down)
            {
                _respawnPressTaken = false;
            }
            else if (Rule.LiveRespawn && !_respawnPressTaken)
            {
                _respawnPressTaken = true;
                Respawn();
            }
        }

        // The commanded lever and the three attitude axes, off this seat's devices.
        var stick = _controls.ReadStick(dt, ref _throttleSetting);

        // ⚠ Slew every tick, not only while a key is down. Stepping it inside the digit test leaves
        // a tapped setting barely moved. A dry tank skips the slew, so the lever holds rather than
        // closing; a crashed airframe still moves it (the original's crashed-flag arm).
        _leverGap = _throttleSetting - _throttle; // ahead of the fuel test, as FUN_0048e580 reads it
        if (Crashed || Fuel.Step(dt, _throttle))
            _throttle = Mathf.MoveToward(_throttle, _throttleSetting, ThrottleRate * dt);

        var mouse = MouseFlightRead();
        return Steered(
            new FlightInput
            {
                Pitch = Mathf.Clamp(stick.Pitch + mouse.Pitch, -1f, 1f),
                Roll = Mathf.Clamp(stick.Roll + mouse.Roll, -1f, 1f),
                Yaw = Mathf.Clamp(stick.Yaw + mouse.Yaw, -1f, 1f),
                Throttle = _throttle,
            },
            dt);
    }

    // The Assisted scheme's one seam: a person's seat on it flies the summed stick as a turn and a
    // climb (docs/assisted-flight.md). Every other seat's stick passes as read. Each device centres
    // to an exact zero, which is what the law's climb hold waits for.
    private FlightInput Steered(FlightInput stick, float dt) =>
        Assisted ? AssistedFlight.Steer(stick, _model, ref _assisted, dt) : stick;

    // What the mouse adds to this tick's stick. It adds nothing at all unless this seat flies with
    // the mouse and the free-look control is up. That is the original's own guard: the mouse
    // control bit of DAT_0071c2a0 set and DAT_00654120 clear. The contribution SUMS into the
    // keyboard and pad deflections rather than replacing them, as the original's arm sums into the
    // same slots. An autogyro pilot therefore still banks with the roll keys while the mouse yaws.
    internal FlightInput MouseFlightRead()
    {
        if (!MouseFlying || Look.FreeLookHeld)
            return default;
        var stick = Mouse.Stick(this);
        // The wheel is the original's third mouse axis and this port reads two, so it passes zero.
        // An aeroplane takes no yaw from the mouse and an autogyro no roll (docs/controls.md).
        // ⚠ Not under Assisted: the law wants the cursor as stick, and finds the autogyro's own yaw.
        return MouseFlight.Read(stick.X, stick.Y, 0f, (Stats?.IsAutogyro ?? false) && !Assisted);
    }

    // Whether this seat would take the mouse on this frame. For a suite that reads the decision on
    // a desktop no session is allowed to capture on.
    internal bool WantsMouseCaptureForTest(bool halted) => WantsMouseCapture(halted);

    // One frame of the capture decision. For a suite that reads what the mouse mode is left at
    // without rendering a frame for _Process to run on.
    internal void StepMouseCaptureForTest(bool halted) => StepMouseCapture(halted);

    // The seat's hold on the desktop mouse, re-decided every frame. The resume takes it again.
    private void StepMouseCapture(bool halted) =>
        Mouse.Step(WantsMouseCapture(halted), this, MouseSensitivity, WantsPointerHidden(halted));

    // Whether this seat should hide the pointer it is not holding: a cutscene or a spectator has the
    // pane and no board stands over it. Inert is not asked. Under a film the out-of-flight is what
    // took the capture away, and a watcher's pane is its spectator's, inert aircraft or not.
    private bool WantsPointerHidden(bool halted) => OwnsDesktopMouse(halted) && (InCutscene || Spectating);

    // Whether this seat should be holding the mouse. One physical mouse, so only the seat the
    // keyboard flies asks for it. A watcher's look is its SpectatorCamera's, which reads the right
    // button under the hide. A halt belongs to whichever board went up.
    private bool WantsMouseCapture(bool halted) => OwnsDesktopMouse(halted) && !Inert && !Spectating;

    // Whether this seat is the one the desktop mouse answers to on this frame, under either the
    // capture or the hide. ⚠ Add a guard here, not to one caller, or the two would disagree. Inert
    // and Spectating are the exceptions, on the capture alone, since those panes keep the hide.
    private bool OwnsDesktopMouse(bool halted) =>
        Mouse.Allowed && IsHumanPiloted && UseKeyboard && IsInsideTree()
        && !halted && !Pause.Silenced;

    // Both levers on one value, for the writers that place an aircraft rather than fly it. The
    // original's spawn and launch writers set +0x124 and +0x128 together. A stale command left
    // behind would slew a respawned lever away from where it was placed. A bound throttle lever is
    // released for the same reason; it takes over again when it moves.
    private void SetLever(float lever)
    {
        _throttle = _throttleSetting = lever;
        _controls.ReleaseLever();
    }
#pragma warning restore SA1202

    // This plane's state entering a contact, as the resolver's per-call half.
    private ContactConditions Striking() => new()
    {
        IsHumanPiloted = IsHumanPiloted,
        IsBotSeat = IsBotSeat,
        OnRail = IsBotSeat && Pilot is { RailPose: not null },
        VelocityDir = _model.VelocityDir,
        Speed = _model.Speed,
        Pose = GlobalTransform,
        Stats = Stats,
        Ledger = Damage,
        Parts = Collider?.Parts,
        ExcludeSelf = Body?.ExcludeSelf,
    };

    // The outcome's instructions, which only this side can perform: the struck aeroplane's share
    // of the pair, the pilot's impact line, and the push out of whatever the graze embedded this
    // airframe in. One value, so forgetting it is forgetting one call rather than four.
    private void PerformContact(in ContactOutcome outcome, in ContactReport contact, Node? hitBody)
    {
        // The node the report deliberately does not carry, read here for the applying alone.
        if (outcome.DamageStruckAircraft && (hitBody as AircraftBody)?.Rig is { } struckRig)
        {
            struckRig.TakeCollisionHit(outcome.ArmorDamage, outcome.HealthDamage, contact.Impact, PlayerIndex);
            // Both parties go collision-free, so neither re-resolves the overlap they are still in.
            _lifecycle.ArmCollisionGrace();
            struckRig.ArmCollisionGrace();
        }

        // The block-5 kick. A positive severity on a human pilot's own airframe is the whole gate:
        // 0x48d3aa's second guard is the fd developer switch, which no gameplay event sets.
        if (outcome.ShakeMagnitude > 0f)
            Shake?.ContactHit(outcome.ShakeMagnitude);
        if (outcome.AiShake)
            PlayAiShake(EffectCatalogue.LargeAiShakeAnim);
        // The pad takes the larger of the damage pair, the quantity the original's contact path
        // hands its own effect. The 50.5 edge picks the heavy effect over the light one.
        if (IsHumanPiloted)
            _rumble.Play(PadRumble.Contact(outcome.ArmorDamage, outcome.HealthDamage));
        if (outcome.DamageFlashText is { } flash)
            _pilotHud.Flash(flash);
        _model.Position += outcome.PushOut;
    }

    // One gun round landed on this pilot. It always counts toward the block's interval, and the
    // shield decides which of the two cues answers it: while the shield is armed the round is
    // absorbed and the pass cue rings, otherwise the ricochet does and the damage goes on to be
    // spent. The draw stream is built here rather than at Setup so a pilot nobody shoots at
    // consumes none of it. Answers whether the round was absorbed.
    private bool OnCannonHit()
    {
        _canopyRng ??= Rng.NewSystemRandom(Rng.Weapons);
        _warningShots?.RegisterHit();
        // ⚠ A Dogfight pane carries no shield, which is the original's own networked-session rule:
        // one that ate the other pilot's gunfire would decide the fight. Co-op keeps it on every
        // human pane, the AI's warning shots being what it exists for. docs/org/weaponFire.md.
        if (Match == null && _warningShots is { Absorbs: true })
        {
            string? pass = Audio?.OnWarningShot();
            // The breadcrumb the cue otherwise leaves only in the speakers: which pilot, how full
            // the shield is, and which of the three pass samples drew.
            if (LogsCannonHit())
                Log.Info("weapons", $"warning shot P{PlayerIndex + 1} intensity={_warningShots.Intensity:0.00} snd={pass ?? "none"}");
            return true;
        }
        if (Audio?.OnBulletHit() is { } variant && LogsCannonHit())
            Log.Info("weapons", $"bullet hit P{PlayerIndex + 1} snd={variant}");
        return false;
    }

    // The first few cannon hits always log. Past that a hit logs only under weapons debug, because a
    // sustained volley would flood the file. The cue suite turns debug on to count every one.
    private bool LogsCannonHit()
    {
        if (_cannonHitsLogged >= 6)
            return Log.ConsoleShows("weapons", Log.Level.Debug);
        _cannonHitsLogged++;
        return true;
    }

    // The incoming-fire block's tick (FUN_004b1340), which the original runs for the PLAYER's own
    // aeroplane alone (0x0048985f). The shield charges on an interval that closed with a hit and
    // drains on a quiet one; the same closed interval may open one of the five canopy hole defs,
    // which draws the hole and sounds the glass. The health fraction is the whole-vehicle pool.
    private void TickIncomingFire(float dt)
    {
        if (!IsHumanPiloted || Crashed)
            return;
        int hits = _warningShots?.Tick(dt) ?? 0;
        if (hits == 0 || _canopyHoles == null || _canopyRng == null || Damage == null)
            return;
        if (_canopyHoles.TryOpenHole(Damage.SummaryHealthFraction, _canopyRng) is not { } hole)
            return;
        string? variant = Audio?.OnWindowHit();
        int drew = OpenCanopyHole(hole);
        // The breadcrumb the cue otherwise leaves only in the speakers and on the glass. It names
        // which pilot, which hole of the five and which of the three glass samples drew. It also
        // gives how many anim instances the def left running.
        Log.Info("weapons", $"canopy hole P{PlayerIndex + 1} bullet{hole} closed={_canopyHoles.ClosedCount} snd={variant ?? "none"} drew={drew}");
    }

    // The rig-local `camera1` follows the eye. The exterior overlay's AT_NODE pose then lands in
    // front of the view this frame, not at the world origin. Written every frame the pilot's own
    // camera holds the view: the lab's free camera and an AI rig leave it where it stands.
    private void SyncViewCameraProxy()
    {
        if (_viewCameraProxy is not { } proxy || CameraOwned || _cam == null)
            return;
        proxy.GlobalTransform = _cam.EyePose;
    }

    // The survivable scrape's authored per-surface reaction, selected exactly as
    // Crash selects its own, indexing TouchdownDefs by surface id. A
    // null def plays nothing. One reaction per GrazeReactionInterval, not per frame.
    // `graze.siteAtContact` (default true) picks contact point over aircraft.
    // ⚠ Effects keep ONE live instance per def session-wide, as every PlayEffectAt caller does.
    private void GrazeReaction(Vector3 impact, string hitName, Node? hitBody)
    {
        if (_grazeReactionCooldown > 0f)
            return;
        _grazeReactionCooldown = GrazeReactionInterval;
        int? surfaceId = SurfaceIdOf(hitBody);
        string? effect = TouchdownDefs?.DefForSurfaceId(surfaceId);
        var site = Config.GetBool("graze.siteAtContact", true) ? impact : _model.Position;
        if (effect != null)
        {
            GrazeEffectSink?.Invoke(effect, site);
            // The bark belongs to the def, exactly as the crash boom does: touchdown_water Sounds
            // snd_exp_water_b, the other two snd_exp_ground_b. No def, no sound.
            Audio?.OnGraze(effect == EffectCatalogue.TouchdownDefPrefix + "water");
        }
        string surface = surfaceId is { } sid
            ? $"{sid}/{SurfaceRegistry.NameForId(sid) ?? "?"}"
            : "none";
        Log.Info("flight", $"graze reaction effect={effect ?? "-"} surface={surface} into={hitName} contact=({impact.X:0},{impact.Y:0},{impact.Z:0}) site=({site.X:0},{site.Y:0},{site.Z:0}) rendered={(GrazeEffectSink != null ? 1 : 0)}");
    }

    /// <summary>Places the camera at its settled pose immediately (spawn, respawn, the weapon
    /// lab's re-park), there is nothing to interpolate from at those moments.</summary>
    // Silent no-op while the lab's free camera owns the view: a respawn or a lab re-park must
    // not yank the eye back onto the plane the tester just flew away from.
    private void SnapCamera()
    {
        // The death camera ends where the aeroplane it was framing does. Cleared even under the
        // lab's free camera, so a re-park cannot leave a dead pilot's framing armed for the next
        // life.
        _deathCamera = false;
        if (!CameraOwned)
        {
            _cam?.Snap(_model.Position, _model.Attitude, _model.Speed, _renderPose);
        }
    }

    // HeadLook's TargetOffset: where this pilot's selection sits in the frame the head turns in, the
    // one thing the padlock state reads. Null with nothing selected, which is that state's no-target
    // frame. Taken off the SIM pose, the pose the original's own padlock differences against.
    private Vector3? PadlockOffset()
    {
        if (Targeting?.Current is not { } target)
        {
            return null;
        }

        var frame = _cam?.HeadFrame(_model.Attitude) ?? _model.Attitude;
        return frame.Inverse() * (target.Position - _model.Position);
    }

    // HeadLook's IdleAim, asked only on a frame with no look input at all, against the view this
    // pilot has selected. Autohead leads the nose in the plane's frame, so it is turned into the head's.
    private (float Elevation, float Azimuth)? AutoheadTarget() =>
        _cam != null && Look.Autohead(_cam.ViewMode, _model) is { } aim ? _cam.ToHeadFrame(_model.Attitude, aim) : null;

    // This plane's half of a contact the resolver is deciding: the engine effects it has to
    // interleave with, plus the struck Node the report deliberately does not carry. One instance
    // per contact, so nothing about a contact outlives the call that decided it.
    private sealed class ContactEffects : IContactEffects
    {
        private readonly FlightController _rig;
        private readonly Node? _struck;
        private readonly ContactReport _contact;
        private readonly Vector3 _from;
        private readonly Vector3 _motion;

        public ContactEffects(FlightController rig, Node? struck, in ContactReport contact,
            Vector3 from, Vector3 motion)
        {
            _rig = rig;
            _struck = struck;
            _contact = contact;
            _from = from;
            _motion = motion;
        }

        public bool ShatterStruck(float healthDamage) =>
            _rig.CollideDamageSink != null && _rig.CollideDamageSink(_struck, healthDamage);

        public void PlayGrazeReaction() =>
            _rig.GrazeReaction(_contact.Impact, _contact.ColliderName, _struck);

        public PlaneDamage.PartState? SpendDamage(string zone, float healthDamage, float armorDamage) =>
            _rig.SpendDamage(zone, healthDamage, armorDamage);

        // Placement and the decoded impulse, on the plant whose fields they write. An airframe
        // already crashed is off the player path, so its gate rides the impulse's argument.
        public ContactResponse ApplyResponse()
        {
            _rig._model.Collide(_from, _motion, _contact.StopFraction, _contact.Impact, _contact.Normal,
                _rig.TakesPersonsContactRule && !_rig.Crashed);
            return new ContactResponse(new Transform3D(_rig._model.Attitude, _rig._model.Position));
        }
    }
}
