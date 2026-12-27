using System;
using System.Runtime.CompilerServices;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The pictures of the player's own people (<see cref="ModPeople"/>) for the personnel file, cropped to its photo box. They
/// print in the shipped photos' brown unless the person's file keeps their colours. Each is read once, on its first look.
/// </summary>
internal static class PersonPhotos
{
    /// <summary>A photo's size in pixels, the shipped ones'.</summary>
    internal const int Width = OwnCaptain.PictureWidth, Height = OwnCaptain.PictureHeight;

    /// <summary>The white paper round a photo in pixels, the shipped ones'.</summary>
    internal const int Edge = 14;

    /// <summary>The colour of that paper.</summary>
    internal static readonly Color Paper = new("f0ece1");

    // The share of the pixels at either end of the grey range that goes to full black or white. The inks run from dark to
    // light. data/crew_photos/crew_photos.py prints the shipped photos with the same.
    private const float Clip = 0.01f;

    private static readonly Color[] Inks = { new("100a08"), new("8c7963"), new("faf8f0") };

    private static readonly ConditionalWeakTable<ModPerson, StrongBox<Image?>> Read = new();
    private static readonly ConditionalWeakTable<byte[], StrongBox<Image?>> Prints = new();

    /// <summary>The picture of the hand whose <see cref="CrewMember.Person"/> is <paramref name="id"/>. Null for a hand of the
    /// career's own, an unknown person and a picture that does not decode; the shipped photo shows then.</summary>
    public static Image? Of(string? id) =>
        ModPeople.Current.Find(id) is { Picture: { } path } person ? Read.GetValue(person, p => new StrongBox<Image?>(Load(path, p.KeepColours))).Value : null;

    /// <summary>The player's own picture of their captain (<see cref="OwnCaptain.Picture"/>), printed as <see cref="Of"/>'s are; null where it holds none.</summary>
    internal static Image? OfCaptain(byte[]? picture) =>
        picture == null ? null : Prints.GetValue(picture, p => new StrongBox<Image?>(OwnCaptain.Unpack(p) is { } greys ? OnPaper(Ink(greys)) : null)).Value;

    /// <summary>What shows <paramref name="captain"/>: their own picture, else the shipped photo, or null for neither.</summary>
    internal static BoardArt? ArtOf(OwnCaptain captain) =>
        OfCaptain(captain.Picture) is { } print ? new BoardArt(BoardArtLibrary.Held, "captain", Pixels: print)
        : CrewFiles.Shipped.PhotoPath(captain.Photo) is { } path ? new BoardArt(BoardArtLibrary.Loose, path) : null;

    /// <summary>The picture file at <paramref name="path"/> as <see cref="OwnCaptain.Picture"/> keeps it, or null when it does not decode.</summary>
    internal static byte[]? Packed(string path) => Decode(path) is { } image ? OwnCaptain.Pack(Greys(Cut(image))) : null;

    /// <summary><paramref name="source"/> as a photo on its paper. One too wide loses both sides alike and one too tall its foot, since a
    /// face stands high in a picture. The source is changed.</summary>
    internal static Image Print(Image source, bool keepColours)
    {
        var photo = Cut(source);
        return OnPaper(keepColours ? photo : Ink(Greys(photo)));
    }

    // The photo's crop at its size.
    private static Image Cut(Image source)
    {
        if (source.IsCompressed())
        {
            source.Decompress();
        }

        source.ClearMipmaps();
        source.Convert(Image.Format.Rgba8);
        int w = source.GetWidth(), h = source.GetHeight();
        int cw = Math.Clamp((int)Math.Round((double)h * Width / Height), 1, w), ch = Math.Clamp((int)Math.Round((double)w * Height / Width), 1, h);
        var cut = source.GetRegion(new Rect2I((w - cw) / 2, 0, cw, ch));
        cut.Resize(Width, Height, Image.Interpolation.Lanczos);

        // Over white, so a see-through ground prints as paper.
        var photo = Image.CreateEmpty(Width, Height, false, Image.Format.Rgba8);
        photo.Fill(Colors.White);
        photo.BlendRect(cut, new Rect2I(0, 0, Width, Height), Vector2I.Zero);
        return photo;
    }

    private static Image OnPaper(Image photo)
    {
        var inner = new Rect2I(Edge, Edge, Width - (2 * Edge), Height - (2 * Edge));
        var print = Image.CreateEmpty(Width, Height, false, Image.Format.Rgba8);
        print.Fill(Paper);
        print.BlitRect(photo, inner, inner.Position);
        return print;
    }

    // shortcut: decodes on the main thread, so a very large picture holds the first look at its file. Decode it on a worker, as
    // ComposedBoardView.Warm does, once a player's pack shows the wait.
    private static Image? Load(string path, bool keepColours)
    {
        if (Decode(path) is { } image)
        {
            return Print(image, keepColours);
        }

        Log.Warn("core", $"person picture {path} does not decode, so a shipped photo stands in");
        return null;
    }

    private static Image? Decode(string path)
    {
        byte[] bytes = FileAccess.GetFileAsBytes(path);
        var image = new Image();
        var read = ModPeople.IsPng(bytes) switch
        {
            true => image.LoadPngFromBuffer(bytes),
            false => image.LoadJpgFromBuffer(bytes),
            null => Error.FileUnrecognized,
        };
        return read == Error.Ok && !image.IsEmpty() ? image : null;
    }

    private static byte[] Greys(Image photo)
    {
        byte[] data = photo.GetData(), greys = new byte[data.Length / 4];
        for (int i = 0; i < greys.Length; i++)
        {
            greys[i] = (byte)(((data[i * 4] * 299) + (data[(i * 4) + 1] * 587) + (data[(i * 4) + 2] * 114)) / 1000);
        }

        return greys;
    }

    // The greys stretched to the whole range and printed in the photos' brown.
    private static Image Ink(byte[] greys)
    {
        int count = greys.Length;
        byte[] data = new byte[count * 4];
        int[] tally = new int[256];
        foreach (byte grey in greys)
        {
            tally[grey]++;
        }

        int dark = 0, light = 255, clip = (int)(count * Clip);
        for (int seen = tally[0]; dark < 255 && seen <= clip; seen += tally[dark])
        {
            dark++;
        }

        for (int seen = tally[255]; light > 0 && seen <= clip; seen += tally[light])
        {
            light--;
        }

        for (int i = 0; i < count; i++)
        {
            // A picture of one grey has no range to stretch and keeps it.
            float grey = light > dark ? Math.Clamp((greys[i] - dark) / (float)(light - dark), 0f, 1f) : greys[i] / 255f;
            var ink = grey < 0.5f ? Inks[0].Lerp(Inks[1], grey * 2f) : Inks[1].Lerp(Inks[2], (grey * 2f) - 1f);
            (data[i * 4], data[(i * 4) + 1], data[(i * 4) + 2], data[(i * 4) + 3]) = ((byte)ink.R8, (byte)ink.G8, (byte)ink.B8, 255);
        }

        return Image.CreateFromData(Width, Height, false, Image.Format.Rgba8, data);
    }
}
