using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CSVM.Extraction;
using CSVM.UI.Screens;
using Xunit;

namespace CSVM.Tests;

/// <summary>An image with a UDF volume alone, as Windows writes one, read through
/// <see cref="IsoImage"/>. The images are built here, one block per descriptor.</summary>
public class UdfVolumeTests
{
    private const int Block = 2048;
    private const int Partition = 257;
    private const int VolumeAt = 33 * Block;

    // The kinds a file entry lists its contents by: short extents, long ones, or in the entry.
    private const int Short = 0;
    private const int Long = 1;
    private const int Embedded = 3;

    private static readonly byte[] Big = Enumerable.Range(0, 5000).Select(i => (byte)(i * 7)).ToArray();

    [Theory]
    [InlineData(Short, false)]
    [InlineData(Long, false)]
    [InlineData(Long, true)]
    public void AUdfOnlyImageReadsAsTheDiscDoes(int kind, bool extended)
    {
        var iso = IsoImage.Read(Write(Build(DiscLayout(), kind, extended)));

        Assert.Equal(DiscLayout().Select(f => f.Path).Where(p => p.StartsWith("GAME/", StringComparison.Ordinal)).Select(p => p[5..]).Order(StringComparer.Ordinal), iso.Files.Order(StringComparer.Ordinal));
        Assert.Equal(Big, iso.ReadAllBytes("zbd/big.zbd"));
        Assert.Equal(Encoding.ASCII.GetBytes("zrdr"), iso.ReadAllBytes(@"ZBD\Zrdr.Zbd"));
        Assert.Empty(iso.ReadAllBytes("ZBD/EMPTY.ZBD"));
        Assert.True(iso.Exists("Grün.txt"));
        Assert.True(iso.Exists("空.txt"));
        Assert.False(iso.Exists("README.TXT"));
        Assert.False(iso.Exists("../README.TXT"));
    }

    [Fact]
    public void ContentsInsideTheirFileEntryAreRead()
    {
        var iso = IsoImage.Read(Write(Build(new[] { ("GAME/A.TXT", Encoding.ASCII.GetBytes("inside")) }, Embedded)));
        Assert.Equal(Encoding.ASCII.GetBytes("inside"), iso.ReadAllBytes("A.TXT"));
    }

    [Fact]
    public void ThePickerAndTheSourceTakeAUdfOnlyImage()
    {
        string image = Write(Build(DiscLayout()));
        Assert.IsType<IsoImage>(Assert.IsType<CabinetSource>(GameFileSource.Open(image)).Inner);
        Assert.NotNull(SourceFlow.Validate(image, out string? refusal));
        Assert.Null(refusal);
    }

    [Fact]
    public void AMalformedVolumeIsRefusedWithItsReason()
    {
        byte[] good = Build(DiscLayout());
        int root = EntryOf(good, string.Empty);
        int big = EntryOf(good, "GAME/ZBD/BIG.ZBD");

        Refuses("not an ISO 9660 or UDF image", Patched(good, 256 * Block, 0, 9));
        Refuses("no logical volume descriptor", Patched(good, VolumeAt, 0, 9));
        Refuses("logical block size 512", Patched(good, VolumeAt, 212, 512));
        Refuses("not one plain partition", Patched(good, VolumeAt, 268, 2));
        Refuses("no file set descriptor", Patched(good, Partition * Block, 0, 9));
        Refuses("no file entry for ''", Patched(good, root, 0, 9));
        Refuses("directory '' claims 1048577 bytes", Patched(Patched([.. good, .. new byte[1 << 20]], root, 56, (1 << 20) + 1), root, 176, (1 << 20) + 1));
        Refuses("past its extents", Patched(good, big, 56, 6000));
        Refuses("past its extents or the image's", Patched(good, big, 180, 1_000_000));
        Refuses("bad file entry for 'GAME/ZBD/BIG.ZBD'", Patched(good, big, 172, 5000));
        Refuses("unrecorded extents", Patched(good, big, 176, (1u << 30) | 5000));
        Refuses("lies past the image's", Patched(good, 256 * Block, 20, uint.MaxValue));
        Refuses("bad directory record at byte 0 of ''", Patched(good, DataOf(good, root), 0, 9));
    }

