using System;
using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Ai;

/// <summary>What the acquisition reads off its own aircraft for one tick. That is the shooter id its
/// log lines name, the team, the sim pose, the attack radius and the def's <c>struct_bias</c>. It
/// also carries the pools it sweeps and the ordnance the gasbag gate walks. Taken once per tick,
/// before either the hold or the sweep reads it.</summary>
public readonly record struct AcquiringShooter(
    int ShooterId,
    int Team,
    Vector3 Position,
    Vector3 Forward,
    float AttackRange,
    float StructBias,
    ProjectilePool? Pools,
    DestructibleRegistry? Structures,
    Loadout? Loadout,
    AiRocketeer? Rocketeer,
    bool InfiniteAmmo);

/// <summary>One AI aircraft's target acquisition. The decoded hold keeps a standing target while it
/// re-scores valid. Once it does not, the sweep ranks the VehicleList, the turrets, the structures
/// and the TARGETABLE rounds in flight for one global minimum. A target three other AI pilots hold
/// is refused, and so is a gasbag while the shooter's zeppelin ordnance is not ready. It runs on the
/// sim step and shares no accumulator with forces, contact or damage. The host supplies the
/// shooter's view and fires on the target this leaves on the gunner (docs/org/aiPilot.md "Target
/// acquisition").</summary>
public sealed class GunnerAcquisition
{
    private const int RetargetLogCap = 8;   // switches logged per shooter; a flight of twelve re-scores all mission
    private const string ReadyWord = "ready";

    private readonly object _self;
    private readonly Func<AcquiringShooter> _shooter;
    private readonly AimCandidateSet _scan = new();          // the sweep's own scan, rebuilt per acquisition
    private readonly AimCandidateSet _rescoreScan = new();   // vehicles alone, for the per-tick hold and IsFull
    private readonly List<object> _othersTargets = new();    // the target of every other AI pilot, one entry a pilot
    private readonly List<RankedTargetCandidate> _candidates = new();
    private readonly List<object?> _sources = new();         // each candidate's source, by index
    // The names one non-aircraft candidate also answers to, refilled per candidate by
    // TargetPool.CollectOwners. A field, not a fresh list: the acquisition walks every pool.
    private readonly List<string> _biasOwners = new();
    // The entry a by-name primary_target stands for and the name it was resolved from (ResolveAssigned).
    private object? _assigned;
    private string? _assignedName;
    private bool _loggedTarget;      // verification breadcrumb: the first acquisition logs once
    private int _retargetsLogged;

    /// <summary>Builds the acquisition for <paramref name="self"/>, which no pool ever offers back
    /// to it. <paramref name="shooter"/> answers the shooter's view at the moment of the call.</summary>
    public GunnerAcquisition(object self, Func<AcquiringShooter> shooter)
    {
        ArgumentNullException.ThrowIfNull(self);
        ArgumentNullException.ThrowIfNull(shooter);
        _self = self;
        _shooter = shooter;
        IsFull = ReadsFull;
    }

    /// <summary>Whether a target has no place left for this pilot: <see cref="AiTargetRanking.MaxHolders"/>
    /// other AI pilots hold it. A rule that orders targets past the ranking, a raider's or a bot's
    /// objective, asks it before it orders. One delegate per acquisition, so passing it on allocates
    /// nothing.</summary>
    public Func<object, bool> IsFull { get; }

    /// <summary>The last sweep's ranked pool, one source per candidate in the order ranked: a
    /// <see cref="FlightController"/>, a <see cref="SurfaceVehicle"/>, a
    /// <see cref="TurretController"/>, a <see cref="DestructibleRegistry.Instance"/> or a
    /// <see cref="ProjectilePool.Flyout"/>.</summary>
    public IReadOnlyList<object?> RankedSources => _sources;

    /// <summary>How many structures the last sweep's scan admitted, before the team gate drops any.
    /// The decoded structure list is the narrower one, so only the scan shows what was offered.</summary>
    public int ScannedStructureCount => _scan.Structures.Count;

