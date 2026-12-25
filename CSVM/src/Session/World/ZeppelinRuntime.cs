using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>Runs a mission's zeppelins (M4 F17 motion + F18 damage, behind <c>--zeppelins</c>):
/// each <see cref="ZeppelinDef"/> whose world node and net resolve gets a
/// <see cref="ZeppelinMotion"/> on B5's <see cref="AiNetFollower"/>, placed at its authored pose,
/// and the node is flown kinematically, no <c>FlightController</c>. A hull an animation motion
/// owns (a start anim's SI script) is neither placed nor flown until that motion ends; the
/// follower then resumes from the pose the script left. Every place/skip/hold/park and node
/// capture prints a <c>zep:</c> line. <see cref="WireDamage"/> builds F18's per-part scalar pools
/// from the record where authored, else the compiled def; a zone with neither is not damageable.
/// <see cref="ZeppelinDamage"/> owns the kill and drives <see cref="ZeppelinEnginesDisabled"/>,
/// Instant Action's own <c>zeppelin_run</c> win; <see cref="GateWeaponDamage"/> gates
/// <c>DAMAGES_ZEPPELIN</c> on gasbag zones only. ⚠ Deliberately unwired knowledge is named at
/// its own site (this module's docs/architecture.md entry).</summary>
public sealed partial class ZeppelinRuntime : Node
{
    /// <summary>The zeppelin's floor on a leg's arrival radius, metres, the original's own
    /// (<c>0x00608da0</c>, read by <c>FUN_004bf9d0</c>; docs/formats/mission-entities.md "Steering").
    /// ⚠ Do not lower it to have a hull pass closer to its nodes. One still turning onto its leg then
    /// flies past the node, and pitches up or down at it from close by.</summary>
    public const float ArrivalFloorM = 125f;

    /// <summary>The meta a turret's site names the engine it stands on by; the engine's death takes the turret with it.</summary>
    public const string EngineMeta = "engine";

    /// <summary>The original's zeppelin fall, which one of its hulls plays once. A sinking hull of our own repeats it
    /// until the fall ends.</summary>
    internal const string FallSound = "snd_zepfall1";

    /// <summary>A sinking hull's crash where it first meets land, which the original lacks. It is a sound the repository
    /// ships (data/sounds/credits.txt), heard as the fall is.</summary>
    internal const string CrashSound = "zeppelin_crash";

    /// <summary>A sinking hull's sound where it first meets the sea: the original's own for a plane's water crash.</summary>
    internal const string SplashSound = "snd_exp_water_a";

    private const string CrashFile = "res://data/sounds/zeppelin_crash.mp3.bin";

    // A killed hull of our own (ZeppelinDef.SinkKeel) with no ground under it sinks this long before it is switched off. Its sink grows and
    // tops out at these rates (m/s2, m/s), and it settles toward this nose-down pitch.
    private const float SinkSeconds = 45f;
    private const float SinkAccel = 1.2f;
    private const float SinkSpeed = 22f;
    private const float SinkPitchRad = -0.21f;

    // How far ahead of and behind its node a sinking hull's keel is probed.
    private const float SinkReach = 300f;

    // How far either side of its keel a grounded wreck's heel is probed.
    private const float SinkBeam = 22f;

    // The original's gas bag scripts call their section's destroy definitions half a second in.
    private const float SectionDelay = 0.5f;

    // A part further than this off the keel line, in metres, stands on the flank and not under the gallery.
    private const float OffKeel = 8f;

    // A sinking hull sheds one piece this often. A piece falls no faster than DebrisFall and is aloft DebrisSeconds at most.
    private const float ShedSeconds = 1f;
    private const float DebrisFall = 30f;
    private const float DebrisSeconds = 40f;

    // A grounded wreck's skid (m/s2), and how fast it turns (rad/s) and drops (m/s) onto the slope.
    private const float SettleBrake = 6f;
    private const float SettleTurn = 0.06f;
    private const float SettleSpeed = 10f;

    private readonly List<LiveZeppelin> _live = new();
    private readonly List<MovingHull> _hulls = new();

    // The world's own name-to-node lookup, the general table the original resolves a record's
    // node and every `targets` name through. Kept so the broadside can aim at a name that is no
    // zeppelin, and so nothing here builds a second index of its own.
    private readonly Func<string, Node3D?> _resolveNode;

    // What a mission-script net reassignment needs long after the constructor's inputs have gone
    // out of scope: the chapter's nets by name, and the trailer resolver a re-seated follower needs
    // for an anchored net to keep riding its target.
    private readonly IReadOnlyList<AiNet> _chapterNets;
    private readonly Func<AiNet, Func<Vector3?>?>? _trailerTarget;

    // Each neutral hull a player's fire turns, by node, and the team it turns to (TurnOnFire).
    private readonly Dictionary<string, int> _turnOnFire = new(StringComparer.Ordinal);

    // The emplacements a team write fans onto; null in a build with no turret runtime, where a
    // hull simply carries no guns.
    private TurretEmplacementRuntime? _turrets;

    private AnimRuntime? _runtime;
    private Func<Node3D, bool>? _transformDriven;
    private float _sinceLog;
    private int _gateLogged;

    /// <param name="trailerTarget">An anchored net's trailer target, per net; null flies every
    /// route at its authored coordinates.</param>
    /// <param name="transformDriven">Whether an animation motion owns a node's transform channel
    /// (<c>MotionSet.DrivesTransform</c>); null until <see cref="WireDamage"/> adopts it.</param>
    /// <param name="teamOverride">--zep='s side, or per record <paramref name="teamOf"/>'s (a career's hulls). ⚠ Never stamp it on the part pools instead.</param>
    /// <param name="seatOverride">--zep='s seat, or per record <paramref name="seatOf"/>'s (a career's held hulls). ⚠ Never place the node instead.</param>
    public ZeppelinRuntime(IReadOnlyList<ZeppelinDef> defs, Func<string, Node3D?> resolveNode,
        IReadOnlyList<AiNet> chapterNets, Func<AiNet, Func<Vector3?>?>? trailerTarget = null,
        Func<Node3D, bool>? transformDriven = null, int? teamOverride = null,
        Vector3? seatOverride = null, Func<ZeppelinDef, Vector3?>? seatOf = null, Func<ZeppelinDef, int?>? teamOf = null)
    {
        Name = "zeppelins";
        _resolveNode = resolveNode;
        _chapterNets = chapterNets;
        _trailerTarget = trailerTarget;
        _transformDriven = transformDriven;
        foreach (var def in defs)
        {
            var host = resolveNode(def.Node);
            if (host == null)
            {
                Log.Info("flight", $"zep: '{def.Node}' skipped: world node unresolved");
                continue;
            }
            // ⚠ Do not drop this: a record is itself the hull's activation, so without it C2's
            // Pandora is invisible under its own live docking hook (docs/formats/gamez.md).
            // Dormancy is opacity, so a `deactivated` record may be activated here too.
            if (!host.Visible)
            {
                Log.Info("flight", $"zep: '{def.Node}' hull switched on, its node was built inactive");
            }

            AnimRuntime.SetSubtreeActive(host, true);
            _hulls.Add(new MovingHull(host, ZeppelinRigger.HullBox(host)));
            foreach (var arm in ZeppelinRigger.Hooks(host).Where(h => h.Crane!.Visible).Select(h => h.Point.GetParent<Node3D>()))
                _hulls.Add(new MovingHull(arm, ZeppelinRigger.HullBox(arm)));
            var net = AiNets.ByName(chapterNets, def.Net);
            if (net == null)
            {
                // Still placed: the authored pose is real even without a route (and B6's
                // generator altitude gate reads the node's live Y).
                if (!Driven(host))
                    Place(host, def.Position, Mathf.DegToRad(def.YawDeg), Mathf.DegToRad(def.PitchDeg));
                Log.Info("flight", $"zep: '{def.Node}' placed but held: net '{def.Net}' not in neindex");
                continue;
            }
            // The original walks a zeppelin's net by its own step (FUN_004bf9d0), which reads halt
            // flags and holds a wider arrival floor than the aeroplanes' FUN_0041d1f0.
            var follower = new AiNetFollower(net, Rng.NewSystemRandom(Rng.Ai), ArrivalFloorM,
                trailerTarget?.Invoke(net), observesStopPoints: true);
            var motion = new ZeppelinMotion(def, follower);
            if ((seatOf?.Invoke(def) ?? seatOverride) is { } seat)
            {
                motion.ResumeAt(seat, Mathf.DegToRad(def.YawDeg), Mathf.DegToRad(def.PitchDeg));
            }
            var zep = new LiveZeppelin(def, motion, host, teamOf?.Invoke(def) ?? teamOverride);
            // A start anim's SI script already owns the hull's pose at bootstrap: the follower
            // parks and the record seat is where the script ends, not where the hull starts.
            if (Driven(host))
                Park(zep);
            else
                Place(host, motion.Position, motion.YawRad, motion.PitchRad);
            _live.Add(zep);
            // ⚠ The motion's position, not the record's: --zep= re-seats the law, so the authored
            // seat and where the hull actually stands are different points on that path.
            Log.Info("flight", $"zep: '{def.Node}' placed at ({motion.Position.X:0},{motion.Position.Y:0},{motion.Position.Z:0}) on net '{net.Name}' ({net.Nodes.Count} nodes), max_speed {def.MaxSpeed:0.#} m/s, engines {motion.TotalEngines}, team {AuthoredTeam(def)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unauthored"}{(def.Deactivated ? ", deactivated, out of the world until woken" : "")}");
        }
    }

    /// <summary>Raised once when a zeppelin's survivor count crosses the threshold, the
    /// generator runtime disables the dead host's generator off this (decoded rule).</summary>
    public event Action<string>? ZeppelinKilled;

    /// <summary>Raised once when a zeppelin's last live engine dies, Instant Action's own win
    /// signal on <c>zeppelin_run</c>, matching the original's empty-engine-vector test
    /// (<c>FUN_0045b9d0</c>; addresses in docs/formats/instant-action.md's "two winning paths").
    /// ⚠ A record authoring no engines fires this on the first step, matching the original;
    /// unobservable in this install (all 58 records author 12 or 14).</summary>
    public event Action<string>? ZeppelinEnginesDisabled;

