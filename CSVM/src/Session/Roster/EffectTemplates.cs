using System;
using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using Godot;

namespace CSVM.Session.Roster;

/// <summary>Stages effect templates out of a gamez, for a plane's crash rig
/// (<see cref="CrashRigFactory"/>) and for the session's world effects alike. It builds the named
/// roots, and says which of the names a bind asks for are roots at all.</summary>
public static class EffectTemplates
{
    /// <summary>Builds the named template roots from the world gamez as children of
    /// <paramref name="parent"/>, and returns how many. Each is reset to sit at the stage origin, and a
    /// CALL_ANIMATION relocates it onto the call site. ⚠ Roots always come from
    /// <see cref="EffectCatalogue.WorldStageRoots"/> or <see cref="EffectCatalogue.CrashStageRoots"/>,
    /// never a hand list. A second source (<paramref name="altGamez"/>, <paramref name="altScene"/>;
    /// the crash rig's planes gamez) is asked only for a root the first has none of.</summary>
    public static int BuildEffectStage(GameZ gamez, SceneBuilder scene, Node3D parent,
        IEnumerable<string> roots, GameZ? altGamez = null, SceneBuilder? altScene = null)
    {
        int n = 0;
        foreach (var rootName in roots)
        {
            var node = gamez.FindByName(rootName);
            var builder = scene;
            if (node == null && altGamez != null && altScene != null)
            {
                node = altGamez.FindByName(rootName);
                builder = altScene;
            }
            // Effect templates are pure presentation with no collider. Several carry intersect_surface, and a
            // collidable copy relocated onto an impact point would leave an invisible plate at the blast site.
            if (node is { } found && builder.BuildSubtree(found, collisionSkip: _ => true) is { } built)
            {
                built.Transform = Transform3D.Identity; // sit at the stage; reposition moves it on call
                parent.AddChild(built);
                n++;
            }
        }
        return n;
    }

    /// <summary>The anchor lookup <see cref="EffectCatalogue.StageRootsFor"/> binds, one resolver for two
    /// scopes. A parentless gamez node is a template root the bind must build. A name under one, or one
    /// that <paramref name="scope"/> carries, needs no template; anything else resolves nowhere.
    /// ⚠ Gamez roots are tested first, so a template the scope already staged still reads as a root it
    /// needs. <paramref name="altGamez"/>'s roots come LAST, so a second source can only rescue a name
    /// that resolved nowhere.</summary>
    public static Func<string, AnchorPlacement> StageRootResolver(GameZ gamez, Node3D? scope = null,
        GameZ? altGamez = null)
    {
        var roots = RootNames(gamez, out var known);
        var altRoots = altGamez != null ? RootNames(altGamez, out _) : null;
        var inScope = scope != null ? NamesUnder(scope) : null;
        return name =>
        {
            if (roots.Contains(name))
                return AnchorPlacement.Stage;
            if (inScope != null && inScope.Contains(name))
                return AnchorPlacement.InScope;
            if (known.Contains(name))
                return AnchorPlacement.InScope;
            return altRoots != null && altRoots.Contains(name)
                ? AnchorPlacement.Stage : AnchorPlacement.Missing;
        };
    }

    // A gamez's parentless node names (the template roots). The out param has every node name it
    // carries at all. StageRootResolver decides on these two halves.
    private static HashSet<string> RootNames(GameZ gamez, out HashSet<string> known)
    {
        var parented = new HashSet<int>();
        foreach (var n in gamez.Nodes)
            foreach (var c in n.Children)
                parented.Add(c);
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in gamez.Nodes)
        {
            known.Add(n.Name);
            if (!parented.Contains(n.Index))
                roots.Add(n.Name);
        }
        return roots;
    }

    // Every name a bind's own scope answers, the Godot node name and the gamez
    // BuiltNode.NameMeta both, since name resolution reads the meta.
    private static HashSet<string> NamesUnder(Node root)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<Node>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            names.Add(node.Name.ToString());
            if (node.HasMeta(BuiltNode.NameMeta))
                names.Add(node.GetMeta(BuiltNode.NameMeta).AsString());
            foreach (var child in node.GetChildren())
                queue.Enqueue(child);
        }
        return names;
    }
}
