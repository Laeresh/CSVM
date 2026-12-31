using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Pixel = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace CSVM.Mech3.Paint;

/// <summary>
/// Turns a shape on the 3D view into the texels that lie under it and can be seen. Each has a coverage from 0
/// to 255, sorted by surface, as <see cref="PaintDocument.Cover"/> takes them. A texel stands for the point at its
/// centre, and can be seen when nothing hides that point from the eye. The texels around a UV island repeat
/// its edge (<see cref="PaintSheet.Margin"/>). With <c>linked</c> the answer is for the skins all surfaces share.
/// Every call may run on any thread, and ends with an <see cref="OperationCanceledException"/> when cancelled.
/// </summary>
public static class PaintProjection
{
    // Texels a side of the blocks tested whole. Each is one job, so no two threads write one texel.
    private const int Block = 16;

    // How far in metres a surface may lie behind another and still count as seen. The models lay panels on
    // their skin, and which of the two draws is up to the depth bias.
    private const float Lies = 0.02f;

    // Metres from a place past which a ray to it starts nearer, beyond the far end of any plane. Along a longer one a float
    // loses more than the seam between two faces, and what lies behind would show through.
    private const float Sight = 40f;

    // Pixels between two points of a stroke at first, and where a step between two surfaces is taken for a gap.
    private const float Step = 4f;
    private const float Least = 0.25f;

    // Metres between two places of a detail brush's way that still count as one way, where its own width would be too fine.
    private const float Joint = 0.01f;

    /// <summary>The brush drawn from one point of the view to another. Its edge is <see cref="PaintBrush.Hardness"/>'s.
    /// It follows the plane's surface and keeps its size there, whatever the distance.</summary>
    /// <param name="radius">In metres. <see cref="PaintHit.TexelMetres"/> turns texels into them.</param>
    public static IReadOnlyDictionary<PaintTarget, PaintMask> Stroke(
        PaintedPlane plane, PaintView view, Vector2 from, Vector2 to, float radius, double hardness, bool linked = false, CancellationToken cancel = default) =>
        Stroke(plane, view, new[] { from, to }, radius, hardness, null, linked, cancel);

    /// <summary>The same over several points, the next piece of a stroke.</summary>
    /// <param name="past">The stroke's earlier pieces from this view. The masks then hold only what this one adds.</param>
    public static IReadOnlyDictionary<PaintTarget, PaintMask> Stroke(
        PaintedPlane plane, PaintView view, IReadOnlyList<Vector2> way, float radius, double hardness, PaintPast? past, bool linked = false, CancellationToken cancel = default) =>
        Cover(plane, view.Eye.Plain(), new Path(plane, p => plane.Pick(view, p), way, radius, (float)Math.Clamp(hardness, 0, 1)), linked, cancel, past: past);

    /// <summary>The next piece of a detail brush's stroke. The masks hold its brightness as colours, where it has one for each
    /// texel.</summary>
    public static IReadOnlyDictionary<PaintTarget, PaintMask> Stroke(
        PaintedPlane plane, PaintView view, Vector2 from, Vector2 to, PaintDetail detail, bool linked = false, CancellationToken cancel = default) =>
        Stroke(plane, view, new[] { from, to }, detail, null, linked, cancel);

    public static IReadOnlyDictionary<PaintTarget, PaintMask> Stroke(
        PaintedPlane plane, PaintView view, IReadOnlyList<Vector2> way, PaintDetail detail, PaintPast? past, bool linked = false, CancellationToken cancel = default) =>
        Cover(plane, view.Eye.Plain(), new Path(plane, p => plane.Pick(view, p), way, detail.Width / 2f, 1f, detail), linked, cancel, past: past);

    /// <summary>The same from one point of a texture to another, on the places that show them, seen from anywhere or not. Null
    /// where the plane shows nothing of it.</summary>
    public static PaintMask? Stroke(PaintedPlane plane, PaintTarget target, Vector2 from, Vector2 to, PaintDetail detail, PaintPast? past = null)
    {
        PaintTarget? near = null;
        PaintHit? Pick(Vector2 at)
        {
            var hit = plane.On(target, at, near);
            near = hit?.Target ?? near;
            return hit;
        }

        return Cover(plane, null, new Path(plane, Pick, new[] { from, to }, detail.Width / 2f, 1f, detail, alone: true), target.Surface == null, default, past: past).GetValueOrDefault(target);
    }

