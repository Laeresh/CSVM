using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using CSVM.Net;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The wire vocabulary off-engine: one round trip per message type, the header a receiver routes
/// on, and the reliability class each type declares. It also covers the rejections a
/// deserialiser owes a short or mistyped buffer, and the width budget the per-frame aircraft
/// state message is held to. Nothing here needs a transport: every test writes into a span and
/// reads it back, which is exactly what a session hands a transport.
/// </summary>
[Trait("Tier", "Quick")]
public class NetMessagesTests
{
    // How many decimal places a quantised field is compared to. The coarsest is a control
    // surface at 1/127, so two places is a real check and not a rounded-away one.
    private const int QuantisedPlaces = 2;

    [Fact]
    public void AircraftStateRoundTripsPosePlusControlsAndFitsTheBudget()
    {
        var sent = new AircraftStateMessage(
            Seat: 3,
            Sequence: 40000,
            Position: new Vector3(1234.5f, -678.25f, 9012.75f),
            Attitude: new Quaternion(0.5f, -0.5f, 0.5f, 0.5f),
            Velocity: new Vector3(-90.5f, 3.25f, 120f),
            Throttle: 0.85f,
            Aileron: -0.5f,
            Elevator: 0.25f,
            Rudder: 1f,
            Nitro: true);

        Span<byte> buffer = stackalloc byte[64];
        int written = sent.Write(buffer);

        Assert.Equal(AircraftStateMessage.Size, written);
        Assert.True(
            AircraftStateMessage.Size <= NetMessage.AircraftStateBudget,
            $"the per-frame message is {AircraftStateMessage.Size} bytes, over the " +
            $"{NetMessage.AircraftStateBudget}-byte budget");
        Assert.True(AircraftStateMessage.TryRead(buffer[..written], out var got));
        Assert.Equal(sent.Seat, got.Seat);
        Assert.Equal(sent.Sequence, got.Sequence);
        Assert.Equal(sent.Position, got.Position);
        Assert.Equal(sent.Velocity, got.Velocity);
        Assert.Equal(sent.Attitude.X, got.Attitude.X, QuantisedPlaces);
        Assert.Equal(sent.Attitude.Y, got.Attitude.Y, QuantisedPlaces);
        Assert.Equal(sent.Attitude.Z, got.Attitude.Z, QuantisedPlaces);
        Assert.Equal(sent.Attitude.W, got.Attitude.W, QuantisedPlaces);
        Assert.Equal(sent.Throttle, got.Throttle, QuantisedPlaces);
        Assert.Equal(sent.Aileron, got.Aileron, QuantisedPlaces);
        Assert.Equal(sent.Elevator, got.Elevator, QuantisedPlaces);
        Assert.Equal(sent.Rudder, got.Rudder, QuantisedPlaces);
        Assert.True(got.Nitro);
        Assert.False(got.Headlight);
    }

    // The headlight and the owner's nitro loop share the nitro's flags byte. Each pairing comes
    // back as sent, and the message keeps its width.
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    public void AircraftStateRoundTripsTheHeadlightBesideTheNitroWithinTheBudget(bool nitro, bool headlight, bool loop)
    {
        var sent = new AircraftStateMessage(
            2, 7, Vector3.One, Quaternion.Identity, Vector3.Zero, 0.5f, 0f, 0f, 0f, nitro, headlight, loop);

        Span<byte> buffer = stackalloc byte[64];
        int written = sent.Write(buffer);

        Assert.Equal(AircraftStateMessage.Size, written);
        Assert.True(AircraftStateMessage.Size <= NetMessage.AircraftStateBudget);
        Assert.True(AircraftStateMessage.TryRead(buffer[..written], out var got));
        Assert.Equal(nitro, got.Nitro);
        Assert.Equal(headlight, got.Headlight);
        Assert.Equal(loop, got.NitroLoop);
    }

    // A stick held hard over must not come back on the other side of neutral. An unclamped
    // multiply into a 16-bit field is exactly what would do that.
    [Fact]
    public void AircraftStateClampsAnOvershootInsteadOfWrappingItsSign()
    {
        var sent = new AircraftStateMessage(
            0, 0, Vector3.Zero, new Quaternion(1.4f, 0f, 0f, 0f), Vector3.Zero,
            2f, -3f, 3f, 0f, false);

        Span<byte> buffer = stackalloc byte[AircraftStateMessage.Size];
        sent.Write(buffer);

        Assert.True(AircraftStateMessage.TryRead(buffer, out var got));
        Assert.Equal(1f, got.Attitude.X, QuantisedPlaces);
        Assert.Equal(1f, got.Throttle, QuantisedPlaces);
        Assert.Equal(-1f, got.Aileron, QuantisedPlaces);
        Assert.Equal(1f, got.Elevator, QuantisedPlaces);
    }

    [Fact]
    public void FireRoundTripsItsOriginAimAndLock()
    {
        var sent = new FireMessage(
            Seat: 1,
            Weapon: 2,
            Sequence: 7,
            Origin: new Vector3(10f, -20f, 30.5f),
            Direction: new Vector3(0f, 0f, -1f),
            TargetSeat: NetMessage.NoSeat);

        Span<byte> buffer = stackalloc byte[FireMessage.Size];
        int written = sent.Write(buffer);

        Assert.Equal(FireMessage.Size, written);
        Assert.True(FireMessage.TryRead(buffer, out var got));
        Assert.Equal(sent.Seat, got.Seat);
        Assert.Equal(sent.Weapon, got.Weapon);
        Assert.Equal(sent.Sequence, got.Sequence);
        Assert.Equal(sent.Origin, got.Origin);
        Assert.Equal(sent.Direction.Z, got.Direction.Z, QuantisedPlaces);
        Assert.Equal(NetMessage.NoSeat, got.TargetSeat);
    }

