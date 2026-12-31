using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using CSVM.Utils;

namespace CSVM.Mech3.Paint;

/// <summary>
/// The paint jobs a multiplayer game shows, each one plane's part found by its content hash
/// (<see cref="PaintJobFile.HashOf"/>). Received ones are kept as <c>PaintCache/&lt;hash&gt;.zip</c> in the
/// player's own folder, the longest unused going first. They never enter <see cref="PaintJobs.Current"/>,
/// so no list, editor or export shows them.
/// ⚠ Every byte is a stranger's. <see cref="Take"/> and a read of the cache check a job whole, pictures
/// included, before it can be worn. A hash is the only thing that names a file.
/// Format and limits: docs/formats/paint-jobs.md.
/// </summary>
public sealed class ReceivedPaint
{
    /// <summary>The largest packed job sent or taken.</summary>
    public const int MaxBytes = 8 << 20;

    /// <summary>The most texels a received job's pictures hold, and separately its finished skins and copies.
    /// The heaviest stock plane at 4 times the texture size takes about 17 million.</summary>
    public const int MaxTexels = 24 << 20;

    /// <summary>The most bytes the cache folder keeps.</summary>
    public const long CacheBytes = 256L << 20;

    /// <summary>The most bytes of received zips held in memory.</summary>
    public const long HeldBytes = 128L << 20;

    private const int HashLength = 64;

    private readonly string? _folder;
    private readonly ConcurrentDictionary<string, PaintJob> _jobs = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _own = new(StringComparer.Ordinal);
    private readonly ConditionalWeakTable<PaintJob, ConcurrentDictionary<string, string>> _names = new();
    private readonly Dictionary<string, (byte[] Zip, long Used)> _held = new(StringComparer.Ordinal);

    // One check at a time, so a burst of arrivals takes one core and one job's pictures of memory.
    private readonly SemaphoreSlim _one = new(1);
    private readonly PaintJobs _worn;
    private long _uses;

    /// <summary>A store over <paramref name="folder"/>, or over the player's own cache folder.</summary>
    public ReceivedPaint(string? folder = null)
    {
        _folder = folder;
        _worn = PaintJobs.Over(_jobs, (pattern, skin) => PaintJobs.Current.Pattern(pattern, skin));
    }

    /// <summary>The store planes are painted from.</summary>
    public static ReceivedPaint Current { get; set; } = new();

    /// <summary>The cache folder.</summary>
    public string Folder => _folder ?? Path.Combine(UserData.Root, "PaintCache");

    /// <summary><see cref="CacheBytes"/>, or less for a test.</summary>
    internal long Keep { get; set; } = CacheBytes;

    /// <summary><see cref="HeldBytes"/>, or less for a test.</summary>
    internal long KeepHeld { get; set; } = HeldBytes;

    /// <summary>The hash another machine knows <paramref name="plane"/>'s part of the player's own
    /// <paramref name="job"/> by. From here on the store holds that part like a received one.</summary>
    public string Own(PaintJob job, string plane) => _names.GetOrCreateValue(job).GetOrAdd(plane, _ =>
    {
        var flown = PaintJobFile.Flown(job, plane);
        string hash = PaintJobFile.HashOf(flown, plane);
        _own[hash] = plane;
        _jobs.TryAdd(hash, flown);
        return hash;
    });

    /// <summary>Whether the job of that hash is here and checked, so a plane can wear it now.</summary>
    public bool Has(string hash) => _jobs.ContainsKey(hash);

    /// <summary><see cref="PaintJobs.Wear"/> for a job by hash. One not here leaves the scheme as it was.</summary>
    public PaintScheme Wear(PaintScheme scheme, string hash, string plane) => _worn.Wear(scheme, hash, plane);

    /// <summary>Ends when <paramref name="plane"/>'s skins of that job stand rebuilt, off the calling thread.</summary>
    public Task Prepare(string hash, string plane) => _worn.Prepare(hash, plane);

    /// <summary>The packed job of that hash from memory, the player's own jobs or the cache, or null. It can be
    /// worn once this ends. One over <see cref="MaxBytes"/> or <see cref="MaxTexels"/> answers null too.</summary>
    public Task<byte[]?> Find(string hash)
    {
        lock (_held)
        {
            if (_held.TryGetValue(hash, out var kept))
            {
                _held[hash] = (kept.Zip, ++_uses);
                return Task.FromResult<byte[]?>(kept.Zip);
            }
        }

        return OneAtATime(() => _own.TryGetValue(hash, out string? plane) ? Pack(hash, plane) : FromCache(hash));
    }

    /// <summary>Checks a received job and keeps it, in memory and in the cache. False for one that breaks a
    /// rule or is not what <paramref name="hash"/> names.</summary>
    public Task<bool> Take(string hash, byte[] zip) => OneAtATime(() =>
    {
        if (Checked(hash, zip) is not { } job)
        {
            return false;
        }

        // Written again from what was read, so nothing else in the stranger's file reaches the disk.
        byte[] clean = PaintJobFile.ToZip(job);
        if (clean.Length > MaxBytes)
        {
            Log.Warn("world", $"[paint] received job {hash[..8]} is over {MaxBytes} bytes unpacked and packed again, left out");
            return false;
        }

        Hold(hash, PaintJobFile.FromZip(clean, MaxTexels), clean);
        Store(hash, clean);
        return true;
    });

