using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CSVM.Extraction;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// Prototype: the install step's pass that fills <see cref="BlockCompression"/>'s cache. It builds each chapter's
/// archive and the 2D art as a flight does.
/// Shortcut: only the current graphics mode and HD pack. A switch of either leaves its pictures to the flight.
/// </summary>
public static class TextureWarmup
{
    /// <summary>Fills the cache for <paramref name="data"/>; <paramref name="progress"/> hears each chapter's name
    /// as it starts. Returns the pictures encoded, those skipped as cached or uncompressible, and the time.</summary>
    public static (int Filled, int Skipped, TimeSpan Took) Run(GameData data, Action<string>? progress = null, CancellationToken cancel = default)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int filled = 0, skipped = 0;
        using var queue = new BlockingCollection<Image>(boundedCapacity: 32);
        var workers = Enumerable.Range(0, Math.Max(1, System.Environment.ProcessorCount - 1)).Select(_ => Task.Run(() =>
        {
            foreach (var image in queue.GetConsumingEnumerable())
            {
                if (BlockCompression.Fill(image))
                    Interlocked.Increment(ref filled);
                else
                    Interlocked.Increment(ref skipped);
            }
        })).ToArray();

        try
        {
            progress?.Invoke("rimage");
            foreach (var art in data.Rimage.Images)
            {
                queue.Add(HdArt.Decode(HdTextures.Current.ForRimage(art.Key)) ?? TextureArchive.ImageOf(art), cancel);
            }
            foreach (var (chapter, _, missions) in ZbdManifest.Chapters)
            {
                progress?.Invoke(chapter);
                using var archive = new TextureArchive(data.LoadChapter(chapter, missions[0]).Textures);
                foreach (var image in archive.ColorPictures())
                {
                    queue.Add(image, cancel);
                }
            }
        }
        finally
        {
            queue.CompleteAdding();
            Task.WaitAll(workers);
        }
        return (filled, skipped, System.Diagnostics.Stopwatch.GetElapsedTime(start));
    }
}
