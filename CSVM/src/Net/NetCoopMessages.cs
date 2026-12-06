using System;
using System.Collections.Generic;

namespace CSVM.Net;

/// <summary>
/// A co-op host's boards as one guest follows them. It names the screen and mission, the round of
/// picks under way and which humans are Ready. Once a mission ends it carries the result. The host
/// sends one to each guest on every change, since the slot differs per guest. Its
/// <see cref="Extra"/> is how many seats after <see cref="Slot"/> that guest's other players got.
/// <see cref="GuestActions"/> is a career host's leave for that guest's requests to change its career.
/// It stays in the lobby, never reaches a session, and is reliable, since each is a whole state.</summary>
public readonly record struct CoopFlowMessage(
    NetCoopScreen Screen, byte MissionSeq, byte Epoch, byte Slot,
    byte ReadyMask, byte Humans, byte Progress, bool Won,
    ushort Airframes, int Objectives, int Cash, byte Locals = 1, byte Extra = 0, bool GuestActions = false)
    : INetMessage<CoopFlowMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 24;

    /// <summary>How many player numbers <see cref="ReadyMask"/> holds, one bit each; a human past
    /// them is never shown Ready.</summary>
    public const int ReadySlots = 8;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.CoopFlow;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <summary>Whether the human at player number <paramref name="slot"/> is Ready.</summary>
    public bool IsReady(int slot) => slot is >= 0 and < ReadySlots && (ReadyMask & (1 << slot)) != 0;

    /// <summary>Whether the host's hangar holds airframe <paramref name="airframe"/>.</summary>
    public bool Offers(int airframe) => airframe is >= 0 and < 16 && (Airframes & (1 << airframe)) != 0;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out CoopFlowMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte screen = reader.ReadByte();
        byte seq = reader.ReadByte();
        byte epoch = reader.ReadByte();
        byte slot = reader.ReadByte();
        byte ready = reader.ReadByte();
        byte humans = reader.ReadByte();
        byte progress = reader.ReadByte();
        byte flags = reader.ReadByte();
        ushort airframes = reader.ReadUInt16();
        byte locals = reader.ReadByte();
        byte extra = reader.ReadByte();
        int objectives = reader.ReadInt32();
        int cash = reader.ReadInt32();
        var known = screen is >= (byte)NetCoopScreen.Cabin and <= (byte)NetCoopScreen.Debrief
            ? (NetCoopScreen)screen
            : NetCoopScreen.Unknown;
        message = new CoopFlowMessage(known, seq, epoch, slot, ready, humans, progress,
            (flags & 1) != 0, airframes, objectives, cash, locals, extra, (flags & 2) != 0);
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte((byte)Screen);
        writer.WriteByte(MissionSeq);
        writer.WriteByte(Epoch);
        writer.WriteByte(Slot);
        writer.WriteByte(ReadyMask);
        writer.WriteByte(Humans);
        writer.WriteByte(Progress);
        writer.WriteByte((byte)((Won ? 1 : 0) | (GuestActions ? 2 : 0)));
        writer.WriteUInt16(Airframes);
        writer.WriteByte(Locals);
        writer.WriteByte(Extra);
        writer.WriteInt32(Objectives);
        writer.WriteInt32(Cash);
        return writer.Close();
    }
}

