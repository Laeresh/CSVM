using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Utils;

namespace CSVM.Mech3.Paint;

/// <summary>A paint job left out at load: the id it would have had, its folder or zip, and why. The reason is English, since the
/// language may be bound after the load. A player reads <see cref="Shown"/>.</summary>
public readonly record struct SkippedPaintJob(string Id, string Source, string Reason, bool NameTaken = false)
{
    /// <summary>The file name and the reason, in the player's language where the text tables have it.</summary>
    public string Shown => $"{Path.GetFileName(Source)}: {(NameTaken ? Lines.Text("paint.name_taken") : Reason)}";
}

/// <summary>
/// The paint jobs under <c>&lt;dataRoot&gt;/Mods/Paint</c> (<see cref="Current"/>), and those the game ships for its factions
/// (<see cref="Shipped"/>). Each subfolder and each <c>.zip</c> directly in <c>Mods/Paint</c> is one job. Its id is the folder or zip name, matched without case. A job that fails a check is left out,
/// logged and listed in <see cref="Skipped"/>, so paint never stops a plane from building.
/// ⚠ An id can come from another machine, so it is only ever looked up here and never becomes a path.
/// Engine-free, format in docs/formats/paint-jobs.md.
/// </summary>
public sealed class PaintJobs
{
    /// <summary>The rebuilt skins kept, in bytes, the longest unused going first. The heaviest stock plane at
    /// 4 times the texture size takes about 155 MB.</summary>
    public const long KeptBytes = 256L << 20;

    /// <summary>What marks a job's id where pattern names are read too (<c>--paint=job:&lt;id&gt;</c>). No folder
    /// name holds a colon, so a job named after a pattern stays apart from it.</summary>
    public const string Prefix = "job:";

    /// <summary>What marks a shipped job's id wherever the player's ids are named too. ⚠ The two lists may hold one id, so a
    /// scheme's <see cref="PaintScheme.PaintJob"/> carries this: painters are shared by it.</summary>
    public const string ShippedPrefix = "shipped:";

    /// <summary>The shipped jobs' folder, read through Godot so it reaches the pck in an exported build.</summary>
    public const string ShippedFolder = "res://data/paint_jobs";

    private readonly Func<string, string, PaintBitmap?> _patterns;
    private readonly bool _ships;
    private readonly Dictionary<(string Id, string Plane, string Skin, string? Surface, PaintModel? Model), Rebuilt> _rebuilt = new();
    private long _uses;

    private PaintJobs(IReadOnlyDictionary<string, PaintJob> jobs, IReadOnlyList<SkippedPaintJob> skipped, Func<string, string, PaintBitmap?>? patterns, string? folder = null, bool ships = false)
    {
        _ships = ships;
        Jobs = jobs;
        Skipped = skipped;
        Folder = folder;
        _patterns = patterns ?? ((_, _) => null);
    }

    /// <summary>The jobs the game offers, none until the launcher opens the folder. A list opened again starts
    /// without the old one's rebuilt skins.</summary>
    public static PaintJobs Current { get; set; } = new(new Dictionary<string, PaintJob>(), Array.Empty<SkippedPaintJob>(), null);

    /// <summary>The jobs a faction's paint names, none until the launcher opens them. No list of the player's shows them.</summary>
    public static PaintJobs Shipped { get; set; } = new(new Dictionary<string, PaintJob>(), Array.Empty<SkippedPaintJob>(), null, ships: true);

    /// <summary>The jobs that loaded, by id, in id order.</summary>
    public IReadOnlyDictionary<string, PaintJob> Jobs { get; }

    /// <summary>The factions the player's jobs repaint, each with the id of the job it wears: of several the last in id order.</summary>
    public IReadOnlyDictionary<string, string> Repaints { get; private init; } = new Dictionary<string, string>();

    /// <summary>The jobs left out, in name order, each with its reason.</summary>
    public IReadOnlyList<SkippedPaintJob> Skipped { get; }

    /// <summary>The folder the list was read from, or null where the launch reads none.</summary>
    public string? Folder { get; }

    /// <summary><see cref="KeptBytes"/>, or less for a test.</summary>
    internal long Keep { get; set; } = KeptBytes;

    /// <summary>The bytes the kept skins take, for a test and the log.</summary>
    internal long Held
    {
        get
        {
            lock (_rebuilt)
            {
                return _rebuilt.Values.Sum(r => r.Bytes);
            }
        }
    }

