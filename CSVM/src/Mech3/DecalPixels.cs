using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace CSVM.Mech3;

/// <summary>
/// A player's own decal picture as the wire and the save carry it: raw 256x256 RGBA8 pixels, deflated. Never an
/// image file, so a receiver decodes no format and a hostile peer reaches no image parser. Inflating
/// stops at <see cref="Bytes"/> and accepts only an exact fill, so no length field or deflate bomb
/// can grow a buffer. A picture is inflated once and every reader of it shares that array, named by
/// <see cref="KeyOf"/>. ⚠ Never write into a picture's array. Engine-free.
/// </summary>
public static class DecalPixels
{
    /// <summary>The width and height of every custom decal.</summary>
    public const int Side = 256;

    /// <summary>The bytes of one decal's pixels.</summary>
    public const int Bytes = Side * Side * 4;

    /// <summary>The most deflated bytes a decal may take. Deflate's stored blocks keep even noise
    /// under it, and the wire's parts (<c>Net.PlaneDecalMessage</c>) carry at least this many.</summary>
    public const int MaxDeflated = 300000;

    /// <summary>The most different pictures one career may bring, 64 MB of pixels. The widest hangar deck, 64 planes in three each, and the hull wear 193.</summary>
    public const int MaxOfCareer = 256;

    /// <summary>A fully transparent decal: worn over a slot's logo, it shows nothing.</summary>
    public static readonly byte[] Blank = new byte[Bytes];

    // Each pixel array's deflated bytes and their key, so a host relaying one decal to every guest deflates it once.
    private static readonly ConditionalWeakTable<byte[], Packed> Deflated = new();

    // The inflated pictures something still wears, by key. Its own lock, since a sortie loads off the main thread.
    private static readonly Dictionary<string, WeakReference<byte[]>> Live = new(StringComparer.Ordinal);

    /// <summary>The pixels of the player's own decal picture of this name (file name without its extension),
    /// null for none. The launcher binds it to the run's decal folder; a test or <c>--det</c> run has none.</summary>
    public static Func<string, byte[]?> Named { get; set; } = _ => null;

    /// <summary><paramref name="pixels"/> deflated. Throws unless they are exactly <see cref="Bytes"/>.</summary>
    public static byte[] Deflate(byte[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (pixels.Length != Bytes)
        {
            throw new ArgumentException(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"a decal is {Bytes} bytes, not {pixels.Length}"), nameof(pixels));
        }

        return PackedOf(pixels).Bytes;
    }

    /// <summary>The name a save and a co-op career give <paramref name="pixels"/>: the SHA-256 of their deflated
    /// bytes, in hexadecimal.</summary>
    public static string KeyOf(byte[] pixels) => PackedOf(pixels).Key;

    /// <summary>Writes each picture as its <see cref="KeyOf"/> and keeps it in <paramref name="pictures"/>, which whoever
    /// writes the text sends or saves beside it.</summary>
    public static Func<byte[], string?> Keyed(IDictionary<string, byte[]> pictures) => pixels =>
    {
        string key = KeyOf(pixels);
        pictures[key] = pixels;
        return key;
    };

    /// <summary>The pixels a file's text holds, deflated as base64, or null. The text's length is checked before anything is decoded.</summary>
    public static byte[]? FromText(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > (MaxDeflated + 2) / 3 * 4)
        {
            return null;
        }

        var deflated = new byte[(text.Length / 4 * 3) + 3];
        return Convert.TryFromBase64String(text, deflated, out int length) && TryInflate(deflated.AsSpan(0, length), out var pixels) ? pixels : null;
    }

    /// <summary>The pixels <paramref name="deflated"/> holds, or false unless it inflates to
    /// exactly <see cref="Bytes"/> within <see cref="MaxDeflated"/> input bytes.</summary>
    public static bool TryInflate(ReadOnlySpan<byte> deflated, out byte[] pixels)
    {
        pixels = Array.Empty<byte>();
        if (deflated.Length == 0 || deflated.Length > MaxDeflated)
        {
            return false;
        }

        string key = Convert.ToHexString(SHA256.HashData(deflated));
        if (Known(key) is { } known)
        {
            pixels = known;
            return true;
        }

        var into = new byte[Bytes];
        var bytes = deflated.ToArray();
        if (!Fill(bytes, into))
        {
            return false;
        }

        Deflated.Add(into, new Packed(bytes, key));
        pixels = Share(key, into);
        return true;
    }

    /// <summary>The one array of the picture <paramref name="pixels"/> hold: an earlier one still worn, or
    /// <paramref name="pixels"/> itself. Two planes in one picture then compare, paint and save as one.</summary>
    public static byte[] Shared(byte[] pixels) => Share(PackedOf(pixels).Key, pixels);

    /// <summary>Fills <paramref name="into"/> with what <paramref name="deflated"/> holds; false unless it holds exactly that many bytes.</summary>
    internal static bool Fill(byte[] deflated, byte[] into)
    {
        try
        {
            using var stream = new DeflateStream(new MemoryStream(deflated), CompressionMode.Decompress);

            // One byte past the picture is a stream that is not one.
            return stream.ReadAtLeast(into, into.Length, throwOnEndOfStream: false) == into.Length && stream.ReadByte() < 0;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary><paramref name="pixels"/> deflated, of any length.</summary>
    internal static byte[] Squeeze(byte[] pixels)
    {
        using var into = new MemoryStream();
        using (var deflate = new DeflateStream(into, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(pixels);
        }

        return into.ToArray();
    }

    private static Packed PackedOf(byte[] pixels)
    {
        if (Deflated.TryGetValue(pixels, out var packed))
        {
            return packed;
        }

        var bytes = Squeeze(pixels);
        packed = new Packed(bytes, Convert.ToHexString(SHA256.HashData(bytes)));
        Deflated.AddOrUpdate(pixels, packed);
        _ = Share(packed.Key, pixels);
        return packed;
    }

    private static byte[]? Known(string key)
    {
        lock (Live)
        {
            return Live.TryGetValue(key, out var held) && held.TryGetTarget(out var pixels) ? pixels : null;
        }
    }

    private static byte[] Share(string key, byte[] pixels)
    {
        lock (Live)
        {
            if (Live.TryGetValue(key, out var held) && held.TryGetTarget(out var first))
            {
                return first;
            }

            foreach (string gone in Live.Where(l => !l.Value.TryGetTarget(out _)).Select(l => l.Key).ToList())
            {
                Live.Remove(gone);
            }

            Live[key] = new WeakReference<byte[]>(pixels);
            return pixels;
        }
    }

    private sealed record Packed(byte[] Bytes, string Key);
}