/// <summary>
/// One aeroplane's ammunition and ordnance picks in the campaign profile's own stored encoding. A
/// byte per gun slot holds the stored ammunition plus one, so 0 is unset. A byte per wing cell
/// holds the stored ordnance value, 0 unset. Twelve bytes on the wire, and all zero is the stock
/// fit. Nothing here knows a weapon id; the session decodes the values against its stock table.
/// </summary>
public readonly record struct CoopFit(uint Ammo, ulong Ordnance)
{
    /// <summary>The bytes a fit takes on the wire.</summary>
    public const int Bytes = GunSlots + Cells;

    /// <summary>How many gun slots a fit carries, the loadout's own ceiling.</summary>
    public const int GunSlots = 4;

    /// <summary>How many wing cells a fit carries, four a wing.</summary>
    public const int Cells = 8;

    /// <summary>Whether nothing is picked, so the aeroplane flies its stock fit.</summary>
    public bool IsStock => Ammo == 0 && Ordnance == 0;

    /// <summary>The stored ammunition for zero-based gun slot <paramref name="slot"/>, or -1 when
    /// unset or out of range.</summary>
    public int AmmoAt(int slot) =>
        slot is >= 0 and < GunSlots ? (int)((Ammo >> (8 * slot)) & 0xFF) - 1 : -1;

    /// <summary>The stored ordnance for wing cell <paramref name="cell"/>, or 0 when unset or out
    /// of range.</summary>
    public int OrdnanceAt(int cell) =>
        cell is >= 0 and < Cells ? (int)((Ordnance >> (8 * cell)) & 0xFF) : 0;

    /// <summary>The fit a profile's stored <paramref name="ammo"/> and <paramref name="ordnance"/>
    /// lists name. A value outside a byte is dropped as unset.</summary>
    public static CoopFit Of(IReadOnlyList<int>? ammo, IReadOnlyList<int>? ordnance)
    {
        uint packedAmmo = 0;
        for (int slot = 0; ammo != null && slot < GunSlots && slot < ammo.Count; slot++)
        {
            if (ammo[slot] is >= 0 and < byte.MaxValue)
            {
                packedAmmo |= (uint)(ammo[slot] + 1) << (8 * slot);
            }
        }

        ulong packedOrdnance = 0;
        for (int cell = 0; ordnance != null && cell < Cells && cell < ordnance.Count; cell++)
        {
            if (ordnance[cell] is > 0 and <= byte.MaxValue)
            {
                packedOrdnance |= (ulong)ordnance[cell] << (8 * cell);
            }
        }

        return new CoopFit(packedAmmo, packedOrdnance);
    }

    internal static CoopFit Read(ref NetMessageReader reader)
    {
        uint ammo = 0;
        for (int slot = 0; slot < GunSlots; slot++)
        {
            ammo |= (uint)reader.ReadByte() << (8 * slot);
        }

        ulong ordnance = 0;
        for (int cell = 0; cell < Cells; cell++)
        {
            ordnance |= (ulong)reader.ReadByte() << (8 * cell);
        }

        return new CoopFit(ammo, ordnance);
    }

    internal void Write(ref NetMessageWriter writer)
    {
        for (int slot = 0; slot < GunSlots; slot++)
        {
            writer.WriteByte((byte)(Ammo >> (8 * slot)));
        }

        for (int cell = 0; cell < Cells; cell++)
        {
            writer.WriteByte((byte)(Ordnance >> (8 * cell)));
        }
    }
}

