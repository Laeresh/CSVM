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
/// <see cref="SessionSpec.Stunt"/>/<see cref="SessionSpec.Versus"/>. It lives here so the menu's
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
/// off <see cref="SessionSpec.MissionType"/>.</summary>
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
/// so it arrives through <c>ZeppelinRuntime.AuthoredTeam</c> rather than as a stamp on the part
/// pools, and the rule that gives a zone the team its flagged <c>panels</c> child carries still
/// runs. <c>Pos</c> replaces the record's authored seat, world metres. <c>Net</c> is its
/// <c>net=</c>: name <see cref="Mech3.EmptyStage.PatrolNetName"/> and the hull flies the stage's
/// built-in ring instead of station-keeping on the one-node net the graft otherwise builds.</summary>
public readonly record struct ZepStageSpec(string Chapter, string Mission, string Record,
    int? Team = null, Vector3? Pos = null, string? Net = null);

/// <summary>The career sortie a launch flies, as plain values: the contract's job (a
/// <c>Session.Career.JobType</c> value), threat and seed, the wingmen asked for, and the seats.
/// Plain because this family ranks below the career's types;
/// <c>Session.Career.CareerDirector</c> turns it back into the contract. Fewer seats than the captain
/// plus <c>Wingmen</c> fly fewer wingmen; a base defence alone carries its zeppelin's <c>Defence</c> values.
/// <c>Shown</c> is how many of the contract's hidden
/// items the board revealed (<c>CareerState.Reveals</c>), which the HUD's bonus lines follow.
/// <c>Target</c> and <c>Livery</c> are the target faction and its paint; B11 reads <c>Employer</c> to
/// <c>Fame</c>, B12 the aces, B13 <c>DoubleCross</c>, B14 <c>Traitor</c>. B16 reads <c>Event</c>, a
/// <c>Session.Career.EventSortieKind</c> value, and <c>Rebels</c>, the gang seats flown against the gang.</summary>
public readonly record struct CareerSortieSpec(int Job, int Threat, ulong Seed, int Wingmen,
    IReadOnlyList<CareerSeatSpec>? Seats = null, CareerDefenceSpec? Defence = null, int Shown = 0, string? Livery = null, string? Target = null,
    string? Employer = null, bool Support = false, int Heat = 0, string? Rival = null, int Grudge = 0, int Fame = 0,
    CareerAceSpec? Ace = null, CareerAceSpec? RivalAce = null, bool DoubleCross = false, int? Traitor = null,
    int? Event = null, IReadOnlyList<CareerSeatSpec>? Rebels = null);

/// <summary>A base defence's zeppelin as plain values: the best gunner's skill, 0 to 9. Then the
/// gun deck's and gas cells' factors (<c>Session.Career.CareerState.GunDeckFactor</c>, <c>GasCellsHullFactor</c>).
/// Then the cells' self-sealing in hp a second, 0 for none (<c>GasCellsSealRate</c>). <c>Kind</c> is who attacks,
/// a <c>Session.Career.DefenceKind</c> value: 0 an ambush's raiders, then the collectors, then the law's hunt (B15).</summary>
public readonly record struct CareerDefenceSpec(int GunnerSkill, double GunDeckFactor, double GasCellsHullFactor, double GasCellsSealRate = 0.0, int Kind = 0);

/// <summary>A roster ace as plain values (<c>Session.Career.RosterAce</c>). <c>CareerSortieSpec.Ace</c> is the one a bounty
/// or duel hunts, <c>RivalAce</c> the leader of a rival's team 3 flight. <c>Militia</c> is its paint, <c>Skills</c> in
/// <c>Session.Career.PilotSkill</c> order, <c>Traits</c> its trait bits.</summary>
public sealed record CareerAceSpec(int Id, string Name, int Airframe, string Militia, IReadOnlyList<int> Skills, int Traits);

/// <summary>One gang plane a career sortie seats, as <c>CareerDirector.SeatOf</c> builds it from a plane
/// instance; seat 0 is the captain's, the rest AI wingmen. <c>Plane</c> is its index in the career's plane
/// list, <c>Build</c> its hangar record, <c>Pilot</c> its flier (null where none was named).
/// <c>ZoneDamage</c> holds the armour units each zone has lost, in <c>Session.Career.ArmourZone</c>
/// order, and <c>DamagedParts</c> <c>Session.Career.PlaneParts</c> bits. <c>Fit</c> is the ammunition
/// and ordnance loaded from the hold, null for the build's own slug and stock rockets.
/// <c>ShippedSkins</c> flies the airframe's shipped skins in place of the build's paint.</summary>
public sealed record CareerSeatSpec(int Plane, CustomPlaneDef Build, IReadOnlyList<int> ZoneDamage,
    int DamagedParts, LoadoutChoice? Fit, CareerPilotSpec? Pilot = null, bool ShippedSkins = false);

/// <summary>The crew member flying a career seat, as plain values. <c>Id</c> is their career crew id.
/// <c>Skills</c> holds Gunnery, Airmanship, Nerve and Teamwork in <c>Session.Career.PilotSkill</c>
/// order, each 0 to 9; the captain's are all 0. <c>Traits</c> holds <c>Session.Career.PilotTraits</c>
/// bits.</summary>
public sealed record CareerPilotSpec(int Id, IReadOnlyList<int> Skills, int Traits);

