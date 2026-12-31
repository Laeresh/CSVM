using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Spec;

/// <summary>The session shapes, closed. Every launch is exactly one of these; <c>Stunt</c>,
/// <c>Versus</c>, <c>Players</c>, <c>EmptyStage</c>, <c>NodeName</c> and <c>DamageLab</c> are
/// modifiers on top of one, not shapes of their own.</summary>
public enum SessionMode
{
    /// <summary>No content arg (or <c>--menu</c>): the launchscreen picks the session.</summary>
    Menu,
    Fly,
    Viewer,
    Freecam,
    AnimLab,
}

/// <summary>The probes that wear a mode as a disguise: each drives and ends a session by itself,
/// and each asks for the mode that gives it the world it needs. Naming them keeps the coercion
/// visible instead of letting <see cref="SessionMode"/> inherit it as if the user had asked.</summary>
public enum SessionProbe
{
    None,
    /// <summary><c>--damage-test</c>: needs a world with no aircraft in it → freecam.</summary>
    DamageTest,
    /// <summary><c>--effects-test</c>: same world, same reason → freecam.</summary>
    EffectsTest,
    /// <summary><c>--weapon-test</c>: needs a parked plane to mount weapons on → viewer.</summary>
    WeaponTest,
}

/// <summary>The menu's flight modes. Carried in the typed <c>LaunchExit</c> into
/// <see cref="SessionSpec.FromMenu"/>, which turns the pick into
/// <see cref="ModeSpec.Stunt"/>/<see cref="ModeSpec.Versus"/>. It lives here so the menu's
/// own tests stay engine-free.</summary>
public enum MenuMode
{
    Free,
    Stunt,
    Versus,
}

/// <summary>The mission types the Multiplayer Lobby's Type box lists, in its order: the string
/// table's three, then the remake's Stunt Race. The byte is the wire's
/// (<c>DogfightOptionsMessage.MissionType</c>), so a value never moves. A session reads its type
/// off <see cref="MatchSpec.MissionType"/>.</summary>
public enum DogfightMissionType : byte
{
    /// <summary>Capture the Flag, two lobby teams on a chapter's <c>MP2</c> map.</summary>
    CaptureTheFlag = 0,

    /// <summary>Deathmatch, the Dogfight every lobby flies, and the type of every launch that
    /// names none.</summary>
    Deathmatch = 1,

    /// <summary>Zeppelin vs Zeppelin, the first two lobby teams each flying a hull on a chapter's
    /// <c>MP3</c> map.</summary>
    ZeppelinVsZeppelin = 2,

    /// <summary>Stunt Race, a remake-only mode: a time-attack race over the chapter's Instant
    /// Action Danger Zone course, its <c>IA1</c> world, with weapons off.</summary>
    StuntRace = 3,
}

/// <summary>The enhanced presentation's screen-space passes and world layers, as doors a run can
/// close one at a time. Each can lay a pattern of its own over the frame. Bisecting a full-screen
/// artefact means rendering one pose per closed door until the pattern goes. Reaches
/// <c>--graphics=enhanced</c> alone, the faithful path running none of them.</summary>
[Flags]
public enum EnhancedPasses
{
    None = 0,

    /// <summary><c>--no-ssao</c>: the ambient-occlusion pass.</summary>
    Ssao = 1,

    /// <summary><c>--no-ssr</c>: screen-space reflection on the water.</summary>
    Ssr = 2,

    /// <summary><c>--no-glow</c>: the glow pass; the AgX tonemap stays.</summary>
    Glow = 4,

    /// <summary><c>--no-soft-shadows</c>: the sun's penumbra, angular distance and blur both 0,
    /// leaving a hard shadow edge rather than no shadow.</summary>
    SoftShadows = 8,

    /// <summary><c>--no-ocean</c>: the wave ocean (<c>Effects.Ocean</c>), so the flat sea-level
    /// sheet draws as it does without one.</summary>
    Ocean = 16,
}

/// <summary>One <c>--ai=</c> entry: the airframe, plus the optional tokens that follow it.
/// <c>Count</c> is the entry's <c>n=</c>, so one entry stands for a whole squadron rather than a
/// plane. <c>Team</c> is its <c>team=</c>, and it is the only way two CLI planes can be put on the
/// SAME side: a spawn that names none takes its own banded id through
/// <see cref="Flight.Weapons.AimAssist.TeamOfPilot"/>, which makes every CLI plane hostile to every other.
/// <c>Pos</c> overrides the squadron's placement outright, in world metres.</summary>
public readonly record struct AiPlaneEntry(string Plane, string? Net = null, int? Accent = null,
    string? Def = null, int? Team = null, int Count = 1, Vector3? Pos = null);

/// <summary>One bot seat a scripted network host adds (<c>--vs-bot=</c>, <c>--vs-bots=</c>).
/// <c>Plane</c> is an airframe node as written, stock or a plane mod's id, checked at seating. Null
/// is Random, which the host resolves at launch.
/// <c>Team</c> is a lobby team number, 0 for none. An empty <c>Callsign</c> is drawn by the host
/// from the pilot names.</summary>
public readonly record struct VsBotEntry(string? Plane, Net.NetBotSkill Skill, int Team, string Callsign);

/// <summary>One <c>--zep=</c> request: the zeppelin record to graft onto the empty stage, and the
/// two overrides the stage needs. <c>Team</c> reaches the hull as the borrowed def's own team id,
/// through <c>ZeppelinRuntime.AuthoredTeam</c> and not as a stamp on the part pools. The rule that
/// gives a zone the team its flagged <c>panels</c> child carries still runs. <c>Pos</c> replaces the record's authored seat, world metres. <c>Net</c> is its
/// <c>net=</c>: name <see cref="Mech3.Scene.EmptyStage.PatrolNetName"/> and the hull flies the stage's
/// built-in ring instead of station-keeping on the one-node net the graft otherwise builds.</summary>
public readonly record struct ZepStageSpec(string Chapter, string Mission, string Record,
    int? Team = null, Vector3? Pos = null, string? Net = null);

/// <summary><c>--zeppelin-duel=</c>'s two hulls, each a class's name or an original's graft
/// (<see cref="WorldSpec.OriginalZeppelins"/>). They pass broadside <c>RangeM</c> apart, and the sim stops after <c>CapS</c>.</summary>
public readonly record struct ZeppelinDuelSpec(string A, string B, float RangeM, float CapS)
{
    /// <summary>The broadside distance between the two parallel courses, metres: inside a class gun turret's 500 m detection range.</summary>
    public const float DefaultRangeM = 500f;

    /// <summary>The sim seconds a duel runs before it is a draw.</summary>
    public const float DefaultCapS = 300f;
}

