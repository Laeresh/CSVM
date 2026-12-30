using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CSVM.Mech3.Paint;

/// <summary>
/// What keeps the original's art out of the paint jobs the game ships. <see cref="Faults"/> reads the job's folder, which may
/// hold the painter's files alone. Nothing may hide under transparent texels or after a picture's end either. A second check,
/// <see cref="OriginalPicture"/>, compares the pictures with the player's own game files.
/// Engine-free. Rules: docs/formats/paint-jobs.md, "Shipped jobs".
/// </summary>
public static class ShippedPaintCheck
{
    // Two texels one original texel apart count where the original steps by this much, so flat paint never matches both.
    private const int Step = 16;
    private const int Near = 2;

    // TUNE: this many such pairs, and this share of those a picture covers, are no coincidence.
    private const int LeastPairs = 64;
    private const int ShareOfPairs = 4;

    private static readonly string[] Chunks = { "IHDR", "IDAT", "IEND" };

    /// <summary>What is wrong with the shipped job in <paramref name="folder"/>, empty where nothing is.</summary>
    public static IReadOnlyList<string> Faults(string folder)
    {
        var faults = new List<string>();
        PaintJob job;
        Dictionary<string, byte[]> written;
        try
        {
            job = PaintJobFile.Shipped(PaintJobs.ReaderOf(folder));
            written = PaintJobFile.ShippedFiles(job);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return new[] { e.Message };
        }

        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')))
        {
            if (!written.ContainsKey(file))
            {
                faults.Add($"{file} is no file of the job");
            }
        }

        // Git may have changed the line ends.
        static string Plain(byte[] text) => Encoding.UTF8.GetString(text).ReplaceLineEndings("\n").TrimEnd('\n');
        if (Plain(File.ReadAllBytes(Path.Combine(folder, PaintJobFile.DefinitionFile))) != Plain(written[PaintJobFile.DefinitionFile]))
        {
            faults.Add($"{PaintJobFile.DefinitionFile} is not as the painter writes it");
        }

        if (job.Factions.Count > 0)
        {
            faults.Add("it repaints factions as a player's job does");
        }

        foreach (var (node, plane) in job.Planes)
        {
            faults.AddRange(plane.Skins.Where(s => s.Value.Layout != null).Select(s => $"{node} {s.Key} is painted for a model the game does not ship"));
            if (plane.Items.Any(i => i.Image != null || i.Data != null))
            {
                faults.Add($"{node} has an item with the picture or the fields it was made from");
            }

            foreach (var image in PaintJobFile.ImagesOf(plane))
            {
                if (!IsPlain(image.Png()))
                {
                    faults.Add($"{image.File} holds more than its pixels");
                }

                if (image.Rgba() is not { } rgba)
                {
                    faults.Add($"{image.File} does not decode");
                }
                else if (Enumerable.Range(0, rgba.Length / 4).Any(i => rgba[(i * 4) + 3] == 0 && (rgba[i * 4] | rgba[(i * 4) + 1] | rgba[(i * 4) + 2]) != 0))
                {
                    faults.Add($"{image.File} has colour under a transparent texel");
                }
            }
        }

        return faults;
    }

    /// <summary>The first picture of <paramref name="job"/> that shows an original skin of <paramref name="names"/>, as plane and
    /// skin, or null. It is compared with the skin's shading, zones, artwork and its look in the job's colours.
    /// <paramref name="patterns"/> answers as for <see cref="PaintJobSkins.Skin"/>.
    /// ⚠ A resized or recoloured copy passes, so a person still looks at each job before it is committed.</summary>
    public static string? OriginalPicture(PaintJob job, IReadOnlyList<string> names, Func<string, string, PaintBitmap?> patterns)
    {
        foreach (var (node, plane) in job.Planes)
        {
            foreach (var (name, skin) in plane.Skins)
            {
                var images = skin.Surfaces.Values.Prepend(skin.Layers).SelectMany(l => l.Values)
                    .Concat(plane.Items.SelectMany(i => i.Drawn).Where(d => string.Equals(d.Skin, name, StringComparison.OrdinalIgnoreCase)).Select(d => d.Image))
                    .Select(i => (At: i, Rgba: i.Rgba())).Where(i => i.Rgba != null).ToList();
                int width = skin.Width * job.ScaleOf(skin), height = skin.Height * job.ScaleOf(skin);
                foreach (string pattern in images.Count == 0 ? Array.Empty<string>() : names)
                {
                    if (patterns(pattern, name) is not { } source || width % source.Width != 0 || height % source.Height != 0)
                    {
                        continue;
                    }

                    int apart = width / source.Width, rows = height / source.Height;
                    var bm = apart == 1 && rows == 1 ? source : PaintJobSkins.Scaled(source, apart, rows);
                    if (images.AsParallel().Any(i => Shows(i.At, i.Rgba!, bm, job.Colors, apart, rows)))
                    {
                        return $"{node} {name}";
                    }
                }
            }
        }

        return null;
    }

    private static bool Shows(PaintImage image, byte[] rgba, PaintBitmap bm, byte[][] colors, int apart, int rows)
    {
        return Like(i => (bm.Shading[i * 3], bm.Shading[(i * 3) + 1], bm.Shading[(i * 3) + 2]))
            || Like(i => (bm.Slot1[i], bm.Slot2[i], bm.Slot3[i]))
            || (bm.Overlay is { } art && Like(i => art[(i * 4) + 3] == 0 ? null : (art[i * 4], art[(i * 4) + 1], art[(i * 4) + 2])))
            || Like(i => bm.Tinted(i, colors));

        bool Like(Func<int, (byte R, byte G, byte B)?> original)
        {
            int covered = 0, same = 0;
            for (int y = 0; y < image.Height; y += rows)
            {
                int row = bm.At(0, image.Y + y) + image.X;
                for (int x = apart; x < image.Width; x++)
                {
                    int to = ((y * image.Width) + x) * 4, from = to - (apart * 4);
                    if (rgba[to + 3] == 0 || rgba[from + 3] == 0 || original(row + x) is not { } there || original(row + x - apart) is not { } here || Off(there, here.R, here.G, here.B) < Step)
                    {
                        continue;
                    }

                    covered++;
                    same += Off(there, rgba[to], rgba[to + 1], rgba[to + 2]) <= Near && Off(here, rgba[from], rgba[from + 1], rgba[from + 2]) <= Near ? 1 : 0;
                }
            }

            return same >= LeastPairs && same * ShareOfPairs >= covered;
        }
    }

    private static int Off((byte R, byte G, byte B) a, byte r, byte g, byte b) => Math.Max(Math.Abs(a.R - r), Math.Max(Math.Abs(a.G - g), Math.Abs(a.B - b)));

    // Only the header, the pixels and the end, with nothing after it: a text or a preview hides in any other chunk.
    private static bool IsPlain(byte[] png)
    {
        int at = 8;
        string kind = string.Empty;
        while (at + 12 <= png.Length && kind != Chunks[^1])
        {
            kind = Encoding.ASCII.GetString(png, at + 4, 4);
            long next = at + 12L + BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at));
            if (!Chunks.Contains(kind) || next > png.Length)
            {
                return false;
            }

            at = (int)next;
        }

        return kind == Chunks[^1] && at == png.Length;
    }
}
