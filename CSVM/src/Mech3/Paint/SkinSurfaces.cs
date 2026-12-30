using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Paint;

/// <summary>
/// One texture's triangles divided into named surfaces. Triangles join where they share an edge in space
/// and in the texture. Those patches are named by side, part and facing, and merge while a surface still
/// shows each texel once. A two-sided triangle counts twice, once for each face. The rules and the names
/// are in docs/formats/paint.md, "Surfaces"; <see cref="PlaneSurfaces"/> holds a stock plane's.
/// </summary>
public sealed class SkinSurfaces
{
    // Two triangles show one texel at one place when they lie this near and face alike: the models lay
    // some panels double. In metres.
    private const float SamePlace = 0.05f;

    // Corners this near are one corner, in metres.
    private const float Weld = 0.01f;

    // The same, in texture units.
    private const float Seam = 1f / 512;

    // How much steeper a side has to be than a top or bottom, so an even slope does not turn on rounding.
    private const float Lean = 0.98f;

    // A piece smaller than this is trim. Trim that fits nowhere shares its texels. In square metres.
    private const float Trim = 0.5f;

    // A piece this near the middle belongs to the side it faces, in metres.
    private const float Middle = 0.06f;

    // Texture areas that only touch overlap by rounding. Half a texel of a 256x256 skin, in texture
    // units squared.
    private const float Touching = 0.5f / (256 * 256);

    // Further than any face of a plane is from another, so a texture match comes before a place.
    private const float Elsewhere = 100f;

    // More faces than any stock plane's texture has.
    private const int Many = 1000;

    private const string Panel = "panel";

    // Between a tiled surface's name and the number of its piece. No other name has it.
    private const char PieceMark = '_';

    // What the original models call a node, to the word a name uses. The first that fits counts. With slashes it is the
    // whole name.
    private static readonly (string Node, string Part)[] Parts =
    {
        ("ailer", "aileron"), ("elev", "elevator"), ("rudder", "rudder"), ("nosecone", "spinner"), ("turret", "turret"),
        ("/wing_small/", "tail"), ("wing", "wing"), ("tail", "tail"), ("nose", "nose"), ("/polys/", "nose"), ("/cpolys/", "nose"), ("/fuselage/", "nose"), ("pdp", Panel),
    };

    private readonly PaintTriangle[] _faces;
    private readonly string[] _names;
    private Dictionary<PaintTriangle, int>? _own;

