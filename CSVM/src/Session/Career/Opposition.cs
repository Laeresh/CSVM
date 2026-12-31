using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Session.InstantAction;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A career sortie's opposition, which <see cref="CareerDirector"/> composes as <c>director.Opposition</c>: the enemies
/// and their waves, the third parties, the double-cross, the rebels and the raiders' picks. It spawns them after the
/// wingmen, counts every AI down and records each enemy's. The director calls each step in its <c>Step</c>'s order.
/// </summary>
internal sealed class Opposition
{
    // The engine a spawn with no build flies, the stock id CareerState.Starter gives a new plane.
    private const int StockEngine = 1;

    private readonly CareerDirector _director;
    private readonly WorldSpec _worldSpec;
    private readonly SiteCatalogue _catalogue;
    private readonly Func<float> _elapsed;
    private readonly Action<string> _post;
    private readonly Func<FlightController?> _captain;
    private readonly Func<FlightController, int?, bool> _score;
    private readonly List<(EnemyFlight Flight, FlightController Aircraft)> _enemies = new();

    // B11: the third parties' aircraft, never an objective's, and every AI down counted by its team.
    private readonly List<(EnemyFlight Flight, FlightController Aircraft)> _third = new();
    private readonly Dictionary<int, int> _teamDowns = new();
    private readonly HashSet<FlightController> _down = new();
    private readonly List<EnemyDown> _enemyDowns = new();

    // The defended hull's parts and the gang's planes, refilled each step for the raiders' pick.
    private readonly List<HullPart> _raidParts = new();
    private readonly List<EnemyPilot> _raidPursuers = new();

    // The released reserve planes waiting for or rolling a strip's take-off run.
    private readonly List<TakeOffRun> _takeOffs = new();

    // Each leashed scenario plane's patrol, ranges and chase state (StepLeashes).
    private readonly Dictionary<FlightController, Leash> _leashes = new();

    // The middle of the ring each hostile plane without a patrol falls back on (StepRings).
    private readonly Dictionary<FlightController, Vector3> _rings = new();

    // Each recon net's middle, by its checkpoint (NetCentre).
    private readonly Dictionary<int, Vector3> _netCentres = new();

    // Each released reserve stage's sim second, targets destroyed and alerts at its join, from which a stage after it counts (StageDue).
    private readonly Dictionary<int, (float At, int Targets, int Alerts)> _stageJoined = new();

    // Refilled each step: every enemy with whether it is down, and the reserve stages due.
    private readonly List<(EnemyFlight Flight, bool Down)> _downs = new();
    private readonly List<int> _dueStages = new();

    // B13: the sim second the double-cross turned, null until then.
    private float? _crossAt;

    // The last waypoint patrol leg whose group has been released; the first leg's flies from the start.
    private int _legsReleased;

    /// <summary>The opposition of <paramref name="director"/>'s sortie. It reads the director's contract, mission, job
    /// flags, hulls, site and mooring. It takes the routes, the sortie's clock and the HUD post here.
    /// <paramref name="captain"/> answers the captain's plane. <paramref name="score"/> credits a down's gang killer,
    /// true when one scored.</summary>
    internal Opposition(CareerDirector director, WorldSpec worldSpec, SiteCatalogue catalogue, Func<float> elapsed, Action<string> post,
        Func<FlightController?> captain, Func<FlightController, int?, bool> score)
    {
        _director = director;
        _worldSpec = worldSpec;
        _catalogue = catalogue;
        _elapsed = elapsed;
        _post = post;
        _captain = captain;
        _score = score;
    }

    /// <summary>Every enemy spawned, with the flight it was built from. Read by the suites.</summary>
    internal IReadOnlyList<(EnemyFlight Flight, FlightController Aircraft)> Enemies => _enemies;

    /// <summary>Every third party's aircraft spawned, with its flight (B11). Read by the suites.</summary>
    internal IReadOnlyList<(EnemyFlight Flight, FlightController Aircraft)> ThirdParties => _third;

    /// <summary>Every AI aircraft down so far, the enemies, the rebels and the third parties alike.</summary>
    internal IReadOnlySet<FlightController> Down => _down;

    /// <summary>What each enemy carried at its down, in the order they fell.</summary>
    internal IReadOnlyList<EnemyDown> EnemyDowns => _enemyDowns;

    /// <summary>Whether any stage of the reserve (<see cref="EnemyFlight.Stage"/>) has been released.</summary>
    internal bool ReserveReleased => _stageJoined.Count > 0;

    /// <summary>Whether the contract's ambush wave has been released; false on a sortie without one.</summary>
    internal bool AmbushReleased { get; private set; }

    /// <summary>Where the released ambush came in, its flights' mean spawn point in world X and Z; null before.</summary>
    internal (float X, float Z)? AmbushAt { get; private set; }

    /// <summary>How many times a recon net has woken (<see cref="StepNets"/>).</summary>
    internal int NetsWoken { get; private set; }

    /// <summary>Whether the contract's double-cross flight has turned on the gang (B13); false on a sortie without one.</summary>
    internal bool DoubleCrossReleased => _crossAt != null;

    /// <summary>Whether the studio's camera plane still flies (B16); false on a sortie without one.</summary>
    internal bool CameraFlying => _third.Any(t => t.Flight.Camera && !_down.Contains(t.Aircraft));
    /// <summary>The sites the sortie was generated over.</summary>
    internal SiteCatalogue Catalogue => _catalogue;

    /// <summary>Every route of the sortie's catalogue as the net a follower walks, for the AI net overlay.</summary>
    internal IReadOnlyList<AiNet> Nets => Routes.Select(NetOf).ToList();

    // The catalogue's routes and the sortie's own loop (MissionGenerator.WithLoop).
    private IEnumerable<RouteSite> Routes => _director.Mission.Loop is { } loop ? _catalogue.Routes.Append(loop) : _catalogue.Routes;

    // B16: the gang seats flown against the gang, which an EnemyFlight's Rebel indexes.
    private IReadOnlyList<CareerSeatSpec> Rebels => _worldSpec.CareerSortie?.Rebels ?? Array.Empty<CareerSeatSpec>();

    // The jobs whose enemies are raiders on a friendly hull: torpedoes aboard, each ranking its own targets.
    // An ambush on the way has no hull to torpedo, so its raiders fly their stock fit at the gang.
    private bool Raid => (_director.Defence && _director.Hulled) || _director.ClientDefence || _director.Escort;

    // The jobs whose raiders fly their stock fit against a client's ground: a site's buildings or a train's cars.
    private bool OnTheGround => _director.GroundDefence || _director.TrainDefence;

    // The trip event's hunters fly every raider as a bounty hunter.
    private bool HuntersEvent => _director.Contract.Event == EventSortieKind.Hunters;

    /// <summary>The flat rating every slot of a tier's pilot takes before <see cref="DifficultyOf"/> shifts it.</summary>
    internal static int RatingOf(SkillTier skill) => 3 + (2 * (int)skill);