/// <summary>
/// A co-op guest's answer on its flight check, under the round it answers. It names the airframe it
/// flies, its fit, the guest's callsign, its chosen pilot voice and whether it is Ready. On a
/// campaign it also names the plane of the host's hangar it picked (<see cref="Plane"/>). A host
/// counts a Ready only under its own current round, so a Ready from before a mission change never
/// launches the next one. The Left flag says the guest walked out, kept in the lobby so no session
/// carries it on. A guest flying several seats sends one per seat, each with its place
/// (<see cref="Local"/>) and whether another follows (<see cref="More"/>).
/// </summary>
public readonly record struct CoopPickMessage(
    byte Epoch, bool Ready, byte Airframe, CoopFit Fit = default, string Name = "", bool Left = false,
    byte Plane = CoopPickMessage.NoPlane, byte Voice = CoopPickMessage.NoVoice, byte Local = 0, bool More = false)
    : INetMessage<CoopPickMessage>
{
    /// <summary>The largest <see cref="Local"/> the flags byte carries: two bits above the voice,
    /// four seats at one machine, which an older reader ignores.</summary>
    public const byte MaxLocal = 3;

    /// <summary>The <see cref="Voice"/> of a player that chose none, as an older build's pick reads.
    /// Any other value is the voice's place in the Voice list plus one, 1 to 7.</summary>
    public const byte NoVoice = 0;

    /// <summary>The largest <see cref="Voice"/> the flags byte carries: three bits above the Ready
    /// and Left bits, which an older reader ignores.</summary>
    public const byte MaxVoice = 7;

    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 4 + CoopFit.Bytes + NameBytes;

    /// <summary>How many bytes the player name takes, the roster's own callsign width.</summary>
    public const int NameBytes = SeatRosterMessage.CallsignBytes;

    /// <summary>The <see cref="Plane"/> of a guest that has picked no plane of the hangar.</summary>
    public const byte NoPlane = 0;

    /// <summary>The <see cref="Plane"/> of a guest that picked the shared stock Devastator.</summary>
    public const byte StockPlane = 0xFF;

    private const int VoiceShift = 2;
    private const int LocalShift = 5;
    private const int MoreBit = 0x80;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.CoopPick;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <summary>The picked plane as an index into the host's hangar: -1 for the stock Devastator,
    /// -2 for no pick. Any other byte is the index plus one.</summary>
    public int PlaneIndex => Plane switch
    {
        NoPlane => -2,
        StockPlane => -1,
        _ => Plane - 1,
    };

    /// <summary>The <see cref="Plane"/> byte for <paramref name="index"/>, the reverse of
    /// <see cref="PlaneIndex"/>. An index past the byte reads as no pick.</summary>
    public static byte PlaneByte(int index) => index switch
    {
        -1 => StockPlane,
        >= 0 and < StockPlane - 1 => (byte)(index + 1),
        _ => NoPlane,
    };

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out CoopPickMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte epoch = reader.ReadByte();
        byte flags = reader.ReadByte();
        byte airframe = reader.ReadByte();
        byte plane = reader.ReadByte();
        var fit = CoopFit.Read(ref reader);
        string name = reader.ReadText(NameBytes);
        byte voice = (byte)((flags >> VoiceShift) & MaxVoice);
        byte local = (byte)((flags >> LocalShift) & MaxLocal);
        message = new CoopPickMessage(epoch, (flags & 1) != 0, airframe, fit, name, (flags & 2) != 0, plane, voice,
            local, (flags & MoreBit) != 0);
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Epoch);
        int voice = Voice <= MaxVoice ? Voice : NoVoice;
        int local = Math.Min((int)Local, MaxLocal);
        writer.WriteByte((byte)((Ready ? 1 : 0) | (Left ? 2 : 0) | (voice << VoiceShift) | (local << LocalShift)
            | (More ? MoreBit : 0)));
        writer.WriteByte(Airframe);
        writer.WriteByte(Plane);
        Fit.Write(ref writer);
        writer.WriteText(Name, NameBytes);
        return writer.Close();
    }
}

/// <summary>
/// One plane of a co-op host's hangar as its guests pick from it. It names its place and the
/// hangar's size, the seat that holds it, its airframe, stored fit, build and name. The build is
/// null for a plane with none on file. The host sends every plane to every guest, and again
/// whenever one changes. The holders are the host's settling of every seat's pick, so every
/// machine refuses the same taken planes. Kept in the lobby by place.
/// </summary>
public readonly record struct CoopHangarMessage(
    byte Index, byte Count, byte Holder, byte Airframe, CoopFit Fit = default, NetPlaneBuild? Build = null,
    string Name = "")
    : INetMessage<CoopHangarMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 5 + CoopFit.Bytes + NetPlaneBuild.Bytes + NetPlaneBuild.NameBytes + NameBytes;

    /// <summary>How many bytes the plane's name takes: the hangar's 32-character name cap and its
    /// terminator.</summary>
    public const int NameBytes = 33;

    /// <summary>The <see cref="Holder"/> of a plane no seat holds.</summary>
    public const byte NoHolder = 0xFF;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.CoopHangar;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <summary>Whether a seat holds this plane.</summary>
    public bool Held => Holder != NoHolder;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out CoopHangarMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte index = reader.ReadByte();
        byte count = reader.ReadByte();
        byte holder = reader.ReadByte();
        byte airframe = reader.ReadByte();
        bool built = reader.ReadByte() != 0;
        var fit = CoopFit.Read(ref reader);
        var build = NetPlaneBuild.Read(ref reader);
        message = new CoopHangarMessage(index, count, holder, airframe, fit, built ? build : null, reader.ReadText(NameBytes));
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Index);
        writer.WriteByte(Count);
        writer.WriteByte(Holder);
        writer.WriteByte(Airframe);
        writer.WriteByte(Build != null ? (byte)1 : (byte)0);
        Fit.Write(ref writer);
        (Build ?? new NetPlaneBuild()).Write(ref writer);
        writer.WriteText(Name ?? string.Empty, NameBytes);
        return writer.Close();
    }
}