    [Fact]
    public void AFileInSeveralExtentsIsReadOnlyWhenTheyLieEndToEnd()
    {
        byte[] good = Build(DiscLayout());
        int big = EntryOf(good, "GAME/ZBD/BIG.ZBD");
        uint at = BinaryPrimitives.ReadUInt32LittleEndian(good.AsSpan(big + 180));
        byte[] split = Patched(Patched(Patched(Patched(good, big, 172, 16), big, 176, Block), big, 184, 5000 - Block), big, 188, at + 1);

        Assert.Equal(Big, IsoImage.Read(Write(split)).ReadAllBytes("ZBD/BIG.ZBD"));
        Refuses("separate or unrecorded extents", Patched(split, big, 188, at + 2));
    }

    [Fact]
    public void ADirectoryPointingAtAnAncestorEnds()
    {
        byte[] image = Build(DiscLayout());
        int zbd = RecordOf(image, DataOf(image, EntryOf(image, "GAME")), "ZBD");
        uint root = (uint)((EntryOf(image, string.Empty) / Block) - Partition);

        var iso = IsoImage.Read(Write(Patched(image, zbd, 24, root)));
        Assert.True(iso.Exists("STRINGS.DLL"));
        Assert.False(iso.Exists("ZBD/ZRDR.ZBD"));
    }

    private static (string Path, byte[] Data)[] DiscLayout() => new[]
    {
        ("README.TXT", Encoding.ASCII.GetBytes("readme")),
        ("GAME/STRINGS.DLL", Encoding.ASCII.GetBytes("strings")),
        ("GAME/Grün.txt", Encoding.ASCII.GetBytes("latin")),
        ("GAME/空.txt", Encoding.ASCII.GetBytes("wide")),
        ("GAME/ZBD/ZRDR.ZBD", Encoding.ASCII.GetBytes("zrdr")),
        ("GAME/ZBD/EMPTY.ZBD", Array.Empty<byte>()),
        ("GAME/ZBD/BIG.ZBD", Big),
        ("GAME/GOSDATA/ASSETS/CRIMSON.ROF", Encoding.ASCII.GetBytes("rof")),
    };

    // The volume descriptors sit at blocks 32 to 34 and the anchor at 256. The partition follows with
    // the file set, then each directory's or file's entry and its contents. The root comes first.
    private static byte[] Build((string Path, byte[] Data)[] files, int kind = Short, bool extended = false)
    {
        var dirs = files.SelectMany(f => f.Path.Select((c, i) => c == '/' ? f.Path[..i] : string.Empty)).Append(string.Empty)
            .Distinct().Order(StringComparer.Ordinal).ToList();
        var paths = dirs.Concat(files.Select(f => f.Path)).ToList();
        var data = files.ToDictionary(f => f.Path, f => f.Data);

        // A name record's size does not depend on the block it names, so a first pass sizes them.
        var entries = paths.ToDictionary(p => p, _ => 0u);
        uint next = 1;
        foreach (string path in paths)
        {
            entries[path] = next;
            int size = data.TryGetValue(path, out byte[]? file) ? file.Length : Records(path, dirs, paths, entries).Length;
            next += 1 + (uint)((size + Block - 1) / Block);
        }

        var image = new byte[(Partition + next) * Block];
        Descriptor(image, 32, 5, (188, Partition), (192, next));
        Descriptor(image, 33, 6, (212, Block), (252, 0), (264, 6), (268, 1), (440, 0x0001_0601));
        Descriptor(image, 34, 8);
        Descriptor(image, 256, 2, (16, 16 * Block), (20, 32));
        Descriptor(image, Partition, 256, (404, entries[string.Empty]));
        foreach (string path in paths)
        {
            byte[] contents = data.TryGetValue(path, out byte[]? file) ? file : Records(path, dirs, paths, entries);
            int at = (int)(Partition + entries[path]);
            int header = extended ? 216 : 176;
            uint listed = kind == Embedded ? (uint)contents.Length : kind == Short ? 8u : 16u;
            Descriptor(image, at, (ushort)(extended ? 266 : 261), (34, (uint)kind), (56, (uint)contents.Length), (header - 4, listed), (header, (uint)contents.Length), (header + 4, entries[path] + 1));
            contents.CopyTo(image, kind == Embedded ? (at * Block) + header : (at + 1) * Block);
        }

        return image;
    }

