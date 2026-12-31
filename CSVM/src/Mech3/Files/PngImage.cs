using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using CSVM.Extraction;

namespace CSVM.Mech3.Files;

/// <summary>
/// A decoded PNG as a <see cref="TgaImage"/>, engine-free, so the menu screens' art loads and tests
/// off engine the way the hangar's TGA blueprints already do. <c>Decode</c> covers exactly what ships under
/// <c>extracted/rimage</c>: 8 bits per channel, non-interlaced, truecolour with (colour type 6) or
/// without (type 2) an alpha channel. Anything else decodes as null rather than throwing. Menu art is
/// optional by design, and a file this decoder does not cover must not take a screen down.
/// <see cref="DecodeAny"/> takes what other programs write.
/// </summary>
public static class PngImage
{
    /// <summary>The gamma all UI textures are normalized to before their pixels enter a raw RGBA8 path.</summary>
    public const uint UiGamma = 45454;

    private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

    /// <summary>Reads and decodes one file, or null when it is absent or outside the coverage
    /// above. The path is the caller's business (absolute, under the session's data root).</summary>
    public static TgaImage? TryLoad(string path)
    {
        try
        {
            return File.Exists(path) ? Decode(File.ReadAllBytes(path)) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Decodes one PNG, or null for anything outside this decoder's coverage.</summary>
    public static TgaImage? Decode(byte[] png) => Decode(png, any: false);

    /// <summary>Decodes a PNG of any colour type and depth to 8-bit RGBA, or null. The numbers come as they stand, whatever
    /// gamma or profile the file names. ⚠ Every checksum and the end have to be there, so a file still being written
    /// is null. An interlaced one is too.</summary>
    public static TgaImage? DecodeAny(byte[] png) => Decode(png, any: true);

    /// <summary>The size a PNG's header states, from its first 33 bytes, or null where <c>Decode</c>
    /// would answer null for the header. Lets a caller refuse an untrusted file before it decodes.</summary>
    /// <param name="any">True for the headers <see cref="DecodeAny"/> takes.</param>
    public static (int Width, int Height)? ReadSize(ReadOnlySpan<byte> png, bool any = false) =>
        png.Length >= 33 && png[..8].SequenceEqual(Signature) && BinaryPrimitives.ReadInt32BigEndian(png[8..]) == 13
            && png[12..16].SequenceEqual("IHDR"u8) && ReadHeader(png[16..29], any) is { } header
            ? (header.Width, header.Height)
            : null;

    /// <summary>The <c>gAMA</c> chunk's value, or null when the bytes are not a PNG or carry none.</summary>
    public static uint? ReadGamma(byte[] png)
    {
        if (png.Length < Signature.Length + 12)
        {
            return null;
        }

        for (int i = 0; i < Signature.Length; i++)
        {
            if (png[i] != Signature[i])
            {
                return null;
            }
        }

        for (int at = Signature.Length; at + 12 <= png.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            int body = at + 8;
            if (length < 0 || body + length + 4 > png.Length)
            {
                return null;
            }

            string type = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
            if (type == "gAMA" && length == 4)
            {
                return BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(body, length));
            }

            at = body + length + 4;
        }

        return null;
    }

    private static TgaImage? Decode(byte[] png, bool any)
    {
        if (png.Length < Signature.Length + 12)
        {
            return null;
        }

        for (int i = 0; i < Signature.Length; i++)
        {
            if (png[i] != Signature[i])
            {
                return null;
            }
        }

        Header? found = null;
        byte[] palette = Array.Empty<byte>(), clear = Array.Empty<byte>();
        uint gamma = 0;
        bool ended = false;
        var idat = new MemoryStream();
        int at = Signature.Length;
        while (at + 8 <= png.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            string type = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
            int body = at + 8;
            if (length < 0 || length > png.Length - body - 4
                || (any && PngWriter.Crc32(png.AsSpan(at + 4, length + 4)) != BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(body + length))))
            {
                return null;
            }

            if (type == "IHDR")
            {
                // ⚠ Refuse a second header: the caller may have judged the size by the first.
                if (found != null || (found = ReadHeader(png.AsSpan(body, length), any)) == null)
                {
                    return null;
                }
            }
            else if (type == "IDAT")
            {
                idat.Write(png, body, length);
            }
            else if (type == "PLTE" && any)
            {
                palette = png[body..(body + length)];
            }
            else if (type == "tRNS" && any)
            {
                clear = png[body..(body + length)];
            }
            else if (type == "gAMA" && length == 4)
            {
                gamma = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(body, length));
            }
            else if (type == "IEND")
            {
                ended = true;
                break;
            }

            at = body + length + 4;
        }

        if (found is not { } header || (any && !ended) || header.Width > Array.MaxLength / 4 / header.Height || header.Height * (header.Stride + 1L) > Array.MaxLength)
        {
            return null;
        }

