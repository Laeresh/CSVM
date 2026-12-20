using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// The release build's step that block-compresses CSVM's own ground pictures. The release ships those in place of their PNGs,
/// and a flight uploads them without a decode. Each opaque picture becomes a <c>.bc.bin</c> beside its <c>.png.bin</c>.
/// It holds the mip chain with authored levels 1 and 2 in place, as <see cref="TextureArchive.AddGenerated"/> builds it.
/// The edge overlays keep their PNG, because the world reads their alpha.
/// ⚠ Godot's encoder runs in an editor build only, so ExportRelease.ps1 runs this before the export.
/// </summary>
public static class TexturePack
{
    private const string Png = ".png.bin";

    private static ReadOnlySpan<byte> Magic => "CSBC"u8;

    /// <summary>The file form of a compressed <paramref name="image"/>: a 20-byte header, then its blocks with every mip level.</summary>
    public static byte[] Pack(Image image)
    {
        var data = image.GetData();
        var bytes = new byte[20 + data.Length];
        Magic.CopyTo(bytes);
        BitConverter.TryWriteBytes(bytes.AsSpan(4), (int)image.GetFormat());
        BitConverter.TryWriteBytes(bytes.AsSpan(8), image.GetWidth());
        BitConverter.TryWriteBytes(bytes.AsSpan(12), image.GetHeight());
        bytes[16] = (byte)(image.HasMipmaps() ? 1 : 0);
        data.CopyTo(bytes, 20);
        return bytes;
    }

    /// <summary>The image <see cref="Pack"/> wrote into <paramref name="bytes"/>, null for any other file, a PNG included.</summary>
    public static Image? Unpack(byte[] bytes)
    {
        if (bytes.Length < 20 || !bytes.AsSpan(0, 4).SequenceEqual(Magic))
            return null;
        int format = BitConverter.ToInt32(bytes, 4), w = BitConverter.ToInt32(bytes, 8), h = BitConverter.ToInt32(bytes, 12);
        return Image.CreateFromData(w, h, bytes[16] != 0, (Image.Format)format, bytes.AsSpan(20).ToArray());
    }

    /// <summary>The packed copy's path beside the picture <paramref name="pngPath"/> names.</summary>
    public static string PackedPath(string pngPath) =>
        pngPath.EndsWith(Png, StringComparison.Ordinal) ? pngPath[..^Png.Length] + ".bc.bin" : pngPath + ".bc.bin";

    /// <summary>Packs into <paramref name="outDir"/>, mirroring <c>res://</c>, and lists the PNGs the release leaves out in its
    /// <c>replaced.txt</c>. A copy newer than its sources is kept. False when an encode fails.</summary>
    public static bool Run(string outDir)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var replaced = new ConcurrentBag<string>();
        int packed = 0, kept = 0, failed = 0;
        long pngBytes = 0, bcBytes = 0;
        foreach (string folder in new[] { GeneratedWorld.TextureFolder, $"{GeneratedWorld.TextureFolder}/hd" })
        {
            var files = DirAccess.GetFilesAt(folder).Where(f => f.EndsWith(Png, StringComparison.Ordinal)).ToHashSet();
            Parallel.ForEach(files.Where(f => !IsLevel(f, files)), file =>
            {
                string stem = file[..^Png.Length], path = $"{folder}/{file}";
                var levels = new[] { 1, 2 }.Select(l => $"{stem}_{l}{Png}").Where(files.Contains).Select(l => $"{folder}/{l}").ToList();
                string target = Path.Combine(outDir, PackedPath(path)["res://".Length..]);
                if (!Fresh(target, levels.Append(path)) && !Pack(path, levels, target))
                {
                    Interlocked.Increment(ref File.Exists(target + ".alpha") ? ref kept : ref failed);
                    return;
                }
                replaced.Add(path);
                foreach (string level in File.ReadAllLines(target + ".levels"))
                    replaced.Add(level);
                Interlocked.Increment(ref packed);
                Interlocked.Add(ref pngBytes, levels.Append(path).Sum(p => new FileInfo(ProjectSettings.GlobalizePath(p)).Length));
                Interlocked.Add(ref bcBytes, new FileInfo(target).Length);
            });
        }
        File.WriteAllLines(Path.Combine(outDir, "replaced.txt"), replaced.Select(p => p["res://".Length..]).Distinct().Order());
        GD.Print($"texture pack: {packed} packed, {kept} kept as PNG, {failed} failed, {pngBytes / 1048576.0:0.0} MB of PNG -> {bcBytes / 1048576.0:0.0} MB in {watch.Elapsed.TotalSeconds:0.0} s");
        return failed == 0;
    }

    // stem_1 / stem_2 beside a stem: a drawn mip level, packed into its base.
    private static bool IsLevel(string file, HashSet<string> files)
    {
        string stem = file[..^Png.Length];
        return (stem.EndsWith("_1", StringComparison.Ordinal) || stem.EndsWith("_2", StringComparison.Ordinal)) && files.Contains(stem[..^2] + Png);
    }

    private static bool Fresh(string target, IEnumerable<string> sources) =>
        File.Exists(target) && File.Exists(target + ".levels")
        && sources.All(s => File.GetLastWriteTimeUtc(ProjectSettings.GlobalizePath(s)) < File.GetLastWriteTimeUtc(target));

    // Builds and writes one packed copy and its .levels list, the drawn levels it took in. False where it stays PNG or failed.
    private static bool Pack(string path, List<string> levels, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (GeneratedWorld.ReadPng(path) is not { } image)
        {
            GD.PrintErr($"texture pack: {path} does not decode");
            return false;
        }
        if (image.DetectAlpha() != Image.AlphaMode.None)
        {
            File.WriteAllText(target + ".alpha", string.Empty);
            return false;
        }
        image.Convert(Image.Format.Rgb8);
        image.GenerateMipmaps();
        byte[] data = image.GetData();
        var used = new List<string>();
        foreach (string levelPath in levels)
        {
            int level = levelPath[^(Png.Length + 1)] - '0';
            // A level of any other size is not this picture's; the box filter's stays, as AddGenerated keeps it.
            if (GeneratedWorld.ReadPng(levelPath) is not { } drawn || drawn.GetWidth() != image.GetWidth() >> level || drawn.GetHeight() != image.GetHeight() >> level)
                continue;
            drawn.Convert(Image.Format.Rgb8);
            drawn.GetData().CopyTo(data, image.GetMipmapOffset(level));
            used.Add(levelPath);
        }
        image.SetData(image.GetWidth(), image.GetHeight(), true, Image.Format.Rgb8, data);
        // Normal maps take BC7, as the runtime cache encodes them; the colour BC1.
        var mode = path.EndsWith("_normal" + Png, StringComparison.Ordinal) ? Image.CompressMode.Bptc : Image.CompressMode.S3Tc;
        if (image.Compress(mode, Image.CompressSource.Generic) != Error.Ok)
        {
            GD.PrintErr($"texture pack: {path} does not compress (an export build has no encoder)");
            return false;
        }
        File.WriteAllBytes(target, Pack(image));
        File.WriteAllLines(target + ".levels", used);
        return true;
    }
}
