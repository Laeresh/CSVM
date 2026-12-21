using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Session.World;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// The career's one height rule for a flown hull, measured in the built world. It reads the air under the keel along the
/// route (<see cref="Keel"/>). Then it asks the lift to <see cref="CareerTunes.HullClearance"/> (<see cref="Rise"/>).
/// The director raises each flown hull by it, and <c>career-zeppelin-heights</c> measures the same way.
/// </summary>
public static class KeelClearance
{
    /// <summary>The metres between the keel's rays along a leg.</summary>
    public const float Step = 20f;

    /// <summary>The rise the rule asks of a hull flying <paramref name="net"/> raised by <paramref name="lift"/>, never below 0.
    /// Its keel then clears what <paramref name="under"/> finds beneath the route by <paramref name="clearance"/>.
    /// <paramref name="box"/> is the hull's drawn extent in its own frame.</summary>
    public static float Rise(AiNet net, Aabb box, Func<Vector3, (float Top, string What)> under, float clearance, float lift = 0f) =>
        MathF.Max(0f, clearance - Keel(net, box, under, lift).Clearance);

    /// <summary>The lowest air under the keel of a hull flying <paramref name="net"/> raised by <paramref name="lift"/>. It comes
    /// with where it is and what <paramref name="under"/> names there. <paramref name="box"/> is the hull's extent in its own frame. Rays fall across
    /// the beam every <see cref="Step"/> metres of each straight leg and half a hull past its ends. A net of one node is its own leg.</summary>
    public static (float Clearance, Vector3 At, string What) Keel(AiNet net, Aabb box, Func<Vector3, (float Top, string What)> under, float lift = 0f)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(under);
        float half = Math.Max(box.Size.X, box.Size.Z) / 2f, beam = Math.Min(box.Size.X, box.Size.Z) / 2f;
        var points = net.Nodes.Select(n => n.Position + (Vector3.Up * lift)).ToList();
        var legs = net.Edges.Count > 0 ? net.Edges.Select(e => (points[e.A], points[e.B])).ToList() : points.Select(p => (p, p)).ToList();
        var worst = (Clearance: float.MaxValue, At: Vector3.Zero, What: "");
        foreach (var (a, b) in legs)
        {
            var flat = new Vector3(b.X - a.X, 0f, b.Z - a.Z);
            var along = flat.LengthSquared() > 1f ? flat.Normalized() : Vector3.Forward;
            var side = along.Cross(Vector3.Up);
            float length = flat.Length();
            for (float s = -half; s <= length + half; s += Step)
            {
                var at = a.Lerp(b, length > 0f ? Math.Clamp(s / length, 0f, 1f) : 0f) + (along * (s - Math.Clamp(s, 0f, length)));
                foreach (float w in new[] { -beam, 0f, beam })
                {
                    var (top, what) = under(at + (side * w));
                    float clear = at.Y + box.Position.Y - top;
                    if (clear < worst.Clearance)
                    {
                        worst = (clear, at + (side * w), what);
                    }
                }
            }
        }

        return worst;
    }

    /// <summary>The top of whatever stands at a point's (x, z) in the built world, and its name. It is the first hit of a ray down
    /// through <paramref name="query"/>'s world layer, passing <paramref name="hulls"/>' own bodies.</summary>
    public static Func<Vector3, (float Top, string What)> Under(IWorldQuery query, IEnumerable<Node3D> hulls)
    {
        var down = Down(query, hulls);
        return at => down(at) is { } hit
            ? (hit.Position.Y, hit.Collider?.GetParent()?.Name.ToString() ?? hit.Collider?.Name.ToString() ?? "?")
            : (WorldGroundProbe.Floor, "nothing");
    }

    /// <summary>Gives <paramref name="zeppelins"/>' sinking hulls the built world to meet (<see cref="Under"/>, <see cref="WaterUnder"/>),
    /// so a wreck crashes where it first touches. Returns the hulls, none where it has none.</summary>
    public static List<Node3D> Ground(ZeppelinRuntime zeppelins)
    {
        var hosts = new List<Node3D>();
        zeppelins.CollectHosts(hosts);
        if (hosts.Count > 0)
        {
            var under = Under(new GodotWorldQuery(hosts[0]), hosts);
            zeppelins.GroundUnder = at => under(at).Top;
            zeppelins.WaterUnder = WaterUnder(new GodotWorldQuery(hosts[0]), hosts);
        }

        return hosts;
    }

    /// <summary>Whether <see cref="Under"/>'s hit at a point is water, by the one surface read a crash takes
    /// (<see cref="ProjectilePool.SurfaceIsWater"/>).</summary>
    public static Func<Vector3, bool> WaterUnder(IWorldQuery query, IEnumerable<Node3D> hulls)
    {
        var down = Down(query, hulls);
        return at => down(at) is { } hit && ProjectilePool.SurfaceIsWater(hit.Collider);
    }

    /// <summary>The hull's drawn extent in its own frame, y up. Hidden parts are a destroyed state's or a story's pods.</summary>
    public static Aabb HullBox(Node3D host)
    {
        ArgumentNullException.ThrowIfNull(host);
        var to = host.GlobalTransform.AffineInverse();
        Aabb box = default;
        bool any = false;
        foreach (var mesh in host.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Where(m => m.Mesh != null && m.IsVisibleInTree()))
        {
            var local = to * mesh.GlobalTransform * SceneBuilder.GameplayAabb(mesh);
            box = any ? box.Merge(local) : local;
            any = true;
        }

        return box;
    }

    // The first hit of a ray down through the world layer at a point's (x, z), passing the hulls' own bodies.
    private static Func<Vector3, RayReport?> Down(IWorldQuery query, IEnumerable<Node3D> hulls)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(hulls);
        var passed = new Godot.Collections.Array<Rid>();
        foreach (var body in hulls.SelectMany(h => h.FindChildren("*", nameof(CollisionObject3D), true, false).OfType<CollisionObject3D>()))
        {
            passed.Add(body.GetRid());
        }

        return at => query.Ray(new Vector3(at.X, WorldGroundProbe.Ceiling, at.Z), new Vector3(at.X, WorldGroundProbe.Floor, at.Z), CollisionLayers.World, passed, out var hit)
            ? hit
            : null;
    }
}
