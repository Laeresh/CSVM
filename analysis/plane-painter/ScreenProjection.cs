using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace CSVM.Testing;

/// <summary>Which texels of which skins lie under an outline drawn on the screen and are visible.
/// Every texel is taken from its UV to its point on the plane, projected into the view, tested
/// against the outline and then against the triangles drawn in front of it. Plain arithmetic over
/// Godot's value types, so it runs off the main thread and unit-tests.</summary>
internal sealed class ScreenProjection
{
    /// <summary>How far past a triangle's UV edge a texel still takes paint, in texels, so bilinear
    /// filtering and the first mips never read the unpainted texel beside a seam.</summary>
    public const float Bleed = 2f;

    // Screen tiles the occluders are sorted into, pixels a side.
    private const int Tile = 16;

    // Texels a side of the patches tested whole against the outline's box.
    private const int Block = 16;

    // Texel rows per parallel job. One job writes its rows alone, so no two threads share a texel.
    private const int Band = 64;

    private readonly Tri[] _tris;
    private readonly (int W, int H)[] _skins;
    private readonly byte[][] _owned;
    private readonly float _tolerance;

    /// <param name="tris">Every triangle the plane draws, paintable or not.</param>
    /// <param name="skins">Each skin's painted size in texels.</param>
    /// <param name="tolerance">Metres a surface may lie behind another and still count as visible:
    /// the gap between a decal or panel polygon and the skin under it.</param>
    public ScreenProjection(Tri[] tris, (int W, int H)[] skins, float tolerance = 0.02f)
    {
        _tris = tris;
        _skins = skins;
        _tolerance = tolerance;
        _owned = skins.Select(s => new byte[s.W * s.H]).ToArray();
        Parallel.For(0, skins.Length, s =>
        {
            var owned = _owned[s];
            foreach (var tri in tris)
            {
                if (tri.Skin == s)
                    Walk(tri, skins[s], 0f, (at, _, _, _) => owned[at] = 1);
            }
        });
    }

    private delegate void Texel(int at, float wb, float wc, bool inside);

    private delegate bool Patch(ReadOnlySpan<Vector2> weights);

