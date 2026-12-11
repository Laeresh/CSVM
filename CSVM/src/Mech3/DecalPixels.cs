using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;

namespace CSVM.Mech3;

/// <summary>
/// A player's own decal picture as the wire and the save carry it: raw 256x256 RGBA8 pixels, deflated. Never an
/// image file, so a receiver decodes no format and a hostile peer reaches no image parser. Inflating
/// stops at <see cref="Bytes"/> and accepts only an exact fill, so no length field or deflate bomb
/// can grow a buffer. Engine-free.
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

    /// <summary>A fully transparent decal: worn over a slot's logo, it shows nothing.</summary>
    public static readonly byte[] Blank = new byte[Bytes];

    // Each pixel array's deflated bytes, so a host relaying one decal to every guest deflates it once.
    private static readonly ConditionalWeakTable<byte[], byte[]> Deflated = new();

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

        return Deflated.GetValue(pixels, static p =>
        {
            using var into = new MemoryStream();
            using (var deflate = new DeflateStream(into, CompressionLevel.Optimal, leaveOpen: true))
            {
                deflate.Write(p);
            }

            return into.ToArray();
        });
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

        var into = new byte[Bytes];
        try
        {
            using var stream = new DeflateStream(new MemoryStream(deflated.ToArray()), CompressionMode.Decompress);
            int filled = 0;
            while (filled < Bytes)
            {
                int read = stream.Read(into, filled, Bytes - filled);
                if (read == 0)
                {
                    return false;
                }

                filled += read;
            }

            // One byte past the decal is a stream that is not one.
            if (stream.Read(new byte[1], 0, 1) != 0)
            {
                return false;
            }
        }
        catch (InvalidDataException)
        {
            return false;
        }

        pixels = into;
        return true;
    }
}
