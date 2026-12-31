using Godot;

namespace CSVM.Utils;

/// <summary><see cref="IRayQuery"/> over Godot's <c>DirectSpaceState</c>. It resolves the live
/// <see cref="World3D"/> at each call rather than caching it, since the wrapped node may be bound
/// before it joins the tree.</summary>
public class GodotRayQuery : IRayQuery
{
    // The keys of a space query's answer, each made once. A string indexes the dictionary through a
    // new finalisable Variant per read, and these queries run per aircraft, gun and round on each tick.
    internal static readonly Variant HitPosition = "position";
    internal static readonly Variant HitNormal = "normal";
    internal static readonly Variant HitCollider = "collider";
    internal static readonly Variant HitShape = "shape";

    // The empty exclusion assigned when a caller passes none, so clearing costs no wrapper either.
    private protected readonly Godot.Collections.Array<Rid> NoExclude = new();

    private readonly Node3D _node;

    // One query object, reused across calls rather than made fresh at each one. It is a finalizable
    // Godot wrapper, and a ray per aircraft probe per tick sets that rate (docs/verification.md PERF-20).
    // ⚠ Every field a call reads must be assigned on that call. A value left from the previous one is
    // silently still in force.
    private readonly PhysicsRayQueryParameters3D _ray = new();

    public GodotRayQuery(Node3D node) => _node = node;

    // The space the wrapped node stands in, null before it has one.
    private protected PhysicsDirectSpaceState3D? Space => _node.GetWorld3D()?.DirectSpaceState;

    public bool Ray(Vector3 from, Vector3 to, uint mask, Godot.Collections.Array<Rid>? exclude,
        out RayReport report)
    {
        report = default;
        var space = Space;
        if (space == null)
            return false;
        _ray.From = from;
        _ray.To = to;
        _ray.CollisionMask = mask;
        _ray.Exclude = exclude ?? NoExclude;
        // Disposed, not left to the finalizer: one per aircraft probe per tick (PERF-20).
        using var hit = space.IntersectRay(_ray);
        if (hit.Count == 0)
            return false;
        report = new RayReport(
            (Vector3)hit[HitPosition], (Vector3)hit[HitNormal], hit[HitCollider].Obj as Node);
        return true;
    }
}
