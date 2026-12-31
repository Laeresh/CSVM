using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CSVM.Mech3.Paint;
using CSVM.Utils;

namespace CSVM.UI.Paint;

/// <summary>
/// What a stroke on the 3D view still has to do, in order. A projection runs on another thread, one at a time, and its
/// masks come back to the thread that calls <see cref="Take"/>. A step of the document waits for the projections before it.
/// Engine-free.
/// </summary>
internal sealed class PaintQueue
{
    private readonly Queue<(Task<IReadOnlyDictionary<PaintTarget, PaintMask>>? Work, Action<IReadOnlyDictionary<PaintTarget, PaintMask>?> Then)> _steps = new();
    private readonly TimeSpan _patience;
    private CancellationTokenSource _stop = new();
    private Task _last = Task.CompletedTask;

    /// <param name="patience">How long <see cref="Finish"/> waits for one projection before it gives it up.</param>
    public PaintQueue(TimeSpan patience) => _patience = patience;

    public bool IsEmpty => _steps.Count == 0;

    /// <summary>Adds a step of the document. With nothing before it, it happens at once.</summary>
    public void Add(Action step)
    {
        _steps.Enqueue((null, _ => step()));
        Take();
    }

    /// <summary>Starts <paramref name="work"/> once the projections before it are done, and hands its masks to
    /// <paramref name="then"/>.</summary>
    public void Add(Func<CancellationToken, IReadOnlyDictionary<PaintTarget, PaintMask>> work, Action<IReadOnlyDictionary<PaintTarget, PaintMask>> then)
    {
        var stop = _stop.Token;
        var task = _last.ContinueWith(
            _ =>
            {
                stop.ThrowIfCancellationRequested();
                return work(stop);
            },
            CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        _last = task;
        _steps.Enqueue((task, masks =>
        {
            if (masks != null)
            {
                then(masks);
            }
        }
        ));
    }

    /// <summary>Does every step that is ready, up to the first projection still running.</summary>
    public void Take()
    {
        while (_steps.TryPeek(out var step) && step.Work?.IsCompleted != false)
        {
            _steps.Dequeue();
            Do(step.Work, step.Then);
        }
    }

    /// <summary>Waits for all of it. ⚠ A projection that does not end is cancelled and lost, with those after it, so the
    /// window cannot hang on one. The document's own steps all happen.</summary>
    public void Finish()
    {
        for (Take(); _steps.TryPeek(out var step); Take())
        {
            if (Task.WaitAny(new Task[] { step.Work! }, _patience) >= 0)
            {
                continue;
            }

            _stop.Cancel();
            (_stop, _last) = (new CancellationTokenSource(), Task.CompletedTask);
            int lost = 0;
            while (_steps.TryDequeue(out var left))
            {
                bool done = left.Work?.IsCompleted != false;
                lost += done ? 0 : 1;
                Do(done ? left.Work : null, left.Then);
            }

            Log.Warn("ui", $"paint editor: a projection did not end in {_patience.TotalSeconds:0} s, so {lost} step(s) of a stroke are lost");
        }
    }

    private static void Do(Task<IReadOnlyDictionary<PaintTarget, PaintMask>>? work, Action<IReadOnlyDictionary<PaintTarget, PaintMask>?> then)
    {
        if (work?.Exception is { } failed)
        {
            Log.Error("ui", $"paint editor: a step of a stroke failed: {failed.InnerException}");
        }

        then(work?.IsCompletedSuccessfully == true ? work.Result : null);
    }
}
