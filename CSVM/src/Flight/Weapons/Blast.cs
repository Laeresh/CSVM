using System;
using System.Collections.Generic;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>What a burst does to the bodies round it, for the <see cref="ProjectilePool"/> that owns it. The struck
/// body takes the full figure, and every aircraft and world body in the radius its falloff share, unless something
/// covers it. SONIC and FLASH run the disabling pass instead. Decode: docs/org/ordnanceTypes.md, "Half two, the
/// splash". It reads the pool's aircraft and world, and holds the sinks that callers set on the pool.</summary>
internal sealed class Blast
{
    /// <summary><see cref="ProjectilePool.DamageSink"/>.</summary>
    public System.Func<Node?, float, bool>? DamageSink;

    /// <summary><see cref="ProjectilePool.ShooterDamageSink"/>.</summary>
    public System.Func<Node?, float, int, bool>? ShooterDamageSink;

    /// <summary><see cref="ProjectilePool.WorldDamageGate"/>.</summary>
    public System.Func<Node?, WeaponDef, int, bool>? WorldDamageGate;

    /// <summary><see cref="ProjectilePool.StrikeSink"/>.</summary>
    public System.Func<Node, WeaponDef, bool, Vector3, Vector3, Vector3, int, bool>? StrikeSink;

    /// <summary><see cref="ProjectilePool.WashSink"/>.</summary>
    public System.Action<int, Color, float, float, float>? WashSink;

    // The raw candidate ceiling of the sphere query, well above anything a chapter packs into
    // one blast radius; the behavioural limit is MaxBlastTargets below.
    private const int MaxBlastBodies = 4096;
    // The original's splash gather (FUN_004cb420) writes into a 32-entry hit buffer, so a burst damages at most 32
    // objects. It logs "Database intersections array is full" for every candidate past that. Which 32 is grid-walk
    // order there; here it is the nearest 32, so the cap drops the farthest and weakest hits. ⚠ Never discard a
    // capped blast silently: the log line names the weapon, the burst and how many candidates were dropped.
    private const int MaxBlastTargets = 32;
    // The cover ray starts this far off the struck surface along its normal. A burst on a wall's face then does not
    // read that wall as cover for its own side. A target behind the wall still finds it in the way.
    private const float CoverRayLift = 0.1f;
    // The disabling wash's start delay (FUN_004b9bc0's SONIC/FLASH branch passes 1.0 s to
    // FUN_0042e9d0 as its first argument), during which nothing paints.
    private const float DisablingWashStartDelay = 1f;

    // The disabling wash's colours (docs/org/ordnanceTypes.md "SONIC and FLASH"): red for SONIC,
    // white for FLASH.
    private static readonly Color SonicWashColour = new(1f, 0f, 0f);
    private static readonly Color FlashWashColour = new(1f, 1f, 1f);
    // The reset value for a query's Exclude, shared and never mutated.
    private static readonly Godot.Collections.Array<Rid> NoExclude = new();
    // Nearest-first order for the splash gather, so the 32 cap drops the farthest hits.
    private static readonly Comparison<BlastCandidate> ByDistance =
        (a, b) => a.DistanceSq.CompareTo(b.DistanceSq);

    // The pool as a node, for its world, and its registered aircraft bodies.
    private readonly Node3D _pool;
    private readonly List<IAircraftBody> _aircraft;
    private readonly SphereShape3D _proximitySphere = new();
    // The destructible blast sphere stays world-masked on purpose: planes never enter the
    // destructible DamageSink. The aircraft halves of fuse and blast run off the registered
    // `_aircraft` list instead (ProjectilePool.ProximityFuseTriggered / GatherAircraftCandidates), never this query.
    private readonly PhysicsShapeQueryParameters3D _proximityQuery = new() { CollisionMask = CollisionLayers.World };
    private readonly Godot.Collections.Array<Rid> _blastExclude = new(); // NearestBlastPoint's, refilled per call
    // The splash occlusion ray (C11): world geometry is cover, aircraft are not. The original casts through its whole
    // intersect database, and whether aircraft nodes are in it was not settled. Our hulls live on their own query
    // layer, so a plane between a burst and its victim shields nothing here.
    private readonly PhysicsRayQueryParameters3D _coverRay = new() { CollisionMask = CollisionLayers.World };
    // The cover ray's one-entry exclusion, reused across casts rather than built per candidate.
    private readonly Godot.Collections.Array<Rid> _coverExclude = new();
    private readonly List<BlastCandidate> _blastCandidates = new();
    // The world objects one burst has already dealt a share to, by instance id. Godot object identity is a native
    // pointer, so the id is the safe key. Reset per burst.
    private readonly HashSet<ulong> _blastGroups = new();
    // Local bounds per collision shape (BlastCentre), read once off the physics server. A chapter trimesh's face
    // array is large and shared across every instance of its mesh.
    private readonly Dictionary<Rid, Aabb> _shapeBounds = new();

