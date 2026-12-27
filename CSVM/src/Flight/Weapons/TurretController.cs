using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Audio;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>Where a gunner's tick stopped this frame, the fire gates of
/// <see cref="TurretController.SimStep"/> named, in the order they are taken. Read by the
/// targeting overlay (F15) so "it is not shooting" can be answered with WHICH gate rather than
/// by guesswork; <see cref="Firing"/> means every gate passed and a round left the muzzle.</summary>
public enum TurretGate
{
    Asleep,
    Dead,
    NoTarget,
    Bored,
    NoSolution,
    Reloading,
    NoAmmo,
    Blocked,
    Slewing,
    Firing,
}

/// <summary>One <c>ai.zrd</c> turret gunner (docs/formats/turrets.md), carried on an aircraft
/// (<see cref="BuildCarried"/>) or placed at an entry's <c>NODES</c> (<see cref="BuildEmplacements"/>).
/// Per sim tick it acquires the cheapest hostile inside <c>DETECTION_RANGE</c> (<see cref="Cost"/>).
/// It leads that target with a <c>CANNON</c> weapon and aims straight at it with any other
/// (<see cref="AimAt"/>), clamped to the authored arcs. It slews the barrel, poses the <c>PARTS</c>
/// nodes and fires through the shared <see cref="ProjectilePool"/>. Hits are geometric, <c>INACCURACY</c> a scatter cone, never a roll.
/// A plain class, not a Node: a carried gunner is ticked by its host's <c>SimStep</c>, an
/// emplacement by <c>Session.World.TurretEmplacementRuntime</c>.</summary>
public sealed class TurretController
{
    /// <summary>The barrel's catch-up rate toward the clamped aim direction, per second, the
    /// binary's slew constant. At or past 1/rate seconds per frame the turn snaps whole.</summary>
    public const float SlewRate = 3.0f;

    /// <summary>The fire gate: the barrel must be within 15° of the solved aim direction
    /// (the binary compares against cos 15°). A turret still slewing does not fire.</summary>
    public const float FireGateCos = 0.965926f;

    /// <summary>The decoded moving-platform sanity cut: a differenced position implying a
    /// platform speed past this discards the estimate for the frame.</summary>
    public const float MaxPlatformSpeed = 447f;

    /// <summary>How long one round keeps this gunner's voice sounding, seconds: the turret fire
    /// path's own literal, renewed per round. A mount whose fire interval is shorter than this
    /// never falls silent between shots (docs/formats/turrets.md, "Projectile cadence and cannon
    /// audio have separate lifetimes"). ⚠ Not a shared constant: the general vehicle path renews
    /// per tick on a lease of zero instead (docs/org/weaponFire.md).</summary>
    public const float VoiceLeaseSeconds = 0.5f;

    /// <summary>How much of an emplacement's line-of-sight ray, off its own node, is not tested:
    /// the body a hull ring stands in, which the original never counts as its own cover. Past it
    /// the same hull DOES block. Clear of a ring's own bodies, which engulf it out to about 1 m,
    /// and under the 2 m at which a hull skin stands over one. ⚠ It does not clear a ground gun's
    /// rig, which answers out to 6 m; every emplacement excludes its own site subtree by RID as
    /// well (docs/formats/turrets.md "Acquiring").</summary>
    public const float MountSkirtM = 1.5f;

    /// <summary>The cost weight a <see cref="PrefersOrdnance"/> gunner gives a <c>TARGETABLE</c> round,
    /// the literal at <c>0x004ac799</c> in the turret cost <c>0x004ac720</c> (docs/org/targeting.md).</summary>
    public const float OrdnanceWeight = 0.6f;

    /// <summary>The cost weight a human-piloted aeroplane takes, the literal at <c>0x004ac76a</c>
    /// (docs/org/targeting.md "The picker's cost"). Every human takes it, a remake-only rule: the
    /// original tests its one local player, and CSVM's splitscreen and network play have several.
    /// The aim assist generalises the same way (docs/org/aim-assist.md, Decision 7).</summary>
    public const float PlayerWeight = 0.8f;

    /// <summary>The cost weight an aeroplane in <c>wingman</c> mode takes, the literal at
    /// <c>0x004ac7f5</c> (docs/org/targeting.md "The picker's cost"). It replaces the 1.0.</summary>
    public const float WingmanWeight = 1.4f;

    /// <summary>What an enemy turret takes onto its distance at weight 1.0, <c>0x00608b6c</c> added at
    /// <c>0x004ac7c2</c>. The range gate reads the true distance first (docs/org/targeting.md "The picker's cost").</summary>
    public const float TurretDistanceTerm = 37.5f;

    /// <summary>A human-flown plane's gunner weighs an emplacement or structure at this while an enemy
    /// aircraft is in reach. That is 300 m behind a weight-1.0 aeroplane, not withdrawn. A remake-only
    /// rule (docs/org/targeting.md "What a turret's candidate set holds").</summary>
    public const float HumanGunnerStructureClassWeight = 1.25f;

    /// <summary>The site meta naming the weapon an emplacement fires in place of its entry's. Only a zeppelin class's
    /// turret sets it (<c>ZeppelinRigger</c>); no original emplacement carries it.</summary>
    public const string WeaponMeta = "weapon";

    /// <summary>The site meta holding an emplacement's barrel count, which divides its refire window.</summary>
    public const string BarrelsMeta = "barrels";

    /// <summary>The site meta holding an emplacement's own arcs, (pitch min, pitch max, yaw min, yaw max) in degrees, in
    /// place of its entry's (<see cref="TurretDef.WithArc"/>).</summary>
    public const string ArcMeta = "arc";

    /// <summary>What a hull's turret or cannon adds to its distance for a gun that cannot pierce the hull's gas bags.
    /// Every engine in reach and arc ranks first. A remake-only rule: the original keeps the nearest part.</summary>
    public const float ArmoredPartTerm = 10000f;

    /// <summary>How long a <c>CANNON</c> gun keeps its own sight verdict on one target, in seconds of sim time.
    /// It is the literal <c>FUN_004a5850</c> adds, with no random draw.</summary>
    public const float CannonSightRecheckS = 3f;

    /// <summary>How long a gun keeps its verdict on whether anything hides a hull's part, in seconds of sim time.</summary>
    public const float PartSightRecheckS = 1.5f;

    // WorldBlocksEmplacementLine's ray and its empty exclusion, shared by every emplacement.
    private static PhysicsRayQueryParameters3D? _emplacementRay;
    private static PhysicsRayQueryParameters3D? _partRay;
    private static Godot.Collections.Array<Rid>? _noExclude; // never mutated
    private static Godot.Collections.Array<Rid>? _hidden;    // BodiesHiddenFor's list, refilled for each cast

    private readonly FlightController? _host;
    private readonly IWorldQuery? _worldQuery; // the carried case's line-of-sight seam; null on an emplacement
    private readonly ProjectilePool _pool;
    private readonly RandomNumberGenerator _rng;
    private readonly AimCandidateSet _scan = new(); // reused per tick; the whole VehicleList
    private readonly Transform3D _yawRest;
    private readonly Transform3D _pitchRest;
    private readonly Node3D? _healthyNode; // emplacement kill switch; null on a carried turret
    private readonly Node3D? _site;        // emplacement placement node; null on a carried turret
    private readonly Dictionary<object, (double Until, bool Blocked)> _partSight = new(); // per armored hull part, see PartBlocked

