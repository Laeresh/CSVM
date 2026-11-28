using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Bindings;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Hangar;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Session.InstantAction;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>One zeppelin a career sortie builds: its record, its team and the seat it holds at. A null
/// seat flies its record's net, found by name in <paramref name="Route"/> before the chapter's nets.</summary>
public readonly record struct CareerHull(ZeppelinDef Def, int Team, Vector3? Seat, AiNet? Route = null);

/// <summary>How a career sortie ended: the primary counted as met, every objective met, the captain
/// down or the player quit, and the sim seconds flown. It carries the result the career applies.
/// A quit pays for what was met before it, so a quit before the primary is a failure.</summary>
public sealed record SortieEnding(bool PrimaryMet, IReadOnlyList<MissionObjective> Met, bool CaptainDown, bool Quit, float Elapsed, SortieResult Result);

/// <summary>One placed ground target: its prefab, the copy standing in the world, the copy's own
/// damage pool and the guns adopted on it.</summary>
public sealed record CareerTarget(string Prefab, Node3D Copy, DestructibleRegistry.Instance? Pool, IReadOnlyList<TurretController> Guns)
{
    public bool Destroyed => Pool?.Status == DestructibleRegistry.State.Destroyed;
}

/// <summary>
/// The engine side of one career sortie: generates the <see cref="MissionSpec"/> from the launch's
/// contract over the chapter's site catalogue, then builds it into the session. The flight starts at
/// the spec's start or the gang zeppelin's trapeze and cargo bay, each seat in its own plane with
/// its carried damage. Enemies spawn by wave and targets are world model copies with their
/// flak adopted. It ends, raising <see cref="Ended"/> with the <see cref="SortieResult"/>, when every
/// objective is met, the player quits or the captain is down with no relaunch (<see cref="RelaunchOffer"/>).
/// The captain then flies out, the screen
/// fading at its end (<see cref="FlownOut"/>), a near win flying home to hook up (<see cref="HookArmed"/>).
/// It is <c>GameSession</c>'s nullable director beside the Instant Action one, and not a Node.
/// </summary>
public sealed class CareerDirector
{
    /// <summary>The mission folder every chapter ships that hosts a sortie: its Instant Action one, so
    /// no campaign script runs.</summary>
    public const string HostMission = "IA1";

    /// <summary>The wingmen a <c>--career-seed=</c> flight takes: a new gang's one pilot.</summary>
    public const int SeedWingmen = 1;

    /// <summary>The dice stream the collectors' security company is drawn on (B15), keyed by the contract's seed.</summary>
    public const string CollectorsStream = "collectors-firm";

    /// <summary>Metres past a target's footprint cleared of plants, so none grows through it.</summary>
    public const float VegetationClearance = 5f;

    /// <summary>Seconds the captain flies on after the ending, Instant Action's own hold. Nothing
    /// flown in them reaches the result.</summary>
    public const float FlyOutSeconds = InstantActionRuntime.WrapupHoldS;

    /// <summary>The fly-out's last seconds, over which the screen fades to black.</summary>
    public const float FlyOutFadeSeconds = 0.5f;

    /// <summary>The <c>pzep_hookup.zrd</c> definitions a near sortie admits with their call closure,
    /// compiled from the mooring's mission. They are the Pandora's hookup, its opening, the launch
    /// doors and the crane. No Instant Action mission lists that file.</summary>
    public static readonly IReadOnlyCollection<string> HookupAnims = new[]
    {
        "hooked_to_klondike", OpenForHookup, LaunchDoorsOpen, LaunchDoorsClose, CraneDeploy, CraneRetract,
    };

    /// <summary>The launch's episode on the session's cutscene host (<see cref="BeginLaunchFilm"/>).</summary>
    internal const string LaunchFilm = "career_launch";

    /// <summary>The objective site a cargo raid marks on its surrendered transport's boarding point.</summary>
    internal const string BoardingSite = "career_boarding";

    /// <summary>The objective site the way home marks on the hookup cone's wide end
    /// (<see cref="DockEntry"/>), selected for the captain as it opens.</summary>
    internal const string DockSite = "career_hookup";

    // The Pandora's own definition that opens its cargo doors, deploys the hook and arms both hookup
    // rows. A story mission's WAKE_ANIM, played here once the objectives are met.
    private const string OpenForHookup = "pzhomebase";

    // CM01's launch is generic_intro (cutscenes.md, "The Pandora's launch and hookup"). gi_scene2
    // opens the launch doors, gi_1stperson rides the plane through the hangar, gi_playerdrop drops
    // it. The crane is the hookup's, never the launch's.
    private const string LaunchDoorsOpen = "open_pzeplaunchdoors";
    private const string LaunchDoorsClose = "close_pzeplaunchdoors";
    private const string CraneDeploy = "pz_deploy_hook";
    private const string CraneRetract = "pz_retract_hook";
    private const string HangarLights = "pzep_interior_light";

    // A cargo zeppelin's side crane and its hook, boarded on a raid. Every world's cargo hulls carry the same rig.
    private const string Crane = "zcrane";
    private const string CraneHook = "zcrane_hook";
    private const string HookPoint = "hookpoint";
    private const string StoryPods = "brokenzep";

    // C4/M03's docking on that crane (docs/career-mode.md): cg_hookup_player hooks the plane and runs
    // cg_hook_motion's crane scripts, then cg_unhook_player lets it go. Their scripts fit any world's crane.
    private const string DockingWorld = "C4";
    private const string DockingMission = "M03";
    private const string DockingHookup = "cg_hookup_player";
    private const string DockingCrane = "cg_hook_motion";
    private const string DockingUnhook = "cg_unhook_player";
    private const string DockingCarriage = "career_dock";
    private const string LaunchCarry = "gi_1stperson";
    private const string LaunchDrop = "gi_playerdrop";

    // generic_intro's STOP_ANIMATION offsets on the two, and open_pzeplaunchdoors' run.
    private const float LaunchCarrySeconds = 9.9f;
    private const float LaunchDropSeconds = 1.95f;
    private const float LaunchDoorsSeconds = 5f;

    // The node the launched plane rides, a child of the hull posed by the two scripts.
    private const string LaunchCarriage = "career_trapeze";

    // Each placed target's holder is this plus its index. A pool's owner tree carries the holder's name,
    // so a ground defence raider's rating_biases pattern reaches the site's buildings through it (B19).
    private const string TargetHolder = "career_target_";
    private const string SiteBiasPattern = TargetHolder + "*";

    // The bars the launch's film raises. The plane hangs by the hook the hookup film extends
    // (player_extend_hook), retracted at the drop (cutscenes.md).
    private const string LaunchBars = "letterbox";
    private const string HookExtend = "player_extend_hook";
    private const string HookRetract = "player_retract_hook";

    // The engine a spawn with no build flies, the stock id CareerState.Starter gives a new plane.
    private const int StockEngine = 1;

    // generic_intro's check_balmoral/check_warhawk: these two skip the hangar ride and only drop.
    private static readonly string[] DropOnlyAirframes = { "player_balmoral", "player_warhawk" };

    // The drop attitude every shipped zeppelin generator authors for its cargo bay.
    private static readonly Vector3 CargoBayDrop = new(-90f, 0f, 0f);

