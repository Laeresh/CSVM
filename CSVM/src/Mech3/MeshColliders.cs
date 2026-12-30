using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Mech3.Files;
using Godot;

namespace CSVM.Mech3;

/// <summary>The collision bodies of one gamez's meshes, for the <see cref="SceneBuilder"/> that builds their nodes. It
/// carves a mesh into one trimesh per surface class and soil, solid from the side each polygon is seen from.</summary>
public sealed class MeshColliders
{
    private readonly GameZ _gamez;
    private readonly Dictionary<int, List<(string Name, string? Surface, int SurfaceId, List<ConcavePolygonShape3D> Shapes)>> _byMesh = new();

    /// <summary>No body is built until <see cref="Attach"/> asks for one.</summary>
    public MeshColliders(GameZ gamez) => _gamez = gamez;

    /// <summary>How many bodies <see cref="Attach"/> has made.</summary>
    public int Count { get; private set; }

    /// <summary>Collision faces built one-sided against two-sided, per surface class, counted per
    /// BUILT MESH the way <see cref="SceneBuilder.FlaggedPolygonCount"/> is. One-sided is the polygon clearing
    /// <c>SHOW_BACKFACE</c>, which the original's ray test culls from behind.
    /// ⚠ Keep this census. A chapter reading zero one-sided faces is indistinguishable from the
    /// old blanket two-sided flag, and only this count tells them apart.</summary>
    public SortedDictionary<string, (int OneSided, int TwoSided)> Sidedness { get; } = new();

    /// <summary>Collidable back-to-back pairs: one quad authored twice over the same vertices in
    /// opposite winding (docs/formats/gotchas.md). Both halves stay solid once sidedness is
    /// honoured, each from its own front, so a pair loses nothing.</summary>
    public int BackToBackCount { get; private set; }

    /// <summary>Puts one static trimesh body on <paramref name="parent"/> PER (SURFACE CLASS, SOIL) pair actually present
    /// in the mesh, not one body for the whole mesh (see <see cref="ForMesh"/>). The parent node carries the world
    /// transform, so each collider lines up with the rendered surface it was carved from. Shapes are cached per mesh
    /// index and shared across instances (shapes are resources). A billboard's mesh is drawn round
    /// <paramref name="pivot"/>, which is zero for any other.</summary>
    public void Attach(Node3D parent, int meshIndex, Vector3 pivot, bool canModify)
    {
        bool tracked = false;
        foreach (var (name, surface, surfaceId, shapes) in ForMesh(meshIndex, pivot))
        {
            // ⚠ Keep the distinct per-bucket names rather than "col" for all of them. Sibling
            // bodies sharing a requested name are renamed to an opaque "@StaticBody3D@N",
            // breaking ColliderOverlay's "col" check once a mesh splits in two.
            var body = new StaticBody3D { Name = name };
            // ⚠ A bucket's one-sided and two-sided halves share ONE body. Two bodies would collide
            // with the naming rule above, and every meta, count and OwnerOf answer below is per
            // bucket, not per shape.
            foreach (var shape in shapes)
                body.AddChild(new CollisionShape3D { Shape = shape });
            // Stamp the struck-surface class (water / buildings), so a weapon impact can pick the
            // right IMPACT variant. 'default' (terrain / anything unclassified) is the
            // common case and stamps nothing.
            if (surface != null)
                body.SetMeta(SceneBuilder.SurfaceMeta, surface);
            // Every body carries the original's numeric surface id too, a different name space
            // from the class string above (see SceneBuilder.SurfaceIdMeta).
            body.SetMeta(SceneBuilder.SurfaceIdMeta, surfaceId);
            // The node's own crater gate, stamped per body since a weapon reads the body it struck.
            if (canModify)
                body.SetMeta(SceneBuilder.CanModifyMeta, true);
            parent.AddChild(body);
            Count++;
            tracked = true;
        }
        // Collision follows the node's tree visibility from here on; nothing else writes
        // Disabled (WorldCollision).
        if (tracked)
        {
            WorldCollision.Track(parent);
        }
    }

    // Same triangulation as SceneBuilder.EmitPolygon/PolygonArea (strip order for tri_strips, a fan
    // otherwise), but positions only, a collision shape carries no material/UV/normal data.
    // ⚠ Do not filter polygons here by texture alpha. The original's weapon ray reads no texture
    // at all (docs/org/weaponRay.md), so an alpha-cutout card is solid to it too.
    // With `flip` each triangle is reversed, which is what a one-sided shape needs (see ForMesh).
    private static void EmitFaces(GameZMesh mesh, GameZPolygon poly, Vector3 offset,
        List<Vector3> faces, bool flip = false)
    {
        int n = poly.VertexIndices.Count;
        if (n < 3)
            return;
        Vector3 Pos(int i) => mesh.Vertices[poly.VertexIndices[i]] - offset;
        void Tri(int a, int b, int c)
        {
            faces.Add(Pos(a));
            faces.Add(Pos(flip ? c : b));
            faces.Add(Pos(flip ? b : c));
        }
        if (poly.TriangleStrip)
        {
            for (int i = 0; i + 2 < n; i++)
            {
                if ((i & 1) == 0)
                    Tri(i, i + 1, i + 2);
                else
                    Tri(i, i + 2, i + 1);
            }
        }
        else
        {
            for (int i = 1; i + 1 < n; i++)
                Tri(0, i, i + 1);
        }
    }

