using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Utils;

namespace CSVM.Mech3;

/// <summary>
/// The finished skin of a <see cref="PaintJob"/>: the base pattern's <c>.BM</c> scaled to the job's grid, with
/// the job's layers and items over it. The answer is a <see cref="PaintBitmap"/>, so
/// <see cref="PlanePainter"/> tints it like an original one.
/// ⚠ <see cref="Scaled"/> is part of the file format: bilinear in whole numbers throughout. Another filter changes the look of every
/// saved job. Engine-free. Rules and reasons: docs/formats/paint-jobs.md, "Rebuilding a skin".
/// </summary>
public static class PaintJobSkins
{
    /// <summary>The paint of <paramref name="skin"/> on <paramref name="plane"/>, or of one surface's own copy.
    /// Null when the job does not cover the plane, the base pattern has no such skin, or the surface has no copy.
    /// An unedited skin is the base at its own size. <paramref name="patterns"/> answers for a pattern and a skin,
    /// as <see cref="PatternLibrary.Skin"/> does. Its bitmaps are shared and never changed here.</summary>
    public static PaintBitmap? Skin(PaintJob job, string plane, string skin, string? surface, Func<string, string, PaintBitmap?> patterns)
    {
        if (!job.Planes.TryGetValue(plane, out var part) || patterns(part.Base, skin) is not { } source)
        {
            return null;
        }

        var edited = part.Skins.GetValueOrDefault(skin);
        SortedDictionary<PaintLayer, PaintImage>? copy = null;
        if (surface != null && edited?.Surfaces.TryGetValue(surface, out copy) != true)
        {
            return null;
        }

        // The skin's own layers and items first, then the surface's over them.
        var edits = edited == null ? new List<(PaintLayer Layer, PaintImage Image)>() : EditsOn(part, skin, null, edited.Layers).ToList();
        if (surface != null)
        {
            edits.AddRange(EditsOn(part, skin, surface, copy!));
        }

        if (edits.Count == 0)
        {
            return part.Blank ? Scaled(source, 1, 1, blank: true) : source;
        }

        int width = edited!.Width * job.Scale, height = edited.Height * job.Scale;
        if (width % source.Width != 0 || height % source.Height != 0)
        {
            Log.Warn("world", $"[paint] {job.Name}: {skin} is painted for {edited.Width}x{edited.Height}, which {part.Base}'s {source.Width}x{source.Height} does not divide; it wears {part.Base}");
            return source;
        }

        var finished = Scaled(source, width / source.Width, height / source.Height, part.Blank);
        foreach (var (layer, image) in edits)
        {
            Apply(finished, layer, image);
        }

        finished.HasOverlay = finished.Overlay != null && finished.Overlay.AsSpan().ContainsAnyExcept((byte)0);
        return finished;
    }

    /// <summary>A copy of <paramref name="source"/> with <paramref name="fx"/> by <paramref name="fy"/> texels for
    /// each of its own, without zones and artwork when <paramref name="blank"/>. Zones, shading and artwork are all
    /// interpolated, the closest to how the original's skin looks drawn large. At 1 by 1 every byte is kept.</summary>
    public static PaintBitmap Scaled(PaintBitmap source, int fx, int fy, bool blank = false)
    {
        int w = source.Width * fx, h = source.Height * fy;
        var result = new PaintBitmap
        {
            Width = w,
            Height = h,
            Shading = new byte[w * h * 3],
            Slot1 = new byte[w * h],
            Slot2 = new byte[w * h],
            Slot3 = new byte[w * h],
            Overlay = source.Overlay == null ? null : new byte[w * h * 4],
            HasOverlay = source.HasOverlay && !blank,
        };
        if (fx == 1 && fy == 1)
        {
            // The overlay's colour under alpha 0 would not survive the weighting below.
            source.Shading.CopyTo(result.Shading, 0);
            if (!blank)
            {
                source.Slot1.CopyTo(result.Slot1, 0);
                source.Slot2.CopyTo(result.Slot2, 0);
                source.Slot3.CopyTo(result.Slot3, 0);
            }

            if (result.HasOverlay)
            {
                source.Overlay!.CopyTo(result.Overlay!, 0);
            }

            return result;
        }

        var columns = Enumerable.Range(0, w).Select(x => Between(x, fx, source.Width)).ToArray();
        Parallel.For(0, h, y =>
        {
            Span<int> texels = stackalloc int[4];
            Span<long> weights = stackalloc long[4];
            var (top, bottom, down) = Between(y, fy, source.Height);
            for (int x = 0; x < w; x++)
            {
                var (left, right, across) = columns[x];
                texels[0] = (top * source.Width) + left;
                texels[1] = (top * source.Width) + right;
                texels[2] = (bottom * source.Width) + left;
                texels[3] = (bottom * source.Width) + right;
                weights[0] = ((2L * fy) - down) * ((2 * fx) - across);
                weights[1] = ((2L * fy) - down) * across;
                weights[2] = (long)down * ((2 * fx) - across);
                weights[3] = (long)down * across;
                int at = (y * w) + x;
                Blend(source.Shading, texels, weights, result.Shading.AsSpan(at * 3, 3));
                if (!blank)
                {
                    // Rounding can lift the three amounts' sum to 256. The tint takes each amount on its own.
                    Blend(source.Slot1, texels, weights, result.Slot1.AsSpan(at, 1));
                    Blend(source.Slot2, texels, weights, result.Slot2.AsSpan(at, 1));
                    Blend(source.Slot3, texels, weights, result.Slot3.AsSpan(at, 1));
                }

                if (result.HasOverlay)
                {
                    Artwork(source.Overlay!, texels, weights, result.Overlay!.AsSpan(at * 4, 4));
                }
            }
        });

        return result;
    }

