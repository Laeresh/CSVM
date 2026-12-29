using System.Collections.Generic;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>The only adapter over Godot's <c>DirectSpaceState</c> for an airframe's parts. The ray half is
/// <see cref="GodotRayQuery"/>'s, which also resolves the live space at each call.</summary>
public sealed class GodotWorldQuery : GodotRayQuery, IWorldQuery
{
    // GetRestInfo's own keys beside the ray's (GodotRayQuery).
    private static readonly Variant RestPoint = "point";
    private static readonly Variant RestColliderId = "collider_id";

    // One query object, reused across calls rather than made fresh at each one. It is a finalizable Godot
    // wrapper, and the per-part sweep every physics tick sets that rate (docs/verification.md PERF-20).
    // ⚠ Every field a call reads must be assigned on that call. A value left from the previous one is
    // silently still in force. Reuse is safe because the intersect calls below are native and cannot
    // re-enter this class. The ray holds an object of its own, so one issued between two sweep parts
    // disturbs nothing.
    private readonly PhysicsShapeQueryParameters3D _shape = new();

    public GodotWorldQuery(Node3D node)
        : base(node)
    {
    }

    /// <summary>Lets the queries see every shape shown or added since the last physics tick. The server
    /// queues such a shape until its next tick, and the wall clock sets the ticks. A fixed-step session
    /// therefore calls this ahead of each step. Freeing any RID empties that queue.</summary>
    public static void FlushQueuedShapes() => PhysicsServer3D.FreeRid(PhysicsServer3D.SphereShapeCreate());

    public bool Sweep(IReadOnlyList<PlaneCollider.Part> parts, Transform3D baseTransform, Vector3 motion,
        uint mask, Godot.Collections.Array<Rid>? exclude, out SweepReport report)
    {
        report = default;
        var space = Space;
        if (space == null)
            return false;

        float mLen = motion.Length();
        var normal = mLen > 1e-6f ? -motion / mLen : Vector3.Up;
        var contact = baseTransform.Origin + motion;
        float stopFrac = 1f;
        string part = "";
        string hitName = "";
        Node? hitBody = null;
        bool hit = false;
        foreach (var p in parts)
        {
            var query = _shape;
            query.Shape = p.Shape;
            query.Transform = baseTransform * p.Local;
            query.Motion = motion;
            query.CollisionMask = mask;
            query.Exclude = exclude ?? NoExclude;
            var cast = space.CastMotion(query); // [safe, unsafe] fractions; [1,1] = clear
            if (cast[0] >= 1f || cast[0] >= stopFrac)
                continue;
            hit = true;
            stopFrac = cast[0];
            part = p.Name;
            // Slightly PAST the first-overlap pose: at exactly cast[1] GetRestInfo can come back
            // empty, leaving the wrong head-on fallback normal on what was really a shallow graze.
            query.Transform = query.Transform.Translated(
                motion * cast[1] + (mLen > 1e-6f ? motion / mLen * 0.05f : Vector3.Zero));
            query.Motion = Vector3.Zero;
            using var rest = space.GetRestInfo(query);
            if (rest.Count > 0)
            {
                contact = (Vector3)rest[RestPoint];
                normal = (Vector3)rest[HitNormal];
                hitBody = GodotObject.InstanceFromId((ulong)rest[RestColliderId]) as Node;
                hitName = hitBody != null ? $"{hitBody.GetParent()?.Name}/{hitBody.Name}" : "world";
            }
            else
            {
                contact = (baseTransform * p.Local).Origin + motion * cast[1];
                normal = mLen > 1e-6f ? -motion / mLen : Vector3.Up;
                hitBody = null;
                hitName = "world";
            }
        }
        report = new SweepReport(stopFrac, contact, normal, part, hitBody, hitName);
        return hit;
    }

    public bool Overlaps(IReadOnlyList<PlaneCollider.Part> parts, Transform3D pose, uint mask,
        Godot.Collections.Array<Rid>? exclude)
    {
        var space = Space;
        if (space == null)
            return false;
        foreach (var p in parts)
        {
            var query = _shape;
            query.Shape = p.Shape;
            query.Transform = pose * p.Local;
            query.Motion = Vector3.Zero;
            query.CollisionMask = mask;
            query.Exclude = exclude ?? NoExclude;
            // One hit is enough, this only asks whether the box is free.
            var hits = space.IntersectShape(query, 1);
            using var hitsCore = (Godot.Collections.Array)hits; // the typed array is not disposable itself
            if (hits.Count > 0)
                return true;
        }

        return false;
    }
}
