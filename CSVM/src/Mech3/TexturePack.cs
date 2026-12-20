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
/// The release build's step that block-compresses CSVM's own ground, city floor and cloud puff pictures. The release ships
/// those in place of their PNGs, and a flight uploads them without a decode. Each becomes a <c>.bc.bin</c> beside its <c>.png.bin</c>.
/// It holds the mip chain with authored levels 1 and 2 in place, as <see cref="TextureArchive.AddGenerated"/> builds it.
/// The generated ground's edge overlays keep their PNG, because the world reads their alpha. Elsewhere alpha takes BC7.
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
        var folders = new[] { (GeneratedWorld.TextureFolder, false), ($"{GeneratedWorld.TextureFolder}/hd", false), (CloudFolder, true) }
            .Concat(DirAccess.GetDirectoriesAt(CityFolder).Select(c => ($"{CityFolder}/{c}/ground", true)));
        foreach (var (folder, alphaToo) in folders)
        {
            var files = DirAccess.GetFilesAt(folder).Where(f => f.EndsWith(Png, StringComparison.Ordinal)).ToHashSet();
            Parallel.ForEach(files.Where(f => !IsLevel(f, files)), file =>
            {
                string stem = file[..^Png.Length], path = $"{folder}/{file}";
                var levels = new[] { 1, 2 }.Select(l => $"{stem}_{l}{Png}").Where(files.Contains).Select(l => $"{folder}/{l}").ToList();
                string target = Path.Combine(outDir, PackedPath(path)["res://".Length..]);
                if (!Fresh(target, levels.Append(path)) && !Pack(path, levels, target, alphaToo))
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

    /// <summary>The cloud puff pictures' folder.</summary>
    public const string CloudFolder = "res://data/cloud_puffs";

    private const string CityFolder = "res://data/city_models";

    /// <summary>Makes <paramref name="images"/> one format, for a texture array: where packed and PNG layers or opaque and
    /// alpha layers meet, the compressed ones are decompressed to RGBA8, as the PNGs decode.</summary>
    public static void Uniform(IReadOnlyList<Image> images)
    {
        if (images.Select(i => i.GetFormat()).Distinct().Count() <= 1)
            return;
        foreach (var image in images)
        {
            if (image.IsCompressed())
                image.Decompress();
            image.Convert(Image.Format.Rgba8);
        }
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
    private static bool Pack(string path, List<string> levels, string target, bool alphaToo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (GeneratedWorld.ReadPng(path) is not { } image)
        {
            GD.PrintErr($"texture pack: {path} does not decode");
            return false;
        }
        bool alpha = image.DetectAlpha() != Image.AlphaMode.None;
        if (alpha && !alphaToo)
        {
            File.WriteAllText(target + ".alpha", string.Empty);
            return false;
        }
        var format = alpha ? Image.Format.Rgba8 : Image.Format.Rgb8;
        image.Convert(format);
        image.GenerateMipmaps();
        byte[] data = image.GetData();
        var used = new List<string>();
        foreach (string levelPath in levels)
        {
            int level = levelPath[^(Png.Length + 1)] - '0';
            // A level of any other size is not this picture's; the box filter's stays, as AddGenerated keeps it.
            if (GeneratedWorld.ReadPng(levelPath) is not { } drawn || drawn.GetWidth() != image.GetWidth() >> level || drawn.GetHeight() != image.GetHeight() >> level)
                continue;
            drawn.Convert(format);
            drawn.GetData().CopyTo(data, image.GetMipmapOffset(level));
            used.Add(levelPath);
        }
        image.SetData(image.GetWidth(), image.GetHeight(), true, format, data);
        // Normal maps and alpha take BC7, as the runtime cache encodes them; opaque colour BC1.
        var mode = alpha || path.EndsWith("_normal" + Png, StringComparison.Ordinal) ? Image.CompressMode.Bptc : Image.CompressMode.S3Tc;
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
