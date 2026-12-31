using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using Godot;

namespace CSVM.Mech3.Vegetation;

/// <summary>
/// The floors of the hangars and buildings a mission stands, which no Rich vegetation grows on or within the
/// chapter's clearance of. A hangar is a rearm base's building (<c>rabaset</c>n) or a Capture the Flag base
/// (<c>ctf_</c>n). A building is a node the chapter's vegetation entry lists, or one a
/// generated world stood, whose airfield clearing is a footprint too. A hangar's footprint is the convex hull of its own
/// geometry in world XZ, nearest LOD. A listed building's is one hull per connected mesh piece, so a village clears each
/// house, and a stood model's one a mesh. See the module entry, docs/architecture/Mech3.md.
/// </summary>
public sealed class HangarFootprints
{
    /// <summary>The clearance a chapter that names none keeps, in metres.</summary>
    public const float DefaultClearanceM = 5f;

    private const float CellM = 32f;

    // The grown outline circumscribes the clearance's rounded ring with this many sides a corner.
    private const int GrowSides = 16;

    private readonly List<Vector2[]> _outlines;
    private readonly Vector2[]?[] _grown;
    private readonly int _hangars;
    private readonly Dictionary<(int X, int Z), List<int>> _cells = new();

    /// <summary>The hangars' and then the buildings' outlines in world XZ, each convex and counter-clockwise. Each is
    /// kept <paramref name="clearance"/> metres clear beyond every reach a caller asks about.</summary>
    public HangarFootprints(IEnumerable<Vector2[]> hangars, IEnumerable<Vector2[]>? buildings = null, float clearance = 0f)
    {
        _outlines = hangars.Where(o => o.Length >= 3).ToList();
        _hangars = _outlines.Count;
        _outlines.AddRange((buildings ?? Array.Empty<Vector2[]>()).Where(o => o.Length >= 3));
        Clearance = Math.Max(clearance, 0f);
        float r = Clearance / MathF.Cos(MathF.PI / GrowSides);
        // Grown on first read (Grown): only the triangle queries read a grown outline. Its box is the outline's grown by
        // r, since GrowSides is a multiple of four and so reaches each axis.
        _grown = new Vector2[]?[_outlines.Count];
        for (int k = 0; k < _outlines.Count; k++)
        {
            Vector2 lo = _outlines[k][0], hi = lo;
            foreach (var v in _outlines[k])
            {
                lo = lo.Min(v);
                hi = hi.Max(v);
            }
            float g = Math.Max(r, 0f);
            (lo, hi) = (lo - new Vector2(g, g), hi + new Vector2(g, g));
            for (int cz = Cell(lo.Y); cz <= Cell(hi.Y); cz++)
            {
                for (int cx = Cell(lo.X); cx <= Cell(hi.X); cx++)
                {
                    if (!_cells.TryGetValue((cx, cz), out var list))
                        _cells[(cx, cz)] = list = new List<int>();
                    list.Add(k);
                }
            }
        }
    }

    /// <summary>No hangar: covers nothing.</summary>
    public static HangarFootprints None { get; } = new(Array.Empty<Vector2[]>());

    /// <summary>The outlines, each a convex polygon in world XZ, counter-clockwise: the hangars, then the buildings.</summary>
    public IReadOnlyList<Vector2[]> Outlines => _outlines;

    /// <summary>The hangars' outlines alone, the head of <see cref="Outlines"/>.</summary>
    public IReadOnlyList<Vector2[]> HangarOutlines => _outlines.GetRange(0, _hangars);

    /// <summary>The metres every footprint is kept clear by, beyond the reach a caller passes.</summary>
    public float Clearance { get; }

    /// <summary>The outlines grown by <see cref="Clearance"/>, fanned into triangles, three corners each at height zero,
    /// for a clip that cuts by XZ alone.</summary>
    public IReadOnlyList<Vector3> Triangles => Fan(Enumerable.Range(0, _grown.Length));

