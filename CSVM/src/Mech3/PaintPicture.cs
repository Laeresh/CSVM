using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>A painted skin as a texture on screen that follows its bitmap by areas. A change tints the area alone, through
/// <see cref="PlanePainter.TintArea"/>, and works out only the mip levels under it. The texture equals the one a whole
/// tint and Godot's own mipmaps give. It is opaque.</summary>
public sealed class PaintPicture
{
    // Rows of one area below which a level is not worth spreading over the cores.
    private const int Rows = 16;

    private readonly List<(int At, int Width, int Height)> _levels = new();
    private readonly byte[] _chain;

    /// <param name="onto">The texture to keep up to date, RGBA8 with mipmaps in the bitmap's size, or null for a new one.</param>
    public PaintPicture(PaintBitmap bm, byte[][] colors, ImageTexture? onto = null)
    {
        int size = 0;
        for (int w = bm.Width, h = bm.Height; ; w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
        {
            _levels.Add((size, w, h));
            size += w * h * 4;
            if (w == 1 && h == 1)
            {
                break;
            }
        }

        _chain = new byte[size];
        Array.Fill(_chain, (byte)255);
        Compose(bm, colors, new PaintArea(0, 0, bm.Width, bm.Height));
        Texture = onto ?? TextureUpload.Create(Picture());
        if (onto != null)
        {
            TextureUpload.Replace(onto, Picture());
        }
    }

    public ImageTexture Texture { get; }

    /// <summary>Gets the texels sent last, mip level after mip level.</summary>
    internal ReadOnlySpan<byte> Chain => _chain;

    /// <summary>Takes the texels of <paramref name="area"/> from <paramref name="bm"/>, which keeps its size.</summary>
    // shortcut: the changed area is worked out alone but the whole chain is sent, most of the time of a step on a 4096x1024
    // skin. Copy the area through RenderingDevice if that shows.
    public void Update(PaintBitmap bm, byte[][] colors, PaintArea area)
    {
        Compose(bm, colors, area);
        TextureUpload.Replace(Texture, Picture());
    }

    private static void Each(int from, int to, Action<int> row)
    {
        if (to - from >= Rows)
        {
            Parallel.For(from, to, row);
            return;
        }

        for (int y = from; y < to; y++)
        {
            row(y);
        }
    }

    private Image Picture() => Image.CreateFromData(_levels[0].Width, _levels[0].Height, true, Image.Format.Rgba8, _chain);

    private void Compose(PaintBitmap bm, byte[][] colors, PaintArea area)
    {
        area = area.And(new PaintArea(0, 0, bm.Width, bm.Height));
        PlanePainter.TintArea(bm, colors, area, _chain);

        // Each level is the mean of four texels of the one before, rounded as Godot rounds it.
        for (int l = 1; l < _levels.Count && !area.IsEmpty; l++)
        {
            var (from, pw, ph) = _levels[l - 1];
            var (to, w, h) = _levels[l];
            int left = area.X / 2, top = area.Y / 2;
            area = new PaintArea(left, top, ((area.Right + 1) / 2) - left, ((area.Bottom + 1) / 2) - top).And(new PaintArea(0, 0, w, h));
            var part = area;
            Each(part.Y, part.Bottom, y =>
            {
                int upper = from + (y * 2 * pw * 4), lower = from + (Math.Min((y * 2) + 1, ph - 1) * pw * 4);
                for (int x = part.X; x < part.Right; x++)
                {
                    int a = x * 2 * 4, b = Math.Min((x * 2) + 1, pw - 1) * 4, o = to + (((y * w) + x) * 4);
                    for (int k = 0; k < 4; k++)
                    {
                        _chain[o + k] = (byte)((_chain[upper + a + k] + _chain[upper + b + k] + _chain[lower + a + k] + _chain[lower + b + k] + 2) >> 2);
                    }
                }
            });
        }
    }
}
