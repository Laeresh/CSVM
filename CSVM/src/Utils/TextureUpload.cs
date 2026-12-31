using System.Collections.Generic;
using Godot;

namespace CSVM.Utils;

/// <summary>
/// Every hand-over of an <see cref="Image"/> to a texture, its first picture or a repaint. Under the
/// separate render thread an upload is queued, and the render thread reads the Image later and drops
/// its reference there. A headless run queues a texture's creation too, since the dummy renderer
/// cannot create one on the caller's thread. An Image refilled in place with <c>SetData</c> swaps its
/// buffer under that reader, which then sees an empty or half-written picture.
/// ⚠ Never hand an Image to <see cref="ImageTexture.CreateFromImage"/> or
/// <see cref="ImageTexture.Update"/> directly, and never keep one to refill; go through this class.
/// </summary>
public static class TextureUpload
{
    // How many emptied holds are kept for the next uploads. A load queues thousands at once.
    private const int SpareHolds = 64;

    // Each queued Image, its reference count before the upload was queued, and the one-element array
    // holding its second native reference. Keep says the caller still owns the wrapper.
    private static readonly List<(Image Image, int Held, Godot.Collections.Array Hold, bool Keep)> Pending = new();

    // The emptied holds. Several pictures are repainted every frame, and a fresh engine array is
    // three objects, one of them finalisable.
    private static readonly Stack<Godot.Collections.Array> Spares = new();

    // A readable texture's current picture, kept so a copy needs no server readback.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ImageTexture, Image> Sources = new();

    /// <summary>A texture holding <paramref name="pixels"/> as its first picture.</summary>
    public static ImageTexture Create(int width, int height, Image.Format format, byte[] pixels) =>
        Create(Image.CreateFromData(width, height, false, format, pixels));

    /// <summary>A texture holding <paramref name="image"/> as its first picture, mip chain included.
    /// The image is held here until the render thread lets go, then disposed on this thread unless
    /// <paramref name="callerKeeps"/>.
    /// ⚠ Without <paramref name="callerKeeps"/>, hand over a fresh Image and never touch it again.</summary>
    public static ImageTexture Create(Image image, bool callerKeeps = false)
    {
        Release();
        Park(image, callerKeeps);
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>A colour texture as <see cref="Create(Image, bool)"/> makes it, block-compressed when
    /// <see cref="BlockCompression.On"/>. Never for a data map (ids, masks) or a picture repainted in place.</summary>
    public static ImageTexture CreateColor(Image image, bool fine = false)
    {
        if (BlockCompression.Lookup(image, fine, out var later) is { } cached)
            return Create(cached);
        var texture = Create(image);
        // A miss flies uncompressed until its encode, off this thread, swaps the picture in place.
        if (later != null)
        {
            BlockCompression.Defer(() =>
            {
                if (later() is { } compressed)
                    Callable.From(() => Swap(texture, compressed)).CallDeferred();
            });
        }
        return texture;
    }

    /// <summary>A texture as <see cref="Create(Image, bool)"/> makes it, whose picture
    /// <see cref="ReadBack"/> copies on this thread. The image is kept for the texture's lifetime.
    /// ⚠ Hand over a fresh Image and never change it.</summary>
    public static ImageTexture CreateReadable(Image image)
    {
        var texture = Create(image, callerKeeps: true);
        Sources.AddOrUpdate(texture, image);
        return texture;
    }

    /// <summary>A fresh copy of <paramref name="texture"/>'s picture, mip chain included. A texture from
    /// <see cref="CreateReadable"/> copies its kept image; any other is read back from the server,
    /// which waits on the render thread.</summary>
    public static Image ReadBack(Texture2D texture)
    {
        var copy = texture is ImageTexture image && Sources.TryGetValue(image, out var source)
            ? (Image)source.Duplicate()
            : (Image)texture.GetImage().Duplicate();
        // A block-compressed texture's readers edit texels, so they get them decoded.
        if (copy.IsCompressed())
            copy.Decompress();
        return copy;
    }

    /// <summary>A cube texture <paramref name="size"/> texels a side, one of <paramref name="slices"/> per
    /// depth. Every slice's Image is held here as a 2D upload's is.</summary>
    public static ImageTexture3D Create3D(int size, Image.Format format, IEnumerable<byte[]> slices)
    {
        Release();
        var images = new Godot.Collections.Array<Image>();
        foreach (var pixels in slices)
        {
            var image = Image.CreateFromData(size, size, false, format, pixels);
            Park(image, keep: false);
            images.Add(image);
        }
        var texture = new ImageTexture3D();
        texture.Create(format, size, size, size, false, images);
        // The queued upload holds its own references, so the list's go now, on this thread.
        ((Godot.Collections.Array)images).Dispose();
        return texture;
    }

    /// <summary>Replaces <paramref name="texture"/>'s pixels, which must keep its size and format.
    /// The bytes are copied here, so the caller may refill <paramref name="pixels"/> at once.
    /// </summary>
    public static void Replace(ImageTexture texture, int width, int height, Image.Format format, byte[] pixels) =>
        Replace(texture, Image.CreateFromData(width, height, false, format, pixels));

    /// <summary>Replaces <paramref name="texture"/>'s pixels with <paramref name="image"/>, mip chain
    /// included, which must keep the texture's size, format and mips. The image is held here until
    /// the render thread lets go.
    /// ⚠ Hand over a fresh Image and never touch it again.</summary>
    public static void Replace(ImageTexture texture, Image image)
    {
        Release();
        // A compressed texture keeps its format, so a repaint compresses to match.
        if (texture.GetFormat() is var format && format != image.GetFormat() && BlockCompression.IsBlock(format))
            image = BlockCompression.Apply(image, like: format);
        bool readable = Sources.TryGetValue(texture, out _);
        Park(image, keep: readable);
        if (readable)
        {
            Sources.AddOrUpdate(texture, image);
        }
        texture.Update(image);
    }

    // Replaces texture's picture with one of another format; materials holding it keep it.
    private static void Swap(ImageTexture texture, Image image)
    {
        if (!GodotObject.IsInstanceValid(texture))
        {
            image.Dispose();
            return;
        }
        Release();
        Park(image, keep: false);
        texture.SetImage(image);
    }

    // ⚠ Keep the second reference until the render thread is done. Godot swaps a wrapper's GC handle,
    // unlocked, when the count crosses between 1 and 2. A render-thread release reaching 1 would make
    // that swap there, racing the main thread and the finalizer.
    private static void Park(Image image, bool keep)
    {
        if (!Spares.TryPop(out var hold))
        {
            hold = new Godot.Collections.Array();
        }

        hold.Add(image);
        Pending.Add((image, image.GetReferenceCount(), hold, keep));
    }

    // Frees, on this thread, every Image the render thread no longer references. Newest first, so
    // an Image a caller handed over twice drops its later hold before the earlier one is judged.
    private static void Release()
    {
        for (int i = Pending.Count - 1; i >= 0; i--)
        {
            var (image, held, hold, keep) = Pending[i];
            if (image.GetReferenceCount() > held)
            {
                continue;
            }

            Pending.RemoveAt(i);
            if (Spares.Count < SpareHolds)
            {
                hold.Clear();
                Spares.Push(hold);
            }
            else
            {
                hold.Dispose();
            }

            if (!keep)
            {
                image.Dispose();
            }
        }
    }
}
