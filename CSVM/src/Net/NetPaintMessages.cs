using System;
using CSVM.Mech3.Paint;

namespace CSVM.Net;

/// <summary>
/// The paint job one seat's plane wears, by its content hash. It goes just before that seat's
/// <see cref="PlaneBuildMessage"/>, under the same seat byte, and never changes that message's layout.
/// A build that does not know it reads the plane as before, in Fortune Hunters' pattern. Kept in the lobby.
/// </summary>
public readonly record struct PlanePaintMessage(byte Seat, string Hash) : INetMessage<PlanePaintMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 1 + PaintHash.Bytes;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.PlanePaint;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out PlanePaintMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
        {
            return false;
        }

        message = new PlanePaintMessage(reader.ReadByte(), PaintHash.Read(ref reader));
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        PaintHash.Write(ref writer, Hash);
        return writer.Close();
    }
}

/// <summary>A guest's word on whether it draws the paint jobs of others, sent once its host's rules allow
/// them and again when its option changes. A host tells a peer nothing of paint before it.</summary>
public readonly record struct PaintWantedMessage(bool Wanted) : INetMessage<PaintWantedMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 1;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.PaintWanted;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out PaintWantedMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
        {
            return false;
        }

        message = new PaintWantedMessage((reader.ReadByte() & 1) != 0);
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte((byte)(Wanted ? 1 : 0));
        return writer.Close();
    }
}

/// <summary>A paint job the sender holds ready, and its packed size. The size is checked here, so nobody
/// makes room for more than <see cref="ReceivedPaint.MaxBytes"/>.</summary>
public readonly record struct PaintOfferMessage(string Hash, int Bytes) : INetMessage<PaintOfferMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + PaintHash.Bytes + 4;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.PaintOffer;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out PaintOfferMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
        {
            return false;
        }

        string hash = PaintHash.Read(ref reader);
        int bytes = reader.ReadInt32();
        if (bytes is < 1 or > ReceivedPaint.MaxBytes)
        {
            return false;
        }

        message = new PaintOfferMessage(hash, bytes);
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        PaintHash.Write(ref writer, Hash);
        writer.WriteInt32(Math.Max(1, Bytes));
        return writer.Close();
    }
}

/// <summary>A request for one part of a paint job its receiver offered. Nothing is sent unasked, so the
/// asker sets the pace of a transfer.</summary>
public readonly record struct PaintAskMessage(string Hash, ushort Part) : INetMessage<PaintAskMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + PaintHash.Bytes + 2;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.PaintAsk;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out PaintAskMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
        {
            return false;
        }

        string hash = PaintHash.Read(ref reader);
        ushort part = reader.ReadUInt16();
        if (part >= PaintPartMessage.MaxParts)
        {
            return false;
        }

        message = new PaintAskMessage(hash, part);
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        PaintHash.Write(ref writer, Hash);
        writer.WriteUInt16(Part);
        return writer.Close();
    }
}

/// <summary>One part of a packed paint job, the answer to one <see cref="PaintAskMessage"/>. Every part but
/// the last holds <see cref="PartBytes"/>.</summary>
public readonly record struct PaintPartMessage(string Hash, ushort Part, byte[] Data) : INetMessage<PaintPartMessage>
{
    /// <summary>The bytes before the data.</summary>
    public const int PrefixSize = NetMessage.HeaderBytes + PaintHash.Bytes + 2;

    /// <summary>The most data one part carries. Small, so a game message behind one waits a few ms on a slow link.</summary>
    public const int PartBytes = 4096;

    /// <summary>The parts of the largest job.</summary>
    public const int MaxParts = ReceivedPaint.MaxBytes / PartBytes;

    /// <summary>The widest part.</summary>
    public const int MaxSize = PrefixSize + PartBytes;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.PaintPart;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <summary>The parts of a job of <paramref name="bytes"/>.</summary>
    public static int PartsOf(int bytes) => (bytes + PartBytes - 1) / PartBytes;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out PaintPartMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Valid || reader.Type != Type || reader.Length is < PrefixSize or > MaxSize)
        {
            return false;
        }

        string hash = PaintHash.Read(ref reader);
        ushort part = reader.ReadUInt16();
        if (part >= MaxParts)
        {
            return false;
        }

        message = new PaintPartMessage(hash, part, from[PrefixSize..reader.Length].ToArray());
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        PaintHash.Write(ref writer, Hash);
        writer.WriteUInt16(Part);
        foreach (byte b in Data ?? Array.Empty<byte>())
        {
            writer.WriteByte(b);
        }

        return writer.Close();
    }
}

/// <summary>A paint job's content hash on the wire: 32 raw bytes, which read back as lower-case hex and so
/// can never spell anything else.</summary>
internal static class PaintHash
{
    /// <summary>The width of a SHA-256.</summary>
    public const int Bytes = 32;

    public static void Write(ref NetMessageWriter writer, string? hash)
    {
        Span<byte> raw = stackalloc byte[Bytes];
        raw.Clear();
        if (hash != null)
        {
            Convert.FromHexString(hash).CopyTo(raw);
        }

        foreach (byte b in raw)
        {
            writer.WriteByte(b);
        }
    }

    public static string Read(ref NetMessageReader reader)
    {
        Span<byte> raw = stackalloc byte[Bytes];
        for (int i = 0; i < raw.Length; i++)
        {
            raw[i] = reader.ReadByte();
        }

        return Convert.ToHexStringLower(raw);
    }
}
