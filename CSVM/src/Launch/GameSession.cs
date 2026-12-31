using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using CSVM.Bindings;
using CSVM.Display;
using CSVM.Effects;
using CSVM.Extraction;
using CSVM.Flight.Airframe;
using CSVM.Flight.Audio;
using CSVM.Flight.Camera;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.Mech3.Vegetation;
using CSVM.Session.Campaign;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Tooling;
using CSVM.UI.Boards;
using CSVM.UI.Overlays;
using CSVM.UI.Screens;
using CSVM.Utils;
using Godot;

namespace CSVM.Launch;

/// <summary>
/// The per-launch session node: one aircraft from the player's own extracted game data under orbit
/// controls, or with <c>--fly</c> free flight over the chapter world.
///
/// <see cref="Launcher"/> (Main.tscn's root) owns the bootstrap, the launchscreen and the
/// persistent camera/lighting, and instantiates one of these per launch from the settled
/// <see cref="SessionSpec"/> plus a <see cref="LauncherContext"/>. Menu and CLI share StartSession.
///
/// ⚠ Do not add a Teardown(); return-to-menu is a bare QueueFree and the session subtree frees
/// atomically under <c>_worldRoot</c>. ⚠ Do not parse an arg here: a new flag is a SessionSpec
/// change. Module entry: docs/architecture.md on src/Launch/GameSession.cs.
/// </summary>
public partial class GameSession : Node3D
{
    /// <summary>The cutscene host's node and definition names, in the world build's shape. A
    /// session and the test harness both pass this, so they stand up the same cutscene roots.</summary>
    internal static readonly WorldSession.CutsceneNames CutsceneWorldNames = new(
        CutsceneController.CameraNode, CutsceneController.BarsNode, CutsceneController.IntroAnims);

    // How many near-miss names a failed --node= lookup offers: a usable hint, not a census.
    private const int NodeSuggestCap = 20;

    // Smallest orbit radius a synthesized pivot may sit at, so an aim ray passing behind the
    // subject still leaves something to orbit rather than spinning about the eye.
    private const float MinOrbitRadius = 1f;

    // Where a seat with neither an aeroplane nor a camera stands in the range field. It is far above
    // any map, so the seat keeps its index there without ever opening a gate.
    private static readonly Vector3 UnplacedSeat = new(0f, 1e7f, 0f);

    // Everything this launch settled, parsed and resolved once (see SessionSpec), the command
    // line verbatim, or the launchscreen's pick (SessionSpec.FromMenu). Every consumer below reads
    // it and nothing re-derives a launch setting; the pristine command line stays on the Launcher.
    private readonly SessionSpec _spec;
    // Per-player pad binding chosen in the launchscreen's join flow (null = derive from the
    // connected roster in AssignPads, which is what every CLI launch does).
    private readonly int[][]? _menuPads;
    // The panes handed to a spectator when their pilot is out, so a race's new window can take
    // them back. Freed with this node otherwise.
    private readonly List<SpectatorCamera> _spectatorCameras = new();
    // The --screenshot=/--shots=/--frames= state machine, see
    // src/Tooling/CaptureDirector.cs's entry. Process-scoped and owned by the Launcher (which
    // Ticks it); held here for the Pending reads that gate display choices during the build.
    private readonly Tooling.CaptureDirector _captureDirector;
    // One rig per rendered view: its camera plus the camera-anchored copies only it
    // sees (skydome / cloud deck / whiteout). Exactly one entry in single player,
    // wrapping the main-viewport _camera below, so the 1P render path is unchanged.
    private readonly List<PlayerRig> _rigs = new();
    // One rig per SEAT: the panes above first, then one pane-less rig per network guest, in seat
    // order. This is what the seat-indexed systems size themselves by (roster, spawn walk, versus
    // board), while everything that dereferences a camera keeps reading _rigs. Identical to _rigs
    // outside a network match.
    private readonly List<PlayerRig> _seatRigs = new();
    // This session's end of the wire and everything wired onto it (src/Launch/SessionNet.cs).
    // Its link is null outside a network match. It is stepped before each simulation step, so a
    // payload is applied on the step after it arrived.
    private readonly SessionNet _wire;
    private readonly AirframeSwaps _swaps;
    // Every pane's camera, bound once right after BuildRigs, the session-owned "what do the
    // cameras see" registry draw rules read instead of `_rigs[0]`/`GetViewport().GetCamera3D()`.
    // ProjectilePool.Viewers takes this same instance; B11/B13 are its next consumers.
    private readonly ViewerSet _viewers = new();

    // Every AI aircraft spawned into this session, stepped by SessionSimulation after the
    // player rigs, freed with the world subtree.
    // Scratch for LockCandidateAircraft, reused so a target-key press allocates nothing.
    private readonly List<Node3D> _lockCandidates = new();
    // scratch: the rigs' controllers plus AiPlanes, rebuilt on every AllAircraft() call
    private readonly List<FlightController> _aircraftScan = new();
    // scratch: the rigs' controllers alone, rebuilt on every HumanAircraft() call
    private readonly List<FlightController> _humanScan = new();
    // scratch: the aircraft plus the placed zeppelins, rebuilt on every GatedObjects() call
    private readonly List<Node3D> _gatedScan = new();
    // scratch: rig camera positions for the edge extender
    private readonly List<Vector3> _focusPoints = new();
    // The persistent rendering nodes, owned by the Launcher and kept across sessions; this node
    // only configures them. The mesh lab steers the sun and ambient, which is why both ride the
    // context rather than staying local to the Launcher's lighting setup.
    private readonly Camera3D _camera;
    private readonly DirectionalLight3D _sun;
    private readonly Godot.Environment? _env;
    // The VR seat's rig, null in a flat launch, and the first pane binds to it. Its head places the
    // lens flare and full-view colour layers in the world, since a stereo viewport draws no canvas.
    private readonly XrRig? _xrRig;
    private readonly Node3D? _xrHead;
    // The static inspection view's orbit camera (LMB orbit, wheel zoom, AABB framing); the
    // Launcher creates it once and seeds --yaw=/--pitch= into its initial angles.
    private readonly OrbitCamera _orbit;
    // launched into the menu → the boards' Exit item returns there, not quit
    private readonly bool _menuDriven;
    // The boards' Exit item, routed by the Launcher (the screen this flight was launched from, or
    // quit when nothing launched it).
    private readonly Action _exitSession;
    // The boards' Restart item on an Instant Action or campaign mission: the Launcher frees this
    // session and builds a fresh one. Nothing here can put a mission's opposition back on its own.
    private readonly Action _restartSession;
    // The graphics-mode action every local seat's controller fires; the switch is the Launcher's.
    private readonly Action? _toggleGraphicsMode;
    // A campaign mission's end: the Launcher frees this session and reopens the launchscreen on
    // the named profile's debrief, carrying the result so a page can be opened on it. Null
    // outside a menu-driven process (a --campaign= run from the command line has no cabin to
    // return to and simply stays in the flown world).
    private readonly Action<string, CampaignMissionResult>? _campaignMissionEnded;
    // Where an ended Instant Action mission's final numbers go on a presentation with a wrap-up
    // page of its own, routed by the Launcher. Null leaves the ending to the in-flight board.
    private readonly Action<IaWrapupSnapshot>? _instantActionWrapup;
    // Where an ended career sortie goes, routed by the Launcher. Null on a command-line launch,
    // which logs the ending and flies on.
    private readonly Action<SortieEnding>? _careerSortieEnded;

    // A career sortie's chart and orders, which its pause screen stands its strips over (G91); null for any other flight.
    private readonly UI.Boards.ComposedBoard? _careerOrders;
    // A finished lobby match's landing on Game Scores, routed by the Launcher. Null leaves the
    // ending to the in-flight board.
    private readonly Action? _versusLobbyLanding;
    // The process's music channel, owned by LaunchAudio so one channel outlives every session.
    // Handed to CampaignDirector, which is what routes the mission's own music cues into it.
    private readonly MusicPlayer? _music;
    // Base (chapter-independent) paths, settled by the Launcher and handed in via the context.
    // StartSession reads them each build and recomputes the chapter-dependent paths from the spec.
    private readonly BasePaths _paths;
    // The launch context's course library, null for the data root's.
    private readonly CourseLibrary? _courses;
    private readonly DecodeCache? _decode;
    // Process-scoped, owned by the Launcher; the --damage-test/--effects-test/--weapon-test/
    // --destroy= probe wrappers below delegate to it (see src/Tooling/ProbeRunner.cs).
    private readonly Tooling.ProbeRunner _probeRunner;
    // Tap-vs-hold timing for the "." step key: a tap steps once (handled directly in
    // _UnhandledInput), and holding past the grace period steps every rendered frame, polled
    // here rather than through key-repeat events, since the grace period is measured on wall
    // time regardless of the sim being halted.
    private readonly HoldToRepeat _stepHold = new(initialDelay: 0.3f, repeatInterval: 0f);

    // The two position snapshots refill these, because every aircraft asks on every sim step.
    // ⚠ A caller reads the answer on the spot and never keeps it, since the next call overwrites
    // it. Arrays, not lists, so a nested call during a caller's foreach cannot throw.
    private Vector3[] _playerPositions = Array.Empty<Vector3>();
    private Vector3[] _fieldPositions = Array.Empty<Vector3>();

    // The master seed every subsystem generator derives from (see Utils.Rng), resolved by the
    // Launcher once per process and re-applied here at each session build. A pinned run takes
    // the spec's value, everything else draws from the clock. Not readonly: a guest replaces it
    // with the host's before the build, which is the whole point of the handshake.
    private ulong _masterSeed;
    // Resolves each player's livery and spawn point against _spec;
    // see src/Session/Roster/LiveryResolver.cs and src/Session/Roster/SpawnPicker.cs.
    private LiveryResolver _liveryResolver = null!;
    private SpawnPicker _spawnPicker = null!;
    // --crash[=frame]: fires once, the frame the sim clock first reaches _spec.World.CrashFrame.
    private bool _crashFired;
    // --debug-pause[=frame]: fires once, the frame the sim clock first reaches it.
    private bool _debugPauseFired;
    // --debug-wash=N: how many of its two scripted washes have fired, see DriveParentSimulation.
    private int _debugWashesFired;
    // The inspection labs, the parked-plane view, the freecam and the debug overlays
    // (src/Launch/InspectionLabs.cs). One per build.
    private InspectionLabs? _labs;
    // The effect/crash stage factory, builds the world-effects runtime
    // (lazily, on demand for a plane-less session: --destroy, the damage lab's first kill) and
    // each player's crash runtime. Constructed once per session, same lifetime as _liveryResolver.
    private WorldEffectsFactory _worldEffectsFactory = null!;
    // The sky step's output: the weather rig, the cloud field and banks, the decks and the flare
    // (src/Launch/SkyStage.cs). Constructed once per session; its rigs tick in _Process.
    private SkyStage? _sky;
    // The scripted probes and build-time forces (src/Launch/SessionProbes.cs), one per build.
    private SessionProbes? _probes;
    // The world state every puffer in this session reads but none of them owns, the wind and the
    // camera position (see Effects/WorldWind.cs). It is built here, not on the weather rig: the
    // emitter factories need it at StartSession, long before a weathered build exists to write it.
    // WeatherRig.Tick is what fills it in.
    private Effects.EffectAmbience _ambience = new();
    // The FBFX_COLOR_FROM_TO wash, one ramp per rendered view, painted into the pane(s) the burst
    // was near.
    private UI.Boards.ScreenFlash? _screenFlash;
    // The active smoke screens (D18): laid by the SMOKE_SCREEN fire path, walked over every rig
    // and AI plane each sim step, washing humans through _screenFlash and stunning AI pilots.
    private SmokeScreens? _smokeScreens;
    // The beeper tags (B8/B9): the projectile pool tags on a BEEPER hit and asks for a seeker's
    // target; the list itself counts down here, after every aircraft, in both step paths.
    private BeeperTags<ICombatAircraft>? _beeperTags;
    private Node3D? _plane;
    // The session's simulation clock (see GameClock). Also published as GameClock.Current for
    // authored animation and the few consumers that read session time; dropped by ReturnToMenu.
    private GameClock? _clock;
    // The sole owner of haltable session advancement. Both clock adapters request its Step.
    private SessionSimulation? _simulation;
    // Combat owners retained by this orchestrator and advanced through SessionSimulation.
    private ProjectilePool? _projectiles;
    private IncomingFire? _incomingFire;   // --incoming: the incoming-fire test rig
    // The flight roster builds the human field and introduces AI aircraft later. Every AI it
    // returns is stepped by SessionSimulation after the player rigs and freed with the world.
    private FlightRoster? _flightRoster;
    // The mission radio, the E16 combat voice and the skills table they read
    // (src/Launch/SessionVoices.cs). Built with the rigs; both runtimes step in SessionSimulation.
    private SessionVoices? _voices;
    // The egen enemy generators (--generators): loaded with the rigs, stepped in
    // SessionSimulation before the AI planes it spawns into AiPlanes, freed with the world subtree.
    private AiGeneratorRuntime? _generators;
    private ZeppelinRuntime? _zeppelins;
    // The mission's surface vehicles (a mode ship roster block, a boat generator's launch):
    // built with the roster on a chapter world, stepped after the generators that launch them.
    private SurfaceVehicleRuntime? _surfaceVehicles;
    // The active Instant Action mission's director: the mission runtime, the wave state and (as
    // the deepening proceeds) the sequencing (see InstantActionDirector). Built at the top of
    // StartSession, null outside a mission, which is what keeps every other session mode
    // (free flight, Dogfight) untouched by its existence.
    private InstantActionDirector? _iaDirector;
    // The active career sortie's director (see CareerDirector), built beside the Instant Action one.
    // Null outside a career launch, so no other session mode meets its placement.
    private CareerDirector? _career;
    // The active campaign mission's director: the objectives graph, its world seam and the mission
    // end/return flow (see CampaignDirector). Built at the top of StartSession alongside the
    // Instant Action one, null outside a --campaign= launch.
    private CampaignDirector? _campaign;
    // A Legends act's story mission's gang planes (phase 6 B11), beside the campaign director; null on any other launch.
    private LegendsFlight? _legends;
    // The name the HUD kill line prints when the player is the one shot down. It is the flying
    // campaign profile's, and outside a campaign the profile last used. That is where the
    // original's startup takes its PlayerName from (docs/org/vehicleDamage.md "The kill message").
    // ⚠ The second arm is refused under --det. A record of who played last is machine state, and a
    // pinned run reads none of it. No profile on disk leaves the line its unnamed fall-through.
    private string? _pilotName;
    // The cutscene host: built for any flown chapter session, since a story mission's intro
    // definition starts itself out of startanims and needs its CALLBACK codes hosted from the
    // bootstrap on. Null everywhere else, which leaves the world build's node census untouched.
    private CutsceneController? _cutscene;
    // Seat 1's stick skip beside the cutscene host, since a stick raises no input event for
    // _UnhandledInput to hear. Polled every frame so a press is an edge, not a held trigger.
    private Sticks.StickSkip? _stickSkip;
    // The landings.zrd approach trigger, built and bound alongside the cutscene host it feeds.
    private LandingApproachRuntime? _landings;
    // The rope-ladder switch, bound with the landings trigger off the same pickup sensors.
    private LadderSwitchRuntime? _ladder;
    // The world AA emplacements: built with the rigs whenever a chapter world and the
    // shared pool exist, stepped by SessionSimulation after the zeppelins (slung mounts read the
    // moved pose). Shipped ACTIVATED honoured; --wake-turrets is the WAKEUP_TURRETS stand-in.
    private TurretEmplacementRuntime? _turretEmplacements;
    // The Dogfight's match, rotation, lives and team modes (src/Session/World/VersusDirector.cs),
    // built ahead of the roster. Null outside --vs, so the Downed events have no scorer.
    private VersusDirector? _dogfight;
    // The stunt race (--stunt with several pilots), its bots, spectators and reruns
    // (src/Session/World/StuntRaceDirector.cs), built ahead of the roster. Null outside a race.
    private StuntRaceDirector? _raceDirector;
    // The --course= run, built by ResolveCourse before the world so a refusal builds nothing. It
    // replaces the Danger Zone run and the spawn list. Null outside a course launch.
    private StuntMission? _courseRun;
    // Who is holding the sim clock and why, shared by every rig and by every board that halts.
    // Null before the rigs exist.
    private PauseState? _pauseState;
    // The whole-window boards, their menu readers, the pause options leaf and photo mode
    // (src/Launch/SessionBoards.cs). Null before the rigs exist and in a mode that flies none.
    private SessionBoards? _boards;
    // The options leaf the pause board stands under PREFERENCES. The leaf is the Launcher's to
    // build (only it holds the decoded layout and the options writer); null leaves no door.
    private Func<UI.Menu.Original.PausePreferences?>? _pauseOptionsFactory;
    // The trailer-target resolver every net follower this session builds shares. Built
    // with the rigs (it needs the player rig), so the F13 overlay, built earlier, reads it through
    // this field rather than holding a reference it could not have had yet.
    private NetTrailerTargets? _netTrailers;
    // rolling mirrored-tile window past the map edge
    private Mech3.Scene.MapEdgeExtender? _edgeExtender;
    // the static world's merged draws under Enhanced (null outside flight)
    private Mech3.Scene.WorldMerge? _worldMerge;
    // the splitscreen pane rig (null in single player)
    private Display.SplitScreen? _split;
    // whether each pane's spyglass is armed at level load, answered once by BuildRigs for its count
    private bool _spyglassOn = Spyglass.DefaultOn;

    // Session lifecycle (the launchscreen's in-process world rebuild): everything a
    // session builds hangs under _worldRoot, so Esc-to-menu can free it and a new session node
    // build again. The camera, lights and global shader params live on the Launcher and persist.
    private Node3D? _worldRoot;
    // The empty stage's match arena, the flag and rearm nodes a Dogfight there stands on. Null on a
    // chapter, whose own world holds them.
    private Node3D? _stageArena;
    // the session's LIGHT_STATE point lights (see WorldLights)
    private WorldLights? _worldLights;
    // The faithful path's projected aircraft shadow, null in enhanced mode, which casts shadow maps
    // instead. Held so a live graphics-mode switch can build it or free it.
    private GroundShadowPass? _groundShadows;
    // The spyglass discs' shadowless sun, Enhanced flight only; held so a live switch can build or
    // free it (FollowSpyglassSun).
    private Flight.Camera.SpyglassSun? _spyglassSun;
    // The enhanced-only world layers and the mode-dependent builds, held so a live graphics-mode
    // switch can build, free or rewrite each (ApplyGraphicsMode). Null where the build made none.
    private Effects.ScorchField? _scorches;
    private Node3D? _interiorFill;
    // The world's vegetation, null before the world build ends and on a stage with no world.
    private VegetationStage? _vegetation;
    // The wave ocean's stage, null where the session cannot stand an ocean (OceanStage.Eligible).
    private OceanStage? _ocean;
    private Effects.TerrainShadow? _terrainShadow;
    private Effects.CloudShadow? _cloudShadow;
    private VolumetricClouds? _volumetricClouds;
    private CoverPuffs? _coverPuffs;
    private WeatherAudio? _weatherAudio;
    // A full world stood for a plane, which the terrain shadow bake needs; false on a node subtree.
    private bool _fullWorld;
    private SceneBuilder? _worldScene;
    // The world's staged props (WorldSession.StagedProps), which the band's object gate judges.
    private IReadOnlyList<Node3D> _stagedProps = Array.Empty<Node3D>();
    // The session-owned texture archive, kept open past the build scope so the data-driven crash can
    // bake its effect puffers lazily at crash time (the same reason --anim-lab keeps it open, but that
    // path hands it to the AnimLab node instead). Disposed by ReturnToMenu on teardown so a map reload
    // drops the previous archive instead of leaking it. Null in the anim-lab (lab-owned) case.
    private TextureArchive? _sessionTextures;
    // The world whose origin-parked entities are still being watched, and the poll accumulator.
    // See WorldBuilder.HideUnplacedEntities / RestorePlacedEntities.
    private WorldBuilder? _unplacedWatch;
    private double _unplacedRecheck;
    // This session's startup timing, the always-on [perf] startup line. One per StartSession,
    // published as StartupProfile.Current so the shared build code can record into it, and cleared
    // when the line is emitted.
    private StartupProfile? _startup;
    // The chapter world's animation runtime, kept past the build for the F17 kill key and a guest's
    // objective catch-up. Null on a stage without one.
    private AnimRuntime? _worldRuntime;

    /// <summary>Constructs the session node for one launch. <paramref name="spec"/> is what this
    /// session is built from (the command line verbatim, or the launchscreen's pick);
    /// <paramref name="ctx"/> carries the Launcher's settled paths, the persistent rendering
    /// nodes, the process-scoped services and the join flow's pad binding. The caller adds the
    /// node to the tree and then runs <see cref="StartSession"/>.</summary>
    public GameSession(SessionSpec spec, LauncherContext ctx)
    {
        // The session clock is advanced at the top of this node's _Process, and every sim consumer
        // reads it during the same frame, so this node has to tick first. Godot runs the lowest
        // priority first (the Launcher sits one notch behind at -999).
        ProcessPriority = -1000;
        Name = "GameSession";
        // ⚠ Resolved here, before any consumer reads Chapter/Mission: a --campaign= launch names a
        // story position, not a chapter, and every path below is derived from those two fields.
        _spec = CampaignDirector.ResolveSeatedPlane(
            ResolveCampaignZeppelins(CampaignDirector.ResolveSpec(
                CareerSorties.SeatFreshGang(CareerSorties.ResolveSpec(spec), () => StockLoadouts.Load()), ctx.Paths.Data.Zrdr), ctx.Paths.Data));
        _paths = ctx.Paths;
        _courses = ctx.Courses;
        _decode = ctx.Decode;
        _probeRunner = ctx.ProbeRunner;
        _captureDirector = ctx.CaptureDirector;
        // A guest's seed is the host's, taken here so it is in place before Build calls Rng.Reset.
        // Both peers then draw the same liveries, the same spawn walk and the same dice.
        _masterSeed = ctx.NetHandshake?.Seed ?? ctx.MasterSeed;
        // The wire, opened here rather than at the build. A host must be able to answer a join
        // before its own world stands, and a guest has nothing to build from until it has.
        _wire = new SessionNet(ctx, _masterSeed, _rigs, _seatRigs, () => _clock?.Time ?? 0.0)
        {
            TraceSteps = _spec.Labs.DebugNetTrace,
        };
        _swaps = new AirframeSwaps(() => _flightRoster, _wire, ReseatCockpitPass);
        _camera = ctx.Camera;
        _xrRig = ctx.Xr;
        _xrHead = _xrRig?.Head;
        _orbit = ctx.Orbit;
        _sun = ctx.Sun;
        _env = ctx.Env;
        _menuDriven = ctx.MenuDriven;
        _menuPads = ctx.MenuPads;
        _exitSession = ctx.ExitSession;
        _restartSession = ctx.RestartSession;
        _toggleGraphicsMode = ctx.ToggleGraphicsMode;
        _pauseOptionsFactory = ctx.PauseOptions;
        _campaignMissionEnded = ctx.CampaignMissionEnded;
        _instantActionWrapup = ctx.InstantActionWrapup;
        _careerSortieEnded = ctx.CareerSortieEnded;
        _careerOrders = ctx.CareerOrders;
        _versusLobbyLanding = ctx.VersusLobbyLanding;
        _music = ctx.Music;
    }

    /// <summary>Whether the build completed, the Launcher's Esc routing reads it (return to the
    /// launchscreen only once a world is actually up).</summary>
    public bool InSession { get; private set; }

    /// <summary>The world's clutter, canopy clumps and ground cover, null before the world build ends
    /// and where no world stands.</summary>
    internal VegetationStage? Vegetation => _vegetation;

    /// <summary>The wave ocean's stage, null where the session cannot stand one.</summary>
    internal OceanStage? Ocean => _ocean;

    /// <summary>The static world's scene builder, null outside a built world. Read by the suites.</summary>
    internal SceneBuilder? WorldScene => _worldScene;

    /// <summary>The zone and weather rig, null where the world has no weather. Read by the suites.</summary>
    internal WeatherRig? Weather => _sky?.Weather;

    /// <summary>Has the session drawn the first frame the player is meant to see. That frame is
    /// an intro's camera posed onto the rigs, or the flown aeroplane on its spawn under its own
    /// HUD. It latches at the end of the frame that reaches it, and it is what the start cover
    /// holds for. No frame between the load screen and the mission then shows the world still
    /// assembling.</summary>
    internal bool FirstFrameReady { get; private set; }

    /// <summary>The session's per-player rigs, the Launcher's F11 placement print reads them.</summary>
    internal List<PlayerRig> Rigs => _rigs;

    /// <summary>The map-edge continuation, null where the world has none. Read by the suites.</summary>
    internal Mech3.Scene.MapEdgeExtender? EdgeExtender => _edgeExtender;

    /// <summary>The static world's merged draws, null outside flight. Read by the suites.</summary>
    internal Mech3.Scene.WorldMerge? WorldMerge => _worldMerge;

    /// <summary>The launch as this session resolved it. A campaign launch settles its chapter and
    /// mission here, out of the story position, so the Launcher's own copy never names them.</summary>
    internal SessionSpec Spec => _spec;

    /// <summary>One rig per seat: the panes, then one pane-less rig per remote pilot, in seat
    /// order. Identical to <see cref="Rigs"/> outside a network match.</summary>
    internal IReadOnlyList<PlayerRig> SeatRigs => _seatRigs;

    /// <summary>The human field a campaign director reads, in seat order: the same list its
    /// <c>Humans</c> input returns. Refilled per read, so a caller must not hold it.</summary>
    internal IReadOnlyList<FlightController> HumanField => HumanAircraft();

    /// <summary>This session's end of the wire and its links (<see cref="SessionNet"/>). A suite
    /// reads the link's counters, the chat, the clock and the start gate through it.</summary>
    internal SessionNet Wire => _wire;

    /// <summary>The master every stream in this session was derived from, which on a guest is the
    /// host's.</summary>
    internal ulong MasterSeed => _masterSeed;

    /// <summary>The session's texture archive, for an instrument reading its textures.</summary>
    internal TextureArchive? SessionTextures => _sessionTextures;

    /// <summary>The spyglass discs' shadowless copy of the sun, null outside an Enhanced flight.
    /// Read by the suite.</summary>
    internal Flight.Camera.SpyglassSun? SpyglassSun => _spyglassSun;

    /// <summary>The world flare rig, null where the session drew the screen rig or no flare. Read by
    /// the suites.</summary>
    internal WorldFlareRig? WorldFlare => _sky?.WorldFlare;

    /// <summary>The screen flare rig, null where the session drew the world rig or no flare. Read by
    /// the suites.</summary>
    internal LensFlareRig? ScreenFlare => _sky?.Flare;

    /// <summary>The whole match's roster in seat order: a network match's, or a local match's with
    /// bots. Empty in any other session.</summary>
    internal IReadOnlyList<Net.NetSeat> NetSeats => _wire.Seats;

    /// <summary>The Dogfight's director, null outside <c>--vs</c>: the match, its team modes and
    /// the spawns granted over the wire.</summary>
    internal VersusDirector? Dogfight => _dogfight;

    /// <summary>The stunt race's director, null outside one. The launcher lands an ended network
    /// race's table in the lobby from its race.</summary>
    internal StuntRaceDirector? RaceDirector => _raceDirector;

    /// <summary>The spectators watching from this machine's panes, for a suite to read.</summary>
    internal IReadOnlyList<SpectatorCamera> SpectatorCameras => _spectatorCameras;

