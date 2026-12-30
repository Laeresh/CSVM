using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>One texture of a drawn model that can take paint.</summary>
/// <param name="Texture">Its name on the model, without extension.</param>
/// <param name="Own">Whether the model brings it under a name of its own, so no original texture of that name counts.</param>
/// <param name="Width">The size a paint job gives the skin, as is <paramref name="Height"/>.</param>
/// <param name="Triangles">Every triangle that wears it, in the model's rest frame.</param>
/// <param name="Picture">The model's own picture of it, without zones, or null where it brings none.</param>
public sealed record PaintModelSkin(string Texture, bool Own, int Width, int Height, IReadOnlyList<PaintTriangle> Triangles, PaintBitmap? Picture);

/// <summary>
/// The textures of a plane that a model pack or a plane mod draws, their layout and what lies under the paint. A texture laid out as the original's keeps the original's surfaces, so a job painted on one fits the
/// other. Any other texture has surfaces and a <see cref="PaintLayout"/> of its own.
/// ⚠ <see cref="Base"/> answers the pack's own pixels. They are for a picture on this machine and never go into a job.
/// Rules: docs/formats/paint-jobs.md, "Planes drawn by a pack or a mod".
/// </summary>
public sealed class PaintModel
{
    // At the largest scale a skin gets the texture's own size, but never less than this many texels along its longer side.
    private const int LeastSide = 1024;
    private const int MostTimes = 4;

    private static readonly ConditionalWeakTable<GameZ, Dictionary<string, (object Source, PaintModel? Model)>> Known = new();

