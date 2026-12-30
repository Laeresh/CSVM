using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Mech3.Paint;
using CSVM.Utils;

namespace CSVM.UI.Paint;

/// <summary>
/// The painter's work in other paint programs. The button hands out a <see cref="PaintOutside"/> of the open skin or copy and
/// opens its folder. Each frame it takes what those programs saved, a save as one undo step, between two strokes.
/// Each press hands out a new copy, and the older ones go on working. A copy of a plane that is not open waits for it.
/// Whoever ends the job calls <see cref="Collect"/>, asks about <see cref="Left"/> and calls <see cref="Close"/>.
/// </summary>
internal sealed class PaintOutsideHand
{
    // A save shows within a second: at most this wait, the read, and the next frame.
    private const double LookSeconds = 0.25;

    private readonly PaintWorkbench _bench;
    private readonly List<PaintOutside> _copies = new();
    private Task<PaintOutside>? _writing;
    private Task<List<(PaintOutside From, PaintOutsideSave Save)>>? _looking;
    private double _rest;

    public PaintOutsideHand(PaintWorkbench bench)
    {
        _bench = bench;
        bench.Layers.Surface.Outside.Pressed += HandOut;
    }

    /// <summary>Gets a value indicating whether a copy is being written.</summary>
    public bool Writing => _writing != null;

    /// <summary>Gets the first copy with a save the job does not hold, or null. Ask after <see cref="Collect"/>.</summary>
    public PaintOutside? Left => _copies.Find(c => c.Left != null);

    /// <summary>Gets or sets the folder the copies go into.</summary>
    internal string Root { get; set; } = Path.Combine(UserData.Root, "PaintOutside");

    /// <summary>Gets or sets what opens a folder. ⚠ A test puts its own here, so no window opens.</summary>
    internal Func<string, string, FolderOpenResult> Opener { get; set; } = FolderOpener.Open;

    /// <summary>Shows a copy's folder in the system's file browser.</summary>
    public void Show(PaintOutside copy) => Opener(copy.Folder, "paint exchange folder");

    public void Step(double seconds)
    {
        if (_writing is { IsCompleted: true })
        {
            EndWriting();
        }

        if (_looking is { IsCompleted: true } looked)
        {
            if (_bench.Busy)
            {
                return;
            }

            _looking = null;
            foreach (var (from, save) in looked.Result.Where(s => s.From.Plane == _bench.Session?.Plane))
            {
                Take(from, save, step => _bench.Turn(step));
            }
        }

        _rest += seconds;
        var open = _copies.Where(c => c.Plane == _bench.Session?.Plane).ToArray();
        if (_looking == null && open.Length > 0 && _rest >= LookSeconds)
        {
            _rest = 0;
            _looking = Task.Run(() => open.SelectMany(c => c.Look().Select(s => (c, s))).ToList());
        }
    }

    /// <summary>Takes every save there is at once, before the job is saved or ends. Answers whether the job changed. Nothing is
    /// shown: the caller shows the session again, whose plane may be another one then.</summary>
    /// <param name="all">Opens the other planes that have a save waiting, too.</param>
    public bool Collect(PaintSession session, bool all)
    {
        Rest();
        bool changed = false;
        foreach (var copy in _copies.Where(c => c.Waiting).OrderBy(c => c.Plane != session.Plane).ThenBy(c => c.Plane, StringComparer.Ordinal).ToArray())
        {
            if (copy.Plane != session.Plane)
            {
                try
                {
                    if (!all)
                    {
                        continue;
                    }

                    session.Open(copy.Plane);
                }
                catch (InvalidDataException e)
                {
                    Log.Warn("ui", $"paint editor: {copy.Plane} does not open for what another program saved: {e.Message}");
                    continue;
                }
            }

            foreach (var save in copy.Look(last: true))
            {
                Take(copy, save, step =>
                {
                    if (step(session.Document!).Count > 0)
                    {
                        session.Changed();
                        changed = true;
                    }
                });
            }
        }

        return changed;
    }

    /// <summary>Gives up the saves the job does not hold.</summary>
    public void Forget()
    {
        Rest();
        _copies.ForEach(c => c.Forget());
    }

    /// <summary>Ends the job's copies and deletes their files. One with a save the job does not hold stays, for
    /// <see cref="PaintOutside.Sweep"/> to take later.</summary>
    public void Close()
    {
        Rest();
        foreach (var copy in _copies)
        {
            if (copy.Left is { } left)
            {
                Log.Warn("ui", $"paint editor: {copy.Folder} stays for now, since the job does not hold {left}");
            }
            else
            {
                copy.Delete();
            }
        }

        _copies.Clear();
    }

    // Waits for the work on other threads. What a look found is found again by the next.
    private void Rest()
    {
        _looking?.Wait();
        _looking = null;
        if (_writing is { } writing)
        {
            Task.WaitAny(writing);
            if (writing.IsCompletedSuccessfully)
            {
                _copies.Add(writing.Result);
            }

            _writing = null;
        }
    }

    private void HandOut()
    {
        _bench.Settle();
        if (_writing == null && _bench is { Document: { } document, Wanted: { } target, Session.Plane: { } plane })
        {
            var (root, look) = (Root, document.Brushed(target));
            _writing = Task.Run(() => PaintOutside.Write(root, plane, target, look));
        }
    }

    private void EndWriting()
    {
        var done = _writing!;
        _writing = null;
        try
        {
            var copy = done.GetAwaiter().GetResult();
            _copies.Add(copy);
            _bench.Messages.Tell(Lines.Format("paint.outside_written", copy.Folder));
            Show(copy);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Warn("ui", $"paint editor: no copy for another program: {e.Message}");
            _bench.Messages.Refuse(Lines.Format("paint.not_opened", e.Message));
        }
    }

    private void Take(PaintOutside from, PaintOutsideSave save, Action<Func<PaintDocument, IReadOnlyList<PaintChange>>> turn)
    {
        string? refusal = save.Fault switch
        {
            PaintOutsideFault.None => null,
            PaintOutsideFault.Size => Lines.Format("paint.outside_size", save.File, save.Size.Width, save.Size.Height, from.Size.Width, from.Size.Height),
            PaintOutsideFault.Shifted => Lines.Format("paint.outside_shifted", save.File),
            _ => Lines.Format("paint.outside_unreadable", save.File),
        };
        if (refusal == null)
        {
            turn(document =>
            {
                var changes = document.Bring(from.Target, save.Layer, save.Rgba!, save.Touched!);
                refusal = changes == null ? Lines.Text("paint.full") : null;
                return changes ?? Array.Empty<PaintChange>();
            });
        }

        from.Answer(save, refusal == null);
        if (refusal == null)
        {
            _bench.Messages.Clear();
        }
        else
        {
            Log.Info("ui", $"paint editor: {save.File} of another program is refused: {save.Fault}");
            _bench.Messages.Refuse(refusal);
        }
    }
}
