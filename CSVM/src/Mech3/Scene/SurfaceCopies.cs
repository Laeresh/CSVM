using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Scene;

/// <summary>
/// Gives the surfaces of one built plane that have a paint of their own (<see cref="PlanePainter.CopyFor"/>)
/// a material each. It moves their triangles into mesh surfaces of their own once the plane is built, so
/// a paint without copies changes nothing. Any mesh drawn in the plane's place takes the names of the
/// surfaces it stands for (<see cref="PaintModels.SurfacesOf"/>). Those are wreck pieces, torn panels and the cockpit's body.
/// </summary>
internal sealed class SurfaceCopies
{
    private static readonly StringName Albedo = "albedo_tex";

    private readonly GameZ _gamez;
    private readonly GameZNode _root;
    private readonly Func<PlaneSurfaces> _surfaces;
    private readonly List<Tree> _trees = new();

    // Each divided instance with its undivided mesh, and whether this put the gameplay mesh's meta on it.
    private readonly Dictionary<MeshInstance3D, (Mesh Whole, bool Marked)> _divided = new();

    // The material of each part of a skin's material: a surface's copy, or the rest of a two-sided one's
    // face. Back is null for both faces.
    private readonly Dictionary<(ShaderMaterial Skin, string? Surface, bool? Back), (ShaderMaterial Material, string Texture)> _worn = new();

    // Where the last answer of Drawn holds each mesh's triangles, by mesh surface.
    private readonly List<(MeshInstance3D Instance, int Node, Dictionary<int, (int First, int Count)> Surfaces)> _places = new();

    // The meshes Hide cut, as they were before it.
    private readonly Dictionary<MeshInstance3D, Mesh> _cut = new();

    // The texture and surface of every copy the paint has or keeps room for.
    private HashSet<(string Texture, string Surface)> _copied = new();
    private bool[]? _hidden;

    /// <param name="surfaces">The plane's surfaces, asked for only where the paint has copies.</param>
    public SurfaceCopies(GameZ gamez, GameZNode root, Func<PlaneSurfaces> surfaces) => (_gamez, _root, _surfaces) = (gamez, root, surfaces);

    /// <summary>Whether every surface gets a material from the start, whatever the paint. Any later paint then
    /// changes no mesh, which makes <see cref="Repaint"/> safe on a plane built for flight.</summary>
    public bool Reserved { get; init; }

    /// <summary>Divides a tree <paramref name="scene"/> built for the plane, as its paint asks, and keeps it
    /// for <see cref="Repaint"/>.</summary>
    /// <param name="placed">Whether its meshes stand where the plane's do (<see cref="SkinSurfaces.Match"/>).</param>
    public void Wear(Node3D tree, SceneBuilder scene, bool placed, PlanePainter? painter) =>
        Add(new Tree(() => Meshes(tree), scene, placed), painter);

    /// <summary>The same for the stereo interior's twins, which stand for their originals' nodes.</summary>
    public void WearTwins(IReadOnlyList<BodyTwin> twins, SceneBuilder scene, PlanePainter? painter) =>
        Add(new Tree(() => twins.Where(t => GodotObject.IsInstanceValid(t.Original)).Select(t => (t.Twin, NodeOf(t.Original))), scene, true), painter);

    /// <summary>Follows a new painter. The meshes change only where another set of surfaces has copies.
    /// ⚠ That drops the surface overrides of a divided mesh, so nothing built for flight may be repainted so
    /// unless it is <see cref="Reserved"/>.</summary>
    public void Repaint(PlanePainter? painter)
    {
        var copied = CopiedBy(painter);
        if (copied.SetEquals(_copied))
        {
            foreach (var ((skin, surface, _), (material, texture)) in _worn)
                Paint(material, skin, texture, surface, painter);
            return;
        }

        bool[]? hidden = _hidden;
        Hide(null, painter);
        foreach (var (instance, (whole, marked)) in _divided)
        {
            if (!GodotObject.IsInstanceValid(instance))
                continue;
            for (int s = 0; s < instance.GetSurfaceOverrideMaterialCount(); s++)
                instance.SetSurfaceOverrideMaterial(s, null);
            instance.Mesh = whole;
            if (marked)
                instance.RemoveMeta(BuiltNode.GamezMeshMeta);
        }

        _divided.Clear();
        _worn.Clear();
        _copied = copied;
        foreach (var tree in _trees)
            Divide(tree, painter);
        Hide(hidden, painter);
    }

