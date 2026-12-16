using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Utils;

namespace CSVM.Mech3;

/// <summary>A texture of a plane that takes paint, by its <c>.BM</c> name, in the game texture's size.</summary>
/// <param name="Surfaces">The names of its surfaces, or null where nobody knows them.</param>
public readonly record struct PaintSkinSize(string Skin, int Width, int Height, IReadOnlyList<string>? Surfaces = null);

/// <summary>
/// One paint job open in the editor, with the plane being painted as its <see cref="Document"/>. It knows what is
/// unsaved, saves it, and keeps a recovery copy while the painter rests. ⚠ Single-threaded as the document is: only
/// the recovery copy's file work leaves the calling thread. Engine-free.
/// </summary>
public sealed class PaintSession
{
    /// <summary>The seconds without a change before the recovery copy is written. Packing the layers takes up to 650 ms
    /// on the calling thread, so it must not fall between two strokes.</summary>
    public const double RestSeconds = 2.5;

    private readonly PaintJobStore _store;
    private readonly PaintRecovery _recovery;
    private readonly Func<string, string, PaintBitmap?> _patterns;
    private readonly Func<string, IReadOnlyList<PaintSkinSize>> _skins;
    private bool _painted;
    private bool _copyOwed;
    private double _rest;
    private Task<string?>? _copying;

    /// <param name="job">The job, which this session changes from here on.</param>
    /// <param name="skins">The paintable textures of a plane.</param>
    /// <param name="unsaved">True for a recovered job, which its file does not hold yet.</param>
    public PaintSession(PaintJobStore store, PaintRecovery recovery, string id, PaintJob job,
        Func<string, string, PaintBitmap?> patterns, Func<string, IReadOnlyList<PaintSkinSize>> skins, bool unsaved = false)
    {
        (_store, _recovery, Id, Job, _patterns, _skins, Unsaved) = (store, recovery, id, job, patterns, skins, unsaved);
    }

    /// <summary>Gets the job's id, which a save changes only where its folder has gone.</summary>
    public string Id { get; private set; }

    /// <summary>Gets the job. ⚠ The open plane's part is as it was at its last save or plane change.</summary>
    public PaintJob Job { get; }

    /// <summary>Gets the open plane's model node, or null before <see cref="Open"/>.</summary>
    public string? Plane { get; private set; }

    /// <summary>Gets the open plane's layers and undo history. Whoever changes it calls <see cref="Changed"/>.</summary>
    public PaintDocument? Document { get; private set; }

    public bool Unsaved { get; private set; }

    /// <summary>Opens a plane the job covers with all its paintable textures. The undo history of the one open before
    /// ends. Throws <see cref="InvalidDataException"/> where <see cref="PaintDocument"/> refuses, and the plane before it
    /// stays open.</summary>
    public void Open(string plane)
    {
        // shortcut: one plane's history at a time, since an HD plane's layers take hundreds of MB. Keep several if painters ask.
        Fold();
        var skins = _skins(plane);
        Job.Planes[plane] = Job.Planes[plane].Divided(name => skins.FirstOrDefault(s => string.Equals(s.Skin, name, StringComparison.OrdinalIgnoreCase)).Surfaces);
        var document = new PaintDocument(Job, plane, _patterns);
        foreach (var skin in skins)
        {
            try
            {
                document.AddSkin(skin.Skin, skin.Width, skin.Height);
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentException)
            {
                Log.Info("world", $"[paint] {plane}: {skin.Skin} takes no paint: {e.Message}");
            }
        }

        (Plane, Document) = (plane, document);
    }

    /// <summary>Adds a plane the job lacks, painted as the pattern <paramref name="pattern"/> or
    /// <paramref name="blank"/>, and opens it.</summary>
    public void AddPlane(string plane, string pattern, bool blank)
    {
        if (Job.Planes.ContainsKey(plane))
        {
            throw new ArgumentException($"{Job.Name} covers {plane} already");
        }

        Job.Planes[plane] = new PaintJobPlane { Base = pattern, Blank = blank };
        try
        {
            Open(plane);
        }
        catch (InvalidDataException)
        {
            Job.Planes.Remove(plane);
            throw;
        }

        Owe();
    }

    /// <summary>Sets one of the three default colours, red, green and blue.</summary>
    public void SetColour(int slot, byte[] rgb)
    {
        Job.Colors[slot] = rgb;
        if (Document is { } document)
        {
            document.Colors = Job.Colors.Select(c => (byte[])c.Clone()).ToArray();
        }

        Owe();
    }

    /// <summary>Notes a change of <see cref="Document"/>: after each finished stroke, undo and redo.</summary>
    public void Changed()
    {
        _painted = true;
        Owe();
    }

    /// <summary>Writes the job and drops the recovery copy. Throws what <see cref="PaintJobStore.Save"/> throws, and then the
    /// work stays unsaved here and in its recovery copy.</summary>
    public void Save()
    {
        Fold();
        string was = Id;
        Id = _store.Save(Id, Job);
        (Unsaved, _copyOwed) = (false, false);
        _recovery.Drop(was);
    }

    /// <summary>Gives the unsaved work up, its recovery copy with it.</summary>
    public void Discard()
    {
        (Unsaved, _copyOwed) = (false, false);
        _recovery.Drop(Id);
    }

    /// <summary>Writes the recovery copy at once and waits for it, for a window that goes without asking. Nothing is
    /// written where nothing is unsaved.</summary>
    public void KeepCopy()
    {
        if (Unsaved)
        {
            while (_recovery.Writing)
            {
                System.Threading.Thread.Sleep(1);
            }

            _recovery.Write(Id, Snapshot()).Wait();
            _copyOwed = false;
        }
    }

    /// <summary>One frame: starts the recovery copy once the painter has rested. Answers the reason a copy
    /// failed, once, or null.</summary>
    public string? Step(double seconds)
    {
        string? failed = null;
        if (_copying is { IsCompleted: true } done)
        {
            (failed, _copying) = (done.Result, null);
        }

        _rest += seconds;
        if (_copyOwed && _rest >= RestSeconds && !_recovery.Writing)
        {
            _copyOwed = false;
            _copying = _recovery.Write(Id, Snapshot());
        }

        return failed;
    }

    /// <summary>The job as it stands, unsaved work included, for another thread to read while painting goes on. Every plane
    /// in it is whole: painting replaces one and never changes it.</summary>
    public PaintJob Snapshot()
    {
        Fold();
        var copy = new PaintJob { Name = Job.Name, Colors = Job.Colors.ToArray(), Decals = Job.Decals, Scale = Job.Scale, Factions = Job.Factions };
        foreach (var (name, plane) in Job.Planes)
        {
            copy.Planes.Add(name, plane);
        }

        return copy;
    }

    private void Owe() => (Unsaved, _copyOwed, _rest) = (true, true, 0);

    private void Fold()
    {
        if (_painted && Document is { } document && Plane is { } plane)
        {
            Job.Planes[plane] = document.ToPlane();
            _painted = false;
        }
    }
}