    /// <summary>One touch of the brush.</summary>
    public static IReadOnlyDictionary<PaintTarget, PaintMask> Dab(
        PaintedPlane plane, PaintView view, Vector2 at, float radius, double hardness, bool linked = false, CancellationToken cancel = default) =>
        Stroke(plane, view, at, at, radius, hardness, linked, cancel);

    /// <summary>All inside an outline of three or more points, on every surface seen there. The outline closes itself and may
    /// bend inwards; where it crosses itself, every other part is inside. Its edge is one texel soft.</summary>
    /// <param name="hole">A second outline inside it that stays bare, or null.</param>
    public static IReadOnlyDictionary<PaintTarget, PaintMask> Polygon(
        PaintedPlane plane, PaintView view, IReadOnlyList<Vector2> outline, bool linked = false, IReadOnlyList<Vector2>? hole = null, CancellationToken cancel = default) =>
        outline.Count < 3 ? new Dictionary<PaintTarget, PaintMask>()
            : Cover(plane, view.Eye.Plain(), new Outline(plane, view, new[] { outline, hole ?? Array.Empty<Vector2>() }.Select(o => o.Select(p => p.Plain()).ToArray()).ToArray()), linked, cancel);

    /// <summary>A picture as the view shows it between four <paramref name="corners"/>, clockwise from its top left. They have to
    /// be a rectangle's, turned or not. The masks hold its alpha, and its colours too.</summary>
    /// <param name="part">The one part of the plane it lies on, as if the others were not there
    /// (<see cref="PaintedPlane.PartUnder"/>), or null for all.</param>
    public static IReadOnlyDictionary<PaintTarget, PaintMask> Picture(
        PaintedPlane plane, PaintView view, IReadOnlyList<Vector2> corners, PaintRaster picture, bool linked = false, int? part = null, CancellationToken cancel = default) =>
        Cover(plane, view.Eye.Plain(), new Print(plane, view, corners.Select(c => c.Plain()).ToArray(), picture), linked, cancel, part);

    /// <summary>The way from the eye to a place, from where nothing on the plane lies before it.</summary>
    internal static (Vector3 From, Vector3 Ray) Way(Vector3 eye, Vector3 at)
    {
        var ray = at - eye;
        float far = ray.Length();
        if (far <= Sight)
            return (eye, ray);
        ray *= Sight / far;
        return (at - ray, ray);
    }

    /// <summary>Whether nothing on the plane, or on its <paramref name="part"/>, hides a place on it from the eye.</summary>
    internal static bool Seen(PaintedPlane plane, Vector3 eye, Vector3 at, int? part = null)
    {
        (eye, var ray) = Way(eye, at);
        float reach = 1f - (Lies / ray.Length());
        return plane.Tree.Hit(eye, ray, ref reach, any: true, out _, out _, part) < 0;
    }

    /// <summary>Where a point of the texture lies on a face, as the weights of its corners B and C.</summary>
    internal static (float B, float C) Weights(PaintFace face, float x, float y)
    {
        (x, y) = (x - face.Ua.X, y - face.Ua.Y);
        float turn = (face.UAB.X * face.UAC.Y) - (face.UAB.Y * face.UAC.X);
        return (((x * face.UAC.Y) - (y * face.UAC.X)) / turn, ((face.UAB.X * y) - (face.UAB.Y * x)) / turn);
    }

