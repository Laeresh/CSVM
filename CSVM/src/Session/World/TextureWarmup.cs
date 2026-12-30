using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>
/// The prepare step that fills <see cref="BlockCompression"/>'s cache. It builds each chapter's archive as a flight
/// does. The 2D art stays uncompressed, as Godot's own 2D import leaves it. A stamp beside the cache records the
/// HD packs and graphics mode it last ran under, so startup offers it again only when those change.
/// Shortcut: only the current graphics mode. A switch of it is offered at the next start.
/// </summary>
public static class TextureWarmup
{
    // Bumped when the cache's file form or the encoder's choices change, so every player prepares again.
    private const int StampVersion = 1;

    private static string StampPath => Path.Combine(UserData.Root, "cache", "bc", "prepared.txt");

    /// <summary>Whether startup owes the prepare: compression on, an HD pack read, and no stamp for this pack
    /// set and graphics mode. Without a pack the shipped textures need none.</summary>
    public static bool Owed() =>
        BlockCompression.On && HdTextures.Current.Count > 0 && ReadStamp() != Stamp();

    /// <summary>Records the prepare as done, or declined, for this pack set and mode.</summary>
    public static void MarkDone()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StampPath)!);
        File.WriteAllText(StampPath, Stamp());
    }

    /// <summary>Fills the cache for <paramref name="data"/>. <paramref name="progress"/> hears each chapter's name,
    /// its place and the count as it starts. Returns the pictures encoded, those skipped as cached or
    /// uncompressible, and the time.</summary>
    public static (int Filled, int Skipped, TimeSpan Took) Run(GameData data, Action<string, int, int>? progress = null, CancellationToken cancel = default)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int filled = 0, skipped = 0;
        using var queue = new BlockingCollection<Image>(boundedCapacity: 32);
        var workers = Enumerable.Range(0, Math.Max(1, System.Environment.ProcessorCount - 1)).Select(_ => Task.Run(() =>
        {
            foreach (var image in queue.GetConsumingEnumerable())
            {
                if (!cancel.IsCancellationRequested && BlockCompression.Fill(image))
                    Interlocked.Increment(ref filled);
                else
                    Interlocked.Increment(ref skipped);
            }
        })).ToArray();

        var chapters = ZbdManifest.Chapters.ToList();
        try
        {
            for (int i = 0; i < chapters.Count && !cancel.IsCancellationRequested; i++)
            {
                var (chapter, _, missions) = chapters[i];
                progress?.Invoke(chapter, i, chapters.Count);
                using var archive = new TextureArchive(data.LoadChapter(chapter, missions[0]).Textures);
                foreach (var image in archive.ColorPictures())
                {
                    queue.Add(image, cancel);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The pictures already queued finish or are skipped; the rest wait for a flight.
        }
        finally
        {
            queue.CompleteAdding();
            Task.WaitAll(workers);
        }

        progress?.Invoke(string.Empty, chapters.Count, chapters.Count);
        return (filled, skipped, System.Diagnostics.Stopwatch.GetElapsedTime(start));
    }

    // The pack folder's top entries with their sizes and times, the graphics mode and the version.
    private static string Stamp()
    {
        var lines = new List<string> { $"v{StampVersion}", GraphicsMode.Enhanced ? "enhanced" : "original" };
        if (HdTextures.Current.Root is { } root && Directory.Exists(root))
        {
            foreach (var entry in new DirectoryInfo(root).EnumerateFileSystemInfos().OrderBy(static e => e.Name, StringComparer.Ordinal))
            {
                long size = entry is FileInfo file ? file.Length : 0;
                lines.Add($"{entry.Name}|{size}|{entry.LastWriteTimeUtc.Ticks}");
            }
        }

        return string.Join("\n", lines);
    }

    private static string? ReadStamp() => File.Exists(StampPath) ? File.ReadAllText(StampPath) : null;
}
