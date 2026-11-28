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
/// seat flies its record's net.</summary>
public readonly record struct CareerHull(ZeppelinDef Def, int Team, Vector3? Seat);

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
/// fading at its end (<see cref="FlownOut"/>), a near win flying home to hook up (<c>Mooring.HookArmed</c>).
/// It is <c>GameSession</c>'s nullable director beside the Instant Action one, and not a Node.
/// </summary>
public sealed class CareerDirector
{
    /// <summary>The mission folder every chapter ships that hosts a sortie: its Instant Action one, so
    /// no campaign script runs.</summary>
    public const string HostMission = "IA1";

    /// <summary>Seconds the captain flies on after the ending, Instant Action's own hold. Nothing
    /// flown in them reaches the result.</summary>
    public const float FlyOutSeconds = InstantActionRuntime.WrapupHoldS;

    /// <summary>The fly-out's last seconds, over which the screen fades to black.</summary>
    public const float FlyOutFadeSeconds = 0.5f;

    // The damage ledger's zone names, in ArmourZone order.
    private static readonly string[] ZoneNames = { "nose", "tail", "leftwing", "rightwing" };

    private readonly SessionSpec _session;
    private readonly List<GangPlane> _gang = new();
    private readonly HashSet<int> _met = new();

    // The AI wingmen in the order FlightOrders indexes them, and their standing orders.
    private readonly List<GangPlane> _wingmen = new();
    private readonly FlightOrders _orders = new(CareerTunes.Default);

    private List<PlayerRig> _rigs = new();
    private ProjectilePool? _projectiles;
    // B18: whether the captain has a kill with guns, and one with rockets, for the weapon-kill bonus.
    private bool _gunKill;
    private bool _rocketKill;
    private float _elapsed;
    private int _dumpsDown;

    // What is left of the fly-out once the sortie has ended.
    private float _flyOut;

    // A near win's way home: the result is fixed but not yet handed on, until the hookup or the
    // window's end (Hand).
    private bool _homeward;