    private SkinSurfaces(PaintTriangle[] faces, string[] names)
    {
        (_faces, _names) = (faces, names);
        Names = names.Distinct().Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>Gets the surface names, in ordinal order.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>Gets every face with its surface's name. A two-sided triangle appears once per face.</summary>
    public IEnumerable<(PaintTriangle Face, string Surface)> Faces => _faces.Zip(_names);

    /// <summary>Divides the triangles of one texture, given in an order the data fixes.</summary>
    public static SkinSurfaces Divide(IReadOnlyList<PaintTriangle> triangles)
    {
        var faces = new List<PaintTriangle>();
        foreach (var triangle in triangles)
        {
            faces.Add(triangle);
            if (triangle.TwoSided)
                faces.Add(triangle.Reversed);
        }

        var all = faces.ToArray();
        var partOf = all.Select(f => PartOf(f.Path)).ToArray();
        for (int f = 0; f < all.Length; f++)
        {
            // A repaired panel is a piece of whatever it lies against.
            if (partOf[f] == Panel)
                partOf[f] = Neighbour(all, f, g => PartOf(all[g].Path) != Panel) is var g and >= 0 ? PartOf(all[g].Path) : "body";
        }

        var surfaces = Patches(all).Select(p => Surface.Of(all, partOf, p)).ToList();
        // Within one label first, then a control surface into what it hangs on, then across the facings
        // of a part and across its two sides. What is left over and small goes wherever it fits.
        surfaces = Fold(all, surfaces, (a, b) => a.Part == b.Part && a.Side == b.Side && a.Facing == b.Facing);
        surfaces = Fold(all, surfaces, (a, b) => a.Side == b.Side && a.Facing == b.Facing && (Hangs(a.Part, b.Part) || Hangs(b.Part, a.Part)));
        surfaces = Fold(all, surfaces, (a, b) => a.Part == b.Part && a.Side == b.Side);
        surfaces = Fold(all, surfaces, (a, b) => a.Part == b.Part && a.Facing == b.Facing);
        surfaces = Fold(all, surfaces, (a, b) => a.Side == b.Side && (a.Area < Trim || b.Area < Trim));
        surfaces = Fold(all, surfaces, (a, b) => a.Area < Trim || b.Area < Trim);
        surfaces = Fold(all, surfaces, (a, b) => a.Side == b.Side && (a.IsTrim || a.Area < Trim) && b.Area < Trim, repeat: true);
        surfaces = Fold(all, surfaces, (a, b) => a.Part == b.Part && a.Side == b.Side && a.Facing == b.Facing && (a.Tiles || b.Tiles), repeat: true);
        var names = new string[all.Length];
        var used = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var surface in surfaces)
        {
            string name = surface.Name(surfaces.Exists(s => s != surface && s.Side == surface.Side && s.Part == surface.Part));
            int n = used[name] = used.GetValueOrDefault(name) + 1;
            name = n == 1 ? name : $"{name}-{n}";
            var pieces = surface.Tiles ? Loose(all, surface.Faces) : new List<List<int>> { surface.Faces };
            for (int p = 0; p < pieces.Count; p++)
            {
                foreach (int f in pieces[p])
                    names[f] = pieces.Count == 1 ? name : $"{name}{PieceMark}{p + 1}";
            }
        }

        // A face whose texture is one line repeats no texel, so it goes with the face it carries on from.
        // ⚠ The names of the stock planes come from asking every face, so only a larger model asks the near ones alone.
        var near = new Places();
        for (int f = 0; f < all.Length && all.Length > Many; f++)
        {
            foreach (var (at, _) in Corners(all[f]))
                near.Add(at, f);
        }

        for (int f = 0; f < all.Length; f++)
        {
            if (!IsLine(all[f]))
                continue;
            int by = -1;
            if (all.Length > Many)
                by = Corners(all[f]).SelectMany(c => near.Near(c.At)).Where(g => g != f && names[g] != null).DefaultIfEmpty(-1).Min();
            if (by < 0)
                by = Neighbour(all, f, g => !IsLine(all[g]));
            names[f] = by >= 0 ? names[by] : "body";
        }

        return new SkinSurfaces(all, names);
    }

