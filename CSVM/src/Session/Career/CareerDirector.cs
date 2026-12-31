using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Bindings;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Net;
using CSVM.Session.InstantAction;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>A side of the map a win with no hookup leaves by (<see cref="CareerDirector.WayOut"/>). North is world -Z.</summary>
public enum MapEdge
{
    North,
    South,
    East,
    West,
}

/// <summary>One zeppelin a career sortie builds: its record, its team and the seat it holds at. A null
/// seat flies its record's net, found by name in <paramref name="Route"/> before the chapter's nets.</summary>
public readonly record struct CareerHull(ZeppelinDef Def, int Team, Vector3? Seat, AiNet? Route = null)
{
    /// <summary>Whether the hull flies a route: it holds no seat. The career's height rule raises only such a hull.</summary>
    public bool Flown => Seat == null;
}

/// <summary>How a career sortie ended: the primary counted as met, every objective met, the captain
/// down or the player quit, and the sim seconds flown. It carries the result the career applies.
/// A quit pays for what was met before it, so a quit before the primary is a failure.</summary>
public sealed record SortieEnding(bool PrimaryMet, IReadOnlyList<MissionObjective> Met, bool CaptainDown, bool Quit, float Elapsed, SortieResult Result);

/// <summary>One placed ground target: its prefab, the copy standing in the world, the copy's own
/// damage pool and the guns adopted on it. Its strike site is <see cref="Site"/>.</summary>
public sealed record CareerTarget(string Prefab, Node3D Copy, DestructibleRegistry.Instance? Pool, IReadOnlyList<TurretController> Guns, int Site = 0)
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
/// fading at its end (<see cref="FlownOut"/>), a near win flying home to hook up (<c>Mooring.HookArmed</c>).
/// It is <c>GameSession</c>'s nullable director beside the Instant Action one, and not a Node.
/// </summary>
public sealed class CareerDirector
{
    /// <summary>The mission folder every chapter ships that hosts a sortie: its Instant Action one, so
    /// no campaign script runs.</summary>
    public const string HostMission = "IA1";

    /// <summary>The prefix of the gang's class hull's node, ahead of its class's name.</summary>
    public const string GangNodePrefix = "gang_";

    /// <summary>Seconds the captain flies on after the ending, Instant Action's own hold. Nothing
    /// flown in them reaches the result.</summary>
    public const float FlyOutSeconds = InstantActionRuntime.WrapupHoldS;

    /// <summary>The fly-out's last seconds, over which the screen fades to black.</summary>
    public const float FlyOutFadeSeconds = 0.5f;

    /// <summary>The way out's objective site key (<see cref="WayOut"/>).</summary>
    internal const string ExitSite = "career_exit";

    // How far inside the map's edge the way out stands, so the captain reaches it before the edge turns the plane. TUNE.
    internal const float ExitInsetM = 500f;

    // How often a co-op guest sends its plane's changed report words: every half second of fixed steps. Its down sends
    // them at once. The host settles at its ending, so its fold misses this last stretch of fire and the link's delay. TUNE.
    private const int ReportSteps = 30;

    // The bits of a CareerMarks word's subject (NetWorldEvent.CareerMarks); the way out's edge rides above them.
    private const int StruckMark = 1;
    private const int BoardedMark = 2;
    private const int HookMark = 4;
    private const int ExitMark = 8;
    private const int EdgeShift = 4;
    private const int RouteShift = 6;

    // The films a CareerFilm word names (NetWorldEvent.CareerFilm).
    private const int LaunchFilmWord = 1;
    private const int DockingFilmWord = 2;

    // How near the trapeze a guest's reported plane must be for its copy to join (G62): past its slot, short of the start.
    private const float JoinedM = 500f;

    // How far under the gang hull's lowest collision a guest's slot stands (GuestSlot). CSVM's own margin, a few airframes'
    // bound radii, since the original flies no co-op launch.
    private const float GuestClearanceM = 30f;

    // The least a guest leaves its slot at, over its own stall speed. The launch speed is the authored spawn speed, under
    // the stall of the stock fighters. CSVM's own margin, an approach's 1.3 Vs.
    private const float GuestStallMargin = 1.3f;

    private readonly WorldSpec _worldSpec;
    private readonly HashSet<int> _met = new();

    // The co-op guests the host granted their one relaunch.
    private readonly HashSet<int> _guestsRelaunched = new();

    // Refilled where a step reads them, so it allocates none (Rigged, Guests, Seated).
    private readonly List<FlightController> _rigged = new();
    private readonly List<FlightController> _guests = new();
    private readonly List<FlightController> _humans = new();
    private readonly List<FlightController> _gang = new();
    private readonly List<FlightController> _seated = new();

    private List<PlayerRig> _rigs = new();
    private ProjectilePool? _projectiles;
    private float _elapsed;
    private int _looted;
    private int _dumpsDown;

    // What is left of the fly-out once the sortie has ended.
    private float _flyOut;

    // A near win's way home: the result is fixed but not yet handed on, until the hookup or the
    // window's end (Hand).
    private bool _homeward;

    // The captain is down for good while a co-op guest still flies: the sortie goes on until every human is down.
    private bool _captainOut;

    // B12: whether a smuggling run's last minute has been posted.
    private bool _lastMinute;
    private bool _ceilingWarned;

    // Whether the way out is selected for the captain.
    private bool _exitMarked;

    // A co-op guest's spare asked for and unanswered, its report words as last sent, and the steps since.
    private int? _asked;
    private Dictionary<int, float> _sentWords = new();
    private int _reportStep;

    // The objective markers as the host last sent them, or as a guest last took them.
    private int _marks;

    // An exhibition's danger zones flown, as last sent to the guests.
    private int _zonesSent;

    // G62: each guest's plane held out of play while the captain hangs on the trapeze, with its wingman seat.
    private List<(FlightController Plane, int Wing)> _waiting = new();

    // The gang hull's lowest collision point, which every guest's slot stands below.
    private float _hullFloor = float.PositiveInfinity;

    private float? _sight;

    /// <summary>A director over <paramref name="mission"/>, with no actors until the session builds them.
    /// Internal so the unit tests step one with no engine.</summary>
    internal CareerDirector(WorldSpec worldSpec, ProbeSpec probes, Contract contract, MissionSpec mission, SiteCatalogue catalogue)
    {
        _worldSpec = worldSpec;
        Contract = contract;
        Mission = mission;
        Tunes = TunesOf(worldSpec);
        Mooring = new Mooring(mission.PlayerStart, () => _elapsed);
        Relaunch = new Relaunch(contract.Seed, Seats, mission.WingmanSeats, Tunes, () => _rigs.Count > 0 ? _rigs[0].Controller : null, line => Post(line));
        GangFlight = new GangFlight(this, worldSpec, probes, () => _elapsed, Post, () => _rigs);
        Opposition = new Opposition(this, worldSpec, catalogue, () => _elapsed, line => Post(line), () => _rigs.Count > 0 ? _rigs[0].Controller : null, GangFlight.Score);
        Site = new Site(this, worldSpec, () => _elapsed, line => Post(line));
        Pickup = new Pickup(this, () => _elapsed, line => Post(line));
    }

    /// <summary>Raised once: the step every objective is met, the moment the captain is down, or
    /// when the player leaves through the pause menu (<see cref="Quit"/>). A win that can hook up
    /// raises it at the hookup or the end of the way home instead.</summary>
    public event Action<SortieEnding>? Ended;

    /// <summary>Raised once, the step the fly-out's fade reaches black. A quit leaves at once and
    /// never raises it.</summary>
    public event Action? FlewOut;

    public Contract Contract { get; }

    public MissionSpec Mission { get; private set; }

    /// <summary>The record a near sortie builds the gang's zeppelin from, its mooring's own
    /// (<see cref="MissionSpec.Zeppelin"/>). Null on a far sortie or an unread record.</summary>
    public ZeppelinDef? GangHull { get; private init; }

    /// <summary>The class the gang's hull is built as (<see cref="CareerSortieSpec.ZeppelinClass"/>), on its record's seat and
    /// route under <see cref="GangNodePrefix"/> and the class's name. Null where the spec names none and the mooring's own hull flies.</summary>
    public ZeppelinClass? GangClass { get; private init; }

    /// <summary>The gang's ship's name (<see cref="CareerSortieSpec.ZeppelinName"/>), null for a launch with no career behind it.</summary>
    public string? GangName => _worldSpec.CareerSortie?.ZeppelinName;

    /// <summary>The record a client defence or an escort builds the client's hull from (<see cref="MissionSpec.Client"/>),
    /// its survivor threshold <see cref="CareerSorties.ClientRequired"/>'s. Null on every other job or an unread record.</summary>
    public ZeppelinDef? ClientHull { get; private init; }

    /// <summary>The record an assault's target or a cargo raid's transport is built from (<see cref="MissionSpec.EnemyZeppelin"/>),
    /// re-aimed at <c>player</c>. Null on every other job or an unread record.</summary>
    public ZeppelinDef? EnemyHull { get; private init; }

    /// <summary>The world's mooring mission, near or far, whose compiled archive the session admits the
    /// plane's hook pair (<see cref="Mooring.HookAnims"/>) and a near sortie's hookup from. Null on a world with no zeppelin record.</summary>
    public string? HookMission { get; private init; }

    /// <summary>Every zeppelin the session builds for this sortie. The gang's comes first, at its mooring
    /// seat or on a generated world's racetrack. A client's holds at its record.
    /// An escort's client flies its net, as an assault's target does on the enemy team.</summary>
    public IReadOnlyList<CareerHull> Hulls
    {
        get
        {
            var hulls = new List<CareerHull>();
            if (GangHull != null)
            {
                hulls.Add(GangTrack is { } track ? Placed(GangHull, AimAssist.PlayerTeam, null, track)
                    : Placed(GangHull, AimAssist.PlayerTeam, Mission.Zeppelin?.Position ?? GangHull.Position, Mission.Zeppelin));
            }

            if (ClientHull != null)
            {
                // B14: an escort's client flies its record's net; a client defence's holds.
                hulls.Add(Placed(ClientHull with { Position = Mission.Client?.Position ?? ClientHull.Position }, AimAssist.PlayerTeam, Escort ? null : Mission.Client?.Position ?? ClientHull.Position, Mission.Client));
            }

            if (EnemyHull != null)
            {
                // B15: a hunt's navy hull holds where the generator put it, off the mooring. A flown hull with no route starts at the spec's
                // position, its record's unless a scenario's `at` moved it (ScenarioMission), as does a client's.
                hulls.Add(Placed(EnemyHull with { Position = Mission.EnemyZeppelin?.Position ?? EnemyHull.Position }, InstantActionRuntime.EnemyTeam,
                    Defence ? Mission.EnemyZeppelin?.Position : null, Mission.EnemyZeppelin));
            }

            hulls.AddRange(TrafficHulls.Select(t => t.Hull));
            return hulls;
        }
    }

    /// <summary>The sortie's neutral traffic, built after the job's hulls on routes none of them flies. Empty in a co-op
    /// sortie and under <c>--det</c> without <c>--traffic</c>.</summary>
    public IReadOnlyList<TrafficHull> TrafficHulls { get; private init; } = Array.Empty<TrafficHull>();

    /// <summary>Whether a hookup ends the sortie now: the objectives are met and it is on its way
    /// home. The session ticks the approach trigger only while this holds, so an earlier pass
    /// starts nothing. A released double-cross opens it before the ending, the gang's way out (B13). A guest's is its host's.</summary>
    public bool HookOpen => Replicated ? (_marks & HookMark) != 0 && Ending == null
        : _homeward || (Opposition.DoubleCrossReleased && Mooring.HookArmed && Ending == null);

    /// <summary>Whether the sortie ended on the hook: the session holds the film's last frame
    /// through the fade.</summary>
    public bool LeavingOnHook { get; private set; }

    /// <summary>The flight's start, the captain's entry of the session's spawn list.</summary>
    public SpawnPoint Start => new(Mission.PlayerStart, Mission.PlayerHeadingDeg);

