using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Files;

/// <summary>
/// Sound lookup over the launch's <see cref="SoundZbd"/> (<c>soundsh.zbd</c>), or over a sound
/// extraction from a ZIP or a directory (the modding path). Decodes via <see cref="WavFile"/> (the
/// game's WAVs are MS ADPCM, which Godot can't load) into cached streams. Under Enhanced Sound a
/// sound pack's file (<see cref="Extraction.HdSounds"/>) stands in for the WAV of its name.
/// ⚠ <see cref="Dispose"/> releases the OS handle but does NOT end the archive's usable life:
/// a later <see cref="Find"/> reopens the zip for that one read. See <see cref="Dispose"/>.
/// </summary>
public sealed class SoundArchive : IDisposable
{
    private const int LoopGuardFrames = 8;

    private readonly SoundZbd? _zbd;
    private readonly string? _zipPath;
    private readonly string? _dir;
    private readonly Func<string, byte[]?>? _read;

    // Name -> in-zip path, built once and kept across Dispose: it is what lets a post-Dispose read
    // find its entry in a transient archive without reopening to rebuild the map first.
    private readonly Dictionary<string, string> _entryPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AudioStream?> _cache = new(StringComparer.OrdinalIgnoreCase);

    private ZipArchive? _zip;
    private int _reopensLogged;

    /// <summary>Over the launch's shared archive, which <see cref="Dispose"/> leaves open: the
    /// game data owns it.</summary>
    public SoundArchive(SoundZbd zbd) => _zbd = zbd;

