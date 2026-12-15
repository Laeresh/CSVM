using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Utils;

namespace CSVM.Mech3;

/// <summary>A paint job left out at load: the id it would have had, its folder or zip, and why.</summary>
public readonly record struct SkippedPaintJob(string Id, string Source, string Reason);

/// <summary>
/// The paint jobs under <c>&lt;dataRoot&gt;/Mods/Paint</c>. Each subfolder and each <c>.zip</c> directly in it
/// is one job. Its id is the folder or zip name, matched without case. A job that fails a check is left out,
/// logged and listed in <see cref="Skipped"/>, so paint never stops a plane from building.
/// Engine-free. Format: docs/formats/paint-jobs.md.
/// </summary>
public sealed class PaintJobs
{
    private PaintJobs(IReadOnlyDictionary<string, PaintJob> jobs, IReadOnlyList<SkippedPaintJob> skipped)
    {
        Jobs = jobs;
        Skipped = skipped;
    }

    /// <summary>The jobs that loaded, by id, in id order.</summary>
    public IReadOnlyDictionary<string, PaintJob> Jobs { get; }

    /// <summary>The jobs left out, in name order, each with its reason.</summary>
    public IReadOnlyList<SkippedPaintJob> Skipped { get; }

    /// <summary>The paint folder under the data root, or under the mods folder <paramref name="mods"/> (<c>--mods=</c>).</summary>
    public static string FolderIn(string dataRoot, string mods = ModFolders.Root) => Path.Combine(dataRoot, mods, "Paint");

    /// <summary>The jobs in <paramref name="folder"/>, none when it is absent. Of two with one id the first in
    /// name order loads, a folder before a zip.</summary>
    public static PaintJobs Open(string folder)
    {
        var jobs = new SortedDictionary<string, PaintJob>(StringComparer.OrdinalIgnoreCase);
        var skipped = new List<SkippedPaintJob>();
        if (!Directory.Exists(folder))
        {
            return new(jobs, skipped);
        }

        var sources = Directory.EnumerateFileSystemEntries(folder)
            .Where(s => Directory.Exists(s) || s.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase);
        foreach (string source in sources)
        {
            string id = Directory.Exists(source) ? Path.GetFileName(source) : Path.GetFileNameWithoutExtension(source);
            try
            {
                if (jobs.ContainsKey(id))
                {
                    throw new InvalidDataException($"id {id} is taken by an earlier paint job");
                }

                jobs.Add(id, PaintJobFile.Load(source));
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                skipped.Add(new SkippedPaintJob(id, source, e.Message));
                Log.Warn("world", $"[paint] paint job {id} skipped: {e.Message} ({source})");
            }
        }

        Log.Info("world", $"[paint] paint jobs: {jobs.Count} loaded, {skipped.Count} skipped from {folder}");
        return new(jobs, skipped);
    }
}
