using System;
using System.Collections.Generic;

namespace CSVM.Net;

/// <summary>What a <see cref="RaceRunMessage"/> reports about its owner's run.</summary>
public enum NetRaceRun : byte
{
    /// <summary>A kind this build does not know; the host counts nothing for it.</summary>
    Unknown = 0,

    /// <summary>The run's clock started, on the step after its count's GO.</summary>
    Started = 1,

    /// <summary>The run cleared one course zone for the first time, at the run time carried.</summary>
    Zone = 2,

    /// <summary>The run cleared every zone, in the run time carried.</summary>
    Finished = 3,

    /// <summary>The run was thrown away by a held live respawn, or the run or its approach was
    /// stopped by a crash in the final run.</summary>
    Abandoned = 4,

    /// <summary>A held live respawn's fresh run began its approach, sent right after that hold's
    /// abandon. Numbered like a start, so a later abandon can name it; the host grants it only in
    /// its open window. A host that knows no approach refuses it as superseded.</summary>
    Approach = 5,
}

/// <summary>Where a host's stunt race stands, as a <see cref="RaceStateMessage"/> carries it. The
/// values are the race's own phases in order.</summary>
public enum NetRacePhase : byte
{
    /// <summary>The opening count runs and no run may start.</summary>
    Opening = 0,

    /// <summary>The window is open and any pilot may start a run.</summary>
    Open = 1,

    /// <summary>Time is up: a run in progress may still finish inside the cap.</summary>
    FinalRun = 2,

    /// <summary>The race is over and its board is due.</summary>
    Ended = 3,
}

/// <summary>What a <see cref="RaceCallMessage"/> asks of the machines in a stunt race once its
/// window is decided.</summary>
public enum NetRaceCall : byte
{
    /// <summary>A call this build does not know; it does nothing.</summary>
    Unknown = 0,

    /// <summary>The host opened a new window, the one carried, over the same course and field.</summary>
    Rerun = 1,

    /// <summary>The host took the race back to the lobby; every guest follows it there.</summary>
    Lobby = 2,

    /// <summary>A guest left the race, its seats with it.</summary>
    Leave = 3,
}

/// <summary>
/// One fact about a seat's own run, sent by the machine flying it to the host, which times nothing
/// of a remote seat itself. Reliable. <c>Run</c> numbers the owner's runs from 1 within a window,
/// and <c>Window</c> numbers the window. The host drops a repeated start or approach, and any
/// report of a run or window it has passed (<c>docs/org/multiplayer-messages.md</c>).
/// </summary>
public readonly record struct RaceRunMessage(byte Seat, NetRaceRun Kind, byte Zone, byte Window, ushort Run, float RunTime)
    : INetMessage<RaceRunMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 12;

    /// <summary>The zone byte of a report that names no zone.</summary>
    public const byte NoZone = 0xFF;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.RaceRun;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out RaceRunMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte seat = reader.ReadByte();
        var kind = (NetRaceRun)reader.ReadByte();
        byte zone = reader.ReadByte();
        byte window = reader.ReadByte();
        ushort run = reader.ReadUInt16();
        _ = reader.ReadUInt16();
        message = new RaceRunMessage(seat, kind, zone, window, run, reader.ReadSingle());
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        writer.WriteByte((byte)Kind);
        writer.WriteByte(Zone);
        writer.WriteByte(Window);
        writer.WriteUInt16(Run);
        writer.WriteUInt16(0);
        writer.WriteSingle(RunTime);
        return writer.Close();
    }
}

/// <summary>
/// The host's race clock: its phase, how far into it, the window's length and the host's session
/// clock at send. Reliable, sent once a second and at once on every change of phase, the ending
/// among them. <c>Elapsed</c> is the opening's seconds gone during the opening and the window's
/// after it. A guest reads it forward by its lateness, which is how its opening count starts on the
/// host's instant. <c>Window</c> numbers the window, so a guest can tell the host's next one.
/// </summary>
public readonly record struct RaceStateMessage(NetRacePhase Phase, byte Window, float Elapsed, float WindowSeconds, float HostClock)
    : INetMessage<RaceStateMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 16;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.RaceState;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out RaceStateMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        var phase = (NetRacePhase)reader.ReadByte();
        byte window = reader.ReadByte();
        _ = reader.ReadUInt16();
        float elapsed = reader.ReadSingle();
        float windowSeconds = reader.ReadSingle();
        message = new RaceStateMessage(phase, window, elapsed, windowSeconds, reader.ReadSingle());
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte((byte)Phase);
        writer.WriteByte(Window);
        writer.WriteUInt16(0);
        writer.WriteSingle(Elapsed);
        writer.WriteSingle(WindowSeconds);
        writer.WriteSingle(HostClock);
        return writer.Close();
    }
}

