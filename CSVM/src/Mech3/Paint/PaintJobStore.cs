using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CSVM.Utils;

namespace CSVM.Mech3.Paint;

/// <summary>
/// Writes the paint jobs <see cref="PaintJobs"/> reads: adds, replaces, renames and removes one in a paint folder.
/// ⚠ A job's id is its folder or zip name and saved planes name it, so a rename changes the job's own name alone.
/// An id is only ever looked up among the folder's entries, and a new name is built by <see cref="SafeName"/>, so no
/// path leaves the folder. A failed write throws what <see cref="PaintJobFile.Save"/> throws. Engine-free.
/// </summary>
public sealed class PaintJobStore(string folder)
{
    private const int MaxIdLength = 40;

    /// <summary>Gets the paint folder, which the first job added makes.</summary>
    public string Folder { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

    /// <summary>The folder name for a job called <paramref name="name"/>: letters and digits of any script and a few
    /// signs, the rest replaced by a hyphen. Never empty, a path, a name Windows reserves or one with a dot.</summary>
    public static string SafeName(string name)
    {
        var safe = new StringBuilder();
        foreach (var rune in name.EnumerateRunes())
        {
            bool keep = rune != Rune.ReplacementChar && (Rune.IsLetterOrDigit(rune) || rune.Value is ' ' or '_' or '-' or '\'' or '(' or ')' or '&' or '+'
                || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark);
            string next = keep ? rune.ToString() : "-";
            if (safe.Length + next.Length > MaxIdLength)
            {
                break;
            }

            safe.Append(next);
        }

        string id = safe.ToString().Trim(' ', '-');
        return id.Length == 0 ? "paint" : IsReserved(id) ? id + "-paint" : id;
    }

    /// <summary>The job with that id, its pictures held in memory, so it outlives its files. Throws
    /// <see cref="InvalidDataException"/> for one not here or with a picture that does not read.</summary>
    public PaintJob Load(string id) =>
        InMemory(PaintJobFile.Load(SourceOf(id) ?? throw new InvalidDataException(Lines.Format("paint.no_job", id))));

    /// <summary>Writes <paramref name="job"/> over the job <paramref name="id"/> and answers its id. Where that job is
    /// gone it is added as a new one, so a save never lands on a folder that holds something else.</summary>
    public string Save(string id, PaintJob job)
    {
        if (SourceOf(id) is not { } source)
        {
            return Add(job);
        }

        RefuseLink(source);
        PaintJobFile.Save(job, source);
        return id;
    }

    /// <summary>Writes <paramref name="job"/> as a new folder and answers its id, the name's
    /// <see cref="SafeName"/> with a number after it while any entry holds that name in any case.</summary>
    public string Add(PaintJob job)
    {
        var taken = Entries().SelectMany(e => new[] { Path.GetFileName(e), Path.GetFileNameWithoutExtension(e) }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string safe = SafeName(job.Name), id = safe;
        for (int n = 2; taken.Contains(id); n++)
        {
            id = string.Create(CultureInfo.InvariantCulture, $"{safe}-{n}");
        }

        string at = Path.GetFullPath(Path.Combine(Folder, id));
        if (Path.GetDirectoryName(at) != Folder || Path.GetFileName(at) != id)
        {
            throw new InvalidDataException($"{id} is no folder name");
        }

        PaintJobFile.Save(job, at);
        return id;
    }

    /// <summary>Adds a copy of job <paramref name="id"/> called <paramref name="name"/> and answers the copy's id. The factions stay
    /// the first job's alone, since two that name one faction would fight over it.</summary>
    public string Duplicate(string id, string name)
    {
        var job = Load(id);
        job.Name = name;
        job.Factions.Clear();
        return Add(job);
    }

    /// <summary>Has job <paramref name="id"/> repaint <paramref name="faction"/> in the job's own colours and decals. Every other
    /// job here loses the faction, so this one's repaint shows whatever its name.</summary>
    public void Repaint(string id, string faction)
    {
        var job = Load(id);
        job.Factions[faction] = new PaintJobFaction();
        Save(id, job);
        foreach (string other in PaintJobs.Open(Folder).Jobs.Where(j => j.Value.Factions.ContainsKey(faction)).Select(j => j.Key))
        {
            if (!string.Equals(other, id, StringComparison.OrdinalIgnoreCase))
            {
                Unpaint(other, faction);
            }
        }
    }

    /// <summary>Ends what job <paramref name="id"/> gives <paramref name="faction"/>.</summary>
    public void Unpaint(string id, string faction)
    {
        var job = Load(id);
        if (job.Factions.Remove(faction))
        {
            Save(id, job);
        }
    }

    /// <summary>Changes the name a player sees. The id stays, so every saved plane keeps its paint.</summary>
    public void Rename(string id, string name)
    {
        var job = Load(id);
        job.Name = name;
        Save(id, job);
    }

    /// <summary>Deletes job <paramref name="id"/>: its zip, or <c>job.json</c> and the pictures a save names. A folder that
    /// still holds a file of the player's own stays with it. Throws <see cref="InvalidDataException"/> for an entry
    /// that is no paint job or that is a link, which could lead out of the folder.</summary>
    public void Remove(string id)
    {
        string source = SourceOf(id) ?? throw new InvalidDataException(Lines.Format("paint.no_job", id));
        if (Path.GetDirectoryName(source) != Folder)
        {
            throw new InvalidDataException($"{source} is not in {Folder}");
        }

        RefuseLink(source);
        if (File.Exists(source))
        {
            File.Delete(source);
            return;
        }

        // job.json first: where it cannot go, the job stays whole.
        File.Delete(Path.Combine(source, PaintJobFile.DefinitionFile));
        string images = Path.Combine(source, "images");
        if (Directory.Exists(images))
        {
            foreach (string file in Directory.GetFiles(images, "*.png").Where(IsPicture))
            {
                File.Delete(file);
            }
        }

        foreach (string empty in new[] { images, source }.Where(d => Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()))
        {
            Directory.Delete(empty);
        }
    }

    /// <summary>The job with its pictures read from memory instead of from its files.</summary>
    internal static PaintJob InMemory(PaintJob job) => PaintJobFile.FromZip(PaintJobFile.ToZip(job));

    // Only the names PaintJobFile gives its pictures, so a picture of the player's own stays.
    private static bool IsPicture(string file) =>
        Path.GetFileNameWithoutExtension(file) is { Length: 64 } name && name.All(char.IsAsciiHexDigitLower);

    private static bool IsReserved(string name) =>
        name.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL"
        || (name.Length == 4 && char.IsDigit(name[3]) && name[..3].ToUpperInvariant() is "COM" or "LPT");

    // ⚠ LinkTarget and not the reparse attribute, which a cloud-synced folder carries as well.
    private static void RefuseLink(string source)
    {
        if (new[] { source, Path.Combine(source, "images") }.Any(p => new DirectoryInfo(p).LinkTarget != null))
        {
            throw new InvalidDataException(Lines.Format("paint.job_link", source));
        }
    }

    // A file that does not open throws on, since a save must not then pass for one to a job that is gone.
    private static bool IsJob(string source)
    {
        try
        {
            PaintJobFile.Load(source);
            return true;
        }
        catch (InvalidDataException e)
        {
            Log.Info("world", $"[paint] {source} is passed over: {e.Message}");
            return false;
        }
    }

    private IEnumerable<string> Entries() => Directory.Exists(Folder) ? Directory.EnumerateFileSystemEntries(Folder) : Array.Empty<string>();

    // The entry PaintJobs.Open loads under this id: the first in name order that is a paint job.
    private string? SourceOf(string id) => Entries()
        .Where(e => Directory.Exists(e)
            ? string.Equals(Path.GetFileName(e), id, StringComparison.OrdinalIgnoreCase)
            : string.Equals(Path.GetFileName(e), id + ".zip", StringComparison.OrdinalIgnoreCase))
        .OrderBy(e => e, StringComparer.OrdinalIgnoreCase)
        .FirstOrDefault(IsJob);
}