    private int _team;           // team id: the authored TEAM or the host's, until a record fans one
    private float _windowLeft;   // s left in the current attack/bored window
    private float _fireIn;       // s until the next shot is allowed
    private float _refireMin;    // the refire window, Def's FIRE_RATE until ArmFromLoadout
    private float _refireMax;
    private float _scatter = 1f; // the crew's factor on Def's INACCURACY
    private int _fpNext;         // round-robin firepoint cursor
    private double _losNext;     // game-time s the cached line-of-sight verdict expires
    private bool _losBlocked;
    private Vector3 _platformVel;
    private Vector3 _lastPos;
    private bool _hasLastPos;
    private Vector3? _localCentre; // Centre in the site's frame, taken once
    private bool _firstShotLogged;
    private FlightController? _acquisitionReported; // the human this gunner has already warned about
    private Godot.Collections.Array<Rid>? _siteColliders;
    private object? _cannonTarget; // whose line _cannonBlocked is the verdict on
    private double _cannonNext;    // game-time s that verdict expires
    private bool _cannonBlocked;
    private GodotWorldQuery? _cannonQuery; // an emplacement's; a carried gunner casts through _worldQuery

    private TurretController(TurretDef def, WeaponDef weapon, FlightController? host,
        IWorldQuery? worldQuery, ProjectilePool pool, Node3D? yawNode, Node3D pitchNode,
        Node3D[] firepoints, RandomNumberGenerator rng, int team, bool activated,
        Node3D? healthyNode, Node3D? site, string label,
        GunVoiceHome? voices = null)
    {
        Def = def;
        Weapon = weapon;
        _refireMin = def.FireRateMin;
        _refireMax = def.FireRateMax;
        _host = host;
        _worldQuery = worldQuery;
        _pool = pool;
        YawNode = yawNode;
        PitchNode = pitchNode;
        Firepoints = firepoints;
        GunBarrel.Prepare(firepoints);
        _rng = rng;
        _team = team;
        Activated = activated;
        _healthyNode = healthyNode;
        _site = site;
        Label = label;
        _yawRest = yawNode?.Transform ?? Transform3D.Identity;
        _pitchRest = pitchNode.Transform;
        // The fire routine's own gate: the entry's SOUNDS.CANNON, and only while the mount's weapon
        // carries the CANNON flag. Five shipped entries author no SOUNDS at all and three calibres
        // are not cannon, so a silent mount here is the data's answer (docs/formats/turrets.md).
        Voice = weapon.IsCannon
            ? GunVoice.Attach(voices, def.CannonSound, label, VoiceLeaseSeconds) : null;
        Ammo = def.Ammo;
        Attacking = true;
        _windowLeft = RandRange(def.AttackMin, def.AttackMax);
        // Load pose: the centre of each arc; a free axis stays unrotated. The original poses
        // dormant emplacements too, ACTIVATED gates the tick, not the load pose.
        BarrelLocal = LocalDir(def.RestYawDeg, def.RestPitchDeg);
        ApplyNodePose();
    }

    public TurretDef Def { get; }

    /// <summary>The gunner's own weapon, from its <c>ai.zrd</c> row (docs/formats/turrets.md).
    /// ⚠ Never take it from the stock loadout's turret slot. Those slots stay bound but inert
    /// (<see cref="GunGroup.IsTurret"/>), and reading one arms the gunner with the wrong
    /// calibre.</summary>
    public WeaponDef Weapon { get; private set; }

    /// <summary>Seconds between shots, redrawn uniform in this window after each one.</summary>
    public (float Min, float Max) RefireWindow => (_refireMin, _refireMax);

    /// <summary>The half-angle of this gun's shot-scatter cone, degrees.</summary>
    public float ScatterDeg => Def.InaccuracyDeg * _scatter;

    /// <summary>The traverse ring (<c>PARTS[0]</c> of the 3-element form), null on the
    /// 2-element form, where <see cref="PitchNode"/> takes the combined rotation.</summary>
    public Node3D? YawNode { get; }

    public Node3D PitchNode { get; }

    public Node3D[] Firepoints { get; }

    /// <summary>This gunner's own firing voice, or null when its entry authors no cue, its calibre
    /// is not a cannon, or the session built no sound archive. One per gunner rather than one per
    /// owner, which is what the original's per-turret sound slot is.</summary>
    public GunVoice? Voice { get; }

    /// <summary>Remaining rounds, real state (the original save/restores it), effectively
    /// unlimited at the shipped 9999/12000.</summary>
    public int Ammo { get; private set; }

    public int ShotsFired { get; private set; }

    /// <summary>The shooter id a world emplacement's rounds carry. It is <see cref="ProjectilePool.NoShooter"/>
    /// unless Zeppelin vs Zeppelin names a hull's turrets for that hull. A carried gunner's rounds
    /// are its aeroplane's.</summary>
    public int RoundShooter { get; set; } = ProjectilePool.NoShooter;

    /// <summary>The turret's <c>+0x6f</c> byte: a <c>TARGETABLE</c> round costs 0.6 weight units
    /// rather than 1.0, 480 m of slack. Only a zeppelin's walk over its own guns sets it
    /// (docs/org/targeting.md "The picker's cost").</summary>
    public bool PrefersOrdnance { get; set; }

    /// <summary>The armor of the zeppelin hull this gun stands on, null off a hull (<see cref="DestructibleRegistry.Instance.HullArmor"/>).</summary>
    public ArmorGrade? HullArmor { get; set; }

    /// <summary>True in a firing spell, false in the bored pause between spells (a duty cycle, not
    /// two moods: bored suppresses firing only, the aim solution keeps running). The windows are
    /// redrawn uniform(min,max) at every transition, so no two turrets stay in phase.</summary>
    public bool Attacking { get; private set; }

    /// <summary>The decoded awake gate: a dormant emplacement neither tracks nor fires until a
    /// script wakes it. Every carried turret is built awake (all 16 ship <c>ACTIVATED 1</c>).</summary>
    public bool Activated { get; private set; }

    /// <summary>Who this gunner is in a log line, the entry's TITLE plus, for an emplacement,
    /// the world node it stands on.</summary>
    public string Label { get; }

    /// <summary>The world node this emplacement was placed at (its <c>NODES</c> match); null on
    /// a carried turret. What a subtree-scoped activation walks against, the engine's own
    /// per-node lookup of the turret standing on a node
    /// (docs/formats/turrets.md "Waking a whole subtree").</summary>
    public Node3D? Site => _site;

    /// <summary>The team the acquisition gate and the aim-assist candidate list run on: the
    /// authored <see cref="TurretDef.TeamId"/> for an emplacement, the host's team for a
    /// carried turret, and a mission record's own value once something fans one on
    /// (<see cref="SetTeam"/>).</summary>
    public int Team => _team;

    /// <summary>The platform's velocity: the host's for a carried turret, the differenced own
    /// position (the decoded moving-host estimate, <see cref="MaxPlatformSpeed"/> cut) for an
    /// emplacement, zero while static, the ride while a zeppelin-slung mount moves.</summary>
    public Vector3 PlatformVelocity => _host?.WorldVelocity ?? _platformVel;