/// <summary>The career sortie a launch flies as plain values, <c>Job</c> a <c>Session.Career.JobType</c>, since this family ranks
/// below the career's types; <c>Session.Career.CareerDirector</c> rebuilds the contract. Fewer seats than the captain
/// plus <c>Wingmen</c> fly fewer wingmen; a base defence alone carries <c>Defence</c>, every sortie the option flags
/// from <c>PilotDeath</c> on.
/// <c>Shown</c> counts the hidden items the board revealed (<c>CareerState.Reveals</c>); <c>Target</c>, <c>Livery</c> and
/// <c>Ally</c> are the faction, its paint and its allied gang.
/// <c>Event</c> is a <c>Session.Career.EventSortieKind</c> value and <c>Rebels</c> the gang seats flown against it; <c>Generated</c>
/// is the world <see cref="SessionSpec.FromCareer"/> stages under <c>Sky</c> and <c>Weather</c>. <c>Scenario</c> and <c>ScenarioHash</c> name a board
/// scenario, <c>ScenarioText</c> a test flight's file, the <c>Zeppelin</c> fields the gang's hull (null for the mooring's or livery's own).
/// <c>HullClass</c> is the job's hull over the contract's pick, <c>HullFitting</c> the cargo hull's crane or deck,
/// <c>Haul</c> a tip's haul, and <c>PilotStats</c> the <see cref="FeltRatings"/> switch.</summary>
public readonly record struct CareerSortieSpec(int Job, int Threat, ulong Seed, int Wingmen,
    IReadOnlyList<CareerSeatSpec>? Seats = null, CareerDefenceSpec? Defence = null, int Shown = 0, string? Livery = null, string? Target = null,
    string? Employer = null, bool Support = false, int Heat = 0, string? Rival = null, int Grudge = 0, int Fame = 0,
    CareerAceSpec? Ace = null, CareerAceSpec? RivalAce = null, bool DoubleCross = false, int? Traitor = null,
    int? Event = null, IReadOnlyList<CareerSeatSpec>? Rebels = null, Mech3.Generated.GeneratedStage? Generated = null, bool PilotDeath = true,
    bool SecondChances = true, bool Ironman = false, bool HuntersQuiet = false, int? Preset = null, string? Ally = null, string? Scenario = null,
    string? ScenarioHash = null, string? ScenarioText = null, string? ZeppelinName = null, string? ZeppelinClass = null, string? ZeppelinLivery = null, bool ZeppelinWires = false, string? ZeppelinPaint = null, int? ZeppelinDecal = null, byte[]? ZeppelinPicture = null, string? Sky = null, string? Weather = null,
    string? HullClass = null, string? HullFitting = null, int Haul = 0, bool PilotStats = false)
{
    /// <summary>The seat network seat <paramref name="seat"/> flies: the captain's at 0, else the one its guest was given. Null for neither.</summary>
    public CareerSeatSpec? SeatFor(int seat) => seat == 0 ? Seats?.FirstOrDefault() : Seats?.FirstOrDefault(s => s.Guest == seat);

    /// <summary>The six ratings a person in network seat <paramref name="seat"/> feels in flight, as
    /// <see cref="CareerPilotSpec"/> orders them. Null with the switch off, and in a loaner or spare, which names no pilot.</summary>
    public IReadOnlyList<int>? FeltRatings(int seat) => PilotStats ? SeatFor(seat)?.Pilot?.Skills : null;
}

/// <summary>A base defence's zeppelin as plain values: the best gunner's skill, 0 to 9. Then the
/// gun deck's and gas cells' factors (<c>Session.Career.CareerState.GunDeckFactor</c>, <c>GasCellsHullFactor</c>).
/// Then the cells' self-sealing in hp a second, 0 for none (<c>GasCellsSealRate</c>). <c>Kind</c> is who attacks,
/// a <c>Session.Career.DefenceKind</c> value: 0 an ambush's raiders, then the collectors, then the law's hunt (B15).</summary>
public readonly record struct CareerDefenceSpec(int GunnerSkill, double GunDeckFactor, double GasCellsHullFactor, double GasCellsSealRate = 0.0, int Kind = 0);

/// <summary>A career pilot's three hidden AI stats, rolled once when they join (<c>Session.Career.CrewMember.RollHidden</c>),
/// saved and never changed. A save and the co-op snapshot write them as one array in this order.</summary>
public readonly record struct HiddenStats(int DareDevil, int StunRecovery, int Talker)
{
    /// <summary>The stats read back from <see cref="ToArray"/>'s order.</summary>
    public static HiddenStats Of(IReadOnlyList<int> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return new(values[0], values[1], values[2]);
    }

    /// <summary>The stats as the array a save writes.</summary>
    public int[] ToArray() => new[] { DareDevil, StunRecovery, Talker };
}

/// <summary>A roster ace as plain values (<c>Session.Career.RosterAce</c>). <c>CareerSortieSpec.Ace</c> is the one a bounty
/// or duel hunts, <c>RivalAce</c> the leader of a rival's team 3 flight. <c>Militia</c> is its paint, <c>Traits</c> its trait bits.
/// <c>Skills</c> holds four ratings (gunnery, airmanship, nerve, teamwork), not a pilot's six stats. An ace is rolled
/// and grows on four; <c>CrewMember.FromFour</c> spreads them to six when it takes a seat.</summary>
public sealed record CareerAceSpec(int Id, string Name, int Airframe, string Militia, IReadOnlyList<int> Skills, int Traits);

/// <summary>One gang plane a career sortie seats, as <c>CareerSorties.SeatOf</c> builds it from a plane
/// instance; seat 0 is the captain's, the rest AI wingmen. <c>Plane</c> is its index in the career's plane
/// list, <c>Build</c> its hangar record, <c>Pilot</c> its flier (null where none was named).
/// <c>ZoneDamage</c> holds the armour units each zone has lost, in <c>Session.Career.ArmourZone</c>
/// order, and <c>DamagedParts</c> <c>Session.Career.PlaneParts</c> bits. <c>Fit</c> is the ammunition
/// and ordnance loaded from the hold, null for the build's own slug and stock rockets.
/// <c>ShippedSkins</c> flies the airframe's shipped skins in place of the build's paint.
/// <c>Guest</c> is the network seat of the co-op guest flying it in an AI wingman's place, null for a gang flier.</summary>
public sealed record CareerSeatSpec(int Plane, CustomPlaneDef Build, IReadOnlyList<int> ZoneDamage,
    int DamagedParts, LoadoutChoice? Fit, CareerPilotSpec? Pilot = null, bool ShippedSkins = false, int? Guest = null);

/// <summary>The crew member flying a career seat, as plain values. <c>Id</c> is their career crew id.
/// <c>Skills</c> holds the six tabletop stats in <c>Session.Career.PilotSkill</c>
/// order, 0 to 9, a seated ace's four ratings spread to six. <c>Traits</c> holds <c>Session.Career.PilotTraits</c>
/// bits. <c>Name</c> is what the targeting readout and the radio call the wingman. <c>Hidden</c> is null for a
/// pilot without them, a rolled ace.</summary>
public sealed record CareerPilotSpec(int Id, IReadOnlyList<int> Skills, int Traits, string? Name = null, HiddenStats? Hidden = null);

/// <summary>
/// One immutable value for everything the command line settles about a session: parsed once,
/// then resolved once. A consumer reads an answer instead of re-deriving one.
/// The spec <see cref="Parse"/> returns is RESOLVED. The mode flags arrive as private fields and
/// arbitration turns them into <see cref="ModeSpec.Mode"/>; see <see cref="Resolve"/> for the step order.
/// ⚠ Pure, no engine state, no globals, no logging, no clock. Complaints go to
/// <see cref="Warnings"/>, never a print.
/// </summary>
public sealed record SessionSpec
{
    /// <summary>The mission a Deathmatch launch flies, free-for-all or team. The original's session
    /// setup loads mission 1 for both (docs/org/loading-screen.md), and only <c>mp1.gw</c> and
    /// <c>mp2.gw</c> leave the plain rearm bases on (docs/org/multiplayer-rearm.md).</summary>
    public const string DeathmatchMission = "MP1";

