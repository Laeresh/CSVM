using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Utils;

namespace CSVM.Mech3.Paint;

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

    /// <summary>1, 2 or 4: the painted texels along each side of one original texel, for a skin without a scale of its own.</summary>
    public int Scale { get; set; } = 4;

    /// <summary>The career factions the job repaints in the game of whoever has it, by the faction table's ids. An id the
    /// table lacks stays and does nothing.</summary>
    public SortedDictionary<string, PaintJobFaction> Factions { get; set; } = new(StringComparer.Ordinal);

    /// <summary>The planes the job covers, by model node (<c>player_pfighter</c>).</summary>
    public SortedDictionary<string, PaintJobPlane> Planes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The scales a skin may have of its own: 8 makes small text readable where 4 blurs it.</summary>
    public static bool IsSkinScale(int scale) => scale is 1 or 2 or 4 or 8;

    /// <summary>The painted texels along each side of one original texel on <paramref name="skin"/>, or the job's where it is
    /// null or has none of its own.</summary>
    public int ScaleOf(PaintJobSkin? skin) => skin?.Scale ?? Scale;
}

/// <summary>What a faction wears a job in: three colours and the nose, tail and wing decal, each null for the job's own.</summary>
public sealed record PaintJobFaction(byte[][]? Colors = null, int[]? Decals = null);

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
            var divided = plane.Skins[name] = new PaintJobSkin(skin.Width, skin.Height) { Layout = skin.Layout, Scale = skin.Scale };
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
            plane.Items.Add(item.With(item.Drawn.SelectMany(d => d.Surface == null ? new[] { d } : Pieces(d.Skin, d.Surface).DefaultIfEmpty(d.Surface).Select(s => d with { Surface = s }))));
        }

        return plane;
    }

    /// <summary>The plane with <paramref name="skin"/> moved from scale <paramref name="from"/> to <paramref name="to"/>. Its
    /// layers and every piece on it are resampled (<see cref="PaintImage.Rescaled"/>). An item placed on its texels keeps its
    /// size there, and one seen from a view keeps its place. The skin follows <paramref name="jobScale"/> where that is the same.</summary>
    public PaintJobPlane Rescaled(string skin, int from, int to, int jobScale)
    {
        bool On(string name) => string.Equals(name, skin, StringComparison.OrdinalIgnoreCase);
        var plane = new PaintJobPlane { Base = Base, Blank = Blank };
        foreach (var (name, was) in Skins)
        {
            if (!On(name))
            {
                plane.Skins.Add(name, was);
                continue;
            }

            var now = plane.Skins[name] = new PaintJobSkin(was.Width, was.Height) { Layout = was.Layout, Scale = to == jobScale ? null : to };
            foreach (var (layer, image) in was.Layers)
            {
                now.Layers.Add(layer, image.Rescaled(from, to));
            }

            foreach (var (surface, layers) in was.Surfaces)
            {
                now.Surfaces.Add(surface, new SortedDictionary<PaintLayer, PaintImage>(layers.ToDictionary(l => l.Key, l => l.Value.Rescaled(from, to))));
            }
        }

        float times = (float)to / from;
        foreach (var item in Items)
        {
            var drawn = item.Drawn.Select(d => On(d.Skin) ? d with { Image = d.Image.Rescaled(from, to) } : d).ToList();
            plane.Items.Add(PaintPlacing.Read(item) is { View: null } placed && On(placed.On.Skin)
                ? (placed with { At = placed.At * times, Size = placed.Size * times, Width = Math.Max(1, (int)MathF.Round(placed.Width * times)) }).Write(drawn)
                : item.With(drawn));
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

    /// <summary>Where the skin lies on the model it was painted on, or null for the original game's layout.</summary>
    public PaintLayout? Layout { get; set; }

    /// <summary>The skin's own scale (<see cref="PaintJob.IsSkinScale"/>), or null for the job's.</summary>
    public int? Scale { get; set; }

    /// <summary>The layers every surface of the skin shows.</summary>
    public SortedDictionary<PaintLayer, PaintImage> Layers { get; } = new();

    /// <summary>The surfaces with a copy of their own, and the layers each lays over the skin's.</summary>
    public SortedDictionary<string, SortedDictionary<PaintLayer, PaintImage>> Surfaces { get; } = new(StringComparer.Ordinal);

    /// <summary>The name of the copy a surface wears: its own, else the one of the tiled surface it is a piece of, else null.</summary>
    public string? CopyOf(string surface) =>
        Surfaces.ContainsKey(surface) ? surface : SkinSurfaces.WholeOf(surface) is { } whole && Surfaces.ContainsKey(whole) ? whole : null;
}

/// <summary>A placed item that stays editable. <see cref="Drawn"/> is all a rebuild needs, so a kind a build
/// does not know still shows and survives a save. ⚠ Never change one that a <see cref="PaintDocument"/> holds: its undo
/// steps hold the same one.</summary>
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

    /// <summary>The same item with other pieces.</summary>
    public PaintItem With(IEnumerable<PaintPiece> drawn)
    {
        var item = new PaintItem { Kind = Kind, Layer = Layer, Image = Image, Data = Data };
        item.Drawn.AddRange(drawn);
        return item;
    }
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
    private readonly Lazy<string> _file;
    private readonly byte[]? _rgba;

    internal PaintImage(int x, int y, int width, int height, string file, Func<byte[]> read)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
        _file = new Lazy<string>(file);
        _read = read;
    }

    // One that becomes a PNG when somebody asks for that.
    private PaintImage(PaintArea at, byte[] rgba)
    {
        (X, Y, Width, Height, _rgba) = (at.X, at.Y, at.Width, at.Height, rgba);
        var png = new Lazy<byte[]>(() => PngWriter.EncodeRgba(at.Width, at.Height, rgba));
        _file = new Lazy<string>(() => NameOf(png.Value));
        _read = () => png.Value;
    }

    /// <summary>The left column on the skin's grid at its scale.</summary>
    public int X { get; }

    /// <summary>The top row on the skin's grid at its scale.</summary>
    public int Y { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>The PNG's SHA-256, lower-case hex, which is its file name.</summary>
    public string File => _file.Value;

    /// <summary>The touched part of a whole layer, or null when no texel has alpha. The colour under alpha 0
    /// is dropped, so nothing the painter did not put down reaches a file.</summary>
    public static PaintImage? Edited(int width, int height, ReadOnlySpan<byte> rgba) =>
        Cut(width, height, rgba) is var (area, part) ? Packed(area.X, area.Y, area.Width, area.Height, part) : null;

    /// <summary>A source picture of an item, whole and unchanged.</summary>
    public static PaintImage Picture(int width, int height, ReadOnlySpan<byte> rgba) => new(new PaintArea(0, 0, width, height), rgba.ToArray());

    /// <summary>The PNG file. Throws <see cref="InvalidDataException"/> when its bytes are not the ones
    /// <see cref="File"/> names, and an <see cref="IOException"/> when it does not read.</summary>
    public byte[] Png()
    {
        byte[] png = _read();
        return _rgba != null || NameOf(png) == File ? png : throw new InvalidDataException($"{File}.png does not hold what its name says");
    }

    /// <summary>The pixels, <see cref="Width"/> x <see cref="Height"/>, never to be changed, or null with a log line when the
    /// file is gone, changed or damaged.</summary>
    public byte[]? Rgba()
    {
        if (_rgba != null)
        {
            return _rgba;
        }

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

    /// <summary><see cref="Edited"/> for what an item draws on the part <paramref name="at"/> of a skin. It is packed as a PNG
    /// only when a file wants it, by the thread that writes that.</summary>
    internal static PaintImage? Drawn(PaintArea at, ReadOnlySpan<byte> rgba) =>
        Cut(at.Width, at.Height, rgba) is var (area, part) ? new PaintImage(area with { X = area.X + at.X, Y = area.Y + at.Y }, part) : null;

    /// <summary>The same picture on a skin's grid at scale <paramref name="to"/> where it lay at <paramref name="from"/>, both
    /// <see cref="PaintJob.IsSkinScale"/>. Up, each texel becomes a square of them. Down, a texel is the mean of those it
    /// covers, each colour weighted by its alpha. Throws <see cref="InvalidDataException"/> when the picture does not read.</summary>
    internal PaintImage Rescaled(int from, int to)
    {
        byte[] rgba = Rgba() ?? throw new InvalidDataException($"{File}.png does not read");
        if (to >= from)
        {
            int f = to / from, w = Width * f, h = Height * f;
            var up = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    rgba.AsSpan((((y / f) * Width) + (x / f)) * 4, 4).CopyTo(up.AsSpan(((y * w) + x) * 4));
                }
            }

            return Packed(X * f, Y * f, w, h, up);
        }

        int d = from / to, left = X / d, top = Y / d, right = (X + Width + d - 1) / d, bottom = (Y + Height + d - 1) / d;
        int dw = right - left, dh = bottom - top;
        var down = new byte[dw * dh * 4];
        for (int y = 0; y < dh; y++)
        {
            for (int x = 0; x < dw; x++)
            {
                long r = 0, g = 0, b = 0, a = 0;
                for (int sy = Math.Max((top + y) * d, Y); sy < Math.Min((top + y + 1) * d, Y + Height); sy++)
                {
                    for (int sx = Math.Max((left + x) * d, X); sx < Math.Min((left + x + 1) * d, X + Width); sx++)
                    {
                        int at = (((sy - Y) * Width) + sx - X) * 4, weight = rgba[at + 3];
                        (r, g, b, a) = (r + (rgba[at] * weight), g + (rgba[at + 1] * weight), b + (rgba[at + 2] * weight), a + weight);
                    }
                }

                if (a > 0)
                {
                    int put = ((y * dw) + x) * 4;
                    (down[put], down[put + 1], down[put + 2], down[put + 3]) = ((byte)((r + (a / 2)) / a), (byte)((g + (a / 2)) / a), (byte)((b + (a / 2)) / a), (byte)((a + (d * d / 2)) / (d * d)));
                }
            }
        }

        return Packed(left, top, dw, dh, down);
    }

    private static (PaintArea Area, byte[] Part)? Cut(int width, int height, ReadOnlySpan<byte> rgba)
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

        return (new PaintArea(left, top, w, h), part);
    }

    private static PaintImage Packed(int x, int y, int width, int height, ReadOnlySpan<byte> rgba)
    {
        byte[] png = PngWriter.EncodeRgba(width, height, rgba);
        return new PaintImage(x, y, width, height, NameOf(png), () => png);
    }

    private static string NameOf(byte[] png) => Convert.ToHexString(SHA256.HashData(png)).ToLowerInvariant();
}