    /// <summary>The blocks of texels whose centres can lie on a face. One never crosses a line of the skin's grid of
    /// blocks nor its end. Their place counts on past the end where the texture repeats.</summary>
    internal static void Blocks(PaintFace face, PaintSheet sheet, Action<int, int, int, int> block)
    {
        Pixel b = face.Ua + face.UAB, c = face.Ua + face.UAC;
        var low = Pixel.Min(face.Ua, Pixel.Min(b, c));
        var high = Pixel.Max(face.Ua, Pixel.Max(b, c));
        int right = (int)MathF.Floor(high.X - 0.5f) + 1, bottom = (int)MathF.Floor(high.Y - 0.5f) + 1;
        for (int y = (int)MathF.Ceiling(low.Y - 0.5f), h; y < bottom; y += h)
        {
            h = Run(y, sheet.Height, bottom);
            for (int x = (int)MathF.Ceiling(low.X - 0.5f), w; x < right; x += w)
            {
                w = Run(x, sheet.Width, right);
                var (b0, c0) = Weights(face, x + 0.5f, y + 0.5f);
                var (b1, c1) = Weights(face, x + w - 0.5f, y + 0.5f);
                var (b2, c2) = Weights(face, x + 0.5f, y + h - 0.5f);
                float b3 = b1 + b2 - b0, c3 = c1 + c2 - c0;
                if (MathF.Max(MathF.Max(b0, b1), MathF.Max(b2, b3)) >= 0f && MathF.Max(MathF.Max(c0, c1), MathF.Max(c2, c3)) >= 0f
                    && MathF.Min(MathF.Min(b0 + c0, b1 + c1), MathF.Min(b2 + c2, b3 + c3)) <= 1f)
                {
                    block(x, y, w, h);
                }
            }
        }
    }

    private static int Run(int from, int side, int end)
    {
        int at = Mathf.PosMod(from, side);
        return Math.Min(Math.Min(Block - (at % Block), side - at), end - from);
    }

