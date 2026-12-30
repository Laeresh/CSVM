using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Godot;

namespace CSVM.Mech3.Paint;

/// <summary>
/// The texels a <see cref="PaintPlacing"/> covers, as <see cref="PaintDocument.Made"/> takes them. One with a view goes
/// through <see cref="PaintProjection"/>, as a stroke does. One on a skin is drawn into its grid.
/// Any thread may ask, and a call ends with an <see cref="OperationCanceledException"/> when cancelled.
/// </summary>
public static class PaintStamp
{
    /// <param name="plane">The plane, or null where none stands. An item with a view then draws nothing. What it hides does not
    /// count, only <see cref="PaintPlacing.Behind"/>.</param>
    /// <param name="skin">The grid of <see cref="PaintPlacing.On"/>'s skin, for an item without a view.</param>
    public static IReadOnlyDictionary<PaintTarget, PaintMask> Draw(PaintPlacing item, PaintedPlane? plane, PaintArea skin, CancellationToken stop = default)
    {
        plane = plane?.For(item);
        var none = new Dictionary<PaintTarget, PaintMask>();
        var picture = item.Image == null ? null : PaintRaster.Of(item.Image);
        if (item.Kind is PaintItemKind.Image or PaintItemKind.Text && picture == null)
        {
            return none;
        }

        if (item.View == null)
        {
            if (OnSkin(item, picture, skin) is not { } found || (plane == null && item.Clip != null))
            {
                return none;
            }

            // A surface's copy shows nowhere but on it.
            found = item.On.Surface != null && plane?.Shown(item.On) is { } shown ? PaintClip.Cut(found, shown) : found;
            var drawn = new Dictionary<PaintTarget, PaintMask> { [item.On] = found };
            return item.Clip is { } cut ? PaintClip.Cut(drawn, cut.Cover(plane!, item.On.Surface == null, stop)) : drawn;
        }

        if (plane == null)
        {
            return none;
        }

        var seen = Projected(item, item.View, plane, picture, stop);
        return item.Clip is { } clip ? PaintClip.Cut(seen, clip.Cover(plane, item.Linked, stop)) : seen;
    }

    /// <summary>How wide an outline shows where the item lies, in pixels of its view or texels of its skin.</summary>
    public static float LineOn(PaintPlacing item, PaintedPlane? plane) =>
        item.View is { } view && plane != null ? item.Width * plane.Texel * view.PixelsPerMetre(plane.For(item).Pick(view, item.At)?.At ?? plane.Middle) : item.Width;

    private static IReadOnlyDictionary<PaintTarget, PaintMask> Projected(PaintPlacing item, PaintView view, PaintedPlane plane, PaintRaster? picture, CancellationToken stop)
    {
        int? part = item.OnePart ? PartOf(item, view, plane) : null;
        if (item.OnePart && part == null)
        {
            return new Dictionary<PaintTarget, PaintMask>();
        }

        var (from, to) = item.Ends;
        var (edge, hole) = item.Edge(LineOn(item, plane));
        return item.Kind switch
        {
            PaintItemKind.Line => PaintProjection.Stroke(plane, view, from, to, item.Width / 2f * plane.Texel, item.Hardness / 100.0, item.Linked, stop),
            PaintItemKind.Rectangle or PaintItemKind.Ellipse => PaintProjection.Polygon(plane, view, edge, item.Linked, hole, stop),
            _ => PaintProjection.Picture(plane, view, item.Corners(), picture!, item.Linked, part, stop),
        };
    }

    // The part under its middle. Where that meets a gap, the one nearest to it inside the box.
    private static int? PartOf(PaintPlacing item, PaintView view, PaintedPlane plane)
    {
        const int Half = 8;
        return (from i in Enumerable.Range(-Half, (2 * Half) + 1)
                from j in Enumerable.Range(-Half, (2 * Half) + 1)
                let inside = item.Size.Abs() * new Vector2(i, j) / (2 * Half)
                orderby inside.LengthSquared()
                select plane.PartUnder(view, item.Place(inside))).FirstOrDefault(p => p != null);
    }

    private static PaintMask? OnSkin(PaintPlacing item, PaintRaster? picture, PaintArea skin)
    {
        var (from, to) = item.Ends;
        double? line = item.Filled ? null : item.Width;
        Vector2 low = item.At - (item.Size / 2f), high = item.At + (item.Size / 2f);
        switch (item.Kind)
        {
            case PaintItemKind.Line:
                return PaintShapes.Line(skin, from.X, from.Y, to.X, to.Y, item.Width, item.Hardness / 100.0);
            case PaintItemKind.Ellipse:
                return PaintShapes.Ellipse(skin, low.X, low.Y, high.X, high.Y, line, item.Turn);
            case PaintItemKind.Rectangle:
                return PaintShapes.Rectangle(skin, low.X, low.Y, high.X, high.Y, line, item.Turn);
        }

        if (PaintShapes.Rectangle(skin, low.X, low.Y, high.X, high.Y, turn: item.Turn) is not { } box)
        {
            return null;
        }

        var area = box.Area;
        var colours = new byte[box.Amounts.Length * 3];
        float span = picture!.Span(item.Size.Abs());
        Parallel.For(0, area.Height, y =>
        {
            for (int x = 0; x < area.Width; x++)
            {
                int at = (y * area.Width) + x;
                if (box.Amounts[at] == 0)
                {
                    continue;
                }

                var on = (new Vector2(area.X + x + 0.5f, area.Y + y + 0.5f) - item.At).Rotated(-item.Turn) / item.Size;
                var (r, g, b, a) = picture.At(on.X + 0.5f, on.Y + 0.5f, span);
                box.Amounts[at] = (byte)PlanePainter.Div255(box.Amounts[at] * a);
                (colours[at * 3], colours[(at * 3) + 1], colours[(at * 3) + 2]) = (r, g, b);
            }
        });
        return new PaintMask(area, box.Amounts) { Colours = colours };
    }
}

