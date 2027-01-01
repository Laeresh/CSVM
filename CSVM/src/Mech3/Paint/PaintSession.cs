using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Utils;

namespace CSVM.Mech3.Paint;

/// <summary>A texture of a plane that takes paint, by its <c>.BM</c> name, in the game texture's size.</summary>
/// <param name="Surfaces">The names of its surfaces, or null where nobody knows them.</param>
/// <param name="Model">The model that draws the plane in the original's place, or null.</param>
public readonly record struct PaintSkinSize(string Skin, int Width, int Height, IReadOnlyList<string>? Surfaces = null, PaintModel? Model = null)
{
    /// <summary>What lies under the paint of <paramref name="part"/>, as <see cref="PaintJobSkins.Skin"/> asks for it, on a plane
    /// with these <paramref name="skins"/>.</summary>
    internal static Func<string, string, PaintBitmap?> Bases(IReadOnlyList<PaintSkinSize> skins, PaintJobPlane part, Func<string, int> scaleOf, Func<string, string, PaintBitmap?> patterns) =>
        (pattern, skin) =>
        {
            var size = Of(skins, skin);
            var its = part.Skins.GetValueOrDefault(skin);
            int scale = scaleOf(skin);
            return size.Model is { } model ? model.Base(pattern, skin, patterns, (its?.Width ?? size.Width) * scale, (its?.Height ?? size.Height) * scale) : patterns(pattern, skin);
        };

    /// <summary>Whether a job's paint of a skin is right on a plane with these <paramref name="skins"/>.</summary>
    internal static bool Fits(IReadOnlyList<PaintSkinSize> skins, string skin, PaintJobSkin its) =>
        Of(skins, skin).Model is { } model ? model.Fits(skin, its.Layout) : its.Layout == null;

    internal static PaintSkinSize Of(IReadOnlyList<PaintSkinSize> skins, string skin) =>
        skins.FirstOrDefault(s => string.Equals(s.Skin, skin, StringComparison.OrdinalIgnoreCase));
}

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
    private IReadOnlyList<PaintSkinSize> _sizes = Array.Empty<PaintSkinSize>();
    private List<(PaintItem? Shown, PaintItem Whole)> _cut = new();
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

    /// <summary>Gets the skins of the open plane whose paint is for another layout than the model drawn now. The document does not
    /// hold them, they take no paint, and a save writes them as they were.</summary>
    public IReadOnlySet<string> Aside { get; private set; } = new HashSet<string>();

    public bool Unsaved { get; private set; }

    /// <summary>Opens a plane the job covers with all its paintable textures. The undo history of the one open before
    /// ends. Throws <see cref="InvalidDataException"/> where <see cref="PaintDocument"/> refuses, and the plane before it
    /// stays open.</summary>
    public void Open(string plane)
    {
        // shortcut: one plane's history at a time, since an HD plane's layers take hundreds of MB. Keep several if painters ask.
        Fold();
        var skins = _skins(plane);
        var part = Job.Planes[plane] = Job.Planes[plane].Divided(name => PaintSkinSize.Of(skins, name).Surfaces);
        var aside = part.Skins.Where(s => !PaintSkinSize.Fits(skins, s.Key, s.Value)).Select(s => s.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (shown, cut) = Without(part, aside);
        var painted = new PaintJob { Name = Job.Name, Colors = Job.Colors, Scale = Job.Scale };
        painted.Planes[plane] = shown;
        var document = new PaintDocument(painted, plane, PaintSkinSize.Bases(skins, part, name => Job.ScaleOf(part.Skins.GetValueOrDefault(name)), _patterns));
        foreach (var skin in skins.Where(s => !aside.Contains(s.Skin)))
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

        (Plane, Document, _sizes, Aside, _cut) = (plane, document, skins, aside, cut);
        if (aside.Count > 0)
        {
            Log.Info("world", $"[paint] {plane}: {string.Join(", ", aside)} painted for another layout, kept as they are");
        }
    }

    /// <summary>Adds planes the job lacks, each painted as the pattern <paramref name="pattern"/> or
    /// <paramref name="blank"/>, and opens the first.</summary>
    public void AddPlanes(IReadOnlyList<string> planes, string pattern, bool blank)
    {
        if (planes.FirstOrDefault(Job.Planes.ContainsKey) is { } covered)
        {
            throw new ArgumentException($"{Job.Name} covers {covered} already");
        }

        foreach (string plane in planes)
        {
            Job.Planes[plane] = new PaintJobPlane { Base = pattern, Blank = blank };
        }

        try
        {
            Open(planes[0]);
        }
        catch (InvalidDataException)
        {
            foreach (string plane in planes)
            {
                Job.Planes.Remove(plane);
            }

            throw;
        }

        Owe();
    }

    /// <summary>Paints <paramref name="skin"/> of the open plane at <paramref name="scale"/> (<see cref="PaintJob.IsSkinScale"/>)
    /// from here on, its paint resampled (<see cref="PaintJobPlane.Rescaled"/>). The plane opens again, so its undo history ends.</summary>
    public void Rescale(string skin, int scale)
    {
        if (!PaintJob.IsSkinScale(scale) || Plane is not { } plane || Document is not { } document || !document.Targets.Contains(new PaintTarget(skin)))
        {
            throw new ArgumentException($"{skin} cannot be painted at {scale}x");
        }

        int from = document.ScaleOf(skin);
        if (from == scale)
        {
            return;
        }

        Fold();
        var before = Job.Planes[plane];

        // A copy that lists the skin, never the job's own plane: a snapshot shares that with the recovery copy and an export.
        var part = before;
        if (!part.Skins.ContainsKey(skin))
        {
            part = new PaintJobPlane { Base = before.Base, Blank = before.Blank };
            foreach (var (name, its) in before.Skins)
            {
                part.Skins.Add(name, its);
            }

            part.Items.AddRange(before.Items);
            var size = PaintSkinSize.Of(_sizes, skin);
            part.Skins[skin] = new PaintJobSkin(size.Width, size.Height) { Layout = size.Model?.LayoutOf(skin) };
        }

        Job.Planes[plane] = part.Rescaled(skin, from, scale, Job.Scale);
        try
        {
            Open(plane);
            if (Document!.FinishedTexels > PaintJobFile.MaxPlaneTexels)
            {
                throw new InvalidDataException($"{skin} at {scale}x takes the plane past {PaintJobFile.MaxPlaneTexels} texels");
            }
        }
        catch (InvalidDataException)
        {
            Job.Planes[plane] = before;
            Open(plane);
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

    /// <summary>Sets the suggested decal of the nose, the tail or the wing, -1 for none.</summary>
    public void SetDecal(int slot, int decal)
    {
        // A new array, since a snapshot shares the old one with the recovery copy and an export.
        int[] decals = Job.Decals?.ToArray() ?? new[] { -1, -1, -1 };
        decals[slot] = decal;
        Job.Decals = decals;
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

    // The plane without the skins put aside, and each item that loses pieces by it. One that loses all is not shown.
    private static (PaintJobPlane Shown, List<(PaintItem? Shown, PaintItem Whole)> Cut) Without(PaintJobPlane part, HashSet<string> aside)
    {
        var cut = new List<(PaintItem?, PaintItem)>();
        if (aside.Count == 0)
        {
            return (part, cut);
        }

        var shown = new PaintJobPlane { Base = part.Base, Blank = part.Blank };
        foreach (var (name, skin) in part.Skins.Where(s => !aside.Contains(s.Key)))
        {
            shown.Skins.Add(name, skin);
        }

        foreach (var item in part.Items)
        {
            var left = item.Drawn.Where(d => !aside.Contains(d.Skin)).ToList();
            var kept = left.Count == item.Drawn.Count ? item : left.Count == 0 ? null : item.With(left);
            if (kept != null)
            {
                shown.Items.Add(kept);
            }

            if (kept != item)
            {
                cut.Add((kept, item));
            }
        }

        return (shown, cut);
    }

    private void Owe() => (Unsaved, _copyOwed, _rest) = (true, true, 0);

    private void Fold()
    {
        if (_painted && Document is { } document && Plane is { } plane)
        {
            var (before, now) = (Job.Planes[plane], document.ToPlane());
            foreach (var (name, skin) in now.Skins)
            {
                // The first record stays. A job that takes a new one at each pack's small change would drift off its paint.
                skin.Layout = before.Skins.GetValueOrDefault(name)?.Layout ?? PaintSkinSize.Of(_sizes, name).Model?.LayoutOf(name);
            }

            foreach (string name in Aside)
            {
                now.Skins[name] = before.Skins[name];
            }

            // An item unchanged since the plane opened gets the pieces back that the document never saw.
            for (int i = 0; i < now.Items.Count; i++)
            {
                now.Items[i] = _cut.Find(c => ReferenceEquals(c.Shown, now.Items[i])).Whole ?? now.Items[i];
            }

            now.Items.InsertRange(0, _cut.Where(c => c.Shown == null).Select(c => c.Whole));
            Job.Planes[plane] = now;
            _painted = false;
        }
    }

}
