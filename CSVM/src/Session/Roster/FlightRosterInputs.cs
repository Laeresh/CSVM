using System;
using System.Collections.Generic;
using CSVM.Effects;
using CSVM.Flight.Airframe;
using CSVM.Flight.Audio;
using CSVM.Flight.Camera;
using CSVM.Flight.Hangar;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Roster;

/// <summary>Builds the hidden results board a solo stunt run wakes when its last zone is cleared.
/// It takes the run, the plane and context lines that head the board, and the key the best time is
/// stored under. The rerun is what its Restart row calls, and the camera fills its photograph
/// strip.</summary>
internal delegate Control SoloStuntBoard(StuntMission run, string planeDisplay, string context,
    string scoreKey, Action rerun, StuntCapture shots);

internal sealed class FlightRosterPolicy
{
    public (FlightInput Input, float Duration)[][]? HoldSets { get; init; }
    public IReadOnlyList<(float At, float Lever)>? LeverSteps { get; init; }
    public IReadOnlyList<LoadoutChoice?> MenuLoadouts { get; init; } = Array.Empty<LoadoutChoice?>();
    public IReadOnlyList<CustomPlaneDef?> MenuCustomPlanes { get; init; } = Array.Empty<CustomPlaneDef?>();
    public IReadOnlyList<string> PlaneNames { get; init; } = Array.Empty<string>();
    public string PlaneName { get; init; } = "player_bhawk";
    public string Chapter { get; init; } = "";
    public string Mission { get; init; } = "";
    public string Scenario { get; init; } = "";
    public string? LoadoutOverride { get; init; }
    public string? RocketOverride { get; init; }
    public string? TargetSelect { get; init; }
    public string HudFontTestText { get; init; } = "";
    public int AnimLod { get; init; }
    public int GunSelect { get; init; }
    public int View { get; init; }
    public PilotViewMode ViewMode { get; init; }
    public Vector2 PinnedLook { get; init; }
    public int? AmmoCap { get; init; }
    public int? AiAttackSkill { get; init; }
    public bool AiAttackSkillExplicit { get; init; }

    /// <summary>The session difficulty (<see cref="CSVM.Flight.Hangar.Difficulty"/>), which scales enemy
    /// armour and health and shifts an enemy pilot's nine ratings at spawn. An Instant Action wave's
    /// skill overrides it per spawn through <see cref="AiSpawn.Difficulty"/>.</summary>
    public int Difficulty { get; init; } = CSVM.Flight.Hangar.Difficulty.Normal;

    /// <summary>The guests whose co-op flight scales enemy aircraft hulls
    /// (<see cref="CSVM.Flight.Hangar.Difficulty.CoopGuestFactor"/>), 0 off such a flight.</summary>
    public int CoopGuests { get; init; }

    /// <summary>The share of its airframe's attack range an AI pilot notices a target at
    /// (<c>Career.CareerDirector.SightOf</c>), 1 outside a career night.</summary>
    public float Sight { get; init; } = 1f;

    /// <summary>The saved targeting setting (<see cref="CSVM.Flight.Weapons.TargetSelection.NearestAfterKill"/>),
    /// off by default, which is the decoded head rule.</summary>
    public bool NearestAfterKill { get; init; }
    /// <summary>The saved automatic head turn
    /// (<see cref="CSVM.Flight.Camera.SeatLook.AutoHeadTurn"/>), null where never set, which
    /// leaves the <c>headLook.autohead</c> config key deciding.</summary>
    public bool? AutoHeadTurn { get; init; }

    /// <summary>The gun aim assist level (<see cref="SeatTargeting.AimAssistLevel"/>), Original by default.</summary>
    public AimAssistLevel AimAssistLevel { get; init; }

    /// <summary>The lead marker (<see cref="SeatTargeting.LeadMarker"/>), off by default.</summary>
    public bool LeadMarker { get; init; }

