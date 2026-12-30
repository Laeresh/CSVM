using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>CSVM's own pictures, read from their <c>.png.bin</c> or from the block-compressed <c>.bc.bin</c> a release ships in
/// its place.</summary>
public static class PackedPictures
{
    /// <summary>The ending of a picture's PNG.</summary>
    public const string Png = ".png.bin";

    /// <summary>The packed copy's path beside the picture <paramref name="pngPath"/> names.</summary>
    public static string PackedPath(string pngPath) =>
        pngPath.EndsWith(Png, StringComparison.Ordinal) ? pngPath[..^Png.Length] + ".bc.bin" : pngPath + ".bc.bin";

    /// <summary>Makes <paramref name="images"/> one format, for a texture array. Where packed and PNG layers or opaque and
    /// alpha layers meet, the compressed ones are decompressed to RGBA8, as the PNGs decode.</summary>
    public static void Uniform(IReadOnlyList<Image> images)
    {
        if (images.Select(i => i.GetFormat()).Distinct().Count() <= 1)
            return;
        foreach (var image in images)
        {
            if (image.IsCompressed())
                image.Decompress();
            image.Convert(Image.Format.Rgba8);
        }
    }

    /// <summary>A PNG read from <paramref name="path"/>, or null where none is readable. A release ships some pictures
    /// block-compressed in place of their PNG (<c>TexturePack</c>); one of those reads back decompressed, without mips.</summary>
    internal static Image? ReadPng(string path) => DecodePicture(ReadPicture(path));

    /// <summary>The file bytes of the picture <paramref name="path"/> names: the PNG, else its packed copy, else null.</summary>
    internal static byte[]? ReadPicture(string path) =>
        FileAccess.FileExists(path) ? FileAccess.GetFileAsBytes(path)
        : FileAccess.FileExists(PackedPath(path)) ? FileAccess.GetFileAsBytes(PackedPath(path)) : null;

    /// <summary>The picture in <paramref name="bytes"/>, a PNG or a packed copy, uncompressed and without mips.</summary>
    internal static Image? DecodePicture(byte[]? bytes)
    {
        if (bytes == null)
            return null;
        if (BlockCompression.Unpack(bytes) is { } packed)
        {
            packed.Decompress();
            packed.ClearMipmaps();
            return packed;
        }
        var image = new Image();
        return image.LoadPngFromBuffer(bytes) == Error.Ok ? image : null;
    }

    /// <summary>The packed copy of the picture <paramref name="path"/> names, compressed with its mips, or null where the PNG ships.</summary>
    internal static Image? ReadPacked(string path) =>
        FileAccess.FileExists(PackedPath(path)) ? BlockCompression.Unpack(FileAccess.GetFileAsBytes(PackedPath(path))) : null;
}