    /// <summary>Whether this fit's gasbag ordnance can fire now, the decoded gasbag gate's own test
    /// (<c>FUN_00420070</c>). The Zeppelin vs Zeppelin bot rule asks it too, so a torpedo bot goes for
    /// a gas bag exactly while the acquisition would offer one.</summary>
    public static bool GasbagOrdnanceReady(Loadout? loadout, AiRocketeer? rocketeer, bool infiniteAmmo) =>
        ReadyGasbagPylon(loadout, rocketeer, infiniteAmmo) != null;

    /// <summary>The first gasbag pylon that passes <see cref="GasbagOrdnanceReady"/>'s test, or null:
    /// a DAMAGES_ZEPPELIN slot with ammo and both launch timers run out.</summary>
    public static Hardpoint? ReadyGasbagPylon(Loadout? loadout, AiRocketeer? rocketeer, bool infiniteAmmo) =>
        GasbagGate(loadout, rocketeer, infiniteAmmo, out _);

    /// <summary>One gunner tick: keep the standing target while the hold holds it, else re-acquire
    /// through the ranking when <see cref="AiGunner.AutoTarget"/> allows, leaving the pick on
    /// <see cref="AiGunner.Target"/>. True with the target's sim geometry when one is live. A
    /// <see cref="AiGunner.Disengaged"/> gunner drops its target and takes none.</summary>
    public bool Step(AiGunner gunner, out Vector3 position, out Vector3 velocity, out Vector3 forward)
    {
        ArgumentNullException.ThrowIfNull(gunner);
        if (gunner.Disengaged)
        {
            gunner.Target = null;
            position = velocity = forward = Vector3.Zero;
            return false;
        }

        var shooter = _shooter();
        if (Holds(gunner, shooter, out position, out velocity, out forward))
            return true;
        object? left = gunner.Target;
        TargetScore score = default;
        string how = "ranked";
        gunner.Target = gunner.AutoTarget ? Select(gunner, shooter, out score, out how) : null;
        if (!TargetPool.TryTargetGeometry(gunner.Target, out position, out velocity, out forward,
                out bool live) || !live)
            return false;
        if (!_loggedTarget)
        {
            _loggedTarget = true;
            Log.Info("flight",
                $"ai gunner: shooter {shooter.ShooterId} targets {TargetPool.TargetLabel(gunner.Target)} at {score.Distance:0} m ({how}: weight {score.Weight:0.0#} bias {score.Bias:0} rank {score.Rank:0}; gasbag ordnance {GasbagOrdnanceState(shooter)}, {_scan.Structures.Count} structure(s) in the scan)");
        }
        else if (_retargetsLogged < RetargetLogCap && !ReferenceEquals(left, gunner.Target))
        {
            // The switch is the thing the re-score exists for, so it is what gets logged.
            _retargetsLogged++;
            Log.Info("flight",
                $"ai gunner: shooter {shooter.ShooterId} leaves {TargetPool.TargetLabel(left)} for {TargetPool.TargetLabel(gunner.Target)} at {score.Distance:0} m ({how}: rank {score.Rank:0}; {_scan.Structures.Count} structure(s) in the scan)");
        }

        return true;
    }

    /// <summary>One sweep, as <see cref="Step"/> runs it once the hold lets go, past the hold. A
    /// ranked pick is taken through <see cref="AiGunner.TakeTarget"/>, which stamps the hold; an
    /// assigned one is only returned. <see cref="RankedSources"/> holds the pool it ranked.</summary>
    public object? Select(AiGunner gunner, out TargetScore score, out string how)
    {
        ArgumentNullException.ThrowIfNull(gunner);
        return Select(gunner, _shooter(), out score, out how);
    }

    // The name a rating_biases entry is matched against, read only when there is a list to match.
    // The ranking asks it per candidate per tick, and a Godot name read allocates (PERF-20).
    private static string BiasNameOf(object? source, AiGunner gunner) =>
        gunner.RatingBiases is { Count: > 0 } ? TargetPool.NameOf(source) : string.Empty;

    private static string GasbagOrdnanceState(in AcquiringShooter shooter) =>
        GasbagOrdnanceState(shooter.Loadout, shooter.Rocketeer, shooter.InfiniteAmmo);