    /// <summary>The paint folder under the data root, or under the mods folder <paramref name="mods"/> (<c>--mods=</c>).</summary>
    public static string FolderIn(string dataRoot, string mods = ModFolders.Root) => Path.Combine(dataRoot, mods, "Paint");

    /// <summary>The jobs in <paramref name="folder"/>, none when it is absent. Of two with one id the first in
    /// name order loads, a folder before a zip. The answer of <paramref name="patterns"/> for a pattern and a skin is
    /// <see cref="PatternLibrary.Skin"/>'s, asked one call at a time. Without it every job wears its base.</summary>
    public static PaintJobs Open(string folder, Func<string, string, PaintBitmap?>? patterns = null)
    {
        var sources = !Directory.Exists(folder) ? Enumerable.Empty<(string, string)>() : Directory.EnumerateFileSystemEntries(folder)
            .Where(s => Directory.Exists(s) || s.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
            .Select(s => (Directory.Exists(s) ? Path.GetFileName(s) : Path.GetFileNameWithoutExtension(s), s));
        return Read(sources, PaintJobFile.Load, patterns, folder, ships: false);
    }

    /// <summary>The jobs the game ships, each a folder in <paramref name="folder"/>, checked as a player's are.</summary>
    public static PaintJobs OpenShipped(Func<string, string, PaintBitmap?>? patterns = null, string folder = ShippedFolder)
    {
        var ids = IsRes(folder) ? ResFolders(folder) : Directory.Exists(folder) ? Directory.GetDirectories(folder).Select(d => Path.GetFileName(d)!) : Array.Empty<string>();
        return Read(ids.OrderBy(i => i, StringComparer.OrdinalIgnoreCase).Select(i => (i, $"{folder}/{i}")), s => PaintJobFile.Shipped(ReaderOf(s)), patterns, folder, ships: true);
    }

    /// <summary>The list <paramref name="name"/> means and the id in it: a shipped job's after <see cref="ShippedPrefix"/>, else
    /// the player's.</summary>
    public static (PaintJobs Jobs, string Id) Named(string name) => name.StartsWith(ShippedPrefix, StringComparison.OrdinalIgnoreCase)
        ? (Shipped, name[ShippedPrefix.Length..]) : (Current, name);

    /// <summary>A list over <paramref name="jobs"/>, which another thread may add to and take from meanwhile.</summary>
    public static PaintJobs Over(IReadOnlyDictionary<string, PaintJob> jobs, Func<string, string, PaintBitmap?> patterns) =>
        new(jobs, Array.Empty<SkippedPaintJob>(), patterns);

    /// <summary>The same folder read again, for <see cref="Current"/> after a job in it changed.</summary>
    public PaintJobs Reopen() => Folder == null ? this : _ships ? OpenShipped(_patterns, Folder) : Open(Folder, _patterns);

    /// <summary>A pattern's skin as <see cref="PatternLibrary.Skin"/> answers, safe to ask from any thread.</summary>
    public PaintBitmap? Pattern(string pattern, string skin)
    {
        // The library's own cache takes one caller at a time.
        lock (_patterns)
        {
            return _patterns(pattern, skin);
        }
    }

    /// <summary>The ids of the jobs that cover <paramref name="plane"/>, a model node, in id order.</summary>
    public IReadOnlyList<string> For(string plane) => Jobs.Where(j => j.Value.Planes.ContainsKey(plane)).Select(j => j.Key).ToList();

    /// <summary>The id as the list spells it when <paramref name="id"/> names a job here that covers
    /// <paramref name="plane"/>, else null.</summary>
    public string? Covering(string? id, string plane) =>
        id == null ? null : For(plane).FirstOrDefault(k => string.Equals(k, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>What the player's jobs repaint <paramref name="faction"/> with, or null where none does. The decals are null where
    /// neither the faction's entry nor the job names any.</summary>
    public (string Job, byte[][] Colors, int[]? Decals)? Repaint(string faction)
    {
        if (!Repaints.TryGetValue(faction, out string? id))
        {
            return null;
        }

        var (job, look) = (Jobs[id], Jobs[id].Factions[faction]);
        return (id, look.Colors ?? job.Colors, look.Decals ?? job.Decals);
    }

    /// <summary>Puts job <paramref name="id"/> on <paramref name="scheme"/> for <paramref name="plane"/>, keeping its
    /// colours and decals. A null id, a job not here and a plane the job lacks all leave the scheme as it was.
    /// The skins start rebuilding at once, and a painter that asks for one early waits for it.</summary>
    public PaintScheme Wear(PaintScheme scheme, string? id, string plane)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        if (Covering(id, plane) is not { } known || !Jobs.TryGetValue(known, out var job))
        {
            return scheme;
        }

        var part = job.Planes[plane];
        scheme.Instead = scheme.Copy();
        scheme.Pattern = part.Base;
        scheme.WhereMissing = "FORTUNE";
        scheme.PaintJob = _ships ? ShippedPrefix + known : known;
        scheme.CopiesSurfaces = part.Skins.Values.Any(s => s.Surfaces.Count > 0);

        // A skin the job leaves alone answers null, so it is painted as its base pattern's is, a texture pack's included.
        SurfacePaint Paint(PaintModel? model) => (skin, surface) =>
        {
            string? copy = surface == null ? null : part.Skins.GetValueOrDefault(skin)?.CopyOf(surface);
            return (surface == null ? part.Blank || PaintsShared(part, skin) || model?.ShowsPicture(part.Base, skin, Pattern) == true : copy != null)
                ? Rebuild(known, job, plane, skin, copy, model).GetAwaiter().GetResult()
                : null;
        };
        scheme.SurfacePaint = Paint(null);
        scheme.OnModel = model =>
        {
            Prepare(known, plane, model);
            return Paint(model);
        };
        scheme.Fits = (model, skin) => Fits(part, skin, model);

        // Which model draws the plane is known only where it is built, so one that a pack may draw waits for that.
        if (!PaintModel.Possible(plane))
        {
            Prepare(known, plane);
        }

        return scheme;
    }

    /// <summary><see cref="Wear"/> in the job's own colours and suggested decals, for a caller with no picks of its
    /// own. A job here that lacks the plane still gives its colours; one not here changes nothing.</summary>
    public PaintScheme WearItsOwn(PaintScheme scheme, string id, string plane)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        if (!Jobs.TryGetValue(id, out var job))
        {
            return scheme;
        }

        var without = scheme.Copy();
        (scheme.Color1, scheme.Color2, scheme.Color3) = (Colour(0), Colour(1), Colour(2));
        if (job.Decals is { } decals)
        {
            (scheme.NoseDecal, scheme.TailDecal, scheme.WingDecal) = (decals[0], decals[1], decals[2]);
        }

        Wear(scheme, id, plane).Instead = without;
        return scheme;

        Godot.Color Colour(int slot) => PaintScheme.FromBytes(job.Colors[slot][0], job.Colors[slot][1], job.Colors[slot][2]);
    }

    /// <summary>Starts rebuilding the skins job <paramref name="id"/> paints on <paramref name="plane"/> off the calling
    /// thread. The task ends when a build would wait for none, at once for a job not here. The plane is drawn by
    /// <paramref name="model"/>, null for the original's.</summary>
    public Task Prepare(string? id, string plane, PaintModel? model = null)
    {
        if (Covering(id, plane) is not { } known || !Jobs.TryGetValue(known, out var job))
        {
            return Task.CompletedTask;
        }

        var part = job.Planes[plane];
        return Task.WhenAll(part.Skins.Where(s => Fits(part, s.Key, model)).SelectMany(s => s.Value.Surfaces.Keys.Select(name => (string?)name)
            .Concat(PaintsShared(part, s.Key) ? new string?[] { null } : Array.Empty<string?>())
            .Select(surface => Rebuild(known, job, plane, s.Key, surface, model))));
    }

    /// <summary>Reads the files in a shipped job's folder, in the game's data or on disk.</summary>
    internal static PaintJobFile.Opener ReaderOf(string folder) => (name, most) =>
    {
        string file = $"{folder}/{name}";
        if (IsRes(file))
        {
            return ResBytes(file, most);
        }

        if (!File.Exists(file))
        {
            return null;
        }

        using var stream = File.OpenRead(file);
        byte[] bytes = new byte[Math.Min(stream.Length, most)];
        stream.ReadExactly(bytes);
        return bytes;
    };

    private static bool IsRes(string path) => path.StartsWith("res://", StringComparison.Ordinal);

    // The Godot calls sit in their own members, so a unit test over a folder on disk never reaches the engine.
    private static string[] ResFolders(string folder) =>
        Godot.DirAccess.DirExistsAbsolute(folder) ? Godot.DirAccess.GetDirectoriesAt(folder) : Array.Empty<string>();

    private static byte[]? ResBytes(string path, int most)
    {
        using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        return file?.GetBuffer(Math.Min((long)file.GetLength(), most));
    }

    // One bad job never stops the others.
    private static PaintJobs Read(IEnumerable<(string Id, string Source)> sources, Func<string, PaintJob> load, Func<string, string, PaintBitmap?>? patterns, string folder, bool ships)
    {
        var jobs = new SortedDictionary<string, PaintJob>(StringComparer.OrdinalIgnoreCase);
        var skipped = new List<SkippedPaintJob>();
        foreach (var (id, source) in sources)
        {
            try
            {
                if (jobs.ContainsKey(id))
                {
                    throw new InvalidDataException($"id {id} is taken by an earlier paint job");
                }

                jobs.Add(id, load(source));
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                skipped.Add(new SkippedPaintJob(id, source, e.Message, jobs.ContainsKey(id)));
                Log.Warn("world", $"[paint] paint job {id} skipped: {e.Message} ({source})");
            }
        }

        Log.Info("world", $"[paint] paint jobs: {jobs.Count} loaded, {skipped.Count} skipped from {folder}");
        var repaints = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, faction) in jobs.Where(_ => !ships).SelectMany(j => j.Value.Factions.Keys.Select(f => (j.Key, f))))
        {
            if (repaints.TryGetValue(faction, out string? earlier))
            {
                Log.Warn("world", $"[paint] {earlier} and {id} both repaint {faction}, which wears {id}");
            }

            repaints[faction] = id;
        }