    /// <summary>The throttle plate beside the speedometer (<see cref="FlightHud.ThrottlePlate"/>),
    /// off by default.</summary>
    public bool ThrottlePlate { get; init; }
    public bool AutoFire { get; init; }
    public bool AutoFireRockets { get; init; }

    /// <summary>Whether each human seat's headlight switch starts on (<c>--headlight</c>).</summary>
    public bool HeadlightOn { get; init; }
    public bool DebugMarkers { get; init; }
    public bool DebugScoreboard { get; init; }

    /// <summary>Whether each local seat's aircraft draws as a race ghost to its own cameras
    /// (<c>--debug-race-ghost</c>). A capture aid for the ghost's dither on one seat.</summary>
    public bool DebugRaceGhost { get; init; }
    public bool EmptyStage { get; init; }
    public bool HudFontTest { get; init; }
    public bool InfiniteAmmo { get; init; }
    public bool NoDamage { get; init; }

    /// <summary>Whether the launch flies a career sortie or air race, whose seats each carry their own fit.</summary>
    public bool CareerSeats { get; init; }

    /// <summary>What the pilot of each roster seat gives the plane a person flies there. The session passes a career's
    /// (<c>CareerSorties.BonusOf</c>), whose namespace stands above this one.</summary>
    public Func<int, PilotBonus> PilotBonusOf { get; init; } = static _ => PilotBonus.None;
    public bool NoAssist { get; init; }
    public bool WeaponLab { get; init; }

    /// <summary>Whether a human seat may take the desktop mouse while it flies
    /// (<see cref="MouseCapture.Allowed"/>, whose ⚠ carries the reason for each half of the
    /// answer).</summary>
    public bool MouseCaptureAllowed { get; init; }

    /// <summary>Whether a human rig builds its interior for the stereo path
    /// (<see cref="CSVM.Flight.Hud.XrCockpit"/>): that path is live. A stereo session builds no
    /// cockpit pass (<see cref="CSVM.Flight.Hud.CockpitOverlay.InteriorInPass"/>), so the interior
    /// stays in the main world whatever <c>--no-cockpit-pass</c> says.</summary>
    public bool XrInterior { get; init; }

    /// <summary>The per-plane VR cockpit data a stereo interior is built with
    /// (<c>data/vr_cockpits.json</c>), read once per session and only under
    /// <see cref="XrInterior"/>. Every other session holds the defaults and opens no file.</summary>
    public VrCockpits XrCockpits { get; init; } = VrCockpits.Defaults;

    /// <summary>The frame the headset's chase rides (<c>--xr-chase=</c>), handed to the seat the
    /// headset flies (<see cref="FlightController.Headset"/>) and read only under
    /// <see cref="XrInterior"/>.</summary>
    public XrChase XrChase { get; init; }

    /// <summary>Whether each human pane's spyglass is armed at level load
    /// (<see cref="Spyglass.MachineDefaultFor"/>, answered once for the session's pane count).</summary>
    public bool SpyglassOn { get; init; } = Spyglass.DefaultOn;