    /// <summary>The mission a Capture the Flag launch flies. Each chapter that ships the flags lays
    /// them out in <c>MP2</c>, and only <c>mp2.gw</c> leaves them on (docs/formats/interp.md).
    /// </summary>
    public const string CtfMission = "MP2";

    /// <summary>The mission a Zeppelin vs Zeppelin launch flies. Every chapter lays out its two hulls,
    /// <c>multiplayer1zep</c> and <c>multiplayer2zep</c>, in <c>MP3</c> (docs/org/multiplayer-zvz.md).
    /// </summary>
    public const string ZvzMission = "MP3";

    /// <summary>The mission a lobby Stunt Race flies: the chapter's Instant Action world, whose
    /// <c>ia.json</c> carries the Danger Zone course. No multiplayer folder ships one.</summary>
    public const string StuntRaceMission = "IA1";

    private List<Note> _notes = new();

    // --det as written, a vote the bundle below is resolved from.
    private bool _detArg;

    private SessionSpec()
    {
    }

    /// <summary>The user args this spec was parsed from, verbatim and in order.</summary>
    public IReadOnlyList<string> Args { get; private set; } = Array.Empty<string>();

    /// <summary>Every complaint parse and resolution raised, in order. Nothing is logged here, the
    /// caller emits these, which is what keeps the type engine-free.</summary>
    public IReadOnlyList<Note> Warnings => _notes;

    // ---- The mode: raw votes in, one arbitrated answer out -------------------------------------

    /// <summary>A content-selecting arg was given, so the launchscreen is bypassed.</summary>
    public bool HasContentArg { get; private set; }

    /// <summary>What kind of session this is and how it starts (<see cref="ModeSpec"/>). Filled by
    /// <see cref="Parse"/>; a derived spec shares it.</summary>
    public ModeSpec Kind { get; private set; } = new();

    /// <summary>Which mode-coercing probe (if any) drives this session. The three vote for a mode
    /// like any other flag, and this names the vote.</summary>
    public SessionProbe Probe =>
        Probes.DamageTest ? SessionProbe.DamageTest
        : Probes.EffectsTest ? SessionProbe.EffectsTest
        : Probes.WeaponTest ? SessionProbe.WeaponTest
        : SessionProbe.None;

    /// <summary>Whether <c>_Ready</c> shows the launchscreen before building anything. Independent
    /// of <see cref="ModeSpec.Mode"/>: <c>--menu --chapter=C4</c> resolves to flight AND shows the menu.
    /// ⚠ True under <c>--run-tests</c> too, the harness is saved only by returning before the menu
    /// branch. Reproduced deliberately; the equivalence gate compares against it.</summary>
    public bool ShowsMenu => Kind.ForceMenu || !HasContentArg;

    /// <summary>Whether the boot sequence plays before the launchscreen. ⚠ Any argument at all
    /// suppresses it, so no test, golden or perf launch grows by the three minutes those movies
    /// run for. The skip flag (<see cref="ModeSpec.SkipIntro"/>) is read as well, so it denies the
    /// sequence by meaning rather than by being one more argument. It beats
    /// <see cref="ModeSpec.ForceIntro"/> because a suppressor another flag can overrule is not one.</summary>
    public bool PlaysBootSequence => !Kind.SkipIntro && (Kind.ForceIntro || Args.Count == 0);

    /// <summary>Whether the photosensitivity warning may stand before the boot sequence: only on a
    /// launch that plays it, with a player there to answer.</summary>
    public bool WarnsOfFlashing => PlaysBootSequence && !Det && !IsScripted;

    /// <summary>The session shape's name: the log file's, and the startup timing line's. ⚠ The
    /// "dump" arm omits <c>--dump-flight</c>, so a <c>--dump-flight</c> run logs as
    /// <c>menu-*.log</c>, on purpose.</summary>
    public string ModeName =>
        Host.CopyGameFiles != null ? "extract"
        : Kind.Mode == SessionMode.AnimLab ? "anim-lab"
        : Probes.DamageTest || Probes.EffectsTest || Probes.WeaponTest || Probes.RunTests ? "test"
        : Probes.DumpMarkers || Probes.DumpWeapons || Probes.DumpLoadout || Probes.DumpConfig || Probes.DumpMips || Probes.DumpAi
            || Probes.DumpMoonlit || Probes.DumpTileGrid || Probes.DumpSticks || Probes.DumpPath != null || Probes.DumpGeneratedMap != null ? "dump"
        : Kind.MovieName != null ? "movie"
        : Kind.Mode == SessionMode.Freecam ? "freecam"
        : Kind.Mode == SessionMode.Viewer ? "viewer"
        : Kind.Versus ? "vs"
        : Kind.Stunt ? "stunt"
        : Kind.Mode == SessionMode.Fly ? "fly"
        : "menu";

    /// <summary>Whether a flag will drive and end this session by itself, so nobody is at the
    /// controls: the window hides instead of asking for focus. ⚠ <c>--dump-flight</c>'s absence is
    /// a drift, not a decision, the same omission as <see cref="ModeName"/>'s, and it means a
    /// <c>--dump-flight</c> run turns the bundle on yet still asks for focus.</summary>
    public bool IsScripted =>
        Host.NoFocus || Probes.ScreenshotPath != null || Probes.ExportGltfPath != null || Probes.RunTests || Host.CopyGameFiles != null
        || Probes.DumpMarkers || Probes.DumpWeapons || Probes.DumpLoadout || Probes.DumpConfig || Probes.DumpMips || Probes.DumpAi
        || Probes.DumpMoonlit || Probes.DumpTileGrid || Probes.DumpSticks || Probes.DumpPath != null || Probes.DumpGeneratedMap != null
        || Probes.DamageTest || Probes.EffectsTest || Probes.WeaponTest || Host.ControlPort != null;

    /// <summary>Whether this session builds the world's colliders, the one definition every
    /// consumer reads. Flight needs them to fly into things; the headless damage sweep and the
    /// world damage lab need them because a kill's collider count would otherwise read zero and
    /// lie; <c>--collision</c> is the interactive request for them in a mode that builds none.</summary>
    public bool BuildsCollision => Kind.Fly || Probes.DamageTest || Labs.ForceCollision || Labs.DebugDamage != null;

    // ---- The world ----------------------------------------------------------------------------

    /// <summary>Which world and mission this session loads, and what populates it
    /// (<see cref="WorldSpec"/>). Filled by <see cref="Parse"/>; a derived spec shares it.</summary>
    public WorldSpec World { get; private set; } = new();

    /// <summary>Resolved. This run's stunt bests are kept in memory and never saved. It holds
    /// for a pinned run (<see cref="Det"/>), a scripted one (<see cref="ScriptedBy"/>, even under
    /// <c>--no-det</c>), synthetic splits (<see cref="LabSpec.DebugScoreboard"/>) and a career race. The <c>--scores=</c>
    /// flag beats it. The player's record then holds only played runs, and a scripted board reads
    /// the same on every machine.</summary>
    public bool ScoresThrowaway =>
        string.IsNullOrWhiteSpace(World.ScoresPath) && (Det || ScriptedBy.Length > 0 || Labs.DebugScoreboard || World.CareerRace != null);