    /// <summary>The barrel direction in the turret's base frame (the yaw node's rest frame),
    /// what the pose writes and the fire gate read.</summary>
    public Vector3 BarrelLocal { get; private set; }

    /// <summary>Where this tick stopped, for the F15 targeting overlay. Plain observation: the
    /// tick writes it and nothing reads it back, so it cannot change what the gunner does.</summary>
    public TurretGate Gate { get; private set; }

    /// <summary>The position this gunner is tracking, valid while <see cref="Gate"/> is past
    /// <see cref="TurretGate.NoTarget"/>. The acquired aircraft's own position, not the lead
    /// solution, the overlay draws the line to the TARGET and the barrel shows the lead.</summary>
    public Vector3 TargetPosition { get; private set; }

    /// <summary>What <see cref="TargetPosition"/> belongs to, for the F15 overlay's roll-call, or
    /// null with no target. Observation only, like <see cref="Gate"/>: the acquisition already
    /// decided on geometry, and nothing reads this back into the gunner.</summary>
    public object? TargetSource { get; private set; }

    /// <summary>Carried: alive while the host is <see cref="FlightController.InPlay"/>. Emplacement:
    /// alive while its <c>HEALTHY_NODE</c> (default <c>healthy</c>) is visible IN THE TREE
    /// (docs/formats/turrets.md "Being alive, and being awake"): a mission's <c>.gw</c> switches a
    /// site off at its root, and the node's own flag would read that turret as alive.
    /// ⚠ Not <c>Crashed</c>: a gunner carried by an inert airframe must not fire, be fired at, or
    /// join the aim assist's turret candidate list.</summary>
    public bool Alive => _host != null
        ? _host.InPlay
        : _healthyNode == null || (GodotObject.IsInstanceValid(_healthyNode)
            && (_healthyNode.IsInsideTree() ? _healthyNode.IsVisibleInTree() : _healthyNode.Visible));

    /// <summary>Where the turret's pivot is, for the detection gate and the sight lines that start here.</summary>
    public Vector3 WorldPosition => (YawNode ?? PitchNode).GlobalPosition;

    /// <summary>Where the turret is as a target: the middle of the box its own node draws. The original publishes
    /// the same point (<c>0x004acbb0</c>, turret <c>+0x220</c>). A carried gun has no node of its own and answers its pivot.
    /// ⚠ Never aim at <see cref="WorldPosition"/>. The pivot lies on the ground or the hull the gun stands on, so a
    /// sight line to it ends in that surface.</summary>
    public Vector3 Centre => _site == null ? WorldPosition : _site.GlobalTransform * (_localCentre ??= DestructibleRegistry.Instance.LocalCentre(_site));

    /// <summary>The barrel direction in world space, <see cref="BarrelLocal"/> through the base
    /// frame. What a viewer (and the in-engine suite) sees the gun pointing along.</summary>
    public Vector3 BarrelWorldDir => BaseBasis() * BarrelLocal;

    /// <summary>Builds the host's carried turrets: every <c>thirdp</c> mount of its vehicle
    /// def's <c>turrets</c> block, resolved by TITLE against <c>ai.zrd</c> and by node name
    /// against the built plane model. <c>firstp</c> mounts are the cockpit-view rig, which CSVM
    /// does not render, skipped on purpose. A mount whose def, weapon or nodes do not resolve
    /// is skipped with a warning, never a throw: an unarmed turret ring is a degraded plane,
    /// not a broken session. <paramref name="voices"/> left null leaves every gunner silent.</summary>
    public static TurretController[] BuildCarried(TurretDefs defs, PlaneStats stats,
        Node3D planeModel, WeaponDefs weapons, FlightController host, ProjectilePool pool,
        GunVoiceHome? voices = null)
    {
        var built = new List<TurretController>();
        var nodesByName = CollectNamedNodes(planeModel);
        foreach (var mount in stats.TurretMounts)
        {
            if (mount.FirstPerson)
            {
                continue;
            }
            var def = defs.FindByTitle(mount.Title);
            if (def == null)
            {
                Log.Warn("weapons", $"turret: no ai.zrd entry titled '{mount.Title}' ({stats.DefName})");
                continue;
            }
            var weapon = weapons.Get(def.WeaponName);
            if (weapon == null || def.Firepoints.Count == 0)
            {
                // "An entry with no resolvable WEAPON ticks no further", the engine's own rule.
                Log.Warn("weapons", $"turret '{mount.Title}': weapon '{def.WeaponName}' unresolved or no firepoints");
                continue;
            }
            // PARTS names resolve inside the mount's own subtree (fire_turret1, …): the same
            // names repeat on the other viewpoint's rig and on every other plane of the type.
            if (!nodesByName.TryGetValue(mount.Node, out var mountRoot))
            {
                Log.Warn("weapons", $"turret '{mount.Title}': mount node '{mount.Node}' not on {stats.NodeName}");
                continue;
            }
            var rig = CollectNamedNodes(mountRoot);
            Node3D? yaw = null;
            if (def.YawNode is { } yawName && !rig.TryGetValue(yawName, out yaw))
            {
                Log.Warn("weapons", $"turret '{mount.Title}': yaw node '{yawName}' not under '{mount.Node}'");
                continue;
            }
            if (!rig.TryGetValue(def.PitchNode, out var pitch))
            {
                Log.Warn("weapons", $"turret '{mount.Title}': pitch node '{def.PitchNode}' not under '{mount.Node}'");
                continue;
            }
            var fps = new List<Node3D>();
            foreach (var fpName in def.Firepoints)
            {
                if (rig.TryGetValue(fpName, out var fp))
                {
                    fps.Add(fp);
                }
                else
                {
                    Log.Warn("weapons", $"turret '{mount.Title}': firepoint '{fpName}' not under '{mount.Node}'");
                }
            }
            if (fps.Count == 0)
            {
                continue;
            }
            var rng = new RandomNumberGenerator { Seed = (ulong)(uint)Utils.Rng.NewIntSeed(Utils.Rng.Weapons) };
            // The same seam the host itself reads physics through: a carried gunner's line of
            // sight goes through IWorldQuery, not through a cast back to the host's own type.
            built.Add(new TurretController(def, weapon, host, new GodotWorldQuery(host), pool, yaw,
                pitch, fps.ToArray(), rng, host.Team, activated: true, healthyNode: null, site: null,
                label: mount.Title, voices));
        }
        return built.ToArray();
    }

    /// <summary>Arms the player's carried gunners from the fit's turret slots, k-th slot to k-th
    /// gunner (<c>FUN_00443de0</c> into <c>FUN_004aab00</c>, docs/formats/loadouts.md "Turrets").
    /// Each fires its slot's weapon at the tuple refire, halved for a twin slot. A gunner with no
    /// slot left keeps its <c>ai.zrd</c> weapon and window.</summary>
    public static void ArmFromLoadout(IReadOnlyList<TurretController> turrets, Loadout loadout,
        IReadOnlyDictionary<string, float> refire)
    {
        int k = 0;
        foreach (var slot in loadout.Guns.Where(g => g.IsTurret).OrderBy(g => g.Slot))
        {
            if (k >= turrets.Count)
            {
                break;
            }

            var turret = turrets[k++];
            turret.Weapon = slot.Weapon;
            // No tuple entry falls back to 1 s, as the original's own does (0x004aab5a).
            float seconds = (refire.TryGetValue(slot.Weapon.Id, out float r) ? r : 1f) * (slot.Single ? 1f : 0.5f);
            turret._refireMin = turret._refireMax = seconds;
        }
    }