    private int _disablingLogged;                // sonic/flash victim breadcrumb, first 8

    public Blast(Node3D pool, List<IAircraftBody> aircraft)
    {
        _pool = pool;
        _aircraft = aircraft;
    }

    /// <summary>The splash share at a squared surface distance: <c>1 − d² / IMPACT_PROXIMITY²</c>, applied to both
    /// damage pools. Decode: <c>FUN_005acac0</c>, docs/org/ordnanceTypes.md "Half two, the splash". It is quadratic
    /// in distance, so 0.75 at half the radius where a linear curve gives 0.5. A burst that engulfs its target passes
    /// a distance of 0. The engine stores the squared radius at weapon <c>+0x40</c>, <see
    /// cref="WeaponDef.ImpactProximitySqM"/> here.</summary>
    public static float Falloff(float distanceSq, float radiusSq) =>
        radiusSq > 0f ? Mathf.Clamp(1f - distanceSq / radiusSq, 0f, 1f) : 0f;

    /// <summary>The same curve in plain metres, for a caller holding a distance rather than its
    /// square: full at the surface, zero at the authored radius.</summary>
    public static float Share(float fullDamage, float radius, float distance) =>
        fullDamage * Falloff(distance * distance, radius * radius);

    /// <summary>Whether this weapon is one of the four no-damage types: <c>SONIC</c>, <c>FLASH</c>, <c>BEEPER</c>,
    /// <c>TANGLER</c>. Their hit-side branch zeroes the damage pair for an aircraft victim. The authored figures
    /// never reach a plane's ledger, whatever they say. World bodies are not under that branch and still take the
    /// (authored-zero) pair.</summary>
    public static bool AircraftDamageDiscarded(WeaponDef weapon) =>
        weapon.Sonic || weapon.Flash || weapon.BeeperTime != null || weapon.Tangler != null;

