using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CSVM.Utils;

namespace CSVM.Mech3.Paint;

/// <summary>
/// The copies of paint jobs with unsaved work, one zip per job id in a folder of user data. The file work of a
/// write runs off the calling thread, one at a time. Engine-free.
/// </summary>
public sealed class PaintRecovery(string folder)
{
    private Task<string?> _writing = Task.FromResult<string?>(null);

    /// <summary>Gets whether a write still runs.</summary>
    public bool Writing => !_writing.IsCompleted;

    /// <summary>Gets the ids with a copy here, the newest first.</summary>
    public IReadOnlyList<string> Ids => Directory.Exists(folder)
        ? Directory.GetFiles(folder, "*.zip").OrderByDescending(File.GetLastWriteTimeUtc).Select(f => Path.GetFileNameWithoutExtension(f)!).ToList()
        : Array.Empty<string>();

    /// <summary>The job as it was last copied, its pictures held in memory. Throws as <see cref="PaintJobFile.Load"/> does.</summary>
    public PaintJob Load(string id) => PaintJobFile.FromZip(File.ReadAllBytes(At(id)));

    /// <summary>Starts writing the copy. Nothing may change <paramref name="job"/> afterwards. Call it only while
    /// <see cref="Writing"/> is false. The task gives the reason it failed, or null.</summary>
    public Task<string?> Write(string id, PaintJob job) => _writing = Task.Factory.StartNew<string?>(() =>
    {
        // A thread of its own: Drop waits for the write, and a full thread pool would hold it up.
        try
        {
            PaintJobFile.Save(job, At(id));
            return null;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Warn("world", $"[paint] no recovery copy of {id}: {e.Message}");
            return e.Message;
        }
    }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>Deletes the copy, once a write under way has ended.</summary>
    public void Drop(string id)
    {
        _writing.Wait();
        try
        {
            File.Delete(At(id));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // No folder yet, or a copy that is offered once more.
            Log.Info("world", $"[paint] the recovery copy of {id} stays: {e.Message}");
        }
    }

    // An id is a file name already. Anything else, which only a caller's mistake could bring, keeps its last part.
    private string At(string id) => Path.Combine(folder, Path.GetFileName(id) + ".zip");
}
