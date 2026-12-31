using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using CSVM.Extraction;
using CSVM.Utils;

namespace CSVM.Mech3.Paint;

/// <summary>What an export writes.</summary>
public enum PaintExportKind
{
    /// <summary>One <c>.BM</c> a skin, laid out as a model pack that repaints one pattern.</summary>
    Pack,

    /// <summary>One PNG a finished skin, in the job's colours.</summary>
    Skins,

    /// <summary>Three PNGs a skin: its zones, its artwork and its shading map.</summary>
    Layers,
}

/// <summary>One plane of an export.</summary>
/// <param name="Node">The model node, which names the plane's folder in a pack.</param>
/// <param name="Name">The name a player reads, which names its folder of PNGs.</param>
/// <param name="Skins">The plane's textures by <c>.BM</c> name. Those the job paints are added to them.</param>
/// <param name="Sizes">The same for a plane a pack or a mod draws, with a skin painted for another layout left out</param>
public sealed record PaintExportPlane(string Node, string Name, IReadOnlyList<string> Skins, IReadOnlyList<PaintSkinSize>? Sizes = null);

/// <summary>
/// Writes a paint job's finished skins as files for use outside the painter. ⚠ They hold original texels, unlike the job
/// itself, so nothing is written into a git working tree.
/// An export is a new folder named after the job, numbered while that name is taken, so it replaces nothing. Every name from the job goes through
/// <see cref="PaintJobStore.SafeName"/>. Files: docs/formats/paint-jobs.md, "Exported files".
/// </summary>
public static class PaintExport
{
    /// <summary>The surfaces whose own paint a pack leaves out, since it holds one image a skin.</summary>
    public static IReadOnlyList<PaintTarget> LeftOut(PaintJob job, string plane)
    {
        var part = job.Planes[plane];
        return part.Skins.SelectMany(s => s.Value.Surfaces
            .Where(c => c.Value.Count > 0 || part.Items.Any(i => i.Drawn.Any(d => d.Surface == c.Key && string.Equals(d.Skin, s.Key, StringComparison.OrdinalIgnoreCase))))
            .Select(c => new PaintTarget(s.Key, c.Key))).ToList();
    }

    /// <summary>Writes the export into <paramref name="folder"/> and answers the folder it made there. A pack repaints
    /// <paramref name="pattern"/>, a folder name under <c>ASSETS/GRAPHICS</c>. <paramref name="patterns"/> answers as for
    /// <see cref="PaintJobSkins.Skin"/>. Throws <see cref="InvalidDataException"/>, <see cref="IOException"/> or
    /// <see cref="UnauthorizedAccessException"/>, or on <paramref name="stop"/>, and then leaves nothing behind.</summary>
    public static string Write(string folder, PaintJob job, PaintExportKind kind, IReadOnlyList<PaintExportPlane> planes, string pattern, Func<string, string, PaintBitmap?> patterns, CancellationToken stop = default)
    {
        folder = Path.GetFullPath(folder);
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException(Lines.Format("paint.no_folder", folder));
        }

        if (InGitTree(folder))
        {
            throw new InvalidDataException(Lines.Format("paint.in_git", folder));
        }