    /// <summary>The policy <paramref name="spec"/> asks for. <paramref name="sight"/> is
    /// <see cref="Sight"/>, which a career has to pass and every other mode leaves at 1. A null
    /// <paramref name="bonusOf"/> leaves <see cref="PilotBonusOf"/> at none.</summary>
    public static FlightRosterPolicy From(SessionSpec spec, bool spyglassOn = Spyglass.DefaultOn, float? sight = null,
        Func<int, PilotBonus>? bonusOf = null) => new()
        {
            PilotBonusOf = bonusOf ?? (static _ => PilotBonus.None),
            SpyglassOn = spyglassOn,
            HoldSets = spec.Aircraft.HoldSets,
            LeverSteps = spec.Aircraft.LeverSteps,
            MenuLoadouts = spec.Aircraft.MenuLoadouts,
            MenuCustomPlanes = spec.Aircraft.MenuCustomPlanes,
            PlaneNames = spec.Aircraft.PlaneNames,
            PlaneName = spec.Aircraft.PlaneName,
            Chapter = spec.World.Chapter,
            Mission = spec.World.Mission,
            Scenario = spec.World.Scenario,
            LoadoutOverride = spec.Aircraft.LoadoutOverride,
            RocketOverride = spec.Aircraft.RocketOverride,
            TargetSelect = spec.Aircraft.TargetSelect,
            HudFontTestText = spec.Probes.HudFontTestText,
            AnimLod = spec.Look.AnimLod,
            GunSelect = spec.Aircraft.GunSelect,
            View = spec.Placement.View,
            ViewMode = spec.Placement.ViewMode,
            PinnedLook = spec.Placement.PinnedLook,
            AmmoCap = spec.Aircraft.AmmoCap,
            AiAttackSkill = spec.Aircraft.AiAttackSkill,
            AiAttackSkillExplicit = spec.Aircraft.AiAttackSkillExplicit,
            Difficulty = spec.Aircraft.Difficulty,
            CoopGuests = spec.Match.CoopGuests,
            Sight = sight ?? (spec.World.Career ? throw new ArgumentNullException(nameof(sight), "a career spec needs its sight") : 1f),
            NearestAfterKill = spec.Aircraft.NearestAfterKill,
            AutoHeadTurn = spec.Placement.AutoHeadTurn,
            AimAssistLevel = spec.Aircraft.AimAssistLevel,
            LeadMarker = spec.Aircraft.LeadMarker,
            ThrottlePlate = spec.Aircraft.ThrottlePlate,
            AutoFire = spec.Aircraft.AutoFire,
            AutoFireRockets = spec.Aircraft.AutoFireRockets,
            HeadlightOn = spec.Aircraft.HeadlightOn,
            DebugMarkers = spec.Labs.DebugMarkers,
            DebugScoreboard = spec.Labs.DebugScoreboard,
            DebugRaceGhost = spec.Labs.DebugRaceGhost,
            EmptyStage = spec.World.EmptyStage,
            HudFontTest = spec.Probes.HudFontTest,
            InfiniteAmmo = spec.Aircraft.InfiniteAmmo,
            NoDamage = spec.Aircraft.NoDamage,
            CareerSeats = spec.World.Career || spec.World.CareerRace != null,
            NoAssist = spec.Aircraft.NoAssist,
            WeaponLab = spec.Labs.WeaponLab,
            // The display is read here, a property of the launch, not the seat; the hidden test desktop is a
            // real one. The scripted arm keeps a suite's mouse mode its own. The weapon lab parks by a click,
            // so it keeps the pointer free.
            MouseCaptureAllowed = !spec.Labs.WeaponLab && MouseCapture.Allowed(
            DisplayServer.GetName() != "headless", spec.Det, spec.IsScripted || MouseCapture.ScriptedLaunch),
            // Read here for the same reason: the stereo path is the process's, booted before any session.
            XrInterior = XrCockpit.Live,
            XrCockpits = XrCockpit.Live ? VrCockpits.Load() : VrCockpits.Defaults,
            XrChase = spec.Placement.XrChase,
        };
}

internal sealed class AircraftAssemblyResources
{
    public GameZ PlanesGamez { get; init; } = null!;
    public Func<string, PlaneStats> StatsFor { get; init; } = null!;
    public Func<string, string?, PlaneStats> AiStatsFor { get; init; } = null!;
    public Func<string, CamParams> CamParamsFor { get; init; } = null!;
    public WeaponDefs WeaponDefs { get; init; } = null!;
    public Messages WeaponMessages { get; init; } = null!;
    public StockLoadouts StockLoadouts { get; init; } = null!;
    public TurretDefs? TurretDefs { get; init; }
    public ShakeDefs Shakes { get; init; } = null!;
    public TextureArchive Textures { get; init; } = null!;
    public HudFont? HudFont { get; init; }
    public Texture2D? ReticleTex { get; init; }
    public RandomNumberGenerator PaintRng { get; init; } = null!;
    public ZrdrSet Zrdr { get; init; } = ZrdrSet.None;
}

