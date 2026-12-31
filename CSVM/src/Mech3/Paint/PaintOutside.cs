using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Utils;

namespace CSVM.Mech3.Paint;

/// <summary>Why a file another program saved is not taken.</summary>
public enum PaintOutsideFault
{
    None,

    /// <summary>No PNG that reads, also after <see cref="PaintOutside.Patience"/>.</summary>
    Unreadable,

    /// <summary>Not the size it went out in.</summary>
    Size,

    /// <summary>Most of it is a little off, as a change of colour profile leaves it.</summary>
    Shifted,
}

/// <summary>A file another program saved, read and compared. <see cref="Rgba"/> is the whole picture and <see cref="Touched"/>
/// holds 1 for each texel that changed. Both are null with a fault.</summary>
public sealed record PaintOutsideSave(PaintLayer Layer, string File, PaintOutsideFault Fault, (int Width, int Height) Size, byte[]? Rgba, byte[]? Touched)
{
    internal (DateTime Time, long Length) Stamp { get; init; }
}

/// <summary>
/// One copy of a skin's layers in a folder, for another paint program, and what comes back from it. Each file is compared
/// with what it held before, so only what that program changed comes in and paint of the editor stays.
/// ⚠ The files are never written again: the other program would not see that, and its next save would undo it.
/// They hold original texels, so none goes into a git working tree and <see cref="Delete"/> takes them away.
/// One thread at a time may use it, and <see cref="Look"/> may be on any. Engine-free.
/// </summary>
public sealed class PaintOutside
{
    private const int MostBytes = 64 * 1024 * 1024;

    // TUNE: up to this far off counts as a little, which no more than half of the picture may be.
    private const int Little = 32;

    private static readonly PaintLayer[] Layers = { PaintLayer.Zones, PaintLayer.Paint, PaintLayer.Shading };

    private readonly List<Sheet> _sheets = new();
    private readonly (int Width, int Height) _size;

    private PaintOutside(string plane, PaintTarget target, string folder, (int Width, int Height) size) => (Plane, Target, Folder, _size) = (plane, target, folder, size);

    /// <summary>Gets the model node of the plane it belongs to.</summary>
    public string Plane { get; }

    public PaintTarget Target { get; }

    public string Folder { get; }

    /// <summary>Gets the size the files have to keep.</summary>
    public (int Width, int Height) Size => _size;

    /// <summary>Gets how long a file may stay unreadable and unchanged, since a program may still be writing it.</summary>
    public TimeSpan Patience { get; internal set; } = TimeSpan.FromSeconds(2);

    /// <summary>Gets whether a file changed since it was last answered for.</summary>
    public bool Waiting => _sheets.Exists(s => StampOf(s.Path) is { } stamp && stamp != s.Seen);

    /// <summary>Gets the file name of a save the job does not hold, refused or not looked at yet, or null.</summary>
    public string? Left => _sheets.Find(s => s.Refused || (StampOf(s.Path) is { } stamp && stamp != s.Seen)) is { } sheet ? Path.GetFileName(sheet.Path) : null;

    /// <summary>Writes the layers of <paramref name="look"/> (<see cref="PaintDocument.Brushed"/>) into a new folder under
    /// <paramref name="root"/>. Throws <see cref="InvalidDataException"/> in a git working tree, <see cref="IOException"/> or
    /// <see cref="UnauthorizedAccessException"/>, and then leaves nothing behind.</summary>
    public static PaintOutside Write(string root, string plane, PaintTarget target, PaintBitmap look)
    {
        root = Path.GetFullPath(root);
        if (PaintExport.InGitTree(root))
        {
            throw new InvalidDataException(Lines.Format("paint.in_git", root));
        }

        string name = PaintExport.NameOf(target);
        string folder = Path.Combine(root, PaintExport.Free(name, n => Path.Exists(Path.Combine(root, n))));
        Directory.CreateDirectory(folder);
        var copy = new PaintOutside(plane, target, folder, (look.Width, look.Height));
        try
        {
            foreach (var layer in Layers)
            {
                byte[] png = PaintExport.LayerPng(look, layer);
                string file = Path.Combine(folder, name + PaintExport.EndingOf(layer));
                AtomicFile.WriteAllBytes(file, png);
                copy._sheets.Add(new Sheet(layer, file, PngImage.Decode(png)!.Rgba) { Seen = StampOf(file) ?? default });
            }

            return copy;
        }
        catch
        {
            copy.Delete();
            throw;
        }
    }

