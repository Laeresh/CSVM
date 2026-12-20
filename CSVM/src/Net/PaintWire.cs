using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using CSVM.Extraction;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Net;

/// <summary>
/// A paint job zip as it crosses a link: each picture as lossless WebP where that is smaller, about 40% of the PNG.
/// The receiver writes each back to the exact PNG its name hashes, so <see cref="ReceivedPaint"/> checks the job unchanged.
/// ⚠ A picture goes as WebP only where this build writes its PNG back byte for byte, so its name still proves it.
/// </summary>
internal static class PaintWire
{
    private const string Png = ".png";
    private const string Webp = ".webp";

    /// <summary>The job zip <paramref name="zip"/> for the wire. A picture that would not come back exact stays PNG.</summary>
    public static byte[] Shrink(byte[] zip)
    {
        try
        {
            return Rewrite(zip, (name, bytes) => name.EndsWith(Png, StringComparison.Ordinal) && ToWebp(bytes) is { } webp
                ? (name[..^Png.Length] + Webp, webp) : (name, bytes));
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            return zip;
        }
    }

    /// <summary>The job zip the store takes for the wire bytes <paramref name="wire"/>. Null, logged, where a picture does
    /// not read or the WebP pictures hold over <paramref name="maxTexels"/> together.</summary>
    public static byte[]? Expand(byte[] wire, int maxTexels)
    {
        long texels = 0;
        try
        {
            return Rewrite(wire, (name, bytes) =>
            {
                if (!name.EndsWith(Webp, StringComparison.Ordinal))
                    return (name, bytes);
                // ⚠ The size is read off the header before a decode, so a stranger's file cannot ask for a huge picture.
                var (w, h) = LosslessSize(bytes) ?? throw new InvalidDataException($"{name} is no lossless WebP");
                texels += (long)w * h;
                if (texels > maxTexels)
                    throw new InvalidDataException($"its pictures hold over {maxTexels} texels");
                var image = new Image();
                if (image.LoadWebpFromBuffer(bytes) != Error.Ok || image.GetWidth() != w || image.GetHeight() != h)
                    throw new InvalidDataException($"{name} does not decode");
                image.Convert(Image.Format.Rgba8);
                return (name[..^Webp.Length] + Png, PngWriter.EncodeRgba(w, h, image.GetData()));
            });
        }
        catch (Exception e)
        {
            // Any failure: the zip reader names no closed list of what hostile bytes make it throw.
            Log.Warn("core", $"net: a received paint job does not unpack: {e.Message}");
            return null;
        }
    }

    /// <summary>The width and height a simple lossless WebP (RIFF, WEBP, VP8L) declares, null for any other file.</summary>
    internal static (int Width, int Height)? LosslessSize(ReadOnlySpan<byte> webp)
    {
        if (webp.Length < 25 || !webp[..4].SequenceEqual("RIFF"u8) || !webp[8..12].SequenceEqual("WEBP"u8)
            || !webp[12..16].SequenceEqual("VP8L"u8) || webp[20] != 0x2F)
            return null;
        uint bits = BitConverter.ToUInt32(webp[21..25]);
        return ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
    }

    // The WebP of a picture whose PNG this build writes back exact from its pixels, where it is smaller; else null.
    private static byte[]? ToWebp(byte[] png)
    {
        var image = new Image();
        if (image.LoadPngFromBuffer(png) != Error.Ok || image.GetFormat() != Image.Format.Rgba8)
            return null;
        byte[] rgba = image.GetData();
        int w = image.GetWidth(), h = image.GetHeight();
        if (!PngWriter.EncodeRgba(w, h, rgba).AsSpan().SequenceEqual(png))
            return null;
        byte[] webp = image.SaveWebpToBuffer(lossy: false);
        var back = new Image();
        bool exact = back.LoadWebpFromBuffer(webp) == Error.Ok && back.GetFormat() == Image.Format.Rgba8 && back.GetData().AsSpan().SequenceEqual(rgba);
        return exact && webp.Length < png.Length ? webp : null;
    }

    // A new zip of every entry of zip, renamed and replaced by change. Pictures are stored, the definition deflated.
    private static byte[] Rewrite(byte[] zip, Func<string, byte[], (string Name, byte[] Bytes)> change)
    {
        using var source = new ZipArchive(new MemoryStream(zip, writable: false));
        using var output = new MemoryStream();
        using (var target = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in source.Entries)
            {
                var (name, bytes) = change(entry.FullName, Read(entry));
                if (!names.Add(name))
                    throw new InvalidDataException($"{name} is in it twice");
                bool picture = name.EndsWith(Png, StringComparison.Ordinal) || name.EndsWith(Webp, StringComparison.Ordinal);
                using var stream = target.CreateEntry(name, picture ? CompressionLevel.NoCompression : CompressionLevel.Optimal).Open();
                stream.Write(bytes);
            }
        }
        return output.ToArray();
    }

    // An entry's bytes, refused past the most a whole job may hold, whatever its header claims.
    private static byte[] Read(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var bytes = new MemoryStream();
        var buffer = new byte[81920];
        int n;
        while ((n = stream.Read(buffer)) > 0)
        {
            if (bytes.Length + n > ReceivedPaint.MaxBytes)
                throw new InvalidDataException($"{entry.FullName} is over {ReceivedPaint.MaxBytes} bytes");
            bytes.Write(buffer, 0, n);
        }
        return bytes.ToArray();
    }
}