internal sealed class FlightWorldBindings
{
    public ProjectilePool Projectiles { get; init; } = null!;
    public Func<IReadOnlyList<Vector3>>? HumanPositions { get; init; }

    /// <summary>The session's zeppelin hulls, for the contact probes (<c>FlightController.MovingHulls</c>).
    /// A closure, since the hulls are built after these bindings are.</summary>
    public Func<IReadOnlyList<MovingHull>?>? MovingHulls { get; init; }
    public EffectAmbience Ambience { get; init; } = EffectAmbience.Still;
    public GameZ Gamez { get; init; } = null!;
    public SceneBuilder? WorldScene { get; init; }
    public AnimRuntime? WorldRuntime { get; init; }
    public AnimRuntime? WorldEffects { get; init; }
    public ISurfaceVehicles? SurfaceVehicles { get; init; }
    public SurfaceDefTable? TouchdownDefs { get; init; }
    public AnimProgram? CrashProgram { get; init; }
    public SoundArchive? Sounds { get; init; }
    public Dictionary<string, SoundDef>? SoundDefs { get; init; }
    public Dictionary<string, SoundGroup>? SoundGroups { get; init; }

    /// <summary>The session's one engine duck, handed to every engine voice the roster builds, own
    /// ship and AI alike. A radio line lowers them all through the same gain.</summary>
    public EngineVoiceDuck? VoiceDuck { get; init; }
    public ZrdrSet ChapterZrdr { get; init; } = ZrdrSet.None;
    public ZrdrSet MissionZrdr { get; init; } = ZrdrSet.None;

    /// <summary>Whether a biome's night stands over <see cref="ChapterZrdr"/>, whose data is a day chapter's.</summary>
    public bool BiomeNight { get; init; }
    public bool DebugCollision { get; init; }

    /// <summary>The live fog band (near, far) the spyglass's range gate reads, for one pane by its
    /// <c>PlayerRig.Index</c>: each pane wears its own camera's zone. A closure rather than the
    /// pair itself: the zone apply rewrites it mid-mission, and the weather rig is built after
    /// these bindings are.</summary>
    public Func<int, Vector2>? FogRange { get; init; }

    /// <summary>The weight of one pane's sonic or flash wash this frame, by its <c>PlayerRig.Index</c>
    /// (<c>ScreenFlash.BlindingFor</c>, smoke excluded). The target marker hides while it shows. A
    /// closure for the same reason as <see cref="FogRange"/>.</summary>
    public Func<int, float>? WashWeight { get; init; }

    /// <summary>The session's race flag: true wherever the session runs a race, whatever carries
    /// it. Both assemblers stamp it on every aircraft (<c>SeatModes.Racing</c>), and the human
    /// one also builds the pilot unarmed, ghosted and labelled. False leaves every build as it was.
    /// </summary>
    public bool Racing { get; init; }
}

internal sealed class HumanRosterBindings
{
    /// <summary>Seats, not panes. A network match's remote guests are counted here too, which is
    /// what sizes the spawn walk and the scoreboard over the whole field.</summary>
    public int RigCount { get; init; }

    /// <summary>The network match's seat roster, indexed by seat, empty outside one (which reads
    /// as every seat local). A seat without <see cref="Net.NetSeat.HasPane"/> is assembled with an
    /// aircraft, a spawn slot, a score row and a marker colour. It gets no pane, HUD, camera,
    /// listener or input device. Where a seat names an airframe, the roster's pick beats this
    /// machine's launch flags: every peer has to build the same field.</summary>
    public IReadOnlyList<Net.NetSeat> NetSeats { get; init; } = Array.Empty<Net.NetSeat>();