    // One trimesh of a surface class's faces, skipped when that half is empty so a class present in
    // one sidedness alone still costs one shape.
    private static void AddShape(List<ConcavePolygonShape3D> into, List<Vector3> faces, bool backface)
    {
        if (faces.Count == 0)
            return;
        var shape = new ConcavePolygonShape3D { BackfaceCollision = backface };
        shape.SetFaces(faces.ToArray());
        into.Add(shape);
    }

    // One quad authored twice over the same corners in opposite winding: how the data gives a
    // one-sided surface a front and a back. Matched on the corner SET, not the loop, since a strip
    // and a fan over the same corners are the same face. The Newell normal separates the two.
    private static int BackToBackPairs(GameZMesh mesh)
    {
        var byCorners = new Dictionary<string, List<Vector3>>();
        foreach (var poly in mesh.Polygons)
        {
            if (poly.VertexIndices.Count < 3)
                continue;
            int[] corners = poly.VertexIndices.ToArray();
            Array.Sort(corners);
            string key = string.Join(",", corners);
            if (!byCorners.TryGetValue(key, out var normals))
                byCorners[key] = normals = new List<Vector3>();
            normals.Add(SceneBuilder.NewellNormal(mesh, poly));
        }

        int pairs = 0;
        foreach (var normals in byCorners.Values)
        {
            for (int i = 0; i < normals.Count; i++)
            {
                for (int j = i + 1; j < normals.Count; j++)
                {
                    if (normals[i].Dot(normals[j]) < 0f)
                        pairs++;
                }
            }
        }
        return pairs;
    }

    // This mesh's colliding geometry split into one trimesh per (surface class, soil) pair actually
    // present, each polygon's own material deciding which shape it joins. The soil split is what
    // lets a body's SurfaceIdMeta be every struck polygon's own soil, as the original reads it per
    // polygon (docs/org/weaponImpact.md). Within a class the soil with the most polygons keeps the
    // class's plain name and comes first; any other soil is suffixed. Cached per mesh.
    // ⚠ Do not merge buckets by area or count; a coastal tile's water or a shed's default wall then reads wrong.
    private List<(string Name, string? Surface, int SurfaceId, List<ConcavePolygonShape3D> Shapes)> ForMesh(int meshIndex, Vector3 pivot)
    {
        if (_byMesh.TryGetValue(meshIndex, out var cached))
            return cached;
        var mesh = _gamez.Meshes[meshIndex];
        // "" stands in for the untagged/default bucket: Dictionary<TKey> needs a non-null key.
        const string defaultTag = "";
        var buckets = new Dictionary<(string Tag, int Soil), (List<Vector3> OneSided, List<Vector3> TwoSided, int Polys)>();
        foreach (var poly in mesh.Polygons)
        {
            bool hasMaterial = poly.MaterialIndex >= 0 && poly.MaterialIndex < _gamez.Materials.Count;
            var material = hasMaterial ? _gamez.Materials[poly.MaterialIndex] : null;
            string tag = SurfaceClass.Of(material?.TextureName) ?? defaultTag;
            var key = (tag, material?.SoilId ?? 0);
            if (!buckets.TryGetValue(key, out var faces))
                faces = (new List<Vector3>(), new List<Vector3>(), 0);
            buckets[key] = faces with { Polys = faces.Polys + 1 };
            // ⚠ The one-sided half is emitted REVERSED. The source's visible side is Godot's BACK
            // face, but a shape without BackfaceCollision is solid along Godot's own face normals
            // (docs/formats/gotchas.md). Unreversed it would be solid from behind alone.
            EmitFaces(mesh, poly, pivot,
                poly.ShowBackface ? faces.TwoSided : faces.OneSided, flip: !poly.ShowBackface);
            CountSidedness(tag, poly.ShowBackface);
        }
        BackToBackCount += BackToBackPairs(mesh);
        var result = new List<(string, string?, int, List<ConcavePolygonShape3D>)>();
        // Classes in first-seen order, as the bodies were ordered before the soil split.
        foreach (var tag in buckets.Keys.Select(k => k.Tag).Distinct().ToList())
        {
            var soils = buckets.Where(kv => kv.Key.Tag == tag)
                .OrderByDescending(kv => kv.Value.Polys)
                .ThenBy(kv => kv.Key.Soil)
                .ToList();
            string className = tag == defaultTag ? "col" : $"col_{tag}";
            bool first = true;
            foreach (var (key, faces) in soils)
            {
                // A polygon is solid from the side it is seen from and no other, the test the
                // original runs (docs/org/weaponRay.md). The winding is per polygon, and
                // `chapter-census` is the tripwire for a down-wound tile a plane falls through.
                var shapes = new List<ConcavePolygonShape3D>();
                AddShape(shapes, faces.OneSided, backface: false);
                AddShape(shapes, faces.TwoSided, backface: true);
                if (shapes.Count == 0)
                    continue;
                string name = first ? className : $"{className}_soil{key.Soil.ToString(CultureInfo.InvariantCulture)}";
                first = false;
                result.Add((name, tag == defaultTag ? null : tag, key.Soil, shapes));
            }
        }
        _byMesh[meshIndex] = result;
        return result;
    }

    // The sidedness census, keyed by the same surface class the bodies are named for, so the printed
    // line and the body names agree. The key "" is ForMesh's untagged bucket.
    private void CountSidedness(string tag, bool showBackface)
    {
        Sidedness.TryGetValue(tag, out var seen);
        Sidedness[tag] = showBackface
            ? (seen.OneSided, seen.TwoSided + 1)
            : (seen.OneSided + 1, seen.TwoSided);
    }
}
