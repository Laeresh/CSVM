using System;
using Godot;

namespace CSVM.Net;

/// <summary>What every machine calls one torpedo: who launched it and that shooter's own count of
/// them. The shooter is a seat, or a host-flown AI's admission ordinal where <paramref name="Ai"/>
/// is set. A round nobody can shoot down is not counted and has <paramref name="Shot"/> 0. The count
/// runs 1 to 255 and round again, far more than one pilot has in the air.</summary>
public readonly record struct RoundName(bool Ai, ushort Shooter, byte Shot)
{
    /// <summary>The bytes the name takes on the wire.</summary>
    public const int Bytes = 4;

    internal static RoundName Read(ref NetMessageReader reader)
    {
        ushort shooter = reader.ReadUInt16();
        byte shot = reader.ReadByte();
        return new RoundName(reader.ReadByte() != 0, shooter, shot);
    }

    internal void Write(ref NetMessageWriter writer)
    {
        writer.WriteUInt16(Shooter);
        writer.WriteByte(Shot);
        writer.WriteByte((byte)(Ai ? 1 : 0));
    }
}

/// <summary>
/// One round of ordnance launched, a rocket, bomb, torpedo, flak shell or smoke screen, by a seat or a
/// host-flown AI. Reliable, unlike a gun round's <see cref="FireMessage"/>: only the host's copy damages
/// a hull, so a lost launch would cost the shooter the whole round. Every copy leaves at the
/// <see cref="Velocity"/> the shooter's round inherited. The copy's own aeroplane flies behind its
/// owner's, and its velocity would send the round down another path.</summary>
public readonly record struct OrdnanceFireMessage(
    RoundName Round, byte Weapon, Vector3 Origin, Vector3 Direction, Vector3 Velocity, FireTarget? Target = null)
    : INetMessage<OrdnanceFireMessage>
{
    /// <summary>The width of the message without a <see cref="Target"/>, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + RoundName.Bytes + 32;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.OrdnanceFire;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out OrdnanceFireMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!(reader.Is(Size) || reader.Is(Size + FireTarget.Size)) || reader.Type != Type)
            return false;

        var round = RoundName.Read(ref reader);
        byte weapon = reader.ReadByte();
        _ = reader.ReadByte();
        var direction = new Vector3(reader.ReadUnit(), reader.ReadUnit(), reader.ReadUnit());
        var origin = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        var velocity = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        message = new OrdnanceFireMessage(round, weapon, origin, direction, velocity,
            reader.Length > Size ? FireTarget.Read(ref reader) : null);
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        Round.Write(ref writer);
        writer.WriteByte(Weapon);
        writer.WriteByte(0);
        writer.WriteUnit(Direction.X);
        writer.WriteUnit(Direction.Y);
        writer.WriteUnit(Direction.Z);
        writer.WriteSingle(Origin.X);
        writer.WriteSingle(Origin.Y);
        writer.WriteSingle(Origin.Z);
        writer.WriteSingle(Velocity.X);
        writer.WriteSingle(Velocity.Y);
        writer.WriteSingle(Velocity.Z);
        Target?.Write(ref writer);
        return writer.Close();
    }
}

/// <summary>
/// The host's word that a torpedo was shot down, sent to every guest, which then ends its own copy.
/// The host alone counts the hits on one. Reliable, and in order behind the launch it names.</summary>
public readonly record struct RoundDownMessage(RoundName Round) : INetMessage<RoundDownMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + RoundName.Bytes;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.RoundDown;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out RoundDownMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        message = new RoundDownMessage(RoundName.Read(ref reader));
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        Round.Write(ref writer);
        return writer.Close();
    }
}

/// <summary>
/// A guest's claim that a round of one of its seats struck a torpedo, the counterpart of
/// <see cref="AiHitMessage"/>. Reliable, sent to the host alone, which spends the weapon's damage on
/// its own copy of the torpedo.</summary>
public readonly record struct RoundHitMessage(RoundName Round, byte ShooterSeat, byte Weapon)
    : INetMessage<RoundHitMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + RoundName.Bytes + 2;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.RoundHit;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out RoundHitMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        message = new RoundHitMessage(RoundName.Read(ref reader), reader.ReadByte(), reader.ReadByte());
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        Round.Write(ref writer);
        writer.WriteByte(ShooterSeat);
        writer.WriteByte(Weapon);
        return writer.Close();
    }
}