    // Without an eye, what hides a place or turns it away does not count.
    private static Dictionary<PaintTarget, PaintMask> Cover(PaintedPlane plane, Vector3? from, Shape shape, bool linked, CancellationToken cancel, int? part = null, PaintPast? past = null)
    {
        bool looks = from != null;
        var eye = from ?? default;
        var work = new Dictionary<PaintSheet, Work>();
        var slivers = new List<(PaintSheet Sheet, Work On, int Face)>();
        var options = new ParallelOptions { CancellationToken = cancel };
        var met = new List<(PaintSheet Sheet, Work On, int Face, List<Part> Parts)>();
        foreach (int f in shape.Faces)
        {
            cancel.ThrowIfCancellationRequested();
            var face = plane.Faces[f];
            if ((linked ? face.Shared : face.Own) is not { } sheet || (part != null && face.Part != part) || plane.IsHidden(face) || (looks && Vector3.Dot(face.Normal, eye - face.A) <= 0f))
                continue;
            if (!work.TryGetValue(sheet, out var on))
                work[sheet] = on = new Work();
            if (face.Thin)
            {
                slivers.Add((sheet, on, f));
                continue;
            }

            met.Add((sheet, on, f, new List<Part>()));
        }

        Parallel.ForEach(met, options, one =>
        {
            var (sheet, _, f, parts) = one;
            var face = plane.Faces[f];
            Blocks(face, sheet, (x, y, w, h) =>
            {
                Vector3 At(float px, float py)
                {
                    var (b, c) = Weights(face, px, py);
                    return face.At(b, c);
                }

                var done = past?.Of(f, x, y, w, h);
                if (done?.Left == 0)
                    return;
                Vector3 p = At(x, y), q = At(x + w, y), r = At(x, y + h), s = At(x + w, y + h);
                if (shape.Reaches(f, p, q, r, s))
                    parts.Add(new Part(shape.On(f, p, q, r, s), f, x, y, w, h, done));
            });
        });

        foreach (var (sheet, on, _, parts) in met)
        {
            foreach (var block in parts)
            {
                int left = Mathf.PosMod(block.X, sheet.Width), top = Mathf.PosMod(block.Y, sheet.Height);
                if (!on.Blocks.TryGetValue((left / Block, top / Block), out var pieces))
                    on.Blocks[(left / Block, top / Block)] = pieces = new List<Part>();
                pieces.Add(block);
                on.Area = on.Area.With(new PaintArea(left, top, block.Width, block.Height));
            }
        }

        Parallel.ForEach(slivers, options, job =>
        {
            var (sheet, on, f) = job;
            var held = new Dictionary<(int X, int Y), List<(byte Amount, Vector3 At)>>();
            PaintSheet.Sample(plane.Faces[f], shape.Grain, shape, (near, a, b, c, d) =>
            {
                cancel.ThrowIfCancellationRequested();
                return near.Reaches(f, a, b, c, d) ? near.On(f, a, b, c, d) : null;
            }, (near, x, y, at) =>
            {
                (x, y) = (Mathf.PosMod(x, sheet.Width), Mathf.PosMod(y, sheet.Height));
                byte amount = near.Amount(f, at);
                if (amount == 0 || !sheet.Area.Has(x, y))
                    return;
                if (!held.TryGetValue((x, y), out var points))
                    held[(x, y)] = points = new List<(byte, Vector3)>();
                points.Add((amount, at));
            });

            // A texel takes its strongest point that is seen. One sliver can show a few texels at a hundred thousand points, so
            // each texel is a job of its own.
            Parallel.ForEach(held, options, texel =>
            {
                var ((x, y), points) = texel;
                var done = past?.Thin(f, x, y);
                foreach (var (amount, at) in points.OrderByDescending(p => p.Amount))
                {
                    if (amount <= done?.Had)
                        return;
                    if (looks && (done?.Hidden.Contains(at) == true || !Seen(plane, eye, at, part)))
                    {
                        done?.Hidden.Add(at);
                        continue;
                    }

                    if (done != null)
                        done.Had = amount;
                    lock (on)
                    {
                        // Of two faces that cover it alike, one has to win whichever thread comes first.
                        var other = on.Thin.GetValueOrDefault((x, y));
                        if (amount > other.Amount || (amount == other.Amount && f < other.Face))
                            on.Thin[(x, y)] = (amount, f, at);
                        on.Area = on.Area.With(new PaintArea(x, y, 1, 1));
                    }

                    return;
                }
            });
        });

        var jobs = new List<(PaintSheet Sheet, Work On, PaintArea Block, List<Part> Pieces)>();
        foreach (var (sheet, on) in work.Where(w => !w.Value.Area.IsEmpty))
        {
            var area = on.Area;
            on.Area = new PaintArea(area.X - PaintSheet.Margin, area.Y - PaintSheet.Margin, area.Width + (2 * PaintSheet.Margin), area.Height + (2 * PaintSheet.Margin)).And(sheet.Area);
            on.Amounts = new byte[on.Area.Width * on.Area.Height];
            on.Colours = shape.HasColours ? new byte[on.Amounts.Length * 3] : null;
            jobs.AddRange(on.Blocks.Select(b => (sheet, on, new PaintArea(b.Key.X * Block, b.Key.Y * Block, Block, Block), b.Value)));
        }

        var adds = new bool[jobs.Count];
        Parallel.ForEach(jobs, options, () => new List<int>(), (job, _, number, before) =>
        {
            Span<Vector3> corners = stackalloc Vector3[4];
            foreach (var (near, f, x0, y0, w, h, done) in job.Pieces)
            {
                var face = plane.Faces[f];
                Vector3 At(float x, float y)
                {
                    var (b, c) = Weights(face, x0 + x, y0 + y);
                    return face.At(b, c);
                }

                (corners[0], corners[1], corners[2], corners[3]) = (At(0f, 0f), At(w, 0f), At(w, h), At(0f, h));
                before.Clear();
                if (looks)
                    plane.Tree.Between(eye, corners, face.Normal, before);
                if (part != null)
                    before.RemoveAll(i => plane.Faces[i].Part != part);
                int left = Mathf.PosMod(x0, job.Sheet.Width), top = Mathf.PosMod(y0, job.Sheet.Height);
                for (int y = 0; y < h; y++)
                {
                    int to = ((top + y - job.On.Area.Y) * job.On.Area.Width) + left - job.On.Area.X;
                    for (int x = 0; x < w; x++)
                    {
                        byte had = done?.At(x, y) ?? 0;
                        if (had == byte.MaxValue)
                            continue;
                        var (b, c) = Weights(face, x0 + x + 0.5f, y0 + y + 0.5f);
                        if (b < 0f || c < 0f || b + c > 1f)
                        {
                            done?.Set(x, y, byte.MaxValue);
                            continue;
                        }

                        var at = face.At(b, c);
                        byte amount = near.Amount(f, at);
                        if (amount <= had || (done == null && amount <= job.On.Amounts[to + x]))
                            continue;
                        bool seen = true;
                        if (had == 0 && before.Count > 0)
                        {
                            var (start, ray) = Way(eye, at);
                            float reach = 1f - (Lies / ray.Length());
                            for (int i = 0; seen && i < before.Count; i++)
                                seen = !plane.Tree.Hides(before[i], start, ray, reach);
                        }

                        done?.Set(x, y, seen ? amount : byte.MaxValue);
                        if (!seen || amount <= job.On.Amounts[to + x])
                            continue;
                        adds[number] = true;
                        job.On.Amounts[to + x] = amount;
                        if (job.On.Colours != null)
                            near.Colour(f, at, job.On.Colours.AsSpan((to + x) * 3, 3));
                    }
                }
            }

            return before;
        }, _ => { });

        var found = new Dictionary<PaintTarget, PaintMask>();
        foreach (var (sheet, on) in work.Where(w => !w.Value.Area.IsEmpty))
        {
            cancel.ThrowIfCancellationRequested();
            foreach (var ((x, y), (amount, face, where)) in on.Thin)
            {
                int at = ((y - on.Area.Y) * on.Area.Width) + x - on.Area.X;
                if (amount <= on.Amounts[at])
                    continue;
                on.Amounts[at] = amount;
                if (on.Colours != null)
                    shape.Colour(face, where, on.Colours.AsSpan(at * 3, 3));
            }

            if (!on.Amounts.AsSpan().ContainsAnyExcept((byte)0))
                continue;
            if (past != null)
                on.Crop(jobs.Where((j, i) => adds[i] && j.On == on).Select(j => j.Block).Concat(on.Thin.Keys.Select(t => new PaintArea(t.X, t.Y, 1, 1))), sheet.Area);
            sheet.Bleed(on.Area, on.Amounts, on.Colours);
            found[sheet.Target] = new PaintMask(on.Area, on.Amounts) { Colours = on.Colours };
        }

        return found;
    }