    // ---- The aircraft -------------------------------------------------------------------------

    /// <summary>The aircraft flown and fought, their weapons, assists and liveries
    /// (<see cref="AircraftSpec"/>). Filled by <see cref="Parse"/>; a derived spec shares it.</summary>
    public AircraftSpec Aircraft { get; private set; } = new();

    // ---- The --det bundle, resolved in one place -----------------------------------------------

    /// <summary>Which flag turns the bundle on by driving and ending the session itself, in
    /// precedence order; empty when none does.</summary>
    public string ScriptedBy =>
        Probes.ScreenshotPath != null ? "--screenshot"
        : Probes.ExportGltfPath != null ? "--export-gltf"
        : Probes.DumpMarkers ? "--dump-markers"
        : Probes.DumpWeapons ? "--dump-weapons"
        : Probes.DumpLoadout ? "--dump-loadout"
        : Probes.DumpFlight ? "--dump-flight"
        : Probes.DumpConfig ? "--dump-config"
        : Probes.DumpMips ? "--dump-mips"
        : Probes.DumpAi ? "--dump-ai"
        : Probes.DumpMoonlit ? "--dump-moonlit"
        : Probes.DumpTileGrid ? "--dump-tilegrid"
        : Probes.DumpGeneratedMap != null ? "--dump-generated-map"
        : Probes.DamageTest ? "--damage-test"
        : Probes.EffectsTest ? "--effects-test"
        : Probes.WeaponTest ? "--weapon-test"
        : Probes.RunTests ? "--run-tests"
        : Host.ControlPort != null ? "--control"
        : World.ZeppelinDuel != null ? "--zeppelin-duel"
        : "";

    /// <summary><c>--det</c> was passed outright, rather than implied.</summary>
    public bool DetExplicit => _detArg;
    /// <summary>Resolved. The deterministic bundle is on: fixed-dt clock, pinned master
    /// seed, spawn 0, pinned liveries, no pads, no jitter. The <c>--no-det</c> flag beats both the
    /// implication and an explicit <c>--det</c>. It is the one way to ask for wall-clock
    /// behaviour, whatever else is on the command line.</summary>
    public bool Det => !Placement.NoDet && (DetExplicit || ScriptedBy.Length > 0);
    /// <summary>What turned the bundle on, for the announcement line.</summary>
    public string DetVia => DetExplicit ? "--det" : ScriptedBy;
    /// <summary>Whether the master seed is pinned rather than drawn from the clock. The anim lab
    /// pins it by nature, its whole point is an identical replay.</summary>
    public bool SeedPinned => Placement.Seed != null || Det || Kind.Mode == SessionMode.AnimLab;
    /// <summary>The master seed when it is pinned, else null, the clock draw stays outside, or
    /// this type would not be a function of its args (and a baseline would differ from itself).</summary>
    public ulong? PinnedSeed => SeedPinned ? Placement.Seed ?? Rng.DefaultSeed : null;
    /// <summary>Whether every gamepad is ignored: asked for, or implied by the bundle, a stick
    /// with drift steers the free camera and nudges the flight model.</summary>
    public bool PadsDisabled => Placement.NoPads || Det;

    // ---- Placement, as written on the command line --------------------------------------------

    /// <summary>Where the subject and camera start and how they are seated, and the values the
    /// bundle pins (<see cref="PlacementSpec"/>). Filled by <see cref="Parse"/>; a derived spec
    /// shares it.</summary>
    public PlacementSpec Placement { get; private set; } = new();

    /// <summary>Deprecated spellings seen, first-seen order, deduplicated, with their replacement.</summary>
    public IReadOnlyList<(string Old, string New)> Deprecated { get; private set; }
        = Array.Empty<(string, string)>();

    // ---- Capture, and the probes that drive and end a session themselves ----------------------

    /// <summary>The capture, dump, test and census flags (<see cref="ProbeSpec"/>). Filled by
    /// <see cref="Parse"/>; a derived spec shares it.</summary>
    public ProbeSpec Probes { get; private set; } = new();


    // ---- The process: where the data comes from, packs, audio, logging, probes -----------------

    /// <summary>The flags about the process rather than the session (<see cref="HostSpec"/>).
    /// Filled by <see cref="Parse"/>; a derived spec shares it.</summary>
    public HostSpec Host { get; private set; } = new();

    // ---- Inspection overlays, labs and collision views -----------------------------------------

    /// <summary>The flags that open an overlay or a lab (<see cref="LabSpec"/>).
    /// Filled by <see cref="Parse"/>; a derived spec shares it.</summary>
    public LabSpec Labs { get; private set; } = new();

    // ---- The look: how the world is rendered, not which world ----------------------------------

    /// <summary>The flags about how the world is drawn (<see cref="LookSpec"/>).
    /// Filled by <see cref="Parse"/>; a derived spec shares it.</summary>
    public LookSpec Look { get; private set; } = new();

    // ---- The match: its rules, its bots and its network endpoints ------------------------------

    /// <summary>The rules of a multiplayer or versus match and where its endpoints are
    /// (<see cref="MatchSpec"/>). Filled by <see cref="Parse"/>; a derived spec shares it.</summary>
    public MatchSpec Match { get; private set; } = new();

    // ---- Word settings and the scripted graphics switch ----------------------------------------

    /// <summary>The word each registered setting's flag names (<see cref="Utils.WordSettings.All"/>),
    /// such as <c>--shadow-quality=</c>. Null where not given, and for an unknown word with a warning.
    /// A flag beats the saved option and the config key, including under <c>--det</c>, the same rule
    /// <see cref="LookSpec.GraphicsMode"/> keeps.</summary>
    public Utils.WordValues WordFlags { get; } = new();

    /// <summary><c>--debug-graphics-switch=N[,N...]</c>: the sim frames at which the running session
    /// flips the graphics mode, as the Toggle Graphics Mode action does but unsaved. The scripted
    /// twin of the live switch, so a capture shows a world after a round trip. Empty = none.</summary>
    public IReadOnlyList<long> DebugGraphicsSwitch { get; private set; } = Array.Empty<long>();

