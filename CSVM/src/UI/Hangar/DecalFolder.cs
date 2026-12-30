using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Hangar;

/// <summary>
/// The player's own decal pictures, the PNG and JPG files in <c>&lt;dataRoot&gt;/Mods/Decals</c>, each
/// scaled to fit a transparent <see cref="DecalPixels.Side"/> square, centred. Each decal picker, the hangar's and
/// the career's, offers them after the fifty stock decals as one list (<see cref="Count"/>, <see cref="At"/>,
/// <see cref="ItemOf"/>). A pick copies the pixels into the plane, so the file may go afterwards. Read on first
/// use; a file that does not decode is skipped with a warning.
/// </summary>
public sealed class DecalFolder
{
    /// <summary>The folder under the data root.</summary>
    public const string DefaultFolder = "Mods/Decals";

    // The image of a worn picture no file here holds, made on its first draw.
    private static readonly ConditionalWeakTable<byte[], Image> Worn = new();

    private static readonly string[] Extensions = { ".png", ".jpg", ".jpeg" };

    private readonly IReadOnlyList<string> _dirs;
    private readonly ConditionalWeakTable<byte[], StrongBox<int>> _found = new();
    private List<DecalPicture>? _pictures;

    /// <summary>The pictures of <paramref name="dirs"/>, a later folder's file winning its name.</summary>
    public DecalFolder(params string[] dirs) => _dirs = dirs;

    /// <summary>A folder of <paramref name="pictures"/> as read, for a test with no files.</summary>
    internal DecalFolder(IReadOnlyList<DecalPicture> pictures)
        : this() => _pictures = pictures.ToList();

    /// <summary>The run's folder, none until the launcher opens one. No <c>--det</c> or test run
    /// reads the player's folder.</summary>
    public static DecalFolder Current { get; set; } = new();

    /// <summary>The pictures, sorted by file name.</summary>
    public IReadOnlyList<DecalPicture> Pictures => _pictures ??= Read();

    /// <summary>How many decals a picker lists: the stock ones, then <see cref="Pictures"/>.</summary>
    public int Count => HangarPaintTables.DecalCount + Pictures.Count;

    /// <summary>The folder at <paramref name="folder"/> under <paramref name="dataRoot"/>.</summary>
    public static DecalFolder Open(string dataRoot, string folder = DefaultFolder) => new(ModFolders.Existing(dataRoot, folder).ToArray());

    /// <summary><paramref name="source"/> scaled so its longer side is a decal's side and centred on a
    /// transparent square, as RGBA8. The source is changed.</summary>
    public static byte[] Fit(Image source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.IsCompressed())
        {
            source.Decompress();
        }

        source.ClearMipmaps();
        const int side = DecalPixels.Side;
        int w = source.GetWidth(), h = source.GetHeight(), longer = Math.Max(w, h);
        int fw = Math.Max(1, (int)Math.Round((double)w * side / longer)), fh = Math.Max(1, (int)Math.Round((double)h * side / longer));
        source.Convert(Image.Format.Rgba8);
        source.Resize(fw, fh, Image.Interpolation.Lanczos);
        var square = Image.CreateEmpty(side, side, false, Image.Format.Rgba8);
        square.BlitRect(source, new Rect2I(0, 0, fw, fh), new Vector2I((side - fw) / 2, (side - fh) / 2));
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

    /// <summary>The picture a picker's item <paramref name="item"/> is, or null for a stock decal, whose index the item is.</summary>
    public DecalPicture? At(int item) => item >= HangarPaintTables.DecalCount && item < Count ? Pictures[item - HangarPaintTables.DecalCount] : null;

    /// <summary>The picker's item for a slot of stock decal <paramref name="decal"/> with the own picture <paramref name="own"/>
    /// over it, null for none. A picture no file here holds is -1.</summary>
    public int ItemOf(int decal, byte[]? own) =>
        own == null ? decal : IndexOf(own) is >= 0 and var at ? HangarPaintTables.DecalCount + at : -1;

    /// <summary>The image that shows <paramref name="own"/>, one per picture, whether or not its file is still here.</summary>
    public Image ShownOf(byte[] own) => IndexOf(own) is >= 0 and var at ? Pictures[at].Shown
        : Worn.GetValue(own, static p => Image.CreateFromData(DecalPixels.Side, DecalPixels.Side, false, Image.Format.Rgba8, p));

    private List<DecalPicture> Read()
    {
        var pictures = new List<DecalPicture>();
        if (_dirs.Count == 0)
        {
            return pictures;
        }

        var files = _dirs.SelectMany(Directory.EnumerateFiles)
            .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .GroupBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last())
            .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase);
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

        Log.Info("core", $"decals: {pictures.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)} in {string.Join(" and ", _dirs)}");
        return pictures;
    }
}

/// <summary>One picture of a <see cref="DecalFolder"/>: its file name without the extension, its
/// decal pixels and the image the picker draws.</summary>
public sealed record DecalPicture(string Name, byte[] Pixels, Image Shown);