    private static byte ToByte(float amount) => (byte)((Math.Clamp(amount, 0f, 1f) * 255f) + 0.5f);

    private abstract class Shape
    {
        public abstract IEnumerable<int> Faces { get; }

        /// <summary>The metres between points that find all it covers.</summary>
        public abstract float Grain { get; }

        /// <summary>Whether it has a colour for each texel.</summary>
        public virtual bool HasColours => false;

        /// <summary>Whether any of a flat block can be covered, by its corners. It may say yes for nothing.</summary>
        public abstract bool Reaches(int face, Vector3 a, Vector3 b, Vector3 c, Vector3 d);

        /// <summary>The shape with what such a block needs of it, which answers the same there.</summary>
        public virtual Shape On(int face, Vector3 a, Vector3 b, Vector3 c, Vector3 d) => this;

        public abstract byte Amount(int face, Vector3 at);

        public virtual void Colour(int face, Vector3 at, Span<byte> rgb)
        {
        }
    }

    // The brush's way over the surface, as lines between the points the view shows along it.
    private sealed class Path : Shape
    {
        private readonly PaintedPlane _plane;
        private readonly Dictionary<int, List<(Vector3 From, Vector3 To)>> _near = new();
        private readonly float _radius, _soft;
        private readonly PaintDetail? _detail;