    // Skill onto the three difficulty tiers: the two lowest fly the shipped default.
    internal static int DifficultyOf(SkillTier skill) => skill switch
    {
        SkillTier.Ace => Difficulty.Hardest,
        SkillTier.Veteran => Difficulty.Hard,
        _ => Difficulty.Normal,
    };

    // A route as the plain net a follower walks; its volumes stay the actor's own.
    internal static AiNet NetOf(RouteSite route) => new()
    {
        Id = route.NetId,
        Name = route.Net,
        Nodes = route.Points.Select(p => new AiNetNode(p, Array.Empty<float>())).ToList(),
        Edges = route.Edges,
    };

    /// <summary>A leashed plane's engage range: the one its scenario's author wrote, else <see cref="Scenario.DefaultEngage"/> times the
    /// sortie's <paramref name="sight"/>.</summary>
    internal static float EngageOf(EnemyFlight flight, float sight) => flight.Engage > 0f ? flight.Engage : Scenario.DefaultEngage * sight;

    /// <summary>How far <paramref name="at"/> stands from <paramref name="net"/>'s nearest node or edge, measured flat.</summary>
    internal static float OffNet(AiNet net, Vector3 at)
    {
        var p = new Vector2(at.X, at.Z);
        float best = net.Nodes.Count == 0 ? 0f : float.MaxValue;
        for (int n = 0; n < net.Nodes.Count; n++)
        {
            best = Math.Min(best, (new Vector2(net.Nodes[n].Position.X, net.Nodes[n].Position.Z) - p).Length());
        }

        for (int e = 0; e < net.Edges.Count; e++)
        {
            var (i, j) = net.Edges[e];
            var a = new Vector2(net.Nodes[i].Position.X, net.Nodes[i].Position.Z);
            var ab = new Vector2(net.Nodes[j].Position.X, net.Nodes[j].Position.Z) - a;
            float t = ab.LengthSquared() > 0f ? Math.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f) : 0f;
            best = Math.Min(best, (a + (ab * t) - p).Length());
        }