    public SoundArchive(string path)
    {
        if (Directory.Exists(path))
        {
            _dir = path;
        }
        else
        {
            _zipPath = path;
            _zip = ZipFile.OpenRead(path);
            foreach (var entry in _zip.Entries)
                if (entry.Name.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                    _entryPaths[entry.Name] = entry.FullName;
        }
    }

    /// <summary>An archive whose WAV bytes by name come from <paramref name="read"/>, null for an
    /// absent one: the UI archive's menu sounds.</summary>
    public SoundArchive(Func<string, byte[]?> read) => _read = read;

    /// <summary>Loads a WAV by file name (e.g. "bloodhawk.wav"); null if missing/undecodable.
    /// <paramref name="looped"/> marks the whole stream as a forward loop. <paramref name="warn"/>
    /// is false for speculative bulk decodes (the sound prewarm): a per-chapter archive legitimately
    /// lacks WAVs the program can reference, and the authoritative "silent for the session" report
    /// happens at the point of use, not here.</summary>
    public AudioStream? Find(string wavName, bool looped, bool warn = true)
    {
        // A pack is read under Enhanced Sound alone, and only Find consults it, so ReadWavBytes and
        // every Original Sound read stay the archive's own bytes.
        if (SoundModeSetting.EnhancedOn && Extraction.HdSounds.Current.Replaces(wavName)
            && FindReplacement(wavName, looped) is { } replaced)
            return replaced;

        // The cache key carries the PLAY SITE's looped flag, not the one sounds.json holds:
        // FlightAudio forces it true on a firing loop and ProjectilePool false on everything else,
        // so WorldSounds' prewarm (which reads the definition's flag) cannot cover those reads.
        var key = $"{wavName}|{looped}";
        if (TryCached(key, out var cached))
            return cached;

        AudioStream? stream = null;
        var bytes = ReadBytes(wavName);
        if (bytes == null)
        {
            if (warn)
            {
                Log.Warn("sound", $"sound not found in archive: {wavName}");
            }
        }
        else
        {
            stream = DecodeOriginal(wavName, bytes, looped);
        }
        Store(key, stream);
        return stream;
    }

    /// <summary><see cref="Find"/> for a long track, the music. The bytes are read on the calling
    /// thread and the decode runs on a worker, off the frame that cues it. A cached stream comes
    /// back completed. A null result from a pack's file means the pack refused
    /// it, and a later <see cref="Find"/> plays the original.</summary>
    public Task<AudioStream?> FindOffThread(string wavName, bool looped)
    {
        if (SoundModeSetting.EnhancedOn && Extraction.HdSounds.Current.Replaces(wavName))
        {
            // A cached null is a refused pack file, which plays the original below.
            var hdKey = $"hd|{wavName}|{looped}";
            if (!TryCached(hdKey, out var hdHit) && Extraction.HdSounds.Current.For(wavName) is { } replacement)
                return Task.Run(() => Store(hdKey, DecodeReplacement(wavName, replacement, looped)));
            if (hdHit != null)
                return Task.FromResult<AudioStream?>(hdHit);
        }

        var key = $"{wavName}|{looped}";
        if (TryCached(key, out var cached))
            return Task.FromResult(cached);
        if (ReadBytes(wavName) is not { } bytes)
            return Task.FromResult(Find(wavName, looped, warn: false));
        return Task.Run(() => Store(key, DecodeOriginal(wavName, bytes, looped)));
    }

    /// <summary>The raw bytes of one WAV, or null when the archive lacks it or cannot read it.
    /// The read primitive under <see cref="Find"/>, public because <see cref="Find"/> itself
    /// returns a Godot resource that a unit test cannot construct, this is where the
    /// reopen-after-<see cref="Dispose"/> contract is asserted.</summary>
    public byte[]? ReadWavBytes(string wavName) => ReadBytes(wavName);

    /// <summary>Releases the held zip handle; a shared <see cref="SoundZbd"/> stays open. Idempotent,
    /// and NOT the end of the archive's usable life: a later <see cref="Find"/> reopens the file
    /// for that one read.
    /// ⚠ Do not restore a one-way close. The build-scoped handle rested on the prewarm being
    /// complete, it is not, and the throw that produced was invisible on an unpacked tree. The
    /// lifetime rule: this module's entry in docs/architecture.md.</summary>
    public void Dispose()
    {
        _zip?.Dispose();
        _zip = null;
    }

    /// <summary>The 16-bit Godot stream of <paramref name="wav"/>, looping its whole length when
    /// <paramref name="looped"/>. The menu's cue sounds build theirs here too.</summary>
    internal static AudioStreamWav WavStream(WavFile wav, bool looped)
    {
        if (looped)
            wav.CloseLoopSeam();

        // The engine's resampler reads a frame or two outside the loop at each wrap, and plays what
        // it finds as a click. So a loop carries its own end before its start and its start after
        // its end, and the loop points sit inside that.
        int body = wav.Samples.Length * 2;
        int guard = looped ? Math.Min(LoopGuardFrames, wav.Frames) * wav.Channels * 2 : 0;
        var data = new byte[guard + body + guard];
        Buffer.BlockCopy(wav.Samples, 0, data, guard, body);
        Buffer.BlockCopy(data, body, data, 0, guard);
        Buffer.BlockCopy(data, guard, data, guard + body, guard);
        int guardFrames = guard / (wav.Channels * 2);
        return new AudioStreamWav
        {
            Data = data,
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = wav.SampleRate,
            Stereo = wav.Channels == 2,
            LoopMode = looped ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopBegin = guardFrames,
            LoopEnd = guardFrames + wav.Frames,
        };
    }

    private static byte[] Read(ZipArchive archive, string entryPath)
    {
        var entry = archive.GetEntry(entryPath) ?? throw new FileNotFoundException(entryPath);
        using var s = entry.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private static AudioStreamOggVorbis OggStream(byte[] bytes, bool looped)
    {
        var ogg = AudioStreamOggVorbis.LoadFromBuffer(bytes)
            ?? throw new InvalidDataException("not a readable Ogg Vorbis stream");
        ogg.Loop = looped;
        return ogg;
    }

    // Pure decode, no shared state: FindOffThread runs it on a worker.
    private static AudioStream? DecodeReplacement(string wavName, Extraction.HdSound replacement, bool looped)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            var stream = replacement.Format == Extraction.HdSoundFormat.Ogg
                ? (AudioStream)OggStream(replacement.Bytes, looped)
                : WavStream(WavFile.ParseMonoOrStereo(replacement.Bytes), looped);
            Log.Info("sound", $"HD sound: {wavName} plays {replacement.Source} (decoded in {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms)");
            return stream;
        }
        catch (Exception e)
        {
            Log.Warn("sound", $"HD sound {replacement.Source} was refused ({e.Message}), {wavName} plays the original");
            return null;
        }
    }