    /// <summary>The chapter world's animation runtime, for a suite that steps the world's doors
    /// itself; null with no world.</summary>
    internal AnimRuntime? WorldRuntime => _worldRuntime;

    /// <summary>The mission's zeppelins, null in a flight that runs none.</summary>
    internal ZeppelinRuntime? ZeppelinHulls => _zeppelins;

    /// <summary>The world's standalone guns, flak and hull guns among them, empty in a flight that builds none.</summary>
    internal IReadOnlyList<TurretController> Emplacements => _turretEmplacements?.Emplacements ?? Array.Empty<TurretController>();

    /// <summary>The session's shared round pool. Read by the suites.</summary>
    internal ProjectilePool? Projectiles => _projectiles;

    /// <summary>Each seat's opening entry in a team match's whole spawn table, null outside one.
    /// </summary>
    internal IReadOnlyList<int>? TeamOpenings => _spawnPicker?.SeatEntries;

    /// <summary>Whether the flight is built but waits for every machine to load. The launcher keeps
    /// its load screen up for as long as this holds.</summary>
    internal bool StartHeld => _clock is { StartHeld: true };

    /// <summary>What is holding this session's world, null before the build. A results board's
    /// wake raises <see cref="PauseState.Ended"/> here, so this is where a suite reads whether the
    /// wrap-up board is holding a machine.</summary>
    internal PauseState? Pause => _pauseState;

    /// <summary>Whether the pause sheet offers Restart. A network guest's sheet does not: the
    /// flight is its host's, which restarts it for every machine. Nor does a career sortie with no second chances, Ironman's
    /// among them (phase 6 decision 21); a <c>--career-seed=</c> sortie, which has no save, keeps it.</summary>
    internal bool RestartOffered => (_wire.Link is null or { IsHost: true }) && (_spec.World.CareerSortie ?? _spec.World.Legends) is not { SecondChances: false }
        && _spec.World.CareerRace != false;

    /// <summary>The whole-window boards over this flight, null in a session that flies none. A
    /// suite reads the dogfight board and the pause board's Restart through them.</summary>
    internal SessionBoards? Boards => _boards;

    /// <summary>Why a menu launch's course could not be flown, in the player's words, null when
    /// nothing refused it. The launcher shows it in the menu the launch came from.</summary>
    internal string? MenuRefusal { get; private set; }

    /// <summary>This session's own sim clock. Two sessions in one process share one
    /// <see cref="GameClock.Current"/>, so a suite driving both reads each end's here.</summary>
    internal GameClock? SimClock => _clock;

    /// <summary>The campaign mission's director, null outside a <c>--campaign=</c> launch. The
    /// session layer reads its <see cref="CampaignDirector.ReturnToCabin"/> to know the mission is
    /// over and the player belongs back in the cabin.</summary>
    internal CampaignDirector? Campaign => _campaign;

    /// <summary>The AI combat voice, null when the session built no sound defs. The harness suites
    /// raise and count its call-outs.</summary>
    internal AiVoiceRuntime? AiVoice => _voices?.Voice;

    /// <summary>The cutscene host, null outside a flown world. A suite drives its airframe swap
    /// seam the way a replayed definition's code does.</summary>
    internal CutsceneController? Cutscene => _cutscene;

    /// <summary>The mid-mission cutscene trigger, null outside a story mission or a career sortie at
    /// the gang's zeppelin. Read by the suites.</summary>
    internal LandingApproachRuntime? Landings => _landings;

    /// <summary>A suite's control: an airframe swap leaves the replacement off the wire, which is
    /// how a swapped pilot's reports stop crossing.</summary>
    internal bool SkipSwapRewire
    {
        get => _swaps.SkipRewire;
        set => _swaps.SkipRewire = value;
    }

    /// <summary>The mission's enemy generators, null on a stage without them. The harness suites
    /// credit them and read their launch counters.</summary>
    internal AiGeneratorRuntime? Generators => _generators;

    /// <summary>The Instant Action mission's runtime, null outside one. A suite reads that a lobby
    /// Stunt Race flies the course with no mission behind it.</summary>
    internal InstantActionRuntime? InstantAction => _iaDirector?.Runtime;

    /// <summary>The career sortie's director, null outside one. Read by the suites.</summary>
    internal CareerDirector? Career => _career;

    /// <summary>A Legends mission's gang planes and its ending, null outside one. Read by the suites.</summary>
    internal LegendsFlight? Legends => _legends;

    /// <summary>How many AI aircraft the flight roster holds now.</summary>
    internal int AiAircraftCount => AiPlanes.Count;

    /// <summary>The session's subject plane (null until the build lands one), the Launcher's
    /// capture tick reads it, because CaptureDirector only shoots once a plane exists.</summary>
    internal Node3D? Plane => _plane;

    /// <summary>The <c>--freecam</c> camera, which a <c>--poses=</c> run stands at each pose.</summary>
    internal SpectatorCamera? Freecam => _labs?.Spectator;

    private IReadOnlyList<FlightController> AiPlanes =>
        _flightRoster?.AiAircraft ?? Array.Empty<FlightController>();

    // ⚠ Do not spell "does this session build colliders" any other way. The labs and the F20
    // overlay read this one definition, so they cannot disagree with what WorldSession built.
    private bool BuildsCollision => _spec.BuildsCollision;

    // A menu flight lands in the menu rather than on an in-flight board. Instant Action lands on
    // its wrap-up page, a lobby match on Game Scores. A command-line launch has no menu.
    private bool LandsInMenu => _menuDriven;

    /// <summary>Builds one flight/view session from the spec (mode, chapter, plane, spawn, …)
    /// into a fresh <see cref="_worldRoot"/> so Esc-to-menu can tear it all down and a new session
    /// node build again, the launchscreen's in-process world rebuild. The camera, lights and
    /// global shader params live on the Launcher and persist across sessions. Called by the
    /// Launcher once this node is in the tree. Returns true on success; false (leaving the partial
    /// _worldRoot for the caller to free) when the build threw.</summary>
    public bool StartSession()
    {
        // Phase two of a guest's start, before anything below draws or sizes itself by the field.
        // A guest's seed is the host's, in place before Rng.Reset below.
        if (!_wire.AwaitJoin())
        {
            return false;
        }

        _masterSeed = _wire.JoinedSeed ?? _masterSeed;
        _wire.WireClock();
        _wire.WireStartGate();
        // First thing, so the warm list compiles beside the whole build.
        Mech3.ShaderTwins.StartWarm();
        // Published as the ambient Current so WorldSession, which the test harness also drives with
        // no session around it, can record its phases blind.
        _startup = new StartupProfile(_spec.ModeName, Time.GetTicksMsec())
        {
            Subject = _spec.World.EmptyStage ? "stage=empty"
                : _spec.World.NodeName != null ? $"chapter={_spec.World.Chapter} node={_spec.World.NodeName}"
                : _spec.Kind.WorldMode ? $"chapter={_spec.World.Chapter}"
                : $"plane={_spec.Aircraft.PlaneName}",
        };
        StartupProfile.Current = _startup;
        var setupSpan = StartupProfile.Open();
        _worldRoot = new Node3D { Name = "Session" };
        AddChild(_worldRoot);
        BuildHelpers();
        StartClock();
        BuildPanes();
        DressHeadset();
        BuildSmokeScreens();

        // The chapter-dependent paths are recomputed here so a new launchscreen chapter selection
        // takes effect on rebuild, and ride BuildState so no phase method re-derives them.
        var state = new BuildState
        {
            Data = _paths.Data,
            Chapter = _paths.Data.LoadChapter(_spec.World.Chapter, _spec.World.Mission),
            Mute = _spec.Host.Mute,
            DebugCollision = _spec.Labs.DebugCollision,
        };
        LoadProgress.Report(LoadStep.Paths);
        StartDirectors(state);
        if (!ResolveCourse())
        {
            return false;
        }

        StartCampaign(state);
        HostCutscenes();
        LoadProgress.Report(LoadStep.Directors);
        StartupProfile.Close("setup", setupSpan);

        try
        {
            if (!BuildSubject(state))
            {
                return false;
            }
        }
        catch (Exception e)
        {
            Log.Error("core", $"failed to load session: {e}");
            DropFailedBuild(state);
            return false;
        }

        SettleLight(state);
        BuildOcean(state);
        BuildWorldLabs(state);
        SettleBuild(state);
        InSession = true;
        _wire.HoldStart(_clock, _flightRoster);
        LoadProgress.Report(LoadStep.Finished);
        return true;
    }

    /// <summary>Follow a live graphics-mode switch the launcher has already applied to the shaders,
    /// the sun, the Environment and the clutter fade. A layer only one mode builds is built or
    /// freed, and every build-time choice is made again. The zone is lit last, under the other arm.
    /// docs/architecture/Spec.md lists what follows and what waits for the next load.</summary>
    public void ApplyGraphicsMode()
    {
        bool enhanced = GraphicsMode.Enhanced;
        // First: every step below that builds anything bakes from the archive's textures.
        EnhancedLook.FollowAlphaDepth(_sessionTextures);
        SwitchProfile.Mark("alpha");
        _worldScene?.FollowGraphicsMode();
        SwitchProfile.Mark("world");
        // Before the merge, which swaps the ground meshes the bake reads for their residuals.
        FollowTerrainShadow();
        // After the world's own materials, whose blend verdicts decide what merges.
        _worldMerge?.Follow(enhanced);
        SwitchProfile.Mark("merge");
        FollowShadowDecals();
        _ocean?.Follow();
        _vegetation?.Follow();
        SwitchProfile.Mark("clutter");
        _sky?.CloudField?.FollowGraphicsMode();
        _sky?.FollowGraphicsMode();
        _volumetricClouds?.Follow(enhanced);
        _coverPuffs?.Follow();
        SwitchProfile.Mark("cloudfield");
        _worldLights?.FollowGraphicsMode();
        Effects.InteriorFill.Follow(_interiorFill);
        SwitchProfile.Mark("lights");
        _worldEffectsFactory?.FollowGraphicsMode();
        SwitchProfile.Mark("effects");
        foreach (var rig in _rigs)
        {
            if (rig.Controller?.Dressing.Pass?.Env is { } env)
                EnhancedLook.ApplyEnvironment(env, enhanced, _spec.Look.SkippedPasses);
        }
        SwitchProfile.Mark("cockpit");
        FollowWindStreaks();
        SwitchProfile.Mark("streaks");
        FollowSun();
        SwitchProfile.Mark("zone");
        if (enhanced)
        {
            Drop(_groundShadows);
            _groundShadows = null;
        }
        else if (_groundShadows == null && _worldRoot != null && _projectiles != null)
        {
            BuildGroundShadows();
        }
        FollowSpyglassSun();
        if (_plane != null && BuildsCollision)
        {
            if (enhanced && _scorches == null && Effects.ScorchField.Create() is { } scorches)
            {
                _scorches = scorches;
                _plane.AddChild(scorches);
            }
            else if (!enhanced && _scorches != null)
            {
                Drop(_scorches);
                _scorches = null;
            }
        }
        SwitchProfile.Mark("shadows");
    }

    /// <summary>After the launcher re-dressed the session sun: each cockpit pass re-takes it, then
    /// the zone is written again over them all. ⚠ Keep the zone last. The Environment and sun
    /// writes put back defaults the zone's sky colour, energies and shadow distance overwrite.
    /// </summary>
    public void FollowSun()
    {
        foreach (var rig in _rigs)
            rig.Controller?.Dressing.Pass?.FollowSun();
        _sky?.Weather?.ReapplyZone();
    }

    public override void _Notification(int what)
    {
        // ⚠ Add only NON-CHILD teardown duties here. The whole session subtree hangs under
        // _worldRoot and frees atomically with this node, so a manual null-out is dead code.
        if (what == (int)NotificationExitTree)
        {
            _flightRoster?.ClearMembership();
            // ⚠ Release the lobby's carrier here. A relaunch binds the next session on it, and a
            // carrier still held throws there and leaves the load screen up.
            _wire.Link?.Release();
            // A run that quits inside the session build (the headless probes) never renders a
            // frame, so this is the only place its startup breakdown can still be reported.
            // Idempotent: a session that did render has already emitted and this does nothing.
            _startup?.Emit();
            // A static pointer, not a child: null it so a node outliving this teardown falls back
            // to its raw frame delta. The menu relaunch is a frame later, so the two never race.
            GameClock.Current = null;
            WeatherSight.Clear();
            // Beside the clock, and for the same reason: a static book of this world's nodes would
            // otherwise be the next session's starting membership.
            RenderPoses.Clear();
            // Clears csky_light_count so the next world does not inherit this one's lights;
            // idempotent, and null-guarded (a failed build never set it).
            _worldLights?.Dispose();
            _worldLights = null;
            // The same for the per-view fog table, whose eyes are this session's cameras.
            FogViewTable.Clear();
            // Not a node, so QueueFree cannot reach it. Null-guarded: a failed build already
            // disposed and nulled it, so there is no double free.
            _sessionTextures?.Dispose();
            _sessionTextures = null;
            // Restore the persistent (Launcher-owned) main camera: splitscreen stood it down while
            // the panes rendered, and the launchscreen and the next session expect it current.
            _camera.Current = true;
            // The VR seat is Launcher-owned as well; the origin falls back to that camera.
            if (_rigs.Count > 0)
                _xrRig?.Release(_rigs[0]);
            // The sun is Launcher-owned too, so a splitscreen session's pane default leaves with it.
            FollowPanes(1, leaving: true);
            // A line still open when the session ends leaves no field for the keyboard to type into.
            ScreenKeyboard.Hide(SessionNet.ChatKeyboardOwner);
            // A lab's toggle lasts the flight: the resolved words stand again for the next session.
            VolumetricCloudsSetting.Lookup.Retake();
            GlobalIlluminationSetting.Lookup.Retake();
            // The zone applies' process-wide state, so the next session or lab starts from the defaults.
            WeatherRig.ResetProcessState();
        }
    }

