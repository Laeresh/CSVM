using System.Collections.Generic;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Scene;

/// <summary>
/// CSVM's own compass and artificial horizon for the cockpit, one model of each for every plane
/// (<c>data/cockpit_models/instruments.py</c>). The method <see cref="Mount"/> stands them, hidden, on the
/// original instruments' nodes of a built interior, at their place, tilt and size. The panel,
/// <c>Flight.Hud.CockpitGauges</c>, shows and turns one pair or the other.
/// </summary>
public static class CockpitInstruments
{
    /// <summary>The compass model's node, under the original's outer <c>comp</c> node.</summary>
    public const string CompassName = "own_compass";

    /// <summary>The horizon model's node, under the original's dial face node.</summary>
    public const string HorizonName = "own_horizon";

    // The model's drum radius, and the share of the original face's half-width that covers the panel's hole.
    private const float DrumRadius = 1.732f, BezelShare = 0.92f;

    // How far toward the eye both draw, a share of their distance. The Firebrand's dial hole is smaller than
    // ours and would cover the ball's edge. The Fury has a cover plate well in front of the card.
    // ⚠ Never give every compass the Fury's: seen from above the seat, the box behind the panel shows over it.
    private const float Bias = 0.03f, FuryCompassBias = 0.11f;

    private static readonly Dictionary<string, List<Part>?> Files = new();

    /// <summary>Adds both models to <paramref name="interior"/>, in <paramref name="scene"/>'s materials.
    /// <paramref name="airframe"/> is the stock plane whose panel it is. An instrument a model pack draws, or one the interior lacks, keeps what it has.</summary>
    public static void Mount(Node3D interior, string airframe, SceneBuilder scene)
    {
        if (CockpitTransplant.FindNamed(interior, "gauges") is not { } gauges)
            return;
        if (CockpitTransplant.FindNamed(gauges, "comp") is { } comp
            && Drawn(CockpitTransplant.FindNamed(comp, "compass")) is { } drum
            && Drawn(CockpitTransplant.FindNamed(comp, "g730")) is { } window)
        {
            float bias = airframe == "player_fury" ? FuryCompassBias : Bias;
            float scale = drum.GetAabb().Size.X / 2f / DrumRadius;
            Add(comp, CompassName, "compass", scale, window.GetAabb().GetCenter().Y, bias, drum, scene);
        }
        if (Drawn(CockpitTransplant.FindNamed(gauges, "pfhorizon")) is { } ball
            && Face(ball.GetParent(), gauges) is { } face)
        {
            Add(face.GetParent<Node3D>(), HorizonName, "horizon", face.GetAabb().Size.X / 2f * BezelShare, 0f, Bias, ball, scene);
        }
    }

    /// <summary>Draws <paramref name="own"/>, a mounted model, or the original's parts beside it, which are
    /// every other node and mesh under the same parent.</summary>
    public static void Show(Node3D own, bool shown)
    {
        if (own.Visible == shown)
            return;
        own.Visible = shown;
        foreach (var beside in own.GetParent().GetChildren())
        {
            if (beside is Node3D original && original != own)
                original.Visible = !shown;
        }
    }

    /// <summary>Takes both models out of <paramref name="copy"/>, so an exported interior holds the
    /// original's instruments whatever the option says.</summary>
    public static void TakeOut(Node3D copy)
    {
        foreach (string name in new[] { CompassName, HorizonName })
        {
            if (CockpitTransplant.FindNamed(copy, name) is { } own)
            {
                Show(own, false);
                own.Free();
            }
        }
    }

    private static void Add(Node3D under, string name, string file, float scale, float up, float bias, MeshInstance3D original,
        SceneBuilder scene)
    {
        if (Read(file) is not { } parts)
            return;
        var root = new Node3D { Name = name, Visible = false, Position = new Vector3(0f, up, 0f), Scale = Vector3.One * scale };
        bias += original.GetInstanceShaderParameter(CockpitTransplant.NodeBias).AsSingle();
        foreach (var part in parts)
        {
            var mesh = new MeshInstance3D { Name = part.Name, Mesh = part.Mesh, Transform = part.At, Layers = original.Layers };
            for (int s = 0; s < part.Mesh.GetSurfaceCount(); s++)
            {
                // Unlit, as every original instrument's mesh is flagged, so it matches the dials beside it.
                mesh.SetSurfaceOverrideMaterial(s,
                    scene.OwnModelMaterial(part.Mesh.SurfaceGetMaterial(s) as BaseMaterial3D, part.Textures[s], lit: false));
            }
            mesh.SetInstanceShaderParameter(CockpitTransplant.NodeBias, bias);
            root.AddChild(mesh);
        }
        under.AddChild(root);
    }

    // The dial face over the ball: the nearest mesh above it. Its node's name differs by airframe.
    private static MeshInstance3D? Face(Node node, Node3D gauges)
    {
        while (node.GetParent() is { } parent && parent != gauges)
        {
            node = parent;
            if (Drawn(node as Node3D) is { } face)
                return face;
        }
        return null;
    }

    // The gamez mesh a built node draws itself, or null where it draws none or a pack's.
    private static MeshInstance3D? Drawn(Node3D? node) =>
        node?.GetNodeOrNull<MeshInstance3D>("mesh") is { Mesh: not null } drawn && !drawn.HasMeta(BuiltNode.GamezMeshMeta) ? drawn : null;

    // A model file's nodes, each mesh in the original's winding, read once.
    private static List<Part>? Read(string file)
    {
        if (Files.TryGetValue(file, out var cached))
            return cached;
        string path = $"res://data/cockpit_models/{file}.glb.bin";
        var state = new GltfState();
        if (!FileAccess.FileExists(path) || new GltfDocument().AppendFromBuffer(FileAccess.GetFileAsBytes(path), string.Empty, state) != Error.Ok)
        {
            Log.Warn("flight", $"cockpit: {path} is missing or not a glTF binary, the original instrument stands in");
            return Files[file] = null;
        }
        var meshes = state.GetMeshes();
        var parts = new List<Part>();
        foreach (var node in state.GetNodes())
        {
            if (node.Mesh < 0 || node.Mesh >= meshes.Count || meshes[node.Mesh].Mesh is not { } importer)
                continue;
            var mesh = HdModelMeshes.Reversed(importer);
            var textures = new ImageTexture?[mesh.GetSurfaceCount()];
            for (int s = 0; s < textures.Length; s++)
            {
                textures[s] = (mesh.SurfaceGetMaterial(s) as BaseMaterial3D)?.AlbedoTexture is { } picture
                    ? HdModelMeshes.Mipmapped(picture) : null;
            }
            parts.Add(new Part(HdModelMeshes.NameOf(node), node.Xform, mesh, textures));
        }
        return Files[file] = parts;
    }

    private sealed record Part(string Name, Transform3D At, ArrayMesh Mesh, ImageTexture?[] Textures);
}