    private readonly Dictionary<string, (PaintModelSkin Skin, bool Original, PaintLayout? Layout)> _skins = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Pattern, string Skin, int Width, int Height), PaintBitmap?> _bases = new();
    private readonly ConcurrentDictionary<(string Skin, PaintLayout Layout), bool> _fits = new();
    private readonly AirframeLivery? _livery;

    /// <param name="stock">The surfaces of the original model it stands in for, null for a plane mod.</param>
    public PaintModel(IEnumerable<PaintModelSkin> skins, PlaneSurfaces? stock, AirframeLivery? livery = null)
    {
        _livery = livery;
        var own = new Dictionary<string, IReadOnlyList<PaintTriangle>>(StringComparer.OrdinalIgnoreCase);
        foreach (var skin in skins)
        {
            bool original = !skin.Own && stock?.Triangles(skin.Texture) is { } there && PaintLayout.Of(there)?.Fits(skin.Triangles) == true;
            var layout = original ? null : PaintLayout.Of(skin.Triangles);
            if ((original || layout != null) && _skins.TryAdd(PlanePainter.SkinNameFor(skin.Texture), (skin, original, layout)) && !original)
                own[skin.Texture] = skin.Triangles;
        }

        Surfaces = new PlaneSurfaces(own, stock);
    }

    /// <summary>Gets the surfaces of every texture: the original's, or the model's own where it is laid out anew.</summary>
    public PlaneSurfaces Surfaces { get; }

    /// <summary>The model that draws <paramref name="node"/> in the original's place, or null where none does. Worked out once
    /// per archive and pack. ⚠ Main thread: the first call builds the plane.</summary>
    public static PaintModel? For(GameZ gamez, TextureArchive textures, string node)
    {
        if (!Possible(node) || gamez.FindByName(node) is not { } root)
            return null;
        object source = (object?)ModAirframes.MeshesFor(node) ?? HdModels.Current;
        var known = Known.GetOrCreateValue(gamez);
        lock (known)
        {
            if (!known.TryGetValue(node, out var found) || found.Source != source)
                known[node] = found = (source, Read(gamez, textures, root));
            return found.Model;
        }
    }

    /// <summary><see cref="For"/> under a paint that asks for the model, else null.</summary>
    public static PaintModel? Under(PaintScheme? scheme, GameZ gamez, TextureArchive textures, string node) =>
        scheme?.OnModel == null && scheme?.Fits == null ? null : For(gamez, textures, node);

    /// <summary>Whether <paramref name="node"/> may be drawn by a pack or a mod. False costs nothing and is certain.</summary>
    public static bool Possible(string node) => HdModels.Current.Count > 0 || ModAirframes.MeshesFor(node) != null;

    /// <summary>The surfaces of the plane at <paramref name="root"/> as it is drawn.</summary>
    public static PlaneSurfaces SurfacesOf(GameZ gamez, TextureArchive textures, GameZNode root) =>
        For(gamez, textures, root.Name)?.Surfaces ?? PlaneSurfaces.For(gamez, root);

    /// <summary>The skins that can take paint, for <see cref="PaintSession"/>.</summary>
    public IReadOnlyList<PaintSkinSize> Skins() =>
        _skins.OrderBy(s => s.Key, StringComparer.OrdinalIgnoreCase).Select(s => new PaintSkinSize(
            s.Key, s.Value.Skin.Width, s.Value.Skin.Height, Surfaces.Of(s.Value.Skin.Texture)?.Names, this)).ToList();

    /// <summary>The layout a job records for paint on a skin, null where it is the original's.</summary>
    public PaintLayout? LayoutOf(string skin) => _skins.GetValueOrDefault(skin).Layout;

    /// <summary>Whether paint made for <paramref name="layout"/>, null for the original's, is right on this model's skin. Of a
    /// skin the model does not draw, only the original's is.</summary>
    public bool Fits(string skin, PaintLayout? layout) =>
        !_skins.TryGetValue(skin, out var its) ? layout == null : layout == null ? its.Original : _fits.GetOrAdd((skin, layout), _ => layout.Fits(its.Skin.Triangles));

    /// <summary>Whether an unpainted skin shows the model's own picture inside a paint job. The pattern's is laid out for another
    /// model there, and nothing of the pack's paints it.</summary>
    public bool ShowsPicture(string pattern, string skin, Func<string, string, PaintBitmap?> originals) =>
        _skins.TryGetValue(skin, out var its) && !its.Original && !its.Skin.Own && its.Skin.Picture != null
        && Painted(pattern, its.Skin, skin) == null && originals("FORTUNE", skin) != null;

    /// <summary>What lies under the paint of a skin. First comes the pack's own <c>.BM</c> or tint for the pattern, then the
    /// original's where the layout is the original's, then the model's own picture. Null where the skin takes no paint. Any
    /// thread. One whose size does not divide <paramref name="width"/> and <paramref name="height"/> is resampled to them.</summary>
    public PaintBitmap? Base(string pattern, string skin, Func<string, string, PaintBitmap?> originals, int width = 0, int height = 0)
    {
        if (!_skins.TryGetValue(skin, out var its))
            return originals(pattern, skin);
        if (width == 0)
            (width, height) = (its.Skin.Width * MostTimes, its.Skin.Height * MostTimes);
        lock (_bases)
        {
            if (!_bases.TryGetValue((pattern, skin, width, height), out var bm))
            {
                bm = Painted(pattern, its.Skin, skin) ?? (its.Original || its.Skin.Picture == null ? originals(pattern, skin)
                    : its.Skin.Own || originals("FORTUNE", skin) != null ? its.Skin.Picture : null);
                if (bm != null && (width % bm.Width != 0 || height % bm.Height != 0))
                    bm = Resized(bm, width, height);
                _bases[(pattern, skin, width, height)] = bm;
            }

            return bm;
        }
    }

    /// <summary>The size a job gives a texture the original game does not have.</summary>
    internal static (int Width, int Height) SizeOf(int width, int height)
    {
        // Whole multiples of the picture where they can be, so that it is not resampled.
        int longer = Math.Max(width, height), times = Math.Max(1, (LeastSide + longer - 1) / longer);
        int most = PaintJobFile.MaxSide / MostTimes;
        int Side(int side) => Math.Clamp((side * times) / MostTimes, 1, most);
        return (Side(width), Side(height));
    }

    /// <summary>A picture at another size, each texel the mean of those it covers.</summary>
    internal static PaintBitmap Resized(PaintBitmap from, int width, int height)
    {
        var made = new PaintBitmap
        {
            Width = width,
            Height = height,
            Shading = new byte[width * height * 3],
            Slot1 = new byte[width * height],
            Slot2 = new byte[width * height],
            Slot3 = new byte[width * height],
            Overlay = from.Overlay == null ? null : new byte[width * height * 4],
            HasOverlay = from.HasOverlay,
        };
        System.Threading.Tasks.Parallel.For(0, height, y =>
        {
            int top = (int)((long)y * from.Height / height), bottom = Math.Max(top + 1, (int)((long)(y + 1) * from.Height / height));
            for (int x = 0; x < width; x++)
            {
                int left = (int)((long)x * from.Width / width), right = Math.Max(left + 1, (int)((long)(x + 1) * from.Width / width));
                foreach (var (source, into, bytes) in new[] { (from.Shading, made.Shading, 3), (from.Slot1, made.Slot1, 1), (from.Slot2, made.Slot2, 1), (from.Slot3, made.Slot3, 1), (from.Overlay, made.Overlay, 4) })
                {
                    for (int c = 0; into != null && c < bytes; c++)
                    {
                        int sum = 0;
                        for (int v = top; v < bottom; v++)
                        {
                            for (int u = left; u < right; u++)
                                sum += source![(((v * from.Width) + u) * bytes) + c];
                        }

                        into[(((y * width) + x) * bytes) + c] = (byte)(sum / ((bottom - top) * (right - left)));
                    }
                }
            }
        });
        return made;
    }

    private static PaintModel? Read(GameZ gamez, TextureArchive textures, GameZNode root)
    {
        var builder = new PlaneBuilder(gamez, textures);
        if (builder.Bare(root) is not { } drawn)
            return null;
        var skins = new List<PaintModelSkin>();
        foreach (var group in drawn.Where(d => d.Texture.Length > 0).GroupBy(d => d.Texture, StringComparer.OrdinalIgnoreCase))
        {
            bool own = group.Any(d => d.Own);
            var picture = builder.OwnTexture(group.Key);
            (int Width, int Height)? size = !own ? textures.Lookup(group.Key) is { } game ? (game.Width, game.Height) : null

                // Glass, a decal or a cut-out of the pack's own would turn solid under paint. A propeller may share the body's texture.
                : picture != null && ReceivedPaint.IsName(group.Key) && group.Any(d => !d.Passes) && !group.Any(d => d.Clear) ? SizeOf(picture.GetWidth(), picture.GetHeight()) : null;
            if (size is var (width, height))
                skins.Add(new PaintModelSkin(group.Key, own, width, height, group.Select(d => d.Rest).ToList(), picture == null ? null : PictureOf(picture)));
        }

        return new PaintModel(skins, ModAirframes.MeshesFor(root.Name) == null ? PlaneSurfaces.For(gamez, root) : null, AirframeLivery.For(root.Name));
    }

    private static PaintBitmap PictureOf(ImageTexture texture)
    {
        using var image = TextureUpload.ReadBack(texture);
        image.ClearMipmaps();
        if (image.IsCompressed())
            image.Decompress();
        image.Convert(Image.Format.Rgb8);
        int width = image.GetWidth(), height = image.GetHeight();
        byte[] rgb = image.GetData();
        var made = new PaintBitmap { Width = width, Height = height, Shading = new byte[width * height * 3], Slot1 = new byte[width * height], Slot2 = new byte[width * height], Slot3 = new byte[width * height] };
        for (int y = 0; y < height; y++)
            rgb.AsSpan(y * width * 3, width * 3).CopyTo(made.Shading.AsSpan(made.At(0, y) * 3));
        return made;
    }

    // What the pack itself paints the skin with, in the order a plane without a job takes it (PlanePainter).
    private PaintBitmap? Painted(string pattern, PaintModelSkin its, string skin) =>
        _livery?.Mask(pattern, skin) ?? (its.Picture is { } picture ? _livery?.TintFor(pattern, its.Texture)?.Zones(picture) : null);
}