        return Unfilter(Inflate(idat, header.Height * (int)(header.Stride + 1)), header, palette, clear, any ? 0 : gamma);
    }

    // IHDR: the five bytes after the dimensions are bit depth, colour type, compression, filter
    // and interlace. Without any, only the one combination the rimage extraction ships is accepted.
    private static Header? ReadHeader(ReadOnlySpan<byte> ihdr, bool any)
    {
        if (ihdr.Length < 13)
        {
            return null;
        }

        int width = BinaryPrimitives.ReadInt32BigEndian(ihdr), height = BinaryPrimitives.ReadInt32BigEndian(ihdr[4..]);
        var (depth, type) = (ihdr[8], ihdr[9]);
        bool known = type switch
        {
            2 or 6 => depth == 8 || (any && depth == 16),
            0 => any && depth is 1 or 2 or 4 or 8 or 16,
            3 => any && depth is 1 or 2 or 4 or 8,
            4 => any && depth is 8 or 16,
            _ => false,
        };
        return known && width > 0 && height > 0 && ihdr[10] == 0 && ihdr[11] == 0 && ihdr[12] == 0 ? new Header(width, height, depth, type) : null;
    }

    // Exactly the bytes the header's size needs, however much more the stream would inflate to.
    private static byte[]? Inflate(MemoryStream idat, int size)
    {
        try
        {
            idat.Position = 0;
            using var zlib = new ZLibStream(idat, CompressionMode.Decompress);
            using var raw = new MemoryStream();
            var chunk = new byte[81920];
            for (int n; raw.Length < size && (n = zlib.Read(chunk, 0, (int)Math.Min(chunk.Length, size - raw.Length))) > 0;)
            {
                raw.Write(chunk, 0, n);
            }

            return raw.ToArray();
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    // Each row is one filter byte then its pixels. The five filters predict a byte from its neighbours.
    // They are (a) the one a pixel before it in the row, (b) the one above it, and (c) the one above (a).
    private static TgaImage? Unfilter(byte[]? raw, Header header, byte[] palette, byte[] clear, uint gamma)
    {
        var (width, height) = (header.Width, header.Height);
        int stride = (int)header.Stride, back = Math.Max(1, header.Channels * header.Depth / 8);
        if (raw == null || raw.Length < (long)height * (stride + 1))
        {
            return null;
        }

        var rgba = new byte[width * height * 4];
        var previous = new byte[stride];
        var row = new byte[stride];
        for (int y = 0; y < height; y++)
        {
            int source = (y * (stride + 1)) + 1;
            int filter = raw[source - 1];
            for (int x = 0; x < stride; x++)
            {
                int a = x >= back ? row[x - back] : 0;
                int b = previous[x];
                int c = x >= back ? previous[x - back] : 0;
                int predicted = filter switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => -1,
                };
                if (predicted < 0)
                {
                    return null;
                }

                row[x] = (byte)(raw[source + x] + predicted);
            }

            var into = rgba.AsSpan(y * width * 4, width * 4);
            if (header is { Depth: 8, Type: 2 or 6 } && clear.Length == 0)
            {
                int channels = header.Channels;
                for (int x = 0; x < width; x++)
                {
                    int o = x * 4;
                    int p = x * channels;
                    into[o] = row[p];
                    into[o + 1] = row[p + 1];
                    into[o + 2] = row[p + 2];
                    into[o + 3] = channels == 4 ? row[p + 3] : (byte)255;
                }
            }
            else if (!Expand(row, header, palette, clear, into))
            {
                return null;
            }

            Array.Copy(row, previous, stride);
        }

        NormalizeGamma(rgba, gamma);
        return TgaImage.FromRgba(width, height, rgba);
    }

    // One row of any kind as 8-bit RGBA. False for an index the palette lacks.
    private static bool Expand(byte[] row, Header header, byte[] palette, byte[] clear, Span<byte> into)
    {
        int channels = header.Channels, depth = header.Depth, most = (1 << depth) - 1;
        int Raw(int i) => depth switch
        {
            8 => row[i],
            16 => (row[i * 2] << 8) | row[(i * 2) + 1],
            _ => (row[i * depth / 8] >> (8 - depth - (i * depth % 8))) & most,
        };
        byte Level(int i) => (byte)(((Raw(i) * 255) + (most / 2)) / most);

        // Without an alpha channel a file may name one colour as the clear one.
        bool Clear(int at)
        {
            bool all = channels is 1 or 3 && clear.Length >= channels * 2;
            for (int c = 0; c < channels && all; c++)
            {
                all = Raw(at + c) == ((clear[c * 2] << 8) | clear[(c * 2) + 1]);
            }

            return all;
        }

        for (int x = 0; x < header.Width; x++)
        {
            int at = x * channels;
            var texel = into.Slice(x * 4, 4);
            if (header.Type == 3)
            {
                int index = Raw(at);
                if ((index * 3) + 3 > palette.Length)
                {
                    return false;
                }

                palette.AsSpan(index * 3, 3).CopyTo(texel);
                texel[3] = index < clear.Length ? clear[index] : (byte)255;
                continue;
            }

            (texel[0], texel[1], texel[2]) = channels < 3 ? (Level(at), Level(at), Level(at)) : (Level(at), Level(at + 1), Level(at + 2));
            texel[3] = channels is 2 or 4 ? Level(at + channels - 1) : Clear(at) ? (byte)0 : (byte)255;
        }

        return true;
    }

    // Godot's Image.LoadFromFile drops PNG gAMA. Board textures instead carry the UI's 0.45454
    // transfer curve, so normalize a file's RGB samples before creating an RGBA8 texture.
    private static void NormalizeGamma(byte[] rgba, uint gamma)
    {
        if (gamma == 0 || gamma == UiGamma)
        {
            return;
        }

        double exponent = gamma / (double)UiGamma;
        for (int p = 0; p < rgba.Length; p += 4)
        {
            for (int channel = 0; channel < 3; channel++)
            {
                rgba[p + channel] = (byte)Math.Min(255,
                    (int)Math.Round(Math.Pow(rgba[p + channel] / 255d, exponent) * 255d));
            }
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int da = Math.Abs(p - a), db = Math.Abs(p - b), dc = Math.Abs(p - c);
        return da <= db && da <= dc ? a : db <= dc ? b : c;
    }

    private readonly record struct Header(int Width, int Height, int Depth, int Type)
    {
        public int Channels => Type switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 };

        // The bytes of a row without its filter.
        public long Stride => (((long)Width * Channels * Depth) + 7) / 8;
    }
}