    private static AudioStream? DecodeOriginal(string wavName, byte[] bytes, bool looped)
    {
        try
        {
            return WavStream(WavFile.Parse(bytes), looped);
        }
        catch (Exception e)
        {
            Log.Warn("sound", $"sound '{wavName}' failed to decode: {e.Message}");
            return null;
        }
    }

    // The stream is all a pack replaces. The definition's VOLUME, RANGE and FREQUENCY and a group's
    // weights still apply, and a pitch scales the file's own rate. Null plays the original.
    private AudioStream? FindReplacement(string wavName, bool looped)
    {
        // Keyed apart from the original, so either mode finds its own; a failure caches null and warns once.
        var key = $"hd|{wavName}|{looped}";
        if (TryCached(key, out var cached))
            return cached;

        var stream = Extraction.HdSounds.Current.For(wavName) is { } replacement
            ? DecodeReplacement(wavName, replacement, looped)
            : null;
        return Store(key, stream);
    }

    // The cache is the one state FindOffThread's worker shares with the calling thread.
    private bool TryCached(string key, out AudioStream? stream)
    {
        lock (_cache)
        {
            return _cache.TryGetValue(key, out stream);
        }
    }

    private AudioStream? Store(string key, AudioStream? stream)
    {
        lock (_cache)
        {
            _cache[key] = stream;
        }
        return stream;
    }

    private byte[]? ReadBytes(string wavName)
    {
        if (_read != null)
        {
            try
            {
                return _read(wavName);
            }
            catch (Exception e) when (e is IOException or InvalidDataException)
            {
                Log.Warn("sound", $"sound read failed name={wavName} error={e.GetType().Name}: {e.Message}");
                return null;
            }
        }
        if (_dir != null)
        {
            var path = Path.Combine(_dir, wavName);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        string? entryPath = null;
        if (_zbd == null && !_entryPaths.TryGetValue(wavName, out entryPath))
            return null;
        try
        {
            if (_zbd != null)
            {
                return _zbd.ReadWavBytes(wavName);
            }
            // Open-read-close per miss once the session's handle is gone, rather than holding a
            // reopened one: the entry map above is what makes that cheap, Find caches the decoded
            // stream, so each distinct sound pays this at most once.
            if (_zip != null)
            {
                return Read(_zip, entryPath!);
            }
            ReportReopen(wavName);
            using var archive = ZipFile.OpenRead(_zipPath!);
            return Read(archive, entryPath!);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ObjectDisposedException
                                       or UnauthorizedAccessException)
        {
            // A sound that cannot be read is silence, never a throw: this runs inside the session
            // step, where an escaping exception skips every later phase (the AI included).
            Log.Warn("sound", $"sound read failed name={wavName} zip={_zipPath} error={e.GetType().Name}: {e.Message}");
            return null;
        }
    }

    // Each reopen is a sound the build-time prewarm did not cover. Capped, because the paths that
    // reach here (gun loops, impacts, spawns) fire every time the trigger is pulled.
    private void ReportReopen(string wavName)
    {
        if (_reopensLogged >= 8)
        {
            return;
        }
        _reopensLogged++;
        Log.Info("sound", $"archive reopened after close for name={wavName}, prewarm missed it");
    }
}