    /// <summary>Lays one layer picture over <paramref name="bm"/> in place, at its own corner. Parts outside the
    /// bitmap are left out, and a picture that does not read changes nothing. Leaves
    /// <see cref="PaintBitmap.HasOverlay"/> to the caller.</summary>
    public static void Apply(PaintBitmap bm, PaintLayer layer, PaintImage image)
    {
        if (image.Rgba() is not { } rgba)
        {
            return;
        }

        if (layer is PaintLayer.Paint or PaintLayer.Erase)
        {
            bm.Overlay ??= new byte[bm.Width * bm.Height * 4];
        }

        Lay(bm, layer, rgba, new PaintArea(image.X, image.Y, image.Width, image.Height), new PaintArea(0, 0, bm.Width, bm.Height));
    }

    /// <summary>Lays the part of a picture at <paramref name="at"/> that lies in <paramref name="within"/>, an area
    /// of the bitmap, over <paramref name="bm"/>. ⚠ The one place a layer meets the skin, for the game and the
    /// editor alike. Paint and erasing need <see cref="PaintBitmap.Overlay"/> to be there.</summary>
    internal static void Lay(PaintBitmap bm, PaintLayer layer, byte[] rgba, PaintArea at, PaintArea within)
    {
        var part = at.And(within);
        for (int y = part.Y; y < part.Bottom; y++)
        {
            int row = bm.At(0, y), from = ((y - at.Y) * at.Width) - at.X;
            for (int x = part.X; x < part.Right; x++)
            {
                var put = rgba.AsSpan((from + x) * 4, 4);
                int amount = put[3], i = row + x;
                if (amount == 0)
                {
                    continue;
                }

                switch (layer)
                {
                    case PaintLayer.Zones:
                        bm.Slot1[i] = (byte)PlanePainter.Over(bm.Slot1[i], put[0], amount);
                        bm.Slot2[i] = (byte)PlanePainter.Over(bm.Slot2[i], put[1], amount);
                        bm.Slot3[i] = (byte)PlanePainter.Over(bm.Slot3[i], put[2], amount);
                        break;
                    case PaintLayer.Shading:
                        for (int c = 0; c < 3; c++)
                        {
                            bm.Shading[(i * 3) + c] = (byte)PlanePainter.Over(bm.Shading[(i * 3) + c], put[c], amount);
                        }

                        break;
                    case PaintLayer.Erase:
                        bm.Overlay![(i * 4) + 3] = (byte)PlanePainter.Div255(bm.Overlay[(i * 4) + 3] * (255 - amount));
                        break;
                    default:
                        PaintOver(bm.Overlay.AsSpan(i * 4, 4), put);
                        break;
                }
            }
        }
    }

    /// <summary>Two colours with straight alpha, <paramref name="put"/> over <paramref name="below"/>. The result
    /// covers what lies under it as the two would one after the other, to within rounding. The alpha of
    /// <paramref name="put"/> has to be above 0.</summary>
    internal static void PaintOver(Span<byte> below, ReadOnlySpan<byte> put)
    {
        int over = put[3] * 255, under = (255 - put[3]) * below[3], whole = over + under;
        for (int c = 0; c < 3; c++)
        {
            below[c] = (byte)(((over * put[c]) + (under * below[c]) + (whole / 2)) / whole);
        }

        below[3] = (byte)(255 - PlanePainter.Div255((255 - put[3]) * (255 - below[3])));
    }

    private static IEnumerable<(PaintLayer Layer, PaintImage Image)> EditsOn(PaintJobPlane part, string skin, string? surface, SortedDictionary<PaintLayer, PaintImage> layers) =>
        layers.Select(l => (l.Key, l.Value)).Concat(part.Items.SelectMany(i => i.Drawn
            .Where(d => d.Surface == surface && string.Equals(d.Skin, skin, StringComparison.OrdinalIgnoreCase))
            .Select(d => (i.Layer, d.Image))));

    // The two source texels whose centres the target texel's centre lies between, and the second one's share
    // in 2f parts. Past the last centre both are the edge texel. Whole numbers, so every machine agrees.
    private static (int First, int Second, int Share) Between(int at, int f, int count)
    {
        int place = (2 * at) + 1 + f;
        int first = (place / (2 * f)) - 1;
        return (Math.Max(first, 0), Math.Min(first + 1, count - 1), place % (2 * f));
    }

    // One target texel of a plane with as many bytes a texel as into holds.
    private static void Blend(byte[] source, ReadOnlySpan<int> texels, ReadOnlySpan<long> weights, Span<byte> into)
    {
        long whole = weights[0] + weights[1] + weights[2] + weights[3];
        for (int c = 0; c < into.Length; c++)
        {
            long sum = whole / 2;
            for (int i = 0; i < 4; i++)
            {
                sum += weights[i] * source[(texels[i] * into.Length) + c];
            }

            into[c] = (byte)(sum / whole);
        }
    }

    // Each colour counts by its alpha too. The colour under alpha 0 would show as a dark rim.
    private static void Artwork(byte[] source, ReadOnlySpan<int> texels, ReadOnlySpan<long> weights, Span<byte> into)
    {
        long whole = weights[0] + weights[1] + weights[2] + weights[3], alpha = 0;
        for (int i = 0; i < 4; i++)
        {
            alpha += weights[i] * source[(texels[i] * 4) + 3];
        }

        if (alpha == 0)
        {
            return;
        }

        for (int c = 0; c < 3; c++)
        {
            long sum = alpha / 2;
            for (int i = 0; i < 4; i++)
            {
                sum += weights[i] * source[(texels[i] * 4) + 3] * source[(texels[i] * 4) + c];
            }

            into[c] = (byte)(sum / alpha);
        }

        into[3] = (byte)((alpha + (whole / 2)) / whole);
    }
}
