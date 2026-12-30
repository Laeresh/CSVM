using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using CSVM.Mech3.Files;
using Godot;

namespace CSVM.Mech3.Paint;

/// <summary>One triangle of a plane as it is drawn, in the model root's rest frame. Its corners run
/// counter-clockwise seen from its visible side.</summary>
/// <param name="Path">The model node names down to its mesh, split by '/', which name its part.</param>
/// <param name="TwoSided">Whether it is drawn from behind as well.</param>
public readonly record struct PaintTriangle(Vector3 A, Vector3 B, Vector3 C, Vector2 Ua, Vector2 Ub, Vector2 Uc, string Path, bool TwoSided)
{
    public Vector3 Centre => (A + B + C) / 3f;

    /// <summary>Gets the outward normal, as long as twice the area.</summary>
    public Vector3 Normal => (B - A).Cross(C - A);

    /// <summary>Gets the same triangle seen from behind.</summary>
    public PaintTriangle Reversed => new(A, C, B, Ua, Uc, Ub, Path, TwoSided);

    /// <summary>The triangle placed by <paramref name="at"/>, its corners swapped where that mirrors it.</summary>
    public PaintTriangle Placed(in Transform3D at)
    {
        var placed = this with { A = at * A, B = at * B, C = at * C };
        return at.Basis.Determinant() < 0f ? placed.Reversed : placed;
    }
}

/// <summary>
/// The surfaces of one plane: for each of its textures, the pieces a player sees as one. No texel
/// appears at two places inside one, tiled pieces apart. A paint job stores a surface's own paint under its name. The
/// names come from the original model alone, or from a pack's where it lays a texture out anew (<see cref="PaintModel"/>).
/// Rules, names and the list per plane: docs/formats/paint.md, "Surfaces".
/// ⚠ Any change to a rule here can rename a surface, and saved paint jobs then lose its paint.
/// </summary>
public sealed class PlaneSurfaces
{
    private static readonly ConditionalWeakTable<GameZ, Dictionary<string, PlaneSurfaces>> Known = new();

    private readonly Dictionary<string, IReadOnlyList<PaintTriangle>> _triangles;
    private readonly Dictionary<string, SkinSurfaces> _skins = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The surfaces of <paramref name="stock"/>, null for none, with those of some textures divided from other triangles.</summary>
    internal PlaneSurfaces(Dictionary<string, IReadOnlyList<PaintTriangle>> triangles, PlaneSurfaces? stock = null) => (_triangles, Stock) = (triangles, stock);

    /// <summary>Gets the textures the plane's outside wears, in name order, without extension.</summary>
    public IEnumerable<string> Textures =>
        _triangles.Keys.Union(Stock?.Textures ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the original plane's surfaces where these are a pack's over them, else null.</summary>
    internal PlaneSurfaces? Stock { get; }

    /// <summary>The surfaces of the plane at <paramref name="root"/>, worked out once per archive.</summary>
    public static PlaneSurfaces For(GameZ gamez, GameZNode root)
    {
        var planes = Known.GetOrCreateValue(gamez);
        lock (planes)
        {
            if (!planes.TryGetValue(root.Name, out var known))
                planes[root.Name] = known = new PlaneSurfaces(Outside(gamez, root).ToDictionary(t => t.Key, t => (IReadOnlyList<PaintTriangle>)t.Value, StringComparer.OrdinalIgnoreCase));
            return known;
        }
    }

    /// <summary>The surfaces of one texture, or null for one the outside does not wear.</summary>
    public SkinSurfaces? Of(string texture)
    {
        string stem = _triangles.ContainsKey(texture) ? texture : Path.GetFileNameWithoutExtension(texture);
        lock (_skins)
        {
            if (!_skins.TryGetValue(stem, out var skin) && _triangles.TryGetValue(stem, out var triangles))
                _skins[stem] = skin = SkinSurfaces.Divide(triangles);
            return skin ?? Stock?.Of(texture);
        }
    }

    /// <summary>The triangles that wear a texture, or null for one the outside does not wear.</summary>
    internal IReadOnlyList<PaintTriangle>? Triangles(string texture) => _triangles.GetValueOrDefault(texture) ?? Stock?.Triangles(texture);

    // The nearest model at rest, undamaged, whatever a build asks for, by texture. Everything left out
    // (damage, wreck, hook, cockpit) takes the name of the surface it stands in for (SkinSurfaces.Match).
    private static Dictionary<string, List<PaintTriangle>> Outside(GameZ gamez, GameZNode root)
    {
        var found = new Dictionary<string, List<PaintTriangle>>(StringComparer.OrdinalIgnoreCase);
        void Walk(GameZNode node, Transform3D at, string path)
        {
            if (node.Kind == "Lod" && node.LodRangeMin != 0f)
                return;
            if (node.MeshIndex >= 0 && node.MeshIndex < gamez.Meshes.Count)
                Read(gamez.Meshes[node.MeshIndex], at, path);
            foreach (var child in gamez.ChildrenOf(node))
            {
                if (!AirframeParts.LeavesOutside(child.Name))
                    Walk(child, at * (child.Local ?? Transform3D.Identity), path + "/" + child.Name);
            }
        }

        void Read(GameZMesh mesh, Transform3D at, string path)
        {
            foreach (var poly in mesh.Polygons)
            {
                if (poly.UvCoords is not { } uvs || poly.MaterialIndex < 0 || poly.MaterialIndex >= gamez.Materials.Count
                    || gamez.Materials[poly.MaterialIndex].TextureName is not { } texture)
                {
                    continue;
                }

                string stem = Path.GetFileNameWithoutExtension(texture);
                if (!found.TryGetValue(stem, out var list))
                    found[stem] = list = new List<PaintTriangle>();
                int n = Math.Min(poly.VertexIndices.Count, uvs.Count);
                // Triangulated and wound as SceneBuilder.EmitPolygon does.
                for (int i = 0; i + 2 < n; i++)
                {
                    var (a, b, c) = !poly.TriangleStrip ? (0, i + 1, i + 2) : (i & 1) == 0 ? (i, i + 1, i + 2) : (i, i + 2, i + 1);
                    Vector3 Pos(int corner) => mesh.Vertices[poly.VertexIndices[corner]];
                    var triangle = new PaintTriangle(Pos(a), Pos(b), Pos(c), uvs[a], uvs[b], uvs[c], path, poly.ShowBackface).Placed(at);
                    if (triangle.Normal.LengthSquared() > 1e-12f)
                        list.Add(triangle);
                }
            }
        }

        Walk(root, Transform3D.Identity, string.Empty);
        return found;
    }
}