    public override void _Input(InputEvent @event)
    {
        // Ahead of every other handler, so a letter typed into a chat line reaches no debug key,
        // overlay or skip. Only the keys; the pointer stays with whoever reads it.
        if (_wire.Chat is { } chat && @event is InputEventKey key
            && chat.TakeKey(key.Keycode, key.Pressed, (char)key.Unicode))
        {
            GetViewport()?.SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // A cutscene skips on any input, as the original's state core does; a stick's is polled in
        // PollStickSkip. ⚠ Escape is exempt: it is the way out of the session. ⚠ Pads count only
        // where this session reads pads at all, since a pad reports button 0 pressed on arrival.
        if (_cutscene is { Playing: true } && !StartHeld
            && (@event is InputEventKey { Pressed: true, Echo: false, Keycode: not Key.Escape }
                || (!_spec.PadsDisabled && @event is InputEventJoypadButton { Pressed: true })))
        {
            int skipper = SkipperIndex(@event);
            if (_cutscene.Skip(skipper))
            {
                // Named on screen, because with a field of humans the picture ending is one
                // player's decision the others did not make.
                _split?.NoteSkip(skipper);
                return;
            }

            // The skip was declined, so this scene is one the original plays out in full: the same
            // input held fast-forwards it instead (docs/formats/anim-definitions/cutscenes.md).
            _cutscene.NoteHeld(@event);
        }
        // P halts the sim and . steps it one frame, in freecam and the static viewer. ⚠ Do not
        // handle either for flight or the animation lab. Both own their own transport, and in
        // flight both keys belong to the rebindable keymap (. is Yaw Right by default).
        if (!_spec.Kind.AnimLab && !_spec.Kind.Fly && @event is InputEventKey { Pressed: true, Echo: false } clockKey
            && _clock != null)
        {
            if (clockKey.Keycode == Key.P)
            {
                _clock.Halted = !_clock.Halted;
                Log.Info("core", $"{(_clock.Halted ? "clock: halted (P resumes, . steps one frame, hold . to run)" : "clock: running")}");
                return;
            }
            if (clockKey.Keycode == Key.Period)
            {
                _clock.Halted = true;
                _clock.StepOnce();
                _stepHold.Press();
                return;
            }
        }
        if (!_spec.Kind.AnimLab && !_spec.Kind.Fly && @event is InputEventKey { Pressed: false } clockKeyUp
            && clockKeyUp.Keycode == Key.Period)
        {
            _stepHold.Release();
        }
        // Esc (menu-or-quit routing) and the F11/F12 capture keys are the Launcher's: they are
        // meaningful at the launchscreen too, where no session node exists.
        if (_spec.Kind.Fly || _spec.Kind.Freecam || _spec.Kind.AnimLab)
            return; // the FlightController / SpectatorCamera owns the camera; no orbit controls
        _orbit.HandleInput(@event);
    }

    public override void _Process(double delta)
    {
        using var _ = ProcessSiteCost.Enter(ProcessSite.Session);
        // First thing in the frame (ProcessPriority): decide how much sim time this rendered frame
        // is worth, then, when the clock is not realtime, step the physics-driven consumers
        // ourselves, in the tree order Godot's physics tick would have used.
        if (_clock is { } clock)
        {
            if (_stepHold.Tick((float)delta))
            {
                clock.StepOnce();
            }
            clock.BeginFrame(delta);
            // A guest's offset onto host time is walked, not written, so nothing reading a
            // replicated timestamp sees the correction land on one frame. Wall time, so a chat
            // line keeps its ten seconds whatever the sim clock is doing.
            _wire.Advance(delta);
            // The original pumps its radio under the pause screen and a cutscene's hold. The line on
            // air and the queue behind it carry on there (docs/formats/sounds.md).
            if (clock.HeldDt(delta) is > 0f and var heldDt)
            {
                _voices?.Radio?.Tick(heldDt);
            }
            if (clock.ParentDriven)
            {
                DriveParentSimulation(clock);
            }
            // --debug-wash=N: two scripted blend washes to viewer N, red on the first sim frame
            // and white two seconds in, overlapping so the blend and not just the routing is on
            // screen. Sim time, every clock mode; a viewer no pane answers to paints nothing.
            if (_spec.Labs.DebugWash is int washViewer && _debugWashesFired < 2 && _screenFlash != null
                && clock.Time >= _debugWashesFired * 2.0)
            {
                _debugWashesFired++;
                var colour = _debugWashesFired == 1 ? new Color(1f, 0f, 0f) : new Color(1f, 1f, 1f);
                _screenFlash.PlayBlend(washViewer - 1, colour, _debugWashesFired == 1 ? 1f : 0.5f, 5f);
                Log.Info("flight", $"--debug-wash: wash {_debugWashesFired} addressed to viewer {washViewer} of {_screenFlash.PaneCount}");
            }
        }
        PollStickSkip();
        // The startup line goes out on the frame that proves the first one was drawn.
        _startup?.Frame();
        // One step of one deferred crash rig. A mid-flight AI introduction leaves its rig unbuilt
        // so the launch frame carries only what puts the aeroplane in the world; this is where the
        // rest of it lands, on the frames after.
        _flightRoster?.PumpDeferredCrashRigs();
        // Entities switched off as unplaced but since moved off the world origin are put back. ⚠ Poll,
        // never defer once: an OnCall definition can start its motion at any time. Wall time live;
        // --det counts sim time, so a golden restores on the same frame on every machine.
        if (_unplacedWatch != null)
        {
            _unplacedRecheck += _spec.Det && _clock != null ? _clock.FrameDt : delta;
            if (_unplacedRecheck >= 1.0)
            {
                _unplacedRecheck = 0.0;
                if (_unplacedWatch.RestorePlacedEntities() is { Count: > 0 } restored)
                {
                    Log.Info("world", $"world: {restored.Count} entit(y/ies) moved off the origin after all, restored: {string.Join(", ", restored)}");
                }
            }
        }
        _vegetation?.FollowGroundSwitch();
        // Everything below is anchored to *a* camera, so it runs once per rig, one in single
        // player, one per pane in splitscreen (each on that player's own visual layer). See
        // src/Session/World/WeatherRig.cs's Tick.
        _sky?.Weather?.Tick(_rigs);
        if (_rigs.Count > 0)
            _weatherAudio?.Tick(_rigs[0].SkyAnchor.Y);
        // After the weather tick: that is where each rig's dome is re-centred on its camera, and
        // the flare reads the sun node inside it.
        _sky?.TickFlares(delta);
        if (_cloudShadow != null && GodotObject.IsInstanceValid(_cloudShadow) && _sky?.Weather?.SunThroughDust is { } sunShare)
            _cloudShadow.SunShare = sunShare;

        // One mirrored-tile window serves every pane (the union of the rings around each player),
        // so two players at opposite edges both get continued terrain. A no-op until one of them
        // crosses a cell boundary.
        if (_edgeExtender != null || _vegetation?.GroundCoverCards != null)
        {
            _focusPoints.Clear();
            // The window reaches as far as the longest fog any pane writes. Original keeps the base
            // window, and so does --no-fog, whose range is out of reach. A biome's own haze reaches in both modes.
            float fogFar = 0f;
            bool reaches = GraphicsMode.Enhanced || _spec.World.Sky != null;
            foreach (var rig in _rigs)
            {
                _focusPoints.Add(rig.Camera.Position);
                if (reaches && _sky?.Weather?.FogOf(rig.Index).Range.Y is { } far and < 1e6f)
                    fogFar = Mathf.Max(fogFar, far);
            }
            _edgeExtender?.SetReach(fogFar);
            _edgeExtender?.Update(_focusPoints);
            _vegetation?.Update(_focusPoints);
        }

        // ⚠ Last in the frame, and the ONLY call anywhere: a suite that steps the simulation
        // itself must never reach this, so that it always reads the simulation pose
        // (docs/architecture.md, src/Utils/RenderPoses.cs).
        RenderPoses.Draw();
        // After the pose draw, because that is the state this frame renders. The cover the launcher
        // holds over the start comes off on what the player is meant to see, not on the build
        // finishing.
        FirstFrameReady = FirstFrameReady || ShowsFirstRealFrame();
    }

    /// <summary>The realtime clock adapter: request one complete session-simulation step from
    /// Godot's physics tick. Parent-driven modes request their substeps from <see cref="_Process"/>.
    /// </summary>
    public override void _PhysicsProcess(double delta)
    {
        if (delta <= 0.0 || _clock is not { } clock)
            return;
        // Ahead of the mode check: a held start steps the wire from here in every clock mode. The
        // parent-driven loop runs no steps while held.
        bool wireStepped = clock.StartHeld;
        if (wireStepped && !_wire.StepStartHold(clock, delta))
            return;
        if (clock.ParentDriven)
            return;
        // Before the step, never after. Everything below reads world poses, and a follower or a
        // held pose seeded from a drawn one would feed the interpolation back into the simulation.
        RenderPoses.Restore();
        // Before the step, so everything that arrived is already applied when the phases run.
        if (!wireStepped)
        {
            _wire.Step(delta);
        }
        _simulation?.Step((float)delta);
    }

    // BL-451: a --campaign= launch never carries --zeppelins/--generators (FromCampaign resolves
    // before the mission is known), so this peeks both loaders once ResolveSpec has settled
    // Chapter/Mission. Internal, not private, so the campaign-zeppelins suite exercises the exact
    // code the constructor runs rather than a copy of it. See WithCampaignZeppelins for the why.
    internal static SessionSpec ResolveCampaignZeppelins(SessionSpec spec, GameData data)
    {
        if (spec.World.CampaignProfile == null)
        {
            return spec;
        }
        var missionZrdr = data.LoadChapter(spec.World.Chapter, spec.World.Mission).MissionZrdr;
        return spec.WithCampaignZeppelins(
            HasMissionRecords(() => Zeppelins.Load(missionZrdr)),
            HasMissionRecords(() => EnemyGenerators.Load(missionZrdr)));
    }

    /// <summary>Carries out one step of the build the load screen still owes and answers
    /// whether more is left. The wave aeroplanes are that work. They belong to the load, where
    /// there is no frame budget, rather than to the launch frame that needs one.</summary>
    internal bool StepOwedLoad() => _flightRoster?.BuildOrderedAirframe() ?? false;

    /// <summary>Every board's and the pause sheet's way out. A network race says so first. A guest's
    /// word marks its seats left on the host; a host leaving an ended race takes every guest to the
    /// lobby. A lobby host leaving any game before its end does too (<c>NetFlight.Landing</c>).</summary>
    internal void LeaveFlight()
    {
        _raceDirector?.Leave(toLobby: _menuDriven);
        // A career sortie left before its end is a quit: it reports its result as a failure.
        _career?.Quit();
        // A Legends mission left before its end is a failure too; one already decided keeps its outcome.
        if (_legends != null && _campaign?.Result is { } decided)
        {
            OnCampaignMissionEnded(decided);
        }
        else
        {
            EndLegends(met: false, 0, 0, 0, 0, _campaign?.Graph?.Elapsed ?? 0f, quit: true);
        }

        _exitSession();
    }

    /// <summary>The Post-processing word on the world's Environment and each cockpit pass's copy.</summary>
    internal void FollowGrade()
    {
        // The active zone's tuned grade, so a toggle never puts the untuned grade over a tuned zone.
        var tune = _sky?.Weather?.ActiveTune;
        if (_env != null)
            EnhancedLook.ApplyGrade(_env, GraphicsMode.Enhanced, tune);
        foreach (var rig in _rigs)
        {
            if (rig.Controller?.Dressing.Pass?.Env is { } env)
                EnhancedLook.ApplyGrade(env, GraphicsMode.Enhanced, tune);
        }
    }

    /// <summary>The Volumetric Clouds word on the running world: the clouds built while it names a march
    /// resolution and freed while it is off. Freeing them puts the zone switch, whiteout, night, fog and
    /// deck back at once. A move between resolutions keeps the clouds, which read the divisor each frame.</summary>
    internal void FollowVolumetricClouds()
    {
        // The cloud shadows' layer first, so a slab built now reads the clouds layer's shape.
        if (_cloudShadow != null && GodotObject.IsInstanceValid(_cloudShadow))
            _cloudShadow.FollowLayer();
        if (VolumetricCloudsSetting.Enabled && _volumetricClouds == null)
        {
            BuildVolumetricClouds();
        }
        else if (!VolumetricCloudsSetting.Enabled && _volumetricClouds != null)
        {
            // Out of the tree here, so its exit restores the originals and zeroes the ground globals now.
            Drop(_volumetricClouds);
            _volumetricClouds = null;
            Log.Info("world", $"volumetric clouds: removed, the originals restored");
        }
        // After the clouds' restore, which shows every original a cloudless kind hides.
        _coverPuffs?.Follow();
    }

    /// <summary>The Global Illumination word on the world's Environment, then the zone, whose flat ambient
    /// steps aside while SDFGI stands. A cockpit pass's copy keeps GI off (<c>CockpitOverlay</c>). A
    /// standing word moves nothing once <c>SkyLightLive</c> agrees with it.</summary>
    internal void FollowGlobalIllumination()
    {
        bool enhanced = GraphicsMode.Enhanced;
        bool on = enhanced && GlobalIlluminationSetting.Enabled;
        // ⚠ The launcher's Environment outlives a session, and the session's exit clears SkyLightLive
        // (WeatherRig.ResetProcessState). Skipping on the Environment alone leaves the next flight with
        // SDFGI on and no ambient fill, and ground facing away from the sun draws black.
        if (_env == null || (_env.SdfgiEnabled == on && Effects.GlobalIllumination.SkyLightLive == on))
            return;
        Effects.GlobalIllumination.Apply(_env, enhanced);
        _sky?.Weather?.ReapplyZone();
    }

    /// <summary>Hides the original's painted shadow decals while our shadow maps draw: Enhanced, with a
    /// Shadow Quality that casts. A standing ocean is rebuilt over the world as it now draws, since a
    /// decal on the water reads as land in its shore mask.</summary>
    internal void FollowShadowDecals()
    {
        bool hidden = GraphicsMode.Enhanced && ShadowQualitySetting.Sun.Cast;
        if (_worldScene?.FollowShadowDecals(hidden) == true)
            _ocean?.Rebuild();
    }

    private static PlayerRig? RigAt(IReadOnlyList<PlayerRig> rigs, int seat) => seat >= 0 && seat < rigs.Count ? rigs[seat] : null;

    // The --campaign= zeppelin/generator peek's plumbing: true when the loader's list is
    // non-empty, false on an empty (authored [null]) or altogether missing mission file. Both
    // loaders already tolerate [null]; only the "no file at all" case needs the catch.
    private static bool HasMissionRecords<T>(Func<List<T>> load)
    {
        try
        {
            return load().Count > 0;
        }
        catch (IOException)
        {
            return false;
        }
    }

    // A campaign mission has ended and its result is banked (the director records the attempt and
    // saves the profile before raising this). The world stays up for the rest of the frame. The
    // Launcher then frees this session and shows the menu at the debrief, which re-reads the profile
    // this director just wrote.
    private void OnCampaignMissionEnded(CampaignMissionResult result)
    {
        if (_legends != null)
        {
            var attempt = result.Attempt;
            EndLegends(result.Outcome == MissionOutcome.Won, attempt.CompletedMask, attempt.Kills.Sum() + attempt.AceKills.Sum(),
                attempt.Shots, attempt.Hits, attempt.TimeMs / 1000f, quit: false);
            return;
        }

        if (_spec.World.CampaignProfile is not { } profile || _campaignMissionEnded == null)
        {
            return;
        }

        Log.Info("core", $"campaign: {result.Outcome}, handing '{profile}' back to the menu's debrief");
        _campaignMissionEnded(profile, result);
    }

    // A Legends mission's end goes to the career as a sortie ending (phase 6 B11), never to the campaign's debrief. Once.
    private void EndLegends(bool met, int objectives, int kills, int shots, int hits, float elapsed, bool quit)
    {
        if (_legends?.End(met, objectives, kills, shots, hits, elapsed, quit) is not { } ending)
        {
            return;
        }

        Log.Info("core", $"legends: mission {(met ? "met" : "failed")}{(quit ? " by a quit" : "")}, {ending.Result.Planes.Count} plane report(s){(ending.Result.Swap is { } code ? $", the captain swapped by {code}" : "")}");
        _careerSortieEnded?.Invoke(ending);
    }

    // The gang planes' reports read while their aircraft live: the captain's seat, the mission's wingman block, each guest's.
    private void StepLegends() =>
        _legends?.Step(_rigs.Count > 0 ? _rigs[0].Controller : null, _campaign?.Roster.GetValueOrDefault(CampaignDirector.WingmanName),
            seat => seat >= 0 && seat < _seatRigs.Count ? _seatRigs[seat].Controller : null);

    // Every plane that can fly beside a career's player: each human seat's, and the AI wingmen's or the Legends mission's.
    private IEnumerable<FlightController?> CareerWingmen() =>
        (_career?.GangFlight.Wingmen ?? new List<FlightController>()).Append(_campaign?.Roster.GetValueOrDefault(CampaignDirector.WingmanName))
            .Concat(_seatRigs.Select(r => r.Controller));

    // A launch with no menu has nothing to take over on black, so the fade lifts under the pause
    // board. Its Restart rebuilds the sortie and its Exit leaves, as after a crash.
    private void OfferRestartAfterFlyOut()
    {
        _career!.FadeLifted = true;
        _pauseState?.TryToggle(0);
        Log.Info("core", $"career: flown out with no menu to return to, the pause board offers Restart and Exit");
    }

    // What the start cover waits for. An intro owns the eye, so its camera having posed the rigs is
    // the frame. Otherwise it is the flown aeroplane placed under a live rig. A mode with no rig at
    // all (viewer, freecam) has nothing to wait for beyond the built world's first processed frame.
    private bool ShowsFirstRealFrame()
    {
        if (!InSession)
        {
            return false;
        }

        if (_cutscene is { Playing: true })
        {
            return _cutscene.CameraPosed;
        }

        return _rigs.Count == 0 || _rigs[0].Controller != null;
    }

    // Places every rig at the --pos= placement BuildFlightRigs withheld while the intro owned
    // the session. The intro's own handoff (WorldHeld -> false) calls it, done
    // testing the player against the authored spawn. A no-op when nothing was withheld: most
    // WorldHeld(false) calls are an ordinary mid-mission cutscene ending, not this one.
    private void ApplyDeferredSpawnOverride()
    {
        bool applied = false;
        for (int i = 0; i < _rigs.Count; i++)
        {
            string tag = _rigs.Count > 1 ? $"P{i + 1} " : "";
            if (_spawnPicker.TakeDeferredOverride(i, tag) is not { } placement
                || _rigs[i].Controller is not { } pilot)
            {
                continue;
            }

            pilot.Activate(placement.pos, placement.lookAt);
            applied = true;
        }

        if (applied)
        {
            _spawnPicker.ClearDeferredOverride();
            Log.Info("core", $"campaign: --pos= applied at the intro's handoff");
        }
    }

    /// <summary>Every aircraft in the session, the rigs' controllers first and then the AI
    /// planes, in one reused list read fresh on each call. Waves activate and generators spawn
    /// long after the consumers holding this delegate are built. Not to be held across a step.</summary>
    private IReadOnlyList<FlightController> AllAircraft()
    {
        _aircraftScan.Clear();
        foreach (var rig in _rigs)
        {
            if (rig.Controller is { } c)
            {
                _aircraftScan.Add(c);
            }
        }
        _aircraftScan.AddRange(AiPlanes);
        return _aircraftScan;
    }

#pragma warning disable SA1202, SA1204
    // One press of any local seat's HUD mode step, taken by every pane together. The mode is the
    // process's, so the saved word and the next mission follow it; a null store (a --det run) is
    // written nothing. Each pane takes the new mode now and posts its line. Static for the suite
    // that drives two bare seats; kept beside its one caller rather than hoisted.
    internal static HudMode StepHudMode(IEnumerable<FlightHud> panes, OptionsStore? store)
    {
        var mode = HudModeSetting.Cycle(store);
        foreach (var hud in panes)
        {
            hud.SetHudMode(mode);
            hud.PostHudMode(mode);
        }

        return mode;
    }
#pragma warning restore SA1202, SA1204

    private void CycleHudMode() =>
        StepHudMode(_rigs.Select(r => r.Controller).OfType<FlightController>().Select(c => c.PilotHud),
            _spec.Det ? null : OptionsStore.UserOptions());

    // The layout editor over the pressing seat's pane. Every local seat is silenced while it stands,
    // and a --det run saves to no file.
    private void OpenHudLayoutEditor(FlightController pilot) =>
        HudLayoutEditor.Open(pilot, _rigs.Select(r => r.Controller).OfType<FlightController>().ToList(),
            _pauseState, _spec.Det ? null : OptionsStore.UserOptions());

    // Every joined player's aircraft and no AI, in the same reused-list shape as AllAircraft.
    // Read fresh because an airframe swap rebuilds a rig's controller; do not hold across a step.
    // Outside splitscreen the sole entry is the scripted player. ⚠ Over the SEATS, not the panes.
    // A guest flown elsewhere is a human of this mission, read at its interpolated pose. Its
    // wreck is the one its own death report plays here.
    private IReadOnlyList<FlightController> HumanAircraft()
    {
        _humanScan.Clear();
        for (int seat = 0; seat < _seatRigs.Count; seat++)
        {
            // A guest that left is no longer a human of this mission, so nothing waits on it.
            if (_seatRigs[seat].Controller is { } c && !_wire.HasLeft(seat))
            {
                _humanScan.Add(c);
            }
        }

        return _humanScan;
    }

    // Every drawn thing the cloud band's per-object zone gate judges by its own altitude: the
    // session's aircraft, its placed zeppelins and the world's staged props. Same
    // reused-list shape as AllAircraft, read fresh each frame because the rosters change all flight long.
    private IReadOnlyList<Node3D> GatedObjects()
    {
        _gatedScan.Clear();
        _gatedScan.AddRange(AllAircraft());
        _zeppelins?.CollectHosts(_gatedScan);
        _gatedScan.AddRange(_stagedProps);
        return _gatedScan;
    }

    // An Enhanced load's first frame would build every shader's advanced variants alone, 5 to 7 s.
    // Raised before the world's shaders exist, the render thread builds them beside the rest of the load.
    // ⚠ Upload the chapter's textures first: each upload waits on the device lock every variant build holds.
    // Both modes upload them, so a session holds the same textures whichever mode it was launched in.
    private void RaiseAdvancedVariantsEarly(BuildState state)
    {
        if (state.Gamez is not { } gamez || state.Textures is not { } textures)
        {
            return;
        }

        long start = Stopwatch.GetTimestamp();
        textures.DecodeHdAhead(gamez.TextureNames);
        int uploaded = gamez.TextureNames.Count(name => textures.Find(name) != null);
        double uploadMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (GraphicsMode.Enhanced && _xrRig == null && EnhancedLook.WarmAdvancedVariants(this, beforeEnhancedLoad: true))
        {
            // The build holds the main thread until it ends, so the hidden frame is drawn here.
            RenderingServer.ForceDraw(false);
            Log.Info("world", $"advanced variants: raised before the world build, {uploaded} texture(s) uploaded first in {uploadMs:0} ms");
        }
    }

    // The whole warm-up at once, while the load screen is still up (--shader-warmup=load).
    private void WarmShadersNow()
    {
        long start = Stopwatch.GetTimestamp();
        int twins = ShaderTwins.WarmOtherMode();
        int cards = _sky?.CloudField?.WarmOtherMode() ?? 0;
        // The other mode's twins first, so the advanced variants the hidden frame builds cover them.
        bool advanced = EnhancedLook.WarmAdvancedVariants(this);
        Log.Info("world", $"shader warm-up: other mode's twins={twins} cloud_cards={cards} advanced_variants={(advanced ? "hidden frame" : "not owed")} at load ms={Stopwatch.GetElapsedTime(start).TotalMilliseconds:0.0}");
    }

    // Built fresh per session: a launchscreen relaunch replaces _spec wholesale (FromMenu),
    // so these must not be cached across a rebuild.
    private void BuildHelpers()
    {
        var worldRoot = _worldRoot!;
        _liveryResolver = new LiveryResolver(_spec.Aircraft, _paths.DataRoot);
        _spawnPicker = new SpawnPicker(_spec);
        _ambience = new Effects.EffectAmbience();
        _worldEffectsFactory = new WorldEffectsFactory(_spec, worldRoot,
            () => (_rigs.Count > 0 ? _rigs[0].Camera : _camera) is { } cam ? cam.GlobalPosition : Vector3.Zero,
            _ambience, PlayerPositionsSnapshot, AnyPilotFirstPerson);
        _probes = new SessionProbes(_spec, _probeRunner, worldRoot, code => GetTree().Quit(code));
        _sky = new SkyStage(_spec, worldRoot, _camera, _sun, _env, _ambience, _viewers, _rigs, GatedObjects, _xrHead);
        _labs = new InspectionLabs(new InspectionLabs.Inputs
        {
            Spec = _spec,
            WorldRoot = worldRoot,
            Camera = _camera,
            Sun = _sun,
            Env = _env,
            Ambience = _ambience,
            CapturePending = () => _captureDirector.Pending,
            LockCandidates = LockCandidateAircraft,
            BuildsCollision = BuildsCollision,
        });
    }

    private void StartClock()
    {
        // Re-derive every subsystem RNG from the master before anything draws. This session's
        // content is then a function of its master alone, not of how long the previous one ran.
        // The launcher decides that master: held for a pinned run, stepped per sortie otherwise.
        Rng.Reset(_masterSeed, _spec.SeedPinned);
        // One simulation clock per session. --det pins a fixed step, the animation lab is fixed-dt
        // by nature, everything else runs at the wall delta.
        _clock = new GameClock
        {
            Mode = _spec.Det || (_spec.Kind.AnimLab && _captureDirector.Pending) ? GameClock.RunMode.FixedStep
                : _spec.Kind.AnimLab ? GameClock.RunMode.FixedAccum
                : GameClock.RunMode.Realtime,
        };
        GameClock.Current = _clock;
        // ⚠ Never let a fixed-step session's space step. The wall clock paces that step, and each one reorders
        // the tree a ray settles ties by, so two runs of one fight drift apart.
        PhysicsServer3D.SpaceSetActive(GetWorld3D().Space, _clock.Mode != GameClock.RunMode.FixedStep);
        LoadProgress.Report(LoadStep.Scaffold);
    }

    // The rendered views and what they share: the cameras, the draw rules' one viewer set, the wash.
    private void BuildPanes()
    {
        // World cameras outside the cockpit draw at the decoded base, and the viewer's 50 frames
        // a model. A free camera's own angle option replays a cockpit view an F11 line printed.
        _camera.Fov = _spec.Placement.Fov ?? (_spec.Kind.Fly || _spec.Kind.Freecam || _spec.Kind.AnimLab
            ? CameraController.ExternalFovDeg : 50f);
        // One rig per rendered view, before anything camera-anchored is built (the skydome and
        // weather visuals are per-rig). Single player reuses the main-viewport camera.
        BuildRigs(_spec.Kind.Fly ? _spec.Aircraft.Players : 1);
        _wire.BuildSeatRigs(_worldRoot!);
        // ⚠ Do not let a draw-rule consumer re-derive its camera set from _rigs. Every one shares
        // this single registration, so they cannot disagree about what the cameras see.
        _viewers.Bind(_rigs.Count > 0 ? _rigs.Select(r => r.Camera)
            : _camera != null ? new[] { _camera } : System.Array.Empty<Camera3D>());
        // The FBFX_COLOR_FROM_TO wash: one ramp per rendered view, built as soon as the rigs exist
        // so every runtime below takes the same sink. The viewer set goes with it because the
        // routing rule is per pane, and one rig list builds both index-aligned.
        _screenFlash = UI.Boards.ScreenFlash.Build(_rigs.Select(r => r.HudParent), _viewers);
        _worldRoot!.AddChild(_screenFlash);
        _worldEffectsFactory.ScreenFlash = _screenFlash.Play;
    }

    // What a headset flight draws beside the panes: the quads on the head, the markers and the chrome.
    private void DressHeadset()
    {
        if (_xrHead != null)
        {
            BuildHeadQuads();
            // The flight markers in the world and on the head ring, read off the flown pane's HUD.
            _worldRoot!.AddChild(Flight.Rigs.XrMarkers.Build(_xrRig));
            Log.Info("flight", $"stereo: flight markers drawn in the world, off-view ones on a ring on the head");
            // The flown pane's chrome on a panel in the XR origin's frame. Built before any seat's
            // HUD, so every chrome layer is parented there from the start.
            var xrOrigin = _xrRig!.Origin;
            var panel = Flight.Hud.XrHudPanel.Build(() => xrOrigin.GlobalTransform, Flight.Hud.XrCockpit.Live, GetViewport());
            _worldRoot!.AddChild(panel);
            _rigs[0].ChromeParent = panel.Surface;
            if (_spec.Placement.XrTune)
            {
                _worldRoot!.AddChild(Flight.Hud.XrCockpitTuner.Build(panel.Surface, TunedSeat, plane => _swaps.Tuned(RigAt(_rigs, 0), plane)));
            }
        }
        else if (_spec.Placement.XrTune)
        {
            Log.Warn("flight", $"xr tune: --xr-tune needs a headset or --xr-sim, ignoring it");
        }
    }

    private void BuildSmokeScreens()
    {
        // The smoke screens ride the same wash. They read the roster through a closure, since the
        // rigs and the AI planes are both built later than this. A missing player.json falls back
        // to the static image's tunables with a warning rather than aborting the launch.
        SmokeScreenTunables smokeTunables;
        try
        {
            smokeTunables = SmokeScreenTunables.Load(_paths.Data.Zrdr);
        }
        catch (Exception e)
        {
            Log.Warn("flight", $"smoke screen: player.json unavailable ({e.Message}), flying on the image defaults");
            smokeTunables = SmokeScreenTunables.Image;
        }
        var screenFlashSink = _screenFlash!;
        _smokeScreens = new SmokeScreens(smokeTunables, AllAircraft, (playerIndex, colour, weight, duration) =>
        {
            // A guest's seat index is not its pane index, so the wash finds the pane by its pilot.
            for (int i = 0; i < _rigs.Count; i++)
            {
                if (_rigs[i].Controller?.PlayerIndex == playerIndex)
                    screenFlashSink.PlayBlend(i, colour, weight, duration);
            }
        });
        // A fresh list per build: a tag never outlives the session that painted it.
        _beeperTags = new BeeperTags<ICombatAircraft>();
        LoadProgress.Report(LoadStep.Rigs);
    }

    // The Instant Action and career directors, null where the flight is neither.
    private void StartDirectors(BuildState state)
    {
        // A fresh director per build, or null: construction (and its one-InstantActionRuntime ⚠)
        // lives on InstantActionDirector.TryCreate.
        _iaDirector = InstantActionDirector.TryCreate(_spec);
        _career = CareerDirector.TryCreate(_spec.World, _spec.Probes, _spec.Det, _paths.Data.Zrdr, state.ChapterZrdr, _paths.Data.LoadMissionZrdr);
        state.WeatherMission = _career?.Mission.WeatherMission;
        if (_career != null)
        {
            _career.Ended += _careerSortieEnded ?? (_ => Log.Info("core", $"career: no menu to return to, flying on"));
            if (_careerSortieEnded == null)
            {
                _career.FlewOut += OfferRestartAfterFlyOut;
            }
            _career.Mooring.FilmPlaying = () => _cutscene?.Playing == true;
            _career.Mooring.BeginLaunchFilm = () => _cutscene?.BeginScripted(Mooring.LaunchFilm) == true;
            _career.Mooring.EndLaunchFilm = () => _cutscene?.EndScripted();
            _career.Site.BeginDockingFilm = () => _cutscene?.BeginScripted(Site.DockingFilm, skippable: false) == true;
            _career.Site.EndDockingFilm = () => _cutscene?.EndScripted();
            _career.Relaunch.SwapCaptain = spare => _swaps.Relaunch(RigAt(_rigs, 0), spare, string.Empty);
            _career.MissionAnim = _paths.Data.LoadMissionAnim;
            // A co-op career sortie: the host's director decides, a guest's flies its own seat and follows.
            if (_wire.Link is { } careerNet)
            {
                _career.Replicated = !careerNet.IsHost;
                _career.LocalSeat = careerNet.LocalSeat;
                _career.SeatAircraft = seat => seat >= 0 && seat < _seatRigs.Count ? _seatRigs[seat].Controller : null;
                _career.SwapSeat = (seat, spare) => _swaps.Relaunch(RigAt(_seatRigs, seat), spare, $" of seat {seat}");
                _career.BeginSpectate = BeginCampaignSpectate;
                _career.SendWord = word => _wire.World?.SendCareerWord(word);
            }
        }
    }

    private void StartCampaign(BuildState state)
    {
        // The campaign's sibling, on the same "a load failure flies without a mission" contract.
        _campaign = CampaignDirector.TryCreate(_spec.World, _paths.Data.Zrdr, state.MissionZrdr, _wire.CoopWingman, _wire.CoopPersisted);
        if (_campaign is { } campaign)
        {
            // The mission's own WAKEUP_SOUND_GROUP is what cues every campaign track, so the
            // channel is handed over rather than driven from here. The end event is this
            // session's cue to hand the player back to the cabin.
            campaign.Music = _music;
            campaign.MissionEnded += OnCampaignMissionEnded;
            // Losing the aircraft loses the mission; --no-crash-loss keeps the debugging
            // convenience of flying on past a crash.
            campaign.EndsOnPlayerDeath = !_spec.World.NoCrashLoss;
        }

        _legends = _campaign != null && _spec.World.Legends is { } legends
            ? new LegendsFlight(legends, _wire.Link is { IsHost: false } guestLink ? guestLink.LocalSeat : null) { SendWord = word => _wire.World?.SendCareerWord(word) }
            : null;

        // Resolved once here rather than per death: a kill must not reach the disk.
        _pilotName = _campaign?.PilotName
            ?? (_spec.Det ? null : CampaignProfileStore.ForSession(_spec.World.ProfilesDir).LastPlayedPilotName);
    }

    private void HostCutscenes()
    {
        // The cutscene host, before the world build hands it to the animation runtime. Its world
        // hold stops the objectives update as well as the per-step world update (callback 20).
        _cutscene = _spec.Kind.Fly && _spec.Kind.WorldMode ? new CutsceneController() : null;
        if (_cutscene != null)
        {
            // The clock carries the authoritative hold into SessionSimulation; authored animation
            // reads the same fact but remains outside the held session step.
            _cutscene.WorldHeld = held =>
            {
                if (_clock != null)
                {
                    _clock.SimHeld = held;
                }

                _campaign?.HoldForCutscene(held);
                // The handoff (held -> false) is also when a --pos= this cutscene made
                // BuildFlightRigs withhold gets applied. The intro's own progression has then tested
                // the player's pose against the authored spawn it expected all along.
                if (!held)
                {
                    ApplyDeferredSpawnOverride();
                }
            };
            _cutscene.OutOfFlightChanged = held => _campaign?.HoldForOutOfFlight(held);
            // Read live, not captured, because the pane rig is built later in this same build. An
            // intro's first code lands in the animation bootstrap before it exists (BindRigs
            // re-raises this for that episode).
            _cutscene.FillsWindow = fills => _split?.Fill(fills);
            AddChild(_cutscene);
            // Primed now, so a trigger still held from the menu press that launched the mission
            // cannot skip its intro.
            _stickSkip = Sticks.StickSkip.Live();
            _stickSkip.Prime();
            // The mid-mission cutscene trigger, for a story mission and a career sortie's hookup home
            // (CareerDirector.HookOpen), never Instant Action (WorldSession.Options.LandingTriggers).
            // A class hull's hookup is its own hook's approach (Mooring), which these rows never bind.
            if (_campaign != null || (_career?.GangHull != null && _career.GangClass == null))
            {
                _landings = new LandingApproachRuntime();
                AddChild(_landings);
            }

            if (_campaign != null)
            {
                _ladder = new LadderSwitchRuntime();
                AddChild(_ladder);
            }
        }
    }

    // The steps that read the game's files, whose exceptions StartSession catches: the archives, the stage
    // and the flight. Returns false if the session must abort.
    private bool BuildSubject(BuildState state)
    {
        var stageSpan = StartupProfile.Open();
        var sw = Stopwatch.StartNew();
        ShaderTwins.ReleaseUnused();
        LoadArchives(state);
        LoadProgress.Report(LoadStep.Archives);
        // The SOUND archive is scoped to this build everywhere but the lab, whose node owns its
        // disposal. ⚠ Do not scope the TEXTURE archive here: the world runtime bakes puffers
        // all session, so LoadArchives hands it to the session instead.
        using var soundsScope = _spec.Kind.AnimLab ? null : state.Sounds;
        if (!ResolveNodeSubtree(state))
            return false;
        if (!BuildStage(state))
            return false;
        if (!AttachPlaneAndLabs(state))
            return false;
        _sky?.AttachDeck(state);
        _labs!.BuildFreecam(state, _spawnPicker);
        ParkFreecamZeppelin(state);
        if (_labs.Spectator != null)
            _labs.Spectator.ToggleGraphicsMode = _toggleGraphicsMode;
        LoadProgress.Report(LoadStep.WorldStage);
        StartupProfile.Close("stage", stageSpan);
        if (_spec.Kind.Fly)
        {
            BuildFlight(state);
        }

        LoadProgress.Report(LoadStep.PlayerRigs);
        SpawnDebugTrain(state);
        _probes!.Destroy(state, _worldEffectsFactory, _labs?.Spectator);
        _probes.ForceObjective(state, _campaign);
        LogBuildSummary(state, sw);
        return true;
    }

    // A chapter world, the bare stage or a parked aeroplane. Returns false if the session must abort.
    private bool BuildStage(BuildState state)
    {
        if (_spec.World.EmptyStage && _spec.World.Zep != null)
        {
            // The graft goes through the chapter-world path with NodeSubtree set, which is one subtree,
            // no MissionSetup and no clutter. It has a real AnimRuntime, so the damage, targeting
            // and sub-part feeds bind to the airship as they do to a mission's own.
            if (!BuildWorldStage(state))
                return false;
            AttachEmptyStageGrid(state);
        }
        else if (_spec.World.EmptyStage)
        {
            BuildEmptyStage(state);
        }
        else if (_spec.Kind.WorldMode)
        {
            if (!BuildWorldStage(state))
                return false;
        }
        else
        {
            _plane = _labs!.BuildParkedPlane(state, _liveryResolver);
        }

        return true;
    }

    // The flight over the stage, and the cutscene host bound to it.
    private void BuildFlight(BuildState state)
    {
        var rigsSpan = StartupProfile.Open();
        BuildFlightRigs(state);
        StartupProfile.Close("rigs", rigsSpan);
        ApplyDebugSpectate();
        // AFTER the rigs, like the spectate override. A cutscene that started during the
        // world build has nothing to hide until they exist. On a network guest the scripted
        // player is the host's seat 0, not this pane.
        _cutscene?.BindRigs(_rigs, () => AiPlanes,
            _wire.Seats.Count > 0 && _seatRigs.Count > 0 ? _seatRigs[0] : null);
        if (_cutscene != null)
        {
            // The original parks the AI at the start of a mission of every type, before
            // its start list runs. The park comes from the bootstrap definition. Missions
            // only: free flight has no counterpart, so nothing outside a mission is held.
            if (_iaDirector != null || _campaign != null)
            {
                _cutscene.ParkAtMissionStart();
            }

            _cutscene.SwapAirframe = SwapPlayerAirframe;
            // The docking's own ending, the career's hookup home too. Instant Action's rows
            // never raise the code, so an unbound seam is its answer, not a guard here.
            _cutscene.MissionComplete = () =>
            {
                _campaign?.Graph?.NotifyDockingComplete();
                _career?.HookUp();
            };
            // The result is banked the frame the ending lands, which is the frame the
            // leaving hold and its fade start on. This therefore reads true for every ending that
            // landed under a film, whatever raised it.
            _cutscene.EndingLanded = () => _campaign?.Result != null || _career?.LeavingOnHook == true;
            // Read through the field rather than captured: the pool is built by the world
            // phase, which a lab or bench session skips entirely.
            _cutscene.ClearOrdnance = () => _projectiles?.Clear();
        }
    }

    private void SpawnDebugTrain(BuildState state)
    {
        // --debug-train: a train on the generated rail outside a contract, before --destroy so that can kill a car.
        if (_spec.Labs.DebugTrain is { } route && state.WorldRuntime is { } trainWorld && state.WorldScene is { } trainScene
            && state.Gamez is { } trainGamez && trainGamez.Generated() is { Lines.Rail: { } rail })
        {
            float end = rail.Line.Points[^1].Along;
            // A plane-less freecam builds no world-effects runtime, and the stack smoke plays through it.
            _worldEffectsFactory.EnsureWorldEffects(trainGamez, trainScene, state.Textures, state.CrashProgram!, trainWorld);
            Session.Career.Train.Spawn(trainWorld, trainGamez, trainScene, rail, route.ElementAtOrDefault(0), route.Length > 1 ? route[1] : end,
                route.Length > 2 ? route[2] : Session.Career.Train.Speed, Session.Career.Train.Consist, 0);
        }
    }

    // Disposes the archives kept open past the build scope, which nothing owns yet after a failed build.
    // The AnimLab node would own them in the lab case, ReturnToMenu's teardown otherwise.
    private void DropFailedBuild(BuildState state)
    {
        if (state.AnimLabNode == null)
        {
            state.LabTextures?.Dispose();
            state.LabSounds?.Dispose();
        }
        _sessionTextures?.Dispose();
        _sessionTextures = null;
        if (_captureDirector.Pending)
        {
            GetTree().Quit(1);
        }
    }

    // The shadows, clouds and light over the finished stage.
    private void SettleLight(BuildState state)
    {
        FinishFraming(state);
        _fullWorld = state.NodeSubtree == null && (_spec.Kind.Fly || _spec.Kind.Freecam);
        // Before the ocean stage, whose shore mask is baked from what draws.
        FollowShadowDecals();
        // The volumetric clouds hold the zone before the bake, so the sun they aim gets a terrain shadow.
        // A live toggle leaves the new bearing to the on-demand bake (TerrainShadow._Process).
        if (VolumetricCloudsSetting.Enabled && GraphicsMode.Enhanced && _sky?.Weather is { } held)
            held.HoldZone = true;
        var span = StartupProfile.Open();
        FollowTerrainShadow();
        StartupProfile.Close("terrain_shadow", span);
        BuildCloudShadow();
        _labs!.BuildCloudLab(() => _cloudShadow, SetVolumetricCloudsForFlight);
        BuildCoverPuffs();
        BuildWeatherAudio();
        FollowVolumetricClouds();
        if (_fullWorld && _plane != null)
            Effects.MultiMeshEmitterRenderer.DrawUnseen(_plane);
        // An Options apply in the menu reached no session, so the launcher's Environment follows here.
        FollowGlobalIllumination();
    }

    private void BuildOcean(BuildState state)
    {
        var span = StartupProfile.Open();
        if (OceanStage.Eligible(_spec, state.NodeSubtree != null) && _plane != null)
        {
            var ocean = _ocean = new OceanStage(_spec, _plane, _worldScene, _sessionTextures, state.WorldRuntime, () => _surfaceVehicles,
                state.Zrdr, _ambience);
            _labs!.BuildOceanLab(ocean.Saved, ocean.Sea, () => ocean.Ocean, ocean.Apply);
        }
        StartupProfile.Close("ocean", span);
    }

    // The labs over what stands: light, biome, vegetation, course.
    private void BuildWorldLabs(BuildState state)
    {
        if (state.NodeSubtree == null)
            _labs!.BuildLightingLab(state, _sky?.Weather, _liveryResolver, SetGlobalIlluminationForFlight);
        var gamez = state.Gamez;
        if (state.Gamez?.Generated() is { } laid)
            _labs!.BuildBiomeLab(laid.Profile, _restartSession);
        // The labs' ground under the cursor, built on the first ray, so a session that never asks never pays for it.
        var ground = new Lazy<Vector3[]>(() =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var triangles = VegetationGround.Triangles(gamez);
            Log.Info("ui", $"labs: {triangles.Length / 3} ground triangles in {watch.ElapsedMilliseconds} ms");
            return triangles;
        });
        // A generated world's entry and noise mask are not C2's, so its lab would save them over C2's.
        if (_vegetation is { Clutter: { Vegetation: { } vegetation } clutter } stage && gamez.Generated() == null)
        {
            _labs!.BuildVegetationLab(vegetation, stage.Apply, clutter.Mask, stage.Apply,
                p => VegetationGround.LayersAt(gamez, p), (from, dir) => VegetationGround.RayHit(ground.Value, from, dir));
        }
        if (gamez != null)
        {
            _labs!.BuildCourseLab(Courses(), (from, dir) => VegetationGround.RayHit(ground.Value, from, dir));
        }
    }