        return best;
    }

    /// <summary>Gives <paramref name="ai"/>, which has no patrol, a ring about <paramref name="at"/> to fall back on
    /// (<see cref="StepRings"/>).</summary>
    internal void AddRing(FlightController ai, Vector3 at) => _rings[ai] = at;

    /// <summary>The AI aircraft of engine team <paramref name="team"/> down so far, the contract's enemies and the third parties alike.</summary>
    internal int DownsOf(int team) => _teamDowns.GetValueOrDefault(team);


    /// <summary>Spawns the mission's enemies in their flight's livery (the target faction's when it names none),
    /// then each third party in its own. Called after the wingmen, so the spawn order stays captain, wingmen, enemies, third parties.</summary>
    internal void Spawn(InstantActionDirector.ActorBuildInputs inputs)
    {
        var sortie = _worldSpec.CareerSortie;
        // The faction's own paint where it has one, else its militia's. A player's repaint may cover some planes alone.
        bool painted = Factions.Shipped.Of(sortie?.Target)?.Paint != null;
        var militia = painted || sortie?.Livery is not { } group ? null : MilitiaScheme(inputs, group);
        Log.Info("core", $"career: the enemies fly {sortie?.Target ?? sortie?.Livery ?? "no faction"}'s livery ({(painted ? "faction paint" : militia != null ? "militia paint" : "shipped skins")})");
        var liveries = new Dictionary<string, PaintScheme?>();
        foreach (var flight in _director.Mission.Enemies)
        {
            if (flight.Livery is { } own && !liveries.ContainsKey(own))
            {
                liveries[own] = MilitiaScheme(inputs, own);
            }

            SpawnEnemy(inputs, flight, flight.Livery is { } wave ? liveries[wave] : On(sortie?.Target, flight) ?? militia);
        }

        // B11: each third party in its own faction's livery, shipped skins for none; a scenario's allied flight in its militia's.
        foreach (var flight in _director.Mission.ThirdParties)
        {
            if (flight.Livery == null && On(flight.Faction, flight) is { } paint)
            {
                SpawnEnemy(inputs, flight, paint);
                continue;
            }

            string? own = flight.Livery ?? Factions.Shipped.Of(flight.Faction)?.Livery;
            if (own != null && !liveries.ContainsKey(own))
            {
                liveries[own] = MilitiaScheme(inputs, own);
            }

            SpawnEnemy(inputs, flight, own == null ? null : liveries[own]);
        }

        foreach (var net in _director.Mission.Enemies.Where(e => e.Net >= 0).GroupBy(e => e.Net))
        {
            var at = NetCentre(net.Key);
            var checkpoint = _director.Mission.Waypoints[net.Key];
            Log.Info("core", $"career: recon net {net.Key + 1} of {net.Count()} aircraft asleep at ({at.X:0},{at.Z:0}), {new Vector2(at.X - checkpoint.X, at.Z - checkpoint.Z).Length():0} m off its checkpoint");
        }
    }

    /// <summary>A recon net's middle, the mean spawn point of its flights; read by the suites.</summary>
    internal Vector3 NetCentre(int net)
    {
        if (!_netCentres.TryGetValue(net, out var at))
        {
            int planes = 0;
            foreach (var enemy in _director.Mission.Enemies)
            {
                if (enemy.Net == net)
                {
                    at += enemy.Position;
                    planes++;
                }
            }

            _netCentres[net] = at /= Math.Max(1, planes);
        }

        return at;
    }

    /// <summary>A recon's nets: a woken plane past <see cref="SortieTunes.ReconNetLeash"/> of its net falls asleep and its patrol flies
    /// it home. A net with a plane asleep wakes whole once a plane of <paramref name="gang"/> comes within <see cref="SortieTunes.ReconNetWake"/>,
    /// <see cref="SortieTunes.ReconNetWakeLow"/> under <see cref="CareerTunes.CheckpointCeiling"/>, with SPOTTED! on the HUD.</summary>
    internal void StepNets(IReadOnlyList<FlightController> gang)
    {
        for (int i = 0; i < _enemies.Count; i++)
        {
            // Each net once, at the first of its planes still flying.
            int net = _enemies[i].Flight.Net;
            if (net >= 0 && OnNet(i, net) && !OnNetBefore(i, net))
            {
                StepNet(net, gang);
            }
        }
    }

    /// <summary>A scenario's leashed planes. An asleep plane wakes once a plane of <paramref name="gang"/> comes within its engage range of it.
    /// It also wakes once one comes that close to its patrol while the plane is that close too. Woken past its leash, it is leashed to where it woke.
    /// A woken plane past its leash falls asleep and its patrol flies it home, waking on the patrol rule alone until it is back.</summary>
    internal void StepLeashes(IReadOnlyList<FlightController> gang)
    {
        foreach (var (plane, leash) in _leashes)
        {
            if (!plane.InPlay || plane.Pilot is not { } pilot)
            {
                continue;
            }

            var at = plane.WorldPosition;
            float off = OffNet(leash.Patrol, at);
            leash.Homing &= off > leash.Engage;
            if (pilot.Tether == null)
            {
                float gone = leash.Anchor is { } anchor ? Flat(at - anchor) : off;
                if (gone > leash.Range)
                {
                    Log.Info("core", $"career: {plane.Name} breaks off {gone:0} m from {(leash.Anchor == null ? "its patrol" : "where it engaged")} after {_elapsed():0.0} s and flies back to its patrol");
                    pilot.Tether = (leash.Patrol.Nodes[0].Position, 0f);
                    (leash.Anchor, leash.Homing) = (null, true);
                }

                continue;
            }

            if (Spotter(gang, leash, at, off) is { } spotter)
            {
                pilot.Tether = null;
                leash.Anchor = off > leash.Range ? at : null;
                Log.Info("core", $"career: {plane.Name} engages {spotter.Name} {Flat(spotter.WorldPosition - at):0} m off, {off:0} m off its patrol, after {_elapsed():0.0} s");
            }
        }
    }

    /// <summary>The hostile planes without a patrol. Each flies its spawn course at the fight, or the pursuit of its target. With no
    /// target and its course leading off, past its ring, it circles the ring until it holds one again. The original gives every
    /// pilot a net to fall back on; a straight course would take the plane out of the fight's reach for good.</summary>
    internal void StepRings()
    {
        foreach (var (plane, at) in _rings)
        {
            if (!plane.InPlay || plane.Pilot is not { } pilot)
            {
                continue;
            }

            if (pilot.Gunner?.Target != null)
            {
                pilot.Patrol = null;
                continue;
            }

            var home = (at - plane.WorldPosition) with { Y = 0f };
            float radius = _director.Tunes.DefenderRing;
            if (pilot.Patrol == null && home.Length() > radius && home.Dot(new SpawnPoint(at, pilot.TargetHeadingDeg).Forward) <= 0f)
            {
                // ⚠ Keep the ids apart: pilots on one net fly as a formation and avoid nobody on it.
                pilot.Patrol = new AiNetFollower(Orbit(at, radius, id: -2 - plane.PlayerIndex), Rng.NewSystemRandom(Rng.Ai));
                pilot.Patrol.Seat(plane.WorldPosition, plane.NoseDirection);
                Log.Info("core", $"career: {plane.Name} has no target {home.Length():0} m off and circles back after {_elapsed():0.0} s");
            }
        }
    }

    /// <summary>The raiders go for the defended hull as a Zeppelin vs Zeppelin bot does (<c>ZvzBotObjective</c>).
    /// They take a pursuer among <paramref name="gang"/> first, a gas bag while a torpedo can fire, else the hull's guns.
    /// Left to the ranking alone they dogfight the gang and never launch a torpedo. On a client's hull a ready torpedo
    /// presses its run past any pursuer, so drawing the raiders off cannot hold the escort's clock. A train defence's
    /// raiders take a pursuer, else the nearest live car. Three at most go for one target, so a wave spreads.</summary>
    internal void StepRaiders(IReadOnlyList<FlightController> gang)
    {
        _raidParts.Clear();
        if (_director.Site.ClientTrain is { } train)
        {
            for (int i = 0; i < train.Cars.Count; i++)
            {
                var car = train.Cars[i];
                _raidParts.Add(new HullPart(car.Pool, HullPartKind.Engine, car.Root.GlobalPosition, car.Pool.Status != DestructibleRegistry.State.Destroyed));
            }
        }
        else
        {
            string? node = _director.Defence ? _director.GangHull?.Node : _director.ClientHull?.Node;
            var zeppelins = _director.Site.Zeppelins;
            int hull = 0, live = zeppelins == null || node == null ? 0 : zeppelins.LiveCount;
            while (hull < live && zeppelins!.NodeAt(hull) != node)
            {
                hull++;
            }

            if (hull >= live)
            {
                return;
            }

            zeppelins!.CollectHullParts(hull, _raidParts);
        }

        _raidPursuers.Clear();
        for (int i = 0; i < gang.Count; i++)
        {
            var plane = gang[i];
            if (plane.InPlay && plane.Team == AimAssist.PlayerTeam)
            {
                _raidPursuers.Add(new EnemyPilot(plane, plane.WorldPosition, plane.WorldVelocity, false));
            }
        }

        foreach (var (_, raider) in _enemies)
        {
            if (!raider.InPlay || raider.Pilot?.Gunner is not { AutoTarget: true, Disengaged: false } gunner)
            {
                continue;
            }

            bool torpedo = GunnerAcquisition.GasbagOrdnanceReady(raider.Weapons.Loadout, raider.Pilot.Rocketeer, raider.Weapons.InfiniteAmmo);
            if (ZvzBotObjective.Pick(raider.WorldPosition, raider.NoseDirection, raider.Pilot.Machine?.AttackRange ?? 0f, torpedo,
                    _raidPursuers, _raidParts, gunner.Target, raider.Acquisition.IsFull, out string why,
                    pressTorpedo: _director.ClientDefence || _director.Escort) is { } target && !ReferenceEquals(target, gunner.Target))
            {
                gunner.OrderTarget(target);
                Log.Info("core", $"career: raider {raider.Name} {why}, {TargetPool.TargetLabel(target)}");
            }
        }
    }

    /// <summary>The waves due this step, in order. A waypoint patrol's group comes as its leg's start is reached. Every reserve stage
    /// due at the step's start comes together (<see cref="CareerSorties.StageDue"/>). The ambush comes at half the first wave down, and each third party at its time.</summary>
    internal void StepWaves()
    {
        while (_legsReleased < _director.Site.Reached)
        {
            ReleaseLeg(++_legsReleased);
        }

        // Stage 0 is released even with no plane in it, as the one reserve always was; a later stage exists only with planes.
        int stages = 1;
        _downs.Clear();
        foreach (var (flight, aircraft) in _enemies)
        {
            stages = flight.Wave == EnemyWave.Reserve ? Math.Max(stages, 1 + flight.Stage) : stages;
            _downs.Add((flight, _down.Contains(aircraft)));
        }

        float elapsed = _elapsed();
        int targets = TargetsDown(), alerts = _director.Site.Alerts;
        // Judged before any release, so a stage waiting on the one before still joins a step after it.
        _dueStages.Clear();
        for (int stage = 0; stage < stages; stage++)
        {
            if (!_stageJoined.ContainsKey(stage) && CareerSorties.StageDue(_director.Mission, stage, _downs, _stageJoined, elapsed, targets, alerts))
            {
                _dueStages.Add(stage);
            }
        }

        foreach (int stage in _dueStages)
        {
            ReleaseReserve(stage);
        }

        if (!AmbushReleased && AmbushDue())
        {
            ReleaseAmbush();
        }

        ReleaseThirdParties();
    }

    /// <summary>Each released strip plane's take-off run, a generator launch's law (<see cref="AiGeneratorRuntime"/>). The plane is
    /// held on its <see cref="PathFollower"/> from its slot, then handed to the flight model at the overshoot point, lever open.</summary>
    internal void StepTakeOffs(float dt)
    {
        for (int i = _takeOffs.Count - 1; i >= 0; i--)
        {
            var run = _takeOffs[i];
            if (run.Follower == null)
            {
                run.Wait -= dt;
                if (run.Wait <= 0f)
                {
                    run.Start();
                }

                continue;
            }

            if (!GodotObject.IsInstanceValid(run.Aircraft) || !run.Aircraft.InPlay)
            {
                _takeOffs.RemoveAt(i);
                continue;
            }

            run.Follower.Step(dt);
            var at = run.Follower.Position;
            if (run.Follower.Following)
            {
                run.Aircraft.PlaceHeld(at, at + run.Follower.DrawnNose);
                continue;
            }

            run.Aircraft.ReleaseHeld(run.Follower.HandoffVelocity, PathFollower.HandoffThrottle);
            Log.Info("core", $"career: {run.Aircraft.Name} lifts off its strip at ({at.X:0},{at.Y:0},{at.Z:0}), {run.Follower.Speed:0.#} m/s, after {_elapsed():0.0} s");
            _takeOffs.RemoveAt(i);
        }
    }

    /// <summary>B13: the employer turns on the gang once <paramref name="primariesMet"/>, every primary met.</summary>
    internal void StepCross(bool primariesMet)
    {
        if (_crossAt == null && primariesMet && Count(_third, EnemyWave.DoubleCross).All > 0)
        {
            ReleaseCross();
        }
    }

    /// <summary>B12: every released reserve plane still flying goes after <paramref name="plane"/>, the one whose alert was raised.</summary>
    internal void Hunt(FlightController plane)
    {
        foreach (var (_, hunter) in _enemies.Where(e => e.Flight.Wave == EnemyWave.Reserve && e.Aircraft.InPlay && !_down.Contains(e.Aircraft)))
        {
            hunter.Pilot?.Gunner?.OrderTarget(plane);
        }

        Log.Info("core", $"career: the patrol hunts {plane.Name} after {_elapsed():0.0} s");
    }

    /// <summary>A released ambush holds the ending until it is down; one never released holds nothing.</summary>
    internal bool AmbushSettled() => !AmbushReleased || WaveDown(EnemyWave.Ambush);

    /// <summary>Whether every enemy of <paramref name="wave"/> is down, which a wave with no enemy is.</summary>
    internal bool WaveDown(EnemyWave wave) => Count(_enemies, wave) is var (all, down) && down == all;

    /// <summary>Whether the sortie has an ace among its enemies and every one is down.</summary>
    internal bool AcesDown() => Count(_enemies, picks: static f => f.Ace) is { All: > 0 } aces && aces.Down == aces.All;

    /// <summary>How many enemies of any wave are down, a reserve not yet released among those that are not.</summary>
    internal int DownCount() => Count(_enemies, picks: static _ => true).Down;

    /// <summary>A released double-cross holds the ending until its flight is down, or on a far sortie until its escape
    /// window has run. A near one gets home on the hookup (<c>HookUp</c>).</summary>
    internal bool CrossSettled() => _crossAt is not { } at
        || (Count(_third, EnemyWave.DoubleCross) is var (all, down) && down == all)
        || (!_director.Mooring.HookArmed && _elapsed() - at >= CareerTunes.Default.Sortie.DoubleCrossEscapeSeconds);

    /// <summary>B12: each roster ace still up escapes; one whose party never joined never flew.</summary>
    internal List<int> AcesAlive() => _enemies.Concat(_third).Where(e => !e.Aircraft.Inert && !_down.Contains(e.Aircraft))
        .Select(e => AceOf(e.Flight)?.Roster).OfType<int>().ToList();

    /// <summary>B16: each rebel flown against the gang, whether it is down and whether it bailed.</summary>
    internal List<RebelReport> RebelReports() => _enemies.Where(e => e.Flight.Rebel >= 0 && Rebels[e.Flight.Rebel].Pilot != null)
        .Select(e => new RebelReport(Rebels[e.Flight.Rebel].Pilot!.Id, Rebels[e.Flight.Rebel].Plane, _down.Contains(e.Aircraft), e.Aircraft.BailedOut)).ToList();

    /// <summary>How many bounty hunters flew: every raider of the trip event's hunters, else the in-sortie party's planes that arrived.</summary>
    internal int HuntersFlown() => HuntersEvent ? _enemies.Count : _third.Count(t => IsHunter(t.Flight) && !t.Aircraft.Inert);

    /// <summary>How many strike targets are down, flak aside. A ground defence's site is the client's, so it has none.</summary>
    internal int TargetsDown() =>
        _director.GroundDefence ? 0 : _director.Site.CountBuildings().Down;

    /// <summary>C23: each third party that joined, by its named party, else the kind its team and faction tell (<c>MissionGenerator.WithThirdParties</c>).</summary>
    internal List<(ThirdParty Kind, string? Faction)> ThirdPartiesMet() => _third
        .Where(t => t.Flight.Wave == EnemyWave.Third && !t.Aircraft.Inert)
        .Select(t => (t.Flight.Party ?? (t.Flight.Team == MissionGenerator.ThirdTeam ? ThirdParty.Rival
            : t.Flight.Team != AimAssist.PlayerTeam ? ThirdParty.Hunters
            : t.Flight.Faction == _director.Contract.EmployerFaction ? ThirdParty.Support : ThirdParty.PirateHunters), t.Flight.Faction))
        .Distinct().ToList();


    // An in-sortie bounty hunter: a third party on the enemy team, never the double-cross nor the target gang's ally.
    private static bool IsHunter(EnemyFlight flight) => flight.Wave == EnemyWave.Third && flight.Team == InstantActionRuntime.EnemyTeam && !IsAlly(flight);

    // The target gang's ally, by the party the generator named (MissionGenerator.WithThirdParties).
    private static bool IsAlly(EnemyFlight flight) => flight.Wave == EnemyWave.Third && flight.Party == ThirdParty.Ally;

    private static float Flat(Vector3 v) => new Vector2(v.X, v.Z).Length();

    // The gang plane that wakes a leashed one at at, off metres off its patrol. The first in its engage range does, else the first as close to the patrol.
    private static FlightController? Spotter(IReadOnlyList<FlightController> gang, Leash leash, Vector3 at, float off)
    {
        for (int i = 0; i < gang.Count && !leash.Homing; i++)
        {
            if (gang[i].InPlay && Flat(gang[i].WorldPosition - at) <= leash.Sees(at, gang[i]))
            {
                return gang[i];
            }
        }

        for (int i = 0; i < gang.Count && off <= leash.Engage; i++)
        {
            if (gang[i].InPlay && OffNet(leash.Patrol, gang[i].WorldPosition) <= leash.Sees(at, gang[i]))
            {
                return gang[i];
            }
        }

        return null;
    }

    // A recon or scenario plane's holding circle about a point, at its height, carried by its trailer where one is given.
    private static AiNet Orbit(Vector3 at, float radius, AiNetTrailer? trailer = null, int id = -1)
    {
        const int nodes = 8;
        return new AiNet
        {
            Id = id,
            Name = "recon_net",
            Nodes = Enumerable.Range(0, nodes).Select(i => new AiNetNode(at + (new Vector3(MathF.Sin(MathF.Tau * i / nodes), 0f, MathF.Cos(MathF.Tau * i / nodes)) * radius), Array.Empty<float>())).ToList(),
            Edges = Enumerable.Range(0, nodes).Select(i => (i, (i + 1) % nodes)).ToList(),
            Trailer = trailer,
        };
    }

    // A raider's stock guns with every pylon on the tunes' ordnance. Only a DAMAGES_ZEPPELIN round
    // reaches a gas bag (ZeppelinDamage), and a stock fit could never bring the hull down.
    private static LoadoutChoice RaiderFit()
    {
        var fit = new LoadoutChoice();
        for (int pylon = 1; pylon <= LoadoutChoice.MaxPylon; pylon++)
        {
            fit.SetPylon(pylon, CareerTunes.Default.Sortie.DefenceRaiderOrdnance);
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

    private static FactionPaint? PaintOf(string? faction, EnemyFlight flight) => Factions.Shipped.PaintOf(faction, StockAirframes.Node(flight.Airframe));

    private static PaintScheme? On(string? faction, EnemyFlight flight) => PaintOf(faction, flight)?.Scheme(StockAirframes.Node(flight.Airframe), DecalPixels.Named);

    // A militia's pattern in its shipped colours, as an Instant Action wave is painted; null
    // keeps the shipped skins.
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

    // Where the enemy locomotive stands, plus lead: an orbit's trailer target, so the ring's middle rides the locomotive.
    // Before the train is placed the ring stands where it was authored; a freed locomotive leaves it where it was last.
    private Func<Vector3?> Locomotive(Vector3 lead)
    {
        Vector3? last = null;
        return () => last = _director.Site.EnemyTrain?.Cars[0].Root is { } loco && GodotObject.IsInstanceValid(loco) ? loco.GlobalPosition + lead : last;
    }

    // The ace wears its own militia's paint; every other enemy its flight's livery, and a third
    // party its own. A third party joining later waits inert; one on the gang's team escorts the captain.
    private void SpawnEnemy(InstantActionDirector.ActorBuildInputs inputs, EnemyFlight flight, PaintScheme? livery)
    {
        if (flight.Rebel >= 0)
        {
            SpawnRebel(inputs, flight);
            return;
        }

        var start = new SpawnPoint(flight.Position, flight.HeadingDeg);
        // A plane taking off from the ground holds the sortie's flying height once airborne, not the strip's.
        var hold = flight.TakeOff != null ? flight.Position with { Y = _director.Mission.Centre.Y } : flight.Position;
        var centre = new Vector3(_director.Mission.Centre.X, hold.Y, _director.Mission.Centre.Z);
        // A waypoint patrol's group holds its leg back toward the oncoming flight, not the area's centre.
        var pilot = AiPilot.HoldingCourse(hold, flight.Leg >= 0 ? flight.Position + start.Forward : centre);
        AiNet? patrol = null;
        Func<Vector3?>? rides = null;
        // A train attack's escort and reserve circle the enemy locomotive, their ring carried with it as an anchored net is.
        bool train = _director.TrainAttack && flight.Wave is EnemyWave.Initial or EnemyWave.Reserve && flight.Route == null;
        if (flight.Route != null && Routes.FirstOrDefault(r => r.Net == flight.Route) is { } route)
        {
            patrol = NetOf(route);
        }
        else if (train)
        {
            var about = _director.Mission.Centre with { Y = hold.Y };
            patrol = Orbit(about, _director.Tunes.DefenderRing, new AiNetTrailer(0, null));
            rides = Locomotive(patrol.Nodes[0].Position - about);
        }
        else if (flight.Ring > 0f)
        {
            if (flight.Route != null)
            {
                Log.Warn("core", $"career: no net {flight.Route} in this world, the flight circles at {flight.Ring:0} m");
            }

            // A later wave flies in to the fight and circles it, a reserve's generated spawn lying far out; one placed at an entry circles there.
            var about = flight.Wave == EnemyWave.Reserve && !flight.AtEntry ? (_director.Mission.EnemyZeppelin?.Position ?? _director.Mission.Centre) with { Y = hold.Y } : flight.Position;
            patrol = Orbit(about, flight.Ring);
        }

        if (patrol != null)
        {
            pilot.Patrol = new AiNetFollower(patrol, Rng.NewSystemRandom(Rng.Ai), trailerTarget: rides);
        }

        // A leashed plane starts asleep, as a recon net's does, until the gang comes within its engage range.
        // A recon net keeps its own wake rule, and a raider, which goes for a hull or site rather than the gang, flies unleashed.
        bool leashed = patrol != null && flight.Leash > 0f && flight.Net < 0 && !Raid && !OnTheGround;
        if (leashed)
        {
            pilot.Tether = (patrol!.Nodes[0].Position, 0f);
        }

        if (flight.Net >= 0)
        {
            // A zero tether keeps it asleep; its orbit is also the way home once its leash breaks.
            pilot.Patrol = new AiNetFollower(Orbit(flight.Position, _director.Tunes.Sortie.ReconNetOrbit), Rng.NewSystemRandom(Rng.Ai));
            pilot.Tether = (NetCentre(flight.Net), 0f);
        }

        bool third = flight.Wave is EnemyWave.Third or EnemyWave.DoubleCross;
        // A flight rated by stats flies them unshifted (Hard is the unscaled tier), an unset one at the airframe's own.
        int? rating = flight.Stats == null ? RatingOf(flight.Skill) : null;
        var ace = AceOf(flight);
        // A guest's ace is of the guest's own rivals, so it wears its militia's paint alone.
        string? flies = flight.Faction ?? (flight.GuestAce >= 0 ? null : _worldSpec.CareerSortie?.Target);
        var paint = PaintOf(flies, flight);
        var scheme = ace == null ? livery : FactionPaint.Ace(paint, On(flies, flight), MilitiaScheme(inputs, ace.Militia));
        var skills = flight.Stats ?? ace?.Stats(CareerTunes.Default);
        var ai = inputs.Spawn(new AiSpawn(StockAirframes.Node(flight.Airframe), flight.Position,
            flight.Position + start.Forward, pilot, scheme, flight.Team,
            Inert: third ? flight.Arrives > 0f || flight.Wave == EnemyWave.DoubleCross : flight.Wave != EnemyWave.Initial || flight.Leg > 0, ShippedSkins: scheme == null, AttackRating: rating,
            Difficulty: flight.Stats != null ? Difficulty.Hard : DifficultyOf(flight.Skill), Fit: third ? null : Raid ? RaiderFit() : _director.Duel ? GunsOnlyFit() : null,
            RosterSkills: skills, PilotName: ace?.Name, Ace: ace != null, ObjectiveMarker: ace != null && !third));
        if (ai == null)
        {
            return;
        }

        // An allied flight escorts the captain instead (SpawnThird).
        if (flight.Team != AimAssist.PlayerTeam && pilot.Patrol == null)
        {
            AddRing(ai, flight.Leg >= 0 ? hold : centre);
        }

        if (ace != null)
        {
            Log.Info("core", $"career: the ace {ace.Name}{(ace.Roster is { } id ? $" (roster ace {id})" : "")} in a {ace.Node} of {ace.Militia} on team {flight.Team} ({(scheme == null ? "shipped skins" : (paint == null ? "militia paint" : "faction paint"))}), skills {(flight.Stats == null ? string.Join("/", ace.Skills) : "its flight's ratings")}{(_director.Duel ? ", guns only" : "")}");
        }

        if (third)
        {
            SpawnThird(inputs, flight, pilot, ai);
            return;
        }

        InstantActionDirector.SeatWalk(ai);
        if (pilot.Gunner != null)
        {
            // A raider ranks its own targets, so its torpedoes can find the hull's gas bags.
            pilot.Gunner.PrimaryTargetName = Raid || OnTheGround ? null : "player";
            // An asleep net's gunner takes nothing before its pilot's first step reads the tether.
            pilot.Gunner.Disengaged = flight.Net >= 0 || leashed;
            if (OnTheGround)
            {
                // The site's buildings or the train's cars stay ranked with the gang in reach, and the bias pulls the pick to them.
                pilot.Gunner.StructuresWithAircraft = true;
                pilot.Gunner.RatingBiases = (_director.TrainDefence ? new[] { Train.BiasPattern } : Site.BiasPatterns(_director.Mission.Settlement))
                    .Select(p => new AiRatingBias(p, CareerTunes.Default.Sortie.GroundDefenceSiteBias, null)).ToArray();
            }
        }

        if (Raid && pilot.Rocketeer != null)
        {
            // Remake-only: at a low rating the decoded launch roll (0.09) cancels nearly every torpedo, so a raid
            // could never down its hull. A lost roll launches anyway, as a bot's does; range, aim and refire still gate.
            pilot.Rocketeer.FiresOnFailedRoll = true;
            pilot.Rocketeer.GasbagMinRangeM = CareerTunes.Default.Sortie.RaiderTorpedoMinRangeM;
        }

        if (leashed)
        {
            _leashes[ai] = new Leash(patrol!, EngageOf(flight, _director.Sight), flight.Leash) { Sighted = flight.Engage <= 0f };
        }

        InstantActionRuntime.ApplyActorVolumes(pilot.Machine, _director.Sight);
        // The ace speaks in its militia's accent, re-rolled as an Instant Action wave's is.
        int? accent = ace == null ? null
            : WavePilots.AccentId(Mech3.InstantAction.Militias.First(m => m.Name == ace.Militia).AccentId, Rng.Stream(Rng.Ai).Randi());
        inputs.RegisterVoice(ai, accent);
        ai.Downed += (_, killer) =>
        {
            // The result is settled at the ending, so a down in the fly-out scores nothing.
            if (_director.Ending != null)
            {
                return;
            }

            _down.Add(ai);
            _teamDowns[flight.Team] = DownsOf(flight.Team) + 1;
            _enemyDowns.Add(DownOf(flight, ai, byGang: _score(ai, killer)) with { Hunter = HuntersEvent });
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
        var centre = new Vector3(_director.Mission.Centre.X, flight.Position.Y, _director.Mission.Centre.Z);
        var pilot = AiPilot.HoldingCourse(flight.Position, centre);
        var paint = seat.ShippedSkins ? null : CustomPlaneBuild.PaintOn(seat.Build, StockAirframes.Node(seat.Build.Airframe));
        AiSkillVector? skills = seat.Pilot is { } flier ? CareerSorties.SkillsOf(flier, CareerTunes.Default) : null;
        var ai = inputs.Spawn(new AiSpawn(StockAirframes.Node(seat.Build.Airframe), flight.Position, flight.Position + forward, pilot, paint,
            InstantActionRuntime.EnemyTeam, ShippedSkins: seat.ShippedSkins, Fit: GunsOnlyFit(), AttackRating: 5,
            Nitro: CustomPlaneBuild.HasNitrous(seat.Build), RosterSkills: skills, Build: seat.Build));
        if (ai == null)
        {
            return;
        }

        AddRing(ai, centre);
        InstantActionDirector.SeatWalk(ai);
        if (pilot.Gunner != null)
        {
            pilot.Gunner.PrimaryTargetName = "player";
        }

        InstantActionRuntime.ApplyActorVolumes(pilot.Machine, _director.Sight);
        inputs.RegisterVoice(ai, null);
        ai.Downed += (_, _) =>
        {
            if (_director.Ending != null)
            {
                return;
            }

            _down.Add(ai);
            _teamDowns[flight.Team] = DownsOf(flight.Team) + 1;
            Log.Info("core", $"career: rebel {seat.Build.Name} (crew {seat.Pilot?.Id}) down after {_elapsed():0.0} s, {(ai.BailedOut ? "bailed" : "no chute")}");
        };
        Log.Info("core", $"career: rebel crew {seat.Pilot?.Id} in the gang's {seat.Build.Name} on team {flight.Team}, guns only");
        _enemies.Add((flight with { Airframe = seat.Build.Airframe }, ai));
    }

    // The ace a flight carries: the contract's, a co-op duel guest's own, or in a third party the rival's leading ace.
    private RolledAce? AceOf(EnemyFlight flight) => !flight.Ace ? null : flight.GuestAce >= 0 ? _director.Mission.GuestAces[flight.GuestAce]
        : flight.Wave == EnemyWave.Third ? _director.Mission.RivalAce : _director.Mission.Ace;

    // B11: hunters after the gang hold the captain as the enemy do, and a rival on team 3 ranks every hostile.
    // A flight on the gang's team escorts the captain free to engage, taking no orders. Only a hostile's down
    // is the gang's to score, a team 3 one marked for its fame.
    private void SpawnThird(InstantActionDirector.ActorBuildInputs inputs, EnemyFlight flight, AiPilot pilot, FlightController ai)
    {
        bool allied = flight.Team == AimAssist.PlayerTeam;
        InstantActionDirector.SeatWalk(ai);
        if (pilot.Gunner != null)
        {
            pilot.Gunner.PrimaryTargetName = flight.Team == InstantActionRuntime.EnemyTeam ? "player" : null;
        }

        if (allied && _captain() is { } captain)
        {
            // B16: the studio's camera plane keeps formation to film, never breaking off to fight.
            pilot.Escort = new AiEscort { Leader = captain, FreeToEngage = !flight.Camera };
        }
        else
        {
            InstantActionRuntime.ApplyActorVolumes(pilot.Machine, _director.Sight);
        }

        inputs.RegisterVoice(ai, null);
        ai.Downed += (_, killer) =>
        {
            if (_director.Ending != null)
            {
                return;
            }

            _down.Add(ai);
            _teamDowns[flight.Team] = DownsOf(flight.Team) + 1;
            if (allied)
            {
                Log.Info("core", $"career: friendly {ai.Name} of {flight.Faction ?? (flight.Camera ? "the studio" : "no faction")} down after {_elapsed():0.0} s");
                if (flight.Camera)
                {
                    _post(Lines.Text("career_flight.the_studios_camera_plane"));
                }

                return;
            }

            _enemyDowns.Add(DownOf(flight, ai, byGang: _score(ai, killer)) with { Third = flight.Team == MissionGenerator.ThirdTeam, Hunter = IsHunter(flight) });
        };
        _third.Add((flight, ai));
    }

    // What the enemy carried at its down. A career enemy spawns with no build, so it flies its
    // airframe's stock engine. Its guns and pylons are read off the loadout it was given.
    private EnemyDown DownOf(EnemyFlight flight, FlightController ai, bool byGang)
    {
        var guns = new GunChoice[CustomPlaneDef.GunSlots];
        var rockets = new Dictionary<string, int>(StringComparer.Ordinal);
        if (ai.Weapons.Loadout is { } loadout)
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
        bool overLand = _director.Site.Ground?.Sample(at.X, at.Z) is { Water: false };
        var down = new EnemyDown(flight.Airframe, guns, StockEngine, rockets, overLand, ai.BailedOut, byGang, Ace: AceOf(flight)?.Roster, At: (at.X, at.Z), Faction: flight.Faction);
        Log.Info("core", $"career: enemy {ai.Name} down at ({at.X:0},{at.Z:0}) over {(overLand ? "land" : "water")}, {(ai.BailedOut ? "bailed" : "no chute")}, {(byGang ? "by the gang" : "by no one of the gang")}, guns {string.Join("/", guns.Select(g => g.Calibre is { } c ? $".{(c + 3) * 10}{(g.Twin ? "x2" : "")}" : "-"))}, rockets {(rockets.Count == 0 ? "none" : string.Join(", ", rockets.Select(p => $"{p.Key} x{p.Value}")))}");
        return down;
    }

    // The planes of a wave, or those picks takes, and how many of them are down. A static lambda costs a step nothing.
    private (int All, int Down) Count(List<(EnemyFlight Flight, FlightController Aircraft)> planes, EnemyWave wave = default, Func<EnemyFlight, bool>? picks = null)
    {
        int all = 0, down = 0;
        foreach (var (flight, aircraft) in planes)
        {
            if (picks?.Invoke(flight) ?? flight.Wave == wave)
            {
                all++;
                down += _down.Contains(aircraft) ? 1 : 0;
            }
        }

        return (all, down);
    }

    // Whether enemy i flies recon net's watch, with a pilot at its controls.
    private bool OnNet(int i, int net) => _enemies[i] is var (flight, plane) && flight.Net == net && plane.InPlay && plane.Pilot != null;

    private bool OnNetBefore(int i, int net)
    {
        for (int j = 0; j < i; j++)
        {
            if (OnNet(j, net))
            {
                return true;
            }
        }

        return false;
    }

    // One recon net's step (StepNets): the leash first, so a plane it sends home counts among those asleep.
    private void StepNet(int net, IReadOnlyList<FlightController> gang)
    {
        var tunes = _director.Tunes;
        var centre = NetCentre(net);
        int asleep = 0;
        for (int i = 0; i < _enemies.Count; i++)
        {
            if (!OnNet(i, net))
            {
                continue;
            }

            var plane = _enemies[i].Aircraft;
            var pilot = plane.Pilot!;
            if (pilot.Tether is { Radius: > 0f } && AiPilot.BeyondTether(plane.WorldPosition, pilot.Tether))
            {
                pilot.Tether = (centre, 0f);
                Log.Info("core", $"career: {plane.Name} breaks off {tunes.Sortie.ReconNetLeash:0} m from recon net {net + 1} after {_elapsed():0.0} s and flies back to it");
            }

            asleep += pilot.Tether is { Radius: 0f } ? 1 : 0;
        }

        // The ground under a plane is a ray through the world, so only a plane near enough at some height asks for it.
        FlightController? spotter = null;
        float reach = Math.Max(tunes.Sortie.ReconNetWakeLow, tunes.Sortie.ReconNetWake);
        for (int i = 0; i < gang.Count && asleep > 0 && spotter == null; i++)
        {
            var a = gang[i];
            float off = Flat(a.WorldPosition - centre);
            spotter = a.InPlay && off <= reach && off <= (Low(a) ? tunes.Sortie.ReconNetWakeLow : tunes.Sortie.ReconNetWake) ? a : null;
        }

        if (spotter == null)
        {
            return;
        }

        for (int i = 0; i < _enemies.Count; i++)
        {
            if (OnNet(i, net) && _enemies[i].Aircraft.Pilot!.Tether is { Radius: 0f })
            {
                _enemies[i].Aircraft.Pilot!.Tether = (centre, tunes.Sortie.ReconNetLeash);
            }
        }

        NetsWoken++;
        Log.Info("core", $"career: {spotter.Name} {Flat(spotter.WorldPosition - centre):0} m off wakes recon net {net + 1} ({asleep} aircraft) at {spotter.WorldPosition.Y:0} m{(Low(spotter) ? ", flying low" : "")} after {_elapsed():0.0} s");
        _post(Lines.Text("career_flight.spotted"));

        bool Low(FlightController a) => a.WorldPosition.Y <= (_director.Site.Ground?.Sample(a.WorldPosition.X, a.WorldPosition.Z)?.Height ?? 0f) + tunes.CheckpointCeiling;
    }

    // A reserve stage is built inert at its spec position. Activation brings it in from there, the
    // way Instant Action brings in a parked wave.
    private void ReleaseReserve(int stage)
    {
        _stageJoined[stage] = (_elapsed(), TargetsDown(), _director.Site.Alerts);
        int released = 0;
        foreach (var (flight, aircraft) in _enemies.Where(e => e.Flight.Wave == EnemyWave.Reserve && e.Flight.Stage == stage))
        {
            if (flight.TakeOff != null)
            {
                _takeOffs.Add(new TakeOffRun(flight, aircraft));
            }
            else
            {
                aircraft.Activate(flight.Position, flight.Position + new SpawnPoint(flight.Position, flight.HeadingDeg).Forward);
            }

            released++;
        }

        Log.Info("core", $"career: reserve {(stage == 0 ? string.Empty : $"stage {stage} ")}released after {_elapsed():0.0} s ({_director.Mission.StageJoins.ElementAtOrDefault(stage)?.When.ToString() ?? _director.Mission.ReserveTrigger.ToString()}), {released} aircraft");
        if (released > 0)
        {
            _post(Lines.Text("career_flight.enemy_reserve_inbound"));
        }
    }

    // The group waiting on a waypoint patrol's leg, released where it was spec'd as the flight reaches the leg's start.
    private void ReleaseLeg(int leg)
    {
        var group = _enemies.Where(e => e.Flight.Wave == EnemyWave.Initial && e.Flight.Leg == leg).ToList();
        foreach (var (flight, aircraft) in group)
        {
            aircraft.Activate(flight.Position, flight.Position + new SpawnPoint(flight.Position, flight.HeadingDeg).Forward);
        }

        Log.Info("core", $"career: leg {leg + 1}'s group released after {_elapsed():0.0} s, {group.Count} aircraft");
    }

    // B17: the ambush comes once half the first wave is down, whatever the job's reserve trigger.
    private bool AmbushDue()
    {
        var (first, down) = Count(_enemies, EnemyWave.Initial);
        return first > 0 && down * 2 >= first && Count(_enemies, EnemyWave.Ambush).All > 0;
    }

    private void ReleaseAmbush()
    {
        AmbushReleased = true;
        var ambush = _enemies.Where(e => e.Flight.Wave == EnemyWave.Ambush).ToList();
        foreach (var (flight, aircraft) in ambush)
        {
            aircraft.Activate(flight.Position, flight.Position + new SpawnPoint(flight.Position, flight.HeadingDeg).Forward);
        }

        AmbushAt = ambush.Count > 0 ? (ambush.Average(a => a.Flight.Position.X), ambush.Average(a => a.Flight.Position.Z)) : null;
        Log.Info("core", $"career: ambush released after {_elapsed():0.0} s, {ambush.Count} aircraft{(_director.Mission.AmbushRevealed ? ", as the radio called it" : "")}");
        _post(Lines.Text("career_flight.ambush"));
    }

    // B13: the employer's flight turns hostile with DOUBLE-CROSS! on the HUD. Near the zeppelin the hookup opens at once, the way home.
    private void ReleaseCross()
    {
        _crossAt = _elapsed();
        var cross = _third.Where(t => t.Flight.Wave == EnemyWave.DoubleCross).ToList();
        foreach (var (flight, aircraft) in cross)
        {
            aircraft.Activate(flight.Position, flight.Position + new SpawnPoint(flight.Position, flight.HeadingDeg).Forward);
        }

        Log.Info("core", $"career: the double-cross turns after {_elapsed():0.0} s, {cross.Count} aircraft of {_director.Contract.EmployerFaction}{(_director.Mission.DoubleCrossRevealed ? ", as the radio called it" : "")}");
        _post(Lines.Text("career_flight.double_cross"));
        if (_director.Mooring.HookArmed)
        {
            _post(_director.HookUpLine);
            Log.Info("core", $"career: the hookup opens to escape the double-cross ({_director.Mooring.OpenHook()} definition(s))");
        }
    }

    // B11: the third parties joining at their time, each party announced once as it comes in.
    private void ReleaseThirdParties()
    {
        // The grouping is for the step one is due on, so it does not run on every other.
        bool due = false;
        foreach (var (flight, aircraft) in _third)
        {
            due |= Due(flight, aircraft);
        }

        if (!due)
        {
            return;
        }

        foreach (var party in _third.Where(t => Due(t.Flight, t.Aircraft)).GroupBy(t => (t.Flight.Team, Ally: IsAlly(t.Flight))).ToList())
        {
            foreach (var (flight, aircraft) in party)
            {
                aircraft.Activate(flight.Position, flight.Position + new SpawnPoint(flight.Position, flight.HeadingDeg).Forward);
            }

            Log.Info("core", $"career: a third party joins after {_elapsed():0.0} s on team {party.Key.Team}, {party.Count()} aircraft");
            _post(party.Key.Ally ? Lines.Text("career_flight.allied_gang_inbound") : party.Key.Team == AimAssist.PlayerTeam ? Lines.Text("career_flight.friendly_flight_inbound")
                : party.Key.Team == MissionGenerator.ThirdTeam ? Lines.Text("career_flight.rival_gang_inbound_hostile") : Lines.Text("career_flight.bounty_hunters_inbound"));
        }

        bool Due(EnemyFlight flight, FlightController aircraft) => aircraft.Inert && flight.Arrives > 0f && _elapsed() >= flight.Arrives;
    }

    // A leashed plane's patrol and ranges, and where it engaged past its leash, or whether it is flying home from a break-off.
    private sealed class Leash
    {
        public Leash(AiNet patrol, float engage, float range)
        {
            Patrol = patrol;
            Engage = engage;
            Range = range;
        }

        public AiNet Patrol { get; }

        public float Engage { get; }

        public float Range { get; }

        /// <summary>Whether <see cref="Engage"/> is the default the sortie's sight scales, not an authored range.</summary>
        public bool Sighted { get; init; }

        public Vector3? Anchor { get; set; }

        public bool Homing { get; set; }

        /// <summary>The engage range from <paramref name="at"/> to <paramref name="plane"/>, cut by the weather as night cuts it.</summary>
        public float Sees(Vector3 at, FlightController plane) => Sighted ? WeatherSight.Range(Engage, at.Y, plane.WorldPosition.Y) : Engage;
    }

    // One reserve plane's take-off run. It waits inert for its delay, then is activated on its slot and held on the run.
    private sealed class TakeOffRun
    {
        public TakeOffRun(EnemyFlight flight, FlightController aircraft)
        {
            Flight = flight;
            Aircraft = aircraft;
            Wait = flight.TakeOffDelay;
        }

        public EnemyFlight Flight { get; }

        public FlightController Aircraft { get; }

        public float Wait { get; set; }

        public PathFollower? Follower { get; private set; }

        // The run is lifted by the collider's depth, so the wheels stand on the strip.
        public void Start()
        {
            var lift = Vector3.Up * (Aircraft.Collider?.Depth ?? 0f);
            var points = Flight.TakeOff!.Prepend(Flight.Position).Select(p => p + lift).ToList();
            var nose = new SpawnPoint(Flight.Position, Flight.HeadingDeg).Forward;
            // The lever opens as a generator's surface launch opens it.
            Aircraft.Activate(points[0], points[0] + nose, Vector3.Zero, launchThrottle: 1f);
            Follower = new PathFollower(points, points[0], Mathf.DegToRad(Flight.HeadingDeg)) { Frozen = false };
            Aircraft.Held = true;
            Aircraft.PlaceHeld(points[0], points[0] + nose);
            Log.Info("core", $"career: {Aircraft.Name} rolls from its strip slot ({points[0].X:0},{points[0].Y:0.0},{points[0].Z:0}), {lift.Y:0.00} m over the ground");
        }
    }
}