/// <summary>
/// One seat's fit as a co-op host launched it, sent to every guest for every seat before the
/// session's opener. Every machine then builds each aeroplane with the ammunition and ordnance its
/// pilot chose, rather than a remote seat flying its stock fit. Kept in the lobby by seat.
/// </summary>
public readonly record struct CoopSeatFitMessage(byte Seat, CoopFit Fit)
    : INetMessage<CoopSeatFitMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 4 + CoopFit.Bytes;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.CoopSeatFit;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out CoopSeatFitMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte seat = reader.ReadByte();
        _ = reader.ReadByte();
        _ = reader.ReadUInt16();
        message = new CoopSeatFitMessage(seat, CoopFit.Read(ref reader));
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        writer.WriteByte(0);
        writer.WriteUInt16(0);
        Fit.Write(ref writer);
        return writer.Close();
    }
}

/// <summary>
/// The campaign wingman's aeroplane as a co-op host launched it: the airframe its profile picked
/// and that plane's fit. Sent to every guest before the session's opener, since every machine
/// builds the host-owned wingman itself and must build the same def. Kept in the lobby.
/// </summary>
public readonly record struct CoopWingmanMessage(byte Airframe, CoopFit Fit)
    : INetMessage<CoopWingmanMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 4 + CoopFit.Bytes;

    /// <summary>The airframe value saying the host's profile binds no wingman aeroplane, so the
    /// wingman block flies its own def on every machine.</summary>
    public const byte NoAirframe = 0xFF;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.CoopWingman;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <summary>Whether the host named an airframe for the wingman.</summary>
    public bool Binds => Airframe != NoAirframe;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out CoopWingmanMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte airframe = reader.ReadByte();
        _ = reader.ReadByte();
        _ = reader.ReadUInt16();
        message = new CoopWingmanMessage(airframe, CoopFit.Read(ref reader));
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Airframe);
        writer.WriteByte(0);
        writer.WriteUInt16(0);
        Fit.Write(ref writer);
        return writer.Close();
    }
}

/// <summary>
/// A co-op career's text under a round, as the career's own JSON. The host's launch spec goes to every guest before the
/// session's opener, since each guest generates the sortie from it. The host's sortie draft and a guest's pick go on
/// each change while the flight check is open. The host's career goes after each save (<see cref="CoopCareerKind"/>). Kept in the lobby, its width following its
/// text up to <see cref="MaxSize"/>. Nothing here reads the text.
/// </summary>
public readonly record struct CoopCareerMessage(byte Epoch, string Json, CoopCareerKind Kind = CoopCareerKind.Launch) : INetMessage<CoopCareerMessage>
{
    /// <summary>The widest message, header included, which the header's 16-bit length bounds.</summary>
    public const int MaxSize = ushort.MaxValue;

    // The header, the round, the kind and the text's count.
    private const int FixedBytes = NetMessage.HeaderBytes + 1 + 1 + 2;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.CoopCareer;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <summary>The bytes this message takes on the wire, header included.</summary>
    public int Size => FixedBytes + System.Text.Encoding.UTF8.GetByteCount(Json ?? "");

    /// <summary>Whether this message is no wider than <see cref="MaxSize"/>, so it can be sent.</summary>
    public bool Fits => Size <= MaxSize;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out CoopCareerMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Valid || reader.Type != Type || reader.Length < FixedBytes)
            return false;

        byte epoch = reader.ReadByte();
        byte kind = reader.ReadByte();
        string json = reader.ReadString();
        if (!reader.Valid || reader.Position != reader.Length || kind > (byte)CoopCareerKind.Request)
            return false;

        message = new CoopCareerMessage(epoch, json, (CoopCareerKind)kind);
        return true;
    }

    /// <inheritdoc/>
    /// <remarks>⚠ Do not write a message that fails <see cref="Fits"/>; its count would wrap, so this throws.</remarks>
    public int Write(Span<byte> into)
    {
        if (!Fits)
        {
            throw new InvalidOperationException($"a career message of {Size} bytes passes the {MaxSize}-byte limit");
        }

        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Epoch);
        writer.WriteByte((byte)Kind);
        writer.WriteString(Json ?? "");
        return writer.Close();
    }
}