    // The detonation's damage (FUN_005aca30 then FUN_005acac0). The struck body takes the full figure. Then every
    // candidate inside IMPACT_PROXIMITY takes its falloff share, nearest first, cover-tested, at most 32 of them.
    // Planes and destructibles share one gather and one cap because the original's hit buffer holds both. Planes are
    // struck through their own part model and destructibles through DamageSink, and neither is ever handed to the
    // other's path.
    public void Deal(WeaponDef weapon, in ImpactOutcome outcome, Vector3 point, Vector3 normal,
        Node? struck, int shooter, int team, Godot.Collections.Array<Rid>? owner = null, Vector3 velocity = default)
    {
        float fullDamage = outcome.Damage;
        float radius = outcome.BlastRadius;

        // The F18 zeppelin gate, per struck body: a refused body takes no damage while the
        // impact effect/sound above played normally.
        bool Gated(Node? body) => WorldDamageGate != null && !WorldDamageGate(body, weapon, team);
        bool Sink(Node? body, float damage) =>
            ShooterDamageSink != null ? ShooterDamageSink(body, damage, shooter) : DamageSink!(body, damage);
        void Strike()
        {
            bool passes = !Gated(struck);
            if (struck != null && fullDamage > 0f)
                StrikeSink?.Invoke(struck, weapon, passes, point, normal, velocity, shooter);
            if (passes)
                Sink(struck, fullDamage);
        }

        if (!outcome.HasBlastDamage)
        {
            if (DamageSink != null && fullDamage > 0f)
                Strike();
            return;
        }

        // The ray contact is the detonation centre, even when the collider's transform origin is far away (large
        // chapter meshes). So preserve full direct-hit damage and exclude the body below.
        if (DamageSink != null && struck != null)
            Strike();

        // The falloff denominator is the engine's stored square (weapon +0x40), never a root of
        // the authored radius taken here.
        float radiusSq = weapon.ImpactProximitySqM ?? radius * radius;
        var space = _pool.GetWorld3D()?.DirectSpaceState;
        _blastCandidates.Clear();
        // A no-damage type's aircraft half is its own branch (Disable, the tag, the cloud). It is never a scaled zero
        // through the ledger, which would still flash "HIT" and wake the AI.
        if (!AircraftDamageDiscarded(weapon))
            GatherAircraftCandidates(point, radiusSq, shooter);
        if (space != null && DamageSink != null)
            GatherWorldCandidates(space, point, radius, struck, owner);
        _blastCandidates.Sort(ByDistance);

        // One share per world OBJECT, not per collider body. The original's hit buffer holds one entry per node, and
        // SceneBuilder splits a node into a body per surface class and soil. The struck node took the full figure
        // already, so its siblings are spent with it.
        _blastGroups.Clear();
        if (struck != null)
            _blastGroups.Add(Mech3.Scene.WorldCollision.OwnerOf(struck).GetInstanceId());

        // A rocket fused beside its target strikes no body, so the nearest part it costs something stands for the hit.
        bool told = struck != null;
        int accepted = 0;
        for (int i = 0; i < _blastCandidates.Count; i++)
        {
            if (accepted == MaxBlastTargets)
            {
                Log.Info("weapons", $"blast limit: {weapon.Id} burst at ({point.X:0},{point.Y:0},{point.Z:0}) had {_blastCandidates.Count} targets inside {radius:0.#} m; the nearest {MaxBlastTargets} took damage and {_blastCandidates.Count - i} were dropped (the original's 32-entry hit buffer)");
                break;
            }
            var c = _blastCandidates[i];
            // Nearest-first order makes the kept share the nearest body's. The object is decided here: a covered
            // nearest body drops it rather than deferring to a sibling.
            if (c.Plane == null && c.Body != null
                && !_blastGroups.Add(Mech3.Scene.WorldCollision.OwnerOf(c.Body).GetInstanceId()))
                continue;
            if (space != null && BlastCovered(space, point, normal, c))
                continue;
            float share = Falloff(c.DistanceSq, radiusSq);
            if (c.Plane != null)
                c.Plane.TakeProjectileHit(weapon, c.NearPoint, c.ShapeIdx, shooter, damageScale: share);
            else if (share > 0f && !Gated(c.Body))
            {
                told = told || (c.DistanceSq > 0f && StrikeSink?.Invoke(c.Body!, weapon, true, c.NearPoint, (point - c.NearPoint).Normalized(), velocity, shooter) == true);
                Sink(c.Body, fullDamage * share);
            }
            accepted++;
        }
        _blastCandidates.Clear();
    }

    // The SONIC/FLASH hit against every aircraft the burst reaches. The gather, cover test and 32
    // cap are the blast's. The original hands each splash entry to FUN_004b9bc0, whose branch runs
    // FUN_0042e840 on the entry's squared surface distance. The victim's kind then decides: a
    // human's pane gets the wash, an AI pilot the stun, and neither takes a point of damage. The
    // shooter is a candidate here because the original's self-hit guard stands below the no-damage
    // arms. A pilot is flashed and deafened by their own burst, and only the damage pair is exempt.
    public void Disable(WeaponDef weapon, Vector3 point, Vector3 normal, int shooter)
    {
        float radiusSq = weapon.ImpactProximitySqM ?? 0f;
        if (radiusSq <= 0f)
            return;
        var space = _pool.GetWorld3D()?.DirectSpaceState;
        _blastCandidates.Clear();
        GatherAircraftCandidates(point, radiusSq, shooter, includeShooter: true);
        _blastCandidates.Sort(ByDistance);
        int accepted = 0;
        for (int i = 0; i < _blastCandidates.Count && accepted < MaxBlastTargets; i++)
        {
            var c = _blastCandidates[i];
            if (space != null && BlastCovered(space, point, normal, c))
                continue;
            accepted++;
            var rig = c.Plane!.Rig;
            float facing = DisablingIntensity.FacingDot(rig.NoseDirection, rig.WorldPosition, point);
            if (!DisablingIntensity.TryResolve(c.DistanceSq, radiusSq, weapon.Flash, facing,
                    out float intensity, out float stunSeconds))
                continue;
            bool applied;
            if (rig.IsHumanPiloted)
            {
                stunSeconds *= weapon.Sonic ? rig.Bonus.SonicSeconds : rig.Bonus.FlashSeconds;
                WashSink?.Invoke(rig.PlayerIndex, weapon.Sonic ? SonicWashColour : FlashWashColour,
                    intensity, stunSeconds, DisablingWashStartDelay);
                applied = WashSink != null;
            }
            else
            {
                applied = rig.TryStunPilot(stunSeconds);
            }
            if (_disablingLogged < 8)
            {
                _disablingLogged++;
                Log.Info("weapons", $"disabling hit: {weapon.Id} on P{rig.PlayerIndex + 1} at {Mathf.Sqrt(c.DistanceSq):0.#} m intensity {intensity:0.00} for {stunSeconds:0.0} s ({(rig.IsHumanPiloted ? "wash" : "stun")}{(applied ? "" : ", no taker")})");
            }
        }
        _blastCandidates.Clear();
    }