/// <summary>
/// The window's end decided by one machine for the rest. The host sends every guest its new window
/// or its return to the lobby; a guest tells the host it left. Reliable, on the channel the race's
/// lines and clock take, so a rerun reaches a guest ahead of the new window's lines.
/// <c>Window</c> numbers the window the call opens or ends (<c>docs/org/multiplayer-messages.md</c>,
/// "Stunt race").
/// </summary>
public readonly record struct RaceCallMessage(NetRaceCall Call, byte Window) : INetMessage<RaceCallMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 4;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.RaceCall;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out RaceCallMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        var call = (NetRaceCall)reader.ReadByte();
        message = new RaceCallMessage(call, reader.ReadByte());
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte((byte)Call);
        writer.WriteByte(Window);
        writer.WriteUInt16(0);
        return writer.Close();
    }
}

/// <summary>
/// One racer's line of the host's leaderboard, sent reliably to every guest whenever the host's
/// record of that racer changes. It carries the counts the boards show and the best time, or the
/// furthest run's zones and time. The ranking run's splits follow, exactly as many as its count byte
/// says, a split below zero being a zone it never cleared. Its width follows the count, up to
/// <see cref="MaxZones"/> splits.
/// </summary>
public readonly struct RaceStandingMessage : INetMessage<RaceStandingMessage>, IEquatable<RaceStandingMessage>
{
    /// <summary>The most zones a line carries, the count byte's range. A run report names zones 0
    /// to 254 beside <see cref="RaceRunMessage.NoZone"/>, so a network race refuses a longer course.</summary>
    public const int MaxZones = byte.MaxValue;

    /// <summary>The width of a line of no splits, header included.</summary>
    public const int FixedSize = NetMessage.HeaderBytes + 20;

    /// <summary>The widest line, <see cref="MaxZones"/> splits.</summary>
    public const int MaxSize = FixedSize + (4 * MaxZones);

    /// <summary>The split a line carries for a zone its ranking run never cleared.</summary>
    public const float NoSplit = -1f;

    private const byte InRunFlag = 0x01;
    private const byte CompletedFlag = 0x02;
    private const byte LeftFlag = 0x04;

    private readonly float[]? _splits;

    /// <summary>One racer's line. <paramref name="splits"/> is cut at <see cref="MaxZones"/>.</summary>
    public RaceStandingMessage(byte seat, byte window, bool inRun, bool completed, ushort runsStarted,
        ushort runsFinished, float bestTime, float timeToMostZones, byte mostZones, byte currentZones,
        IReadOnlyList<float> splits, bool left = false, ushort lapsDone = 0)
        : this(Cut(splits), seat, window, inRun, completed, runsStarted, runsFinished, bestTime, timeToMostZones,
            mostZones, currentZones, left, lapsDone)
    {
    }

    // Takes the array it is handed, so a read allocates its splits once.
    private RaceStandingMessage(float[] splits, byte seat, byte window, bool inRun, bool completed, ushort runsStarted,
        ushort runsFinished, float bestTime, float timeToMostZones, byte mostZones, byte currentZones, bool left, ushort lapsDone)
    {
        LapsDone = lapsDone;
        Seat = seat;
        Left = left;
        Window = window;
        InRun = inRun;
        Completed = completed;
        RunsStarted = runsStarted;
        RunsFinished = runsFinished;
        BestTime = bestTime;
        TimeToMostZones = timeToMostZones;
        MostZones = mostZones;
        CurrentZones = currentZones;
        _splits = splits;
    }

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.RaceStanding;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <summary>The seat this line describes.</summary>
    public byte Seat { get; }

    /// <summary>The window this line belongs to.</summary>
    public byte Window { get; }

    /// <summary>Whether the host counts a run of this racer in progress.</summary>
    public bool InRun { get; }

    /// <summary>Whether the racer has a completed run, so <see cref="BestTime"/> and the splits are its best.</summary>
    public bool Completed { get; }

    /// <summary>Whether the racer's pilot left the race; the line keeps the record it had.</summary>
    public bool Left { get; }

    public ushort RunsStarted { get; }

    public ushort RunsFinished { get; }

    /// <summary>The best completed run's time, zero without one.</summary>
    public float BestTime { get; }

    public float TimeToMostZones { get; }

    public byte MostZones { get; }

    public byte CurrentZones { get; }

    /// <summary>Laps the racer's run in progress, or its last, has closed. A build from before laps
    /// writes 0 in this word.</summary>
    public ushort LapsDone { get; }

    /// <summary>The ranking run's split per course zone, <see cref="NoSplit"/> where it cleared none.</summary>
    public IReadOnlyList<float> Splits => _splits ?? Array.Empty<float>();

    /// <summary>The bytes this line takes on the wire, header included.</summary>
    public int Size => SizeFor(Splits.Count);

    /// <summary>Whether two lines carry the same values.</summary>
    public static bool operator ==(RaceStandingMessage left, RaceStandingMessage right) => left.Equals(right);

    /// <summary>Whether two lines differ.</summary>
    public static bool operator !=(RaceStandingMessage left, RaceStandingMessage right) => !left.Equals(right);

    /// <summary>The width of a line of <paramref name="splits"/> splits, header included.</summary>
    public static int SizeFor(int splits) => FixedSize + (4 * splits);

    /// <summary>Whether a line carries a run of <paramref name="zones"/> zones whole, the one test a
    /// network race puts a course's sequence to.</summary>
    public static bool Carries(int zones) => zones <= MaxZones;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out RaceStandingMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Valid || reader.Type != Type || reader.Length < FixedSize)
            return false;

        byte seat = reader.ReadByte();
        byte flags = reader.ReadByte();
        byte window = reader.ReadByte();
        int count = reader.ReadByte();
        if (reader.Length != SizeFor(count))
            return false;

        ushort started = reader.ReadUInt16();
        ushort finished = reader.ReadUInt16();
        float best = reader.ReadSingle();
        float toMost = reader.ReadSingle();
        byte most = reader.ReadByte();
        byte current = reader.ReadByte();
        ushort laps = reader.ReadUInt16();
        var splits = new float[count];
        for (int i = 0; i < count; i++)
            splits[i] = reader.ReadSingle();

        message = new RaceStandingMessage(splits, seat, window, (flags & InRunFlag) != 0, (flags & CompletedFlag) != 0,
            started, finished, best, toMost, most, current, (flags & LeftFlag) != 0, laps);
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var splits = Splits;
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        writer.WriteByte((byte)((InRun ? InRunFlag : 0) | (Completed ? CompletedFlag : 0) | (Left ? LeftFlag : 0)));
        writer.WriteByte(Window);
        writer.WriteByte((byte)splits.Count);
        writer.WriteUInt16(RunsStarted);
        writer.WriteUInt16(RunsFinished);
        writer.WriteSingle(BestTime);
        writer.WriteSingle(TimeToMostZones);
        writer.WriteByte(MostZones);
        writer.WriteByte(CurrentZones);
        writer.WriteUInt16(LapsDone);
        for (int i = 0; i < splits.Count; i++)
            writer.WriteSingle(splits[i]);

        return writer.Close();
    }

    /// <inheritdoc/>
    public bool Equals(RaceStandingMessage other)
    {
        if (Seat != other.Seat || Window != other.Window || InRun != other.InRun || Completed != other.Completed || Left != other.Left
            || RunsStarted != other.RunsStarted || RunsFinished != other.RunsFinished
            || !BestTime.Equals(other.BestTime) || !TimeToMostZones.Equals(other.TimeToMostZones)
            || MostZones != other.MostZones || CurrentZones != other.CurrentZones || LapsDone != other.LapsDone
            || Splits.Count != other.Splits.Count)
        {
            return false;
        }

        for (int i = 0; i < Splits.Count; i++)
        {
            if (!Splits[i].Equals(other.Splits[i]))
                return false;
        }

        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is RaceStandingMessage other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Seat, Window, RunsStarted, RunsFinished, Splits.Count);

    private static float[] Cut(IReadOnlyList<float> splits)
    {
        ArgumentNullException.ThrowIfNull(splits);
        var cut = new float[Math.Min(splits.Count, MaxZones)];
        for (int i = 0; i < cut.Length; i++)
            cut[i] = splits[i];

        return cut;
    }
}

