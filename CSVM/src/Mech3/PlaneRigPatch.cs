using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// Applies an airframe's <see cref="PlaneRig"/> to its freshly built tree, before anything reads a
/// marker or classifies a part. It moves marker nodes and adds a target or reference marker the
/// model lacks. It stamps prop and surface overrides as the metas <see cref="PropParts"/> and
/// <see cref="ControlSurfaces"/> read. Rig vectors are plane-frame, below the root, and are turned
/// into each node's own frame here. A name the model does not carry is an <see cref="InvalidDataException"/>
/// naming the rig file and entry. ⚠ Do not let it change what a plane carries; a pylon keeps its side.
/// </summary>
public static class PlaneRigPatch
{
    /// <summary>Metres a rig's firepoint or pylon may stand outside the airframe's gamez model box
    /// (<see cref="ModelBox"/>), room for a pack drawn larger than the original. Past it a round
    /// leaves from open air, and every peer takes a shot's origin as sent.</summary>
    internal const float MarkerReach = 3f;

    // Triangles a rig flare's subtree may hold: an original flare's sprite is one four-corner quad.
    // A flare is built hidden, and a hidden node leaves the hit hull, so more would be airframe lost.
    private const int FlareTriangles = 2;

    // The non-weapon nodes of the original's markers group (docs/formats/markers.md, Marker group),
    // which a rig may add to a model that lacks one.
    private static readonly HashSet<string> ReferenceMarkers = new(StringComparer.OrdinalIgnoreCase)
    {
        "cockpit_camera", "exhaust1", "exhaust2", "ground_level", "ladder_pos", "cf_light",
    };

    // The alternate-state subtrees MarkerRig and PlaneBuilder skip: a name found only inside them is
    // not the airframe's, since the patch never reaches those copies.
    private static readonly HashSet<string> AltStateSubtrees = new(StringComparer.OrdinalIgnoreCase)
    {
        "cockpit1", "cockpit2", "destroyed", "player_damage_off",
    };

    /// <summary>Where a bad rig goes on a player's launch, which then builds the plane without it.
    /// Null keeps the loud throw, for labs, probes, suites and command-line runs. The launcher sets
    /// it on entering the menu (<c>PlaneBuilder.Build</c> reads it).</summary>
    public static Action<string>? PlayerNotice { get; set; }