/// <summary>
/// One object of the co-op host's persist log: its chapter, capturing story position, gamez node
/// index and state. The host sends one per object to every guest before a launch's opener. A guest
/// has no profile, so this is what opens its world on the host's wreckage. The lobby keeps them,
/// and the word marked <see cref="Opens"/> replaces whatever an earlier launch left there.
/// </summary>
public readonly record struct CoopPersistMessage(byte Chapter, bool Destroyed, short Seq, int Node, float Health,
    bool Opens = false)
    : INetMessage<CoopPersistMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 12;

    /// <summary>The node of the word that opens an empty log and carries no object.</summary>
    public const int NoNode = -1;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.CoopPersist;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out CoopPersistMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte chapter = reader.ReadByte();
        byte flags = reader.ReadByte();
        short seq = reader.ReadInt16();
        int node = reader.ReadInt32();
        message = new CoopPersistMessage(chapter, (flags & 1) != 0, seq, node, reader.ReadSingle(), (flags & 2) != 0);
        return reader.Valid;
    }

    /// <summary>A launch's whole log as it goes on the wire, its first word marked as opening it. An
    /// empty log is one opening word with no object, so a guest never keeps an earlier launch's.
    /// </summary>
    public static List<CoopPersistMessage> Batch(IReadOnlyList<CoopPersistMessage> log)
    {
        ArgumentNullException.ThrowIfNull(log);
        var words = new List<CoopPersistMessage>(Math.Max(1, log.Count));
        for (int i = 0; i < log.Count; i++)
        {
            words.Add(log[i] with { Opens = i == 0 });
        }

        if (words.Count == 0)
        {
            words.Add(new CoopPersistMessage(0, false, -1, NoNode, 0f, Opens: true));
        }

        return words;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Chapter);
        writer.WriteByte((byte)((Destroyed ? 1 : 0) | (Opens ? 2 : 0)));
        writer.WriteInt16(Seq);
        writer.WriteInt32(Node);
        writer.WriteSingle(Health);
        return writer.Close();
    }
}

/// <summary>
/// A campaign film a co-op host started or ended. The ordinal counts the host's films, so a guest
/// tells a new film from the end of the one it plays. Each guest plays the named film and ends it
/// when the host's ends. Kept in the lobby like the flow, and never reaches a session.
/// </summary>
public readonly record struct CoopFilmMessage(byte Ordinal, bool Playing, NetCoopFilm Film, byte Chapter)
    : INetMessage<CoopFilmMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 4;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.CoopFilm;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out CoopFilmMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte ordinal = reader.ReadByte();
        bool playing = reader.ReadByte() != 0;
        var film = (NetCoopFilm)reader.ReadByte();
        message = new CoopFilmMessage(ordinal, playing, film, reader.ReadByte());
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Ordinal);
        writer.WriteByte(Playing ? (byte)1 : (byte)0);
        writer.WriteByte((byte)Film);
        writer.WriteByte(Chapter);
        return writer.Close();
    }
}
