using System;
using System.Collections.Generic;
using Godot;

namespace CSVM.Mech3.Anim;

/// <summary>The aircraft rigs a roster spawned, as the definitions of one runtime read them. It holds each rig's own
/// parts by gamez name, the rotation it was placed at, and the engine-only nodes over its airframe. The rig root
/// itself is in the runtime's name index, which <see cref="AnimRuntime.IndexSpawnedVehicle"/> fills.</summary>
internal sealed class SpawnedVehicles
{
    // Per roster-spawned rig that answers for a chapter library-root vehicle node: its own parts by
    // gamez name, and the rotation it was spawned at. ⚠ These names stay OUT of the resolver's
    // index, the shared airframe spells them `pilot`, `body`, `healthy`, and an unrelated
    // definition would claim them. Only a definition anchored on that rig reads them, which is the
    // original's own first resolution tier (docs/org/sequences.md).
    private readonly Dictionary<ulong, Dictionary<string, Node3D>> _parts = new();

    // Each of those rigs' rotation as the roster placed it, which is what an AT_NODE_XYZ rotate
    // reads off an aeroplane: see AnimRuntime.PlacedRotationOf.
    private readonly Dictionary<ulong, Basis> _placed = new();

    // The engine-only nodes between each rig root and the airframe it draws (the shake pivot). They carry the
    // aircraft's presence rather than any gamez node's active bit: see AnimRuntime.SetTargetActive.
    private readonly Dictionary<ulong, List<Node3D>> _shell = new();

    /// <summary>Takes in one rig as it was just placed.</summary>
    public void Add(Node3D rig)
    {
        var parts = new Dictionary<string, Node3D>(StringComparer.OrdinalIgnoreCase);
        CollectNamed(rig, parts);
        _parts[rig.GetInstanceId()] = parts;
        _placed[rig.GetInstanceId()] = rig.Basis.Orthonormalized();
        _shell[rig.GetInstanceId()] = ShellOf(rig, parts);
    }

    /// <summary>Shows the engine-only shell over a rig's airframe. Nothing for any other node.</summary>
    public void ShowShell(Node3D target)
    {
        if (!_shell.TryGetValue(target.GetInstanceId(), out var shell))
        {
            return;
        }

        foreach (var node in shell)
        {
            if (GodotObject.IsInstanceValid(node))
            {
                node.Visible = true;
            }
        }
    }

    /// <summary><see cref="AnimRuntime.PlacedRotationOf"/>.</summary>
    public Basis? PlacedRotationOf(Node3D node) =>
        _placed.TryGetValue(node.GetInstanceId(), out var placed) ? placed : null;

    // The part named `name` inside the spawned vehicle this event's anchor belongs to. Walks up from the anchor. So a
    // definition anchored on the rig root, or on anything staged under it, sees the aeroplane's own parts and nothing
    // else's.
    public Node3D? PartOf(Node3D? anchor, string name)
    {
        if (_parts.Count == 0)
        {
            return null;
        }

        for (Node? at = anchor; at != null; at = at.GetParent())
        {
            if (at is Node3D n3d && _parts.TryGetValue(n3d.GetInstanceId(), out var parts)
                && parts.TryGetValue(name, out var part) && GodotObject.IsInstanceValid(part))
            {
                return part;
            }
        }

        return null;
    }

    // Every named node under a subtree, first spelling wins. It reads the BuiltNode.NameMeta stamp the
    // world build puts on each node, since Godot's own Name is sanitized and de-duplicated.
    private static void CollectNamed(Node node, Dictionary<string, Node3D> into)
    {
        for (int i = 0, count = node.GetChildCount(); i < count; i++)
        {
            var child = node.GetChild(i);
            if (child is Node3D n3d && n3d.HasMeta(BuiltNode.NameMeta))
            {
                into.TryAdd(n3d.GetMeta(BuiltNode.NameMeta).AsString(), n3d);
            }

            CollectNamed(child, into);
        }
    }

    // The unnamed Node3Ds a rig hangs between its own root and the airframe's nodes. They carry no
    // gamez identity, so an activation addressed to the vehicle has to reach through them.
    private static List<Node3D> ShellOf(Node3D rig, Dictionary<string, Node3D> parts)
    {
        var shell = new List<Node3D>();
        var seen = new HashSet<ulong>();
        foreach (var part in parts.Values)
        {
            for (var p = part.GetParent() as Node3D; p != null && p != rig; p = p.GetParent() as Node3D)
            {
                if (!p.HasMeta(BuiltNode.NameMeta) && seen.Add(p.GetInstanceId()))
                {
                    shell.Add(p);
                }
            }
        }

        return shell;
    }
}
