using CSVM.Mech3.Files;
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

    /// <summary>The node's original gamez name, or its Godot name where nothing stamped one. Log
    /// lines name a node by this.</summary>
    internal static string NameOf(Node3D n) =>
        n.HasMeta(NameMeta) ? n.GetMeta(NameMeta).AsString() : n.Name.ToString();
}