    /// <summary>The splash cover test itself, which the census and the damage path share (INSTR-3). It names what it
    /// met, so an instrument reports the occluder rather than a bare verdict. Its decode sits on <see
    /// cref="BlastCovered"/>, the damage path's entry. <paramref name="cover"/> can be null on a hit whose collider
    /// is not a node.</summary>
    internal bool CoverBetween(PhysicsDirectSpaceState3D space, Vector3 point, Vector3 normal,
        Vector3 centre, Rid candidate, out Node? cover)
    {
        cover = null;
        var from = point + normal * CoverRayLift;
        if (from.DistanceSquaredTo(centre) <= 1e-6f)
            return false;
        _coverRay.From = from;
        _coverRay.To = centre;
        _coverExclude.Clear();
        _coverExclude.Add(candidate);
        _coverRay.Exclude = _coverExclude;
        using var hit = space.IntersectRay(_coverRay);
        _coverRay.Exclude = NoExclude;
        if (hit.Count == 0)
            return false;
        cover = hit["collider"].Obj as Node;
        return true;
    }

    /// <summary>The production splash gather and the production cover ray over one burst, dealing
    /// no damage: what a burst at <paramref name="point"/> reaches and what stops the rest. The
    /// aircraft half is deliberately absent, since a census over world geometry has no roster.
    /// </summary>
    internal void CoverCensus(PhysicsDirectSpaceState3D space, Vector3 point, Vector3 normal,
        float radius, List<CoverRow> into)
    {
        _blastCandidates.Clear();
        GatherWorldCandidates(space, point, radius, struck: null);
        _blastCandidates.Sort(ByDistance);
        foreach (var c in _blastCandidates)
        {
            bool covered = CoverBetween(space, point, normal, c.Centre, c.Rid, out var cover);
            into.Add(new CoverRow(c.Body, c.Centre, Mathf.Sqrt(c.DistanceSq),
                covered ? cover : null, covered));
        }

        _blastCandidates.Clear();
    }

    // A shape's local bounds from the server's own data (the same read ColliderOverlay makes for the clutter bodies).
    // A kind this does not read (a heightmap, a world boundary) reports a zero box at the shape origin and never
    // errors. The cover ray then aims at the shape's placement rather than the body's.
    private static Aabb ShapeBounds(Rid shapeRid)
    {
        var data = PhysicsServer3D.ShapeGetData(shapeRid);
        switch (PhysicsServer3D.ShapeGetType(shapeRid))
        {
            case PhysicsServer3D.ShapeType.Box:
                var half = data.AsVector3();
                return new Aabb(-half, half * 2f);
            case PhysicsServer3D.ShapeType.Sphere:
                float r = data.AsSingle();
                return new Aabb(new Vector3(-r, -r, -r), new Vector3(2f * r, 2f * r, 2f * r));
            case PhysicsServer3D.ShapeType.Capsule:
            case PhysicsServer3D.ShapeType.Cylinder:
                var dims = data.AsGodotDictionary();
                float rad = dims["radius"].AsSingle();
                float halfH = dims["height"].AsSingle() * 0.5f;
                return new Aabb(new Vector3(-rad, -halfH, -rad), new Vector3(2f * rad, 2f * halfH, 2f * rad));
            case PhysicsServer3D.ShapeType.ConvexPolygon:
                return PointBounds(data.AsVector3Array());
            case PhysicsServer3D.ShapeType.ConcavePolygon:
                return PointBounds(data.AsGodotDictionary()["faces"].AsVector3Array());
            default:
                return new Aabb();
        }
    }