    /// <summary>Builds the chapter's world emplacements: every standalone <c>ai.zrd</c> entry's
    /// <c>NODES</c> patterns resolved against the built world (docs/formats/turrets.md "Field table";
    /// <paramref name="findNodes"/> is <c>AnimRuntime.FindNodes</c>). One entry instantiates as many
    /// turrets as there are matching nodes; one whose <c>PARTS</c> do not resolve is skipped with a
    /// warning. Null <paramref name="voices"/> leaves every gun silent. A set <paramref name="under"/>
    /// builds only its subtree's sites, for one added after the session started.</summary>
    public static TurretController[] BuildEmplacements(TurretDefs defs, WeaponDefs weapons,
        Func<string, Node3D?, IReadOnlyList<Node3D>> findNodes, ProjectilePool pool,
        GunVoiceHome? voices = null, Node3D? under = null)
    {
        var built = new List<TurretController>();
        foreach (var def in defs.All)
        {
            if (def.Carried || def.NodePatterns.Count == 0)
            {
                continue;
            }
            var weapon = weapons.Get(def.WeaponName);
            if (weapon == null || def.Firepoints.Count == 0)
            {
                // "An entry with no resolvable WEAPON ticks no further", the engine's own rule.
                Log.Warn("weapons", $"turret '{def.Title}': weapon '{def.WeaponName}' unresolved or no firepoints");
                continue;
            }
            foreach (var path in def.NodePatterns)
            {
                if (path.Count == 0)
                {
                    continue;
                }
                IReadOnlyList<Node3D> matches = findNodes(path[0], null);
                for (int seg = 1; seg < path.Count; seg++)
                {
                    var next = new List<Node3D>();
                    foreach (var scope in matches)
                    {
                        next.AddRange(findNodes(path[seg], scope));
                    }
                    matches = next;
                }
                foreach (var site in matches)
                {
                    if (under != null && site != under && !under.IsAncestorOf(site))
                    {
                        continue;
                    }

                    var rig = CollectNamedNodes(site);
                    string label = $"{def.Title}@{site.Name}";
                    Node3D? yaw = null;
                    if (def.YawNode is { } yawName && !rig.TryGetValue(yawName, out yaw))
                    {
                        Log.Warn("weapons", $"turret {label}: yaw node '{yawName}' not under the site");
                        continue;
                    }
                    if (!rig.TryGetValue(def.PitchNode, out var pitch))
                    {
                        Log.Warn("weapons", $"turret {label}: pitch node '{def.PitchNode}' not under the site");
                        continue;
                    }
                    var fps = new List<Node3D>();
                    foreach (var fpName in def.Firepoints)
                    {
                        if (rig.TryGetValue(fpName, out var fp))
                        {
                            fps.Add(fp);
                        }
                    }
                    if (fps.Count == 0)
                    {
                        Log.Warn("weapons", $"turret {label}: no firepoint under the site");
                        continue;
                    }
                    // The kill switch: HEALTHY_NODE (default "healthy") under the site, else the
                    // site itself, the decoded fallback chain.
                    rig.TryGetValue(def.HealthyNode ?? "healthy", out var healthy);
                    healthy ??= site;
                    var own = site.HasMeta(WeaponMeta) ? weapons.Get(site.GetMeta(WeaponMeta).AsString()) : weapon;
                    if (own == null)
                    {
                        Log.Warn("weapons", $"turret {label}: its site's weapon '{site.GetMeta(WeaponMeta).AsString()}' does not resolve");
                        continue;
                    }

                    var rng = new RandomNumberGenerator { Seed = (ulong)(uint)Utils.Rng.NewIntSeed(Utils.Rng.Weapons) };
                    // No host, so no IWorldQuery either: an emplacement's line of sight goes
                    // through WorldRayBlocked, which skips the gun's own rig.
                    var arc = site.HasMeta(ArcMeta) ? site.GetMeta(ArcMeta).AsVector4() : default;
                    var gunner = new TurretController(site.HasMeta(ArcMeta) ? def.WithArc(arc.X, arc.Y, arc.Z, arc.W) : def, own, host: null, worldQuery: null, pool,
                        yaw, pitch, fps.ToArray(), rng, def.TeamId,
                        def.Activated, healthy, site, label, voices);

                    gunner.Pace(null);
                    built.Add(gunner);
                }
            }
        }
        return built.ToArray();
    }

    /// <summary>The pitch clamp, plain, and only when the axis is limited at all: the engine
    /// clamps only when both limits exist and differ, so an absent key (and min == max) is
    /// UNRESTRICTED, never locked.</summary>
    public static float ClampPitchDeg(float deg, TurretDef def) =>
        def.PitchRestricted ? Mathf.Clamp(deg, def.PitchMinDeg!.Value, def.PitchMaxDeg!.Value) : deg;

    /// <summary>The wrap-aware yaw clamp: the arc is a DIRECTED interval ([105,255] runs through
    /// 180; [-155,-5] is a different arc). The solved angle is tried as-is and at ±360; still
    /// outside, it snaps to whichever end stop is angularly NEARER, not the shortest-path one.
    /// ⚠ <c>[0,0]</c> (and an absent key) removes the limit entirely.</summary>
    public static float ClampYawDeg(float deg, TurretDef def)
    {
        if (!def.YawRestricted)
        {
            return deg;
        }
        float min = def.YawMinDeg!.Value;
        float max = def.YawMaxDeg!.Value;
        float a = Mathf.Wrap(deg, -180f, 180f);
        foreach (float candidate in stackalloc[] { a, a + 360f, a - 360f })
        {
            if (candidate >= min && candidate <= max)
            {
                return candidate;
            }
        }
        return AngularDistance(a, min) <= AngularDistance(a, max) ? min : max;
    }

