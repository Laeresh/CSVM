using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CSVM.Mech3.Paint;

/// <summary>
/// Divides a plane at rest into what a player calls a part: the body, one wing, one fin, one engine pod. Faces that share an edge
/// are one part unless they meet in a hollow corner, as a wing and a body do. The left wing's nodes never join the
/// right wing's. A control surface goes with what it is hinged to, and a panel with what it lies on.
/// Rules and the parts per plane: docs/formats/paint.md, "Parts".
/// </summary>
internal static class PaintParts
{
    // Corners this near are one corner, in metres.
    private const float Weld = 0.01f;

    // From this turn on a hollow corner parts two faces. Below it a wing bends or a body narrows to its tail. Where a
    // body's skin meets a wing's, the corner may be nearly flat.
    private const float Hollow = 30f;
    private const float Faired = 1f;

    // How near in metres a hinge, a panel or a cowl lies to what it belongs to.
    private const float Touching = 0.15f;

    // A piece smaller than this is no part of its own, in square metres.
    private const float Least = 0.3f;

    // Up to this area a gun is a fitting of what it stands on.
    private const float Gun = 2f;

    // The share of its length along which a control surface hangs on something. A canard that turns whole has less.
    private const float Hinge = 0.5f;

    // How far a piece of the body may stand out past the rest, as a share of its width, and how flat a fin is.
    private const float Beside = 0.15f;
    private const float Upright = 0.9f;

    // A part with less skin than this, its cut-out textures left out, hides with what it stands on, in square metres.
    private const float Skin = 1.3f;

    private static readonly string[] Hung = { "ailer", "elev", "rudder" };

    /// <summary>The part of every face of each texture, in the order <see cref="SkinSurfaces.Faces"/> has.</summary>
    /// <param name="faces">Every face with its part, a two-sided one once.</param>
    public static Dictionary<string, int[]> Of(IEnumerable<(string Texture, SkinSurfaces Surfaces)> surfaces, out List<(PaintTriangle Face, int Part)> faces)
    {
        var (all, skins) = (new List<PaintTriangle>(), new List<string>());
        var places = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var (texture, divided) in surfaces.OrderBy(s => s.Texture, StringComparer.OrdinalIgnoreCase))
        {
            var place = new List<int>();
            bool back = false;
            foreach (var (face, _) in divided.Faces)
            {
                // The back of a two-sided face follows its front.
                if (!back)
                {
                    all.Add(face);
                    skins.Add(texture);
                }

                place.Add(all.Count - 1);
                back = !back && face.TwoSided;
            }

            places[texture] = place.ToArray();
        }