    /// <summary>Parses the user args and resolves them: the returned spec is the finished answer.
    /// Last occurrence of a flag wins; an unrecognised arg is ignored silently. Each sub-record is
    /// offered the arg through its <c>Take</c> first, and the chain here holds the rest.</summary>
    public static SessionSpec Parse(IEnumerable<string> args)
    {
        var argv = args.ToArray();
        var s = new SessionSpec { Args = argv };
        var notes = new List<Note>();
        var deprecated = new List<(string Old, string New)>();

        void Deprecate(string old, string replacement)
        {
            if (!deprecated.Exists(d => d.Old == old))
            {
                deprecated.Add((old, replacement));
            }
        }

        foreach (var arg in argv)
        {
            // Each sub-record claims its own flags first; the chain below holds the rest.
            if (s.Host.Take(arg, notes))
            {
                continue;
            }
            if (s.Kind.Take(arg, notes))
            {
                s.HasContentArg |= s.Kind.HasContentArg;
                // Two mode votes carry another record's value with them.
                if (arg.StartsWith("--damage="))
                {
                    s.Aircraft.TakeDamagePreset(arg["--damage=".Length..], notes);
                }
                else if (arg == "--ctf=home")
                {
                    s.Match.TakeFlagHome();
                }
                continue;
            }
            if (s.World.Take(arg, notes))
            {
                s.HasContentArg |= s.World.HasContentArg;
                continue;
            }
            if (s.Aircraft.Take(arg, notes))
            {
                s.HasContentArg |= AircraftSpec.IsContentArg(arg);
                continue;
            }
            if (s.Match.Take(arg, notes))
            {
                continue;
            }
            if (s.Placement.Take(arg, notes))
            {
                if (PlacementSpec.Deprecation(arg) is { } spelling)
                {
                    Deprecate(spelling.Old, spelling.New);
                }
                continue;
            }
            if (s.Labs.Take(arg, notes))
            {
                s.HasContentArg |= LabSpec.IsContentArg(arg);
                continue;
            }
            if (s.Look.Take(arg, notes))
            {
                continue;
            }
            if (s.Probes.Take(arg, notes))
            {
                s.HasContentArg |= s.Probes.HasContentArg;
                continue;
            }

            if (arg == "--det") { s._detArg = true; }
            else if (arg.StartsWith("--debug-graphics-switch=")) { s.DebugGraphicsSwitch = ParseFrameList(arg["--debug-graphics-switch=".Length..]); }
            else if (TryWordFlag(arg, notes, out var wordSetting, out string? flagWord))
            {
                s.WordFlags[wordSetting] = flagWord ?? s.WordFlags[wordSetting];
            }
        }

        s.Aircraft.ResolveSyntheticPlane(s.Host.SyntheticData);

        s.Match.ResolveJoins(notes);
        s._notes = notes;
        s.Deprecated = deprecated;
        s.Resolve();
        return s;
    }

    /// <summary>The spec for a launchscreen launch, one plane per player, derived from the pristine command line <paramref name="cli"/>,
    /// never the last session's spec. ⚠ Does not re-resolve: every menu-settable field must be written here, or the pristine
    /// base drops it. An <paramref name="iaDef"/> decides <see cref="WorldSpec.Scenario"/> and <see cref="ModeSpec.Stunt"/> instead, and a <paramref name="course"/> is settled as <c>--course=</c> is; <paramref name="fromLobby"/> marks a network lobby's, which no network refusal meets. The vs arguments
    /// are a screen's rules, a Stunt Race's window among them, and <paramref name="bots"/> the
    /// join board's rows a local Dogfight or stunt run seats. ⚠ A lobby launch flies its type's map (<see cref="StuntRaceMission"/> and the rest) whatever <c>--mission</c> says,
    /// the type being all a guest hears.</summary>
    public static SessionSpec FromMenu(SessionSpec cli, string chapter, IReadOnlyList<string> planeNodes,
        MenuMode mode, InstantActionDef? iaDef = null, IReadOnlyList<LoadoutChoice?>? loadouts = null,
        IReadOnlyList<CustomPlaneDef?>? customPlanes = null, int? vsKills = null, int? vsTimeMinutes = null,
        int? vsLives = null, bool? vsAutoRespawn = null, LoadoutChoice? iaWingmanLoadout = null,
        DogfightMissionType missionType = DogfightMissionType.Deathmatch, bool flagHomeToCapture = false,
        IReadOnlyList<VsBotEntry>? bots = null, string? course = null, bool fromLobby = false)
    {
        var names = planeNodes.ToArray();
        var type = MenuType(missionType, mode, iaDef);
        bool ctf = type == DogfightMissionType.CaptureTheFlag;
        bool race = type == DogfightMissionType.StuntRace;
        bool deathmatch = mode == MenuMode.Versus && type == DogfightMissionType.Deathmatch;
        bool stunt = iaDef != null ? iaDef.MissionType == "stunt_flying" : mode == MenuMode.Stunt;
        var spec = cli with
        {
            // --stage=empty keeps its bare stage, as Parse rules for a command-line flight.
            Kind = cli.Kind.WithMenu(course == null ? null : $"{chapter}/{course}", stunt,
                mode == MenuMode.Versus, worldMode: !cli.World.EmptyStage),
            Match = cli.Match.WithMenu(type, ctf && flagHomeToCapture,
                (deathmatch || stunt) && bots != null ? bots.ToArray() : Array.Empty<VsBotEntry>(),
                vsKills, vsTimeMinutes, vsLives, vsAutoRespawn,
                iaDef?.RaceWindowMinutes ?? (race ? vsTimeMinutes : null)),
            World = cli.World.WithMenu(chapter,
                type switch
                {
                    DogfightMissionType.CaptureTheFlag => CtfMission,
                    DogfightMissionType.ZeppelinVsZeppelin => ZvzMission,
                    DogfightMissionType.StuntRace => StuntRaceMission,
                    _ => mode == MenuMode.Versus ? DeathmatchMission : cli.World.Mission,
                },
                // A race flies the course alone: an --ia= mission on the command line would bring its
                // director, waves and objective along.
                race ? null : cli.World.IaPath,
                iaDef?.MissionType ?? mode switch
                {
                    MenuMode.Stunt => "stunt_flying",
                    MenuMode.Versus => "dogfight_ace",
                    _ => "zeppelin_run",
                },
                iaDef,
                iaDef != null ? iaWingmanLoadout : null,
                freeFlight: mode == MenuMode.Free && !fromLobby),
            // An empty pick cannot come from the launchscreen (it launches only when every joined
            // slot is locked, and it needs at least one), so this falls back to the command line's
            // plane rather than to whatever the last session flew.
            Aircraft = cli.Aircraft.WithPlanes(names, customPlanes ?? Array.Empty<CustomPlaneDef?>(),
                loadouts ?? Array.Empty<LoadoutChoice?>(), Mathf.Clamp(names.Length, 1, Display.SplitScreen.MaxPlayers)),
        };
        spec.ResolveCourse(fromLobby);
        return spec;
    }

    /// <summary>The campaign cabin's FLY MISSION, <see cref="FromMenu"/>'s counterpart for a story
    /// mission: the profile and story position <c>--campaign=</c> would name, and
    /// <paramref name="planeNodes"/>, one entry per joined human in player order (entry 0 the
    /// SEATED pilot's aircraft, entries 1 and up guests'). The chapter and mission are settled by
    /// <see cref="Session.Campaign.CampaignDirector.ResolveSpec"/> in the constructor, out of
    /// <c>cm_sequence.zrd</c>, as for a command line. ⚠ Derived from the pristine <paramref name="cli"/>.</summary>
    public static SessionSpec FromCampaign(SessionSpec cli, string profile, int seq,
        IReadOnlyList<string> planeNodes, int players,
        IReadOnlyList<LoadoutChoice?>? fits = null, IReadOnlyList<CustomPlaneDef?>? customs = null,
        Net.CoopWingmanMessage? wingman = null) =>
        cli with
        {
            World = cli.World.WithCampaign(profile, seq, wingman),
            Aircraft = cli.Aircraft.WithPlanes(planeNodes.ToArray(), customs ?? Array.Empty<CustomPlaneDef?>(),
                fits ?? Array.Empty<LoadoutChoice?>(), Mathf.Clamp(players, 1, Display.SplitScreen.MaxPlayers)),
            Match = cli.Match.WithCoop(),
            Kind = cli.Kind.WithFlight(stunt: false, versus: false, worldMode: true),
        };

