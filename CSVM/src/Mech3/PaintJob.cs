using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using CSVM.Extraction;
using CSVM.Utils;

namespace CSVM.Mech3;

/// <summary>The edited layers of a skin or of one surface, in the order a rebuild applies them.</summary>
public enum PaintLayer
{
    /// <summary>Amounts of the three paint colours, in red, green and blue.</summary>
    Zones,

    /// <summary>How much of the artwork below is gone. Only its alpha is read.</summary>
    Erase,

    /// <summary>The painter's own colours over the zones.</summary>
    Paint,

    /// <summary>Light and dark detail in the shading map.</summary>
    Shading,
}

/// <summary>
/// A paint job: one name, default colours, suggested decals and the painted skins of any number of
/// planes. One scale over the original texture size holds for all of it. It carries the painter's own
/// work and never an original texel; <see cref="PaintJobSkins"/> adds those from the player's crimson.rof.
/// <see cref="PaintJobFile"/> reads and writes one. Plane and skin names match without case.
/// Format: docs/formats/paint-jobs.md.
/// </summary>
public sealed class PaintJob
{
    /// <summary>The name a player sees.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The default colours, red, green and blue of paint slot 1 to 3.</summary>
    public byte[][] Colors { get; set; } = { new byte[3], new byte[3], new byte[3] };

    /// <summary>The suggested nose, tail and wing decal as <see cref="PaintScheme"/> counts them, or null for none.</summary>
    public int[]? Decals { get; set; }

    /// <summary>1, 2 or 4: the painted texels along each side of one original texel.</summary>
    public int Scale { get; set; } = 4;

    /// <summary>The planes the job covers, by model node (<c>player_pfighter</c>).</summary>
    public SortedDictionary<string, PaintJobPlane> Planes { get; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>One plane's part of a job. A plane without skins wears its base pattern unchanged.</summary>
public sealed class PaintJobPlane
{
    /// <summary>The pattern that untouched texels come from.</summary>
    public string Base { get; set; } = "FORTUNE";

    /// <summary>A blank start: only the shading of <see cref="Base"/>, without its zones and artwork.</summary>
    public bool Blank { get; set; }

    /// <summary>The edited skins, by <c>.BM</c> name without extension (<see cref="PlanePainter.SkinNameFor"/>).</summary>
    public SortedDictionary<string, PaintJobSkin> Skins { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The placed items, bottom first. Each lies over the brushed texels of its layer.</summary>
    public List<PaintItem> Items { get; } = new();

    /// <summary>The plane as the editor paints it, piece by piece. A copy under the name of a tiled surface that is now in pieces
    /// goes to each of them. Itself where there is none. <paramref name="surfaces"/> answers a skin's surfaces.</summary>
    public PaintJobPlane Divided(Func<string, IReadOnlyList<string>?> surfaces)
    {
        IReadOnlyList<string> Pieces(string skin, string surface) => surfaces(skin) is { } known && !known.Contains(surface)
            ? known.Where(s => SkinSurfaces.WholeOf(s) == surface && !Skins[skin].Surfaces.ContainsKey(s)).ToList() : Array.Empty<string>();
        if (!Skins.Any(s => s.Value.Surfaces.Keys.Any(c => Pieces(s.Key, c).Count > 0)))
        {
            return this;
        }

        var plane = new PaintJobPlane { Base = Base, Blank = Blank };
        foreach (var (name, skin) in Skins)
        {
            var divided = plane.Skins[name] = new PaintJobSkin(skin.Width, skin.Height);
            foreach (var (layer, image) in skin.Layers)
            {
                divided.Layers.Add(layer, image);
            }

            foreach (var (surface, layers) in skin.Surfaces)
            {
                foreach (string own in Pieces(name, surface).DefaultIfEmpty(surface))
                {
                    divided.Surfaces.Add(own, new SortedDictionary<PaintLayer, PaintImage>(layers));
                }
            }
        }

        foreach (var item in Items)
        {
            var moved = new PaintItem { Kind = item.Kind, Layer = item.Layer, Image = item.Image, Data = item.Data };
            moved.Drawn.AddRange(item.Drawn.SelectMany(d => d.Surface == null ? new[] { d } : Pieces(d.Skin, d.Surface).DefaultIfEmpty(d.Surface).Select(s => d with { Surface = s })));
            plane.Items.Add(moved);
        }

        return plane;
    }
}

/// <summary>One edited skin. ⚠ <paramref name="width"/> and <paramref name="height"/> are the game texture's, never
/// the <c>.BM</c>'s. Three shipped skins have a smaller <c>.BM</c> in one pattern than in the others.</summary>
public sealed class PaintJobSkin(int width, int height)
{
    public int Width { get; } = width;

    public int Height { get; } = height;

    /// <summary>The layers every surface of the skin shows.</summary>
    public SortedDictionary<PaintLayer, PaintImage> Layers { get; } = new();

    /// <summary>The surfaces with a copy of their own, and the layers each lays over the skin's.</summary>
    public SortedDictionary<string, SortedDictionary<PaintLayer, PaintImage>> Surfaces { get; } = new(StringComparer.Ordinal);

    /// <summary>The name of the copy a surface wears: its own, else the one of the tiled surface it is a piece of, else null.</summary>
    public string? CopyOf(string surface) =>
        Surfaces.ContainsKey(surface) ? surface : SkinSurfaces.WholeOf(surface) is { } whole && Surfaces.ContainsKey(whole) ? whole : null;
}

/// <summary>A placed item that stays editable. <see cref="Drawn"/> is all a rebuild needs, so a kind a build
/// does not know still shows and survives a save.</summary>
public sealed class PaintItem
{
    /// <summary>What the item is, in the form of a surface name. Its editor owns the meaning.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>The layer it lies in, any but <see cref="PaintLayer.Erase"/>.</summary>
    public PaintLayer Layer { get; set; } = PaintLayer.Paint;

    /// <summary>The picture it was made from, or null.</summary>
    public PaintImage? Image { get; set; }

    /// <summary>The kind's own fields, a JSON object kept as it came, or null.</summary>
    public JsonElement? Data { get; set; }

    /// <summary>The finished result on each skin or surface it reaches.</summary>
    public List<PaintPiece> Drawn { get; } = new();
}

/// <summary>What an item paints on one skin, or on one surface of it.</summary>
public sealed record PaintPiece(string Skin, string? Surface, PaintImage Image);

/// <summary>
/// One picture of a job, held as its PNG and named by the SHA-256 of that file. Rows are top-down RGBA8
/// with straight alpha. In a layer, red, green and blue are what the painter put down. Alpha is how far
/// that covers the texel below, 0 for a texel never touched.
/// A picture of a job on disk is read from there each time it is asked for.
/// </summary>
public sealed class PaintImage
{
    private readonly Func<byte[]> _read;

    internal PaintImage(int x, int y, int width, int height, string file, Func<byte[]> read)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
        File = file;
        _read = read;
    }

    /// <summary>The left column on the skin's grid at the job's scale.</summary>
    public int X { get; }

    /// <summary>The top row on the skin's grid at the job's scale.</summary>
    public int Y { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>The PNG's SHA-256, lower-case hex, which is its file name.</summary>
    public string File { get; }

    /// <summary>The touched part of a whole layer, or null when no texel has alpha. The colour under alpha 0
    /// is dropped, so nothing the painter did not put down reaches a file.</summary>
    public static PaintImage? Edited(int width, int height, ReadOnlySpan<byte> rgba)
    {
        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (rgba[(((y * width) + x) * 4) + 3] != 0)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = y;
                }
            }
        }

        if (right < 0)
        {
            return null;
        }

        int w = right - left + 1, h = bottom - top + 1;
        var part = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            rgba.Slice((((top + y) * width) + left) * 4, w * 4).CopyTo(part.AsSpan(y * w * 4));
        }