    /// <summary>Raised once per gas bag or record-authored cannon destroyed by damage. It carries the
    /// hull's placement index and the gas bag the part counts toward, a cannon's bound bag. Then
    /// whether it was a cannon, and the killing hit's shooter id, -1 for none. Zeppelin vs Zeppelin
    /// scores off this.</summary>
    public event Action<int, string, bool, int>? PartDestroyed;

    /// <summary>The motion of every placed hull and of each crane's arm on one, as the physics server has
    /// it. A hull with no net is among them, since an animation may fly it.</summary>
    public IReadOnlyList<MovingHull> Hulls => _hulls;

    /// <summary>Zeppelins placed on a resolved net (a dormant <c>deactivated</c> one counts, it
    /// is placed and flies once a script layer wakes it).</summary>
    public int LiveCount => _live.Count;

    /// <summary>Whether a round damages no part of a hull on its own team (zeppelin-travel decision 26, living-sky B11). A career's gang
    /// is refused on its own hull and a client's, an assault's target only by its own side. False blocks nothing.</summary>
    public bool OwnTeamRefused { get; set; }

    /// <summary>The height of the ground, water or a building under a world point. A sinking hull of our own
    /// (<see cref="ZeppelinDef.SinkKeel"/>) comes to rest on it. Null in a build that gives none.</summary>
    public Func<Vector3, float>? GroundUnder { get; set; }

    /// <summary>Whether <see cref="GroundUnder"/>'s surface at a world point is water, which picks the grounding hull's
    /// sound. Null answers land.</summary>
    public Func<Vector3, bool>? WaterUnder { get; set; }

    /// <summary>The record's authored team as an engine team id, or null on the 42 of 58 records
    /// authoring none. The parser's three names mint ids in the one shared team space,
    /// <c>ally</c> 1, <c>neutral</c> 0, <c>enemy</c> the first enemy index, 2, and a bare integer
    /// is the runtime id verbatim (docs/org/targeting.md "Zeppelins carry a record override").
    /// ⚠ Never substitute a value for an unauthored record: its parts fall through to
    /// <see cref="AimAssist.NeutralTeam"/>, the original's own rule.</summary>
    public static int? AuthoredTeam(ZeppelinDef def) =>
        def.TeamId ?? (def.Team?.ToLowerInvariant() switch
        {
            "enemy" => TurretDef.DefaultTeamId,
            "ally" => AimAssist.PlayerTeam,
            "neutral" => AimAssist.NeutralTeam,
            _ => (int?)null,
        });

    /// <summary>Reads where this step's rays meet each hull. Call it at the step's start.</summary>
    public void NoteHulls()
    {
        foreach (var hull in _hulls)
            hull.Note();
    }

    /// <summary>Appends every placed zeppelin's host node, the drawn hull the cloud band's
    /// per-object zone gate (<see cref="Objectives.ObjectZoneGate"/>) reads an altitude span off.</summary>
    public void CollectHosts(List<Node3D> into)
    {
        foreach (var live in _live)
            into.Add(live.Host);
    }

    /// <summary>Completes the record-team fan onto the guns standing on each airship, which is the
    /// rest of what <c>FUN_004bee80</c> writes. Call once the emplacements exist. A record authoring
    /// no team leaves its guns on their own <c>TURRET</c> default, since substituting one there is
    /// the same invention <see cref="AuthoredTeam"/> refuses. Returns how many gunners moved. Every
    /// airship's guns also take the round preference its build walk sets (<c>FUN_004bf050</c>).</summary>
    public int FanTeamsOntoTurrets(TurretEmplacementRuntime turrets)
    {
        // Adopted here because the caller holds them, not so a later team write can work: that one
        // finds them for itself, and neither fan depends on the other having run.
        _turrets = turrets;
        int moved = 0;
        foreach (var zep in _live)
        {
            // Every airship's guns, team or none: the record parse makes this walk unconditionally.
            turrets.PreferOrdnanceUnder(zep.Host);
            if (zep.Team is not { } team)
            {
                continue;
            }
            int changed = turrets.SetTeamUnder(zep.Host, team);
            moved += changed;
            Log.Info("flight", $"zep: '{zep.Def.Node}' team {team} onto {changed} turret(s)");
        }

        MarkArmor(turrets);
        return moved;
    }

    /// <summary>The live motions by node name; damage writes
    /// <see cref="ZeppelinMotion.AliveEngines"/>).</summary>
    public ZeppelinMotion? MotionFor(string node) => Find(node)?.Motion;

    /// <summary>Whether this zeppelin's kill has fired (false for an unknown node).</summary>
    public bool IsDead(string node) => Find(node)?.Dead ?? false;

    /// <summary>How many rounds the hull <paramref name="node"/>'s gas bag armor has stopped so far.</summary>
    public int ArmorBlocked(string node) => Find(node)?.ArmorBlocked ?? 0;

    /// <summary>Whether this zeppelin's last engine has died, <see cref="ZeppelinEnginesDisabled"/> (false for an unknown node).</summary>
    public bool EnginesDead(string node) => Find(node)?.EnginesDisabled ?? false;

    /// <summary>How many of this zeppelin's record engines carry a damage pool and so can die, dormant or not; null for an unknown node.</summary>
    public int? PooledEngines(string node) => Find(node)?.EngineZones.Values.Count(inst => inst != null);

    /// <summary>Whether every record-authored cannon of this zeppelin is destroyed; false for an unknown
    /// node or one with no cannon pooled.</summary>
    public bool CannonsDown(string node) =>
        Find(node) is { CannonZones.Count: > 0 } zep && zep.CannonZones.TrueForAll(c => c.Instance.Status == DestructibleRegistry.State.Destroyed);

    /// <summary>The node of the zeppelin placed at <paramref name="index"/>, or null.</summary>
    public string? NodeAt(int index) => index >= 0 && index < _live.Count ? _live[index].Def.Node : null;

    /// <summary>Where the hull placed at <paramref name="index"/> stands now, or null.</summary>
    public Vector3? HullPositionAt(int index) =>
        index >= 0 && index < _live.Count && GodotObject.IsInstanceValid(_live[index].Host)
            ? _live[index].Host.GlobalPosition : null;

    /// <summary>Metres the hull placed at <paramref name="index"/> stands raised by (<see cref="Raise"/>), 0 for none or an unknown index.</summary>
    public float LiftAt(int index) => index >= 0 && index < _live.Count ? _live[index].Motion.Lift : 0f;

    /// <summary>Instant Action's builder holds a zeppelin it has switched off (F12): the record
    /// stays placed, but motion/broadside/damage poll stop here. CSVM's stand-in for the
    /// original's object-graph teardown, which has no equivalent here, see this module's entry
    /// in docs/architecture.md. Switching the node off is the caller's own act.
    /// Returns whether the name is a zeppelin of this mission; one-way, like the original.</summary>
    public bool Hold(string node)
    {
        if (Find(node) is not { } zep)
        {
            return false;
        }
        zep.Held = true;
        return true;
    }

    /// <summary>A career prize strikes its colours: it slows to <paramref name="drift"/> m/s along its net, its broadside
    /// disengaged and the guns on it switched off. Every round and ram on its parts is refused, so no
    /// gas bag can burst a captured hull. One-way; false for an unknown node.</summary>
    public bool Surrender(string node, float drift)
    {
        if (Find(node) is not { } zep)
        {
            return false;
        }

        zep.Motion.Drift = drift;
        zep.Surrendered = true;
        zep.Shielded = true;
        SetCannonsEngaged(node, false, "the surrender");
        int silenced = Turrets()?.SetActivatedUnder(zep.Host, false) ?? 0;
        Log.Info("flight", $"zep: '{zep.Def.Node}' surrenders, slowing to {drift:0.#} m/s, {silenced} turret(s) switched off, every hit on it refused");
        return true;
    }

    /// <summary>A boarded prize is fair game again: its parts take rounds and rams as before its surrender.
    /// Its cargo is already taken, so a burst gas bag costs the raid nothing.</summary>
    public void Unshield(string node)
    {
        if (Find(node) is { Shielded: true } zep)
        {
            zep.Shielded = false;
            Log.Info("flight", $"zep: '{zep.Def.Node}' is boarded, hits on it count again");
        }
    }

    /// <summary>Whether this zeppelin has struck its colours (<see cref="Surrender"/>); false for an unknown node.</summary>
    public bool IsSurrendered(string node) => Find(node)?.Surrendered ?? false;

    /// <summary>Whether this zeppelin is still out of the world on its record's own
    /// <c>deactivated</c> (false for an unknown node).</summary>
    public bool IsDormant(string node) => Find(node)?.Dormant ?? false;

    /// <summary>Whether this zeppelin's record is <c>deactivated</c>, so it was placed out of the
    /// world (false for an unknown node).</summary>
    public bool IsDeactivated(string node) => Find(node)?.Def.Deactivated ?? false;

    /// <summary>`WAKEUP_ENEMIES` on a zeppelin: the mission script puts a <c>deactivated</c> record
    /// into play, its motion runs, its parts become targets and damageable, and the hull comes
    /// back to full opacity, which is where a mission's own reveal animation then fades it in from.
    /// Returns whether the name is a dormant zeppelin of this mission; already-woken and unknown
    /// names both answer false, so the caller can report an unconsumed directive.</summary>
    public bool Wake(string node)
    {
        if (Find(node) is not { Dormant: true } zep)
        {
            return false;
        }
        zep.Dormant = false;
        SetDormancy(zep, false);
        Log.Info("flight", $"zep: '{zep.Def.Node}' woken by the mission script, motion, damage and targeting live");
        return true;
    }