    /// <summary>A Legends act's story mission <paramref name="seq"/> flown by a career's <paramref name="seats"/>
    /// (phase 6 B11). It is <see cref="FromCampaign"/> with no profile: the mission runs its own script and writes no
    /// campaign profile. <paramref name="planeNodes"/> entry 0 is the captain's gang plane.</summary>
    public static SessionSpec FromLegends(SessionSpec cli, int seq, CareerSortieSpec seats,
        IReadOnlyList<string> planeNodes, IReadOnlyList<LoadoutChoice?>? fits = null,
        IReadOnlyList<CustomPlaneDef?>? customs = null)
    {
        var spec = FromCampaign(cli, "", seq, planeNodes, planeNodes.Count, fits, customs);
        return spec with { World = spec.World.WithLegends(seq, seats) };
    }

    /// <summary>A career flight check's launch of <paramref name="sortie"/> over
    /// <paramref name="chapter"/>, <see cref="FromCampaign"/>'s counterpart: one aircraft per joined
    /// human in <paramref name="planeNodes"/>, seat 0 the captain's. No Instant Action or campaign
    /// mission from the command line rides along. ⚠ Derived from the pristine <paramref name="cli"/>.</summary>
    public static SessionSpec FromCareer(SessionSpec cli, string chapter, CareerSortieSpec sortie,
        IReadOnlyList<string> planeNodes, IReadOnlyList<LoadoutChoice?>? fits = null,
        IReadOnlyList<CustomPlaneDef?>? customs = null) =>
        cli with
        {
            World = cli.World.WithCareer(sortie).WithMission(chapter, "IA1"),
            Aircraft = cli.Aircraft.WithPlanes(planeNodes.ToArray(), customs ?? Array.Empty<CustomPlaneDef?>(),
                fits ?? Array.Empty<LoadoutChoice?>(), Mathf.Clamp(planeNodes.Count, 1, Display.SplitScreen.MaxPlayers)),
            Match = cli.Match.WithCoop(false),
            Kind = cli.Kind.WithFlight(stunt: false, versus: false, worldMode: true),
        };

    /// <summary>A co-op guest's launch of its host's career <paramref name="sortie"/> in <paramref name="seat"/>, the
    /// seat its host gave it: <see cref="FromCareer"/> on that plane's build and loads. The host's
    /// <paramref name="careerSeed"/> is kept, so a seed launch resolves the same contract and ace on both machines.</summary>
    public static SessionSpec FromCareerGuest(SessionSpec cli, string chapter, ulong? careerSeed, CareerSortieSpec sortie, CareerSeatSpec seat)
    {
        var spec = FromCareer(cli, chapter, sortie, new[] { Flight.Hangar.StockAirframes.Node(seat.Build.Airframe) },
            new[] { seat.Fit }, new CustomPlaneDef?[] { seat.Build });
        return spec with { World = spec.World.WithCareerSeed(careerSeed) };
    }

    /// <summary>The saved difficulty option folded in, the rule the saved graphics mode follows:
    /// the <c>--difficulty=</c> flag beats the saved word, and a <c>--det</c> run reads no saved
    /// option at all, since options.json is one machine's state and a deterministic run must not
    /// depend on it. A word <see cref="CSVM.Flight.Hangar.Difficulty.Parse"/> refuses, or null, changes
    /// nothing. Applied per launch rather than once per process, so a tier saved on an Options
    /// screen reaches the next flight without a restart.</summary>
    public SessionSpec WithSavedDifficulty(string? savedWord)
    {
        if (Aircraft.DifficultyExplicit || Det || CSVM.Flight.Hangar.Difficulty.Parse(savedWord) is not { } saved)
        {
            return this;
        }

        return this with { Aircraft = Aircraft.WithDifficulty(saved) };
    }

    /// <summary>The saved targeting setting folded in, on the difficulty's own rules less the
    /// flag. Nothing on the command line names it, and a never-set field leaves the decoded head
    /// rule standing. A <c>--det</c> run reads no saved option, since a golden shot must not
    /// depend on one machine's options file. Applied per launch, so an Options apply reaches the
    /// next flight without a restart.</summary>
    public SessionSpec WithSavedNearestAfterKill(bool? saved) =>
        Det || saved is not { } on ? this : this with { Aircraft = Aircraft.WithNearestAfterKill(on) };

    /// <summary>The saved opening view folded in, on the difficulty's own rules with <c>--view=</c>
    /// in the flag's place. A command line naming a mode beats the saved word. A word
    /// <see cref="CSVM.Flight.Airframe.PilotView.Parse"/> refuses, or null, changes nothing, and a
    /// <c>--det</c> run reads no saved option. Not folded outside <see cref="ModeSpec.Fly"/>, since the two
    /// first-person views sit on a flown aircraft's camera and the other modes have cameras of
    /// their own. It runs after <c>Validate</c>, so it keeps that rule rather than warning.</summary>
    public SessionSpec WithSavedDefaultView(string? savedWord)
    {
        if (Placement.ViewModeExplicit || Det || !Kind.Fly
            || CSVM.Flight.Airframe.PilotView.Parse(savedWord ?? string.Empty) is not { } saved)
        {
            return this;
        }

        return this with { Placement = Placement.WithViewMode(saved) };
    }

    /// <summary>A headset's opening view folded in: Cockpit, whatever the saved Default View says,
    /// unless <c>--view=</c> names a view of its own. Applied after <see cref="WithSavedDefaultView"/>
    /// and under <c>--det</c> too, since it is the mode's rule and not a saved option. Not folded
    /// outside <see cref="ModeSpec.Fly"/>, for that method's reason.</summary>
    public SessionSpec WithHeadsetView(bool headset) =>
        !headset || Placement.ViewModeExplicit || Placement.View != 0 || !Kind.Fly
            ? this
            : this with { Placement = Placement.WithViewMode(Flight.Airframe.PilotViewMode.Cockpit) };

    /// <summary>The saved automatic head turn folded in, on
    /// <see cref="WithSavedNearestAfterKill"/>'s rules. Nothing on the command line names it, and
    /// a never-set field leaves the <c>headLook.autohead</c> config key deciding. A <c>--det</c>
    /// run reads no saved option.</summary>
    public SessionSpec WithSavedAutoHeadTurn(bool? saved) =>
        Det || saved is not { } on ? this : this with { Placement = Placement.WithAutoHeadTurn(on) };

    /// <summary>The saved aim assist word folded in, on <see cref="WithSavedDifficulty"/>'s rules:
    /// <c>--aim-assist=</c> beats the saved value, and a <c>--det</c> run reads no saved option.</summary>
    public SessionSpec WithSavedAimAssist(string? saved) =>
        Aircraft.AimAssistExplicit || Det || saved == null ? this : this with { Aircraft = Aircraft.WithAimAssistLevel(AimAssistSetting.LevelOf(saved)) };

    /// <summary>The zeppelin lab standing <paramref name="hull"/> after a respawn, its graft's chapter and mission with it.</summary>
    public SessionSpec WithLabHull(string? hull) => this with { World = World.WithLabHull(hull) };