        return new(jobs, skipped, patterns, folder, ships) { Repaints = repaints };
    }

    // Whether the job paints the skin its surfaces share.
    private static bool PaintsShared(PaintJobPlane part, string skin) =>
        part.Skins.GetValueOrDefault(skin)?.Layers.Count > 0
        || part.Items.Any(i => i.Drawn.Any(d => d.Surface == null && string.Equals(d.Skin, skin, StringComparison.OrdinalIgnoreCase)));

    // Whether the job's paint of a skin is right on what draws the plane. The original's own model has no layout record.
    private static bool Fits(PaintJobPlane part, string skin, PaintModel? model) =>
        !part.Skins.TryGetValue(skin, out var its) || (model == null ? its.Layout == null : model.Fits(skin, its.Layout));

    private static long BytesOf(PaintBitmap? bm) =>
        bm == null ? 0 : bm.Shading.LongLength + bm.Slot1.LongLength + bm.Slot2.LongLength + bm.Slot3.LongLength + (bm.Overlay?.LongLength ?? 0);

    private Task<PaintBitmap?> Rebuild(string id, PaintJob job, string plane, string skin, string? surface, PaintModel? model)
    {
        var key = (id, plane.ToLowerInvariant(), skin.ToLowerInvariant(), surface, model);
        lock (_rebuilt)
        {
            if (!_rebuilt.TryGetValue(key, out var kept))
            {
                _rebuilt[key] = kept = new Rebuilt();
                kept.Skin = Task.Run(() => Make(kept, job, plane, skin, surface, model));
            }

            kept.Used = ++_uses;
            return kept.Skin;
        }
    }

    // ⚠ A failure answers null and the skin wears its base: paint never stops a plane from building.
    private PaintBitmap? Make(Rebuilt into, PaintJob job, string plane, string skin, string? surface, PaintModel? model)
    {
        PaintBitmap? made = null;
        try
        {
            var its = job.Planes[plane].Skins.GetValueOrDefault(skin);
            made = PaintJobSkins.Skin(job, plane, skin, surface, model == null ? Pattern
                : (pattern, name) => model.Base(pattern, name, Pattern, (its?.Width ?? 0) * job.ScaleOf(its), (its?.Height ?? 0) * job.ScaleOf(its)));
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Warn("world", $"[paint] {job.Name}: {skin} does not rebuild, so it wears its base: {e.Message}");
        }

        lock (_rebuilt)
        {
            into.Bytes = BytesOf(made);
            long held = _rebuilt.Values.Sum(r => r.Bytes);
            foreach (var (key, old) in _rebuilt.Where(r => r.Value != into && r.Value.Bytes > 0).OrderBy(r => r.Value.Used).ToList())
            {
                if (held <= Keep)
                {
                    break;
                }

                held -= old.Bytes;
                _rebuilt.Remove(key);
            }
        }

        return made;
    }

    private sealed class Rebuilt
    {
        public Task<PaintBitmap?> Skin = null!;
        public long Bytes;
        public long Used;
    }
}
