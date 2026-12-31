using System.Collections.Generic;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using Godot;

namespace CSVM.Mech3;

/// <summary>What <see cref="SceneBuilder"/> stamps on every node it builds from a gamez record, and
/// the original name read back from it. The scene builders, the animation runtime and everything
/// that looks a world node up share these keys.
/// ⚠ Every meta key is a <see cref="StringName"/>, never a <c>const string</c>. A string handed to
/// HasMeta/GetMeta converts to a fresh finalizable StringName per call, and these keys are read on
/// the frame path (docs/verification.md PERF-20).</summary>
public static class BuiltNode
{
    /// <summary>Original-name metadata key SceneBuilder stamps on every built Node3D.</summary>
    public static readonly StringName NameMeta = "cs_name";

    /// <summary>Flat gamez node-index metadata key SceneBuilder stamps on every built
    /// Node3D, the exact binding compiled definitions reference (see
    /// <see cref="AnimDefinition.NodeRefs"/>).</summary>
    public static readonly StringName IndexMeta = "cs_index";

    /// <summary>Metadata key SceneBuilder stamps on a node the remake appended
    /// (<see cref="GameZNode.Appended"/>). Its <see cref="IndexMeta"/> is no compiled pointer, so
    /// the animation runtime indexes it by name alone.</summary>
    public static readonly StringName AppendedMeta = "cs_appended";

    /// <summary>Meta key a collider carries when its surface class is water or buildings.</summary>
    public static readonly StringName SurfaceMeta = "csky_surface";

    /// <summary>Meta key a replaced mesh instance holds its gamez model under, read through
    /// <see cref="GameplayMesh"/>.</summary>
    public static readonly StringName GamezMeshMeta = "csvm_gamez_mesh";

    /// <summary>Meta key EVERY collider carries: an <c>int</c>, the original's numeric surface
    /// type id (<see cref="GameZMaterial.SoilId"/>). Every polygon in the body shares it, since
    /// bodies are split by soil as well as class (<c>MeshColliders</c>). A different
    /// name space from <see cref="SurfaceMeta"/>'s texture-derived class, so it is never spelled
    /// as that string.</summary>
    public static readonly StringName SurfaceIdMeta = "csky_surface_id";

    /// <summary>Meta key a collider carries when its node authors <see cref="GameZNode.CanModify"/>:
    /// a <c>bool</c>, always true where present. The crater carve is refused on any collider without
    /// it, and no shipped node sets it (docs/org/craters.md). Read by <see cref="CanModify"/>.</summary>
    public static readonly StringName CanModifyMeta = "csky_can_modify";

    /// <summary>Meta key a mission-structure node carries when the mission being built is one it
    /// authors an owner for. The value is an <c>int</c>, that owner's team
    /// (<see cref="GameZNode.MissionStructureTeam"/>). A flagged node authoring no owner for this
    /// mission carries none, since an unowned object is nobody's target either way. Read by
    /// <see cref="DestructibleRegistry.Register"/>.</summary>
    public static readonly StringName MissionStructureTeamMeta = "csky_mstruct_team";

    /// <summary>Meta key every flagged mission-structure node that is a gasbag carries: a
    /// <c>bool</c>, always true where present. A turret's candidate pass drops these; the player's
    /// own selection keeps them.</summary>
    public static readonly StringName MissionStructureGasbagMeta = "csky_mstruct_gasbag";

    /// <summary>The node that groups a generated model's wreck.</summary>
    internal const string WreckName = "pm_destroyed";

    /// <summary>Whether a struck collider's node accepts a crater, the original's
    /// <c>CAN_MODIFY</c> gate read off <see cref="CanModifyMeta"/>.</summary>
    public static bool CanModify(Node? collider) => collider != null && collider.HasMeta(CanModifyMeta);

    /// <summary>The mesh a plane's hulls and a shootable round's box read from <paramref name="instance"/>.
    /// It is the gamez model a replacement draws over, else the drawn mesh. ⚠ Never read a hull or hit box off <c>Mesh</c>; a pack would reshape it.</summary>
    public static Mesh? GameplayMesh(MeshInstance3D instance) =>
        instance.HasMeta(GamezMeshMeta) ? instance.GetMeta(GamezMeshMeta).As<Mesh>() : instance.Mesh;

    /// <summary>The local box a site, a zone, a range gate or an effect measures
    /// <paramref name="instance"/> by: its gamez model's under a replacement, else its own.</summary>
    public static Aabb GameplayAabb(VisualInstance3D instance) =>
        instance.HasMeta(GamezMeshMeta) && instance.GetMeta(GamezMeshMeta).As<Mesh>() is { } gamez
            ? gamez.GetAabb() : instance.GetAabb();

    /// <summary>Whether a node groups a model's wreck. A marker's or an aim point's box leaves it out: a toppled wreck lies
    /// well clear of the standing model.</summary>
    internal static bool IsWreck(Node node) => node.Name.ToString() == WreckName;

    /// <summary>The node's original gamez name, or its Godot name where nothing stamped one. Log
    /// lines name a node by this.</summary>
    internal static string NameOf(Node3D n) =>
        n.HasMeta(NameMeta) ? n.GetMeta(NameMeta).AsString() : n.Name.ToString();

    /// <summary>The first built node per gamez index in tree order, the claimant <c>ClutterActivation</c> binds.</summary>
    internal static Dictionary<int, Node3D> ByIndex(Node world)
    {
        var built = new Dictionary<int, Node3D>();
        void Collect(Node node)
        {
            if (node is Node3D n3d && n3d.HasMeta(IndexMeta))
                built.TryAdd(n3d.GetMeta(IndexMeta).AsInt32(), n3d);
            for (int i = 0, count = node.GetChildCount(); i < count; i++)
                Collect(node.GetChild(i));
        }
        Collect(world);
        return built;
    }
}