/// <summary>A picture ready to be drawn at any size: each level half the one before, its colours weighted by their alpha.</summary>
public sealed class PaintRaster
{
    private static readonly ConditionalWeakTable<PaintImage, PaintRaster> Made = new();

    private readonly List<(int Width, int Height, byte[] Rgba)> _levels = new();

    private PaintRaster(int width, int height, byte[] rgba)
    {
        _levels.Add((width, height, rgba));
        while (width > 1 || height > 1)
        {
            (width, height, rgba) = Halved(width, height, rgba);
            _levels.Add((width, height, rgba));
        }
    }

    /// <summary>The raster of <paramref name="image"/>, kept as long as that is, or null where it does not read.</summary>
    public static PaintRaster? Of(PaintImage image)
    {
        if (Made.TryGetValue(image, out var made))
        {
            return made;
        }

        return image.Rgba() is { } rgba ? Made.GetValue(image, i => new PaintRaster(i.Width, i.Height, rgba)) : null;
    }

    /// <summary>The picture's own pixels under one step of a grid on which it is <paramref name="size"/> wide and high.</summary>
    public float Span(Vector2 size) => MathF.Max(_levels[0].Width / size.X, _levels[0].Height / size.Y);

    /// <summary>The colour at a place from 0 to 1 along both sides, with straight alpha. It is the mean of
    /// <paramref name="span"/> pixels, so a small drawing of a large picture keeps its lines.</summary>
    public (byte R, byte G, byte B, byte A) At(float u, float v, float span)
    {
        float level = Math.Clamp(MathF.Log2(MathF.Max(span, 1f)), 0f, _levels.Count - 1);
        int first = (int)level;
        Span<float> sum = stackalloc float[4];
        Add(sum, first, u, v, 1f - (level - first));
        if (level > first)
        {
            Add(sum, first + 1, u, v, level - first);
        }

        static byte Whole(float value) => (byte)(Math.Clamp(value, 0f, 255f) + 0.5f);
        return sum[3] <= 0f ? default : (Whole(sum[0] / sum[3]), Whole(sum[1] / sum[3]), Whole(sum[2] / sum[3]), Whole(sum[3]));
    }

    private static (int Width, int Height, byte[] Rgba) Halved(int width, int height, byte[] from)
    {
        int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2);
        var into = new byte[w * h * 4];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int r = 0, g = 0, b = 0, a = 0;
                for (int i = 0; i < 4; i++)
                {
                    int at = ((Math.Min((y * 2) + (i / 2), height - 1) * width) + Math.Min((x * 2) + (i % 2), width - 1)) * 4, weight = from[at + 3];
                    (r, g, b, a) = (r + (from[at] * weight), g + (from[at + 1] * weight), b + (from[at + 2] * weight), a + weight);
                }

                if (a > 0)
                {
                    int to = ((y * w) + x) * 4;
                    (into[to], into[to + 1], into[to + 2], into[to + 3]) = ((byte)((r + (a / 2)) / a), (byte)((g + (a / 2)) / a), (byte)((b + (a / 2)) / a), (byte)((a + 2) / 4));
                }
            }
        });
        return (w, h, into);
    }

    // Adds a share of the colour between four pixels of a level, each weighted by its alpha.
    private void Add(Span<float> sum, int level, float u, float v, float share)
    {
        var (width, height, rgba) = _levels[level];
        float x = Math.Clamp(u, 0f, 1f) * width, y = Math.Clamp(v, 0f, 1f) * height;
        (x, y) = (MathF.Max(x - 0.5f, 0f), MathF.Max(y - 0.5f, 0f));
        int left = (int)x, top = (int)y;
        for (int i = 0; i < 4; i++)
        {
            int px = Math.Min(left + (i % 2), width - 1), py = Math.Min(top + (i / 2), height - 1), at = ((py * width) + px) * 4;
            float weight = share * (i % 2 == 0 ? 1f - (x - left) : x - left) * (i / 2 == 0 ? 1f - (y - top) : y - top) * rgba[at + 3];
            sum[0] += weight * rgba[at];
            sum[1] += weight * rgba[at + 1];
            sum[2] += weight * rgba[at + 2];
            sum[3] += weight;
        }
    }
}
