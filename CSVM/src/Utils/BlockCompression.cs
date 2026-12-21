using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using Godot;

namespace CSVM.Utils;

/// <summary>
/// Prototype: block-compresses colour textures before upload, BC1 when opaque and BC7 with alpha.
/// Each result is cached by its pixels' hash under the user folder, so a texture is compressed once.
/// On by <see cref="TextureCompressionSetting"/>; <c>CSVM_BC_TEXTURES=1</c> or <c>0</c> beats it. Godot's own Image.Compress is
/// editor-build only, so an export encodes with the native csvm_bc library, or BCnEncoder.Net without it.
/// <c>CSVM_BC_ENCODER=managed</c> takes that path in the editor. <c>CSVM_BC_MEASURE=1</c> runs both, uncached, and logs time and PSNR.
/// </summary>
public static class BlockCompression
{
    private static readonly bool? Forced = System.Environment.GetEnvironmentVariable("CSVM_BC_TEXTURES") switch { "1" => true, "0" => false, _ => null };

    private static readonly Lazy<bool> ManagedChoice = new(static () =>
        System.Environment.GetEnvironmentVariable("CSVM_BC_ENCODER") == "managed" || !OS.HasFeature("editor"));

    private static readonly bool Measure = System.Environment.GetEnvironmentVariable("CSVM_BC_MEASURE") == "1";

    // Guards measure mode's totals below.
    private static readonly object MeasureLock = new();

    // A flight's misses encode on threads of their own, a quarter of the cores, so the pool the build loads on stays free.
    private static readonly System.Collections.Concurrent.BlockingCollection<Action> Queue = StartWorkers();

    // bc7enc_rdo through native/csvm_bc, which a release ships beside the executable; CSVM_BC_NATIVE names another copy.
    private static readonly Lazy<NativeEncode?> NativeEncoder = new(static () =>
    {
        // macOS keeps BCnEncoder: no dylib is built or signed for it.
        if (OperatingSystem.IsMacOS() || System.Environment.GetEnvironmentVariable("CSVM_BC_NATIVE") is "0")
        {
            return null;
        }

        string file = OperatingSystem.IsWindows() ? "csvm_bc.dll" : "libcsvm_bc.so";
        foreach (string? path in new[] { System.Environment.GetEnvironmentVariable("CSVM_BC_NATIVE"), Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath()) ?? "", file) })
        {
            if (!string.IsNullOrEmpty(path) && System.Runtime.InteropServices.NativeLibrary.TryLoad(path, out IntPtr lib)
                && System.Runtime.InteropServices.NativeLibrary.TryGetExport(lib, "csvm_bc_encode", out IntPtr fn))
            {
                Log.Info("world", $"block compression: native encoder {path}");
                return System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer<NativeEncode>(fn);
            }
        }