    /// <summary>The surface a piece of a tiled one belongs to, or null for any other name. ⚠ Paint jobs can hold a copy under
    /// that name, and every piece without its own wears it (<see cref="PaintJobSkin.CopyOf"/>).</summary>
    public static string? WholeOf(string surface) =>
        surface.LastIndexOf(PieceMark) is var at and > 0 && int.TryParse(surface.AsSpan(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out _) ? surface[..at] : null;

    /// <summary>The surfaces a drawn triangle of this texture shows, on its front and on its back. It may be
    /// any mesh drawn in the plane's place: a wreck piece, a torn panel, a model pack's.</summary>
    /// <param name="placed">Whether it stands in the model's rest frame. The cockpit's copy of the body is
    /// drawn in other units, so there the texture, the side and the facing decide.</param>
    public (string Front, string Back) Match(in PaintTriangle drawn, bool placed)
    {
        var (front, back) = On(drawn, placed);
        return (_names[front], _names[back]);
    }

    /// <summary>How far <paramref name="p"/> is from the triangle, near enough to rank triangles by.</summary>
    internal static float Apart(in PaintTriangle t, Vector3 p)
    {
        Vector3 n = t.Normal, ab = t.B - t.A, ac = t.C - t.A, ap = p - t.A;
        float b = Math.Clamp(ap.Cross(ac).Dot(n) / n.LengthSquared(), 0f, 1f), c = Math.Clamp(ab.Cross(ap).Dot(n) / n.LengthSquared(), 0f, 1f - b);
        return p.DistanceTo(t.A + (ab * b) + (ac * c));
    }

    /// <summary>How near to <paramref name="to"/> the triangle shows the texture position <paramref name="uv"/>, or null where it
    /// does not show it. A triangle past the unit square shows a position more than once.</summary>
    internal static float? Shown(in PaintTriangle t, Vector2 uv, Vector3 to)
    {
        float? nearest = null;
        var (low, high) = Box(t);
        for (int x = (int)MathF.Ceiling(low.X - Seam - uv.X); x <= high.X + Seam - uv.X; x++)
        {
            for (int y = (int)MathF.Ceiling(low.Y - Seam - uv.Y); y <= high.Y + Seam - uv.Y; y++)
            {
                var (b, c) = Weights(t, uv + new Vector2(x, y));
                if (b < -Seam || c < -Seam || b + c > 1f + Seam)
                    continue;
                nearest = MathF.Min(nearest ?? float.PositiveInfinity, to.DistanceTo(t.A + ((t.B - t.A) * b) + ((t.C - t.A) * c)));
            }
        }

        return nearest;
    }

    /// <summary>What <see cref="Match"/> finds, as places in <see cref="Faces"/>.</summary>
    internal (int Front, int Back) On(in PaintTriangle drawn, bool placed)
    {
        // Asking every face for every triangle takes half a minute on a model of twenty thousand.
        if (placed && _faces.Length > Many && Own().TryGetValue(drawn with { Path = string.Empty, TwoSided = false }, out int own))
            return (own, _faces[own].TwoSided ? own + 1 : own);
        int front = Like(drawn, placed);
        return (front, _faces[front].TwoSided ? Like(drawn.Reversed, placed) : front);
    }

    internal string NameAt(int face) => _names[face];

    // Whether a part is hinged to another, so a player sees them as one piece.
    private static bool Hangs(string part, string on) => (part, on) is ("aileron", "wing") or ("elevator", "tail") or ("elevator", "nose")
        or ("rudder", "fin") or ("rudder", "pod") or ("rudder", "tail");

    // Joins each surface to the first kept one it is alike with and clashes with nowhere. With
    // `repeat` a clash is no bar.
    private static List<Surface> Fold(PaintTriangle[] faces, List<Surface> surfaces, Func<Surface, Surface, bool> alike, bool repeat = false)
    {
        var kept = new List<Surface>();
        foreach (var surface in surfaces)
        {
            if (kept.Find(k => alike(k, surface) && (repeat || !surface.Faces.Exists(b => k.Texels.Clashes(b)))) is { } host)
                host.Take(surface, repeat);
            else
                kept.Add(surface);
        }

        return kept;
    }

    // The parts of a surface that hang together by shared edges, in the faces' own order.
    private static List<List<int>> Loose(PaintTriangle[] faces, List<int> of)
    {
        bool Joined(int f, int g) => Corners(faces[f]).Count(p => Corners(faces[g]).Any(q => p.At.DistanceTo(q.At) < Weld)) >= 2;
        var left = new SortedSet<int>(of);
        var near = new Places();
        foreach (int f in left)
        {
            foreach (var (at, _) in Corners(faces[f]))
                near.Add(at, f);
        }

        var pieces = new List<List<int>>();
        while (left.Count > 0)
        {
            var piece = new List<int> { left.Min };
            left.Remove(left.Min);
            for (int i = 0; i < piece.Count; i++)
            {
                var next = Corners(faces[piece[i]]).SelectMany(c => near.Near(c.At)).Distinct().Where(g => left.Contains(g) && Joined(piece[i], g)).Order().ToList();
                piece.AddRange(next);
                left.ExceptWith(next);
            }

            pieces.Add(piece);
        }

        return pieces;
    }

    // Faces joined across edges they share in space and, unfolded, in the texture, as long as no texel repeats.
    private static List<List<int>> Patches(PaintTriangle[] faces)
    {
        var corners = new List<Vector3>();
        var places = new Places();
        int Corner(Vector3 p)
        {
            int at = places.Near(p).Where(c => corners[c].DistanceSquaredTo(p) < Weld * Weld).DefaultIfEmpty(-1).Min();
            if (at < 0)
            {
                at = corners.Count;
                corners.Add(p);
                places.Add(p, at);
            }

            return at;
        }

        var edges = new Dictionary<(int, int), List<(int Face, Vector2 From, Vector2 To)>>();
        for (int f = 0; f < faces.Length; f++)
        {
            if (IsLine(faces[f]))
                continue;
            var t = faces[f];
            int a = Corner(t.A), b = Corner(t.B), c = Corner(t.C);
            foreach (var (from, to, u, v) in new[] { (a, b, t.Ua, t.Ub), (b, c, t.Ub, t.Uc), (c, a, t.Uc, t.Ua) })
            {
                if (!edges.TryGetValue((from, to), out var list))
                    edges[(from, to)] = list = new();
                list.Add((f, u, v));
            }
        }

        var next = new List<int>[faces.Length];
        for (int f = 0; f < faces.Length; f++)
            next[f] = new();
        foreach (var ((from, to), list) in edges)
        {
            if (!edges.TryGetValue((to, from), out var others))
                continue;
            foreach (var (f, u, v) in list)
            {
                foreach (var (g, w, x) in others)
                {
                    if (u.DistanceSquaredTo(x) < Seam * Seam && v.DistanceSquaredTo(w) < Seam * Seam && Unfolds(faces[f], faces[g]))
                        next[f].Add(g);
                }
            }
        }

        var patches = new List<List<int>>();
        var taken = new bool[faces.Length];
        for (int f = 0; f < faces.Length; f++)
        {
            if (taken[f] || IsLine(faces[f]))
                continue;
            taken[f] = true;
            var patch = new List<int> { f };
            var texels = new Texels(faces);
            texels.Add(f);
            for (int i = 0; i < patch.Count; i++)
            {
                foreach (int g in next[patch[i]].Order())
                {
                    if (taken[g] || texels.Clashes(g))
                        continue;
                    taken[g] = true;
                    patch.Add(g);
                    texels.Add(g);
                }
            }

            patches.Add(patch);
        }

        return patches;
    }

    // Whether two faces turn the same way in the texture, so it runs on from one to the other.
    private static bool Unfolds(in PaintTriangle a, in PaintTriangle b) => (Spread(a) > 0f) == (Spread(b) > 0f);

    private static bool IsLine(in PaintTriangle t) => MathF.Abs(Spread(t)) < Touching;

    private static float Spread(in PaintTriangle t) => (t.Ub - t.Ua).Cross(t.Uc - t.Ua);

    // Whether two faces put one texel at two places. A texture repeats past its unit square.
    private static bool Clash(in PaintTriangle a, in PaintTriangle b)
    {
        var (aLow, aHigh) = Box(a);
        var (bLow, bHigh) = Box(b);
        for (int x = (int)MathF.Ceiling(aLow.X - bHigh.X); x <= aHigh.X - bLow.X; x++)
        {
            for (int y = (int)MathF.Ceiling(aLow.Y - bHigh.Y); y <= aHigh.Y - bLow.Y; y++)
            {
                var shift = new Vector2(x, y);
                var common = Clip(a, b, shift);
                if (common.Count < 3)
                    continue;
                float area = 0f;
                var middle = Vector2.Zero;
                for (int i = 0; i < common.Count; i++)
                {
                    middle += common[i] / common.Count;
                    if (i > 1)
                        area += MathF.Abs((common[i - 1] - common[0]).Cross(common[i] - common[0])) / 2f;
                }

                if (area > Touching && !(At(a, middle).DistanceTo(At(b, middle - shift)) < SamePlace && a.Normal.Dot(b.Normal) > 0f))
                    return true;
            }
        }

        return false;
    }

    private static (Vector2 Low, Vector2 High) Box(in PaintTriangle t) =>
        (t.Ua.Min(t.Ub).Min(t.Uc), t.Ua.Max(t.Ub).Max(t.Uc));

    private static (float B, float C) Weights(in PaintTriangle t, Vector2 uv) =>
        ((uv - t.Ua).Cross(t.Uc - t.Ua) / Spread(t), (t.Ub - t.Ua).Cross(uv - t.Ua) / Spread(t));

    // Where on the triangle its texture position `uv` lies.
    private static Vector3 At(in PaintTriangle t, Vector2 uv)
    {
        var (b, c) = Weights(t, uv);
        return t.A + ((t.B - t.A) * b) + ((t.C - t.A) * c);
    }

    // The common part of two triangles in the texture, `b` moved by `shift`.
    private static List<Vector2> Clip(in PaintTriangle a, in PaintTriangle b, Vector2 shift)
    {
        var common = new List<Vector2> { a.Ua, a.Ub, a.Uc };
        float turn = Spread(b) < 0f ? -1f : 1f;
        foreach (var (from, to) in new[] { (b.Ua, b.Ub), (b.Ub, b.Uc), (b.Uc, b.Ua) })
        {
            var before = common;
            common = new List<Vector2>();
            float Inside(Vector2 p) => turn * (to - from).Cross(p - from - shift);
            for (int i = 0; i < before.Count; i++)
            {
                Vector2 p = before[i], q = before[(i + 1) % before.Count];
                float dp = Inside(p), dq = Inside(q);
                if (dp >= 0f)
                    common.Add(p);
                if ((dp >= 0f) != (dq >= 0f))
                    common.Add(p + ((q - p) * (dp / (dp - dq))));
            }
        }

        return common;
    }

    // The first face of `wanted` as near to face `f` as any, preferring one that goes on from it in the
    // texture, or -1. The margins keep the answer clear of rounding.
    private static int Neighbour(PaintTriangle[] faces, int f, Func<int, bool> wanted)
    {
        int found = -1;
        float nearest = float.PositiveInfinity;
        for (int g = 0; g < faces.Length; g++)
        {
            if (g == f || !wanted(g))
                continue;
            float apart = float.PositiveInfinity;
            foreach (var (p, u) in Corners(faces[f]))
            {
                foreach (var (q, v) in Corners(faces[g]))
                    apart = MathF.Min(apart, p.DistanceTo(q) + (u.DistanceTo(v) < Seam ? 0f : 2f * Weld));
            }

            if (apart < nearest - Weld)
                (nearest, found) = (apart, g);
        }

        return found;
    }

    private static (Vector3 At, Vector2 Uv)[] Corners(in PaintTriangle t) => new[] { (t.A, t.Ua), (t.B, t.Ub), (t.C, t.Uc) };

    private static string PartOf(string path)
    {
        foreach (string node in path.ToLowerInvariant().Split('/').Reverse())
        {
            foreach (var (word, part) in Parts)
            {
                if ($"/{node}/".Contains(word))
                    return part;
            }
        }

        return "body";
    }

    // The front of every triangle this was divided from, by the triangle itself.
    private Dictionary<PaintTriangle, int> Own()
    {
        lock (_names)
        {
            if (_own == null)
            {
                _own = new Dictionary<PaintTriangle, int>();
                for (int f = 0; f < _faces.Length; f += _faces[f].TwoSided ? 2 : 1)
                    _own.TryAdd(_faces[f] with { Path = string.Empty, TwoSided = false }, f);
            }

            return _own;
        }
    }

    // The face that shows the same part of the texture as near by as any and looks the same way.
    private int Like(in PaintTriangle drawn, bool placed)
    {
        var uv = (drawn.Ua + drawn.Ub + drawn.Uc) / 3f;
        Vector3 centre = drawn.Centre, normal = drawn.Normal.Normalized();
        bool line = IsLine(drawn);
        int like = 0;
        float least = float.PositiveInfinity;
        for (int f = 0; f < _faces.Length; f++)
        {
            var face = _faces[f];
            float? shown = IsLine(face) ? null : Shown(face, uv, centre);
            // A model pack can lay its texture out anew, so a near face that shows another part counts too.
            float off = placed ? MathF.Min(shown ?? Elsewhere, Apart(face, centre) + (IsLine(face) && line ? 0f : 1f))
                : (shown == null ? Elsewhere : 0f) + (centre.X * face.Centre.X < 0f ? 1f : 0f);
            off += 1f - normal.Dot(face.Normal.Normalized());
            if (off < least)
                (least, like) = (off, f);
        }

        return like;
    }

    // Numbers by the place they are at, to find those near a point without asking them all.
    private sealed class Places
    {
        private readonly Dictionary<(int X, int Y, int Z), List<int>> _cells = new();

        public void Add(Vector3 at, int what)
        {
            var cell = Cell(at);
            if (!_cells.TryGetValue(cell, out var list))
                _cells[cell] = list = new List<int>();
            list.Add(what);
        }

        /// <summary>All within <see cref="Weld"/> of a point, and some a little further.</summary>
        public IEnumerable<int> Near(Vector3 at)
        {
            var (x, y, z) = Cell(at);
            for (int i = 0; i < 27; i++)
            {
                if (_cells.TryGetValue((x + (i % 3) - 1, y + (i / 3 % 3) - 1, z + (i / 9) - 1), out var list))
                {
                    foreach (int what in list)
                        yield return what;
                }
            }
        }

        // A little over Weld, so rounding puts no near corner two cells off.
        private static (int X, int Y, int Z) Cell(Vector3 at)
        {
            var cell = at / (Weld * 1.01f);
            return (Mathf.FloorToInt(cell.X), Mathf.FloorToInt(cell.Y), Mathf.FloorToInt(cell.Z));
        }
    }

    // Some faces by the part of the texture they show, to find a clash without asking them all.
    private sealed class Texels(PaintTriangle[] faces)
    {
        private const int Side = 32;

        private readonly Dictionary<int, List<int>> _cells = new();

        public void Add(int face)
        {
            foreach (int cell in Cells(faces[face]))
            {
                if (!_cells.TryGetValue(cell, out var list))
                    _cells[cell] = list = new List<int>();
                list.Add(face);
            }
        }

        /// <summary>Whether a face shows a texel one of these shows elsewhere.</summary>
        public bool Clashes(int face)
        {
            var asked = new HashSet<int>();
            foreach (int cell in Cells(faces[face]))
            {
                if (_cells.TryGetValue(cell, out var list) && list.Exists(f => asked.Add(f) && Clash(faces[f], faces[face])))
                    return true;
            }

            return false;
        }

        // The cells of the unit square its texture box covers, each once.
        private static IEnumerable<int> Cells(PaintTriangle t)
        {
            var (low, high) = Box(t);
            int x = Mathf.FloorToInt(low.X * Side), y = Mathf.FloorToInt(low.Y * Side);
            int across = Math.Min(Mathf.FloorToInt(high.X * Side) - x, Side - 1), down = Math.Min(Mathf.FloorToInt(high.Y * Side) - y, Side - 1);
            for (int i = 0; i <= across; i++)
            {
                for (int j = 0; j <= down; j++)
                    yield return (Mathf.PosMod(x + i, Side) * Side) + Mathf.PosMod(y + j, Side);
            }
        }
    }

    // A growing surface: its faces, and how much of it lies on each side, part and facing.
    private sealed class Surface
    {
        private readonly Dictionary<string, float> _parts = new(StringComparer.Ordinal);
        private readonly Dictionary<string, float> _facings = new(StringComparer.Ordinal);
        private float _left, _right;

        public List<int> Faces { get; } = new();

        public required Texels Texels { get; init; }

        public float Area { get; private set; }

        // Whether one of its triangles alone spans a texel twice, which no division can part.
        public bool Tiles { get; private set; }

        public bool Repeats { get; private set; }

        public string Side => _left > _right * 4f ? "left" : _right > _left * 4f ? "right" : string.Empty;

        public string Part => _parts.GetValueOrDefault("nose") > Area / 5f && _parts.GetValueOrDefault("tail") > Area / 5f ? "body" : Most(_parts);

        // A repeating surface that no tile explains is the odds and ends of one side.
        public bool IsTrim => Repeats && !Tiles;

        public string Facing => Most(_facings);

        public static Surface Of(PaintTriangle[] faces, string[] parts, List<int> patch)
        {
            var surface = new Surface { Texels = new Texels(faces) };
            var normal = Vector3.Zero;
            foreach (int f in patch)
            {
                surface.Texels.Add(f);
                var n = faces[f].Normal / 2f;
                float area = n.Length(), x = faces[f].Centre.X;
                // A plate on the centre line belongs to the side it faces.
                if (MathF.Abs(x) < Middle)
                    x = n.X / area;
                surface._left += x < -Middle ? area : 0f;
                surface._right += x > Middle ? area : 0f;
                surface.Area += area;
                normal += n;
                string part = parts[f];
                surface._parts[part] = surface._parts.GetValueOrDefault(part) + area;
            }

            surface.Tiles = surface.Repeats = patch.Exists(f => Clash(faces[f], faces[f]));
            surface.Faces.AddRange(patch);
            float ax = MathF.Abs(normal.X), ay = MathF.Abs(normal.Y), az = MathF.Abs(normal.Z);
            bool sideways = ax > ay && ax > az;
            surface._facings[ay >= ax * Lean && ay >= az * Lean ? (normal.Y > 0f ? "top" : "bottom")
                : !sideways ? (normal.Z < 0f ? "front" : "rear")
                : surface.Side.Length == 0 ? (normal.X < 0f ? "left" : "right")
                : (normal.X < 0f) == (surface.Side == "left") ? "outer" : "inner"] = surface.Area;
            // Several models hang fins and engine pods on their wing and tail nodes. A fin is flat.
            if (sideways && surface.Part is "wing" or "tail" && (surface.Part == "wing" || ax > surface.Area * 0.85f))
            {
                bool flat = ax > surface.Area * (surface.Part == "wing" ? 0.95f : 0.85f);
                surface._parts.Clear();
                surface._parts[flat ? "fin" : "pod"] = surface.Area;
            }

            return surface;
        }

        public string Name(bool facing) =>
            string.Join('-', (IsTrim ? new[] { Side, "trim" } : new[] { Side, Part, facing ? Facing : string.Empty }).Where(w => w.Length > 0));

        public void Take(Surface other, bool repeat)
        {
            Faces.AddRange(other.Faces);
            other.Faces.ForEach(Texels.Add);
            Area += other.Area;
            _left += other._left;
            _right += other._right;
            Tiles |= other.Tiles;
            Repeats |= repeat || other.Repeats;
            foreach (var (into, from) in new[] { (_parts, other._parts), (_facings, other._facings) })
            {
                foreach (var (word, area) in from)
                    into[word] = into.GetValueOrDefault(word) + area;
            }
        }

        private static string Most(Dictionary<string, float> areas) =>
            areas.OrderByDescending(a => a.Value).ThenBy(a => a.Key, StringComparer.Ordinal).First().Key;
    }
}