        for (int i = 0; i < part.Length; i += 4)
        {
            if (part[i + 3] == 0)
            {
                part.AsSpan(i, 3).Clear();
            }
        }

        return Packed(left, top, w, h, part);
    }

    /// <summary>A source picture of an item, whole and unchanged.</summary>
    public static PaintImage Picture(int width, int height, ReadOnlySpan<byte> rgba) => Packed(0, 0, width, height, rgba);

    /// <summary>The PNG file. Throws <see cref="InvalidDataException"/> when its bytes are not the ones
    /// <see cref="File"/> names, and an <see cref="IOException"/> when it does not read.</summary>
    public byte[] Png()
    {
        byte[] png = _read();
        return NameOf(png) == File ? png : throw new InvalidDataException($"{File}.png does not hold what its name says");
    }

    /// <summary>The pixels, <see cref="Width"/> x <see cref="Height"/>, or null with a log line when the file is
    /// gone, changed or damaged.</summary>
    public byte[]? Rgba()
    {
        string why = "it does not decode";
        try
        {
            byte[] png = Png();
            if (PngImage.ReadSize(png) == (Width, Height) && PngImage.Decode(png) is { } image)
            {
                return image.Rgba;
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            why = e.Message;
        }

        Log.Warn("world", $"[paint] paint job picture {File}.png left out: {why}");
        return null;
    }

    private static PaintImage Packed(int x, int y, int width, int height, ReadOnlySpan<byte> rgba)
    {
        byte[] png = PngWriter.EncodeRgba(width, height, rgba);
        return new PaintImage(x, y, width, height, NameOf(png), () => png);
    }

    private static string NameOf(byte[] png) => Convert.ToHexString(SHA256.HashData(png)).ToLowerInvariant();
}