    /// <summary>Barrel angles of a base-local direction: yaw about +Y from −Z, then pitch up.</summary>
    public static (float YawDeg, float PitchDeg) AnglesOfLocal(Vector3 dir)
    {
        var d = dir.Normalized();
        float pitch = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(d.Y, -1f, 1f)));
        float yaw = Mathf.Abs(d.X) < 1e-6f && Mathf.Abs(d.Z) < 1e-6f
            ? 0f
            : Mathf.RadToDeg(Mathf.Atan2(-d.X, -d.Z));
        return (yaw, pitch);
    }

    /// <summary>The inverse of <see cref="AnglesOfLocal"/>: RotY(yaw)·RotX(pitch) applied to −Z.</summary>
    public static Vector3 LocalDir(float yawDeg, float pitchDeg)
    {
        float y = Mathf.DegToRad(yawDeg);
        float p = Mathf.DegToRad(pitchDeg);
        return new Basis(Vector3.Up, y) * new Basis(Vector3.Right, p) * Vector3.Forward;
    }

    /// <summary>Mirrors <c>FlightController.WorldBlocksLine</c>'s exact call shape (world-layer
    /// mask, no exclusion) against whatever <see cref="IWorldQuery"/> a carried gunner was built
    /// with, so behaviour stays bit-identical to reading the host directly. Static, like the
    /// other decoded rules on this class, so <c>CSVM.Tests</c> can assert it against a synthetic
    /// <see cref="IWorldQuery"/> with no live node in the process.</summary>
    public static bool WorldBlocksLine(IWorldQuery world, Vector3 from, Vector3 to) =>
        world.Ray(from, to, CollisionLayers.World, null, out _);

    /// <summary>An emplacement's line-of-sight rule, as a query a suite can sweep bearing by
    /// bearing: the world-layer ray, blind to its first <see cref="MountSkirtM"/>, solid over
    /// everything past that except <paramref name="exclude"/>, which an emplacement fills with its
    /// own site subtree (docs/formats/turrets.md "Acquiring": the skirt clears a ring, not a gun).
    /// ⚠ Never pass the site's PARENT group. It holds a neighbouring gun on the same pad and a
    /// whole airbase around one, which are cover, and a hull ring's far side.</summary>
    public static bool WorldBlocksEmplacementLine(PhysicsDirectSpaceState3D space, Vector3 from,
        Vector3 to, Godot.Collections.Array<Rid>? exclude = null)
    {
        var span = to - from;
        float len = span.Length();
        if (len <= MountSkirtM)
        {
            return false;
        }
        // One query object for every turret, made on first use so the unit tests never build one;
        // every field the ray reads is assigned here. The hit dictionary is disposed (PERF-20).
        var query = _emplacementRay ??= new() { CollisionMask = CollisionLayers.World };
        query.From = from + span * (MountSkirtM / len);
        query.To = to;
        query.Exclude = exclude is { Count: > 0 } ? exclude : (_noExclude ??= new());
        using var hit = space.IntersectRay(query);
        return hit.Count > 0;
    }

    /// <summary>Fires each gun of <paramref name="guns"/> at <paramref name="share"/> of the rate <paramref name="refire"/> gives a
    /// plane's gun of its calibre, 0 for the gun's own rate. A gun with no calibre (flak) keeps its own. Returns the guns paced.</summary>
    public static int PaceAsPlaneGuns(IEnumerable<TurretController> guns, float share, IReadOnlyDictionary<string, float> refire)
    {
        int paced = 0;
        foreach (var gun in guns)
        {
            if (gun.Weapon.Caliber is not { } calibre || !refire.TryGetValue($"wep_{calibre}", out float seconds))
                continue;
            gun.Pace(share > 0f ? seconds / share : null);
            paced++;
        }

        return paced;
    }

    /// <summary>Writes the team the acquisition gate runs on, for the fan a zeppelin record's team
    /// performs across its airship, guns included. Returns whether the value moved.
    /// ⚠ The original also clears the gunner's target POINTER here (<c>FUN_004acb70</c>, the write
    /// at <c>0x004acb90</c>), so a now-friendly lock is not kept. This gunner holds no pointer and
    /// re-acquires every tick; the cached sight line is what does carry over, so it goes.</summary>
    public bool SetTeam(int team)
    {
        if (_team == team)
        {
            return false;
        }
        _team = team;
        _losNext = 0.0;              // the cached verdict was taken against the old team's target
        TargetPosition = default;
        Gate = TurretGate.NoTarget;
        return true;
    }

    /// <summary>The activation stand-in's hook (and, later, the real <c>WAKEUP_TURRETS</c>'):
    /// wakes a dormant emplacement. Logged by the caller, never silent.</summary>
    public void Wake() => SetActivated(true);

    /// <summary>Writes the awake gate directly, both ways, which is what the engine's subtree
    /// walk does to every turret standing on a node it visits (<c>ACTIVATED</c> is a plain byte
    /// on the turret, set to the walk's flag, so the same call both wakes and stows).</summary>
    public void SetActivated(bool activated) => Activated = activated;

    /// <summary>Divides the refire window by <paramref name="barrels"/>, for a mount whose <c>ai.zrd</c> row paces one barrel.</summary>
    public void SplitRefire(int barrels)
    {
        _refireMin /= barrels;
        _refireMax /= barrels;
    }

    /// <summary>Paces each barrel at a shot every <paramref name="seconds"/>, or at its <c>ai.zrd</c> row's own window on null.
    /// Barrels fire in turn, so a double turret's window is halved, as the original halves a twin turret slot's.</summary>
    public void Pace(float? seconds)
    {
        (_refireMin, _refireMax) = seconds is { } s ? (s, s) : (Def.FireRateMin, Def.FireRateMax);
        if (_site?.HasMeta(BarrelsMeta) == true)
        {
            SplitRefire(_site.GetMeta(BarrelsMeta).AsInt32());
        }
    }

    /// <summary>Fires <paramref name="rate"/> times as often, at <paramref name="scatter"/> times the scatter. <see cref="Def"/> is
    /// every gun of the row's, so the factors stay this gun's own.</summary>
    public void Crew(float rate, float scatter)
    {
        _refireMin /= rate;
        _refireMax /= rate;
        _scatter *= scatter;
    }

    /// <summary>One gunner tick: duty cycle, acquire, aim, slew, pose, fire. A dormant
    /// emplacement takes no tick at all, <c>ACTIVATED</c> gates tracking as well as fire.</summary>
    public void SimStep(float dt)
    {
        // Ahead of every gate: the voice must run down its lease on the ticks this gunner does not
        // fire, or a turret that stops shooting holds its loop for good.
        Voice?.Tick(dt);
        if (!Activated || !Alive)
        {
            Gate = Activated ? TurretGate.Dead : TurretGate.Asleep;
            return;
        }
        if (_host == null && dt > 0f)
        {
            // The decoded moving-platform estimate: difference own position across the frame,
            // discard implausible speeds (a teleporting anchor, the first frame in the tree).
            var here = WorldPosition;
            var vel = _hasLastPos ? (here - _lastPos) / dt : Vector3.Zero;
            _platformVel = vel.Length() <= MaxPlatformSpeed ? vel : _platformVel;
            _lastPos = here;
            _hasLastPos = true;
        }
        _windowLeft -= dt;
        if (_windowLeft <= 0f)
        {
            Attacking = !Attacking;
            _windowLeft = Attacking
                ? RandRange(Def.AttackMin, Def.AttackMax)
                : RandRange(Def.BoredMin, Def.BoredMax);
        }
        _fireIn -= dt;

        if (!AcquireTarget(out var targetPos, out var targetVel))
        {
            Gate = TurretGate.NoTarget;
            _acquisitionReported = null; // an empty field re-arms the warning, as a new target does
            return; // nothing in the detection field: hold the current pose
        }
        TargetPosition = targetPos;
        ReportAcquisition(targetPos);

        // The base frame the arcs are authored in: the yaw node's rest orientation on the host.
        var baseBasis = BaseBasis();
        var toBase = baseBasis.Transposed(); // inverse of an orthonormal basis
        var muzzlePos = Firepoints[_fpNext].GlobalPosition;

        var aimWorld = AimAt(Weapon, muzzlePos, targetPos, targetVel - PlatformVelocity, out bool solution, out float flight);
        if (aimWorld == Vector3.Zero)
        {
            return;
        }

        var solvedLocal = (toBase * aimWorld).Normalized();
        var (yawDeg, pitchDeg) = AnglesOfLocal(solvedLocal);
        var desired = LocalDir(ClampYawDeg(yawDeg, Def), ClampPitchDeg(pitchDeg, Def));
        SlewToward(desired, dt);
        ApplyNodePose();

        // Fire gates, in the original's order: awake spell, a led shot's intercept, the shot clock, ammo.
        // Then the cached line of sight, the 15° barrel-on-solution cone and the cannon's own line.
        if (!Attacking || !solution || _fireIn > 0f || Ammo <= 0)
        {
            Gate = !Attacking ? TurretGate.Bored
                : !solution ? TurretGate.NoSolution
                : _fireIn > 0f ? TurretGate.Reloading
                : TurretGate.NoAmmo;
            return;
        }
        if (TargetSource is FlightController && LineOfSightBlocked(targetPos))
        {
            Gate = TurretGate.Blocked;
            return;
        }
        if (BarrelLocal.Dot(solvedLocal) < FireGateCos || (Def.HoldsOutsideArc && desired.Dot(solvedLocal) < 0.9999f))
        {
            Gate = TurretGate.Slewing;
            return;
        }
        if (Weapon.IsCannon && CannonLineBlocked(muzzlePos, targetPos + (targetVel * flight)))
        {
            Gate = TurretGate.Blocked;
            return;
        }
        Gate = TurretGate.Firing;
        var fp = Firepoints[_fpNext];
        _fpNext = (_fpNext + 1) % Firepoints.Length; // round-robin, one muzzle per shot
        // INACCURACY perturbs the SHOT after the pose is written: the turret aims true and the
        // rounds spread. Same uniform-polar cone as the player assist's launch scatter.
        var dir = AimAssist.Scatter(aimWorld, Mathf.DegToRad(ScatterDeg), _rng);
        // A led round takes the platform's velocity, which its lead allows for. That velocity would carry any other round past
        // a target it was aimed straight at.
        var inherited = Weapon.IsCannon ? PlatformVelocity : Vector3.Zero;
        // ⚠ Pass team explicitly. A world emplacement has no seat's shooter id, so the shooter-id default
        // reads its rounds as neutral in the aim assist's ordnance candidate list. Its own rig rides
        // along as the round's owner. The hull it stands on does not, so a round can strike that hull.
        _pool.Spawn(Weapon, fp.GlobalTransform, inherited,
            _host?.PlayerIndex ?? RoundShooter, fp, dir, team: _team,
            ownerBodies: _host == null ? SiteColliderRids() : null);
        // A carried gunner's round belongs to the aeroplane carrying it, so it crosses the wire
        // with that aeroplane's own fire. A world emplacement has no host and reports nothing:
        // every machine runs the same emplacements.
        _host?.ReportWeaponFired(Weapon, fp.GlobalPosition, dir);
        if (_host == null && !_firstShotLogged)
        {
            _firstShotLogged = true; // verification breadcrumb: WHICH emplacements actually engage
            Log.Info("weapons", $"turret {Label}: engaging (first shot, team {_team})");
        }
        // ⚠ The voice is renewed, never restarted per round: restarting chaingun.wav at each
        // projectile keeps the ballistic rate but turns an audible firing spell into isolated shots
        // (docs/formats/turrets.md).
        Voice?.Renew(fp.GlobalPosition);
        Ammo--;
        ShotsFired++;
        _fireIn = RandRange(_refireMin, _refireMax);
    }

    /// <summary>Where the gun points, zero with the target on the muzzle. Only a <c>CANNON</c> weapon is led, against
    /// <paramref name="relVel"/>, the target's velocity relative to the platform, and <paramref name="flight"/> is that round's
    /// time to the target. Any other aims at the target's own position. <paramref name="solved"/> is false for a led target
    /// with no intercept, which holds the shot (docs/formats/turrets.md "Aiming").</summary>
    internal static Vector3 AimAt(WeaponDef weapon, Vector3 muzzle, Vector3 target, Vector3 relVel, out bool solved, out float flight)
    {
        flight = 0f;
        solved = !weapon.IsCannon;
        if (weapon.IsCannon && AimAssist.TryIntercept(muzzle, weapon.Velocity ?? ProjectilePool.DefaultVelocity, target, relVel, out var lead, out flight))
        {
            solved = true;
            return lead;
        }
        var bearing = target - muzzle;
        return bearing.LengthSquared() < 1e-6f ? Vector3.Zero : bearing.Normalized();
    }

    /// <summary>One candidate's cost, minimised: distance plus weight times 1200 (<c>0x004ac720</c>),
    /// plus the bias the picker <c>FUN_0041f9c0</c> adds, a vehicle's <c>target_bias</c> and 0 elsewhere.
    /// Pass the weight from <see cref="VehicleWeight"/>, <see cref="OrdnanceWeight"/> or 1.0
    /// (docs/org/targeting.md "The picker's cost").</summary>
    internal static float Cost(float distance, float weight, float bias = 0f) =>
        distance + weight * AiTargetRanking.WeightScale + bias;

    /// <summary>A vehicle candidate's weight: a human's 0.8 first, then a wingman's 1.4, else 1.0.</summary>
    internal static float VehicleWeight(bool human, bool wingman) =>
        human ? PlayerWeight : wingman ? WingmanWeight : 1f;

    /// <summary>Adds the collider RIDs of <paramref name="node"/> and everything under it to <paramref name="into"/>.</summary>
    internal static void CollectRids(Node? node, Godot.Collections.Array<Rid> into)
    {
        if (!GodotObject.IsInstanceValid(node))
        {
            return;
        }
        if (node is CollisionObject3D body)
        {
            into.Add(body.GetRid());
        }
        // By index: GetChildren() is an engine array per node (PERF-20).
        for (int i = 0, count = node.GetChildCount(); i < count; i++)
        {
            CollectRids(node.GetChild(i), into);
        }
    }

    /// <summary>The bodies a cast at <paramref name="target"/> ignores: the target's own, and
    /// <paramref name="own"/>, the caster's. An aircraft asks too (<see cref="FlightController.ShotLineBlocked"/>).
    /// ⚠ Good for one cast: every caster refills the one list, since a list per cast is an engine array to
    /// finalize (PERF-20). A structure or a hull is walked each time, because its death and injury stages
    /// swap parts.</summary>
    internal static Godot.Collections.Array<Rid>? BodiesHiddenFor(object? target, Godot.Collections.Array<Rid>? own)
    {
        var hidden = _hidden ??= new();
        hidden.Clear();
        switch (target)
        {
            case FlightController { Body: { } plane }:
                hidden.AddRange(plane.ExcludeSelf);
                break;
            case TurretController gun:
                hidden.AddRange(gun.SiteColliderRids());
                break;
            case DestructibleRegistry.Instance pool:
                CollectRids(pool.DamageNode, hidden);
                break;
            case SurfaceVehicle vessel:
                CollectRids(vessel.Body, hidden);
                break;
            default:
                return own; // a round in flight has no body
        }

        if (own != null)
        {
            hidden.AddRange(own);
        }

        return hidden;
    }

    /// <summary>This gunner's own rig: the collider RIDs under its site, collected once. Its rounds
    /// pass through them and its sight lines ignore them, as the original hides the turret's own node.
    /// ⚠ Never widen it to the site's PARENT. That group holds the rest of the hull, a second gun on
    /// the same pad or an airbase, and all of it blocks (docs/formats/turrets.md "Acquiring").</summary>
    internal Godot.Collections.Array<Rid> SiteColliderRids()
    {
        if (_siteColliders == null)
        {
            _siteColliders = new();
            CollectRids(_site, _siteColliders);
        }

        return _siteColliders;
    }

    /// <summary>Whether this gunner's own sight-line rule reads <paramref name="target"/> as
    /// blocked right now, uncached. Internal for the suite that proves a ground gun sees past its
    /// own rig and not past a stranger's.</summary>
    internal bool OwnSightLineBlocked(Vector3 target) => WorldRayBlocked(WorldPosition, target + Vector3.Up * 0.2f);

    private static ArmorGrade? ArmorOf(object? source) => source switch
    {
        DestructibleRegistry.Instance inst => inst.HullArmor,
        TurretController gun => gun.HullArmor,
        _ => null,
    };

    private static float AngularDistance(float a, float b) =>
        Mathf.Abs(Mathf.Wrap(a - b, -180f, 180f));

    private static float Uniform(RandomNumberGenerator rng, float min, float max) =>
        min >= max ? min : min + rng.Randf() * (max - min);

    // cs_name → Node3D over a subtree, trimmed: the shipped models carry at least one turret
    // node with a trailing space ('brigturret2 '), which an exact match would silently miss.
    private static Dictionary<string, Node3D> CollectNamedNodes(Node3D root)
    {
        var map = new Dictionary<string, Node3D>(StringComparer.OrdinalIgnoreCase);
        void Walk(Node node)
        {
            if (node is Node3D n3d && n3d.HasMeta(AnimRuntime.NameMeta))
            {
                map.TryAdd(n3d.GetMeta(AnimRuntime.NameMeta).AsString().Trim(), n3d);
            }
            foreach (var child in node.GetChildren())
            {
                Walk(child);
            }
        }
        Walk(root);
        return map;
    }

    private float RandRange(float min, float max) => Uniform(_rng, min, max);

    // The base frame the authored angles live in: the pose anchor's parent pose composed with
    // its rest rotation. The rig's rest orientations are airframe-aligned in the shipped models,
    // so this is also the frame the gameplay maths (gates, intercept decomposition) runs in.
    private Basis BaseBasis()
    {
        var anchor = YawNode ?? PitchNode;
        var restBasis = YawNode != null ? _yawRest.Basis : _pitchRest.Basis;
        var parentBasis = (anchor.GetParent() as Node3D)?.GlobalBasis ?? Basis.Identity;
        return (parentBasis * restBasis).Orthonormalized();
    }

    // The cheapest live hostile of the VehicleList, emplacement, mission-structure and round pools inside
    // DETECTION_RANGE, the range gate on true distance. Team rule gates the own plane and teammates.
    // A gasbag's 0.5 never applies: this picker admits none (docs/org/targeting.md "The picker's cost").
    // ⚠ Not the aircraft half of the vehicle list: the decoded picker walks the whole pool, which
    // holds AI ground and sea vehicles too. A hull is a candidate as the vessel it is, and must
    // never reach one by being registered as aircraft (docs/org/targeting.md).
    private bool AcquireTarget(out Vector3 pos, out Vector3 vel)
    {
        _scan.Clear();
        _pool.CollectVehicleList(_scan);
        var here = WorldPosition;
        var pick = new Pick { Cost = float.MaxValue };
        bool aircraftInReach = false;
        foreach (var c in _scan.Vehicles)
        {
            if (!Admits(c) || (_host != null && ReferenceEquals(c.Source, _host)))
            {
                continue;
            }
            float d = here.DistanceTo(c.Position);
            if (d > WeatherSight.Range(Def.DetectionRange, here.Y, c.Position.Y))
            {
                continue;
            }
            var fc = c.Source as FlightController;
            aircraftInReach |= fc != null;
            // A hull flies neither as a human nor as a wingman, and carries no def's target_bias here.
            pick.Offer(c, Cost(d, VehicleWeight(fc is { IsHumanPiloted: true }, fc?.Pilot?.Escort != null),
                fc?.Stats?.AiTargetBias ?? 0f));
        }

        // The aircraft-first preference, the same remake-only rule the aeroplane picker takes, so a
        // zeppelin's guns and the wingmen beside them go after the same enemies. A player's own
        // gunner keeps both classes, or it never shoots an objective in a dogfight.
        bool preferAircraft = AiTargetRanking.AircraftFirst && aircraftInReach;
        bool humanHost = _host is { IsHumanPiloted: true };
        if (!preferAircraft || humanHost)
        {
            // The emplacements, then the structures. The picker's second argument is 0.0 for a gun,
            // so neither pass adds a bias. No carried gun is an emplacement: the original keeps it off
            // this pass (docs/org/targeting.md "What a turret's candidate set holds").
            float weight = preferAircraft && humanHost ? HumanGunnerStructureClassWeight : 1f;
            _pool.CollectTurretEmplacements(_scan, _team);
            OfferPass(_scan.Turrets, here, weight, TurretDistanceTerm, ref pick, hullParts: true);
            _pool.CollectTurretStructures(_scan, _team);
            OfferPass(_scan.Structures, here, weight, 0f, ref pick, hullParts: true);
        }

        // A TARGETABLE round, last. It is no structure, so the aircraft-first preference leaves it in.
        _pool.CollectTargetableOrdnance(_scan);
        OfferPass(_scan.Ordnance, here, PrefersOrdnance ? OrdnanceWeight : 1f, 0f, ref pick);
        pos = pick.Position;
        vel = pick.Velocity;
        TargetSource = pick.Source;
        return pick.Cost < float.MaxValue;
    }

    // The liveness and team rule every pass applies, the hostility predicate the decoded picker runs on each pool.
    private bool Admits(in AimCandidate c) => c.Live && AimAssist.Hostile(_team, c.Team);

    // One later pass against the running best. The range gate reads the true distance and the
    // term adds after it, as the cost function orders them.
    private void OfferPass(List<AimCandidate> candidates, Vector3 here, float weight, float distanceTerm,
        ref Pick pick, bool hullParts = false)
    {
        Basis? toBase = null;
        foreach (var c in candidates)
        {
            float d = here.DistanceTo(c.Position);
            if (!Admits(c) || d > WeatherSight.Range(Def.DetectionRange, here.Y, c.Position.Y))
            {
                continue;
            }

            // A hull's gun against another hull. One that cannot pierce its gas bags, or whose CANNON sight test would hold its fire,
            // takes only a part in arc and sight. One that cannot pierce them takes an engine first, then a turret or cannon.
            float term = distanceTerm;
            if (hullParts && HullArmor != null && ArmorOf(c.Source) is { } armor)
            {
                bool pierces = ZeppelinDamage.MayDamageGasbag(Weapon, armor);
                if (!pierces || Weapon.IsCannon)
                {
                    toBase ??= BaseBasis().Transposed();
                    if (!InArc(toBase.Value * (c.Position - here)) || PartBlocked(c.Source!, c.Position))
                        continue;
                }
                if (!pierces && c.Source is not DestructibleRegistry.Instance { HullEngine: true })
                    term += ArmoredPartTerm;
            }

            pick.Offer(c, Cost(d + term, weight));
        }
    }

    // Whether a gas bag stands between this gun and a hull's part. For a CANNON gun any other body counts too, because its own sight
    // test would hold its fire. Each verdict is kept for PartSightRecheckS, so a part costs one ray a spell.
    private bool PartBlocked(object part, Vector3 at)
    {
        double now = Utils.GameClock.Current?.Time ?? 0.0;
        if (_partSight.TryGetValue(part, out var seen) && now < seen.Until)
            return seen.Blocked;
        bool blocked = false;
        var from = WorldPosition;
        float len = from.DistanceTo(at);
        if (len > MountSkirtM && _pool.Structures is { } registry && (YawNode ?? PitchNode).GetWorld3D()?.DirectSpaceState is { } space)
        {
            var query = _partRay ??= new() { CollisionMask = CollisionLayers.World };
            query.From = from + ((at - from) * (MountSkirtM / len));
            query.To = at;
            query.Exclude = BodiesHiddenFor(part, SiteColliderRids());
            using var hit = space.IntersectRay(query);
            blocked = hit.Count > 0 && (Weapon.IsCannon || registry.Resolve(hit["collider"].As<Node>()) is { Gasbag: true });
        }
        _partSight[part] = (now + PartSightRecheckS, blocked);
        return blocked;
    }

    // Whether the barrel, clamped to its arc, comes within the fire cone of a base-local direction.
    private bool InArc(Vector3 local)
    {
        if (local.LengthSquared() < 1e-6f)
            return true;
        var (yaw, pitch) = AnglesOfLocal(local);
        return LocalDir(ClampYawDeg(yaw, Def), ClampPitchDeg(pitch, Def)).Dot(local.Normalized()) >= FireGateCos;
    }

    // The WA-Turret dispatch site (docs/formats/combat-voice.md): one report per acquisition
    // episode, on the first tick this gunner both holds a human player and sees it. Losing that
    // target re-arms it, so a gunner tracking one player warns the flight once.
    // ⚠ Keep this sight line uncached. The fire path's cached verdict is stamped out of the RNG
    // stream that also draws the scatter. A refresh here would move every round this gun fires.
    private void ReportAcquisition(Vector3 targetPos)
    {
        if (TargetSource is not FlightController { IsHumanPiloted: true } player)
        {
            _acquisitionReported = null;
            return;
        }
        if (ReferenceEquals(player, _acquisitionReported) || SightLineBlocked(targetPos))
        {
            return;
        }
        _acquisitionReported = player;
        _pool.ReportTurretAcquisition(this, player);
    }

    // The original casts from the platform to 0.2 m above the target and caches the verdict for
    // a random 1–2 s. A failed test blocks firing. World geometry only,
    // another aircraft in the way is not cover. C9a widens it from the player to every aircraft.
    // ⚠ Never to an emplacement or structure: the cast ends inside the target's own body (#360).
    private bool LineOfSightBlocked(Vector3 targetPos)
    {
        double now = Utils.GameClock.Current?.Time ?? 0.0;
        if (now >= _losNext)
        {
            _losNext = now + RandRange(1f, 2f);
            _losBlocked = SightLineBlocked(targetPos);
        }
        return _losBlocked;
    }

    // The CANNON sight test (0x004ab115 to 0x004ab172, FUN_004a5850): the muzzle to the lead point, any target, blind to the
    // gun's own node and the target's. A verdict stands CannonSightRecheckS on one target, and a new target takes a fresh one.
    // ⚠ Hide the target's own bodies here: the line ends inside them.
    private bool CannonLineBlocked(Vector3 muzzle, Vector3 leadPoint)
    {
        double now = Utils.GameClock.Current?.Time ?? 0.0;
        if (now < _cannonNext && ReferenceEquals(TargetSource, _cannonTarget))
            return _cannonBlocked;
        (_cannonTarget, _cannonNext) = (TargetSource, now + CannonSightRecheckS);
        return _cannonBlocked = (_worldQuery ?? (_cannonQuery ??= new GodotWorldQuery(PitchNode)))
            .Ray(muzzle, leadPoint, CollisionLayers.World, BodiesHiddenFor(TargetSource, SiteColliderRids()), out _);
    }

    // The cast itself, either family's rule: a carried gunner reads the host's IWorldQuery seam,
    // an emplacement its own space with its rig excluded.
    private bool SightLineBlocked(Vector3 targetPos) => _worldQuery != null
        ? WorldBlocksLine(_worldQuery, WorldPosition, targetPos + Vector3.Up * 0.2f)
        : WorldRayBlocked(WorldPosition, targetPos + Vector3.Up * 0.2f);

    // FlightController.WorldBlocksLine's twin for a gunner with no host rig, against the space its
    // own node lives in. The exclusion is the site subtree, which is the gun's rig and nothing
    // else, whatever the site hangs off: a chapter can park a ground gun under a grouping node
    // rather than on the world root, and the hull a ring is bolted to is not in the site.
    private bool WorldRayBlocked(Vector3 from, Vector3 to) =>
        (YawNode ?? PitchNode).GetWorld3D()?.DirectSpaceState is { } space
        && WorldBlocksEmplacementLine(space, from, to, SiteColliderRids());

    // The bounded slew: the barrel chases the clamped aim direction at SlewRate per second,
    // renormalised each tick, snapping whole once one frame covers the turn. Same degenerate
    // guards as AimAssist.Tick, Slerp throws on (anti)parallel inputs.
    private void SlewToward(Vector3 desired, float dt)
    {
        float t = SlewRate * dt;
        if (t >= 1f)
        {
            BarrelLocal = desired;
            return;
        }
        float dot = BarrelLocal.Dot(desired);
        BarrelLocal = dot > 0.999f
            ? (BarrelLocal + (desired - BarrelLocal) * t).Normalized()
            : dot < -0.999f
                ? desired
                : BarrelLocal.Slerp(desired, t).Normalized();
    }

    // Writes the barrel pose onto the PARTS chain: yaw on the traverse ring, pitch on the gun,
    // or the combined rotation on the one node of the 2-element form.
    private void ApplyNodePose()
    {
        var (yawDeg, pitchDeg) = AnglesOfLocal(BarrelLocal);
        var yawB = new Basis(Vector3.Up, Mathf.DegToRad(yawDeg));
        var pitchB = new Basis(Vector3.Right, Mathf.DegToRad(pitchDeg));
        if (YawNode != null)
        {
            YawNode.Transform = new Transform3D(_yawRest.Basis * yawB, _yawRest.Origin);
            PitchNode.Transform = new Transform3D(_pitchRest.Basis * pitchB, _pitchRest.Origin);
        }
        else
        {
            PitchNode.Transform = new Transform3D(_pitchRest.Basis * yawB * pitchB, _pitchRest.Origin);
        }
    }

    // The running best over every pass. Every decoded pass compares with a strict <, so a tie keeps
    // the earlier pool's candidate.
    private struct Pick
    {
        public float Cost;
        public Vector3 Position;
        public Vector3 Velocity;
        public object? Source;

        public void Offer(in AimCandidate c, float cost)
        {
            if (cost < Cost)
            {
                Cost = cost;
                Position = c.Position;
                Velocity = c.Velocity;
                Source = c.Source;
            }
        }
    }
}