    private static string GasbagOrdnanceState(Loadout? loadout, AiRocketeer? rocketeer, bool infiniteAmmo)
    {
        GasbagGate(loadout, rocketeer, infiniteAmmo, out string state);
        return state;
    }

    // The decoded gasbag gate: a DAMAGES_ZEPPELIN slot with ammo whose two launch timers have run
    // out (FUN_00420070, docs/org/aiPilot.md). The first such pylon, or null with the condition that
    // withheld the gasbags as a word, which is what the log has to say.
    private static Hardpoint? GasbagGate(Loadout? loadout, AiRocketeer? rocketeer, bool infiniteAmmo, out string state)
    {
        if (loadout is not { Hardpoints.Count: > 0 } fit)
        {
            state = "no pylons";
            return null;
        }
        if (rocketeer == null)
        {
            state = "no rocketeer";
            return null;
        }
        state = "no gasbag pylon";
        for (int i = 0; i < fit.Hardpoints.Count; i++)
        {
            var hp = fit.Hardpoints[i];
            if (!hp.Weapon.DamagesZeppelin)
                continue;
            if (!hp.Armed(infiniteAmmo))
                state = "gasbag pylon empty";
            else if (!rocketeer.SlotReady(i))
                state = "gasbag pylon locked";
            else
            {
                state = ReadyWord;
                return hp;
            }
        }
        return null;
    }

    private static float Sq(float x) => x * x;

    private bool ReadsFull(object target)
    {
        if (_shooter().Pools is not { } pools)
            return false;
        _rescoreScan.Clear();
        pools.CollectAircraft(_rescoreScan);
        FileOthersTargets(_rescoreScan);
        return HasNoPlace(target);
    }

    // Whether this tick keeps the standing target. The assigned primary_target is tried first, every
    // tick, so a pilot holding anything else leaves it once the assigned one has a place. Then the
    // decoded hold: a picked target is re-scored every tick and kept while it scores valid. Once the
    // hold runs out the pool is swept whole (docs/org/aiPilot.md). An order carries no rank snapshot
    // and keeps to the simpler rule that alive is enough, whoever else holds it.
    private bool Holds(AiGunner gunner, in AcquiringShooter shooter, out Vector3 pos, out Vector3 vel,
        out Vector3 fwd)
    {
        if (!TargetPool.TryTargetGeometry(gunner.Target, out pos, out vel, out fwd, out bool live)
            || !live)
            return false;
        float attack = shooter.AttackRange;
        bool assigned = gunner.AutoTarget && gunner.IsPrimaryTarget(gunner.Target);
        if (!assigned && (!gunner.AutoTarget || !ReferenceEquals(gunner.TargetRankFor, gunner.Target)))
            return true;
        _rescoreScan.Clear();
        shooter.Pools?.CollectVehicleList(_rescoreScan);
        FileOthersTargets(_rescoreScan);
        // The assigned target is re-scored every tick in the original (FUN_0041fe10's primary arm),
        // so it stays only inside the attack volume. The weather cuts that as it does the sweep's.
        // This is the range the promotion does not read.
        if (assigned)
            return !HasNoPlace(gunner.Target!) && shooter.Position.DistanceSquaredTo(pos) <= Sq(WeatherSight.Range(attack, shooter.Position.Y, pos.Y));
        if (FindAssigned(gunner, shooter, _rescoreScan) != null
            || (GameClock.Current?.Time ?? 0.0) >= gunner.TargetHoldUntil)
            return false;
        var rank = gunner.TargetRank;
        rank.Position = pos;   // the re-score runs on the live geometry; the bias terms stand
        rank.Velocity = vel;
        rank.Holders = HoldersOf(gunner.Target!);
        // ⚠ The withdrawal argument is CSVM's layer, not the decode. It is evaluated last, and only a
        // structure target has the aircraft judged one by one.
        return AiTargetRanking.KeepsStandingTarget(shooter.Position, shooter.Forward,
            attack, AiScorer.Jet,
            AiTargetRanking.AircraftFirst && !gunner.StructuresWithAircraft && AiTargetRanking.WithdrawnByAircraftFirst(rank) && EnemyAircraftRanks(gunner, shooter),
            rank);
    }