    // The end of the build: the merge, the warmed shaders, the simulation and the collection.
    private void SettleBuild(BuildState state)
    {
        var span = StartupProfile.Open();
        BuildWorldMerge(state);
        StartupProfile.Close("merge", span);
        span = StartupProfile.Open();
        // By default only once this process has switched. The warm-up costs what one switch does,
        // and a player who never switches would pay it at every load.
        if (_spec.Labs.ShaderWarmup == "load" || (_spec.Labs.ShaderWarmup == "auto" && EnhancedLook.HasSwitched))
            WarmShadersNow();
        _simulation = new SessionSimulation(new SessionSimulationRuntime(this));
        if (_sessionTextures?.ReleaseHdAhead() is > 0 and var untaken)
        {
            Log.Info("world", $"HD decode ahead: {untaken} untaken by the load, dropped");
        }
        if (Mech3.ShaderTwins.WaitWarm() is > 0 and var waited)
        {
            Log.Info("world", $"shader warm-up: the build waited {waited:0} ms for it");
        }
        StartupProfile.Close("shader_warm", span);
        Mech3.ShaderTwins.SaveWarmList();
        // ⚠ Do not drop this collection. Left to the runtime, the build's garbage goes in one blocking pause
        // early in flight, charged to whichever _Process is open (verification PERF-34).
        GC.Collect();
        _startup?.EndBuild();
    }

