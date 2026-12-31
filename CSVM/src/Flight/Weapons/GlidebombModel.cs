using System.Collections.Generic;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>
/// The career glidebomb's own model (<c>data/ordnance_models/glidebomb.py</c>), drawn on the pylon and
/// in the fall on every world in place of any gamez body. It hangs with its wings folded back along
/// the body, unfolds them after release and wobbles slightly in the glide, trailing thin smoke
/// (<see cref="Trail"/>). The pose is the pool's to drive (<see cref="Unfold"/>, <see cref="Wobble"/>).
/// </summary>
public static class GlidebombModel
{
    /// <summary>The model file, glTF binary, nose toward -Z.</summary>
    public const string File = "res://data/ordnance_models/glidebomb.glb.bin";

    /// <summary>How far each folded wing turns back about its pivot's Y from open, degrees.</summary>
    public const float FoldDegrees = 90f;

    /// <summary>TUNE. Seconds after release before the wings start to open, and how long they take.</summary>
    public const float UnfoldDelay = 0.25f, UnfoldSeconds = 0.6f;

    /// <summary>TUNE. The glide's roll swing, degrees, and its rate, Hz. The yaw swing is a third of it.</summary>
    public const float WobbleDegrees = 3f, WobbleHz = 0.8f;

    /// <summary>TUNE. The thin trail a falling bomb leaves, laid by distance as the rocket trails are: the muzzle
    /// smoke's sprites, smaller and greyer than a rocket's.</summary>
    internal static readonly PufferState Trail = new()
    {
        Name = "glidebomb_trail",
        Number = 1,
        TimeInterval = PufferState.StillHostSputterInterval,
        DistanceInterval = 1.2f,
        Colors = new[] { (0f, new Color(0.78f, 0.78f, 0.76f)) },
        SizeMin = 0.35f,
        SizeMax = 0.5f,
        GrowthFactor = 4f,
        LifetimeMin = 1.6f,
        LifetimeMax = 2.4f,
        MinRandomVelocity = new Vector3(-0.3f, -0.3f, -0.3f),
        MaxRandomVelocity = new Vector3(0.3f, 0.3f, 0.3f),
        Textures = new[] { "smoke101", "smoke102", "smoke103" },
    };

    // Each wing node and the sign its fold turns by: wing_r swings back from +X, wing_l from -X.
    private static readonly (string Name, float Sign)[] Wings = { ("wing_r", -1f), ("wing_l", 1f) };

    private static List<(string Name, Transform3D At, ArrayMesh Mesh)>? _parts;
    private static bool _read;

    /// <summary>A fresh instance with its wings folded, its surfaces in <paramref name="scene"/>'s materials, or
    /// null where the file is missing or unreadable.</summary>
    public static Node3D? Build(SceneBuilder scene)
    {
        if (Parts() is not { Count: > 0 } parts)
            return null;
        var root = new Node3D { Name = "glidebomb" };
        foreach (var (name, at, mesh) in parts)
        {
            var part = new MeshInstance3D { Name = name, Mesh = mesh, Transform = at };
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                part.SetSurfaceOverrideMaterial(s, scene.OwnModelMaterial(mesh.SurfaceGetMaterial(s) as BaseMaterial3D));
            root.AddChild(part);
        }
        Fold(root, 0f);
        return root;
    }

    /// <summary>How far open the wings are <paramref name="age"/> seconds after release, 0 folded to 1 open, eased.</summary>
    public static float Opening(float age) =>
        Mathf.SmoothStep(0f, 1f, Mathf.Clamp((age - UnfoldDelay) / UnfoldSeconds, 0f, 1f));

    /// <summary>Poses <paramref name="body"/>'s wings for <paramref name="age"/> seconds after release.</summary>
    public static void Unfold(Node3D body, float age) => Fold(body, Opening(age));

    /// <summary>The glide's swing at <paramref name="age"/> in the body's own frame: a roll about the nose axis and
    /// a smaller yaw, growing in as the wings open.</summary>
    public static Basis Wobble(float age)
    {
        float swing = Mathf.DegToRad(WobbleDegrees) * Opening(age);
        float phase = Mathf.Tau * WobbleHz * age;
        return new Basis(Vector3.Back, swing * Mathf.Sin(phase)) * new Basis(Vector3.Up, swing / 3f * Mathf.Sin(phase * 1.7f));
    }

    private static void Fold(Node3D body, float open)
    {
        foreach (var (name, sign) in Wings)
        {
            if (body.GetNodeOrNull<Node3D>(name) is { } wing)
                wing.Basis = new Basis(Vector3.Up, sign * Mathf.DegToRad(FoldDegrees) * (1f - open));
        }
    }

    // The file's root nodes, each mesh in the original's winding, read once.
    private static List<(string Name, Transform3D At, ArrayMesh Mesh)>? Parts()
    {
        if (_read)
            return _parts;
        _read = true;
        var state = new GltfState();
        if (!FileAccess.FileExists(File) || new GltfDocument().AppendFromBuffer(FileAccess.GetFileAsBytes(File), string.Empty, state) != Error.Ok)
        {
            Log.Warn("weapons", $"glidebomb: {File} is missing or not a glTF binary, the incendiary body stands in");
            return null;
        }
        var meshes = state.GetMeshes();
        _parts = new List<(string, Transform3D, ArrayMesh)>();
        foreach (var node in state.GetNodes())
        {
            if (node.Parent < 0 && node.Mesh >= 0 && node.Mesh < meshes.Count && meshes[node.Mesh].Mesh is { } importer)
                _parts.Add((HdModelMeshes.NameOf(node), node.Xform, HdModelMeshes.Reversed(importer)));
        }
        return _parts;
    }
}