    private static Aabb PointBounds(Vector3[] points)
    {
        if (points.Length == 0)
            return new Aabb();
        var box = new Aabb(points[0], Vector3.Zero);
        for (int i = 1; i < points.Length; i++)
            box = box.Expand(points[i]);
        return box;
    }

    private void ConfigureSphereQuery(float radius, Vector3 point)
    {
        _proximitySphere.Radius = radius;
        _proximityQuery.Shape = _proximitySphere;
        _proximityQuery.Transform = new Transform3D(Basis.Identity, point);
        _proximityQuery.Motion = Vector3.Zero;
    }

    // ⚠ The centre the cover ray aims at is the struck shape's BOUNDS centre off the physics server, never a node
    // origin. A chapter mesh node's origin sits at the world origin or at ground level. A ray to ground level ends ON
    // the terrain, so every building reads as covered. A clutter region body's shapes have no CollisionShape3D owner
    // at all (Clutter.BuildSolidCollision), so ShapeFindOwner and ShapeOwnerGetTransform error on it and return
    // identity. The server knows every shape and its body-local placement either way.
    private Vector3 BlastCentre(Node3D body, Rid rid, int shapeIndex, Vector3 fallback)
    {
        if (shapeIndex < 0 || shapeIndex >= PhysicsServer3D.BodyGetShapeCount(rid))
            return fallback;
        var shapeRid = PhysicsServer3D.BodyGetShape(rid, shapeIndex);
        if (!_shapeBounds.TryGetValue(shapeRid, out var bounds))
            _shapeBounds[shapeRid] = bounds = ShapeBounds(shapeRid);
        var placement = body.GlobalTransform * PhysicsServer3D.BodyGetShapeTransform(rid, shapeIndex);
        return placement * bounds.GetCenter();
    }

    // ⚠ Measure splash falloff to the nearest point on the neighbour's OWN collision shape, never its transform
    // origin. From its origin a large body (a zeppelin gasbag, a long building mesh) soaks less splash than a small
    // one. It soaks none at all if that origin sits outside the sweep sphere. Falls back to the shape's bounds centre
    // only as a defensive case; IntersectShape already found an overlap.
    private Vector3 NearestBlastPoint(PhysicsDirectSpaceState3D space, Vector3 center, float radius,
        Node3D body, Rid bodyRid, Godot.Collections.Array<Godot.Collections.Dictionary> hits, int shapeIndex)
    {
        // Reused per call: the Exclude setter copies the RIDs native-side, so clearing is safe.
        var exclude = _blastExclude;
        exclude.Clear();
        foreach (var hit in hits)
        {
            var rid = (Rid)hit["rid"];
            if (rid != bodyRid)
                exclude.Add(rid);
        }
        ConfigureSphereQuery(radius, center);
        _proximityQuery.Exclude = exclude;
        using var rest = space.GetRestInfo(_proximityQuery);
        _proximityQuery.Exclude = NoExclude;
        return rest.Count > 0 ? (Vector3)rest["point"] : BlastCentre(body, bodyRid, shapeIndex, body.GlobalPosition);
    }