    /// <summary>Every route of the sortie's catalogue as the net a follower walks, for the AI net overlay.</summary>
    public IReadOnlyList<AiNet> Nets => Opposition.Nets;

    /// <summary>How the sortie ended, null while it flies.</summary>
    public SortieEnding? Ending { get; private set; }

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
    /// fit go for its buildings, lost when <see cref="CareerSorties.SiteLost"/> holds (B19).</summary>
    public bool GroundDefence => Contract.Job == JobType.GroundDefence;

    /// <summary>Whether this sortie keeps a client's train running to the end of its run: raiders on its cars, lost with its locomotive.</summary>
    public bool TrainDefence => Contract.Job == JobType.TrainDefence;

    /// <summary>Whether this sortie stops an enemy train before the end of its run: won with its locomotive, lost as it arrives.</summary>
    public bool TrainAttack => Contract.Job == JobType.TrainAttack;

    /// <summary>Whether a friendly hull flies in this sortie's job: false on an ambush on the way (C21, C22), which has none.</summary>
    public bool Hulled => Mission.OnTheWay is not (DefenceKind.Crossing or DefenceKind.Overland);

    /// <summary>Whether this sortie is a smuggling run (B12): its route flown under a ceiling inside <see cref="SmuggleClock"/>.</summary>
    public bool Smuggling => Contract.Job == JobType.Smuggling;

    /// <summary>Whether the fly-out after the ending has run: the cue to leave for the menu. A quit
    /// leaves at once.</summary>
    public bool FlownOut => Ending != null && _flyOut <= 0f;

    /// <summary>How black the fly-out's fade sits: 0 until its last <see cref="FlyOutFadeSeconds"/>,
    /// then a ramp to 1 the step it is flown out.</summary>
    public float LeavingFade => Ending == null || FadeLifted ? 0f : Mathf.Clamp(1f - (_flyOut / FlyOutFadeSeconds), 0f, 1f);

    /// <summary>Whether the fade was lifted after the fly-out, where no menu takes over on black.</summary>
    public bool FadeLifted { get; set; }

    /// <summary>A win's way out with no hookup armed: the point <see cref="ExitInsetM"/> inside a map edge, picked as the
    /// objectives are met (<see cref="EdgePoint"/>). Crossing that edge's line ends the sortie. Null until then, and on a sortie that can hook up.</summary>
    public Vector3? WayOut { get; private set; }

    /// <summary>Whether the auto-dock button leaves through the open way out: a win with no hookup, on the host.</summary>
    public bool FlyOutOffered => !Replicated && WayOut != null && Ending == null;

    /// <summary>The edge <see cref="WayOut"/> stands inside, whose line alone ends the sortie.</summary>
    internal MapEdge ExitEdge { get; private set; }

    /// <summary>The share of a strike's targets down, its flak not counted.</summary>
    internal double LootShare => Site.Targets.Count(t => t.Prefab != MissionGenerator.FlakPrefab) is var all and > 0 ? Opposition.TargetsDown() / (double)all : 0.0;

    /// <summary>A smuggling run's time in seconds (<see cref="MissionGenerator.SmuggleClock"/>), from the sortie's own spec.</summary>
    internal float SmuggleClock => MissionGenerator.SmuggleClock(Mission, Tunes);

    /// <summary>The HUD line that opens the way home: "HOOK UP ON THE PANDORA".</summary>
    internal string HookUpLine => Lines.Format("career_flight.hook_up_on_the", RadioName(GangName));

    /// <summary>The world's area on the ground plane, X and Z in world space, which the session sets from
    /// <c>world1</c>. Null leaves a win with no hookup ending at once.</summary>
    internal Rect2? MapArea { get; set; }

    /// <summary>A mission's compiled animation archive by chapter and mission, or null. A hull borrowed from another mission is
    /// posed by that mission's resets (<see cref="Site.Pose"/>), and a raid boards on C4/M03's docking film through it. Unset, neither runs.</summary>
    internal Func<string, string, AnimArchive?>? MissionAnim { get; set; }

    /// <summary>The career's tunes as far as the flight reads them (<see cref="TunesOf"/>).</summary>
    internal CareerTunes Tunes { get; }

    /// <summary>The sortie's <see cref="SightOf"/>, read once its actors spawn; the unit tests' directors never read it.</summary>
    internal float Sight => _sight ??= SightOf(_worldSpec);

    /// <summary>The gang zeppelin's mooring: the hull's stow, the cargo-bay drop, the trapeze launch and its film, the hookup's arming and opening.</summary>
    internal Mooring Mooring { get; }

    /// <summary>The captain's relaunch after a down (zeppelin-travel decision 15): the spares, the offer and the session's swap.</summary>
    internal Relaunch Relaunch { get; }

    /// <summary>The sortie's site: its placed targets, the zeppelin runtime holding its hulls and the prize.</summary>
    internal Site Site { get; }

    /// <summary>The sortie's opposition: the enemies and their waves, the third parties, the double-cross, the rebels and the raiders.</summary>
    internal Opposition Opposition { get; }

    /// <summary>A rescue's pickup plane: its landing at the site, its wait and its take-off away.</summary>
    internal Pickup Pickup { get; }

    /// <summary>The gang in the air: the captain's and the wingmen's planes, their damage and stock, the orders and the traitor.</summary>
    internal GangFlight GangFlight { get; }

    /// <summary>Whether this is a co-op guest's director (phase 6 decision 11). It builds its host's sortie, flies its own
    /// seat with its relaunch and reports it, decides nothing, and ends at its host's word (<see cref="TakeWord"/>).</summary>
    internal bool Replicated { get; set; }

    /// <summary>A network seat's aircraft on this machine, its own or a copy; null off the wire.</summary>
    internal Func<int, FlightController?>? SeatAircraft { get; set; }

    /// <summary>The network seat this machine flies, a guest's own.</summary>
    internal int LocalSeat { get; set; }

    /// <summary>Sends one career word: the host's to every guest, a guest's to its host. Null off the wire.</summary>
    internal Action<WorldEventMessage>? SendWord { get; set; }

    /// <summary>Rebuilds a network seat, its own or a copy, on a relaunch spare's build and fit: the session's swap.</summary>
    internal Func<int, CareerSeatSpec, FlightController?>? SwapSeat { get; set; }

    /// <summary>Hands a guest's pane to the spectator camera at its last down: the session's <c>SpectateHandoff</c>.
    /// It is local to this machine, so nothing it does reaches the wire.</summary>
    internal Action<FlightController>? BeginSpectate { get; set; }