    // Each world's model per prefab, one whose copy gets its own damage pool and death sequence; a
    // gun's copy also adopts its AA emplacement. The career-worlds suite checks each. A remake-owned
    // model set replaces this table. C1B, C1C and C2B ship no such model, C2 and C5 no such gun.
    private static readonly Dictionary<string, Dictionary<string, string>> PrefabModels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["C1"] = new() { ["supply_dump"] = "m_build01", [MissionGenerator.FlakPrefab] = "aagun32" },
        ["C2"] = new() { ["supply_dump"] = "grasshut" },
        ["C3"] = new() { ["supply_dump"] = "unit31", [MissionGenerator.FlakPrefab] = "aagun01" },
        ["C4"] = new() { ["supply_dump"] = "switchhouse", [MissionGenerator.FlakPrefab] = "aagun95" },
        ["C5"] = new() { ["supply_dump"] = "man_gens" },
    };

    // The damage ledger's zone names, in ArmourZone order.
    private static readonly string[] ZoneNames = { "nose", "tail", "leftwing", "rightwing" };

    private readonly SessionSpec _session;
    private readonly SiteCatalogue _catalogue;
    private readonly List<GangPlane> _gang = new();
    private readonly List<(EnemyFlight Flight, FlightController Aircraft)> _enemies = new();
    // B11: the third parties' aircraft, never an objective's, and every AI down counted by its team.
    private readonly List<(EnemyFlight Flight, FlightController Aircraft)> _third = new();
    private readonly Dictionary<int, int> _teamDowns = new();
    private readonly HashSet<FlightController> _down = new();
    private readonly List<EnemyDown> _enemyDowns = new();
    private readonly List<CareerTarget> _targets = new();
    private readonly HashSet<int> _met = new();

    // The defended hull's parts and the gang's planes, refilled each step for the raiders' pick.
    private readonly List<HullPart> _raidParts = new();
    private readonly List<EnemyPilot> _raidPursuers = new();

    // The AI wingmen in the order FlightOrders indexes them, and their standing orders.
    private readonly List<GangPlane> _wingmen = new();
    private readonly FlightOrders _orders = new(CareerTunes.Default);

    // The planes on the trapeze: where each hangs, its ride and drop scripts, its time into the
    // launch, the launch's length and its leaving velocity. A world without the scripts has null ones.
    private readonly List<(FlightController Plane, Vector3 At, Mech3.Anim.ScriptPlayback? Carry, Mech3.Anim.ScriptPlayback? Drop, float T, float Hang, Vector3 Leave)> _hanging = new();
    // The launch's camera1 on gi_cam3 and gi_cam4b, and whether its episode was begun.
    private Mech3.Anim.ScriptPlayback? _carryCamera;
    private Mech3.Anim.ScriptPlayback? _dropCamera;
    private bool _filmed;
    // Whether the filmed launch has extended the plane's hook. It waits for the first step: the
    // flown airframe enters the node table its arms read as the rigs bind, after the launch begins.
    private bool _hookOut;
    // Whether the way home has selected its hookup marker for the captain.
    private bool _dockMarked;
    // B13: the sim second the double-cross turned, null until then; and whether the hookup definition has played.
    private float? _crossAt;
    private bool _hookOpened;
    private List<PlayerRig> _rigs = new();
    private ProjectilePool? _projectiles;
    private AnimRuntime? _world;
    // The gang's hull node on a near sortie, the scope its door and crane calls play within.
    private Node3D? _hull;
    // The session's zeppelin runtime holding the defended hull, found on a base defence and a client defence.
    private ZeppelinRuntime? _hulls;
    // An assault's target hull node, and whether its broadside has been engaged on the flight.
    private Node3D? _target;
    private bool _broadsideOpen;
    // B13: whether the prize has struck its colours, and the capture once a plane boards it.
    private bool _surrendered;
    private CapturedPrize? _capture;
    // B11: the transport's crane hook a raid boards on, null where the hull has none, and the docking
    // film the boarding plays, null outside it. The capture counts only once the film lets the plane go.
    private Node3D? _hookpoint;
    private DockingRun? _docking;
    private bool _boardingMarked;
    // B18: whether the captain has a kill with guns, and one with rockets, for the weapon-kill bonus.
    private bool _gunKill;
    private bool _rocketKill;
    // The ray down a down's land-or-water answer reads; null with no built world, where every down is lost.
    private IGroundProbe? _ground;
    private float _elapsed;
    private int _dumpsDown;

    // What is left of the fly-out once the sortie has ended.
    private float _flyOut;

    // A near win's way home: the result is fixed but not yet handed on, until the hookup or the
    // window's end (Hand).
    private bool _homeward;

    // The plane the captain flies now, the relaunch offered after a down, and whether it was taken.
    private GangPlane? _captainPlane;
    private RelaunchOffer? _offer;
    private bool _relaunched;

    // The first drop's speed, which a relaunch reuses: the swap builds the plane at the still wreck.
    private float _launchSpeed;

    // The wingman turning traitor once its warning is posted, and whether it has turned.
    private GangPlane? _traitor;
    private bool _turned;

    /// <summary>A director over <paramref name="mission"/>, with no actors until the session builds them.
    /// Internal so the unit tests step one with no engine.</summary>
    internal CareerDirector(SessionSpec session, Contract contract, MissionSpec mission, SiteCatalogue catalogue)
    {
        _session = session;
        Contract = contract;
        Mission = mission;
        _catalogue = catalogue;
    }

    /// <summary>Raised once: the step every objective is met, the moment the captain is down, or
    /// when the player leaves through the pause menu (<see cref="Quit"/>). A win that can hook up
    /// raises it at the hookup or the end of the way home instead.</summary>
    public event Action<SortieEnding>? Ended;

    public Contract Contract { get; }

    public MissionSpec Mission { get; }

    /// <summary>The record a near sortie builds the gang's zeppelin from, its mooring's own
    /// (<see cref="MissionSpec.Zeppelin"/>). Null on a far sortie or an unread record.</summary>
    public ZeppelinDef? GangHull { get; private init; }

    /// <summary>The record a client defence or an escort builds the client's hull from (<see cref="MissionSpec.Client"/>),
    /// its survivor threshold <see cref="ClientRequired"/>'s. Null on every other job or an unread record.</summary>
    public ZeppelinDef? ClientHull { get; private init; }

    /// <summary>The record an assault's target or a cargo raid's transport is built from (<see cref="MissionSpec.EnemyZeppelin"/>),
    /// re-aimed at <c>player</c>. Null on every other job or an unread record.</summary>
    public ZeppelinDef? EnemyHull { get; private init; }

    /// <summary>Every zeppelin the session builds for this sortie. The gang's comes first at its mooring
    /// seat and a client's holds at its record. An escort's client flies its net, as an assault's target does on the enemy team.</summary>
    public IReadOnlyList<CareerHull> Hulls
    {
        get
        {
            var hulls = new List<CareerHull>();
            if (GangHull != null)
            {
                hulls.Add(Placed(GangHull, AimAssist.PlayerTeam, Mission.Zeppelin?.Position ?? GangHull.Position, Mission.Zeppelin));
            }

            if (ClientHull != null)
            {
                // B14: an escort's client flies its record's net; a client defence's holds.
                hulls.Add(Placed(ClientHull, AimAssist.PlayerTeam, Escort ? null : Mission.Client?.Position ?? ClientHull.Position, Mission.Client));
            }

            if (EnemyHull != null)
            {
                // B15: a hunt's navy hull holds where the generator put it, off the mooring.
                hulls.Add(Placed(EnemyHull, InstantActionRuntime.EnemyTeam, Defence ? Mission.EnemyZeppelin?.Position : null, Mission.EnemyZeppelin));
            }

            return hulls;
        }
    }

    /// <summary>Whether the gang's zeppelin can take the captain back: a near sortie whose world
    /// armed the Pandora's hookup rows. The session sets it as the approach trigger binds. Only then
    /// does a win wait for the hookup, and a sortie ended any other way pay the ferry fee.</summary>
    public bool HookArmed { get; internal set; }

    /// <summary>Whether a hookup ends the sortie now: the objectives are met and it is on its way
    /// home. The session ticks the approach trigger only while this holds, so an earlier pass
    /// starts nothing. A released double-cross opens it before the ending, the gang's way out (B13).</summary>
    public bool HookOpen => _homeward || (_crossAt != null && HookArmed && Ending == null);

    /// <summary>Whether the contract's double-cross flight has turned on the gang (B13); false on a sortie without one.</summary>
    public bool DoubleCrossReleased => _crossAt != null;

    /// <summary>Whether the sortie ended on the hook: the session holds the film's last frame
    /// through the fade.</summary>
    public bool LeavingOnHook { get; private set; }

    /// <summary>The flight's start, the one entry of the session's spawn list.</summary>
    public SpawnPoint Start => new(Mission.PlayerStart, Mission.PlayerHeadingDeg);

    /// <summary>Every route of the sortie's catalogue as the net a follower walks, for the AI net overlay.</summary>
    public IReadOnlyList<AiNet> Nets => _catalogue.Routes.Select(NetOf).ToList();

    /// <summary>How the sortie ended, null while it flies.</summary>
    public SortieEnding? Ending { get; private set; }

    /// <summary>Whether the reserve wave has been released.</summary>
    public bool ReserveReleased { get; private set; }

    /// <summary>Whether the contract's ambush wave has been released; false on a sortie without one.</summary>
    public bool AmbushReleased { get; private set; }

    /// <summary>Whether this sortie is a base defence: the gang's broadside on the raiders, lost with its hull.</summary>
    public bool Defence => Contract.Job == JobType.Defence;

    /// <summary>Whether this sortie defends a client's hull: raiders on torpedoes, lost with that hull.</summary>
    public bool ClientDefence => Contract.Job == JobType.ClientDefence;

    /// <summary>Whether this sortie assaults an enemy zeppelin: won when its hull falls or it is boarded once surrendered (B13).</summary>
    public bool Assault => Contract.Job == JobType.ZeppelinAssault;

    /// <summary>Whether this sortie raids a cargo zeppelin: won only by boarding it once surrendered, lost when it falls (B11).</summary>
    public bool CargoRaid => Contract.Job == JobType.CargoRaid;

    /// <summary>Whether this sortie escorts a client's hull along its route: raiders on torpedoes, lost with that hull (B14).</summary>
    public bool Escort => Contract.Job == JobType.Escort;

    /// <summary>Whether this sortie is a duel: guns only on both planes and no relaunch.</summary>
    public bool Duel => Contract.Job == JobType.Duel;

    /// <summary>Whether this sortie defends a client's ground site on the player's team: raiders on their stock
    /// fit go for its buildings, lost when <see cref="SiteLost"/> holds (B19).</summary>
    public bool GroundDefence => Contract.Job == JobType.GroundDefence;

    /// <summary>Whether the fly-out after the ending has run: the cue to leave for the menu. A quit
    /// leaves at once.</summary>
    public bool FlownOut => Ending != null && _flyOut <= 0f;

    /// <summary>How black the fly-out's fade sits: 0 until its last <see cref="FlyOutFadeSeconds"/>,
    /// then a ramp to 1 the step it is flown out.</summary>
    public float LeavingFade => Ending == null ? 0f : Mathf.Clamp(1f - (_flyOut / FlyOutFadeSeconds), 0f, 1f);

    /// <summary>The gang zeppelin's trapeze hook the captain launched from, null on a far sortie.
    /// Read by the suites.</summary>
    internal Node3D? Trapeze { get; private set; }

    /// <summary>The last hang's length in seconds, 0 before any. Read by the suites.</summary>
    internal float TrapezeHang { get; private set; }

    /// <summary>Whether a cutscene plays, the session's answer. The way home's window stands still
    /// under the hookup film, so a film begun late is not cut off and ferried.</summary>
    internal Func<bool>? FilmPlaying { get; set; }

    /// <summary>Opens the launch's episode on the session's cutscene host, true when it did. It
    /// takes the view and the captain out of flight and arms the skip. Unset, the launch flies
    /// without one.</summary>
    internal Func<bool>? BeginLaunchFilm { get; set; }

    /// <summary>Ends the launch's episode at the drop, the session's answer to <see cref="BeginLaunchFilm"/>.</summary>
    internal Action? EndLaunchFilm { get; set; }

    /// <summary>The hookup cone's wide end, where the way home's marker stands, or null where no
    /// row binds. The session sets it as the approach trigger binds.</summary>
    internal Func<Vector3?>? DockEntry { get; set; }

    /// <summary>The gang zeppelin's cargo bay the wingmen launched from, null on a far sortie.
    /// Read by the suites.</summary>
    internal Node3D? CargoBay { get; private set; }

    /// <summary>Puts the captain into a spare's seat, rebuilt on its build and fit at the wreck, and
    /// answers the new aircraft or null. The session's mid-flight airframe swap; no
    /// relaunch is offered while it is unset.</summary>
    internal Func<CareerSeatSpec, FlightController?>? SwapCaptain { get; set; }

    /// <summary>A mission's compiled animation archive by chapter and mission, or null. A raid's transport is
    /// posed by its own mission's resets and boarded on C4/M03's docking film through it. Unset, neither runs.</summary>
    internal Func<string, string, AnimArchive?>? MissionAnim { get; set; }

    /// <summary>Whether a boarding plane rides the transport's crane on the docking film. Read by the suites.</summary>
    internal bool OnTheCrane => _docking != null;

    /// <summary>The transport's crane hook a cargo raid boards on, null where it has none. Read by the suites.</summary>
    internal Node3D? HookPointNode => _hookpoint;

    /// <summary>The relaunch on offer to the downed captain, null while none is. Read by the suites.</summary>
    internal RelaunchOffer? OfferedRelaunch => _offer;

    /// <summary>Whether the captain has relaunched this sortie, the one relaunch it allows.</summary>
    internal bool Relaunched => _relaunched;

    /// <summary>The fit spare planes a relaunch picks from: the seats past the captain's and the
    /// wingmen's (<see cref="SortieOf(SortieOrder, CareerState)"/>), each flown by the captain.</summary>
    internal IReadOnlyList<CareerSeatSpec> Spares => Seats.Skip(1 + Mission.WingmanSeats).ToList();

    /// <summary>Every enemy spawned, with the flight it was built from. Read by the suites.</summary>
    internal IReadOnlyList<(EnemyFlight Flight, FlightController Aircraft)> Enemies => _enemies;

    /// <summary>Every third party's aircraft spawned, with its flight (B11). Read by the suites.</summary>
    internal IReadOnlyList<(EnemyFlight Flight, FlightController Aircraft)> ThirdParties => _third;

    /// <summary>The wingman turning traitor once its warning is posted, null before it or with none. Read by the suites.</summary>
    internal FlightController? Turncoat => _traitor?.Aircraft;

    /// <summary>Every target standing in the world. Read by the suites.</summary>
    internal IReadOnlyList<CareerTarget> Targets => _targets;

    /// <summary>Every seated gang plane with its aircraft, the captain first. Read by the suites.</summary>
    internal IReadOnlyList<(CareerSeatSpec Seat, FlightController Aircraft)> Gang =>
        _gang.Select(g => (g.Seat, g.Aircraft)).ToList();

    /// <summary>The AI wingmen's standing orders, indexed in <see cref="Gang"/>'s order after the
    /// captain. Read by the suites.</summary>
    internal FlightOrders Orders => _orders;

    private IReadOnlyList<CareerSeatSpec> Seats => _session.CareerSortie?.Seats ?? Array.Empty<CareerSeatSpec>();

    // B16: the gang seats flown against the gang, which an EnemyFlight's Rebel indexes.
    private IReadOnlyList<CareerSeatSpec> Rebels => _session.CareerSortie?.Rebels ?? Array.Empty<CareerSeatSpec>();

    // The jobs whose enemies are raiders on a friendly hull: torpedoes aboard, each ranking its own targets.
    private bool Raid => Defence || ClientDefence || Escort;

    // The jobs that build a client's hull and are lost with it.
    private bool Guarding => ClientDefence || Escort;

    // The team the placed targets stand on: a ground defence's site is the client's, a strike's the enemy's.
    private int SiteTeam => GroundDefence ? AimAssist.PlayerTeam : InstantActionRuntime.EnemyTeam;

    /// <summary>The world <paramref name="contract"/> flies, its port's: the one source of a
    /// sortie's chapter.</summary>
    public static string ChapterOf(Contract contract) => contract.Chapter;

    /// <summary>A <c>--career-seed=</c> launch pointed at its contract's world, over its Instant
    /// Action folder. A generated stage keeps the chapter it borrows, since its ground replaces that
    /// world's. A menu sortie keeps the world <c>SessionSpec.FromCareer</c> gave it; any other
    /// launch is unchanged.</summary>
    public static SessionSpec ResolveSpec(SessionSpec spec) =>
        spec.CareerSeed is { } seed
            ? spec.WithCareerChapter(spec.GeneratedSeed != null ? GeneratedWorld.Chapter : ChapterOf(ContractBoard.FirstOffer(seed)))
            : spec;

    /// <summary>The world model <paramref name="chapter"/> copies for <paramref name="prefab"/>, or
    /// null where that world ships none.</summary>
    public static string? ModelFor(string chapter, string prefab) =>
        PrefabModels.TryGetValue(chapter, out var models) && models.TryGetValue(prefab, out string? model) ? model : null;

    /// <summary>Whether a board on <paramref name="chapter"/> offers <paramref name="job"/>. A strike and a ground
    /// defence need a model for every target prefab. A base defence is never offered. Every other job flies
    /// on every world, whose <c>IA1</c> authors <c>multiplayer1zep</c>. Engine-free.</summary>
    public static bool CanFly(string chapter, JobType job) => job switch
    {
        JobType.Strike or JobType.GroundDefence => MissionGenerator.TargetPrefabs.All(p => ModelFor(chapter, p) != null),
        JobType.Defence => false,
        _ => true,
    };

    /// <summary>The sortie <paramref name="contract"/> makes over <paramref name="chapter"/>'s
    /// catalogue, or null where that world cannot place it. A world with no strike target model offers no ground
    /// site, and one with no flak gun buys no flak. A sortie <see cref="NearMooring"/> the world's mooring, never a
    /// duel, has the gang's zeppelin there, bought from no budget. A bounty's or a duel's ace is roster ace
    /// <paramref name="ace"/> (B12), else rolled and named from <paramref name="aces"/>. A base defence's attackers are
    /// <paramref name="defence"/>'s, a hunt's ace <paramref name="ace"/> (B15).</summary>
    public static MissionSpec? Generate(string chapter, Contract contract, SiteCatalogue catalogue, int wingmen, AceNames? aces = null, CareerAceSpec? ace = null,
        DefenceKind defence = DefenceKind.Ambush)
    {
        if (!CanFly(chapter, JobType.Strike))
        {
            catalogue = catalogue.WithGround(_ => false);
        }

        var tunes = ModelFor(chapter, MissionGenerator.FlakPrefab) == null ? new CareerTunes { MaxFlakBatteries = 0 } : CareerTunes.Default;
        var mission = MissionGenerator.Generate(contract, catalogue, wingmen, tunes, aces, ace == null ? null : RolledAce.Of(ace, tunes), defence);
        // Held no lower than the tunes' floor: C3's record hangs the trapeze 13 m over the ground.
        return mission != null && contract.Job != JobType.Duel && catalogue.Mooring is { } mooring
            && (contract.Job == JobType.Defence || NearMooring(mission, mooring.Position, tunes.MooringRadius))
            ? mission with { Zeppelin = mooring with { Position = mooring.Position with { Y = Math.Max(mooring.Position.Y, tunes.MooringMinAltitude) } } }
            : mission;
    }

    /// <summary>Whether every place <paramref name="mission"/>'s objectives are fought lies within
    /// <paramref name="radius"/> metres of <paramref name="mooring"/> on the ground plane: its centre,
    /// every target and the first wave's starts. The reserve flies in to the centre. The radius
    /// defaults to <see cref="CareerTunes.MooringRadius"/>.</summary>
    public static bool NearMooring(MissionSpec mission, Vector3 mooring, float? radius = null)
    {
        ArgumentNullException.ThrowIfNull(mission);
        float within = radius ?? CareerTunes.Default.MooringRadius;
        return mission.Targets.Select(t => new Vector2(t.X, t.Z))
            .Concat(mission.Enemies.Where(e => e.Wave == EnemyWave.Initial).Select(e => new Vector2(e.Position.X, e.Position.Z)))
            .Append(new Vector2(mission.Centre.X, mission.Centre.Z))
            .All(p => p.DistanceTo(new Vector2(mooring.X, mooring.Z)) <= within);
    }

    /// <summary>The contract and wingmen a launch flies: the first offer of the board
    /// <c>--career-seed=</c> seeds, else the menu's sortie, else null. The wingmen are no more than
    /// the seats after the captain's.</summary>
    public static (Contract Contract, int Wingmen)? ContractFor(SessionSpec spec)
    {
        int seated = Math.Max(0, (spec.CareerSortie?.Seats?.Count ?? 0) - 1);
        if (spec.CareerSeed is { } seed)
        {
            // A suite may force the support, double-cross or event sortie (B16, with its job) its seat transform set;
            // a fresh gang's seats copy the offer's.
            var first = ContractBoard.FirstOffer(seed);
            return (spec.CareerSortie is { } fresh
                ? first with { Support = fresh.Support, DoubleCross = fresh.DoubleCross, Event = (EventSortieKind?)fresh.Event, Job = fresh.Event != null ? (JobType)fresh.Job : first.Job }
                : first, Math.Min(SeedWingmen, seated));
        }

        if (spec.CareerSortie is { } sortie)
        {
            // ponytail: only the generator's inputs and the world ride the spec; id, employer kind, fee and dates stay the career save's.
            return (new Contract(0, (JobType)sortie.Job, EmployerKind.Broker, sortie.Threat, 0, 0, 0, sortie.Seed, spec.Chapter,
                EmployerFaction: sortie.Employer, TargetFaction: sortie.Target, Support: sortie.Support, DoubleCross: sortie.DoubleCross,
                Event: (EventSortieKind?)sortie.Event), Math.Min(sortie.Wingmen, seated));
        }

        return null;
    }

    /// <summary>A contract and its wingmen as the plain values a launch spec carries, with no seats.</summary>
    public static CareerSortieSpec SortieOf(Contract contract, int wingmen) =>
        new((int)contract.Job, contract.Threat, contract.Seed, wingmen, Livery: Factions.Shipped.Of(contract.TargetFaction)?.Livery, Target: contract.TargetFaction,
            Employer: contract.EmployerFaction, Support: contract.Support, DoubleCross: contract.DoubleCross, Event: (int?)contract.Event);

    /// <summary>A flight check's <paramref name="order"/> as the launch spec: its contract and wingmen,
    /// and a seat per ordered plane of <paramref name="career"/> with its damage, loads and pilot. After
    /// them come the order's spares, the captain's for a relaunch (decision 15). A base defence also
    /// carries the zeppelin's gunner and its gun deck's and gas cells' factors.</summary>
    public static CareerSortieSpec SortieOf(SortieOrder order, CareerState career)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(career);
        // B11: the rival of the moored port's region bearing the deepest grudge, from the line up.
        var rival = career.Rivals.All.Where(r => r.Home == career.Moored.Region && r.Grudge >= career.Tunes.RivalGrudgeLine)
            .OrderByDescending(r => r.Grudge).FirstOrDefault();
        var sortie = SortieOf(order.Contract, order.Wingmen);
        var kind = order.Contract.Job == JobType.Defence ? career.PendingDefenceKind : DefenceKind.Ambush;
        // B15: the collectors' firm or the hunt's law flies the defence, in its livery; the career's contract names neither.
        if (DefenceFaction(kind, career.PendingDefence ?? career.Moored, career.HeatRegion, order.Contract.Seed) is { } party)
        {
            sortie = sortie with { Target = party, Livery = Factions.Shipped.Of(party)?.Livery };
        }

        return sortie with
        {
            Heat = career.Heat,
            Fame = career.Fame,
            Rival = rival?.Faction,
            Grudge = rival?.Grudge ?? 0,
            // B12: the roster ace a bounty or duel hunts, and the one leading the rival's flight should it come.
            // B15: the hunt's law ace, minted for its nation when it has none.
            Ace = kind == DefenceKind.Hunt && sortie.Target is { } law ? career.Rivals.LawAce(law, career.Week, career.Tunes)?.Spec
                : career.Rivals.Target(order.Contract, career.Week)?.Spec,
            RivalAce = career.Rivals.Flying(rival?.Faction, career.Week, order.Contract.Seed)?.Spec,
            Seats = order.Seats.Concat(order.Spares)
                .Select(s => SeatOf(career.Planes[s.Plane], s.Plane, s.Fit()) with { Pilot = s.Pilot }).ToList(),
            Defence = order.Contract.Job == JobType.Defence
                ? new CareerDefenceSpec(career.GunnerSkill, career.GunDeckFactor, career.GasCellsHullFactor, career.GasCellsSealRate, (int)kind)
                : null,
            // The hidden count reads no weather, so no table is loaded here.
            Shown = career.Reveals(ContractModifiers.Roll(order.Contract, CareerWeather.None, career.Tunes).Hidden),
            Traitor = career.Turncoat(order),
            // B16: a pilot duel's opponent and a mutiny's deserters, each in the gang plane it takes, at its wear.
            Rebels = career.EventRebels.Select(r => SeatOf(career.Planes[r.Plane], r.Plane, null) with { Pilot = SortieOrder.PilotOf(r.Member, career.Tunes) }).ToList(),
        };
    }

    /// <summary>Who flies a base defence of <paramref name="kind"/> at <paramref name="port"/> (B15), null for an ambush's
    /// raiders. The collectors are a security company drawn on the contract's <paramref name="seed"/>. The hunt is the port's
    /// law, else the law of a lawful port in <paramref name="heatRegion"/>, else none. Provisional, the user to confirm.</summary>
    public static string? DefenceFaction(DefenceKind kind, Port port, CareerRegion? heatRegion, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(port);
        if (kind == DefenceKind.Collectors)
        {
            var firms = Factions.Shipped.All.Where(f => f.Kind == FactionKind.SecurityCompany).ToList();
            return firms.Count == 0 ? null : firms[CareerDice.For(seed, CollectorsStream).Range(0, 0, firms.Count - 1)].Id;
        }

        return kind != DefenceKind.Hunt ? null
            : Heat.Lawful(port, Factions.Shipped) ? port.Nation
            : CareerPorts.All.FirstOrDefault(p => p.Region == heatRegion && Heat.Lawful(p, Factions.Shipped))?.Nation;
    }

    /// <summary>The gang's broadside scatter in degrees on a base defence: the tunes' scatter at
    /// gunner skill 0, cut by <see cref="CareerTunes.GunnerScatterCutPerSkill"/> per point (decision 20).</summary>
    public static float BroadsideScatter(int gunnerSkill, CareerTunes tunes) =>
        tunes.GunDeckScatterDeg * (float)Math.Max(0.0, 1.0 - (tunes.GunnerScatterCutPerSkill * Math.Clamp(gunnerSkill, 0, CrewMember.MaxSkill)));

    /// <summary>The broadside's re-fire delay on a base defence: the record's over the gun deck's
    /// factor. A better deck fires its same guns more often.</summary>
    public static float BroadsideDelay(float recordDelay, double gunDeckFactor) =>
        recordDelay / (float)Math.Max(1e-3, gunDeckFactor);

    /// <summary>Plane <paramref name="index"/> of a career as the seat a flight check hands the
    /// sortie: its build, zone damage, damaged parts and skins, with <paramref name="fit"/> loaded.</summary>
    public static CareerSeatSpec SeatOf(PlaneInstance plane, int index, LoadoutChoice? fit) =>
        new(index, plane.Build, Enum.GetValues<ArmourZone>().Select(plane.ZoneDamage).ToArray(), (int)plane.DamagedParts, fit,
            ShippedSkins: plane.ShippedSkins);

    /// <summary>The seats a new gang flies: each starting plane that can fly, in its starting wear,
    /// under the captain and the default pilots. Its guns load slug and its pylons
    /// nothing, since a new hold has no rockets (decision 36).</summary>
    public static IReadOnlyList<CareerSeatSpec> FreshGangSeats(StockLoadouts? stock)
    {
        var tunes = CareerTunes.Default;
        var gang = CareerState.New("flag", 0, tunes.StartingAirframes.Select((airframe, i) =>
            CareerState.Starter(airframe, i, stock?.ForModel(StockAirframes.Node(airframe)))), tunes);
        var noRockets = new LoadoutChoice();
        for (int pylon = 1; pylon <= LoadoutChoice.MaxPylon; pylon++)
        {
            noRockets.SetPylon(pylon, LoadoutChoice.None);
        }

        var fit = gang.Planes.Select((plane, i) => (plane, i)).Where(p => SortieOrder.Offered(p.plane)).ToList();
        var fliers = SortieOrder.DefaultPilots(gang, fit.Skip(1).Select(p => p.i).ToList()).Prepend(gang.Captain.Id).ToList();
        return fit.Select((p, seat) => SeatOf(p.plane, p.i, noRockets) with
        {
            Pilot = gang.Crew.FirstOrDefault(c => c.Id == fliers[seat]) is { } flier ? SortieOrder.PilotOf(flier) : null,
        }).ToList();
    }

    /// <summary>A <c>--career-seed=</c> launch seated in <see cref="FreshGangSeats"/>, the captain in
    /// seat 0's plane over any <c>--plane=</c>. Any other launch, or one already seated, unchanged.
    /// <paramref name="stock"/> is read only for a seed launch.</summary>
    public static SessionSpec SeatFreshGang(SessionSpec spec, Func<StockLoadouts?> stock)
    {
        if (spec.CareerSeed is not { } seed || spec.CareerSortie != null)
        {
            return spec;
        }

        var seats = FreshGangSeats(stock());
        var seated = spec.WithCareerSortie(SortieOf(ContractBoard.FirstOffer(seed), SeedWingmen) with { Seats = seats });
        return seats.Count == 0 ? seated
            : seated.WithSeatedAircraft(StockAirframes.Node(seats[0].Build.Airframe), seats[0].Build, seats[0].Fit);
    }

    /// <summary>A wingman's nine original stats from its pilot by the decision 4 table, each at its
    /// skill's own rating. Gunnery sets DeadEye and QuickDraw; Airmanship NaturalTouch, SteadyHand and
    /// DareDevil; Nerve SixthSense, StunRecovery and Constitution. Talker is a tune. A
    /// Gunslinger adds its tunes to DeadEye and QuickDraw, capped at 9. Teamwork feeds no stat.</summary>
    public static AiSkillVector SkillsOf(CareerPilotSpec pilot, CareerTunes tunes)
    {
        int Skill(PilotSkill skill, int bonus = 0) => Math.Clamp(pilot.Skills[(int)skill] + bonus, 0, 9);
        bool gunslinger = ((PilotTraits)pilot.Traits).HasFlag(PilotTraits.Gunslinger);
        return new AiSkillVector
        {
            DeadEye = Skill(PilotSkill.Gunnery, gunslinger ? tunes.GunslingerDeadEyeBonus : 0),
            QuickDraw = Skill(PilotSkill.Gunnery, gunslinger ? tunes.GunslingerQuickDrawBonus : 0),
            NaturalTouch = Skill(PilotSkill.Airmanship),
            SteadyHand = Skill(PilotSkill.Airmanship),
            DareDevil = Skill(PilotSkill.Airmanship),
            SixthSense = Skill(PilotSkill.Nerve),
            StunRecovery = Skill(PilotSkill.Nerve),
            Constitution = Skill(PilotSkill.Nerve),
            Talker = tunes.PilotTalker,
        };
    }

    /// <summary>The sites of <paramref name="chapter"/> over its campaign missions and its Instant
    /// Action mission, before the land filter. <paramref name="chapterZrdr"/> is its reader scope.</summary>
    public static SiteCatalogue HarvestSites(string chapter, ZrdrSet root, ZrdrSet chapterZrdr, Func<string, string, ZrdrSet> missionZrdr) =>
        SiteCatalogue.Harvest(chapterZrdr, CampaignSequence.Load(root)
            .Where(m => string.Equals(m.ChapterFolder, chapter, StringComparison.OrdinalIgnoreCase))
            .Select(m => m.MissionFolder.ToUpperInvariant())
            .Append(HostMission)
            .Select(mission => (mission, missionZrdr(chapter, mission)))
            .ToList());

    /// <summary>The director for a career launch, or null outside one. A catalogue or spec that
    /// cannot be built warns and flies without a sortie, as a failed <c>--ia=</c> load does. The
    /// harvest reads each campaign mission through <paramref name="missionZrdr"/>.</summary>
    public static CareerDirector? TryCreate(SessionSpec spec, ZrdrSet root, ZrdrSet chapter, Func<string, string, ZrdrSet> missionZrdr)
    {
        if (ContractFor(spec) is not { } launch)
        {
            return null;
        }

        var (contract, wingmen) = launch;
        string world = spec.Chapter;
        // B12: a --career-seed= launch hunts the roster ace a fresh career of that seed would.
        var ace = spec.CareerSortie?.Ace
            ?? (spec.CareerSeed is { } careerSeed ? Rivals.Roll(careerSeed, Factions.Shipped, AceNames.Shipped, CareerTunes.Default).Target(contract, 0)?.Spec : null);
        MissionSpec? mission;
        SiteCatalogue catalogue;
        ZeppelinDef? hull = null;
        ZeppelinDef? client = null;
        ZeppelinDef? enemy = null;
        GeneratedWorld.Grid? grid = null;
        try
        {
            // A generated world's sites come from its own ground: the borrowed chapter's nets, starts
            // and zeppelins stand over ground it no longer has. Its zeppelin records are re-placed over
            // that ground (A20). A strike's base is pinned in both.
            grid = spec.GeneratedSeed is { } desert ? GeneratedSites.Desert(desert, contract, spec.GeneratedCoast) : null;
            var chapterSites = HarvestSites(world, root, chapter, missionZrdr);
            var harvested = grid != null ? GeneratedSites.From(grid, hulls: chapterSites.Zeppelins) : chapterSites;
            catalogue = grid != null ? harvested : CareerLandSites.Load().OnLand(world, harvested);
            mission = Generate(world, contract, catalogue, wingmen, contract.Job is JobType.Bounty or JobType.Duel ? AceNames.Load() : null, ace,
                (DefenceKind)(spec.CareerSortie?.Defence?.Kind ?? 0));
            Log.Info("core", $"career: {(spec.GeneratedSeed is { } over ? $"generated {GeneratedWorld.Biome} {over} over {world}" : world)} catalogue: {catalogue.Routes.Count} routes, {catalogue.GroundCandidates.Count} of {harvested.GroundCandidates.Count} ground candidates on land, {catalogue.Spawns.Count} mission starts, {catalogue.Zeppelins.Count} zeppelin starts");
            if (mission?.Zeppelin is { } moored)
            {
                hull = Zeppelins.Load(missionZrdr(world, moored.Mission)).FirstOrDefault(d => d.Node.Equals(moored.Node, StringComparison.OrdinalIgnoreCase));
                Log.Info("core", $"career: near the {world} mooring, the gang's {moored.Node} from {moored.Mission} at ({moored.Position.X:0},{moored.Position.Y:0},{moored.Position.Z:0}){(hull == null ? ", but its record cannot be read: no zeppelin" : "")}");
            }

            if (mission?.Client is { } guarded)
            {
                client = Zeppelins.Load(missionZrdr(world, guarded.Mission)).FirstOrDefault(d => d.Node.Equals(guarded.Node, StringComparison.OrdinalIgnoreCase));
                Log.Info("core", $"career: the client's {guarded.Node} from {guarded.Mission} at ({guarded.Position.X:0},{guarded.Position.Y:0},{guarded.Position.Z:0}){(client == null ? ", but its record cannot be read: no hull to defend" : "")}");
            }

            if (mission?.EnemyZeppelin is { } target)
            {
                // IA1's record authors no targets, so its broadside would never fire on its own.
                enemy = Zeppelins.Load(missionZrdr(world, target.Mission)).FirstOrDefault(d => d.Node.Equals(target.Node, StringComparison.OrdinalIgnoreCase)) is { } record
                    ? record with { Targets = new[] { "player" } }
                    : null;
                Log.Info("core", $"career: the {CareerBriefing.Title(contract.Job).ToLowerInvariant()}'s {target.Node} from {target.Mission} at ({target.Position.X:0},{target.Position.Y:0},{target.Position.Z:0}) on net {target.Net}{(enemy == null ? ", but its record cannot be read: nothing to bring down" : "")}");
            }
        }
        catch (Exception e)
        {
            Log.Warn("core", $"career: cannot harvest {world}'s sites ({e.Message}), flying without a sortie");
            return null;
        }

        if (mission == null)
        {
            Log.Warn("core", $"career: {world} cannot host a {contract.Job}, flying without a sortie");
            return null;
        }

        // ponytail: a mutiny flies the deserters a plane was left for (B16); the flight check's seatless briefing counts the tunes' most.
        if (mission.Event == EventSortieKind.Mutiny)
        {
            int rebels = spec.CareerSortie?.Rebels?.Count ?? 0;
            mission = mission with { Enemies = mission.Enemies.Where(e => e.Rebel < rebels).ToList() };
        }

        // A generated stage flies its borrowed chapter, not the contract's world, and the sky reads the weather folder there.
        var modifiers = ContractModifiers.Roll(spec.GeneratedSeed != null ? contract with { Chapter = world } : contract, CareerWeather.Load(), CareerTunes.Default);
        int shown = spec.CareerSortie?.Shown ?? 0;
        var sky = spec.CareerSortie;
        mission = MissionGenerator.WithThirdParties(Lifted(mission, grid, modifiers.Ambush, contract.TargetFaction),
            contract, sky?.Heat ?? 0, sky?.Rival, sky?.Grudge ?? 0, sky?.Fame ?? 0,
            rivalAce: sky?.RivalAce is { } lead ? RolledAce.Of(lead, CareerTunes.Default) : null) with
        {
            WeatherMission = modifiers.Weather?.Mission,
            Bonuses = modifiers.Bonuses,
            RevealedBonuses = modifiers.BonusesShown(shown).Count,
            AmbushRevealed = modifiers.AmbushShown(shown),
        };
        if (contract.Event == EventSortieKind.CameraPlane)
        {
            mission = MissionGenerator.WithCameraPlane(mission);
            Log.Info("core", $"career: the studio's camera plane flies with the gang");
        }

        if (modifiers.DoubleCross)
        {
            mission = MissionGenerator.WithDoubleCross(mission, contract.EmployerFaction) with { DoubleCrossRevealed = modifiers.DoubleCrossShown(shown) };
            Log.Info("core", $"career: a double-cross by {contract.EmployerFaction} of {mission.ThirdParties.Count(f => f.Wave == EnemyWave.DoubleCross)} aircraft, held until the primary ({(mission.DoubleCrossRevealed ? "revealed" : "hidden")})");
        }

        // Third parties, the camera plane and a double-cross take the lifted start's height over ground of their own.
        mission = Lifted(mission, grid, ambush: false);
        string from = spec.CareerSeed is { } flag ? $"--career-seed={flag}" : "the menu";
        Log.Info("core", $"career: {contract.Job} threat {contract.Threat} seed {contract.Seed} from {from}: {mission.Enemies.Count} enemies ({mission.Enemies.Count(e => e.Wave == EnemyWave.Reserve)} in reserve), {mission.Targets.Count} targets, {mission.WingmanSeats} wingmen, start ({mission.PlayerStart.X:0},{mission.PlayerStart.Y:0},{mission.PlayerStart.Z:0}) heading {mission.PlayerHeadingDeg:0}");
        foreach (string line in CareerBriefing.Lines(mission))
        {
            Log.Info("core", $"career briefing: {line}");
        }

        for (int i = 0; i < mission.Bonuses.Count; i++)
        {
            Log.Info("core", $"career: bonus {CareerBriefing.Bonus(mission.Bonuses[i])} ({(i < mission.RevealedBonuses ? "revealed" : "hidden")})");
        }

        if (modifiers.Ambush)
        {
            Log.Info("core", $"career: ambush of {mission.Enemies.Count(e => e.Wave == EnemyWave.Ambush)} aircraft ({(mission.AmbushRevealed ? "revealed" : "hidden")})");
        }

        foreach (var party in mission.ThirdParties.Where(f => f.Wave == EnemyWave.Third).GroupBy(f => (f.Team, f.Faction, f.Arrives)))
        {
            Log.Info("core", $"career: a third party of {party.Count()} aircraft on team {party.Key.Team}, {party.Key.Faction ?? "no faction"}, joining at {party.Key.Arrives:0} s");
        }

        if (spec.CareerSortie?.Defence is { Kind: > 0 } held)
        {
            Log.Info("core", $"career: a {(DefenceKind)held.Kind} base defence flown by {contract.TargetFaction ?? "no faction"}{(mission.EnemyZeppelin is { } navy ? Log.Format($", the navy's {navy.Node} holding at ({navy.Position.X:0},{navy.Position.Y:0},{navy.Position.Z:0})") : "")}{(mission.Ace is { } law ? $", led by the law's ace {law.Name}" : "")}");
        }

        return new CareerDirector(spec, contract, mission, catalogue)
        {
            GangHull = hull,
            ClientHull = client == null ? null : client with { NumHealthyRequired = ClientRequired(client.Healthy.Count) },
            EnemyHull = enemy,
        };
    }

    /// <summary><paramref name="mission"/> with its rolled ambush in <paramref name="target"/>'s planes when <paramref name="ambush"/>.
    /// On a generated stage its start and every aircraft are lifted clear of <paramref name="grid"/>'s ground (<see cref="GeneratedSites.Lift"/>).
    /// A chapter stage, with no grid, keeps the generator's heights.</summary>
    public static MissionSpec Lifted(MissionSpec mission, GeneratedWorld.Grid? grid, bool ambush, string? target = null)
    {
        MissionSpec Up(MissionSpec m) => grid == null ? m : GeneratedSites.Lift(m, grid);

        // Lifted before the ambush is added too, so it waits above the lifted start.
        return ambush ? Up(MissionGenerator.WithAmbush(Up(mission), target: target)) : Up(mission);
    }

    /// <summary>How many of a client hull's gas bags must stand (phase 4 decision 13). It is lost when
    /// half its bags, rounded up, are down, on every world, whatever its record's <c>num_healthy_required</c>.</summary>
    public static int ClientRequired(int bags) => Math.Min(bags, bags - ((bags + 1) / 2) + 1);

    /// <summary>Whether a ground defence is lost: more than <see cref="CareerTunes.GroundDefenceLossShare"/> of its
    /// <paramref name="buildings"/> are <paramref name="down"/>, flak not counted (B19). A site with none standing is never lost.</summary>
    public static bool SiteLost(int buildings, int down, CareerTunes tunes) =>
        buildings > 0 && down > buildings * tunes.GroundDefenceLossShare;

    /// <summary>The player left through the pause menu: the sortie ends paying for the objectives met
    /// so far. Without the primary it is a failure. The damage taken and the stock fired count.
    /// On the way home it leaves at once, the planes ferried. Nothing otherwise once it has ended.</summary>
    public void Quit()
    {
        if (_homeward)
        {
            _flyOut = 0f;
            Hand(hooked: false);
            return;
        }

        Finish(captainDown: false, quit: true);
    }

    /// <summary>Whether the reserve comes in now. A timed reserve comes at its delay or once the first
    /// wave is all down, whichever is first. The others are the first target destroyed and, on a base
    /// defence, half the first wave down.</summary>
    internal static bool ReserveDue(MissionSpec mission, float elapsed, bool firstWaveDown, bool targetDown, bool firstWaveHalfDown = false) =>
        mission.ReserveTrigger switch
        {
            ReserveTrigger.TimeElapsed => elapsed >= mission.ReserveDelaySeconds || firstWaveDown,
            ReserveTrigger.HalfFirstWaveDown => firstWaveHalfDown || firstWaveDown,
            _ => targetDown,
        };

    /// <summary>Why a downed captain is offered no relaunch (decision 15), or null when one is. The
    /// refusals: a duel, no gang zeppelin, the one relaunch used, no fit spare, a badly hurt roll at the down.</summary>
    internal static string? RelaunchRefusal(bool zeppelin, bool used, int spares, InjuryOutcome injury, bool duel = false) =>
        duel ? "a duel allows no relaunch"
        : !zeppelin ? "no zeppelin on the map"
        : used ? "the relaunch is used"
        : spares == 0 ? "no fit spare plane aboard"
        : injury >= InjuryOutcome.BadlyHurt ? "the captain is badly hurt"
        : null;

    /// <summary>The hull <paramref name="def"/> builds for <paramref name="site"/>. A generated site's own route (A20) moves
    /// the record onto it, never its net over the borrowed chapter's old ground. A chapter's site keeps the record's pose.</summary>
    internal static CareerHull Placed(ZeppelinDef def, int team, Vector3? seat, ZeppelinSite? site) =>
        site is { Route: { } route } own
            ? new CareerHull(def with { Position = own.Position, YawDeg = own.YawDeg, Net = own.Net }, team, seat, NetOf(route))
            : new CareerHull(def, team, seat);

    /// <summary>The AI aircraft of engine team <paramref name="team"/> down so far, the contract's enemies and the third parties alike.</summary>
    internal int DownsOf(int team) => _teamDowns.GetValueOrDefault(team);

    /// <summary>The hookup cutscene's mission-complete code. On the way home it ends the sortie with
    /// no ferry fee, the fade running over the film's last frame; anything else ignores it.</summary>
    internal void HookUp()
    {
        // B13: hooked up out of a double-cross, the sortie ends won with the employer's flight still up.
        if (!_homeward && HookOpen)
        {
            Finish(captainDown: false);
        }

        if (!_homeward)
        {
            return;
        }

        LeavingOnHook = true;
        _flyOut = FlyOutFadeSeconds;
        Log.Info("core", $"career: the captain hooked up on the zeppelin after {_elapsed:0.0} s, no ferry fee");
        Hand(hooked: true);
    }

    /// <summary>Launches <paramref name="plane"/> from the gang zeppelin the way CM01's opening does.
    /// The launch doors open and the trapeze (<see cref="Trapeze"/>) rides it through the hangar on
    /// <c>gi_player1</c> and drops it on <c>gi_player2</c>. It then flies level towards the start at
    /// its spawn speed, or <paramref name="dropSpeed"/>, as CM01 hands back. A world without the
    /// scripts only hangs it <see cref="CareerTunes.TrapezeHangSeconds"/>. Each call replays the
    /// launch from its first frame. False with no trapeze; a plane moved off it is not dropped.</summary>
    internal bool HangOnTrapeze(FlightController plane, float? dropSpeed = null)
    {
        if (Trapeze == null || _hull == null)
        {
            return false;
        }

        if (Trapeze.Name != LaunchCarriage)
        {
            var carriage = new Node3D { Name = LaunchCarriage };
            _hull.AddChild(carriage);
            carriage.GlobalPosition = Trapeze.GlobalPosition;
            Trapeze = carriage;
        }

        // The definition's script for one of its objects (its root's by default), played on target.
        // The drop's camera is the last of its two, gi_cam4b, the branch it takes 70 % of the time.
        Mech3.Anim.ScriptPlayback? Script(string anim, Node3D target, string? objectName = null, bool last = false)
        {
            var def = _world?.DefsFor(anim).FirstOrDefault(d => d.Archive != null);
            var scripts = def?.SiScriptIds.Select(id => def.Archive!.Script(id)).Where(s => s?.ObjectName == (objectName ?? def.Name)).ToList();
            var script = last ? scripts?.LastOrDefault() : scripts?.FirstOrDefault();
            return script == null ? null : new Mech3.Anim.ScriptPlayback(_world!, target, script);
        }

        // One carriage: a plane still riding it is let go where it hangs, its episode handed back.
        EndFilm();
        foreach (var earlier in _hanging.Where(h => h.Plane != plane && h.Plane.Held))
        {
            earlier.Plane.ReleaseHeld(Vector3.Zero);
        }

        _hanging.Clear();
        bool dropOnly = plane.Stats?.NodeName is { } airframe && DropOnlyAirframes.Contains(airframe, StringComparer.OrdinalIgnoreCase);
        // The drop first: each playback poses the carriage at its first frame as it is made.
        var drop = Script(LaunchDrop, Trapeze);
        var carry = drop == null || dropOnly ? null : Script(LaunchCarry, Trapeze);
        // A drop-only plane waits under the doors for their run, the hold CM01's earlier scene gives it.
        float hang = drop == null ? CareerTunes.Default.TrapezeHangSeconds : (carry == null ? LaunchDoorsSeconds : LaunchCarrySeconds) + LaunchDropSeconds;
        var at = Trapeze.GlobalPosition;
        // The hand-back flies level towards the flight's own start: C3's hull heading points at a hillside.
        var toStart = new Vector3(Mission.PlayerStart.X - at.X, 0f, Mission.PlayerStart.Z - at.Z);
        float speed = dropSpeed ?? plane.WorldVelocity.Length();
        _launchSpeed = _launchSpeed > 0f ? _launchSpeed : speed;
        var leave = (toStart.LengthSquared() > 1f ? toStart.Normalized() : EnemyGenerators.DropDirection(Trapeze.GlobalTransform.Basis, null)) * speed;
        if (_world != null)
        {
            // A relaunch can come while the last drop's doors still close, which would fight the opening.
            _world.StopWithin(_hull, LaunchDoorsClose);
            int doors = _world.PlayWithin(_hull, LaunchDoorsOpen).Count;
            // gi_1stperson shows the hangar's interior and hides the hookup crane.
            foreach (var (node, active) in new[] { ("interior", true), ("pzhookup_crane", false) })
            {
                foreach (var part in _world.FindNodes(node, _hull))
                {
                    _world.SetTargetActive(part, active);
                }
            }

            // The hangar's four lamps, which the hookup film lights with the interior it shows. A replay
            // restarts the looping definition rather than stacking a second run.
            _world.StopWithin(_hull, HangarLights);
            int lamps = _world.PlayWithin(_hull, HangarLights).Count;
            Log.Info("core", $"career: the gang's hull opens its launch doors ({doors} definition(s)), lights its hangar ({lamps}), launch scripts {(carry != null ? "ride and drop" : drop != null ? "drop only" : "missing")}");
        }

        plane.Held = true;
        plane.PlaceHeld(at, drop == null ? at + leave : at - Trapeze.GlobalBasis.Z);
        TrapezeHang = hang;
        _hanging.Add((plane, at, carry, drop, 0f, hang, leave));
        if (drop != null && _world != null && BeginLaunchFilm?.Invoke() == true)
        {
            // CM01's film around the ride. generic_intro parents camera1 under the hull and calls the
            // letterbox; gi_1stperson and gi_playerdrop fly camera1 on gi_cam3 and gi_cam4b. The
            // host's restore takes camera1 home.
            _filmed = true;
            if (_world.FindNodes(CutsceneController.CameraNode).FirstOrDefault() is { } camera)
            {
                AnimRuntime.Reparent(camera, _hull);
                _dropCamera = Script(LaunchDrop, camera, CutsceneController.CameraNode, last: true);
                _carryCamera = carry == null ? null : Script(LaunchCarry, camera, CutsceneController.CameraNode);
            }

            int bars = _world.Play(LaunchBars).Count;
            _hookOut = false;
            Log.Info("core", $"career: the launch plays as a film, camera {(_carryCamera != null ? "gi_cam3 then gi_cam4b" : _dropCamera != null ? "gi_cam4b" : "missing")}, {bars} letterbox definition(s)");
        }

        Log.Info("core", $"career: {plane.Name} hangs on the trapeze at ({at.X:0},{at.Y:0},{at.Z:0}), dropping in {hang:0.##} s");
        return true;
    }

    /// <summary>The sortie's aircraft: the wingmen around the captain and every enemy, the reserve
    /// built inert. Called where the Instant Action actors are built, once the human field stands.
    /// Returns the build-summary suffix.</summary>
    internal string BuildActors(InstantActionDirector.ActorBuildInputs inputs)
    {
        _rigs = inputs.Rigs;
        foreach (var rig in _rigs)
        {
            if (rig.Controller is { } pilot)
            {
                // No respawn on a live aircraft: the sortie ends with the captain.
                pilot.Rule = RespawnRule.Campaign;
            }
        }

        // ponytail: seat 0 is the first human's; a second splitscreen human flies uncounted, outside the gang.
        if (Seats.Count > 0 && _rigs.Count > 0 && _rigs[0].Controller is { } captain)
        {
            _captainPlane = new GangPlane(Seats[0], captain);
            _gang.Add(_captainPlane);
        }

        int wingmen = BuildWingmen(inputs);
        var livery = _session.CareerSortie?.Livery is { } militia ? MilitiaScheme(inputs, militia) : null;
        Log.Info("core", $"career: the enemies fly {_session.CareerSortie?.Livery ?? "no faction"}'s livery ({(livery == null ? "shipped skins" : "militia paint")})");
        foreach (var flight in Mission.Enemies)
        {
            SpawnEnemy(inputs, flight, livery);
        }

        // B11: each third party in its own faction's livery, shipped skins for none.
        var liveries = new Dictionary<string, PaintScheme?>();
        foreach (var flight in Mission.ThirdParties)
        {
            string? own = Factions.Shipped.Of(flight.Faction)?.Livery;
            if (own != null && !liveries.ContainsKey(own))
            {
                liveries[own] = MilitiaScheme(inputs, own);
            }

            SpawnEnemy(inputs, flight, own == null ? null : liveries[own]);
        }

        int reserve = _enemies.Count(e => e.Flight.Wave == EnemyWave.Reserve);
        Log.Info("core", $"career: {wingmen} wingmen, {_enemies.Count} of {Mission.Enemies.Count} enemies spawned ({reserve} reserve, inert), team={InstantActionRuntime.EnemyTeam}, {_third.Count} of {Mission.ThirdParties.Count} third-party aircraft");
        return $" + career sortie ({_enemies.Count} enemies, {wingmen} wingmen{(_third.Count > 0 ? $", {_third.Count} third-party" : "")})";
    }

    /// <summary>Stands the spec's targets in the built world as copies of world models, placed over
    /// the world's ground. The flak on them is adopted and woken. Called once the world emplacements
    /// stand. It also keeps the ground probe each enemy down reads. Returns the build-summary suffix.</summary>
    internal string PlaceTargets(AnimRuntime? world, SceneBuilder? scene, GameZ gamez, TurretEmplacementRuntime? guns, IWorldQuery query, Node3D? canopy = null)
    {
        _ground = scene != null ? WorldGroundProbe.ForScene(query, scene) : null;
        if (Mission.Targets.Count == 0)
        {
            return "";
        }

        if (world?.WorldRoot is not { } parent || scene == null)
        {
            Log.Warn("core", $"career: no built world to place {Mission.Targets.Count} targets in");
            return "";
        }

        var placement = GroundPlacer.Place(Mission, _ground!);
        foreach (var dropped in placement.Dropped)
        {
            Log.Info("core", $"career: {dropped.Prefab} at ({dropped.X:0},{dropped.Z:0}) dropped, no ground fit for it nearby");
        }

        var clutter = parent.GetNodeOrNull<Node3D>("clutter");
        foreach (var placed in placement.Placed)
        {
            if (PlaceCopy(placed, SiteTeam, world, parent, scene, gamez, guns) is { } target)
            {
                _targets.Add(target);
                // Plants growing through a placed building read as a mistake. The crater cull clears them.
                // ponytail: a live vegetation rebake mid-sortie rebuilds the canopy and its crowns return.
                float clear = GroundPlacer.Footprint(placed.Prefab, CareerTunes.Default) + VegetationClearance;
                var circle = CraterShape.At(placed.Position, radius: clear);
                int cleared = ClutterCull.Destroy(clutter, circle) + ClutterCull.Destroy(canopy, circle);
                Log.Info("core", $"career: cleared {cleared} plant(s) within {clear:0} m of {placed.Prefab}");
            }
        }

        if (!_targets.Any(t => t.Prefab != MissionGenerator.FlakPrefab))
        {
            // ponytail: the sortie still flies but cannot be won; the generator retrying another cluster is the upgrade.
            Log.Warn("core", $"career: every strike target was dropped, the primary cannot be met");
        }

        return $" + {_targets.Count} career targets";
    }

    /// <summary>The strike's supply dumps as objective sites on every pane's Enemy cycle, marked as
    /// the enemy's and dropped from the cycle once destroyed. A near sortie adds the hookup cone's
    /// wide end (<see cref="DockSite"/>), the gang's, shown while the way home is open. Null on a
    /// sortie with neither.</summary>
    internal ObjectiveSites? Sites(Messages messages)
    {
        var dumps = _targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab)
            .ToDictionary(t => t.Copy.GetParent().Name.ToString(), StringComparer.OrdinalIgnoreCase);
        var keys = dumps.Keys.ToList();
        if (GangHull != null)
        {
            keys.Add(DockSite);
        }

        if (CargoRaid)
        {
            keys.Add(BoardingSite);
        }

        if (keys.Count == 0)
        {
            return null;
        }

        return new ObjectiveSites(messages, MissionTargets.Objectives(keys), key => dumps.TryGetValue(key, out var t) ? t.Copy : null)
        {
            Sides = key => dumps.TryGetValue(key, out var t)
                ? new SiteSide(SiteTeam, "Supply Dump", "Defend", "Destroy", Shown: !t.Destroyed)
                : key == DockSite && DockEntry?.Invoke() is { } entry
                    ? new SiteSide(AimAssist.PlayerTeam, "Zeppelin Hookup", "Fly Through", "", Shown: HookOpen, At: entry)
                    : key == BoardingSite && BoardingPoint() is { } point
                        ? new SiteSide(AimAssist.PlayerTeam, "Boarding Hook", "Fly Through", "", Shown: _surrendered && _capture == null, At: point)
                        : null,
        };
    }

    /// <summary>Puts each gang plane's carried damage on it and counts its loaded stock. Posts every
    /// objective on each pane's HUD and ends the sortie on the captain's loss. The captain's cannon
    /// rounds count on <paramref name="projectiles"/> for the hit ratio, and its orders reach the
    /// wingmen. On a near sortie the wingmen drop from the gang zeppelin's cargo bay and the captain
    /// hangs on its trapeze, found in <paramref name="world"/>. Called last, once the aircraft, the
    /// hull and the targets stand.</summary>
    internal void Begin(ProjectilePool? projectiles = null, AnimRuntime? world = null)
    {
        _projectiles = projectiles;
        _world = world;
        if (GroundDefence && projectiles != null && world != null)
        {
            GateSiteFire(projectiles, world);
        }

        if (_rigs.Count > 0 && _rigs[0].Controller is { } shooter)
        {
            projectiles?.ScoredShooters.Add(shooter.PlayerIndex);
        }

        // Before the carried damage goes on: a launch respawns the plane, as the generator's does.
        if (GangHull != null && world?.FindNodes(GangHull.Node).FirstOrDefault() is { } hull)
        {
            _hull = hull;
            StowHull(world, hull);
            Trapeze = world.FindNodes(SiteCatalogue.TrapezeNode, hull).FirstOrDefault();
            CargoBay = world.FindNodes(SiteCatalogue.CargoBayNode, hull).FirstOrDefault();
            if (Defence)
            {
                ArmDefence(hull);
            }

            LaunchFromCargoBay();
            if (_rigs.Count > 0 && _rigs[0].Controller is { } hanging)
            {
                HangOnTrapeze(hanging);
            }
        }

        if (Guarding && ClientHull != null && world?.FindNodes(ClientHull.Node).FirstOrDefault() is { } client)
        {
            ArmClient(client);
        }

        if (EnemyHull != null && world?.FindNodes(EnemyHull.Node).FirstOrDefault() is { } target)
        {
            ArmAssault(target);
        }

        foreach (var plane in _gang)
        {
            Prepare(plane);
        }

        foreach (var objective in Mission.Objectives)
        {
            Post($"{(objective.Primary ? "PRIMARY" : "SECONDARY")}: {CareerBriefing.Objective(objective).ToUpperInvariant()}");
        }

        foreach (var bonus in Mission.Bonuses.Take(Mission.RevealedBonuses))
        {
            Post($"BONUS: {CareerBriefing.Bonus(bonus).ToUpperInvariant()}");
        }

        if (Mission.AmbushRevealed)
        {
            Post("RADIO: AMBUSH EXPECTED");
        }

        if (Mission.DoubleCrossRevealed)
        {
            Post("RADIO: DOUBLE-CROSS EXPECTED");
        }

        if (_third.Any(t => t.Flight.Camera))
        {
            Post("BONUS: KEEP THE STUDIO'S CAMERA PLANE FLYING");
        }

        if (_rigs.Count > 0 && _rigs[0].Controller is { } captain)
        {
            WireCaptain(captain);
        }
    }

    /// <summary>The captain orders the flight: each AI wingman obeys after its Teamwork delay. Attack
    /// my target names <paramref name="target"/>. The captain's HUD shows the order on its d-pad
    /// (<see cref="OrderPad"/>). Nothing happens once the sortie has ended.</summary>
    internal void Order(FlightOrder order, object? target)
    {
        if (Ending != null)
        {
            return;
        }

        int obeying = _orders.Give(order, _elapsed, target);
        Log.Info("core", $"career: the captain orders {order} at {_elapsed:0.0} s{(order == FlightOrder.AttackMyTarget ? $" on {TargetPool.TargetLabel(target)}" : "")}, {obeying} of {_orders.Count} wingmen to obey");
    }

    /// <summary>The captain shot an enemy down with <paramref name="weapon"/>, null for neither guns nor
    /// rockets. The enemy's down handler calls it; the unit tests call it with no aircraft.</summary>
    internal void CaptainKill(BonusWeapon? weapon)
    {
        _gunKill |= weapon == BonusWeapon.Guns;
        _rocketKill |= weapon == BonusWeapon.Rockets;
    }

    /// <summary>One sim step. It damages the parts in any gang zone a hit broke through and releases
    /// the reserve on its trigger. It marks objectives met and ends the sortie once all are. Once
    /// ended it only counts the fly-out down, the way home handing the result on at its end.
    /// SessionSimulation calls it in the mission phase.</summary>
    internal void Step(float dt)
    {
        if (Ending != null)
        {
            if (_homeward && FilmPlaying?.Invoke() == true)
            {
                return;
            }

            // The marker on the hookup cone, selected for the captain once its target pool offers it.
            if (_homeward && !_dockMarked && _rigs.Count > 0 && _rigs[0].Controller?.Targeting?.Select(DockSite) == true)
            {
                _dockMarked = true;
                Log.Info("core", $"career: the way home marks the hookup cone for the captain");
            }

            _flyOut = Math.Max(0f, _flyOut - dt);
            if (_homeward && _flyOut <= 0f)
            {
                Log.Info("core", $"career: the fly-out home ran out with no hookup");
                Hand(hooked: false);
            }

            return;
        }

        if (_offer != null)
        {
            StepOffer(dt);
            if (Ending != null)
            {
                return;
            }
        }

        StepTrapeze(dt);
        foreach (var plane in _gang)
        {
            BreakHitParts(plane);
        }

        _elapsed += dt;
        foreach (var obeyed in _orders.Due(_elapsed))
        {
            Obey(obeyed);
        }

        for (int i = 0; i < _wingmen.Count; i++)
        {
            Stand(i);
        }

        StepTraitor();
        if (Raid)
        {
            StepRaiders();
        }

        var dumps = _targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
        int down = dumps.Count(t => t.Destroyed);
        if (down > _dumpsDown)
        {
            _dumpsDown = down;
            Post(GroundDefence ? $"THE SITE LOSES A BUILDING, {dumps.Count - down} OF {dumps.Count} STANDING"
                : down < dumps.Count ? $"TARGET DESTROYED, {dumps.Count - down} OF {dumps.Count} LEFT" : "LAST TARGET DESTROYED");
        }

        // B19: the site is lost past the loss share, checked beside the client hull's loss.
        if (GroundDefence && SiteLost(dumps.Count, down, CareerTunes.Default))
        {
            Log.Info("core", $"career: the site loses {down} of {dumps.Count} buildings after {_elapsed:0.0} s, the ground defence is lost");
            Finish(captainDown: false, hullLost: true);
            return;
        }

        if (!ReserveReleased && ReserveDue())
        {
            ReleaseReserve();
        }

        if (!AmbushReleased && AmbushDue())
        {
            ReleaseAmbush();
        }

        ReleaseThirdParties();

        // Decision 17: a base defence is lost with the hull, by ZeppelinDamage's survivor rule.
        if (Defence && GangHull != null && _hulls?.IsDead(GangHull.Node) == true)
        {
            Log.Info("core", $"career: the gang's {GangHull.Node} falls after {_elapsed:0.0} s, the base defence is lost");
            Finish(captainDown: false, hullLost: true);
            return;
        }

        if (Guarding && ClientHull != null && _hulls?.IsDead(ClientHull.Node) == true)
        {
            Log.Info("core", $"career: the client's {ClientHull.Node} falls after {_elapsed:0.0} s, the {CareerBriefing.Title(Contract.Job).ToLowerInvariant()} is lost");
            Finish(captainDown: false, hullLost: true);
            return;
        }

        // B11, decision 12: destroying the transport takes nothing, so the raid ends with its primary unmet.
        if (CargoRaid && EnemyHull != null && _hulls?.IsDead(EnemyHull.Node) == true)
        {
            Log.Info("core", $"career: the transport {EnemyHull.Node} falls after {_elapsed:0.0} s, its cargo lost with it");
            Post("THE TRANSPORT FALLS, ITS CARGO LOST");
            Finish(captainDown: _offer != null);
            return;
        }

        if (_target != null && !_broadsideOpen && !_surrendered && _gang.Any(g => g.Aircraft.InPlay && g.Aircraft.WorldPosition.DistanceTo(_target.GlobalPosition) <= (EnemyHull!.CannonFireRange ?? 0f)))
        {
            _broadsideOpen = _hulls!.SetCannonsEngaged(EnemyHull!.Node, true, "the zeppelin assault, the flight in range");
            Post("THE ZEPPELIN OPENS ITS GUN PORTS");
        }

        if (_docking?.Step(dt) == true)
        {
            EndDocking();
        }

        StepPrize();
        for (int i = 0; i < Mission.Objectives.Count; i++)
        {
            var objective = Mission.Objectives[i];
            if (!_met.Contains(i) && IsMet(objective))
            {
                _met.Add(i);
                Post($"{(objective.Primary ? "PRIMARY" : "SECONDARY")} COMPLETE: {CareerBriefing.Objective(objective).ToUpperInvariant()}");
                Log.Info("core", $"career: objective met after {_elapsed:0.0} s: {CareerBriefing.Objective(objective)} ({(objective.Primary ? "primary" : "secondary")})");
            }
        }

        // B13: the employer turns on the gang once every primary is met.
        if (_crossAt == null && _third.Any(t => t.Flight.Wave == EnemyWave.DoubleCross)
            && Enumerable.Range(0, Mission.Objectives.Count).All(i => !Mission.Objectives[i].Primary || _met.Contains(i)))
        {
            ReleaseCross();
        }

        // An assault's hull down or a raid's boarding leaves nothing to fight for, so a secondary still open is lost with it.
        // A hunt's navy hull (B15) is no objective, so its defence ends on the raiders alone.
        if (((_met.Count == Mission.Objectives.Count && AmbushSettled()) || (EnemyHull != null && !Defence && _met.Any(i => Mission.Objectives[i].Primary))) && CrossSettled())
        {
            // The wingmen finishing it while the captain waits on the relaunch is still a down.
            Finish(captainDown: _offer != null);
        }

        // B16: a mutiny's deserters still flying at the escape time get away with their planes.
        if (Ending == null && Mission.Event == EventSortieKind.Mutiny && _elapsed >= CareerTunes.Default.DeserterEscapeSeconds)
        {
            Log.Info("core", $"career: the deserters still flying get away after {_elapsed:0.0} s");
            Post("THE DESERTERS GET AWAY");
            Finish(captainDown: _offer != null);
        }
    }

    // A route as the plain net a follower walks; its volumes stay the actor's own.
    private static AiNet NetOf(RouteSite route) => new()
    {
        Id = route.NetId,
        Name = route.Net,
        Nodes = route.Points.Select(p => new AiNetNode(p, Array.Empty<float>())).ToList(),
        Edges = route.Edges,
    };

    // Skill onto the three difficulty tiers: the two lowest fly the shipped default.
    private static int DifficultyOf(SkillTier skill) => skill switch
    {
        SkillTier.Ace => Difficulty.Hardest,
        SkillTier.Veteran => Difficulty.Hard,
        _ => Difficulty.Normal,
    };

    // Which zone a muzzle sits in, off its distance from the centreline; negative x is port.
    private static string ZoneOfMuzzle(float x) =>
        x < -CareerTunes.Default.FuselageHalfWidth ? "leftwing" : x > CareerTunes.Default.FuselageHalfWidth ? "rightwing" : "nose";

    // A raider's stock guns with every pylon on the tunes' ordnance. Only a DAMAGES_ZEPPELIN round
    // reaches a gas bag (ZeppelinDamage), and a stock fit could never bring the hull down.
    private static LoadoutChoice RaiderFit()
    {
        var fit = new LoadoutChoice();
        for (int pylon = 1; pylon <= LoadoutChoice.MaxPylon; pylon++)
        {
            fit.SetPylon(pylon, CareerTunes.Default.DefenceRaiderOrdnance);
        }

        return fit;
    }

    // A duel's ace: its stock guns and every pylon empty. A fit outranks the AI def's weapons block,
    // and the stock table under it keeps the guns.
    private static LoadoutChoice GunsOnlyFit()
    {
        var fit = new LoadoutChoice();
        for (int pylon = 1; pylon <= LoadoutChoice.MaxPylon; pylon++)
        {
            fit.SetPylon(pylon, LoadoutChoice.None);
        }

        return fit;
    }

    // A militia's pattern in its shipped colours, as an Instant Action wave is painted; null
    // keeps the shipped skins (Broadway Bomber names no pattern).
    private static PaintScheme? MilitiaScheme(InstantActionDirector.ActorBuildInputs inputs, string militia)
    {
        try
        {
            return MilitiaPaint.PatternFor(MilitiaPaint.PatternByMilitia(inputs.Zrdr, inputs.Messages), militia) is { } pattern
                ? inputs.LiveryResolver.CatalogScheme(inputs.Zrdr, pattern)
                : null;
        }
        catch (Exception e) when (e is InvalidOperationException or System.IO.IOException or KeyNotFoundException)
        {
            Log.Warn("core", $"career: cannot read the militia paint patterns ({e.Message}), {militia} flies its shipped skins");
            return null;
        }
    }

    // The rounds left stay unfired, so they return to the hold.
    private static void Silence(GangPlane plane, GunGroup gun)
    {
        plane.GunsLoaded[gun] -= gun.Ammo;
        gun.Ammo = 0;
    }

    private static string Stock<T>(Dictionary<T, int> fired, Func<T, string> name)
        where T : notnull =>
        fired.Count == 0 ? "none" : string.Join(", ", fired.Select(p => $"{name(p.Key)} x{p.Value}"));

    // The raiders go for the defended hull as a Zeppelin vs Zeppelin bot goes for the other hull
    // (ZvzBotObjective). That is a pursuer first, a gas bag while a torpedo can fire, else the hull's guns.
    // Left to the ranking alone they dogfight the gang and never launch a torpedo.
    private void StepRaiders()
    {
        string? node = Defence ? GangHull?.Node : ClientHull?.Node;
        int hull = _hulls == null || node == null ? -1
            : Enumerable.Range(0, _hulls.LiveCount).FirstOrDefault(i => _hulls.NodeAt(i) == node, -1);
        if (hull < 0)
        {
            return;
        }

        _raidParts.Clear();
        _hulls!.CollectHullParts(hull, _raidParts);
        _raidPursuers.Clear();
        foreach (var plane in _gang.Where(g => !g.IsSettled && g.Aircraft.InPlay && g.Aircraft.Team == AimAssist.PlayerTeam))
        {
            _raidPursuers.Add(new EnemyPilot(plane.Aircraft, plane.Aircraft.WorldPosition, plane.Aircraft.WorldVelocity, false));
        }

        foreach (var (_, raider) in _enemies)
        {
            if (!raider.InPlay || raider.Pilot?.Gunner is not { AutoTarget: true, Disengaged: false } gunner)
            {
                continue;
            }

            bool torpedo = GunnerAcquisition.GasbagOrdnanceReady(raider.Loadout, raider.Pilot.Rocketeer, raider.InfiniteAmmo);
            if (ZvzBotObjective.Pick(raider.WorldPosition, raider.NoseDirection, raider.Pilot.Machine?.AttackRange ?? 0f, torpedo,
                    _raidPursuers, _raidParts, gunner.Target, out string why) is { } target && !ReferenceEquals(target, gunner.Target))
            {
                gunner.OrderTarget(target);
                Log.Info("core", $"career: raider {raider.Name} {why}, {TargetPool.TargetLabel(target)}");
            }
        }
    }

    private int BuildWingmen(InstantActionDirector.ActorBuildInputs inputs)
    {
        if (Mission.WingmanSeats == 0 || _rigs.Count == 0 || _rigs[0].Controller is not { } lead)
        {
            return 0;
        }

        var fwd = -lead.GlobalTransform.Basis.Z;
        int spawned = 0;
        for (int i = 0; i < Mission.WingmanSeats && i + 1 < Seats.Count; i++)
        {
            // ponytail: a mod plane's build flies its stock parent's node here.
            var seat = Seats[i + 1];
            var slot = InstantActionRuntime.WingmanSlotFor(i);
            var pos = lead.WorldPosition + (fwd.Rotated(Vector3.Up, Mathf.DegToRad(slot.OffsetDeg)) * slot.MetresOut);
            var pilot = AiPilot.HoldingCourse(pos, pos + fwd);
            var paint = seat.ShippedSkins ? null : CustomPlaneBuild.PaintFor(seat.Build, CustomPlaneBuild.PatternName(seat.Build.PaintPattern));
            // The pilot's vector outranks the airframe's stats and the flat rating, and the player's
            // team takes no difficulty shift. ⚠ Still pass a rating: the gunner and mode machine are
            // built only when one resolves.
            AiSkillVector? skills = seat.Pilot is { } flier ? SkillsOf(flier, CareerTunes.Default) : null;
            var wingman = inputs.Spawn(new AiSpawn(StockAirframes.Node(seat.Build.Airframe), pos, pos + fwd, pilot, paint,
                AimAssist.PlayerTeam, ShippedSkins: seat.ShippedSkins, Fit: seat.Fit ?? new LoadoutChoice(), AttackRating: 5,
                Nitro: CustomPlaneBuild.HasNitrous(seat.Build), RosterSkills: skills, PilotName: slot.TitleKey, Build: seat.Build));
            if (wingman == null)
            {
                continue;
            }

            var plane = new GangPlane(seat, wingman);
            _gang.Add(plane);
            _wingmen.Add(plane);
            _orders.Add(seat.Pilot?.Skills[(int)PilotSkill.Teamwork] ?? 0, ((PilotTraits)(seat.Pilot?.Traits ?? 0)).HasFlag(PilotTraits.Hothead));

            // The campaign's netless wingman: the formation escort on the captain, which the
            // standing order (Stand) frees to fight.
            pilot.Escort = new AiEscort { Leader = lead };
            if (pilot.Gunner != null)
            {
                pilot.Gunner.PrimaryTargetName = "player";
            }

            // Constitution is the bail roll's rating, so Nerve decides whether this pilot bails.
            inputs.RegisterVoice(wingman, slot.AccentId, skills?.Talker, skills?.Constitution);
            spawned++;
        }

        return spawned;
    }

    // The ace wears its own militia's paint; every other enemy the target faction's livery, and a third
    // party its own. A third party joining later waits inert; one on the gang's team escorts the captain.
    private void SpawnEnemy(InstantActionDirector.ActorBuildInputs inputs, EnemyFlight flight, PaintScheme? livery)
    {
        if (flight.Rebel >= 0)
        {
            SpawnRebel(inputs, flight);
            return;
        }

        var start = new SpawnPoint(flight.Position, flight.HeadingDeg);
        var centre = new Vector3(Mission.Centre.X, flight.Position.Y, Mission.Centre.Z);
        var pilot = AiPilot.HoldingCourse(flight.Position, centre);
        if (flight.Route != null && _catalogue.Routes.FirstOrDefault(r => r.Net == flight.Route) is { } route)
        {
            pilot.Patrol = new AiNetFollower(NetOf(route), Rng.NewSystemRandom(Rng.Ai));
        }

        bool third = flight.Wave is EnemyWave.Third or EnemyWave.DoubleCross;
        int rating = 3 + (2 * (int)flight.Skill);
        var ace = AceOf(flight);
        var scheme = ace == null ? livery : MilitiaScheme(inputs, ace.Militia);
        var skills = ace?.Stats(CareerTunes.Default);
        var ai = inputs.Spawn(new AiSpawn(StockAirframes.Node(flight.Airframe), flight.Position,
            flight.Position + start.Forward, pilot, scheme, flight.Team,
            Inert: third ? flight.Arrives > 0f || flight.Wave == EnemyWave.DoubleCross : flight.Wave != EnemyWave.Initial, ShippedSkins: scheme == null, AttackRating: rating,
            Difficulty: DifficultyOf(flight.Skill), Fit: third ? null : Raid ? RaiderFit() : Duel ? GunsOnlyFit() : null,
            RosterSkills: skills, PilotName: ace?.Name, Ace: ace != null, ObjectiveMarker: ace != null && !third));
        if (ai == null)
        {
            return;
        }

        if (ace != null)
        {
            Log.Info("core", $"career: the ace {ace.Name}{(ace.Roster is { } id ? $" (roster ace {id})" : "")} in a {ace.Node} of {ace.Militia} on team {flight.Team} ({(scheme == null ? "shipped skins" : "militia paint")}), skills {string.Join("/", ace.Skills)}{(Duel ? ", guns only" : "")}");
        }

        if (third)
        {
            SpawnThird(inputs, flight, pilot, ai, rating);
            return;
        }

        InstantActionDirector.SeatWalk(ai);
        if (pilot.Gunner != null)
        {
            // A raider ranks its own targets, so its torpedoes can find the hull's gas bags.
            pilot.Gunner.PrimaryTargetName = Raid || GroundDefence ? null : "player";
            if (GroundDefence)
            {
                // B19: the site's buildings stay ranked with the gang in reach, and the bias pulls the pick to them.
                pilot.Gunner.StructuresWithAircraft = true;
                pilot.Gunner.RatingBiases = new[] { new AiRatingBias(SiteBiasPattern, CareerTunes.Default.GroundDefenceSiteBias, null) };
            }
        }

        InstantActionRuntime.ApplyActorVolumes(pilot.Machine);
        // The ace speaks in its militia's accent, re-rolled as an Instant Action wave's is.
        int? accent = ace == null ? null
            : InstantActionRuntime.ResolveWaveAccentId(Mech3.InstantAction.Militias.First(m => m.Name == ace.Militia).AccentId, Rng.Stream(Rng.Ai).Randi());
        inputs.RegisterVoice(ai, accent, skills?.Talker ?? rating, skills?.Constitution ?? rating);
        ai.Downed += (_, killer) =>
        {
            // The result is settled at the ending, so a down in the fly-out scores nothing.
            if (Ending != null)
            {
                return;
            }

            _down.Add(ai);
            _teamDowns[flight.Team] = DownsOf(flight.Team) + 1;
            _enemyDowns.Add(DownOf(flight, ai, byGang: Score(ai, killer)));
        };
        _enemies.Add((flight, ai));
    }

    // B16: a gang plane flown against the gang, as a wingman is spawned but on the enemy team after the captain, guns only. Its
    // down is no enemy down and leaves no salvage; the result names it among the rebels. A flight with no seat behind it stays home.
    private void SpawnRebel(InstantActionDirector.ActorBuildInputs inputs, EnemyFlight flight)
    {
        if (flight.Rebel >= Rebels.Count)
        {
            Log.Warn("core", $"career: no gang seat flies rebel {flight.Rebel}, {Rebels.Count} named");
            return;
        }

        var seat = Rebels[flight.Rebel];
        var forward = new SpawnPoint(flight.Position, flight.HeadingDeg).Forward;
        var pilot = AiPilot.HoldingCourse(flight.Position, new Vector3(Mission.Centre.X, flight.Position.Y, Mission.Centre.Z));
        var paint = seat.ShippedSkins ? null : CustomPlaneBuild.PaintFor(seat.Build, CustomPlaneBuild.PatternName(seat.Build.PaintPattern));
        AiSkillVector? skills = seat.Pilot is { } flier ? SkillsOf(flier, CareerTunes.Default) : null;
        var ai = inputs.Spawn(new AiSpawn(StockAirframes.Node(seat.Build.Airframe), flight.Position, flight.Position + forward, pilot, paint,
            InstantActionRuntime.EnemyTeam, ShippedSkins: seat.ShippedSkins, Fit: GunsOnlyFit(), AttackRating: 5,
            Nitro: CustomPlaneBuild.HasNitrous(seat.Build), RosterSkills: skills, Build: seat.Build));
        if (ai == null)
        {
            return;
        }

        InstantActionDirector.SeatWalk(ai);
        if (pilot.Gunner != null)
        {
            pilot.Gunner.PrimaryTargetName = "player";
        }

        InstantActionRuntime.ApplyActorVolumes(pilot.Machine);
        inputs.RegisterVoice(ai, null, skills?.Talker, skills?.Constitution);
        ai.Downed += (_, _) =>
        {
            if (Ending != null)
            {
                return;
            }

            _down.Add(ai);
            _teamDowns[flight.Team] = DownsOf(flight.Team) + 1;
            Log.Info("core", $"career: rebel {seat.Build.Name} (crew {seat.Pilot?.Id}) down after {_elapsed:0.0} s, {(ai.BailedOut ? "bailed" : "no chute")}");
        };
        Log.Info("core", $"career: rebel crew {seat.Pilot?.Id} in the gang's {seat.Build.Name} on team {flight.Team}, guns only");
        _enemies.Add((flight with { Airframe = seat.Build.Airframe }, ai));
    }

    // The ace a flight carries: the contract's, or in a third party the rival's leading ace (B12).
    private RolledAce? AceOf(EnemyFlight flight) => !flight.Ace ? null : flight.Wave == EnemyWave.Third ? Mission.RivalAce : Mission.Ace;

    // B11: hunters after the gang hold the captain as the enemy do, and a rival on team 3 ranks every hostile.
    // A flight on the gang's team escorts the captain free to engage, taking no orders. Only a hostile's down
    // is the gang's to score, a team 3 one marked for its fame.
    private void SpawnThird(InstantActionDirector.ActorBuildInputs inputs, EnemyFlight flight, AiPilot pilot, FlightController ai, int rating)
    {
        bool allied = flight.Team == AimAssist.PlayerTeam;
        InstantActionDirector.SeatWalk(ai);
        if (pilot.Gunner != null)
        {
            pilot.Gunner.PrimaryTargetName = flight.Team == InstantActionRuntime.EnemyTeam ? "player" : null;
        }

        if (allied && _rigs.Count > 0 && _rigs[0].Controller is { } captain)
        {
            // B16: the studio's camera plane keeps formation to film, never breaking off to fight.
            pilot.Escort = new AiEscort { Leader = captain, FreeToEngage = !flight.Camera };
        }
        else
        {
            InstantActionRuntime.ApplyActorVolumes(pilot.Machine);
        }

        inputs.RegisterVoice(ai, null, rating, rating);
        ai.Downed += (_, killer) =>
        {
            if (Ending != null)
            {
                return;
            }

            _down.Add(ai);
            _teamDowns[flight.Team] = DownsOf(flight.Team) + 1;
            if (allied)
            {
                Log.Info("core", $"career: friendly {ai.Name} of {flight.Faction ?? (flight.Camera ? "the studio" : "no faction")} down after {_elapsed:0.0} s");
                if (flight.Camera)
                {
                    Post("THE STUDIO'S CAMERA PLANE IS DOWN");
                }

                return;
            }

            _enemyDowns.Add(DownOf(flight, ai, byGang: Score(ai, killer)) with { Third = flight.Team == MissionGenerator.ThirdTeam });
        };
        _third.Add((flight, ai));
    }

    // A down's kill for the gang plane of pilot index killer, the captain's weapon kept for the bonus. True when one scored.
    private bool Score(FlightController ai, int? killer)
    {
        // A settled wreck's aircraft is freed by the relaunch's swap.
        var scorer = _gang.Find(g => !g.IsSettled && g.Aircraft.PlayerIndex == killer && !(_turned && g == _traitor));
        if (scorer == null)
        {
            return false;
        }

        scorer.Kills++;
        if (scorer == _captainPlane)
        {
            CaptainKill(ai.KillingWeapon switch
            {
                { IsRocket: true } => BonusWeapon.Rockets,
                { IsGun: true } => BonusWeapon.Guns,
                _ => null,
            });
        }

        return true;
    }

    // B11: the third parties joining at their time, each party announced once as it comes in.
    private void ReleaseThirdParties()
    {
        foreach (var party in _third.Where(t => t.Aircraft.Inert && t.Flight.Arrives > 0f && _elapsed >= t.Flight.Arrives).GroupBy(t => t.Flight.Team).ToList())
        {
            foreach (var (flight, aircraft) in party)
            {
                aircraft.Activate(flight.Position, flight.Position + new SpawnPoint(flight.Position, flight.HeadingDeg).Forward);
            }

            Log.Info("core", $"career: a third party joins after {_elapsed:0.0} s on team {party.Key}, {party.Count()} aircraft");
            Post(party.Key == AimAssist.PlayerTeam ? "FRIENDLY FLIGHT INBOUND" : party.Key == MissionGenerator.ThirdTeam ? "RIVAL GANG INBOUND, HOSTILE TO ALL" : "BOUNTY HUNTERS INBOUND");
        }
    }

    // C23: each third party that joined, by the kind its team and faction tell (MissionGenerator.WithThirdParties).
    private List<(ThirdParty Kind, string? Faction)> ThirdPartiesMet() => _third
        .Where(t => t.Flight.Wave == EnemyWave.Third && !t.Aircraft.Inert)
        .Select(t => (t.Flight.Team == MissionGenerator.ThirdTeam ? ThirdParty.Rival
            : t.Flight.Team != AimAssist.PlayerTeam ? ThirdParty.Hunters
            : t.Flight.Faction == Contract.EmployerFaction ? ThirdParty.Support : ThirdParty.PirateHunters, t.Flight.Faction))
        .Distinct().ToList();

    // What the enemy carried at its down. A career enemy spawns with no build, so it flies its
    // airframe's stock engine. Its guns and pylons are read off the loadout it was given.
    private EnemyDown DownOf(EnemyFlight flight, FlightController ai, bool byGang)
    {
        var guns = new GunChoice[CustomPlaneDef.GunSlots];
        var rockets = new Dictionary<string, int>(StringComparer.Ordinal);
        if (ai.Loadout is { } loadout)
        {
            // ponytail: two gun groups on one slot keep the last one read; sum them if a fit binds two.
            foreach (var gun in loadout.Guns)
            {
                if (gun.Slot is >= 1 and <= CustomPlaneDef.GunSlots && EnemyDown.CalibreOf(gun.Weapon.Id) is { } calibre)
                {
                    guns[gun.Slot - 1] = new GunChoice(calibre, Twin: !gun.Single);
                }
            }

            foreach (var pylon in loadout.Hardpoints.Where(p => p.Ammo > 0))
            {
                rockets[pylon.Weapon.Id] = rockets.GetValueOrDefault(pylon.Weapon.Id) + pylon.Ammo;
            }
        }

        var at = ai.WorldPosition;
        bool overLand = _ground?.Sample(at.X, at.Z) is { Water: false };
        var down = new EnemyDown(flight.Airframe, guns, StockEngine, rockets, overLand, ai.BailedOut, byGang, Ace: AceOf(flight)?.Roster);
        Log.Info("core", $"career: enemy {ai.Name} down at ({at.X:0},{at.Z:0}) over {(overLand ? "land" : "water")}, {(ai.BailedOut ? "bailed" : "no chute")}, {(byGang ? "by the gang" : "by no one of the gang")}, guns {string.Join("/", guns.Select(g => g.Calibre is { } c ? $".{(c + 3) * 10}{(g.Twin ? "x2" : "")}" : "-"))}, rockets {Stock(rockets, id => id)}");
        return down;
    }

    // One target as a copy of its world model, in a holder of its own. Copies keep the model's name,
    // which the animation index reads, and never clash as siblings.
    private CareerTarget? PlaceCopy(PlacedTarget placed, int team, AnimRuntime world, Node3D parent, SceneBuilder scene, GameZ gamez, TurretEmplacementRuntime? guns)
    {
        if (ModelFor(_session.Chapter, placed.Prefab) is not { } modelName
            || gamez.FindByName(modelName) is not { } model
            || scene.BuildSubtree(model) is not { } copy)
        {
            Log.Warn("core", $"career: no {_session.Chapter} world model for prefab '{placed.Prefab}', not placed");
            return null;
        }

        var holder = new Node3D
        {
            Name = $"{TargetHolder}{_targets.Count}",
            Position = placed.Position,
            Rotation = new Vector3(0f, Mathf.DegToRad(placed.YawDeg), 0f),
        };
        copy.Name = modelName;
        copy.Position = Vector3.Zero;
        holder.AddChild(copy);
        parent.AddChild(holder);
        var pool = world.IndexSpawnedCopy(copy).FirstOrDefault(p => p.Anchor == copy || copy.IsAncestorOf(p.Anchor));
        if (pool != null && placed.Prefab != MissionGenerator.FlakPrefab)
        {
            // A team puts the dump on the AI's structure list, as a mission structure's node team does.
            // The flak's adopted gun is already a turret candidate, so its pool stays unowned.
            pool.Team = team;
        }

        IReadOnlyList<TurretController> adopted = guns?.Adopt(copy) ?? Array.Empty<TurretController>();
        string armed = "";
        if (adopted.Count > 0)
        {
            guns!.SetTeamUnder(copy, team);
            int woke = guns.SetActivatedUnder(copy, true);
            armed = $", {adopted.Count} gun(s) adopted, {woke} woken on team {team}";
        }

        Log.Info("core", $"career: {placed.Prefab} as a copy of '{modelName}' at ({placed.Position.X:0},{placed.Position.Y:0},{placed.Position.Z:0}) yaw {placed.YawDeg:0}, {pool?.MaxHealth ?? 0f:0} HP{armed}");
        return new CareerTarget(placed.Prefab, copy, pool, adopted);
    }

    private bool ReserveDue()
    {
        var first = _enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).ToList();
        int down = first.Count(e => _down.Contains(e.Aircraft));
        // A ground defence's site is the client's: a building of it down is no strike target's.
        return ReserveDue(Mission, _elapsed, first.Count > 0 && down == first.Count,
            !GroundDefence && _targets.Any(t => t.Prefab != MissionGenerator.FlakPrefab && t.Destroyed), first.Count > 0 && down * 2 >= first.Count);
    }

    // The reserve was built inert at its spec position; activation brings it in from there, the
    // way Instant Action brings in a parked wave.
    private void ReleaseReserve()
    {
        ReserveReleased = true;
        int released = 0;
        foreach (var (flight, aircraft) in _enemies.Where(e => e.Flight.Wave == EnemyWave.Reserve))
        {
            aircraft.Activate(flight.Position, flight.Position + new SpawnPoint(flight.Position, flight.HeadingDeg).Forward);
            released++;
        }

        Log.Info("core", $"career: reserve released after {_elapsed:0.0} s ({Mission.ReserveTrigger}), {released} aircraft");
        if (released > 0)
        {
            Post("ENEMY RESERVE INBOUND");
        }
    }

    // B17: the ambush comes once half the first wave is down, whatever the job's reserve trigger.
    private bool AmbushDue()
    {
        var first = _enemies.Where(e => e.Flight.Wave == EnemyWave.Initial).ToList();
        return _enemies.Any(e => e.Flight.Wave == EnemyWave.Ambush)
            && first.Count > 0 && first.Count(e => _down.Contains(e.Aircraft)) * 2 >= first.Count;
    }

    private void ReleaseAmbush()
    {
        AmbushReleased = true;
        var ambush = _enemies.Where(e => e.Flight.Wave == EnemyWave.Ambush).ToList();
        foreach (var (flight, aircraft) in ambush)
        {
            aircraft.Activate(flight.Position, flight.Position + new SpawnPoint(flight.Position, flight.HeadingDeg).Forward);
        }

        Log.Info("core", $"career: ambush released after {_elapsed:0.0} s, {ambush.Count} aircraft{(Mission.AmbushRevealed ? ", as the radio called it" : "")}");
        Post("AMBUSH!");
    }

    // A released ambush holds the ending until it is down; one never released holds nothing.
    private bool AmbushSettled() =>
        !AmbushReleased || _enemies.Where(e => e.Flight.Wave == EnemyWave.Ambush).All(e => _down.Contains(e.Aircraft));

    // B13: the employer's flight turns hostile with DOUBLE-CROSS! on the HUD. Near the zeppelin the hookup opens at once, the way home.
    private void ReleaseCross()
    {
        _crossAt = _elapsed;
        var cross = _third.Where(t => t.Flight.Wave == EnemyWave.DoubleCross).ToList();
        foreach (var (flight, aircraft) in cross)
        {
            aircraft.Activate(flight.Position, flight.Position + new SpawnPoint(flight.Position, flight.HeadingDeg).Forward);
        }

        Log.Info("core", $"career: the double-cross turns after {_elapsed:0.0} s, {cross.Count} aircraft of {Contract.EmployerFaction}{(Mission.DoubleCrossRevealed ? ", as the radio called it" : "")}");
        Post("DOUBLE-CROSS!");
        if (HookArmed)
        {
            Post("HOOK UP ON THE ZEPPELIN");
            Log.Info("core", $"career: the hookup opens to escape the double-cross ({OpenHook()} definition(s))");
        }
    }

    // A released double-cross holds the ending until its flight is down, or on a far sortie until its escape window
    // has run. A near one gets home on the hookup (HookUp).
    private bool CrossSettled() => _crossAt is not { } at
        || _third.Where(t => t.Flight.Wave == EnemyWave.DoubleCross).All(t => _down.Contains(t.Aircraft))
        || (!HookArmed && _elapsed - at >= CareerTunes.Default.DoubleCrossEscapeSeconds);

    // The Pandora's hookup definition, played once: a double-cross plays it at its release, before the ending.
    private int OpenHook()
    {
        if (_hookOpened)
        {
            return 0;
        }

        _hookOpened = true;
        return _world?.PlayMissionTrigger(OpenForHookup).Count ?? 0;
    }

    // What the ending tells the bonuses. A client defence's hull counts lost at its first gas bag down.
    private BonusFacts Facts(bool primary, bool hullLost, int gunShots, int gunHits)
    {
        int client = ClientHull != null ? _hulls?.SurvivorsOf(ClientHull.Node) ?? -1 : -1;
        return new BonusFacts(primary, _elapsed, hullLost || (client >= 0 && client < ClientHull!.Healthy.Count),
            _capture != null, _gunKill, _rocketKill, gunShots, gunHits);
    }

    private bool IsMet(MissionObjective objective) => objective.Kind switch
    {
        ObjectiveKind.DestroyTargets => _targets.Any(t => t.Prefab != MissionGenerator.FlakPrefab)
            && _targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).All(t => t.Destroyed),
        ObjectiveKind.DestroyAce => _enemies.Any(e => e.Flight.Ace) && _enemies.Where(e => e.Flight.Ace).All(e => _down.Contains(e.Aircraft)),
        ObjectiveKind.DestroyCannons => EnemyHull != null && _hulls?.CannonsDown(EnemyHull.Node) == true,
        // B13: dead engines surrender the hull (StepPrize), so the hull falling or a boarding meets it.
        ObjectiveKind.DestroyZeppelin => EnemyHull != null && _hulls != null && (_hulls.IsDead(EnemyHull.Node) || _capture != null),
        ObjectiveKind.CaptureCargo => _capture != null && _docking == null,
        // B14: the hull still flying at the time, or nothing left to threaten it. A reserve not yet released is not down.
        ObjectiveKind.EscortHull => _elapsed >= CareerTunes.Default.EscortSeconds || (_enemies.Count > 0 && _enemies.All(e => _down.Contains(e.Aircraft))),
        _ => _enemies.Where(e => e.Flight.Wave == objective.Wave).All(e => _down.Contains(e.Aircraft)),
    };

    private void Finish(bool captainDown, bool quit = false, bool hullLost = false)
    {
        if (Ending != null)
        {
            return;
        }

        CloseOffer();

        // An ending under the docking film lets the plane go, and the boarding it began still counts.
        if (_docking != null)
        {
            EndDocking();
            int boarded = Mission.Objectives.ToList().FindIndex(o => o.Kind == ObjectiveKind.CaptureCargo);
            if (boarded >= 0)
            {
                _met.Add(boarded);
            }
        }

        if (_surrendered && _capture == null && !hullLost)
        {
            // B13: a prize struck but never boarded is paid as a kill and yields nothing.
            int struck = Mission.Objectives.ToList().FindIndex(o => o.Kind == ObjectiveKind.DestroyZeppelin);
            if (struck >= 0 && _met.Add(struck))
            {
                Log.Info("core", $"career: the prize {EnemyHull?.Node} struck its colours but was never boarded: paid as a kill, no prize");
            }
        }

        var met = _met.Order().Select(i => Mission.Objectives[i]).ToList();
        // Every primary: a base defence has two, one per raider wave.
        bool primary = !hullLost && Enumerable.Range(0, Mission.Objectives.Count).All(i => !Mission.Objectives[i].Primary || _met.Contains(i));
        int alive = GangHull != null ? _hulls?.SurvivorsOf(GangHull.Node) ?? -1 : -1;
        int gunShots = _projectiles?.CannonRoundsFired ?? 0;
        int gunHits = _projectiles?.CannonHits ?? 0;
        var facts = Facts(primary, hullLost, gunShots, gunHits);
        var bonusesMet = Mission.Bonuses.Select((b, i) => (b, i)).Where(x => x.b.Met(facts, CareerTunes.Default)).ToList();
        var result = new SortieResult
        {
            PrimaryMet = primary,
            SecondariesMet = met.Count(o => !o.Primary),
            // Decision 21: the captain's down withdraws every wingman still flying.
            Planes = _gang.Select(g => g.Report(withdrawn: captainDown && _wingmen.Contains(g))).ToList(),
            EnemyDowns = _enemyDowns.ToList(),
            // B12: a roster ace still up escapes; one whose party never joined never flew.
            AcesAlive = _enemies.Concat(_third).Where(e => !e.Aircraft.Inert && !_down.Contains(e.Aircraft))
                .Select(e => AceOf(e.Flight)?.Roster).OfType<int>().ToList(),
            GunShots = gunShots,
            GunHits = gunHits,
            BonusesMet = bonusesMet.Select(x => x.b.Kind).ToList(),
            WeatherFlown = Mission.WeatherMission != null,
            GasbagsLost = alive >= 0 ? GangHull!.Healthy.Count - alive : 0,
            HullLost = hullLost,
            Prizes = _capture == null ? new() : new() { _capture },
            Turned = _turned ? _traitor!.Seat.Pilot?.Id : null,
            Rebels = _enemies.Where(e => e.Flight.Rebel >= 0 && Rebels[e.Flight.Rebel].Pilot != null)
                .Select(e => new RebelReport(Rebels[e.Flight.Rebel].Pilot!.Id, Rebels[e.Flight.Rebel].Plane, _down.Contains(e.Aircraft), e.Aircraft.BailedOut)).ToList(),
            CameraFilmed = primary && _third.Any(t => t.Flight.Camera && !_down.Contains(t.Aircraft)),
            ThirdParties = ThirdPartiesMet(),
            Crates = _capture == null ? new()
                : CargoRaid ? Boarding.RaidCargo(Contract.Seed, Contract.Threat, CareerTunes.Default)
                : Boarding.ZeppelinCargo(Contract.Seed, CareerTunes.Default),
        };
        Ending = new SortieEnding(primary, met, captainDown, quit, _elapsed, result);
        Log.Info("core", $"career: sortie over after {_elapsed:0.0} s, primary {(primary ? "met" : "NOT met")}, {result.SecondariesMet} secondaries met{(captainDown ? ", the captain is down" : "")}{(quit ? ", quit through the pause menu" : "")}{(hullLost ? GroundDefence ? ", the defended site is lost" : ", the defended zeppelin is lost" : "")}{(_hulls != null ? $", {result.GasbagsLost} gas bag(s) lost" : "")}");
        foreach (var report in result.Planes)
        {
            Log.Info("core", $"career: result plane {report.Plane}: armour lost {string.Join("/", report.ZoneDamage)}, parts hit {report.PartsHit}, {(report.Crashed ? (report.Bailed ? "crashed, bailed" : "crashed") : report.Withdrawn ? "withdrew" : "came home")}{(report.Injury is { } hurt ? $", rolled {hurt}" : "")}, {report.Kills} kill(s), rounds {Stock(report.RoundsFired, l => $".{(l.Calibre + 3) * 10} {l.Kind}")}, rockets {Stock(report.RocketsFired, id => id)}");
        }

        // Instant Action's hold: a win flies on losing only the discrete commands, a loss holds the seat whole.
        // A win that can hook up flies home instead, and the career takes the result at its end. It
        // keeps every control, the auto-land key among them, as a story mission's flight home does.
        bool homeward = HookArmed && !captainDown && !quit && !hullLost;
        _flyOut = quit ? 0f : homeward ? CareerTunes.Default.HomewardSeconds : FlyOutSeconds;
        foreach (var rig in _rigs)
        {
            if (!quit && rig.Controller is { } pilot)
            {
                pilot.ControlHold = captainDown ? FlightControlHold.All : homeward ? FlightControlHold.None : FlightControlHold.CommandsOnly;
            }
        }

        Post(primary ? "MISSION COMPLETED" : hullLost ? (GroundDefence ? "THE SITE IS LOST" : "THE ZEPPELIN IS LOST") : "MISSION FAILED");
        foreach (var (bonus, i) in bonusesMet)
        {
            Log.Info("core", $"career: bonus met: {CareerBriefing.Bonus(bonus)} ({(i < Mission.RevealedBonuses ? "revealed" : "hidden")})");
            if (i < Mission.RevealedBonuses)
            {
                Post($"BONUS COMPLETE: {CareerBriefing.Bonus(bonus).ToUpperInvariant()}");
            }
        }

        if (homeward)
        {
            _homeward = true;
            Post("HOOK UP ON THE ZEPPELIN");
            int opened = OpenHook();
            Log.Info("core", $"career: flying home, {_flyOut:0} s to hook up on the zeppelin before the planes are ferried; '{OpenForHookup}' opens it ({opened} definition(s))");
            return;
        }

        Hand(hooked: false);
    }

    // The career takes the result: once, at the ending, or on the way home at the hookup or the
    // window's end. A sortie that could hook up and did not has its planes ferried.
    private void Hand(bool hooked)
    {
        _homeward = false;
        Ending!.Result.Ferried = HookArmed && !hooked;
        if (Ending.Result.Ferried)
        {
            Log.Info("core", $"career: no hookup, {Ending.Result.Planes.Count} plane(s) ferried home");
        }

        Ended?.Invoke(Ending);
    }

    // The captain down offers the relaunch where it can (decision 15), else ends the sortie. On the
    // way home it is no hookup, so the planes are ferried.
    private void CaptainDown()
    {
        if (!_homeward)
        {
            string? refusal = RelaunchRefusal(Trapeze != null && SwapCaptain != null, _relaunched, Spares.Count,
                _captainPlane?.Injury ?? InjuryOutcome.Unhurt, Duel);
            if (refusal != null || _rigs.Count == 0 || _rigs[0].Controller is not { } wreck)
            {
                Log.Info("core", $"career: the captain is down after {_elapsed:0.0} s, no relaunch ({refusal ?? "no seat"})");

                // Said on the HUD, since a refused relaunch otherwise reads as a sortie that simply failed.
                if (refusal != null && !Duel)
                {
                    Post("NO RELAUNCH: " + refusal.ToUpperInvariant());
                }

                Finish(captainDown: true);
                return;
            }

            // Held whole, so the seat's own respawn stays refused while the offer stands.
            wreck.ControlHold = FlightControlHold.All;
            _offer = new RelaunchOffer(Spares.Select(s => s.Build.Name).ToList(), CareerTunes.Default.RelaunchWaitSeconds);
            Log.Info("core", $"career: the captain is down after {_elapsed:0.0} s, relaunch offered for {_offer.Left:0} s over {_offer.Spares.Count} spare(s): {string.Join(", ", _offer.Spares)}");
            return;
        }

        _flyOut = Math.Min(_flyOut, FlyOutSeconds);
        foreach (var rig in _rigs)
        {
            if (rig.Controller is { } pilot)
            {
                pilot.ControlHold = FlightControlHold.All;
            }
        }

        Hand(hooked: false);
    }

    // The offer read off the crashed seat. The d-pad moves the pick as the order arms bind it (ATTACK
    // up, COVER down), the keys and sticks by pitch. Respawn or fire launches.
    private void StepOffer(float dt)
    {
        var offer = _offer!;
        var seat = _rigs.Count > 0 ? _rigs[0].Controller : null;
        var held = seat == null ? new RelaunchKeys(false, false, false, false) : new RelaunchKeys(
            seat.HoldsThroughHold(InputAction.Respawn),
            seat.HoldsThroughHold(InputAction.FireGuns),
            seat.HoldsThroughHold(InputAction.PitchDown) || seat.HoldsThroughHold(InputAction.OrderAttackMyTarget),
            seat.HoldsThroughHold(InputAction.PitchUp) || seat.HoldsThroughHold(InputAction.OrderCoverMe));
        if (offer.Step(dt, held) is { } pick)
        {
            Relaunch(pick);
            return;
        }

        if (offer.Expired)
        {
            Log.Info("core", $"career: no spare picked in {CareerTunes.Default.RelaunchWaitSeconds:0} s, the sortie ends");
            Finish(captainDown: true);
            return;
        }

        seat?.PilotHud.AttachRelaunch()?.Show(RelaunchHud.Offer(seat.PilotHud.RespawnPrompt, offer.Open, offer.Left),
            offer.Open ? offer.Spares : Array.Empty<string>(), offer.Open ? offer.Pick : -1);
    }

    private void CloseOffer()
    {
        _offer = null;
        if (_rigs.Count > 0 && _rigs[0].Controller?.PilotHud.RelaunchHud is { } hud)
        {
            hud.Clear();
        }
    }

    // The captain into spare `spare`, launched from the trapeze as at Begin. The swap frees the wreck,
    // so its report is settled first; the new plane flies a report of its own.
    private void Relaunch(int spare)
    {
        var seat = Spares[spare] with { Pilot = Seats[0].Pilot };
        var wreck = _captainPlane!;
        CloseOffer();
        _relaunched = true;
        wreck.Settle();
        var plane = SwapCaptain?.Invoke(seat);
        if (plane == null)
        {
            Log.Warn("core", $"career: the relaunch in {seat.Build.Name} built no aircraft, the sortie ends");
            Finish(captainDown: true);
            return;
        }

        plane.Rule = RespawnRule.Campaign;
        Repoint(wreck.Aircraft, plane);
        _captainPlane = new GangPlane(seat, plane);
        _gang.Add(_captainPlane);
        HangOnTrapeze(plane, _launchSpeed);
        Prepare(_captainPlane);
        WireCaptain(plane);
        Post($"RELAUNCH: {seat.Build.Name.ToUpperInvariant()}");
        Log.Info("core", $"career: the captain relaunches in plane {seat.Plane} ({seat.Build.Name}) after {_elapsed:0.0} s");
    }

    // Subscribed after Prepare's, so the captain's crash is on the result Finish builds. The orders
    // reach the wingmen from whichever plane the captain flies.
    private void WireCaptain(FlightController captain)
    {
        captain.Downed += (_, _) => CaptainDown();
        if (_wingmen.Count > 0)
        {
            captain.FlightOrdered = order => Order(order, TargetOf(captain));
            if (_session.DebugOrderPad && captain.PilotHud.AttachOrderPad() is { } pad)
            {
                pad.Pad.Pinned = true;
            }
        }
    }

    // A base defence's hull (decision 20, A4's factors): the broadside engaged on every team hostile to its own (B11).
    // The gunner sets its scatter, the gun deck its re-fire and the gas cells the gas bags' hp and sealing.
    private void ArmDefence(Node3D hull)
    {
        FindHulls(hull);
        if (_hulls == null || GangHull == null)
        {
            Log.Warn("core", $"career: no zeppelin runtime holds the gang's hull, the base defence flies without its broadside and cannot be lost to the hull");
            return;
        }

        var tunes = CareerTunes.Default;
        var defence = _session.CareerSortie?.Defence ?? new CareerDefenceSpec(0, 1.0, 1.0);
        _hulls.BroadsideOnHostiles = true;
        _hulls.BroadsideInaccuracyDeg = BroadsideScatter(defence.GunnerSkill, tunes);
        var broadside = _hulls.BroadsideOf(GangHull.Node);
        if (broadside != null)
        {
            broadside.FireDelaySeconds = BroadsideDelay(broadside.FireDelaySeconds, defence.GunDeckFactor);
        }

        int bags = _hulls.ScaleGasbags(GangHull.Node, (float)defence.GasCellsHullFactor);
        if (defence.GasCellsSealRate > 0)
        {
            _hulls.SealGasbags(GangHull.Node, (float)defence.GasCellsSealRate, (float)tunes.GasCellsSealDelaySeconds);
        }

        bool engaged = _hulls.SetCannonsEngaged(GangHull.Node, true, "the base defence");
        Log.Info("core", $"career: base defence, the gang's broadside {(engaged ? "engaged" : "missing")} on every team hostile to its own, gunner skill {defence.GunnerSkill} scatter {_hulls.BroadsideInaccuracyDeg:0.#} deg, gun deck x{defence.GunDeckFactor:0.##} re-fire {broadside?.FireDelaySeconds ?? 0f:0.#} s, gas cells x{defence.GasCellsHullFactor:0.##} on {bags} gas bag(s){(defence.GasCellsSealRate > 0 ? Log.Format($", self-sealing {defence.GasCellsSealRate:0.#} hp/s after {tunes.GasCellsSealDelaySeconds:0.#} s quiet") : "")}");
    }

    // B16: the client's own broadside, where its record has one, on every hostile team at the record's scatter.
    private void ArmClient(Node3D hull)
    {
        FindHulls(hull);
        if (_hulls == null || ClientHull == null)
        {
            Log.Warn("core", $"career: no zeppelin runtime holds the client's hull, the defence cannot be lost to it");
            return;
        }

        // C3's cargozep1 record is deactivated, out of the world until a mission script wakes it.
        bool woken = _hulls.Wake(ClientHull.Node);
        _hulls.BroadsideOnHostiles = true;
        string job = CareerBriefing.Title(Contract.Job).ToLowerInvariant();
        bool engaged = _hulls.SetCannonsEngaged(ClientHull.Node, true, "the " + job);
        Log.Info("core", $"career: {job}, the client's {ClientHull.Node}{(woken ? " woken" : "")}, {(engaged ? "its broadside engaged on every team hostile to its own" : "no broadside")}, lost below {ClientHull.NumHealthyRequired} of {ClientHull.Healthy.Count} gas bags");
    }

    // B12, B11: the target's or transport's guns woken with it, as Instant Action wakes its objective
    // zeppelin's. Its broadside waits for the flight to come within the record's cannon_fire_range (Step).
    private void ArmAssault(Node3D hull)
    {
        FindHulls(hull);
        if (_hulls == null || EnemyHull == null)
        {
            Log.Warn("core", $"career: no zeppelin runtime holds the assault's hull, it cannot be brought down");
            return;
        }

        _target = hull;
        string job = CareerBriefing.Title(Contract.Job).ToLowerInvariant();

        // A hull from another mission is posed by that mission's resets, as the gang's is stowed. The host
        // world shows its burnt panels and broken crane beside the healthy ones. The wake comes after.
        if (_world != null && Mission.EnemyZeppelin is { } site && site.Mission != HostMission
            && MissionAnim?.Invoke(_session.Chapter, site.Mission) is { } own)
        {
            Log.Info("core", $"career: the {job}'s {EnemyHull.Node} posed by {site.Mission}'s resets ({_world.ApplyResetsWithin(hull, own.Defs)} definition(s))");
        }

        _hookpoint = CargoRaid ? _world?.FindNodes(HookPoint, hull).FirstOrDefault() : null;

        // ponytail: C2/M05 hangs its story's pods (a fighter among them) under cargozep2's brokenzep cranes.
        // A raid flies the plain hull, the pods hidden; a provisional call the user may reverse.
        if (CargoRaid && _world != null)
        {
            foreach (var pods in _world.FindNodes(StoryPods, hull))
            {
                _world.SetTargetActive(pods, false);
            }
        }

        // B11: C3's cargozep1 record is deactivated, out of the world until a mission script wakes it.
        bool woken = _hulls.Wake(EnemyHull.Node);
        int guns = _hulls.WakeTurrets(EnemyHull.Node, "the " + job);
        Log.Info("core", $"career: {job} on {EnemyHull.Node}{(woken ? " (woken)" : "")}, {guns} gun(s) woken, its broadside waits for the flight within {EnemyHull.CannonFireRange ?? 0f:0} m, won when its hull falls (survivors below {EnemyHull.NumHealthyRequired} of {EnemyHull.Healthy.Count} gas bags) or when boarded, struck on its {EnemyHull.Engines.Count} engines dead or its escort down");
    }

    // B13, decision 10: the prize strikes its colours on its engines or its escort (Boarding). A human
    // flying level through the cone under it then boards it. Keyed on the hull, not the job; a hunt's navy hull (B15)
    // never strikes, provisional.
    private void StepPrize()
    {
        if (Defence || _target == null || _hulls == null || EnemyHull is not { } prize || _capture != null || _hulls.IsDead(prize.Node))
        {
            return;
        }

        var tunes = CareerTunes.Default;
        if (!_surrendered)
        {
            int down = _enemies.Count(e => _down.Contains(e.Aircraft));
            bool engines = _hulls.EnginesDead(prize.Node);
            if (Boarding.Surrenders(engines, _enemies.Count, down))
            {
                _surrendered = _hulls.Surrender(prize.Node);
                Post(_hookpoint != null ? "THE ZEPPELIN STRIKES ITS COLOURS: FLY LEVEL UNDER ITS CRANE HOOK TO BOARD"
                    : "THE ZEPPELIN STRIKES ITS COLOURS: FLY LEVEL UNDER IT TO BOARD");
                Log.Info("core", $"career: the prize {prize.Node} strikes its colours after {_elapsed:0.0} s ({(engines ? "its engines dead" : $"its escort of {_enemies.Count} down")}), boarded level within {tunes.BoardingConeRadius:0} m of {tunes.BoardingConeLength:0} m under {(_hookpoint != null ? "its crane hook" : "it")}");
            }

            return;
        }

        // The boarding point marked for the captain once its target pool offers it.
        if (!_boardingMarked && _rigs.Count > 0 && _rigs[0].Controller?.Targeting?.Select(BoardingSite) == true)
        {
            _boardingMarked = true;
        }

        foreach (var rig in _rigs)
        {
            if (rig.Controller is { InPlay: true } plane
                && Boarding.Boards(_surrendered, BoardingPoint()!.Value, plane.WorldPosition, plane.GlobalTransform.Basis, tunes))
            {
                // B11: a raid keeps the cargo, not the hull; a transport rolls A4's fitted-plane find instead.
                _capture = new CapturedPrize(CargoRaid ? PrizeKind.Transport : PrizeKind.Zeppelin, prize.Node, tunes.PrizeZeppelinCaptives);
                _docking = _hookpoint != null ? DockingRun.Start(this, plane) : null;
                Post(_docking != null ? "THE CRANE HOOKS YOU ON: THE ZEPPELIN IS BOARDED" : "THE ZEPPELIN IS BOARDED");
                Log.Info("core", $"career: {plane.Name} boards the prize {prize.Node} after {_elapsed:0.0} s, {_capture.Captives} prisoner(s) taken{(_docking != null ? Log.Format($", docking on its crane for {_docking.Seconds:0.0} s") : "")}");
                return;
            }
        }
    }

    // Where a surrendered prize is boarded: its crane hook, else the hull's origin; null with no target.
    private Vector3? BoardingPoint() => (_hookpoint ?? _target)?.GlobalPosition;

    // The docking film let go of its plane: the capture now counts (IsMet), so the raid's primary is met.
    private void EndDocking()
    {
        if (_docking == null)
        {
            return;
        }

        _docking.Release();
        _docking = null;
        Log.Info("core", $"career: the crane lets the boarding plane go after {_elapsed:0.0} s");
    }

    // B19, decision 26 on the site: the gang's rounds damage no part of a placed copy, the raiders' still do.
    // Wraps the hulls' gate, which OppositionStage set before the director begins.
    private void GateSiteFire(ProjectilePool projectiles, AnimRuntime world)
    {
        var hulls = projectiles.WorldDamageGate;
        int logged = 0;
        projectiles.WorldDamageGate = (body, weapon, team) =>
        {
            if (team == AimAssist.PlayerTeam && world.Destructibles.Resolve(body) is { } inst && OnSite(inst))
            {
                if (logged++ < 8)
                {
                    Log.Info("flight", $"career: the site's {TargetPool.NameOf(inst)} hit by team {team}'s {weapon.Id} blocked, its own side");
                }

                return false;
            }

            return hulls?.Invoke(body, weapon, team) ?? true;
        };
        Log.Info("core", $"career: ground defence, team {AimAssist.PlayerTeam}'s rounds refused on the site's {_targets.Count} placed target(s)");
    }

    // Whether the pool stands in one of the placed targets' copies.
    private bool OnSite(DestructibleRegistry.Instance inst) =>
        _targets.Any(t => t.Copy == inst.Anchor || t.Copy.IsAncestorOf(inst.Anchor));

    // The runtime OppositionStage adds beside the world under its own name.
    private void FindHulls(Node3D hull)
    {
        for (Node? at = hull.GetParent(); at != null && _hulls == null; at = at.GetParent())
        {
            _hulls = at.GetNodeOrNull<ZeppelinRuntime>("zeppelins");
        }
    }

    // FlightRoster.RunSwap's re-pointing for the career's AI, all of it the director's: the wingmen's
    // escort and every gunner holding the wreck turn to the relaunched plane.
    private void Repoint(FlightController from, FlightController to)
    {
        foreach (var escorting in _wingmen.Select(w => w.Aircraft).Concat(_third.Select(t => t.Aircraft)))
        {
            if (escorting.Pilot?.Escort is { } escort && ReferenceEquals(escort.Leader, from))
            {
                escort.Leader = to;
            }
        }

        foreach (var ai in _wingmen.Select(w => w.Aircraft).Concat(_enemies.Select(e => e.Aircraft)).Concat(_third.Select(t => t.Aircraft)))
        {
            if (ai.Pilot?.Gunner is { } gunner && ReferenceEquals(gunner.Target, from))
            {
                gunner.Target = to;
            }
        }
    }

    // Decision 15: the roll is made at the down, so a badly hurt captain is refused the relaunch. Its
    // effect is the career's, after the sortie. Keyed by the contract's seed and the plane.
    private InjuryOutcome InjuryAtDown(GangPlane plane)
    {
        var tunes = CareerTunes.Default;
        int capacity = Enum.GetValues<ArmourZone>().Sum(new PlaneInstance(plane.Seat.Build).ZoneCapacity);
        bool heavy = CareerState.HeavyDamage(plane.Report().ZoneDamage.Sum(), capacity, tunes);
        double roll = CareerDice.For(Contract.Seed, "injury", plane.Seat.Plane).Unit(0);
        var outcome = CareerState.InjuryOf(roll, plane.Bailed, heavy, captain: !_wingmen.Contains(plane), tunes);
        Log.Info("core", $"career: plane {plane.Seat.Plane}'s flier rolls {outcome} at the down ({(plane.Bailed ? "bailed" : "rode it down")}{(heavy ? ", shot to pieces" : "")})");
        return outcome;
    }

    // The hull whole and stowed, as the mooring mission's own bootstrap leaves it. IA1 loads none of
    // the Pandora's definitions, so its burnt panels, still props and cargo crane otherwise show
    // (cutscenes.md). The broadside's deploy resets are left out: this session cannot play the deploy
    // that would show the guns again.
    private void StowHull(AnimRuntime world, Node3D hull)
    {
        var broadside = GangHull!.LeftCannons.Concat(GangHull.RightCannons).Select(c => c.DeployAnim).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int stowed = world.ApplyAdmittedResetsWithin(hull, broadside);
        Log.Info("core", $"career: the gang's {hull.Name} stowed whole, {stowed} of its mooring mission's reset(s) applied");
    }

    // The fighters' hangar launch, the generator's: each wingman drops out of the bay at the drop
    // attitude with the launch's downward speed. The hull holds its mooring, so it adds no velocity.
    // ponytail: every wingman drops from the one point at once. Stagger them if they fly as one.
    private void LaunchFromCargoBay()
    {
        if (CargoBay == null)
        {
            return;
        }

        var at = CargoBay.GlobalPosition;
        var drop = EnemyGenerators.DropDirection(CargoBay.GlobalTransform.Basis, CargoBayDrop);
        foreach (var wingman in _wingmen)
        {
            wingman.Aircraft.Activate(at, at + drop, Vector3.Down * EnemyGenerators.CarrierLaunchDownwardSpeed, carrierDrop: true);
        }

        Log.Info("core", $"career: {_wingmen.Count} wingmen launched from the cargo bay at ({at.X:0},{at.Y:0},{at.Z:0})");
    }

    // The hanging plane rides the trapeze as its scripts pose it. When its launch is up it flies off
    // level, CM01's hand-back with the cut left out. One moved off it is let go. The drop closes the doors.
    private void StepTrapeze(float dt)
    {
        if (_hanging.Count == 0 || Trapeze == null)
        {
            return;
        }

        var (plane, at, carry, drop, t, hang, leave) = _hanging[0];
        // A skip ends the episode under the ride, as a mission intro's skip does. The plane then
        // drops at once from the drop's last pose at the launch's speed.
        bool skipped = _filmed && FilmPlaying?.Invoke() != true;
        if (!skipped && (!plane.Held || plane.WorldPosition.DistanceTo(at) >= 1f))
        {
            _hanging.Clear();
            EndFilm();
            return;
        }

        if (_filmed && !_hookOut && !skipped)
        {
            _hookOut = true;
            Log.Info("core", $"career: {plane.Name}'s hook comes out for the ride ({_world?.Play(HookExtend).Count ?? 0} definition(s))");
        }

        t = skipped ? hang : t + dt;
        float ride = hang - LaunchDropSeconds;
        if (t < ride)
        {
            carry?.Seek(t);
            _carryCamera?.Seek(t);
        }
        else
        {
            float into = Math.Min(t - ride, LaunchDropSeconds);
            drop?.Seek(into);
            _dropCamera?.Seek(into);
        }

        var hook = Trapeze.GlobalPosition;
        if (drop != null)
        {
            plane.PlaceHeld(hook, hook - Trapeze.GlobalBasis.Z);
        }

        if (t < hang)
        {
            _hanging[0] = (plane, hook, carry, drop, t, hang, leave);
            return;
        }

        _hanging.Clear();
        // Before the placing: the host's restore hands the plane back the pose it held as the film began.
        EndFilm();
        // ponytail: the 71 degree dive snaps level here, where CM01 cuts to its spawn; blend it if the user's eye asks.
        plane.PlaceHeld(hook, hook + leave);
        plane.ReleaseHeld(leave);
        Log.Info("core", $"career: {plane.Name} drops from the trapeze at {_elapsed:0.0} s, {(skipped ? "the launch skipped" : Log.Format($"the trapeze falling at {(hook - at).Length() / dt:0} m/s"))}");
        if (_hull != null && _world != null)
        {
            // A skip can drop the plane while the doors still open, which would fight the close.
            _world.StopWithin(_hull, LaunchDoorsOpen);
            _world.PlayWithin(_hull, LaunchDoorsClose);
            foreach (var part in _world.FindNodes("interior", _hull))
            {
                _world.SetTargetActive(part, false);
            }
        }
    }

    // The launch's episode handed back, its camera scripts dropped and the hook retracted.
    private void EndFilm()
    {
        if (!_filmed)
        {
            return;
        }

        _filmed = false;
        _carryCamera = _dropCamera = null;
        EndLaunchFilm?.Invoke();
        _world?.Play(HookRetract);
    }

    // Carried damage onto the aircraft, then the loads counted: a gun damaged before the sortie
    // fires nothing and returns its whole load to the hold.
    private void Prepare(GangPlane plane)
    {
        var aircraft = plane.Aircraft;
        aircraft.Downed += (_, _) =>
        {
            if (Ending != null)
            {
                return;
            }

            plane.Crashed = true;
            plane.Bailed = aircraft.BailedOut;
            // A turned traitor's fate is the career's (killed or jailed), never an injury.
            plane.Injury = _turned && plane == _traitor ? null : InjuryAtDown(plane);
        };
        if (aircraft.Damage is { } damage)
        {
            for (int z = 0; z < ZoneNames.Length; z++)
            {
                int carried = z < plane.Seat.ZoneDamage.Count ? plane.Seat.ZoneDamage[z] : 0;
                if (carried > 0)
                {
                    // Armour only: a spend with no health damage stops in the armour pool.
                    damage.Apply(ZoneNames[z], 0f, carried);
                }

                if (damage.Parts.TryGetValue(ZoneNames[z], out var zone))
                {
                    plane.ArmourAtStart[ZoneNames[z]] = zone.Armor;
                }
            }

            foreach (var zone in damage.Zones.Where(p => p.Def.Engine))
            {
                plane.Holds(zone.Def.Name, PlaneParts.Engine);
            }
        }

        if (aircraft.Loadout is { } loadout)
        {
            var toPlane = aircraft.PlaneModel?.GlobalTransform.AffineInverse() ?? Transform3D.Identity;
            foreach (var gun in loadout.Guns)
            {
                plane.GunsLoaded[gun] = gun.Ammo;
                if (!gun.IsTurret && gun.Slot is >= 1 and <= CustomPlaneDef.GunSlots)
                {
                    foreach (var muzzle in gun.Muzzles)
                    {
                        string zone = ZoneOfMuzzle((toPlane * muzzle.GlobalPosition).X);
                        plane.Holds(zone, PlaneInstance.GunPart(gun.Slot - 1));
                        plane.MuzzlesIn(zone).Add((gun, muzzle));
                    }
                }
            }

            foreach (var pylon in loadout.Hardpoints)
            {
                // A duel is guns only: the racks stay hung, emptied before the load is counted, so the hold keeps the rockets.
                if (Duel)
                {
                    pylon.Ammo = 0;
                }

                plane.PylonsLoaded[pylon] = pylon.Ammo;
            }
        }

        Break(plane, plane.Carried);
    }

    // Decision 14 for a hit taken now: a zone whose structure a hit reached damages what it holds.
    private void BreakHitParts(GangPlane plane)
    {
        if (plane.Crashed || plane.Aircraft.Damage is not { } damage)
        {
            return;
        }

        foreach (var (zone, parts) in plane.ZoneParts)
        {
            if (damage.Parts.TryGetValue(zone, out var state) && state.Hp < state.Def.MaxHp && plane.Breached.Add(zone))
            {
                // Decision 43: a breach silences only this zone's muzzles, so a pair fires on from its
                // other side. A gun's last muzzle stays bound, since the reticle reads their midpoint.
                foreach (var (gun, muzzle) in plane.MuzzlesIn(zone))
                {
                    if (gun.MuzzleCount > 1)
                    {
                        gun.Muzzles = gun.Muzzles.Where(m => m != muzzle).ToArray();
                    }
                    else
                    {
                        Silence(plane, gun);
                    }
                }

                Break(plane, parts, wholeGuns: false);
            }
        }
    }

    // Decision 14: a damaged gun cannot fire and a damaged engine loses thrust, in a career sortie only.
    // A carried damaged gun is silent whole; a breach mid-sortie silences its muzzles first.
    private void Break(GangPlane plane, PlaneParts parts, bool wholeGuns = true)
    {
        var fresh = parts & ~plane.Broken;
        if (fresh == PlaneParts.None)
        {
            return;
        }

        plane.Broken |= fresh;
        foreach (var gun in plane.Aircraft.Loadout?.Guns ?? Array.Empty<GunGroup>())
        {
            if (wholeGuns && !gun.IsTurret && gun.Slot is >= 1 and <= CustomPlaneDef.GunSlots && fresh.HasFlag(PlaneInstance.GunPart(gun.Slot - 1)))
            {
                Silence(plane, gun);
            }
        }

        if (fresh.HasFlag(PlaneParts.Engine))
        {
            plane.Aircraft.ThrustScale = CareerTunes.Default.DamagedEngineThrust;
        }

        Log.Info("core", $"career: plane {plane.Seat.Plane} ({plane.Aircraft.Name}) {fresh} damaged{(plane.Carried.HasFlag(fresh) ? " before the sortie" : "")}");
    }

    private void Post(string line, HudMessages.Side side = HudMessages.Side.Neutral)
    {
        foreach (var rig in _rigs)
        {
            rig.Controller?.MessageStack?.Post(line, side);
        }
    }

    // The captain's enemy selection as a gunner can hold it: a supply dump's site is its damage pool.
    private object? TargetOf(FlightController captain)
    {
        if (captain.Targeting?.Current is not { Class: TargetClass.Enemy } current)
        {
            return null;
        }

        return current.Source is ObjectiveSite site
            ? _targets.FirstOrDefault(t => string.Equals(t.Copy.GetParent()?.Name.ToString(), site.Node, StringComparison.OrdinalIgnoreCase))?.Pool
            : current.Source;
    }

    // Attack my target writes the captain's target straight onto the gunner, which holds it while it
    // lives (GunnerAcquisition). The other orders take effect in Stand.
    private void Obey(ObeyedOrder obeyed)
    {
        var plane = _wingmen[obeyed.Wingman];
        if (obeyed.Order == FlightOrder.AttackMyTarget && plane.Aircraft.Pilot?.Gunner is { } gunner
            && TargetPool.TryTargetGeometry(obeyed.Target, out _, out _, out _, out bool live) && live)
        {
            // Ordered, not ranked: a stale rank snapshot of the same object would let the hold re-rank it away.
            gunner.OrderTarget(obeyed.Target!);
        }

        Log.Info("core", $"career: wingman {plane.Aircraft.Name} obeys {obeyed.Order} at {_elapsed:0.0} s");
    }

    // One wingman's standing order on its aircraft, every step. Engage at will and Attack my target
    // free the escort to chase. Cover me hands the gunner the nearest attacker of the captain and frees
    // the escort only onto one, inside the Teamwork leash. Use rockets shortens the rocket wait.
    private void Stand(int wingman)
    {
        var plane = _wingmen[wingman];
        if (plane.Crashed || plane.Aircraft.Pilot is not { } pilot)
        {
            return;
        }

        var tunes = CareerTunes.Default;
        bool cover = _orders.Order(wingman) == FlightOrder.CoverMe;
        if (cover && pilot.Gunner is { } gunner && !AttacksCaptain(gunner.Target) && NearestAttacker(plane.Aircraft.WorldPosition) is { } attacker)
        {
            gunner.Target = attacker;
        }

        if (pilot.Escort is { } escort)
        {
            escort.FreeToEngage = !cover || AttacksCaptain(pilot.Gunner?.Target);
            escort.LeashM = cover ? tunes.CoverLeash(_orders.Teamwork(wingman)) : null;
        }

        if (pilot.Rocketeer is { } rockets)
        {
            rockets.RefireScale = _orders.Rockets(wingman) ? tunes.RocketOrderRefireShare : 1f;
        }
    }

    // The spec's traitor wingman, still flying at the warning's second, is named on the radio. After the gap it
    // leaves the escort and the orders for the enemy team, after the captain. Its down meets no objective.
    private void StepTraitor()
    {
        var tunes = CareerTunes.Default;
        if (_traitor == null && _session.CareerSortie?.Traitor is { } id && _elapsed >= tunes.TraitorWarnSeconds)
        {
            _traitor = _wingmen.Find(w => w.Seat.Pilot?.Id == id && !w.Crashed && w.Aircraft.InPlay);
            if (_traitor != null)
            {
                Post("RADIO: WINGMAN ON A PRIVATE CHANNEL", HudMessages.Side.Enemy);
                Log.Info("core", $"career: wingman {_traitor.Aircraft.Name} (crew {id}) is heard on a private frequency after {_elapsed:0.0} s");
            }
        }

        if (_traitor == null || _turned || _elapsed < tunes.TraitorWarnSeconds + tunes.TraitorTurnGapSeconds)
        {
            return;
        }

        if (_traitor.Crashed)
        {
            // Downed between the warning and the turn: an ordinary wingman's crash.
            _traitor = null;
            return;
        }

        _turned = true;
        int wingman = _wingmen.IndexOf(_traitor);
        _wingmen.RemoveAt(wingman);
        _orders.Remove(wingman);
        var ai = _traitor.Aircraft;
        ai.Team = InstantActionRuntime.EnemyTeam;
        if (ai.Pilot is { } pilot)
        {
            pilot.Escort = null;
            InstantActionRuntime.ApplyActorVolumes(pilot.Machine);
            if (pilot.Gunner != null && _rigs.Count > 0 && _rigs[0].Controller is { } captain)
            {
                pilot.Gunner.PrimaryTargetName = "player";
                pilot.Gunner.OrderTarget(captain);
            }
        }

        Post("YOUR WINGMAN HAS TURNED TRAITOR", HudMessages.Side.Enemy);
        Log.Info("core", $"career: wingman {ai.Name} turns traitor after {_elapsed:0.0} s, on team {ai.Team} after the captain");
    }

    // ponytail: an attacker is an enemy aircraft whose gunner holds the captain; flak aiming at the captain is not one.
    private bool AttacksCaptain(object? target) =>
        target is FlightController { InPlay: true } enemy && _rigs.Count > 0
        && ReferenceEquals(enemy.Pilot?.Gunner?.Target, _rigs[0].Controller);

    private FlightController? NearestAttacker(Vector3 from) =>
        _enemies.Concat(_third).Select(e => e.Aircraft).Concat(_turned ? new[] { _traitor!.Aircraft } : Array.Empty<FlightController>()).Where(AttacksCaptain)
            .OrderBy(a => a.WorldPosition.DistanceSquaredTo(from)).FirstOrDefault();

    /// <summary>The four controls a relaunch offer reads, as one step holds them.</summary>
    internal readonly record struct RelaunchKeys(bool Respawn, bool Confirm, bool Up, bool Down);

    /// <summary>The relaunch offered to a downed captain (decision 15), engine-free: the spares' names,
    /// the seconds left and the list's pick. It reads each step's controls by their edges, so one held
    /// through the down fires nothing until let go. A fresh respawn press opens the list. Up and down
    /// move the pick, wrapping, and respawn or confirm then launches it.</summary>
    internal sealed class RelaunchOffer
    {
        // Every control as held at the down, so none reads as a press before it is let go.
        private RelaunchKeys _was = new(true, true, true, true);

        public RelaunchOffer(IReadOnlyList<string> spares, float seconds)
        {
            Spares = spares;
            Left = seconds;
        }

        public IReadOnlyList<string> Spares { get; }

        /// <summary>The seconds left to pick before the sortie ends; the list open or not, they run.</summary>
        public float Left { get; private set; }

        public bool Open { get; private set; }

        public int Pick { get; private set; }

        public bool Expired => Left <= 0f;

        /// <summary>One step of <paramref name="dt"/> with <paramref name="held"/>: the spare to launch,
        /// or null.</summary>
        public int? Step(float dt, RelaunchKeys held)
        {
            var was = _was;
            _was = held;
            Left -= dt;
            if (Expired || Spares.Count == 0)
            {
                return null;
            }

            if (!Open)
            {
                Open = held.Respawn && !was.Respawn;
                return null;
            }

            if ((held.Respawn && !was.Respawn) || (held.Confirm && !was.Confirm))
            {
                return Pick;
            }

            if (held.Up && !was.Up)
            {
                Pick = (Pick + Spares.Count - 1) % Spares.Count;
            }

            if (held.Down && !was.Down)
            {
                Pick = (Pick + 1) % Spares.Count;
            }

            return null;
        }
    }

    // B11's boarding on the transport's crane, C4/M03's docking film on this world's crane. The plane rides a
    // carriage under the hook point on cg_hookup_player's script while the crane runs cg_hook_motion's two.
    // Then cg_unhook_player's script lets it go at its boarding speed.
    private sealed class DockingRun
    {
        // The slowest a plane leaves the hook, so one boarded nearly stalled still flies off.
        private const float MinLeaveSpeed = 30f;

        private readonly AnimRuntime _world;
        private readonly FlightController _plane;
        private readonly Node3D _carriage;
        private readonly List<Mech3.Anim.ScriptPlayback> _hookup;
        private readonly SiScript _ride;
        private readonly SiScript _leave;
        private readonly float _speed;
        private Mech3.Anim.ScriptPlayback? _unhook;
        private float _t;

        private DockingRun(AnimRuntime world, FlightController plane, Node3D carriage, List<Mech3.Anim.ScriptPlayback> hookup, SiScript ride, SiScript leave)
        {
            _world = world;
            _plane = plane;
            _carriage = carriage;
            _hookup = hookup;
            _ride = ride;
            _leave = leave;
            _speed = Math.Max(MinLeaveSpeed, plane.WorldVelocity.Length());
        }

        // The film's length: the ride on the hook, then the release.
        public float Seconds => _ride.Duration + _leave.Duration;

        // The film started on plane, or null where the world or the install lacks it, so the boarding takes no time.
        public static DockingRun? Start(CareerDirector director, FlightController plane)
        {
            if (director._world is not { } world || director._hookpoint is not { } point || point.GetParent() is not Node3D hook
                || hook.GetParent() is not Node3D crane || director.MissionAnim?.Invoke(DockingWorld, DockingMission) is not { } film)
            {
                return null;
            }

            SiScript? Script(string anim, string objectName) => film.Defs.FirstOrDefault(d => d.AnimName == anim) is { } def
                ? def.SiScriptIds.Select(film.Script).FirstOrDefault(s => s?.ObjectName == objectName)
                : null;
            if (Script(DockingHookup, "player") is not { } ride || Script(DockingUnhook, "player") is not { } leave)
            {
                return null;
            }

            var carriage = new Node3D { Name = DockingCarriage };
            point.AddChild(carriage);
            var hookup = new List<Mech3.Anim.ScriptPlayback> { new(world, carriage, ride) };
            foreach (var (node, name) in new[] { (crane, Crane), (hook, CraneHook) })
            {
                if (Script(DockingCrane, name) is { } script)
                {
                    hookup.Add(new(world, node, script));
                }
            }

            plane.Held = true;
            world.Play(HookExtend);
            var run = new DockingRun(world, plane, carriage, hookup, ride, leave);
            run.Place();
            return run;
        }

        // One step of the film; true once it has let the plane go.
        public bool Step(float dt)
        {
            _t += dt;
            if (_t < _ride.Duration)
            {
                foreach (var playback in _hookup)
                {
                    playback.Seek(_t);
                }
            }
            else
            {
                if (_unhook == null)
                {
                    _unhook = new(_world, _carriage, _leave);
                    _world.Play(HookRetract);
                }

                _unhook.Seek(_t - _ride.Duration);
            }

            Place();
            return _t >= Seconds;
        }

        // The plane let go off the carriage's last pose, flying along its nose.
        public void Release()
        {
            if (_plane.Held)
            {
                _plane.ReleaseHeld(-_carriage.GlobalBasis.Z * _speed);
            }

            _carriage.QueueFree();
        }

        private void Place()
        {
            var at = _carriage.GlobalPosition;
            _plane.PlaceHeld(at, at - _carriage.GlobalBasis.Z);
        }
    }

    // One seated gang plane in the air, and what it has taken, spent and scored since Begin.
    private sealed class GangPlane
    {
        private PlaneReport? _settled;

        public GangPlane(CareerSeatSpec seat, FlightController aircraft)
        {
            Seat = seat;
            Aircraft = aircraft;
            Carried = (PlaneParts)seat.DamagedParts;
        }

        public CareerSeatSpec Seat { get; }

        public FlightController Aircraft { get; }

        // The parts damaged before the sortie, and every part damaged so far.
        public PlaneParts Carried { get; }

        public PlaneParts Broken { get; set; }

        public bool Crashed { get; set; }

        public bool Bailed { get; set; }

        public int Kills { get; set; }

        // The injury rolled at its crash, null before one.
        public InjuryOutcome? Injury { get; set; }

        // Whether Settle froze the report, which no longer reads the aircraft.
        public bool IsSettled => _settled != null;

        // Each zone's armour once the carried damage is on, and the parts each zone holds.
        public Dictionary<string, float> ArmourAtStart { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, PlaneParts> ZoneParts { get; } = new(StringComparer.OrdinalIgnoreCase);

        // The zones breached so far, and the gun muzzles each zone holds.
        public HashSet<string> Breached { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, List<(GunGroup Gun, Node3D Muzzle)>> ZoneMuzzles { get; } = new(StringComparer.OrdinalIgnoreCase);

        // Each gun's and pylon's load at the start, less what a damaged gun never fired.
        public Dictionary<GunGroup, int> GunsLoaded { get; } = new();

        public Dictionary<Hardpoint, int> PylonsLoaded { get; } = new();

        public void Holds(string zone, PlaneParts part) =>
            ZoneParts[zone] = ZoneParts.GetValueOrDefault(zone) | part;

        public List<(GunGroup Gun, Node3D Muzzle)> MuzzlesIn(string zone)
        {
            if (!ZoneMuzzles.TryGetValue(zone, out var list))
            {
                ZoneMuzzles[zone] = list = new();
            }

            return list;
        }

        // The report as it stands now, kept from here on: the relaunch frees the aircraft it reads.
        public void Settle() => _settled = Report();

        public PlaneReport Report(bool withdrawn = false)
        {
            if (_settled != null)
            {
                return _settled;
            }

            var zones = new int[ZoneNames.Length];
            for (int z = 0; z < zones.Length; z++)
            {
                if (Aircraft.Damage?.Parts.TryGetValue(ZoneNames[z], out var zone) == true && ArmourAtStart.TryGetValue(ZoneNames[z], out float start))
                {
                    zones[z] = Math.Max(0, (int)MathF.Round(start - zone.Armor));
                }
            }

            var rounds = new Dictionary<AmmoLine, int>();
            foreach (var (gun, loaded) in GunsLoaded)
            {
                if (loaded - gun.Ammo > 0 && AmmoLine.OfWeapon(gun.Weapon.Id) is { } line)
                {
                    rounds[line] = rounds.GetValueOrDefault(line) + loaded - gun.Ammo;
                }
            }

            var rockets = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (pylon, loaded) in PylonsLoaded)
            {
                if (loaded - pylon.Ammo > 0)
                {
                    rockets[pylon.Weapon.Id] = rockets.GetValueOrDefault(pylon.Weapon.Id) + loaded - pylon.Ammo;
                }
            }

            return new PlaneReport
            {
                Plane = Seat.Plane,
                Pilot = Seat.Pilot?.Id,
                ZoneDamage = zones,
                PartsHit = Broken & ~Carried,
                Crashed = Crashed,
                Bailed = Bailed,
                Withdrawn = withdrawn && !Crashed,
                Injury = Injury,
                Kills = Kills,
                RoundsFired = rounds,
                RocketsFired = rockets,
            };
        }
    }
}