    /// <summary>Draws the body without some triangles, flagged by their number in the last answer of <see cref="Drawn"/>, or
    /// whole again for null. Each call starts from the whole. ⚠ For a still picture: it changes the meshes, as
    /// <see cref="Repaint"/> may.</summary>
    public void Hide(bool[]? hidden, PlanePainter? painter)
    {
        foreach (var (instance, mesh) in _cut)
        {
            if (GodotObject.IsInstanceValid(instance))
                instance.Mesh = mesh;
        }

        _cut.Clear();
        _hidden = hidden;
        if (hidden == null)
            return;
        foreach (var (instance, node, surfaces) in _places)
        {
            int all = surfaces.Values.Sum(s => s.Count), left = surfaces.Values.Sum(s => Enumerable.Range(s.First, s.Count).Count(t => !hidden[t]));
            if (left == all || !GodotObject.IsInstanceValid(instance) || (_divided.TryGetValue(instance, out var divided) ? divided.Whole : instance.Mesh) is not ArrayMesh whole)
                continue;

            // What Drawn leaves out, as a sprite, goes once the rest of its mesh has.
            _cut[instance] = instance.Mesh;
            instance.Mesh = Divided(whole, _trees[0], FrameOf(_gamez.Nodes[node]), painter, (s, t) => surfaces.TryGetValue(s, out var at) ? hidden[at.First + t] : left == 0);
        }
    }

    /// <summary>The triangles the plane's body draws as its nodes stand now, whatever its paint. Hidden
    /// nodes and sprites are left out. ⚠ Not for a build with a cockpit interior, which is drawn at another scale.</summary>
    public List<DrawnTriangle> Drawn()
    {
        var drawn = new List<DrawnTriangle>();
        var holes = new Dictionary<Material, PaintHoles?>();
        if (_trees.Count == 0)
            return drawn;
        var body = _trees[0];
        _places.Clear();
        foreach (var (instance, node) in body.Meshes())
        {
            if (node < 0 || node >= _gamez.Nodes.Count || (_divided.TryGetValue(instance, out var divided) ? divided.Whole : _cut.GetValueOrDefault(instance, instance.Mesh)) is not ArrayMesh mesh)
                continue;
            var pose = Transform3D.Identity;
            bool visible = true, passes = false;
            for (Node? at = instance; at is Node3D n; at = at.GetParent())
            {
                visible &= n.Visible;
                if (n.HasMeta(BuiltNode.IndexMeta) && (int)n.GetMeta(BuiltNode.IndexMeta) == _root.Index)
                    break;
                pose = n.Transform * pose;
                passes |= PropParts.Classify(BuiltNode.NameOf(n)) != PropParts.Kind.None;
            }

            if (!visible)
                continue;
            var rest = FrameOf(_gamez.Nodes[node]);
            string path = PathOf(_gamez.Nodes[node]);
            var places = new Dictionary<int, (int First, int Count)>();
            _places.Add((instance, node, places));
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var material = mesh.SurfaceGetMaterial(s);
                var alpha = body.Scene.AlphaOf(material);
                if (mesh.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles || alpha is SceneBuilder.TransparencyClass.BlendCard or SceneBuilder.TransparencyClass.ScissorCard)
                    continue;
                var skin = material as ShaderMaterial;
                string texture = skin != null && body.Scene.TextureOf(skin) is { } name ? Path.GetFileNameWithoutExtension(name) : string.Empty;
                PaintHoles? open = null;
                if (skin != null && alpha != SceneBuilder.TransparencyClass.None && !holes.TryGetValue(skin, out open))
                    holes[skin] = open = HolesOf(skin);
                var arrays = body.Scene.SurfaceArrays(mesh, s);
                var (at, uv, corners) = Corners(arrays);
                bool twoSided = skin != null && ShaderTwins.IsTwoSided(skin), decal = texture.EndsWith("logo", StringComparison.OrdinalIgnoreCase);
                bool clear = alpha != SceneBuilder.TransparencyClass.None, own = skin != null && body.Scene.IsOwn(skin);
                places[s] = (drawn.Count, corners.Length / 3);
                for (int i = 0; i + 2 < corners.Length; i += 3)
                {
                    int a = corners[i], b = corners[i + 1], c = corners[i + 2];
                    var triangle = uv.Length == at.Length ? new PaintTriangle(at[a], at[b], at[c], uv[a], uv[b], uv[c], path, twoSided)
                        : new PaintTriangle(at[a], at[b], at[c], default, default, default, path, twoSided);
                    drawn.Add(new DrawnTriangle(triangle.Placed(pose), triangle.Placed(rest), texture, open, passes || decal, clear, own));
                }
            }
        }