    /// <summary>Whether a job from another machine may name a plane, a pattern or a skin so.</summary>
    internal static bool IsName(string text) =>
        text.Length > 0 && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or ' ');

    // ⚠ The pattern and skin names are looked up in the game's files and a texture pack's. So they are held
    // to what those are called. The pictures are decoded once here, where a failure still refuses the job.
    private static PaintJob? Checked(string hash, byte[] zip)
    {
        try
        {
            if (zip.Length > MaxBytes)
            {
                throw new InvalidDataException($"it is over {MaxBytes} bytes");
            }

            var job = PaintJobFile.FromZip(zip, MaxTexels);
            if (job.Planes.Count != 1 || job.Factions.Count > 0)
            {
                throw new InvalidDataException("it does not hold one plane alone");
            }

            var (plane, part) = job.Planes.First();
            if (!part.Skins.Keys.Append(plane).Append(part.Base).All(IsName))
            {
                throw new InvalidDataException("a name in it is no game name");
            }

            if (PaintJobFile.HashOf(job, plane) != hash)
            {
                throw new InvalidDataException("it is not the job its hash names");
            }

            foreach (var image in PaintJobFile.ImagesOf(part).DistinctBy(i => i.File))
            {
                _ = image.Rgba() ?? throw new InvalidDataException("a picture in it is damaged");
            }

            job.Name = hash[..8];
            return job;
        }
        catch (Exception e)
        {
            // Any failure: the zip and JSON readers name no closed list of what hostile bytes make them throw.
            Log.Warn("world", $"[paint] received job {hash[..8]} refused: {e.Message}");
            return null;
        }
    }

    private static bool IsCacheFile(string path) =>
        Path.GetFileName(path) is { Length: > HashLength } name && name.AsSpan(HashLength).StartsWith(".zip", StringComparison.Ordinal)
        && name.AsSpan(0, HashLength).IndexOfAnyExcept("0123456789abcdef") < 0;

    private async Task<T> OneAtATime<T>(Func<T> work)
    {
        await _one.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(work).ConfigureAwait(false);
        }
        finally
        {
            _one.Release();
        }
    }

    private byte[]? Pack(string hash, string plane)
    {
        try
        {
            byte[] zip = PaintJobFile.ToZip(_jobs[hash]);
            if (zip.Length > MaxBytes)
            {
                Log.Warn("world", $"[paint] paint job {hash[..8]} ({plane}) packs to {zip.Length} bytes, over the {MaxBytes} a plane may send, so others see its stand-in");
                return null;
            }

            // Worn from the packed bytes from here on, so an edit of the job's files does not reach a flying plane.
            _jobs[hash] = PaintJobFile.FromZip(zip, MaxTexels);
            return zip;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Warn("world", $"[paint] paint job {hash[..8]} ({plane}) is not sent, so others see its stand-in: {e.Message}");
            return null;
        }
    }

    private byte[]? FromCache(string hash)
    {
        // A load ahead in the line may have brought it.
        lock (_held)
        {
            if (_held.TryGetValue(hash, out var kept))
            {
                return kept.Zip;
            }
        }

        string file = Path.Combine(Folder, $"{hash}.zip");
        try
        {
            if (!File.Exists(file))
            {
                return null;
            }

            byte[]? zip = new FileInfo(file).Length <= MaxBytes ? File.ReadAllBytes(file) : null;
            if (zip == null || Checked(hash, zip) is not { } job)
            {
                File.Delete(file);
                return null;
            }

            Hold(hash, job, zip);
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
            return zip;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("world", $"[paint] cache: {file} does not read: {e.Message}");
            return null;
        }
    }

    private void Hold(string hash, PaintJob job, byte[] zip)
    {
        lock (_held)
        {
            _held[hash] = (zip, ++_uses);
            _jobs[hash] = job;
            long held = _held.Values.Sum(h => h.Zip.LongLength);
            foreach (var (old, entry) in _held.Where(h => h.Key != hash).OrderBy(h => h.Value.Used).ToList())
            {
                if (held <= KeepHeld)
                {
                    break;
                }

                held -= entry.Zip.LongLength;
                _held.Remove(old);
                if (!_own.ContainsKey(old))
                {
                    _jobs.TryRemove(old, out _);
                }
            }
        }
    }

    // ⚠ A cache that cannot be written costs a download next time, never the job.
    private void Store(string hash, byte[] zip)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            AtomicFile.WriteAllBytes(Path.Combine(Folder, $"{hash}.zip"), zip);
            var files = new DirectoryInfo(Folder).GetFiles().Where(f => IsCacheFile(f.Name)).OrderByDescending(f => f.LastWriteTimeUtc);
            long kept = 0;
            foreach (var file in files)
            {
                kept += file.Length;
                if (kept > Keep)
                {
                    file.Delete();
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("world", $"[paint] cache: {Folder} is not written: {e.Message}");
        }
    }
}