    /// <summary>Coverage 0 to 255 per texel of each skin the outline can reach, null for the others.</summary>
    /// <param name="view">World to clip space.</param>
    /// <param name="eye">The camera's position; the view is a perspective one.</param>
    /// <param name="size">The view's size in pixels.</param>
    /// <param name="outline">The closed outline in pixels, y down.</param>
    public byte[]?[] Cover(Projection view, Vector3 eye, Vector2 size, Vector2[] outline)
    {
        Vector2 lo = outline.Aggregate((a, b) => a.Min(b)) - Vector2.One, hi = outline.Aggregate((a, b) => a.Max(b)) + Vector2.One;
        int cols = (int)((hi.X - lo.X) / Tile) + 1, rows = (int)((hi.Y - lo.Y) / Tile) + 1;
        var bins = new List<int>?[cols * rows];
        var drawn = new Seen[_tris.Length];
        var perSkin = new List<int>?[_skins.Length];
        for (int t = 0; t < _tris.Length; t++)
        {
            var tri = _tris[t];
            var normal = (tri.B - tri.A).Cross(tri.C - tri.A);
            if (!tri.DoubleSided && normal.Dot(eye - tri.A) <= 0f)
                continue;
            if (Project(view, size, tri.A) is not { } a || Project(view, size, tri.B) is not { } b || Project(view, size, tri.C) is not { } c)
                continue;
            float left = MathF.Min(a.X, MathF.Min(b.X, c.X)), right = MathF.Max(a.X, MathF.Max(b.X, c.X));
            float top = MathF.Min(a.Y, MathF.Min(b.Y, c.Y)), bottom = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
            if (right < lo.X || left > hi.X || bottom < lo.Y || top > hi.Y)
                continue;
            drawn[t] = new Seen(a, b, c);
            if (tri.Skin >= 0)
                (perSkin[tri.Skin] ??= new List<int>()).Add(t);
            if (!tri.Occludes || MathF.Abs(drawn[t].Area) < 1e-6f)
                continue;
            int c0 = Math.Max(0, (int)((left - lo.X) / Tile)), c1 = Math.Min(cols - 1, (int)((right - lo.X) / Tile));
            int r0 = Math.Max(0, (int)((top - lo.Y) / Tile)), r1 = Math.Min(rows - 1, (int)((bottom - lo.Y) / Tile));
            for (int r = r0; r <= r1; r++)
            {
                for (int q = c0; q <= c1; q++)
                    (bins[(r * cols) + q] ??= new List<int>()).Add(t);
            }
        }

        var cover = new byte[]?[_skins.Length];
        var jobs = new List<(int Skin, int Band)>();
        for (int s = 0; s < _skins.Length; s++)
        {
            if (perSkin[s] == null)
                continue;
            cover[s] = new byte[_skins[s].W * _skins[s].H];
            for (int band = 0; band * Band < _skins[s].H; band++)
                jobs.Add((s, band));
        }

        Parallel.ForEach(jobs, job =>
        {
            var into = cover[job.Skin]!;
            var owned = _owned[job.Skin];
            foreach (int t in perSkin[job.Skin]!)
            {
                var tri = _tris[t];
                float footprint = Footprint(tri, drawn[t].Area, _skins[job.Skin]);
                bool Reaches(ReadOnlySpan<Vector2> weights)
                {
                    // A flat patch stays inside the box of its projected corners, so a patch whose box misses the outline is skipped whole.
                    Vector2 least = new(float.MaxValue, float.MaxValue), most = new(float.MinValue, float.MinValue);
                    foreach (var w in weights)
                    {
                        if (Project(view, size, tri.At(w.X, w.Y)) is not { } corner)
                            return true;
                        var on = new Vector2(corner.X, corner.Y);
                        least = least.Min(on);
                        most = most.Max(on);
                    }

                    return most.X >= lo.X && least.X <= hi.X && most.Y >= lo.Y && least.Y <= hi.Y;
                }

                void Paint(int at, float wb, float wc, bool inside)
                {
                    // A texel another triangle really uses takes that triangle's answer alone.
                    if ((!inside && owned[at] != 0) || into[at] == 255)
                        return;
                    if (Project(view, size, tri.At(wb, wc)) is not { } on || on.X < lo.X || on.X > hi.X || on.Y < lo.Y || on.Y > hi.Y)
                        return;
                    float amount = Math.Clamp(0.5f + (Depth(outline, new Vector2(on.X, on.Y)) / footprint), 0f, 1f);
                    byte value = (byte)((amount * 255f) + 0.5f);
                    if (value <= into[at])
                        return;
                    float nearest = 1f / MathF.Max((1f / on.Z) - _tolerance, 1e-4f);
                    if (bins[((int)((on.Y - lo.Y) / Tile) * cols) + (int)((on.X - lo.X) / Tile)] is { } bin)
                    {
                        foreach (int o in bin)
                        {
                            if (o != t && drawn[o].InFront(on.X, on.Y, nearest))
                                return;
                        }
                    }

                    into[at] = value;
                }

                Walk(tri, _skins[job.Skin], Bleed, Paint, job.Band, Reaches);
            }
        });
        return cover;
    }

    /// <summary>A world point as pixels and, in Z, one over its distance along the view, which is linear
    /// across a triangle on the screen. Null behind the camera.</summary>
    internal static Vector3? Project(Projection view, Vector2 size, Vector3 p)
    {
        var clip = view * new Vector4(p.X, p.Y, p.Z, 1f);
        return clip.W < 1e-3f ? null
            : new Vector3(((clip.X / clip.W) + 1f) * 0.5f * size.X, (1f - (clip.Y / clip.W)) * 0.5f * size.Y, 1f / clip.W);
    }

    /// <summary>Signed pixels from the outline's nearest edge, positive inside (even-odd).</summary>
    internal static float Depth(Vector2[] outline, Vector2 p)
    {
        bool inside = false;
        float nearest = float.MaxValue;
        for (int i = 0, j = outline.Length - 1; i < outline.Length; j = i++)
        {
            Vector2 a = outline[j], d = outline[i] - a;
            if ((outline[i].Y > p.Y) != (a.Y > p.Y) && p.X < (d.X * (p.Y - a.Y) / d.Y) + a.X)
                inside = !inside;
            nearest = MathF.Min(nearest, On(p, a, outline[i]).DistanceSquaredTo(p));
        }

        return inside ? MathF.Sqrt(nearest) : -MathF.Sqrt(nearest);
    }

    // Pixels one texel of the triangle spans on the screen, the width of the outline's soft edge.
    private static float Footprint(in Tri tri, float pixels, (int W, int H) skin)
    {
        float texels = MathF.Abs((tri.Ub - tri.Ua).Cross(tri.Uc - tri.Ua)) * skin.W * skin.H;
        return texels < 1e-6f ? 1f : MathF.Max(MathF.Sqrt(MathF.Abs(pixels) / texels), 1e-3f);
    }