        /// <param name="alone">Whether it stays on the surfaces it runs over, as it does from the flat view.</param>
        public Path(PaintedPlane plane, Func<Vector2, PaintHit?> pick, IReadOnlyList<Vector2> way, float radius, float hardness, PaintDetail? detail = null, bool alone = false)
        {
            (_plane, _radius, _soft, _detail) = (plane, radius, (1f - hardness) * radius, detail);
            float joins = MathF.Max(radius / 2f, detail == null ? 0f : Joint);
            var lines = new List<(Vector3 From, Vector3 To, int Face)>();
            int bend = 0;
            var over = new HashSet<PaintTarget>();
            PaintHit? Pick(Vector2 at)
            {
                var hit = pick(at);
                if (hit?.Target is { } target)
                    over.Add(target);
                return hit;
            }

            void Line(PaintHit a, PaintHit b)
            {
                // Along one face the line runs straight on, so one piece holds it.
                if (a.Face == b.Face && lines.Count > bend && lines[^1].Face == a.Face && lines[^1].To == a.At.Plain())
                    lines[^1] = (lines[^1].From, b.At.Plain(), a.Face);
                else
                    lines.Add((a.At.Plain(), b.At.Plain(), a.Face == b.Face ? a.Face : -1));
            }

            void Between(Vector2 p, PaintHit? a, Vector2 q, PaintHit? b)
            {
                if (a == null && b == null)
                    return;
                if (a is { } at && b is { } next && (at.Face == next.Face || at.At.DistanceTo(next.At) <= joins))
                {
                    Line(at, next);
                    return;
                }

                // Off one surface and onto another, or past the plane's edge: the brush jumps that.
                if (p.DistanceTo(q) <= Least)
                {
                    foreach (var end in new[] { a, b })
                    {
                        if (end is { } hit && (lines.Count == bend || lines[^1].To != hit.At.Plain()))
                            Line(hit, hit);
                    }

                    return;
                }

                var half = (p + q) / 2f;
                var middle = Pick(half);
                Between(p, a, half, middle);
                Between(half, middle, q, b);
            }

            var last = Pick(way[0]);
            for (int leg = 1; leg < way.Count; leg++)
            {
                // Each leg has lines of its own, since they turn where it ends.
                bend = lines.Count;
                Vector2 from = way[leg - 1], to = way[leg];
                int steps = Math.Max(1, (int)MathF.Ceiling(from.DistanceTo(to) / Step));
                for (int i = 1; i <= steps; i++)
                {
                    var next = Pick(from.Lerp(to, (float)i / steps));
                    Between(from.Lerp(to, (float)(i - 1) / steps), last, from.Lerp(to, (float)i / steps), next);
                    last = next;
                }
            }

            var reach = Vector3.One * (detail?.Reach(plane.Texel, plane.Grain) ?? (radius * 2f));
            var found = new List<int>();
            var run = lines.ConvertAll(l => (l.From, l.To));
            foreach (var (a, b) in detail?.Marks(run) ?? run)
            {
                found.Clear();
                plane.Tree.Near(Vector3.Min(a, b) - reach, Vector3.Max(a, b) + reach, found);
                foreach (int f in found)
                {
                    if (alone && plane.Faces[f].Own is { } own && !over.Contains(own.Target))
                        continue;
                    if (!_near.TryGetValue(f, out var near))
                        _near[f] = near = new();
                    near.Add((a, b));
                }
            }
        }

        private Path(Path whole, int face, List<(Vector3 From, Vector3 To)> near)
        {
            (_plane, _radius, _soft, _detail) = (whole._plane, whole._radius, whole._soft, whole._detail);
            _near[face] = near;
        }

        public override IEnumerable<int> Faces => _near.Keys;

        public override float Grain => Math.Clamp(_radius / 4f, 0.01f, 0.05f);

        public override bool HasColours => _detail?.HasValues == true;

        public override bool Reaches(int face, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var middle = (a + d) / 2f;
            float texel = _plane.Faces[face].Texel;
            return Off(face, middle, out _).Length() <= (_detail?.Reach(texel, _plane.Grain) ?? (_radius + texel)) + MathF.Max(Vector3.Distance(middle, a), Vector3.Distance(middle, b));
        }

        // Keeps the lines that can be the nearest to some of the block. A piece of many moves has many.
        public override Shape On(int face, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var lines = _near[face];
            if (lines.Count < 3)
                return this;
            var middle = (a + d) / 2f;
            float far = Off(face, middle, out _).Length() + (2f * MathF.Max(Vector3.Distance(middle, a), Vector3.Distance(middle, b))) + _plane.Faces[face].Texel;
            return new Path(this, face, lines.FindAll(l => Way(l.From, l.To, middle).LengthSquared() <= far * far));
        }