/// <summary>
/// One seat's touch of a course pylon, so every machine draws that pylon cut. The machine flying
/// the seat sends it, a guest's through the host's relay. Visual only: no race, run, penalty or hit
/// test takes it. <c>Pylon</c> is 0 for a gate's left course pylon and 1 for its right. <c>Time</c>
/// is the host's session clock at the touch. Reliable (<c>docs/org/multiplayer-messages.md</c>,
/// "Stunt race").
/// </summary>
public readonly record struct RaceTouchMessage(byte Seat, byte Window, ushort Gate, byte Pylon, float Height, float Time)
    : INetMessage<RaceTouchMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 16;

    /// <summary>The pylon byte of a gate's left course pylon; its right is one more.</summary>
    public const byte LeftPylon = 0;

    /// <summary>The pylon byte of a gate's right course pylon.</summary>
    public const byte RightPylon = 1;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.RaceTouch;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out RaceTouchMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte seat = reader.ReadByte();
        byte window = reader.ReadByte();
        ushort gate = reader.ReadUInt16();
        byte pylon = reader.ReadByte();
        _ = reader.ReadByte();
        _ = reader.ReadUInt16();
        float height = reader.ReadSingle();
        message = new RaceTouchMessage(seat, window, gate, pylon, height, reader.ReadSingle());
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        writer.WriteByte(Window);
        writer.WriteUInt16(Gate);
        writer.WriteByte(Pylon);
        writer.WriteByte(0);
        writer.WriteUInt16(0);
        writer.WriteSingle(Height);
        writer.WriteSingle(Time);
        return writer.Close();
    }
}