    // Loads the session's core archives (gamez, textures, sounds, sound defs/groups) and routes the
    // texture/sound archives to whichever owner outlives this build scope.
    private void LoadArchives(BuildState state)
    {
        // --zep= grafts one chapter node onto the empty stage, so it needs that chapter's gamez.
        // The bare stage needs only planes.zbd. Chapter is already the flag's own by here.
        var chapter = state.Chapter;
        // A generated world rewrites its gamez, so it takes a decode of its own, never the cache's.
        Func<GameZ?> gamez = !_spec.Kind.WorldMode && _spec.World.Zep == null ? () => state.Data.Planes
            : _spec.World.GeneratedSeed is { } seed && _spec.World.GeneratedBiome is { } biome ? () => Generated(biome, seed)
            : _decode != null ? () => _decode.Gamez(chapter.Chapter, () => chapter.Gamez)
            : () => chapter.Gamez;

        // A career strike pins its base, with the pins the catalogue (CareerDirector.TryCreate) solves with. A menu
        // contract lays the grid its briefing saved, as the catalogue does.
        GameZ? Generated(string biome, int seed)
        {
            var tiles = SeamTiles.Load(biome);
            bool coast = _spec.World.GeneratedCoast;
            var contract = CareerSorties.ContractFor(_spec.World)?.Contract;
            var models = _spec.Labs.DebugModels is { } named
                ? (named.Length == 0 ? GeneratedModels.Names : named.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                : null;
            var gz = GeneratedWorld.Apply(chapter.FreshGamez?.Invoke(), seed, tiles, GeneratedSites.PinsFor(contract, tiles, coast, seed), coast,
                state.Data.ReadChapterGamez, contract?.Generated?.Grid, models, _career?.Hulls.Select(h => h.Def.Node),
                lit: _spec.World.SkyTime is BiomeProfile.SkyTime.Dusk or BiomeProfile.SkyTime.Night);
            // --debug-lake: F17's reservoir by hand, behind the river's narrowest valley.
            if (_spec.Labs.DebugLake is { } rise && gz?.Generated()?.Lines is { River: { } river } lines)
            {
                var (dam, width) = lines.Narrowest(river, rise);
                var lake = lines.Flood(dam, dam.Water + rise);
                Log.Info("world", $"--debug-lake: dam at ({dam.At.X:0},{dam.At.Y:0}) {dam.Along:0} m down the river, valley {width:0} m across at {rise:0} m, level {lake.Level:0.0} m, {lake.Wet.Count(w => w)} samples flooded");
            }
            return gz;
        }

        // ⚠ Do not defer this to the flight audio below: the animation bootstrap builds the world's
        // ambient SOUND_NODE emitters and needs the archive while it runs.
        var archives = SessionArchives.OpenFor(
            _spec.Kind.AnimLab ? ArchiveIntent.Lab : ArchiveIntent.Session,
            gamez, state.Chapter.Textures, state.Data.Sounds, state.Zrdr, state.Mute);
        state.Gamez = archives.Gamez;
        state.Textures = archives.Textures;
        if (state.Gamez?.Generated() is { } generated)
        {
            GeneratedWorld.AddTextures(state.Textures, generated, state.Data.ReadChapterTextures);
        }
        state.Sounds = archives.Sounds;
        state.SoundDefs = archives.SoundDefs;
        state.SoundGroups = archives.SoundGroups;
        state.TexturesOutliveBuild = archives.TexturesOutliveBuild;
        state.SoundsOutliveBuild = archives.SoundsOutliveBuild;
        // ⚠ Keep the texture archive open past this build scope; the data-driven crash bakes its
        // effect puffers lazily. The lab owns its copy, every other mode hands it to the session.
        if (_spec.Kind.AnimLab)
        {
            state.LabTextures = archives.Textures;
            state.LabSounds = archives.Sounds;
        }
        else
        {
            _sessionTextures = archives.Textures;
        }
    }

    // --course=: the course (a lobby host's word, else the library's winning file), its run and its
    // gate motion. A course this launch cannot fly fails the build, since the Danger Zones in its
    // place would pass for it. A command line quits with exit 1; a menu launch leaves MenuRefusal
    // for the menu to show.
    private bool ResolveCourse()
    {
        _courseRun = null;
        if (_spec.Kind.Course is not { } wanted)
        {
            return true;
        }

        string? refusal = _spec.Kind.CourseRefusal;
        if (refusal == null)
        {
            var library = Courses();
            var course = _wire.LobbyCourse is { } held
                ? Course.FromWord(held(), wanted, out string error)
                : library.Load(wanted.Chapter, wanted.Name, out error);
            if (course == null)
            {
                refusal = error;
            }
            else if (_wire.Link != null && !Net.RaceStandingMessage.Carries(course.Sequence.Count))
            {
                refusal = Lines.Format("shell.course_too_long", course.Sequence.Count, Net.RaceStandingMessage.MaxZones);
            }
            else if (SeatFields.CoursePlaneRefusal(_spec.Aircraft, _spec.Match, course) is { } planes)
            {
                refusal = planes;
            }
            else if (StuntMission.ForCourse(course) is not { } run)
            {
                refusal = Lines.Text("shell.course_empty");
            }
            else
            {
                // A lobby guest keeps the host's course in its game folder, never over a same-named file.
                if (_wire.LobbyCourse != null && _wire.Link is { IsHost: false })
                {
                    library.SaveIfAbsent(course);
                }

                run.GateMotion = (g, t) => CourseMotion.Offset(course.Gates[g], t);
                _courseRun = run;
                return true;
            }
        }

        if (_menuDriven)
        {
            MenuRefusal = Course.RefusalText(wanted.Chapter, wanted.Name, refusal);
            Log.Warn("flight", $"course {wanted.Chapter}/{wanted.Name}: {refusal}; back to the menu");
            return false;
        }

        Log.Error("flight", $"--course={wanted.Chapter}/{wanted.Name}: {refusal}; refusing the launch");
        GetTree().Quit(1);
        return false;
    }

    private CourseLibrary Courses() => _courses ?? CourseLibrary.ForLaunch(_paths.DataRoot, _spec.Det);

    // --node=<cs_name>: resolve the request against the chapter gamez BEFORE anything is built, so
    // a miss reports its candidates and quits instead of half-building a world. Returns false if
    // the session must abort. ⚠ Match on the source name, never the Godot node name, which is
    // sanitized and auto-renamed; duplicates are normal, so the first match builds.
    private bool ResolveNodeSubtree(BuildState state)
    {
        // --zep= is the same subtree build under another name: the record's hull instead of a node
        // the user named, so the graft borrows this resolution rather than repeating it.
        if (_spec.World.Zep is { } zep)
        {
            var zepMatches = WorldBuilder.MatchNodes(state.Gamez, zep.Record);
            if (zepMatches.Count == 0)
            {
                var zepNear = WorldBuilder.SuggestNodes(state.Gamez, zep.Record, NodeSuggestCap);
                Log.Warn("world", $"--zep: '{zep.Record}' matches no node in {zep.Chapter}'s gamez ({state.Gamez.Nodes.Count} nodes)");
                if (zepNear.Count > 0)
                {
                    Log.Warn("world", $"--zep= candidates containing '{zep.Record}': {string.Join(", ", zepNear)}");
                }
                _sessionTextures?.Dispose();
                _sessionTextures = null;
                GetTree().Quit();
                return false;
            }
            state.NodeSubtree = zepMatches[0];

            // A duel of two originals builds the second from the same mission's gamez.
            if (_spec.World.ZeppelinDuel is { } duel && WorldSpec.OriginalZeppelin(duel.B) is { } second && second.Record != zep.Record
                && WorldBuilder.MatchNodes(state.Gamez, second.Record) is [var extra, ..])
                state.ExtraSubtree = extra;
            Log.Info("world", $"--zep='{zep.Chapter}/{zep.Mission}:{zep.Record}' grafting '{zepMatches[0].Name}'#{zepMatches[0].Index} onto the empty stage");
            return true;
        }
        if (_spec.World.NodeName == null || !_spec.Kind.WorldMode)
            return true;
        var matches = WorldBuilder.MatchNodes(state.Gamez, _spec.World.NodeName);
        if (matches.Count == 0)
        {
            var near = WorldBuilder.SuggestNodes(state.Gamez, _spec.World.NodeName, NodeSuggestCap);
            Log.Warn("world", $"--node='{_spec.World.NodeName}' matches no node in {_spec.World.Chapter}'s gamez ({state.Gamez.Nodes.Count} nodes)");
            if (near.Count > 0)
            {
                Log.Warn("world", $"--node= candidates containing '{_spec.World.NodeName}': {string.Join(", ", near)}");
            }
            else
            {
                Log.Warn("world", $"--node= no name in {_spec.World.Chapter} contains '{_spec.World.NodeName}' either, run the full world with --debug-names to read names off the objects");
            }
            _sessionTextures?.Dispose();
            _sessionTextures = null;
            GetTree().Quit();
            return false;
        }
        state.NodeSubtree = matches[0];
        var labels = new List<string>();
        foreach (var m in matches)
        {
            labels.Add($"{m.Name}#{m.Index}");
        }
        Log.Info("world", $"--node='{_spec.World.NodeName}' matched {matches.Count} node(s): {string.Join(", ", labels)}");
        if (matches.Count > 1)
        {
            Log.Warn("world", $"--node='{_spec.World.NodeName}' is ambiguous, building the first ({state.NodeSubtree.Name}#{state.NodeSubtree.Index}); name a unique node or pick by eye from the list above");
        }
        return true;
    }

    // --stage=empty: no gamez, no mission, no animation program, just a flat collidable ground
    // plane under a grid drawn in code. Flight, weapons and colliders work; nothing else is built.
    private void BuildEmptyStage(BuildState state)
    {
        long mark = StartupProfile.Mark();
        var stage = EmptyStage.Build(collision: _spec.Kind.Fly || _spec.Labs.ForceCollision, arena: _spec.Kind.Versus);
        StartupProfile.Record("world", mark);
        _plane = stage.Root;
        _stageArena = stage.Arena;
        state.MeshInstances = stage.MeshInstanceCount;
        state.Colliders = stage.ColliderCount;
        state.What = "empty stage";
    }

    // --zep=: the graft's ground. The same grid and collidable plane the bare stage builds, added
    // beside the subtree rather than as the subject, since on this path _plane is the airship and
    // AttachPlaneAndLabs joins that one.
    private void AttachEmptyStageGrid(BuildState state)
    {
        long mark = StartupProfile.Mark();
        var stage = EmptyStage.Build(collision: _spec.Kind.Fly || _spec.Labs.ForceCollision);
        StartupProfile.Record("world", mark);
        _worldRoot!.AddChild(stage.Root);
        state.MeshInstances += stage.MeshInstanceCount;
        state.Colliders += stage.ColliderCount;
        state.What += " on the empty stage";
    }

    // Builds the chapter world through WorldSession and binds its animation program, then the
    // per-view steps that read it back: node-name framing, the damage/effects-test probes, the
    // shared selection + node/damage labs, unplaced-entity hiding, the map-edge extender, per-rig
    // weather and the --anim-lab stage. Returns false if the session must abort.
    // ⚠ WorldSession does not add its Root to the tree; the AddChild(_plane) below owns that.
    private bool BuildWorldStage(BuildState state)
    {
        // AI voice lines are first reached at runtime, after the sound archive closes, so their
        // clips must join the prewarm set now. ⚠ Prewarm the mission roster's own accents, not the
        // whole voice bank; a mission without a roster prewarms none.
        IReadOnlyCollection<string>? voiceClips = null;
        if (_spec.Kind.Fly && state.NodeSubtree == null
            && state.SoundDefs is { } voiceDefs && state.SoundGroups is { } voiceGroups)
        {
            // Accents assigned outside the roster (--ai=…:accent=N, the Instant Action actors) join
            // the roster set. Their clips are first reached at runtime too, so an unprewarmed
            // accent would be a silent pilot.
            var extraAccents = new List<int>();
            if (_spec.Aircraft.AiPlanes is { } aiEntries)
            {
                foreach (var entry in aiEntries)
                {
                    if (entry.Accent is { } accent)
                    {
                        extraAccents.Add(accent);
                    }
                }
            }
            if (_iaDirector is { } iaVoice)
            {
                extraAccents.AddRange(InstantActionRuntime.VoiceAccentIds(iaVoice.Runtime.Def));
            }
            // So does each bot seat's militia accent, and each network seat's chosen pilot.
            extraAccents.AddRange(_wire.Seats.Select(s => s.BotAccent).OfType<int>());
            var seatPilots = _wire.Seats.Select(s => UI.Menu.PilotVoices.SpeakerFor(s.Voice))
                .OfType<int>().ToList();
            voiceClips = CombatVoice.SessionPrewarmNames(
                state.Zrdr, state.MissionZrdr, voiceDefs, voiceGroups, extraAccents, seatPilots);
        }
        RaiseAdvancedVariantsEarly(state);
        var worldOtherSpan = StartupProfile.Open();
        var session = WorldSession.Build(
            new WorldSession.Options
            {
                Chapter = _spec.World.Chapter,
                Mission = _spec.World.Mission,
                Zrdr = state.Zrdr,
                Interp = state.Data.Interp,
                MissionZrdr = state.MissionZrdr,
                ChapterZrdr = state.ChapterZrdr,
                ChapterAnim = () => state.Chapter.ChapterAnim,
                MissionAnim = () => state.Chapter.MissionAnim,
                Decode = _decode,
                Patterns = () => _liveryResolver.Patterns,
                EffectsParent = _worldRoot!,
                // The one instance the weather rig publishes to and the player's own effects read.
                // Without it the world's emitters hold the camera-less still-air null object, which
                // runs neither the authored distance fade nor either of its culls.
                ArchiveEmitterFactory = (textures, parent) =>
                    new Effects.PufferEmitterFactory(textures, parent, _ambience),
                // The PLAYER_RANGE fallback for a runtime with no PlayerPositions wired: player 1's
                // camera, resolved per call because none of those cameras exist yet here.
                PlayerPosition = () => (_rigs.Count > 0 ? _rigs[0].Camera : _camera) is { } cam
                    ? cam.GlobalPosition
                    : Vector3.Zero,
                // Every pane camera is a 3D audio listener, so the world is heard from the nearest
                // of them (Display.SplitScreen). Same set as the rigs, for the debug log's column only.
                ListenerPositions = () =>
                {
                    if (_rigs.Count == 0)
                        return _camera is { } cam ? new[] { cam.GlobalPosition } : System.Array.Empty<Vector3>();
                    var positions = new Vector3[_rigs.Count];
                    for (int i = 0; i < _rigs.Count; i++)
                        positions[i] = _rigs[i].Camera.GlobalPosition;
                    return positions;
                },
                // ⚠ Measure EXECUTION_BY_RANGE and PLAYER_RANGE from the aircraft, not the camera.
                // The chase camera trails far enough behind to eat most of a 50 m radius.
                PlayerPositions = FieldPositionsSnapshot,
                // PLAYER_1ST_PERSON: any pilot in Cockpit or Nose. There is one world runtime for
                // every pane, so in splitscreen the condition is "someone is in a cockpit", the
                // per-pane reading needs per-pane runtimes and is E41's filed splitscreen item.
                FirstPersonView = AnyPilotFirstPerson,
                // The world lights' own nearest-viewer budget, the draw-rule seam A3
                // promoted, so a light beside player 4's pane stays lit even while player 1 is
                // far from it. Single player: one entry, same as every other _viewers consumer.
                LightViewerPositions = () => _viewers.Positions(),
                // Resolved on the spec: the damage-test census, --collision's overlay and
                // --debug-damage's collider count all need real bodies in a non-fly harness.
                Collision = BuildsCollision,
                DebugAnim = _spec.Labs.DebugAnim,
                AnimLod = _spec.Look.AnimLod,
                DebugDzPaths = _spec.Labs.DebugDzPaths,
                NoClutter = _spec.Look.NoClutter,
                DebugClutterFlag = _spec.Look.DebugClutterFlag,
                HiddenAlpha = _spec.Look.HiddenAlpha,
                ClutterTemplates = _spec.Look.ClutterTemplates,
                // ⚠ Do not set these by hand; they come from LoadArchives's ArchiveIntent. The
                // textures belong to the session so the runtime keeps a live PufferFactory; the
                // sounds do not, being a `using` of this build outside the lab.
                TexturesOutliveBuild = state.TexturesOutliveBuild,
                SoundsOutliveBuild = state.SoundsOutliveBuild,
                VoiceClipNames = voiceClips,
                // The mission's own WAKEUP_SOUND_GROUP/COMPLETED_SOUND_GROUP names, which the anim
                // program never references (D33). A class hull, a hull's hits, a generated model and a
                // generated world's train come after the build, so their sounds are prewarmed too.
                ExtraPrewarmNames = [.. _campaign?.Script.SoundGroupNames() ?? [], .. Session.World.ZeppelinRigger.SoundNames, Effects.HullHitSounds.MetalSource, .. GeneratedModels.SoundNames,
                    .. state.Gamez.Generated() == null ? [] : new[] { Session.Career.Train.RunningSound, Session.Career.Train.DerailSound }],
                // The lab's quiet stage: ambient playback deferred to its A toggle, staged templates
                // relocated onto the call site. Safe this early, since a quiet-stage bootstrap
                // dispatches only RESET_STATEs and never consults it.
                AutoStart = !_spec.Kind.AnimLab,
                PlacesCalledTemplates = _spec.Kind.AnimLab,
                // The world's dice, RANDOM_WEIGHT verdicts, SOUND_GROUPS picks, crash-debris
                // scatter, in every mode, not just the lab.
                RuntimeSeed = Rng.IntSeedFor(Rng.Anim),
                // --node=: one subtree instead of the whole world (null = the full build).
                NodeSubtree = state.NodeSubtree,
                ExtraSubtree = state.ExtraSubtree,
                // The cutscene seam, wired before the bootstrap because an intro definition raises
                // its codes the instant startanims starts it, long before a rig exists.
                Cutscenes = _cutscene != null ? CutsceneWorldNames : null,
                LandingTriggers = _landings != null,
                ScriptedFilms = _career != null,
                AdmitAnims = _career == null ? null : _career is { GangHull: { } moored, GangClass: null } ? Mooring.HookupAnimsOf(moored) : Mooring.HookAnims,
                AdmitFrom = _career is { HookMission: { } mooring }
                    ? (mooring, () => _paths.Data.LoadMissionAnim(_spec.World.Chapter, mooring))
                    : null,
                PlanesGamez = state.Data.Planes,
                CallbackHost = _cutscene != null ? _cutscene.Host : null,
                // No owner named: the opening cutscene has no triggering human, so the episode is
                // the scripted player's, which is what the intro has always meant.
                TriggerOwner = _cutscene is { } host ? anim => host.Own(anim) : null,
                // The weather rig is built after the world, and the intro's fog fires inside the
                // bootstrap, so the event is held until the rig has applied its zone.
                FogStateSink = fog => _sky?.TakeFogState(fog),
            },
            state.Gamez, state.Textures, state.Sounds, state.SoundDefs, state.SoundGroups);
        StartupProfile.Close("world_other", worldOtherSpan);
        _plane = session.Root;
        var builder = session.Builder;
        state.CloudDeck = session.CloudDeck;
        // The deck's other lit variant, built beside it, the weather rig swaps it in above the
        // cloud band (WorldBuilder.CloudDeckUndimmedMeshes).
        state.DeckUndimmedMeshes = builder.CloudDeckUndimmedMeshes;
        // Owned by the session so a teardown drops the previous world's lights.
        _worldLights = session.Lights;
        // Under Enhanced every burning emitter lights its surroundings; on the faithful path no
        // emitter registers, so the source submits nothing.
        _worldLights?.AddSource(_ambience.SubmitFires);
        // A generated town's street lamps light the ground at dusk and night; by day none was built lit.
        if (session.Models is { } models)
            _worldLights?.AddSource(models.SubmitLamps);
        state.CrashProgram = session.Program;
        state.WorldScene = session.Builder.Scene;
        _worldScene = session.Builder.Scene;
        _stagedProps = session.StagedProps;
        state.WorldRuntime = session.Runtime;
        state.Water = session.Water;
        _interiorFill = Effects.InteriorFill.Build(state.Gamez, session.Runtime);
        // The mission's craters, which need world colliders both to find the terrain a round struck
        // and to cut that terrain's own trimesh. Owned by the session, so they last exactly as long
        // as the mission does and a new launch starts on uncratered ground.
        state.Craters = BuildsCollision ? new CraterField(session.Root) : null;
        // The enhanced scorch marks over those carves, a remake-only layer: null on the faithful
        // path, where the field, its decal pool and its texture are never built at all.
        _scorches = BuildsCollision ? Effects.ScorchField.Create() : null;
        state.Scorches = _scorches;
        if (_scorches != null)
            session.Root.AddChild(_scorches);
        // After the bootstrap: an intro definition has already raised its codes, and this is where
        // the host picks up the two nodes it drives.
        _cutscene?.BindWorld(session.Runtime, session.Aircraft);
        state.Aircraft = session.Aircraft;
        state.StagedAircraftMeshes = session.Aircraft?.MeshInstances ?? 0;
        state.Landings = session.Landings;
        state.Pickups = session.Pickups;
        if (_career != null && state.Gamez?.FindByName("world1") is { HasArea: true } area)
        {
            // A win with no hookup ends at the map's edge (CareerDirector.WayOut).
            _career.MapArea = new Rect2(Mathf.Min(area.AreaLeft, area.AreaRight), Mathf.Min(area.AreaTop, area.AreaBottom),
                Mathf.Abs(area.AreaRight - area.AreaLeft), Mathf.Abs(area.AreaBottom - area.AreaTop));
        }

        if (_cutscene != null && _landings != null)
        {
            _cutscene.HostDefinitions(session.LandingCutsceneAnims);
            _landings.Bind(session.Runtime, session.Landings, _cutscene, () => _seatRigs);
            _ladder?.Bind(session.Runtime, _cutscene, () => _seatRigs, session.Pickups);
            if (_career != null)
            {
                _career.Mooring.HookArmed = _landings.Armed > 0;
                Log.Info("core", $"career: {_landings.Armed} hookup row(s) armed on the gang's zeppelin{(_career.Mooring.HookArmed ? "" : ", so no hookup ends this sortie and no ferry fee is charged")}");
            }
        }
        // The screen wash. Set here rather than inside WorldSession for the same reason the
        // contact mask below is: the overlay is a session-owned surface and WorldSession builds
        // runtimes for the test harness too, where there is no session to own one.
        session.Runtime.ScreenFlash = _screenFlash != null ? _screenFlash.Play : null;
        // Ground contact for the world's own do_intersections bodies. Set here, not inside
        // WorldSession, because the mask is a flight-layer constant and the runtime is the
        // animation layer. Left at 0 in a collider-less build, which is the whole fallback.
        if (BuildsCollision)
        {
            session.Runtime.ContactMask = CollisionLayers.World;
            // Bound to the ONE surface-id read, so a landing piece, a round's impact and a
            // wingtip graze cannot disagree about what they hit.
            session.Runtime.SurfaceIsWater = body => ProjectilePool.SurfaceIsWater(body as Node);
        }

        // F13 / --debug-ainets, the patrol nets and their live leashes (src/Launch/InspectionLabs.cs).
        // Chapter-scoped data, so the --node= partial stage skips it with the rest of the dressing.
        if (state.NodeSubtree == null)
        {
            _labs!.BuildAiNetsOverlay(state, _plane, () => AiPlanes, () => _netTrailers,
                _spec.World.GeneratedSeed != null ? () => _career?.Nets ?? Array.Empty<AiNet>() : null);
        }

        // --node=: the built subtree's WORLD-frame box. ⚠ Do not read it from GlobalTransform (the
        // subtree is not in the scene tree yet) or from the gamez child_bbox, which is stored in
        // the node's own frame.
        if (state.NodeSubtree != null && WorldBuilder.DetachedWorldAabb(session.Root) is { } box)
        {
            state.NodeAabb = box;
            Log.Info("world", $"node stage: '{state.NodeSubtree.Name}'#{state.NodeSubtree.Index} built, {builder.MeshInstanceCount} mesh instance(s), centre=({box.GetCenter().X:0},{box.GetCenter().Y:0},{box.GetCenter().Z:0}) size=({box.Size.X:0.#},{box.Size.Y:0.#},{box.Size.Z:0.#})");
        }
        else if (state.NodeSubtree != null)
        {
            Log.Warn("world", $"node stage: '{state.NodeSubtree.Name}'#{state.NodeSubtree.Index} built no geometry at all, it is a group node; the camera framing has nothing to aim at");
        }

        // The probes that end the session over the world just built (src/Launch/SessionProbes.cs).
        if (_probes!.RunWorldProbes(state, session, _worldEffectsFactory, _camera))
            return false;

        // The shared selection and its node and world damage labs, built now so the anim lab below
        // can bind its camera follow (src/Launch/InspectionLabs.cs).
        _labs!.BuildWorldLabs(state, session, _worldEffectsFactory);

        // ⚠ Do not move this earlier: every mechanism that places or hides a world entity must have
        // run, so that anything still on the world origin is content this mission never placed.
        // Switched off at once; _Process polls RestorePlacedEntities for what a motion moves.
        _unplacedWatch = builder;
        if (builder.HideUnplacedEntities() is { Count: > 0 } unplaced)
        {
            Log.Info("world", $"world: {unplaced.Count} unplaced entit(y/ies) left at the origin, switched off: {string.Join(", ", unplaced)}");
        }

        // Map-edge continuation: a rolling window of mirrored terrain tiles that follows the plane
        // past the map boundary. On in --fly and in static weathered views; ⚠ leave it off for
        // plain orbit viewing, which is an honest view of the data.
        if (_spec.Kind.Fly || _spec.Kind.Freecam || _spec.Look.SkyZoneExplicit)
        {
            long edgeMark = StartupProfile.Mark();
            // Block depth is per chapter (A/B'd against the original); --map-edge-block= overrides
            // it, which is why the spec keeps it nullable rather than pre-defaulted.
            int block = _spec.Look.MapEdgeBlock ?? WorldPartitionGrid.DefaultBlockCells(_spec.World.Chapter);
            _edgeExtender = builder.CreateEdgeExtender(session.Clutter, block, _spec.Look.MapEdgeRepeat,
                census: _spec.Probes.DumpTileGrid);
            StartupProfile.Record("edge", edgeMark);
            if (_edgeExtender != null)
            {
                _plane.AddChild(_edgeExtender);
                _edgeExtender.SetForest(session.Forest);
                _edgeExtender.SetWater(session.Water);
                Log.Info("world", $"map edge: rolling tile window active, block {_edgeExtender.BlockCells} cell(s), {(_edgeExtender.RepeatInsteadOfMirror ? "repeat" : "mirror (NOT what the original does)")}");
            }

            if (_probes!.DumpTileGrid(_edgeExtender))
                return false;
        }
        _vegetation = new VegetationStage(_spec, _plane, _sessionTextures, session.Clutter, _edgeExtender, session.Dressing, session.Stones, session.Trees, session.Builder.Scene.Ground);
        if (session.Forest != null)
            _labs!.BuildForestLab(session.Forest, () => _rigs.Count > 0 ? _rigs[0].Controller?.Mouse : null);
        // The sky step: the weather rig, its domes and decks' zone, the cloud field and banks, then
        // the lens flare over them (src/Launch/SkyStage.cs).
        _sky!.Build(state, builder);
        state.MeshInstances = builder.MeshInstanceCount + state.StagedAircraftMeshes;
        state.Colliders = builder.ColliderCount;
        // Read after the domes, since C1's daytime sky layer is a horizon child.
        if (builder.ScrollingModelCount > 0)
            Log.Info("world", $"texture scroll: {builder.ScrollingModelCount} model(s) animating UVs");
        // The evidence that the authored render flags reached the materials, a night chapter
        // reporting 0 self-lit models means they did not.
        Log.Info("world", $"model flags: {builder.UnlitModelCount} self-lit (lighting: false), {builder.UnfoggedModelCount} unfogged (fog: false)");
        // The per-polygon second material pass. A declined count above zero means a
        // sprite/facade mesh carried one and it was dropped, never observed in this install.
        if (builder.OverlayPassSurfaceCount > 0 || builder.OverlayPassDeclinedCount > 0)
            Log.Info("world", $"overlay passes: {builder.OverlayPassSurfaceCount} surface(s) built, {builder.OverlayPassDeclinedCount} polygon(s) declined");
        // The evidence that SHOW_BACKFACE reached the colliders: a build with collision on that
        // reports no one-sided faces is back to the old blanket two-sided flag.
        if (builder.CollisionSidedness.Count > 0)
        {
            var classes = builder.CollisionSidedness
                .Select(kv => $"{(kv.Key.Length == 0 ? "default" : kv.Key)} {kv.Value.OneSided}/{kv.Value.OneSided + kv.Value.TwoSided}");
            Log.Info("world", $"collision sidedness: one-sided faces per class {string.Join(", ", classes)}; {builder.CollisionBackToBackPairs} back-to-back pair(s)");
        }
        // C3's skydome cloud cards, and nothing else in the install: the tripwire if the
        // absent-and-undrawn rule ever reaches a chapter that ships the texture.
        if (builder.UndrawnPolygonCount > 0)
            Log.Info("world", $"undrawn polygons: {builder.UndrawnPolygonCount} dropped (texture absent from game data)");
        state.What = $"chapter {_spec.World.Chapter} world";

        // The animation debugger (--anim-lab): the lab node owns the clock and the
        // transport; the world above is its quiet stage (AutoStart=false, reset states
        // and mission setup applied, nothing playing until A or --play-anim).
        if (_spec.Kind.AnimLab)
        {
            _labs!.BuildAnimLabStage(state, session, _spawnPicker, _liveryResolver, _masterSeed);
        }
        return true;
    }

    // Joins the built subject to the tree, then the labs shared by every mode that observes it: the
    // world selection/node/damage labs, the viewer's mesh lab, the marker overlay and the weapon
    // lab. Returns false if the session must abort.
    private bool AttachPlaneAndLabs(BuildState state)
    {
        _worldRoot!.AddChild(_plane);
        // The labs shared by every mode that observes the subject join after it does.
        _labs!.AttachLabs(state, _plane);
        // --weapon-test, the parked bench, ends the session here (src/Launch/SessionProbes.cs).
        return !_probes!.RunWeaponBench(state, _plane, _camera);
    }

    // --fly (and --stunt): builds every rendered rig's aircraft (model, loadout, HUD, audio,
    // stunt/crash hookup) over the session-wide flight data loaded once above the per-player loop.
    // The per-player body lives in its own HumanFlightAdapter.
    /// <summary>Decodes every sound the weapons catalogue binds, at the <c>LOOPED</c> flag its play
    /// site asks for (<see cref="WeaponDefs.SoundCues"/>). A name may be a <c>SOUND_GROUPS</c>
    /// group, whose members are picked at random per shot, so every member decodes.
    /// ⚠ Silent on a miss: a per-chapter archive legitimately lacks weapons another chapter uses,
    /// and the report that matters is the one at the point of use.</summary>
    private void PrewarmWeaponSounds(BuildState state, WeaponDefs weaponDefs)
    {
        if (state.Sounds is not { } archive || state.SoundDefs is not { } soundDefs)
        {
            return;
        }
        long mark = StartupProfile.Mark();
        int decoded = 0;
        foreach (var (name, looped) in weaponDefs.SoundCues())
        {
            foreach (string member in ExpandSoundGroup(name, state.SoundGroups))
            {
                if (soundDefs.TryGetValue(member, out var def)
                    && archive.Find(def.WavName, looped, warn: false) != null)
                {
                    decoded++;
                }
            }
        }
        StartupProfile.Record("prewarm", mark);
        Log.Info("sound", $"weapons prewarm: {decoded} stream(s) decoded before the archive closed");
    }

    // A cue name is either a SOUND_GROUPS group or a plain definition. Mirrors WorldSounds.Prewarm's
    // expansion, including the dialogue chains a group can carry.
    private IEnumerable<string> ExpandSoundGroup(string name, Dictionary<string, SoundGroup>? groups)
    {
        if (groups == null || !groups.TryGetValue(name, out var group))
        {
            yield return name;
            yield break;
        }
        foreach (var (member, _) in group.Members)
        {
            yield return member;
        }
        foreach (var chain in group.Chains)
        {
            foreach (string line in chain)
            {
                yield return line;
            }
        }
    }

    /// <summary><c>--freecam --zeppelin=</c>: the class's hull parked ahead of the camera, broadside on, in its owner's
    /// colours. Nothing drives it: it stands still, stowed and shut.</summary>
    private void ParkFreecamZeppelin(BuildState state)
    {
        if (!_spec.Kind.Freecam || _spec.World.ZeppelinClass is not { } name || state.WorldRuntime is not { } world || _worldRoot == null)
            return;
        var owner = Session.Career.Factions.Shipped.Of(_spec.World.ZeppelinOwner ?? OppositionStage.FlaggedZeppelinOwner);
        var parent = world.WorldRoot ?? _worldRoot;
        var hull = owner == null || !ZeppelinCatalogue.Shipped.Classes.TryGetValue(name, out var cls) ? null
            : name == Session.Career.CargoHull.Node ? Session.Career.CargoHull.Build(parent, world, owner, _sessionTextures)
            : Session.Career.CargoHull.Build(cls, parent, world, owner, logo: Session.Career.CargoHull.LogoOf(owner, _sessionTextures));
        if (hull == null)
        {
            Log.Warn("world", $"--zeppelin={name}: no such class, owner or model, no hull is built");
            return;
        }

        var eye = _camera.GlobalTransform;
        var ahead = new Vector3(-eye.Basis.Z.X, 0f, -eye.Basis.Z.Z).Normalized();
        hull.GlobalTransform = new Transform3D(Basis.LookingAt(ahead.Cross(Vector3.Up), Vector3.Up), eye.Origin + (ahead * OppositionStage.FlaggedZeppelinAheadM));
        Log.Info("world", $"--zeppelin={name}: parked in {owner!.Id}'s colours at ({hull.GlobalPosition.X:0},{hull.GlobalPosition.Y:0},{hull.GlobalPosition.Z:0})");
    }

    // The flight over the finished stage. ⚠ Do not reorder the steps. A later one reads what an earlier
    // one built, and draws of one random stream follow each other across them.
    private void BuildFlightRigs(BuildState state)
    {
        var flight = new FlightBuild();
        LoadAirframes(state, flight);
        BuildBoards(flight);
        PlanSpawns(state, flight);
        LoadWeapons(state, flight);
        BuildProjectiles(state, flight);
        BuildWorldEffects(state, flight);
        OpenModes(state, flight);
        ChooseStarts(state, flight);
        GatherAircraftResources(state, flight);
        ArmSurfaceVehicles(state, flight);
        BindWorld(state, flight);
        BindSeats(flight);
        BuildRoster(state, flight);
        SeatTheBoards(state, flight);
        BuildFlightLabs(state, flight);
        WireRace(flight);
        WireDogfight(flight);
        WireSeats(flight);
        AimIncomingFire(flight);
        OpenRadio(state, flight);
        BuildActors(state, flight);
        BuildSquadrons(state, flight);
        BuildClassHulls(state, flight);
        BuildZeppelins(state, flight);
        BuildGenerators(state, flight);
        PlaceEmplacements(state, flight);
        ArmObjectives(state, flight);
        WireWorldLinks(state, flight);
        BuildReadouts(state, flight);
        NameFlight(state, flight);
    }

    // The radio the later steps speak through, and what every aeroplane of the flight is built from.
    private void LoadAirframes(BuildState state, FlightBuild flight)
    {
        flight.Voices = _voices = new SessionVoices(_spec.Aircraft, _spec.Match, _paths.Data.Zrdr, _worldRoot!, _rigs, _seatRigs, _wire.Seats,
            onWire: _wire.Link != null);
        long mark = StartupProfile.Mark();
        // On the empty stage the session gamez IS planes.zbd (there is no chapter world). ⚠ Unless
        // --zep= grafted a chapter node on: the session gamez is then that chapter's. The aircraft
        // then come from the game data's planes model, as everywhere else.
        flight.PlanesGamez = _spec.World.EmptyStage && _spec.World.Zep == null
            ? state.Gamez
            : state.Data.Planes ?? throw new FileNotFoundException("the game data holds no planes.zbd");
        StartupProfile.Record("gamez", mark);
        flight.Airframes = new AirframeStats(state.Zrdr);
        // Splitscreen puts several own-ship engine stacks in one mix, so an equal-power scale.
        flight.MixGain = 1f / Mathf.Sqrt(_rigs.Count);
    }

    private void BuildBoards(FlightBuild flight)
    {
        // The launchscreen's join flow binds the pads; a CLI launch derives them
        // from the connected roster instead.
        flight.PadAssignment = _menuPads ?? Pads.AssignPads(_rigs.Count);
        // Ahead of the rigs, because the assembler hands both to the per-pane stunt board.
        _pauseState = new PauseState { Overlay = _wire.Link != null };
        _worldRoot!.AddChild(new SessionSoundPause(this, _pauseState, _music));
        _boards = new SessionBoards(new SessionBoards.Inputs
        {
            Spec = _spec,
            MenuDriven = _menuDriven,
            Exit = LeaveFlight,
            Restart = _restartSession,
            WorldRoot = _worldRoot!,
            Rigs = _rigs,
            NetSeats = _wire.Seats,
            PauseState = _pauseState,
            PadAssignment = flight.PadAssignment,
            PauseOptions = _pauseOptionsFactory,
            LockCandidates = LockCandidateAircraft,
            Zrdr = _paths.Data.Zrdr,
            Messages = _paths.Data.Messages,
            Rimage = _paths.Data.Rimage,
            DataRoot = _paths.DataRoot,
            CareerOrders = _careerOrders,
        });
        flight.Boards = _boards;
        if (_menuPads != null)
            Pads.LogPads(_menuPads);
    }

    // Where every seat starts, and what an Instant Action mission forces on it.
    private void PlanSpawns(BuildState state, FlightBuild flight)
    {
        // One livery RNG for the session, so P1..P4 draw distinct colours from one
        // stream and --paint-seed reproduces the whole field.
        flight.PaintRng = _liveryResolver.NewPaintRng();
        // Instant Action: the mission's own scenario key, and the aircraft it forces on every human
        // (src/Session/InstantAction/InstantActionDirector.cs), null for any other launch.
        flight.IaRuntime = _iaDirector?.Runtime;
        string iaScenario = _iaDirector?.Scenario ?? _spec.World.Scenario;
        flight.IaPlaneOverride = _iaDirector?.PlayerPlaneOverride();
        // One spawn list for the session; each player takes the next index (wrapping).
        _spawnPicker.ScenarioOverride = flight.IaRuntime != null ? iaScenario : null;
        // The world build has already run the intro's own animation bootstrap, so
        // _cutscene.Playing is settled before the player's spawn is chosen. Only a campaign intro
        // withholds --pos=. Every other --pos= flight keeps landing on it immediately.
        _spawnPicker.WithholdOverrideForCutscene = _campaign != null && _cutscene is { Playing: true };
        // A team Dogfight walks its teams' blocks of the whole table instead of the free-for-all's.
        _spawnPicker.SeatTeams = VersusDirector.SpawnTeams(_spec.Kind, _spec.Match, _wire.Seats);
        // A course flies from its start point alone. The spawn, every rerun and every respawn land
        // there through the list walk, on the Instant Action start state. A career sortie likewise, a guest in its slot. A generated world
        // starts over its middle at the biome's altitude: the chapter's own spawns stand on ground the biome may bury.
        flight.SpawnList = _courseRun?.Course is { } flownCourse ? new List<SpawnPoint> { flownCourse.Start }
            : _career is { } careerStart ? careerStart.SeatStarts(_seatRigs.Count)
            : _spec.World.GeneratedBiome is { } startBiome && BiomeProfile.Named(startBiome) is { } over
                ? new List<SpawnPoint> { new(new Vector3(GeneratedWorld.CentreOf(over).X, over.SpawnAltitude, GeneratedWorld.CentreOf(over).Y), 0f) }
            : _spawnPicker.LoadSpawnList(state.MissionZrdr, iaScenario);
        flight.SpawnBase = _spawnPicker.ChooseSpawnBase(flight.SpawnList);

        // A career seat takes its own entry. The draw above stays, so no later roll moves.
        if (_career != null)
        {
            flight.SpawnBase = 0;
        }
        _spawnPicker.PlanTeams(flight.SpawnList, flight.SpawnBase);
    }

    // The weapons catalogue, the stock loadouts, the shakes and the turret table, loaded once.
    private void LoadWeapons(BuildState state, FlightBuild flight)
    {
        var mark = StartupProfile.Mark();
        flight.Messages = state.Data.Messages;
        flight.WeaponDefs = WeaponDefs.Load(state.Zrdr, flight.Messages);
        // Decode the catalogue's own sounds while the archive is open. Nothing else covers them,
        // since weapons.json names them, not the anim program. Every one is first reached in flight
        // from a trigger pull or an impact, long after the build scope closes.
        PrewarmWeaponSounds(state, flight.WeaponDefs);
        flight.StockLoadouts = StockLoadouts.Load();
        flight.ShakeDefs = ShakeDefs.Load(state.Zrdr);
        // The ai.zrd turret table. A missing/broken file costs the gunners, not the session.
        // The weather's cut, unlike night's, depends on where each watcher and target fly, so every notice check reads it live.
        float weatherSight = CareerDirector.WeatherSightOf(_spec.World);
        WeatherSight.Set(weatherSight, Weather?.Mission?.WeatherCeiling);
        if (weatherSight != 1f && WeatherSight.Ceiling is { } ceiling)
        {
            Log.Info("core", $"career: {BiomeProfile.NameOf(_spec.World.Weather)}, every pilot, turret and flak gun under {ceiling:0} m or watching one there notices at {weatherSight * 100f:0} % of its range");
        }

        try
        {
            flight.TurretDefs = TurretDefs.Load(state.Zrdr);
            if (_spec.World.GeneratedBiome != null)
            {
                flight.TurretDefs.AddNest(flight.WeaponDefs, PlaneStats.Load(state.Zrdr, AircraftSpec.DefaultPlane).GunRefireSeconds);
            }

            // Every gun of the session, carried, emplaced, zeppelin-mounted or flak, reads this one copy.
            float sight = CareerDirector.SightOf(_spec.World);
            flight.TurretDefs.ScaleDetection(sight);
            if (sight != 1f)
            {
                Log.Info("core", $"career: a night sortie, every pilot, turret and flak gun notices a target at {sight * 100f:0} % of its range");
            }
        }
        catch (Exception e)
        {
            Log.Warn("weapons", $"turrets: ai.zrd unavailable, no turret gunners: {e.Message}");
        }
        StartupProfile.Record("zrdr", mark);
    }

    // The one shared projectile pool and its sinks (src/Launch/ProjectileStage.cs). Every player's guns
    // fire into it, since projectiles live in the shared world. It reuses the session archives and the
    // world gamez, so rockets get their flyout bodies.
    private void BuildProjectiles(BuildState state, FlightBuild flight)
    {
        flight.Projectiles = _projectiles = ProjectileStage.Build(state, new ProjectileStage.Inputs
        {
            WorldRoot = _worldRoot!,
            Ambience = _ambience,
            WeaponDefs = flight.WeaponDefs,
            Viewers = _viewers,
            Lights = _worldLights,
            Scorches = () => _scorches,
            MixGain = flight.MixGain,
            PlayerPositions = PlayerPositionsSnapshot,
            FirstPersonView = AnyPilotFirstPerson,
            CockpitViewOfPilot = PilotInCockpitView,
            BeeperTags = _beeperTags,
            ScreenFlash = _screenFlash,
        });

        // The original's per-frame ground shadow, one quad under every aircraft. Roster and rigs
        // are read fresh, so waves are covered and each pane's own pilot takes the player's shape
        // there. Enhanced graphics mode builds nothing here and casts real shadow maps instead.
        BuildGroundShadows();

        // The smoke screens' own smoke, wired here rather than at their construction because the
        // chapter's textures and anim program are only resolved this far into the build. Same
        // program as the rockets' flyout trails: missile_puffers carries generate_smokescreen too.
        if (_smokeScreens != null)
        {
            var smokeEmitters = new SmokeScreenEmitters(state.CrashProgram?.Defs, state.Textures,
                _worldRoot!, _ambience);
            _smokeScreens.Emitters = smokeEmitters.Create;
        }
    }

    // The world-effects runtime: one per session, rendering the impact and destruction puffers
    // the world runtime cannot. ⚠ Go through EnsureWorldEffects, never construct it directly,
    // or a later --destroy= or damage-lab demand on the same session builds a second one.
    private void BuildWorldEffects(BuildState state, FlightBuild flight)
    {
        if (state.WorldScene != null && state.WorldRuntime != null)
        {
            // A class hull's parts die in effects of our own, whose roots and sprites a shipped chapter does not hold.
            if (_career != null || _spec.World.ZeppelinClass != null || _spec.World.Traffic)
            {
                GeneratedEffects.Stage(state.Gamez);
                state.Gamez.TablesGrew();
                GeneratedModels.AddTextures(state.Textures, GeneratedEffects.Stems);
            }

            flight.WorldEffects = _worldEffectsFactory.EnsureWorldEffects(state.Gamez, state.WorldScene,
                state.Textures, state.CrashProgram!, state.WorldRuntime, flight.Projectiles); // the rigs' graze reaction plays through the same runtime
        }

        // After EnsureWorldEffects, which tells the pool which impact names that runtime plays.
        var modelMark = StartupProfile.Mark();
        int warmedModels = flight.Projectiles.PrewarmModels(flight.WeaponDefs.All);
        StartupProfile.Record("weapon_models", modelMark);
        Log.Info("weapons", $"projectiles: pre-warmed {warmedModels} flyout/impact model(s) in {System.Diagnostics.Stopwatch.GetElapsedTime(modelMark).TotalMilliseconds:0} ms");
    }

    // The stunt run or the match the flight is flown for, and the marks its panes draw.
    private void OpenModes(BuildState state, FlightBuild flight)
    {
        (flight.StuntZones, flight.Race, flight.CourseVisuals) = LoadStuntRun(state);

        // Dogfight (--vs): built here, before the rigs, for the reason Race is. HumanFlightAdapter
        // binds every pane's VersusStatusLine to this one instance. The score/respawn plumbing that
        // feeds it Downed reports runs only once every rig exists (WireDogfight).
        _dogfight = VersusDirector.TryCreate(_spec.Kind, _spec.Match, new VersusDirector.Field
        {
            Net = _wire.Link,
            NetSeats = _wire.Seats,
            SeatRigs = _seatRigs,
            Panes = _rigs,
            Strings = flight.Messages,
            ClockTime = () => _clock?.Time ?? 0.0,
            NetClock = _wire.Clock,
        }, state.Zrdr, _wire.TeamNames);
        flight.VersusMatch = _dogfight?.Match;
        // The original's HUD bitmap font, loaded once and shared across panes. Null when the rimage
        // atlas is absent, and its consumers are then simply not built.
        flight.HudFont = HudFont.Load(_paths.Data.Rimage);

        // The gun aiming reticle's pipper: the game's own impact_point.png, loaded once
        // and shared across panes (it carries its own alpha, no colour-keying). Null (no file)
        // simply omits the reticle.
        flight.ReticleTex = ImpactReticle.LoadTexture(_paths.Data.Rimage, "impact_point");
    }

    private void ChooseStarts(BuildState state, FlightBuild flight)
    {
        // ⚠ No --det bypass on this arm, unlike the race arm below. A story mission has one
        // PLAYER_INIT, so the plain walk stacks the whole field on it
        // (docs/architecture.md, ## src/Session/Roster/StartGrid.cs).
        bool coopCampaign = _spec.World.CampaignProfile != null && _seatRigs.Count > 1;
        // ⚠ Choose the spawn placement ONCE, by picking an implementation here, never by a runtime
        // flag inside one. A --det race stays byte-identical because the shared start is not built.
        // It cannot move up beside new SpawnPicker, which runs before `race` is settled.
        flight.FlightStarts = coopCampaign
            ? new StartGrid(_spawnPicker, GroundSampler(), CampaignRosterPlan.AircraftStarts(
                state.Zrdr, state.ChapterZrdr, state.MissionZrdr,
                state.WorldRuntime is { } gridWorld ? name => gridWorld.FindNodes(name) : null,
                _campaign?.WingmanNode))
            : flight.Race != null && !_spec.Det ? new SharedSpawnStarts(_spawnPicker, GroundSampler())
            : _spawnPicker;
        // ⚠ No count under --det, the shared start's rule: a scripted run and every pinned golden
        // stay byte-identical because no count is ever begun. A race opens on its own count.
        flight.RerunCount = flight.StuntZones != null && !_spec.Det ? StartCount.Rerun : null;
        flight.FirstCount = flight.RerunCount == null ? null
            : flight.Race != null ? StartCount.Opening(StuntRaceDirector.ReadySeconds) : flight.RerunCount;
        flight.RaceLink = _raceDirector?.Link;
    }

    private void GatherAircraftResources(BuildState state, FlightBuild flight)
    {
        var airframes = flight.Airframes;
        flight.Aircraft = new AircraftAssemblyResources
        {
            PlanesGamez = flight.PlanesGamez,
            StatsFor = airframes.StatsFor,
            AiStatsFor = airframes.AiStatsFor,
            CamParamsFor = airframes.CamParamsFor,
            PaintRng = flight.PaintRng,
            WeaponDefs = flight.WeaponDefs,
            WeaponMessages = flight.Messages,
            StockLoadouts = flight.StockLoadouts,
            TurretDefs = flight.TurretDefs,
            Shakes = flight.ShakeDefs,
            HudFont = flight.HudFont,
            ReticleTex = flight.ReticleTex,
            Textures = state.Textures,
            Zrdr = state.Zrdr,
        };
    }

    // The surface hulls and the shared pool, each given to the other.
    private void ArmSurfaceVehicles(BuildState state, FlightBuild flight)
    {
        var projectiles = flight.Projectiles;
        // Ensured here, before the roster reads it, rather than left to the later mode-ship/
        // generator spawn sites. Those cache-check the same field, so this only moves WHEN the
        // runtime is first built, not whether it is built twice.
        flight.SurfaceVehicles = EnsureSurfaceVehicles(state);
        // The pool holds the session's live rosters (aircraft, world emplacements), and the hulls
        // are the rest of the engine's VehicleList. A turret gunner sees this pool and nothing
        // else, so without it a gun's candidate list is the aircraft half of the pool alone.
        projectiles.SurfaceVehicles = flight.SurfaceVehicles;
        // The same reasoning for the third pool: a gun standing beside a hostile mission structure
        // has nothing else to see it through.
        projectiles.Structures = state.WorldRuntime?.Destructibles;
        if (flight.SurfaceVehicles != null)
        {
            // The other direction: a hull's own gun scans through the pool and fires through it,
            // and resolves the weapon id its def authors against the same catalogue everything
            // else uses. Without both, hulls build unarmed (docs/org/aiPilot.md).
            flight.SurfaceVehicles.Projectiles = projectiles;
            flight.SurfaceVehicles.Weapons = flight.WeaponDefs;
            // A hull's gun voice hangs on the world's own sound node, the home a world
            // emplacement's takes. The animation runtime memoizes the
            // lookups inside the subtree a hull is built from.
            flight.SurfaceVehicles.Voices = state.WorldRuntime?.Sounds is { } hullVoiceHome
                ? new GunVoiceHome(hullVoiceHome, state.Sounds, state.SoundDefs,
                    PlayerPositionsSnapshot)
                : null;
        }
    }

    private void BindWorld(BuildState state, FlightBuild flight)
    {
        flight.World = new FlightWorldBindings
        {
            Ambience = _ambience,
            Projectiles = flight.Projectiles,
            HumanPositions = PlayerPositionsSnapshot,
            MovingHulls = () => _zeppelins?.Hulls,
            ChapterZrdr = state.ChapterZrdr,
            BiomeNight = _spec.World.SkyTime == BiomeProfile.SkyTime.Night,
            MissionZrdr = state.MissionZrdr,
            Gamez = state.Gamez,
            WorldScene = state.WorldScene,
            WorldRuntime = state.WorldRuntime,
            WorldEffects = flight.WorldEffects,
            SurfaceVehicles = flight.SurfaceVehicles,
            TouchdownDefs = _worldEffectsFactory.TouchdownDefs,
            CrashProgram = state.CrashProgram,
            Sounds = state.Sounds,
            SoundDefs = state.SoundDefs,
            SoundGroups = state.SoundGroups,
            // Read through the field: the radio is built after these bindings, and a session
            // with none never ducks.
            VoiceDuck = new EngineVoiceDuck(() => _voices?.Radio?.OnAir != null, AudioMix.EffectsGain),
            DebugCollision = state.DebugCollision,
            // Read through the field rather than captured by value: the rig is built after these
            // bindings, and a zone apply rewrites the band while the mission runs.
            FogRange = rigIndex => _sky?.Weather?.FogOf(rigIndex).Range ?? Vector2.Zero,
            WashWeight = rigIndex => _screenFlash?.BlindingFor(rigIndex)?.Weight ?? 0f,
            // The session's race flag, keyed off the race itself and not off the pane count. A
            // network race that builds a StuntRace takes the same presence rules.
            Racing = flight.Race != null,
        };
    }

    private void BindSeats(FlightBuild flight)
    {
        flight.Seats = new HumanRosterBindings
        {
            RigCount = _seatRigs.Count,
            NetSeats = _wire.Seats,
            SeatLeft = _wire.HasLeft,
            SeatFit = _wire.SeatFit,
            SeatBuild = _wire.SeatBuild,
            MixGain = flight.MixGain,
            PadAssignment = flight.PadAssignment,
            PauseState = _pauseState!,
            StuntBoard = flight.Boards.BuildSoloStuntBoard,
            CourseScores = () => ScoreStore.ForSession(_spec.World.ScoresPath, _spec.ScoresThrowaway),
            ToggleGraphicsMode = _toggleGraphicsMode,
            CycleHudMode = CycleHudMode,
            EditHudLayout = OpenHudLayoutEditor,
            RecenterHeadset = _xrRig is { } xrRig ? () => xrRig.Recenter("the recenter action") : null,
            SpawnList = flight.SpawnList,
            SpawnBase = flight.SpawnBase,
            StuntZones = flight.StuntZones,
            RerunCount = flight.RerunCount,
            FirstStartCount = flight.FirstCount,
            MenuSounds = flight.RerunCount != null ? MenuSounds() : null,
            Race = flight.Race,
            RaceFeed = flight.RaceLink != null ? flight.RaceLink.Feed : null,
            VersusMatch = flight.VersusMatch,
            Rigs = _seatRigs,
            InstantActionPlayerPlaneNode = flight.IaPlaneOverride,
            InstantActionActive = flight.IaRuntime != null,
            // A networked career sortie seats every human on the player's team, as campaign co-op does.
            Coop = _spec.Match.Coop || (_spec.World.Career && _wire.Link != null),
            SmokeScreens = _smokeScreens,
        };
    }

    // The roster, and the aeroplane of every human seat.
    private void BuildRoster(BuildState state, FlightBuild flight)
    {
        // A guest's roster arrives only in StartSession, so the co-op guests are folded in here.
        var rosterSpec = _wire.Link != null ? _spec.WithCoopGuests(_wire.Seats) : _spec;
        if (rosterSpec.Match.CoopGuests > 0)
        {
            Log.Info("core", $"co-op: enemy aircraft hulls x{Flight.Hangar.Difficulty.CoopGuestFactor(rosterSpec.Match.CoopGuests):0.0#} for {rosterSpec.Match.CoopGuests} guest(s)");
        }

        flight.Roster = new FlightRoster(FlightRosterPolicy.From(rosterSpec, _spyglassOn, CareerDirector.SightOf(rosterSpec.World),
                seat => CareerSorties.BonusOf(rosterSpec.World.FeltRatings(seat), CareerTunes.Default)), _liveryResolver,
            new CrashRigFactory(_spec, _worldRoot!, _ambience, _worldEffectsFactory.Pools) { AirBlasts = () => _worldEffectsFactory.AirBlasts }, _worldRoot!, flight.Aircraft, flight.World, flight.Seats,
            flight.FlightStarts);
        var rosterBuild = flight.Roster.BuildPlayers(_seatRigs);
        state.MeshInstances += rosterBuild.MeshInstances;
        state.What += rosterBuild.SummarySuffix;
    }

    // What waits for the built seats: the course gates, the pause sheet, the cockpit passes, the spyglass.
    private void SeatTheBoards(BuildState state, FlightBuild flight)
    {
        var courseVisuals = flight.CourseVisuals;
        if (courseVisuals != null)
        {
            // Any racer's touch cuts the one shared course pylon in every pane, and any rerun stands
            // them whole. A remote seat's touch arrives over the race link, drawn and never scored.
            courseVisuals.FollowSeats(_seatRigs, flight.Race?.Racers.Count ?? 1).ShowPaneCues(_rigs);
            if (flight.RaceLink != null)
            {
                flight.RaceLink.TouchShown = courseVisuals.Cut;
            }
        }
        // One shared PauseState on every rig: any human pauses everybody, and only the pauser may
        // resume. The whole-window board covers every pane; single player uses the same path.
        flight.Boards.BuildPause(new SessionBoards.PauseSheetInputs
        {
            Campaign = _campaign,
            InstantAction = _iaDirector?.Runtime,
            Teamed = VersusDirector.SeatTeams(_spec.Kind, _wire.Seats) != null,
            World = state.WorldRuntime,
            Wingmen = _career != null || _legends != null ? CareerWingmen : null,
        }, RestartOffered ? Rerun : null);
        BuildCockpitPasses();
        FollowSpyglassSun();
    }

    private void BuildFlightLabs(BuildState state, FlightBuild flight)
    {
        var airframes = flight.Airframes;
        var iaOverride = flight.IaPlaneOverride;
        // The damage lab in flight (F19), bound to P1's real damage (src/Launch/InspectionLabs.cs).
        _labs!.BuildFlightDamageLab(state, _rigs, () => airframes.StatsFor(iaOverride ?? HumanFieldPlanes.PlaneFor(_spec.Aircraft, 0)),
            () => _career?.GangFlight.RepairCaptain());

        // --canopy-holes= gives struck glass from the spawn frame on. A scripted cockpit shot need
        // not wait on an AI burst and a 0.3 draw. Every human pane, a splitscreen canopy being per
        // pilot, and through the cue's own ledger, so a later round picks up where this left off.
        if (_spec.Aircraft.CanopyHoles is { } holes)
        {
            foreach (var rig in _rigs)
            {
                rig.Controller?.PresetCanopyHoles(holes);
            }
        }

        // The weapon lab in flight, bound to player 1's held aircraft.
        _labs!.BuildWeaponLab(state, _rigs, flight.WeaponDefs);

        // The sound lab over the flight, under --sound-lab alone.
        _labs!.BuildSoundLab(state, _rigs);
    }

    private void WireRace(FlightBuild flight)
    {
        var boards = flight.Boards;
        // The board's Restart is Rerun's: a new window in place, or a rebuilt Instant Action
        // mission.
        if (_raceDirector is { } raceDirector)
        {
            var zoneNames = flight.StuntZones!.Zones.Select(z => z.Description).ToList();
            string context = $"{_spec.World.Chapter}   ·   {PlaneRoster.ScenarioLabel(_spec.World.Scenario)}";
            raceDirector.Wire(new StuntRaceDirector.WireInputs
            {
                FirstCount = flight.FirstCount,
                Rerun = Rerun,
                BuildBoard = role => boards.BuildRaceBoard(raceDirector.Race, zoneNames, context, Rerun,
                    role.Networked ? StuntRaceBoard.NetworkExitLabel(_menuDriven || role.Posed, !role.Guest) : null,
                    role.Guest ? StuntRaceBoard.WaitingForHost : null),
                WorldRoot = _worldRoot!,
                SpectatorCameras = _spectatorCameras,
                // Read at the handoff: the world link is wired after the race.
                SeatPresence = (seat, inPlay) => _wire.World?.SendSeatPresence(seat, inPlay),
            });
        }
    }

    // Dogfight (--vs): the match's scoring, respawn rotation and lives, fed by every rig's
    // Downed report once every rig exists (src/Session/World/VersusDirector.cs).
    private void WireDogfight(FlightBuild flight)
    {
        if (_dogfight is { } dogfight)
        {
            // The host's lobby decides the ending for every machine, so a guest follows its host's
            // word (NetFlight.LandsOnScores), which already decided whether this landing is set.
            var toScores = LandsInMenu ? _versusLobbyLanding : null;

            // The match's shared board, its R the director's rematch, its winner the end line's. A
            // guest's board says why it offers no Restart, except in Zeppelin vs Zeppelin, where each
            // machine's own Restart takes it to the lobby. Every board waits out the end's hold.
            var board = toScores == null
                ? flight.Boards.BuildDogfightBoard(dogfight.Match, $"{_spec.World.Chapter}   ·   {PlaneRoster.ScenarioLabel(_spec.World.Scenario)}",
                    dogfight.Restart,
                    dogfight.RematchIsTheHosts && _spec.Match.MissionType != DogfightMissionType.ZeppelinVsZeppelin ? VersusBoard.HostCallsTheRematch : null,
                    () => dogfight.DecidedWinner)
                : null;
            dogfight.Wire(new VersusDirector.WireInputs
            {
                Spawns = _spawnPicker,
                SpawnList = flight.SpawnList,
                SpawnBase = flight.SpawnBase,
                SpawnListName = _spawnPicker.ScenarioOverride ?? _spec.World.Scenario,
                ReportDeath = _wire.ReportDeath,
                ToLobby = _menuDriven ? _exitSession : null,
                LandOnScores = toScores,
                RaiseBoard = board == null ? null : board.Raise,
            });
        }
    }

    // What a network seat answers for, and the scores. It runs after the match and after the rigs.
    private void WireSeats(FlightBuild flight)
    {
        // Fire, hit, damage and death over the wire. It runs after the match so a death report
        // has a scorer to reach, and after the rigs so every seat carries its router.
        _wire.WireCombat(flight.WeaponDefs, flight.Projectiles, _dogfight);

        // And where a downed seat comes back, which runs after the match for the same reason: the
        // rotation it is granted from is built there.
        _dogfight?.WireSpawns();

        // The match clock, its limits and its ending, last of the three. It hands a guest's match
        // over to the host, so the match has to stand first.
        _dogfight?.WireMatchState();
        // The in-flight chat, once every local seat has its aeroplane to take the keys from.
        _wire.WireChat(flight.Messages);
        AttachScores(flight.Race, flight.Messages);
    }

    // --incoming: the incoming-fire test rig, a phantom shooter on every pilot's six. Both
    // cues and the shield are then reachable with one player, no AI gunner needed.
    private void AimIncomingFire(FlightBuild flight)
    {
        if (_spec.Aircraft.IncomingPass is float incomingPass)
        {
            var incoming = new IncomingFire(flight.Projectiles, flight.WeaponDefs, incomingPass, _spec.Aircraft.IncomingWeapon);
            foreach (var rig in _rigs)
                if (rig.Controller != null)
                    incoming.AddTarget(rig.Controller);
            _worldRoot!.AddChild(incoming);
            _incomingFire = incoming;
            Log.Info("weapons", $"--incoming: rounds {incomingPass:0.0} m off every player's track{(_spec.Aircraft.IncomingWeapon != null ? $" ({_spec.Aircraft.IncomingWeapon})" : " (their own gun)")}");
        }
    }

    private void OpenRadio(BuildState state, FlightBuild flight)
    {
        var flightRoster = flight.Roster;
        // The roster shares the session data the human field was built from, so later AI spawns
        // works from here on, at build or at any later sim step.
        _flightRoster = flightRoster;

        // The kill and crash lines in every pane's stack, the roster's AI included
        // (src/Launch/KillLines.cs).
        KillLines.Wire(_rigs, flightRoster, flight.Messages, _dogfight, _pilotName);

        // The radio and the combat voice (src/Launch/SessionVoices.cs), before any AI spawn so each
        // can register. The players register as event sources, a network seat as its pilot.
        flight.Voices.Build(state, flight.Projectiles, flightRoster);

        // Capture the Flag, once the match, the wire and the radio stand.
        _dogfight?.WireFlags(new VersusDirector.FlagInputs
        {
            World = state.WorldRuntime,
            Gamez = state.Gamez,
            Scene = state.WorldScene,
            WorldRoot = _worldRoot,
            Lights = _worldLights,
            Radio = flight.Voices.Radio,
            GroundAt = GroundSampler(),
            Chat = _wire.Chat,
        });
    }

    // The directors' own aeroplanes, and the trailer targets their nets ride.
    private void BuildActors(BuildState state, FlightBuild flight)
    {
        var flightRoster = flight.Roster;
        var voices = flight.Voices;
        var worldBindings = flight.World;
        // An anchored net rides its trailer target, so every follower built from here on takes a supplier
        // for the object its net names. The player is rig 0, anything else is a world node, and a
        // name that resolves to nothing leaves the net at its authored coordinates.
        flight.NetTrailers = _netTrailers = new NetTrailerTargets(
            () => _rigs.Count > 0 && _rigs[0].Controller is { } trailedRig
                ? trailedRig.WorldPosition
                : null,
            name => worldBindings.WorldRuntime?.FindNodes(name) is { Count: > 0 } trailerHits
                ? trailerHits[0]
                : null);
        // Instant Action's actor build (director phase), at this exact point. The ace's spawn
        // draw follows the player's ChooseSpawnBase draw in the same stream, and the wingman
        // fan reads P1's built pose.
        if (_iaDirector is { } iaDirActors)
        {
            state.What += iaDirActors.BuildActors(new InstantActionDirector.ActorBuildInputs
            {
                Rigs = _rigs,
                ChapterZrdr = worldBindings.ChapterZrdr,
                MissionZrdr = state.MissionZrdr,
                Zrdr = state.Zrdr,
                Messages = state.Data.Messages,
                SpawnList = flight.SpawnList,
                SpawnBase = flight.SpawnBase,
                LiveryResolver = _liveryResolver,
                NetTrailers = flight.NetTrailers,
                Spawn = flightRoster.SpawnAi,
                RegisterVoice = voices.RegisterAi,
            });
        }
        // An exhibition flies the world's danger zones, read off this world's gamez.
        if (_career?.Mission.Job == JobType.Exhibition && state.Gamez is { } showWorld
            && StuntMission.Load(showWorld, state.MissionZrdr, state.Data.Messages) is { } show)
        {
            _career.FlyZones(show);
        }

        // The career sortie's wingmen and enemies, at the same point: the wingmen read P1's pose.
        if (_career is { } careerActors)
        {
            state.What += careerActors.BuildActors(new InstantActionDirector.ActorBuildInputs
            {
                Rigs = _rigs,
                Zrdr = state.Zrdr,
                Messages = state.Data.Messages,
                LiveryResolver = _liveryResolver,
                NetTrailers = flight.NetTrailers,
                Spawn = flightRoster.SpawnAi,
                RegisterVoice = voices.RegisterAi,
            });
        }
        if (_campaign != null)
        {
            BuildCampaignRoster(state, _campaign, flightRoster, voices, flight.NetTrailers);
        }

        // After every roster build, because a staged prop's livery is the one its own aeroplane's
        // rig resolved and that rig does not exist earlier.
        PaintStagedAircraft(state);
    }

    private void BuildSquadrons(BuildState state, FlightBuild flight)
    {
        // The opposition outside the directors' rosters (src/Launch/OppositionStage.cs), each step
        // at the build point it always took, the directors' phases between them.
        flight.Opposition = new OppositionStage(new OppositionStage.Inputs
        {
            Spec = _spec,
            WorldRoot = _worldRoot!,
            Roster = flight.Roster,
            NetTrailers = flight.NetTrailers,
            ChapterZrdr = flight.World.ChapterZrdr,
            World = flight.World.WorldRuntime,
            Campaign = _campaign,
            MinAiActiveDist = flight.Voices.MinAiActiveDist,
            AiStatsFor = flight.Airframes.AiStatsFor,
            RegisterVoice = flight.Voices.RegisterAi,
            EnsureSurfaceVehicles = () => EnsureSurfaceVehicles(state),
            PlayerPositions = PlayerPositionsSnapshot,
        });
        flight.Opposition.BuildSquadrons(state, _rigs);
    }

    // A class's hull is no chapter node, so it is built here, before the zeppelin runtime resolves its hosts.
    private void BuildClassHulls(BuildState state, FlightBuild flight)
    {
        foreach (var classed in _career?.Hulls ?? Array.Empty<CareerHull>())
        {
            bool gang = classed.Def.Node == _career!.GangHull?.Node && _career.GangClass != null;
            if (_career.TrafficHulls.FirstOrDefault(t => t.Hull.Def.Node == classed.Def.Node) is { } traffic && state.WorldRuntime is { } trafficWorld && _worldRoot != null)
            {
                _ = Session.Career.Traffic.Build(traffic, trafficWorld.WorldRoot ?? _worldRoot, trafficWorld, _sessionTextures, _career.Contract.Seed);
                continue;
            }

            if (state.WorldRuntime is not { } hullWorld || _worldRoot == null
                || (gang ? _career.GangClass : ZeppelinCatalogue.Shipped.Classes.GetValueOrDefault(classed.Def.Node)) is not { } cls)
                continue;

            // The gang's hull wears the save's livery, a client's its employer's, an enemy hull its owner's, the contract's target.
            // A faction's colours are the paint editor's where a player repainted it.
            var factions = Session.Career.Factions.Shipped;
            string? flier = classed.Def.Node == _career.ClientHull?.Node ? _career.Contract.EmployerFaction : _career.Contract.TargetFaction;
            var owner = gang ? Session.Career.CargoHull.Wearing(_spec.World.CareerSortie?.ZeppelinLivery)
                : factions.Of(flier) is { } flies ? flies with { Paint = factions.PaintOf(flier) } : null;
            var parent = hullWorld.WorldRoot ?? _worldRoot;
            _ = cls.Name == Session.Career.CargoHull.Node && !gang ? Session.Career.CargoHull.Build(parent, hullWorld, owner, _sessionTextures,
                Session.Career.CargoHull.SeedOf(_spec.World.CareerSortie?.HullFitting, _career.Contract.Seed), lands: _spec.World.CareerSortie?.HullFitting == Session.Career.Boarding.DeckPart)
                : Session.Career.CargoHull.Build(cls, parent, hullWorld, owner, node: classed.Def.Node,
                    logo: gang ? Session.Career.CargoHull.LogoOf(_spec.World.CareerSortie ?? default, owner, _sessionTextures) : Session.Career.CargoHull.LogoOf(owner, _sessionTextures),
                    wires: gang && _spec.World.CareerSortie?.ZeppelinWires == true, paint: gang ? _spec.World.CareerSortie?.ZeppelinPaint : null, seeded: !gang, wear: gang ? Session.Career.CargoHull.GangWear : null);
        }
    }

    // --zeppelins, before --generators so a zeppelin generator's min_altitude gate reads the flown host's
    // live Y from the first step.
    private void BuildZeppelins(BuildState state, FlightBuild flight)
    {
        var iaZeppelinRun = flight.IaZeppelinRun;
        var opposition = flight.Opposition;
        _zeppelins = opposition.BuildZeppelins(state, iaZeppelinRun, _projectiles, flight.WeaponDefs,
            _career?.Hulls ?? opposition.DuelHulls(state, _rigs, _sessionTextures) ?? opposition.FlaggedZeppelin(state, _rigs, _sessionTextures, ownZeppelins: iaZeppelinRun)
                ?? opposition.TrafficHulls(state, _sessionTextures, _masterSeed, ownZeppelins: iaZeppelinRun));
        _labs!.BuildZeppelinLab(state, _rigs, _zeppelins, _restartSession);
        if (_spec.World.ZeppelinDuel is { } duel && _zeppelins != null && state.WorldRuntime is { } duelWorld && _rigs.Count > 0 && _rigs[0].Controller is { } duelPlane)
            _worldRoot!.AddChild(new ZeppelinDuel(duel, _zeppelins, duelWorld, duelPlane));

        // Instant Action's own zeppelin switch (the director's phase, ahead of BuildGenerators
        // so a held hull never feeds a generator's altitude gate). The switched
        // nodes feed the turret arm inside PlaceEmplacements.
        flight.IaZeppelinSwitch = _iaDirector != null && flight.World.WorldRuntime is { } iaZepWorld
            ? _iaDirector.SwitchZeppelins(iaZepWorld, _zeppelins, _spec.World.Chapter)
            : new List<(Node3D Node, bool Objective, string Name)>();
    }

    private void BuildGenerators(BuildState state, FlightBuild flight)
    {
        // --generators: the mission's egen enemy generators, spawning through the roster. An
        // Instant Action zeppelin run asks for them itself.
        _generators = flight.Opposition.BuildGenerators(state, flight.IaZeppelinRun, _zeppelins);

        // The zeppelin run's wave arm (the director's phase): the objective zeppelin's generator
        // releases the waves BuildActors built inert. ⚠ It can only run here, after the generators:
        // starting wave 1 on that mode means crediting a generator that did not exist earlier.
        _iaDirector?.ArmZeppelinRun(_generators);

        // Instant Action's end conditions, lives, spectate and wrap-up board (the director's
        // phase). Every signal already exists by here, so it only routes them into the mission
        // runtime. Its boards parent under _worldRoot like every board of the flight.
        _iaDirector?.WireEndConditions(new InstantActionDirector.EndConditionInputs
        {
            StuntZones = flight.StuntZones,
            Race = flight.Race,
            Zeppelins = _zeppelins,
            Projectiles = _projectiles,
            WorldRoot = _worldRoot!,
            SpectatorCameras = _spectatorCameras,
            LockCandidates = LockCandidateAircraft,
            RespawnDelay = VersusDirector.RespawnDelay,
            BuildWrapupBoard = flight.Boards.BuildIaWrapupBoard,
            WrapupToMenu = LandsInMenu ? _instantActionWrapup : null,
        });
        // The wire tightens every seat's respawn rule, after the last director that sets one at build.
        _wire.WireLiveRespawn();
    }

    // World AA emplacements, after the zeppelins and the Instant Action zeppelin switch.
    private void PlaceEmplacements(BuildState state, FlightBuild flight)
    {
        _turretEmplacements = flight.Opposition.PlaceEmplacements(state, flight.TurretDefs, flight.WeaponDefs, flight.Projectiles,
            _zeppelins, flight.IaZeppelinSwitch);
        // A race's ground stays inert: the pilots carry nothing to answer a gun with.
        if (flight.World.Racing)
            _turretEmplacements?.SleepAll("the stunt race");
    }

    // The career sortie's targets and the campaign's objectives, over the finished world.
    private void ArmObjectives(BuildState state, FlightBuild flight)
    {
        // The campaign objectives graph (D31) is armed once every runtime a directive can touch is
        // up. It therefore sits after the emplacements rather than with the other
        // directors. It builds no node of its own.
        _worldRuntime = state.WorldRuntime;
        // The career sortie's targets, copied once the world's own emplacements stand so their flak
        // is adopted beside them. Then its objectives go up and the captain's loss is wired.
        if (_career is { } careerTargets)
        {
            state.What += careerTargets.Site.PlaceTargets(state.WorldRuntime, state.WorldScene, state.Gamez,
                _turretEmplacements, new GodotWorldQuery(_worldRoot!), _vegetation?.CanopyClumps);
            careerTargets.Begin(_projectiles, state.WorldRuntime);
        }

        // Loaded before the graph is armed rather than with the readouts: a SET_HELP_LABEL
        // write reaches a marker-carrying aircraft through the director, which needs the table.
        flight.ObjectiveMessages = _campaign != null ? state.Data.Messages : null;
        if (_campaign != null)
        {
            AttachCampaign(state, _campaign, flight.Voices, flight.ObjectiveMessages);
        }
    }

    private void WireWorldLinks(BuildState state, FlightBuild flight)
    {
        _wire.WireDirector(_campaign, _worldRuntime);
        _wire.WireWorld(state.WorldRuntime, new SessionNet.WorldLinkInputs
        {
            Zeppelins = _zeppelins,
            SurfaceVehicles = _surfaceVehicles,
            Campaign = _campaign,
            Generators = _generators,
            AiPlanes = () => AiPlanes,
            Voice = flight.Voices.Voice,
        });
        if (_career != null && _wire.World is { } careerWorld)
        {
            careerWorld.CareerWord = _career.TakeWord;
        }
        else if (_legends != null && _wire.World is { } legendsWorld)
        {
            legendsWorld.CareerWord = _legends.TakeWord;
        }
        // Zeppelin vs Zeppelin, once the hulls, their pools and the world's wire stand.
        _dogfight?.WireZeppelinVersus(new VersusDirector.ZeppelinVersusWireInputs
        {
            Zrdr = state.Zrdr,
            Zeppelins = _zeppelins,
            SeatOfShooter = _wire.SeatOfShooter,
            Radio = flight.Voices.Radio,
            GroundAt = GroundSampler(),
        });
        _dogfight?.WireRearmBases(state.WorldRuntime, _stageArena, state.Zrdr, _zeppelins);

        _wire.WirePositionalStarts(_landings, _ladder, state.WorldRuntime);
        _wire.WireCutscenes(_cutscene);
    }

    private void BuildReadouts(BuildState state, FlightBuild flight)
    {
        // F15, F16 and F17 over the live field (src/Launch/InspectionLabs.cs), read through
        // suppliers because waves, spawns and deaths change it long after this line runs.
        _labs!.BuildFlightDebugOverlays(_rigs,
            () => _turretEmplacements?.Emplacements ?? Array.Empty<TurretController>(),
            AllAircraft, () => _worldRuntime);

        // The objectives readouts and the site feed on the target cycles, once the graph is armed
        // (src/Launch/ObjectiveReadouts.cs).
        ObjectiveReadouts.Build(state, new ObjectiveReadouts.Inputs
        {
            Spec = _spec,
            Rigs = _rigs,
            Roster = flight.Roster,
            Campaign = _campaign,
            CampaignStrings = flight.ObjectiveMessages,
            PauseState = _pauseState!,
            SheetCarriesObjectives = flight.Boards.SheetCarriesObjectives,
            Stunting = flight.StuntZones != null,
            ObjectiveZeppelin = flight.IaZeppelinSwitch.FirstOrDefault(z => z.Objective).Name,
            Dogfight = _dogfight,
            StageArena = _stageArena,
            Career = _career,
        });
    }

    private void NameFlight(BuildState state, FlightBuild flight)
    {
        if (_rigs.Count > 1)
        {
            var flown = new List<string>(_rigs.Count);
            for (int pi = 0; pi < _rigs.Count; pi++)
                flown.Add($"P{pi + 1} '{flight.IaPlaneOverride ?? HumanFieldPlanes.PlaneFor(_spec.Aircraft, pi)}'");
            state.What += $" + splitscreen {string.Join(", ", flown)}";
        }
        else
        {
            state.What += $" + '{flight.IaPlaneOverride ?? _spec.Aircraft.PlaneName}' flying";
        }
    }

    // The session's stunt course or race, null where the flight has none, and the course's drawn gates.
    private (StuntMission? Zones, StuntRace? Race, CourseVisuals? Visuals) LoadStuntRun(BuildState state)
    {
        // Stunt run: the mission's danger-zone objectives, positions resolved against this chapter
        // world's gamez. Parsed once for the session; each player then races an independent copy.
        StuntMission? stuntZones = null;
        StuntRace? race = null;
        CourseVisuals? courseVisuals = null;
        // An Instant Action stunt_flying mission IS a stunt run. The mission type asks for the
        // zones, so an --ia= launch needs no --stunt.
        bool iaStunt = _iaDirector?.IsStuntRun ?? false;
        bool wantStunt = _spec.Kind.Stunt || iaStunt;
        if (wantStunt && _spec.World.EmptyStage)
        {
            Log.Info("flight", $"--stunt has no danger zones on the empty stage (no mission, no world), flying free");
        }
        else if (wantStunt)
        {
            stuntZones = _courseRun ?? StuntMission.Load(state.Gamez, state.MissionZrdr, state.Data.Messages);
            if (_courseRun?.Course is { } course)
            {
                // The gates drawn where they are scored: both read CourseMotion on the sim clock. The
                // cuts and the run cues wait for the roster, which seats every run.
                courseVisuals = CourseVisuals.Build(course, litFloor: CourseVisuals.LitFloor(_spec.World.SkyTime));
                _worldRoot!.AddChild(courseVisuals);
            }

            if (stuntZones == null)
                // Expected for the chapters whose IA1 has no dzones (C1C, C2B). It is a data
                // fact, not a fault, so a plain line with no stack trace.
                Log.Info("flight", $"--stunt: no danger zones for {_spec.World.Chapter}/{_spec.World.Mission}, flying free");
            else
            {
                // A network race opens its link here, before the roster, which feeds each local
                // seat's run through it.
                _raceDirector = StuntRaceDirector.TryCreate(_spec, stuntZones.TotalCount, new StuntRaceDirector.Field
                {
                    SeatRigs = _seatRigs,
                    Panes = _rigs,
                    NetSeats = _wire.Seats,
                }, _wire.WireRace, laps: stuntZones.Course?.Laps ?? 1);
                race = _raceDirector?.Race;
            }
            if (stuntZones != null && iaStunt && !_spec.Kind.Stunt)
                Log.Info("flight", $"ia: stunt_flying, {stuntZones.TotalCount} danger zone(s) from {_spec.World.Chapter}/{_spec.World.Mission}, the mission type's own objective");
        }

        return (stuntZones, race, courseVisuals);
    }

    // The campaign's roster build, after the human field: every block is placed against it, and the
    // leader pass names the player rig.
    private void BuildCampaignRoster(BuildState state, CampaignDirector campaignRoster, FlightRoster flightRoster,
        SessionVoices voices, NetTrailerTargets netTrailers)
    {
        int grafted = 0;
        var surfaceVehicles = EnsureSurfaceVehicles(state);
        state.What += campaignRoster.BuildRoster(new CampaignDirector.RosterInputs
        {
            SpawnSurface = surfaceVehicles != null
                ? (plan, pos, forward) => surfaceVehicles.Spawn(plan, pos, forward)
                : null,
            ChapterZrdr = state.ChapterZrdr,
            MissionZrdr = state.MissionZrdr,
            Zrdr = state.Zrdr,
            MinAiActiveDist = voices.MinAiActiveDist(),
            Player = () => _rigs.Count > 0 ? _rigs[0].Controller : null,
            PlayerAirframe = flightRoster.FlyingAirframeOf(0),
            NetTrailers = netTrailers,
            FindNodes = state.WorldRuntime is { } rosterWorld
                ? name => rosterWorld.FindNodes(name)
                : null,
            Spawn = (plan, pos, look, pilot) => flightRoster.SpawnAi(CampaignRosterPlan.SpawnFor(plan, pos, look, pilot)),
            AttachMarkers = state.WorldRuntime is { } markerWorld
                && state.WorldScene is { } markerScene && state.Gamez is { } markerGamez
                ? (block, rig) => grafted +=
                    RosterMarkers.Attach(markerGamez, markerScene, markerWorld, block, rig)
                : null,
            RegisterVoice = voices.RegisterAi,
            PilotSkills = pilot => CareerSorties.SkillsOf(pilot, CareerTunes.Default),
            Rng = Rng.NewSystemRandom(Rng.Ai),
        });
        // ⚠ The first bind ran before any roster rig existed, so a row whose approach node the
        // graft above has just created was dropped there. Re-bound here, and only when
        // something was grafted, so a mission that adds nothing keeps one bind and one log line.
        if (grafted > 0 && _landings != null && _cutscene != null
            && state.WorldRuntime is { } landingWorld && state.Landings is { } landingRows)
        {
            _landings.Bind(landingWorld, landingRows, _cutscene, () => _seatRigs);
            _ladder?.Bind(landingWorld, _cutscene, () => _seatRigs, state.Pickups);
        }
    }

    // Hands the campaign's objectives graph every runtime a directive can touch, and the launch hook's callbacks.
    private void AttachCampaign(BuildState state, CampaignDirector campaign, SessionVoices voices, Messages? objectiveMessages)
    {
        campaign.Attach(new CampaignDirector.WorldInputs
        {
            Runtime = state.WorldRuntime,
            Turrets = _turretEmplacements,
            Generators = _generators,
            Zeppelins = _zeppelins,
            SurfaceVehicles = _surfaceVehicles,
            // The campaign's danger-zone gates are chapter-world geometry, so the
            // tracker needs the built gamez to resolve its dzpathN subtrees.
            Gamez = state.Gamez,
            Strings = objectiveMessages,
            Sounds = state.WorldRuntime?.Sounds,
            Projectiles = _projectiles,
            ListenerPosition = () => _rigs.Count > 0 && _rigs[0].Controller is { } pilot
                ? pilot.WorldPosition
                : Vector3.Zero,
            PlayerAircraft = () => _rigs.Count > 0 ? _rigs[0].Controller : null,
            // P1's Danger Zone photograph, taken the way the stunt camera takes its own. It goes
            // through the pilot's posed eye, or, with no frames drawn, off the seat's pane.
            PlayerPane = landed => _rigs.Count != 0
                && (_rigs[0].Controller?.Modes.Photograph is { } eye && DangerZonePhotograph.Drawable
                    ? eye.Request(landed)
                    : PaneReadback.Request(_rigs[0].Viewport ?? (IsInsideTree() ? GetViewport() : null), landed)),
            Humans = HumanAircraft,
            Aircraft = AllAircraft,
            // The flight's Danger Zone praise (id 15), elected on P1's team. The original raises
            // it in the zone's completion routine, for the local player's vehicle alone.
            DangerZoneSpoken = () =>
            {
                if (voices.Voice is { } voice && _rigs.Count > 0 && _rigs[0].Controller is { } flown)
                {
                    voice.DangerZoneCompleted(flown);
                }
            },
            // The camera's shutter, on P1's own-ship audio: the photograph is always P1's.
            DangerZoneCamera = () =>
            {
                if (_rigs.Count > 0 && _rigs[0].Controller is { } flown)
                {
                    flown.Presentation.Audio?.OnDangerZoneCamera();
                }
            },
            BeginSpectate = BeginCampaignSpectate,
            Rng = Rng.NewSystemRandom(Rng.Ai),
        });
        if (campaign.HasDangerZones && _rigs.Count > 0 && _rigs[0].Controller?.Modes.Photograph is { } photo)
        {
            photo.Warm();
        }

        // The launch hook's CALLBACK codes, taken after the generator runtime's own bind so the
        // director sits ahead of it. The rest of the chain still answers everything else.
        if (state.WorldRuntime is { } callbackRuntime)
        {
            campaign.BindCallbackHost(callbackRuntime);
        }
    }

    // Dresses each staged cutscene prop in the livery of the aeroplane it stands in for
    // (Mech3/Anim/AircraftStage.cs, StandIns). That is the scheme its own roster block's rig resolved,
    // else the one its vehicle def authors. ⚠ Nothing here draws a default pattern of its own, and
    // nothing touches the paint RNG, which --det pins for every rig in the session.
    private void PaintStagedAircraft(BuildState state)
    {
        if (state.Aircraft is not { } stage || stage.PaintableNodes.Count == 0)
        {
            return;
        }

        var painted = new List<string>();
        foreach (var (node, block, def) in AircraftStage.StandIns)
        {
            PaintScheme? scheme = null;
            // The rig's own resolved livery first: it is the aeroplane the shot is about, and a rig
            // wearing the shipped skins (an enemy militia) must leave the prop wearing them too.
            if (block != null && _campaign is { } director
                && director.Roster.TryGetValue(block, out var rig))
            {
                scheme = rig.Presentation.Scheme;
            }
            else if (def != null)
            {
                scheme = _liveryResolver.DefScheme(state.Zrdr, def);
            }

            if (stage.Paint(node, scheme, _liveryResolver.Patterns) is { } painter)
            {
                painted.Add($"'{node}' {painter.Scheme.Label} ({painter.PaintedSkins} skin(s))");
            }
        }

        string what = painted.Count > 0
            ? string.Join(", ", painted)
            : "no stand-in resolved a livery";
        Log.Info("world", $"aircraft stage paint: {what}");
    }

    // The "loaded ..." summary line and the per-pane/texture-census follow-ups, printed once the
    // whole build has finished.
    private void LogBuildSummary(BuildState state, Stopwatch sw)
    {
        Log.Info("world", $"loaded {state.What}: {state.Gamez.Nodes.Count} gamez nodes, {state.MeshInstances} mesh instances, {state.Colliders} colliders, {Mech3.Scene.SceneBuilder.ClampedSurfaceTotal} uv-clamped + {Mech3.Scene.SceneBuilder.EdgeClampedSurfaceTotal} edge-clamped surfaces, {sw.ElapsedMilliseconds} ms");
        if (_rigs.Count > 1)
            foreach (var rig in _rigs)
                Log.Info("flight", $"view P{rig.Index + 1}: layer {Mathf.Log(rig.VisualLayer) / Mathf.Log(2) + 1:0} cull 0x{rig.Camera.CullMask:X5}, sky={(rig.Horizon != null ? "own" : "none")} deck={(rig.Deck != null ? "own" : "none")} whiteout={(rig.Whiteout != null ? "own" : "none")}");
        // The authored-mip coverage, said out loud per chapter: a chapter never loads its whole
        // archive, so "installed N" alone cannot show whether a level was missed or simply unused.
        var tex = state.Textures;
        if (tex.AuthoredMipsAvailable > 0)
        {
            string refused = tex.AuthoredMipsRefused > 0 ? $", {tex.AuthoredMipsRefused} REFUSED" : "";
            Log.Info("world", $"[textures] authored mip levels: {(Mech3.Files.TextureArchive.Mips == Mech3.Files.TextureArchive.MipSource.Authored ? $"{tex.AuthoredMipsInstalled} installed on {tex.AuthoredMipTextures} texture(s), of {tex.AuthoredMipsAvailable} this archive ships{refused}" : $"off (--mips=generated); this archive ships {tex.AuthoredMipsAvailable}")}");
        }
        if (state.Textures.MissingTextures.Count > 0)
            Log.Info("world", $"[textures] {state.Textures.MissingTextures.Count} referenced texture(s) absent from this install: {string.Join(", ", state.Textures.MissingTextures)}");
    }

    // The terrain shadow is baked at the world build or on the switch to Enhanced, while Shadow
    // Quality casts. It is kept for the session, since the world never moves. Original reads the
    // defaults, and the node leaving the tree with the world puts them back. The bake reads the
    // ground meshes, so it runs before the world merge swaps them for their residuals.
    private void FollowTerrainShadow()
    {
        var weather = _sky?.Weather;
        bool wanted = GraphicsMode.Enhanced && ShadowQualitySetting.TerrainShadows && _fullWorld
            && _plane != null && _worldScene != null && weather != null;
        if (!wanted)
        {
            if (_terrainShadow != null)
                Effects.TerrainShadow.Withdraw();
            return;
        }
        // ponytail: a launch at Off bakes nothing, so a level raised live shows terrain shadows from
        // the next load only. Bake here on that apply if someone misses them.
        if (_terrainShadow == null && !ShadowQualitySetting.Sun.Cast)
            return;
        if (_terrainShadow == null)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            // A mesh under a destructible pool's anchor heads or belongs to a group that can be shot away.
            var anchors = _worldRuntime?.Destructibles.All.Select(i => i.Anchor.GetInstanceId()).ToHashSet() ?? new HashSet<ulong>();
            bool Destructible(Node n)
            {
                for (Node? p = n; p != null; p = p.GetParent())
                {
                    if (anchors.Contains(p.GetInstanceId()))
                        return true;
                }
                return false;
            }
            _terrainShadow = Effects.TerrainShadow.Bake(_worldScene!, weather!.SunOrientations, _spec.Look.TerrainShadowPath, Destructible);
            if (_terrainShadow == null)
            {
                Log.Info("world", $"terrain shadow: no shadowless ground, not baked");
                return;
            }
            _plane!.AddChild(_terrainShadow);
            Log.Info("world", $"terrain shadow: baked {_terrainShadow.Width}x{_terrainShadow.Height} cell={Effects.TerrainShadow.Cell}m origin=({_terrainShadow.Origin.X:0},{_terrainShadow.Origin.Y:0}) ms={System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ({_terrainShadow.Timing})");
        }
        _terrainShadow.Publish(weather!.SunOrientation);
    }

