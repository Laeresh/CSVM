using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Net;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The session end of the wire with no engine under it. It covers the join a host answers with,
/// the dispatch from a type word to a registered handler, and the counters a suite reads.
/// Everything here runs on the loopback carrier, whose own contract is asserted next door, so a
/// failure is this class's.
/// </summary>
[Trait("Tier", "Quick")]
public sealed class NetSessionTests
{
    private const ulong Seed = 0xfeedfacecafebeefUL;

    // The two seats' airframes, real node names, which the roster carries as text.
    private static readonly string[] Airframes = { "player_pfighter", "player_fbrand" };

    [Fact]
    public void A_guest_is_not_joined_until_it_steps_and_then_it_has_the_whole_field()
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(11));
        var host = NetSession.Host(mesh[0], Roster(), Seed, () => 42.5);
        var guest = NetSession.Guest(mesh[1]);

        Assert.True(host.Joined);
        Assert.False(guest.Joined);
        Assert.Empty(guest.Seats);
        Assert.Equal(NetMessage.NoSeat, guest.LocalSeat);

        guest.Step(0.016);

        Assert.True(guest.Joined);
        Assert.Equal(Seed, guest.Handshake.Seed);
        Assert.Equal(42.5, guest.Handshake.HostClock);
        Assert.Equal(1, guest.LocalSeat);
        Assert.Equal(new[] { 0, 1 }, guest.Seats.Select(s => s.SeatIndex));
        Assert.Equal(new[] { "host", "guest" }, guest.Seats.Select(s => s.Callsign));
        Assert.Equal(Airframes, guest.Seats.Select(s => s.PlaneNode));
        Assert.Equal(new[] { false, true }, guest.Seats.Select(s => s.FlownHere));
        Assert.Equal(new[] { 0, 1 }, guest.Seats.Select(s => s.PeerId));
    }

    // A host with a plane mod names its set before the handshake. A guest holding it under the same
    // hash joins and reads the mod's id as a seat's airframe. One missing it, or holding another
    // hash, never joins and names the mod. A stock host's join stays its two payloads.
    [Fact]
    public void A_guest_joins_a_mod_host_only_holding_its_mods()
    {
        string hash = new string('c', 64);
        var mods = new NetModSet(new[] { new NetMod("avenger_e1c", hash, 4) });
        var seats = Roster();
        seats[1] = seats[1] with { PlaneNode = "avenger_e1c" };

        var mesh = LoopbackTransport.Mesh(3, LoopbackConditions.Perfect, new Random(23));
        var host = NetSession.Host(mesh[0], seats.Append(new NetSeat { PeerId = 2, SeatIndex = 2, Callsign = "third", PlaneNode = Airframes[0] }).ToArray(), Seed, mods: mods);
        var holder = NetSession.Guest(mesh[1], new NetModSet(new[] { new NetMod("avenger_e1c", hash, 4), new NetMod("extra", hash, 0) }));
        var stale = NetSession.Guest(mesh[2], new NetModSet(new[] { new NetMod("avenger_e1c", new string('d', 64), 4) }));
        holder.Step(0.016);
        stale.Step(0.016);

        Assert.Equal(6, host.Sent);
        Assert.True(holder.Joined);
        Assert.Empty(holder.RefusedMods);
        Assert.Equal(new[] { Airframes[0], "avenger_e1c", Airframes[0] }, holder.Seats.Select(s => s.PlaneNode));
        Assert.False(stale.Joined);
        Assert.Equal(new[] { "avenger_e1c" }, stale.RefusedMods.Select(m => m.Id));

        // ABLE-TO-FAIL CONTROL: the same guest under a stock host joins, and the host sends no set.
        var stockMesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(24));
        var stockHost = NetSession.Host(stockMesh[0], Roster(), Seed);
        var plain = NetSession.Guest(stockMesh[1], new NetModSet(new[] { new NetMod("avenger_e1c", new string('d', 64), 4) }));
        plain.Step(0.016);
        Assert.True(plain.Joined);
        Assert.Equal(2, stockHost.Sent);
    }

    // The seat a guest flies is in the handshake, not the roster. The roster's entries carry no
    // peer id, so without it a guest could not tell which of them is its own.
    [Fact]
    public void The_handshake_names_the_seat_and_the_roster_is_read_against_it()
    {
        var mesh = LoopbackTransport.Mesh(3, LoopbackConditions.Perfect, new Random(12));
        var seats = Roster().Append(new NetSeat { PeerId = 2, SeatIndex = 2, Callsign = "third" }).ToArray();
        var host = NetSession.Host(mesh[0], seats, Seed);
        var second = NetSession.Guest(mesh[1]);
        var third = NetSession.Guest(mesh[2]);

        second.Step(0.016);
        third.Step(0.016);

        Assert.Equal(4, host.Sent);
        Assert.Equal(1, second.LocalSeat);
        Assert.Equal(2, third.LocalSeat);
        Assert.Equal(new[] { false, true, false }, second.Seats.Select(s => s.FlownHere));
        Assert.Equal(new[] { false, false, true }, third.Seats.Select(s => s.FlownHere));
    }

    // A co-op guest with two players at its machine. The handshake names its first seat and the run
    // after it, so both entries are its own. A one-seat guest's handshake stays as it was.
    [Fact]
    public void A_guest_flying_two_seats_holds_both_and_the_one_seat_guest_beside_it_one()
    {
        var mesh = LoopbackTransport.Mesh(3, LoopbackConditions.Perfect, new Random(19));
        var seats = NetSeats.CoopField(mesh[0].LocalPeer, new[] { Airframes[0] },
            new[] { (1, Airframes[1], "Lucy"), (1, Airframes[0], ""), (2, Airframes[1], "Ann") });
        var host = NetSession.Host(mesh[0], seats, Seed);
        var pair = NetSession.Guest(mesh[1]);
        var single = NetSession.Guest(mesh[2]);
        var payload = new byte[HandshakeMessage.Size];
        int length = new HandshakeMessage(Seed, 0.0, 3).Write(payload);

        pair.Step(0.016);
        single.Step(0.016);

        Assert.True(pair.Joined);
        Assert.Equal(1, pair.LocalSeat);
        Assert.Equal(2, pair.LocalSeatCount);
        Assert.Equal(new[] { false, true, true, false }, pair.Seats.Select(s => s.FlownHere));
        Assert.Equal(new[] { "P1", "Lucy", "P3", "Ann" }, pair.Seats.Select(s => s.Callsign));
        Assert.Equal(3, single.LocalSeat);
        Assert.Equal(1, single.LocalSeatCount);
        Assert.Equal(new[] { false, false, false, true }, single.Seats.Select(s => s.FlownHere));

        // ABLE-TO-FAIL CONTROL: a one-seat handshake leaves its spare byte zero, as before.
        Assert.Equal(HandshakeMessage.Size, length);
        Assert.Equal(0, payload[21]);
        Assert.True(HandshakeMessage.TryRead(payload, out var read));
        Assert.Equal(0, read.Extra);
        Assert.Equal(1, host.LocalSeatCount);
    }

    // A handshake whose run reaches past the seat tables is malformed, like a seat past them.
    [Fact]
    public void A_handshake_whose_seats_run_past_the_tables_is_malformed()
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(23));
        var guest = NetSession.Guest(mesh[1]);
        var payload = new byte[HandshakeMessage.Size];
        new HandshakeMessage(Seed, 0.0, 14, 2).Write(payload);

        guest.OnPayload(0, 0, payload);

        Assert.Equal(1, guest.Malformed);
        Assert.Equal(NetMessage.NoSeat, guest.LocalSeat);
    }

    [Fact]
    public void A_registered_handler_takes_its_own_type_and_nothing_else()
    {
        var (host, guest) = Joined(13);
        var scores = new List<(int Peer, ScoreMessage Message)>();
        guest.On<ScoreMessage>((peer, message) => scores.Add((peer, message)));
        int received = guest.Received;

        host.Broadcast(new ScoreMessage(1, -3, 4, 5));
        host.Send(1, new ScoreMessage(0, 9, 1, 0));
        guest.Step(0.016);

        Assert.Equal(2, scores.Count);
        Assert.Equal(new ScoreMessage(1, -3, 4, 5), scores[0].Message);
        Assert.Equal(new ScoreMessage(0, 9, 1, 0), scores[1].Message);
        Assert.Equal(0, scores[0].Peer);
        Assert.Equal(received + 2, guest.Received);
        Assert.Equal(0, guest.DroppedUnknown);
        Assert.Equal(0, guest.Malformed);
    }

    [Fact]
    public void A_type_no_handler_claims_is_counted_rather_than_dispatched()
    {
        var (host, guest) = Joined(14);
        int unknown = guest.DroppedUnknown;

        host.Send(1, new MatchStateMessage(30f, 300f, 5, NetMatchEnd.Running));
        guest.Step(0.016);

        Assert.Equal(unknown + 1, guest.DroppedUnknown);
        Assert.Equal(0, guest.Malformed);
    }

    // Every P1 read takes seat 0 as the host. A roster that seats a guest there is malformed, and
    // the guest keeps the field it had.
    [Fact]
    public void A_roster_whose_seat_0_is_not_the_host_is_malformed()
    {
        var (_, guest) = Joined(17);
        var before = guest.Seats.Select(s => s.Callsign).ToArray();
        var seats = new List<NetSeatEntry> { new(0, 0, "plane0", false, "guest"), new(1, 0, "plane1", true, "host") };
        var payload = new byte[SeatRosterMessage.SizeFor(seats.Count)];
        new SeatRosterMessage(1u, seats).Write(payload);

        guest.OnPayload(0, 0, payload);

        Assert.Equal(1, guest.Malformed);
        Assert.Equal(before, guest.Seats.Select(s => s.Callsign));

        // ABLE-TO-FAIL CONTROL: the same roster with the host at seat 0 is taken.
        seats = new List<NetSeatEntry> { new(0, 0, "plane1", true, "host"), new(1, 0, "plane0", false, "guest") };
        new SeatRosterMessage(1u, seats).Write(payload);
        guest.OnPayload(0, 0, payload);

        Assert.Equal(1, guest.Malformed);
        Assert.Equal(new[] { "host", "guest" }, guest.Seats.Select(s => s.Callsign));
    }

    // The two counters answer different questions. An unclaimed type is a handler nobody bound,
    // a malformed body is bad bytes on a bound type, and conflating them hides a bug.
    [Fact]
    public void A_bound_type_whose_body_will_not_read_is_malformed_not_unknown()
    {
        var (_, guest) = Joined(15);
        int reached = 0;
        guest.On<ScoreMessage>((_, _) => reached++);
        int unknown = guest.DroppedUnknown;

        // A whole, self-consistent header on a body two bytes short of the message it names.
        var payload = new byte[ScoreMessage.Size - 2];
        payload[0] = (byte)NetMessageType.Score;
        payload[1] = (byte)((int)NetMessageType.Score >> 8);
        payload[2] = (byte)payload.Length;
        guest.OnPayload(0, 0, payload);

        Assert.Equal(1, guest.Malformed);
        Assert.Equal(unknown, guest.DroppedUnknown);
        Assert.Equal(0, reached);
    }

    // A NaN clock throws out of the guest's slew, and a NaN position reaches the pose reset. So a
    // non-finite float is bad bytes on a bound type, and no handler sees it.
    [Fact]
    public void A_clock_ping_or_aircraft_state_carrying_a_nan_is_malformed_not_handled()
    {
        var (_, guest) = Joined(18);
        int reached = 0;
        guest.On<ClockPingMessage>((_, _) => reached++);
        guest.On<AircraftStateMessage>((_, _) => reached++);
        var ping = new byte[ClockPingMessage.Size];
        var state = new byte[AircraftStateMessage.Size];
        new ClockPingMessage(1f, float.NaN).Write(ping);
        State(new Vector3(0f, float.NaN, 0f)).Write(state);

        guest.OnPayload(0, 0, ping);
        guest.OnPayload(0, 0, state);

        Assert.Equal(2, guest.Malformed);
        Assert.Equal(0, reached);

        // ABLE-TO-FAIL CONTROL: the same two messages with finite floats reach their handlers.
        new ClockPingMessage(1f, 2f).Write(ping);
        State(Vector3.One).Write(state);
        guest.OnPayload(0, 0, ping);
        guest.OnPayload(0, 0, state);

        Assert.Equal(2, guest.Malformed);
        Assert.Equal(2, reached);

        static AircraftStateMessage State(Vector3 at) =>
            new(0, 1, at, Quaternion.Identity, Vector3.Zero, 0.5f, 0f, 0f, 0f, false);
    }

    // The handshake's clock opens the guest's slew, which throws on an infinite offset.
    [Fact]
    public void A_handshake_carrying_a_non_finite_clock_is_malformed()
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(24));
        var guest = NetSession.Guest(mesh[1]);
        var payload = new byte[HandshakeMessage.Size];
        new HandshakeMessage(Seed, double.PositiveInfinity, 1).Write(payload);

        guest.OnPayload(0, 0, payload);

        Assert.Equal(1, guest.Malformed);
        Assert.Equal(NetMessage.NoSeat, guest.LocalSeat);
    }

    [Fact]
    public void A_payload_whose_header_disagrees_with_its_length_is_dropped_unread()
    {
        var (_, guest) = Joined(16);
        int unknown = guest.DroppedUnknown;

        guest.OnPayload(0, 0, new byte[] { 0x27, 0x00, 0x40, 0x00 });
        guest.OnPayload(0, 0, new byte[] { 0x13 });

        Assert.Equal(unknown + 2, guest.DroppedUnknown);
        Assert.Equal(0, guest.Malformed);
    }

    // The join is this class's own business. A later feature cannot unhook it by registering over
    // its two types, which would leave a guest waiting for a seed that goes nowhere.
    [Fact]
    public void The_joins_own_types_cannot_be_registered_over()
    {
        var (host, guest) = Joined(17);

        Assert.Throws<ArgumentException>(() => guest.On<HandshakeMessage>((_, _) => { }));
        Assert.Throws<ArgumentException>(() => guest.On<SeatRosterMessage>((_, _) => { }));
        Assert.Throws<ArgumentException>(() => host.On<HandshakeMessage>((_, _) => { }));
    }

    // A message goes out under the class its own type declares, never under one the caller picked.
    [Fact]
    public void Every_send_carries_the_reliability_its_type_declares()
    {
        var wire = new Recorder();
        var host = NetSession.Host(wire, Roster(), Seed);

        host.Send(1, new AircraftStateMessage(
            0, 1, default, default, default, 0f, 0f, 0f, 0f, false));
        host.Broadcast(new ScoreMessage(0, 1, 0, 0));

        Assert.Equal(
            new[] { NetReliability.Reliable, NetReliability.Reliable, NetReliability.UnreliableSequenced, NetReliability.Reliable },
            wire.Classes);
        Assert.Equal(4, host.Sent);
        Assert.Equal(ScoreMessage.Size, wire.Lengths[^1]);
    }

    [Fact]
    public void A_seat_that_hangs_up_keeps_its_place_in_the_roster()
    {
        var (host, guest) = Joined(18);

        host.OnPeerDisconnected(1);

        Assert.Equal(2, host.Seats.Count);
        Assert.Equal(new[] { 0, 1 }, host.Seats.Select(s => s.SeatIndex));
        Assert.Equal(1, guest.LocalSeat);
    }

    // The star topology. Two guests that cannot hear each other at all. Anything one of them
    // learns about the other came through the host's relay and nowhere else.
    [Fact]
    public void A_guests_event_reaches_the_other_guest_carrying_its_own_seat()
    {
        var (host, first, second) = Star(19);
        host.RelayToOthers<FireMessage>();
        var reachedFirst = new List<FireMessage>();
        var reachedSecond = new List<FireMessage>();
        first.On<FireMessage>((_, fire) => reachedFirst.Add(fire));
        second.On<FireMessage>((_, fire) => reachedSecond.Add(fire));
        int sent = host.Sent;

        first.Broadcast(new FireMessage(1, 7, 3, Vector3.Up, Vector3.Forward, NetMessage.NoSeat),
            NetChannels.ForFire(1));
        host.Step(0.016);
        second.Step(0.016);
        first.Step(0.016);

        Assert.Single(reachedSecond);
        Assert.Equal(1, reachedSecond[0].Seat);
        Assert.Equal(7, reachedSecond[0].Weapon);
        Assert.Empty(reachedFirst);
        Assert.Equal(1, host.Relayed);
        Assert.Equal(sent, host.Sent);
    }

    // A forward is the bytes as they arrived, so the seat inside them is never rewritten to the
    // host's own. Without the relay the second guest hears nothing at all.
    [Fact]
    public void Nothing_reaches_the_other_guest_while_the_relay_is_unregistered()
    {
        var (host, first, second) = Star(20);
        int reached = 0;
        second.On<FireMessage>((_, _) => reached++);

        first.Broadcast(new FireMessage(1, 7, 3, Vector3.Up, Vector3.Forward, NetMessage.NoSeat),
            NetChannels.ForFire(1));
        host.Step(0.016);
        second.Step(0.016);

        Assert.Equal(0, reached);
        Assert.Equal(0, host.Relayed);
    }

    [Fact]
    public void A_seat_addressed_message_is_forwarded_to_that_seats_owner_alone()
    {
        var (host, first, second) = Star(21);
        host.RelayToSeatOwner<HitMessage>(hit => hit.VictimSeat);
        var reachedFirst = new List<HitMessage>();
        var reachedSecond = new List<HitMessage>();
        first.On<HitMessage>((_, hit) => reachedFirst.Add(hit));
        second.On<HitMessage>((_, hit) => reachedSecond.Add(hit));

        Assert.True(first.SendToSeat(2, new HitMessage(2, 1, 5, 1f, 0, Vector3.Zero)));
        host.Step(0.016);
        second.Step(0.016);
        first.Step(0.016);

        Assert.Single(reachedSecond);
        Assert.Equal(2, reachedSecond[0].VictimSeat);
        Assert.Equal(1, reachedSecond[0].ShooterSeat);
        Assert.Empty(reachedFirst);
        Assert.Equal(1, host.Relayed);
    }

    // The host is the seat's owner, so the relay has nowhere to send it: the host's own handler
    // is the whole delivery.
    [Fact]
    public void A_message_for_a_seat_the_host_flies_is_not_forwarded_anywhere()
    {
        var (host, first, second) = Star(22);
        host.RelayToSeatOwner<HitMessage>(hit => hit.VictimSeat);
        int reachedHost = 0;
        int reachedSecond = 0;
        host.On<HitMessage>((_, _) => reachedHost++);
        second.On<HitMessage>((_, _) => reachedSecond++);

        Assert.True(first.SendToSeat(0, new HitMessage(0, 1, 5, 1f, 0, Vector3.Zero)));
        host.Step(0.016);
        second.Step(0.016);

        Assert.Equal(1, reachedHost);
        Assert.Equal(0, reachedSecond);
        Assert.Equal(0, host.Relayed);
    }

    // A guest speaks for its own seats alone. Its death or pose report for another seat is
    // dropped before the relay and the handler, and logged once per peer and type.
    [Fact]
    public void A_report_for_a_seat_the_sender_does_not_fly_is_neither_relayed_nor_handled()
    {
        var (host, first, second) = Star(41);
        host.RequireSeatOwner<DeathMessage>(death => death.VictimSeat);
        host.RequireSeatOwner<AircraftStateMessage>(sample => sample.Seat);
        host.RelayToOthers<DeathMessage>();
        host.RelayToOthers<AircraftStateMessage>();
        var deaths = new List<DeathMessage>();
        var samples = new List<AircraftStateMessage>();
        int relayedDeaths = 0;
        host.On<DeathMessage>((_, death) => deaths.Add(death));
        host.On<AircraftStateMessage>((_, sample) => samples.Add(sample));
        second.On<DeathMessage>((_, _) => relayedDeaths++);
        second.On<AircraftStateMessage>((_, _) => { });
        var lines = new List<string>();

        using (CSVM.Utils.Log.PushConsoleSink(lines.Add))
        {
            for (int i = 0; i < 3; i++)
            {
                first.Send(first.HostPeer, new DeathMessage(0, 1, NetDeathCause.Killer, 0u), NetChannels.Events);
                first.Send(first.HostPeer, new DeathMessage(2, 1, NetDeathCause.Killer, 0u), NetChannels.Events);
            }

            first.Send(first.HostPeer, new AircraftStateMessage(
                2, ushort.MaxValue, Vector3.Up * 900f, Quaternion.Identity, default, 1f, 0f, 0f, 0f, false), NetChannels.ForSeat(2));
            host.Step(0.016);
            second.Step(0.016);
        }

        Assert.Empty(deaths);
        Assert.Empty(samples);
        Assert.Equal(0, relayedDeaths);
        Assert.Equal(0, host.Relayed);
        Assert.Equal(7, host.Forged);
        Assert.Equal(2, lines.Count(line => line.Contains("from peer 1", StringComparison.Ordinal)));

        // ABLE-TO-FAIL CONTROL: the same guest's report of its own seat's death is scored and relayed.
        first.Send(first.HostPeer, new DeathMessage(1, 0, NetDeathCause.Killer, 0u), NetChannels.Events);
        host.Step(0.016);
        second.Step(0.016);

        Assert.Single(deaths);
        Assert.Equal(1, deaths[0].VictimSeat);
        Assert.Equal(1, relayedDeaths);
        Assert.Equal(1, host.Relayed);
        Assert.Equal(7, host.Forged);
    }

    // A claimed body that will not read names no seat, so the seat check cannot vouch for it.
    [Fact]
    public void An_unreadable_claimed_body_is_malformed_and_not_relayed()
    {
        var (host, _, second) = Star(43);
        host.RequireSeatOwner<AircraftStateMessage>(sample => sample.Seat);
        host.RelayToOthers<AircraftStateMessage>();
        int relayed = 0;
        second.On<AircraftStateMessage>((_, _) => relayed++);
        var state = new byte[AircraftStateMessage.Size];
        new AircraftStateMessage(1, 1, new Vector3(0f, float.NaN, 0f), Quaternion.Identity, default, 1f, 0f, 0f, 0f, false).Write(state);

        host.OnPayload(1, NetChannels.ForSeat(1), state);
        second.Step(0.016);

        Assert.Equal(1, host.Malformed);
        Assert.Equal(0, host.Relayed);
        Assert.Equal(0, relayed);

        // ABLE-TO-FAIL CONTROL: the same seat's finite state is relayed.
        new AircraftStateMessage(1, 1, Vector3.One, Quaternion.Identity, default, 1f, 0f, 0f, 0f, false).Write(state);
        host.OnPayload(1, NetChannels.ForSeat(1), state);
        second.Step(0.016);

        Assert.Equal(1, host.Relayed);
        Assert.Equal(1, relayed);
    }

    // A forwarded payload keeps the channel it arrived on, and a carrier's send throws past the
    // layout's width. Out-of-range channels must die at the door, not inside the host's step.
    [Fact]
    public void A_payload_on_a_channel_past_the_layout_is_dropped_before_the_relay()
    {
        var wire = new StrictCarrier();
        var host = NetSession.Host(wire, Roster()
            .Append(new NetSeat { PeerId = 2, SeatIndex = 2, Callsign = "second", PlaneNode = Airframes[0] })
            .ToArray(), Seed);
        host.RelayToOthers<FireMessage>();
        int handled = 0;
        host.On<FireMessage>((_, _) => handled++);
        var payload = new byte[NetSession.SendBufferBytes];
        int length = new FireMessage(1, 7, 3, Vector3.Up, Vector3.Forward, NetMessage.NoSeat).Write(payload);
        int unknown = host.DroppedUnknown;

        host.OnPayload(1, 200, payload.AsSpan(0, length));
        host.OnPayload(1, -1, payload.AsSpan(0, length));

        Assert.Equal(unknown + 2, host.DroppedUnknown);
        Assert.Equal(0, host.Relayed);
        Assert.Equal(0, handled);

        // ABLE-TO-FAIL CONTROL: the same bytes on the seat's own fire channel are relayed and handled.
        host.OnPayload(1, NetChannels.ForFire(1), payload.AsSpan(0, length));

        Assert.Equal(1, host.Relayed);
        Assert.Equal(1, handled);
        Assert.Throws<ArgumentOutOfRangeException>(() => wire.Send(2, payload.AsSpan(0, length), NetReliability.Reliable, 200));
    }

    // The host's bots share its peer and are flown there with no pane. A guest's copy reads them as
    // the host's seats, flown elsewhere, with their skill. It still holds its own seat by the
    // handshake although bots sit after it.
    [Fact]
    public void A_guest_sees_the_hosts_bots_as_host_seats_it_does_not_fly()
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(29));
        var seats = Roster()
            .Append(NetSeats.Bot(0, 2, "Ace Bot", Airframes[1], NetBotSkill.Ace, team: 2))
            .Append(NetSeats.Bot(0, 3, "Novice Bot", Airframes[0], NetBotSkill.Novice))
            .ToArray();
        var host = NetSession.Host(mesh[0], seats, Seed);
        var guest = NetSession.Guest(mesh[1]);

        guest.Step(0.016);

        Assert.True(guest.Joined);
        Assert.Equal(1, guest.LocalSeat);
        Assert.Equal(1, guest.LocalSeatCount);
        Assert.Equal(new[] { NetPilot.Human, NetPilot.Human, NetPilot.Bot, NetPilot.Bot }, guest.Seats.Select(s => s.Pilot));
        Assert.Equal(new[] { NetBotSkill.Ace, NetBotSkill.Novice }, guest.Seats.Skip(2).Select(s => s.Skill));
        Assert.Equal(new[] { false, true, false, false }, guest.Seats.Select(s => s.FlownHere));
        Assert.Equal(new[] { false, true, false, false }, guest.Seats.Select(s => s.HasPane));
        Assert.Equal(new[] { 0, 1, 0, 0 }, guest.Seats.Select(s => s.PeerId));
        Assert.Equal(new[] { "host", "guest", "Ace Bot", "Novice Bot" }, guest.Seats.Select(s => s.Callsign));
        Assert.Equal(2, guest.Seats[2].TeamId);
        NetSeats.Validate(guest.Seats);

        // ABLE-TO-FAIL CONTROL: on the host the same bots are flown here, and still hold no pane.
        Assert.Equal(new[] { true, false, true, true }, host.Seats.Select(s => s.FlownHere));
        Assert.Equal(new[] { true, false, false, false }, host.Seats.Select(s => s.HasPane));
        Assert.Equal(1, host.LocalSeatCount);
        Assert.Equal(0, host.PeerOfSeat(2));
        Assert.False(host.SendToSeat(2, new HitMessage(2, 1, 5, 1f, 0, Vector3.Zero)));
        Assert.True(guest.SendToSeat(2, new HitMessage(2, 1, 5, 1f, 0, Vector3.Zero)));
    }

    // A bot's team does not put its host on that team's chat. A team line reaches the machines
    // that seat a person on the typist's team.
    [Fact]
    public void A_hosts_bot_does_not_admit_the_host_to_its_teams_lines()
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(31));
        var seats = new[]
        {
            new NetSeat { PeerId = 0, SeatIndex = 0, FlownHere = true, TeamId = 1, Callsign = "host" },
            new NetSeat { PeerId = 1, SeatIndex = 1, TeamId = 2, Callsign = "guest" },
            NetSeats.Bot(0, 2, "bot", Airframes[0], team: 2),
        };
        var host = NetSession.Host(mesh[0], seats, Seed);

        Assert.False(host.FliesOnTeam(0, 2));
        Assert.True(host.FliesOnTeam(1, 2));

        // ABLE-TO-FAIL CONTROL: the host's own person still admits it to its team.
        Assert.True(host.FliesOnTeam(0, 1));
    }

    // A bot is flown by its host alone. A roster that seats one at 0, or names a guest's machine
    // as its owner, is malformed and the guest keeps the field it had.
    [Fact]
    public void A_roster_with_a_bot_at_seat_0_or_off_the_host_is_malformed()
    {
        var (_, guest) = Joined(37);
        var before = guest.Seats.Select(s => s.Callsign).ToArray();
        var payload = new byte[SeatRosterMessage.SizeFor(2)];

        new SeatRosterMessage(1u, new List<NetSeatEntry>
        {
            new(0, 0, "plane0", true, "bot", Pilot: NetPilot.Bot),
            new(1, 0, "plane1", false, "guest"),
        }).Write(payload);
        guest.OnPayload(0, 0, payload);
        new SeatRosterMessage(1u, new List<NetSeatEntry>
        {
            new(0, 0, "plane0", true, "host"),
            new(1, 0, "plane1", false, "bot", Pilot: NetPilot.Bot),
        }).Write(payload);
        guest.OnPayload(0, 0, payload);

        Assert.Equal(2, guest.Malformed);
        Assert.Equal(before, guest.Seats.Select(s => s.Callsign));

        // ABLE-TO-FAIL CONTROL: the host's own bot after the guest is taken.
        var three = new byte[SeatRosterMessage.SizeFor(3)];
        new SeatRosterMessage(1u, new List<NetSeatEntry>
        {
            new(0, 0, "plane0", true, "host"),
            new(1, 0, "plane1", false, "guest"),
            new(2, 0, "plane1", true, "bot", Pilot: NetPilot.Bot, Skill: NetBotSkill.Ace),
        }).Write(three);
        guest.OnPayload(0, 0, three);

        Assert.Equal(2, guest.Malformed);
        Assert.Equal(new[] { "host", "guest", "bot" }, guest.Seats.Select(s => s.Callsign));
        Assert.True(guest.Seats[2] is { IsBot: true, FlownHere: false, Skill: NetBotSkill.Ace });
    }

    // A guest talks to the host and to nobody else. It has no relay to register, and a send to
    // its own seat leaves the machine as nothing at all.
    [Fact]
    public void A_guest_relays_nothing_and_never_addresses_itself()
    {
        var (_, first, _) = Star(23);

        Assert.Throws<InvalidOperationException>(() => first.RelayToOthers<FireMessage>());
        Assert.Throws<InvalidOperationException>(
            () => first.RelayToSeatOwner<HitMessage>(hit => hit.VictimSeat));
        Assert.False(first.SendToSeat(1, new HitMessage(1, 1, 5, 1f, 0, Vector3.Zero)));
        Assert.False(first.SendToSeat(9, new HitMessage(9, 1, 5, 1f, 0, Vector3.Zero)));
        Assert.Equal(first.HostPeer, first.PeerOfSeat(2));
    }

    private static NetSeat[] Roster() => new NetSeat[]
    {
        new() { PeerId = 0, SeatIndex = 0, FlownHere = true, Callsign = "host", PlaneNode = Airframes[0] },
        new() { PeerId = 1, SeatIndex = 1, Callsign = "guest", PlaneNode = Airframes[1] },
    };

    // Three sessions in a star: the two guests are unlinked before either binds, so neither ever
    // sees the other as a peer. Both are past their join when this returns.
    private static (NetSession Host, NetSession First, NetSession Second) Star(int seed)
    {
        var mesh = LoopbackTransport.Mesh(3, LoopbackConditions.Perfect, new Random(seed));
        mesh[1].Disconnect(2);
        var seats = Roster()
            .Append(new NetSeat { PeerId = 2, SeatIndex = 2, Callsign = "second", PlaneNode = Airframes[0] })
            .ToArray();
        var host = NetSession.Host(mesh[0], seats, Seed);
        var first = NetSession.Guest(mesh[1]);
        var second = NetSession.Guest(mesh[2]);
        first.Step(0.016);
        second.Step(0.016);
        return (host, first, second);
    }

    // A host and a guest past their join, the state every test above the join starts from.
    private static (NetSession Host, NetSession Guest) Joined(int seed)
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(seed));
        var host = NetSession.Host(mesh[0], Roster(), Seed);
        var guest = NetSession.Guest(mesh[1]);
        guest.Step(0.016);
        return (host, guest);
    }

    // A host's carrier with two guests that refuses a channel past the layout, as the socket
    // carriers do. It carries nothing.
    private sealed class StrictCarrier : INetTransport
    {
        public int LocalPeer => 0;

        public IReadOnlyList<int> Peers { get; } = new[] { 1, 2 };

        public void Bind(INetTransportListener listener)
        {
            foreach (int peer in Peers)
            {
                listener.OnPeerConnected(peer);
            }
        }

        public void Send(int peer, ReadOnlySpan<byte> payload, NetReliability reliability, int channel = 0)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(channel);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(channel, NetChannels.Count);
        }

        public void Disconnect(int peer)
        {
        }

        public void Step(double dt)
        {
        }
    }

    // A transport that keeps what it was handed instead of carrying it. A send's reliability
    // class and width can then be read back without a peer on the other end.
    private sealed class Recorder : INetTransport
    {
        public List<NetReliability> Classes { get; } = new();

        public List<int> Lengths { get; } = new();

        public int LocalPeer => 0;

        public IReadOnlyList<int> Peers { get; } = new[] { 1 };

        public void Bind(INetTransportListener listener)
        {
            foreach (int peer in Peers)
            {
                listener.OnPeerConnected(peer);
            }
        }

        public void Send(int peer, ReadOnlySpan<byte> payload, NetReliability reliability, int channel = 0)
        {
            Classes.Add(reliability);
            Lengths.Add(payload.Length);
        }

        public void Disconnect(int peer)
        {
        }

        public void Step(double dt)
        {
        }
    }
}
