using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CSVM.Extraction;

/// <summary>The UDF volume of a disc image that holds no ISO 9660 one, walked into the table of
/// files <see cref="IsoImage"/> reads by (layout: docs/formats/disc-image.md). It takes what a
/// finished read-only disc holds: 2,048-byte blocks, one physical partition, and files whose
/// extents lie end to end. Anything else throws <see cref="InvalidDataException"/> naming the
/// reason.</summary>
internal sealed class UdfVolume
{
    private const int Block = 2048;
    private const int AnchorBlock = 256;

    // How many volume descriptors are read; a disc's sequence is 16 blocks.
    private const int MaxDescriptors = 32;

    private const int AnchorTag = 2;
    private const int PartitionTag = 5;
    private const int LogicalVolumeTag = 6;
    private const int TerminatorTag = 8;
    private const int FileSetTag = 256;
    private const int FileNameTag = 257;
    private const int FileEntryTag = 261;
    private const int ExtendedFileEntryTag = 266;

    // A file name record's fixed part, before its implementation use and its name.
    private const int NameRecordSize = 38;
    private const byte DirectoryFlag = 0x02;
    private const byte DeletedFlag = 0x04;
    private const byte ParentFlag = 0x08;

    private readonly Stream _image;
    private readonly string _name;

    // The partition's first block, which every block number below the volume descriptors counts from.
    private long _partition;

    private UdfVolume(Stream image, string name)
    {
        _image = image;
        _name = name;
    }

    /// <summary>Every file of the image's UDF volume by its path. Null when the image has no UDF
    /// anchor. A refusal calls the image <paramref name="name"/>.</summary>
    public static Dictionary<string, IsoImage.Extent>? Walk(Stream image, string name)
    {
        if (image.Length < (AnchorBlock + 1L) * Block)
        {
            return null;
        }

        var volume = new UdfVolume(image, name);
        byte[] anchor = volume.ReadBlock(AnchorBlock);
        return Tag(anchor) == AnchorTag ? volume.WalkFrom(volume.FindRoot(anchor)) : null;
    }

    // The tag number of the descriptor at the start of the span, or 0 when its checksum is wrong.
    private static int Tag(ReadOnlySpan<byte> descriptor)
    {
        byte sum = 0;
        for (int i = 0; i < 16; i++)
        {
            sum += i == 4 ? (byte)0 : descriptor[i];
        }

        return sum == descriptor[4] ? U16(descriptor, 0) : 0;
    }

    private static int U16(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(at));

    private static uint U32(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(at));

    // The volume descriptors' way to the root directory: the file entry's block in the partition.
    private uint FindRoot(byte[] anchor)
    {
        uint first = U32(anchor, 20);
        uint count = Math.Min(U32(anchor, 16) / Block, MaxDescriptors);
        var partitions = new Dictionary<int, uint>();
        byte[]? volume = null;
        for (uint i = 0; i < count; i++)
        {
            byte[] descriptor = ReadBlock((long)first + i);
            int tag = Tag(descriptor);
            if (tag == TerminatorTag)
            {
                break;
            }

            if (tag == PartitionTag)
            {
                partitions[U16(descriptor, 22)] = U32(descriptor, 188);
            }
            else if (tag == LogicalVolumeTag)
            {
                volume = descriptor;
            }
        }

        if (volume == null)
        {
            throw Refused("no logical volume descriptor");
        }

        if (U32(volume, 212) != Block)
        {
            throw Refused($"logical block size {U32(volume, 212)}, expected {Block}");
        }

        // One type 1 map is a plain partition; a second map is a metadata, sparable or virtual one.
        if (U32(volume, 268) != 1 || volume[440] != 1 || !partitions.TryGetValue(U16(volume, 444), out uint start))
        {
            throw Refused("not one plain partition, the only layout read");
        }

        _partition = start;
        byte[] files = ReadBlock(_partition + U32(volume, 252));
        return Tag(files) == FileSetTag ? U32(files, 404) : throw Refused("no file set descriptor");
    }