    /// <summary>Whether a guest's seat left the mission, by seat. Its inert aeroplane stays in the
    /// world but is no person an AI's far-field plant measures against. Null: nobody has left.
    /// </summary>
    public Func<int, bool>? SeatLeft { get; init; }

    /// <summary>The fit a seat with no pane here carries, by seat, or null for its stock fit.
    /// </summary>
    public Func<int, LoadoutChoice?>? SeatFit { get; init; }

    /// <summary>The custom plane a seat with no pane here carries, by seat, or null for its stock
    /// airframe. Its hit volumes and damage parts must match the owner's, since the shooter decides
    /// hits.</summary>
    public Func<int, CustomPlaneDef?>? SeatBuild { get; init; }
    public float MixGain { get; init; } = 1f;

    /// <summary>The pads each of this machine's players reads, indexed by local player, never by
    /// seat (<see cref="Net.NetSeats.LocalOrdinal"/>). Null reads every pad.</summary>
    public int[][]? PadAssignment { get; init; }
    public PauseState PauseState { get; init; } = null!;

    /// <summary>Builds a solo stunt run's results board, the screen being the caller's to make. Null
    /// builds none, so a seat flying a solo run has no board to hold it.</summary>
    public SoloStuntBoard? StuntBoard { get; init; }

    /// <summary>The session's score store, opened afresh on each call, which a course run's HUD reads
    /// its bests from and records its segments into. Null shows no delta.</summary>
    public Func<ScoreStore>? CourseScores { get; init; }

    /// <summary>The graphics-mode action a local seat fires, the Launcher's live switch; null
    /// leaves it inert.</summary>
    public Action? ToggleGraphicsMode { get; init; }

    /// <summary>The HUD mode step a local seat fires, the session's own across every pane; null
    /// leaves it inert.</summary>
    public Action? CycleHudMode { get; init; }

    /// <summary>The HUD layout editor a local seat opens over its own pane, the session's own; null
    /// leaves it inert.</summary>
    public Action<FlightController>? EditHudLayout { get; init; }

    /// <summary>What a local seat's recenter action does: the VR seat's recenter, null in a flat
    /// session, which leaves the action inert.</summary>
    public Action? RecenterHeadset { get; init; }
    public List<SpawnPoint>? SpawnList { get; init; }
    public int SpawnBase { get; init; }
    public StuntMission? StuntZones { get; init; }

    /// <summary>The count a stunt run reruns behind, solo or in a race, or null for none.
    /// ⚠ Null under <c>--det</c>, so a scripted run stays byte-identical.</summary>
    public IReadOnlyList<StartCountPhase>? RerunCount { get; init; }

    /// <summary>The count a stunt run's first start runs: the rerun count solo, a race's
    /// opening count in a race. Begun only on a seat that carries <see cref="RerunCount"/>.</summary>
    public IReadOnlyList<StartCountPhase>? FirstStartCount { get; init; }

    /// <summary>The rof tree's menu sound folder, whose shipped UI sounds a start count beeps
    /// with. Null leaves the count silent.</summary>
    public SoundArchive? MenuSounds { get; init; }
    public StuntRace? Race { get; init; }

    /// <summary>A network race's feed off a local seat's run, in place of
    /// <see cref="StuntRace.Follow"/>. The host follows the run, and a guest reports it to the host.
    /// Null in split screen.</summary>
    public Action<int, StuntMission>? RaceFeed { get; init; }
    public VersusMatch? VersusMatch { get; init; }
    public IReadOnlyList<PlayerRig> Rigs { get; init; } = Array.Empty<PlayerRig>();
    public string? InstantActionPlayerPlaneNode { get; init; }
    public bool InstantActionActive { get; init; }
    public bool Coop { get; init; }
    public SmokeScreens? SmokeScreens { get; init; }
}
