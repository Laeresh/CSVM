using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The pictures of placed items. <c>Import</c> is the one way for a picture the player brings, and it trusts none.
/// The file's and the picture's size are checked before anything is decoded. Nothing keeps the file's name.
/// <see cref="Letters"/> draws a text, so that an item never needs its font again.
/// </summary>
internal static class PaintArt
{
    /// <summary>The longest side an item's picture keeps. A larger one is made smaller.</summary>
    public const int Longest = 2048;

    private const int MostBytes = 64 * 1024 * 1024;
    private const int MostSide = 16384;
    private const int MostPixels = 64 * 1024 * 1024;
    private const int LetterSize = 160;

    // ⚠ Only fonts that ship with the game and whose licence allows it. A job keeps the name.
    private static readonly (string Name, Func<Font> Load)[] Faces =
    {
        ("Libre Baskerville", () => new FontFile { Data = Godot.FileAccess.GetFileAsBytes("res://data/librebaskerville.ttf.bin") }),
        ("Open Sans", () => ThemeDB.FallbackFont),
    };

    private static readonly Dictionary<string, Font> Loaded = new();

    /// <summary>The names of the fonts a text can have.</summary>
    public static IReadOnlyList<string> Fonts { get; } = Array.ConvertAll(Faces, f => f.Name);