    private Dictionary<string, IsoImage.Extent> WalkFrom(uint root)
    {
        var files = new Dictionary<string, IsoImage.Extent>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<(string Prefix, uint Entry)>();
        pending.Push((string.Empty, root));
        var visited = new HashSet<uint>();
        while (pending.TryPop(out var dir))
        {
            // A corrupt image could point a directory back at an ancestor.
            if (!visited.Add(dir.Entry))
            {
                continue;
            }

            var extent = ExtentOf(dir.Entry, dir.Prefix);
            if (extent.Length > IsoImage.MaxDirectorySize)
            {
                throw Refused($"directory '{dir.Prefix}' claims {extent.Length} bytes");
            }

            var records = new byte[extent.Length];
            _image.Seek(extent.Offset, SeekOrigin.Begin);
            _image.ReadExactly(records);
            int at = 0;
            while (at < records.Length)
            {
                int left = records.Length - at;
                int size = left < NameRecordSize ? int.MaxValue : NameRecordSize + U16(records, at + 36) + records[at + 19];
                if (size > left || Tag(records.AsSpan(at)) != FileNameTag)
                {
                    throw Refused($"bad directory record at byte {at} of '{dir.Prefix}'");
                }

                var record = records.AsSpan(at, size);
                at += (size + 3) & ~3;
                if ((record[18] & (DeletedFlag | ParentFlag)) != 0)
                {
                    continue;
                }

                string path = dir.Prefix + FileName(record.Slice(NameRecordSize + U16(record, 36)));
                uint entry = U32(record, 24);
                if ((record[18] & DirectoryFlag) != 0)
                {
                    pending.Push((path + "/", entry));
                }
                else
                {
                    files.TryAdd(path, ExtentOf(entry, path));
                }
            }
        }

        return files;
    }

    // Where the contents lie of the file or directory whose file entry is the partition's block
    // entry. Short contents may sit in the entry itself, behind its fixed part.
    private IsoImage.Extent ExtentOf(uint entry, string path)
    {
        byte[] data = ReadBlock(_partition + entry);
        int header = Tag(data) switch
        {
            FileEntryTag => 176,
            ExtendedFileEntryTag => 216,
            _ => throw Refused($"no file entry for '{path}'"),
        };
        long length = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(56));
        long at = header + (long)U32(data, header - 8);
        long end = at + U32(data, header - 4);
        if (length < 0 || end > Block)
        {
            throw Refused($"bad file entry for '{path}'");
        }

        // The entry's allocation kind: 0 and 1 list extents in 8 and 16 bytes each, 3 is embedded.
        int step = (U16(data, 34) & 7) switch
        {
            0 => 8,
            1 => 16,
            3 => 0,
            _ => throw Refused($"'{path}' lists its extents in a kind this reader does not know"),
        };
        long offset = step == 0 ? ((_partition + entry) * Block) + at : 0;
        long held = step == 0 ? end - at : 0;
        for (; step != 0 && held < length && at + step <= end; at += step)
        {
            // The top two bits are zero for a recorded extent.
            uint size = U32(data, (int)at);
            long start = (_partition + U32(data, (int)at + 4)) * Block;
            if (size >> 30 != 0 || (held > 0 && start != offset + held))
            {
                throw Refused($"'{path}' spans separate or unrecorded extents, which this reader does not join");
            }

            offset = held == 0 ? start : offset;
            held += size;
        }

        return held >= length && offset + length <= _image.Length
            ? new IsoImage.Extent(offset, length)
            : throw Refused($"'{path}' claims {length} bytes at byte {offset}, past its extents or the image's {_image.Length}");
    }

    // The first byte says how many bits a character takes; the name is Unicode either way.
    private string FileName(ReadOnlySpan<byte> raw) => raw.Length == 0 ? throw Refused("a file without a name") : raw[0] switch
    {
        8 => Encoding.Latin1.GetString(raw.Slice(1)),
        16 => Encoding.BigEndianUnicode.GetString(raw.Slice(1)),
        _ => throw Refused($"a file name in compression {raw[0]}, expected 8 or 16"),
    };

    private byte[] ReadBlock(long block)
    {
        if ((block + 1) * Block > _image.Length)
        {
            throw Refused($"a descriptor at block {block} lies past the image's {_image.Length} bytes");
        }

        var data = new byte[Block];
        _image.Seek(block * Block, SeekOrigin.Begin);
        _image.ReadExactly(data);
        return data;
    }

    private InvalidDataException Refused(string reason) => new($"{_name}: UDF volume, {reason}");
}