    /// <summary>What <c>COMPLETED_STOPPOINT</c> does: arms or disarms one stop point of the net
    /// <paramref name="netName"/> names, for every zeppelin flying it. Returns how many followers
    /// carried the id. The original writes the flag on the shared net record rather than per
    /// vehicle, but no shipped mission puts two zeppelins on one net, so the two readings are
    /// indistinguishable in this install.</summary>
    public int SetStopPoint(string netName, int stopPointId, bool halts)
    {
        int hit = 0;
        foreach (var zep in _live)
        {
            var follower = zep.Motion.Follower;
            if (!follower.Net.Name.Equals(netName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            int node = follower.SetStopPoint(stopPointId, halts);
            if (node < 0)
            {
                Log.Info("flight", $"zep: stop point {stopPointId} of '{netName}' addresses no node, '{zep.Def.Node}' unchanged");
                continue;
            }
            hit++;
            Log.Info("flight", $"zep: '{zep.Def.Node}' stop point {stopPointId} of '{netName}' {(halts ? "armed" : "released")} at node {node}");
        }
        return hit;
    }

    /// <summary>The zeppelin arm of <c>SET_AI_NET</c> (<c>FUN_004bd7a0</c>): a fresh follower on the
    /// named net, seated from where the hull stands. A reassignment therefore captures the new
    /// route instead of restarting it at node 0. The nose picks the first edge (<c>FUN_004c0b50</c>).
    /// Returns whether the airship moved. A net this chapter does not carry leaves it on its route.
    /// That reads as no move, as does a name that is no zeppelin of this mission.</summary>
    public bool SetNet(string node, string netName)
    {
        if (Find(node) is not { } zep)
        {
            return false;
        }

        if (AiNets.ByName(_chapterNets, netName) is not { } net)
        {
            Log.Warn("flight", $"zep: '{zep.Def.Node}' SET_AI_NET '{netName}' is not a net this chapter carries, so it keeps '{zep.Motion.Follower.Net.Name}'");
            return false;
        }

        // The hull's live pose, not the record's seat and not the motion's own field: while a
        // scripted motion owns the transform the hull is wherever that script has put it.
        var from = zep.Host.GlobalPosition;
        var follower = new AiNetFollower(net, Rng.NewSystemRandom(Rng.Ai), ArrivalFloorM,
            _trailerTarget?.Invoke(net), observesStopPoints: true);
        follower.Update(from - (Vector3.Up * zep.Motion.Lift), -zep.Host.GlobalBasis.Z);
        zep.Motion.Follower = follower;
        Log.Info("flight", $"zep: '{zep.Def.Node}' onto net '{net.Name}#{net.Id}' by the mission script, seated at node {follower.LegStartIndex} of {net.Nodes.Count} toward {follower.CurrentIndex} from ({from.X:0},{from.Y:0},{from.Z:0})");
        return true;
    }

    /// <summary>Lifts the hull <paramref name="node"/> by <paramref name="rise"/> metres before its first step, and every net it
    /// flies with it (<see cref="ZeppelinMotion.Lift"/>), a later <see cref="SetNet"/>'s too. It draws no random number.</summary>
    public void Raise(string node, float rise)
    {
        if (rise <= 0f || Find(node) is not { } zep)
        {
            return;
        }

        zep.Motion.Lift += rise;
        zep.Motion.ResumeAt(zep.Motion.Position + (Vector3.Up * rise), zep.Motion.YawRad, zep.Motion.PitchRad);
        // A guest's replica holds its placed pose until the host's first sample, so it starts from the raised one.
        if (zep.Replica is { Accepted: 0 })
        {
            zep.Replica = new ZeppelinReplica(zep.Motion.Position, zep.Motion.YawRad, zep.Motion.PitchRad);
        }

        Place(zep.Host, zep.Motion.Position, zep.Motion.YawRad, zep.Motion.PitchRad);
    }

    /// <summary>The zeppelin arm of <c>SET_AI_TEAM</c> (<c>FUN_00469e20</c> into the record fan
    /// <c>FUN_004bee80</c>): the script's raw integer replaces the record's own team and reaches
    /// every part the record fan reaches, the gasbag, engine and cannon pools and every emplacement
    /// standing on the hull. ⚠ Fan all of it or none: a write that stopped at the pools would leave
    /// the guns shooting for the side the airship has just left. Returns whether the name is a
    /// zeppelin of this mission.</summary>
    public bool SetTeam(string node, int team)
    {
        if (Find(node) is not { } zep)
        {
            return false;
        }

        zep.Team = team;
        int pools = 0;
        foreach (var inst in ZonePools(zep))
        {
            inst.Team = team;
            pools++;
        }

        int guns = Turrets()?.SetTeamUnder(zep.Host, team) ?? 0;
        Log.Info("flight", $"zep: '{zep.Def.Node}' team {team} by the mission script, onto {pools} damage pool(s) and {guns} gun(s)");
        return true;
    }

    /// <summary>Wakes every emplacement standing on the hull <paramref name="node"/>, the subtree
    /// walk <see cref="TurretEmplacementRuntime.SetActivatedUnder"/>, logged with
    /// <paramref name="by"/>. Under <see cref="NamesHullRounds"/> their rounds carry the hull's
    /// <see cref="Flight.Modes.ZeppelinVersus.TurretShooter"/> id. Returns how many woke.</summary>
    public int WakeTurrets(string node, string by)
    {
        if (Find(node) is not { } zep || Turrets() is not { } turrets)
        {
            return 0;
        }

        if (NamesHullRounds)
        {
            turrets.NameRoundsUnder(zep.Host, Flight.Modes.ZeppelinVersus.TurretShooter(_live.IndexOf(zep)));
        }

        int woken = turrets.SetActivatedUnder(zep.Host, true);
        Log.Info("flight", $"zep: '{zep.Def.Node}' {woken} turret(s) woken by {by}");
        return woken;
    }

    /// <summary>Divides the refire window of every gun standing on the hull <paramref name="node"/> by <paramref name="rate"/> and
    /// multiplies its scatter by <paramref name="scatter"/>, its crew's doing. Returns how many it touched.</summary>
    public int CrewTurrets(string node, float rate, float scatter) =>
        Find(node) is { } zep ? Turrets()?.CrewUnder(zep.Host, rate, scatter) ?? 0 : 0;

    /// <summary>Hands every hull's path to the host: from here each is a <see cref="ZeppelinReplica"/>
    /// started where it stands, and its follower and steer law no longer run. A zeppelin is named
    /// by its index in placement order, which both ends build from the same records. Idempotent.
    /// </summary>
    public void Replicate()
    {
        foreach (var zep in _live)
        {
            zep.Replica ??= new ZeppelinReplica(zep.Motion.Position, zep.Motion.YawRad, zep.Motion.PitchRad);
        }
    }

    /// <summary>The replica of the zeppelin at <paramref name="index"/>, or null on an end that
    /// flies its own paths.</summary>
    public ZeppelinReplica? ReplicaAt(int index) =>
        index >= 0 && index < _live.Count ? _live[index].Replica : null;

    /// <summary>A host sample for the zeppelin at <paramref name="index"/>. False for an index this
    /// end did not place, an end that is not replicating, or a stale sample.</summary>
    public bool TakePath(int index, ushort sequence, Vector3 position, float speed, float yawRad, float pitchRad) =>
        ReplicaAt(index) is { } replica && replica.Receive(sequence, position, speed, yawRad, pitchRad);

    /// <summary>What the host sends for the zeppelin at <paramref name="index"/>: where its hull
    /// stands, its heading and pitch, and its speed. False for a hull out of the world, switched off
    /// or dead. A scripted hull reports its script's pose at speed zero. ⚠ Keep sending a surrendered hull: a guest
    /// dead-reckons the last speed it was sent, so silence would fly its copy on.</summary>
    public bool TryReadPath(int index, out Vector3 position, out float speed, out float yawRad, out float pitchRad)
    {
        position = default;
        speed = yawRad = pitchRad = 0f;
        if (index < 0 || index >= _live.Count || _live[index] is { Dormant: true } or { Held: true } or { Dead: true }
            || !GodotObject.IsInstanceValid(_live[index].Host))
        {
            return false;
        }

        var zep = _live[index];
        if (zep.Scripted)
        {
            var euler = zep.Host.GlobalTransform.Basis.Orthonormalized().GetEuler();
            position = zep.Host.GlobalPosition;
            (yawRad, pitchRad) = (euler.Y, euler.X);
            return true;
        }

        position = zep.Motion.Position;
        speed = zep.Motion.Speed;
        (yawRad, pitchRad) = (zep.Motion.YawRad, zep.Motion.PitchRad);
        return true;
    }

    /// <summary>Current surviving healthy-entry count, or -1 for an unknown/unwired node.</summary>
    public int SurvivorsOf(string node) =>
        Find(node) is { Damage: { } damage } zep ? damage.Survivors(zep.ZoneAlive) : -1;

    /// <summary>Multiplies the hp of every undamaged gas bag pool of <paramref name="node"/> by
    /// <paramref name="factor"/>, a career base defence's gas cells. Returns how many pools it reached.</summary>
    public int ScaleGasbags(string node, float factor)
    {
        int scaled = 0;
        foreach (var inst in Find(node)?.GasbagInstances ?? new HashSet<DestructibleRegistry.Instance>())
        {
            inst.Reseed(inst.MaxHealth * factor);
            scaled++;
        }

        return scaled;
    }

    /// <summary>Arms self-sealing on the gas bags of <paramref name="node"/>, a career base defence's
    /// gas cells at level 3: see <see cref="ZeppelinDamage.Sealed"/>. False for an unknown node.</summary>
    public bool SealGasbags(string node, float ratePerSecond, float delaySeconds)
    {
        if (Find(node) is not { } zep)
        {
            return false;
        }

        (zep.SealRate, zep.SealDelay) = (ratePerSecond, delaySeconds);
        return true;
    }

    /// <summary>The self-sealing rate armed on <paramref name="node"/>'s gas bags in hp a second, 0
    /// for none or an unknown node.</summary>
    public float SealRateOf(string node) => Find(node)?.SealRate ?? 0f;

    /// <summary>Appends every live zeppelin's damage zones (gasbags, engines, cannons) to
    /// <paramref name="into"/>, one candidate per part, each carrying its own centre's velocity
    /// rather than zero. A plain list and NOT <see cref="AimCandidateSet"/>'s <c>Structures</c>:
    /// this is the only channel by which a structure becomes selectable. The pool takes it only
    /// while the pilot's selected ordnance carries <c>LOCK_ON</c>, which is what that divergence
    /// buys (<c>Flight.Weapons.TargetPool.Rebuild</c>).</summary>
    public void CollectTargetParts(List<AimCandidate> into, int team = AimAssist.WorldTeam)
    {
        foreach (var zep in _live)
        {
            if (zep.Dormant || zep.Shielded)
            {
                continue;   // not in the world yet, or a prize no round can hurt
            }
            int zepTeam = zep.Team ?? team;
            foreach (var inst in zep.GasbagZones.Values)
            {
                AddPart(into, inst, zepTeam);
            }

            foreach (var inst in zep.EngineZones.Values)
            {
                AddPart(into, inst, zepTeam);
            }

            foreach (var cannon in zep.CannonZones)
            {
                AddPart(into, cannon.Instance, zepTeam);
            }
        }
    }

    /// <summary>Appends what a Zeppelin vs Zeppelin bot attacks on the hull placed at
    /// <paramref name="index"/>. That is its pooled gas bags, broadside cannons and engines, and the
    /// turrets under it. A cannon stands only while it is out of the hull. Nothing for a dormant
    /// hull.</summary>
    public void CollectHullParts(int index, List<HullPart> into)
    {
        if (index < 0 || index >= _live.Count || _live[index] is not { Dormant: false } zep)
        {
            return;
        }

        foreach (var inst in zep.GasbagInstances)
        {
            Add(inst, HullPartKind.Gasbag, true);
        }

        foreach (var cannon in zep.CannonZones)
        {
            Add(cannon.Instance, HullPartKind.Cannon, CannonOut(zep, cannon.Record.Cannon));
        }

        foreach (var inst in zep.EngineZones.Values)
        {
            if (inst != null)
            {
                Add(inst, HullPartKind.Engine, true);
            }
        }

        foreach (var turret in Turrets()?.Emplacements ?? Array.Empty<TurretController>())
        {
            if (turret.Site is { } site && GodotObject.IsInstanceValid(site) && (site == zep.Host || zep.Host.IsAncestorOf(site)))
            {
                into.Add(new HullPart(turret, HullPartKind.Turret, turret.Alive ? turret.Centre : default, turret.Alive));
            }
        }

        void Add(DestructibleRegistry.Instance inst, HullPartKind kind, bool active)
        {
            bool stands = active && ZoneIsAlive(inst);
            into.Add(new HullPart(inst, kind, stands ? inst.Centre : default, stands));
        }
    }

    /// <summary>Builds every zeppelin's damage zones over the world's destructible registry
    /// (the class summary's seeding rules) and starts the per-step damage poll. Idempotent.</summary>
    public void WireDamage(AnimRuntime runtime)
    {
        if (_runtime != null)
        {
            return;
        }
        _runtime = runtime;
        _transformDriven ??= runtime.Motions.DrivesTransform;
        // The gasbag exemption on the collision path, on the shared sink so every rig inherits it.
        runtime.CollideDamageGate = GateCollisionDamage;
        foreach (var zep in _live)
        {
            if (!zep.Scripted && Driven(zep.Host))
                Park(zep);
            WireZones(zep, runtime);
            if (zep.Dormant)
            {
                SetDormancy(zep, true);
            }
        }
    }

    /// <summary>The gasbag routing gate (<c>ProjectilePool.WorldDamageGate</c>): a weapon below the
    /// hull's armor grade (<see cref="ZeppelinDamage.MayDamageGasbag"/>) cannot damage a GASBAG zone. Under <see cref="OwnTeamRefused"/> a round
    /// damages no part of a hull on its own team, and no round damages a surrendered hull. The impact
    /// effect and sound still play, only the damage is refused. A player's round that passes turns a hull <see cref="TurnOnFire"/> names.</summary>
    public bool GateWeaponDamage(Node? struck, WeaponDef weapon, int team)
    {
        bool passes = Passes();
        if (passes && team == AimAssist.PlayerTeam && _turnOnFire.Count > 0 && _runtime?.Destructibles.Resolve(struck) is { } hit
            && _live.Find(z => _turnOnFire.ContainsKey(z.Def.Node) && OnHull(z, hit)) is { } struckHull
            && _turnOnFire.Remove(struckHull.Def.Node, out int turned))
        {
            SetTeam(struckHull.Def.Node, turned);
            WakeTurrets(struckHull.Def.Node, "a player's fire");
            SetCannonsEngaged(struckHull.Def.Node, true, "a player's fire");
        }

        return passes;

        bool Passes()
        {
            // A neutral round owns no side, so no hull is its own.
            bool friendly = OwnTeamRefused && team != AimAssist.NeutralTeam;
            if (_runtime == null || (!friendly && _live.TrueForAll(z => ZeppelinDamage.MayDamageGasbag(weapon, z.Def.ArmorGrade)) && !_live.Exists(z => z.Shielded)))
            {
                return true;
            }
            if (_runtime.Destructibles.Resolve(struck) is not { } inst)
            {
                return true;
            }
            foreach (var zep in _live)
            {
                if ((zep.Shielded || (friendly && zep.Team == team)) && OnHull(zep, inst))
                {
                    if (_gateLogged < 8)
                    {
                        _gateLogged++;
                        Log.Info("flight", $"zep: '{zep.Def.Node}' hit by team {team}'s {weapon.Id} blocked, {(zep.Shielded ? "it has surrendered" : "its own side")}");
                    }
                    return false;
                }

                if (!ZeppelinDamage.MayDamageGasbag(weapon, zep.Def.ArmorGrade) && zep.GasbagInstances.Contains(inst))
                {
                    zep.ArmorBlocked++;
                    if (_gateLogged < 8)
                    {
                        _gateLogged++;
                        Log.Info("flight", $"zep: gasbag hit by {weapon.Id} ({weapon.Name}) blocked, tier {ZeppelinDamage.PenetrationTier(weapon)} under armor grade {zep.Def.ArmorGrade}");
                    }
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>Whether a round struck the very hull whose turret fired it, by the shooter id <see cref="NamesHullRounds"/> gives
    /// it. Such a round spends nothing. A remake-only rule: the original leaves these turrets asleep in Zeppelin vs Zeppelin, so
    /// no hull hurts itself there. In the campaign and in Instant Action one does, as in the original. A career's hull is spared by
    /// <see cref="OwnTeamRefused"/>.</summary>
    public bool IsOwnTurretRound(Node? struck, int shooter)
    {
        int hull = NamesHullRounds ? Flight.Modes.ZeppelinVersus.TurretHullOfShooter(shooter) : -1;
        return hull >= 0 && hull < _live.Count && _runtime?.Destructibles.Resolve(struck) is { } inst && OnHull(_live[hull], inst);
    }

    /// <summary>The hull part that a round past <see cref="GateWeaponDamage"/> costs something, asked before the damage is
    /// spent. Null for a node of no hull, a part with no pool, and a pool dead or out of the world. Null too for a
    /// turret's round on its own hull (<see cref="IsOwnTurretRound"/>).</summary>
    public DestructibleRegistry.Instance? PoolStruck(Node? struck, int shooter)
    {
        if (_runtime?.Destructibles.Resolve(struck) is not { TakesDamage: true } inst || IsOwnTurretRound(struck, shooter))
        {
            return null;
        }

        foreach (var zep in _live)
        {
            if (OnHull(zep, inst))
            {
                return inst;
            }
        }

        return null;
    }

    /// <summary>Whether a node is a hull or stands on one, with a pool or without.</summary>
    public bool IsHullPart(Node struck)
    {
        foreach (var zep in _live)
        {
            if (zep.Host == struck || zep.Host.IsAncestorOf(struck))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a pool is a hull's gas bag, whose skin is canvas.</summary>
    public bool IsGasbag(DestructibleRegistry.Instance pool)
    {
        foreach (var zep in _live)
        {
            if (zep.GasbagInstances.Contains(pool))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Moves the neutral hull <paramref name="node"/>, its pools and its guns to <paramref name="team"/> at the
    /// first damage a player's round deals it. That wakes its guns and engages its broadside.</summary>
    public void TurnOnFire(string node, int team) => _turnOnFire[node] = team;

    /// <summary>The same gate for a COLLISION (<c>AnimRuntime.CollideDamageGate</c>): a ram cannot
    /// damage a gasbag, and every other zeppelin part passes.
    /// ⚠ A ram carries no <see cref="WeaponDef"/>, so it cannot reuse
    /// <see cref="GateWeaponDamage"/>. The original needs no second entry point: it delivers a ram
    /// as a <c>wep_24</c> weapon hit, which lacks <c>DAMAGES_ZEPPELIN</c>.</summary>
    public bool GateCollisionDamage(DestructibleRegistry.Instance inst)
    {
        foreach (var zep in _live)
        {
            if (zep.Shielded && OnHull(zep, inst))
            {
                return false;
            }

            if (zep.GasbagInstances.Contains(inst))
            {
                if (_gateLogged < 8)
                {
                    _gateLogged++;
                    Log.Info("flight", $"zep: gasbag RAM blocked, a collision carries no DAMAGES_ZEPPELIN");
                }
                return false;
            }
        }
        return true;
    }

    /// <summary>One step of every active motion, written onto the world nodes, then the damage
    /// poll.</summary>
    public void SimStep(float dt)
    {
        _sinceLog += dt;
        bool log = _sinceLog >= 10f;
        if (log)
        {
            _sinceLog = 0f;
        }
        foreach (var zep in _live)
        {
            foreach (var bag in zep.GasbagInstances)
                ZeppelinRigger.Sag(bag, zep.Sags);
            if (zep.Dormant || zep.Held)
            {
                // Placed, not stepped: either waiting on the mission script's WAKEUP_ENEMIES (the
                // record's own `deactivated`, see Wake) or switched off by Instant Action's own
                // builder (F12, see Hold).
                StillParts(zep);
                continue;
            }
            if (!zep.Dead && Driven(zep.Host))
            {
                // One writer per transform channel: while an ObjectMotion (an SI script above
                // all) drives the hull, the follower neither steps nor writes.
                if (!zep.Scripted)
                    Park(zep);
                if (log)
                {
                    var p = zep.Host.GlobalPosition;
                    Log.Info("flight", $"zep: '{zep.Def.Node}' at ({p.X:0},{p.Y:0},{p.Z:0}) under a scripted motion, follower parked");
                }
            }
            else if (!zep.Dead)
            {
                if (zep.Scripted)
                    Resume(zep);
                int before = zep.Motion.Follower.CurrentIndex;
                if (zep.Replica is { } replica)
                {
                    // A guest's hull goes where the host's samples take it, never where its own
                    // follower would. The two ends cannot then part on a branch pick.
                    replica.Step(dt);
                    zep.Motion.Follow(replica.Position, replica.YawRad, replica.PitchRad, replica.Speed);
                }
                else
                {
                    zep.Motion.Step(dt);
                }

                Place(zep.Host, zep.Motion.Position, zep.Motion.YawRad, zep.Motion.PitchRad);
                if (zep.Motion.Follower.CurrentIndex != before && before >= 0)
                {
                    Log.Info("flight", $"zep: '{zep.Def.Node}' captured node {before}, next {zep.Motion.Follower.CurrentIndex} of '{zep.Motion.Follower.Net.Name}'");
                }
                if (log)
                {
                    var p = zep.Motion.Position;
                    Log.Info("flight", $"zep: '{zep.Def.Node}' at ({p.X:0},{p.Y:0},{p.Z:0}) speed {zep.Motion.Speed:0.#}/{zep.Motion.EffectiveMaxSpeed:0.#} m/s pitch {Mathf.RadToDeg(zep.Motion.PitchRad):0.#}° toward node {zep.Motion.Follower.CurrentIndex}{(zep.Motion.Follower.Holding ? ", holding on its stop point" : "")}");
                }
            }
            if (zep.Dead && zep.Def.SinkKeel != null)
            {
                StepDebris(zep, dt);
            }

            if (zep.Dead && zep.Def.SinkKeel is { } keel && !zep.Rested && (GroundUnder != null || zep.SinkTime < SinkSeconds))
            {
                // A killed hull of our own loses its lift: it noses down, slows and sinks faster each second.
                zep.SinkTime += dt;
                float speed = zep.Motion.Speed * MathF.Max(0f, 1f - (0.2f * dt));
                float pitch = Mathf.MoveToward(zep.Motion.PitchRad, SinkPitchRad, 0.02f * dt);
                var bow = new Vector3(-Mathf.Sin(zep.Motion.YawRad), 0f, -Mathf.Cos(zep.Motion.YawRad));
                var at = zep.Motion.Position + (((bow * speed) + (Vector3.Down * MathF.Min(SinkSpeed, SinkAccel * zep.SinkTime))) * dt);
                if (GroundUnder is { } ground)
                {
                    // The ground under the keel at the stern, the middle and the bow.
                    float stern = ground(at - (bow * SinkReach)), middle = ground(at), nose = ground(at + (bow * SinkReach));
                    if (!zep.Grounded)
                    {
                        float sunk = MathF.Max(middle - at.Y, MathF.Max(stern - (at.Y - (MathF.Sin(pitch) * SinkReach)), nose - (at.Y + (MathF.Sin(pitch) * SinkReach)))) + keel;
                        zep.Grounded = sunk >= 0f;
                        at.Y += MathF.Max(0f, sunk);
                        if (zep.Grounded && _runtime?.Sounds is { } sounds)
                        {
                            bool sea = WaterUnder?.Invoke(at) == true;
                            if (sea || sounds.AddShipped(CrashSound, CrashFile, FallSound))
                            {
                                sounds.PlayOneShot(sea ? SplashSound : CrashSound, at, Random.Shared, host: zep.Host);
                            }
                        }
                    }
                    else
                    {
                        // Its first end down, the wreck skids to a stop and settles until both ends lie on the slope.
                        // A rise between them holds its middle up instead.
                        float slope = MathF.Atan2(nose - stern, 2f * SinkReach);

                        // It heels onto a slope across its beam too, probed either side of its keel.
                        var beam = new Vector3(bow.Z, 0f, -bow.X) * SinkBeam;
                        float heel = MathF.Atan2(ground(at + beam) - ground(at - beam), 2f * SinkBeam);
                        zep.Roll = Mathf.MoveToward(zep.Roll, heel, SettleTurn * dt);
                        float lies = MathF.Max((nose + stern) * 0.5f, middle) + keel;
                        speed = Mathf.MoveToward(zep.Motion.Speed, 0f, SettleBrake * dt);
                        pitch = Mathf.MoveToward(zep.Motion.PitchRad, slope, SettleTurn * dt);
                        at = zep.Motion.Position + (bow * speed * dt);
                        at.Y = Mathf.MoveToward(zep.Motion.Position.Y, lies, SettleSpeed * dt);
                        if (speed == 0f && Mathf.IsEqualApprox(pitch, slope) && Mathf.IsEqualApprox(at.Y, lies) && Mathf.IsEqualApprox(zep.Roll, heel))
                        {
                            zep.Rested = true;
                            Log.Info("flight", $"zep: '{zep.Def.Node}' lies at ({at.X:0},{at.Y:0},{at.Z:0}), pitch {Mathf.RadToDeg(pitch):0.0}, after {zep.SinkTime:0.0} s");
                        }
                    }
                }
                else if (zep.SinkTime >= SinkSeconds)
                {
                    // No world to rest on (a build with no ground probe): the wreck is switched off.
                    AnimRuntime.SetSubtreeActive(zep.Host, false);
                }

                if (zep.Fall != null && (zep.Grounded || zep.SinkTime >= SinkSeconds))
                {
                    _runtime?.Sounds?.SetActive(zep.Fall, false);
                    zep.Fall = null;
                }

                zep.Motion.Follow(at, zep.Motion.YawRad, pitch, speed);
                Place(zep.Host, at, zep.Motion.YawRad, pitch);
                if (zep.Roll != 0f)
                {
                    // Only a wreck rolls: a flying zeppelin never banks.
                    zep.Host.GlobalTransform = new Transform3D(zep.Host.GlobalBasis * new Basis(Vector3.Back, zep.Roll), at);
                    RenderPoses.Record(zep.Host);
                }
            }

            StepPartVelocities(zep, dt);
            if (zep.Shielded)
            {
                // A surrendered prize only flies: polled here, a section already doomed could burst it before it is boarded.
                continue;
            }

            if (!zep.Dead && zep.SealRate > 0f)
            {
                StepSeals(zep, dt);
            }

            PollDamage(zep);
            StepDoomed(zep, dt);
            if (!zep.Dead)
            {
                StepBroadside(zep, dt);   // F19: a dead zeppelin's cannons go quiet
            }
        }
    }

    // A drop in hp since the last step is a hit, and restarts the bag's quiet spell.
    private static void StepSeals(LiveZeppelin zep, float dt)
    {
        foreach (var inst in zep.GasbagInstances)
        {
            var (last, quiet) = zep.Seals.TryGetValue(inst, out var seen) ? seen : (inst.Health, 0f);
            quiet = inst.Health < last ? 0f : quiet + dt;
            float health = inst.Status == DestructibleRegistry.State.Destroyed ? inst.Health
                : ZeppelinDamage.Sealed(inst.Health, inst.MaxHealth, quiet, zep.SealDelay, zep.SealRate, dt);
            inst.Health = health;
            zep.Seals[inst] = (health, quiet);
        }
    }

    // The decoded per-frame refresh (FUN_004a2730): a part's velocity is its own centre's change
    // across the step. A part far out on a turning hull is then led along its own track. Zero
    // on the first step and past the 447 m/s cut, which a re-seated hull's jump trips.
    private static void StepPartVelocities(LiveZeppelin zep, float dt)
    {
        foreach (var inst in ZonePools(zep))
        {
            if (!GodotObject.IsInstanceValid(inst.DamageNode) || !inst.DamageNode.IsInsideTree())
            {
                continue;
            }

            var centre = inst.Centre;
            var vel = dt > 0f && zep.LastCentres.TryGetValue(inst, out var last)
                ? (centre - last) / dt
                : Vector3.Zero;
            inst.Velocity = vel.Length() <= TurretController.MaxPlatformSpeed ? vel : Vector3.Zero;
            zep.LastCentres[inst] = centre;
        }
    }

    // A hull that is not stepped stands still, and its next step starts the differencing afresh.
    private static void StillParts(LiveZeppelin zep)
    {
        if (zep.LastCentres.Count == 0)
        {
            return;
        }

        foreach (var inst in zep.LastCentres.Keys)
        {
            inst.Velocity = Vector3.Zero;
        }

        zep.LastCentres.Clear();
    }

    // ---- the F18 damage half (static helpers first, per ordering rules) ----

    // Yaw about Y (mission convention, 0 = −Z) then pitch about X; zeppelins never bank.
    private static void Place(Node3D host, Vector3 position, float yawRad, float pitchRad)
    {
        host.GlobalTransform = new Transform3D(
            Basis.FromEuler(new Vector3(pitchRad, yawRad, 0f)), position);
        RenderPoses.Record(host);
    }

    // The follower's park: from here until the motion ends, the hull's pose is the script's.
    private static void Park(LiveZeppelin zep)
    {
        zep.Scripted = true;
        var p = zep.Host.GlobalPosition;
        Log.Info("flight", $"zep: '{zep.Def.Node}' pose owned by a scripted motion from ({p.X:0},{p.Y:0},{p.Z:0}), net follower parked");
    }

    // The follower's first write after the script: the motion restarts from the hull's live pose
    // (the script's last frame) and re-seats on the nearest net node from there, engines as they
    // stand. ⚠ Never from the record's seat: the hull is wherever the script left it.
    private static void Resume(LiveZeppelin zep)
    {
        zep.Scripted = false;
        var xform = zep.Host.GlobalTransform;
        var euler = xform.Basis.Orthonormalized().GetEuler();
        var follower = zep.Motion.Follower;
        follower.Reseat();
        zep.Motion.ResumeAt(xform.Origin, euler.Y, euler.X);
        zep.Replica?.Reseat(xform.Origin, euler.Y, euler.X);
        Log.Info("flight", $"zep: '{zep.Def.Node}' scripted motion ended, follower resumes from ({xform.Origin.X:0},{xform.Origin.Y:0},{xform.Origin.Z:0}) yaw {Mathf.RadToDeg(euler.Y):0.#}° pitch {Mathf.RadToDeg(euler.X):0.#}°, re-seating on '{follower.Net.Name}'");
    }

    // The zone-pool seeding rule: an authored record hp re-seeds an existing def pool or
    // registers a fresh one on the record's destroy-anim def; no record hp falls back to the
    // def pool alone; neither yields null (the caller logs it).
    private static DestructibleRegistry.Instance? ZonePool(AnimRuntime runtime, Node3D host,
        string nodeName, float? recordHp, string? destroyAnim)
    {
        var existing = ExistingPool(runtime, host, nodeName);
        if (recordHp is not { } hp)
        {
            return existing;
        }
        if (existing != null)
        {
            existing.Reseed(hp);
            return existing;
        }
        var node = ZoneNode(runtime, host, nodeName);
        if (node == null)
        {
            return null;
        }
        // The record's destroy anim def doubles as the pool's def, so DamageAt's zero-HP death
        // plays exactly the authored destruction (gasbag1's pzep_gasbagtorpedo1). Prefer the
        // compiled form, the same preference the registry's Resolve applies.
        AnimDefinition? poolDef = null;
        if (destroyAnim != null)
        {
            foreach (var candidate in runtime.DefsFor(destroyAnim))
            {
                if (poolDef == null || (poolDef.Archive == null && candidate.Archive != null))
                {
                    poolDef = candidate;
                }
            }
        }
        if (poolDef == null)
        {
            // The record authored hp but its anim resolves to no def (degraded extraction):
            // the pool still exists so the zone can die; the death plays nothing.
            Log.Info("flight", $"zep: zone '{nodeName}' destroy anim '{destroyAnim ?? "-"}' resolves to no def, pool registered without choreography");
            poolDef = new AnimDefinition { Name = nodeName, AnimName = $"zep_zone_{nodeName}" };
        }
        return runtime.Destructibles.Register(poolDef, node, hp);
    }

    private static DestructibleRegistry.Instance? ExistingPool(AnimRuntime runtime, Node3D host,
        string nodeName)
    {
        var node = ZoneNode(runtime, host, nodeName);
        if (node == null)
        {
            return null;
        }
        DestructibleRegistry.Instance? best = null;
        foreach (var pool in runtime.Destructibles.PoolsOn(node))
        {
            if (best == null || (best.Def.Archive == null && pool.Def.Archive != null))
            {
                best = pool;   // compiled def preferred, same rule as Resolve
            }
        }
        return best;
    }

    private static Node3D? ZoneNode(AnimRuntime runtime, Node3D host, string nodeName) =>
        runtime.FindNodes(nodeName, host) is { Count: > 0 } hits ? hits[0] : null;

    // The team the healthy entry's flagged state child carries, or null where the zone group
    // is missing, has no such child, or the child authors no owner for this mission.
    private static int? StateChildTeam(AnimRuntime runtime, Node3D host, ZeppelinHealthyZone zone) =>
        StateChild(runtime, host, zone) is { } child ? DestructibleRegistry.MissionStructureTeamOf(child) : null;

    // The node a healthy entry names, walked from the hull the way the record loader walks it
    // (gasbag1, then panels inside it); null where either step does not resolve.
    private static Node3D? StateChild(AnimRuntime runtime, Node3D host, ZeppelinHealthyZone zone) =>
        ZoneNode(runtime, host, zone.Node) is { } group ? ZoneNode(runtime, group, zone.Kind) : null;

    private static void AddPart(List<AimCandidate> into, DestructibleRegistry.Instance? inst, int team)
    {
        if (inst == null || !GodotObject.IsInstanceValid(inst.Anchor) || !inst.Anchor.IsInsideTree())
        {
            return;
        }

        into.Add(new AimCandidate
        {
            Position = inst.Centre,
            Velocity = inst.Velocity,
            Team = team,
            Live = ZoneIsAlive(inst),
            ConeOverride = AimAssist.NoConeOverride,
            Source = inst,
        });
    }

    // Whether the broadside cannon on that node is out of the hull: engaged and not stowed.
    private static bool CannonOut(LiveZeppelin zep, string node)
    {
        if (zep.Broadside is not { CannonsEngaged: true } broadside)
        {
            return false;
        }

        foreach (var cannon in broadside.Cannons)
        {
            if (string.Equals(cannon.Record.Node, node, StringComparison.OrdinalIgnoreCase))
            {
                return cannon.State != ZeppelinCannonState.Stowed;
            }
        }

        return false;
    }

    private static bool OnHull(LiveZeppelin zep, DestructibleRegistry.Instance inst) =>
        inst.Anchor == zep.Host || zep.Host.IsAncestorOf(inst.Anchor);

    private static bool ZoneIsAlive(DestructibleRegistry.Instance? inst) =>
        inst == null || inst.Status != DestructibleRegistry.State.Destroyed;

    // Every wired zone pool of one zeppelin, in no particular order.
    private static IEnumerable<DestructibleRegistry.Instance> ZonePools(LiveZeppelin zep)
    {
        foreach (var inst in zep.GasbagZones.Values)
        {
            if (inst != null)
            {
                yield return inst;
            }
        }

        foreach (var inst in zep.EngineZones.Values)
        {
            if (inst != null)
            {
                yield return inst;
            }
        }

        foreach (var cannon in zep.CannonZones)
        {
            yield return cannon.Instance;
        }
    }

    private bool Driven(Node3D host) => _transformDriven?.Invoke(host) ?? false;

    // The guns a team write reaches: the emplacement runtime handed over by the record fan, else
    // the one standing beside this runtime, which is where the session hangs the two. Resolved on
    // the read so a script write that arrives before the record fan still reaches the guns.
    private TurretEmplacementRuntime? Turrets()
    {
        if (_turrets == null && GetParent() is { } parent)
        {
            foreach (var sibling in parent.GetChildren())
            {
                if (sibling is TurretEmplacementRuntime found)
                {
                    _turrets = found;
                    break;
                }
            }
        }
        return _turrets;
    }

    private LiveZeppelin? Find(string node)
    {
        foreach (var zep in _live)
        {
            if (zep.Def.Node.Equals(node, StringComparison.OrdinalIgnoreCase))
            {
                return zep;
            }
        }
        return null;
    }

    // Stamps each hull's armor on its part pools and guns and marks its engines. A gun that cannot pierce a hull's
    // gas bags aims at those parts instead (TurretController.ArmoredPartTerm). Once, after every pool and gun exists.
    private void MarkArmor(TurretEmplacementRuntime turrets)
    {
        if (_runtime == null)
            return;
        foreach (var zep in _live)
        {
            foreach (var inst in _runtime.Destructibles.All)
            {
                if (zep.Host.IsAncestorOf(inst.DamageNode))
                    (inst.HullArmor, inst.HullEngine) = (zep.Def.ArmorGrade, zep.EngineZones.ContainsValue(inst));
            }

            foreach (var gun in turrets.Emplacements)
            {
                if (zep.Host.IsAncestorOf(gun.PitchNode))
                    gun.HullArmor = zep.Def.ArmorGrade;
            }
        }
    }

    // Builds one zeppelin's zone pools: gasbags (record hp where authored), engines (def
    // pools), cannon_health cannons (record hp 200 over/instead of the def pool).
    private void WireZones(LiveZeppelin zep, AnimRuntime runtime)
    {
        var def = zep.Def;
        zep.Damage = new ZeppelinDamage(def);

        // Record hp per gasbag node, where authored (57 of 58 records).
        var recordHp = new Dictionary<string, ZeppelinGasbag>(StringComparer.OrdinalIgnoreCase);
        foreach (var bag in def.Gasbags)
        {
            recordHp[bag.Node] = bag;
        }

        // The critical zones: one pool per DISTINCT healthy node (duplicate healthy entries
        // share the node's one pool and are counted per entry by the aggregator).
        foreach (var zone in def.Healthy)
        {
            if (zep.GasbagZones.ContainsKey(zone.Node))
            {
                continue;
            }
            zep.StateNodes[zone.Node] = StateChild(runtime, zep.Host, zone);
            ZeppelinGasbag? bag = recordHp.TryGetValue(zone.Node, out var b) ? b : null;
            var inst = ZonePool(runtime, zep.Host, zone.Node, bag?.Hp, bag?.DestroyAnim);
            zep.GasbagZones[zone.Node] = inst;
            if (inst != null)
            {
                // The identity the acquisition's ordnance gate, the ranking's -0.5 and the
                // rocketeer's torpedo match all read; a zone node carries no mission-structure
                // meta, so the registry cannot stamp it and the record's healthy list is the source.
                inst.Gasbag = true;
                inst.DiesBelowZero = true;
                zep.GasbagInstances.Add(inst);
                // The pool stands on the zone group, but the flagged mission structure is the
                // state child the entry names (gasbag1/panels), whose own slot is the team the
                // original builds it with (targeting.md "What a mission structure's team is").
                inst.Team ??= StateChildTeam(runtime, zep.Host, zone);
            }
            else
            {
                Log.Info("flight", $"zep: '{def.Node}' zone '{zone.Node}' has no authored hp and no destructible def, not damageable");
            }
        }

        // Engines: def-pooled destructibles only (no record key authors engine hp); an engine
        // without a pool never dies and stays in the alive count.
        int pooled = 0;
        foreach (var engine in def.Engines)
        {
            var inst = ZonePool(runtime, zep.Host, engine, def.EngineHp, null);
            zep.EngineZones[engine] = inst;
            if (inst != null)
            {
                pooled++;
            }
        }
        if (pooled < def.Engines.Count)
        {
            // Instant Action's zeppelin_run is won by emptying this list, so an engine that can
            // never die makes that mode unwinnable on its own objective. Say it outright rather
            // than leaving it to be read out of the census line below.
            Log.Warn("flight", $"zep: '{def.Node}' has {def.Engines.Count - pooled} engine(s) with no destructible pool, they can never die, so an Instant Action zeppelin run on this hull cannot be won on engines");
        }

        // cannon_health cannons: record hp beats the def pool (Reseed); the record's stages
        // (0.6/0.3) play through the aggregator, mirroring the def-pooled DAMAGE_SEQUENCE path.
        foreach (var cannon in def.CannonHealth)
        {
            var inst = ZonePool(runtime, zep.Host, cannon.Cannon, cannon.Hp, cannon.DestroyAnim);
            if (inst != null)
            {
                inst.DiesBelowZero = true;
                zep.CannonZones.Add(new CannonZone(cannon, inst));
            }
        }

        // The record's team, fanned onto every part the way the original fans one value across the
        // whole airship; a record authoring none leaves the pools' own null in place.
        int fanned = 0;
        foreach (var inst in ZonePools(zep))
        {
            // Unconditional: a zone is named for itself, so the airship's own name is all a
            // rating_biases pattern naming the airship can match.
            inst.Owner = def.Node;
            if (zep.Team is { } authored)
            {
                inst.Team = authored;
                fanned++;
            }
        }

        Log.Info("flight", $"zep: '{def.Node}' damage wired, {zep.GasbagInstances.Count}/{zep.GasbagZones.Count} gasbag zones pooled, {pooled}/{def.Engines.Count} engines, {zep.CannonZones.Count}/{def.CannonHealth.Count} cannons, kill at survivors < {def.NumHealthyRequired} of {def.Healthy.Count}{(zep.Team is { } team ? Log.Format($", team {team} on {fanned} pool(s)") : ", no authored team")}");
    }

    // Out of the world, or back in it. The hull is posed at the fade alpha an
    // OBJECT_OPACITY_FROM_TO reveal starts from rather than switched off, because the same rule
    // that drops a faded subtree's colliders then applies, and because a mission's own reveal
    // animates that very parameter, writing Visible instead would leave the fade running on a
    // node the unplaced-entity poll can switch back on underneath it.
    private void SetDormancy(LiveZeppelin zep, bool dormant)
    {
        foreach (var inst in ZonePools(zep))
        {
            inst.Dormant = dormant;
        }
        _runtime?.SetSubtreeOpacity(zep.Host, dormant ? 0f : 1f);
    }

    // A dead gas bag of a hull of our own takes its section's engines, broadside guns and dorsal turrets with it.
    // An original gas bag's destruction script does the same. A part belongs to the bag nearest it along the hull.
    private void DoomSection(LiveZeppelin zep, DestructibleRegistry.Instance bag)
    {
        if (_runtime == null || zep.Def.SinkKeel == null)
        {
            return;
        }

        var toHull = zep.Host.GlobalTransform.AffineInverse();
        float Along(DestructibleRegistry.Instance inst) => (toHull * inst.Centre).Z;
        foreach (var part in _runtime.Destructibles.All)
        {
            // A turret under the keel hangs on the gallery, which does not burn, so it is spared.
            // A gun already shot dead still leaves its casemate for the bag to take.
            bool cannon = zep.IsCannon(part);
            var at = toHull * part.Centre;
            bool burns = cannon || zep.EngineZones.ContainsValue(part) || at.Y > 0f || Mathf.Abs(at.X) > OffKeel;
            if (burns && (cannon || ZoneIsAlive(part)) && !zep.GasbagInstances.Contains(part) && OnHull(zep, part)
                && zep.GasbagInstances.MinBy(b => Mathf.Abs(Along(b) - Along(part))) == bag)
            {
                zep.Doomed.Add((SectionDelay, part, bag.LastShooter));
            }
        }
    }

    // A killed hull of our own sheds its model's loose pieces (its debris nodes) one after another as it sinks.
    // Each tumbles down under gravity and lies where it meets the ground.
    private void StepDebris(LiveZeppelin zep, float dt)
    {
        zep.Loose ??= new Queue<Node3D>(zep.Host.GetChildren().OfType<Node3D>()
            .Where(n => AnimRuntime.NameOf(n).StartsWith("debris", StringComparison.Ordinal)));
        zep.ShedTime += dt;
        if (zep.Loose.Count > 0 && zep.ShedTime >= ShedSeconds && !zep.Rested && zep.Host.GetParent() is { } world)
        {
            zep.ShedTime = 0f;
            var piece = zep.Loose.Dequeue();
            int n = zep.Falling.Count;
            float side = n % 2 == 0 ? 1f : -1f;

            // Spread along the hull and to either flank by the piece's turn, so a rerun sheds alike.
            var from = zep.Host.GlobalTransform * new Vector3(side * 30f, 10f, (((n * 0.37f) % 1f) - 0.5f) * 2f * SinkReach);
            zep.Host.RemoveChild(piece);
            world.AddChild(piece);
            piece.GlobalTransform = new Transform3D(zep.Host.GlobalBasis, from);
            AnimRuntime.SetSubtreeActive(piece, true);
            var thrown = (zep.Host.GlobalBasis.X.Normalized() * side * 8f) + (Vector3.Up * 4f);
            zep.Falling.Add((piece, thrown, new Vector3(0.7f, 0.3f, 0.5f * ((n % 3) - 1)).Normalized(), 0f));
        }

        for (int i = zep.Falling.Count - 1; i >= 0; i--)
        {
            var (piece, velocity, axis, life) = zep.Falling[i];
            velocity.Y = MathF.Max(velocity.Y - (9.8f * dt), -DebrisFall);
            var at = piece.GlobalPosition + (velocity * dt);
            float? ground = GroundUnder?.Invoke(at);
            bool lies = ground is { } floor && at.Y <= floor + 1f;
            piece.GlobalTransform = new Transform3D(piece.GlobalBasis.Rotated(axis, lies ? 0f : 0.8f * dt), lies ? at with { Y = ground!.Value + 1f } : at);
            RenderPoses.Record(piece);
            if (lies)
            {
                zep.Falling.RemoveAt(i);
            }
            else if (life > DebrisSeconds)
            {
                // No ground met (a build with no ground probe): the piece is taken away.
                zep.Falling.RemoveAt(i);
                piece.QueueFree();
            }
            else
            {
                zep.Falling[i] = (piece, velocity, axis, life + dt);
            }
        }
    }

    private void StepDoomed(LiveZeppelin zep, float dt)
    {
        for (int i = zep.Doomed.Count - 1; i >= 0; i--)
        {
            var (left, part, shooter) = zep.Doomed[i];
            if (left > dt)
            {
                zep.Doomed[i] = (left - dt, part, shooter);
                continue;
            }

            zep.Doomed.RemoveAt(i);
            if (ZoneIsAlive(part))
            {
                // Past the pool, since a broadside gun dies only below zero.
                _runtime?.DamageAt(part.DamageNode, part.MaxHealth + 1f, shooter);
            }

            // The gun's casemate and its port's door stood on the burnt canvas.
            if (zep.IsCannon(part))
            {
                foreach (string mount in new[] { "_case", "_door" })
                {
                    if (zep.Host.FindChild(AnimRuntime.NameOf(part.DamageNode) + mount, recursive: true, owned: false) is Node3D node)
                        AnimRuntime.SetSubtreeActive(node, false);
                }
            }
        }
    }

    private void PollDamage(LiveZeppelin zep)
    {
        if (zep.Damage is not { } damage)
        {
            return;
        }

        // Engine deaths update the count that drives the decoded square-root curve.
        int engines = damage.AliveEngines(
            name => zep.EngineZones.TryGetValue(name, out var e) ? ZoneIsAlive(e) : true);
        if (engines != zep.Motion.AliveEngines)
        {
            zep.Motion.AliveEngines = engines;
            Log.Info("flight", $"zep: '{zep.Def.Node}' engines {engines}/{zep.Motion.TotalEngines}, max speed now {zep.Motion.EffectiveMaxSpeed:0.#} m/s");
            foreach (var turret in _runtime?.Destructibles.All.Where(p => p.Anchor.HasMeta(EngineMeta) && ZoneIsAlive(p) && OnHull(zep, p)) ?? Enumerable.Empty<DestructibleRegistry.Instance>())
            {
                if (zep.EngineZones.GetValueOrDefault(turret.Anchor.GetMeta(EngineMeta).AsString()) is { Status: DestructibleRegistry.State.Destroyed } nacelle)
                {
                    zep.Doomed.Add((SectionDelay, turret, nacelle.LastShooter));
                }
            }
        }

        // ⚠ Gated on the hull, and on the record's own engine count, not
        // ZeppelinMotion.TotalEngines (floors at 1). A death sequence that empties the nacelles
        // must not raise this after the fact, see docs/architecture.md.
        if (!zep.Dead && !zep.EnginesDisabled && engines == 0)
        {
            zep.EnginesDisabled = true;
            Log.Info("flight", $"zep: '{zep.Def.Node}' ENGINES DISABLED, 0 of {zep.Def.Engines.Count} engine(s) live");
            ZeppelinEnginesDisabled?.Invoke(zep.Def.Node);
        }

        // Per-zone kill lines, once each.
        foreach (var (node, inst) in zep.GasbagZones)
        {
            if (!zep.ZoneAlive(node) && zep.DeadZones.Add(node))
            {
                string how = inst is { Status: DestructibleRegistry.State.Destroyed }
                    ? "destroyed" : "switched off by a script";
                Log.Info("flight", $"zep: '{zep.Def.Node}' gasbag '{node}' {how}, survivors {damage.Survivors(zep.ZoneAlive)}/{damage.Required} required");
                if (inst is { Status: DestructibleRegistry.State.Destroyed })
                {
                    PartDestroyed?.Invoke(_live.IndexOf(zep), node, false, inst.LastShooter);
                    DoomSection(zep, inst);
                }
            }
        }

        // Record-authored cannon stages and kill lines (def-pooled cannons stage through
        // their own DAMAGE_SEQUENCE instead).
        foreach (var cannon in zep.CannonZones)
        {
            float fraction = cannon.Instance.MaxHealth > 0f
                ? cannon.Instance.Health / cannon.Instance.MaxHealth : 0f;
            int fired = cannon.StagesFired;
            foreach (var anim in ZeppelinDamage.CrossedStages(cannon.Record.Stages, fraction, ref fired))
            {
                _runtime?.Play(anim);
            }
            cannon.StagesFired = fired;
            if (cannon.Instance.Status == DestructibleRegistry.State.Destroyed
                && zep.DeadZones.Add(cannon.Record.Cannon))
            {
                Log.Info("flight", $"zep: '{zep.Def.Node}' cannon '{cannon.Record.Cannon}' destroyed (bound gasbag '{cannon.Record.Gasbag}', binding recorded, no decoded damage transfer)");
                PartDestroyed?.Invoke(_live.IndexOf(zep), cannon.Record.Gasbag, true, cannon.Instance.LastShooter);
            }
        }

        // The kill, once: survivors < num_healthy_required (the decoded polarity).
        if (!zep.Dead && damage.IsDead(zep.ZoneAlive))
        {
            zep.Dead = true;
            int survivors = damage.Survivors(zep.ZoneAlive);
            Log.Info("flight", $"zep: '{zep.Def.Node}' DESTROYED, survivors {survivors} < required {damage.Required}");
            PlayHullDeath(zep);
            ZeppelinKilled?.Invoke(zep.Def.Node);
        }
    }

    // The authored hull death: the def anchored on the zeppelin node whose activation
    // prerequisite counts anims (all_pzep_gasbags, pops the remaining bags and calls
    // killpzep). Data-selected, never a hardcoded name; a zeppelin shipping none logs so.
    // ⚠ Effect templates snap to absolute world points and never track a moving host, this
    // plays where the hull died at that instant, not where it drifts to afterward.
    private void PlayHullDeath(LiveZeppelin zep)
    {
        if (_runtime == null)
        {
            return;
        }
        foreach (var def in _runtime.ProgramDefs)
        {
            if (def.PrereqAnims.Count > 0 && def.AnimName != null
                && def.Name.Equals(zep.Def.Node, StringComparison.OrdinalIgnoreCase))
            {
                Log.Info("flight", $"zep: '{zep.Def.Node}' death plays '{def.AnimName}'");
                _runtime.Play(def.AnimName);
                return;
            }
        }
        Log.Info("flight", $"zep: '{zep.Def.Node}' ships no prerequisite-gated hull death def, kill recorded without choreography");
        if (zep.Def.SinkKeel != null && _runtime.Sounds is { } sounds && sounds.Create(FallSound, loop: true) is { } fall)
        {
            sounds.Attach(fall, zep.Host);
            sounds.SetActive(fall, true);
            zep.Fall = fall;
        }
    }

    private sealed class LiveZeppelin
    {
        public LiveZeppelin(ZeppelinDef def, ZeppelinMotion motion, Node3D host,
            int? teamOverride = null)
        {
            Def = def;
            Motion = motion;
            Host = host;
            ZoneAlive = node => ZoneIsAlive(
                    GasbagZones.TryGetValue(node, out var inst) ? inst : null)
                && StateActive(StateNodes.TryGetValue(node, out var state) ? state : null);
            Dormant = def.Deactivated;
            Team = teamOverride ?? AuthoredTeam(def);
        }

        public ZeppelinDef Def { get; }

        /// <summary>The record's own <c>deactivated</c>, until a script wakes it: out of the world
        /// altogether rather than merely stopped, which is what <see cref="Held"/> is.</summary>
        public bool Dormant { get; set; }

        /// <summary>The record's authored team, or null on a record authoring none. Writable
        /// because <c>SET_AI_TEAM</c> replaces it mid-mission, and every read below is live.</summary>
        public int? Team { get; set; }

        /// <summary>One motion for the zeppelin's life; a scripted hand-back re-seats it in
        /// place (<see cref="ZeppelinMotion.ResumeAt"/>), engines and limits as they stand.</summary>
        public ZeppelinMotion Motion { get; }

        public Node3D Host { get; }

        /// <summary>An animation motion owns the hull's transform channel: the follower is
        /// parked and writes nothing until the motion ends (see <c>Resume</c>).</summary>
        public bool Scripted { get; set; }

        // Seconds a killed hull whose record sinks it has been sinking.
        public float SinkTime { get; set; }

        // The debris nodes still on a sinking hull, null until its first sinking step, and the seconds since one was shed.
        public Queue<Node3D>? Loose { get; set; }

        public float ShedTime { get; set; }

        // The shed pieces in the air: each with its velocity, its tumble axis and its seconds aloft.
        public List<(Node3D Piece, Vector3 Velocity, Vector3 Axis, float Life)> Falling { get; } = new();

        // Parts a dead gas bag or engine takes with it, each with the seconds it has left.
        public List<(float Left, DestructibleRegistry.Instance Part, int Shooter)> Doomed { get; } = new();

        // The sinking hull's keel has met the ground at one point, and then it lies along the ground.
        public bool Grounded { get; set; }

        // A grounded wreck's heel onto the slope across its beam, radians about its length.
        public float Roll { get; set; }

        public bool Rested { get; set; }

        // The falling hull's sound (FallSound), until the fall ends.
        public object? Fall { get; set; }

        public ZeppelinDamage? Damage { get; set; }

        /// <summary>The host's path for this hull, on a guest; null where this end flies it.</summary>
        public ZeppelinReplica? Replica { get; set; }

        public bool Dead { get; set; }

        /// <summary>Whether the engines-gone signal has fired (one-way, like <see cref="Dead"/>).
        /// </summary>
        public bool EnginesDisabled { get; set; }

        /// <summary>Switched off by Instant Action's builder (F12, <see cref="Hold"/>), placed
        /// but stepped no further, the runtime counterpart of the record's own
        /// <c>deactivated</c>.</summary>
        public bool Held { get; set; }

        /// <summary>A career prize that struck its colours (<see cref="Surrender"/>): held, and no hit on it counts.</summary>
        public bool Surrendered { get; set; }

        // A surrendered hull refuses every hit until it is boarded (Unshield).
        public bool Shielded { get; set; }

        /// <summary>Rounds its gas bags' armor grade stopped; the duel table reports it.</summary>
        public int ArmorBlocked { get; set; }

        /// <summary>Pool per distinct healthy node; null = zone not damageable (logged).</summary>
        public Dictionary<string, DestructibleRegistry.Instance?> GasbagZones { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The gasbag pools as a set, what the DAMAGES_ZEPPELIN gate protects.</summary>
        public HashSet<DestructibleRegistry.Instance> GasbagInstances { get; } = new();

        /// <summary>The gas bags' self-sealing in hp a second, 0 for none, and the quiet seconds
        /// after a hit before it starts (<see cref="SealGasbags"/>).</summary>
        public float SealRate { get; set; }

        public float SealDelay { get; set; }

        /// <summary>Each class gas bag's sag stage shown and its own canvas materials (<see cref="ZeppelinRigger.Sag"/>).</summary>
        public Dictionary<DestructibleRegistry.Instance, (int Stage, List<ShaderMaterial> Canvas)> Sags { get; } = new();

        /// <summary>Each sealing bag's hp at the last step and its seconds since the last hit.</summary>
        public Dictionary<DestructibleRegistry.Instance, (float Health, float Quiet)> Seals { get; } = new();

        public Dictionary<string, DestructibleRegistry.Instance?> EngineZones { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        public List<CannonZone> CannonZones { get; } = new();

        /// <summary>Each part pool's centre at the last step, what its velocity is differenced
        /// from; empty while the hull is not stepped.</summary>
        public Dictionary<DestructibleRegistry.Instance, Vector3> LastCentres { get; } = new();

        /// <summary>Zones whose kill line has printed (one line per zone).</summary>
        public HashSet<string> DeadZones { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The F19 broadside machine; null until <c>WireCannons</c>, or for a record
        /// without cannons.</summary>
        public ZeppelinBroadside? Broadside { get; set; }

        /// <summary>The weapon this hull's broadside rounds carry: <c>wep_28</c>, at the record's damage factor.</summary>
        public WeaponDef? BroadsideWeapon { get; set; }

        /// <summary>Cannon node name → its world node (the muzzle). Unresolved cannons are
        /// absent and out of the broadside.</summary>
        public Dictionary<string, Node3D> CannonNodes { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Cannon node name → its F18 zone pool; a null/absent pool never dies.</summary>
        public Dictionary<string, DestructibleRegistry.Instance?> CannonPools { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Gasbag aim nodes, resolved lazily when another zeppelin shoots at THIS one.</summary>
        public Dictionary<string, Node3D?> GasbagNodes { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The most recent volley's scattered fire directions (suite observability).</summary>
        public List<Vector3> LastVolleyDirs { get; } = new();

        public int BroadsideShots { get; set; }

        /// <summary>No-solution skip lines printed (rate-limited like the gate log).</summary>
        public int SkipLogged { get; set; }

        /// <summary>The node each distinct healthy entry names (gasbag1/panels), null where it
        /// does not resolve.</summary>
        public Dictionary<string, Node3D?> StateNodes { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The aggregator's zone-aliveness view: a destroyed pool, or the entry's own node
        /// switched off, which is the one flag the original's survivor walk reads.
        /// ⚠ Never the pool alone: a script that burns a gasbag switches the node off with no
        /// damage at all, and the hull then flies its net through its own crash.</summary>
        public Func<string, bool> ZoneAlive { get; }

        /// <summary>Whether <paramref name="part"/> is one of the hull's broadside guns.</summary>
        public bool IsCannon(DestructibleRegistry.Instance part) => CannonZones.Exists(c => c.Instance == part);

        private static bool StateActive(Node3D? node) =>
            node == null || !GodotObject.IsInstanceValid(node) || node.Visible;
    }

    private sealed class CannonZone
    {
        public CannonZone(ZeppelinCannonHealth record, DestructibleRegistry.Instance instance)
        {
            Record = record;
            Instance = instance;
        }

        public ZeppelinCannonHealth Record { get; }

        public DestructibleRegistry.Instance Instance { get; }

        public int StagesFired { get; set; }
    }
}