    /// <summary>The picture in a PNG or JPG file. Throws an <see cref="InvalidDataException"/> with the player's message for
    /// one it refuses, and an <see cref="IOException"/> where the file does not read.</summary>
    public static PaintImage Import(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MostBytes)
        {
            throw new InvalidDataException(Lines.Text("paint.big_image"));
        }

        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return Import(bytes);
    }

    /// <inheritdoc cref="Import(string)"/>
    public static PaintImage Import(byte[] bytes)
    {
        var png = PngSize(bytes);
        if ((png ?? JpegSize(bytes)) is not var (width, height))
        {
            throw new InvalidDataException(Lines.Text("paint.bad_image"));
        }

        Check(width, height);
        var image = new Image();
        var error = png != null ? image.LoadPngFromBuffer(bytes) : image.LoadJpgFromBuffer(bytes);
        return error == Error.Ok ? Of(image) : throw new InvalidDataException(Lines.Text("paint.bad_image"));
    }

    /// <summary>The same for a picture that is decoded already, as the clipboard gives it.</summary>
    public static PaintImage Of(Image image)
    {
        if (image.IsEmpty())
        {
            throw new InvalidDataException(Lines.Text("paint.bad_image"));
        }

        Check(image.GetWidth(), image.GetHeight());
        if (image.IsCompressed() && image.Decompress() != Error.Ok)
        {
            throw new InvalidDataException(Lines.Text("paint.bad_image"));
        }

        image.ClearMipmaps();
        image.Convert(Image.Format.Rgba8);
        int longest = Math.Max(image.GetWidth(), image.GetHeight());
        if (longest > Longest)
        {
            image.Resize(Math.Max(1, image.GetWidth() * Longest / longest), Math.Max(1, image.GetHeight() * Longest / longest), Image.Interpolation.Lanczos);
        }

        return PaintImage.Picture(image.GetWidth(), image.GetHeight(), image.GetData());
    }

    /// <summary>A line of text as white letters on nothing, one line high whatever the letters are. Null for a font this build
    /// lacks, and for a text without a letter to see.</summary>
    public static PaintImage? Letters(string text, string font)
    {
        int face = Array.FindIndex(Faces, f => f.Name == font);
        if (face < 0 || string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (!Loaded.TryGetValue(font, out var letters))
        {
            Loaded.Add(font, letters = Faces[face].Load());
        }

        int size = LetterSize;
        float wide = letters.GetStringSize(text, HorizontalAlignment.Left, -1f, size).X;
        if (wide > Longest - LetterSize)
        {
            size = Math.Max(8, (int)(size * (Longest - LetterSize) / wide));
        }

        // The edge leaves room for letters that lean out of their own width.
        using var line = new TextLine();
        line.AddString(text, letters, size);
        int edge = size / 4, width = Mathf.CeilToInt(line.GetLineWidth()) + (2 * edge), height = Mathf.CeilToInt(line.GetLineAscent() + line.GetLineDescent());
        if (width > PaintJobFile.MaxSide || height < 1)
        {
            return null;
        }

        var rgba = new byte[width * height * 4];
        var server = TextServerManager.GetPrimaryInterface();
        var pen = new Vector2(edge, line.GetLineAscent());
        var pages = new Dictionary<(Rid, long), Image>();
        foreach (var glyph in server.ShapedTextGetGlyphs(line.GetRid()))
        {
            var own = glyph["font_rid"].AsRid();
            long index = glyph["index"].AsInt64();
            var at = pen + glyph["offset"].AsVector2();
            if (own.IsValid && index != 0)
            {
                var sized = new Vector2I(glyph["font_size"].AsInt32(), 0);
                var from = server.FontGetGlyphUVRect(own, sized, index);
                long page = server.FontGetGlyphTextureIdx(own, sized, index);
                if (page >= 0 && from.Size is { X: > 0f, Y: > 0f })
                {
                    if (!pages.TryGetValue((own, page), out var atlas))
                    {
                        pages.Add((own, page), atlas = server.FontGetTextureImage(own, sized, page));
                    }

                    Stamp(rgba, width, height, atlas, from, at + server.FontGetGlyphOffset(own, sized, index));
                }
            }

            pen.X += glyph["advance"].AsSingle() * Math.Max(1, glyph["repeat"].AsInt32());
        }

        return rgba.AsSpan().ContainsAnyExcept((byte)0) ? PaintImage.Picture(width, height, rgba) : null;
    }

    /// <summary>A small picture of <paramref name="image"/> in a square, for the list, or null where it does not read.</summary>
    public static ImageTexture? Thumb(PaintImage image, int side)
    {
        if (PaintRaster.Of(image) is not { } raster)
        {
            return null;
        }

        var size = new Vector2(image.Width, image.Height) * side / Math.Max(image.Width, image.Height);
        size = size.Max(Vector2.One);
        float span = raster.Span(size);
        var rgba = new byte[side * side * 4];
        for (int i = 0; i < side * side; i++)
        {
            var on = ((new Vector2(i % side, i / side) + new Vector2(0.5f, 0.5f) - (new Vector2(side, side) / 2f)) / size) + new Vector2(0.5f, 0.5f);
            if (on is { X: >= 0f and <= 1f, Y: >= 0f and <= 1f })
            {
                (rgba[i * 4], rgba[(i * 4) + 1], rgba[(i * 4) + 2], rgba[(i * 4) + 3]) = raster.At(on.X, on.Y, span);
            }
        }

        return TextureUpload.Create(side, side, Image.Format.Rgba8, rgba);
    }

    /// <summary>The size a JPEG's frame header states, or null where it has none.</summary>
    internal static (int Width, int Height)? JpegSize(byte[] bytes)
    {
        if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8)
        {
            return null;
        }

        for (int at = 2; at + 9 < bytes.Length;)
        {
            int marker = bytes[at + 1];
            if (bytes[at] != 0xFF || marker is 0xD9 or 0xDA)
            {
                return null;
            }

            if (marker == 0xFF)
            {
                at++;
                continue;
            }

            // The markers without a length.
            if (marker is 0x01 or (>= 0xD0 and <= 0xD8))
            {
                at += 2;
                continue;
            }

            // Every frame header but the Huffman tables, the arithmetic ones and the reserved marker between them.
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                int height = (bytes[at + 5] << 8) | bytes[at + 6], width = (bytes[at + 7] << 8) | bytes[at + 8];
                return width > 0 && height > 0 ? (width, height) : null;
            }

            int length = (bytes[at + 2] << 8) | bytes[at + 3];
            if (length < 2)
            {
                return null;
            }

            at += 2 + length;
        }

        return null;
    }

    // Any kind of PNG, where PngImage reads only the ones the game writes.
    private static (int Width, int Height)? PngSize(byte[] bytes) =>
        bytes.Length >= 24 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) && bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8)
            ? (BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20))) : null;

    private static void Check(int width, int height)
    {
        if (width < 1 || height < 1 || Math.Max(width, height) > MostSide || (long)width * height > MostPixels)
        {
            throw new InvalidDataException(Lines.Text("paint.big_image"));
        }
    }

    // One letter from the font's own picture, whose alpha is how far it covers a pixel. Letters may overlap.
    private static void Stamp(byte[] rgba, int width, int height, Image atlas, Rect2 from, Vector2 at)
    {
        int left = Mathf.RoundToInt(at.X), top = Mathf.RoundToInt(at.Y);
        for (int y = 0; y < (int)from.Size.Y; y++)
        {
            for (int x = 0; x < (int)from.Size.X; x++)
            {
                int px = left + x, py = top + y;
                byte alpha = (byte)atlas.GetPixel((int)from.Position.X + x, (int)from.Position.Y + y).A8;
                if (alpha > 0 && px >= 0 && px < width && py >= 0 && py < height)
                {
                    int to = ((py * width) + px) * 4;
                    rgba.AsSpan(to, 3).Fill(255);
                    rgba[to + 3] = Math.Max(rgba[to + 3], alpha);
                }
            }
        }
    }
}
