using System;
using System.Collections.Generic;
using System.Linq;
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

/// <summary>How a career sortie ended: whether the primary was met, every objective met, whether
/// the captain went down, and the sim seconds flown. The sortie's result is filled from it.</summary>
public sealed record SortieEnding(bool PrimaryMet, IReadOnlyList<MissionObjective> Met, bool CaptainDown, float Elapsed);

/// <summary>One placed ground target: its prefab, the copy standing in the world, the copy's own
/// damage pool and the guns adopted on it.</summary>
public sealed record CareerTarget(string Prefab, Node3D Copy, DestructibleRegistry.Instance? Pool, IReadOnlyList<TurretController> Guns)
{
    public bool Destroyed => Pool?.Status == DestructibleRegistry.State.Destroyed;
}

/// <summary>
/// The engine side of one career sortie: generates the <see cref="MissionSpec"/> from the launch's
/// contract over the chapter's site catalogue, then builds it into the session. The flight starts at
/// the spec's start and wingmen escort the captain. Enemies spawn by wave, the reserve inert until
/// its trigger, and targets are world model copies with their flak adopted. It ends when every objective
/// is met or the captain is down, raised as <see cref="Ended"/>. Held as <c>GameSession</c>'s
/// nullable director beside the Instant Action one, null outside a career sortie. Not a Node: every
/// node it builds parents under the session's world.
/// </summary>
public sealed class CareerDirector
{
    /// <summary>The chapter phase 1 flies, Hawaii. Its Instant Action folder hosts the sortie.</summary>
    public const string Chapter = "C3";

    /// <summary>The wingmen a <c>--career-seed=</c> flight takes: a new gang's one pilot.</summary>
    public const int SeedWingmen = 1;

    /// <summary>Metres past a target's footprint cleared of plants, so none grows through it.</summary>
    public const float VegetationClearance = 5f;

    // The model each prefab copies; a remake-owned model set replaces this table.
    // ponytail: unit31 stands in for a dump until the user picks one.
    private static readonly Dictionary<string, string> PrefabModels = new()
    {
        ["supply_dump"] = "unit31",
        [MissionGenerator.FlakPrefab] = "aagun01",
    };

    private readonly SessionSpec _session;
    private readonly SiteCatalogue _catalogue;
    private readonly List<(EnemyFlight Flight, FlightController Aircraft)> _enemies = new();
    private readonly HashSet<FlightController> _down = new();
    private readonly List<CareerTarget> _targets = new();
    private readonly HashSet<int> _met = new();
    private List<PlayerRig> _rigs = new();
    private float _elapsed;
    private int _dumpsDown;

    private CareerDirector(SessionSpec session, Contract contract, MissionSpec mission, SiteCatalogue catalogue)
    {
        _session = session;
        Contract = contract;
        Mission = mission;
        _catalogue = catalogue;
    }

    /// <summary>Raised once, the step every objective is met or the moment the captain is down.
    /// Leaving through the pause menu raises nothing: the sortie was not finished.</summary>
    public event Action<SortieEnding>? Ended;

    public Contract Contract { get; }

    public MissionSpec Mission { get; }

    /// <summary>The flight's start, the one entry of the session's spawn list.</summary>
    public SpawnPoint Start => new(Mission.PlayerStart, Mission.PlayerHeadingDeg);

    /// <summary>How the sortie ended, null while it flies.</summary>
    public SortieEnding? Ending { get; private set; }

    /// <summary>Whether the reserve wave has been released.</summary>
    public bool ReserveReleased { get; private set; }

    /// <summary>Every enemy spawned, with the flight it was built from. Read by the suites.</summary>
    internal IReadOnlyList<(EnemyFlight Flight, FlightController Aircraft)> Enemies => _enemies;

    /// <summary>Every target standing in the world. Read by the suites.</summary>
    internal IReadOnlyList<CareerTarget> Targets => _targets;

    /// <summary>A career launch pointed at <see cref="Chapter"/>'s Instant Action folder; any other
    /// launch unchanged.</summary>
    public static SessionSpec ResolveSpec(SessionSpec spec) => spec.Career ? spec.WithCareerChapter(Chapter) : spec;

    /// <summary>The contract and wingmen a launch flies: the menu's sortie, else the first offer of
    /// the board <c>--career-seed=</c> seeds, else null.</summary>
    public static (Contract Contract, int Wingmen)? ContractFor(SessionSpec spec)
    {
        if (spec.CareerSortie is { } sortie)
        {
            // ponytail: only the generator's inputs ride the spec; id, employer, fee and dates stay the career save's.
            return (new Contract(0, (JobType)sortie.Job, EmployerKind.Broker, sortie.Threat, 0, 0, 0, sortie.Seed), sortie.Wingmen);
        }

        return spec.CareerSeed is { } seed ? (ContractBoard.FirstOffer(seed), SeedWingmen) : null;
    }