    // The mooring on its racetrack, null on a chapter's world, where the gang's hull holds its seat. Beside a hunt's navy hull
    // it lies on the far side, its straights broadside on. So the two keep clear, in reach of the navy's guns.
    private ZeppelinSite? GangTrack
    {
        get
        {
            if (Mission.Zeppelin is not { Route: not null } site)
            {
                return null;
            }

            float yaw = Mathf.DegToRad(site.YawDeg);
            if (Defence && Mission.EnemyZeppelin is { } navy)
            {
                var away = site.Position - navy.Position;
                yaw = Mathf.Atan2(-away.X, -away.Z) + (Mathf.Pi / 2f);
            }

            var heading = new Vector3(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));
            return site with { YawDeg = Mathf.RadToDeg(yaw), Net = "gang_track", Route = Mooring.Track("gang_track", site.Position, heading, heading.Cross(Vector3.Up), Tunes) };
        }
    }

    private IReadOnlyList<CareerSeatSpec> Seats => _worldSpec.CareerSortie?.Seats ?? Array.Empty<CareerSeatSpec>();

    // The seat a guest's machine flies, which its host gave it.
    private CareerSeatSpec? OwnSeat => Seats.FirstOrDefault(s => s.Guest == LocalSeat);

    // The jobs whose enemies are raiders on a friendly hull: torpedoes aboard, each ranking its own targets.
    private bool Raid => (Defence && Hulled) || ClientDefence || Escort;

    // The jobs that build a client's hull and are lost with it.
    private bool Guarding => ClientDefence || Escort;

    // The HUD's line for a defended client lost.
    private string LostLine => GroundDefence ? Lines.Text("career_flight.the_site_is_lost") : TrainDefence ? Lines.Text("career_flight.the_train_is_lost")
        : Lines.Format("career_flight.the_zeppelin_is_lost", RadioName(Guarding ? Mission.ClientName : GangName));

    /// <summary>The director for a career launch, or null outside one. A catalogue or spec that
    /// cannot be built warns and flies without a sortie, as a failed <c>--ia=</c> load does. The
    /// harvest reads each campaign mission through <paramref name="missionZrdr"/>.</summary>
    public static CareerDirector? TryCreate(WorldSpec spec, ProbeSpec probes, bool det, ZrdrSet root, ZrdrSet chapter, Func<string, string, ZrdrSet> missionZrdr)
    {
        if (CareerSorties.ContractFor(spec) is not { } launch)
        {
            return null;
        }

        var (contract, wingmen) = launch;
        var tunes = TunesOf(spec);
        Scenario? scenario = null;
        if (spec.CareerSortie?.ScenarioText is { } text)
        {
            var read = Scenario.Read(text, ModPlanes.Current);
            if (read.Scenario == null)
            {
                Log.Warn("core", $"career: the test flight's scenario does not load ({string.Join("; ", read.Reasons)}), flying without a sortie");
                return null;
            }

            scenario = read.Scenario;
        }

        string world = spec.Chapter;
        // B12: a --career-seed= launch hunts the roster ace a fresh career of that seed would.
        var ace = spec.CareerSortie?.Ace
            ?? (spec.CareerSeed is { } careerSeed ? Rivals.Roll(careerSeed, Factions.Shipped, AceNames.Shipped, tunes).Target(contract, 0)?.Spec : null);
        MissionSpec? mission;
        SiteCatalogue catalogue;
        ZeppelinDef? hull = null;
        ZeppelinClass? gangClass = null;
        ZeppelinDef? client = null;
        ZeppelinDef? enemy = null;
        IReadOnlyList<TrafficHull> traffic = Array.Empty<TrafficHull>();
        GeneratedWorld.Grid? grid = null;
        try
        {
            // A generated world's sites come from its own ground: the borrowed chapter's nets, starts
            // and zeppelins stand over ground it no longer has. Its zeppelin records are re-placed over
            // that ground (A20). A strike's base is pinned in both.
            grid = spec.GeneratedSeed is { } generatedSeed && spec.GeneratedBiome is { } biome
                ? GeneratedSites.Solve(biome, generatedSeed, contract, spec.GeneratedCoast) : null;
            var chapterSites = CareerSorties.HarvestSites(world, root, chapter, missionZrdr);
            var harvested = grid != null ? GeneratedSites.From(grid, hulls: chapterSites.Zeppelins) : chapterSites;
            catalogue = grid != null ? harvested : CareerLandSites.Load().OnLand(world, harvested);
            // A launch naming the gang's class moors the gang hull however far the fight is.
            bool ownHull = spec.CareerSeed != null && spec.CareerSortie?.ZeppelinClass != null;
            mission = CareerSorties.Generate(world, contract, catalogue, wingmen, contract.Job is JobType.Bounty or JobType.Duel ? AceNames.Load() : null, ace,
                (DefenceKind)(spec.CareerSortie?.Defence?.Kind ?? 0), scenario, spec.CareerSortie?.Seats?.Count(s => s.Guest != null) ?? 0, ownHull);
            Log.Info("core", $"career: {(spec.GeneratedSeed is { } over ? $"generated {spec.GeneratedBiome} {over} over {world}" : world)} catalogue: {catalogue.Routes.Count} routes, {catalogue.GroundCandidates.Count} of {harvested.GroundCandidates.Count} ground candidates on land, {catalogue.Spawns.Count} mission starts, {catalogue.Zeppelins.Count} zeppelin starts");
            if (mission?.Zeppelin is { } moored)
            {
                hull = Zeppelins.Load(missionZrdr(world, moored.Mission)).FirstOrDefault(d => d.Node.Equals(moored.Node, StringComparison.OrdinalIgnoreCase));
                // A prefix of its own, so a job's hull of the same class never shares the gang's node name.
                if (hull != null && spec.CareerSortie?.ZeppelinClass is { } gangName && ZeppelinCatalogue.Shipped.Classes.TryGetValue(gangName, out var cls))
                {
                    gangClass = cls;
                    hull = ZeppelinRigger.Record(cls, hull) with { Node = GangNodePrefix + cls.Name };
                }

                Log.Info("core", $"career: near the {world} mooring, the gang's {moored.Node} from {moored.Mission} at ({moored.Position.X:0},{moored.Position.Y:0},{moored.Position.Z:0}){(hull == null ? ", but its record cannot be read: no zeppelin" : "")}");
            }

            if (gangClass != null)
                Log.Info("core", $"career: the gang's hull flies as {gangClass.Name} (--career-own-zep=)");
            else if (ownHull && mission != null)
                Log.Warn("core", $"career: --career-own-zep={spec.CareerSortie?.ZeppelinClass} flies no gang hull: {(contract.Job == JobType.Duel ? "a duel launches from none" : catalogue.Mooring == null ? $"{world} has no mooring" : mission.Zeppelin != null ? "the mooring's record cannot be read" : "the raid is met on the way, far from any mooring")}");

            if (mission?.Client is { } guarded)
            {
                client = Zeppelins.Load(missionZrdr(world, guarded.Mission)).FirstOrDefault(d => d.Node.Equals(guarded.Node, StringComparison.OrdinalIgnoreCase));
                // The fallback's route is no client hull of the world's own.
                client = Classed(client, scenario?.AllyZeppelin?.Type ?? (mission.EnemyZeppelin == null ? spec.CareerSortie?.HullClass : null), contract, !guarded.Node.Equals(SiteCatalogue.ClientFallbackNode, StringComparison.OrdinalIgnoreCase));
                Log.Info("core", $"career: the client's {guarded.Node}, the {mission.ClientName}, from {guarded.Mission} at ({guarded.Position.X:0},{guarded.Position.Y:0},{guarded.Position.Z:0}){(client == null ? ", but its record cannot be read: no hull to defend" : "")}");
            }

            if (mission?.EnemyZeppelin is { } target)
            {
                // IA1's record authors no targets, so its broadside would never fire on its own.
                enemy = Zeppelins.Load(missionZrdr(world, target.Mission)).FirstOrDefault(d => d.Node.Equals(target.Node, StringComparison.OrdinalIgnoreCase)) is { } record
                    ? record with { Targets = new[] { "player" } }
                    : null;
                // A cargo raid's only transport of a world's own is C3's cargozep1, whose engines can die.
                enemy = Classed(enemy, scenario?.EnemyZeppelin?.Type ?? spec.CareerSortie?.HullClass, contract, contract.Job != JobType.CargoRaid || (grid == null && world == "C3"));
                Log.Info("core", $"career: the {CareerBriefing.Title(contract.Job).ToLowerInvariant()}'s {target.Node}, the {mission.EnemyZeppelinName}, from {target.Mission} at ({target.Position.X:0},{target.Position.Y:0},{target.Position.Z:0}) on net {target.Net}{(enemy == null ? ", but its record cannot be read: nothing to bring down" : "")}");
            }

            // shortcut: a co-op sortie carries no traffic, since a hull's turn to hostile is not sent to a guest. Send it to carry traffic there.
            if (mission != null && (spec.Traffic || !det) && !(spec.CareerSortie?.Seats?.Any(s => s.Guest != null) ?? false))
                traffic = TrafficOf(world, contract, catalogue, mission, missionZrdr);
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
        // A scenario flies as authored, as a unique contract does: no rolled weather, night, ambush or bonus, and its own weather kind.
        var modifiers = scenario != null ? ContractModifiers.Authored(scenario)
            : ContractModifiers.Roll(spec.GeneratedSeed != null ? contract with { Chapter = world } : contract, CareerWeather.Shipped, tunes);
        // A biome with weather states of its own flies the one its contract rolled (WorldSpec.SkyState), and the kind over it.
        // A kind named by --weather= beats the rolled one, as --sky= beats the rolled sky, and is not the contract's.
        modifiers = modifiers with { OverlayOverridden = modifiers.Overlay is { } overlay && overlay != spec.Weather };
        if (spec.Sky is { } own)
        {
            Log.Info("core", $"career: the sortie flies {spec.GeneratedBiome}'s {own} sky{(own.Equals(spec.SkyAsked, StringComparison.OrdinalIgnoreCase) ? ", asked by --sky=" : $", the contract's {modifiers.Sky?.Name ?? "default day"}")} under {BiomeProfile.NameOf(spec.Weather)}{(modifiers.OverlayOverridden ? ", asked by --weather=" : ", the contract's")}");
        }
        int shown = spec.CareerSortie?.Shown ?? 0;
        var sky = spec.CareerSortie;
        mission = MissionGenerator.WithThirdParties(CareerSorties.Lifted(mission, grid, modifiers.Ambush, contract.TargetFaction),
            contract, sky?.Heat ?? 0, sky?.Rival, sky?.Grudge ?? 0, sky?.Fame ?? 0,
            rivalAce: sky?.RivalAce is { } lead ? RolledAce.Of(lead, tunes) : null, huntersQuiet: sky?.HuntersQuiet ?? false, ally: sky?.Ally) with
        {
            WeatherMission = modifiers.Weather?.Mission,
            // Paid only where the night rolled is the sky flown, so a --sky= override pays nothing.
            RolledNight = modifiers.RolledNight && spec.SkyTime == BiomeProfile.SkyTime.Night,
            OverlayFlown = modifiers.Overlay != null && !modifiers.OverlayOverridden,
            Bonuses = modifiers.Bonuses,
            RevealedBonuses = modifiers.BonusesShown(shown).Count,
            AmbushRevealed = modifiers.AmbushShown(shown),
        };
        if (contract.Event == EventSortieKind.CameraPlane)
        {
            mission = MissionGenerator.WithCameraPlane(mission);
            Log.Info("core", $"career: the studio's camera plane flies with the gang");
        }

        if (contract.Job == JobType.Exhibition)
        {
            mission = UniqueContracts.WithCameras(mission, tunes);
            Log.Info("core", $"career: the studio's two camera autogyros film {UniqueContracts.NameOf(contract)}");
        }

        if (modifiers.DoubleCross)
        {
            mission = MissionGenerator.WithDoubleCross(mission, contract.EmployerFaction) with { DoubleCrossRevealed = modifiers.DoubleCrossShown(shown) };
            Log.Info("core", $"career: a double-cross by {contract.EmployerFaction} of {mission.ThirdParties.Count(f => f.Wave == EnemyWave.DoubleCross)} aircraft, held until the primary ({(mission.DoubleCrossRevealed ? "revealed" : "hidden")})");
        }

        // Third parties, the camera plane and a double-cross take the lifted start's height over ground of their own.
        mission = CareerSorties.Lifted(mission, grid, ambush: false);
        string from = spec.CareerSeed is { } flag ? (spec.CareerDirect ? $"--career-contract-seed={flag}" : $"--career-seed={flag}") : scenario != null ? $"the test flight of {scenario.Name}" : "the menu";
        Log.Info("core", $"career: {contract.Job} threat {contract.Threat} seed {contract.Seed} from {from}: {mission.Enemies.Count} enemies ({mission.Enemies.Count(e => e.Wave == EnemyWave.Reserve)} in reserve), {mission.Targets.Count} targets, {mission.WingmanSeats} wingmen, start ({mission.PlayerStart.X:0},{mission.PlayerStart.Y:0},{mission.PlayerStart.Z:0}) heading {mission.PlayerHeadingDeg:0}");
        foreach (string line in CareerBriefing.Lines(mission, spec.GeneratedBiome is { } biome ? BiomeProfile.Named(biome)?.Sortie : null))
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

        return new CareerDirector(spec, probes, contract, mission, catalogue)
        {
            GangHull = hull,
            GangClass = gangClass,
            ClientHull = client == null ? null : client with { NumHealthyRequired = CareerSorties.ClientRequired(client.Healthy.Count) },
            EnemyHull = enemy,
            TrafficHulls = traffic,
            HookMission = catalogue.Mooring?.Mission,
        };
    }

    /// <summary>The session's spawn list, one entry per network seat: a guest's wingman slot off <see cref="Start"/>,
    /// every other seat on it. Each plane is built where it starts, on every machine.</summary>
    // ⚠ Never warp a guest off the captain's start. A moved airframe body reaches the physics space a step late.
    // The captain's first sweep strikes it there (G62).
    public List<SpawnPoint> SeatStarts(int seats) => Enumerable.Range(0, Math.Max(1, seats)).Select(seat =>
    {
        int wing = Enumerable.Range(1, Math.Max(0, Math.Min(Seats.Count - 1, Mission.WingmanSeats))).FirstOrDefault(i => seat > 0 && Seats[i].Guest == seat);
        var slot = InstantActionRuntime.WingmanSlotFor(Math.Max(0, wing - 1));
        return wing == 0 ? Start
            : new SpawnPoint(slot.Off(Start.Position, Start.Forward), Start.HeadingDeg);
    }).ToList();

    /// <summary>The player left through the pause menu: the sortie ends paying for the objectives met
    /// so far. Without the primary it is a failure. The damage taken and the stock fired count.
    /// On the way home it leaves at once, the planes ferried. Nothing otherwise once it has ended.</summary>
    public void Quit()
    {
        // A guest leaves through its door; the sortie and its result are the host's.
        if (Replicated)
        {
            return;
        }

        if (_homeward)
        {
            _flyOut = 0f;
            Hand(hooked: false);
            return;
        }

        Finish(captainDown: _captainOut, quit: true);
    }

    /// <summary>The auto-dock button pressed while <see cref="FlyOutOffered"/>: ends the win as crossing the way out's line does.</summary>
    public void FlyOut()
    {
        if (FlyOutOffered)
        {
            Log.Info("core", $"career: auto-dock flies out after {_elapsed:0.0} s");
            Finish(captainDown: _captainOut);
        }
    }

    /// <summary>The career's tunes for <paramref name="spec"/>'s sortie. Only pilot death and Ironman ride the spec, since no
    /// other option moves a flight tune. Fees and costs settle at the career's debrief, on the career's own tunes.</summary>
    internal static CareerTunes TunesOf(WorldSpec spec) => CareerTunes.Default.For(CareerOptions.Default with
    {
        PilotDeath = spec.CareerSortie?.PilotDeath ?? true,
        Ironman = spec.CareerSortie?.Ironman ?? false,
    });

    /// <summary>The share of their ranges every pilot, turret and flak gun of <paramref name="spec"/>'s sortie notices a target at:
    /// <see cref="SortieTunes.NightSight"/> on a career night, else 1. Over a generated world night is the flown sky's time, over a
    /// chapter the world's own night (<see cref="CareerWeather.Night"/>). An air race and every other mode keep 1.</summary>
    internal static float SightOf(WorldSpec spec, CareerWeather? weather = null)
    {
        if (!spec.Career || spec.CareerRace != null)
        {
            return 1f;
        }

        bool night = spec.GeneratedSeed != null
            ? spec.SkyTime == BiomeProfile.SkyTime.Night
            : (weather ?? CareerWeather.Shipped).Night(spec.Chapter);
        return night ? TunesOf(spec).Sortie.NightSight : 1f;
    }

    /// <summary>The share of their ranges <paramref name="spec"/>'s AI notice a target at inside the weather it flies, wherever
    /// <see cref="SightOf"/> applies night's. Rain, a storm and a sandstorm take their tunes, all else 1. A flag-picked kind cuts as a rolled one.
    /// With night's share it leaves no less than <see cref="SortieTunes.MinSight"/>.</summary>
    internal static float WeatherSightOf(WorldSpec spec)
    {
        if (!spec.Career || spec.CareerRace != null)
        {
            return 1f;
        }

        var tunes = TunesOf(spec);
        float share = spec.Weather switch
        {
            BiomeProfile.WeatherKind.Rain => tunes.Sortie.RainSight,
            BiomeProfile.WeatherKind.Storm => tunes.Sortie.StormSight,
            BiomeProfile.WeatherKind.Sandstorm => tunes.Sortie.SandstormSight,
            _ => 1f,
        };
        return share == 1f ? 1f : MathF.Max(share, tunes.Sortie.MinSight / SightOf(spec));
    }

    /// <summary>The hull <paramref name="def"/> builds for <paramref name="site"/>. A generated site's own route (A20) moves
    /// the record onto it, never its net over the borrowed chapter's old ground. A chapter's site keeps the record's pose.
    /// Every hull turns no faster than <see cref="SortieTunes.HullTurnRate"/>.</summary>
    internal static CareerHull Placed(ZeppelinDef def, int team, Vector3? seat, ZeppelinSite? site)
    {
        var slow = def with { MaxRateYawDeg = MathF.Min(def.MaxRateYawDeg, CareerTunes.Default.Sortie.HullTurnRate) };
        return site is { Route: { } route } own
            ? new CareerHull(slow with { Position = own.Position, YawDeg = own.YawDeg, Net = own.Net }, team, seat, Opposition.NetOf(route))
            : new CareerHull(slow, team, seat);
    }

    /// <summary>The nearest of <paramref name="area"/>'s edges whose line <paramref name="inset"/> inside it lies ahead of
    /// <paramref name="from"/>, and the point on that line, at its height. North is world -Z, the compass tape's.</summary>
    internal static (Vector3 At, MapEdge Edge) EdgePoint(Rect2 area, Vector3 from, float inset)
    {
        var inner = area.Grow(-inset);
        float x = Mathf.Clamp(from.X, inner.Position.X, inner.End.X);
        float z = Mathf.Clamp(from.Z, inner.Position.Y, inner.End.Y);

        // An edge already crossed is no flight at all, so only a line still ahead is a way out.
        var ahead = new[]
        {
            (Gap: from.X - inner.Position.X, Edge: MapEdge.West),
            (Gap: inner.End.X - from.X, Edge: MapEdge.East),
            (Gap: from.Z - inner.Position.Y, Edge: MapEdge.North),
            (Gap: inner.End.Y - from.Z, Edge: MapEdge.South),
        }.OrderBy(e => e.Gap <= 0f).ThenBy(e => e.Gap).First();
        return (OnEdge(area, ahead.Edge, ahead.Edge is MapEdge.West or MapEdge.East ? z : x, from.Y, inset), ahead.Edge);
    }

    /// <summary>The point on the line <paramref name="inset"/> inside <paramref name="area"/>'s <paramref name="edge"/>,
    /// <paramref name="along"/> it (Z on the west and east edges, X on the north and south) at height <paramref name="y"/>.</summary>
    internal static Vector3 OnEdge(Rect2 area, MapEdge edge, float along, float y, float inset)
    {
        var inner = area.Grow(-inset);
        return edge switch
        {
            MapEdge.West => new Vector3(inner.Position.X, y, along),
            MapEdge.East => new Vector3(inner.End.X, y, along),
            MapEdge.North => new Vector3(along, y, inner.Position.Y),
            _ => new Vector3(along, y, inner.End.Y),
        };
    }

    /// <summary>The HUD line naming the way out's <paramref name="edge"/>: "LEAVE THE AREA TO THE NORTH".</summary>
    internal static string LeaveLine(MapEdge edge) => Lines.Format("career_flight.leave_the_area_to", edge.ToString().ToUpperInvariant());

    /// <summary>A ship's <paramref name="name"/> in the HUD lines' capitals, or what it is with none. Each line writes its own "THE".</summary>
    internal static string RadioName(string? name) =>
        (name ?? Lines.Text("career_sortie.zeppelin")).ToUpperInvariant().Replace("ß", "SS", StringComparison.Ordinal);

    /// <summary>What <paramref name="objective"/> asks in the HUD lines' capitals. One about a ship names <paramref name="mission"/>'s,
    /// any other reads the briefing's words.</summary>
    internal static string RadioOrder(MissionObjective objective, MissionSpec mission) => objective.Kind switch
    {
        ObjectiveKind.EscortHull => Lines.Format("career_flight.keep_the_ship_flying", RadioName(mission.ClientName), CareerBriefing.Clock(CareerTunes.Default.EscortSeconds)),
        ObjectiveKind.DestroyZeppelin => Lines.Format("career_flight.bring_the_ship_down", RadioName(mission.EnemyZeppelinName)),
        ObjectiveKind.DestroyCannons => Lines.Format("career_flight.destroy_the_ships_cannons", RadioName(mission.EnemyZeppelinName)),
        ObjectiveKind.CaptureCargo => Lines.Format("career_flight.board_the_ship", RadioName(mission.EnemyZeppelinName)),
        _ => CareerBriefing.Objective(objective).ToUpperInvariant(),
    };

    /// <summary>Whether <paramref name="at"/> stands on or past the line <paramref name="inset"/> inside <paramref name="area"/>'s
    /// <paramref name="edge"/>.</summary>
    internal static bool PastEdge(Rect2 area, Vector3 at, float inset, MapEdge edge)
    {
        var inner = area.Grow(-inset);
        return edge switch
        {
            MapEdge.West => at.X <= inner.Position.X,
            MapEdge.East => at.X >= inner.End.X,
            MapEdge.North => at.Z <= inner.Position.Y,
            _ => at.Z >= inner.End.Y,
        };
    }

    /// <summary>The lowest point of the collision shapes under <paramref name="root"/> and the shape it lies on, null with
    /// none. With <paramref name="live"/> only enabled shapes count, as a hidden part's are disabled. Read by the suites.</summary>
    internal static (Vector3 At, CollisionShape3D Shape)? LowestCollision(Node root, bool live)
    {
        (Vector3 At, CollisionShape3D Shape)? lowest = null;
        foreach (var shape in root.FindChildren("*", nameof(CollisionShape3D), true, false).OfType<CollisionShape3D>().Where(s => !live || !s.Disabled))
        {
            var points = shape.Shape is ConcavePolygonShape3D mesh ? mesh.GetFaces()
                : shape.Shape?.GetDebugMesh().GetAabb() is { } box ? new[] { box.Position, box.End } : Array.Empty<Vector3>();
            foreach (var point in points)
            {
                var world = shape.GlobalTransform * point;
                lowest = lowest is { } low && low.At.Y <= world.Y ? low : (world, shape);
            }
        }

        return lowest;
    }

    /// <summary>Whether a guest's plane still waits out the captain's trapeze launch, out of play (G62).</summary>
    internal bool Waits(FlightController plane) => _waiting.Exists(w => w.Plane == plane);

    /// <summary>Wingman seat <paramref name="wing"/>'s slot off the trapeze's drop, where its guest waits and joins. It is the
    /// formation slot mirrored behind the drop, <see cref="GuestClearanceM"/> below the gang hull's lowest collision. It
    /// overlaps neither the hull, the other guests nor the captain flying out level. Read by the suites.</summary>
    internal Vector3 GuestSlot(int wing)
    {
        var drop = Mooring.Trapeze!.GlobalPosition;
        var slot = InstantActionRuntime.WingmanSlotFor(wing - 1);
        var at = drop - (Ahead(drop).Rotated(Vector3.Up, Mathf.DegToRad(slot.OffsetDeg)) * slot.MetresOut);
        return at with { Y = Mathf.Min(drop.Y, _hullFloor) - GuestClearanceM };
    }

    /// <summary>The captain's line out of <paramref name="drop"/>: level towards the start, as Mooring's hand-back flies, or
    /// the start's heading over the start itself. Read by the suites.</summary>
    internal Vector3 Ahead(Vector3 drop)
    {
        var ahead = new Vector3(Start.Position.X - drop.X, 0f, Start.Position.Z - drop.Z);
        return ahead.LengthSquared() > 1f ? ahead.Normalized() : Start.Forward;
    }

    /// <summary>The speed a guest's <paramref name="plane"/> leaves its slot at: the captain's launch speed, raised to
    /// <see cref="GuestStallMargin"/> times the airframe's stall speed where that is faster. Read by the suites.</summary>
    internal float GuestSpeed(FlightController plane)
    {
        float launch = Mooring.LaunchSpeed > 0f ? Mooring.LaunchSpeed : plane.WorldVelocity.Length();
        return plane.Stats is { } stats ? Math.Max(launch, GuestStallMargin * new FlightModel(stats).StallSpeed) : launch;
    }

    /// <summary>The hookup cutscene's mission-complete code. On the way home it ends the sortie with
    /// no ferry fee, the fade running over the film's last frame; anything else ignores it.</summary>
    internal void HookUp()
    {
        // ⚠ A guest's film decides nothing: its host's hookup, its own row's start included, ends the sortie with a word.
        // G64: until that word this copy of the film keeps its shot, as the host's does over the same frame.
        if (Replicated)
        {
            LeavingOnHook = HookOpen || Ending != null;
            return;
        }

        // B13: hooked up out of a double-cross, the sortie ends won with the employer's flight still up.
        if (!_homeward && HookOpen)
        {
            Finish(captainDown: _captainOut);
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
        // A guest's machine seats its own plane where a host seats the captain, so its loads and relaunch run alike.
        if ((Replicated ? OwnSeat : Seats.FirstOrDefault()) is { } first && _rigs.Count > 0 && _rigs[0].Controller is { } captain)
        {
            GangFlight.SeatCaptain(first, captain);
            Relaunch.Flier = first;
        }

        int wingmen = GangFlight.BuildWingmen(inputs);
        SeatGuests();
        Opposition.Spawn(inputs);
        Pickup.Spawn(inputs);
        var enemies = Opposition.Enemies;
        var third = Opposition.ThirdParties;
        int reserve = enemies.Count(e => e.Flight.Wave == EnemyWave.Reserve);
        Log.Info("core", $"career: {wingmen} wingmen, {enemies.Count} of {Mission.Enemies.Count} enemies spawned ({reserve} reserve, inert), team={InstantActionRuntime.EnemyTeam}, {third.Count} of {Mission.ThirdParties.Count} third-party aircraft");
        return $" + career sortie ({enemies.Count} enemies, {wingmen} wingmen{(third.Count > 0 ? $", {third.Count} third-party" : "")})";
    }

    /// <summary>D31: drops the crate secondary where the world holds no clear ground for the crate. It is the last
    /// objective (<see cref="MissionGenerator.WithCrate"/>), so no other objective's index moves.</summary>
    internal void DropCrate() => Mission = Mission with { Objectives = Mission.Objectives.Where(o => o.Kind != ObjectiveKind.HookCrate).ToList() };

    /// <summary>An exhibition flies <paramref name="zones"/>, the world's danger zones as the launch read them, in any order
    /// (<see cref="UniqueContracts.WithZones"/>). Called before the actors are built; every other sortie is left as it is.</summary>
    internal void FlyZones(StuntMission zones)
    {
        Mission = UniqueContracts.WithZones(Mission, zones.Zones.Select(z => z.Position).ToList());
        if (Mission.Job == JobType.Exhibition)
        {
            Site.Show = new ExhibitionShow(zones);
            Log.Info("core", $"career: the exhibition flies {Mission.Waypoints.Count} danger zone(s)");
        }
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
        Mooring.Begin(world);
        if ((GroundDefence || TrainDefence) && projectiles != null && world != null)
        {
            Site.GateSiteFire(projectiles, world);
        }

        if (_rigs.Count > 0 && _rigs[0].Controller is { } shooter)
        {
            projectiles?.ScoredShooters.Add(shooter.PlayerIndex);
        }

        var hull = GangHull == null ? null : world?.FindNodes(GangHull.Node).FirstOrDefault();
        if (hull != null)
        {
            Mooring.Moor(hull, GangHull!, classed: GangClass != null);
            if (Defence)
            {
                Site.ArmDefence(hull);
            }
        }

        // Every machine arms its own copy of a hull, since no turret's round crosses the wire. The host alone decides what a round costs a plane or a hull.
        if (ClientHull != null && world?.FindNodes(ClientHull.Node).FirstOrDefault() is { } client)
        {
            Site.Pose(client, Mission.Client, world);
            if (Guarding)
            {
                Site.ArmClient(client);
            }
        }

        if (EnemyHull != null && world?.FindNodes(EnemyHull.Node).FirstOrDefault() is { } target)
        {
            Site.Pose(target, Mission.EnemyZeppelin, world);
            Site.ArmAssault(target, world);
        }

        ClearRoutes(world);

        // Before the carried damage goes on: a launch respawns the plane, as the generator's does.
        // A guest launches its copies too, and its host drops the rest. Its own plane waits out the trapeze launch out of play, on every machine.
        // After the routes are cleared, which raises a flown mooring and the trapeze with it.
        if (hull != null)
        {
            Mooring.LaunchFromCargoBay(GangFlight.Wingmen);

            // G64: a guest plays the captain's launch on its copy too, both films starting at their machine's release.
            if (_rigs.Count > 0 && (Replicated ? SeatAircraft?.Invoke(0) : _rigs[0].Controller) is { } hanging)
            {
                Mooring.HangOnTrapeze(hanging);
            }

            // Once the launch has hidden the hookup crane: the floor is the hull as drawn while the guests wait, the same on every machine.
            _hullFloor = LowestCollision(hull, live: true)?.At.Y ?? float.PositiveInfinity;
            HoldGuests();
        }

        GangFlight.PrepareAll();

        foreach (var objective in Mission.Objectives)
        {
            Post(Lines.Format(objective.Primary ? "career_flight.primary" : "career_flight.secondary", RadioOrder(objective, Mission)));
        }

        foreach (var bonus in Mission.Bonuses.Take(Mission.RevealedBonuses))
        {
            Post(Lines.Format("career_flight.bonus", CareerBriefing.Bonus(bonus).ToUpperInvariant()));
        }

        if (Mission.AmbushRevealed)
        {
            Post(Lines.Text("career_flight.radio_ambush_expected"));
        }

        if (Mission.DoubleCrossRevealed)
        {
            Post(Lines.Text("career_flight.radio_double_cross_expected"));
        }

        if (Contract.Event == EventSortieKind.CameraPlane && Opposition.ThirdParties.Any(t => t.Flight.Camera))
        {
            Post(Lines.Text("career_flight.bonus_keep_the_studios"));
        }

        // B12: no HUD shows a career clock, so the run's time and its last minute are posted.
        if (Smuggling)
        {
            Post(Lines.Format("career_flight.make_the_drop_in", CareerBriefing.Clock(SmuggleClock), Tunes.SmuggleCeiling));
        }

        if (_rigs.Count > 0 && _rigs[0].Controller is { } captain)
        {
            WireCaptain(captain);
        }
    }

    /// <summary>One sim step. It damages the parts in any gang zone a hit broke through and releases
    /// the reserve on its trigger. It marks objectives met and ends the sortie once all are. Once
    /// ended it only counts the fly-out down, the way home handing the result on at its end.
    /// SessionSimulation calls it in the mission phase.</summary>
    internal void Step(float dt)
    {
        if (Smuggling)
        {
            WarnOfTheCeiling();
        }

        // Ahead of the ending's return: a won defence slows for the hookup.
        if (GangHull != null && Site.Zeppelins?.MotionFor(GangHull.Node) is { } mooring)
        {
            SetGangSpeed(mooring);
        }

        if (!Replicated)
        {
            SendMarks();
            SendZones();
            // Ahead of the ending's return, so a plane mid-roll at the ending still flies off its strip.
            Opposition.StepTakeOffs(dt);

            _humans.Clear();
            _humans.AddRange(Rigged());
            _humans.AddRange(Guests());
            Mooring.StepCargoBay(dt, _humans);

            // A class hull's hookup, which no landing row binds. Ahead of the ending's return too, since the way home opens it.
            if (HookOpen && Mooring.StepHookup(_humans))
            {
                HookUp();
            }
        }
        else
        {
            Mooring.StepCargoBay(dt, null);
        }

        if (Ending != null)
        {
            if (_homeward && Mooring.FilmPlaying?.Invoke() == true)
            {
                return;
            }

            if (_homeward && _rigs.Count > 0)
            {
                Mooring.MarkDock(_rigs[0].Controller);
            }

            bool flying = _flyOut > 0f;
            _flyOut = Math.Max(0f, _flyOut - dt);
            if (_homeward && _flyOut <= 0f)
            {
                Log.Info("core", $"career: the fly-out home ran out with no hookup");
                Hand(hooked: false);
            }

            if (flying && _flyOut <= 0f)
            {
                FlewOut?.Invoke();
            }

            return;
        }

        if (Relaunch.Offered != null)
        {
            StepOffer(dt);
            if (Ending != null)
            {
                return;
            }
        }

        Mooring.StepTrapeze(dt);
        JoinGuests();
        GangFlight.StepParts();
        _elapsed += dt;
        // At the drop rather than with the opening lines, which run out under the launch's film.
        if (Smuggling && !_ceilingWarned && !Mooring.Hanging)
        {
            _ceilingWarned = true;
            Post(Lines.Format("career_flight.get_under_the_ceiling", Tunes.SmuggleCeiling, Tunes.Sortie.SmuggleLaunchGrace));
        }

        // A guest posts its own last minute, since it reads the same spec and its host's waypoints reached.
        if (Smuggling && !_lastMinute && Site.Reached < Mission.Waypoints.Count && SmuggleClock - _elapsed <= 60f)
        {
            _lastMinute = true;
            Post(Lines.Text("career_flight.one_minute_to_the"));
        }

        if (Replicated)
        {
            // ⚠ Decide nothing here: the host owns the waves, the hulls, the objectives and the ending.
            Site.StepDocking(dt);
            if (Smuggling)
            {
                Site.StepCeiling(dt, Rigged());
            }

            SendReports(force: false);
            SelectMarks();
            return;
        }

        if (_captainOut && !GuestsUp())
        {
            Log.Info("core", $"career: every human is down after {_elapsed:0.0} s");
            Finish(captainDown: true);
            return;
        }

        GangFlight.StepOrders();
        GangFlight.StepTraitor();
        if (Raid || TrainDefence)
        {
            Opposition.StepRaiders(GangFlight.CollectFlying(_gang));
        }

        var (dumps, down) = Site.CountBuildings();
        if (down > _dumpsDown)
        {
            _dumpsDown = down;
            Post(GroundDefence ? Lines.Format("career_flight.the_site_loses_a", dumps - down, dumps)
                : down < dumps ? Lines.Format("career_flight.target_destroyed_of_left", dumps - down, dumps) : Lines.Text("career_flight.last_target_destroyed"));
        }

        // B19: the site is lost past the loss share, checked beside the client hull's loss.
        if (GroundDefence && CareerSorties.SiteLost(dumps, down, Tunes))
        {
            Log.Info("core", $"career: the site loses {down} of {dumps} buildings after {_elapsed:0.0} s, the ground defence is lost");
            Finish(captainDown: _captainOut, hullLost: true);
            return;
        }

        // A waypoint reached releases the group on the leg after it (Opposition.StepWaves), so the route steps first.
        GangFlight.CollectFlying(_gang).AddRange(Guests());
        Site.StepRoute(_gang);
        Site.MarkWaypoint(_rigs);
        Site.MarkTrain(_rigs);
        // B12: an alert before the waves, so the first releases the patrol this step; none once the drop is made. Only seated
        // planes are watched, since a wingman's AI flies its own height.
        bool running = Smuggling && Site.Reached < Mission.Waypoints.Count;
        var alerter = running ? Site.StepCeiling(dt, Seated()) : null;
        if (alerter != null)
        {
            Post(Lines.Format("career_flight.spotted_over_the_ceiling", Site.Alerts));
        }

        Opposition.StepWaves();
        Opposition.StepLeashes(_gang);
        Opposition.StepRings();
        if (Mission.Job == JobType.Recon)
        {
            Opposition.StepNets(_gang);
        }

        if (alerter != null)
        {
            Opposition.Hunt(alerter);
        }

        // A rescue is lost with its pickup, or when none can come; the captain's down ends it as any sortie's does.
        Pickup.Step(dt, Site.Reached > 0);
        if (Pickup.Lost || Pickup.Stranded)
        {
            Post(Pickup.Lost ? Lines.Text("career_flight.the_pickup_is_shot") : Lines.Text("career_flight.no_pickup_can_come"));
            Finish(captainDown: _captainOut || Relaunch.Offered != null);
            return;
        }

        if (running && _elapsed >= SmuggleClock)
        {
            Log.Info("core", $"career: the smuggling run is out of time after {_elapsed:0.0} s, {Site.Reached} of {Mission.Waypoints.Count} checkpoints reached");
            Post(Lines.Text("career_flight.out_of_time"));
            Finish(captainDown: _captainOut || Relaunch.Offered != null);
            return;
        }

        // zeppelin-travel decision 17: a base defence is lost with the hull, by ZeppelinDamage's survivor rule.
        if (Defence && GangHull != null && Site.Zeppelins?.IsDead(GangHull.Node) == true)
        {
            Log.Info("core", $"career: the gang's {GangHull.Node} falls after {_elapsed:0.0} s, the base defence is lost");
            Finish(captainDown: _captainOut, hullLost: true);
            return;
        }

        if (Guarding && ClientHull != null && Site.Zeppelins?.IsDead(ClientHull.Node) == true)
        {
            Log.Info("core", $"career: the client's {ClientHull.Node} falls after {_elapsed:0.0} s, the {CareerBriefing.Title(Contract.Job).ToLowerInvariant()} is lost");
            Finish(captainDown: _captainOut, hullLost: true);
            return;
        }

        // A train defence is lost with its locomotive, or with no train to defend; one that has arrived is won whatever falls after.
        if (TrainDefence && (Site.TrainState is not { } train || train().Stopped))
        {
            Log.Info("core", $"career: {(Site.TrainState == null ? "no client train runs" : "the client's locomotive is destroyed")} after {_elapsed:0.0} s, the train defence is lost");
            Finish(captainDown: _captainOut, hullLost: true);
            return;
        }

        // A train attack is lost as the train arrives with its locomotive running, or with no train to stop.
        if (TrainAttack && (Site.TrainState is not { } run || run().Arrived))
        {
            Log.Info("core", $"career: {(Site.TrainState == null ? "no enemy train runs" : "the enemy train reaches the end of its run")} after {_elapsed:0.0} s, the train attack is lost");
            Post(Lines.Text("career_flight.the_train_gets_through"));
            Finish(captainDown: _captainOut || Relaunch.Offered != null);
            return;
        }

        // full-board B11 and decision 12: destroying the transport takes nothing, so the raid ends with its primary unmet.
        if (CargoRaid && EnemyHull != null && Site.Zeppelins?.IsDead(EnemyHull.Node) == true)
        {
            Log.Info("core", $"career: the transport {EnemyHull.Node} falls after {_elapsed:0.0} s, its cargo lost with it");
            Post(Lines.Format("career_flight.the_transport_falls_its", RadioName(Mission.EnemyZeppelinName)));
            Finish(captainDown: _captainOut || Relaunch.Offered != null);
            return;
        }

        Site.StepBroadside();
        Site.StepDocking(dt);

        Site.StepPrize(_rigs);
        Site.StepCrate(_rigs);
        for (int i = 0; i < Mission.Objectives.Count; i++)
        {
            var objective = Mission.Objectives[i];
            if (!_met.Contains(i) && Site.IsMet(objective))
            {
                _met.Add(i);
                Post(Lines.Format(objective.Primary ? "career_flight.primary_complete" : "career_flight.secondary_complete", RadioOrder(objective, Mission)));
                Log.Info("core", $"career: objective met after {_elapsed:0.0} s: {CareerBriefing.Objective(objective)} ({(objective.Primary ? "primary" : "secondary")})");
                if (i + 1 < Mission.Objectives.Count && Mission.Objectives[i + 1] is { Kind: ObjectiveKind.LeaveArea } leave && !Site.IsMet(leave))
                {
                    Post(Lines.Format("career_flight.primary", CareerBriefing.Objective(leave).ToUpperInvariant()));
                }
            }
        }

        StepLoot();
        Opposition.StepCross(PrimariesMet());

        // An assault's hull down or a raid's boarding leaves nothing to fight for, so a secondary still open is lost with it.
        // A hunt's navy hull (B15) is no objective, so its defence ends on the raiders alone. D31: the crate never holds the ending.
        if (((Count(static o => o.Kind != ObjectiveKind.HookCrate) is var (all, met) && met == all && Opposition.AmbushSettled()) || (EnemyHull != null && !Defence && Count(static o => o.Primary).Met > 0)) && Opposition.CrossSettled())
        {
            // E48: with no zeppelin to hook up on, the captain flies out past the map's edge to end a win.
            if (MapArea is { } area && !Mooring.HookArmed && Relaunch.Offered == null && _rigs.Count > 0 && _rigs[0].Controller is { } captain)
            {
                StepWayOut(area, captain);
            }
            else
            {
                // The wingmen finishing it while the captain waits on the relaunch is still a down.
                Finish(captainDown: _captainOut || Relaunch.Offered != null);
            }
        }

        // B16: a mutiny's deserters still flying at the escape time get away with their planes.
        if (Ending == null && Mission.Event == EventSortieKind.Mutiny && _elapsed >= Tunes.DeserterEscapeSeconds)
        {
            Log.Info("core", $"career: the deserters still flying get away after {_elapsed:0.0} s");
            Post(Lines.Text("career_flight.the_deserters_get_away"));
            Finish(captainDown: _captainOut || Relaunch.Offered != null);
        }
    }

    /// <summary>One career word off the wire. On the host: a guest's report, or its relaunch ask, granted when the spare
    /// is free and the captain is not choosing one. On a guest: its host's ending, or a relaunch grant.</summary>
    internal void TakeWord(WorldEventMessage word)
    {
        switch ((NetWorldEvent)word.Code)
        {
            case NetWorldEvent.CareerReport when !Replicated:
                GangFlight.TakeReport(word.Subject, word.Argument, word.Value);
                break;
            case NetWorldEvent.CareerRelaunch when !Replicated:
                GrantRelaunch(word.Subject, word.Argument);
                break;
            case NetWorldEvent.CareerRelaunch when word.Subject == LocalSeat:
                // The host's grant stands even past this guest's own wait, since the host has rebuilt its copy already.
                if (word.Argument >= 0 && Ending == null && !Relaunch.Used)
                {
                    RelaunchOn(word.Argument);
                }

                _asked = null;
                break;
            case NetWorldEvent.CareerRelaunch:
                FollowRelaunch(word.Subject, word.Argument);
                break;
            case NetWorldEvent.CareerEnded when Replicated:
                TakeHostEnding(word.Subject, word.Value);
                break;
            case NetWorldEvent.CareerMarks when Replicated:
                FollowMarks(word.Subject, word.Argument, word.Value);
                break;
            case NetWorldEvent.CareerZones when Replicated && Ending == null:
                Site.FollowShow(word.Argument);
                break;
            case NetWorldEvent.CareerFilm:
                FollowFilm(word.Subject, word.Argument);
                break;
        }
    }

    /// <summary>G64: a film this machine began on <paramref name="seat"/>'s plane, the crane's docking on a boarding,
    /// which every other machine plays too (<see cref="FollowFilm"/>).</summary>
    internal void SendDocking(int seat) => SendFilm(seat, DockingFilmWord);

    // The sortie's traffic on the catalogue's routes that no slot and no mooring flies, in the colours of the port the contract is
    // offered at. A route is a chapter net or a generated world's own.
    private static IReadOnlyList<TrafficHull> TrafficOf(string world, Contract contract, SiteCatalogue catalogue, MissionSpec mission, Func<string, string, ZrdrSet> missionZrdr)
    {
        var held = new[] { mission.Zeppelin, mission.Client, mission.EnemyZeppelin, catalogue.Mooring }.OfType<ZeppelinSite>().Select(z => z.Net).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var routes = catalogue.Zeppelins.Where(z => z.Net.Length > 0 && !held.Contains(z.Net) && (z.Route != null || catalogue.Routes.Any(r => r.Net == z.Net)))
            .DistinctBy(z => z.Net, StringComparer.OrdinalIgnoreCase).ToList();
        var port = (contract.Generated == null ? null : CareerPorts.All.FirstOrDefault(p => p.Biome == contract.Generated.Biome))
            ?? CareerPorts.All.FirstOrDefault(p => p.World == contract.Chapter);
        var classes = ZeppelinCatalogue.Shipped.Classes;
        var hulls = new List<TrafficHull>();
        foreach (var pick in Traffic.Choose(contract.Seed, routes.Count, port?.Nation, classes.Values, Factions.Shipped.All))
        {
            var site = routes[pick.Route];
            if (Zeppelins.Load(missionZrdr(world, site.Mission)).FirstOrDefault(d => d.Node.Equals(site.Node, StringComparison.OrdinalIgnoreCase)) is not { } borrowed
                || Factions.Shipped.Of(pick.Owner) is not { } owner)
                continue;
            var cls = classes[pick.Class];
            hulls.Add(new TrafficHull(cls, owner, Placed(Traffic.Record(cls, borrowed, hulls.Count), AimAssist.NeutralTeam, null, site)));
            Log.Info("core", $"career: traffic {hulls[^1].Hull.Def.Node} in {owner.Id}'s colours on {site.Node}'s net {site.Net} from {site.Mission}, neutral");
        }

        return hulls;
    }

    // A slot's borrowed record flown as the class a scenario or the launch's --career-enemy-zep= names, else as HullChoice picks, else as borrowed. The class keeps
    // the record's route, pose, team and targets.
    private static ZeppelinDef? Classed(ZeppelinDef? borrowed, string? named, Contract contract, bool original)
    {
        var classes = ZeppelinCatalogue.Shipped.Classes;
        return borrowed != null && (named ?? HullChoice.Choose(contract, original, classes.Values)) is { } name ? ZeppelinRigger.Record(classes[name], borrowed) : borrowed;
    }

    private static string Stock<T>(Dictionary<T, int> fired, Func<T, string> name)
        where T : notnull =>
        fired.Count == 0 ? "none" : string.Join(", ", fired.Select(p => $"{name(p.Key)} x{p.Value}"));

    // The career's one height rule, on every world: each flown hull rises by KeelClearance.Rise, measured on its posed, drawn
    // hull. A held hull keeps its seat, the gang's at MooringMinAltitude.
    // A guest raises its copy too, so its replica starts near the host's height; the host's ZeppelinState stays authoritative.
    private void ClearRoutes(AnimRuntime? world)
    {
        var flown = Hulls.Where(h => h.Flown).Select(h => (Node: h.Def.Node, Host: world?.FindNodes(h.Def.Node).FirstOrDefault())).ToList();
        if ((Site.Zeppelins ?? flown.Select(h => h.Host).OfType<Node3D>().Select(Site.RuntimeOf).FirstOrDefault(z => z != null)) is not { } zeppelins)
        {
            return;
        }

        var hosts = KeelClearance.Ground(zeppelins);
        foreach (var (node, found) in flown)
        {
            if (found is not { } host || zeppelins.MotionFor(node) is not { } motion)
            {
                continue;
            }

            if (node == GangHull?.Node)
            {
                SetGangSpeed(motion);
            }

            var box = ZeppelinRigger.HullBox(host);
            float rise = KeelClearance.Rise(motion.Follower.Net, box, KeelClearance.Under(new GodotWorldQuery(host), hosts), Tunes.Sortie.HullClearance, motion.Lift);
            zeppelins.Raise(node, rise);
            Log.Info("core", $"career: {node} on {motion.Follower.Net.Name}, keel {-box.Position.Y:0} m under its node, raised {rise:0} m to clear the ground, water and buildings under its route by {Tunes.Sortie.HullClearance:0} m");
        }
    }

    // The gang's zeppelin crawls for a launch and the hookup. A base defence fights under full power in between, torpedoed.
    private void SetGangSpeed(ZeppelinMotion motion) =>
        motion.Drift = Defence && !Mooring.Hanging && !HookOpen ? null : Tunes.Sortie.HullDriftSpeed;

    private void SendFilm(int seat, int film) =>
        SendWord?.Invoke(new WorldEventMessage((ushort)NetWorldEvent.CareerFilm, (ushort)seat, film, 0f));

    // Another machine's film on a seat's plane, played here on this machine's copy, which that seat's samples fly. The
    // follower's own planes wait out of flight as the film runs. A host relays a guest's film to the other guests.
    private void FollowFilm(int seat, int film)
    {
        if (seat == LocalSeat || Ending != null || SeatAircraft?.Invoke(seat) is not { } plane)
        {
            return;
        }

        if (!Replicated)
        {
            SendFilm(seat, film);
        }

        bool played = film == LaunchFilmWord ? Mooring.HangOnTrapeze(plane) : Site.FollowDocking(plane);
        Log.Info("core", $"career: seat {seat}'s {(film == LaunchFilmWord ? "launch" : "docking")} plays here on its copy{(played ? "" : ", but this world cannot stage it")}");
    }

    // What the ending tells the bonuses. A client defence's hull counts lost at its first gas bag down.
    private BonusFacts Facts(bool primary, bool hullLost, int gunShots, int gunHits)
    {
        int client = ClientHull != null ? Site.Zeppelins?.SurvivorsOf(ClientHull.Node) ?? -1 : -1;
        return new BonusFacts(primary, _elapsed, hullLost || (client >= 0 && client < ClientHull!.Healthy.Count),
            Site.Capture != null, GangFlight.GunKill, GangFlight.RocketKill, gunShots, gunHits);
    }

    // The way out: opened and marked once, then the win is fixed the step the captain crosses the inset line.
    private void StepWayOut(Rect2 area, FlightController captain)
    {
        if (WayOut == null)
        {
            (var at, ExitEdge) = EdgePoint(area, captain.WorldPosition, ExitInsetM);
            WayOut = at;
            Post(LeaveLine(ExitEdge));
            Log.Info("core", $"career: objectives done after {_elapsed:0.0} s, no hookup armed; the way out stands at ({WayOut.Value.X:0},{WayOut.Value.Z:0}), {captain.WorldPosition.DistanceTo(WayOut.Value):0} m off, on the map {area}");
        }

        // The site shows only once the target cycle has rebuilt, so the selection is retried until it takes.
        _exitMarked = _exitMarked || captain.Targeting.Selection?.Select(ExitSite) == true;

        // G60: the first human across ends it on every machine, the captain or a guest's copy here.
        var across = PastEdge(area, captain.WorldPosition, ExitInsetM, ExitEdge) ? captain : null;
        foreach (var guest in Guests())
        {
            across ??= guest.InPlay && PastEdge(area, guest.WorldPosition, ExitInsetM, ExitEdge) ? guest : null;
        }

        if (across != null)
        {
            Log.Info("core", $"career: {across.Name} flies out at ({across.WorldPosition.X:0},{across.WorldPosition.Z:0}) after {_elapsed:0.0} s");
            Finish(captainDown: _captainOut);
        }
    }

    // A strike tip's haul lies in its targets: each one down says how much of it is taken.
    private void StepLoot()
    {
        int down = Opposition.TargetsDown();
        if (Contract is not { Job: JobType.Strike, Tip: true } || down == _looted)
        {
            return;
        }

        _looted = down;
        Post(Lines.Format("career_flight.loot_taken", Contract.Haul * LootShare, Contract.Haul));
    }

    private void Finish(bool captainDown, bool quit = false, bool hullLost = false)
    {
        if (Ending != null)
        {
            return;
        }

        Relaunch.Close();

        // An ending under the docking film lets the plane go, and the boarding it began still counts.
        if (Site.EndDocking())
        {
            int boarded = Mission.Objectives.ToList().FindIndex(o => o.Kind == ObjectiveKind.CaptureCargo);
            if (boarded >= 0)
            {
                _met.Add(boarded);
            }
        }

        if (Site.Surrendered && Site.Capture == null && !hullLost)
        {
            // B13: a prize struck but never boarded is paid as a kill and yields nothing.
            int struck = Mission.Objectives.ToList().FindIndex(o => o.Kind == ObjectiveKind.DestroyZeppelin);
            if (struck >= 0 && _met.Add(struck))
            {
                Log.Info("core", $"career: the prize {EnemyHull?.Node} struck its colours but was never boarded: paid as a kill, no prize");
            }
        }

        // D31: the crate counts only still hooked under a plane in play at the end. It goes into the hold and pays no bonus.
        int hooked = Mission.Objectives.ToList().FindIndex(o => o.Kind == ObjectiveKind.HookCrate);
        if (hooked >= 0 && Site.Crate?.Carried != true)
        {
            _met.Remove(hooked);
        }

        var met = _met.Order().Select(i => Mission.Objectives[i]).ToList();
        // Every primary: a base defence has two, one per raider wave.
        bool primary = !hullLost && PrimariesMet();
        int alive = GangHull != null ? Site.Zeppelins?.SurvivorsOf(GangHull.Node) ?? -1 : -1;
        int gunShots = _projectiles?.CannonRoundsFired ?? 0;
        int gunHits = _projectiles?.CannonHits ?? 0;
        var facts = Facts(primary, hullLost, gunShots, gunHits);
        var bonusesMet = Mission.Bonuses.Select((b, i) => (b, i)).Where(x => x.b.Met(facts, Tunes)).ToList();
        var result = new SortieResult
        {
            PrimaryMet = primary,
            LootShare = captainDown || Contract.Job != JobType.Strike ? 0.0 : LootShare,
            SecondariesMet = met.Count(o => !o.Primary && o.Kind != ObjectiveKind.HookCrate),
            // zeppelin-travel decision 21: the captain's down withdraws every wingman still flying.
            Planes = GangFlight.Reports(captainDown),
            EnemyDowns = Opposition.EnemyDowns.ToList(),
            HuntersFlown = Opposition.HuntersFlown(),
            // B12: a roster ace still up escapes; one whose party never joined never flew.
            AcesAlive = Opposition.AcesAlive(),
            GunShots = gunShots,
            GunHits = gunHits,
            BonusesMet = bonusesMet.Select(x => x.b.Kind).ToList(),
            WeatherFlown = Mission.WeatherMission != null,
            NightFlown = Mission.RolledNight,
            OverlayFlown = Mission.OverlayFlown,
            Alerts = Site.Alerts,
            Zones = Mission.Waypoints.Count,
            ZonesFlown = Site.Show?.Count ?? Math.Min(Site.Reached, Mission.Waypoints.Count),
            GasbagsLost = alive >= 0 ? GangHull!.Healthy.Count - alive : 0,
            HullLost = hullLost,
            Prizes = Site.Capture == null ? new() : new() { Site.Capture },
            Turned = GangFlight.TurnedPilot,
            Rebels = Opposition.RebelReports(),
            CameraFilmed = primary && Opposition.CameraFlying,
            ThirdParties = Opposition.ThirdPartiesMet(),
            Ambush = Opposition.AmbushAt,
            Crates = Site.Capture == null ? new()
                : CargoRaid ? Boarding.RaidCargo(Contract.Seed, Contract.Threat, Tunes)
                : Boarding.ZeppelinCargo(Contract.Seed, Tunes),
        };
        if (hooked >= 0 && _met.Contains(hooked))
        {
            foreach (var (kind, n) in CrateHook.Cargo(Contract.Seed))
            {
                result.Crates[kind] = result.Crates.GetValueOrDefault(kind) + n;
            }
        }

        Ending = new SortieEnding(primary, met, captainDown, quit, _elapsed, result);
        Log.Info("core", $"career: sortie over after {_elapsed:0.0} s, primary {(primary ? "met" : "NOT met")}, {result.SecondariesMet} secondaries met{(captainDown ? ", the captain is down" : "")}{(quit ? ", quit through the pause menu" : "")}{(hullLost ? GroundDefence ? ", the defended site is lost" : TrainDefence ? ", the defended train is lost" : ", the defended zeppelin is lost" : "")}{(Site.Zeppelins != null ? $", {result.GasbagsLost} gas bag(s) lost" : "")}");
        foreach (var report in result.Planes)
        {
            Log.Info("core", $"career: result plane {report.Plane}: armour lost {string.Join("/", report.ZoneDamage)}, parts hit {report.PartsHit}, {(report.Crashed ? (report.Bailed ? "crashed, bailed" : "crashed") : report.Withdrawn ? "withdrew" : "came home")}{(report.Injury is { } hurt ? $", rolled {hurt}" : "")}, {report.Kills} kill(s), rounds {Stock(report.RoundsFired, l => $".{(l.Calibre + 3) * 10} {l.Kind}")}, rockets {Stock(report.RocketsFired, id => id)}");
        }

        // Instant Action's hold: a win flies on losing only the discrete commands, a loss holds the seat whole.
        // A win that can hook up flies home instead, and the career takes the result at its end. It
        // keeps every control, the auto-land key among them, as a story mission's flight home does.
        bool homeward = Mooring.HookArmed && !captainDown && !quit && !hullLost;
        _flyOut = quit ? 0f : homeward ? Tunes.Sortie.HomewardSeconds : FlyOutSeconds;
        foreach (var rig in _rigs)
        {
            if (!quit && rig.Controller is { } pilot)
            {
                pilot.ControlHold = captainDown ? FlightControlHold.All : homeward ? FlightControlHold.None : FlightControlHold.CommandsOnly;
            }
        }

        Post(primary ? Lines.Text("career_flight.mission_completed") : hullLost ? LostLine : Lines.Text("career_flight.mission_failed"));
        foreach (var (bonus, i) in bonusesMet)
        {
            Log.Info("core", $"career: bonus met: {CareerBriefing.Bonus(bonus)} ({(i < Mission.RevealedBonuses ? "revealed" : "hidden")})");
            if (i < Mission.RevealedBonuses)
            {
                Post(Lines.Format("career_flight.bonus_complete", CareerBriefing.Bonus(bonus).ToUpperInvariant()));
            }
        }

        if (homeward)
        {
            _homeward = true;
            Post(HookUpLine);
            int opened = Mooring.OpenHook();
            Log.Info("core", $"career: flying home, {_flyOut:0} s to hook up on the zeppelin before the planes are ferried; '{Mooring.OpenForHookup}' opens it ({opened} definition(s))");
            return;
        }

        Hand(hooked: false);
    }

    // The career takes the result: once, at the ending, or on the way home at the hookup or the
    // window's end. A sortie that could hook up and did not has its planes ferried. G60: only now
    // do the guests hear the ending, since a guest on the way home flies on beside its host.
    private void Hand(bool hooked)
    {
        _homeward = false;
        int flags = (Ending!.PrimaryMet ? 1 : 0) | (Ending.CaptainDown ? 2 : 0) | (Ending.Result.HullLost ? 4 : 0) | (Ending.Quit ? 8 : 0);
        SendWord?.Invoke(new WorldEventMessage((ushort)NetWorldEvent.CareerEnded, (ushort)flags, 0, Ending.Elapsed));
        Ending.Result.Ferried = Mooring.HookArmed && !hooked;
        if (Ending.Result.Ferried)
        {
            Log.Info("core", $"career: no hookup, {Ending.Result.Planes.Count} plane(s) ferried home");
        }

        Ended?.Invoke(Ending);
    }

    // The captain down offers the relaunch where it can (zeppelin-travel decision 15), else CaptainLost. On the
    // way home it is no hookup, so the planes are ferried.
    private void CaptainDown()
    {
        if (Replicated)
        {
            // A guest's down ends nothing: it relaunches once if it can, else its wreck stays down.
            SendReports(force: true);
            if (Ending == null && !Relaunch.Offer(Mooring.Trapeze != null, InjuryOutcome.Unhurt, Duel, _elapsed))
            {
                HoldDown();
            }

            return;
        }

        if (!_homeward)
        {
            if (!Relaunch.Offer(Mooring.Trapeze != null, GangFlight.CaptainInjury ?? InjuryOutcome.Unhurt, Duel, _elapsed))
            {
                CaptainLost();
            }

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

    // The captain down with no relaunch. In co-op the sortie ends only when every human is down (Step), and the
    // captain's pane watches the guests still up meanwhile.
    private void CaptainLost()
    {
        if (Ending != null || !GuestsUp())
        {
            Finish(captainDown: true);
            return;
        }

        _captainOut = true;
        Log.Info("core", $"career: the captain is down after {_elapsed:0.0} s, a guest still flies");
        HoldDown();
    }

    // The standing offer's step: a pick relaunches, an expired offer is a down with no relaunch.
    private void StepOffer(float dt)
    {
        if (Relaunch.Step(dt) is { } pick)
        {
            // A guest's pick is an ask its host grants, since a spare flies for one human alone.
            if (!Replicated)
            {
                RelaunchOn(Relaunch.SpareOf(pick));
            }
            else if (_asked == null)
            {
                _asked = Relaunch.SpareOf(pick);
                SendWord?.Invoke(new WorldEventMessage((ushort)NetWorldEvent.CareerRelaunch, (ushort)LocalSeat, _asked.Value, 0f));
            }
        }
        else if (Relaunch.Offered!.Expired)
        {
            if (Replicated)
            {
                Relaunch.Close();
                HoldDown();
                return;
            }

            Relaunch.Close();
            CaptainLost();
        }
    }

    // The captain into spare `spare`, launched from the trapeze as at Begin. The swap frees the wreck,
    // so its report is settled first; the new plane flies a report of its own.
    private void RelaunchOn(int spare)
    {
        _asked = null;
        var seat = Relaunch.Take(spare);
        GangFlight.SettleCaptain();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var plane = Relaunch.SwapCaptain?.Invoke(seat);
        double swapMs = clock.Elapsed.TotalMilliseconds;
        if (plane == null)
        {
            Log.Warn("core", $"career: the relaunch in {seat.Build.Name} built no aircraft, the sortie ends");
            Finish(captainDown: true);
            return;
        }

        plane.Rule = RespawnRule.Campaign;
        GangFlight.Reseat(seat, plane);
        Mooring.HangOnTrapeze(plane, Mooring.LaunchSpeed);
        GangFlight.PrepareCaptain();
        WireCaptain(plane);
        Post(Lines.Format("career_flight.relaunch", seat.Build.Name.ToUpperInvariant()));
        Log.Info("core", $"career: the captain relaunches in plane {seat.Plane} ({seat.Build.Name}) after {_elapsed:0.0} s, the swap {swapMs:0} ms, the launch {clock.Elapsed.TotalMilliseconds - swapMs:0} ms");

        // Every guest rebuilds its copy of the captain's seat in the same spare.
        if (!Replicated)
        {
            SendWord?.Invoke(new WorldEventMessage((ushort)NetWorldEvent.CareerRelaunch, 0, spare, 0f));
        }

        // After the rebuild's word, so every other machine hangs the rebuilt copy for its launch.
        SendFilm(Replicated ? LocalSeat : 0, LaunchFilmWord);
    }

    // Subscribed after Prepare's, so the captain's crash is on the result Finish builds. The orders
    // reach the wingmen from whichever plane the captain flies; a guest's plane orders none.
    private void WireCaptain(FlightController captain)
    {
        captain.Downed += (_, _) => CaptainDown();
        if (!Replicated)
        {
            GangFlight.WireOrders(captain);
        }
    }

    // Each guest's plane, spawned in its seat's formation slot (SeatStarts). A host seats each guest's copy
    // as a gang plane, which the guest's report words fill.
    private void SeatGuests()
    {
        for (int i = 1; i < Seats.Count && i <= Mission.WingmanSeats; i++)
        {
            if (Seats[i].Guest is not { } guest || SeatAircraft?.Invoke(guest) is not { } plane)
            {
                continue;
            }

            if (!Replicated)
            {
                GangFlight.SeatGuest(Seats[i], plane);
            }

            Log.Info("core", $"career: guest seat {guest} flies plane {Seats[i].Plane} ({Seats[i].Build.Name}) in wingman seat {i}'s place");
        }
    }

    // A near sortie plays one launch, the captain's. Each guest's plane, its own and every copy, waits it out of play
    // until the captain drops (JoinGuests). Its own waits in its slot off the drop, so no frame shows it at the start.
    private void HoldGuests()
    {
        if (Mooring.Trapeze == null)
        {
            return;
        }

        for (int i = 1; i < Seats.Count && i <= Mission.WingmanSeats; i++)
        {
            if (Seats[i].Guest is { } guest && SeatAircraft?.Invoke(guest) is { } plane)
            {
                plane.Inert = true;
                _waiting.Add((plane, i));
                if (!plane.RemoteOwned)
                {
                    PlaceOffDrop(plane, i);
                }
            }
        }
    }

    // Each machine plays the captain's launch (G64). As it drops, a guest's own plane joins in its slot off the drop, as a
    // story co-op guest flies out after the intro. A copy joins once its owner's reports put it there.
    // ⚠ Place nothing in the captain's path: the airframe body reaches the physics space a step late. The slot stands
    // behind the drop and below the hull (GuestSlot).
    private void JoinGuests()
    {
        if (_waiting.Count == 0 || Mooring.Hanging || Mooring.Trapeze is not { } trapeze)
        {
            return;
        }

        var drop = trapeze.GlobalPosition;
        foreach (var (plane, wing) in _waiting.ToList())
        {
            if (!plane.RemoteOwned && !plane.Held)
            {
                // Again: the film's handoff can let the plane go where and how it stood as the film began.
                PlaceOffDrop(plane, wing);
            }
            else if (plane.RemotePoses?.TrySample(double.MaxValue, out var newest) == true && newest.Position.DistanceTo(drop) < JoinedM)
            {
                // Samples from before the owner's own wait began stand at the start: forgotten, so the copy draws from its join on.
                plane.RemotePoses.Clear();
                var nose = new Basis(newest.Attitude) * Vector3.Forward;
                plane.WarpTo(newest.Position, Mathf.RadToDeg(Mathf.Atan2(-nose.X, -nose.Z)), newest.Velocity.Length());
            }
            else
            {
                continue;
            }

            plane.Inert = false;
            _waiting.Remove((plane, wing));
            Log.Info("core", $"career: {plane.Name} joins in wingman seat {wing}'s slot off the captain after {_elapsed:0.0} s");
        }
    }

    // A guest's plane in its slot, level and nosed towards the start, at its release speed (GuestSpeed).
    private void PlaceOffDrop(FlightController plane, int wing)
    {
        var ahead = Ahead(Mooring.Trapeze!.GlobalPosition);
        plane.WarpTo(GuestSlot(wing), Mathf.RadToDeg(Mathf.Atan2(-ahead.X, -ahead.Z)), GuestSpeed(plane));
    }

    // A guest's ask on the host. The grant rebuilds its copy in the spare and tells every guest; a refusal tells it alone.
    private void GrantRelaunch(int guest, int spare)
    {
        bool free = Ending == null && Relaunch.Offered == null && Relaunch.IsFree(spare) && !_guestsRelaunched.Contains(guest)
            && Seats.Any(s => s.Guest == guest);
        // The spare carries the pilot the guest took over, so its kills credit them too.
        var seat = free ? Relaunch.Spares[spare] with { Pilot = Seats.First(s => s.Guest == guest).Pilot, Guest = guest } : null;
        if (seat == null || SwapSeat?.Invoke(guest, seat) is not { } copy)
        {
            Log.Info("core", $"career: guest seat {guest}'s relaunch in spare {spare} refused");
            SendWord?.Invoke(new WorldEventMessage((ushort)NetWorldEvent.CareerRelaunch, (ushort)guest, -1, 0f));
            return;
        }

        Relaunch.Claim(spare);
        _guestsRelaunched.Add(guest);
        GangFlight.ReseatGuest(guest, seat, copy);
        SendWord?.Invoke(new WorldEventMessage((ushort)NetWorldEvent.CareerRelaunch, (ushort)guest, spare, 0f));
        Log.Info("core", $"career: guest seat {guest} relaunches in plane {seat.Plane} ({seat.Build.Name}) after {_elapsed:0.0} s");
    }

    // Another human's relaunch on a guest: its copy rebuilt in the spare, which this guest's own offer no longer lists.
    private void FollowRelaunch(int seat, int spare)
    {
        if (!Relaunch.Claim(spare))
        {
            return;
        }

        if (Relaunch.Offered != null && !Relaunch.Refresh())
        {
            HoldDown();
        }

        SwapSeat?.Invoke(seat, Relaunch.Spares[spare] with { Pilot = null, Guest = seat == 0 ? null : seat });
    }

    // The host's ending on a guest: the same HUD line and fly-out, with nothing handed on, since the guest keeps no career.
    private void TakeHostEnding(int flags, float elapsed)
    {
        if (Ending != null)
        {
            return;
        }

        bool primary = (flags & 1) != 0;
        bool captainDown = (flags & 2) != 0;
        bool hullLost = (flags & 4) != 0;
        Relaunch.Close();
        // The host's ending let its docking plane go, so this copy of the film ends with it.
        Site.EndDocking();
        _asked = null;
        SendReports(force: true);
        Ending = new SortieEnding(primary, Array.Empty<MissionObjective>(), captainDown, (flags & 8) != 0, elapsed,
            new SortieResult { PrimaryMet = primary, HullLost = hullLost, Planes = GangFlight.Reports(captainDown: false) });
        // The host's hookup fades over the film's held last frame, on its own fly-out.
        _flyOut = LeavingOnHook ? FlyOutFadeSeconds : FlyOutSeconds;
        foreach (var rig in _rigs)
        {
            if (rig.Controller is { } pilot)
            {
                pilot.ControlHold = captainDown || pilot.Crashed ? FlightControlHold.All : FlightControlHold.CommandsOnly;
            }
        }

        Post(primary ? Lines.Text("career_flight.mission_completed") : hullLost ? LostLine : Lines.Text("career_flight.mission_failed"));
        Log.Info("core", $"career: the host's sortie is over after {elapsed:0.0} s, primary {(primary ? "met" : "NOT met")}");
    }

    // G61: the host's objective markers to every guest whenever they change. Every marker the sortie raises is read off
    // these and the replicated world, so each job's markers reach a guest through this one word.
    private void SendMarks()
    {
        int marks = (Site.Surrendered ? StruckMark : 0) | (Site.Capture != null ? BoardedMark : 0) | (HookOpen ? HookMark : 0)
            | (WayOut != null ? ExitMark | ((int)ExitEdge << EdgeShift) : 0) | (Site.Reached << RouteShift);
        if (marks == _marks || SendWord == null)
        {
            return;
        }

        _marks = marks;
        var at = WayOut ?? Vector3.Zero;
        SendWord(new WorldEventMessage((ushort)NetWorldEvent.CareerMarks, (ushort)marks, BitConverter.SingleToInt32Bits(at.Y),
            ExitEdge is MapEdge.West or MapEdge.East ? at.Z : at.X));
    }

    // An exhibition's danger zones flown, to every guest whenever one more is.
    private void SendZones()
    {
        if (Site.Show is not { } show || show.Flown == _zonesSent || SendWord == null)
        {
            return;
        }

        _zonesSent = show.Flown;
        SendWord(new WorldEventMessage((ushort)NetWorldEvent.CareerZones, 0, _zonesSent, 0f));
    }

    // The host's markers on a guest, each with the host's line: the prize struck or boarded, the hook open, the way out.
    private void FollowMarks(int marks, int height, float along)
    {
        if (Ending != null)
        {
            return;
        }

        int rose = marks & ~_marks;
        _marks = marks;
        Site.Follow((marks & StruckMark) != 0, (marks & BoardedMark) != 0, marks >> RouteShift);
        if ((rose & HookMark) != 0)
        {
            Mooring.OpenHook();
            Post(HookUpLine);
        }

        if ((rose & ExitMark) != 0 && MapArea is { } area)
        {
            ExitEdge = (MapEdge)((marks >> EdgeShift) & 3);
            WayOut = OnEdge(area, ExitEdge, along, BitConverter.Int32BitsToSingle(height), ExitInsetM);
            Post(LeaveLine(ExitEdge));
        }
    }

    // A guest selects each marker its host raised for its own plane, as the host does for the captain, until its cycle takes it.
    private void SelectMarks()
    {
        if (_rigs.Count == 0 || _rigs[0].Controller is not { } own || Ending != null)
        {
            return;
        }

        _exitMarked = _exitMarked || (WayOut != null && own.Targeting.Selection?.Select(ExitSite) == true);
        if (HookOpen)
        {
            Mooring.MarkDock(own);
        }

        Site.MarkBoarding(_rigs);
        Site.MarkWaypoint(_rigs);
        Site.MarkTrain(_rigs);
    }

    // Whether a co-op guest's plane is still in play on this machine, its own or a copy.
    private bool GuestsUp() => Guests().Exists(static p => p.InPlay);

    // The co-op guests' aircraft on this machine in seat order. The list is the same one each call.
    private List<FlightController> Guests()
    {
        _guests.Clear();
        for (int i = 0; i < Seats.Count; i++)
        {
            if (Seats[i].Guest is { } guest && SeatAircraft?.Invoke(guest) is { } plane)
            {
                _guests.Add(plane);
            }
        }

        return _guests;
    }

    // The planes flown on this machine. The list is the same one each call.
    private List<FlightController> Rigged()
    {
        _rigged.Clear();
        foreach (var rig in _rigs)
        {
            if (rig.Controller is { } plane)
            {
                _rigged.Add(plane);
            }
        }

        return _rigged;
    }

    // The gang's planes a person flies, here or as a co-op guest. ⚠ Each once, since a seated guest's copy stands in the gang twice.
    private List<FlightController> Seated()
    {
        _seated.Clear();
        var rigged = Rigged();
        var guests = Guests();
        foreach (var plane in _gang)
        {
            if ((rigged.Contains(plane) || guests.Contains(plane)) && !_seated.Contains(plane))
            {
                _seated.Add(plane);
            }
        }

        return _seated;
    }

    // The objectives a test picks, and how many of them are met. A static lambda costs a step nothing.
    private (int All, int Met) Count(Func<MissionObjective, bool> picks)
    {
        int all = 0, met = 0;
        for (int i = 0; i < Mission.Objectives.Count; i++)
        {
            all += picks(Mission.Objectives[i]) ? 1 : 0;
            met += picks(Mission.Objectives[i]) && _met.Contains(i) ? 1 : 0;
        }

        return (all, met);
    }

    private bool PrimariesMet() => Count(static o => o.Primary) is var (all, met) && met == all;

    // A human's last down: its wreck stays held, its pane watches the planes still up, and a guest's host hears the final report.
    private void HoldDown()
    {
        if (_rigs.Count > 0 && _rigs[0].Controller is { } wreck)
        {
            wreck.ControlHold = FlightControlHold.All;
            BeginSpectate?.Invoke(wreck);
        }

        SendReports(force: true);
    }

    // A guest's report words that changed, every ReportSteps or at once when forced (its down, the host's ending).
    private void SendReports(bool force)
    {
        if (!Replicated || SendWord == null || (!force && ++_reportStep < ReportSteps))
        {
            return;
        }

        _reportStep = 0;
        var words = GangFlight.ReportWords();
        foreach (var (key, value) in words)
        {
            if (!_sentWords.TryGetValue(key, out float sent) || sent != value)
            {
                SendWord(new WorldEventMessage((ushort)NetWorldEvent.CareerReport, (ushort)LocalSeat, key, value));
            }
        }

        _sentWords = words;
    }

    // Ahead of the ending's return, so an ending or the drop clears it too.
    private void WarnOfTheCeiling()
    {
        bool running = Ending == null && Site.Reached < Mission.Waypoints.Count;
        foreach (var rig in _rigs)
        {
            if (rig.Controller is { MessageStack: { } stack } plane)
            {
                stack.Warning = running && plane.InPlay && Site.AlertNears(plane) ? Lines.Format("career_flight.too_high", Tunes.SmuggleCeiling) : null;
            }
        }
    }

    private void Post(string line, HudMessages.Side side = HudMessages.Side.Neutral)
    {
        foreach (var rig in _rigs)
        {
            rig.Controller?.MessageStack?.Post(line, side);
        }
    }
}