        int[] parts = Of(all, skins);
        faces = all.Select((f, i) => (f, parts[i])).ToList();
        return places.ToDictionary(p => p.Key, p => Array.ConvertAll(p.Value, at => parts[at]), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The part each part is hidden with, by its number: itself, or for a propeller's blade, a spinner or a crew
    /// what that stands on.</summary>
    /// <param name="faces">What <see cref="Of(IEnumerable{ValueTuple{string, SkinSurfaces}}, out List{ValueTuple{PaintTriangle, int}})"/> found.</param>
    /// <param name="drawn">The plane's faces as it is drawn.</param>
    public static int[] Hosts(IReadOnlyList<(PaintTriangle Face, int Part)> faces, IReadOnlyList<PaintFace> drawn)
    {
        var groups = faces.GroupBy(f => f.Part).ToDictionary(g => g.Key, g => g.Select(f => f.Face).ToArray());
        if (groups.Count == 0)
            return Array.Empty<int>();
        var skin = new float[groups.Keys.Max() + 1];
        foreach (var face in drawn.Where(f => f is { Part: >= 0, Own: not null, Holes: null }))
            skin[face.Part] += System.Numerics.Vector3.Cross(face.AB, face.AC).Length() / 2f;
        float least = MathF.Min(Skin, skin.Max());
        var hosts = Enumerable.Range(0, skin.Length).Select(p => skin[p] >= least ? p : -1).ToArray();

        // The nearest first, so a blade finds its spinner's engine and not the wing its tip is beside.
        var ways = (from small in groups.Keys
                    where hosts[small] < 0
                    let corners = groups[small].SelectMany(f => new[] { f.A, f.B, f.C }).Distinct().ToArray()
                    from to in groups.Keys
                    where to != small
                    select (Small: small, To: to, Far: groups[to].Min(f => corners.Min(c => SkinSurfaces.Apart(f, c))))).OrderBy(w => w.Far).ToList();
        while (ways.FindIndex(w => hosts[w.Small] < 0 && hosts[w.To] >= 0) is >= 0 and var next)
            hosts[ways[next].Small] = hosts[ways[next].To];
        return hosts;
    }

    // The part of each triangle, as a number that is the same for all of one part.
    private static int[] Of(IReadOnlyList<PaintTriangle> faces, IReadOnlyList<string> skins)
    {
        var pieces = Pieces(faces, skins);
        var hosts = new List<Piece>();
        foreach (var piece in pieces.Where(p => !p.Panel && !p.Control && !p.Small))
        {
            // The larger ones are there already. A piece of the body lies end to end with it and no wider.
            var host = hosts.Find(h => piece.Side == 0 && h.Side == 0 && !piece.Standing && piece.Within(h) && piece.Corners.Min(h.Apart) < Touching);
            if (host == null)
                hosts.Add(piece);
            else
                host.Take(piece);
        }

        foreach (var piece in pieces.Where(p => p.Panel || p.Control || p.Small))
        {
            if (hosts.Count == 0 || (piece.Control && !piece.Small && !piece.Hangs(hosts)))
                hosts.Add(piece);
            else
                hosts.MinBy(h => piece.Corners.Average(h.Apart))!.Faces.AddRange(piece.Faces);
        }

        // A panel lies on its part with every corner, once the control surfaces are there.
        for (int p = hosts.Count - 1; p > 0; p--)
        {
            var on = hosts.Find(h => h != hosts[p] && h.Area > hosts[p].Area && hosts[p].Corners.All(c => h.Apart(c) < Touching));
            if (on == null)
                continue;
            on.Faces.AddRange(hosts[p].Faces);
            hosts.RemoveAt(p);
        }

        var parts = new int[faces.Count];
        for (int p = 0; p < hosts.Count; p++)
        {
            foreach (int f in hosts[p].Faces)
                parts[f] = p;
        }

        return parts;
    }

    private static List<Piece> Pieces(IReadOnlyList<PaintTriangle> faces, IReadOnlyList<string> skins)
    {
        var corners = new List<Vector3>();
        int Corner(Vector3 p)
        {
            int at = corners.FindIndex(c => c.DistanceSquaredTo(p) < Weld * Weld);
            if (at < 0)
            {
                at = corners.Count;
                corners.Add(p);
            }

            return at;
        }

        var edges = new Dictionary<(int, int), List<int>>();
        for (int f = 0; f < faces.Count; f++)
        {
            int a = Corner(faces[f].A), b = Corner(faces[f].B), c = Corner(faces[f].C);
            foreach (var (from, to) in new[] { (a, b), (b, c), (c, a) })
            {
                if (from == to)
                    continue;
                var key = (Math.Min(from, to), Math.Max(from, to));
                if (!edges.TryGetValue(key, out var list))
                    edges[key] = list = new();
                list.Add(f);
            }
        }

        var first = Enumerable.Range(0, faces.Count).ToArray();
        int First(int f)
        {
            while (first[f] != f)
                f = first[f];
            return f;
        }

        var nodes = faces.Select(f => NodeOf(f.Path)).ToArray();
        var wings = skins.Select(s => s.Contains("wing", StringComparison.OrdinalIgnoreCase)).ToArray();
        foreach (var ((from, _), list) in edges)
        {
            foreach (int f in list)
            {
                foreach (int g in list)
                {
                    if (nodes[f] == nodes[g] && !Parted(faces[f], faces[g], corners[from], nodes[f].Side == 0 && wings[f] != wings[g] ? Faired : Hollow))
                        first[Math.Max(First(f), First(g))] = Math.Min(First(f), First(g));
                }
            }
        }

        return Enumerable.Range(0, faces.Count).GroupBy(First).Select(g => new Piece(faces, g.ToList(), nodes[g.Key], g.Any(f => skins[f].Contains("gun", StringComparison.OrdinalIgnoreCase))))
            .OrderByDescending(p => p.Area).ThenBy(p => p.Faces[0]).ToList();
    }

    private static (int Side, string Moving) NodeOf(string path)
    {
        string low = path.ToLowerInvariant();
        bool panel = low.Contains("/pdp", StringComparison.Ordinal);
        return (low.Contains("leftwing", StringComparison.Ordinal) ? -1 : low.Contains("rightwing", StringComparison.Ordinal) ? 1 : 0,
            panel || Array.Exists(Hung, h => low.Contains(h, StringComparison.Ordinal)) ? low : string.Empty);
    }

    // Whether two faces that share a point of an edge meet in a hollow corner. A sheet drawn from both sides has no inside.
    private static bool Parted(in PaintTriangle f, in PaintTriangle g, Vector3 at, float turn)
    {
        float least = MathF.Cos(Mathf.DegToRad(turn));
        Vector3 n = f.Normal.Normalized(), m = g.Normal.Normalized();
        if (f.TwoSided || g.TwoSided)
            return MathF.Abs(n.Dot(m)) < least;
        return n.Dot(m) < least && n.Dot(g.Centre - at) > 0f && m.Dot(f.Centre - at) > 0f;
    }

    private sealed class Piece
    {
        private readonly IReadOnlyList<PaintTriangle> _all;
        private Vector3 _low, _high;

        public Piece(IReadOnlyList<PaintTriangle> all, List<int> faces, (int Side, string Moving) node, bool gun)
        {
            (_all, Faces, Side) = (all, faces, node.Side);
            Panel = node.Moving.Contains("/pdp", StringComparison.Ordinal);
            Control = !Panel && node.Moving.Length > 0;
            Area = faces.Sum(f => all[f].Normal.Length() / 2f);
            Small = Area < Least || (gun && Area < Gun);
            Standing = faces.Sum(f => MathF.Abs(all[f].Normal.X) / 2f) > Area * Upright;
            Corners = faces.SelectMany(f => new[] { all[f].A, all[f].B, all[f].C }).Distinct().ToArray();
            (_low, _high) = (Corners.Aggregate((a, b) => a.Min(b)), Corners.Aggregate((a, b) => a.Max(b)));
        }

        public List<int> Faces { get; }

        public Vector3[] Corners { get; }

        public float Area { get; }

        public int Side { get; }

        public bool Panel { get; }

        public bool Control { get; }

        // Too small to be a part of its own.
        public bool Small { get; }

        // An upright plate along the plane.
        public bool Standing { get; }

        public float Apart(Vector3 p) => Faces.Min(f => SkinSurfaces.Apart(_all[f], p));

        public bool Within(Piece other)
        {
            float more = (other._high.X - other._low.X) * Beside;
            return _low.X >= other._low.X - more && _high.X <= other._high.X + more;
        }

        public bool Hangs(List<Piece> on)
        {
            var near = Corners.Where(c => on.Exists(p => p.Apart(c) < Touching)).ToList();
            var size = _high - _low;
            int along = (int)size.MaxAxisIndex();
            return near.Count > 1 && near.Max(c => c[along]) - near.Min(c => c[along]) > size[along] * Hinge;
        }

        public void Take(Piece other)
        {
            Faces.AddRange(other.Faces);
            (_low, _high) = (_low.Min(other._low), _high.Max(other._high));
        }
    }
}