    /// <summary>A contract and its wingmen as the plain values a launch spec carries.</summary>
    public static CareerSortieSpec SortieOf(Contract contract, int wingmen) =>
        new((int)contract.Job, contract.Threat, contract.Seed, wingmen);

    /// <summary>The sites of <see cref="Chapter"/> over its campaign missions, before the land filter.</summary>
    public static SiteCatalogue HarvestSites(ZrdrSet root, ZrdrSet chapter, Func<string, string, ZrdrSet> missionZrdr) =>
        SiteCatalogue.Harvest(chapter, CampaignSequence.Load(root)
            .Where(m => string.Equals(m.ChapterFolder, Chapter, StringComparison.OrdinalIgnoreCase))
            .Select(m => missionZrdr(Chapter, m.MissionFolder.ToUpperInvariant()))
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
        MissionSpec? mission;
        SiteCatalogue catalogue;
        try
        {
            var harvested = HarvestSites(root, chapter, missionZrdr);
            catalogue = CareerLandSites.Load().OnLand(Chapter, harvested);
            mission = MissionGenerator.Generate(contract, catalogue, wingmen);
            Log.Info("core", $"career: {Chapter} catalogue: {catalogue.Routes.Count} routes, {catalogue.GroundCandidates.Count} of {harvested.GroundCandidates.Count} ground candidates on land");
        }
        catch (Exception e)
        {
            Log.Warn("core", $"career: cannot harvest {Chapter}'s sites ({e.Message}), flying without a sortie");
            return null;
        }

        if (mission == null)
        {
            Log.Warn("core", $"career: {Chapter}'s catalogue cannot host a {contract.Job}, flying without a sortie");
            return null;
        }

        string from = spec.CareerSortie != null ? "the menu" : $"--career-seed={spec.CareerSeed}";
        Log.Info("core", $"career: {contract.Job} threat {contract.Threat} seed {contract.Seed} from {from}: {mission.Enemies.Count} enemies ({mission.Enemies.Count(e => e.Wave == EnemyWave.Reserve)} in reserve), {mission.Targets.Count} targets, {mission.WingmanSeats} wingmen, start ({mission.PlayerStart.X:0},{mission.PlayerStart.Y:0},{mission.PlayerStart.Z:0}) heading {mission.PlayerHeadingDeg:0}");
        foreach (string line in CareerBriefing.Lines(mission))
        {
            Log.Info("core", $"career briefing: {line}");
        }

        return new CareerDirector(spec, contract, mission, catalogue);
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

        int wingmen = BuildWingmen(inputs);
        foreach (var flight in Mission.Enemies)
        {
            SpawnEnemy(inputs, flight);
        }

        int reserve = _enemies.Count(e => e.Flight.Wave == EnemyWave.Reserve);
        Log.Info("core", $"career: {wingmen} wingmen, {_enemies.Count} of {Mission.Enemies.Count} enemies spawned ({reserve} reserve, inert), team={InstantActionRuntime.EnemyTeam}");
        return $" + career sortie ({_enemies.Count} enemies, {wingmen} wingmen)";
    }