    // Files the target of every other live AI pilot in the scan, whatever its team. Read afresh, a
    // pilot that dies, leaves or changes target frees its place with no counter to keep. An aircraft
    // another machine flies holds nothing here: only the machine that flies a pilot picks its target.
    // Nor does a plane parked or rolling on its path (Held), on which the original runs no AI (docs/org/aiPilot.md).
    private void FileOthersTargets(AimCandidateSet scan)
    {
        _othersTargets.Clear();
        foreach (var c in scan.Vehicles)
        {
            if (c.Live && c.Source is FlightController { IsHumanPiloted: false, Held: false } fc && !ReferenceEquals(fc, _self)
                && fc.Pilot?.Gunner?.Target is { } theirs)
                _othersTargets.Add(theirs);
        }
    }

    // How many of the pilots FileOthersTargets last read are on this target.
    private int HoldersOf(object target)
    {
        int holders = 0;
        foreach (var theirs in _othersTargets)
        {
            if (ReferenceEquals(theirs, target))
                holders++;
        }

        return holders;
    }

    private bool HasNoPlace(object target) => HoldersOf(target) >= AiTargetRanking.MaxHolders;

    // The entry the assigned name stands for: the first live one that answers to it, else one that may
    // wake later. FindAssigned tests whether it is live. ⚠ Once per sweep and per new name, never per
    // tick: a Godot name read allocates (PERF-20).
    private void ResolveAssigned(string? wanted, AimCandidateSet scan)
    {
        _assignedName = wanted;
        _assigned = null;
        if (wanted is not { Length: > 0 } || wanted.Equals(AiTargetRanking.PlayerRole, StringComparison.OrdinalIgnoreCase))
            return;
        foreach (var c in scan.Vehicles)
        {
            if (c.Source == null || !string.Equals(TargetPool.NameOf(c.Source), wanted, StringComparison.OrdinalIgnoreCase))
                continue;
            _assigned = c.Source;
            if (c.Live)
                return;
        }
    }

    // The assigned target of this scan, or null when none is live, hostile, in reach and has a place.
    // "player" is a role: the nearest human that passes, so a human three pilots hold already hands
    // the role to the next one. A name stands for the one entry ResolveAssigned found.
    private object? FindAssigned(AiGunner gunner, in AcquiringShooter shooter, AimCandidateSet scan)
    {
        if (gunner.PrimaryTargetName is not { Length: > 0 } wanted)
            return null;
        if (wanted != _assignedName)
            ResolveAssigned(wanted, scan);
        bool role = wanted.Equals(AiTargetRanking.PlayerRole, StringComparison.OrdinalIgnoreCase);
        float nearestSq = float.MaxValue;
        object? found = null;
        foreach (var c in scan.Vehicles)
        {
            if (!c.Live || c.Source == null || ReferenceEquals(c.Source, _self) || !AimAssist.Hostile(shooter.Team, c.Team)
                || !(role ? c.Source is FlightController { IsHumanPiloted: true } : ReferenceEquals(c.Source, _assigned)))
                continue;
            float d = shooter.Position.DistanceSquaredTo(c.Position);
            if (d <= MathF.Min(nearestSq, Sq(WeatherSight.Range(shooter.AttackRange, shooter.Position.Y, c.Position.Y))) && !HasNoPlace(c.Source))
            {
                nearestSq = d;
                found = c.Source;
            }
        }

        return found;
    }

    // Whether one enemy aeroplane this pilot may take is in reach, the withdrawal's test. It reads the
    // aircraft alone: a hull is neither class the preference suppresses. It asks what
    // AiTargetRanking.SelectBest asks: the attack radius, the holder limit and an authored exclusion.
    private bool EnemyAircraftRanks(AiGunner gunner, in AcquiringShooter shooter)
    {
        float attack = shooter.AttackRange;
        var ownPos = shooter.Position;
        foreach (var c in _rescoreScan.Vehicles)
        {
            if (!c.Live || c.Source is not FlightController fc || ReferenceEquals(fc, _self))
                continue;
            if (!AimAssist.Hostile(shooter.Team, c.Team)
                || ownPos.DistanceSquaredTo(c.Position) > Sq(WeatherSight.Range(attack, ownPos.Y, c.Position.Y))
                || HasNoPlace(fc))
                continue;
            float bias = AiTargetRanking.ObjectiveBiasFor(
                fc.IsHumanPiloted ? AiTargetRanking.PlayerRole : BiasNameOf(c.Source, gunner),
                gunner.RatingBiases);
            if (bias < AiTargetRanking.NotRanked)
                return true;
        }

        return false;
    }