    // Every registered flying plane inside the radius, never one out of play or racing, and never the
    // shooter's own on the damage pass. The fuse's roster-walk caveat applies. Each is measured to
    // the nearest point on its collision boxes (0 inside, the engulf clamp). The hit lands at that
    // box, so part mapping and kill attribution run the direct-hit path. ⚠ Keep the damage pass's
    // shooter exemption here. The original guards it one level lower, BELOW the no-damage arms,
    // which is why the disabling pass asks for the shooter back (docs/org/ordnanceTypes.md).
    private void GatherAircraftCandidates(Vector3 point, float radiusSq, int shooter, bool includeShooter = false)
    {
        foreach (var plane in _aircraft)
        {
            if ((plane.PlayerIndex == shooter && !includeShooter) || !plane.Rig.Shootable)
                continue;
            int shapeIdx = plane.NearestShape(point, out float distance, out var nearPoint);
            if (shapeIdx < 0 || distance * distance >= radiusSq)
                continue;
            _blastCandidates.Add(new BlastCandidate
            {
                Plane = plane,
                Rid = plane.Node.GetRid(),
                ShapeIdx = shapeIdx,
                NearPoint = nearPoint,
                Centre = plane.Node.GlobalPosition,
                DistanceSq = distance * distance,
            });
        }
    }

    // Every world body the blast sphere overlaps except the struck one and the round's own owner
    // bodies. Each scores from the nearest point on its own collision shape (NearestBlastPoint). The
    // struck body's contact point is the burst, so its own share is the full figure already dealt.
    // Sparing the owner is a remake-only rule. The original's gather hides the round's own node, never
    // the gun's, so its flak can splash the gun that fired it (docs/org/ordnanceTypes.md).
    private void GatherWorldCandidates(PhysicsDirectSpaceState3D space, Vector3 point, float radius,
        Node? struck, Godot.Collections.Array<Rid>? owner = null)
    {
        ConfigureSphereQuery(radius, point);
        var hits = space.IntersectShape(_proximityQuery, MaxBlastBodies);
        // The typed array is not disposable itself; its untyped core is the finalizable wrapper.
        using var hitsCore = (Godot.Collections.Array)hits;
        if (hits.Count == MaxBlastBodies)
            Log.Warn("weapons", $"blast query reached {MaxBlastBodies} bodies at radius {radius:0.##} m");
        foreach (var hit in hits)
        {
            var body = hit["collider"].Obj as Node;
            if (body == struck || body is not Node3D body3D)
                continue;
            var rid = (Rid)hit["rid"];
            if (owner != null && owner.Contains(rid))
                continue;
            int shapeIndex = hit["shape"].AsInt32();
            var nearPoint = NearestBlastPoint(space, point, radius, body3D, rid, hits, shapeIndex);
            _blastCandidates.Add(new BlastCandidate
            {
                Body = body,
                Rid = rid,
                ShapeIdx = shapeIndex,
                NearPoint = nearPoint,
                Centre = BlastCentre(body3D, rid, shapeIndex, nearPoint),
                DistanceSq = nearPoint.DistanceSquaredTo(point),
            });
        }
    }

    // The occlusion test (FUN_004cb420 under FUN_005aca30's occlusion flag): a ray from the burst to the candidate's
    // centre, the candidate itself excluded. Anything it meets on the way is cover. The origin is lifted off the
    // struck surface along its normal (CoverRayLift). So the wall the round hit covers what stands behind it and is
    // transparent to its own side. A fuse or range burst in the air has no normal and no lift.
    private bool BlastCovered(PhysicsDirectSpaceState3D space, Vector3 point, Vector3 normal,
        in BlastCandidate c) =>
        CoverBetween(space, point, normal, c.Centre, c.Rid, out _);

    // One splash candidate: a registered plane (Plane set, its nearest hull box) or a world body the blast sphere
    // overlaps (Body set). DistanceSq is the squared distance from the burst to the candidate's own surface. Centre
    // is where the cover ray aims: a plane's position, or a world body's struck-shape bounds centre (BlastCentre).
    private struct BlastCandidate
    {
        public IAircraftBody? Plane;
        public Node? Body;
        public Rid Rid;
        public int ShapeIdx;
        public Vector3 NearPoint;
        public Vector3 Centre;
        public float DistanceSq;
    }

    /// <summary>One row of <see cref="CoverCensus"/>, for a world body the burst sphere overlapped. <c>Centre</c> is
    /// where the cover ray aimed, and <c>Distance</c> runs from the burst to the surface. <c>Cover</c> is the node
    /// that stopped the ray, null when the body is clear or the cover has no node.</summary>
    internal readonly record struct CoverRow(Node? Body, Vector3 Centre, float Distance,
        Node? Cover, bool Covered);
}