    // Every texel whose centre lies in the triangle, or within `bleed` texels of it, with the weights
    // of its corners B and C. Past the edge the weights are those of the nearest point on the triangle.
    // UVs outside the unit square wrap, as the sampler does.
    private static void Walk(in Tri tri, (int W, int H) skin, float bleed, Texel visit, int band = -1, Patch? reaches = null)
    {
        var scale = new Vector2(skin.W, skin.H);
        Vector2 a = tri.Ua * scale, b = tri.Ub * scale, c = tri.Uc * scale;
        float area = (b - a).Cross(c - a);
        if (MathF.Abs(area) < 1e-6f)
            return;
        int x0 = (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)) - bleed), x1 = (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X)) + bleed);
        int y0 = (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) - bleed), y1 = (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) + bleed);
        Vector2 Weights(float x, float y)
        {
            var p = new Vector2(x, y);
            return new Vector2((p - a).Cross(c - a) / area, (b - a).Cross(p - a) / area);
        }

        Span<Vector2> corners = stackalloc Vector2[4];
        for (int top = y0; top < y1; top += Block)
        {
            for (int left = x0; left < x1; left += Block)
            {
                int right = Math.Min(left + Block, x1), bottom = Math.Min(top + Block, y1);
                if (reaches != null)
                {
                    corners[0] = Weights(left - bleed, top - bleed);
                    corners[1] = Weights(right + bleed, top - bleed);
                    corners[2] = Weights(right + bleed, bottom + bleed);
                    corners[3] = Weights(left - bleed, bottom + bleed);
                    if (!reaches(corners))
                        continue;
                }

                for (int y = top; y < bottom; y++)
                {
                    int row = Mathf.PosMod(y, skin.H);
                    if (band >= 0 && row / Band != band)
                        continue;
                    for (int x = left; x < right; x++)
                    {
                        var p = new Vector2(x + 0.5f, y + 0.5f);
                        var w = Weights(p.X, p.Y);
                        bool inside = w.X >= 0f && w.Y >= 0f && w.X + w.Y <= 1f;
                        if (!inside)
                        {
                            if (bleed <= 0f)
                                continue;
                            var on = Nearest(p, a, b, c);
                            if (on.DistanceSquaredTo(p) > bleed * bleed)
                                continue;
                            w = Weights(on.X, on.Y);
                        }

                        visit((row * skin.W) + Mathf.PosMod(x, skin.W), w.X, w.Y, inside);
                    }
                }
            }
        }
    }

    private static Vector2 Nearest(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        Vector2 ab = On(p, a, b), bc = On(p, b, c), ca = On(p, c, a);
        float x = ab.DistanceSquaredTo(p), y = bc.DistanceSquaredTo(p), z = ca.DistanceSquaredTo(p);
        return x <= y && x <= z ? ab : y <= z ? bc : ca;
    }

    private static Vector2 On(Vector2 p, Vector2 a, Vector2 b) =>
        a + ((b - a) * Math.Clamp((p - a).Dot(b - a) / MathF.Max((b - a).LengthSquared(), 1e-12f), 0f, 1f));

    /// <summary>One drawn triangle in the plane's frame, wound so its visible side is counter-clockwise.
    /// <c>Skin</c> is -1 where no pattern paints it.</summary>
    internal struct Tri
    {
        public Vector3 A, B, C;
        public Vector2 Ua, Ub, Uc;
        public int Skin;
        public bool DoubleSided, Occludes;
        public string Part, Texture;

        public readonly Vector3 At(float wb, float wc) => A + ((B - A) * wb) + ((C - A) * wc);
    }

    // A triangle on the screen: its corners in pixels, with one over their distance in Z.
    private readonly struct Seen
    {
        public readonly float Area;
        private readonly Vector3 _a, _b, _c;

        public Seen(Vector3 a, Vector3 b, Vector3 c)
        {
            (_a, _b, _c) = (a, b, c);
            Area = ((b.X - a.X) * (c.Y - a.Y)) - ((b.Y - a.Y) * (c.X - a.X));
        }

        public bool InFront(float x, float y, float nearest)
        {
            float wb = (((x - _a.X) * (_c.Y - _a.Y)) - ((y - _a.Y) * (_c.X - _a.X))) / Area;
            float wc = (((_b.X - _a.X) * (y - _a.Y)) - ((_b.Y - _a.Y) * (x - _a.X))) / Area;
            return wb >= 0f && wc >= 0f && wb + wc <= 1f
                && _a.Z + (wb * (_b.Z - _a.Z)) + (wc * (_c.Z - _a.Z)) > nearest;
        }
    }
}
