using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Scene;

/// <summary>The <see cref="PaintModel"/> of each plane that a model pack or a plane mod draws. It is read off a bare build of the
/// plane, so this stands beside <see cref="PlaneBuilder"/> and the paint below both.</summary>
public static class PaintModels
{
    private static readonly ConditionalWeakTable<GameZ, Dictionary<string, (object Source, PaintModel? Model)>> Known = new();

    /// <summary>The model that draws <paramref name="node"/> in the original's place, or null where none does. Worked out once
    /// per archive and pack. ⚠ Main thread: the first call builds the plane.</summary>
    public static PaintModel? For(GameZ gamez, TextureArchive textures, string node)
    {
        if (!PaintModel.Possible(node) || gamez.FindByName(node) is not { } root)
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

    /// <summary>The surfaces of the plane at <paramref name="root"/> as it is drawn.</summary>
    public static PlaneSurfaces SurfacesOf(GameZ gamez, TextureArchive textures, GameZNode root) =>
        For(gamez, textures, root.Name)?.Surfaces ?? PlaneSurfaces.For(gamez, root);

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
                : picture != null && ReceivedPaint.IsName(group.Key) && group.Any(d => !d.Passes) && !group.Any(d => d.Clear) ? PaintModel.SizeOf(picture.GetWidth(), picture.GetHeight()) : null;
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
}