    /// <summary>The pack's rig for the airframe whose model node is <paramref name="airframe"/>,
    /// parsed and load-checked; null when the pack has none.</summary>
    public static PlaneRig? Load(HdModels models, string airframe)
    {
        if (models.RigFor(airframe) is not { } file)
        {
            return null;
        }

        using var reader = new StreamReader(new MemoryStream(file.Bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return PlaneRig.Parse(reader.ReadToEnd(), file.Source);
    }

    /// <summary>The rig's plane-frame position for <paramref name="marker"/>, matched without case,
    /// or null where the original's stands.</summary>
    public static Vector3? MarkerPosition(PlaneRig? rig, string marker)
    {
        foreach (var (name, pos) in rig?.Markers ?? new Dictionary<string, Vector3>())
        {
            if (name.Equals(marker, StringComparison.OrdinalIgnoreCase))
            {
                return pos;
            }
        }

        return null;
    }

    /// <summary>Applies <paramref name="rig"/> to <paramref name="built"/>, the tree built from
    /// <paramref name="root"/>, and returns the wingtip flare nodes it chooses. A name the model
    /// carries in a subtree this build skipped is accepted and changes nothing. Every entry is
    /// checked before the first edit, so a rig that throws leaves the tree as built.</summary>
    public static FlareChoice Apply(PlaneRig rig, Node3D built, GameZ gamez, GameZNode root)
    {
        var known = ModelNames(gamez, root);
        CheckCockpit(rig, gamez, root, known);
        var byName = new Dictionary<string, List<Node3D>>(StringComparer.OrdinalIgnoreCase);
        Index(built, byName);
        var edits = new List<Action>();
        int added = MoveMarkers(rig, built, known, byName, edits);
        StampProps(rig, built, known, byName, edits);
        StampSurfaces(rig, built, known, byName, edits);
        var flares = ChooseFlares(rig, built, known, byName, edits);
        edits.ForEach(edit => edit());
        Log.Info("world", $"plane rig {rig.SourceName}: {rig.Markers.Count} markers ({added} added), {rig.Props.Count} props, {rig.Surfaces.Count} surfaces, {flares.Flares.Count} flares");
        return flares;
    }

    /// <summary>A plane-frame axis in the frame of a node whose plane-frame transform is
    /// <paramref name="frame"/>, unit length, as the classifiers' node-local axes are.</summary>
    internal static Vector3 ToNodeAxis(Transform3D frame, Vector3 planeAxis) =>
        (frame.Basis.Inverse() * planeAxis).Normalized();


    /// <summary>Checks the cockpit section's names on the gamez tree, not the built one. A build with no
    /// interior then rejects what a pilot's build rejects. A hide name must be an airframe node outside the
    /// alternate-state subtrees. A gauge must be a child of the interior's <c>gauges</c> node. The glass key
    /// needs a sight-glass polygon in the interior, and no named assembly holding it. It edits nothing.</summary>
    internal static void CheckCockpit(PlaneRig rig, GameZ gamez, GameZNode root, HashSet<string> known)
    {
        if (rig.Cockpit is not { } cockpit)
        {
            return;
        }

        for (int i = 0; i < cockpit.Hide.Count; i++)
        {
            if (!known.Contains(cockpit.Hide[i]))
            {
                throw Fail(rig, Label("cockpit.hide", i, cockpit.Hide[i]), $"no node '{cockpit.Hide[i]}' on the model");
            }
        }

        var interior = gamez.ChildrenOf(root).Find(n => n.Name.Equals("cockpit1", StringComparison.OrdinalIgnoreCase));
        var gauges = interior == null ? null : FindIn(gamez, interior, n => n.Name.Equals("gauges", StringComparison.OrdinalIgnoreCase));
        var assemblies = gauges == null ? new List<string>() : gamez.ChildrenOf(gauges).ConvertAll(n => n.Name);
        bool glass = cockpit.Gauges.ContainsKey(RigCockpit.GlassKey);
        foreach (string name in cockpit.Gauges.Keys)
        {
            if (name.Equals(RigCockpit.GlassKey, StringComparison.OrdinalIgnoreCase))
            {
                if (interior == null || !GunsightReticle.HoldsGlass(gamez, interior))
                {
                    throw Fail(rig, "cockpit.gauges." + name, "the airframe's cockpit1 holds no sight glass (a polygon wearing cockpit6 or crosshair)");
                }
            }
            else if (!assemblies.Exists(a => a.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                throw Fail(rig, "cockpit.gauges." + name, $"no assembly '{name}' under the airframe's cockpit1 gauges (it has: {string.Join(", ", assemblies)})");
            }
            else if (glass && gamez.ChildrenOf(gauges!).Find(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } held
                && GunsightReticle.HoldsGlass(gamez, held))
            {
                throw Fail(rig, "cockpit.gauges", $"'{RigCockpit.GlassKey}' and '{name}' both place the sight glass, which '{name}' holds; name one of them");
            }
        }
    }

    /// <summary>The plane-frame box of the gamez models under <paramref name="built"/>, as the hit hull
    /// reads them (<see cref="SceneBuilder.GameplayAabb"/>), from local transforms alone; null with no mesh.</summary>
    internal static Aabb? ModelBox(Node3D built)
    {
        Aabb? box = null;
        foreach (var mi in built.FindChildren("*", "MeshInstance3D", recursive: true, owned: false).OfType<MeshInstance3D>())
        {
            var local = SceneBuilder.GameplayAabb(mi);
            if (local.Size.LengthSquared() > 1e-9f)
            {
                var at = NodeFrame.Under(mi, built) * local;
                box = box is { } b ? b.Merge(at) : at;
            }
        }

        return box;
    }

    // A marker moves to its rig position by rewriting its local origin under the parent's plane frame.
    // A missing one is added under the markers group, so Loadout's cs_name walk finds it like any other.
    // ⚠ Move only marker names: the hit hull and terrain sweep are built from every other node's transform.
    private static int MoveMarkers(PlaneRig rig, Node3D built, HashSet<string> known, Dictionary<string, List<Node3D>> byName, List<Action> edits)
    {
        int added = 0;
        var box = ModelBox(built);
        foreach (var (name, pos) in rig.Markers)
        {
            bool weapon = MarkerRig.Classify(name, out var kind, out _);
            if (!weapon && !ReferenceMarkers.Contains(name))
            {
                throw Fail(rig, "markers." + name, $"not a marker (firepointN, pylonN, target, {string.Join(", ", ReferenceMarkers)})");
            }

            float outside = weapon && kind != MarkerRig.MarkerKind.Target && box is { } b
                ? ((b.Position - pos).Max(Vector3.Zero) + (pos - b.End).Max(Vector3.Zero)).Length()
                : 0f;
            if (outside > MarkerReach)
            {
                throw Fail(rig, "markers." + name, string.Create(CultureInfo.InvariantCulture,
                    $"stands {outside:0.##} m outside the airframe's model box, past the {MarkerReach} m a firepoint or pylon may reach"));
            }

            if (byName.TryGetValue(name, out var nodes))
            {
                var node = nodes[0];
                var parent = node.GetParent() as Node3D ?? built;
                edits.Add(() => node.Position = NodeFrame.Under(parent, built).AffineInverse() * pos);
            }
            else if (MayAdd(name))
            {
                var parent = byName.TryGetValue("markers", out var groups) ? groups[0] : built;
                edits.Add(() =>
                {
                    var marker = new Node3D { Name = name };
                    marker.SetMeta(BuiltNode.NameMeta, name);
                    parent.AddChild(marker);
                    marker.Position = NodeFrame.Under(parent, built).AffineInverse() * pos;
                });
                added++;
            }
            else if (!known.Contains(name))
            {
                throw Fail(rig, "markers." + name, "no such node on the model, and not a marker a rig may add");
            }
        }

        return added;
    }

    // A prop on a spinning name class keeps that class's axis and rate where the rig is silent. Blur
    // picks the family's blur disc or main disc. Any other node spins only as the rig spells out.
    private static void StampProps(PlaneRig rig, Node3D built, HashSet<string> known, Dictionary<string, List<Node3D>> byName, List<Action> edits)
    {
        for (int i = 0; i < rig.Props.Count; i++)
        {
            var prop = rig.Props[i];
            string label = Label("props", i, prop.Node);
            var kind = PropParts.Classify(prop.Node);
            if (prop.Blur is { } blur)
            {
                kind = kind switch
                {
                    PropParts.Kind.PropMain or PropParts.Kind.PropGhost => blur ? PropParts.Kind.PropGhost : PropParts.Kind.PropMain,
                    PropParts.Kind.RotorMain or PropParts.Kind.RotorGhost => blur ? PropParts.Kind.RotorGhost : PropParts.Kind.RotorMain,
                    _ => throw Fail(rig, label + ".blur", "only a prop or rotor node (propN, propNb, rotorN, rotorNb) has a blur disc to choose"),
                };
            }

            bool spins = PropParts.Spin(kind, out var axis, out float rate);
            if (!spins && (prop.Axis == null || prop.DegPerSec == null))
            {
                throw Fail(rig, label, "the node's name gives it no spin, so it needs both 'axis' and 'deg_per_sec'");
            }

            foreach (var node in Find(rig, label, prop.Node, known, byName))
            {
                edits.Add(() =>
                {
                    node.SetMeta(PropParts.SpinAxisMeta, prop.Axis is { } a ? ToNodeAxis(NodeFrame.Under(node, built), a) : axis);
                    node.SetMeta(PropParts.SpinRateMeta, prop.DegPerSec ?? rate);
                });
            }
        }
    }

    // The hinge is written plane-frame and stored node-local, the frame the animator turns a surface in.
    // ⚠ Rudder side stays without effect: the classifier has one sideless rudder kind.
    private static void StampSurfaces(PlaneRig rig, Node3D built, HashSet<string> known, Dictionary<string, List<Node3D>> byName, List<Action> edits)
    {
        for (int i = 0; i < rig.Surfaces.Count; i++)
        {
            var surface = rig.Surfaces[i];
            foreach (var node in Find(rig, Label("surfaces", i, surface.Node), surface.Node, known, byName))
            {
                edits.Add(() =>
                {
                    var frame = NodeFrame.Under(node, built);
                    node.SetMeta(ControlSurfaces.KindMeta, (int)surface.ClassifierKind);
                    if (surface.HingeAxis is { } axis)
                    {
                        node.SetMeta(ControlSurfaces.HingeAxisMeta, ToNodeAxis(frame, axis));
                    }

                    if (surface.HingeOrigin is { } origin)
                    {
                        node.SetMeta(ControlSurfaces.HingePivotMeta, frame.AffineInverse() * origin);
                    }
                });
            }
        }
    }

    // Each original flare's side is read off its plane-frame x, port below zero, never off its digit.
    // A rig side replaces that side's original flares, which then stay dark. Its node carries their
    // names, so an anim def darkening one by name darkens the flare standing for it.
    private static FlareChoice ChooseFlares(PlaneRig rig, Node3D built, HashSet<string> known, Dictionary<string, List<Node3D>> byName, List<Action> edits)
    {
        var chosen = new HashSet<Node3D>();
        var displaced = new HashSet<Node3D>();
        if (rig.LeftFlare == null && rig.RightFlare == null)
        {
            return new FlareChoice(chosen, displaced);
        }

        var replaced = new[] { new List<string>(), new List<string>() };
        foreach (var list in byName.Values)
        {
            foreach (var node in list)
            {
                if (WingLights.IsFlare(node.Name))
                {
                    bool port = NodeFrame.Under(node, built).Origin.X < 0f;
                    if ((port ? rig.LeftFlare : rig.RightFlare) == null)
                    {
                        chosen.Add(node);
                    }
                    else
                    {
                        displaced.Add(node);
                        replaced[port ? 0 : 1].Add(node.Name.ToString());
                    }
                }
            }
        }

        foreach (var (side, name, names) in new[] { ("flares.left", rig.LeftFlare, replaced[0]), ("flares.right", rig.RightFlare, replaced[1]) })
        {
            if (name != null)
            {
                var nodes = Find(rig, side, name, known, byName);
                if (nodes.Find(n => !WingLights.IsFlare(n.Name) && Triangles(n) > FlareTriangles) is { } held)
                {
                    throw Fail(rig, side, $"'{name}' holds {Triangles(held)} triangles of airframe, which a flare's hiding takes out of the hit hull; name an empty node or a flare sprite");
                }

                chosen.UnionWith(nodes);
                edits.Add(() => nodes.ForEach(n => n.SetMeta(WingLights.StandsForMeta, names.ToArray())));
            }
        }

        displaced.ExceptWith(chosen);
        return new FlareChoice(chosen, displaced);
    }

    // The gamez triangles the hit hull reads under a node (SceneBuilder.GameplayMesh), itself included.
    private static int Triangles(Node3D node) =>
        node.FindChildren("*", "MeshInstance3D", recursive: true, owned: false).Append(node).OfType<MeshInstance3D>()
            .Sum(mi => (SceneBuilder.GameplayMesh(mi)?.GetFaces().Length ?? 0) / 3);

    private static GameZNode? FindIn(GameZ gamez, GameZNode node, Predicate<GameZNode> match)
    {
        if (match(node))
        {
            return node;
        }

        foreach (var child in gamez.ChildrenOf(node))
        {
            if (FindIn(gamez, child, match) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    // ⚠ Never add a firepoint or pylon. Loadout.BindAi arms an AI over every one the tree carries,
    // so each added one is an added gun or store.
    private static bool MayAdd(string name) =>
        MarkerRig.Classify(name, out var kind, out _)
            ? kind == MarkerRig.MarkerKind.Target
            : ReferenceMarkers.Contains(name);

    // The built nodes the rig names: every one, since gamez names repeat; none when this build skipped them.
    private static List<Node3D> Find(PlaneRig rig, string label, string name, HashSet<string> known, Dictionary<string, List<Node3D>> byName)
    {
        if (byName.TryGetValue(name, out var nodes))
        {
            return nodes;
        }

        return known.Contains(name) ? new List<Node3D>() : throw Fail(rig, label, $"no node '{name}' on the model");
    }

    private static void Index(Node node, Dictionary<string, List<Node3D>> byName)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is Node3D n3d)
            {
                string name = BuiltNode.NameOf(n3d);
                if (!byName.TryGetValue(name, out var list))
                {
                    byName[name] = list = new List<Node3D>();
                }

                list.Add(n3d);
            }

            Index(child, byName);
        }
    }

    private static HashSet<string> ModelNames(GameZ gamez, GameZNode root)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Walk(GameZNode node)
        {
            if (AltStateSubtrees.Contains(node.Name))
            {
                return;
            }

            names.Add(node.Name);
            foreach (int c in node.Children)
            {
                if (c >= 0 && c < gamez.Nodes.Count)
                {
                    Walk(gamez.Nodes[c]);
                }
            }
        }

        foreach (int c in root.Children)
        {
            if (c >= 0 && c < gamez.Nodes.Count)
            {
                Walk(gamez.Nodes[c]);
            }
        }

        return names;
    }

    private static string Label(string section, int index, string node) =>
        $"{section}[{index.ToString(CultureInfo.InvariantCulture)}] ({node})";

    private static InvalidDataException Fail(PlaneRig rig, string label, string problem) =>
        new($"plane rig '{rig.SourceName}': {label}: {problem}");
}

/// <summary>The wingtip flares a rig chooses: <see cref="Flares"/> blink in place of the name match,
/// and <see cref="Displaced"/>, the originals a rig side replaced, stay dark. Both are empty for a
/// rig with no flare section, which keeps the name match.</summary>
public sealed record FlareChoice(IReadOnlySet<Node3D> Flares, IReadOnlySet<Node3D> Displaced);