        public override byte Amount(int face, Vector3 at)
        {
            float texel = _plane.Faces[face].Texel;
            var off = Off(face, at, out bool beyond);
            if (_detail != null)
                return ToByte(_detail.At(at, off, beyond, texel, _plane.Faces[face].Normal, _plane.Grain).Amount);

            // The same edge as PaintDocument.Line gives the brush on the flat skin.
            float t = Math.Clamp((_radius + (texel / 2f) - off.Length()) / MathF.Max(texel, _soft), 0f, 1f);
            return ToByte(t * t * (3f - (2f * t)));
        }

        public override void Colour(int face, Vector3 at, Span<byte> rgb) =>
            rgb.Fill(_detail!.At(at, Off(face, at, out bool beyond), beyond, _plane.Faces[face].Texel, _plane.Faces[face].Normal, _plane.Grain).Value);

        // The way from the nearest point of a line to a place.
        private static Vector3 Way(Vector3 from, Vector3 to, Vector3 at)
        {
            var line = to - from;
            float length = line.LengthSquared();
            float along = length > 0f ? Math.Clamp(Vector3.Dot(at - from, line) / length, 0f, 1f) : 0f;
            return at - (from + (line * along));
        }

        // The way from the nearest point of the lines to a place, and whether the place lies past an end. Where two lines meet,
        // a place beside their point is a rounding off one of them and not past it.
        private Vector3 Off(int face, Vector3 at, out bool beyond)
        {
            float nearest = float.MaxValue, half = _plane.Faces[face].Texel / 2f;
            Vector3 off = default;
            beyond = false;
            foreach (var (from, to) in _near[face])
            {
                var line = to - from;
                float length = line.LengthSquared();
                var way = Way(from, to, at);
                if (way.LengthSquared() < nearest)
                    (nearest, off, beyond) = (way.LengthSquared(), way, length == 0f || MathF.Abs(Vector3.Dot(way, line)) > half * MathF.Sqrt(length));
            }

            return off;
        }
    }

    private class Outline : Shape
    {
        private readonly PaintView _view;
        private readonly Pixel[][] _loops;
        private readonly Pixel _low, _high;

        // The pixels one texel of a face spans, the width of the outline's soft edge there. 0 where it shows nothing.
        private readonly float[] _soft;

        public Outline(PaintedPlane plane, PaintView view, Pixel[][] loops)
        {
            (_view, _loops, _soft) = (view, loops, new float[plane.Faces.Length]);
            _low = loops[0].Aggregate(Pixel.Min);
            _high = loops[0].Aggregate(Pixel.Max);
            for (int f = 0; f < _soft.Length; f++)
            {
                var face = plane.Faces[f];
                if (face.Own == null)
                    continue;
                if (view.Project(face.A) is not { } a || view.Project(face.A + face.AB) is not { } b || view.Project(face.A + face.AC) is not { } c)
                    _soft[f] = 1f;
                else if (Meets(Pixel.Min(a, Pixel.Min(b, c)), Pixel.Max(a, Pixel.Max(b, c)), 1f))
                    _soft[f] = MathF.Max(1e-3f, face.Texel * MathF.Sqrt(MathF.Abs(Pixel.Cross(b - a, c - a)) / Vector3.Cross(face.AB, face.AC).Length()));
            }
        }

        public override IEnumerable<int> Faces => Enumerable.Range(0, _soft.Length).Where(f => _soft[f] > 0f);

        public override float Grain => 0.03f;

        public override bool Reaches(int face, Vector3 a, Vector3 b, Vector3 c, Vector3 d) =>
            _view.Project(a) is not { } p || _view.Project(b) is not { } q || _view.Project(c) is not { } r || _view.Project(d) is not { } s
            || Meets(Pixel.Min(Pixel.Min(p, q), Pixel.Min(r, s)), Pixel.Max(Pixel.Max(p, q), Pixel.Max(r, s)), _soft[face]);