    // The sweep: the decoded ranking over the VehicleList, the turrets, the structures and the
    // rounds (TargetVehicle/TargetTurret/TargetStruct/TargetProjectile), for one global minimum. It uses the aim assist's
    // roster and team gate. A live PrimaryTargetName with a place left is picked outright; its
    // "player" token resolves to the nearest such human. Decode: docs/org/aiPilot.md.
    private object? Select(AiGunner gunner, in AcquiringShooter shooter, out TargetScore score, out string how)
    {
        score = default;
        how = "ranked";
        if (shooter.Pools == null)
            return null;
        _scan.Clear();
        // ⚠ The whole VehicleList, not its aircraft half. The decoded sweep walks the one list that
        // holds the AI ground and sea vehicles beside the aircraft (docs/org/targeting.md).
        shooter.Pools.CollectVehicleList(_scan);
        shooter.Pools.CollectTurrets(_scan);
        if (shooter.Structures != null)
        {
            _scan.AddMissionStructures(shooter.Structures);
        }
        int ownTeam = shooter.Team;
        // ⚠ The attack volume, not the activation one. Both decoded scorers admit on the attack
        // cylinder, so a DEDG widening never reaches acquisition (docs/org/aiPilot.md).
        float attack = shooter.AttackRange;
        var ownPos = shooter.Position;
        var ownFwd = shooter.Forward;
        _candidates.Clear();
        _sources.Clear();
        FileOthersTargets(_scan);
        ResolveAssigned(gunner.PrimaryTargetName, _scan);
        foreach (var c in _scan.Vehicles)
        {
            if (!c.Live || c.Source == null || ReferenceEquals(c.Source, _self))
                continue;
            if (c.Team == AimAssist.NeutralTeam || ownTeam == AimAssist.NeutralTeam || c.Team == ownTeam)
                continue;
            // ⚠ Read the source's TYPE, never gate on it. A hull is on this list as no
            // FlightController, so the terms that belong to an aeroplane do not apply to it.
            var fc = c.Source as FlightController;
            // Wingman mode is the netless escort: a net demotes the mode to jet at spawn
            // (docs/org/aiPilot.md "Net assignment"). A hull flies neither, so both flags read false.
            bool human = fc is { IsHumanPiloted: true };
            _candidates.Add(new RankedTargetCandidate
            {
                Position = c.Position,
                Velocity = c.Velocity,
                IsPlayer = human,
                IsAircraft = fc != null,
                IsWingman = fc?.Pilot?.Escort != null,
                // target_bias is the CANDIDATE's own field on the vehicle arm. A hull carries no def
                // of its own here and spends nothing, as the shipped hull defs do.
                ClassBias = fc?.Stats?.AiTargetBias ?? 0f,
                ObjectiveBias = AiTargetRanking.ObjectiveBiasFor(
                    human ? AiTargetRanking.PlayerRole : BiasNameOf(c.Source, gunner),
                    gunner.RatingBiases),
                Holders = HoldersOf(c.Source),
            });
            _sources.Add(c.Source);
        }

        // Turrets and structures: the other two pools, neither with a primary_target term. An
        // unauthored structure is neutral and never ranked; a gasbag passes only the ordnance gate.
        bool gasbagsAdmitted = GasbagOrdnanceReady(shooter.Loadout, shooter.Rocketeer, shooter.InfiniteAmmo);
        AddRankedNonAircraft(_scan.Turrets, isTurret: true, ownTeam, gunner, shooter.StructBias, gasbagsAdmitted);
        AddRankedNonAircraft(_scan.Structures, isTurret: false, ownTeam, gunner, shooter.StructBias, gasbagsAdmitted);
        AddRankedOrdnance(shooter.Pools, ownTeam);

