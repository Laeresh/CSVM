using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Utils;

namespace CSVM.Net;

/// <summary>
/// One part of a seat's custom decal, deflated (<see cref="DecalPixels"/>). The parts of one slot go in
/// order on the reliable channel, just before that seat's <see cref="PlaneBuildMessage"/>, under the
/// same seat byte. The build then wears them. Kept in the lobby. A career host sends the pictures its gang wears
/// under <see cref="CareerSeat"/> instead, ahead of the career's words, which name each by its key.
/// </summary>
public readonly record struct PlaneDecalMessage(byte Seat, byte Slot, byte Part, byte Parts, byte[] Data) : INetMessage<PlaneDecalMessage>
{
    /// <summary>The bytes before the data: the header, the seat, the slot, the part and the count.</summary>
    public const int PrefixSize = NetMessage.HeaderBytes + 4;

    /// <summary>The most data bytes one part carries, under the header's 65535-byte cap.</summary>
    public const int ChunkBytes = 60000;

    /// <summary>The most parts a decal takes.</summary>
    public const int MaxParts = 5;

    /// <summary>The seat byte of a co-op career's pictures, which no seat and no pick is sent under. A build that does not know
    /// it keeps the parts for a seat that never comes.</summary>
    public const byte CareerSeat = PlaneBuildMessage.LowestMine - 1;

    /// <summary>The widest part.</summary>
    public const int MaxSize = PrefixSize + ChunkBytes;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.PlaneDecal;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <summary>The parts that carry <paramref name="pixels"/> for <paramref name="slot"/> under
    /// <paramref name="seat"/>, in sending order.</summary>
    public static List<PlaneDecalMessage> For(byte seat, int slot, byte[] pixels)
    {
        var deflated = DecalPixels.Deflate(pixels);
        int parts = Math.Max(1, (deflated.Length + ChunkBytes - 1) / ChunkBytes);
        var messages = new List<PlaneDecalMessage>(parts);
        for (int part = 0; part < parts; part++)
        {
            int at = part * ChunkBytes;
            messages.Add(new PlaneDecalMessage(seat, (byte)slot, (byte)part, (byte)parts,
                deflated.AsSpan(at, Math.Min(ChunkBytes, deflated.Length - at)).ToArray()));
        }

        return messages;
    }

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out PlaneDecalMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Valid || reader.Type != Type || reader.Length < PrefixSize || reader.Length > MaxSize)
        {
            return false;
        }

        byte seat = reader.ReadByte();
        byte slot = reader.ReadByte();
        byte part = reader.ReadByte();
        byte parts = reader.ReadByte();
        if (slot >= NetPlaneBuild.PaintSlots || parts is 0 or > MaxParts || part >= parts)
        {
            return false;
        }

        var data = new byte[reader.Length - PrefixSize];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = reader.ReadByte();
        }

        message = new PlaneDecalMessage(seat, slot, part, parts, data);
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        writer.WriteByte(Slot);
        writer.WriteByte(Part);
        writer.WriteByte(Parts == 0 ? (byte)1 : Parts);
        foreach (byte b in Data ?? Array.Empty<byte>())
        {
            writer.WriteByte(b);
        }

        return writer.Close();
    }
}

/// <summary>
/// The decal parts a lobby has heard, assembled per peer, seat byte and slot until a build under that
/// seat byte takes them. A bad part or a decal that does not inflate drops the slot, logged once per
/// peer. The build then wears its stock decal. A career's pictures go to <see cref="Career"/>. Engine-free.
/// </summary>
public sealed class NetDecalInbox
{
    private readonly Dictionary<(int Peer, byte Seat, byte Slot), List<byte[]>> _parts = new();
    private readonly Dictionary<(int Peer, byte Seat, byte Slot), byte[]> _done = new();
    private readonly HashSet<int> _warned = new();
    private readonly Dictionary<string, byte[]> _career = new(StringComparer.Ordinal);

    /// <summary>The pictures heard under <see cref="PlaneDecalMessage.CareerSeat"/>, by <see cref="DecalPixels.KeyOf"/> of what
    /// arrived, never by a name the sender gave.</summary>
    public IReadOnlyDictionary<string, byte[]> Career => _career;

    /// <summary>Files one part from <paramref name="peer"/>. A first part starts its slot over.</summary>
    public void Take(int peer, PlaneDecalMessage part)
    {
        var key = (peer, part.Seat, part.Slot);
        if (part.Part == 0)
        {
            _parts[key] = new List<byte[]>(part.Parts);
            _done.Remove(key);
        }

        if (!_parts.TryGetValue(key, out var held) || held.Count != part.Part || held.Capacity != part.Parts)
        {
            Drop(peer, key, "a part arrived out of order");
            return;
        }

        held.Add(part.Data ?? Array.Empty<byte>());
        if (held.Count < part.Parts)
        {
            return;
        }

        _parts.Remove(key);
        int length = 0;
        foreach (var piece in held)
        {
            length += piece.Length;
        }

        var deflated = new byte[length];
        int at = 0;
        foreach (var piece in held)
        {
            piece.CopyTo(deflated, at);
            at += piece.Length;
        }

        if (!DecalPixels.TryInflate(deflated, out var pixels))
        {
            Drop(peer, key, "it does not inflate to a 256x256 decal");
        }
        else if (part.Seat != PlaneDecalMessage.CareerSeat)
        {
            _done[key] = pixels;
        }
        else if (_career.Count < DecalPixels.MaxOfCareer)
        {
            // shortcut: a picture the host took off stays until the link ends; drop them once a host changes this many in one session.
            _career[DecalPixels.KeyOf(pixels)] = pixels;
        }
    }

    /// <summary>Hands the finished decals <paramref name="peer"/> sent under <paramref name="seat"/>
    /// to <paramref name="build"/>, one per slot, and forgets them. A slot with none is cleared.</summary>
    public void Dress(int peer, byte seat, NetPlaneBuild build)
    {
        ArgumentNullException.ThrowIfNull(build);
        for (byte slot = 0; slot < NetPlaneBuild.PaintSlots; slot++)
        {
            build.CustomDecals[slot] = _done.Remove((peer, seat, slot), out var pixels) ? pixels : null;
        }
    }

    /// <summary>Forgets everything <paramref name="peer"/> sent.</summary>
    public void Forget(int peer)
    {
        _parts.Keys.Where(k => k.Peer == peer).ToList().ForEach(k => _parts.Remove(k));
        _done.Keys.Where(k => k.Peer == peer).ToList().ForEach(k => _done.Remove(k));
        _warned.Remove(peer);
    }

    private void Drop(int peer, (int Peer, byte Seat, byte Slot) key, string why)
    {
        _parts.Remove(key);
        _done.Remove(key);
        if (_warned.Add(peer))
        {
            Log.Warn("core", $"net: peer {peer.ToString(System.Globalization.CultureInfo.InvariantCulture)}'s custom decal is dropped: {why}");
        }
    }
}