        return null;
    });

    private static readonly int Bc1Level = int.TryParse(System.Environment.GetEnvironmentVariable("CSVM_BC1_LEVEL"), out int l1) ? l1 : 10;
    private static readonly int Bc7Uber = int.TryParse(System.Environment.GetEnvironmentVariable("CSVM_BC7_UBER"), out int u) ? u : 0;

    // Each named image's identity, until it is compressed or collected.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Image, string> Names = new();

    private static long _textures, _hits, _indexed, _ticks, _rawBytes, _blockBytes;

    // Measure mode's totals: each encoder's time, its summed PSNR, and the textures both encoded.
    private static long _godotTicks, _managedTicks, _measured;
    private static double _godotPsnr, _managedPsnr;

    private static volatile bool _stopping;
    private static int _inFlight;

    [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.Cdecl)]
    private delegate int NativeEncode(int format, int level, byte[] rgba, int w, int h, byte[] output);

    /// <summary>Whether colour textures are compressed.</summary>
    public static bool On => Forced ?? (!Suspended && TextureCompressionSetting.Word == TextureCompressionSetting.On);

    /// <summary>Set by a test run, whose isolated user folder starts every run with an empty cache.</summary>
    public static bool Suspended { get; set; }

    /// <summary>Whether BCnEncoder.Net encodes in place of Godot's Image.Compress.</summary>
    public static bool Managed => ManagedChoice.Value;

    private static string Folder => Path.Combine(UserData.Root, "cache", "bc");

    private static ReadOnlySpan<byte> Magic => "CSBC"u8;

    /// <summary>Runs <paramref name="job"/> on an encode thread.</summary>
    public static void Defer(Action job) => Queue.Add(job);

    /// <summary>At exit: drops the misses still queued and waits for those encoding, which hold Godot images the
    /// engine's teardown would free under them.</summary>
    public static void Stop()
    {
        _stopping = true;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (Volatile.Read(ref _inFlight) > 0 && watch.Elapsed.TotalSeconds < 30)
            Thread.Sleep(10);
        if (On && _textures > 0)
            Log.Info("world", $"{Summary()} at exit");
    }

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
        string path = Remember(image, Key(image, mode));
        Image result;
        if (Measure)
        {
            result = Compare(image, mode) ?? image;
        }
        else if (Read(path) is { } cached)
        {
            Interlocked.Increment(ref _hits);
            image.Dispose();
            result = cached;
        }
        else
        {
            if (Encode(image, mode, Managed) is not { } encoded)
            {
                return image;
            }
            Write(path, encoded);
            image.Dispose();
            result = encoded;
        }

        Interlocked.Add(ref _ticks, System.Diagnostics.Stopwatch.GetTimestamp() - start);
        Interlocked.Add(ref _rawBytes, raw);
        Interlocked.Add(ref _blockBytes, result.GetData().Length);
        if (Interlocked.Increment(ref _textures) % 100 == 0)
        {
            Log.Info("world", $"{Summary()}");
        }
        return result;
    }

    /// <summary>The cached compression of <paramref name="image"/>, else null with <paramref name="later"/> set to the
    /// job that encodes and stores it off this thread. Both null where the image stays uncompressed. A hit disposes the image.</summary>
    public static Image? Lookup(Image image, bool fine, out Func<Image?>? later)
    {
        later = null;
        if (Measure)
            return Apply(image, fine: fine);
        var format = image.GetFormat();
        if (!On || format is not (Image.Format.Rgb8 or Image.Format.Rgba8) || image.GetWidth() < 4 || image.GetHeight() < 4)
            return null;
        bool alpha = image.DetectAlpha() != Image.AlphaMode.None;
        var mode = alpha || fine ? Image.CompressMode.Bptc : Image.CompressMode.S3Tc;
        image.Convert(alpha ? Image.Format.Rgba8 : Image.Format.Rgb8);
        string path = Remember(image, Key(image, mode));
        long raw = image.GetData().Length;
        if (Read(path) is { } cached)
        {
            Interlocked.Increment(ref _hits);
            Interlocked.Increment(ref _textures);
            Interlocked.Add(ref _rawBytes, raw);
            Interlocked.Add(ref _blockBytes, cached.GetData().Length);
            image.Dispose();
            return cached;
        }

        var copy = (Image)image.Duplicate();
        later = () =>
        {
            // Past Stop the engine may be tearing down: touch no Godot object, the copy included.
            if (_stopping)
                return null;
            Interlocked.Increment(ref _inFlight);
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                if (_stopping)
                    return null;
                var encoded = Encode(copy, mode, Managed);
                if (encoded != null)
                {
                    Write(path, encoded);
                    Interlocked.Add(ref _rawBytes, raw);
                    Interlocked.Add(ref _blockBytes, encoded.GetData().Length);
                }
                return encoded;
            }
            finally
            {
                copy.Dispose();
                Interlocked.Decrement(ref _inFlight);
                Interlocked.Add(ref _ticks, System.Diagnostics.Stopwatch.GetTimestamp() - start);
                if (Interlocked.Increment(ref _textures) % 100 == 0)
                    Log.Info("world", $"{Summary()}");
            }
        };
        return null;
    }

    /// <summary>Fills the cache with <paramref name="image"/> as <see cref="Apply"/> would compress it, on any thread.
    /// False when Apply leaves it uncompressed or the cache holds it. Disposes the image.</summary>
    public static bool Fill(Image image, bool fine = false)
    {
        try
        {
            var format = image.GetFormat();
            if (format is not (Image.Format.Rgb8 or Image.Format.Rgba8) || image.GetWidth() < 4 || image.GetHeight() < 4)
                return false;
            bool alpha = image.DetectAlpha() != Image.AlphaMode.None;
            var mode = alpha || fine ? Image.CompressMode.Bptc : Image.CompressMode.S3Tc;
            image.Convert(alpha ? Image.Format.Rgba8 : Image.Format.Rgb8);
            string path = Remember(image, Key(image, mode));
            if (File.Exists(path) || Encode(image, mode, Managed) is not { } encoded)
                return false;
            Write(path, encoded);
            encoded.Dispose();
            return true;
        }
        finally
        {
            image.Dispose();
        }
    }

    /// <summary>Marks <paramref name="image"/> as the build of <paramref name="identity"/>, a line naming everything the
    /// build read. When it is compressed, the index learns which cache entry that build gives.</summary>
    public static void Name(Image image, string identity) => Names.AddOrUpdate(image, identity);

    /// <summary>The cached compression of the build named <paramref name="identity"/>, or null. It reads no source picture.</summary>
    public static Image? Cached(string identity)
    {
        if (!On || ReadAlias(identity) is not { } key || Read(Path.Combine(Folder, $"{key}.bin")) is not { } cached)
            return null;
        Interlocked.Increment(ref _indexed);
        Interlocked.Increment(ref _textures);
        Interlocked.Add(ref _blockBytes, cached.GetData().Length);
        return cached;
    }

    /// <summary>Whether <see cref="Cached"/> would answer <paramref name="identity"/>, read without the picture.</summary>
    public static bool Has(string identity) =>
        On && ReadAlias(identity) is { } key && File.Exists(Path.Combine(Folder, $"{key}.bin"));

    /// <summary>The running totals: textures, cache hits, time, and bytes before and after.</summary>
    public static string Summary() =>
        $"block compression ({(Managed ? "managed" : "godot")}): {_textures} textures ({_hits} cached, {_indexed} by name) in {Ms(_ticks):0} ms, {_rawBytes / 1048576.0:0.0} MB -> {_blockBytes / 1048576.0:0.0} MB"
        + (_measured == 0 ? "" : $"; measured {_measured}: godot {Ms(_godotTicks):0} ms PSNR {_godotPsnr / _measured:0.00} dB, managed {Ms(_managedTicks):0} ms PSNR {_managedPsnr / _measured:0.00} dB");

    private static System.Collections.Concurrent.BlockingCollection<Action> StartWorkers()
    {
        var queue = new System.Collections.Concurrent.BlockingCollection<Action>();
        for (int i = 0; i < Math.Max(1, System.Environment.ProcessorCount / 4); i++)
        {
            new Thread(() =>
            {
                foreach (var job in queue.GetConsumingEnumerable())
                    job();
            })
            { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "bc-encode" }.Start();
        }
        return queue;
    }

    private static double Ms(long ticks) => ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

    // A compressed copy of image, or null where the encoder cannot run (Godot's in an export).
    private static Image? Encode(Image image, Image.CompressMode mode, bool managed)
    {
        if (!managed)
        {
            var copy = (Image)image.Duplicate();
            return copy.Compress(mode, Image.CompressSource.Generic) == Error.Ok ? copy : null;
        }

        var target = mode == Image.CompressMode.Bptc ? Image.Format.BptcRgba
            : image.GetFormat() == Image.Format.Rgba8 ? Image.Format.Dxt5 : Image.Format.Dxt1;
        if (NativeEncoder.Value is { } native)
        {
            return EncodeNative(native, image, target);
        }

        var encoder = new BCnEncoder.Encoder.BcEncoder(target switch
        {
            Image.Format.BptcRgba => BCnEncoder.Shared.CompressionFormat.Bc7,
            Image.Format.Dxt5 => BCnEncoder.Shared.CompressionFormat.Bc3,
            _ => BCnEncoder.Shared.CompressionFormat.Bc1,
        });

        encoder.OutputOptions.GenerateMipMaps = false;
        // Every caller already runs many encodes side by side.
        encoder.Options.IsParallel = false;
        encoder.OutputOptions.Quality = System.Environment.GetEnvironmentVariable("CSVM_BC_QUALITY") == "fast"
            ? BCnEncoder.Encoder.CompressionQuality.Fast : BCnEncoder.Encoder.CompressionQuality.Balanced;
        using var rgba = (Image)image.Duplicate();
        rgba.Convert(Image.Format.Rgba8);
        byte[] data = rgba.GetData();
        int w = rgba.GetWidth(), h = rgba.GetHeight(), levels = rgba.GetMipmapCount() + 1;
        using var blocks = new MemoryStream();
        // Godot's chain runs to 1x1, each level at least one block, as the encoder pads a level.
        for (int i = 0; i < levels; i++)
        {
            int from = i == 0 ? 0 : (int)rgba.GetMipmapOffset(i), to = i + 1 < levels ? (int)rgba.GetMipmapOffset(i + 1) : data.Length;
            byte[][] level = encoder.EncodeToRawBytes(data.AsSpan(from, to - from), Math.Max(1, w >> i), Math.Max(1, h >> i), BCnEncoder.Encoder.PixelFormat.Rgba32);
            blocks.Write(level[0]);
        }
        return Image.CreateFromData(w, h, levels > 1, target, blocks.ToArray());
    }

    private static Image EncodeNative(NativeEncode native, Image image, Image.Format target)
    {
        using var rgba = (Image)image.Duplicate();
        rgba.Convert(Image.Format.Rgba8);
        byte[] data = rgba.GetData();
        int w = rgba.GetWidth(), h = rgba.GetHeight(), levels = rgba.GetMipmapCount() + 1;
        int format = target switch { Image.Format.BptcRgba => 7, Image.Format.Dxt5 => 3, _ => 1 };
        int blockBytes = format == 1 ? 8 : 16;
        using var blocks = new MemoryStream();
        for (int i = 0; i < levels; i++)
        {
            int lw = Math.Max(1, w >> i), lh = Math.Max(1, h >> i);
            int from = i == 0 ? 0 : (int)rgba.GetMipmapOffset(i);
            byte[] level = data.AsSpan(from, lw * lh * 4).ToArray();
            byte[] output = new byte[((lw + 3) / 4) * ((lh + 3) / 4) * blockBytes];
            native(format, format == 7 ? Bc7Uber : Bc1Level, level, lw, lh, output);
            blocks.Write(output);
        }

        return Image.CreateFromData(w, h, levels > 1, target, blocks.ToArray());
    }

    // Both encoders on image, timed and scored; returns the one this run uses.
    private static Image? Compare(Image image, Image.CompressMode mode)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        var godot = Encode(image, mode, managed: false);
        long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
        var managed = Encode(image, mode, managed: true);
        long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
        if (godot == null || managed == null)
        {
            return Managed ? managed : godot;
        }

        double pg = Psnr(image, godot), pm = Psnr(image, managed);
        lock (MeasureLock)
        {
            _godotTicks += t1 - t0;
            _managedTicks += t2 - t1;
            _godotPsnr += pg;
            _managedPsnr += pm;
            _measured++;
        }
        return Managed ? managed : godot;
    }

    // PSNR of encoded's top level against source's, over every channel source carries; 99 dB when identical.
    private static double Psnr(Image source, Image encoded)
    {
        using var a = (Image)source.Duplicate();
        using var b = (Image)encoded.Duplicate();
        a.ClearMipmaps();
        b.ClearMipmaps();
        b.Decompress();
        b.Convert(a.GetFormat());
        byte[] x = a.GetData(), y = b.GetData();
        double sum = 0;
        for (int i = 0; i < x.Length; i++)
        {
            int d = x[i] - y[i];
            sum += d * d;
        }
        double mse = sum / x.Length;
        return mse == 0 ? 99 : 10 * Math.Log10(255.0 * 255.0 / mse);
    }

    private static string Key(Image image, Image.CompressMode mode)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(BitConverter.GetBytes(image.GetWidth() * 31 + image.GetHeight()));
        hash.AppendData(new[] { (byte)image.GetFormat(), (byte)mode, (byte)(image.HasMipmaps() ? 1 : 0) });
        hash.AppendData(image.GetData());
        return Convert.ToHexString(hash.GetHashAndReset(), 0, 16);
    }

    private static string AliasPath(string identity) =>
        Path.Combine(Folder, "names", Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(identity)), 0, 16) + ".txt");

    private static string? ReadAlias(string identity)
    {
        try
        {
            string path = AliasPath(identity);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The cache path of key; a named image also records the alias from its identity to key.
    private static string Remember(Image image, string key)
    {
        if (Names.TryGetValue(image, out var identity))
        {
            try
            {
                string alias = AliasPath(identity);
                Directory.CreateDirectory(Path.GetDirectoryName(alias)!);
                File.WriteAllText(alias, key);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // No alias only costs the next build its decode.
            }
        }

        return Path.Combine(Folder, $"{key}.bin");
    }

    private static Image? Read(string path)
    {
        try
        {
            return Unpack(File.ReadAllBytes(path));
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
            var bytes = Pack(image);
            string temp = $"{path}.{System.Environment.CurrentManagedThreadId}.tmp";
            File.WriteAllBytes(temp, bytes);
            try
            {
                File.Move(temp, path, overwrite: true);
            }
            finally
            {
                File.Delete(temp);
            }
        }
        // Two writers of one picture race to the same name; either copy serves.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // An unwritable cache only costs the next run a compress.
        }
    }
}