        return drawn;
    }

    private static IEnumerable<(MeshInstance3D Instance, int Node)> Meshes(Node node)
    {
        if (!GodotObject.IsInstanceValid(node))
            yield break;
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mesh && mesh.Name.ToString() == "mesh")
                yield return (mesh, NodeOf(mesh));
            foreach (var below in Meshes(child))
                yield return below;
        }
    }

    private static (Vector3[] At, Vector2[] Uv, int[] Corners) Corners(Godot.Collections.Array arrays)
    {
        var at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        return (at, arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array(), arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil
            ? Enumerable.Range(0, at.Length).ToArray() : arrays[(int)Mesh.ArrayType.Index].AsInt32Array());
    }

    // Holes where the drawn texture is under the half the cutout shaders cut at. Glass thinner than that is one too.
    private static PaintHoles? HolesOf(ShaderMaterial material)
    {
        if (material.GetShaderParameter(Albedo).As<Texture2D>() is not { } texture)
            return null;
        using var image = TextureUpload.ReadBack(texture);
        image.ClearMipmaps();
        if (image.IsCompressed())
            image.Decompress();
        image.Convert(Image.Format.Rgba8);
        byte[] rgba = image.GetData();
        var open = new bool[rgba.Length / 4];
        for (int i = 0; i < open.Length; i++)
            open[i] = rgba[(i * 4) + 3] < 128;
        return Array.Exists(open, o => o) ? new PaintHoles(image.GetWidth(), image.GetHeight(), open) : null;
    }

    private static int NodeOf(MeshInstance3D mesh) =>
        (AddedBy(mesh)?.GetParent() ?? mesh.GetParent()) is { } node && node.HasMeta(BuiltNode.IndexMeta) ? (int)node.GetMeta(BuiltNode.IndexMeta) : -1;

    // The control surface a model pack added to the interior that holds the mesh, or null. It has no gamez
    // node of its own (SceneBuilder.AddPackSurfaces), so it is placed from its parent's.
    private static Node3D? AddedBy(MeshInstance3D mesh) =>
        mesh.GetParent() is Node3D node && node.HasMeta(ControlSurfaces.HingePivotMeta) && !node.HasMeta(BuiltNode.IndexMeta) ? node : null;

    // One part of a surface's triangles, with the vertices it uses in an order of its own.
    private static Godot.Collections.Array Part(Godot.Collections.Array arrays, List<int> corners)
    {
        int vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
        bool indexed = arrays[(int)Mesh.ArrayType.Index].VariantType != Variant.Type.Nil;
        var order = corners;
        int[] index = Array.Empty<int>();
        if (indexed)
        {
            order = corners.Distinct().ToList();
            var at = order.Select((v, i) => (v, i)).ToDictionary(p => p.v, p => p.i);
            index = corners.Select(c => at[c]).ToArray();
        }

        T[] Pick<T>(T[] all)
        {
            int each = all.Length / vertices;
            var some = new T[order.Count * each];
            for (int i = 0; i < order.Count; i++)
                Array.Copy(all, order[i] * each, some, i * each, each);
            return some;
        }

        var part = new Godot.Collections.Array();
        part.Resize((int)Mesh.ArrayType.Max);
        for (int a = 0; a < (int)Mesh.ArrayType.Max; a++)
        {
            part[a] = a == (int)Mesh.ArrayType.Index ? (indexed ? index : default(Variant)) : arrays[a].VariantType switch
            {
                Variant.Type.PackedVector3Array => Pick(arrays[a].AsVector3Array()),
                Variant.Type.PackedVector2Array => Pick(arrays[a].AsVector2Array()),
                Variant.Type.PackedColorArray => Pick(arrays[a].AsColorArray()),
                Variant.Type.PackedFloat32Array => Pick(arrays[a].AsFloat32Array()),
                Variant.Type.PackedByteArray => Pick(arrays[a].AsByteArray()),
                Variant.Type.PackedInt32Array => Pick(arrays[a].AsInt32Array()),
                _ => default,
            };
        }

        return part;
    }

    private static void Paint(ShaderMaterial material, ShaderMaterial skin, string texture, string? surface, PlanePainter? painter) =>
        material.SetShaderParameter(Albedo, surface != null && painter?.CopyFor(texture, surface) is { } copy
            ? copy : skin.GetShaderParameter(Albedo));

    private void Add(Tree tree, PlanePainter? painter)
    {
        _trees.Add(tree);
        if (!Reserved && painter is not { HasCopies: true })
            return;
        if (_copied.Count == 0)
            _copied = CopiedBy(painter);
        Divide(tree, painter);
    }

    private HashSet<(string Texture, string Surface)> CopiedBy(PlanePainter? painter)
    {
        if (!Reserved && painter is not { HasCopies: true })
            return new();
        var surfaces = _surfaces();
        return surfaces.Textures.SelectMany(t => surfaces.Of(t)!.Names.Select(s => (Texture: t.ToLowerInvariant(), Surface: s)))
            .Where(s => Reserved || painter!.Scheme.DividesSurfaces || painter.CopyFor(s.Texture, s.Surface) != null).ToHashSet();
    }

    private void Divide(Tree tree, PlanePainter? painter)
    {
        if (_copied.Count == 0)
            return;
        foreach (var (instance, node) in tree.Meshes())
        {
            if (node < 0 || node >= _gamez.Nodes.Count || instance.Mesh is not ArrayMesh whole || _divided.ContainsKey(instance)
                || Divided(whole, tree, FrameOf(_gamez.Nodes[node]) * (AddedBy(instance)?.Transform ?? Transform3D.Identity), painter) is not { } divided)
            {
                continue;
            }

            instance.Mesh = divided;
            // A hull read off the mesh must not follow the paint.
            bool mark = !instance.HasMeta(BuiltNode.GamezMeshMeta);
            if (mark)
                instance.SetMeta(BuiltNode.GamezMeshMeta, whole);
            _divided[instance] = (whole, mark);
        }
    }

    // The mesh with its copied surfaces' triangles last, each in a mesh surface of its own, or null where
    // it shows none. What is left keeps its material and its order. With hidden, which tells a triangle by its mesh
    // surface and number, it is never null and lacks those.
    private ArrayMesh? Divided(ArrayMesh whole, Tree tree, in Transform3D frame, PlanePainter? painter, Func<int, int, bool>? hidden = null)
    {
        string? TextureOf(int s) => whole.SurfaceGetMaterial(s) is ShaderMaterial skin && tree.Scene.TextureOf(skin) is { } texture
            ? Path.GetFileNameWithoutExtension(texture).ToLowerInvariant() : null;
        if (hidden == null && !Enumerable.Range(0, whole.GetSurfaceCount()).Any(s => TextureOf(s) is { } t && _copied.Any(c => c.Texture == t)))
            return null;
        var mesh = new ArrayMesh();
        var copies = new List<(Godot.Collections.Array Arrays, ShaderMaterial Material, string Name)>();
        void Emit(Mesh.PrimitiveType type, Godot.Collections.Array arrays, Material material, string name)
        {
            mesh.AddSurfaceFromArrays(type, arrays);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
            mesh.SurfaceSetName(mesh.GetSurfaceCount() - 1, name);
        }

        for (int s = 0; s < whole.GetSurfaceCount(); s++)
        {
            var arrays = tree.Scene.SurfaceArrays(whole, s);
            string name = whole.SurfaceGetName(s);
            var type = whole.SurfaceGetPrimitiveType(s);
            if (hidden != null)
            {
                var shown = type == Mesh.PrimitiveType.Triangles ? Corners(arrays).Corners.Where((_, i) => !hidden(s, i / 3)).ToList() : null;
                if (shown?.Count == 0 || (shown == null && hidden(s, 0)))
                    continue;
                arrays = shown == null ? arrays : Part(arrays, shown);
            }

            if (type != Mesh.PrimitiveType.Triangles || TextureOf(s) is not { } texture || whole.SurfaceGetMaterial(s) is not ShaderMaterial skin
                || Parts(arrays, texture, ShaderTwins.IsTwoSided(skin), tree.Placed, frame) is not { } parts)
            {
                Emit(type, arrays, whole.SurfaceGetMaterial(s), name);
                continue;
            }

            foreach (var ((surface, back), corners) in parts)
            {
                if (surface == null && back == null)
                {
                    Emit(type, Part(arrays, corners), skin, name);
                    continue;
                }

                if (!_worn.TryGetValue((skin, surface, back), out var worn))
                {
                    _worn[(skin, surface, back)] = worn = (tree.Scene.SurfaceCopy(skin, back), texture);
                    Paint(worn.Material, skin, texture, surface, painter);
                }

                copies.Add((Part(arrays, corners), worn.Material, surface ?? name));
            }
        }

        foreach (var (arrays, material, name) in copies)
            Emit(Mesh.PrimitiveType.Triangles, arrays, material, name);
        return copies.Count > 0 || hidden != null ? mesh : null;
    }

    // The corners of each part of one mesh surface, or null where none of it has a copy. A two-sided
    // triangle whose faces differ goes into two parts, one per face.
    private Dictionary<(string? Surface, bool? Back), List<int>>? Parts(Godot.Collections.Array arrays, string texture, bool twoSided, bool placed, in Transform3D frame)
    {
        if (!_copied.Any(c => c.Texture == texture) || _surfaces().Of(texture) is not { } surfaces)
            return null;
        var (at, uv, index) = Corners(arrays);
        var parts = new Dictionary<(string?, bool?), List<int>>();
        for (int i = 0; i + 2 < index.Length && uv.Length == at.Length; i += 3)
        {
            int a = index[i], b = index[i + 1], c = index[i + 2];
            var (front, back) = surfaces.Match(new PaintTriangle(at[a], at[b], at[c], uv[a], uv[b], uv[c], string.Empty, false).Placed(frame), placed);
            string? Copied(string surface) => _copied.Contains((texture, surface)) ? surface : null;
            string? on = Copied(front), behind = twoSided ? Copied(back) : on;
            foreach (var part in on == behind ? new (string?, bool?)[] { (on, null) } : new (string?, bool?)[] { (on, false), (behind, true) })
            {
                if (!parts.TryGetValue(part, out var corners))
                    parts[part] = corners = new List<int>();
                corners.AddRange(new[] { a, b, c });
            }
        }

        return parts.Keys.Any(p => p.Item1 != null) ? parts : null;
    }

    // Where a node stands in the model's rest frame, the one PlaneSurfaces divides in.
    private Transform3D FrameOf(GameZNode node)
    {
        var frame = Transform3D.Identity;
        for (var at = node; at != null && at != _root; at = _gamez.ParentOf(at))
            frame = (at.Local ?? Transform3D.Identity) * frame;
        return frame;
    }

    // The node's path below the root, as PlaneSurfaces writes it.
    private string PathOf(GameZNode node)
    {
        string path = string.Empty;
        for (var at = node; at != null && at != _root; at = _gamez.ParentOf(at))
            path = "/" + at.Name + path;
        return path;
    }

    private sealed record Tree(Func<IEnumerable<(MeshInstance3D Instance, int Node)>> Meshes, SceneBuilder Scene, bool Placed);
}