    /// <summary>Whether a node is a building to <paramref name="names"/>: one equal to its name, or one ending in
    /// <c>*</c> its name starts with, ignoring case.</summary>
    public static bool IsBuilding(string name, IEnumerable<string> names) =>
        names.Any(n => n.EndsWith('*')
            ? name.StartsWith(n[..^1], StringComparison.OrdinalIgnoreCase)
            : string.Equals(name, n, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a gamez node is a hangar by its name: <c>rabaset</c> and anything after, or <c>ctf_</c> and digits.</summary>
    public static bool IsHangar(string name) =>
        name.StartsWith("rabaset", StringComparison.OrdinalIgnoreCase)
        || (name.Length > 4 && name.StartsWith("ctf_", StringComparison.OrdinalIgnoreCase) && name[4..].All(char.IsAsciiDigit));

    /// <summary>The footprints of the hangars, and the nodes <paramref name="isBuilding"/> names, that stand once
    /// <paramref name="setup"/> has run, kept <paramref name="clearance"/> clear. One stands when it and every ancestor
    /// are on, by the script's last switch, else by its built node in <paramref name="world"/>. That is the built
    /// switch, never the record's ACTIVE bit, which a script overrides. One <paramref name="world"/> never built does
    /// not stand. Every one stands with neither.</summary>
    public static HangarFootprints Of(GameZ gamez, INodeSwitches? setup = null, Node? world = null, string worldName = "world1",
        Func<string, bool>? isBuilding = null, float clearance = 0f) =>
        Of(gamez, setup, world == null ? null : BuiltNode.ByIndex(world).ToDictionary(b => b.Key, b => b.Value.Visible), worldName, isBuilding, clearance);

    /// <summary>The convex hull of a point set, counter-clockwise; empty for fewer than three distinct points.</summary>
    public static Vector2[] Hull(IEnumerable<Vector2> points)
    {
        // As Distinct().OrderBy(X).ThenBy(Y): first occurrences, a stable sort on X then Y, without the LINQ pipeline.
        var seen = new HashSet<Vector2>();
        var order = new List<(Vector2 V, int At)>();
        foreach (var v in points)
        {
            if (seen.Add(v))
                order.Add((v, order.Count));
        }
        order.Sort((a, b) =>
        {
            int c = a.V.X.CompareTo(b.V.X);
            c = c != 0 ? c : a.V.Y.CompareTo(b.V.Y);
            return c != 0 ? c : a.At.CompareTo(b.At);
        });
        var p = order.ConvertAll(o => o.V);
        if (p.Count < 3)
            return Array.Empty<Vector2>();
        var hull = new List<Vector2>();
        // The lower chain left to right, then the upper chain back, each dropping a corner that does not turn left.
        for (int pass = 0; pass < 2; pass++)
        {
            int start = hull.Count;
            foreach (var v in pass == 0 ? p : Enumerable.Reverse(p))
            {
                while (hull.Count >= start + 2 && (hull[^1] - hull[^2]).Cross(v - hull[^2]) <= 0f)
                    hull.RemoveAt(hull.Count - 1);
                hull.Add(v);
            }
            hull.RemoveAt(hull.Count - 1);
        }
        return hull.Count >= 3 ? hull.ToArray() : Array.Empty<Vector2>();
    }

    /// <summary>As <see cref="Triangles"/>, only the footprints whose grown outline may reach the box from
    /// <paramref name="lo"/> to <paramref name="hi"/> in world XZ.</summary>
    public IReadOnlyList<Vector3> TrianglesNear(Vector2 lo, Vector2 hi)
    {
        var near = new SortedSet<int>();
        for (int cz = Cell(lo.Y); cz <= Cell(hi.Y); cz++)
        {
            for (int cx = Cell(lo.X); cx <= Cell(hi.X); cx++)
            {
                if (_cells.TryGetValue((cx, cz), out var list))
                    near.UnionWith(list);
            }
        }
        return Fan(near);
    }

    /// <summary>Whether a world point lies inside a footprint, or within <paramref name="margin"/> plus
    /// <see cref="Clearance"/> metres outside one. A negative total shrinks each footprint by it.</summary>
    public bool Covers(float x, float z, float margin = 0f)
    {
        margin += Clearance;
        var p = new Vector2(x, z);
        float r = Math.Max(margin, 0f);
        for (int cz = Cell(z - r); cz <= Cell(z + r); cz++)
        {
            for (int cx = Cell(x - r); cx <= Cell(x + r); cx++)
            {
                if (!_cells.TryGetValue((cx, cz), out var list))
                    continue;
                foreach (int k in list)
                {
                    if (Covers(_outlines[k], p, margin))
                        return true;
                }
            }
        }
        return false;
    }

    /// <inheritdoc cref="Covers(float, float, float)"/>
    public bool Covers(Vector3 at, float margin = 0f) => Covers(at.X, at.Z, margin);

    /// <summary>As <see cref="Of(GameZ, INodeSwitches?, Node?, string, Func{string, bool}?, float)"/>, the built world read as each built node's
    /// switch by gamez index. An ancestor never built takes no switch, as <c>MissionSetup.Apply</c> reaches none.</summary>
    internal static HangarFootprints Of(GameZ gamez, INodeSwitches? setup, IReadOnlyDictionary<int, bool>? built, string worldName = "world1",
        Func<string, bool>? isBuilding = null, float clearance = 0f)
    {
        var switched = setup?.Switches(gamez, built == null ? null : built.ContainsKey) ?? new Dictionary<int, bool>();
        var parent = new Dictionary<int, int>();
        foreach (var node in gamez.Nodes)
        {
            foreach (int c in node.Children)
                parent.TryAdd(c, node.Index);
        }
        bool On(int index) => switched.TryGetValue(index, out bool on) ? on : built == null || built.GetValueOrDefault(index, true);
        bool Stands(GameZNode node)
        {
            if (built != null && !built.ContainsKey(node.Index))
                return false;
            for (int at = node.Index; ; at = parent[at])
            {
                if (!On(at))
                    return false;
                if (!parent.ContainsKey(at))
                    return true;
            }
        }

        // Each hangar's subtree by node index, so the world walk's transforms place its vertices. A building's subtree
        // is marked -1, a stood model's -2, and a hangar under or over it stays the hangar's.
        var owner = new Dictionary<int, int>();
        var points = new List<List<Vector2>>();
        void Own(GameZNode node, int slot)
        {
            var open = new Stack<int>(new[] { node.Index });
            while (open.Count > 0)
            {
                int at = open.Pop();
                if (at < 0 || at >= gamez.Nodes.Count || !owner.TryAdd(at, slot))
                    continue;
                foreach (int c in gamez.Nodes[at].Children)
                    open.Push(c);
            }
        }
        foreach (var node in gamez.Nodes)
        {
            if (!IsHangar(node.Name) || owner.ContainsKey(node.Index) || !Stands(node))
                continue;
            points.Add(new List<Vector2>());
            Own(node, points.Count - 1);
        }
        var stood = gamez.LaidGround?.ObjectNodes;
        if (isBuilding != null || stood != null)
        {
            foreach (var node in gamez.Nodes)
            {
                bool model = stood?.Contains(node.Index) == true;
                if ((model || isBuilding?.Invoke(node.Name) == true) && !owner.ContainsKey(node.Index) && Stands(node))
                    Own(node, model ? -2 : -1);
            }
        }
        var pieces = gamez.LaidGround?.AirfieldClearing().ToList() ?? new List<Vector2[]>();
        if (owner.Count == 0 && pieces.Count == 0)
            return None;
        var groups = new Dictionary<GameZMesh, int[][]>(ReferenceEqualityComparer.Instance);
        var wholes = new Dictionary<GameZMesh, Vector2[]>(ReferenceEqualityComparer.Instance);
        VegetationGround.WalkWorld(gamez, worldName, (node, mesh, xf) =>
        {
            if (!owner.TryGetValue(node.Index, out int h))
                return;
            if (h == -2)
            {
                pieces.Add(Whole(mesh, xf, wholes));
                return;
            }
            if (h < 0)
            {
                if (!groups.TryGetValue(mesh, out var grouped))
                    groups[mesh] = grouped = Groups(mesh);
                pieces.AddRange(Pieces(mesh, xf, grouped));
                return;
            }
            foreach (var v in mesh.Vertices)
            {
                var p = xf * v;
                points[h].Add(new Vector2(p.X, p.Z));
            }
        });
        return new HangarFootprints(points.Select(Hull), pieces, clearance);
    }

    /// <summary>The XZ hull of each connected piece of a mesh, vertices joined by sharing a polygon, placed by <paramref name="xf"/>.</summary>
    internal static IEnumerable<Vector2[]> Pieces(GameZMesh mesh, Transform3D xf) => Pieces(mesh, xf, Groups(mesh));

    /// <summary>The one XZ hull of a mesh's drawn vertices, placed by <paramref name="xf"/>. <paramref name="known"/> keeps each
    /// mesh's own hull, which any upright placement turns and moves. A harbour stands thousands of pieces off a few meshes.</summary>
    internal static Vector2[] Whole(GameZMesh mesh, Transform3D xf, Dictionary<GameZMesh, Vector2[]> known)
    {
        Vector2[] Placed(Transform3D at) => Outline(mesh.Polygons.SelectMany(p => p.VertexIndices).Distinct().Where(v => v >= 0 && v < mesh.Vertices.Count)
            .Select(v => at * mesh.Vertices[v]).Select(p => new Vector2(p.X, p.Z)).ToList());
        if (!new Vector2(xf.Basis.Y.X, xf.Basis.Y.Z).IsZeroApprox())
            return Placed(xf);
        if (!known.TryGetValue(mesh, out var own))
            known[mesh] = own = Placed(Transform3D.Identity);
        return Array.ConvertAll(own, v => xf * new Vector3(v.X, 0f, v.Y) is var p ? new Vector2(p.X, p.Z) : default);
    }

    /// <summary>A convex outline grown by <paramref name="clearance"/> metres, each corner a polygon circumscribing the
    /// round ring. No clearance leaves it as it is.</summary>
    internal static Vector2[] Grow(Vector2[] outline, float clearance)
    {
        float r = clearance / MathF.Cos(MathF.PI / GrowSides);
        return r <= 0f || outline.Length == 0 ? outline : Hull(outline.SelectMany(v => Enumerable.Range(0, GrowSides)
            .Select(s => v + (Vector2.Right.Rotated(MathF.Tau * s / GrowSides) * r))));
    }

    // The hulls of the pieces Groups found, placed by xf.
    private static IEnumerable<Vector2[]> Pieces(GameZMesh mesh, Transform3D xf, int[][] groups) =>
        groups.Select(g => g.Select(v => xf * mesh.Vertices[v]).Select(p => new Vector2(p.X, p.Z)).ToList())
            .Select(Outline);

    // A piece's hull. A line in XZ, a pole, is widened to one.
    private static Vector2[] Outline(List<Vector2> points) => Hull(points) is { Length: > 0 } hull ? hull : Hull(points.SelectMany(Thick));

    // A mesh's drawn vertices grouped into connected pieces, in Pieces' order. A shared mesh is grouped once per walk.
    private static int[][] Groups(GameZMesh mesh)
    {
        int n = mesh.Vertices.Count;
        var root = Enumerable.Range(0, n).ToArray();
        int Find(int v)
        {
            while (root[v] != v)
                v = root[v] = root[root[v]];
            return v;
        }
        var drawn = new bool[n];
        foreach (var poly in mesh.Polygons)
        {
            var corners = poly.VertexIndices.Where(v => v >= 0 && v < n).ToList();
            foreach (int v in corners)
                drawn[v] = true;
            foreach (int v in corners.Skip(1))
                root[Find(v)] = Find(corners[0]);
        }
        // A vertex no polygon draws is a helper point, never a piece; a drawn piece flat in XZ is a pole.
        return Enumerable.Range(0, n).Where(v => drawn[v]).GroupBy(Find).Select(g => g.ToArray()).ToArray();
    }

    // A corner widened by 0.25 m each way, so a pole, a line in XZ, still keeps a hull.
    private static IEnumerable<Vector2> Thick(Vector2 p)
    {
        yield return p + new Vector2(-0.25f, -0.25f);
        yield return p + new Vector2(0.25f, -0.25f);
        yield return p + new Vector2(0.25f, 0.25f);
        yield return p + new Vector2(-0.25f, 0.25f);
    }

    // Inside every edge pulled in by a negative margin, or within a positive margin of an edge. A corner then clears
    // a round ring, not a mitred one.
    private static bool Covers(Vector2[] o, Vector2 p, float margin)
    {
        bool inside = true;
        float nearest = float.MaxValue;
        for (int i = 0; i < o.Length; i++)
        {
            var edge = o[(i + 1) % o.Length] - o[i];
            inside &= edge.Cross(p - o[i]) >= -Math.Min(margin, 0f) * edge.Length();
            float t = Math.Clamp((p - o[i]).Dot(edge) / edge.LengthSquared(), 0f, 1f);
            nearest = Math.Min(nearest, p.DistanceSquaredTo(o[i] + (edge * t)));
        }
        return inside || (margin > 0f && nearest <= margin * margin);
    }

    private static int Cell(float v) => (int)MathF.Floor(v / CellM);

    // A benign race under parallel readers: each computes the same hull.
    private Vector2[] Grown(int k) => _grown[k] ??= Grow(_outlines[k], Clearance);

    private IReadOnlyList<Vector3> Fan(IEnumerable<int> outlines) => outlines.Select(Grown).SelectMany(o => Enumerable.Range(1, o.Length - 2)
        .SelectMany(i => new[] { o[0], o[i], o[i + 1] })).Select(p => new Vector3(p.X, 0f, p.Y)).ToList();
}