    /// <summary>The saved zeppelin gun rate folded in. A <c>--det</c> run reads no saved option.</summary>
    public SessionSpec WithSavedZeppelinGuns(string? saved) =>
        Det || saved == null ? this : this with { World = World.WithZeppelinGunShare(ZeppelinGunsSetting.ShareOf(saved)) };

    /// <summary>The saved lead marker folded in, on <see cref="WithSavedAimAssist"/>'s rules with
    /// <c>--lead-marker</c> as the flag.</summary>
    public SessionSpec WithSavedLeadMarker(bool? saved) =>
        Aircraft.LeadMarkerExplicit || Det || saved is not { } on ? this : this with { Aircraft = Aircraft.WithLeadMarker(on) };

    /// <summary>The saved throttle plate folded in, on <see cref="WithSavedAimAssist"/>'s rules
    /// with <c>--throttle-plate</c> as the flag. A <c>--det</c> run, and so every golden, draws none.</summary>
    public SessionSpec WithSavedThrottlePlate(bool? saved) =>
        Aircraft.ThrottlePlateExplicit || Det || saved is not { } on ? this : this with { Aircraft = Aircraft.WithThrottlePlate(on) };

    /// <summary>Parse an "x,y,z" triple, invariant culture.</summary>
    public static Vector3 ParseVec3(string s)
    {
        var parts = s.Split(',');
        return new Vector3(Flt(parts[0]), Flt(parts[1]), Flt(parts[2]));
    }

    /// <summary>Parse an "x/y/z" triple, invariant culture. Slash-separated because <c>--ai=</c>
    /// has already spent the comma separating one entry from the next, so a <c>pos=</c> token
    /// inside an entry cannot use one; <c>--zep=</c> spells it the same way so that one form
    /// serves both flags.</summary>
    public static Vector3 ParseVec3Slashed(string s)
    {
        var parts = s.Split('/');
        return new Vector3(Flt(parts[0]), Flt(parts[1]), Flt(parts[2]));
    }