        // Written under another name and renamed once whole, so a cut-off export never passes for one.
        string stage = Path.Combine(folder, Path.GetRandomFileName() + ".tmp");
        try
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, bytes) in planes.SelectMany(p => Files(job, kind, p, pattern, patterns)))
            {
                stop.ThrowIfCancellationRequested();
                string file = Path.Combine(stage, Free(name, taken.Contains));
                taken.Add(Path.GetRelativePath(stage, file));
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                AtomicFile.WriteAllBytes(file, bytes);
            }

            if (taken.Count == 0)
            {
                throw new InvalidDataException(Lines.Format("paint.no_textures", job.Name));
            }

            string made = Path.Combine(folder, Free(PaintJobStore.SafeName(job.Name), n => Path.Exists(Path.Combine(folder, n))));
            GameFileCopy.Move(stage, made);
            return made;
        }
        finally
        {
            GameFileCopy.TryDelete(stage);
        }
    }

    /// <summary>The file name of a skin or a copy, without an ending.</summary>
    internal static string NameOf(PaintTarget target) =>
        PaintJobStore.SafeName(target.Skin) + (target.Surface == null ? string.Empty : " " + PaintJobStore.SafeName(target.Surface));

    /// <summary>What follows the name in the file of one layer.</summary>
    internal static string EndingOf(PaintLayer layer) =>
        layer switch { PaintLayer.Zones => " (zones).png", PaintLayer.Paint => " (free paint).png", _ => " (surface).png" };

    /// <summary>The name, or the first with a number before its extension that is not taken.</summary>
    internal static string Free(string name, Func<string, bool> taken)
    {
        string free = name;
        for (int n = 2; taken(free); n++)
        {
            string extension = Path.GetExtension(name);
            free = string.Create(CultureInfo.InvariantCulture, $"{name[..^extension.Length]}-{n}{extension}");
        }

        return free;
    }

    /// <summary>One layer of a finished skin as a PNG. Zones are the three amounts in red, green and blue. Paint is the
    /// artwork with its own opacity, less what the erase layer took, so that layer has no picture.</summary>
    internal static byte[] LayerPng(PaintBitmap bm, PaintLayer layer)
    {
        int channels = layer == PaintLayer.Paint ? 4 : 3;
        byte[] into = new byte[bm.Width * bm.Height * channels];
        for (int y = 0; y < bm.Height; y++)
        {
            var row = into.AsSpan(y * bm.Width * channels, bm.Width * channels);
            int from = bm.At(0, y);
            switch (layer)
            {
                case PaintLayer.Zones:
                    for (int x = 0; x < bm.Width; x++)
                    {
                        (row[x * 3], row[(x * 3) + 1], row[(x * 3) + 2]) = (bm.Slot1[from + x], bm.Slot2[from + x], bm.Slot3[from + x]);
                    }

                    break;
                case PaintLayer.Paint:
                    bm.Overlay?.AsSpan(from * 4, row.Length).CopyTo(row);
                    break;
                case PaintLayer.Shading:
                    bm.Shading.AsSpan(from * 3, row.Length).CopyTo(row);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(layer), layer, "no picture of its own");
            }
        }

        return channels == 4 ? PngWriter.EncodeRgba(bm.Width, bm.Height, into) : PngWriter.EncodeRgb(bm.Width, bm.Height, into);
    }

    /// <summary>Whether <paramref name="folder"/> lies in a git working tree. A worktree's <c>.git</c> is a file. A folder above
    /// may be a link into a tree as well, but a drive's root has none to ask for.</summary>
    internal static bool InGitTree(string folder)
    {
        for (var at = new DirectoryInfo(folder); at != null; at = at.Parent)
        {
            if (Path.Exists(Path.Combine(at.FullName, ".git")) || (at is { Exists: true, Parent: not null } && at.ResolveLinkTarget(returnFinalTarget: true) is { } target && InGitTree(target.FullName)))
            {
                return true;
            }
        }

        return false;
    }

    // Each file's path and content, made one at a time: all of a plane's copies at 4x take hundreds of MB.
    private static IEnumerable<(string Name, byte[] Bytes)> Files(PaintJob job, PaintExportKind kind, PaintExportPlane plane, string pattern, Func<string, string, PaintBitmap?> patterns)
    {
        var part = job.Planes[plane.Node];
        var sizes = plane.Sizes ?? Array.Empty<PaintSkinSize>();
        patterns = PaintSkinSize.Bases(sizes, part, skin => job.ScaleOf(part.Skins.GetValueOrDefault(skin)), patterns);
        foreach (string skin in plane.Skins.Concat(part.Skins.Keys).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(s => !part.Skins.TryGetValue(s, out var its) || PaintSkinSize.Fits(sizes, s, its)))
        {
            if (PaintJobSkins.Skin(job, plane.Node, skin, null, patterns) is not { } shared)
            {
                continue;
            }

            if (kind == PaintExportKind.Pack)
            {
                yield return (Path.Combine("planes", Exact(plane.Node), "paint", Exact(pattern), Exact(skin) + ".BM"), shared.ToBytes());
                continue;
            }

            foreach (string? surface in (part.Skins.GetValueOrDefault(skin)?.Surfaces.Keys ?? Enumerable.Empty<string>()).Prepend(null))
            {
                var bm = surface == null ? shared : PaintJobSkins.Skin(job, plane.Node, skin, surface, patterns)!;
                string name = Path.Combine(PaintJobStore.SafeName(plane.Name), NameOf(new PaintTarget(skin, surface)));
                if (kind == PaintExportKind.Skins)
                {
                    yield return (name + ".png", PngWriter.EncodeRgba(bm.Width, bm.Height, PlanePainter.Tinted(bm, job.Colors)));
                    continue;
                }

                foreach (var layer in new[] { PaintLayer.Zones, PaintLayer.Paint, PaintLayer.Shading })
                {
                    yield return (name + EndingOf(layer), LayerPng(bm, layer));
                }
            }
        }
    }

    // A pack finds its files by these names, so one that is not safe as it stands has no file.
    private static string Exact(string name) =>
        PaintJobStore.SafeName(name) == name ? name : throw new InvalidDataException($"{name} is no folder name");
}