    // A directory's contents: its parent, a deleted name, then what lies in it.
    private static byte[] Records(string dir, List<string> dirs, List<string> paths, Dictionary<string, uint> entries)
    {
        string prefix = dir.Length == 0 ? string.Empty : dir + "/";
        var inside = paths.Where(p => p.Length > prefix.Length && p.StartsWith(prefix, StringComparison.Ordinal) && !p[prefix.Length..].Contains('/'));
        return Record(string.Empty, 0x0A, 0).Concat(Record("GONE.TXT", 0x04, 0))
            .Concat(inside.SelectMany(p => Record(p[prefix.Length..], dirs.Contains(p) ? (byte)2 : (byte)0, entries[p]))).ToArray();
    }

    private static byte[] Record(string name, byte flags, uint entry)
    {
        bool wide = name.Any(c => c > 255);
        byte[] stored = name.Length == 0 ? Array.Empty<byte>() : (wide ? Encoding.BigEndianUnicode : Encoding.Latin1).GetBytes(name).Prepend(wide ? (byte)16 : (byte)8).ToArray();
        var record = new byte[(38 + stored.Length + 3) & ~3];
        record[18] = flags;
        record[19] = (byte)stored.Length;
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(24), entry);
        stored.CopyTo(record, 38);
        BinaryPrimitives.WriteUInt16LittleEndian(record, 257);
        Seal(record);
        return record;
    }

    private static void Descriptor(byte[] image, int block, ushort tag, params (int At, uint Value)[] fields)
    {
        var descriptor = image.AsSpan(block * Block, Block);
        foreach (var (at, value) in fields)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(descriptor[at..], value);
        }

        BinaryPrimitives.WriteUInt16LittleEndian(descriptor, tag);
        Seal(descriptor);
    }

    // A tag's checksum: the sum of its other 15 bytes.
    private static void Seal(Span<byte> descriptor)
    {
        descriptor[4] = 0;
        byte sum = 0;
        foreach (byte value in descriptor[..16])
        {
            sum += value;
        }

        descriptor[4] = sum;
    }

    private static byte[] Patched(byte[] image, int descriptor, int at, uint value)
    {
        var copy = (byte[])image.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(descriptor + at), value);
        Seal(copy.AsSpan(descriptor, 16));
        return copy;
    }

    // The byte offset of the file entry of path, found from the root as a reader finds it.
    private static int EntryOf(byte[] image, string path)
    {
        int entry = At(image, (Partition * Block) + 404);
        foreach (string name in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            entry = At(image, RecordOf(image, DataOf(image, entry), name) + 24);
        }

        return entry;
    }

    private static int DataOf(byte[] image, int entry) => At(image, entry + 180);

    private static int At(byte[] image, int field) => (Partition + BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(field))) * Block;

    private static int RecordOf(byte[] image, int directory, string name)
    {
        for (int at = directory; image[at] == 1 && image[at + 1] == 1; at += (38 + image[at + 19] + 3) & ~3)
        {
            if (image[at + 19] > 0 && Encoding.Latin1.GetString(image, at + 39, image[at + 19] - 1) == name)
            {
                return at;
            }
        }

        throw new InvalidOperationException($"no record '{name}'");
    }

    private static void Refuses(string reason, byte[] image) =>
        Assert.Contains(reason, Assert.Throws<InvalidDataException>(() => IsoImage.Read(Write(image))).Message);

    private static string Write(byte[] image)
    {
        string path = Path.Combine(TestData.TempDir(), "udf.iso");
        File.WriteAllBytes(path, image);
        return path;
    }
}