/// <summary>
/// One immutable value for everything the command line settles about a session: parsed once,
/// then resolved once, so a consumer reads an answer instead of re-deriving one.
/// <see cref="Parse"/> returns a RESOLVED spec; the mode flags arrive as private fields and
/// arbitration turns them into <see cref="Mode"/>, see <see cref="Resolve"/> for the step order.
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

    /// <summary>The <c>--vs-bot=</c> plane word that asks for Random, as an empty plane does.</summary>
    public const string RandomBotPlane = "random";

    // The sim frame a bare `--crash` (no `=frame`) fires at, early enough that
    // the default `--frames=` screenshot lands mid-break-up rather than pre-impact.
    private const int DefaultCrashFrame = 5;

    // The sim frame a bare `--debug-pause` (no `=frame`) opens the board at: one step, so the
    // scripted pause is as early as a shot of the board alone can want it.
    private const int DefaultDebugPauseFrame = 1;

    // The frame a bare `--hitch-inject=` (no `@frame`) fires at, in FrameCount's own space.
    // The wall-time margin this gives on the dev box is measured in docs/cli.md.
    private const int DefaultHitchInjectFrame = 300;

    private List<Note> _notes = new();

    // What the command line asked for. Private, because a vote is not an outcome: several flags
    // vote for the same mode (--markers/--damage/--weapon-* for the viewer, --damage-test/
    // --effects-test for the freecam, --play-anim=/--debug-anim-ui for the anim lab), and the
    // arbitration below is the only thing entitled to turn them into one.
    private bool _flyArg, _viewerArg, _freecamArg, _animLabArg, _stuntArg, _vsArg, _damageLabArg, _detArg;

    // The raw --course= value, split and checked by ResolveCourse once the mode is settled.
    private string? _courseArg;

    // The raw --course-edit= value, split by ResolveCourseEdit once the mode is settled.
    private string? _courseEditArg;

    // The two lobby types the command line can ask for, as votes MissionType is resolved from.
    private bool _ctfArg, _zvzArg;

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

    /// <summary>Resolved. The one session shape, arbitrated from every flag that votes for
    /// one: anim lab &gt; freecam &gt; viewer &gt; fly. The <c>--node=</c> flag forces the viewer
    /// unless the anim lab was asked for. Any content arg defaults to flight.</summary>
    public SessionMode Mode { get; private set; } = SessionMode.Menu;
    public bool Fly => Mode == SessionMode.Fly;
    public bool Viewer => Mode == SessionMode.Viewer;
    public bool Freecam => Mode == SessionMode.Freecam;
    public bool AnimLab => Mode == SessionMode.AnimLab;
    /// <summary>Resolved. Flight plus the mission's danger zones, a modifier on
    /// <see cref="SessionMode.Fly"/>, cleared by any mode that beats flight.</summary>
    public bool Stunt { get; private set; }
    /// <summary>Resolved. <c>--course=&lt;chapter&gt;/&lt;name&gt;</c>, which implies <see cref="Stunt"/>:
    /// the authored course a stunt run flies in place of the Danger Zones, in that chapter's IA1
    /// world. Null when absent or dropped by a mode that beats flight. Loading it is
    /// <c>GameSession</c>'s, through <see cref="Flight.Modes.CourseLibrary"/>.</summary>
    public (string Chapter, string Name)? Course { get; private set; }
    /// <summary>Resolved. Why this launch may not fly <see cref="Course"/>, null when it may.
    /// It flies split screen, with race bots and from a network lobby, never as a Dogfight or over
    /// the command line's <c>--net-host</c>/<c>--net-join</c>. <c>GameSession</c> refuses the launch on it.</summary>
    public string? CourseRefusal { get; private set; }
    /// <summary>Resolved. <c>--course-edit=&lt;chapter&gt;[/&lt;name&gt;]</c>, which implies
    /// <see cref="SessionMode.Freecam"/> over that chapter's IA1 world. The course lab opens on the
    /// named course, or a new one for a null <c>Name</c>. Null when absent or beaten by the anim lab.</summary>
    public (string Chapter, string? Name)? CourseEdit { get; private set; }
    /// <summary>Resolved. Splitscreen free-for-all deathmatch ("Dogfight"), a modifier on
    /// <see cref="SessionMode.Fly"/>, cleared by any mode that beats flight, same as
    /// <see cref="Stunt"/>. The two are not composable: <c>--vs</c> beats <c>--stunt</c> by
    /// fixed precedence when both are given, with a warning. The menu enforces
    /// <see cref="Players"/> &gt;= 2 before it will start a match; the CLI only warns.</summary>
    public bool Versus { get; private set; }
    /// <summary><c>--coop</c>: plain splitscreen free flight (no <see cref="Versus"/>, no Instant
    /// Action) puts every human on <see cref="AimAssist.PlayerTeam"/> instead of the per-pilot
    /// default (plain flight's default stays FFA, this is the opt-in
    /// to co-op). Dropped with a warning when combined with <c>--vs</c>, whose FFA is explicit and
    /// outranks it. A campaign session resolves it true on its own and ignores the flag in
    /// silence, because the flag asks for what a co-op campaign already is.</summary>
    public bool Coop { get; private set; }
    /// <summary><c>--vs-kills=N</c>: the kill target that ends a match early. Default 5; 0
    /// disables the kill limit (the match then runs to the time limit alone).</summary>
    public int VsKills { get; private set; } = 5;
    /// <summary>Resolved. <c>--vs-kills=</c> was spelled out, so the flag beats a kill
    /// target a menu screen chose (<see cref="FromMenu"/>).</summary>
    public bool VsKillsExplicit { get; private set; }
    /// <summary><c>--vs-time=minutes</c>: the match time limit, in MINUTES. Default 5; 0 disables
    /// the time limit (the match then runs to the kill target alone).</summary>
    public int VsTimeMinutes { get; private set; } = 5;
    /// <summary>Resolved. <c>--vs-time=</c> was spelled out, so the flag beats a time limit
    /// a menu screen chose (<see cref="FromMenu"/>).</summary>
    public bool VsTimeExplicit { get; private set; }
    /// <summary><c>--vs-lives=N</c>: how many deaths a pilot has before it stays down for the rest
    /// of the match. Default 0, no limit.</summary>
    public int VsLives { get; private set; }
    /// <summary>Resolved. <c>--vs-lives=</c> was spelled out, so the flag beats a lobby's lives.</summary>
    public bool VsLivesExplicit { get; private set; }
    /// <summary>False under <c>--vs-no-respawn</c>: a downed pilot comes back only on its own press,
    /// the lobby's Auto Respawn unchecked. Default true.</summary>
    public bool VsAutoRespawn { get; private set; } = true;
    /// <summary>Resolved. <c>--vs-no-respawn</c> was spelled out, so the flag beats a lobby's box.</summary>
    public bool VsAutoRespawnExplicit { get; private set; }
    /// <summary>Resolved. The <c>--vs-bot=</c> entries, then <c>--vs-bots=N</c>'s defaults:
    /// bot seats a <c>--net-host</c> Dogfight or stunt race adds after its guests, a local one after
    /// its panes. Empty without <see cref="Versus"/> or <see cref="Stunt"/>, on a guest, and in
    /// a Capture the Flag or a Zeppelin vs Zeppelin with no <c>--net-host</c>. Cut to the seats <see cref="Players"/> leaves.</summary>
    public IReadOnlyList<VsBotEntry> VsBots { get; private set; } = Array.Empty<VsBotEntry>();
    /// <summary>Resolved: the lobby type this session flies. Capture the Flag (<c>--ctf</c>) flies the
    /// flags for the lobby teams. Zeppelin vs Zeppelin (<c>--zvz</c>) flies the two hulls. Each needs
    /// <see cref="Versus"/>, and Capture the Flag beats Zeppelin vs Zeppelin. Stunt Race comes only
    /// from the lobby (<see cref="FromMenu"/>). Every other launch reads Deathmatch.</summary>
    public DogfightMissionType MissionType { get; private set; } = DogfightMissionType.Deathmatch;
    /// <summary><c>--ctf=home</c>: Capture the Flag with the host's option that an enemy flag scores
    /// only while the carrier's own flag stands at home.</summary>
    public bool FlagHomeToCapture { get; private set; }
    /// <summary><c>--net-host</c>, <c>--net-host=port</c> or <c>--net-host=address:port</c>: open
    /// a listen server on that port and fly this session as its host. Null when the flag is
    /// absent. A scripted smoke is what it is for; a player opens the same socket from the menu's
    /// multiplayer door. Split with <see cref="ParseHost"/>.</summary>
    public int? NetHostPort { get; private set; }
    /// <summary>Which interface <c>--net-host=</c> binds, every one of them unless its value
    /// named an address. ⚠ A scripted run names 127.0.0.1: a wildcard bind is what makes Windows
    /// put a firewall dialog on somebody's screen.</summary>
    public string NetHostBind { get; private set; } = "*";
    /// <summary><c>--net-join=address</c>, or <c>address:port</c>: join the match at that address
    /// and fly this session as a guest. Null when the flag is absent. Split with
    /// <see cref="ParseJoin"/>.</summary>
    public string? NetJoin { get; private set; }
    /// <summary><c>--net-shape=latency ms,jitter ms,loss %</c> or a soak cell's name: the command
    /// line's socket is shaped both ways at this end under these conditions
    /// (<see cref="Net.ShapedTransport"/>). Null when absent or unreadable.</summary>
    public Net.LoopbackConditions? NetShape { get; private set; }
    /// <summary><c>--net-port-base=N</c>: this process's game port, with the LAN discovery port one
    /// above it, in place of the shipped pair (<see cref="Net.NetPorts"/>). A bare
    /// <c>--net-host</c> or <c>--net-join</c> takes it too. Null when absent or out of range. The
    /// test runner hands every engine shard its own.</summary>
    public int? NetPortBase { get; private set; }
    /// <summary><c>--master-server=url</c>: the master server the menu's multiplayer door lists
    /// games on and joins by code through, beating the saved <c>netMasterServer</c> option. An
    /// empty or unreadable value is "" and turns the master server off. Null when absent.</summary>
    public string? MasterServer { get; private set; }
    /// <summary>Resolved. Open the aircraft's per-part HP sliders at launch, a modifier on
    /// <see cref="SessionMode.Viewer"/> (the parked plane) or <see cref="SessionMode.Fly"/> (the
    /// flown one). The modes that build no aircraft drop it. The lab itself is always
    /// built; this only decides whether it starts open or waits behind F19.</summary>
    public bool DamageLab { get; private set; }
    public bool ForceMenu { get; private set; }
    public string MenuStartScreen { get; private set; } = "";

    /// <summary><c>--movie=</c>: play that one cinema and quit, with no world and no menu behind
    /// it. Null when the flag is absent. The name is resolved without regard to case
    /// (<see cref="Extraction.RofFiles.Cinema"/>) and needs no <c>.mpg</c>. ⚠ It does not imply the
    /// determinism bundle, unlike the other flags that end a run by themselves. A cinema runs on
    /// the audio device's clock, so a fixed-step sim clock would say nothing about it.</summary>
    public string? MovieName { get; private set; }

    /// <summary><c>--presentation=</c>: the menu presentation for this run, never persisted.
    /// <see cref="Utils.PresentationResolution"/> ranks it above the Original default. Null when
    /// the flag is absent.</summary>
    public string? PresentationOverride { get; private set; }

    /// <summary>Which mode-coercing probe (if any) drives this session. The three set a mode at
    /// parse time today; here they vote like anything else and this names the vote.</summary>
    public SessionProbe Probe =>
        DamageTest ? SessionProbe.DamageTest
        : EffectsTest ? SessionProbe.EffectsTest
        : WeaponTest ? SessionProbe.WeaponTest
        : SessionProbe.None;

    /// <summary>Whether <c>_Ready</c> shows the launchscreen before building anything. Independent
    /// of <see cref="Mode"/>: <c>--menu --chapter=C4</c> resolves to flight AND shows the menu.
    /// ⚠ True under <c>--run-tests</c> too, the harness is saved only by returning before the menu
    /// branch. Reproduced deliberately; the equivalence gate compares against it.</summary>
    public bool ShowsMenu => ForceMenu || !HasContentArg;

    /// <summary><c>--skip-intro</c>: no boot sequence on this launch. It exists for the desktop
    /// shortcut, which is the one launch that would otherwise be bare.</summary>
    public bool SkipIntro { get; private set; }

    /// <summary><c>--intro</c>: play the boot sequence even though other arguments were passed.
    /// A dev flag, and the only way to reach the sequence through this repo's launch scripts,
    /// which prepend a volume of their own and would otherwise suppress it. ⚠ Read inside the
    /// launchscreen branch only, so it plays nothing on a launch that builds content.</summary>
    public bool ForceIntro { get; private set; }

    /// <summary>Whether the boot sequence plays before the launchscreen. ⚠ Any argument at all
    /// suppresses it, so no test, golden or perf launch grows by the three minutes those movies
    /// run for. <see cref="SkipIntro"/> is read as well, so the flag denies the sequence by
    /// meaning rather than by being one more argument, and it beats
    /// <see cref="ForceIntro"/> because a suppressor another flag can overrule is not one.</summary>
    public bool PlaysBootSequence => !SkipIntro && (ForceIntro || Args.Count == 0);

    /// <summary>The session shape's name: the log file's, and the startup timing line's. ⚠ The
    /// "dump" arm omits <c>--dump-flight</c>, so a <c>--dump-flight</c> run logs as
    /// <c>menu-*.log</c>. That is today's behaviour, reproduced on purpose.</summary>
    public string ModeName =>
        CopyGameFiles != null ? "extract"
        : Mode == SessionMode.AnimLab ? "anim-lab"
        : DamageTest || EffectsTest || WeaponTest || RunTests ? "test"
        : DumpMarkers || DumpWeapons || DumpLoadout || DumpConfig || DumpMips || DumpAi || DumpMoonlit || DumpTileGrid || DumpSticks || DumpPath != null || DumpGeneratedMap != null ? "dump"
        : MovieName != null ? "movie"
        : Mode == SessionMode.Freecam ? "freecam"
        : Mode == SessionMode.Viewer ? "viewer"
        : Versus ? "vs"
        : Stunt ? "stunt"
        : Mode == SessionMode.Fly ? "fly"
        : "menu";

    /// <summary>Whether a flag will drive and end this session by itself, so nobody is at the
    /// controls: the window hides instead of asking for focus. ⚠ <c>--dump-flight</c>'s absence is
    /// a drift, not a decision, the same omission as <see cref="ModeName"/>'s, and it means a
    /// <c>--dump-flight</c> run turns the bundle on yet still asks for focus.</summary>
    public bool IsScripted =>
        NoFocus || ScreenshotPath != null || ExportGltfPath != null || RunTests || CopyGameFiles != null
        || DumpMarkers || DumpWeapons || DumpLoadout || DumpConfig || DumpMips || DumpAi || DumpMoonlit || DumpTileGrid
        || DumpSticks || DumpPath != null || DumpGeneratedMap != null || DamageTest || EffectsTest || WeaponTest || ControlPort != null;

    /// <summary>Resolved. The chapter world is built instead of a single parked plane.</summary>
    public bool WorldMode { get; private set; }
    /// <summary>Resolved. <c>--stage=empty</c> survived: no gamez at all, a generated grid
    /// over a collidable ground plane.</summary>
    public bool EmptyStage { get; private set; }

    /// <summary>Whether this session builds the world's colliders, the one definition every
    /// consumer reads. Flight needs them to fly into things; the headless damage sweep and the
    /// world damage lab need them because a kill's collider count would otherwise read zero and
    /// lie; <c>--collision</c> is the interactive request for them in a mode that builds none.</summary>
    public bool BuildsCollision => Fly || DamageTest || ForceCollision || DebugDamage != null;

    // ---- The world ----------------------------------------------------------------------------

    public string Chapter { get; private set; } = "C1";
    /// <summary>Resolved. A chapter world was asked for, by <c>--chapter</c>/<c>--chapter=</c>,
    /// or by <c>--node=</c>, whose subtree comes out of the chapter's gamez.</summary>
    public bool ChapterGiven { get; private set; }
    public string Mission { get; private set; } = "IA1";
    /// <summary>Resolved. Which instant-action scenario's spawn list to use. <c>--stunt</c>
    /// forces "stunt_flying" and <c>--vs</c> forces "dogfight_ace", unless the tester pinned
    /// another one for a specific spawn.</summary>
    public string Scenario { get; private set; } = "zeppelin_run";
    public bool ScenarioExplicit { get; private set; }
    /// <summary><c>--ia=&lt;path&gt;</c>: fly a mission described by a hand-authored
    /// <c>InstantActionDef</c> JSON file (<c>Mech3.InstantAction.LoadFromJson</c>) instead of the
    /// chapter's own shipped <c>ia.zrd.json</c>. Null when the flag was absent, the value is only
    /// the path; loading it is the runtime's job, which keeps this
    /// type free of file I/O.</summary>
    public string? IaPath { get; private set; }
    /// <summary><c>--career-seed=&lt;n&gt;</c>: fly a generated career sortie with no career save,
    /// the first offer of a contract board seeded with n. Null when the flag was absent. Rolling the
    /// board is the career director's job, the contract <see cref="IaPath"/> keeps.</summary>
    public ulong? CareerSeed { get; private set; }
    /// <summary><c>--career-wingman-skill=&lt;0-9&gt;</c>: a <see cref="CareerSeed"/> sortie's wingmen fly with
    /// all four skills at this rating, to compare a poor pilot with a top one. Null keeps the fresh
    /// gang's rolled skills.</summary>
    public int? CareerWingmanSkill { get; private set; }
    /// <summary><c>--debug-order-pad</c>: a career sortie keeps the captain's order d-pad up, so a
    /// <c>--screenshot</c> photographs it with no button held.</summary>
    public bool DebugOrderPad { get; private set; }
    /// <summary>Set only by <see cref="FromCareer"/>: the sortie a career's flight check launches.
    /// Null on every command-line launch, which names a seed instead.</summary>
    public CareerSortieSpec? CareerSortie { get; private set; }
    /// <summary>Whether this launch flies a career sortie, from the flag or from the menu.</summary>
    public bool Career => CareerSeed != null || CareerSortie != null;
    /// <summary><c>--campaign=&lt;profile&gt;:&lt;seq&gt;</c>: a campaign session, a selected
    /// <see cref="Session.Campaign.CampaignProfileStore"/> profile plus a <c>cm_sequence.zrd</c> mission
    /// index, carried here as plain values. Null when the flag was absent; loading the profile and
    /// building the mission are the runtime's job, the contract <see cref="IaPath"/> keeps. No new
    /// <see cref="SessionMode"/>: a content arg with no other mode vote resolves to
    /// <see cref="SessionMode.Fly"/>, the same way <c>--stunt</c>/<c>--vs</c> ride it.</summary>
    public string? CampaignProfile { get; private set; }
    /// <summary>The <c>:&lt;seq&gt;</c> half of <c>--campaign=</c>; null when it was omitted or
    /// unparseable, in which case a warning is recorded and only the profile name is kept.</summary>
    public int? CampaignMissionSeq { get; private set; }

    /// <summary>The aeroplane the cabin settled for the wingman when a human holds its saved plane.
    /// Null when the wingman flies that saved plane. Only a campaign launch from the menu sets it;
    /// no flag names it.</summary>
    public Net.CoopWingmanMessage? CampaignWingman { get; private set; }
    /// <summary><c>--profiles=&lt;dir&gt;</c>: the campaign profile store this process reads and
    /// writes in place of <c>user://Profiles/</c>, so a probe never touches a player's own
    /// profiles. Null when the flag was absent. Kept as the raw value; resolving it is
    /// <see cref="Session.Campaign.CampaignProfileStore.ForSession"/>'s job.</summary>
    public string? ProfilesDir { get; private set; }
    /// <summary><c>--scores=&lt;path&gt;</c>: the stunt best-time file this process reads and writes
    /// in place of <c>user://stunt_scores.json</c>. Null when the flag was absent. Kept as the raw
    /// value; resolving it is <see cref="Flight.Modes.ScoreStore.ForSession(string, bool)"/>'s job.</summary>
    public string? ScoresPath { get; private set; }
    /// <summary>Resolved. This run's stunt bests are kept in memory and never saved. It holds
    /// for a pinned run (<see cref="Det"/>), a scripted one (<see cref="ScriptedBy"/>, even under
    /// <c>--no-det</c>) and synthetic splits (<see cref="DebugScoreboard"/>). The <c>--scores=</c>
    /// flag beats it. The player's record then holds only played runs, and a scripted board reads
    /// the same on every machine.</summary>
    public bool ScoresThrowaway =>
        string.IsNullOrWhiteSpace(ScoresPath) && (Det || ScriptedBy.Length > 0 || DebugScoreboard);
    /// <summary><c>--no-crash-loss</c>: losing the aircraft leaves the campaign mission running,
    /// so a session being debugged can fly on past a crash. The game default is the original's
    /// rule, which ends the mission lost (<c>docs/formats/objectives.md</c>, "Win and loss").
    /// Read by <c>GameSession</c> alone; nothing else here derives from it.</summary>
    public bool NoCrashLoss { get; private set; }
    /// <summary>Set only by <see cref="FromMenu"/>: the launchscreen wizard's own built
    /// <c>InstantActionDef</c>, null on every CLI launch since <c>--ia=</c> carries a path
    /// instead. Only ever carried onto the record here, never loaded or built, the same
    /// purity contract <see cref="IaPath"/> (a path, not a load) already keeps.</summary>
    public InstantActionDef? IaDef { get; private set; }
    /// <summary>Set only by <see cref="FromMenu"/>: the wingmen's fit from the wizard's loadout
    /// screen, null for the stock fit and on every CLI launch. Kept beside <see cref="IaDef"/>
    /// rather than on it because a fit is a flight type the Mech3 def must not name.</summary>
    public LoadoutChoice? IaWingmanLoadout { get; private set; }
    /// <summary>The stunt race's window in minutes. <see cref="FromMenu"/> takes it off the Instant
    /// Action def's time row, or off the lobby's Time box for a Stunt Race. Every other launch
    /// keeps the <see cref="InstantActionDef.DefaultRaceWindowMinutes"/> default.</summary>
    public int StuntRaceMinutes { get; private set; } = InstantActionDef.DefaultRaceWindowMinutes;
    /// <summary>The <c>--stage=</c> value as given, unvalidated, only "empty" names a stage.
    /// Whether it survived is <see cref="EmptyStage"/>.</summary>
    public string? Stage { get; private set; }

    /// <summary>Resolved. <c>--stage=generated:desert,&lt;seed&gt;</c> survived: C2's world with its
    /// ground generated from this seed (<see cref="Mech3.GeneratedWorld"/>). Null otherwise.</summary>
    public int? GeneratedSeed { get; private set; }

    /// <summary>Resolved. The generated world has a sea along -z: <c>--stage=generated:desert-coast,&lt;seed&gt;</c>.</summary>
    public bool GeneratedCoast { get; private set; }
    public string? NodeName { get; private set; }
    public string SkyZone { get; private set; } = "zone2";
    public bool SkyZoneExplicit { get; private set; }
    public bool NoFog { get; private set; }

    /// <summary>Draw the cockpit interior in a world of its own with the camera and the panel at
    /// the origin (<see cref="Flight.Hud.CockpitOverlay"/>) instead of at chapter-scale world
    /// coordinates under the plane, where its dial faces jitter. On by default;
    /// <c>--no-cockpit-pass</c> draws the interior in the main world for comparison.</summary>
    public bool CockpitPass { get; private set; } = true;

    /// <summary><c>--no-clutter</c>: skip the chapter's ground-clutter build entirely
    /// (<see cref="Mech3.ClutterBuilder"/>, the scattered tree/bush cards and the C2/C5 3D
    /// city-block decorations), so the painted ground they stand on is visible. Does not touch the
    /// ambient cloud field (<c>Effects.FogVolumeClutter</c>), which is a different population that
    /// happens to share the word.</summary>
    public bool NoClutter { get; private set; }

    /// <summary><c>--canopy-clumps=on|off</c>: force the impostor clumps (<see cref="Mech3.CanopyClumps"/>) on or
    /// off on any chapter with a canopy mask; null keeps <see cref="Mech3.CanopyClumps.DefaultOn"/>. Rich only
    /// either way. See <c>docs/cli.md</c>.</summary>
    public bool? CanopyClumps { get; private set; }

    /// <summary>Resolved. The enhanced passes this run leaves out, one bit per
    /// <c>--no-</c> door. Empty in the faithful presentation, which builds none of them anyway.
    /// See <c>docs/cli.md</c>.</summary>
    public EnhancedPasses SkippedPasses { get; private set; }

    /// <summary><c>--dump-ocean-mask=&lt;path&gt;</c>: where the wave ocean writes its baked shore
    /// mask as a PNG when it builds; empty for none. See <c>docs/cli.md</c>.</summary>
    public string OceanMaskPath { get; private set; } = "";

    /// <summary><c>--coast-spray=&lt;word&gt;</c>: how the wave ocean's cliff spray draws
    /// (<see cref="Effects.CoastSpray.Parse"/>); empty for the default. See <c>docs/cli.md</c>.</summary>
    public string CoastSpray { get; private set; } = "";

    /// <summary><c>--terrain-shadows=on|off</c>: whether Enhanced bakes the terrain's sun shadow
    /// (<see cref="Effects.TerrainShadow"/>), the A/B lever; on unless said otherwise. See <c>docs/cli.md</c>.</summary>
    public bool TerrainShadows { get; private set; } = true;

    /// <summary><c>--vegetation-shadows=on|off</c>: whether the near vegetation models cast the sun's
    /// shadow (<see cref="Mech3.VegetationModels.CastShadows"/>), a prototype; off unless said. See <c>docs/cli.md</c>.</summary>
    public bool VegetationShadows { get; private set; }

    /// <summary><c>--dump-terrain-shadow=&lt;path&gt;</c>: where the terrain shadow bake writes its
    /// texels as a PNG; empty for none. See <c>docs/cli.md</c>.</summary>
    public string TerrainShadowPath { get; private set; } = "";

    /// <summary><c>--terrain-shadow-cell=&lt;metres&gt;</c>: the terrain shadow bake's texel edge, 2 to
    /// 64 m, 4 unless said otherwise. See <c>docs/cli.md</c>.</summary>
    public float TerrainShadowCell { get; private set; } = 4f;

    /// <summary><c>--debug-clutterflag</c>: recolour the built world by each polygon's decoded
    /// <c>no_clutter</c> flag (raw polygon bit <c>0x800</c>, <see cref="Mech3.GameZPolygon.NoClutter"/>)
    ///, flagged red, clear green, clutter blue. A build-time recolour, so there is no runtime
    /// toggle. See <c>docs/cli.md</c>.</summary>
    public bool DebugClutterFlag { get; private set; }

    /// <summary><c>--hide-alpha=blend-surfaces,scissor-surfaces,blend-cards,scissor-cards</c>: build
    /// the world without the named transparency classes. A frame where two of them paint in the
    /// wrong order then names the pair by elimination. A build-time drop, like
    /// <see cref="DebugClutterFlag"/>, so there is no runtime toggle. Empty in every ordinary run.
    /// See <c>docs/cli.md</c>.</summary>
    public Mech3.SceneBuilder.TransparencyClass HiddenAlpha { get; private set; }

    /// <summary><c>--clutter-templates=a,b,c</c>: build these clutter templates instead of the
    /// chapter's own <c>AddClutterTemplates</c> list, so one district at a time can be A/B'd
    /// against the original. Names are matched case-insensitively against the gamez's template
    /// roots. The per-polygon <c>no_clutter</c> gate still applies, this replaces the template
    /// SET, not the placement rule. Null → the chapter's own list;
    /// <see cref="NoClutter"/> wins if both are given. See <c>docs/cli.md</c>.</summary>
    public IReadOnlyList<string>? ClutterTemplates { get; private set; }

    /// <summary><c>--no-zone-cull</c>: switch off the gamez <c>zone_id</c> visibility gate
    /// (<see cref="Mech3.ZoneGate"/>), every zone draws at every camera state. The one switch that
    /// isolates a regression anywhere in the world's content at the controls: the gate hides a lot
    /// on purpose (in C1 the whole ground world above the deck, the deck and
    /// the cloud populations below it), so "did the gate eat it?" has to be answerable in one
    /// flag. Not a fidelity switch, the default IS the original's behaviour.</summary>
    public bool NoZoneCull { get; private set; }

    /// <summary><c>--no-flare</c>: suppress the sun's lens flare. Not a fidelity switch,
    /// a verification one. The flare's full-screen wash reaches α ≈ 0.66 and survives terrain
    /// occlusion, so in C2/C3 any capture with the sun near screen centre is contaminated for every
    /// *other* comparison (terrain colour, fog gradient, deck brightness, clutter density). Same
    /// role <c>--no-fog</c> plays for the fog wall.</summary>
    public bool NoFlare { get; private set; }

    /// <summary><c>--screen-flare</c>: draw a flat Enhanced flight's lens flare with the screen rig
    /// (<c>Session.World.LensFlareRig</c>) instead of the world rig. It is the A/B door for flare work.
    /// Original draws the screen rig anyway, and a stereo session always draws the world rig.</summary>
    public bool ScreenFlare { get; private set; }

    /// <summary><c>--mips=authored|generated</c>: whether a texture's levels 1 and 2 come from the
    /// archive's hand-authored <c>_1</c>/<c>_2</c> siblings (the default) or are box-filtered from
    /// the base like every level below them. See <see cref="Mech3.TextureArchive.MipSource"/>.</summary>
    public TextureArchive.MipSource Mips { get; private set; } = TextureArchive.MipSource.Authored;
    public int AnimLod { get; private set; } = AnimRuntime.HighLod;
    public string? DestroyName { get; private set; }
    /// <summary><c>--crash[=frame]</c>: the fixed sim frame (<see cref="Utils.GameClock.Frame"/>)
    /// at which every player's <see cref="Flight.Airframe.FlightController.DebugForceCrash"/> fires, the
    /// only headless trigger for the per-player crash rig (no live collision analog exists).
    /// Null when the flag was absent.</summary>
    public int? CrashFrame { get; private set; }

    // ---- The aircraft -------------------------------------------------------------------------

    /// <summary>The aircraft a spec flies when <c>--plane=</c> names none, set once at startup.
    /// <c>--synthetic-data</c> points it at the stand-in, the one aircraft its tree carries. A spec
    /// a suite builds without naming a plane then flies what the data holds.</summary>
    public static string DefaultPlane { get; set; } = "player_bhawk";

    public string PlaneName { get; private set; } = DefaultPlane;
    /// <summary>The <c>--plane=</c> list; empty when a single plane (or none) was named.</summary>
    public IReadOnlyList<string> PlaneNames { get; private set; } = Array.Empty<string>();
    /// <summary>Resolved. Splitscreen panes. A <c>--plane=</c> list of several states the
    /// count on its own; an explicit <c>--players=</c> still wins. Clamped to the rig's capacity,
    /// and back to 1 for any static view, splitscreen is a flight mode, it needs planes to fly.</summary>
    public int Players { get; private set; } = 1;
    public bool PlayersExplicit { get; private set; }
    public string? LoadoutOverride { get; private set; }
    public string? RocketOverride { get; private set; }

    /// <summary>The fits chosen on the menu's loadout screen, one per player pane and null where a
    /// pane took the stock fit. Empty outside a menu launch. An explicit <see cref="LoadoutOverride"/>
    /// or <see cref="RocketOverride"/> beats these: both are testing flags reaching nothing a player
    /// has, and a playtest row's evidence depends on getting the fit it names.</summary>
    public IReadOnlyList<LoadoutChoice?> MenuLoadouts { get; private set; } = Array.Empty<LoadoutChoice?>();

    /// <summary>The custom plane each player picked, one per pane and null where a pane took a
    /// stock airframe; empty outside a menu launch. The def rides here rather than its store name
    /// because the launch reads it four times (guns, pylons, paint, armour) and a plane deleted
    /// mid-session must not change what is flying.</summary>
    public IReadOnlyList<CustomPlaneDef?> MenuCustomPlanes { get; private set; } =
        Array.Empty<CustomPlaneDef?>();

    public int GunSelect { get; private set; }

    /// <summary><c>--target=</c>: the scripted twin of the targeting keys.
    /// <c>nearest</c> / <c>crosshair</c> / <c>next</c> / <c>none</c>, or the name of a target to pin
    /// (<c>ai1_player_fury</c>). Applied ONCE per human pane, on the first frame its pool has
    /// anything in it; the selection cycles normally afterwards. Null when the flag was absent, which
    /// is not the same as <c>none</c> (absent leaves the ordinary auto-acquire alone).</summary>
    public string? TargetSelect { get; private set; }
    public bool InfiniteAmmo { get; private set; }
    /// <summary>The <c>--ammo=</c> low-ammo start knob: caps both gun groups and pylons to this many
    /// rounds at rig build, bypassing config.json, which <c>--det</c> drops, so the cap survives it.
    /// Null when the flag was absent. Mutually exclusive with <see cref="InfiniteAmmo"/>, whichever
    /// flag comes last in the arg list wins; the loser is logged in <see cref="Warnings"/>.</summary>
    public int? AmmoCap { get; private set; }
    public bool AutoFire { get; private set; }
    public bool AutoFireRockets { get; private set; }

    /// <summary><c>--headlight</c>: every human seat's headlight switch starts on, the scripted
    /// twin of pressing H. It still draws under Enhanced graphics alone.</summary>
    public bool HeadlightOn { get; private set; }

    /// <summary><c>--incoming[=metres[,wep_id]]</c>: the incoming-fire test rig, a phantom shooter
    /// on each player's six walking a burst into the airframe, so both cues and the shield behind
    /// them are reachable without an AI gunner. The metres offset the burst sideways (default none,
    /// on the airframe); a wide one is the rig's own able-to-fail control. Null when the flag was
    /// absent.</summary>
    public float? IncomingPass { get; private set; }
    /// <summary>Which weapon <c>--incoming</c> fires; null takes the target's own first gun.</summary>
    public string? IncomingWeapon { get; private set; }
    /// <summary><c>--ai=&lt;plane&gt;[:&lt;net&gt;][:accent=&lt;id&gt;][:def=&lt;vehicle def&gt;][:team=&lt;id&gt;][:n=&lt;count&gt;][:pos=x,y,z][,…]</c>:
    /// AI-piloted aircraft spawned into the flight session (docs/cli.md). <c>def=</c> names the
    /// militia variant flown; without it the airframe's base def. One entry can stand for a
    /// squadron (<see cref="AiPlaneEntry.Count"/>). Null when the flag was absent.</summary>
    public IReadOnlyList<AiPlaneEntry>? AiPlanes { get; private set; }
    /// <summary><c>--zep=&lt;chapter&gt;/&lt;mission&gt;:&lt;record&gt;[:team=&lt;id&gt;][:pos=x/y/z]</c>: one
    /// zeppelin record's hull grafted onto <c>--stage=empty</c> and wired through
    /// <c>ZeppelinRuntime</c> the way a mission's own is (docs/cli.md). Null when the flag was
    /// absent. ⚠ Takes <see cref="Chapter"/> and <see cref="Mission"/> with it: the record's
    /// gamez, textures, nets and <c>zeppelins.zrd.json</c> are all read off those, so the graft
    /// needs no second chapter/mission pair threaded through the build.</summary>
    public ZepStageSpec? Zep { get; private set; }
    /// <summary><c>--ai-damage=&lt;fraction&gt;</c>: the hull health fraction every <c>--ai=</c> plane
    /// is spent down to as it spawns, so its authored injure_anims stages are already up in a
    /// scripted shot. Null when the flag was absent. <c>--damage=</c> is the player's counterpart
    /// and writes per-part HP, which an AI airframe resolves none of.</summary>
    public float? AiHullDamage { get; private set; }
    /// <summary><c>--canopy-holes[=&lt;1-5&gt;]</c>: open this many of the five canopy glass holes on
    /// the flown aircraft as it spawns. It opens them through the same cue and
    /// <c>cockpit_bulletholes</c> defs an incoming burst uses. A scripted shot then catches the
    /// glass already struck. Null when the flag was absent.</summary>
    public int? CanopyHoles { get; private set; }
    /// <summary><c>--ai-attack[=&lt;1-9&gt;]</c>: arm every AI plane this session spawns with the
    /// D14 forward-gun gunnery at the given skill rating (dead-eye/quick-draw interpolated from
    /// <c>ai_skill_parameters</c>; default 5), auto-targeting the nearest hostile aircraft.
    /// Null when the flag was absent.</summary>
    public int? AiAttackSkill { get; private set; }

    /// <summary><c>--ai-targeting=&lt;aircraft-first|decoded&gt;</c>: whether both AI pickers rank
    /// live enemy aircraft ahead of every turret and structure candidate, which is the default.
    /// The other word runs the decoded picker's own order, which has no class priority
    /// (<see cref="Flight.Ai.AiTargetRanking.AircraftFirst"/>). The class biases are spent either
    /// way.</summary>
    public bool AircraftFirstTargeting { get; private set; } = true;

    /// <summary>True only for <c>--ai-attack=&lt;N&gt;</c>, the typed rating. Bare <c>--ai-attack</c>
    /// arms the gunnery without an opinion on skill, so each plane flies its own vehicle def's
    /// authored slots; a typed rating pins every plane to it instead.</summary>
    public bool AiAttackSkillExplicit { get; private set; }

    /// <summary><c>--difficulty=&lt;normal|hard|hardest&gt;</c> (or <c>game.difficulty</c>): the
    /// setting a hostile spawn's armour and health scale by (0.75 / 1.0 / 1.25) and its pilot's
    /// nine skill ratings shift by (-2 / 0 / +2), both from one k
    /// (<see cref="CSVM.Flight.Hangar.Difficulty"/>). Defaults to Normal, which is what the executable's
    /// own settings registration writes.</summary>
    public int Difficulty { get; private set; } = CSVM.Flight.Hangar.Difficulty.Normal;

    /// <summary>True when <c>--difficulty=</c> named a tier this parser took. The flag outranks
    /// the saved option (<see cref="WithSavedDifficulty"/>), and a flag whose word was refused
    /// counts as absent, so the saved tier still applies under a typo.</summary>
    public bool DifficultyExplicit { get; private set; }

    /// <summary>The saved targeting setting (<see cref="WithSavedNearestAfterKill"/>), off by
    /// default: a target that dies is replaced by the nearest live member of the current cycle
    /// rather than by the cycle's head. No flag names it, an Options screen is its only source.</summary>
    public bool NearestAfterKill { get; private set; }

    /// <summary><c>--leading-assist</c>, or the saved switch (<see cref="WithSavedLeadingAimAssist"/>).
    /// Every human seat fires along this shot's own intercept, not the original's lagging slot
    /// (<see cref="Flight.Airframe.FlightController.LeadingAimAssist"/>). Off by default.</summary>
    public bool LeadingAimAssist { get; private set; }

    /// <summary><c>--lead-marker</c>, or the saved switch (<see cref="WithSavedLeadMarker"/>): every human
    /// pane marks the tracked hostile's intercept point (<see cref="Flight.Hud.TargetHud"/>). Off by default.</summary>
    public bool LeadMarker { get; private set; }

    /// <summary>True when <c>--leading-assist</c> was given, which outranks the saved value.</summary>
    public bool LeadingAimAssistExplicit { get; private set; }

    /// <summary>True when <c>--lead-marker</c> was given, which outranks the saved value.</summary>
    public bool LeadMarkerExplicit { get; private set; }

    /// <summary><c>--throttle-plate</c>, or the saved switch (<see cref="WithSavedThrottlePlate"/>):
    /// every human pane draws the commanded lever beside the speedometer
    /// (<see cref="Flight.Hud.ThrottlePlate"/>). Off by default.</summary>
    public bool ThrottlePlate { get; private set; }

    /// <summary>True when <c>--throttle-plate</c> was given, which outranks the saved value.</summary>
    public bool ThrottlePlateExplicit { get; private set; }

    /// <summary><c>--no-assist</c>: disable the D15 rubber-band assist, every spawned AI mode
    /// machine gets <c>AssistEnabled</c> false, so the lay-off mode is never entered (pursue
    /// only). Default off: the assist is the original's shipped behaviour.</summary>
    public bool NoAssist { get; private set; }

    /// <summary><c>--craters</c>: arm the rocket carve for this run, so every rocket warhead's
    /// ground burst digs a bowl. Off by default and saved nowhere. No screen offers the carve, so
    /// this flag and the options file's own <c>rocketCraters</c> key are its two doors. This one
    /// survives <c>--det</c>, which reads no saved option, so a probe can photograph a bowl
    /// without any pinned golden ever seeing one.</summary>
    public bool Craters { get; private set; }

    /// <summary><c>--hud-text</c>: draw the flight text block, the remake-only speed, altitude,
    /// throttle and damage readout in each pilot pane's upper left. Off by default and saved
    /// nowhere. No screen offers the block, so this flag and the options file's own
    /// <c>flightTextBlock</c> key are its two doors. This one survives <c>--det</c>, which reads
    /// no saved option, so a probe can read the block without any pinned golden carrying it.</summary>
    public bool HudText { get; private set; }

    /// <summary><c>--generators[=plane]</c>: run the mission's egen enemy generators;
    /// each surviving generator spawns AI aircraft on its decoded wave/period cycle through the
    /// same runtime spawn seam <c>--ai=</c> uses. The optional value picks the airframe of a
    /// generator that authors no <c>vehicle.params</c>; a label that names no block builds
    /// nothing, the decoded rule, never this airframe.</summary>
    public bool Generators { get; private set; }
    /// <summary>Which plane <c>--generators</c> spawns; the default is the default flight plane.</summary>
    public string GeneratorsPlane { get; private set; } = "player_bhawk";
    /// <summary><c>--zeppelins</c>: place and fly the mission's zeppelins (M4 F17), each
    /// <c>zeppelins.zrd.json</c> record whose world node and net resolve is set to its authored
    /// position/yaw/pitch and moved along its net under the record's speed/accel/pitch/rate
    /// limits (a kinematic node follow, no flight model).</summary>
    public bool Zeppelins { get; private set; }
    /// <summary><c>--wake-turrets</c>: wake every dormant world AA emplacement at build (M4
    /// C9b). The emplacements themselves always build with a chapter flight; 22 of the 26
    /// standalone <c>ai.zrd</c> entries ship <c>ACTIVATED 0</c> and the real wake mechanism is
    /// the mission script's <c>WAKEUP_TURRETS</c>, which M4 does not implement, this flag is
    /// the documented, logged stand-in, never a silent default.</summary>
    public bool WakeTurrets { get; private set; }
    /// <summary><c>--wake-generators</c>: grant every generator a campaign mission's script gates
    /// behind <c>WAKEUP_GENERATOR</c> the whole of that script's credit at session build, so a
    /// headless run launches without playing the mission up to the objective. A logged stand-in
    /// for the objective's own grant, never a silent default; inert outside a campaign mission,
    /// whose generators run uncredited anyway.</summary>
    public bool WakeGenerators { get; private set; }
    public (FlightInput, float)[][]? HoldSets { get; private set; }

    /// <summary>The <c>--lever=</c> schedule: commanded-lever steps in eighths, each at its own
    /// sim-second, played on every human-flown seat as the digit row's keys play them. Null when
    /// the flag is absent, which is every ordinary run.</summary>
    public IReadOnlyList<(float At, float Lever)>? LeverSteps { get; private set; }
    /// <summary>The <c>--damage=</c> preset pairs (part, fraction 0–1); null when <c>--damage</c>
    /// carried no value.</summary>
    public IReadOnlyList<(string Part, float Fraction)>? DamagePreset { get; private set; }

    // ---- Liveries -----------------------------------------------------------------------------

    public IReadOnlyList<string>? PaintNames { get; private set; }
    public IReadOnlyList<Color>? PaintColorOverride { get; private set; }
    public IReadOnlyList<int>? PaintDecalOverride { get; private set; }
    public ulong PaintSeed { get; private set; }
    public bool PaintSeedExplicit { get; private set; }

    // ---- The --det bundle, resolved in one place -----------------------------------------------

    /// <summary>Which flag turns the bundle on by driving and ending the session itself, in
    /// precedence order; empty when none does.</summary>
    public string ScriptedBy =>
        ScreenshotPath != null ? "--screenshot"
        : ExportGltfPath != null ? "--export-gltf"
        : DumpMarkers ? "--dump-markers"
        : DumpWeapons ? "--dump-weapons"
        : DumpLoadout ? "--dump-loadout"
        : DumpFlight ? "--dump-flight"
        : DumpConfig ? "--dump-config"
        : DumpMips ? "--dump-mips"
        : DumpAi ? "--dump-ai"
        : DumpMoonlit ? "--dump-moonlit"
        : DumpTileGrid ? "--dump-tilegrid"
        : DumpGeneratedMap != null ? "--dump-generated-map"
        : DamageTest ? "--damage-test"
        : EffectsTest ? "--effects-test"
        : WeaponTest ? "--weapon-test"
        : RunTests ? "--run-tests"
        : ControlPort != null ? "--control"
        : "";

    /// <summary><c>--det</c> was passed outright, rather than implied.</summary>
    public bool DetExplicit => _detArg;
    /// <summary>Resolved. The deterministic bundle is on: fixed-dt clock, pinned master
    /// seed, spawn 0, pinned liveries, no pads, no jitter. The <c>--no-det</c> flag beats both the
    /// implication and an explicit <c>--det</c>. It is the one way to ask for wall-clock
    /// behaviour, whatever else is on the command line.</summary>
    public bool Det => !NoDet && (DetExplicit || ScriptedBy.Length > 0);
    public bool NoDet { get; private set; }
    /// <summary>What turned the bundle on, for the announcement line.</summary>
    public string DetVia => DetExplicit ? "--det" : ScriptedBy;
    /// <summary><c>--seed=N</c>, null when unset.</summary>
    public ulong? Seed { get; private set; }
    /// <summary>Whether the master seed is pinned rather than drawn from the clock. The anim lab
    /// pins it by nature, its whole point is an identical replay.</summary>
    public bool SeedPinned => Seed != null || Det || Mode == SessionMode.AnimLab;
    /// <summary>The master seed when it is pinned, else null, the clock draw stays outside, or
    /// this type would not be a function of its args (and a baseline would differ from itself).</summary>
    public ulong? PinnedSeed => SeedPinned ? Seed ?? Rng.DefaultSeed : null;
    /// <summary>Resolved. <c>--spawn=N</c>; &lt; 0 means "random pick". <c>--det</c> pins it
    /// to 0: a pinned CHOICE beats a pinned dice roll. A seeded pick still moves when the
    /// mission's spawn list grows. An explicit <c>--spawn=N</c> still wins.</summary>
    public int SpawnIndex { get; private set; } = -1;
    /// <summary><c>--no-pads</c> was passed. Nothing here touches <c>Pads.Disabled</c>.</summary>
    public bool NoPads { get; private set; }
    /// <summary>Whether every gamepad is ignored: asked for, or implied by the bundle, a stick
    /// with drift steers the free camera and nudges the flight model.</summary>
    public bool PadsDisabled => NoPads || Det;
    /// <summary>Resolved. Burst camera dither in degrees. Bursts default it on so
    /// z-fighting flickers across frames. Under <c>--det</c> it defaults off instead, since
    /// bit-identical frames are what a deterministic run is for.</summary>
    public float JitterDeg { get; private set; } = -1f;

    // ---- Placement, as written on the command line --------------------------------------------

    public Vector3? Pos { get; private set; }
    /// <summary>Resolved. Normalised, and derived from <see cref="LookAt"/> in flight, a
    /// point converted against the eye. Null once a degenerate vector is dropped.</summary>
    public Vector3? Direction { get; private set; }
    /// <summary>A POINT, not a vector: the orbit view's pivot, and the freecam's aim when no
    /// <c>--pos</c> was given. The conversion to a direction is one-way and flight-only.</summary>
    public Vector3? LookAt { get; private set; }
    /// <summary>Resolved. Where the plane spawns: <c>--pos</c> routed here in flight, or the
    /// deprecated <c>--spawn-at=</c>, or the empty stage's default.</summary>
    public Vector3? SpawnAt { get; private set; }
    /// <summary>Resolved. The nose direction there, <c>--direction</c> routed in flight, or
    /// the deprecated <c>--spawn-dir=</c>.</summary>
    public Vector3? SpawnDir { get; private set; }
    /// <summary>Resolved. The camera eye: <c>--pos</c> routed here outside flight, or the
    /// deprecated <c>--campos=</c> (which never places the plane, in any mode).</summary>
    public Vector3? CamPos { get; private set; }
    /// <summary>Resolved. The camera's aim, held apart from <see cref="LookAt"/> because a
    /// direction names no pivot and the orbit view needs one.</summary>
    public Vector3? CamDir { get; private set; }
    public float? Yaw { get; private set; }
    public float? Pitch { get; private set; }
    /// <summary>Resolved. The <c>--fov=</c> vertical angle in degrees for the free camera
    /// of <c>--freecam</c>/<c>--anim-lab</c>, null for the decoded external base. It lets an F11
    /// line taken from a cockpit view reproduce that view's angle.</summary>
    public float? Fov { get; private set; }
    /// <summary>Resolved. The <c>--view=</c> numpad digit (0 = chase;
    /// <see cref="Flight.Camera.CameraController.PinnedBackView"/> = the look-behind, <c>--view=back</c>).
    /// The numpad views orbit a FLYING plane, so one asked for outside flight is dropped.</summary>
    public int View { get; private set; }
    /// <summary>Resolved. The <c>--view=</c> SELECTED view mode, <c>chase</c> (the default),
    /// <c>cockpit</c> or <c>nose</c>. Held apart from <see cref="View"/>: a numpad digit is a
    /// momentary pose held for the run. This is the view the pilot flies in and the one the
    /// cycle key changes. Dropped outside flight, like
    /// <see cref="View"/>.</summary>
    public Flight.Camera.PilotViewMode ViewMode { get; private set; }
    /// <summary>Whether <see cref="ViewMode"/> came from a <c>--view=</c> naming a mode rather than
    /// from the default. Held because Chase is both the default and a nameable mode, so the value
    /// alone cannot say whether the command line asked for it. That matters because
    /// <see cref="WithSavedDefaultView"/> must not overrule a <c>--view=chase</c>.</summary>
    public bool ViewModeExplicit { get; private set; }
    /// <summary>Whether the pilot's head turns with the aircraft in the cockpit, as the options
    /// file has it. It is null where never set, which leaves the <c>headLook.autohead</c> config
    /// key deciding (<see cref="Flight.Camera.SeatLook.AutoHeadTurn"/>). Dropped under
    /// <c>--det</c> like every other saved option.</summary>
    public bool? AutoHeadTurn { get; private set; }
    /// <summary>The <c>--look=x,y</c> right-stick deflection held for the whole
    /// run, both in [−1, 1], +x right and +y up: the scripted twin of pushing the look stick, and
    /// the only way a headless run aims it. Drives the chase camera's swing and the first-person
    /// head alike, so one run can compare the two. Zero (the default) is a centred stick, i.e.
    /// exactly today's behaviour, and a live stick beats it while deflected.</summary>
    public Vector2 PinnedLook { get; private set; }
    /// <summary>The stand-in headset <c>--xr-sim[=spec]</c> asks for, null on every other launch.
    /// <c>Launch/XrSession.cs</c> boots it when no OpenXR runtime is live; docs/cli.md has the
    /// tokens and the launch it needs.</summary>
    public XrSimSpec? XrSim { get; private set; }
    /// <summary>The frame a headset's chase view rides, <c>--xr-chase=rigid|level</c>: locked to the
    /// aircraft's attitude (the default) or to its heading alone. A flat launch never reads it.</summary>
    public Flight.Camera.XrChase XrChase { get; private set; }
    /// <summary><c>--xr-tune</c>: the VR cockpit tuning lab, live nudges of the flown plane's interior
    /// scale and eye offset with a save into <c>data/vr_cockpits.json</c>. Read only by a stereo
    /// session; a flat launch ignores it.</summary>
    public bool XrTune { get; private set; }
    /// <summary><c>--sound-lab</c>: build the sound lab (Shift+F9) over every flight this launch makes,
    /// the menu's included. It puts Enhanced Sound's amounts on live sliders with a save into
    /// <c>data/enhanced_sound.json</c>. Without it nothing reads Shift+F9.</summary>
    public bool SoundLab { get; private set; }
    /// <summary><c>--xr-render-scale=50..125</c>, the headset's eye size as a percentage of the
    /// runtime's recommendation, one of <see cref="VrRenderScaleSetting.Words"/>. Null
    /// when not given, and for an unknown word with a note. Beats the saved option.</summary>
    public string? XrRenderScale { get; private set; }
    /// <summary><c>--xr-vignette=off|mild|strong</c>, the headset's tunnel vignette. Null when not
    /// given, and for an unknown word with a note. Beats the saved option.</summary>
    public string? XrVignette { get; private set; }
    /// <summary><c>--xr-quality=vr|flat</c>, whether a headset session flies the VR quality profile
    /// (the default) or the flat options. Null when not given, and for an unknown word with a note.</summary>
    public string? XrQuality { get; private set; }
    /// <summary><c>--xr-foveation=on|off</c>, whether a headset shades the edges of each eye coarser.
    /// Null when not given, and for an unknown word with a note. Beats the VR profile's choice.</summary>
    public string? XrFoveation { get; private set; }
    /// <summary>Deprecated spellings seen, first-seen order, deduplicated, with their replacement.</summary>
    public IReadOnlyList<(string Old, string New)> Deprecated { get; private set; }
        = Array.Empty<(string, string)>();

    // ---- Capture ------------------------------------------------------------------------------

    public string? ScreenshotPath { get; private set; }
    public int ScreenshotFrames { get; private set; } = 15;
    public int ScreenshotShots { get; private set; } = 1;
    /// <summary>The <c>--export-gltf=</c> target path; null when the flag was absent. The plane
    /// subtree is written there as glTF once the session builds it.</summary>
    public string? ExportGltfPath { get; private set; }

    // ---- The probes that drive and end a session themselves ------------------------------------

    public bool DumpMarkers { get; private set; }
    public string DumpMarkersPlane { get; private set; } = "";
    public bool DumpWeapons { get; private set; }
    public string DumpWeaponsFilter { get; private set; } = "";
    public bool DumpLoadout { get; private set; }
    public string DumpLoadoutFilter { get; private set; } = "";
    public bool DumpFlight { get; private set; }
    public string DumpFlightPlane { get; private set; } = "";
    public bool DumpConfig { get; private set; }
    public bool DumpMips { get; private set; }
    public string DumpMipsFilter { get; private set; } = "";

    /// <summary><c>--dump[=folder]</c>: where <c>Tooling/DumpGameFiles.cs</c> writes the game
    /// files' models, relative to the run tree. Empty for its default folder, null without the
    /// flag.</summary>
    public string? DumpPath { get; private set; }

    /// <summary><c>--dump-ai</c>: a pure-data report over the five AI data families (patrol
    /// nets, <c>aiv</c> rosters, <c>ai.zrd</c> turrets, zeppelins, generators), no world, no
    /// scene. Scans every chapter/mission dir under the data root so its totals are the
    /// install-wide counts; an optional value restricts the nets/aiv/zeppelins/egen half to one
    /// chapter (turrets are one shared file and are always reported in full).</summary>
    public bool DumpAi { get; private set; }
    public string DumpAiChapter { get; private set; } = "";

    /// <summary><c>--dump-moonlit</c>: the moonlit candidate table. It lists every flown world
    /// whose dome draws a moon card, with its authored <c>SUNLIGHT</c> pair and night verdict. Pure
    /// data, with no world and no scene (<c>Tooling/Probes.Moonlit</c>).</summary>
    public bool DumpMoonlit { get; private set; }

    /// <summary><c>--dump-generated-map=&lt;path&gt;</c>: write the <c>--stage=generated:</c> world's map there as a PNG and
    /// quit. No world is built; the tile pictures come from the cache or render (<c>Mech3/GeneratedMap</c>).</summary>
    public string? DumpGeneratedMap { get; private set; }

    /// <summary><c>--dump-tilegrid</c>: build the chapter world, write the map-edge tile census
    /// and quit. The written twin of <c>--debug-tilegrid</c>, and strictly more: the
    /// overlay can only paint the tiles the extender ACCEPTED, so a rejected border tile, the
    /// thing that leaves a void strip through the continuation, is visible on screen solely as
    /// the hole it causes, and here as a row saying which node and why.</summary>
    public bool DumpTileGrid { get; private set; }

    /// <summary>Where <c>--dump-tilegrid=</c> writes; empty means <c>./.scratch/</c> under a
    /// per-chapter name.</summary>
    public string DumpTileGridPath { get; private set; } = "";

    /// <summary><c>--dump-sticks</c>: log the SDL2 stick roster with each stick's control counts
    /// and resting reads, then quit. ⚠ Not in <see cref="ScriptedBy"/>: the bundle's
    /// <c>--no-pads</c> would empty the Godot roster the gap-filler subtracts, and a hardware
    /// report has nothing to pin.</summary>
    public bool DumpSticks { get; private set; }

    /// <summary><c>--dump-sticks=&lt;seconds&gt;</c>: after the report, log every stick control that
    /// moves for that many seconds (1 to 120); 0 for the plain report.</summary>
    public int DumpSticksWatch { get; private set; }

    public bool DamageTest { get; private set; }
    public string DamageTestFilter { get; private set; } = "";
    public float DamageHd { get; private set; }
    public bool EffectsTest { get; private set; }
    public bool WeaponTest { get; private set; }
    public bool RunTests { get; private set; }
    public string RunTestsFilter { get; private set; } = "";
    public bool HudFontTest { get; private set; }
    public string HudFontTestText { get; private set; } = "GUNS 30: 2000  ROCKETS 06: 9";

    // ---- Inspection overlays and labs ----------------------------------------------------------

    public bool DebugAnim { get; private set; }
    public bool DebugAnimUi { get; private set; }

    /// <summary><c>--debug-net</c>: log a network match's desync counters once a second and draw
    /// them in a corner of the screen. Nothing is shown outside a network match.</summary>
    public bool DebugNet { get; private set; }

    /// <summary><c>--debug-net-trace</c>: <see cref="DebugNet"/>, plus one log line per simulation
    /// step. The line holds the wall time, the clocks and every seat's position. Two machines'
    /// logs can then be laid over each other.</summary>
    public bool DebugNetTrace { get; private set; }
    public string? PlayAnim { get; private set; }
    public bool DebugDzPaths { get; private set; }
    /// <summary><c>--debug-ainets[=name,…]</c>: open the AI patrol-net overlay (F13) at
    /// launch. Null = flag absent; empty = every net; else the comma-separated net names to
    /// build.</summary>
    public string? DebugAiNets { get; private set; }

    /// <summary><c>--debug-targets</c>: open the targeting overlay (F14) at launch, a line from
    /// every turret gunner and AI gunner to the target it has acquired, coloured by the gate that
    /// is holding its trigger.</summary>
    public bool DebugTargets { get; private set; }

    public bool DebugScoreboard { get; private set; }

    /// <summary><c>--debug-scores</c>: every local seat reads Display Scores as held. A
    /// <c>--screenshot</c> of a race or a Dogfight then shows the scores table.</summary>
    public bool DebugScores { get; private set; }

    /// <summary><c>--debug-race-ghost</c>: each local seat's own aircraft draws as a race ghost to
    /// its own cameras, so one seat in Chase shows the ghost's dither. A capture aid; a race arms
    /// the ghost only between its pilots.</summary>
    public bool DebugRaceGhost { get; private set; }

    /// <summary><c>--debug-race-end=host|guest</c>: a split screen stunt race's board posed as a
    /// network host's (Restart, Lobby) or guest's (waiting, Leave). Player 2 is marked left once its
    /// first run counts. A capture aid; a network race keeps its own roles.</summary>
    public string? DebugRaceEnd { get; private set; }

    /// <summary><c>--debug-pause[=frame]</c>: open the pause board at that sim frame, the scripted
    /// twin of the Start press, so a <c>--screenshot</c> captures the pause screen with nobody at
    /// the controls. A frame late enough for the mission to have run is the point: the objectives
    /// readout is drawn there, and it can only show a completion the sim has actually reached.
    /// Null when the flag was absent.</summary>
    public int? DebugPauseFrame { get; private set; }

    /// <summary><c>--debug-objective=N</c>: wake campaign objective N on the first sim step, the
    /// scripted twin of whatever the mission normally wakes it with. A dormant objective cannot
    /// complete, so this is what lets a headless run reach a completion (pair it with
    /// <c>--destroy=</c> on the nodes its INACTIVEn conditions name). Null when the flag was
    /// absent.</summary>
    public int? DebugObjective { get; private set; }

    /// <summary><c>--debug-wash=N</c>: address two scripted blend washes to viewer N (1-based)
    /// through <c>ScreenFlash.PlayBlend</c>, a red one on the first sim step and a white one two
    /// seconds later, so the victim-routed channel and its blending can be seen at the controls
    /// with no weapon firing it. Null = flag absent.</summary>
    public int? DebugWash { get; private set; }

    /// <summary><c>--debug-markers</c>: mark EVERY live aircraft on the targeting HUD at once,
    /// red for a hostile team and blue for your own, instead of the shipped single
    /// nearest-hostile marker. A watching aid for AI work (whose plane is where), never a
    /// gameplay feature.</summary>
    public bool DebugMarkers { get; private set; }

    /// <summary><c>--debug-spectate</c>: build the session exactly as it would be flown, then take
    /// every human OUT of it: the aircraft goes inert (undrawn, uncollidable, and absent from
    /// every AI's live candidate list, so nothing pursues you) and the pane switches to the
    /// <c>SpectatorCamera</c>. The way to watch what the AI does when no player is provoking
    /// it.</summary>
    public bool DebugSpectate { get; private set; }

    /// <summary><c>--debug-spectate=enemies</c>: <see cref="DebugSpectate"/>, and the humans' AI teammates are taken
    /// out the same way, so only the enemies fly, undisturbed (a patrol on its route).</summary>
    public bool DebugSpectateEnemies { get; private set; }

    /// <summary><c>--debug-load[=dir]</c>: stand the real load screen over a CLI launch, the way a
    /// menu launch does. It writes one PNG per presented pump frame into that folder. The only way
    /// to watch the bar fill with nobody at the menu; empty string = screen but no captures.</summary>
    public string? DebugLoad { get; private set; }
    public int? DebugLivery { get; private set; }
    public string? DebugMesh { get; private set; }
    public string? DebugNames { get; private set; }
    /// <summary><c>--debug-fps[=compact|full]</c>: start the frame-cost
    /// readout (<c>F14</c>) at launch, the scripted twin for a deterministic screenshot of it.
    /// Null = flag absent (off); no value = compact.</summary>
    public string? DebugFps { get; private set; }

    /// <summary><c>--debug-shaders</c>: the shader census, the frames after a live switch and every
    /// frame over 33 ms with the pipelines it compiled (<c>Tooling/ShaderDiagnostics.cs</c>).</summary>
    public bool DebugShaders { get; private set; }

    /// <summary><c>--shader-warmup=auto|load|off</c>: whether a load compiles the other graphics
    /// mode's shaders, so a live switch only swaps them. The default <c>auto</c> does so once this
    /// process has switched.</summary>
    public string ShaderWarmup { get; private set; } = "auto";

    /// <summary>Resolved. Null outside <c>--freecam</c>/<c>--anim-lab</c>, the two
    /// world-observation modes the shared selection lives in. The viewer's LMB is already the
    /// orbit drag, and flight has no cursor.</summary>
    public string? DebugSelect { get; private set; }
    /// <summary>Resolved. Filtered to the node lab's token grammar
    /// (<see cref="ParseNodeLabSpec"/>), each dropped token a <c>ui</c> warning note, and null
    /// outside <c>--freecam</c>/<c>--anim-lab</c>. The lab reads it as already checked.</summary>
    public string? DebugNodeLab { get; private set; }
    /// <summary>Resolved. Same treatment as <see cref="DebugNodeLab"/>, through
    /// <see cref="ParseDamageScript"/>.</summary>
    public string? DebugDamage { get; private set; }
    /// <summary>Resolved. <c>--debug-ocean=&lt;field&gt;:&lt;value&gt;,...[,open]</c>: the ocean
    /// lab's overrides for this launch, filtered through <see cref="Effects.SeaState.FilterOverrides"/>
    /// and null outside <c>--freecam</c>, the only mode the lab exists in.</summary>
    public string? DebugOcean { get; private set; }
    /// <summary>Resolved. <c>--debug-lighting=zone:&lt;name&gt;,&lt;field&gt;:&lt;value&gt;,...[,plane:,heading:,pitch:,bank:,off,open]</c>:
    /// the lighting lab's twin, filtered through <see cref="Effects.LightingDebug.FilterTokens"/> and null outside
    /// <c>--freecam</c>, the only mode the lab exists in.</summary>
    public string? DebugLighting { get; private set; }

    /// <summary><c>--debug-wake=speed[,turn]</c>: the wave ocean sails its first wake ship on an arc,
    /// at the speed in m/s and turning the degrees a second. A capture then shows a chosen speed and turn.</summary>
    public Godot.Vector2? DebugWake { get; private set; }
    public int DebugJoin { get; private set; }
    /// <summary><c>--debug-pointer=x,y[,down][,right]</c> (the Original presentation only): stand
    /// seat 0's pointer at that authored 800x600 point, its buttons held by the words that follow,
    /// so a plaque's rollover and held states are screenshot-able with nobody at the controls.
    /// Authored rather than window pixels, so a shot lands on the same widget whatever the window.
    /// Null = not asked for.</summary>
    public (float X, float Y, bool Down, bool Right)? DebugPointer { get; private set; }
    /// <summary><c>--debug-marquee=seconds</c>: hold every scrolling menu caption at that phase of
    /// its scroll (<see cref="CSVM.UI.Boards.BoardMarquee"/>), so a shot shows a long caption part
    /// way through. Null = not asked for, and <c>--det</c> then holds the start.</summary>
    public double? DebugMarquee { get; private set; }
    public bool MarkersOverlay { get; private set; }
    public bool WeaponLab { get; private set; }
    public string? WeaponSelect { get; private set; }
    public string? WeaponMount { get; private set; }
    public bool WeaponFire { get; private set; }
    /// <summary><c>--weapon-cycle[=frames]</c>: in a weapon-lab session, step the current bank's
    /// weapon list one entry every N physics frames, the scripted twin of the panel's weapon
    /// stepper, so the arm/ordnance-rebuild path can be walked with nobody at the controls. 0 = off.</summary>
    public int WeaponCycle { get; private set; }
    /// <summary><c>--weapon-click[=x,y]</c>: replay one weapon-lab click at that viewport pixel on
    /// the first physics frame, the scripted twin of click-to-place. Set with no value to click
    /// the viewport centre, which is why the flag and its coordinates are separate fields.</summary>
    public bool WeaponClick { get; private set; }
    /// <summary>Resolved. The pixel <see cref="WeaponClick"/> names, or null for the
    /// viewport centre.</summary>
    public Vector2? WeaponClickAt { get; private set; }
    /// <summary>Resolved. The <c>,aim</c> suffix: aim at the picked point without
    /// re-parking, the scripted twin of shift-click.</summary>
    public bool WeaponClickAimOnly { get; private set; }
    /// <summary><c>--weapon-target=x,y,z</c>: park the lab's aircraft facing that world point.</summary>
    public Vector3? WeaponTarget { get; private set; }
    /// <summary><c>--weapon-surface=&lt;registry name&gt;</c>: park facing the nearest collider
    /// carrying that surface id. Resolved, a name outside the registry is warned about and
    /// dropped.</summary>
    public string? WeaponSurface { get; private set; }
    /// <summary><c>--weapon-standoff=&lt;m&gt;</c>: the lab's parking distance, 0 for the 90 m
    /// default.</summary>
    public float WeaponStandoff { get; private set; }
    /// <summary><c>--weapon-camera=free</c>: the lab starts with the view handed to its free
    /// camera rather than the orbit.</summary>
    public bool WeaponFreeCamera { get; private set; }
    /// <summary><c>--weapon-camera=&lt;N&gt;</c>: hand the view over and back every N physics
    /// frames, the scripted twin of tapping V. 0 = off.</summary>
    public int WeaponCameraToggle { get; private set; }

    // ---- Collision ----------------------------------------------------------------------------

    public bool ForceCollision { get; private set; }
    public bool ShowColliders { get; private set; }
    public bool DebugCollision { get; private set; }
    public bool ShowClassOverlay { get; private set; }
    public bool ShowTileGrid { get; private set; }

    // ---- Map-edge continuation: the fold past the map boundary ---------------------------------

    /// <summary><c>--map-edge-block=N</c>: how many border cells deep the repeated block is.
    /// Null = not given, which resolves to <c>MapEdgeExtender.DefaultBlockCells</c> for the
    /// chapter (2 on C1/C2/C4, 1 elsewhere). It stays nullable, not defaulted here, so "the
    /// user asked for 2" stays apart from "this chapter is 2". A plain int would erase that. <c>MapEdgeExtender</c> clamps it to the chapter's grid, so an
    /// out-of-range value is not an error.</summary>
    public int? MapEdgeBlock { get; private set; }

    /// <summary><c>--map-edge-mode=mirror</c> turns this off. True by default: repetition is
    /// what the original does, A/B'd at the controls. Alternating reflection is kept only as
    /// something to look at.</summary>
    public bool MapEdgeRepeat { get; private set; } = true;

    // ---- Where the data comes from: override VALUES only, null = not given ---------------------

    /// <summary><c>--data-root=</c> verbatim. The precedence against <c>CSVM_DATA_ROOT</c> and the
    /// repo root, and the paths derived from the winner, are resolution.</summary>
    public string? DataRoot { get; private set; }

    /// <summary><c>--synthetic-data</c>: write an invented data tree into the scratch folder and
    /// read it in place of the data root. Off unless given. See
    /// <see cref="Tooling.SyntheticData"/>.</summary>
    public bool SyntheticData { get; private set; }

    /// <summary><c>--copy-game-files=&lt;source&gt;</c> verbatim: copy that source's game files
    /// into the data root (<c>Extraction/GameFileCopy.cs</c>) and quit. Null without the flag.</summary>
    public string? CopyGameFiles { get; private set; }

    // ---- Texture drop-in (applied to statics by the caller, not here) --------------------------

    public IReadOnlyList<string> TexOverrides { get; private set; } = Array.Empty<string>();
    public bool TexCensus { get; private set; }
    public string TexCensusFilter { get; private set; } = "";

    /// <summary><c>--graphics=original|enhanced</c>. Null when not given, which lets the
    /// <c>graphics.mode</c> config key supply the value instead, an explicit flag always beats
    /// the config file, including under <c>--det</c>, so a golden or a deterministic capture can
    /// still ask for the enhanced path on purpose. An unrecognised word is null with a warning
    /// (kept, not treated as given), the same rule <c>--collision=</c> uses for a bad value.</summary>
    public string? GraphicsMode { get; private set; }

    /// <summary>The word each registered setting's flag names (<see cref="Utils.WordSettings.All"/>),
    /// such as <c>--shadow-quality=</c>. Null where not given, and for an unknown word with a warning.
    /// A flag beats the saved option and the config key, including under <c>--det</c>, the same rule
    /// <see cref="GraphicsMode"/> keeps.</summary>
    public Utils.WordValues WordFlags { get; } = new();

    /// <summary><c>--msaa=off|2x|4x|8x</c>, the root viewport's 3D MSAA in place of the project's 4x.
    /// Null when not given, and for an unknown word with a note. Beats the VR profile.</summary>
    public string? Msaa { get; private set; }

    /// <summary><c>--debug-graphics-switch=N[,N...]</c>: the sim frames at which the running session
    /// flips the graphics mode, as the Toggle Graphics Mode action does but unsaved. The scripted
    /// twin of the live switch, so a capture shows a world after a round trip. Empty = none.</summary>
    public IReadOnlyList<long> DebugGraphicsSwitch { get; private set; } = Array.Empty<long>();

    // ---- Everything else ------------------------------------------------------------------------

    public bool Mute { get; private set; }

    /// <summary>Master output gain, linear, 0 (silent) to 1 (unattenuated). Null when
    /// <c>--volume=</c> was not given, which is what lets the <c>audio.volume</c> config key
    /// supply the value instead, an explicit flag always beats the tuning file.
    ///
    /// <para>Unrelated to <see cref="Mute"/>, which skips loading the audio subsystem entirely.
    /// At volume 0 every sound still loads, plays, counts and logs; it is simply inaudible.</para></summary>
    public float? Volume { get; private set; }

    /// <summary><c>--sound-range-scale=</c>: the multiplier on every positional sound's <c>RANGE</c>
    /// radii, read into <see cref="Mech3.SoundFalloff.RangeScale"/>. It is
    /// <see cref="Mech3.SoundFalloff.ShippedRangeScale"/>, the remake-only rule that gives the
    /// world emitters the original's reach, when absent; 1 is the data's own radii. A value that is
    /// not a positive number is ignored with a warning.</summary>
    public float SoundRangeScale { get; private set; } = Mech3.SoundFalloff.ShippedRangeScale;

    /// <summary><c>--cloud-jitter=</c>: a remake-only extra X/Z offset, in metres, on every
    /// lattice-scattered <c>fvol</c> cloud card (<see cref="Effects.FogVolumeClutter"/>). It is
    /// <see cref="Effects.FogVolumeClutter.ShippedJitter"/>, the offset that breaks the decoded
    /// lattice's rows, when absent; 0 is the decoded field untouched. A value that is not a
    /// non-negative number is ignored with a warning.</summary>
    public float CloudJitter { get; private set; } = Effects.FogVolumeClutter.ShippedJitter;

    public bool NoVsync { get; private set; }
    public bool Perf { get; private set; }
    public bool GcTypes { get; private set; }

    /// <summary><c>--debug-finalizers</c>: <c>--run-tests</c> parks the finalizer thread for each
    /// suite and drains it at the suite's end (<c>Testing.FinalizerGate</c>).</summary>
    public bool DebugFinalizers { get; private set; }

    /// <summary><c>--debug-finalizers=run</c>: one gate over the whole <c>--run-tests</c> run,
    /// drained after the last suite, so a wrapper one suite drops stays unfinalized through the
    /// next.</summary>
    public bool DebugFinalizersAcrossRun { get; private set; }

    /// <summary><c>--debug-mem</c>: a <c>Utils.MemoryCensus</c> line after every <c>--run-tests</c>
    /// suite, and once a wall second in any other run.</summary>
    public bool DebugMem { get; private set; }

    public bool NoFocus { get; private set; }

    /// <summary><c>--control=&lt;port&gt;</c>: an agent drives this run over a loopback socket
    /// (<c>Tooling/ControlChannel.cs</c>). Null when absent.</summary>
    public int? ControlPort { get; private set; }

    /// <summary><c>--hd=</c>: the HD texture pack folder, under the data root unless rooted. Empty
    /// reads no pack. Null when absent, which leaves config.json's <c>textures.hd</c>.</summary>
    public string? Hd { get; private set; }

    /// <summary><c>--shader-list=</c>: the shader warm list's file, in place of
    /// <c>user://shader_warm.json</c>. Empty reads and writes none. Null when absent; a
    /// <c>--det</c> run then keeps none, so no golden depends on what earlier loads wore.</summary>
    public string? ShaderList { get; private set; }

    /// <summary><c>--hd-models=</c>: the HD model pack folder, under the data root unless rooted.
    /// Empty reads no pack. Null when absent, which leaves config.json's <c>models.hd</c>.</summary>
    public string? HdModels { get; private set; }

    /// <summary><c>--no-hd-models</c>: read no model pack, whatever <see cref="HdModels"/> or
    /// config.json names.</summary>
    public bool NoHdModels { get; private set; }

    /// <summary><c>--mods=</c>: the mods folder in place of <c>Mods</c>, under the data root unless rooted;
    /// its <c>Planes</c> folder holds the plane mods. Empty reads none. Null when absent.</summary>
    public string? Mods { get; private set; }

    /// <summary><c>--hd-sounds=</c>: the sound pack folder, under the data root unless rooted. Empty
    /// reads no pack. Null when absent, which leaves config.json's <c>sounds.hd</c>.</summary>
    public string? HdSounds { get; private set; }

    /// <summary><c>--mod-folder=</c>: the modding folder of unzbd output this launch reads
    /// (<see cref="ModdingFolder"/>), beating the saved one. Empty names none. Null when absent.</summary>
    public string? ModFolder { get; private set; }

    /// <summary><c>--city-ground=</c>: the folder the city's block floor images and their <c>index.json</c> are read
    /// from instead of the chapter's shipped <c>ground</c> folder. Null when absent.</summary>
    public string? CityGround { get; private set; }

    /// <summary><c>--hitch-inject=</c>: a synthetic stall of known
    /// magnitude, in milliseconds, so every later item in the plan has something deterministic to
    /// verify against instead of an incidental hitch. Null when the flag was absent.</summary>
    public float? HitchInjectMs { get; private set; }
    /// <summary>Whether the stall burns its time allocating and discarding 4 KB buffers (moves the
    /// GC/allocated-bytes columns) rather than spinning the CPU (proves only the timing path), the
    /// <c>alloc:</c> value prefix. Meaningless when <see cref="HitchInjectMs"/> is null.</summary>
    public bool HitchInjectAlloc { get; private set; }
    /// <summary>The <see cref="Utils.HitchMonitor.FrameCount"/>-space frame ordinal the stall fires
    /// on, never the sim frame, since the injector has to work with no session built at all (the
    /// launchscreen, <c>--viewer</c>). Meaningless when <see cref="HitchInjectMs"/> is null.</summary>
    public int HitchInjectFrame { get; private set; } = DefaultHitchInjectFrame;
    /// <summary>The <c>--log=</c> specs in command-line order. <c>--debug-anim</c>'s implied
    /// "anim:debug,sound:debug" is not one of them, that is resolution.</summary>
    public IReadOnlyList<string> LogSpecs { get; private set; } = Array.Empty<string>();

    /// <summary>Parses the user args and resolves them: the returned spec is the finished answer.
    /// Last occurrence of a flag wins, as it does in the loop this mirrors; an unrecognised arg is
    /// ignored silently, also as today.</summary>
    public static SessionSpec Parse(IEnumerable<string> args)
    {
        var argv = args.ToArray();
        var s = new SessionSpec { Args = argv };
        var notes = new List<Note>();
        var deprecated = new List<(string Old, string New)>();
        var logSpecs = new List<string>();
        var texOverrides = new List<string>();

        // Split after the loop, so a bare port falls back to --net-port-base in either order.
        string? netHost = null;
        // The two bot flags, joined after the loop so their order on the line does not matter.
        var botEntries = new List<VsBotEntry>();
        int botCount = 0;

        void Deprecate(string old, string replacement)
        {
            if (!deprecated.Exists(d => d.Old == old))
            {
                deprecated.Add((old, replacement));
            }
        }

        foreach (var arg in argv)
        {
            if (arg.StartsWith("--plane="))
            {
                s.PlaneNames = ParsePlanes(arg["--plane=".Length..]);
                if (s.PlaneNames.Count > 0)
                {
                    s.PlaneName = s.PlaneNames[0];
                }
                s.HasContentArg = true;
            }
            else if (arg == "--viewer") { s._viewerArg = true; s.HasContentArg = true; }
            else if (arg == "--damage") { s._damageLabArg = true; s.HasContentArg = true; }
            else if (arg.StartsWith("--damage="))
            {
                s._damageLabArg = true;
                var rejected = new List<string>();
                s.DamagePreset = ParseDamagePreset(arg["--damage=".Length..], rejected);
                foreach (var bad in rejected)
                {
                    notes.Add(new Note("", $"--damage: cannot parse '{bad}' (want part:fraction)"));
                }
                s.HasContentArg = true;
            }
            else if (arg == "--chapter") { s.ChapterGiven = true; s.HasContentArg = true; }
            else if (arg.StartsWith("--chapter=")) { s.Chapter = arg["--chapter=".Length..]; s.ChapterGiven = true; s.HasContentArg = true; }
            else if (arg.StartsWith("--stage=")) { s.Stage = arg["--stage=".Length..]; s.HasContentArg = true; }
            else if (arg.StartsWith("--node=")) { s.NodeName = arg["--node=".Length..]; s.HasContentArg = true; }
            else if (arg == "--fly") { s._flyArg = true; s.HasContentArg = true; }
            else if (arg == "--stunt") { s._stuntArg = true; s.HasContentArg = true; }
            else if (arg.StartsWith("--course=")) { s._courseArg = arg["--course=".Length..]; s._stuntArg = true; s.HasContentArg = true; }
            else if (arg.StartsWith("--course-edit=")) { s._courseEditArg = arg["--course-edit=".Length..]; s._freecamArg = true; s.HasContentArg = true; }
            else if (arg == "--vs") { s._vsArg = true; s.HasContentArg = true; }
            else if (arg == "--coop") { s.Coop = true; }
            else if (arg.StartsWith("--vs-kills=")) { s.VsKills = int.Parse(arg["--vs-kills=".Length..]); s.VsKillsExplicit = true; }
            else if (arg.StartsWith("--vs-time=")) { s.VsTimeMinutes = int.Parse(arg["--vs-time=".Length..]); s.VsTimeExplicit = true; }
            else if (arg.StartsWith("--vs-lives=")) { s.VsLives = Math.Max(0, int.Parse(arg["--vs-lives=".Length..])); s.VsLivesExplicit = true; }
            else if (arg == "--vs-no-respawn") { s.VsAutoRespawn = false; s.VsAutoRespawnExplicit = true; }
            else if (arg.StartsWith("--vs-bots=")) { botCount = ParseBotCount(arg["--vs-bots=".Length..], notes); }
            else if (arg.StartsWith("--vs-bot=")) { botEntries = ParseBots(arg["--vs-bot=".Length..], notes); }
            else if (arg == "--ctf") { s._ctfArg = true; }
            else if (arg == "--ctf=home") { s._ctfArg = true; s.FlagHomeToCapture = true; }
            else if (arg == "--zvz") { s._zvzArg = true; }
            else if (arg == "--net-host") { netHost = ""; }
            else if (arg.StartsWith("--net-host=")) { netHost = arg["--net-host=".Length..]; }
            else if (arg.StartsWith("--net-join=")) { s.NetJoin = arg["--net-join=".Length..]; }
            else if (arg.StartsWith("--net-shape="))
            {
                string value = arg["--net-shape=".Length..];
                if (Net.ShapedTransport.TryParse(value, out var shape))
                {
                    s.NetShape = shape;
                }
                else
                {
                    s.NetShape = null;
                    notes.Add(new Note("core", $"--net-shape: '{value}' is not latency ms,jitter ms,loss % or a soak cell ({string.Join(", ", Net.ShapedTransport.CellNames)}), the link is not shaped"));
                }
            }
            else if (arg.StartsWith("--master-server="))
            {
                string value = arg["--master-server=".Length..];
                s.MasterServer = MasterAddress.Parse(value) != null ? value : "";
                if (value.Length > 0 && s.MasterServer.Length == 0)
                {
                    notes.Add(new Note("core", $"--master-server: '{value}' is not an http or https address, the master server is off"));
                }
            }
            else if (arg.StartsWith("--net-port-base="))
            {
                string value = arg["--net-port-base=".Length..];
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int netBase) && Net.NetPorts.IsBase(netBase))
                {
                    s.NetPortBase = netBase;
                }
                else
                {
                    notes.Add(new Note("core", $"--net-port-base: '{value}' is not a port base in [{Net.NetPorts.MinBase}, {Net.NetPorts.MaxBase}], the shipped ports stand"));
                }
            }
            else if (arg == "--freecam") { s._freecamArg = true; s.HasContentArg = true; }
            else if (arg == "--anim-lab") { s._animLabArg = true; s.HasContentArg = true; }
            else if (arg.StartsWith("--play-anim=")) { s.PlayAnim = arg["--play-anim=".Length..]; s.HasContentArg = true; }
            else if (arg.StartsWith("--seed=")) { s.Seed = ulong.Parse(arg["--seed=".Length..]); }
            else if (arg == "--debug-anim-ui") { s.DebugAnimUi = true; s.HasContentArg = true; }
            else if (arg == "--debug-anim") { s.DebugAnim = true; }
            else if (arg == "--debug-net") { s.DebugNet = true; }
            else if (arg == "--debug-net-trace") { s.DebugNet = true; s.DebugNetTrace = true; }
            else if (arg == "--no-pads") { s.NoPads = true; }
            else if (arg == "--no-crash-loss") { s.NoCrashLoss = true; }
            else if (arg == "--det") { s._detArg = true; }
            else if (arg == "--no-det") { s.NoDet = true; }
            else if (arg == "--perf") { s.Perf = true; }
            else if (arg == "--gc-types") { s.Perf = true; s.GcTypes = true; }
            else if (arg == "--debug-finalizers") { s.DebugFinalizers = true; }
            else if (arg == "--debug-finalizers=run") { s.DebugFinalizersAcrossRun = true; }
            else if (arg == "--debug-mem") { s.DebugMem = true; }
            else if (arg.StartsWith("--log=")) { logSpecs.Add(arg["--log=".Length..]); }
            else if (arg.StartsWith("--anim-lod=")) { s.AnimLod = int.Parse(arg["--anim-lod=".Length..]); }
            else if (arg.StartsWith("--movie=")) { s.MovieName = arg["--movie=".Length..]; s.HasContentArg = true; }
            else if (arg == "--skip-intro") { s.SkipIntro = true; }
            else if (arg == "--intro") { s.ForceIntro = true; }
            else if (arg == "--menu") { s.ForceMenu = true; }
            else if (arg.StartsWith("--menu=")) { s.ForceMenu = true; s.MenuStartScreen = arg["--menu=".Length..]; }
            else if (arg.StartsWith("--presentation=")) { s.PresentationOverride = arg["--presentation=".Length..]; }
            else if (arg == "--debug-dzpaths") { s.DebugDzPaths = true; }
            else if (arg == "--debug-ainets") { s.DebugAiNets ??= ""; }
            else if (arg.StartsWith("--debug-ainets=")) { s.DebugAiNets = arg["--debug-ainets=".Length..]; }
            else if (arg == "--debug-targets") { s.DebugTargets = true; }
            else if (arg.StartsWith("--debug-join=")) { s.DebugJoin = int.Parse(arg["--debug-join=".Length..]); }
            else if (arg.StartsWith("--debug-pointer=")) { s.DebugPointer = ParseDebugPointer(arg["--debug-pointer=".Length..]); }
            else if (arg.StartsWith("--debug-graphics-switch=")) { s.DebugGraphicsSwitch = ParseFrameList(arg["--debug-graphics-switch=".Length..]); }
            else if (arg.StartsWith("--debug-marquee=")) { s.DebugMarquee = double.TryParse(arg["--debug-marquee=".Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out double phase) ? Math.Max(0d, phase) : null; }
            else if (arg.StartsWith("--paint=")) { s.PaintNames = arg["--paint=".Length..].Split(',', StringSplitOptions.TrimEntries); }
            else if (arg.StartsWith("--paint-color=")) { s.PaintColorOverride = ParsePaintColors(arg["--paint-color=".Length..]); }
            else if (arg.StartsWith("--paint-decal=")) { s.PaintDecalOverride = ParsePaintDecals(arg["--paint-decal=".Length..]); }
            else if (arg.StartsWith("--paint-seed=")) { s.PaintSeed = ulong.Parse(arg["--paint-seed=".Length..]); s.PaintSeedExplicit = true; }
            else if (arg == "--debug-scoreboard") { s.DebugScoreboard = true; }
            else if (arg == "--debug-scores") { s.DebugScores = true; }
            else if (arg == "--debug-race-ghost") { s.DebugRaceGhost = true; }
            else if (arg.StartsWith("--debug-race-end=")) { string role = arg["--debug-race-end=".Length..]; s.DebugRaceEnd = role is "host" or "guest" ? role : null; }
            else if (arg == "--debug-pause") { s.DebugPauseFrame = DefaultDebugPauseFrame; }
            else if (arg.StartsWith("--debug-pause=")) { s.DebugPauseFrame = int.Parse(arg["--debug-pause=".Length..]); }
            else if (arg.StartsWith("--debug-objective=")) { s.DebugObjective = int.Parse(arg["--debug-objective=".Length..]); }
            else if (arg.StartsWith("--debug-wash=")) { s.DebugWash = int.Parse(arg["--debug-wash=".Length..]); }
            else if (arg == "--debug-markers") { s.DebugMarkers = true; }
            else if (arg == "--debug-spectate") { s.DebugSpectate = true; }
            else if (arg == "--debug-spectate=enemies") { s.DebugSpectate = s.DebugSpectateEnemies = true; }
            else if (arg == "--debug-load") { s.DebugLoad ??= ""; }
            else if (arg.StartsWith("--debug-load=")) { s.DebugLoad = arg["--debug-load=".Length..]; }
            else if (arg == "--debug-livery") { s.DebugLivery ??= 0; }
            else if (arg.StartsWith("--debug-livery=")) { s.DebugLivery = int.Parse(arg["--debug-livery=".Length..]); }
            else if (arg == "--debug-mesh") { s.DebugMesh ??= ""; }
            else if (arg.StartsWith("--debug-mesh=")) { s.DebugMesh = arg["--debug-mesh=".Length..]; }
            else if (arg == "--debug-names") { s.DebugNames ??= "meshes"; }
            else if (arg.StartsWith("--debug-names=")) { s.DebugNames = arg["--debug-names=".Length..]; }
            else if (arg == "--debug-fps") { s.DebugFps ??= "compact"; }
            else if (arg == "--debug-shaders") { s.DebugShaders = true; }
            else if (arg.StartsWith("--shader-warmup="))
            {
                string want = arg["--shader-warmup=".Length..];
                if (want is "auto" or "load" or "off")
                {
                    s.ShaderWarmup = want;
                }
                else
                {
                    notes.Add(new Note("world", $"--shader-warmup={want} is not one of auto/load/off, keeping {s.ShaderWarmup}"));
                }
            }
            else if (arg.StartsWith("--debug-fps=")) { s.DebugFps = arg["--debug-fps=".Length..]; }
            else if (arg == "--debug-select") { s.DebugSelect ??= ""; }
            else if (arg.StartsWith("--debug-select=")) { s.DebugSelect = arg["--debug-select=".Length..]; }
            else if (arg == "--debug-nodelab") { s.DebugNodeLab ??= ""; }
            else if (arg.StartsWith("--debug-nodelab=")) { s.DebugNodeLab = arg["--debug-nodelab=".Length..]; }
            else if (arg == "--collision") { s.ForceCollision = true; }
            else if (arg.StartsWith("--collision="))
            {
                s.ForceCollision = true;
                string want = arg["--collision=".Length..];
                s.ShowColliders = want == "show";
                if (!s.ShowColliders && want.Length > 0)
                {
                    notes.Add(new Note("world", $"--collision='{want}' is not a value it takes (only '=show', which opens the C overlay), building collision anyway"));
                }
            }
            else if (arg == "--debug-colliders") { s.ShowColliders = true; }
            else if (arg == "--debug-classoverlay") { s.ShowClassOverlay = true; }
            else if (arg == "--debug-tilegrid") { s.ShowTileGrid = true; }
            else if (arg == "--debug-clutterflag") { s.DebugClutterFlag = true; }
            else if (arg.StartsWith("--hide-alpha="))
            {
                foreach (var want in arg["--hide-alpha=".Length..]
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var one = want.ToLowerInvariant() switch
                    {
                        "blend-surfaces" => Mech3.SceneBuilder.TransparencyClass.BlendSurface,
                        "scissor-surfaces" => Mech3.SceneBuilder.TransparencyClass.ScissorSurface,
                        "blend-cards" => Mech3.SceneBuilder.TransparencyClass.BlendCard,
                        "scissor-cards" => Mech3.SceneBuilder.TransparencyClass.ScissorCard,
                        _ => Mech3.SceneBuilder.TransparencyClass.None,
                    };
                    if (one == Mech3.SceneBuilder.TransparencyClass.None)
                    {
                        notes.Add(new Note("world", $"--hide-alpha='{want}' is not a class it takes "
                            + "(blend-surfaces, scissor-surfaces, blend-cards, scissor-cards), ignoring it"));
                    }
                    s.HiddenAlpha |= one;
                }
            }
            else if (arg.StartsWith("--clutter-templates="))
            {
                var names = arg["--clutter-templates=".Length..]
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (names.Length == 0)
                {
                    notes.Add(new Note("world", "--clutter-templates= names no templates, keeping the chapter's own list"));
                }
                else
                {
                    s.ClutterTemplates = names;
                }
            }
            else if (arg.StartsWith("--map-edge-block="))
            {
                string want = arg["--map-edge-block=".Length..];
                if (int.TryParse(want, out int block) && block >= 1)
                {
                    s.MapEdgeBlock = block;
                }
                else
                {
                    notes.Add(new Note("world", $"--map-edge-block='{want}' is not a cell count >= 1, keeping the chapter's measured default"));
                }
            }
            else if (arg.StartsWith("--map-edge-mode="))
            {
                string want = arg["--map-edge-mode=".Length..];
                s.MapEdgeRepeat = want != "mirror";
                if (s.MapEdgeRepeat && want != "repeat")
                {
                    notes.Add(new Note("world", $"--map-edge-mode='{want}' is not a mode it takes (mirror|repeat), keeping 'repeat', the behaviour the original was A/B'd against"));
                }
            }
            else if (arg == "--debug-damage") { s.DebugDamage ??= ""; }
            else if (arg.StartsWith("--debug-damage=")) { s.DebugDamage = arg["--debug-damage=".Length..]; }
            else if (arg == "--debug-ocean") { s.DebugOcean ??= ""; }
            else if (arg.StartsWith("--debug-ocean=")) { s.DebugOcean = arg["--debug-ocean=".Length..]; }
            else if (arg == "--debug-lighting") { s.DebugLighting ??= ""; }
            else if (arg.StartsWith("--debug-lighting=")) { s.DebugLighting = arg["--debug-lighting=".Length..]; }
            else if (arg.StartsWith("--debug-wake=")) { s.DebugWake = ParseDebugWake(arg["--debug-wake=".Length..]); }
            else if (arg == "--markers") { s.MarkersOverlay = true; s.HasContentArg = true; }
            else if (arg == "--dump-markers") { s.DumpMarkers = true; }
            else if (arg.StartsWith("--dump-markers=")) { s.DumpMarkers = true; s.DumpMarkersPlane = arg["--dump-markers=".Length..]; }
            else if (arg == "--dump-weapons") { s.DumpWeapons = true; }
            else if (arg.StartsWith("--dump-weapons=")) { s.DumpWeapons = true; s.DumpWeaponsFilter = arg["--dump-weapons=".Length..]; }
            else if (arg == "--dump-loadout") { s.DumpLoadout = true; }
            else if (arg.StartsWith("--dump-loadout=")) { s.DumpLoadout = true; s.DumpLoadoutFilter = arg["--dump-loadout=".Length..]; }
            else if (arg == "--dump-flight") { s.DumpFlight = true; }
            else if (arg.StartsWith("--dump-flight=")) { s.DumpFlight = true; s.DumpFlightPlane = arg["--dump-flight=".Length..]; }
            else if (arg == "--dump-config") { s.DumpConfig = true; }
            else if (arg == "--damage-test") { s.DamageTest = true; s.HasContentArg = true; }
            else if (arg.StartsWith("--damage-test=")) { s.DamageTest = true; s.DamageTestFilter = arg["--damage-test=".Length..]; s.HasContentArg = true; }
            else if (arg.StartsWith("--damage-hd=")) { s.DamageHd = Flt(arg["--damage-hd=".Length..]); }
            else if (arg == "--effects-test") { s.EffectsTest = true; s.HasContentArg = true; }
            else if (arg.StartsWith("--destroy=")) { s.DestroyName = arg["--destroy=".Length..]; }
            else if (arg == "--crash") { s.CrashFrame = DefaultCrashFrame; }
            else if (arg.StartsWith("--crash=")) { s.CrashFrame = int.Parse(arg["--crash=".Length..]); }
            else if (arg.StartsWith("--loadout=")) { s.LoadoutOverride = arg["--loadout=".Length..]; }
            else if (arg == "--infinite-ammo")
            {
                s.InfiniteAmmo = true;
                if (s.AmmoCap != null)
                {
                    notes.Add(new Note("weapons", "--infinite-ammo overrides the earlier --ammo=; using infinite ammo"));
                    s.AmmoCap = null;
                }
            }
            else if (arg.StartsWith("--ammo="))
            {
                s.AmmoCap = int.Parse(arg["--ammo=".Length..]);
                if (s.InfiniteAmmo)
                {
                    notes.Add(new Note("weapons", "--ammo= overrides the earlier --infinite-ammo; using the capped load"));
                    s.InfiniteAmmo = false;
                }
            }
            else if (arg == "--incoming") { s.IncomingPass = IncomingFire.DefaultPass; }
            else if (arg.StartsWith("--incoming="))
            {
                var parts = arg["--incoming=".Length..].Split(',');
                s.IncomingPass = parts[0].Length > 0 ? Flt(parts[0]) : IncomingFire.DefaultPass;
                if (parts.Length > 1 && parts[1].Length > 0)
                    s.IncomingWeapon = parts[1];
            }
            else if (arg.StartsWith("--ai="))
            {
                var entries = new List<AiPlaneEntry>();
                foreach (var token in arg["--ai=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    var segments = token.Split(':');
                    string plane = segments[0];
                    string? net = null;
                    int? accent = null;
                    string? def = null;
                    int? team = null;
                    int count = 1;
                    Vector3? pos = null;
                    for (int si = 1; si < segments.Length; si++)
                    {
                        if (segments[si].StartsWith("accent="))
                            accent = int.Parse(segments[si]["accent=".Length..]);
                        else if (segments[si].StartsWith("def="))
                            def = segments[si]["def=".Length..];
                        else if (segments[si].StartsWith("team="))
                            team = int.Parse(segments[si]["team=".Length..]);
                        else if (segments[si].StartsWith("n="))
                            count = Math.Max(1, int.Parse(segments[si]["n=".Length..]));
                        else if (segments[si].StartsWith("pos="))
                            pos = ParseVec3Slashed(segments[si]["pos=".Length..]);
                        else if (segments[si].Length > 0 && net == null)
                            net = segments[si];
                    }
                    if (plane.Length > 0)
                        entries.Add(new AiPlaneEntry(plane, net, accent, def, team, count, pos));
                }
                if (entries.Count > 0)
                    s.AiPlanes = entries;
            }
            else if (arg.StartsWith("--ai-damage=")) { s.AiHullDamage = Math.Clamp(Flt(arg["--ai-damage=".Length..]), 0f, 1f); }
            else if (arg == "--canopy-holes") { s.CanopyHoles = 1; }
            else if (arg.StartsWith("--canopy-holes="))
            {
                s.CanopyHoles = Math.Clamp(int.Parse(arg["--canopy-holes=".Length..]),
                    1, Flight.Hud.CanopyHoleCue.HoleCount);
            }
            // An unknown word keeps the default rather than picking a policy, the same rule
            // --difficulty= follows. A misspelling must not quietly change what the AI fights.
            else if (arg.StartsWith("--ai-targeting="))
            {
                string mode = arg["--ai-targeting=".Length..];
                if (mode is "decoded" or "aircraft-first")
                    s.AircraftFirstTargeting = mode == "aircraft-first";
                else
                    s.Print($"--ai-targeting='{mode}' is not decoded or aircraft-first; ignoring it");
            }
            else if (arg == "--ai-attack") { s.AiAttackSkill = 5; }
            else if (arg.StartsWith("--ai-attack="))
            {
                s.AiAttackSkill = Math.Clamp(int.Parse(arg["--ai-attack=".Length..]), 1, 9);
                s.AiAttackSkillExplicit = true;
            }
            // An unparseable tier keeps the default rather than picking one: silently flying
            // Hardest because a name was misspelled is a balance change nobody asked for.
            else if (arg.StartsWith("--difficulty="))
            {
                if (Flight.Hangar.Difficulty.Parse(arg["--difficulty=".Length..]) is { } tier)
                {
                    s.Difficulty = tier;
                    s.DifficultyExplicit = true;
                }
            }
            else if (arg == "--no-assist") { s.NoAssist = true; }
            else if (arg == "--craters") { s.Craters = true; }
            else if (arg == "--hud-text") { s.HudText = true; }
            else if (arg == "--generators") { s.Generators = true; }
            else if (arg.StartsWith("--generators=")) { s.Generators = true; s.GeneratorsPlane = arg["--generators=".Length..]; }
            else if (arg == "--zeppelins") { s.Zeppelins = true; }
            else if (arg.StartsWith("--zep="))
            {
                var zepSegments = arg["--zep=".Length..].Split(':');
                var zepWhere = zepSegments[0].Split('/');
                if (zepWhere.Length != 2 || zepWhere[0].Length == 0 || zepWhere[1].Length == 0
                    || zepSegments.Length < 2 || zepSegments[1].Length == 0)
                {
                    s.Print($"--zep='{arg["--zep=".Length..]}' is not <chapter>/<mission>:<record>; ignoring it");
                }
                else
                {
                    int? zepTeam = null;
                    Vector3? zepPos = null;
                    string? zepNet = null;
                    for (int si = 2; si < zepSegments.Length; si++)
                    {
                        if (zepSegments[si].StartsWith("team="))
                            zepTeam = int.Parse(zepSegments[si]["team=".Length..]);
                        else if (zepSegments[si].StartsWith("pos="))
                            zepPos = ParseVec3Slashed(zepSegments[si]["pos=".Length..]);
                        else if (zepSegments[si].StartsWith("net="))
                            zepNet = zepSegments[si]["net=".Length..];
                    }
                    s.Zep = new ZepStageSpec(zepWhere[0], zepWhere[1], zepSegments[1], zepTeam, zepPos, zepNet);
                    s.HasContentArg = true;
                }
            }
            else if (arg == "--wake-turrets") { s.WakeTurrets = true; }
            else if (arg == "--wake-generators") { s.WakeGenerators = true; }
            else if (arg == "--fire") { s.AutoFire = true; }
            else if (arg == "--headlight") { s.HeadlightOn = true; }
            else if (arg == "--leading-assist") { s.LeadingAimAssist = s.LeadingAimAssistExplicit = true; }
            else if (arg == "--lead-marker") { s.LeadMarker = s.LeadMarkerExplicit = true; }
            else if (arg == "--throttle-plate") { s.ThrottlePlate = s.ThrottlePlateExplicit = true; }
            else if (arg == "--fire-rockets") { s.AutoFireRockets = true; }
            else if (arg.StartsWith("--gun-select=")) { s.GunSelect = int.Parse(arg["--gun-select=".Length..]); }
            else if (arg.StartsWith("--target=")) { s.TargetSelect = arg["--target=".Length..].Trim(); }
            else if (arg.StartsWith("--rocket=")) { s.RocketOverride = arg["--rocket=".Length..]; }
            else if (arg == "--hud-font-test") { s.HudFontTest = true; }
            else if (arg.StartsWith("--hud-font-test=")) { s.HudFontTest = true; s.HudFontTestText = arg["--hud-font-test=".Length..]; }
            else if (arg == "--weapon-lab") { s.WeaponLab = true; s.HasContentArg = true; }
            else if (arg.StartsWith("--weapon-lab=")) { s.WeaponLab = true; s.WeaponSelect = arg["--weapon-lab=".Length..]; s.HasContentArg = true; }
            else if (arg.StartsWith("--weapon-mount=")) { s.WeaponMount = arg["--weapon-mount=".Length..]; s.HasContentArg = true; }
            else if (arg == "--weapon-fire") { s.WeaponFire = true; s.HasContentArg = true; }
            else if (arg.StartsWith("--weapon-target=")) { s.WeaponTarget = ParseVec3(arg["--weapon-target=".Length..]); s.HasContentArg = true; }
            else if (arg.StartsWith("--weapon-surface=")) { s.WeaponSurface = arg["--weapon-surface=".Length..]; s.HasContentArg = true; }
            else if (arg.StartsWith("--weapon-standoff=")) { s.WeaponStandoff = Flt(arg["--weapon-standoff=".Length..]); s.HasContentArg = true; }
            else if (arg.StartsWith("--weapon-camera="))
            {
                // free | orbit (the default) | a frame count that toggles between the two.
                string want = arg["--weapon-camera=".Length..];
                s.HasContentArg = true;
                if (string.Equals(want, "free", StringComparison.OrdinalIgnoreCase))
                {
                    s.WeaponFreeCamera = true;
                }
                else if (int.TryParse(want, NumberStyles.Integer, CultureInfo.InvariantCulture, out int every) && every > 0)
                {
                    s.WeaponCameraToggle = every;
                }
                else if (!string.Equals(want, "orbit", StringComparison.OrdinalIgnoreCase))
                {
                    notes.Add(new Note("ui", $"--weapon-camera={want} is not free/orbit/<frames>, keeping the orbit camera"));
                }
            }
            else if (arg == "--weapon-click") { s.WeaponClick = true; s.HasContentArg = true; }
            else if (arg.StartsWith("--weapon-click="))
            {
                s.WeaponClick = true;
                s.HasContentArg = true;
                string want = arg["--weapon-click=".Length..];
                var parts = want.Split(',', StringSplitOptions.TrimEntries);
                // A trailing "aim" is the scripted shift-click: aim without re-parking.
                if (parts.Length == 3 && string.Equals(parts[2], "aim", StringComparison.OrdinalIgnoreCase))
                {
                    s.WeaponClickAimOnly = true;
                    parts = new[] { parts[0], parts[1] };
                }
                if (parts.Length == 2
                    && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float cx)
                    && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float cy))
                {
                    s.WeaponClickAt = new Vector2(cx, cy);
                }
                else if (!string.Equals(want, "aim", StringComparison.OrdinalIgnoreCase))
                {
                    notes.Add(new Note("ui", $"--weapon-click={want} is not x,y[,aim], clicking the viewport centre instead"));
                }
                else
                {
                    s.WeaponClickAimOnly = true;
                }
            }
            else if (arg == "--weapon-cycle") { s.WeaponCycle = 30; s.HasContentArg = true; }
            else if (arg.StartsWith("--weapon-cycle=")) { s.WeaponCycle = Math.Max(1, int.Parse(arg["--weapon-cycle=".Length..])); s.HasContentArg = true; }
            else if (arg == "--weapon-test") { s.WeaponTest = true; s.HasContentArg = true; }
            else if (arg == "--run-tests") { s.RunTests = true; }
            else if (arg.StartsWith("--run-tests=")) { s.RunTests = true; s.RunTestsFilter = arg["--run-tests=".Length..]; }
            else if (arg.StartsWith("--mission=")) { s.Mission = arg["--mission=".Length..]; }
            else if (arg.StartsWith("--scenario=")) { s.Scenario = arg["--scenario=".Length..]; s.ScenarioExplicit = true; }
            else if (arg.StartsWith("--ia=")) { s.IaPath = arg["--ia=".Length..]; }
            else if (arg.StartsWith("--career-seed="))
            {
                string val = arg["--career-seed=".Length..];
                if (ulong.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong careerSeed))
                {
                    s.CareerSeed = careerSeed;
                    s.HasContentArg = true;
                }
                else
                {
                    notes.Add(new Note("core", $"--career-seed={val} is not a whole number, ignoring it"));
                }
            }
            else if (arg.StartsWith("--career-wingman-skill="))
            {
                string val = arg["--career-wingman-skill=".Length..];
                if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int skill) && skill is >= 0 and <= 9)
                {
                    s.CareerWingmanSkill = skill;
                }
                else
                {
                    notes.Add(new Note("core", $"--career-wingman-skill={val} is not a rating from 0 to 9, ignoring it"));
                }
            }
            else if (arg == "--debug-order-pad") { s.DebugOrderPad = true; }
            else if (arg.StartsWith("--campaign="))
            {
                string val = arg["--campaign=".Length..];
                int lastColon = val.LastIndexOf(':');
                if (lastColon > 0
                    && int.TryParse(val[(lastColon + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int seq))
                {
                    s.CampaignProfile = val[..lastColon];
                    s.CampaignMissionSeq = seq;
                }
                else
                {
                    s.CampaignProfile = val;
                    notes.Add(new Note("core", $"--campaign={val} has no ':<seq>' mission index, profile only, no mission chosen"));
                }
                s.HasContentArg = true;
            }
            else if (arg.StartsWith("--profiles=")) { s.ProfilesDir = arg["--profiles=".Length..]; }
            else if (arg.StartsWith("--scores=")) { s.ScoresPath = arg["--scores=".Length..]; }
            else if (arg.StartsWith("--spawn=")) { s.SpawnIndex = int.Parse(arg["--spawn=".Length..]); }
            else if (arg.StartsWith("--spawn-at=")) { s.SpawnAt = ParseVec3(arg["--spawn-at=".Length..]); Deprecate("--spawn-at", "--pos"); }
            else if (arg.StartsWith("--spawn-dir=")) { s.SpawnDir = ParseVec3(arg["--spawn-dir=".Length..]); Deprecate("--spawn-dir", "--direction"); }
            else if (arg.StartsWith("--sky-zone=")) { s.SkyZone = arg["--sky-zone=".Length..]; s.SkyZoneExplicit = true; }
            else if (arg.StartsWith("--data-root=")) { s.DataRoot = arg["--data-root=".Length..]; }
            else if (arg == "--synthetic-data") { s.SyntheticData = true; }
            else if (arg.StartsWith("--copy-game-files=")) { s.CopyGameFiles = arg["--copy-game-files=".Length..]; }
            else if (arg == "--no-fog") { s.NoFog = true; }
            else if (arg == "--no-cockpit-pass") { s.CockpitPass = false; }
            else if (arg == "--no-clutter") { s.NoClutter = true; }
            else if (arg is "--canopy-clumps=on" or "--canopy-clumps=off") { s.CanopyClumps = arg.EndsWith("on", StringComparison.Ordinal); }
            else if (arg == "--no-zone-cull") { s.NoZoneCull = true; }
            else if (arg == "--no-flare") { s.NoFlare = true; }
            else if (arg == "--screen-flare") { s.ScreenFlare = true; }
            else if (arg == "--no-ssao") { s.SkippedPasses |= EnhancedPasses.Ssao; }
            else if (arg == "--no-ssr") { s.SkippedPasses |= EnhancedPasses.Ssr; }
            else if (arg == "--no-glow") { s.SkippedPasses |= EnhancedPasses.Glow; }
            else if (arg == "--no-soft-shadows") { s.SkippedPasses |= EnhancedPasses.SoftShadows; }
            else if (arg == "--no-ocean") { s.SkippedPasses |= EnhancedPasses.Ocean; }
            else if (arg.StartsWith("--dump-ocean-mask=")) { s.OceanMaskPath = arg["--dump-ocean-mask=".Length..]; }
            else if (arg.StartsWith("--coast-spray=")) { s.CoastSpray = arg["--coast-spray=".Length..]; }
            else if (arg is "--terrain-shadows=on" or "--terrain-shadows=off") { s.TerrainShadows = arg.EndsWith("on", StringComparison.Ordinal); }
            else if (arg is "--vegetation-shadows=on" or "--vegetation-shadows=off") { s.VegetationShadows = arg.EndsWith("on", StringComparison.Ordinal); }
            else if (arg.StartsWith("--dump-terrain-shadow=")) { s.TerrainShadowPath = arg["--dump-terrain-shadow=".Length..]; }
            else if (arg.StartsWith("--terrain-shadow-cell=")) { s.TerrainShadowCell = float.TryParse(arg["--terrain-shadow-cell=".Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out float cell) ? Math.Clamp(cell, 2f, 64f) : s.TerrainShadowCell; }
            else if (arg.StartsWith("--mips=")) { s.SetMips(arg["--mips=".Length..]); }
            else if (arg.StartsWith("--graphics="))
            {
                string want = arg["--graphics=".Length..];
                if (Utils.GraphicsMode.TryParse(want, out _))
                {
                    s.GraphicsMode = want;
                }
                else
                {
                    notes.Add(new Note("world", $"--graphics={want} is not original/enhanced, keeping the config key's value"));
                }
            }
            else if (TryWordFlag(arg, notes, out var wordSetting, out string? flagWord))
            {
                s.WordFlags[wordSetting] = flagWord ?? s.WordFlags[wordSetting];
            }
            else if (arg == "--dump") { s.DumpPath = ""; }
            else if (arg.StartsWith("--dump=")) { s.DumpPath = arg["--dump=".Length..]; }
            else if (arg == "--dump-mips") { s.DumpMips = true; }
            else if (arg.StartsWith("--dump-mips=")) { s.DumpMips = true; s.DumpMipsFilter = arg["--dump-mips=".Length..]; }
            else if (arg == "--dump-ai") { s.DumpAi = true; }
            else if (arg.StartsWith("--dump-ai=")) { s.DumpAi = true; s.DumpAiChapter = arg["--dump-ai=".Length..]; }
            else if (arg == "--dump-moonlit") { s.DumpMoonlit = true; }
            else if (arg.StartsWith("--dump-generated-map=")) { s.DumpGeneratedMap = arg["--dump-generated-map=".Length..]; }
            else if (arg == "--dump-sticks") { s.DumpSticks = true; }
            else if (arg.StartsWith("--dump-sticks="))
            {
                string want = arg["--dump-sticks=".Length..];
                s.DumpSticks = true;
                if (int.TryParse(want, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seconds) && seconds >= 1)
                {
                    s.DumpSticksWatch = Math.Min(seconds, 120);
                }
                else
                {
                    notes.Add(new Note("core", $"--dump-sticks={want} is not a number of seconds, dumping without the watch"));
                }
            }
            else if (arg == "--dump-tilegrid") { s.DumpTileGrid = true; s.HasContentArg = true; }
            else if (arg.StartsWith("--dump-tilegrid=")) { s.DumpTileGrid = true; s.DumpTileGridPath = arg["--dump-tilegrid=".Length..]; s.HasContentArg = true; }
            else if (arg.StartsWith("--tex-override=")) { texOverrides.Add(arg["--tex-override=".Length..]); }
            else if (arg == "--tex-census") { s.TexCensus = true; }
            else if (arg.StartsWith("--tex-census=")) { s.TexCensus = true; s.TexCensusFilter = arg["--tex-census=".Length..]; }
            else if (arg == "--no-focus") { s.NoFocus = true; }
            else if (arg.StartsWith("--control=")) { s.ControlPort = int.Parse(arg["--control=".Length..], CultureInfo.InvariantCulture); }
            else if (arg == "--no-vsync") { s.NoVsync = true; }
            else if (arg.StartsWith("--hd=")) { s.Hd = arg["--hd=".Length..]; }
            else if (arg.StartsWith("--shader-list=")) { s.ShaderList = arg["--shader-list=".Length..]; }
            else if (arg.StartsWith("--hd-models=")) { s.HdModels = arg["--hd-models=".Length..]; }
            else if (arg == "--no-hd-models") { s.NoHdModels = true; }
            else if (arg.StartsWith("--mods=")) { s.Mods = arg["--mods=".Length..]; }
            else if (arg.StartsWith("--hd-sounds=")) { s.HdSounds = arg["--hd-sounds=".Length..]; }
            else if (arg.StartsWith("--mod-folder=")) { s.ModFolder = arg["--mod-folder=".Length..]; }
            else if (arg.StartsWith("--city-ground=")) { s.CityGround = arg["--city-ground=".Length..]; }
            else if (arg.StartsWith("--hitch-inject="))
            {
                (s.HitchInjectMs, s.HitchInjectAlloc, s.HitchInjectFrame) =
                    ParseHitchInject(arg["--hitch-inject=".Length..]);
            }
            else if (arg == "--mute") { s.Mute = true; }
            else if (arg.StartsWith("--volume="))
            {
                // TryParse rather than Flt: a typo in a volume must not take the launch down with a
                // FormatException, and the run is still perfectly usable at the default gain.
                string want = arg["--volume=".Length..];
                if (!float.TryParse(want, NumberStyles.Float, CultureInfo.InvariantCulture, out float volume))
                {
                    notes.Add(new Note("core", $"--volume={want} is not a number (0-1), leaving the volume alone"));
                }
                else if (volume is < 0f or > 1f)
                {
                    s.Volume = Math.Clamp(volume, 0f, 1f);
                    notes.Add(new Note("core", $"--volume={want} is outside 0-1, using {s.Volume}"));
                }
                else
                {
                    s.Volume = volume;
                }
            }
            else if (arg.StartsWith("--sound-range-scale="))
            {
                string want = arg["--sound-range-scale=".Length..];
                if (float.TryParse(want, NumberStyles.Float, CultureInfo.InvariantCulture, out float scale)
                    && float.IsFinite(scale) && scale > 0f)
                {
                    s.SoundRangeScale = scale;
                }
                else
                {
                    notes.Add(new Note("core", $"--sound-range-scale={want} is not a positive number, leaving the shipped factor in place"));
                }
            }
            else if (arg.StartsWith("--cloud-jitter="))
            {
                string want = arg["--cloud-jitter=".Length..];
                if (float.TryParse(want, NumberStyles.Float, CultureInfo.InvariantCulture, out float metres)
                    && float.IsFinite(metres) && metres >= 0f)
                {
                    s.CloudJitter = metres;
                }
                else
                {
                    notes.Add(new Note("core", $"--cloud-jitter={want} is not a non-negative number of metres, leaving the shipped offset in place"));
                }
            }
            else if (arg == "--debug-collision") { s.DebugCollision = true; }
            else if (arg.StartsWith("--players=")) { s.Players = int.Parse(arg["--players=".Length..]); s.PlayersExplicit = true; }
            else if (arg.StartsWith("--hold=")) { s.HoldSets = ParseHold(arg["--hold=".Length..]); }
            else if (arg.StartsWith("--lever=")) { s.LeverSteps = ParseLever(arg["--lever=".Length..]); }
            else if (arg.StartsWith("--frames=")) { s.ScreenshotFrames = int.Parse(arg["--frames=".Length..]); }
            else if (arg.StartsWith("--shots=")) { s.ScreenshotShots = Math.Max(1, int.Parse(arg["--shots=".Length..])); }
            else if (arg.StartsWith("--jitter=")) { s.JitterDeg = Flt(arg["--jitter=".Length..]); }
            else if (arg.StartsWith("--screenshot=")) { s.ScreenshotPath = arg["--screenshot=".Length..]; s.HasContentArg = true; }
            else if (arg.StartsWith("--export-gltf=")) { s.ExportGltfPath = arg["--export-gltf=".Length..]; s.HasContentArg = true; }
            else if (arg.StartsWith("--yaw=")) { s.Yaw = Flt(arg["--yaw=".Length..]); }
            else if (arg.StartsWith("--pitch=")) { s.Pitch = Flt(arg["--pitch=".Length..]); }
            else if (arg.StartsWith("--fov=")) { s.Fov = Flt(arg["--fov=".Length..]); }
            else if (arg.StartsWith("--pos=")) { s.Pos = ParseVec3(arg["--pos=".Length..]); }
            else if (arg.StartsWith("--direction=")) { s.Direction = ParseVec3(arg["--direction=".Length..]); }
            else if (arg.StartsWith("--campos=")) { s.CamPos = ParseVec3(arg["--campos=".Length..]); Deprecate("--campos", "--pos"); }
            else if (arg.StartsWith("--lookat=")) { s.LookAt = ParseVec3(arg["--lookat=".Length..]); }
            else if (arg.StartsWith("--view="))
            {
                string want = arg["--view=".Length..];
                // The selected modes are checked first: they are names, so they cannot collide
                // with a digit or with 'back', and a numpad digit means the other concept.
                if (Flight.Camera.PilotView.Parse(want) is { } mode)
                {
                    s.ViewMode = mode;
                    s.ViewModeExplicit = true;
                }
                else
                {
                    s.View = ParseView(want);
                    if (s.View == 0)
                    {
                        notes.Add(new Note("core", $"--view={want} is not a numpad view (1-4, 6-9), 'back', 'flyby', or a view mode (chase/cockpit/nose), using the chase camera"));
                    }
                }
            }
            else if (arg.StartsWith("--look="))
            {
                string want = arg["--look=".Length..];
                if (ParseLook(want) is { } look)
                {
                    s.PinnedLook = look;
                }
                else
                {
                    notes.Add(new Note("core", $"--look={want} is not an x,y pair, leaving the look stick centred"));
                }
            }
            else if (arg == "--xr-tune")
            {
                s.XrTune = true;
            }
            else if (arg == "--sound-lab")
            {
                s.SoundLab = true;
            }
            else if (arg.StartsWith("--xr-chase="))
            {
                string want = arg["--xr-chase=".Length..];
                if (Enum.TryParse(want, ignoreCase: true, out Flight.Camera.XrChase chase)
                    && Enum.IsDefined(chase) && !int.TryParse(want, out _))
                {
                    s.XrChase = chase;
                }
                else
                {
                    notes.Add(new Note("core", $"--xr-chase={want} is not rigid or level, ignoring it"));
                }
            }
            else if (TryWordFlag(arg, VrRenderScaleSetting.Lookup, notes, out string? renderScaleWord))
            {
                s.XrRenderScale = renderScaleWord ?? s.XrRenderScale;
            }
            else if (TryWordFlag(arg, VrVignetteSetting.Lookup, notes, out string? vignetteWord))
            {
                s.XrVignette = vignetteWord ?? s.XrVignette;
            }
            else if (TryWordFlag(arg, VrQuality.Lookup, notes, out string? xrQualityWord))
            {
                s.XrQuality = xrQualityWord ?? s.XrQuality;
            }
            else if (TryWordFlag(arg, VrQuality.FoveationLookup, notes, out string? foveationWord))
            {
                s.XrFoveation = foveationWord ?? s.XrFoveation;
            }
            else if (TryWordFlag(arg, VrQuality.MsaaLookup, notes, out string? msaaWord))
            {
                s.Msaa = msaaWord ?? s.Msaa;
            }
            else if (arg == "--xr-sim") { s.XrSim = XrSimSpec.Default; }
            else if (arg.StartsWith("--xr-sim="))
            {
                var problems = new List<string>();
                s.XrSim = XrSimSpec.Parse(arg["--xr-sim=".Length..], problems);
                foreach (string problem in problems)
                {
                    notes.Add(new Note("core", problem));
                }
            }
        }

        if (s.SyntheticData && s.PlaneNames.Count == 0)
        {
            s.PlaneName = Tooling.SyntheticPlane.Plane;
        }

        if (netHost != null)
        {
            var h = ParseHost(netHost, s.NetPortBase ?? UI.Menu.NetPlayFeature.DefaultPort);
            s.NetHostBind = h.Bind;
            s.NetHostPort = h.Port;
        }

        if (s.NetShape != null && netHost == null && s.NetJoin == null)
        {
            notes.Add(new Note("core", "--net-shape does nothing without --net-join or --net-host, ignoring it"));
        }

        s.VsBots = BotField(botEntries, botCount);
        s._notes = notes;
        s.Deprecated = deprecated;
        s.LogSpecs = logSpecs;
        s.TexOverrides = texOverrides;
        s.Resolve();
        return s;
    }

    /// <summary>The callsign the <paramref name="ordinal"/>th bot of a command line takes, counted
    /// from 1, when it names none and the pilot-name pool is empty or spent.</summary>
    public static string BotCallsign(int ordinal) =>
        "Bot " + ordinal.ToString(CultureInfo.InvariantCulture);

    /// <summary>Splits a <see cref="NetJoin"/> value into the address and the port to join. A
    /// value naming no port takes <paramref name="defaultPort"/>, the launcher's
    /// <see cref="Net.NetPorts.Game"/>. An IPv6 address is written in brackets, which is what
    /// tells its colons from the port's.</summary>
    public static Net.NetEndpoint ParseJoin(string value, int defaultPort = UI.Menu.NetPlayFeature.DefaultPort) =>
        Net.NetEndpoint.Parse(value, defaultPort);

    /// <summary>Splits a <see cref="NetHostPort"/> value: a bare port binds every interface, and
    /// an <c>address:port</c> binds that one address, by the same rules as
    /// <see cref="ParseJoin"/>. A value naming no usable port takes <paramref name="defaultPort"/>.
    /// </summary>
    public static (string Bind, int Port) ParseHost(string value, int defaultPort = UI.Menu.NetPlayFeature.DefaultPort)
    {
        string text = value ?? "";
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bare))
        {
            return ("*", bare is > 0 and < 65536 ? bare : defaultPort);
        }

        var (address, port) = ParseJoin(text, defaultPort);
        return (address.Length == 0 ? "*" : address, port);
    }

    /// <summary>The spec for a launchscreen launch, one plane per player, derived from the pristine command line <paramref name="cli"/>,
    /// never the last session's spec. ⚠ Does not re-resolve: every menu-settable field must be written here, or the pristine
    /// base drops it. An <paramref name="iaDef"/> decides <see cref="Scenario"/> and <see cref="Stunt"/> instead, and a <paramref name="course"/> is settled as <c>--course=</c> is; <paramref name="fromLobby"/> marks a network lobby's, which no network refusal meets. The vs arguments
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
            // The command line's own --course never rides a menu launch.
            _courseArg = course == null ? null : $"{chapter}/{course}",
            Course = null,
            CourseRefusal = null,
            VsBots = (deathmatch || stunt) && bots != null ? bots.ToArray() : Array.Empty<VsBotEntry>(),
            MissionType = type,
            FlagHomeToCapture = ctf && flagHomeToCapture,
            Mission = type switch
            {
                DogfightMissionType.CaptureTheFlag => CtfMission,
                DogfightMissionType.ZeppelinVsZeppelin => ZvzMission,
                DogfightMissionType.StuntRace => StuntRaceMission,
                _ => mode == MenuMode.Versus ? DeathmatchMission : cli.Mission,
            },
            // A race flies the course alone: an --ia= mission on the command line would bring its
            // director, waves and objective along.
            IaPath = race ? null : cli.IaPath,
            // A command line's --career-seed never rides a menu launch: placement stays career-only.
            CareerSeed = null,
            CareerSortie = null,
            MenuLoadouts = loadouts ?? Array.Empty<LoadoutChoice?>(),
            MenuCustomPlanes = customPlanes ?? Array.Empty<CustomPlaneDef?>(),
            Chapter = chapter,
            PlaneNames = names,
            // An empty pick cannot come from the launchscreen (it launches only when every joined
            // slot is locked, and it needs at least one), so this falls back to the command line's
            // plane rather than to whatever the last session flew.
            PlaneName = names.Length > 0 ? names[0] : cli.PlaneName,
            Players = Mathf.Clamp(names.Length, 1, Display.SplitScreen.MaxPlayers),
            Stunt = stunt,
            Versus = mode == MenuMode.Versus,
            VsKills = cli.VsKillsExplicit ? cli.VsKills : vsKills ?? cli.VsKills,
            VsTimeMinutes = cli.VsTimeExplicit ? cli.VsTimeMinutes : vsTimeMinutes ?? cli.VsTimeMinutes,
            VsLives = cli.VsLivesExplicit ? cli.VsLives : vsLives ?? cli.VsLives,
            VsAutoRespawn = cli.VsAutoRespawnExplicit ? cli.VsAutoRespawn : vsAutoRespawn ?? cli.VsAutoRespawn,
            Mode = SessionMode.Fly,
            // --stage=empty keeps its bare stage, as Parse rules for a command-line flight.
            WorldMode = !cli.EmptyStage,
            Scenario = cli.ScenarioExplicit ? cli.Scenario : iaDef?.MissionType ?? mode switch
            {
                MenuMode.Stunt => "stunt_flying",
                MenuMode.Versus => "dogfight_ace",
                _ => "zeppelin_run",
            },
            IaDef = iaDef,
            IaWingmanLoadout = iaDef != null ? iaWingmanLoadout : null,
            StuntRaceMinutes = iaDef?.RaceWindowMinutes ?? (race ? vsTimeMinutes : null) ?? cli.StuntRaceMinutes,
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
            CampaignProfile = profile,
            CampaignMissionSeq = seq,
            CampaignWingman = wingman,
            CareerSeed = null,
            CareerSortie = null,
            MenuLoadouts = fits ?? Array.Empty<LoadoutChoice?>(),
            MenuCustomPlanes = customs ?? Array.Empty<CustomPlaneDef?>(),
            PlaneNames = planeNodes.ToArray(),
            PlaneName = planeNodes.Count > 0 ? planeNodes[0] : cli.PlaneName,
            Players = Mathf.Clamp(players, 1, Display.SplitScreen.MaxPlayers),
            Coop = true,
            Stunt = false,
            Versus = false,
            IaDef = null,
            IaWingmanLoadout = null,
            Mode = SessionMode.Fly,
            WorldMode = true,
            ChapterGiven = true,
        };

    /// <summary>A career flight check's launch of <paramref name="sortie"/> over
    /// <paramref name="chapter"/>, <see cref="FromCampaign"/>'s counterpart: one aircraft per joined
    /// human in <paramref name="planeNodes"/>, seat 0 the captain's. No Instant Action or campaign
    /// mission from the command line rides along. ⚠ Derived from the pristine <paramref name="cli"/>.</summary>
    public static SessionSpec FromCareer(SessionSpec cli, string chapter, CareerSortieSpec sortie,
        IReadOnlyList<string> planeNodes, IReadOnlyList<LoadoutChoice?>? fits = null,
        IReadOnlyList<CustomPlaneDef?>? customs = null) =>
        (cli with
        {
            CareerSeed = null,
            CareerSortie = sortie,
            IaPath = null,
            IaDef = null,
            IaWingmanLoadout = null,
            CampaignProfile = null,
            CampaignMissionSeq = null,
            CampaignWingman = null,
            MenuLoadouts = fits ?? Array.Empty<LoadoutChoice?>(),
            MenuCustomPlanes = customs ?? Array.Empty<CustomPlaneDef?>(),
            PlaneNames = planeNodes.ToArray(),
            PlaneName = planeNodes.Count > 0 ? planeNodes[0] : cli.PlaneName,
            Players = Mathf.Clamp(planeNodes.Count, 1, Display.SplitScreen.MaxPlayers),
            Coop = false,
            Stunt = false,
            Versus = false,
            Mode = SessionMode.Fly,
            WorldMode = true,
        }).WithCareerChapter(chapter);

    /// <summary>The saved difficulty option folded in, the rule the saved graphics mode follows:
    /// the <c>--difficulty=</c> flag beats the saved word, and a <c>--det</c> run reads no saved
    /// option at all, since options.json is one machine's state and a deterministic run must not
    /// depend on it. A word <see cref="CSVM.Flight.Hangar.Difficulty.Parse"/> refuses, or null, changes
    /// nothing. Applied per launch rather than once per process, so a tier saved on an Options
    /// screen reaches the next flight without a restart.</summary>
    public SessionSpec WithSavedDifficulty(string? savedWord)
    {
        if (DifficultyExplicit || Det || CSVM.Flight.Hangar.Difficulty.Parse(savedWord) is not { } saved)
        {
            return this;
        }

        return this with { Difficulty = saved };
    }

    /// <summary>The saved targeting setting folded in, on the difficulty's own rules less the
    /// flag. Nothing on the command line names it, and a never-set field leaves the decoded head
    /// rule standing. A <c>--det</c> run reads no saved option, since a golden shot must not
    /// depend on one machine's options file. Applied per launch, so an Options apply reaches the
    /// next flight without a restart.</summary>
    public SessionSpec WithSavedNearestAfterKill(bool? saved) =>
        Det || saved is not { } on ? this : this with { NearestAfterKill = on };

    /// <summary>The saved opening view folded in, on the difficulty's own rules with <c>--view=</c>
    /// in the flag's place. A command line naming a mode beats the saved word. A word
    /// <see cref="CSVM.Flight.Camera.PilotView.Parse"/> refuses, or null, changes nothing, and a
    /// <c>--det</c> run reads no saved option. Not folded outside <see cref="Fly"/>, since the two
    /// first-person views sit on a flown aircraft's camera and the other modes have cameras of
    /// their own. It runs after <c>Validate</c>, so it keeps that rule rather than warning.</summary>
    public SessionSpec WithSavedDefaultView(string? savedWord)
    {
        if (ViewModeExplicit || Det || !Fly
            || CSVM.Flight.Camera.PilotView.Parse(savedWord ?? string.Empty) is not { } saved)
        {
            return this;
        }

        return this with { ViewMode = saved };
    }

    /// <summary>A headset's opening view folded in: Cockpit, whatever the saved Default View says,
    /// unless <c>--view=</c> names a view of its own. Applied after <see cref="WithSavedDefaultView"/>
    /// and under <c>--det</c> too, since it is the mode's rule and not a saved option. Not folded
    /// outside <see cref="Fly"/>, for that method's reason.</summary>
    public SessionSpec WithHeadsetView(bool headset) =>
        !headset || ViewModeExplicit || View != 0 || !Fly
            ? this
            : this with { ViewMode = Flight.Camera.PilotViewMode.Cockpit };

    /// <summary>The saved automatic head turn folded in, on
    /// <see cref="WithSavedNearestAfterKill"/>'s rules. Nothing on the command line names it, and
    /// a never-set field leaves the <c>headLook.autohead</c> config key deciding. A <c>--det</c>
    /// run reads no saved option.</summary>
    public SessionSpec WithSavedAutoHeadTurn(bool? saved) =>
        Det || saved is not { } on ? this : this with { AutoHeadTurn = on };

    /// <summary>The saved leading aim assist folded in, on <see cref="WithSavedDifficulty"/>'s rules:
    /// <c>--leading-assist</c> beats the saved value, and a <c>--det</c> run reads no saved option.</summary>
    public SessionSpec WithSavedLeadingAimAssist(bool? saved) =>
        LeadingAimAssistExplicit || Det || saved is not { } on ? this : this with { LeadingAimAssist = on };

    /// <summary>The saved lead marker folded in, on <see cref="WithSavedLeadingAimAssist"/>'s rules with
    /// <c>--lead-marker</c> as the flag.</summary>
    public SessionSpec WithSavedLeadMarker(bool? saved) =>
        LeadMarkerExplicit || Det || saved is not { } on ? this : this with { LeadMarker = on };

    /// <summary>The saved throttle plate folded in, on <see cref="WithSavedLeadingAimAssist"/>'s rules
    /// with <c>--throttle-plate</c> as the flag. A <c>--det</c> run, and so every golden, draws none.</summary>
    public SessionSpec WithSavedThrottlePlate(bool? saved) =>
        ThrottlePlateExplicit || Det || saved is not { } on ? this : this with { ThrottlePlate = on };

    /// <summary>Parse <c>--plane=</c>: one node name, or a comma-separated list, one plane per
    /// player for splitscreen (the launchscreen's simultaneous pick produces the same list).</summary>
    public static IReadOnlyList<string> ParsePlanes(string value)
    {
        var names = new List<string>();
        foreach (var name in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            names.Add(name.Trim());
        }
        return names;
    }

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

    /// <summary>Parse the scripted hold argument: '|' separates one sequence per player (the last
    /// one covers any remaining players, so a single-sequence argument still drives everyone),
    /// ';' separates that sequence's segments, each "pitch,roll,yaw,throttle" with an optional
    /// "@seconds" duration. The last segment (or one without a duration) holds forever.</summary>
    public static (FlightInput, float)[][] ParseHold(string s)
    {
        var players = new List<(FlightInput, float)[]>();
        foreach (var perPlayer in s.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var segments = new List<(FlightInput, float)>();
            foreach (var seg in perPlayer.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var at = seg.Split('@');
                var p = at[0].Split(',');
                segments.Add((new FlightInput { Pitch = Flt(p[0]), Roll = Flt(p[1]), Yaw = Flt(p[2]), Throttle = Flt(p[3]) },
                              at.Length > 1 ? Flt(at[1]) : 0f));
            }
            players.Add(segments.ToArray());
        }
        return players.ToArray();
    }

    /// <summary>Parse the lever schedule: ';'-separated "eighths@seconds" steps, ascending in time,
    /// where eighths is 0 to 8 as the digit row reads it. A step is one press of that digit at that
    /// sim-second, so the commanded lever jumps and stays. The live lever then slews to it at its
    /// own rate, and that gap is what the exhaust smoke charges from.</summary>
    public static (float At, float Lever)[] ParseLever(string s)
    {
        var steps = new List<(float, float)>();
        foreach (var step in s.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var at = step.Split('@');
            steps.Add((at.Length > 1 ? Flt(at[1]) : 0f, Math.Clamp(Flt(at[0]), 0f, 8f) / 8f));
        }
        steps.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        return steps.ToArray();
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

    /// <summary>Parse <c>--paint-color=</c>: up to three '/'-separated byte triples (body / dark
    /// trim / light trim); a missing slot repeats the last one given.</summary>
    public static Color[] ParsePaintColors(string spec)
    {
        var parts = spec.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var outc = new Color[3];
        for (int i = 0; i < 3; i++)
        {
            var v = ParseVec3(parts[Math.Min(i, parts.Length - 1)]);
            outc[i] = PaintScheme.FromBytes((int)v.X, (int)v.Y, (int)v.Z);
        }
        return outc;
    }

    /// <summary>Parse <c>--paint-decal=</c>: up to three comma-separated indices (nose / tail /
    /// wing); a missing slot repeats the last one given.</summary>
    /// <summary>Parse <c>--debug-pointer=</c>: "x,y" in authored 800x600 pixels, then any of the
    /// words "down" and "right" for a button held. A spec without two numbers stands no pointer at
    /// all, since a shot of a half-read one would read as an answer about where the pointer
    /// goes.</summary>
    public static (float X, float Y, bool Down, bool Right)? ParseDebugPointer(string spec)
    {
        var parts = (spec ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length < 2
            || !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
            || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
        {
            return null;
        }

        bool down = false;
        bool right = false;
        for (int i = 2; i < parts.Length; i++)
        {
            down |= parts[i].Equals("down", StringComparison.OrdinalIgnoreCase);
            right |= parts[i].Equals("right", StringComparison.OrdinalIgnoreCase);
        }

        return (x, y, down, right);
    }

    public static int[] ParsePaintDecals(string spec)
    {
        var parts = spec.Split(',', StringSplitOptions.TrimEntries);
        var outd = new int[3];
        for (int i = 0; i < 3; i++)
        {
            outd[i] = int.Parse(parts[Math.Min(i, parts.Length - 1)]);
        }
        return outd;
    }

    /// <summary>Parse <c>--damage=</c> presets: "nose:0.25,leftwing:40", part:fraction pairs,
    /// values &gt; 1 read as percent. Malformed pairs are skipped, and appended to
    /// <paramref name="rejected"/> when one is supplied, so the caller can report them.</summary>
    public static List<(string Part, float Fraction)> ParseDamagePreset(string s, List<string>? rejected = null)
    {
        var list = new List<(string, float)>();
        foreach (var item in s.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = item.Split(':');
            if (kv.Length == 2 && float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
            {
                list.Add((kv[0].Trim(), Mathf.Clamp(v > 1f ? v / 100f : v, 0f, 1f)));
            }
            else
            {
                rejected?.Add(item);
            }
        }
        return list;
    }

    /// <summary>Parse <c>--debug-nodelab[=spec]</c>, the node lab's comma-separated token set. It
    /// keeps <c>deps</c>, <c>dest</c>, <c>open</c> and <c>node=&lt;cs_name&gt;</c> in order.
    /// <c>all</c> is accepted and dropped, since an empty value already dumps every readout. Any
    /// other token is dropped, and appended to <paramref name="rejected"/> when one is supplied.</summary>
    public static string ParseNodeLabSpec(string spec, List<string>? rejected = null)
    {
        var kept = new List<string>();
        foreach (string token in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (token.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (token.Equals("deps", StringComparison.OrdinalIgnoreCase)
                || token.Equals("dest", StringComparison.OrdinalIgnoreCase)
                || token.Equals("open", StringComparison.OrdinalIgnoreCase)
                || token.StartsWith("node=", StringComparison.OrdinalIgnoreCase))
            {
                kept.Add(token);
                continue;
            }
            rejected?.Add(token);
        }
        return string.Join(",", kept);
    }

    /// <summary>Parse <c>--debug-wake=speed[,turn]</c>: a speed in m/s and a turn in degrees a second,
    /// zero when left out. Null, with a warning, for anything else.</summary>
    public static Vector2? ParseDebugWake(string spec)
    {
        var parts = spec.Split(',');
        float turn = 0f;
        if (parts.Length is 1 or 2
            && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float speed)
            && (parts.Length == 1 || float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out turn)))
            return new Vector2(speed, turn);
        Log.Warn("ui", $"--debug-wake={spec} is not <speed>[,<turn>]; ignoring it");
        return null;
    }

    /// <summary>Parse <c>--debug-damage[=script]</c>, the world damage lab's ordered script:
    /// <c>node=&lt;cs_name&gt;</c>, <c>pool=&lt;n&gt;</c>, <c>hp=&lt;value&gt;</c>, <c>kill</c>,
    /// <c>reset</c>, <c>tick=&lt;seconds&gt;</c> and <c>open</c>, comma-separated. Any other step is
    /// dropped, and appended to <paramref name="rejected"/> when one is supplied.</summary>
    public static string ParseDamageScript(string spec, List<string>? rejected = null)
    {
        var kept = new List<string>();
        foreach (string step in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (step.Equals("open", StringComparison.OrdinalIgnoreCase)
                || step.Equals("kill", StringComparison.OrdinalIgnoreCase)
                || step.Equals("reset", StringComparison.OrdinalIgnoreCase)
                || step.StartsWith("node=", StringComparison.OrdinalIgnoreCase)
                || step.StartsWith("pool=", StringComparison.OrdinalIgnoreCase)
                || step.StartsWith("hp=", StringComparison.OrdinalIgnoreCase)
                || step.StartsWith("tick=", StringComparison.OrdinalIgnoreCase))
            {
                kept.Add(step);
                continue;
            }
            rejected?.Add(step);
        }
        return string.Join(",", kept);
    }

    /// <summary>Parse <c>--hitch-inject=</c>: <c>[alloc:]&lt;ms&gt;[@frame]</c>. The <c>alloc:</c>
    /// prefix is the allocation-burst form (moves the GC/allocated-bytes columns); its absence is
    /// the busy-wait form (proves only the timing path). <paramref name="defaultFrame"/> is what a
    /// bare <c>&lt;ms&gt;</c> with no <c>@frame</c> resolves to.</summary>
    public static (float Ms, bool Alloc, int Frame) ParseHitchInject(string s, int defaultFrame = DefaultHitchInjectFrame)
    {
        bool alloc = s.StartsWith("alloc:", StringComparison.Ordinal);
        if (alloc)
        {
            s = s["alloc:".Length..];
        }
        int at = s.IndexOf('@');
        int frame = defaultFrame;
        if (at >= 0)
        {
            frame = int.Parse(s[(at + 1)..], CultureInfo.InvariantCulture);
            s = s[..at];
        }
        return (Flt(s), alloc, frame);
    }

    /// <summary>A copy pointed at the chapter and mission a <c>--campaign=</c> story position
    /// resolves to. Resolving it needs <c>cm_sequence.zrd</c> off disk, which this type never
    /// touches, so <see cref="Session.Campaign.CampaignDirector.ResolveSpec"/> reads the sequence and calls
    /// this; the rest of the build then sees an ordinary chapter/mission session.</summary>
    public SessionSpec WithCampaignMission(string chapter, string mission) =>
        this with { Chapter = chapter, Mission = mission, ChapterGiven = true };

    /// <summary>A copy pointed at a career sortie's chapter, flown over its Instant Action folder so
    /// no campaign script runs. The chapter is the career's own constant, which this family cannot
    /// name, so <c>Session.Career.CareerDirector.ResolveSpec</c> and the menu's launch pass it in.</summary>
    public SessionSpec WithCareerChapter(string chapter) =>
        this with { Chapter = chapter, Mission = "IA1", ChapterGiven = true };

    /// <summary>A copy flying <paramref name="sortie"/>, which <c>--career-seed=</c> fills with a
    /// fresh gang's seats; the seed stays, so the contract is still its board's first offer. On a seed
    /// launch, <see cref="CareerWingmanSkill"/> sets every seat's pilot past the captain's to its rating.</summary>
    public SessionSpec WithCareerSortie(CareerSortieSpec sortie) => this with
    {
        CareerSortie = CareerSeed != null && CareerWingmanSkill is { } skill && sortie.Seats is { } seats
            ? sortie with
            {
                Seats = seats.Select((s, i) => i > 0 && s.Pilot is { } p ? s with { Pilot = p with { Skills = new[] { skill, skill, skill, skill } } } : s).ToList(),
            }
            : sortie,
    };

    /// <summary>A copy with <see cref="Zeppelins"/>/<see cref="Generators"/> turned on for a
    /// campaign mission that ships the data; <see cref="Launch.GameSession"/> calls this once
    /// <see cref="WithCampaignMission"/> has settled the chapter/mission <see cref="FromCampaign"/>
    /// could not yet know. ORs rather than overwrites, so an explicit CLI flag survives.</summary>
    public SessionSpec WithCampaignZeppelins(bool hasZeppelins, bool hasGenerators) =>
        this with { Zeppelins = Zeppelins || hasZeppelins, Generators = Generators || hasGenerators };

    /// <summary>A copy flying <paramref name="planeNode"/> as the seated pilot's aircraft, with the
    /// hangar build and stored fit that go with it. The counterpart of <see cref="FromCampaign"/>'s
    /// seat for a command-line <c>--campaign=</c>, whose spec never passed a launchscreen: reading
    /// the profile needs the store off disk, which this type never touches, so
    /// <see cref="Session.Campaign.CampaignDirector.ResolveSeatedPlane"/> reads it and calls this. Guests
    /// keep falling back to entry 0 the way <see cref="FromCampaign"/> leaves them.</summary>
    public SessionSpec WithSeatedAircraft(string planeNode, CustomPlaneDef? custom, LoadoutChoice? fit) =>
        this with
        {
            PlaneNames = new[] { planeNode },
            PlaneName = planeNode,
            MenuCustomPlanes = new[] { custom },
            MenuLoadouts = new[] { fit },
        };

    /// <summary>A copy flying one pane, the first <c>--plane=</c> entry's, for a launch whose VR
    /// headset or stand-in draws one seat in every mode. Unchanged when it already flies one.</summary>
    public SessionSpec WithOneSeat() => Players <= 1 ? this : this with { Players = 1 };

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

    // Whether arg is the flag of a setting outside the registry, such as the VR profile's. The same
    // rule for an unknown word: null with a note.
    private static bool TryWordFlag(string arg, Utils.WordSetting setting, List<Note> notes, out string? word)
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
        // Every flag that votes for a mode, gathered before anything is arbitrated. The probes vote
        // like the rest: they need a world without an aircraft (or a parked plane to shoot at), and
        // asking for it through the mode is how they get one.
        bool fly = _flyArg || _stuntArg || _vsArg;
        bool stunt = _stuntArg;
        bool vs = _vsArg;
        bool damageLab = _damageLabArg;
        bool viewer = _viewerArg || MarkersOverlay || WeaponTest;
        // --dump-tilegrid votes freecam for one reason: the map-edge extender is only built in the
        // freecam/fly/sky-zone arm, and the census is a report ABOUT that extender. A dump that
        // resolved to the viewer would build a world with no continuation and report nothing.
        bool freecam = _freecamArg || DamageTest || EffectsTest || DumpTileGrid;
        bool animLab = _animLabArg || PlayAnim != null || DebugAnimUi;

        // --vs and --stunt are both flight modifiers, but not composable, one match mode has to
        // be chosen ahead of time rather than by argument order, so --vs beats --stunt by FIXED
        // precedence (unlike the rest of this file's last-flag-wins parsing).
        if (vs && stunt)
        {
            Warn("core", "--vs beats --stunt (fixed precedence, not last-wins); dropping stunt mode");
            stunt = false;
        }
        // --stunt is free flight over the mission's danger zones: the flight path plus the
        // stunt_flying spawn list, unless the tester pinned another scenario for a specific spawn.
        if (stunt && !ScenarioExplicit)
        {
            Scenario = "stunt_flying";
        }
        // --vs is free-for-all splitscreen deathmatch: the flight path plus the dogfight_ace
        // spawn list, unless the tester pinned another scenario for a specific spawn.
        if (vs && !ScenarioExplicit)
        {
            Scenario = "dogfight_ace";
        }
        // --anim-lab is the animation debugger's stage: the chapter world under the lab's own
        // clock, with no flight controller. The most specific mode of all, so it wins outright,
        // combining it with a flight/viewer/spectator mode is a contradiction.
        if (animLab && (fly || viewer || freecam))
        {
            Print("--anim-lab is the animation lab; ignoring --fly/--stunt/--vs/--viewer/--damage/--freecam");
            fly = stunt = vs = viewer = damageLab = freecam = false;
        }
        // --freecam is the spectator world view: not flight (no aircraft) and not the parked-plane
        // viewer. Asking for a plane-less world AND a plane is a contradiction either way.
        if (freecam && (fly || viewer))
        {
            Print("--freecam is a world view with no aircraft; ignoring --fly/--stunt/--vs/--viewer/--damage");
            fly = stunt = vs = viewer = damageLab = false;
        }
        // The damage lab has two hosts now, the parked plane and the flown one, so --damage
        // asks for a lab, not for a mode. It only picks the parked viewer when nothing else
        // claimed the session, which keeps a bare --damage= meaning what it always did.
        if (damageLab && !fly && !freecam && !animLab)
        {
            viewer = true;
        }
        // Flight is the default for any content arg; --viewer opts out into the static inspection
        // view. The explicit --viewer wins, since a bare --fly is now just the default spelled out.
        if (viewer && fly)
        {
            Print("--viewer and --fly/--stunt/--vs are opposites (flight is the default); using --viewer");
            fly = stunt = vs = false;
        }
        // --node= is a single-subtree INSPECTION stage: the static viewer unless the anim lab was
        // asked for. Neither flight nor the spectator view has anything to do with one object.
        if (NodeName != null && !animLab)
        {
            if (fly || stunt || freecam)
            {
                Print("--node= is a single-subtree inspection stage; ignoring --fly/--stunt/--vs/--freecam");
                fly = stunt = vs = freecam = false;
            }
            viewer = true;
            ChapterGiven = true; // the subtree comes out of the chapter's gamez
        }
        if (HasContentArg && !viewer && !freecam && !animLab)
        {
            fly = true;
        }
        Mode = animLab ? SessionMode.AnimLab
            : freecam ? SessionMode.Freecam
            : viewer ? SessionMode.Viewer
            : fly ? SessionMode.Fly
            : SessionMode.Menu;
        Stunt = stunt;
        Versus = vs;
        DamageLab = damageLab;
        // --vs's FFA is explicit and outranks --coop; the deathmatch is the point of the mode.
        if (Coop && Versus)
        {
            Warn("core", "--coop has no effect with --vs (its FFA is explicit); ignoring --coop");
            Coop = false;
        }

        bool ctf = _ctfArg;
        if (ctf && !Versus)
        {
            Warn("core", "--ctf is a Dogfight mode; ignoring it without --vs");
            ctf = false;
            FlagHomeToCapture = false;
        }

        bool zvz = _zvzArg;
        if (zvz && (!Versus || ctf))
        {
            Warn("core", "--zvz is a Dogfight mode of its own; ignoring it without --vs or beside --ctf");
            zvz = false;
        }

        MissionType = ctf ? DogfightMissionType.CaptureTheFlag
            : zvz ? DogfightMissionType.ZeppelinVsZeppelin
            : DogfightMissionType.Deathmatch;

        // A campaign sortie is co-op by construction: the authored AI teams assume one player side.
        // Silent, not warned, --coop asks for exactly this. !Versus so the rule above still holds.
        if (CampaignProfile != null && !Versus)
        {
            Coop = true;
        }

        // The numpad views orbit a FLYING plane; the other modes have their own cameras (the
        // viewer's orbit, the spectator freecam) placed with --pos/--direction instead.
        if (View != 0 && !Fly)
        {
            Warn("core", $"--view={View} is a flight camera; ignoring it outside --fly/--stunt");
            View = 0;
        }
        // Same rule for the two first-person modes: they sit on a flown aircraft's camera.
        if (ViewMode != Flight.Camera.PilotViewMode.Chase && !Fly)
        {
            Warn("core", $"--view={Flight.Camera.PilotView.Name(ViewMode)} is a flight camera; "
                         + "ignoring it outside --fly/--stunt");
            ViewMode = Flight.Camera.PilotViewMode.Chase;
        }
        // Flight and the viewer own their angles, so only the two free-camera modes take one.
        // Godot clamps a camera to 1..179 on its own, so a value outside it is a typo, not a request.
        if (Fov is { } fov && !(Freecam || AnimLab))
        {
            Warn("core", $"--fov={fov.ToString(CultureInfo.InvariantCulture)} sets the free camera's angle; ignoring it outside --freecam/--anim-lab");
            Fov = null;
        }
        else if (Fov is { } bad && (bad < 1f || bad > 179f))
        {
            Warn("core", $"--fov={bad.ToString(CultureInfo.InvariantCulture)} is outside 1..179 degrees; keeping the decoded base");
            Fov = null;
        }
        // An unknown surface name would otherwise search for an id no collider can carry and
        // report it missing, which reads as a map fact rather than a typo.
        if (WeaponSurface is { } wantSurface && Mech3.SurfaceRegistry.IdForName(wantSurface) == null)
        {
            Warn("ui", $"--weapon-surface={wantSurface} is not a surface-registry name "
                       + $"({string.Join('/', Mech3.SurfaceRegistry.Names)}), ignoring it");
            WeaponSurface = null;
        }
        // A non-flight mode that won the arbitration above would silently leave the weapon lab
        // half-built, so this is reported instead.
        if ((WeaponLab || WeaponMount != null || WeaponFire || WeaponCycle > 0 || WeaponClick
             || WeaponTarget != null || WeaponSurface != null || WeaponStandoff > 0f
             || WeaponFreeCamera || WeaponCameraToggle > 0) && !Fly)
        {
            Warn("core", "the --weapon-lab flags need flight; another mode flag won this session, so the lab will not build");
        }
        // A menu launch flies later under a spec derived from this one, so only a mode that never
        // flies is told.
        if (SoundLab && Mode is not (SessionMode.Fly or SessionMode.Menu))
        {
            Warn("ui", "--sound-lab tunes a flight's sound; this session flies nothing, so it builds no sound lab");
        }
        bool observing = Mode == SessionMode.Freecam || Mode == SessionMode.AnimLab;
        if (DebugSelect != null && !observing)
        {
            Warn("ui", "--debug-select is a --freecam/--anim-lab tool; ignoring it here");
            DebugSelect = null;
        }
        if (DebugNodeLab != null && !observing)
        {
            Warn("ui", "--debug-nodelab is a --freecam/--anim-lab tool; ignoring it here");
            DebugNodeLab = null;
        }
        if (DebugDamage != null && !observing)
        {
            Warn("ui", "--debug-damage is a --freecam/--anim-lab tool; ignoring it here (--damage-test is the headless twin)");
            DebugDamage = null;
        }
        if (DebugOcean != null && Mode != SessionMode.Freecam)
        {
            Warn("ui", "--debug-ocean is the --freecam ocean lab's twin; ignoring it here");
            DebugOcean = null;
        }
        if (DebugLighting != null && Mode != SessionMode.Freecam)
        {
            Warn("ui", "--debug-lighting is the --freecam lighting lab's twin; ignoring it here");
            DebugLighting = null;
        }
        // A preset with nothing to apply to would otherwise be a silent no-op, and a run that shows
        // no damage would read as the staging being broken rather than as the flag being unused.
        if (AiHullDamage != null && AiPlanes == null)
        {
            Warn("ui", "--ai-damage needs --ai=<plane> to spend on; no AI aircraft were asked for");
            AiHullDamage = null;
        }
        // Same rule for the canopy: the cue and its defs belong to a flown aeroplane's own rig. A
        // parked viewer plane has no crash rig to run them through.
        if (CanopyHoles != null && !Fly && !Stunt)
        {
            Warn("ui", "--canopy-holes needs a flown aircraft (--fly/--stunt); ignoring it");
            CanopyHoles = null;
        }
        // A malformed lab value is reported here, at launch, so the lab only ever sees tokens its
        // own reader acts on.
        DebugNodeLab = FilterSpec(DebugNodeLab, ParseNodeLabSpec, "--debug-nodelab token",
            "is not deps/dest/open/all/node=<cs_name>");
        DebugDamage = FilterSpec(DebugDamage, ParseDamageScript, "--debug-damage step",
            "is not node=/pool=/hp=/kill/reset/tick=/open");
        DebugOcean = FilterSpec(DebugOcean, Effects.SeaState.FilterOverrides, "--debug-ocean token",
            "is not open or <field>:<number> over a SeaState field");
        DebugLighting = FilterSpec(DebugLighting, Effects.LightingDebug.FilterTokens, "--debug-lighting token",
            "is not open/off, zone:/plane:<name>, heading:/pitch:/bank:<deg> or <field>:<number> over a ZoneLighting field");

        // --stage= replaces the chapter world outright, so it is a flight/spectator affair: there
        // is no gamez to inspect, which is what the static viewer and the anim lab exist for.
        if (Stage != null)
        {
            const string generated = "generated:";
            if (Stage.StartsWith(generated, StringComparison.OrdinalIgnoreCase))
            {
                var world = Mech3.GeneratedWorld.Parse(Stage[generated.Length..]);
                GeneratedSeed = world?.Seed;
                GeneratedCoast = world?.Coast ?? false;
                if (GeneratedSeed == null)
                {
                    Print($"--stage='{Stage}' is not generated:desert[-coast][,<seed>]; ignoring");
                }
                else
                {
                    Chapter = Mech3.GeneratedWorld.Chapter;
                    ChapterGiven = true;
                }
            }
            else if (!string.Equals(Stage, "empty", StringComparison.OrdinalIgnoreCase))
            {
                Print($"--stage='{Stage}' is not a known stage (only 'empty' or 'generated:desert,<seed>'); ignoring");
            }
            else if (Mode == SessionMode.Viewer || Mode == SessionMode.AnimLab || NodeName != null)
            {
                Print("--stage=empty has no gamez to inspect; ignoring it in --viewer/--anim-lab/--node=");
            }
            else
            {
                EmptyStage = true;
            }
        }
        // --zep= reads its record's gamez, textures, nets and zeppelins.zrd off the chapter and
        // mission it names, so it takes both rather than threading a second pair through the build.
        // ⚠ Empty stage only: a chapter world already places that hull through --zeppelins.
        if (Zep is { } zep)
        {
            if (!EmptyStage)
            {
                Print("--zep= grafts onto --stage=empty; a chapter world places its own with --zeppelins. Ignoring it");
                Zep = null;
            }
            else
            {
                Chapter = zep.Chapter;
                Mission = zep.Mission;
                ChapterGiven = true;
            }
        }
        // The static viewer shows a chapter world when asked for one, else the parked plane.
        // Flight, the spectator view and the anim lab always need the world built.
        WorldMode = !EmptyStage && (Fly || Freecam || AnimLab || (Viewer && ChapterGiven));
        // A --plane= list of several aircraft states the player count on its own; an explicit
        // --players= still wins.
        if (!PlayersExplicit && PlaneNames.Count > 1)
        {
            Players = PlaneNames.Count;
        }
        Players = Mathf.Clamp(Players, 1, Display.SplitScreen.MaxPlayers);
        if (Players > 1 && !Fly)
        {
            Print($"--players={Players} needs flight (nothing to fly in --viewer); using 1");
            Players = 1;
        }
        ResolveBots();
        ResolveCourse();
        ResolveCourseEdit();
        // The menu refuses to start a Dogfight below 2 joined pilots; the CLI has no join flow to
        // gate on, so it only warns and runs with whatever --players= asked for.
        if (Versus && Players + VsBots.Count < 2)
        {
            Warn("core", $"--vs with --players={Players} needs at least 2 pilots to fight (the menu enforces this; the CLI only warns)");
        }
        if (DamageLab && WorldMode)
        {
            Print("--damage is the plane lab (use --viewer --plane without --chapter); ignoring");
            DamageLab = false;
        }

        // --mute never builds the audio subsystem, so there is no bus carrying anything for a gain
        // to attenuate. Neither flag is cleared, the result is silence either way, but a run
        // asking for both wanted the sounds to still play, and would not get them.
        if (Mute && Volume != null)
        {
            Warn("core", "--mute skips loading audio entirely, so --volume has nothing to attenuate; drop --mute to hear the sounds counted and logged");
        }

        // The --det bundle. Det/PadsDisabled/SeedPinned are computed from what is settled by now;
        // the two values it PINS are the only ones that have to be written down.
        if (Det && SpawnIndex < 0)
        {
            SpawnIndex = 0;
        }
        if (JitterDeg < 0f)
        {
            JitterDeg = ScreenshotShots > 1 && !Det ? 0.15f : 0f;
        }

        ResolvePlacement();
    }

    // The bot flags' scope, each refusal named and the flags dropped, as --ctf's is. A bot is a seat
    // the host's roster carries, so a guest never seats one; a local match seats them in its own.
    // The field is cut to the seats this machine's own pilots leave; guests can cut it again.
    private void ResolveBots()
    {
        if (VsBots.Count == 0)
        {
            return;
        }

        string? refusal = !Versus && !Stunt ? "a Dogfight or a stunt race seats bots; ignoring them without --vs or --stunt"
            : NetJoin != null ? "a guest flies the host's roster, whose bots the host seats; ignoring them"
            : MissionType == DogfightMissionType.CaptureTheFlag && NetHostPort == null ? "Capture the Flag runs its flags over the wire alone, so it seats bots only beside --net-host; ignoring them"
            : MissionType == DogfightMissionType.ZeppelinVsZeppelin && NetHostPort == null ? "Zeppelin vs Zeppelin runs over the wire alone, so it seats bots only beside --net-host; ignoring them"
            : null;
        if (refusal != null)
        {
            Warn("core", $"--vs-bot/--vs-bots: {refusal}");
            VsBots = Array.Empty<VsBotEntry>();
            return;
        }

        int room = Net.NetSeats.MaxPlayers - Players;
        if (VsBots.Count > room)
        {
            Warn("core", $"--vs-bot/--vs-bots: {VsBots.Count} bots and {Players} pilot(s) here pass the {Net.NetSeats.MaxPlayers}-seat field; seating the first {room}");
            VsBots = VsBots.Take(room).ToArray();
        }
    }

    // An authored course flies on every seat, each local pilot and bot on a run of its own. A network
    // session flies one only from the lobby, whose course word every machine builds from. The command
    // line's --net-host/--net-join has no lobby to carry it. The course names its world, its chapter's IA1.
    private void ResolveCourse(bool fromLobby = false)
    {
        if (_courseArg is not { } arg)
        {
            return;
        }

        if (!Stunt && !Versus)
        {
            Warn("core", "--course flies a stunt run, and another mode won this session; ignoring it");
            return;
        }

        int slash = arg.IndexOf('/');
        Course = (arg[..Math.Max(slash, 0)].ToUpperInvariant(), arg[(slash + 1)..]);
        CourseRefusal = slash <= 0 || slash == arg.Length - 1 ? $"'{arg}' is not <chapter>/<name>"
            : Versus ? "--vs is a Dogfight, and an authored course is a stunt run"
            : !fromLobby && (NetHostPort != null || NetJoin != null) ? "--net-host/--net-join has no lobby to send the course to every machine; pick it in the lobby's Mission Options"
            : EmptyStage ? "--stage=empty has no chapter world to fly it over"
            : null;
        if (CourseRefusal == null)
        {
            Chapter = Course.Value.Chapter;
            ChapterGiven = true;
            Mission = "IA1";

            // More than one pilot races the course, a Stunt Race on its window as Instant Action's exit names it.
            if (Players + VsBots.Count > 1)
            {
                MissionType = DogfightMissionType.StuntRace;
                VsKills = VsKillsExplicit ? VsKills : 0;
                VsTimeMinutes = VsTimeExplicit ? VsTimeMinutes : StuntRaceMinutes;
            }
        }
    }

    // The course lab edits in the world a course is flown in, its chapter's IA1, as --course flies it.
    private void ResolveCourseEdit()
    {
        if (_courseEditArg is not { } arg)
        {
            return;
        }

        if (!Freecam)
        {
            Warn("core", "--course-edit opens the --freecam course lab, and another mode won this session; ignoring it");
            return;
        }

        int slash = arg.IndexOf('/');
        string chapter = (slash < 0 ? arg : arg[..slash]).ToUpperInvariant();
        if (chapter.Length == 0)
        {
            Warn("core", $"--course-edit='{arg}' is not <chapter>[/<name>]; ignoring it");
            return;
        }

        CourseEdit = (chapter, slash < 0 || slash == arg.Length - 1 ? null : arg[(slash + 1)..]);
        Chapter = chapter;
        ChapterGiven = true;
        Mission = "IA1";
    }

    // Routes `--pos`/`--direction` onto the per-mode plumbing (docs/cli.md "the placement pair"):
    // the plane's spawn override in flight, the camera's placement everywhere else. Routed here,
    // in one place, so no downstream consumer asks what mode it is in.
    private void ResolvePlacement()
    {
        if (Fly && Direction == null && LookAt is { } aimPoint && (Pos ?? SpawnAt) is { } eye)
        {
            Direction = aimPoint - eye;
        }
        if (Direction is { } aim)
        {
            Direction = aim.LengthSquared() > 1e-6f ? aim.Normalized() : null;
        }
        if (Pos is { } place)
        {
            if (Fly)
            {
                SpawnAt = place;
            }
            else
            {
                CamPos = place;
            }
        }
        if (Direction is { } dir)
        {
            if (Fly)
            {
                SpawnDir = dir;
            }
            else
            {
                CamDir = dir;
            }
        }
        // A nose direction with nothing to place it on is a silently ignored argument: the spawn
        // override only engages when a position was given.
        if (Fly && SpawnDir != null && SpawnAt == null)
        {
            Warn("core", "--direction ignored: flight steers the nose from the spawn override, which needs --pos");
        }
        // The empty stage has no mission spawn list, so the subject starts over the grid origin. It
        // goes through the fields --pos resolves into, so an explicit placement wins. A Dogfight
        // walks the stage's own spawn ring instead, which a default here would beat.
        if (EmptyStage)
        {
            if (Fly)
            {
                if (!Versus)
                {
                    SpawnAt ??= new Vector3(0f, Mech3.EmptyStage.SpawnAltitude, 0f);
                }
            }
            else
            {
                CamPos ??= Mech3.EmptyStage.CameraPos;
            }
        }
        // The mission's spawns stand on C2's old ground, which the desert may bury. A career sortie
        // flies from its own start over the new ground, which an override would beat.
        if (GeneratedSeed != null)
        {
            var over = new Vector3(Mech3.GeneratedWorld.Centre.X, Mech3.GeneratedWorld.SpawnAltitude, Mech3.GeneratedWorld.Centre.Y);
            if (!Fly)
            {
                CamPos ??= over;
            }
            else if (!Career)
            {
                SpawnAt ??= over;
            }
        }
    }

    // Runs a lab flag's token grammar over its value and reports each dropped token as a note.
    private string? FilterSpec(string? spec, Func<string, List<string>?, string> filter,
        string what, string wanted)
    {
        if (spec == null)
        {
            return null;
        }
        var rejected = new List<string>();
        string kept = filter(spec, rejected);
        foreach (var token in rejected)
        {
            Warn("ui", $"{what} '{token}' {wanted}, ignoring it");
        }
        return kept;
    }

    // Reads `--mips=`. An unreadable value keeps the current policy rather than
    // quietly falling back to one of them, a run whose mip source is not what was asked for is a
    // run whose pixel evidence means nothing.
    private void SetMips(string value)
    {
        if (Enum.TryParse<TextureArchive.MipSource>(value, ignoreCase: true, out var source))
        {
            Mips = source;
        }
        else
        {
            Warn("world", $"--mips='{value}' is neither 'authored' nor 'generated', "
                          + $"keeping {Mips.ToString().ToLowerInvariant()}");
        }
    }

    // --vs-bots=N's count. A word that is no count, or a negative one, adds none and says so.
    private static int ParseBotCount(string value, List<Note> notes)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) && count >= 0)
        {
            return count;
        }

        notes.Add(new Note("core", $"--vs-bots: '{value}' is not a count of bots, adding none"));
        return 0;
    }

    // --vs-bot='s comma list, each entry <plane>[:skill=<tier>][:team=<n>][:name=<callsign>]. A part
    // this cannot read keeps its default and is named, the rule --difficulty= follows: a typo must
    // not quietly change who the bot is. An empty plane or `random` is Random, the host's to draw.
    // The plane is checked at seating (BotSeats.Resolve), since plane mods register after the parse.
    private static List<VsBotEntry> ParseBots(string value, List<Note> notes)
    {
        var bots = new List<VsBotEntry>();
        foreach (var token in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var segments = token.Split(':');
            string? plane = segments[0].Trim() is { Length: > 0 } named
                && !named.Equals(RandomBotPlane, StringComparison.OrdinalIgnoreCase) ? named : null;
            var skill = Net.NetBotSkill.Veteran;
            int team = 0;
            string callsign = "";
            for (int si = 1; si < segments.Length; si++)
            {
                string part = segments[si];
                if (part.StartsWith("skill=", StringComparison.Ordinal))
                {
                    if (Flight.Hangar.Difficulty.Parse(part["skill=".Length..]) is { } tier)
                        skill = (Net.NetBotSkill)tier;
                    else
                        notes.Add(new Note("core", $"--vs-bot: '{part}' is not novice, veteran or ace, the bot flies veteran"));
                }
                else if (part.StartsWith("team=", StringComparison.Ordinal))
                {
                    if (int.TryParse(part["team=".Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)
                        && n >= 0 && n <= Net.NetTeamBook.MaxTeams)
                        team = n;
                    else
                        notes.Add(new Note("core", $"--vs-bot: '{part}' is no lobby team from 0 to {Net.NetTeamBook.MaxTeams}, the bot flies on none"));
                }
                else if (part.StartsWith("name=", StringComparison.Ordinal))
                {
                    callsign = part["name=".Length..].Trim();
                }
                else if (part.Length > 0)
                {
                    notes.Add(new Note("core", $"--vs-bot: '{part}' is not skill=, team= or name=, ignoring it"));
                }
            }

            bots.Add(new VsBotEntry(plane, skill, team, callsign));
        }

        return bots;
    }

    // The named entries, then the count's defaults: a Random plane, veteran, no team, and a callsign
    // the host draws once it knows the people's names.
    private static VsBotEntry[] BotField(List<VsBotEntry> entries, int count)
    {
        var field = new VsBotEntry[entries.Count + count];
        for (int i = 0; i < field.Length; i++)
        {
            field[i] = i < entries.Count ? entries[i] : new VsBotEntry(null, Net.NetBotSkill.Veteran, 0, "");
        }

        return field;
    }

    private void Warn(string category, string message) => _notes.Add(new Note(category, message));

    // A complaint that names no category of its own; Launcher logs it under `core`, at info.
    private void Print(string message) => _notes.Add(new Note("", message));

    /// <summary>A parse- or resolve-time complaint, held rather than logged so the spec stays
    /// engine-free. The <paramref name="Category"/> is the <c>Log</c> category to emit it under,
    /// at warning level. Empty means the note has no category, and <c>Launcher</c> logs it under
    /// <c>core</c> at info, where an argument complaint sits in launch order.</summary>
    public readonly record struct Note(string Category, string Message);
}
