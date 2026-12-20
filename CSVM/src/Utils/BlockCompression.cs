using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using Godot;

namespace CSVM.Utils;

/// <summary>
/// Prototype: block-compresses colour textures before upload, BC1 when opaque and BC7 with alpha.
/// Each result is cached by its pixels' hash under the user folder, so a texture is compressed once.
/// On with <c>CSVM_BC_TEXTURES=1</c>.
/// shortcut: Image.Compress is editor-build only (ERR_UNAVAILABLE in an export), a release needs a managed encoder.
/// </summary>
public static class BlockCompression
{
    /// <summary>Whether colour textures are compressed.</summary>
    public static readonly bool On = System.Environment.GetEnvironmentVariable("CSVM_BC_TEXTURES") == "1";

    private static long _textures, _hits, _ticks, _rawBytes, _blockBytes;

    private static string Folder => Path.Combine(UserData.Root, "cache", "bc");

    /// <summary>True for the formats <see cref="Apply"/> produces.</summary>
    public static bool IsBlock(Image.Format format) =>
        format is Image.Format.Dxt1 or Image.Format.Dxt5 or Image.Format.BptcRgba;

    /// <summary><paramref name="image"/> block-compressed, or unchanged where that cannot apply.
    /// <paramref name="like"/> names the block format to match. <paramref name="fine"/> takes BC7 for an opaque normal map.</summary>
    public static Image Apply(Image image, Image.Format? like = null, bool fine = false)
    {
        var format = image.GetFormat();
        if ((!On && like == null) || format is not (Image.Format.Rgb8 or Image.Format.Rgba8)
            || image.GetWidth() < 4 || image.GetHeight() < 4)
        {
            return image;
        }

        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        bool alpha = like is { } l ? l != Image.Format.Dxt1 : image.DetectAlpha() != Image.AlphaMode.None;
        var mode = (alpha && like != Image.Format.Dxt5) || (fine && like == null) ? Image.CompressMode.Bptc : Image.CompressMode.S3Tc;
        image.Convert(alpha ? Image.Format.Rgba8 : Image.Format.Rgb8);
        long raw = image.GetData().Length;
        string path = Path.Combine(Folder, $"{Key(image, mode)}.bin");
        Image result;
        if (Read(path) is { } cached)
        {
            Interlocked.Increment(ref _hits);
            image.Dispose();
            result = cached;
        }
        else
        {
            if (image.Compress(mode, Image.CompressSource.Generic) != Error.Ok)
            {
                return image;
            }
            Write(path, image);
            result = image;
        }

        Interlocked.Add(ref _ticks, System.Diagnostics.Stopwatch.GetTimestamp() - start);
        Interlocked.Add(ref _rawBytes, raw);
        Interlocked.Add(ref _blockBytes, result.GetData().Length);
        if (Interlocked.Increment(ref _textures) % 100 == 0)
        {
            Log.Info("bc", $"{Summary()}");
        }
        return result;
    }

    /// <summary>The running totals: textures, cache hits, time, and bytes before and after.</summary>
    public static string Summary() =>
        $"block compression: {_textures} textures ({_hits} cached) in {_ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0} ms, {_rawBytes / 1048576.0:0.0} MB -> {_blockBytes / 1048576.0:0.0} MB";

    private static string Key(Image image, Image.CompressMode mode)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(BitConverter.GetBytes(image.GetWidth() * 31 + image.GetHeight()));
        hash.AppendData(new[] { (byte)image.GetFormat(), (byte)mode, (byte)(image.HasMipmaps() ? 1 : 0) });
        hash.AppendData(image.GetData());
        return Convert.ToHexString(hash.GetHashAndReset(), 0, 16);
    }

    private static Image? Read(string path)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            int format = BitConverter.ToInt32(bytes, 0), w = BitConverter.ToInt32(bytes, 4), h = BitConverter.ToInt32(bytes, 8);
            bool mips = bytes[12] != 0;
            return Image.CreateFromData(w, h, mips, (Image.Format)format, bytes.AsSpan(16).ToArray());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static void Write(string path, Image image)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var data = image.GetData();
            var bytes = new byte[16 + data.Length];
            BitConverter.TryWriteBytes(bytes.AsSpan(0), (int)image.GetFormat());
            BitConverter.TryWriteBytes(bytes.AsSpan(4), image.GetWidth());
            BitConverter.TryWriteBytes(bytes.AsSpan(8), image.GetHeight());
            bytes[12] = (byte)(image.HasMipmaps() ? 1 : 0);
            data.CopyTo(bytes, 16);
            string temp = $"{path}.{System.Environment.CurrentManagedThreadId}.tmp";
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
        }
        catch (IOException)
        {
            // An unwritable cache only costs the next run a compress.
        }
    }
}