    [Fact]
    public void HitRoundTripsTheShootersClaim()
    {
        var sent = new HitMessage(VictimSeat: 2, ShooterSeat: 0, Weapon: 5, Damage: 0.75f,
            Part: 3, LocalImpact: new Vector3(0.5f, -1.25f, 2f));

        Span<byte> buffer = stackalloc byte[HitMessage.Size];
        int written = sent.Write(buffer);

        Assert.Equal(HitMessage.Size, written);
        Assert.True(HitMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.Equal(NetMessage.NoSeat, got.Hull);

        // A hull's broadside round rides in the same width, the hull where the padding was.
        var broadside = sent with { ShooterSeat = NetMessage.NoSeat, Hull = 1 };
        Assert.Equal(HitMessage.Size, broadside.Write(buffer));
        Assert.True(HitMessage.TryRead(buffer, out var fired));
        Assert.Equal(broadside, fired);
    }

    [Fact]
    public void DamageRoundTripsTheOwnersWholeLedger()
    {
        var pools = new DamagePools(4, DamagePools.Word(0.25f), DamagePools.Word(0.6f), 0UL, 0UL)
            .WithZone(0, 0f, 0.4f)
            .WithZone(1, 1f, 1f)
            .WithZone(2, 0.5f, 0.851f)
            .WithZone(3, 0f, 0f);
        var sent = new DamageMessage(Seat: 4, pools);

        Span<byte> buffer = stackalloc byte[DamageMessage.Size];
        int written = sent.Write(buffer);

        Assert.Equal(DamageMessage.Size, written);
        Assert.True(DamageMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.Equal(DamagePools.Full, got.Pools.ArmorAt(1));
        Assert.Equal(0, got.Pools.HealthAt(3));
        Assert.InRange(DamagePools.Fraction(got.Pools.HealthAt(0)), 0.4f - 1e-4f, 0.4f + 1e-4f);
    }

    // The 16-bit step is what keeps a stage's threshold honest on the reader. A zone just above
    // the 0.85 fuel-leak entry must still read above it, and a full pool must read exactly 1.
    [Fact]
    public void ADamageWordKeepsAThresholdsSideAndAFullPoolExact()
    {
        Assert.True(DamagePools.Fraction(DamagePools.Word(0.8501f)) > 0.85f);
        Assert.True(DamagePools.Fraction(DamagePools.Word(0.8499f)) <= 0.85f);
        Assert.Equal(1f, DamagePools.Fraction(DamagePools.Word(1f)));
        Assert.Equal(0f, DamagePools.Fraction(DamagePools.Word(-0.2f)));
        Assert.Equal(DamagePools.Full, DamagePools.Word(1.3f));
    }

    // Only four zones ride. A zone past them is neither written nor read as damaged, and setting
    // one leaves its neighbours' words alone.
    [Fact]
    public void DamagePoolsCarryFourZonesEachInItsOwnWord()
    {
        var pools = new DamagePools(6, DamagePools.Full, DamagePools.Full, 0UL, 0UL)
            .WithZone(2, 0.5f, 0.5f)
            .WithZone(5, 0f, 0f);

        Assert.Equal(DamagePools.Word(0.5f), pools.HealthAt(2));
        Assert.Equal(0, pools.HealthAt(1));
        Assert.Equal(0, pools.HealthAt(3));
        Assert.Equal(DamagePools.Full, pools.HealthAt(5));
        Assert.Equal(new DamagePools(6, DamagePools.Full, DamagePools.Full, 0UL, 0UL).WithZone(2, 0.5f, 0.5f), pools);
    }

    // The original's 0x12 shape: a killer beside the victim and a cause word. The no-killer case
    // is the marker, not seat 0, because seat 0 is a real seat.
    [Theory]
    [InlineData(1, NetDeathCause.Killer, 0u)]
    [InlineData((int)NetMessage.NoSeat, NetDeathCause.Suicide, 0u)]
    [InlineData(2, NetDeathCause.ZeppelinPart, 0x1234u)]
    [InlineData(3, NetDeathCause.TurretOwner, 0xdeadbeefu)]
    public void DeathRoundTripsEveryCause(int killer, NetDeathCause cause, uint source)
    {
        var sent = new DeathMessage(VictimSeat: 5, KillerSeat: (byte)killer, cause, source);

        Span<byte> buffer = stackalloc byte[DeathMessage.Size];
        int written = sent.Write(buffer);

        Assert.Equal(DeathMessage.Size, written);
        Assert.True(DeathMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
    }

    [Fact]
    public void SpawnRoundTripsTheHostsPlacement()
    {
        var sent = new SpawnMessage(Seat: 6, Kind: NetSpawnKind.Respawn, EntryIndex: 11);

        Span<byte> buffer = stackalloc byte[SpawnMessage.Size];
        int written = sent.Write(buffer);

        Assert.Equal(SpawnMessage.Size, written);
        Assert.True(SpawnMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
    }

    [Fact]
    public void SpawnRequestRoundTripsTheAskingSeat()
    {
        var sent = new SpawnRequestMessage(Seat: 5);

        Span<byte> buffer = stackalloc byte[SpawnRequestMessage.Size];
        int written = sent.Write(buffer);

        Assert.Equal(SpawnRequestMessage.Size, written);
        Assert.True(SpawnRequestMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
    }

    // A penalty has to survive the wire as a negative, because the score is the number the kill
    // target is compared against.
    [Fact]
    public void ScoreRoundTripsANegativeTotal()
    {
        var sent = new ScoreMessage(Seat: 7, Score: -3, Kills: 4, Deaths: 7);

        Span<byte> buffer = stackalloc byte[ScoreMessage.Size];
        int written = sent.Write(buffer);

        Assert.Equal(ScoreMessage.Size, written);
        Assert.True(ScoreMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.Equal(-3, got.Score);
    }

    [Fact]
    public void MatchStateRoundTripsTheClockAndItsEnding()
    {
        var sent = new MatchStateMessage(
            RemainingSeconds: 123.5f, TimeLimitSeconds: 300f, ScoreTarget: 10,
            End: NetMatchEnd.TimeLimit, HostClock: 176.5f);

        Span<byte> buffer = stackalloc byte[MatchStateMessage.Size];
        int written = sent.Write(buffer);

        Assert.Equal(MatchStateMessage.Size, written);
        Assert.True(MatchStateMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.Equal(176.5f, got.HostClock);
    }

    [Fact]
    public void AnEndingsWinnerTellsADrawFromNoWinnerNamed()
    {
        int? Heard(int? winner)
        {
            var sent = new MatchStateMessage(0f, 300f, 10, NetMatchEnd.TimeLimit, 1f, MatchStateMessage.WinnerByte(winner));
            var buffer = new byte[MatchStateMessage.Size];
            sent.Write(buffer);
            Assert.True(MatchStateMessage.TryRead(buffer, out var got));
            return got.NamedWinner;
        }

        Assert.Equal(3, Heard(3));
        Assert.Equal(NetSeats.SeatCapacity, Heard(NetSeats.SeatCapacity));
        Assert.Equal(0, Heard(0));
        Assert.Null(Heard(null));

        // A host from before the winner byte sends 0 on a time or score end: no winner named, never
        // a draw.
        Assert.Null(new MatchStateMessage(0f, 300f, 10, NetMatchEnd.ScoreTarget, 1f, Winner: 0).NamedWinner);
        Assert.Equal(0, new MatchStateMessage(0f, 300f, 10, NetMatchEnd.ScoreTarget, 1f, Winner: MatchStateMessage.DrawWinner).NamedWinner);
    }

    [Fact]
    public void DirectorTransitionRoundTripsItsCodeIdAndStamp()
    {
        var sent = new DirectorTransitionMessage(Code: 2, Id: -1, HostClock: 412.25f);

        Span<byte> buffer = stackalloc byte[DirectorTransitionMessage.Size];
        int written = sent.Write(buffer);

        Assert.Equal(16, written);
        Assert.True(DirectorTransitionMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.Equal(412.25f, got.HostClock);
    }

    [Fact]
    public void DirectorTransitionOfTheOldWidthIsRejected()
    {
        Span<byte> buffer = stackalloc byte[DirectorTransitionMessage.Size];
        new DirectorTransitionMessage(Code: 2, Id: 7, HostClock: 1f).Write(buffer);

        Assert.False(DirectorTransitionMessage.TryRead(buffer[..12], out _));
    }

    [Fact]
    public void SeatRosterRoundTripsEverySeatAndTheSeed()
    {
        var seats = new List<NetSeatEntry>
        {
            new(0, 1, "plane3", true, "Falcon"),
            new(1, 2, "plane0", false, "Nathan Zachary"),
            new(2, 2, "plane7", false, string.Empty),
        };
        var sent = new SeatRosterMessage(0xc0ffee01u, seats);

        var buffer = new byte[SeatRosterMessage.SizeFor(seats.Count)];
        int written = sent.Write(buffer);

        Assert.Equal(buffer.Length, written);
        Assert.True(SeatRosterMessage.TryRead(buffer, out var got));
        Assert.Equal(sent.Seed, got.Seed);
        Assert.Equal(seats.Count, got.Seats.Count);
        for (int i = 0; i < seats.Count; i++)
            Assert.Equal(seats[i], got.Seats[i]);
    }

    // Every seat's pilot voice rides bits 1 to 3 of its flags byte beside the host bit. The entry
    // keeps its width, and an older reader, which reads bit 0 alone, still finds the host.
    [Fact]
    public void SeatRosterCarriesEachSeatsVoiceBesideTheHostBit()
    {
        var seats = new List<NetSeatEntry>
        {
            new(0, 1, "plane3", true, "host", Voice: 1),
            new(1, 2, "plane0", false, "guest", Voice: CoopPickMessage.MaxVoice),
            new(2, 2, "plane7", false, "quiet"),
        };
        var buffer = new byte[SeatRosterMessage.SizeFor(seats.Count)];
        new SeatRosterMessage(5u, seats).Write(buffer);

        Assert.True(SeatRosterMessage.TryRead(buffer, out var got));
        Assert.Equal(new byte[] { 1, CoopPickMessage.MaxVoice, CoopPickMessage.NoVoice }, got.Seats.Select(s => s.Voice).ToArray());
        Assert.Equal(new[] { true, false, false }, got.Seats.Select(s => s.IsHost).ToArray());
        int flags = SeatRosterMessage.PrefixSize + 2;
        Assert.Equal(1, buffer[flags] & 1);
        Assert.Equal(1 | (1 << 1), buffer[flags]);

        // ABLE-TO-FAIL CONTROL: a voice past the three bits is sent as none rather than spilling
        // into the next field.
        new SeatRosterMessage(5u, new List<NetSeatEntry> { new(0, 0, "plane0", false, "x", Voice: 9) }).Write(buffer);
        Assert.True(SeatRosterMessage.TryRead(buffer.AsSpan(0, SeatRosterMessage.SizeFor(1)), out var clipped));
        Assert.Equal(CoopPickMessage.NoVoice, clipped.Seats[0].Voice);
    }

    // A nameless player rides bit 4 of the flags byte. Every machine's marker then reads it as
    // "Unknown" rather than the roster's stand-in callsign.
    [Fact]
    public void SeatRosterCarriesANamelessPlayerBesideTheVoice()
    {
        var seats = new List<NetSeatEntry>
        {
            new(0, 0, "plane0", true, "P1", Voice: CoopPickMessage.MaxVoice, Unnamed: true),
            new(1, 0, "plane1", false, "Lucy", Voice: 2),
            new(2, 0, "plane2", false, "guest 7", Unnamed: true),
        };
        var buffer = new byte[SeatRosterMessage.SizeFor(seats.Count)];
        new SeatRosterMessage(5u, seats).Write(buffer);

        Assert.True(SeatRosterMessage.TryRead(buffer, out var got));
        Assert.Equal(new[] { true, false, true }, got.Seats.Select(s => s.Unnamed).ToArray());

        // ABLE-TO-FAIL CONTROL: the bit leaves the host bit and a full voice where they were.
        Assert.Equal(seats, got.Seats.ToList());
        Assert.Equal(1 | (CoopPickMessage.MaxVoice << 1) | (1 << 4), buffer[SeatRosterMessage.PrefixSize + 2]);
    }

    // A bot rides bit 5 of the flags byte and its skill tier bits 6 and 7. A reader of the host bit
    // alone still finds the host.
    [Fact]
    public void SeatRosterCarriesBotsAndTheirSkillBesideTheOtherFlags()
    {
        var seats = new List<NetSeatEntry>
        {
            new(0, 1, "plane3", true, "host", Voice: 2, Unnamed: true),
            new(1, 2, "plane0", false, "guest"),
            new(2, 1, "plane7", true, "Novice", Pilot: NetPilot.Bot, Skill: NetBotSkill.Novice),
            new(3, 2, "plane1", true, "Veteran", Pilot: NetPilot.Bot, Skill: NetBotSkill.Veteran),
            new(4, 0, "plane2", true, "Ace", Voice: 1, Pilot: NetPilot.Bot, Skill: NetBotSkill.Ace),
        };
        var buffer = new byte[SeatRosterMessage.SizeFor(seats.Count)];

        Assert.Equal(SeatRosterMessage.PrefixSize + (SeatRosterMessage.EntrySize * seats.Count), new SeatRosterMessage(5u, seats).Write(buffer));
        Assert.True(SeatRosterMessage.TryRead(buffer, out var got));
        Assert.Equal(seats, got.Seats.ToList());

        int Flags(int entry) => buffer[SeatRosterMessage.PrefixSize + (entry * SeatRosterMessage.EntrySize) + 2];
        Assert.Equal(1 | (2 << 1) | (1 << 4), Flags(0));
        Assert.Equal(0, Flags(1));
        Assert.Equal(1 | (1 << 5), Flags(2));
        Assert.Equal(1 | (1 << 5) | (1 << 6), Flags(3));
        Assert.Equal(1 | (1 << 1) | (1 << 5) | (2 << 6), Flags(4));

        // ABLE-TO-FAIL CONTROL: a tier past Ace, or skill bits on a person, is no roster this writes.
        buffer[SeatRosterMessage.PrefixSize + (4 * SeatRosterMessage.EntrySize) + 2] = (byte)(1 | (1 << 5) | (3 << 6));
        Assert.False(SeatRosterMessage.TryRead(buffer, out _));
        new SeatRosterMessage(5u, seats).Write(buffer);
        buffer[SeatRosterMessage.PrefixSize + SeatRosterMessage.EntrySize + 2] = 1 << 6;
        Assert.False(SeatRosterMessage.TryRead(buffer, out _));
    }

    // A bot's militia and accent ride the two bytes after the reserved one where the airframe index
    // stood. A guest then arms, paints and voices the bot as its host drew it. A person's entry
    // carries neither.
    [Fact]
    public void SeatRosterCarriesABotsMilitiaAndAccent()
    {
        var seats = new List<NetSeatEntry>
        {
            new(0, 1, "plane3", true, "host"),
            new(1, 1, "plane10", true, "Tex", Pilot: NetPilot.Bot, Militia: 0, Accent: 0),
            new(2, 2, "plane7", true, "Jack", Pilot: NetPilot.Bot, Skill: NetBotSkill.Ace, Militia: 4, Accent: 15),
        };
        var buffer = new byte[SeatRosterMessage.SizeFor(seats.Count)];

        Assert.Equal(SeatRosterMessage.PrefixSize + (78 * seats.Count), new SeatRosterMessage(5u, seats).Write(buffer));
        Assert.True(SeatRosterMessage.TryRead(buffer, out var got));
        Assert.Equal(seats, got.Seats.ToList());
        int Entry(int seat) => SeatRosterMessage.PrefixSize + (seat * SeatRosterMessage.EntrySize);
        Assert.Equal(new byte[] { 0, 4, 15 }, buffer.AsSpan(Entry(2) + 3, 3).ToArray());
        Assert.Equal(new[] { NetSeat.Unset, NetSeat.Unset }, new[] { got.Seats[0].Militia, got.Seats[0].Accent });

        // ABLE-TO-FAIL CONTROL: a roster of another entry width is no roster this reads.
        Assert.False(SeatRosterMessage.TryRead(buffer.AsSpan(0, SeatRosterMessage.PrefixSize + (20 * seats.Count)), out _));
    }

    // A militia past the table, an accent past the wingman range, or either on a person's entry is no
    // roster this vocabulary writes. The reader refuses it before a bot is armed or voiced.
    [Theory]
    [InlineData(1, NetSeat.MilitiaRows, 0)]
    [InlineData(1, 0, NetSeat.MaxAccent + 1)]
    [InlineData(0, 4, NetSeat.Unset)]
    [InlineData(0, NetSeat.Unset, 12)]
    public void SeatRosterRefusesAMilitiaOrAccentItCannotCarry(int seat, int militia, int accent)
    {
        var seats = new List<NetSeatEntry>
        {
            new(0, 0, "plane3", true, "host"),
            new(1, 0, "plane3", true, "Tex", Pilot: NetPilot.Bot, Militia: 12, Accent: NetSeat.MaxAccent),
        };
        var buffer = new byte[SeatRosterMessage.SizeFor(seats.Count)];
        new SeatRosterMessage(5u, seats).Write(buffer);

        // ABLE-TO-FAIL CONTROL: the last row and the top accent, on a bot, read.
        Assert.True(SeatRosterMessage.TryRead(buffer, out _));

        int entry = SeatRosterMessage.PrefixSize + (seat * SeatRosterMessage.EntrySize);
        buffer[entry + 4] = (byte)militia;
        buffer[entry + 5] = (byte)accent;
        Assert.False(SeatRosterMessage.TryRead(buffer, out _));
    }

    // A seat's airframe rides as its node, a stock one or a plane mod's id, after the callsign. Any
    // node of the registry and any mod id ModPlanes admits (31 bytes) reads back whole.
    [Theory]
    [InlineData("player_pfighter")]
    [InlineData("player_bhawk")]
    [InlineData("avenger_e1c")]
    [InlineData("a_mod_id_of_thirty_one_bytes_xx")]
    public void SeatRosterCarriesTheAirframeAsItsNode(string plane)
    {
        Assert.Equal(SeatRosterMessage.PlaneBytes - 1, "a_mod_id_of_thirty_one_bytes_xx".Length);
        var seats = new List<NetSeatEntry> { new(0, 0, plane, true, "host"), new(1, 0, "player_fury", false, "guest") };
        var buffer = new byte[SeatRosterMessage.SizeFor(seats.Count)];
        new SeatRosterMessage(5u, seats).Write(buffer);

        Assert.True(SeatRosterMessage.TryRead(buffer, out var got));
        Assert.Equal(new[] { plane, "player_fury" }, got.Seats.Select(s => s.Plane).ToArray());
        int field = SeatRosterMessage.PrefixSize + 6 + SeatRosterMessage.CallsignBytes;
        Assert.Equal(plane, System.Text.Encoding.UTF8.GetString(buffer, field, plane.Length));

        // ABLE-TO-FAIL CONTROL: a 46-byte entry, the roster of a build that sent an airframe index,
        // is refused rather than read as seats. The two builds never fly one field.
        var old = new byte[SeatRosterMessage.PrefixSize + (46 * 2)];
        buffer.AsSpan(0, old.Length).CopyTo(old);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(old.AsSpan(2), (ushort)old.Length);
        Assert.False(SeatRosterMessage.TryRead(old, out _));
    }

    // A host's plane mods cross by id, content hash and parent, in its row order. Every lobby
    // airframe byte is a row of them: the stock eleven, then the mods.
    [Fact]
    public void ModSetRoundTripsAndNamesTheSessionsAirframeRows()
    {
        string hashA = new string('a', 62) + "01";
        string hashB = "0123456789ABCDEF".ToLowerInvariant() + new string('f', 48);
        var set = new NetModSet(new[] { new NetMod("avenger_e1c", hashA, 2), new NetMod("kestrel_mk2", hashB, 9) });
        var buffer = new byte[ModSetMessage.SizeFor(2)];
        Assert.Equal(buffer.Length, new ModSetMessage(set).Write(buffer));

        Assert.True(ModSetMessage.TryRead(buffer, out var got));
        Assert.Equal(set.Mods, got.Set.Mods);
        Assert.Equal(13, got.Set.Rows);
        Assert.Equal(("player_autogyro", 0), (got.Set.NodeOf(0), got.Set.StockOf(0)));
        Assert.Equal(("avenger_e1c", 2), (got.Set.NodeOf(11), got.Set.StockOf(11)));
        Assert.Equal(("kestrel_mk2", 9), (got.Set.NodeOf(12), got.Set.StockOf(12)));
        Assert.Equal(("", -1), (got.Set.NodeOf(13), got.Set.StockOf(13)));
        Assert.Equal((12, 10, -1), (got.Set.RowOf("kestrel_mk2"), got.Set.RowOf(NetModSet.None.NodeOf(10)), got.Set.RowOf("nope")));

        // ABLE-TO-FAIL CONTROL: a parent past the stock eleven, or a count past the bytes, is refused.
        buffer[ModSetMessage.PrefixSize] = 11;
        Assert.False(ModSetMessage.TryRead(buffer, out _));
        new ModSetMessage(set).Write(buffer);
        buffer[NetMessage.HeaderBytes] = 3;
        Assert.False(ModSetMessage.TryRead(buffer, out _));
    }

    // A guest flies a host's session only holding every host mod under the same hash. Its own extra
    // mods are no refusal; they are simply no row of the session.
    [Fact]
    public void AGuestMissingAHostModOrHoldingAnotherHashIsNamedEachMissingMod()
    {
        string one = new string('1', 64);
        string two = new string('2', 64);
        var host = new NetModSet(new[] { new NetMod("avenger_e1c", one, 2), new NetMod("kestrel_mk2", one, 9) });

        var matched = new NetModSet(new[] { new NetMod("kestrel_mk2", one.ToUpperInvariant(), 9), new NetMod("avenger_e1c", one, 2), new NetMod("extra", two, 0) });
        Assert.Empty(host.MissingFrom(matched));
        Assert.Equal(-1, host.RowOf("extra"));

        var stale = new NetModSet(new[] { new NetMod("avenger_e1c", two, 2) });
        Assert.Equal(new[] { "avenger_e1c", "kestrel_mk2" }, host.MissingFrom(stale).Select(m => m.Id));
        Assert.Equal(new[] { "avenger_e1c", "kestrel_mk2" }, host.MissingFrom(NetModSet.None).Select(m => m.Id));

        // ABLE-TO-FAIL CONTROL: a stock host names nothing, whatever the guest holds.
        Assert.Empty(NetModSet.None.MissingFrom(stale));
    }

    // The callsign field is fixed width, so a long name has to lose its tail rather than the
    // roster losing its alignment.
    [Fact]
    public void SeatRosterTruncatesAnOverLongCallsignAndKeepsItsWidth()
    {
        var seats = new List<NetSeatEntry> { new(0, 0, "plane0", false, new string('x', 40)) };
        var sent = new SeatRosterMessage(1u, seats);

        var buffer = new byte[SeatRosterMessage.SizeFor(1)];
        int written = sent.Write(buffer);

        Assert.Equal(SeatRosterMessage.SizeFor(1), written);
        Assert.True(SeatRosterMessage.TryRead(buffer, out var got));
        Assert.Equal(new string('x', SeatRosterMessage.CallsignBytes - 1), got.Seats[0].Callsign);
    }

    // A host names its own seat by what the roster carries, so its copy and a guest's agree. That
    // holds for a name past the width and for one whose last character straddles it.
    [Theory]
    [InlineData("Zachary")]
    [InlineData("Montgomery Fairweather")]
    [InlineData("Léonie Désirée-Hébert")]
    [InlineData("")]
    public void CarriedIsWhatTheRosterReadsBack(string name)
    {
        var buffer = new byte[SeatRosterMessage.SizeFor(1)];
        new SeatRosterMessage(1u, new List<NetSeatEntry> { new(0, 0, "plane0", true, name) }).Write(buffer);

        Assert.True(SeatRosterMessage.TryRead(buffer, out var got));
        Assert.Equal(got.Seats[0].Callsign, SeatRosterMessage.Carried(name));
        Assert.StartsWith(SeatRosterMessage.Carried(name), name, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyRosterIsStillAWholeMessage()
    {
        var sent = new SeatRosterMessage(9u, Array.Empty<NetSeatEntry>());

        var buffer = new byte[SeatRosterMessage.PrefixSize];
        int written = sent.Write(buffer);

        Assert.Equal(SeatRosterMessage.PrefixSize, written);
        Assert.True(SeatRosterMessage.TryRead(buffer, out var got));
        Assert.Equal(9u, got.Seed);
        Assert.Empty(got.Seats);
    }

    // The join's first payload. The seed is a full 64 bits and the clock a full double, so both
    // ride as pairs of 32-bit words. A truncation would put the two peers on different dice.
    [Fact]
    public void TheHandshakeRoundTripsTheWholeSeedTheClockAndTheSeat()
    {
        var sent = new HandshakeMessage(0xfedcba9876543210UL, 1234.56789, 3);

        Span<byte> buffer = stackalloc byte[HandshakeMessage.Size];
        int written = sent.Write(buffer);

        Assert.Equal(HandshakeMessage.Size, written);
        Assert.True(HandshakeMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.True(NetMessage.TryReadHeader(buffer, out var type, out int length));
        Assert.Equal(NetMessageType.Handshake, type);
        Assert.Equal(HandshakeMessage.Size, length);

        // A joiner flying two seats is named its first and the one after it, in the same 24 bytes.
        var pair = sent with { Extra = 1 };
        Assert.Equal(HandshakeMessage.Size, pair.Write(buffer));
        Assert.True(HandshakeMessage.TryRead(buffer, out var gotPair));
        Assert.Equal(pair, gotPair);
    }

    // A guest with no seat yet is a real state, not a malformed message. NoSeat has to survive
    // the trip, so the field reads as "not seated" rather than as seat 255.
    [Fact]
    public void TheHandshakeCarriesTheNoSeatMarkerIntact()
    {
        Span<byte> buffer = stackalloc byte[HandshakeMessage.Size];
        new HandshakeMessage(0UL, 0.0, NetMessage.NoSeat).Write(buffer);

        Assert.True(HandshakeMessage.TryRead(buffer, out var got));
        Assert.Equal(NetMessage.NoSeat, got.Seat);
        Assert.False(SeatRosterMessage.TryRead(buffer, out _));
    }

    // What a receiver does first: read the header, then hand the buffer to the deserialiser for
    // that type. Nothing else in the vocabulary has to be parsed to route a packet.
    [Fact]
    public void TheHeaderNamesTheTypeAndTheWholeLength()
    {
        Span<byte> buffer = stackalloc byte[HitMessage.Size];
        new HitMessage(1, 2, 3, 1f, -1, Vector3.Zero).Write(buffer);

        Assert.True(NetMessage.TryReadHeader(buffer, out var type, out int length));
        Assert.Equal(NetMessageType.Hit, type);
        Assert.Equal(HitMessage.Size, length);
    }

    [Fact]
    public void ADeserialiserRefusesAnotherTypesBuffer()
    {
        Span<byte> buffer = stackalloc byte[DamageMessage.Size];
        new DamageMessage(1, new DamagePools(4, DamagePools.Full, DamagePools.Word(0.5f), 0UL, 0UL)).Write(buffer);

        Assert.False(HitMessage.TryRead(buffer, out _));
        Assert.True(DamageMessage.TryRead(buffer, out _));
    }

    [Fact]
    public void ADeserialiserRefusesATruncatedBuffer()
    {
        var buffer = new byte[AircraftStateMessage.Size];
        new AircraftStateMessage(
            0, 1, Vector3.One, Quaternion.Identity, Vector3.Zero, 0.5f, 0f, 0f, 0f, false)
            .Write(buffer);

        Assert.False(AircraftStateMessage.TryRead(buffer.AsSpan(0, AircraftStateMessage.Size - 1), out _));
        Assert.False(NetMessage.TryReadHeader(buffer.AsSpan(0, 2), out _, out _));
    }

    // A declared seat count that disagrees with the bytes present is the variable-length
    // message's failure mode. It has to be refused, not read past.
    [Fact]
    public void ARosterWhoseCountDisagreesWithItsLengthIsRefused()
    {
        var seats = new List<NetSeatEntry> { new(0, 0, "plane0", false, "A"), new(1, 0, "plane0", false, "B") };
        var buffer = new byte[SeatRosterMessage.SizeFor(2)];
        new SeatRosterMessage(1u, seats).Write(buffer);
        buffer[NetMessage.HeaderBytes + 4] = 3;

        Assert.False(SeatRosterMessage.TryRead(buffer, out _));
    }

    [Fact]
    public void EveryTypeDeclaresTheReliabilityItsSenderNeeds()
    {
        Assert.Equal(NetReliability.UnreliableSequenced, NetMessage.ReliabilityOf(NetMessageType.AircraftState));
        Assert.Equal(NetReliability.Unreliable, NetMessage.ReliabilityOf(NetMessageType.Fire));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.Hit));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.Damage));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.Death));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.Spawn));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.Score));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.MatchState));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.SeatRoster));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.DirectorTransition));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.Handshake));
        Assert.Equal(NetReliability.Unreliable, NetMessage.ReliabilityOf(NetMessageType.AiState));
        Assert.Equal(NetReliability.Unreliable, NetMessage.ReliabilityOf(NetMessageType.AiFire));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.AiHit));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.OrdnanceFire));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.RoundDown));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.RoundHit));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.WorldEvent));
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.SessionAdvert));
        Assert.Equal(NetReliability.Unreliable, NetMessage.ReliabilityOf(NetMessageType.ClockPing));
        Assert.Throws<ArgumentOutOfRangeException>(() => NetMessage.ReliabilityOf((NetMessageType)0x7fff));
    }

    // The host's relay knows a message only by its type word. A type the switch lacks would
    // compile and first throw on a live relay.
    [Fact]
    public void EveryDeclaredTypeHasAReliabilityRow()
    {
        foreach (var type in Enum.GetValues<NetMessageType>())
        {
            var ex = Record.Exception(() => NetMessage.ReliabilityOf(type));
            Assert.True(ex == null, $"NetMessage.ReliabilityOf has no row for {type}");
        }
    }

    // Every AI shares one channel, so the state must reach the pose buffer with its own per-AI
    // sequence intact. The buffer is where a stale sample is dropped.
    [Fact]
    public void AiStateRoundTripsAndConvertsForThePoseBuffer()
    {
        var sent = new AiStateMessage(
            Ai: 513, Sequence: 65000, Position: new Vector3(-10.5f, 250f, 3000.25f),
            Attitude: new Quaternion(0f, 0.6f, 0f, 0.8f), Velocity: new Vector3(0f, -2f, 95.5f),
            Throttle: 0.4f, Aileron: 0.5f, Elevator: -0.25f, Rudder: 0f, Nitro: true, NitroLoop: true);

        Span<byte> buffer = stackalloc byte[64];
        int written = sent.Write(buffer);

        Assert.Equal(AiStateMessage.Size, written);
        Assert.True(AiStateMessage.TryRead(buffer[..written], out var got));
        Assert.Equal(sent.Ai, got.Ai);
        Assert.Equal(sent.Sequence, got.Sequence);
        Assert.Equal(sent.Position, got.Position);
        Assert.Equal(sent.Velocity, got.Velocity);
        Assert.Equal(sent.Attitude.Y, got.Attitude.Y, QuantisedPlaces);
        Assert.Equal(sent.Attitude.W, got.Attitude.W, QuantisedPlaces);
        Assert.Equal(sent.Throttle, got.Throttle, QuantisedPlaces);
        Assert.Equal(sent.Elevator, got.Elevator, QuantisedPlaces);
        Assert.True(got.Nitro);
        Assert.True(got.NitroLoop);
        var sample = got.AsAircraftState();
        Assert.Equal(NetMessage.NoSeat, sample.Seat);
        Assert.True(sample.NitroLoop);
        Assert.Equal(sent.Sequence, sample.Sequence);
        Assert.Equal(sent.Position, sample.Position);
    }

    // 0 stays "nobody judged it", which is also what a build that knows no landing writes.
    [Theory]
    [InlineData(null, null)]
    [InlineData(float.PositiveInfinity, float.PositiveInfinity)]
    [InlineData(0f, 4f)]
    [InlineData(201f, 200f)]
    [InlineData(1000f, 1000f)]
    [InlineData(5000f, 1016f)]
    public void AJudgedRoundsLandingCrossesInFourMetreSteps(float? sent, float? read)
    {
        Span<byte> buffer = stackalloc byte[FireMessage.Size];
        new FireMessage(1, 2, 3, Vector3.Zero, Vector3.Forward, NetMessage.NoSeat, sent).Write(buffer);
        Assert.True(FireMessage.TryRead(buffer, out var seat));
        Assert.Equal(read, seat.LandsAtM);
        new AiFireMessage(1, 2, Vector3.Zero, Vector3.Forward, sent).Write(buffer);
        Assert.True(AiFireMessage.TryRead(buffer, out var ai));
        Assert.Equal(read, ai.LandsAtM);
    }

    // A round that holds no target is sent without the block. A seat's and an AI's round share the
    // message, so the name has to keep the two apart.
    [Theory]
    [InlineData(false, 3, 255)]
    [InlineData(true, 513, 1)]
    public void AnOrdnanceLaunchCrossesWithItsNameAndItsTargetWhereItHoldsOne(bool ai, int shooter, int shot)
    {
        var target = new FireTarget(new Vector3(-6132.5f, 277.75f, -10667.5f), new Vector3(1.5f, 0f, -9.75f));
        var sent = new OrdnanceFireMessage(new RoundName(ai, (ushort)shooter, (byte)shot), 12,
            new Vector3(1f, 2f, 3f), Vector3.Forward, new Vector3(-80.5f, 4.25f, 60f), target);
        Span<byte> buffer = stackalloc byte[OrdnanceFireMessage.Size + FireTarget.Size];

        Assert.Equal(OrdnanceFireMessage.Size + FireTarget.Size, sent.Write(buffer));
        Assert.True(OrdnanceFireMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.Equal(OrdnanceFireMessage.Size, (sent with { Target = null }).Write(buffer));
        Assert.True(OrdnanceFireMessage.TryRead(buffer, out got));
        Assert.Equal(sent with { Target = null }, got);
    }

    // The two target-less and target-bearing widths are the only ones a launch is read at.
    [Theory]
    [InlineData(OrdnanceFireMessage.Size - 1)]
    [InlineData(OrdnanceFireMessage.Size + 1)]
    [InlineData(OrdnanceFireMessage.Size + FireTarget.Size - 1)]
    [InlineData(OrdnanceFireMessage.Size + FireTarget.Size + 1)]
    public void AnOrdnanceLaunchOfAnyOtherLengthIsRefused(int length)
    {
        var bytes = new byte[length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)NetMessageType.OrdnanceFire);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)length);
        Assert.False(OrdnanceFireMessage.TryRead(bytes, out _));
    }

    [Fact]
    public void ATorpedosDownWordAndHitClaimRoundTrip()
    {
        Span<byte> buffer = stackalloc byte[32];
        var down = new RoundDownMessage(new RoundName(true, 41, 7));
        Assert.Equal(RoundDownMessage.Size, down.Write(buffer));
        Assert.True(RoundDownMessage.TryRead(buffer[..RoundDownMessage.Size], out var gotDown));
        Assert.Equal(down, gotDown);
        Assert.False(RoundHitMessage.TryRead(buffer[..RoundDownMessage.Size], out _));

        var hit = new RoundHitMessage(new RoundName(false, 5, 255), 2, 30);
        Assert.Equal(RoundHitMessage.Size, hit.Write(buffer));
        Assert.True(RoundHitMessage.TryRead(buffer[..RoundHitMessage.Size], out var gotHit));
        Assert.Equal(hit, gotHit);
    }

    // The host refuses a claim by this byte, so it has to survive both claim messages.
    [Fact]
    public void AClaimCarriesItsTorpedosShot()
    {
        Span<byte> buffer = stackalloc byte[HitMessage.Size];
        new HitMessage(1, 2, 3, 1f, 4, Vector3.Up, NetMessage.NoSeat, 200).Write(buffer);
        Assert.True(HitMessage.TryRead(buffer, out var seat));
        Assert.Equal(200, seat.Shot);
        new AiHitMessage(1, 2, 3, 1f, 4, Vector3.Up, 200).Write(buffer);
        Assert.True(AiHitMessage.TryRead(buffer, out var ai));
        Assert.Equal(200, ai.Shot);
    }

    [Fact]
    public void AiFireAndAiHitRoundTrip()
    {
        Span<byte> buffer = stackalloc byte[64];
        var fire = new AiFireMessage(7, 12, new Vector3(1f, 2f, 3f), new Vector3(0f, 0f, -1f));
        Assert.Equal(AiFireMessage.Size, fire.Write(buffer));
        Assert.True(AiFireMessage.TryRead(buffer[..AiFireMessage.Size], out var gotFire));
        Assert.Equal(fire.Ai, gotFire.Ai);
        Assert.Equal(fire.Weapon, gotFire.Weapon);
        Assert.Equal(fire.Origin, gotFire.Origin);
        Assert.Equal(-1f, gotFire.Direction.Z, QuantisedPlaces);

        var hit = new AiHitMessage(300, 2, 44, 0.75f, -1, new Vector3(0.5f, -1.25f, 3f));
        Assert.Equal(AiHitMessage.Size, hit.Write(buffer));
        Assert.True(AiHitMessage.TryRead(buffer[..AiHitMessage.Size], out var gotHit));
        Assert.Equal(hit, gotHit);
        Assert.False(HitMessage.TryRead(buffer[..AiHitMessage.Size], out _));
    }

    // The original's per-zeppelin record order, position then speed, pitch and yaw, at 32 bytes.
    [Fact]
    public void ZeppelinStateRoundTripsInTheOriginalRecordOrder()
    {
        Span<byte> buffer = stackalloc byte[64];
        var sent = new ZeppelinStateMessage(3, 65001, new Vector3(-6246f, 93.5f, -7651f), 22.5f, -0.05f, 2.75f);
        Assert.Equal(ZeppelinStateMessage.Size, sent.Write(buffer));
        Assert.True(ZeppelinStateMessage.TryRead(buffer[..ZeppelinStateMessage.Size], out var got));
        Assert.Equal(sent, got);
        Assert.Equal(NetReliability.Unreliable, NetMessage.ReliabilityOf(NetMessageType.ZeppelinState));
        Assert.Equal(0x004B, (int)NetMessageType.ZeppelinState);
        Assert.False(NetMessage.IsOriginalId(NetMessageType.ZeppelinState));
        Assert.False(AiStateMessage.TryRead(buffer[..ZeppelinStateMessage.Size], out _));
    }

    // The zeppelin's order without its pitch, the name key in the pitch's place, at 32 bytes.
    [Fact]
    public void SurfaceVehicleStateRoundTripsWithItsNameKey()
    {
        Span<byte> buffer = stackalloc byte[64];
        var sent = new SurfaceVehicleStateMessage(2, 65530, unchecked((int)0x9E3779B9u),
            new Vector3(-4211.5f, 0.25f, 8120f), 17.8816f, -2.1f);
        Assert.Equal(SurfaceVehicleStateMessage.Size, sent.Write(buffer));
        Assert.True(SurfaceVehicleStateMessage.TryRead(buffer[..SurfaceVehicleStateMessage.Size], out var got));
        Assert.Equal(sent, got);
        Assert.Equal(NetReliability.Unreliable, NetMessage.ReliabilityOf(NetMessageType.SurfaceVehicleState));
        Assert.Equal(0x004D, (int)NetMessageType.SurfaceVehicleState);
        Assert.False(NetMessage.IsOriginalId(NetMessageType.SurfaceVehicleState));
        Assert.False(ZeppelinStateMessage.TryRead(buffer[..SurfaceVehicleStateMessage.Size], out _));
    }

    // Every kind round-trips at 12 bytes, reliable, and the row survives a value past a short.
    [Theory]
    [InlineData(NetPositionalStart.LandingRow, 1, 70000, false)]
    [InlineData(NetPositionalStart.LadderHolder, NetMessage.NoSeat, 0, false)]
    [InlineData(NetPositionalStart.AutoLandHeld, 3, -1, true)]
    public void PositionalStartRoundTripsEveryKind(NetPositionalStart kind, byte seat, int row, bool held)
    {
        Span<byte> buffer = stackalloc byte[32];
        var sent = new PositionalStartMessage(kind, seat, row, held);
        Assert.Equal(PositionalStartMessage.Size, sent.Write(buffer));
        Assert.True(PositionalStartMessage.TryRead(buffer[..PositionalStartMessage.Size], out var got));
        Assert.Equal(sent, got);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.PositionalStart));
        Assert.Equal(0x004E, (int)NetMessageType.PositionalStart);
        Assert.False(NetMessage.IsOriginalId(NetMessageType.PositionalStart));
        Assert.False(WorldEventMessage.TryRead(buffer[..PositionalStartMessage.Size], out _));
    }

    // A warp's pick rides the world event: the drawn index as the subject, the name key as the
    // argument.
    [Fact]
    public void VehicleWarpedRidesTheWorldEvent()
    {
        Span<byte> buffer = stackalloc byte[32];
        var sent = new WorldEventMessage((ushort)NetWorldEvent.VehicleWarped, 3, -1640531527, 0f);
        Assert.Equal(WorldEventMessage.Size, sent.Write(buffer));
        Assert.True(WorldEventMessage.TryRead(buffer[..WorldEventMessage.Size], out var got));
        Assert.Equal(sent, got);
        Assert.Equal(4, (int)NetWorldEvent.VehicleWarped);
    }

    // The key a hull's sample and a warp's pick carry: FNV-1a, blind to case, so the two ends'
    // spellings of one roster name agree.
    [Fact]
    public void NameKeyIsCaseBlindFnv1a()
    {
        Assert.Equal(unchecked((int)0xE40C292Cu), CSVM.Session.World.NetWorldLink.NameKey("a"));
        Assert.Equal(CSVM.Session.World.NetWorldLink.NameKey("patrolboat_1"), CSVM.Session.World.NetWorldLink.NameKey("PatrolBoat_1"));
        Assert.NotEqual(CSVM.Session.World.NetWorldLink.NameKey("patrolboat_1"), CSVM.Session.World.NetWorldLink.NameKey("patrolboat_2"));
    }

    // A host AI's voice raise rides the world event. An addressed line carries no team, and a
    // broadcast keeps its team apart from the trigger, the neutral team 0 included.
    [Fact]
    public void AiVoiceRaisePacksTriggerAndTeam()
    {
        Assert.Equal(7, (int)NetWorldEvent.AiVoice);
        Assert.Equal((14, (int?)null), CSVM.Session.World.NetWorldLink.UnpackVoice(CSVM.Session.World.NetWorldLink.PackVoice(14, null)));
        Assert.Equal((7, (int?)1), CSVM.Session.World.NetWorldLink.UnpackVoice(CSVM.Session.World.NetWorldLink.PackVoice(7, 1)));
        Assert.Equal((12, (int?)0), CSVM.Session.World.NetWorldLink.UnpackVoice(CSVM.Session.World.NetWorldLink.PackVoice(12, 0)));
        Assert.Equal((28, (int?)300), CSVM.Session.World.NetWorldLink.UnpackVoice(CSVM.Session.World.NetWorldLink.PackVoice(28, 300)));
    }

    // A host hull's animation rides its own world event beside the cannon's, whose code and layout stay as they were.
    // The argument carries the animation's index and its direction, and the event round-trips whole.
    [Fact]
    public void AHullAnimationRidesItsOwnWorldEvent()
    {
        Assert.Equal(14, (int)NetWorldEvent.ZeppelinCannon);
        Assert.Equal(16, (int)NetWorldEvent.ZeppelinAnimation);
        foreach (int animation in new[] { 0, 1, 5, 1000 })
        {
            foreach (bool backward in new[] { false, true })
                Assert.Equal((animation, backward), CSVM.Session.World.NetWorldLink.UnpackAnimation(CSVM.Session.World.NetWorldLink.PackAnimation(animation, backward)));
        }

        Span<byte> buffer = stackalloc byte[WorldEventMessage.Size];
        var sent = new WorldEventMessage((ushort)NetWorldEvent.ZeppelinAnimation, 2, CSVM.Session.World.NetWorldLink.PackAnimation(3, true), 0f);
        Assert.Equal(WorldEventMessage.Size, sent.Write(buffer));
        Assert.True(WorldEventMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.Equal((3, true), CSVM.Session.World.NetWorldLink.UnpackAnimation(got.Argument));
    }

    // A take-off run carries a lever and no carrier drop; a zeppelin drop carries a velocity.
    [Fact]
    public void AiSpawnRoundTripsBothLaunchShapes()
    {
        Span<byte> buffer = stackalloc byte[64];
        var run = new AiSpawnMessage(7, 12, 1, 3, new Vector3(-2520.5f, 31.25f, 4410f),
            new Vector3(0f, 0f, -1f), Vector3.Zero, false, 1f);
        Assert.Equal(AiSpawnMessage.Size, run.Write(buffer));
        Assert.True(AiSpawnMessage.TryRead(buffer[..AiSpawnMessage.Size], out var gotRun));
        Assert.Equal(run, gotRun);
        Assert.False(AiStateMessage.TryRead(buffer[..AiSpawnMessage.Size], out _));

        var drop = new AiSpawnMessage(0, 0, 0, 0, new Vector3(10f, 400f, -20f),
            new Vector3(1f, 0f, 0f), new Vector3(4.5f, -22.352f, 0f), true, null);
        Assert.Equal(AiSpawnMessage.Size, drop.Write(buffer));
        Assert.True(AiSpawnMessage.TryRead(buffer[..AiSpawnMessage.Size], out var gotDrop));
        Assert.Equal(drop, gotDrop);

        var bare = drop with { Velocity = null, CarrierDrop = false };
        bare.Write(buffer);
        Assert.True(AiSpawnMessage.TryRead(buffer[..AiSpawnMessage.Size], out var gotBare));
        Assert.Null(gotBare.Velocity);
        Assert.Null(gotBare.Throttle);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.AiSpawn));
        Assert.Equal(0x004C, (int)NetMessageType.AiSpawn);
        Assert.False(NetMessage.IsOriginalId(NetMessageType.AiSpawn));
    }

    [Fact]
    public void WorldEventRoundTripsANegativeArgument()
    {
        Span<byte> buffer = stackalloc byte[WorldEventMessage.Size];
        var sent = new WorldEventMessage((ushort)NetWorldEvent.DestructibleHealth, 1234, -559038737, 12.5f);
        Assert.Equal(WorldEventMessage.Size, sent.Write(buffer));
        Assert.True(WorldEventMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
    }

    // Which ids are the original's and which this remake minted. A capture of an original packet
    // and a remake packet must not be confused for one another.
    [Fact]
    public void TheMintedIdsStandAboveEveryIdTheOriginalUses()
    {
        Assert.True(NetMessage.IsOriginalId(NetMessageType.AircraftState));
        Assert.True(NetMessage.IsOriginalId(NetMessageType.Fire));
        Assert.True(NetMessage.IsOriginalId(NetMessageType.Death));
        Assert.True(NetMessage.IsOriginalId(NetMessageType.Score));
        Assert.True(NetMessage.IsOriginalId(NetMessageType.MatchState));
        Assert.True(NetMessage.IsOriginalId(NetMessageType.Hit));
        Assert.True(NetMessage.IsOriginalId(NetMessageType.SeatRoster));
        Assert.False(NetMessage.IsOriginalId(NetMessageType.Damage));
        Assert.False(NetMessage.IsOriginalId(NetMessageType.Spawn));
        Assert.False(NetMessage.IsOriginalId(NetMessageType.DirectorTransition));
        Assert.False(NetMessage.IsOriginalId(NetMessageType.Handshake));
        Assert.False(NetMessage.IsOriginalId(NetMessageType.AiState));
        Assert.False(NetMessage.IsOriginalId(NetMessageType.WorldEvent));
        Assert.False(NetMessage.IsOriginalId(NetMessageType.SessionAdvert));
        Assert.False(NetMessage.IsOriginalId(NetMessageType.ClockPing));
    }

    [Fact]
    public void SessionAdvertRoundTripsAndReadsItsChapterAndMission()
    {
        Span<byte> buffer = stackalloc byte[SessionAdvertMessage.Size];
        var sent = new SessionAdvertMessage(NetSessionKind.CampaignCoop, 23, 5, "Zachary");
        Assert.Equal(SessionAdvertMessage.Size, sent.Write(buffer));
        Assert.True(SessionAdvertMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.SessionAdvert));

        // The last mission of the campaign is the fourth of chapter five.
        Assert.Equal(5, got.Chapter);
        Assert.Equal(4, got.MissionInChapter);

        var dogfight = new SessionAdvertMessage(NetSessionKind.Dogfight, SessionAdvertMessage.NoMission, 2, "");
        Assert.False(dogfight.HasMission);
        Assert.Equal(0, dogfight.Chapter);
    }

    [Fact]
    public void ASessionAdvertOfAnUnknownKindReadsAsUnknownAndOthersAreNotOne()
    {
        Span<byte> buffer = stackalloc byte[SessionAdvertMessage.Size];
        new SessionAdvertMessage((NetSessionKind)9, 0, 1, "h").Write(buffer);
        Assert.True(SessionAdvertMessage.TryRead(buffer, out var got));
        Assert.Equal(NetSessionKind.Unknown, got.Kind);

        Span<byte> handshake = stackalloc byte[HandshakeMessage.Size];
        new HandshakeMessage(1, 2.0, 3).Write(handshake);
        Assert.False(SessionAdvertMessage.TryRead(handshake, out _));
    }

    // The games list's status and seat cap ride in the advert's own bytes. A status a later build
    // adds reads as unknown rather than as a seat this one could take.
    [Fact]
    public void ASessionAdvertCarriesItsStatusAndCapInTwentyEightBytes()
    {
        Assert.Equal(28, SessionAdvertMessage.Size);
        Span<byte> buffer = stackalloc byte[SessionAdvertMessage.Size];
        var sent = new SessionAdvertMessage(NetSessionKind.CampaignCoop, 7, 4, "Zachary", NetSessionStatus.Full, 4);
        Assert.Equal(SessionAdvertMessage.Size, sent.Write(buffer));
        Assert.True(SessionAdvertMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);

        buffer[7] = 0x77;
        Assert.True(SessionAdvertMessage.TryRead(buffer, out var later));
        Assert.Equal(NetSessionStatus.Unknown, later.Status);
        Assert.False(SessionAdvertMessage.TryRead(buffer[..(SessionAdvertMessage.Size - 1)], out _));
    }

    [Fact]
    public void ACloseNoticeRoundTripsItsReasonAndBothVersionsReliablyInSixteenBytes()
    {
        Span<byte> buffer = stackalloc byte[SessionClosedMessage.Size];
        Assert.Equal(16, SessionClosedMessage.Size);
        foreach (var reason in new[] { NetCloseReason.Closed, NetCloseReason.Full, NetCloseReason.VersionMismatch })
        {
            Assert.Equal(SessionClosedMessage.Size, new SessionClosedMessage(reason).Write(buffer));
            Assert.True(SessionClosedMessage.TryRead(buffer, out var got));
            Assert.Equal(reason, got.Reason);
            Assert.False(got.Host.Known);
            Assert.False(got.Guest.Known);
        }

        Assert.Equal(3, (int)NetCloseReason.VersionMismatch);
        var refusal = new SessionClosedMessage(NetCloseReason.VersionMismatch, new NetBuildVersion(0, 7), new NetBuildVersion(0, 6));
        refusal.Write(buffer);
        Assert.True(SessionClosedMessage.TryRead(buffer, out var named));
        Assert.Equal(refusal, named);

        // ABLE-TO-FAIL CONTROL: no writer sends one version word at the unknown value and the
        // other not. Such a notice is refused rather than read as unknown.
        buffer[8] = 0xFF;
        buffer[9] = 0xFF;
        Assert.False(SessionClosedMessage.TryRead(buffer, out _));
        new SessionClosedMessage(NetCloseReason.Closed).Write(buffer);

        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.SessionClosed));
        Assert.Equal(0x4F, (int)NetMessageType.SessionClosed);
        Assert.False(NetMessage.IsOriginalId(NetMessageType.SessionClosed));

        buffer[4] = 0x55;
        Assert.True(SessionClosedMessage.TryRead(buffer, out var odd));
        Assert.Equal(NetCloseReason.Unknown, odd.Reason);

        Span<byte> advert = stackalloc byte[SessionAdvertMessage.Size];
        new SessionAdvertMessage(NetSessionKind.Dogfight, 0, 1, "h").Write(advert);
        Assert.False(SessionClosedMessage.TryRead(advert, out _));
    }

    // A co-op host's word about its boards: every field a guest follows, and the shared result.
    [Fact]
    public void ACoopFlowRoundTripsTheBoardTheRoundAndTheResultInTwentyFourBytes()
    {
        Assert.Equal(24, CoopFlowMessage.Size);
        Span<byte> buffer = stackalloc byte[CoopFlowMessage.Size];
        var sent = new CoopFlowMessage(NetCoopScreen.Debrief, 23, 9, 2, 0b0110, 3, 22, true,
            0b1010_0000, 0x15, 1250, Locals: 2);
        Assert.Equal(CoopFlowMessage.Size, sent.Write(buffer));
        Assert.True(CoopFlowMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.True(got.IsReady(1) && got.IsReady(2));
        Assert.True(got.Offers(5) && got.Offers(7));

        // ABLE-TO-FAIL CONTROL: the slots and airframes left out read as left out.
        Assert.False(got.IsReady(0) || got.IsReady(3));
        Assert.False(got.Offers(6));

        Assert.Equal(0x50, (int)NetMessageType.CoopFlow);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.CoopFlow));
        Assert.False(NetMessage.IsOriginalId(NetMessageType.CoopFlow));

        // A screen a later build adds reads as unknown rather than as a board this one shows.
        buffer[4] = 0x70;
        Assert.True(CoopFlowMessage.TryRead(buffer, out var later));
        Assert.Equal(NetCoopScreen.Unknown, later.Screen);
        Assert.False(CoopFlowMessage.TryRead(buffer[..(CoopFlowMessage.Size - 1)], out _));
    }

    [Fact]
    public void ACoopPickRoundTripsItsRoundReadyAirframePlaneFitNameAndLeaveInSixtyBytes()
    {
        Assert.Equal(60, CoopPickMessage.Size);
        Span<byte> buffer = stackalloc byte[CoopPickMessage.Size];
        var fit = CoopFit.Of(new[] { 2, 4, -1, 0 }, new[] { 0, 3, 12, 0, 0, 0, 0, 1 });
        foreach (var sent in new[]
        {
            new CoopPickMessage(4, true, 7),
            new CoopPickMessage(255, false, 0, fit, "Lucy", Left: true),
            new CoopPickMessage(9, true, 5, fit, "Red Baron Jr"),
            new CoopPickMessage(3, true, 7, fit, "Lucy", Plane: CoopPickMessage.PlaneByte(2)),
        })
        {
            Assert.Equal(CoopPickMessage.Size, sent.Write(buffer));
            Assert.True(CoopPickMessage.TryRead(buffer, out var got));
            Assert.Equal(sent, got);
        }

        // The picked plane of the host's hangar: none, the stock Devastator, or an index.
        Assert.Equal(-2, new CoopPickMessage(1, true, 5).PlaneIndex);
        Assert.Equal(new[] { -1, 0, 2 }, new[] { -1, 0, 2 }.Select(p => new CoopPickMessage(1, true, 5, Plane: CoopPickMessage.PlaneByte(p)).PlaneIndex));
        Assert.Equal(CoopPickMessage.NoPlane, CoopPickMessage.PlaneByte(-2));

        Assert.Equal(0x51, (int)NetMessageType.CoopPick);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.CoopPick));

        // ABLE-TO-FAIL CONTROL: a flow's bytes are not a pick.
        Span<byte> flow = stackalloc byte[CoopFlowMessage.Size];
        default(CoopFlowMessage).Write(flow);
        Assert.False(CoopPickMessage.TryRead(flow, out _));
    }

    [Fact]
    public void APicksVoiceRidesTheFlagsByteBesideReadyAndLeftWithoutGrowingThePick()
    {
        Span<byte> buffer = stackalloc byte[CoopPickMessage.Size];
        var fit = CoopFit.Of(new[] { 1, 0, 0, 0 }, null);
        for (byte voice = CoopPickMessage.NoVoice; voice <= CoopPickMessage.MaxVoice; voice++)
        {
            var sent = new CoopPickMessage(6, true, 3, fit, "Laeresh", Left: true, Voice: voice);
            Assert.Equal(CoopPickMessage.Size, sent.Write(buffer));
            Assert.True(CoopPickMessage.TryRead(buffer, out var got));
            Assert.Equal(sent, got);
        }

        // The voice sits in bits 2 to 4, so the Ready and Left bits an older reader takes are intact.
        new CoopPickMessage(6, true, 3, Voice: 6).Write(buffer);
        Assert.Equal(1 | (6 << 2), buffer[NetMessage.HeaderBytes + 1]);

        // ABLE-TO-FAIL CONTROL: a voice past the three bits is written as none, never into Ready.
        new CoopPickMessage(6, false, 3, Voice: 9).Write(buffer);
        Assert.True(CoopPickMessage.TryRead(buffer, out var clipped));
        Assert.Equal(CoopPickMessage.NoVoice, clipped.Voice);
        Assert.False(clipped.Ready);
    }

    // A guest flying several seats sends a pick per seat, its place in bits 5 and 6 and "another
    // follows" in bit 7. A one-seat guest's pick leaves all three clear, so its bytes are as before.
    [Fact]
    public void APicksSeatAndItsFollowingMarkRideTheFlagsByteAndAOneSeatPickIsUnchanged()
    {
        Span<byte> buffer = stackalloc byte[CoopPickMessage.Size];
        var fit = CoopFit.Of(new[] { 1, 0, 0, 0 }, null);
        for (byte local = 0; local <= CoopPickMessage.MaxLocal; local++)
        {
            var sent = new CoopPickMessage(6, true, 3, fit, "", Voice: 5, Local: local, More: local < CoopPickMessage.MaxLocal);
            Assert.Equal(CoopPickMessage.Size, sent.Write(buffer));
            Assert.True(CoopPickMessage.TryRead(buffer, out var got));
            Assert.Equal(sent, got);
        }

        new CoopPickMessage(6, true, 3, Voice: 6, Local: 2, More: true).Write(buffer);
        Assert.Equal(1 | (6 << 2) | (2 << 5) | 0x80, buffer[NetMessage.HeaderBytes + 1]);

        // ABLE-TO-FAIL CONTROL: the one-seat pick writes the flags byte it always did.
        new CoopPickMessage(6, true, 3, Voice: 6).Write(buffer);
        Assert.Equal(1 | (6 << 2), buffer[NetMessage.HeaderBytes + 1]);
    }

    // The flow names how many seats after its player number the reading guest got. It rides the
    // byte that was reserved, and a one-seat guest's stays zero.
    [Fact]
    public void ACoopFlowCarriesTheGuestsFurtherSeatsInItsReservedByte()
    {
        Span<byte> buffer = stackalloc byte[CoopFlowMessage.Size];
        var sent = new CoopFlowMessage(NetCoopScreen.FlightCheck, 3, 2, 1, 0b0110, 4, 2, false, 0, 0, 0, Locals: 1, Extra: 2);
        sent.Write(buffer);
        Assert.Equal(2, buffer[15]);
        Assert.True(CoopFlowMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);

        // ABLE-TO-FAIL CONTROL: a one-seat guest's flow leaves the byte zero.
        (sent with { Extra = 0 }).Write(buffer);
        Assert.Equal(0, buffer[15]);
    }

    [Fact]
    public void DogfightOptionsRoundTripEveryFieldInSixteenBytes()
    {
        Assert.Equal(16, DogfightOptionsMessage.Size);
        Span<byte> buffer = stackalloc byte[DogfightOptionsMessage.Size];
        foreach (var sent in new[]
        {
            new DogfightOptionsMessage(0, 0, 1, DogfightVictory.Time, 10, 40, false, 3, true),
            new DogfightOptionsMessage(255, 6, 2, DogfightVictory.Score, 99, 999, true, 99, false),
            new DogfightOptionsMessage(9, 3, 1, DogfightVictory.Both, 15, 20, false, 3, true, true, 0, 16),
            new DogfightOptionsMessage(9, 3, 1, DogfightVictory.Time, 15, 20, false, 3, true, false, 3, 5),
        })
        {
            Assert.Equal(DogfightOptionsMessage.Size, sent.Write(buffer));
            Assert.True(DogfightOptionsMessage.TryRead(buffer, out var got));
            Assert.Equal(sent, got);
        }

        Assert.Equal(0x53, (int)NetMessageType.DogfightOptions);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.DogfightOptions));

        // ABLE-TO-FAIL CONTROL: a pick's bytes are not options.
        Span<byte> pick = stackalloc byte[CoopPickMessage.Size];
        new CoopPickMessage(1, true, 5).Write(pick);
        Assert.False(DogfightOptionsMessage.TryRead(pick, out _));
    }

    [Fact]
    public void ADogfightRosterRoundTripsItsRowsRoundAndOwnRow()
    {
        var buffer = new byte[DogfightRosterMessage.Size];
        var sent = new DogfightRosterMessage(7, 1, new[]
        {
            new DogfightLobbySeat("Host", 5, true, true, 2, true),
            new DogfightLobbySeat("Lucy", 1, false, false, 2),
            new DogfightLobbySeat("Red Baron Jr", 10, true, false, Plane: "Flying Dutchman"),
        });
        Assert.Equal(968, DogfightRosterMessage.Size);
        Assert.Equal(DogfightRosterMessage.Size, sent.Write(buffer));
        Assert.True(DogfightRosterMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.Equal(("Red Baron Jr", "Flying Dutchman", ""), (got.Rows[2].Name, got.Rows[2].Plane, got.Rows[1].Plane));
        Assert.Equal((2, true), (got.Rows[0].Team, got.Rows[0].Captain));
        Assert.Equal((2, false), (got.Rows[1].Team, got.Rows[1].Captain));
        Assert.Equal(0x54, (int)NetMessageType.DogfightRoster);

        // ABLE-TO-FAIL CONTROL: a different Ready mark is a different list.
        var other = new DogfightRosterMessage(7, 1, new[]
        {
            new DogfightLobbySeat("Host", 5, true, true, 2, true),
            new DogfightLobbySeat("Lucy", 1, true, false, 2),
            new DogfightLobbySeat("Red Baron Jr", 10, true, false, Plane: "Flying Dutchman"),
        });
        Assert.NotEqual(sent, other);
        Assert.False(DogfightRosterMessage.TryRead(buffer.AsSpan(0, DogfightRosterMessage.Size - 1), out _));

        // The reader's seat count rides the header's spare byte; an older host's 0 reads as one.
        Assert.Equal(1, got.YourSeats);
        new DogfightRosterMessage(7, 1, sent.Rows, yourSeats: 2).Write(buffer);
        Assert.True(DogfightRosterMessage.TryRead(buffer, out var two));
        Assert.Equal(2, two.YourSeats);
        Assert.NotEqual(sent, two);
        buffer[NetMessage.HeaderBytes + 3] = 0;
        Assert.True(DogfightRosterMessage.TryRead(buffer, out var older));
        Assert.Equal(1, older.YourSeats);
    }

    [Fact]
    public void ADogfightRosterCarriesBotRowsWithTheirTierAndRandomPlane()
    {
        var buffer = new byte[DogfightRosterMessage.Size];
        var sent = new DogfightRosterMessage(3, 1, new[]
        {
            new DogfightLobbySeat("Host", 5, false, true, 1, true),
            new DogfightLobbySeat("Lucy", 1, true, false),
            new DogfightLobbySeat("Winthrop", DogfightLobbySeat.RandomAirframe, true, false, 1, false, NetPilot.Bot, NetBotSkill.Ace),
            new DogfightLobbySeat("Cabbie", 7, true, false, 0, false, NetPilot.Bot, NetBotSkill.Novice),
        });
        sent.Write(buffer);
        Assert.True(DogfightRosterMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.Equal(new[] { false, false, true, true }, got.Rows.Select(r => r.IsBot));
        Assert.Equal((NetBotSkill.Ace, DogfightLobbySeat.RandomAirframe, (byte)1), (got.Rows[2].Skill, got.Rows[2].Airframe, got.Rows[2].Team));
        Assert.Equal(NetBotSkill.Novice, got.Rows[3].Skill);

        // ABLE-TO-FAIL CONTROL: a tier on a person's row, a tier past ace and a bot hosting are refused.
        int flagsAt = NetMessage.HeaderBytes + 4;
        int lucy = flagsAt + DogfightRosterMessage.RowSize;
        int bot = flagsAt + (2 * DogfightRosterMessage.RowSize);
        var tiered = (byte[])buffer.Clone();
        tiered[lucy] |= 0x10;
        Assert.False(DogfightRosterMessage.TryRead(tiered, out _));
        var past = (byte[])buffer.Clone();
        past[bot] |= 0x30;
        Assert.False(DogfightRosterMessage.TryRead(past, out _));
        var hosting = (byte[])buffer.Clone();
        hosting[bot] |= 0x02;
        Assert.False(DogfightRosterMessage.TryRead(hosting, out _));
    }

    [Fact]
    public void ALobbyChatLineRoundTripsItsNameAndAFullWidthLine()
    {
        var buffer = new byte[LobbyChatMessage.Size];
        string full = new('x', LobbyChatMessage.MaxChars);
        foreach (var sent in new[] { new LobbyChatMessage("Lucy", "hello there"), new LobbyChatMessage("Host", full) })
        {
            Assert.Equal(LobbyChatMessage.Size, sent.Write(buffer));
            Assert.True(LobbyChatMessage.TryRead(buffer, out var got));
            Assert.Equal(sent, got);
        }

        Assert.Equal(0x55, (int)NetMessageType.LobbyChat);

        // ABLE-TO-FAIL CONTROL: options' bytes are not a chat line.
        Span<byte> options = stackalloc byte[DogfightOptionsMessage.Size];
        default(DogfightOptionsMessage).Write(options);
        Assert.False(LobbyChatMessage.TryRead(options, out _));
    }

    // A lobby's first word on connect: the build version, reliable, in eight bytes.
    [Fact]
    public void ABuildVersionRoundTripsKnownOrUnknownReliablyInEightBytes()
    {
        Span<byte> buffer = stackalloc byte[BuildVersionMessage.Size];
        Assert.Equal(8, BuildVersionMessage.Size);
        foreach (var sent in new[] { new BuildVersionMessage(new NetBuildVersion(0, 7)), new BuildVersionMessage(NetBuildVersion.Unknown) })
        {
            Assert.Equal(BuildVersionMessage.Size, sent.Write(buffer));
            Assert.True(BuildVersionMessage.TryRead(buffer, out var got));
            Assert.Equal(sent, got);
        }

        Assert.Equal(0x56, (int)NetMessageType.BuildVersion);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.BuildVersion));
        Assert.False(NetMessage.IsOriginalId(NetMessageType.BuildVersion));

        // ABLE-TO-FAIL CONTROL: a half-unknown version is refused, and a close notice is not a
        // version.
        buffer[4] = 0xFF;
        buffer[5] = 0xFF;
        buffer[6] = 7;
        buffer[7] = 0;
        Assert.False(BuildVersionMessage.TryRead(buffer, out _));
        Span<byte> closed = stackalloc byte[SessionClosedMessage.Size];
        new SessionClosedMessage(NetCloseReason.Closed).Write(closed);
        Assert.False(BuildVersionMessage.TryRead(closed, out _));
    }

    // A guest's claim on a host-owned pool: the index, the name key guarding it, and the damage.
    [Fact]
    public void ADestructibleHitRoundTripsReliablyInSixteenBytes()
    {
        Span<byte> buffer = stackalloc byte[DestructibleHitMessage.Size];
        var sent = new DestructibleHitMessage(Pool: 65000, Key: -123456789, Damage: 1500.5f);
        Assert.Equal(16, sent.Write(buffer));
        Assert.True(DestructibleHitMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.Equal(0x57, (int)NetMessageType.DestructibleHit);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.DestructibleHit));

        // ABLE-TO-FAIL CONTROL: a world event of the same width is not a claim.
        Span<byte> world = stackalloc byte[WorldEventMessage.Size];
        new WorldEventMessage(3, 1, 2, 3f).Write(world);
        Assert.False(DestructibleHitMessage.TryRead(world, out _));
    }

    // One shared cutscene's skip: the skipper, the episode's ordinal and its definition's key.
    [Fact]
    public void ACutsceneSkipRoundTripsReliablyInTwelveBytes()
    {
        Span<byte> buffer = stackalloc byte[CutsceneSkipMessage.Size];
        var sent = new CutsceneSkipMessage(Seat: 3, Episode: 65000, Key: -123456789);
        Assert.Equal(12, sent.Write(buffer));
        Assert.True(CutsceneSkipMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.Equal(0x58, (int)NetMessageType.CutsceneSkip);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.CutsceneSkip));

        // ABLE-TO-FAIL CONTROL: a clock ping of the same width is not a skip.
        Span<byte> ping = stackalloc byte[ClockPingMessage.Size];
        new ClockPingMessage(1f, 2f).Write(ping);
        Assert.False(CutsceneSkipMessage.TryRead(ping, out _));
    }

    [Fact]
    public void ACoopSeatFitRoundTripsTheSeatAndItsFitInTwentyBytes()
    {
        Assert.Equal(20, CoopSeatFitMessage.Size);
        Span<byte> buffer = stackalloc byte[CoopSeatFitMessage.Size];
        var sent = new CoopSeatFitMessage(3, CoopFit.Of(new[] { 3, 3, 1, 4 }, new[] { 12, 0, 0, 0, 5, 0, 0, 0 }));
        Assert.Equal(CoopSeatFitMessage.Size, sent.Write(buffer));
        Assert.True(CoopSeatFitMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.Equal(0x52, (int)NetMessageType.CoopSeatFit);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.CoopSeatFit));

        // ABLE-TO-FAIL CONTROL: a pick's bytes are not a seat fit.
        Span<byte> pick = stackalloc byte[CoopPickMessage.Size];
        new CoopPickMessage(1, true, 5).Write(pick);
        Assert.False(CoopSeatFitMessage.TryRead(pick, out _));
    }

    [Fact]
    public void ACoopFilmRoundTripsItsOrdinalStateFilmAndChapterInEightBytes()
    {
        Assert.Equal(8, CoopFilmMessage.Size);
        Span<byte> buffer = stackalloc byte[CoopFilmMessage.Size];
        foreach (var sent in new[]
        {
            new CoopFilmMessage(1, true, NetCoopFilm.Chapter, 2),
            new CoopFilmMessage(255, false, NetCoopFilm.Closing, 0),
        })
        {
            Assert.Equal(CoopFilmMessage.Size, sent.Write(buffer));
            Assert.True(CoopFilmMessage.TryRead(buffer, out var got));
            Assert.Equal(sent, got);
        }

        Assert.Equal(0x5A, (int)NetMessageType.CoopFilm);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.CoopFilm));

        // ABLE-TO-FAIL CONTROL: a message of another type and width is not a film.
        Span<byte> wingman = stackalloc byte[CoopWingmanMessage.Size];
        new CoopWingmanMessage(7, default).Write(wingman);
        Assert.False(CoopFilmMessage.TryRead(wingman, out _));
        Assert.False(CoopFilmMessage.TryRead(wingman[..CoopFilmMessage.Size], out _));
    }

    [Fact]
    public void ADeathNoticeRoundTripsVictimKillerCauseAndAHullsTeamInTenBytes()
    {
        Assert.Equal(10, DeathNoticeMessage.Size);
        Span<byte> buffer = stackalloc byte[DeathNoticeMessage.Size];
        foreach (var sent in new[]
        {
            new DeathNoticeMessage(1, 0, NetDeathCause.Killer),
            new DeathNoticeMessage(3, NetMessage.NoSeat, NetDeathCause.Suicide),
            new DeathNoticeMessage(0, 2, NetDeathCause.TurretOwner),
            new DeathNoticeMessage(2, NetMessage.NoSeat, NetDeathCause.ZeppelinPart, Team: 3),
        })
        {
            Assert.Equal(DeathNoticeMessage.Size, sent.Write(buffer));
            Assert.True(DeathNoticeMessage.TryRead(buffer, out var got));
            Assert.Equal(sent, got);
        }

        Assert.Equal(0x5C, (int)NetMessageType.DeathNotice);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.DeathNotice));

        // ABLE-TO-FAIL CONTROL: the owner's own death report is not the host's notice.
        Span<byte> report = stackalloc byte[DeathMessage.Size];
        new DeathMessage(1, 0, NetDeathCause.Killer, 0u).Write(report);
        Assert.False(DeathNoticeMessage.TryRead(report, out _));
        Assert.False(DeathNoticeMessage.TryRead(report[..DeathNoticeMessage.Size], out _));
    }

    [Fact]
    public void AStartGateWordRoundTripsInEightBytes()
    {
        Assert.Equal(8, StartGateMessage.Size);
        Span<byte> buffer = stackalloc byte[StartGateMessage.Size];
        foreach (var word in new[] { NetStartWord.Loaded, NetStartWord.Start, NetStartWord.Hold })
        {
            var sent = new StartGateMessage(word, 201);
            Assert.Equal(StartGateMessage.Size, sent.Write(buffer));
            Assert.True(StartGateMessage.TryRead(buffer, out var got));
            Assert.Equal(sent, got);
            Assert.Equal(201, buffer[5]);
        }

        var count = new StartGateMessage(NetStartWord.Count, 201, 3, 4);
        count.Write(buffer);
        Assert.True(StartGateMessage.TryRead(buffer, out var counted));
        Assert.Equal(count, counted);
        Assert.Equal(3, buffer[6]);
        Assert.Equal(4, buffer[7]);

        var cancel = new StartGateMessage(NetStartWord.Cancel, 201);
        cancel.Write(buffer);
        Assert.Equal(5, buffer[4]);
        Assert.True(StartGateMessage.TryRead(buffer, out var cancelled));
        Assert.Equal(cancel, cancelled);

        // A loaded word carries the cancel mark in its last byte; an older build's zeros do not.
        StartGateMessage.LoadedWord(201).Write(buffer);
        Assert.Equal(1, buffer[7]);
        Assert.True(StartGateMessage.TryRead(buffer, out var marked));
        Assert.True(marked.AnswersCancel);
        Assert.False(new StartGateMessage(NetStartWord.Loaded, 201).AnswersCancel);
        Assert.False(new StartGateMessage(NetStartWord.Hold, 201, 1, 2).AnswersCancel);

        Assert.Equal(0x5B, (int)NetMessageType.StartGate);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.StartGate));

        // ABLE-TO-FAIL CONTROL: a film word of the same width is not a start word.
        Span<byte> film = stackalloc byte[CoopFilmMessage.Size];
        new CoopFilmMessage(1, true, NetCoopFilm.Chapter, 2).Write(film);
        Assert.False(StartGateMessage.TryRead(film, out _));
    }

    [Fact]
    public void ACoopWingmanRoundTripsTheAirframeAndItsFitInTwentyBytes()
    {
        Assert.Equal(20, CoopWingmanMessage.Size);
        Span<byte> buffer = stackalloc byte[CoopWingmanMessage.Size];
        var sent = new CoopWingmanMessage(7, CoopFit.Of(new[] { 2, 2, 2, 2 }, new[] { 0, 3, 0, 0, 0, 0, 0, 0 }));
        Assert.Equal(CoopWingmanMessage.Size, sent.Write(buffer));
        Assert.True(CoopWingmanMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.True(got.Binds);
        Assert.Equal(0x59, (int)NetMessageType.CoopWingman);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.CoopWingman));
        Assert.False(new CoopWingmanMessage(CoopWingmanMessage.NoAirframe, default).Binds);

        // ABLE-TO-FAIL CONTROL: a seat fit has the same length and is still not a wingman.
        Span<byte> seatFit = stackalloc byte[CoopSeatFitMessage.Size];
        new CoopSeatFitMessage(7, sent.Fit).Write(seatFit);
        Assert.False(CoopWingmanMessage.TryRead(seatFit, out _));
    }

    [Fact]
    public void ACoopPersistedObjectRoundTripsItsChapterSeqNodeAndStateInSixteenBytes()
    {
        Assert.Equal(16, CoopPersistMessage.Size);
        Assert.Equal(0x6B, (int)NetMessageType.CoopPersist);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.CoopPersist));
        Span<byte> buffer = stackalloc byte[CoopPersistMessage.Size];
        foreach (var sent in new[]
        {
            new CoopPersistMessage(6, true, 0, 3021, 0f),
            new CoopPersistMessage(2, false, -1, 70000, 12.5f, Opens: true),
            new CoopPersistMessage(0, false, -1, CoopPersistMessage.NoNode, 0f, Opens: true),
        })
        {
            Assert.Equal(CoopPersistMessage.Size, sent.Write(buffer));
            Assert.True(CoopPersistMessage.TryRead(buffer, out var got));
            Assert.Equal(sent, got);
        }

        // ABLE-TO-FAIL CONTROL: a film word is not a persisted object.
        Span<byte> film = stackalloc byte[CoopFilmMessage.Size];
        new CoopFilmMessage(1, true, NetCoopFilm.Chapter, 2).Write(film);
        Assert.False(CoopPersistMessage.TryRead(film, out _));
    }

    [Fact]
    public void ACoopHangarPlaneRoundTripsItsPlaceHolderFitBuildAndName()
    {
        Assert.Equal(96, CoopHangarMessage.Size);
        Assert.Equal(0x5F, (int)NetMessageType.CoopHangar);
        Assert.Equal(NetReliability.Reliable, NetMessage.ReliabilityOf(NetMessageType.CoopHangar));
        Span<byte> buffer = stackalloc byte[CoopHangarMessage.Size];
        var fit = CoopFit.Of(new[] { 3, 2, 0, 0 }, new[] { 4, 0, 0, 0, 0, 0, 0, 4 });
        var build = new NetPlaneBuild { Airframe = 7, PaintPattern = 9, Name = "Kestrel" };
        var sent = new CoopHangarMessage(2, 4, 1, 7, fit, build, "Kestrel");
        Assert.Equal(CoopHangarMessage.Size, sent.Write(buffer));
        Assert.True(CoopHangarMessage.TryRead(buffer, out var got));
        Assert.Equal(sent, got);
        Assert.True(got.Held);

        // A plane with no build and no holder still carries its name.
        new CoopHangarMessage(3, 4, CoopHangarMessage.NoHolder, 2, fit, null, "Osprey").Write(buffer);
        Assert.True(CoopHangarMessage.TryRead(buffer, out var bare));
        Assert.Equal((false, (NetPlaneBuild?)null, "Osprey"), (bare.Held, bare.Build, bare.Name));

        // ABLE-TO-FAIL CONTROL: a wingman word is not a hangar plane.
        Span<byte> wingman = stackalloc byte[CoopWingmanMessage.Size];
        new CoopWingmanMessage(7, fit).Write(wingman);
        Assert.False(CoopHangarMessage.TryRead(wingman, out _));
    }

    [Fact]
    public void ACoopFitKeepsEachStoredValueAndUnsetStaysUnset()
    {
        var fit = CoopFit.Of(new[] { 0, 4, -1 }, new[] { 0, 12, 1 });
        Assert.Equal(new[] { 0, 4, -1, -1 }, Enumerable.Range(0, CoopFit.GunSlots).Select(fit.AmmoAt));
        Assert.Equal(new[] { 0, 12, 1, 0, 0, 0, 0, 0 }, Enumerable.Range(0, CoopFit.Cells).Select(fit.OrdnanceAt));
        Assert.False(fit.IsStock);

        // ABLE-TO-FAIL CONTROL: nothing picked is the stock fit, and stored ammunition 0 is not unset.
        Assert.True(CoopFit.Of(Array.Empty<int>(), null).IsStock);
        Assert.False(CoopFit.Of(new[] { 0 }, null).IsStock);
    }

    // The original's ping width: the header and two stamps.
    [Fact]
    public void AClockPingRoundTripsBothStampsInTheOriginalsTwelveBytes()
    {
        Span<byte> buffer = stackalloc byte[32];
        var sent = new ClockPingMessage(1234.5f, 98765.25f);
        Assert.Equal(12, sent.Write(buffer));
        Assert.Equal(ClockPingMessage.Size, sent.Write(buffer));
        Assert.True(ClockPingMessage.TryRead(buffer[..ClockPingMessage.Size], out var got));
        Assert.Equal(sent, got);
        Assert.Equal(0x49, (int)NetMessageType.ClockPing);
        Assert.False(ClockPingMessage.TryRead(buffer[..8], out _));
    }
}
