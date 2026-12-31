using System.Collections.Generic;
using System.Linq;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>Where the drawn barrel of a gun ends. The data's firing points stand 6 to 60 cm ahead of the barrels on every
/// stock plane. A flash drawn there hangs in the air. Under Enhanced the flash, the smoke and the tracer start at the
/// barrel's end instead. The round itself still starts at the firing point.</summary>
internal static class GunBarrel
{
    // The barrel is what the mesh has this near to the firing line, from just ahead of the firing point to this far behind.
    private const float Reach = 0.3f, Ahead = 0.05f, Behind = 1f;

    // The foremost ring of a barrel is this deep, and its middle no further off the firing line. Further off is the next barrel.
    private const float RingDepth = 0.06f, OffLine = 0.14f;

    // Up from a firing node, past the rockets that hang beside it, to the mesh of the plane or the turret itself.
    private const int Levels = 4;

    private static readonly StringName EndMeta = "csvm_barrel_end";

    /// <summary>The end of the barrel in <paramref name="muzzle"/>'s own frame, zero where no mesh stands on its firing line.
    /// ⚠ The first call reads the mesh back, so ask once while the plane is built (<see cref="Prepare"/>).</summary>
    public static Vector3 EndOf(Node3D muzzle)
    {
        if (muzzle.HasMeta(EndMeta))
            return muzzle.GetMeta(EndMeta).AsVector3();
        var end = Find(muzzle);
        muzzle.SetMeta(EndMeta, end);
        return end;
    }

    /// <summary>Finds the ends of <paramref name="muzzles"/> before a shot asks. Original never does.</summary>
    public static void Prepare(IEnumerable<Node3D> muzzles)
    {
        if (!GraphicsMode.Enhanced)
            return;
        foreach (var muzzle in muzzles)
            EndOf(muzzle);
    }

    /// <summary>The middle of the foremost ring among <paramref name="corners"/>, in the firing node's frame with -Z
    /// ahead, or zero where none stands round the firing line.</summary>
    internal static Vector3 EndAmong(IEnumerable<Vector3> corners)
    {
        var near = corners.Where(v => new Vector2(v.X, v.Y).Length() < Reach && v.Z > -Ahead && v.Z < Behind).Distinct().OrderBy(v => v.Z).ToArray();
        for (int from = 0; from < near.Length; from++)
        {
            var sum = Vector3.Zero;
            int count = 0;
            for (int i = from; i < near.Length && near[i].Z < near[from].Z + RingDepth; i++, count++)
                sum += near[i];
            var middle = sum / count;
            if (count > 2 && new Vector2(middle.X, middle.Y).Length() < OffLine)
                return middle;
        }

        return Vector3.Zero;
    }

    private static Vector3 Find(Node3D muzzle)
    {
        var line = new Aabb(new Vector3(-Reach, -Reach, -Ahead), new Vector3(2f * Reach, 2f * Reach, Ahead + Behind));
        var up = muzzle.GetParent() as Node3D;
        for (int level = 0; up != null && level < Levels; up = up.GetParent() as Node3D, level++)
        {
            var own = Under(muzzle, up);
            var back = new Transform3D(own.Basis.Orthonormalized(), own.Origin).AffineInverse();
            var corners = new List<Vector3>();
            foreach (var part in up.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
            {
                var to = back * Under(part, up);
                if (part.Mesh != null && (to * part.Mesh.GetAabb()).Intersects(line))
                    corners.AddRange(part.Mesh.GetFaces().Select(v => to * v));
            }

            var end = EndAmong(corners);
            if (end != Vector3.Zero)
                return end;
        }

        return Vector3.Zero;
    }

    // Through the parents rather than the global poses: a plane is armed before it enters the tree.
    private static Transform3D Under(Node3D node, Node3D top)
    {
        var at = Transform3D.Identity;
        for (var n = node; n != null && n != top; n = n.GetParent() as Node3D)
            at = n.Transform * at;
        return at;
    }
}