    // The cloud shadows stand over every full weathered world in either mode, since the node itself
    // reads the mode, the word and the zone. Built once: the clouds and the drift never change.
    private void BuildCloudShadow()
    {
        var weather = _sky?.Weather;
        if (!_fullWorld || _plane == null || _worldScene == null || weather == null)
            return;
        var deck = _unplacedWatch?.CloudDeck;
        // A cloudless weather kind casts no cloud shadow, whatever the map places. One with more cover casts them over a
        // map that places no cloud. A kind's deck shades the ground whole, so the heads over it cast none of their own.
        bool cloudless = weather.Mission is { Cloudless: true };
        bool decked = weather.Mission is { Overlaid.Deck: > 0f };
        bool cloudy = !cloudless && !decked && (weather.Mission is { Overlaid.Cover: > 1f } || deck != null
            || _sky!.CloudField is { InstanceCount: > 0 } || _worldScene.PlacesClouds);
        Vector2? ceiling = null;
        // The ceiling is the dome a camera below the band sees, zone_id 1, only where a deck stands.
        if (deck != null && weather.Mission is { HasCloudBand: true } mission && _rigs.Count > 0)
        {
            foreach (var dome in _rigs[0].HorizonDomes)
            {
                if (dome.ZoneId == 1)
                    ceiling = Effects.CloudShadow.CeilingDriftOf(dome.Node, _worldScene, mission.CloudBandCentre);
            }
        }
        var wind = weather.Mission?.WindStatic ?? Vector3.Zero;
        var (authored, source) = Effects.CloudShadowPattern.ChooseDrift(ceiling, wind);
        var band = weather.Mission is { HasCloudBand: true } banded ? new Vector2(banded.CloudBottom, banded.CloudTop) : Vector2.Zero;
        _cloudShadow = Effects.CloudShadow.Create(authored, source, cloudy, weather.NightApplied,
            Effects.CloudShadowChapters.Load(_spec.World.SkyFile(Mech3.Generated.BiomeProfile.CloudShadowFile) ?? Effects.CloudShadowChapters.DefaultPath), _spec.World.SkyChapter, band);
        _cloudShadow.PatternStands = !cloudless && (decked || weather.Mission?.CloudLayer != null);
        _cloudShadow.Cover = weather.Mission?.Overlaid.Cover ?? 1f;
        _plane.AddChild(_cloudShadow);
        var drift = _cloudShadow.Drift;
        Log.Info("world", $"cloud shadows: cloudy={(cloudy ? "yes" : "no")} drift=({drift.X:0.##},{drift.Y:0.##}) m/s from {source}{(ceiling is { } c ? $" (ceiling {c.X:0.##},{c.Y:0.##})" : string.Empty)} night={(weather.NightApplied ? "yes" : "no")} {Utils.CloudShadowSetting.Lookup.Describe()} {_spec.World.SkyChapter} {(_cloudShadow.CloudsLayer ? "clouds layer " : string.Empty)}{_cloudShadow.Tune.Describe()}");
    }

    // The weather kind's rain, wind and thunder, over a full world that loads sound. A kind with none builds nothing.
    private void BuildWeatherAudio()
    {
        if (!_fullWorld || _plane == null || _spec.Host.Mute || _sky?.Weather is not { } weather || WeatherAudio.Create(weather) is not { } audio)
            return;
        _weatherAudio = audio;
        _plane.AddChild(audio);
        Log.Info("sound", $"weather sound: {weather.Mission!.Kind}, {audio.Players.Count()} players");
    }

    // The weather kind's cover where cloud cards draw it, over a full weathered world alone. A sky under no kind or
    // light cloud builds nothing.
    private void BuildCoverPuffs()
    {
        var weather = _sky?.Weather;
        if (!_fullWorld || _plane == null || weather?.Mission is not { } mission || (!mission.Cloudless && CoverPuffs.Share(mission.Overlaid) <= 0f))
            return;
        _coverPuffs = CoverPuffs.Create(_plane, weather, _sky!.CloudField, _worldScene, _unplacedWatch?.CloudDeck != null);
        _plane.AddChild(_coverPuffs);
    }

    // The volumetric clouds, over a full weathered world alone. They hide the deck, the cloud field
    // and the placed sprites themselves.
    private void BuildVolumetricClouds()
    {
        var weather = _sky?.Weather;
        if (!_fullWorld || _plane == null || weather == null)
        {
            Log.Info("world", $"volumetric clouds: need a flown or freecam world, nothing built");
            return;
        }
        _volumetricClouds = VolumetricClouds.Create(_plane, weather, _sky!.CloudField, _worldScene,
            weather.FogVolumes, _unplacedWatch?.CloudDeck != null, _zeppelins);
        _plane.AddChild(_volumetricClouds);
    }

    // A lab's control: this flight stands on the word, and the options file is left alone.
    private void SetVolumetricCloudsForFlight(string word)
    {
        VolumetricCloudsSetting.TakeUnsaved(word);
        FollowVolumetricClouds();
    }

    // The lighting lab's toggle, unsaved as the cloud lab's is.
    private void SetGlobalIlluminationForFlight(bool on)
    {
        GlobalIlluminationSetting.TakeUnsaved(on);
        FollowGlobalIllumination();
    }

    // Flight only: the inspection modes pick and edit single nodes, which a merged draw would not show.
    // ⚠ Keep it last in the build, after every placement and hide, so what stands visible is what
    // the mission shows.
    private void BuildWorldMerge(BuildState state)
    {
        if (!_spec.Kind.Fly || state.NodeSubtree != null || _plane == null || _worldScene == null)
            return;
        var parked = _unplacedWatch;
        _worldMerge = new Mech3.Scene.WorldMerge(_plane, _worldScene, state.WorldRuntime,
            () => ParkedAndDeck(parked));
        _plane.AddChild(_worldMerge);
        _worldMerge.Follow(GraphicsMode.Enhanced);
    }

    // What the merge leaves alone besides the runtime's claims: the parked vehicles and the cloud deck.
    // The deck follows the camera, and the weather rig sets its visibility per pane.
    private IEnumerable<Node3D> ParkedAndDeck(WorldBuilder? builder)
    {
        if (builder == null)
            yield break;
        foreach (var parked in builder.ParkedEntities)
            yield return parked;
        if (builder.CloudDeck is { } deck)
            yield return deck;
    }

    // The post-build framing pass: subject framing for the static views, then the inspection
    // overlays every observing mode carries (src/Launch/InspectionLabs.cs).
    private void FinishFraming(BuildState state)
    {
        // Only the static views frame their subject; flight and the spectator camera (both
        // --freecam and --anim-lab) place their own eye (FrameCamera would yank the freecam back
        // to the world's AABB orbit).
        if (!_spec.Kind.Fly && !_spec.Kind.Freecam && !_spec.Kind.AnimLab)
            FrameCamera(state.NodeAabb);

        _labs!.BuildOverlays(state, _plane, _rigs, _edgeExtender);
    }

    // The UI archive's menu sound folder, the shipped UI sounds a start count beeps with, or null
    // where the game files carry none.
    private SoundArchive? MenuSounds()
    {
        var rof = _paths.Data.Rof;
        return rof.Files.Any(f => f.StartsWith("ASSETS/SOUNDS/", StringComparison.Ordinal))
            ? new SoundArchive(name => rof.Read("ASSETS/SOUNDS/" + name))
            : null;
    }

    // The production ground sampler StartGrid samples its slots with: the world height under a point,
    // or null when the physics space answered nothing.
    // ⚠ Report null, never a fabricated height: the anchor is an authored, flyable point, and a
    // made-up correction would move a field for no reason. This is the only place that knows
    // what an empty ray means. The warning below fires over open water, which has no collider,
    // and is a tripwire for a changed build order over land.
    private Func<Vector3, float?> GroundSampler()
    {
        bool warned = false;
        var world = new GodotWorldQuery(this);
        return at =>
        {
            if (StartGrid.GroundUnder(world, at) is { } y)
            {
                return y;
            }

            if (!warned)
            {
                warned = true;
                Log.Warn("flight", $"grid ground probe found nothing under a slot (mask=World). Open water carries no collider, so a field over the sea misses by design; over land, suspect the probe ran before the world stage was added; the field keeps the spawn data's own altitude. Reported once per session.");
            }
            return null;
        };
    }

    // Every player's own position: the flown aircraft where a rig has a bound FlightController,
    // that rig's camera otherwise. A spectating pane reads its camera, the watcher's ear. ⚠ One shared snapshot behind both PlayerPositions consumers, so
    // EXECUTION_BY_RANGE and PLAYER_RANGE cannot answer "who is nearest" differently.
    private IReadOnlyList<Vector3> PlayerPositionsSnapshot()
    {
        if (_rigs.Count == 0 && _camera == null)
            return Array.Empty<Vector3>();
        int count = Math.Max(_rigs.Count, 1);
        if (_playerPositions.Length != count)
            _playerPositions = new Vector3[count];
        if (_rigs.Count == 0)
            _playerPositions[0] = _camera!.GlobalPosition;
        for (int i = 0; i < _rigs.Count; i++)
            _playerPositions[i] = _rigs[i].Controller is { Spectating: false } fc
                ? fc.GlobalPosition
                : _rigs[i].Camera.GlobalPosition;
        return _playerPositions;
    }

    // The anim runtime's range reads: every seat's aeroplane, a guest's copy and a bot included. A
    // range gate that starts a swap then counts a guest on every end. Without a seat roster it is
    // the panes' snapshot, which the per-viewer consumers keep in every session.
    // ⚠ Keep one entry per seat, in seat order: a range start names its episode owner by index here.
    private IReadOnlyList<Vector3> FieldPositionsSnapshot()
    {
        if (_wire.Seats.Count == 0)
            return PlayerPositionsSnapshot();
        if (_fieldPositions.Length != _seatRigs.Count)
            _fieldPositions = new Vector3[_seatRigs.Count];
        for (int i = 0; i < _seatRigs.Count; i++)
        {
            var rig = _seatRigs[i];
            _fieldPositions[i] = rig.Controller is { } fc ? fc.GlobalPosition
                : rig.Camera is { } cam ? cam.GlobalPosition
                : UnplacedSeat;
        }
        return _fieldPositions;
    }

    // The stick's half of _UnhandledInput's cutscene skip, for seat 1, who owns every stick. Ahead
    // of the controller's own tick, which is where a declined press's held state is re-read.
    private void PollStickSkip()
    {
        // No skip while the start is held: the film has not begun on the machines still loading.
        if (_stickSkip is not { } stick || _cutscene == null || StartHeld)
        {
            return;
        }

        stick.Poll();
        // The sticks are the first local player's, whose seat a key skip names too. On a network guest it
        // stands behind the host's. The lambda reads the field: a captured local costs a closure per frame.
        int skipper = _rigs.Count > 0 ? _rigs[0].Index : Sticks.StickDeviceState.OwningSeat;
        if (stick.Pressed && _cutscene.Playing && _cutscene.TakeStickPress(skipper, () => _stickSkip is { Held: true }))
        {
            _split?.NoteSkip(skipper);
        }
    }

    // Which human that key or button belongs to. A pad is bound to exactly one seat by
    // Pads.AssignPads, and the keyboard is P1's alone (HumanFlightAdapter); an unmatched device is
    // the scripted player's, so a skip always has a skipper to name rather than a hole.
    private int SkipperIndex(InputEvent @event)
    {
        foreach (var rig in _rigs)
        {
            if (rig.Controller is not { IsHumanPiloted: true } pilot)
            {
                continue;
            }

            if (@event is InputEventJoypadButton pad
                ? pilot.Seat.PadDevices != null && System.Array.IndexOf(pilot.Seat.PadDevices, pad.Device) >= 0
                : pilot.Seat.UseKeyboard)
            {
                return rig.Index;
            }
        }

        return 0;
    }

    // Whether any human pilot is flying one of the two first-person views, the answer the anim
    // data's PLAYER_1ST_PERSON condition gets. Read per call, since the cycle key changes it
    // mid-session; false with no rigs bound (every non-flight mode, and the bootstrap passes).
    private bool AnyPilotFirstPerson()
    {
        for (int i = 0; i < _rigs.Count; i++)
            if (_rigs[i].Controller is { FirstPersonView: true })
                return true;
        return false;
    }

    // Whether the pilot this shooter id names is flying the full Cockpit view, which draws no
    // muzzle flash on that pilot's own guns. Keyed on the controller's own PlayerIndex, the id
    // every round is stamped with, so another aeroplane's flash is untouched.
    private bool PilotInCockpitView(int shooterId)
    {
        for (int i = 0; i < _rigs.Count; i++)
            if (_rigs[i].Controller is { CockpitView: true } c && c.PlayerIndex == shooterId)
                return true;
        return false;
    }

    // Creates this session's PlayerRigs, one per rendered view. One player keeps the main-viewport
    // camera and the default visual layers, so that render path is unchanged. Two or more build the
    // SplitScreen pane rig, each pane culling every other player's private sky/deck/puff layer.
    private void BuildRigs(int count)
    {
        // Photo mode belongs to the rigs and boards about to be replaced: leaving it engaged would
        // point a camera at a freed aircraft, and the old boards would linger in the suspend list.
        _boards?.ExitPhotoMode();
        _boards = null;
        _rigs.Clear();
        _split = null;
        FollowPanes(count);
        _spyglassOn = Spyglass.MachineDefaultFor(_spec.Det, count);
        if (!_spyglassOn)
            Log.Info("flight", $"spyglass at {count} pane(s): spyglass=off spyglass_source={Spyglass.IntegratedSplitRule}");
        if (count <= 1)
        {
            _camera.Current = true;
            // ⚠ Reopen the whole zone band before this session's first frame. The main camera is
            // the Launcher's and outlives the session, so it arrives carrying the last flight's
            // gate, and WeatherRig.Tick only ever NARROWS the band.
            _camera.CullMask = SplitScreen.PaneCullMask(Mech3.Scene.ZoneGate.OpenCullMask(_camera.CullMask));
            _rigs.Add(new PlayerRig { Index = 0, Camera = _camera, HudParent = _worldRoot!, VisualLayer = 0 });
            _xrRig?.Bind(_rigs[0]);
            return;
        }

        _camera.Current = false; // the panes render the world now; nothing draws the main viewport's 3D
        _split = SplitScreen.Build(count, GetViewport());
        _worldRoot!.AddChild(_split);
        for (int i = 0; i < count; i++)
        {
            var view = _split.Views[i];
            var camera = new Camera3D
            {
                Name = $"camera{i + 1}",
                Fov = CameraController.ExternalFovDeg,
                Far = _camera.Far,
                CullMask = SplitScreen.PlayerCullMask(i),
                Current = true,
            };
            view.AddChild(camera);
            _rigs.Add(new PlayerRig
            {
                Index = i,
                Camera = camera,
                Viewport = view,
                HudParent = view,
                VisualLayer = SplitScreen.PlayerVisualLayer(i),
            });
        }
        // VR flies one seat and the launch refuses more; should panes stand anyway, the first flies.
        _xrRig?.Bind(_rigs[0]);
        Log.Info("flight", $"splitscreen: {count} panes sharing one world ({SplitScreen.LayoutName(count, GetViewport().GetVisibleRect().Size)})");
    }

    // The stereo session's full-view colour layers, each a head-locked quad copying its flat
    // layer's colour off the first pane, since stereo flies one seat. Read through closures, as the
    // whiteout, the flare and the director are all built later than this.
    private void BuildHeadQuads()
    {
        var quads = Display.HeadLockedQuads.Build();
        _worldRoot!.AddChild(quads);
        var clear = new Color(0f, 0f, 0f, 0f);
        quads.Follow(Display.HeadLockedQuads.Tier.Whiteout,
            () => _rigs.Count > 0 ? Display.HeadLockedQuads.CanvasColour(_rigs[0].Whiteout) : clear);
        quads.Follow(Display.HeadLockedQuads.Tier.Flash, () => _screenFlash?.CurrentFor(0) ?? clear);
        quads.Follow(Display.HeadLockedQuads.Tier.SunWash, () => _sky?.WorldFlare?.WashFor(0) ?? clear);
        quads.FollowSun(() => _sky?.WorldFlare?.SunDirFor(0) ?? Vector3.Zero);
        quads.Follow(Display.HeadLockedQuads.Tier.MissionEndFade,
            () => new Color(0f, 0f, 0f, _campaign?.LeavingFade ?? _career?.LeavingFade ?? 0f));
        Log.Info("flight", $"stereo: whiteout, flash, sun wash and mission-end fade drawn as head-locked quads");
    }

    // A word setting's fallback may follow the pane count (WordSettings.FollowPanes). Unless a word
    // was chosen, an integrated GPU's split sessions draw Original vegetation, and its three- and
    // four-pane ones drop the sun's shadow pass. The sun is the Launcher's and outlives the session,
    // so the exit puts one pane back. Leaving, only the sun follows: the rest of the world is being freed.
    private void FollowPanes(int panes, bool leaving = false)
    {
        var moved = WordSettings.FollowPanes(panes);
        if (moved.Count == 0)
            return;
        Log.Info("world", $"word settings at {panes} pane(s): {string.Join(" ", moved.Select(setting => setting.Describe()))}");
        var world = new LiveWorld(IsInstanceValid(_sun) ? _sun : null, leaving ? null : this);
        foreach (var setting in moved)
            setting.Apply?.Invoke(world);
    }

    // A layer a switch drops leaves the tree now and is freed at the frame's end. ⚠ Do not QueueFree
    // alone: the node would draw, and count, for the rest of the frame.
    private void Drop(Node? node)
    {
        if (node == null)
            return;
        node.GetParent()?.RemoveChild(node);
        node.QueueFree();
    }

    // Each seat's wind streak field leaves the tree on the faithful path and comes back under
    // Enhanced; a seat with none gets one built. The seat keeps its field stepped, so a round trip
    // draws the drift and seeds a fresh one would. The roster's teardown frees it in or out of the
    // tree (FlightController.DetachRosterBindings).
    private void FollowWindStreaks()
    {
        foreach (var rig in _seatRigs)
        {
            if (rig.Controller is not { } controller)
                continue;
            var streaks = controller.Presentation.WindStreaks;
            if (!GraphicsMode.Enhanced)
            {
                streaks?.GetParent()?.RemoveChild(streaks);
                continue;
            }
            if (streaks == null && Effects.WindStreaks.Create() is { } created)
            {
                if (rig.VisualLayer != 0)
                    SplitScreen.SetVisualLayer(created, rig.VisualLayer);
                controller.Presentation.WindStreaks = streaks = created;
            }
            if (streaks != null && !streaks.IsInsideTree())
                _worldRoot!.AddChild(streaks);
        }
    }

    // Built at the flight build's projectile-pool step and again on a switch to original mode.
    // A no-op in enhanced mode (GroundShadowPass.Build).
    // The spyglass discs' shadowless sun, built under Enhanced and freed on the faithful path. A
    // flight session only, the one that builds the projectiles and the discs.
    private void FollowSpyglassSun()
    {
        if (GraphicsMode.Enhanced && _spyglassSun == null && _worldRoot != null && _projectiles != null)
        {
            _spyglassSun = Flight.Camera.SpyglassSun.Build(_sun);
            _worldRoot.AddChild(_spyglassSun);
        }
        else if (!GraphicsMode.Enhanced && _spyglassSun != null)
        {
            Drop(_spyglassSun);
            _spyglassSun = null;
        }
    }

    private void BuildGroundShadows() =>
        _groundShadows = GroundShadowPass.Build(_worldRoot!, AllAircraft, PlayerPositionsSnapshot, () => _rigs,
            () => _sky?.Weather?.SunlightRgb ?? WeatherRig.DefaultSunlightRgb);

    // One interior render pass per rig, on that player's own HUD parent. Splitscreen therefore gets
    // a pass per pane rather than one for the window (--no-cockpit-pass and the stereo path build
    // none). Built after the rigs, since the interior it moves is the plane build's and the sun and
    // environment it copies are the session's. An airframe swap rebuilds the interior, so the swap
    // replaces the pass as well (ReseatCockpitPass).
    private void BuildCockpitPasses()
    {
        if (!Flight.Hud.CockpitOverlay.InteriorInPass(_spec.Look.CockpitPass, Flight.Hud.XrCockpit.Live))
        {
            return;
        }
        foreach (var rig in _rigs)
            BuildCockpitPass(rig);
        Log.Info("flight", $"cockpit: interior drawn in its own pass at the origin for {_rigs.Count} rig(s)");
    }

    private void BuildCockpitPass(PlayerRig rig)
    {
        if (rig.Controller is not { } controller)
            return;
        var overlay = controller.Dressing.BuildPass(rig.HudParent, _sun, _env);
        // The overlay's cloned sun/env carry the zone live at its build; registering them
        // keeps a later mid-flight zone change reaching the interior pass too. Both modes,
        // since the faithful path's aircraft light moves per zone as well.
        if (overlay?.Sun != null)
            _sky?.Weather?.RegisterExtraLighting(overlay.Sun, overlay.Env);
    }

    // #293: the outgoing pass holds the old interior, which no frame syncs again, so it stays drawn
    // over the new airframe's interior. A seat that had no pass (stereo, a remote copy) gets none.
    private void ReseatCockpitPass(PlayerRig rig, Flight.Hud.CockpitOverlay? outgoing)
    {
        if (outgoing == null || !IsInstanceValid(outgoing))
            return;
        if (outgoing.Sun != null)
            _sky?.Weather?.UnregisterExtraLighting(outgoing.Sun);
        Drop(outgoing);
        BuildCockpitPass(rig);
    }

    // A board menu's Restart item. An Instant Action or campaign mission is REBUILT by the
    // Launcher, because its opposition and objective state live in the world and nothing here can
    // put them back; every other mode reruns in place, the race and the match through their own
    // bookkeeping and anything else per-plane.
    private void Rerun()
    {
        // A career sortie's restart throws the attempt away: the session is freed without an ending,
        // so nothing reaches the career and the contract stays taken.
        if (_iaDirector != null || _campaign != null || _career != null)
        {
            _restartSession();
            return;
        }

        // A career air race is a career sortie too: never a new window in place with its stake pending. The race board's and
        // the auto-rematch's Restart reach here ungated, so the second-chances refusal is checked again.
        if (_spec.World.CareerRace is { } secondChances)
        {
            if (secondChances)
            {
                _restartSession();
            }

            return;
        }
        if (_raceDirector is { } race)
        {
            race.Rerun();
            return;
        }
        if (_dogfight is { } dogfight)
        {
            dogfight.Restart();
            return;
        }
        foreach (var rig in _rigs)
            rig.Controller?.Rerun();
    }

    // Display Scores in every local pane, wherever a race or a Dogfight keeps scores. A seat is
    // named by its network callsign, else its splitscreen tag.
    private void AttachScores(StuntRace? race, Messages strings)
    {
        var source = new ScoresSource
        {
            Race = race,
            Match = _dogfight?.Match,
            Name = seat => _wire.Seats.FirstOrDefault(s => s.SeatIndex == seat) is { Callsign.Length: > 0 } net
                ? net.Callsign : Net.NetSeats.PlayerTag(seat),
            Carried = seat => _dogfight?.Flags?.Flags.Carried(seat) ?? 0,
            Words = OriginalScoresWords.From(strings),
        };
        if (!source.HasScores)
            return;
        foreach (var pane in _rigs)
        {
            if (pane.Controller != null)
                pane.Controller.Modes.DebugHoldScores = _spec.Labs.DebugScores;
            ScoresOverlay.Attach(pane, source);
        }

        Log.Info("flight", $"display scores: {_rigs.Count} pane(s), the original's HUD text{(_spec.Labs.DebugScores ? ", held by --debug-scores" : "")}");
    }

    // Frames the parked plane in the orbit view. ⚠ --lookat is a POINT and is used verbatim;
    // --direction is only an aim, so a pivot is synthesized on the ray. Either way the orbit still
    // orbits the subject.
    private void FrameCamera(Aabb? subject = null)
    {
        // ⚠ Use the --node= stage's own box, measured before the labs joined the subtree: MeshLab
        // parks empty overlay meshes at the session origin, and a merge over the live tree would
        // stretch a distant subtree's box back to them.
        var aabb = subject ?? OrbitCamera.MergedAabb(_plane!, drawnOnly: true);
        var pivot = _spec.Placement.LookAt;
        if (pivot == null && _spec.Placement.CamDir is { } dir)
        {
            if (_spec.Placement.CamPos is { } eye)
            {
                float ahead = Mathf.Max((aabb.GetCenter() - eye).Dot(dir), MinOrbitRadius);
                pivot = eye + dir * ahead;
                Log.Info("core", $"orbit pivot from --direction: --lookat={Tooling.CaptureDirector.Vec3Arg(pivot.Value)} radius={ahead:0.###}");
            }
            else
            {
                // No eye: keep the AABB pivot and the framing distance Frame derives, placing the
                // eye along the aim.
                _orbit.Pitch = Mathf.Asin(Mathf.Clamp(-dir.Y, -1f, 1f));
                _orbit.Yaw = Mathf.Atan2(-dir.X, -dir.Z);
                Log.Info("core", $"orbit pivot from --direction: subject centre, eye swung to the aim");
            }
        }
        _orbit.Frame(aabb, _spec.Placement.CamPos, pivot);
    }

    // The mission-script host's airframe swap (callback codes 965 to 967), on the episode owner's rig,
    // the human whose trigger started the episode. The original has one player vehicle and the codes
    // name it. With a field, the aeroplane they name is the one that earned the swap. An episode
    // nobody claimed is the scripted player's.
    private AirframeSwapResult SwapPlayerAirframe(AirframeSwapOrder order)
    {
        if (_flightRoster == null || _rigs.Count == 0)
            return default;
        var owner = order.Owner ?? _rigs[0];
        // Before the rebuild frees the gang plane's aircraft.
        if (ReferenceEquals(owner, _rigs[0]))
            _legends?.Swapped(order.Airframe.Code);
        return _swaps.Mission(owner, order, AirframeHandover.Resolves(_spec.World.Chapter, _spec.World.Mission));
    }

    // --xr-tune's seat: the headset's pane's stereo interior and the airframe the roster built it as.
    private Flight.Hud.XrTuneSeat? TunedSeat() =>
        _rigs.Count > 0 && _rigs[0].Controller is { } pilot && IsInstanceValid(pilot)
            && pilot.Dressing.Stereo is { } stereo && _flightRoster?.FlyingAirframeOf(0)?.PlaneNode is { } plane
            ? new Flight.Hud.XrTuneSeat(stereo, plane, pilot.Pause.Silenced || pilot.Pause.SheetOverFlight)
            : null;

    // --debug-spectate: build the whole session as it would be flown, then take every human out of
    // it, so the AI can be watched with nobody provoking it. Each human aircraft goes Held and
    // Inert, and its pane takes a SpectatorCamera following the first AI aircraft.
    // ⚠ Run this AFTER BuildFlightRigs: the wingman fan, the ace's spawn draw and wave 1's
    // placement all read the player's position, so removing the player earlier moves what is
    // being watched. The mission's own end conditions are untouched.
    private void ApplyDebugSpectate()
    {
        if (!_spec.Labs.DebugSpectate)
        {
            return;
        }
        // =enemies also pins the humans' AI teammates (a career wingman), which would provoke the enemies as a human
        // does, and follows the first enemy. Bare, every AI flies on, so the AI fight each other.
        var humanTeams = _rigs.Where(r => r.Controller != null).Select(r => r.Controller!.Team).ToHashSet();
        FlightController? follow = null;
        int pinnedAllies = 0;
        foreach (var ai in AiPlanes)
        {
            if (ai is not { InPlay: true })
            {
                continue;
            }
            if (_spec.Labs.DebugSpectateEnemies && humanTeams.Contains(ai.Team))
            {
                (ai.Held, ai.Inert) = (true, true);
                pinnedAllies++;
                continue;
            }
            follow ??= ai;
        }
        // The wingmen still in the zeppelin's bay are not in play yet, so the loop passed them by.
        if (_spec.Labs.DebugSpectateEnemies)
        {
            pinnedAllies += Career?.Mooring.KeepAboard() ?? 0;
        }
        foreach (var rig in _rigs)
        {
            if (rig.Controller is not { } pilot)
            {
                continue;
            }
            var eye = pilot.WorldPosition + Vector3.Up * 30f;
            pilot.Held = true;
            pilot.Inert = true;
            pilot.CameraOwned = true;   // The controller writes this pane's camera no more.
            // No hand-back leg: the mode holds the pane for the rest of the session.
            pilot.SetViewedFromOutside(true);
            // The cockpit instruments belong to an aircraft nobody is flying; the marker HUD is a
            // sibling on the same canvas and stays, which is the whole point of the mode.
            pilot.PilotHud.SetInstrumentsVisible(false);
            var spectator = new SpectatorCamera(rig.Camera, eye,
                follow != null ? follow.WorldPosition : eye - rig.Camera.Basis.Z)
            {
                ShowReadout = _rigs.Count == 1,   // one pane, so the freecam readout has room
                LockCandidates = LockCandidateAircraft,
            };
            _worldRoot!.AddChild(spectator);
            if (follow != null)
            {
                spectator.FollowNode(follow);
            }
        }
        Log.Info("flight", $"--debug-spectate: {_rigs.Count} human(s) and {pinnedAllies} AI teammate(s) pinned, inert and untargetable; {(follow != null ? $"camera following {follow.Name}" : "camera free at the spawn")} ({AiPlanes.Count} AI aircraft flying)");
    }

    // Instant Action's last-life hand-off, for a co-op campaign human lost while the others fly on.
    // The campaign's loss rule decides when. A co-op career guest down with no relaunch left takes it too.
    private void BeginCampaignSpectate(FlightController pilot)
    {
        foreach (var rig in _rigs)
        {
            if (!ReferenceEquals(rig.Controller, pilot))
            {
                continue;
            }

            // The seats, so a pane whose pilot is down can follow a guest flown elsewhere.
            SpectateHandoff.Begin(rig, _seatRigs, _worldRoot!, LockCandidateAircraft,
                _spectatorCameras, out var follow);
            Log.Info("core", $"campaign: P{rig.Index + 1}'s pane is spectating{(follow != null ? $", following P{follow.PlayerIndex + 1}" : " from the crash camera")}");
            return;
        }
    }

    /// <summary>What a <see cref="SpectatorCamera"/>'s target key may lock onto: every aircraft
    /// still in play, AI and human alike. Rebuilt per press, so a plane that has since been shot
    /// down or stood down (<see cref="FlightController.InPlay"/> covers crashed and inert both)
    /// drops out without anyone pruning a list. Empty on a stage with no aircraft, which leaves
    /// the key inert rather than special-cased.</summary>
    private IReadOnlyList<Node3D> LockCandidateAircraft()
    {
        _lockCandidates.Clear();
        foreach (var ai in AiPlanes)
            if (ai is { InPlay: true })
                _lockCandidates.Add(ai);
        foreach (var rig in _seatRigs)
            if (rig.Controller is { InPlay: true } pilot)
                _lockCandidates.Add(pilot);
        return _lockCandidates;
    }

    // Parent-driven clock adapter. Debug forces stay outside the session-simulation order as
    // outer-frame input injection; each clock substep below enters the same module as realtime.
    private void DriveParentSimulation(GameClock clock)
    {
        // The mission-ending hold rejects outer-frame input before every request enters the same
        // SessionSimulation admission path as realtime.
        if (_campaign?.Leaving != true)
        {
            // --crash[=frame]: force every player's crash rig at a fixed sim frame, the only
            // headless trigger for a crash a live collision otherwise gates. Spawned AI planes
            // crash too, while an inert one declines, since DebugForceCrash is gated on InPlay.
            if (_spec.World.CrashFrame is int crashFrame && !_crashFired && clock.Frame >= crashFrame)
            {
                _crashFired = true;
                foreach (var rig in _rigs)
                    rig.Controller?.DebugForceCrash();
                foreach (var plane in AiPlanes)
                    plane.DebugForceCrash();
            }
            // --debug-pause[=frame]: the scripted Start press, so a --screenshot catches the pause
            // screen. Player 0 owns it, as a solo press would. Same single-fire shape as --crash.
            if (_spec.Labs.DebugPauseFrame is int pauseFrame && !_debugPauseFired && clock.Frame >= pauseFrame)
            {
                _debugPauseFired = true;
                _pauseState?.TryToggle(0);
            }
            // --debug-scoreboard: each mode director's single-fire force, the Dogfight's a scripted
            // kill and Instant Action's attributed to P1, so a results board reads non-zero.
            // Which modes have a force at all: docs/architecture.md on GameSession.cs.
            if (_spec.Labs.DebugScoreboard)
            {
                _dogfight?.ForceDebugScoreboard();
                _iaDirector?.ForceDebugScoreboard();
            }
        }
        if (clock.Mode == GameClock.RunMode.FixedStep)
            GodotWorldQuery.FlushQueuedShapes();
        for (int i = 0; i < clock.Steps; i++)
        {
            // Per substep and before it, the same order the realtime adapter takes.
            _wire.Step(clock.Dt);
            _simulation?.Step(clock.Dt);
        }

        _campaign?.TraceObjectives(_rigs.Count > 0 ? _rigs[0].Controller : null);
    }

    // The mission-end hold presents one unchanged flown frame: the session and authored-animation
    // clocks both stay quiet while CampaignDirector alone counts down the hand-off.
    private void HoldEndingFrame()
    {
        if (_clock == null)
        {
            return;
        }
        _clock.SimHeld = true;
        _clock.AuthoredAnimationHeld = true;
    }

    // The surface-vehicle runtime, built once on the first roster or generator that can need one
    // and only where a chapter world exists to copy a hull out of. Null on a bare stage.
    private SurfaceVehicleRuntime? EnsureSurfaceVehicles(BuildState state)
    {
        if (_surfaceVehicles != null)
        {
            return _surfaceVehicles;
        }
        if (state.Gamez is not { } gamez || state.WorldScene is not { } scene
            || state.WorldRuntime is not { } runtime || _worldRoot == null)
        {
            return null;
        }
        _surfaceVehicles = new SurfaceVehicleRuntime(gamez, scene, runtime,
            VehicleDefs.Load(state.Zrdr), runtime.WorldRoot ?? _worldRoot)
        {
            Strings = state.Data.Messages,
        };
        _worldRoot.AddChild(_surfaceVehicles);
        return _surfaceVehicles;
    }

    // Maps the simulation's named phases onto this session's concrete owners.
    private sealed class SessionSimulationRuntime(GameSession session) : ISessionSimulationRuntime
    {
        private readonly List<FlightController> _eligibleAiAircraft = new();

        public bool SimHeld => session._clock?.SimHeld ?? false;
        public bool EndingHold => session._campaign?.Leaving ?? session._career?.LeavingOnHook ?? false;

        public void StepEndingHold(float dt)
        {
            session.HoldEndingFrame();
            session._campaign?.Step(dt);
            session._career?.Step(dt);
        }

        public void CaptureAiAircraft()
        {
            _eligibleAiAircraft.Clear();
            _eligibleAiAircraft.AddRange(session.AiPlanes);
            session._wire.World?.Admit(session.AiPlanes);

            // Ahead of the seats: a stunt race bot on its rail sweeps a probe in their phase.
            session._zeppelins?.NoteHulls();
        }

        public void StepIncomingFire(float dt) => session._incomingFire?.SimStep(dt);
        public void StepProjectiles(float dt) => session._projectiles?.SimStep(dt);

        // Every SEAT, not every pane: a seat flown elsewhere steps here too, which is where its
        // received history is advanced and read (FlightController.RemoteOwned). Outside a network
        // match the two lists hold the same rigs.
        public void StepHumanAircraft(float dt)
        {
            session._raceDirector?.StepBots();
            foreach (var rig in session._seatRigs)
                rig.Controller?.SimStep(dt);
            // After every seat: a run started this step was started inside the window it saw.
            session._raceDirector?.Step(dt);
            session._wire.BroadcastAircraftState();
            session._wire.TraceStep();
        }

        public void StepZeppelins(float dt) => session._zeppelins?.SimStep(dt);
        public void StepTurretEmplacements(float dt) => session._turretEmplacements?.SimStep(dt);
        public void StepGenerators(float dt) => session._generators?.SimStep(dt);
        public void StepSurfaceVehicles(float dt) => session._surfaceVehicles?.SimStep(dt);

        // The one walk --perf's ai_ms measures (src/Utils/AiStepCost.cs): every AI aircraft's whole
        // sim step, bracketed here rather than per aircraft so the count it divides by is the
        // membership captured at step entry.
        public void StepCapturedAiAircraft(float dt)
        {
            AiStepCost.Open();
            foreach (var aircraft in _eligibleAiAircraft)
                aircraft.SimStep(dt);
            AiStepCost.Close(_eligibleAiAircraft.Count);
            session._wire.World?.StepSends();
        }

        public void StepLandingApproaches()
        {
            // A career sortie's hookup is live only on its way home, so an earlier pass starts nothing.
            bool open = session._career is not { HookOpen: false };
            if (open)
            {
                session._landings?.Tick();
            }

            session._wire.Starts?.Step();

            // A win with no zeppelin to dock on: the same button leaves through the way out.
            var career = session._career is { FlyOutOffered: true } c ? c : null;
            // A career race's finished pilot ends its final run the same way, instead of waiting out the bots.
            var race = session._spec.World.CareerRace != null ? session._raceDirector?.Race : null;
            if (session._landings == null && session._career == null && race == null)
            {
                return;
            }

            bool IsPerson(int index) => session._seatRigs.Exists(s => s.Controller is { IsBotSeat: false } p && p.PlayerIndex == index);

            // Per pane: only the human inside the sphere is shown the prompt, and only their own
            // button starts the row.
            foreach (var rig in session._rigs)
            {
                if (rig.Controller is { } flown)
                {
                    bool ends = race?.MayEndEarly(flown.PlayerIndex, IsPerson) == true;
                    flown.AutoLandOffered = career != null || ends || (open && session._landings?.OffersAutoLandTo(rig.Index) == true);
                    flown.AutoLandLeaves = career != null || ends;
                    if (career != null && flown.AutoLandPressed())
                    {
                        career.FlyOut();
                    }
                    else if (ends && flown.AutoLandPressed(throughSpectatorHold: true))
                    {
                        race!.EndEarly(flown.PlayerIndex, IsPerson);
                    }
                }
            }
        }

        // The career sortie steps in the same mission phase as Instant Action; one runs at a time.
        public void StepInstantAction(float dt)
        {
            session._iaDirector?.Step(dt);
            session._career?.Step(dt);
        }

        public void StepCampaign(float dt)
        {
            session.StepLegends();
            session._campaign?.Step(dt);
            if (EndingHold)
            {
                session.HoldEndingFrame();
            }
        }
        public void StepRadio(float dt) => session._voices?.Radio?.Tick(dt);
        public void StepSmokeScreens(float dt) => session._smokeScreens?.SimStep(dt);
        public void StepBeeperTags(float dt) => session._beeperTags?.SimStep(dt);
        public void StepAiVoice(float dt) => session._voices?.Voice?.Step(dt);
        public void StepVersus(float dt)
        {
            if (session._dogfight is not { } dogfight)
                return;
            // Ahead of the match clock, so a flag that ends the match is sent out on this step.
            dogfight.Flags?.Step(dt);
            dogfight.RearmPlay?.Step();
            dogfight.StepMatch(dt);
        }
    }
}
