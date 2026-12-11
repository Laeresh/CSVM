using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Hangar;

/// <summary>
/// The player's own decal pictures, the PNG and JPG files in <c>&lt;dataRoot&gt;/Decals</c>, each cut
/// to its centred square and scaled to <see cref="DecalPixels.Side"/>. The hangar's decal picker
/// offers them after the fifty stock decals. A pick copies the pixels into the plane, so the file may
/// go afterwards. Read on first use; a file that does not decode is skipped with a warning.
/// </summary>
public sealed class DecalFolder
{
    /// <summary>The folder under the data root.</summary>
    public const string DefaultFolder = "Decals";

    private static readonly string[] Extensions = { ".png", ".jpg", ".jpeg" };

    private readonly string? _dir;
    private readonly ConditionalWeakTable<byte[], StrongBox<int>> _found = new();
    private List<DecalPicture>? _pictures;

    /// <summary>A folder over <paramref name="dir"/>, or none for null.</summary>
    public DecalFolder(string? dir) => _dir = dir;

    /// <summary>The run's folder, none until the launcher opens one. No <c>--det</c> or test run
    /// reads the player's folder.</summary>
    public static DecalFolder Current { get; set; } = new(null);

    /// <summary>The pictures, sorted by file name.</summary>
    public IReadOnlyList<DecalPicture> Pictures => _pictures ??= Read();

    /// <summary>The folder at <paramref name="folder"/> under <paramref name="dataRoot"/>.</summary>
    public static DecalFolder Open(string dataRoot, string folder = DefaultFolder) => new(Path.Combine(dataRoot, folder));

    /// <summary><paramref name="source"/> cut to its centred square and scaled to a decal's side,
    /// as RGBA8. The source is changed.</summary>
    public static byte[] Fit(Image source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.IsCompressed())
        {
            source.Decompress();
        }

        source.ClearMipmaps();
        int w = source.GetWidth(), h = source.GetHeight(), side = Math.Min(w, h);
        var square = source.GetRegion(new Rect2I((w - side) / 2, (h - side) / 2, side, side));
        square.Convert(Image.Format.Rgba8);
        square.Resize(DecalPixels.Side, DecalPixels.Side, Image.Interpolation.Lanczos);
        return square.GetData();
    }

    /// <summary>The picture whose pixels <paramref name="pixels"/> are, or -1.</summary>
    public int IndexOf(byte[]? pixels)
    {
        if (pixels == null)
        {
            return -1;
        }

        return _found.GetValue(pixels, p =>
        {
            var pictures = Pictures;
            for (int i = 0; i < pictures.Count; i++)
            {
                if (ReferenceEquals(pictures[i].Pixels, p) || pictures[i].Pixels.AsSpan().SequenceEqual(p))
                {
                    return new StrongBox<int>(i);
                }
            }

            return new StrongBox<int>(-1);
        }).Value;
    }

    private List<DecalPicture> Read()
    {
        var pictures = new List<DecalPicture>();
        if (_dir == null || !Directory.Exists(_dir))
        {
            return pictures;
        }

        var files = Directory.EnumerateFiles(_dir)
            .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
        foreach (string file in files)
        {
            var image = Image.LoadFromFile(file);
            if (image == null || image.IsEmpty())
            {
                Log.Warn("core", $"decals: {Path.GetFileName(file)} does not decode, so the picker leaves it out");
                continue;
            }

            byte[] pixels = Fit(image);
            var shown = Image.CreateFromData(DecalPixels.Side, DecalPixels.Side, false, Image.Format.Rgba8, pixels);
            pictures.Add(new DecalPicture(Path.GetFileNameWithoutExtension(file), pixels, shown));
        }

        Log.Info("core", $"decals: {pictures.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)} in {_dir}");
        return pictures;
    }
}

/// <summary>One picture of a <see cref="DecalFolder"/>: its file name without the extension, its
/// decal pixels and the image the picker draws.</summary>
public sealed record DecalPicture(string Name, byte[] Pixels, Image Shown);