    /// <summary>Stands the spec's targets in the built world as copies of world models, placed over
    /// the world's ground. The flak on them is adopted and woken. Called once the world emplacements
    /// stand. Returns the build-summary suffix.</summary>
    internal string PlaceTargets(AnimRuntime? world, SceneBuilder? scene, GameZ gamez, TurretEmplacementRuntime? guns, IWorldQuery query, Node3D? canopy = null)
    {
        if (Mission.Targets.Count == 0)
        {
            return "";
        }

        if (world?.WorldRoot is not { } parent || scene == null)
        {
            Log.Warn("core", $"career: no built world to place {Mission.Targets.Count} targets in");
            return "";
        }

        var placement = GroundPlacer.Place(Mission, WorldGroundProbe.ForScene(query, scene));
        foreach (var dropped in placement.Dropped)
        {
            Log.Info("core", $"career: {dropped.Prefab} at ({dropped.X:0},{dropped.Z:0}) dropped, no ground fit for it nearby");
        }

        var clutter = parent.GetNodeOrNull<Node3D>("clutter");
        foreach (var placed in placement.Placed)
        {
            if (PlaceCopy(placed, world, parent, scene, gamez, guns) is { } target)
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
    /// the enemy's and dropped from the cycle once destroyed. Null on a sortie with none standing.</summary>
    internal ObjectiveSites? Sites(Messages messages)
    {
        var dumps = _targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab)
            .ToDictionary(t => t.Copy.GetParent().Name.ToString(), StringComparer.OrdinalIgnoreCase);
        if (dumps.Count == 0)
        {
            return null;
        }

        return new ObjectiveSites(messages, MissionTargets.Objectives(dumps.Keys), key => dumps.TryGetValue(key, out var t) ? t.Copy : null)
        {
            Sides = key => dumps.TryGetValue(key, out var t)
                ? new SiteSide(InstantActionRuntime.EnemyTeam, "Supply Dump", "", "Destroy", Shown: !t.Destroyed)
                : null,
        };
    }

    /// <summary>Posts every objective on each pane's HUD and ends the sortie on the captain's loss.
    /// Called last, once the aircraft and the targets stand.</summary>
    internal void Begin()
    {
        foreach (var objective in Mission.Objectives)
        {
            Post($"{(objective.Primary ? "PRIMARY" : "SECONDARY")}: {CareerBriefing.Objective(objective).ToUpperInvariant()}");
        }

        if (_rigs.Count > 0 && _rigs[0].Controller is { } captain)
        {
            captain.Downed += (_, _) => Finish(captainDown: true);
        }
    }

    /// <summary>One sim step: releases the reserve on its trigger, marks objectives met, and ends
    /// the sortie once all are. SessionSimulation calls it in the mission phase.</summary>
    internal void Step(float dt)
    {
        if (Ending != null)
        {
            return;
        }

        _elapsed += dt;
        var dumps = _targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
        int down = dumps.Count(t => t.Destroyed);
        if (down > _dumpsDown)
        {
            _dumpsDown = down;
            Post(down < dumps.Count ? $"TARGET DESTROYED, {dumps.Count - down} OF {dumps.Count} LEFT" : "LAST TARGET DESTROYED");
        }

        if (!ReserveReleased && ReserveDue())
        {
            ReleaseReserve();
        }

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

        if (_met.Count == Mission.Objectives.Count)
        {
            Finish(captainDown: false);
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

    private int BuildWingmen(InstantActionDirector.ActorBuildInputs inputs)
    {
        if (Mission.WingmanSeats == 0 || _rigs.Count == 0 || _rigs[0].Controller is not { } lead)
        {
            return 0;
        }

        // ponytail: every wingman flies the captain's plane in the default livery until the gang's planes reach the spec.
        string plane = HumanFieldPlanes.PlaneFor(_session, 0);
        var scheme = inputs.LiveryResolver.PaintCatalog(inputs.Zrdr)
            .Find(s => string.Equals(s.Pattern, LiveryResolver.DefaultPattern, StringComparison.OrdinalIgnoreCase));
        var fwd = -lead.GlobalTransform.Basis.Z;
        int spawned = 0;
        for (int i = 0; i < Mission.WingmanSeats; i++)
        {
            var slot = InstantActionRuntime.WingmanSlotFor(i);
            var pos = lead.WorldPosition + (fwd.Rotated(Vector3.Up, Mathf.DegToRad(slot.OffsetDeg)) * slot.MetresOut);
            var pilot = AiPilot.HoldingCourse(pos, pos + fwd);
            // ⚠ Pass a rating: a wingman's gunner and mode machine are built only when one resolves.
            var wingman = inputs.Spawn(new AiSpawn(plane, pos, pos + fwd, pilot, scheme, AimAssist.PlayerTeam,
                ShippedSkins: false, AttackRating: 5, PilotName: slot.TitleKey));
            if (wingman == null)
            {
                continue;
            }

            // The campaign's netless wingman: the formation escort on the captain.
            pilot.Escort = new AiEscort { Leader = lead };
            if (pilot.Gunner != null)
            {
                pilot.Gunner.PrimaryTargetName = "player";
            }

            inputs.RegisterVoice(wingman, slot.AccentId, null, null);
            spawned++;
        }

        return spawned;
    }

    private void SpawnEnemy(InstantActionDirector.ActorBuildInputs inputs, EnemyFlight flight)
    {
        var start = new SpawnPoint(flight.Position, flight.HeadingDeg);
        var centre = new Vector3(Mission.Centre.X, flight.Position.Y, Mission.Centre.Z);
        var pilot = AiPilot.HoldingCourse(flight.Position, centre);
        if (flight.Route != null && _catalogue.Routes.FirstOrDefault(r => r.Net == flight.Route) is { } route)
        {
            pilot.Patrol = new AiNetFollower(NetOf(route), Rng.NewSystemRandom(Rng.Ai));
        }

        int rating = 3 + (2 * (int)flight.Skill);
        var ai = inputs.Spawn(new AiSpawn(StockAirframes.Node(flight.Airframe), flight.Position,
            flight.Position + start.Forward, pilot, null, InstantActionRuntime.EnemyTeam,
            Inert: flight.Wave == EnemyWave.Reserve, ShippedSkins: true, AttackRating: rating,
            Difficulty: DifficultyOf(flight.Skill)));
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
        inputs.RegisterVoice(ai, null, rating, rating);
        ai.Downed += (_, _) => _down.Add(ai);
        _enemies.Add((flight, ai));
    }

    // One target as a copy of its world model, in a holder of its own. Copies keep the model's name,
    // which the animation index reads, and never clash as siblings.
    private CareerTarget? PlaceCopy(PlacedTarget placed, AnimRuntime world, Node3D parent, SceneBuilder scene, GameZ gamez, TurretEmplacementRuntime? guns)
    {
        if (!PrefabModels.TryGetValue(placed.Prefab, out string? modelName)
            || gamez.FindByName(modelName) is not { } model
            || scene.BuildSubtree(model) is not { } copy)
        {
            Log.Warn("core", $"career: no world model for prefab '{placed.Prefab}', not placed");
            return null;
        }

        var holder = new Node3D
        {
            Name = $"career_target_{_targets.Count}",
            Position = placed.Position,
            Rotation = new Vector3(0f, Mathf.DegToRad(placed.YawDeg), 0f),
        };
        copy.Name = modelName;
        copy.Position = Vector3.Zero;
        holder.AddChild(copy);
        parent.AddChild(holder);
        var pool = world.IndexSpawnedCopy(copy).FirstOrDefault(p => p.Anchor == copy || copy.IsAncestorOf(p.Anchor));
        IReadOnlyList<TurretController> adopted = guns?.Adopt(copy) ?? Array.Empty<TurretController>();
        string armed = "";
        if (adopted.Count > 0)
        {
            guns!.SetTeamUnder(copy, InstantActionRuntime.EnemyTeam);
            int woke = guns.SetActivatedUnder(copy, true);
            armed = $", {adopted.Count} gun(s) adopted, {woke} woken on team {InstantActionRuntime.EnemyTeam}";
        }

        Log.Info("core", $"career: {placed.Prefab} as a copy of '{modelName}' at ({placed.Position.X:0},{placed.Position.Y:0},{placed.Position.Z:0}) yaw {placed.YawDeg:0}, {pool?.MaxHealth ?? 0f:0} HP{armed}");
        return new CareerTarget(placed.Prefab, copy, pool, adopted);
    }

    private bool ReserveDue() => Mission.ReserveTrigger == ReserveTrigger.TimeElapsed
        ? _elapsed >= Mission.ReserveDelaySeconds
        : _targets.Any(t => t.Prefab != MissionGenerator.FlakPrefab && t.Destroyed);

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

    private bool IsMet(MissionObjective objective) => objective.Kind switch
    {
        ObjectiveKind.DestroyTargets => _targets.Any(t => t.Prefab != MissionGenerator.FlakPrefab)
            && _targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).All(t => t.Destroyed),
        _ => _enemies.Where(e => e.Flight.Wave == objective.Wave).All(e => _down.Contains(e.Aircraft)),
    };

    private void Finish(bool captainDown)
    {
        if (Ending != null)
        {
            return;
        }

        var met = _met.Order().Select(i => Mission.Objectives[i]).ToList();
        Ending = new SortieEnding(met.Any(o => o.Primary), met, captainDown, _elapsed);
        Log.Info("core", $"career: sortie over after {_elapsed:0.0} s, primary {(Ending.PrimaryMet ? "met" : "NOT met")}, {met.Count(o => !o.Primary)} secondaries met{(captainDown ? ", the captain is down" : "")}");
        Post(Ending.PrimaryMet ? "SORTIE COMPLETE" : "SORTIE FAILED");
        Ended?.Invoke(Ending);
    }

    private void Post(string line)
    {
        foreach (var rig in _rigs)
        {
            rig.Controller?.MessageStack?.Post(line, HudMessages.Side.Neutral);
        }
    }
}