    // The plane the captain flies now.
    private GangPlane? _captainPlane;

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
        Mooring = new Mooring(mission.PlayerStart, () => _elapsed);
        Relaunch = new Relaunch(contract.Seed, Seats, mission.WingmanSeats, () => _rigs.Count > 0 ? _rigs[0].Controller : null, line => Post(line));
        Opposition = new Opposition(this, session, catalogue, () => _elapsed, line => Post(line), () => _rigs.Count > 0 ? _rigs[0].Controller : null, Score);
        Site = new Site(this, session, Opposition.Down, () => _elapsed, line => Post(line));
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
    /// its survivor threshold <see cref="CareerSorties.ClientRequired"/>'s. Null on every other job or an unread record.</summary>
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
                hulls.Add(new CareerHull(GangHull, AimAssist.PlayerTeam, Mission.Zeppelin?.Position ?? GangHull.Position));
            }

            if (ClientHull != null)
            {
                // B14: an escort's client flies its record's net; a client defence's holds.
                hulls.Add(new CareerHull(ClientHull, AimAssist.PlayerTeam, Escort ? null : ClientHull.Position));
            }

            if (EnemyHull != null)
            {
                // B15: a hunt's navy hull holds where the generator put it, off the mooring.
                hulls.Add(new CareerHull(EnemyHull, InstantActionRuntime.EnemyTeam, Defence ? Mission.EnemyZeppelin?.Position : null));
            }

            return hulls;
        }
    }

    /// <summary>Whether a hookup ends the sortie now: the objectives are met and it is on its way
    /// home. The session ticks the approach trigger only while this holds, so an earlier pass
    /// starts nothing. A released double-cross opens it before the ending, the gang's way out (B13).</summary>
    public bool HookOpen => _homeward || (Opposition.DoubleCrossReleased && Mooring.HookArmed && Ending == null);

    /// <summary>Whether the sortie ended on the hook: the session holds the film's last frame
    /// through the fade.</summary>
    public bool LeavingOnHook { get; private set; }

    /// <summary>The flight's start, the one entry of the session's spawn list.</summary>
    public SpawnPoint Start => new(Mission.PlayerStart, Mission.PlayerHeadingDeg);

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

    /// <summary>Whether the fly-out after the ending has run: the cue to leave for the menu. A quit
    /// leaves at once.</summary>
    public bool FlownOut => Ending != null && _flyOut <= 0f;

    /// <summary>How black the fly-out's fade sits: 0 until its last <see cref="FlyOutFadeSeconds"/>,
    /// then a ramp to 1 the step it is flown out.</summary>
    public float LeavingFade => Ending == null ? 0f : Mathf.Clamp(1f - (_flyOut / FlyOutFadeSeconds), 0f, 1f);

    /// <summary>A mission's compiled animation archive by chapter and mission, or null. A raid's transport is
    /// posed by its own mission's resets and boarded on C4/M03's docking film through it. Unset, neither runs.</summary>
    internal Func<string, string, AnimArchive?>? MissionAnim { get; set; }

    /// <summary>The gang zeppelin's mooring: the hull's stow, the cargo-bay drop, the trapeze launch and its film, the hookup's arming and opening.</summary>
    internal Mooring Mooring { get; }

    /// <summary>The captain's relaunch after a down (decision 15): the spares, the offer and the session's swap.</summary>
    internal Relaunch Relaunch { get; }

    /// <summary>The sortie's site: its placed targets, the zeppelin runtime holding its hulls and the prize.</summary>
    internal Site Site { get; }

    /// <summary>The sortie's opposition: the enemies and their waves, the third parties, the double-cross, the rebels and the raiders.</summary>
    internal Opposition Opposition { get; }

    /// <summary>The wingman turning traitor once its warning is posted, null before it or with none. Read by the suites.</summary>
    internal FlightController? Turncoat => _traitor?.Aircraft;

    /// <summary>Every seated gang plane with its aircraft, the captain first. Read by the suites.</summary>
    internal IReadOnlyList<(CareerSeatSpec Seat, FlightController Aircraft)> Gang =>
        _gang.Select(g => (g.Seat, g.Aircraft)).ToList();

    /// <summary>The AI wingmen's standing orders, indexed in <see cref="Gang"/>'s order after the
    /// captain. Read by the suites.</summary>
    internal FlightOrders Orders => _orders;

    private IReadOnlyList<CareerSeatSpec> Seats => _session.CareerSortie?.Seats ?? Array.Empty<CareerSeatSpec>();

    // The jobs whose enemies are raiders on a friendly hull: torpedoes aboard, each ranking its own targets.
    private bool Raid => Defence || ClientDefence || Escort;

    // The jobs that build a client's hull and are lost with it.
    private bool Guarding => ClientDefence || Escort;

    /// <summary>The director for a career launch, or null outside one. A catalogue or spec that
    /// cannot be built warns and flies without a sortie, as a failed <c>--ia=</c> load does. The
    /// harvest reads each campaign mission through <paramref name="missionZrdr"/>.</summary>
    public static CareerDirector? TryCreate(SessionSpec spec, ZrdrSet root, ZrdrSet chapter, Func<string, string, ZrdrSet> missionZrdr)
    {
        if (CareerSorties.ContractFor(spec) is not { } launch)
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
        try
        {
            var harvested = CareerSorties.HarvestSites(world, root, chapter, missionZrdr);
            catalogue = CareerLandSites.Load().OnLand(world, harvested);
            mission = CareerSorties.Generate(world, contract, catalogue, wingmen, contract.Job is JobType.Bounty or JobType.Duel ? AceNames.Load() : null, ace,
                (DefenceKind)(spec.CareerSortie?.Defence?.Kind ?? 0));
            Log.Info("core", $"career: {world} catalogue: {catalogue.Routes.Count} routes, {catalogue.GroundCandidates.Count} of {harvested.GroundCandidates.Count} ground candidates on land, {catalogue.Spawns.Count} mission starts, {catalogue.Zeppelins.Count} zeppelin starts");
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

        var modifiers = ContractModifiers.Roll(contract, CareerWeather.Load(), CareerTunes.Default);
        int shown = spec.CareerSortie?.Shown ?? 0;
        var sky = spec.CareerSortie;
        mission = MissionGenerator.WithThirdParties(modifiers.Ambush ? MissionGenerator.WithAmbush(mission, target: contract.TargetFaction) : mission,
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
            ClientHull = client == null ? null : client with { NumHealthyRequired = CareerSorties.ClientRequired(client.Healthy.Count) },
            EnemyHull = enemy,
        };
    }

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
        Opposition.Spawn(inputs);
        var enemies = Opposition.Enemies;
        var third = Opposition.ThirdParties;
        int reserve = enemies.Count(e => e.Flight.Wave == EnemyWave.Reserve);
        Log.Info("core", $"career: {wingmen} wingmen, {enemies.Count} of {Mission.Enemies.Count} enemies spawned ({reserve} reserve, inert), team={InstantActionRuntime.EnemyTeam}, {third.Count} of {Mission.ThirdParties.Count} third-party aircraft");
        return $" + career sortie ({enemies.Count} enemies, {wingmen} wingmen{(third.Count > 0 ? $", {third.Count} third-party" : "")})";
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
        if (GroundDefence && projectiles != null && world != null)
        {
            Site.GateSiteFire(projectiles, world);
        }

        if (_rigs.Count > 0 && _rigs[0].Controller is { } shooter)
        {
            projectiles?.ScoredShooters.Add(shooter.PlayerIndex);
        }

        // Before the carried damage goes on: a launch respawns the plane, as the generator's does.
        if (GangHull != null && world?.FindNodes(GangHull.Node).FirstOrDefault() is { } hull)
        {
            Mooring.Moor(hull, GangHull);
            if (Defence)
            {
                Site.ArmDefence(hull);
            }

            Mooring.LaunchFromCargoBay(_wingmen.Select(w => w.Aircraft).ToList());
            if (_rigs.Count > 0 && _rigs[0].Controller is { } hanging)
            {
                Mooring.HangOnTrapeze(hanging);
            }
        }

        if (Guarding && ClientHull != null && world?.FindNodes(ClientHull.Node).FirstOrDefault() is { } client)
        {
            Site.ArmClient(client);
        }

        if (EnemyHull != null && world?.FindNodes(EnemyHull.Node).FirstOrDefault() is { } target)
        {
            Site.ArmAssault(target, world);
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

        if (Opposition.ThirdParties.Any(t => t.Flight.Camera))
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
            if (_homeward && Mooring.FilmPlaying?.Invoke() == true)
            {
                return;
            }

            if (_homeward && _rigs.Count > 0)
            {
                Mooring.MarkDock(_rigs[0].Controller);
            }

            _flyOut = Math.Max(0f, _flyOut - dt);
            if (_homeward && _flyOut <= 0f)
            {
                Log.Info("core", $"career: the fly-out home ran out with no hookup");
                Hand(hooked: false);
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
            Opposition.StepRaiders(_gang.Where(g => !g.IsSettled).Select(g => g.Aircraft));
        }

        var dumps = Site.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
        int down = dumps.Count(t => t.Destroyed);
        if (down > _dumpsDown)
        {
            _dumpsDown = down;
            Post(GroundDefence ? $"THE SITE LOSES A BUILDING, {dumps.Count - down} OF {dumps.Count} STANDING"
                : down < dumps.Count ? $"TARGET DESTROYED, {dumps.Count - down} OF {dumps.Count} LEFT" : "LAST TARGET DESTROYED");
        }

        // B19: the site is lost past the loss share, checked beside the client hull's loss.
        if (GroundDefence && CareerSorties.SiteLost(dumps.Count, down, CareerTunes.Default))
        {
            Log.Info("core", $"career: the site loses {down} of {dumps.Count} buildings after {_elapsed:0.0} s, the ground defence is lost");
            Finish(captainDown: false, hullLost: true);
            return;
        }

        Opposition.StepWaves();

        // Decision 17: a base defence is lost with the hull, by ZeppelinDamage's survivor rule.
        if (Defence && GangHull != null && Site.Zeppelins?.IsDead(GangHull.Node) == true)
        {
            Log.Info("core", $"career: the gang's {GangHull.Node} falls after {_elapsed:0.0} s, the base defence is lost");
            Finish(captainDown: false, hullLost: true);
            return;
        }

        if (Guarding && ClientHull != null && Site.Zeppelins?.IsDead(ClientHull.Node) == true)
        {
            Log.Info("core", $"career: the client's {ClientHull.Node} falls after {_elapsed:0.0} s, the {CareerBriefing.Title(Contract.Job).ToLowerInvariant()} is lost");
            Finish(captainDown: false, hullLost: true);
            return;
        }

        // B11, decision 12: destroying the transport takes nothing, so the raid ends with its primary unmet.
        if (CargoRaid && EnemyHull != null && Site.Zeppelins?.IsDead(EnemyHull.Node) == true)
        {
            Log.Info("core", $"career: the transport {EnemyHull.Node} falls after {_elapsed:0.0} s, its cargo lost with it");
            Post("THE TRANSPORT FALLS, ITS CARGO LOST");
            Finish(captainDown: Relaunch.Offered != null);
            return;
        }

        Site.StepBroadside(_gang.Select(g => g.Aircraft));
        Site.StepDocking(dt);

        Site.StepPrize(_rigs);
        for (int i = 0; i < Mission.Objectives.Count; i++)
        {
            var objective = Mission.Objectives[i];
            if (!_met.Contains(i) && Site.IsMet(objective))
            {
                _met.Add(i);
                Post($"{(objective.Primary ? "PRIMARY" : "SECONDARY")} COMPLETE: {CareerBriefing.Objective(objective).ToUpperInvariant()}");
                Log.Info("core", $"career: objective met after {_elapsed:0.0} s: {CareerBriefing.Objective(objective)} ({(objective.Primary ? "primary" : "secondary")})");
            }
        }

        Opposition.StepCross(Enumerable.Range(0, Mission.Objectives.Count).All(i => !Mission.Objectives[i].Primary || _met.Contains(i)));

        // An assault's hull down or a raid's boarding leaves nothing to fight for, so a secondary still open is lost with it.
        // A hunt's navy hull (B15) is no objective, so its defence ends on the raiders alone.
        if (((_met.Count == Mission.Objectives.Count && Opposition.AmbushSettled()) || (EnemyHull != null && !Defence && _met.Any(i => Mission.Objectives[i].Primary))) && Opposition.CrossSettled())
        {
            // The wingmen finishing it while the captain waits on the relaunch is still a down.
            Finish(captainDown: Relaunch.Offered != null);
        }

        // B16: a mutiny's deserters still flying at the escape time get away with their planes.
        if (Ending == null && Mission.Event == EventSortieKind.Mutiny && _elapsed >= CareerTunes.Default.DeserterEscapeSeconds)
        {
            Log.Info("core", $"career: the deserters still flying get away after {_elapsed:0.0} s");
            Post("THE DESERTERS GET AWAY");
            Finish(captainDown: Relaunch.Offered != null);
        }
    }

    // Which zone a muzzle sits in, off its distance from the centreline; negative x is port.
    private static string ZoneOfMuzzle(float x) =>
        x < -CareerTunes.Default.FuselageHalfWidth ? "leftwing" : x > CareerTunes.Default.FuselageHalfWidth ? "rightwing" : "nose";

    // The rounds left stay unfired, so they return to the hold.
    private static void Silence(GangPlane plane, GunGroup gun)
    {
        plane.GunsLoaded[gun] -= gun.Ammo;
        gun.Ammo = 0;
    }

    private static string Stock<T>(Dictionary<T, int> fired, Func<T, string> name)
        where T : notnull =>
        fired.Count == 0 ? "none" : string.Join(", ", fired.Select(p => $"{name(p.Key)} x{p.Value}"));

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
            AiSkillVector? skills = seat.Pilot is { } flier ? CareerSorties.SkillsOf(flier, CareerTunes.Default) : null;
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

    // What the ending tells the bonuses. A client defence's hull counts lost at its first gas bag down.
    private BonusFacts Facts(bool primary, bool hullLost, int gunShots, int gunHits)
    {
        int client = ClientHull != null ? Site.Zeppelins?.SurvivorsOf(ClientHull.Node) ?? -1 : -1;
        return new BonusFacts(primary, _elapsed, hullLost || (client >= 0 && client < ClientHull!.Healthy.Count),
            Site.Capture != null, _gunKill, _rocketKill, gunShots, gunHits);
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

        var met = _met.Order().Select(i => Mission.Objectives[i]).ToList();
        // Every primary: a base defence has two, one per raider wave.
        bool primary = !hullLost && Enumerable.Range(0, Mission.Objectives.Count).All(i => !Mission.Objectives[i].Primary || _met.Contains(i));
        int alive = GangHull != null ? Site.Zeppelins?.SurvivorsOf(GangHull.Node) ?? -1 : -1;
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
            EnemyDowns = Opposition.EnemyDowns.ToList(),
            // B12: a roster ace still up escapes; one whose party never joined never flew.
            AcesAlive = Opposition.AcesAlive(),
            GunShots = gunShots,
            GunHits = gunHits,
            BonusesMet = bonusesMet.Select(x => x.b.Kind).ToList(),
            WeatherFlown = Mission.WeatherMission != null,
            GasbagsLost = alive >= 0 ? GangHull!.Healthy.Count - alive : 0,
            HullLost = hullLost,
            Prizes = Site.Capture == null ? new() : new() { Site.Capture },
            Turned = _turned ? _traitor!.Seat.Pilot?.Id : null,
            Rebels = Opposition.RebelReports(),
            CameraFilmed = primary && Opposition.CameraFlying,
            ThirdParties = Opposition.ThirdPartiesMet(),
            Crates = Site.Capture == null ? new()
                : CargoRaid ? Boarding.RaidCargo(Contract.Seed, Contract.Threat, CareerTunes.Default)
                : Boarding.ZeppelinCargo(Contract.Seed, CareerTunes.Default),
        };
        Ending = new SortieEnding(primary, met, captainDown, quit, _elapsed, result);
        Log.Info("core", $"career: sortie over after {_elapsed:0.0} s, primary {(primary ? "met" : "NOT met")}, {result.SecondariesMet} secondaries met{(captainDown ? ", the captain is down" : "")}{(quit ? ", quit through the pause menu" : "")}{(hullLost ? GroundDefence ? ", the defended site is lost" : ", the defended zeppelin is lost" : "")}{(Site.Zeppelins != null ? $", {result.GasbagsLost} gas bag(s) lost" : "")}");
        foreach (var report in result.Planes)
        {
            Log.Info("core", $"career: result plane {report.Plane}: armour lost {string.Join("/", report.ZoneDamage)}, parts hit {report.PartsHit}, {(report.Crashed ? (report.Bailed ? "crashed, bailed" : "crashed") : report.Withdrawn ? "withdrew" : "came home")}{(report.Injury is { } hurt ? $", rolled {hurt}" : "")}, {report.Kills} kill(s), rounds {Stock(report.RoundsFired, l => $".{(l.Calibre + 3) * 10} {l.Kind}")}, rockets {Stock(report.RocketsFired, id => id)}");
        }

        // Instant Action's hold: a win flies on losing only the discrete commands, a loss holds the seat whole.
        // A win that can hook up flies home instead, and the career takes the result at its end. It
        // keeps every control, the auto-land key among them, as a story mission's flight home does.
        bool homeward = Mooring.HookArmed && !captainDown && !quit && !hullLost;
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
            int opened = Mooring.OpenHook();
            Log.Info("core", $"career: flying home, {_flyOut:0} s to hook up on the zeppelin before the planes are ferried; '{Mooring.OpenForHookup}' opens it ({opened} definition(s))");
            return;
        }

        Hand(hooked: false);
    }

    // The career takes the result: once, at the ending, or on the way home at the hookup or the
    // window's end. A sortie that could hook up and did not has its planes ferried.
    private void Hand(bool hooked)
    {
        _homeward = false;
        Ending!.Result.Ferried = Mooring.HookArmed && !hooked;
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
            if (!Relaunch.Offer(Mooring.Trapeze != null, _captainPlane?.Injury ?? InjuryOutcome.Unhurt, Duel, _elapsed))
            {
                Finish(captainDown: true);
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

    // The standing offer's step: a pick relaunches, an expired offer ends the sortie as a down.
    private void StepOffer(float dt)
    {
        if (Relaunch.Step(dt) is { } pick)
        {
            RelaunchOn(pick);
        }
        else if (Relaunch.Offered!.Expired)
        {
            Finish(captainDown: true);
        }
    }

    // The captain into spare `spare`, launched from the trapeze as at Begin. The swap frees the wreck,
    // so its report is settled first; the new plane flies a report of its own.
    private void RelaunchOn(int spare)
    {
        var seat = Relaunch.Take(spare);
        var wreck = _captainPlane!;
        wreck.Settle();
        var plane = Relaunch.SwapCaptain?.Invoke(seat);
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
        Mooring.HangOnTrapeze(plane, Mooring.LaunchSpeed);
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
            captain.Seat.FlightOrdered = order => Order(order, TargetOf(captain));
            if (_session.DebugOrderPad && captain.PilotHud.AttachOrderPad() is { } pad)
            {
                pad.Pad.Pinned = true;
            }
        }
    }

    // FlightRoster.RunSwap's re-pointing for the career's AI, all of it the director's: the wingmen's
    // escort and every gunner holding the wreck turn to the relaunched plane.
    private void Repoint(FlightController from, FlightController to)
    {
        foreach (var escorting in _wingmen.Select(w => w.Aircraft).Concat(Opposition.ThirdParties.Select(t => t.Aircraft)))
        {
            if (escorting.Pilot?.Escort is { } escort && ReferenceEquals(escort.Leader, from))
            {
                escort.Leader = to;
            }
        }

        foreach (var ai in _wingmen.Select(w => w.Aircraft).Concat(Opposition.Enemies.Select(e => e.Aircraft)).Concat(Opposition.ThirdParties.Select(t => t.Aircraft)))
        {
            if (ai.Pilot?.Gunner is { } gunner && ReferenceEquals(gunner.Target, from))
            {
                gunner.Target = to;
            }
        }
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
            plane.Injury = _turned && plane == _traitor ? null : Relaunch.InjuryAtDown(plane.Seat, plane.Report().ZoneDamage, plane.Bailed, captain: !_wingmen.Contains(plane));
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

        if (aircraft.Weapons.Loadout is { } loadout)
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
        foreach (var gun in plane.Aircraft.Weapons.Loadout?.Guns ?? Array.Empty<GunGroup>())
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
        if (captain.Targeting.Selection?.Current is not { Class: TargetClass.Enemy } current)
        {
            return null;
        }

        return current.Source is ObjectiveSite site
            ? Site.Targets.FirstOrDefault(t => string.Equals(t.Copy.GetParent()?.Name.ToString(), site.Node, StringComparison.OrdinalIgnoreCase))?.Pool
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
        Opposition.Enemies.Concat(Opposition.ThirdParties).Select(e => e.Aircraft).Concat(_turned ? new[] { _traitor!.Aircraft } : Array.Empty<FlightController>()).Where(AttacksCaptain)
            .OrderBy(a => a.WorldPosition.DistanceSquaredTo(from)).FirstOrDefault();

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