        public override byte Amount(int face, Vector3 at)
        {
            if (_view.Project(at) is not { } p || !Meets(p, p, _soft[face]))
                return 0;
            bool inside = false;
            float nearest = float.MaxValue;
            foreach (var points in _loops)
            {
                for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
                {
                    Pixel a = points[j], b = points[i], line = b - a;
                    if ((b.Y > p.Y) != (a.Y > p.Y) && p.X < (line.X * (p.Y - a.Y) / line.Y) + a.X)
                        inside = !inside;
                    float length = line.LengthSquared(), along = length > 0f ? Math.Clamp(Pixel.Dot(p - a, line) / length, 0f, 1f) : 0f;
                    nearest = MathF.Min(nearest, Pixel.DistanceSquared(a + (line * along), p));
                }
            }

            float depth = MathF.Sqrt(nearest);
            return ToByte(0.5f + ((inside ? depth : -depth) / _soft[face]));
        }

        // The pixels one texel of a face spans.
        protected float Soft(int face) => _soft[face];

        private bool Meets(Pixel low, Pixel high, float around) =>
            low.X - around <= _high.X && low.Y - around <= _high.Y && high.X + around >= _low.X && high.Y + around >= _low.Y;
    }

    // A picture between four corners. What it shows at a place is what its alpha covers there.
    private sealed class Print(PaintedPlane plane, PaintView view, Pixel[] corners, PaintRaster picture) : Outline(plane, view, new[] { corners })
    {
        private readonly PaintView _view = view;
        private readonly Pixel _across = corners[1] - corners[0], _down = corners[3] - corners[0];

        // How many of its own pixels one pixel of the view holds.
        private readonly float _span = picture.Span(new Vector2((corners[1] - corners[0]).Length(), (corners[3] - corners[0]).Length()));

        public override bool HasColours => true;

        public override byte Amount(int face, Vector3 at) => base.Amount(face, at) is > 0 and var edge ? (byte)PlanePainter.Div255(edge * Sample(face, at).A) : (byte)0;

        public override void Colour(int face, Vector3 at, Span<byte> rgb) => (rgb[0], rgb[1], rgb[2], _) = Sample(face, at);

        private (byte R, byte G, byte B, byte A) Sample(int face, Vector3 at)
        {
            var on = _view.Project(at)!.Value - corners[0];
            return picture.At(Pixel.Dot(on, _across) / _across.LengthSquared(), Pixel.Dot(on, _down) / _down.LengthSquared(), _span * Soft(face));
        }
    }

    // A block of one face.
    private sealed record Part(Shape Shape, int Face, int X, int Y, int Width, int Height, PaintPast.Piece? Done);

    // What one call does to one sheet.
    private sealed class Work
    {
        public Dictionary<(int X, int Y), List<Part>> Blocks { get; } = new();

        public Dictionary<(int X, int Y), (byte Amount, int Face, Vector3 At)> Thin { get; } = new();

        public PaintArea Area { get; set; }

        public byte[] Amounts { get; set; } = Array.Empty<byte>();

        public byte[]? Colours { get; set; }

        // Keeps only the parts given and the margin around them.
        public void Crop(IEnumerable<PaintArea> parts, PaintArea within)
        {
            var (from, width, amounts, colours) = (Area, Area.Width, Amounts, Colours);
            var kept = parts.Aggregate(default(PaintArea), (a, p) => a.With(p));
            Area = new PaintArea(kept.X - PaintSheet.Margin, kept.Y - PaintSheet.Margin, kept.Width + (2 * PaintSheet.Margin), kept.Height + (2 * PaintSheet.Margin)).And(within).And(from);
            Amounts = new byte[Area.Width * Area.Height];
            Colours = colours == null ? null : new byte[Amounts.Length * 3];
            for (int y = 0; y < Area.Height; y++)
            {
                int at = ((Area.Y + y - from.Y) * width) + Area.X - from.X, to = y * Area.Width;
                amounts.AsSpan(at, Area.Width).CopyTo(Amounts.AsSpan(to));
                colours?.AsSpan(at * 3, Area.Width * 3).CopyTo(Colours.AsSpan(to * 3));
            }
        }
    }
}