    /// <summary>Takes away what a run that crashed left under <paramref name="root"/>, once nobody has saved there for a day. So
    /// work of the other program can still be picked out of it.</summary>
    public static void Sweep(string root, DateTime now)
    {
        try
        {
            foreach (string folder in Directory.Exists(root) ? Directory.GetDirectories(root) : Array.Empty<string>())
            {
                if (Directory.GetFiles(folder).Select(File.GetLastWriteTimeUtc).Append(DateTime.MinValue).Max() < now - TimeSpan.FromDays(1))
                {
                    Empty(folder);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("world", $"[paint] {root} is not cleaned: {e.Message}");
        }
    }

    /// <summary>The files that were saved since each was last answered for, read and compared. A file that does not read is left
    /// out until it has been unreadable and unchanged for <see cref="Patience"/>. A save that changes nothing is done with
    /// here.</summary>
    /// <param name="last">Waits for no file: there will be no other look.</param>
    public IReadOnlyList<PaintOutsideSave> Look(bool last = false)
    {
        var saves = new List<PaintOutsideSave>();
        foreach (var sheet in _sheets)
        {
            // ⚠ The stamp first: a save during the read then counts as another one.
            if (StampOf(sheet.Path) is not { } stamp || stamp == sheet.Seen)
            {
                sheet.Failing = null;
                continue;
            }

            var save = Read(sheet) with { Stamp = stamp };
            if (save.Fault == PaintOutsideFault.Unreadable && !last)
            {
                // A file still being written changes, and each change waits anew.
                if (sheet.Failing?.Stamp != stamp)
                {
                    sheet.Failing = (DateTime.UtcNow, stamp);
                    continue;
                }

                if (DateTime.UtcNow - sheet.Failing.Value.Since < Patience)
                {
                    continue;
                }
            }

            sheet.Failing = null;
            if (save.Fault == PaintOutsideFault.None && !save.Touched.AsSpan().ContainsAnyExcept((byte)0))
            {
                (sheet.Seen, sheet.Refused) = (stamp, false);
                continue;
            }

            saves.Add(save);
        }

        return saves;
    }

    /// <summary>Notes the answer to a save. The next one is compared with it where it was taken, and else with the one
    /// before.</summary>
    public void Answer(PaintOutsideSave save, bool taken)
    {
        var sheet = _sheets.Find(s => s.Layer == save.Layer)!;
        (sheet.Seen, sheet.Refused) = (save.Stamp, !taken);
        if (taken)
        {
            // A texel inside the tolerance keeps its old value here, so small steps add up over some saves.
            for (int i = 0; i < save.Touched!.Length; i++)
            {
                if (save.Touched[i] != 0)
                {
                    save.Rgba.AsSpan(i * 4, 4).CopyTo(sheet.Held.AsSpan(i * 4));
                }
            }
        }
    }

    /// <summary>Gives up every save the job does not hold.</summary>
    public void Forget()
    {
        foreach (var sheet in _sheets)
        {
            (sheet.Seen, sheet.Refused) = (StampOf(sheet.Path) ?? sheet.Seen, false);
        }
    }

    /// <summary>Deletes the three files with the other program's backups of them. What the player saved beside them under
    /// another name stays, and then the folder does.</summary>
    public void Delete() => Empty(Folder);

    private static void Empty(string folder)
    {
        try
        {
            foreach (string file in Directory.GetFiles(folder).Where(f => Array.Exists(Layers, l => Path.GetFileName(f).Contains(PaintExport.EndingOf(l), StringComparison.OrdinalIgnoreCase))))
            {
                File.Delete(file);
            }

            if (!Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("world", $"[paint] {folder} stays: {e.Message}");
        }
    }

    // Null where there is no file, as while a program replaces it.
    private static (DateTime Time, long Length)? StampOf(string path)
    {
        try
        {
            return new FileInfo(path) is { Exists: true } file ? (file.LastWriteTimeUtc, file.Length) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static byte[]? BytesOf(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > MostBytes)
            {
                return null;
            }

            byte[] bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return bytes;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private PaintOutsideSave Read(Sheet sheet)
    {
        PaintOutsideSave Refuse(PaintOutsideFault fault, (int Width, int Height) size = default) => new(sheet.Layer, Path.GetFileName(sheet.Path), fault, size, null, null);
        if (BytesOf(sheet.Path) is not { } png || PngImage.ReadSize(png, any: true) is not { } size)
        {
            return Refuse(PaintOutsideFault.Unreadable);
        }

        if (size != _size)
        {
            return Refuse(PaintOutsideFault.Size, size);
        }

        if (PngImage.DecodeAny(png)?.Rgba is not { } rgba)
        {
            return Refuse(PaintOutsideFault.Unreadable);
        }

        byte[] touched = new byte[rgba.Length / 4];
        int little = 0;
        for (int i = 0; i < touched.Length; i++)
        {
            int apart = PaintCoat.Apart(sheet.Held.AsSpan(i * 4, 4), rgba.AsSpan(i * 4, 4));
            if (apart > PaintCoat.Tolerance)
            {
                touched[i] = 1;
                little += apart <= Little ? 1 : 0;
            }
        }

        return little > touched.Length / 2 ? Refuse(PaintOutsideFault.Shifted, size)
            : new PaintOutsideSave(sheet.Layer, Path.GetFileName(sheet.Path), PaintOutsideFault.None, size, rgba, touched);
    }

    private sealed class Sheet(PaintLayer layer, string path, byte[] held)
    {
        public PaintLayer Layer { get; } = layer;

        public string Path { get; } = path;

        // What the other program's file held when it was last taken.
        public byte[] Held { get; } = held;

        public (DateTime Time, long Length) Seen { get; set; }

        public (DateTime Since, (DateTime Time, long Length) Stamp)? Failing { get; set; }

        public bool Refused { get; set; }
    }
}