    /// <summary>Parse <c>--look=x,y</c> into a right-stick deflection, clamped to [−1, 1] on both
    /// axes. Null on anything that is not two invariant-culture numbers, which the caller reports
    /// as a note rather than throwing: a typo in a capture script should not kill the run.</summary>
    public static Vector2? ParseLook(string s)
    {
        var parts = s.Split(',');
        if (parts.Length != 2
            || !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
            || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
        {
            return null;
        }
        return new Vector2(Mathf.Clamp(x, -1f, 1f), Mathf.Clamp(y, -1f, 1f));
    }

    /// <summary>The numpad view digit for <c>--view=</c>, the look-behind
    /// (<c>--view=back</c>) or the flyby (<c>--view=flyby</c>), the last two as sentinels above the
    /// digit range. 5 has no perspective of its own (the middle of the pad is the chase camera),
    /// and anything else is a typo, both give 0, the chase camera, which the caller reports.</summary>
    public static int ParseView(string s)
    {
        if (string.Equals(s, "back", StringComparison.OrdinalIgnoreCase))
        {
            return Flight.Camera.CameraController.PinnedBackView;
        }
        if (string.Equals(s, "flyby", StringComparison.OrdinalIgnoreCase))
        {
            return Flight.Camera.CameraController.PinnedFlybyView;
        }
        if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)
            && n >= 1 && n <= 9 && n != 5)
        {
            return n;
        }
        return 0;
    }

    /// <summary>Parse <c>--debug-graphics-switch=</c>: comma-separated sim frames, ascending, a word
    /// that is not a whole number dropped.</summary>
    public static long[] ParseFrameList(string spec)
    {
        var frames = new List<long>();
        foreach (string part in spec.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (long.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out long frame) && frame >= 0)
                frames.Add(frame);
        }
        frames.Sort();
        return frames.ToArray();
    }

    /// <summary>A copy pointed at the chapter and mission a <c>--campaign=</c> story position
    /// resolves to. Resolving it needs <c>cm_sequence.zrd</c> off disk, which this type never
    /// touches, so <see cref="Session.Campaign.CampaignDirector.ResolveSpec"/> reads the sequence and calls
    /// this; the rest of the build then sees an ordinary chapter/mission session.</summary>
    public SessionSpec WithCampaignMission(string chapter, string mission) =>
        this with { World = World.WithMission(chapter, mission) };

    /// <summary>A copy pointed at a career sortie's chapter, flown over its Instant Action folder so
    /// no campaign script runs. The chapter is the career's own constant, which this family cannot
    /// name, so <c>Session.Career.CareerSorties.ResolveSpec</c> and the menu's launch pass it in.</summary>
    public SessionSpec WithCareerChapter(string chapter) =>
        this with { World = World.WithMission(chapter, "IA1") };

    /// <summary>A copy that is a career air race, its restart allowed by <paramref name="secondChances"/> (<see cref="WorldSpec.CareerRace"/>),
    /// flying the contract's <paramref name="sky"/> (<see cref="WorldSpec.RaceSky"/>) under its <paramref name="weather"/> (<see cref="WorldSpec.RaceWeather"/>).</summary>
    public SessionSpec WithCareerRace(bool secondChances, string? sky = null, string? weather = null, CareerSortieSpec? wing = null) =>
        this with { World = World.WithCareerRace(secondChances, sky, weather, wing) };

    /// <summary>A copy flying <paramref name="sortie"/> (<see cref="WorldSpec.WithCareerSortie"/>).</summary>
    public SessionSpec WithCareerSortie(CareerSortieSpec sortie) =>
        this with { World = World.WithCareerSortie(sortie) };

    /// <summary>A copy whose enemy aircraft are scaled for the guests of <paramref name="roster"/>
    /// (<see cref="MatchSpec.CoopGuests"/>). Only authored spawns take it: a campaign mission, a
    /// Legends act or a unique contract (a preset or scenario). A generated contract scales its budget instead.</summary>
    public SessionSpec WithCoopGuests(IReadOnlyList<Net.NetSeat> roster) =>
        World.CampaignProfile != null || World.CareerSortie is { Scenario: not null } or { Preset: not null }
            ? this with { Match = Match.WithCoopGuests(Net.NetSeats.Guests(roster)) }
            : this;

    /// <summary>A copy with <see cref="WorldSpec.Zeppelins"/>/<see cref="WorldSpec.Generators"/> turned on for a
    /// campaign mission that ships the data; <see cref="Launch.GameSession"/> calls this once
    /// <see cref="WithCampaignMission"/> has settled the chapter/mission <see cref="FromCampaign"/>
    /// could not yet know. ORs rather than overwrites, so an explicit CLI flag survives.</summary>
    public SessionSpec WithCampaignZeppelins(bool hasZeppelins, bool hasGenerators) =>
        this with { World = World.WithCampaignZeppelins(hasZeppelins, hasGenerators) };

    /// <summary>A copy flying <paramref name="planeNode"/> as the seated pilot's aircraft, with the
    /// hangar build and stored fit that go with it. The counterpart of <see cref="FromCampaign"/>'s
    /// seat for a command-line <c>--campaign=</c>, whose spec never passed a launchscreen: reading
    /// the profile needs the store off disk, which this type never touches, so
    /// <see cref="Session.Campaign.CampaignDirector.ResolveSeatedPlane"/> reads it and calls this. Guests
    /// keep falling back to entry 0 the way <see cref="FromCampaign"/> leaves them.</summary>
    public SessionSpec WithSeatedAircraft(string planeNode, CustomPlaneDef? custom, LoadoutChoice? fit) =>
        this with { Aircraft = Aircraft.WithPlanes(new[] { planeNode }, new[] { custom }, new[] { fit }, Aircraft.Players) };

    /// <summary>A copy flying one pane, the first <c>--plane=</c> entry's, for a launch whose VR
    /// headset or stand-in draws one seat in every mode. Unchanged when it already flies one.</summary>
    public SessionSpec WithOneSeat() => Aircraft.Players <= 1 ? this : this with { Aircraft = Aircraft.WithOneSeat() };

    // Whether arg is the flag of a setting outside the registry, such as the VR profile's. The same
    // rule for an unknown word: null with a note.
    internal static bool TryWordFlag(string arg, Utils.WordSetting setting, List<Note> notes, out string? word)
    {
        word = null;
        string prefix = setting.Flag + "=";
        if (setting.Flag == null || !arg.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        string want = arg[prefix.Length..];
        if (setting.IsWord(want))
        {
            word = want;
        }
        else
        {
            notes.Add(new Note("world", $"{prefix}{want} is not one of {string.Join("/", setting.Words)}, keeping the saved option's value"));
        }

        return true;
    }

    private static float Flt(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    // Whether arg is a registered setting's flag. A word the setting does not know comes back null
    // with a note, so the earlier value stands and the saved option still decides.
    private static bool TryWordFlag(string arg, List<Note> notes,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Utils.WordSetting? setting, out string? word)
    {
        foreach (var candidate in Utils.WordSettings.All)
        {
            string prefix = candidate.Flag + "=";
            if (candidate.Flag == null || !arg.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            setting = candidate;
            word = candidate.Known(arg[prefix.Length..]);
            if (word == null)
            {
                notes.Add(new Note("world", $"{arg} is not one of {string.Join("/", candidate.Words)}, keeping the saved option's value"));
            }

            return true;
        }

        setting = null;
        word = null;
        return false;
    }

    // The type a menu launch flies. The three Dogfight types need the Dogfight mode, and Stunt Race
    // a stunt launch with no Instant Action def; anything else is a plain Deathmatch.
    private static DogfightMissionType MenuType(DogfightMissionType asked, MenuMode mode, InstantActionDef? iaDef) =>
        asked switch
        {
            DogfightMissionType.StuntRace when mode == MenuMode.Stunt && iaDef == null => asked,
            DogfightMissionType.CaptureTheFlag or DogfightMissionType.ZeppelinVsZeppelin when mode == MenuMode.Versus => asked,
            _ => DogfightMissionType.Deathmatch,
        };

    // Turns the parsed votes into the one answer each: the mode, its modifiers, the world
    // selection, the player count, the `--det` bundle and the placement routing. Runs once.
    // ⚠ The step ORDER below is the behaviour; do not reorder it while tidying. `--stunt` moves
    // Scenario BEFORE arbitration can clear Stunt; the freecam/anim-lab-only debug tools are
    // dropped AFTER `--node=` has forced the viewer. Each step below carries its own reason.
    private void Resolve()
    {
        // The other records' flags that vote for a mode. The probes vote like the rest: they need a
        // world without an aircraft (or a parked plane to shoot at). The mode is how they get one.
        Kind.Arbitrate(_notes, HasContentArg,
            viewerVote: Labs.MarkersOverlay || Probes.WeaponTest,
            // --dump-tilegrid votes freecam: the map-edge extender is only built in the freecam/fly/
            // sky-zone arm, and the census is a report ABOUT that extender. A dump that resolved to
            // the viewer would build a world with no continuation and report nothing.
            freecamVote: Probes.DamageTest || Probes.EffectsTest || Probes.DumpTileGrid,
            animLabVote: Labs.PlayAnim != null || Labs.DebugAnimUi,
            World);
        Kind.ResolveMatchRules(_notes, Match, World.CampaignProfile != null);

        Placement.ResolveViews(_notes, Kind.Mode);
        Labs.ResolveWeaponLab(_notes, Kind.Fly);
        // A menu launch flies later under a spec derived from this one, so only a mode that never
        // flies is told.
        if (Labs.SoundLab && Kind.Mode is not (SessionMode.Fly or SessionMode.Menu))
        {
            Warn("ui", "--sound-lab tunes a flight's sound; this session flies nothing, so it builds no sound lab");
        }
        Labs.ResolveObservers(_notes, Kind.Mode);
        Aircraft.ResolveStaging(_notes, Kind.Fly || Kind.Stunt);
        Labs.Resolve(_notes);

        World.ResolveStage(_notes, Kind.Mode);
        Kind.ResolveWorldMode(World.EmptyStage, World.ChapterGiven);
        Aircraft.ResolvePlayers(_notes, Kind.Fly);
        Match.ResolveBots(_notes, Kind.Versus, Kind.Stunt, Aircraft.Players);
        ResolveCourse();
        Kind.ResolveCourseEdit(_notes);
        if (Kind.CourseEdit is { } edit)
        {
            World = World.WithCourseWorld(edit.Chapter);
        }
        // The menu refuses to start a Dogfight below 2 joined pilots; the CLI has no join flow to
        // gate on, so it only warns and runs with whatever --players= asked for.
        if (Kind.Versus && Aircraft.Players + Match.VsBots.Count < 2)
        {
            Warn("core", $"--vs with --players={Aircraft.Players} needs at least 2 pilots to fight (the menu enforces this; the CLI only warns)");
        }
        Kind.Resolve(_notes);

        Host.Resolve(_notes);

        // The --det bundle. Det/PadsDisabled/SeedPinned are computed from what is settled by now;
        // the two values it PINS are the only ones that have to be written down.
        Placement.ResolveDet(Det, Probes.ScreenshotShots > 1);

        Placement.ResolveRouting(_notes, Kind.Fly, Kind.Versus, World.EmptyStage, World.GeneratedBiome is { } biome ? Mech3.Generated.BiomeProfile.Named(biome) : null, World.Career);
    }

    // A course that flies takes its chapter's IA1 world. More than one pilot races it as a Stunt
    // Race, on its window as Instant Action's exit names it.
    private void ResolveCourse(bool fromLobby = false)
    {
        Kind.ResolveCourse(_notes, Match.NetHostPort != null || Match.NetJoin != null, World.EmptyStage, fromLobby);
        if (Kind.Course is { } course && Kind.CourseRefusal == null)
        {
            World = World.WithCourseWorld(course.Chapter);
            if (Aircraft.Players + Match.VsBots.Count > 1)
            {
                Match = Match.WithStuntRace();
            }
        }
    }

    private void Warn(string category, string message) => _notes.Add(new Note(category, message));

    /// <summary>A parse- or resolve-time complaint, held rather than logged so the spec stays
    /// engine-free. The <paramref name="Category"/> is the <c>Log</c> category to emit it under,
    /// at warning level. Empty means the note has no category, and <c>Launcher</c> logs it under
    /// <c>core</c> at info, where an argument complaint sits in launch order.</summary>
    public readonly record struct Note(string Category, string Message);
}