        if (FindAssigned(gunner, shooter, _scan) is { } primary)
        {
            // Log the assigned pick with its own rank inputs (informational, rank not consulted).
            int idx = _sources.IndexOf(primary);
            if (idx >= 0)
                score = AiTargetRanking.Score(ownPos, ownFwd, attack, AiScorer.Jet, _candidates[idx],
                    gunner.PlayersPreferred);
            how = _assigned == null ? "primary target: nearest human" : "primary target";
            return primary;
        }

        // ⚠ Jet is asserted, not derived: the engine picks the scorer off the SHOOTER's own mode.
        // Deriving it would change what a mode plane or heli targets, a claim wanting its own evidence.
        int standing = gunner.Target == null ? -1 : _sources.IndexOf(gunner.Target);
        int best = AiTargetRanking.SelectBest(ownPos, ownFwd, attack, AiScorer.Jet,
            AiTargetRanking.AircraftFirst && !gunner.StructuresWithAircraft, _candidates, out score, gunner.PlayersPreferred, standing);
        if (best < 0)
            return null;
        // Only the ranked arm stamps the hold. An assigned primary_target wins outright at every
        // acquisition in the original, so it never reaches the hold.
        gunner.TakeTarget(_sources[best], _candidates[best], GameClock.Current?.Time ?? 0.0);
        return _sources[best];
    }

    // Files one turret or structure candidate into the shared rank pool, on the vehicle loop's team
    // gate and holder count (TargetTurret/TargetStruct). A gasbag is dropped at admission
    // unless the gate admitted gasbags, the original's FUN_0041f9c0 third argument.
    private void AddRankedNonAircraft(List<AimCandidate> pool, bool isTurret, int ownTeam,
        AiGunner gunner, float structBias, bool gasbagsAdmitted)
    {
        foreach (var c in pool)
        {
            if (!c.Live || c.Source == null || ReferenceEquals(c.Source, _self))
                continue;
            if (c.Team == AimAssist.NeutralTeam || ownTeam == AimAssist.NeutralTeam
                || c.Team == ownTeam)
                continue;
            // A carried turret's host is already ranked as a vehicle above; offering it again
            // here would put two entries on one silhouette. Mirrors TargetPool.Offer's guard.
            if (isTurret && !TargetPool.IsEmplacement(c.Source))
                continue;
            bool gasbag = c.Source is DestructibleRegistry.Instance { Gasbag: true };
            if (gasbag && !gasbagsAdmitted)
                continue;
            // A part answers to every name above it, which carries a roster's exclusion naming a
            // structure down onto its own engines and guns. Skipped with no list to match against.
            _biasOwners.Clear();
            if (gunner.RatingBiases is { Count: > 0 })
                TargetPool.CollectOwners(c.Source, _biasOwners);

            _candidates.Add(new RankedTargetCandidate
            {
                Position = c.Position,
                Velocity = c.Velocity,
                IsPlayer = false,
                IsStructureClass = true,
                IsGasbag = gasbag,
                // struct_bias is the SCORER's own field, spent on every turret and structure
                // candidate alike. It is read off the shooter and never off the candidate.
                ClassBias = structBias,
                ObjectiveBias = AiTargetRanking.ObjectiveBiasFor(
                    BiasNameOf(c.Source, gunner), _biasOwners,
                    gunner.RatingBiases, isTurret),
                Holders = HoldersOf(c.Source),
            });
            _sources.Add(c.Source);
        }
    }

    // The fourth list, a TARGETABLE round in flight (TargetProjectile), on the same team gate.
    // ⚠ Do not add a class bias or an objective term; the decoded pass adds neither. It is no
    // structure, so the aircraft-first preference leaves it ranked.
    private void AddRankedOrdnance(ProjectilePool pools, int ownTeam)
    {
        pools.CollectTargetableOrdnance(_scan);
        foreach (var c in _scan.Ordnance)
        {
            if (!AimAssist.Hostile(ownTeam, c.Team))
                continue;
            _candidates.Add(new RankedTargetCandidate
            {
                Position = c.Position,
                Velocity = c.Velocity,
                Holders = HoldersOf(c.Source!),
            });
            _sources.Add(c.Source);
        }
    }
}
