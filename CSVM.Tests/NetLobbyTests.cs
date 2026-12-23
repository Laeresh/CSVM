using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Net;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The lobby between a carrier and the session that later binds it. A host hands out its advert
/// on connect and on change, and a guest keeps the adverts. Every other payload is held until a
/// session binds, then replayed in order behind the roster.
/// </summary>
public class NetLobbyTests
{
    private static readonly LoopbackConditions Clean = new(0.0, 0.0, 0.0);

    [Fact]
    public void AnAdvertReachesEveryPeerAndIsResentOnlyWhenItChanges()
    {
        var mesh = LoopbackTransport.Mesh(2, Clean, new Random(1));
        var host = new NetLobby(mesh[0]);
        var guest = new NetLobby(mesh[1]);
        var advert = new SessionAdvertMessage(NetSessionKind.CampaignCoop, 4, 2, "Zachary");

        host.Advertise(advert);
        host.Advertise(advert);
        guest.Step(0.016);
        Assert.Equal(advert, guest.Advert);

        // The second call changed nothing, so nothing more crossed; the guest holds no payload.
        Assert.Equal(0, guest.Held);

        host.Advertise(advert with { Players = 3 });
        guest.Step(0.016);
        Assert.Equal(3, guest.Advert!.Value.Players);
    }

    [Fact]
    public void APeerConnectingMidFlightIsHandedTheAdvertButNeverReachesTheBoundSession()
    {
        var host = new RecordingTransport(localPeer: 1);
        var lobby = new NetLobby(host);
        lobby.Advertise(new SessionAdvertMessage(NetSessionKind.Dogfight, SessionAdvertMessage.NoMission, 1, ""));
        host.Connect(3);
        var session = new RecordingListener();
        lobby.Bind(session);

        // Each connect is answered with the build version, then the advert.
        host.Connect(7);
        Assert.Equal(4, host.Sent.Count);
        Assert.Equal(7, host.Sent[2].Peer);
        Assert.True(BuildVersionMessage.TryRead(host.Sent[2].Bytes, out _));
        Assert.Equal(7, host.Sent[3].Peer);
        Assert.True(SessionAdvertMessage.TryRead(host.Sent[3].Bytes, out _));

        // The field was fixed when the session bound: the newcomer waits in the lobby.
        Assert.Equal(new[] { 3 }, session.Connected);
        Assert.Equal(new[] { 3 }, lobby.Peers);
        Assert.Equal(new[] { 3, 7 }, lobby.AllPeers);
        host.Deliver(7, Handshake(5));
        Assert.Empty(session.Payloads);

        // ABLE-TO-FAIL CONTROL: the peer present at the bind is the session's, payloads included.
        host.Deliver(3, Handshake(6));
        Assert.Single(session.Payloads);
    }

    [Fact]
    public void APeerNamingAVersionThatDoesNotPlayLeavesEveryPeerListAndIsHeardOnlyToSayWhy()
    {
        var host = new RecordingTransport(localPeer: 1);
        var lobby = new NetLobby(host, new NetBuildVersion(0, 7));
        host.Connect(3);
        host.Connect(7);
        var session = new RecordingListener();
        lobby.Bind(session);

        // Peer 3 differs only in the patch, which the version does not carry: it stays.
        host.Deliver(3, Bytes(new BuildVersionMessage(new NetBuildVersion(0, 7))));
        host.Deliver(7, Handshake(4));
        host.Deliver(7, Bytes(new BuildVersionMessage(new NetBuildVersion(0, 6))));

        Assert.Equal(new[] { 7 }, lobby.Clashing);
        Assert.Equal(new[] { 3 }, lobby.Peers);
        Assert.Equal(new[] { 3 }, lobby.AllPeers);
        Assert.Equal(new[] { 7 }, session.Disconnected);
        Assert.True(lobby.TryVersionOf(7, out var theirs));
        Assert.Equal(new NetBuildVersion(0, 6), theirs);

        // What the clashing peer sends later is dropped, but not its close notice.
        int before = session.Payloads.Count;
        host.Deliver(7, Handshake(5));
        host.Deliver(7, Bytes(new SessionAdvertMessage(NetSessionKind.Dogfight, 0, 1, "Oskar")));
        Assert.Equal(before, session.Payloads.Count);
        Assert.Null(lobby.Advert);
        host.Deliver(7, Bytes(new SessionClosedMessage(NetCloseReason.VersionMismatch, new NetBuildVersion(0, 6), new NetBuildVersion(0, 7))));
        Assert.Equal(NetCloseReason.VersionMismatch, lobby.Closed!.Value.Reason);

        // The farewell names both ends' versions.
        lobby.Farewell(7, NetCloseReason.VersionMismatch);
        Assert.True(SessionClosedMessage.TryRead(host.Sent[^1].Bytes, out var farewell));
        Assert.Equal(new SessionClosedMessage(NetCloseReason.VersionMismatch, new NetBuildVersion(0, 7), new NetBuildVersion(0, 6)), farewell);

        // ABLE-TO-FAIL CONTROL: the peer whose version plays is still the session's.
        host.Deliver(3, Handshake(6));
        Assert.Equal(before + 1, session.Payloads.Count);
        host.Drop(7);
        Assert.Empty(lobby.Clashing);
    }

    [Fact]
    public void ACalledOffStartDropsTheLinkOfAnOlderBuildWhoseLoadedWordArrivesAfter()
    {
        var host = new RecordingTransport(localPeer: 1);
        var lobby = new NetLobby(host);
        host.Connect(3);
        host.Connect(7);
        var session = new RecordingListener();
        lobby.Bind(session);
        lobby.CallOffStart();
        lobby.Unbind();

        // Peer 3 is an older build finishing into the called-off start; peer 7 took the word.
        host.Deliver(3, Bytes(new StartGateMessage(NetStartWord.Loaded, 9)));
        host.Deliver(7, Bytes(StartGateMessage.LoadedWord(9)));
        lobby.Step(0.016);
        Assert.DoesNotContain(3, host.Peers);
        Assert.Contains(7, host.Peers);
        Assert.Equal(0, lobby.Held);

        // ABLE-TO-FAIL CONTROL: the next bind ends the call-off, and a start word is held for it again.
        lobby.Bind(new RecordingListener());
        lobby.Unbind();
        host.Deliver(7, Bytes(new StartGateMessage(NetStartWord.Loaded, 9)));
        lobby.Step(0.016);
        Assert.Contains(7, host.Peers);
        Assert.Equal(1, lobby.Held);
    }

    [Fact]
    public void UnbindFreesTheCarrierForTheNextFlightAndDropsWhatWasHeld()
    {
        var host = new RecordingTransport(localPeer: 1);
        var lobby = new NetLobby(host);
        host.Connect(3);
        var first = new RecordingListener();
        lobby.Bind(first);

        // ABLE-TO-FAIL CONTROL: a second bind without an unbind is refused.
        Assert.Throws<InvalidOperationException>(() => lobby.Bind(new RecordingListener()));

        lobby.Unbind();
        Assert.False(lobby.Bound);
        host.Connect(7);
        host.Deliver(3, Handshake(1));
        Assert.Equal(1, lobby.Held);
        lobby.DropHeld();
        Assert.Equal(0, lobby.Held);
        host.Deliver(7, Handshake(2));
        lobby.Unbind();
        Assert.Equal(0, lobby.Held);

        var second = new RecordingListener();
        lobby.Bind(second);
        Assert.Equal(new[] { 3, 7 }, second.Connected);
        Assert.Empty(second.Payloads);
        Assert.Empty(first.Payloads);
    }

    [Fact]
    public void TheHostsNextOpenerOutlivesTheSessionsUnbindAndTheDoorsAfterIt()
    {
        var guest = new RecordingTransport(localPeer: 2);
        var lobby = new NetLobby(guest);
        guest.Connect(0);
        guest.Deliver(0, Bytes(new CoopFlowMessage(NetCoopScreen.InMission, 3, 1, 1, 0, 2, 0, false, 0, 0, 0)));
        var old = new RecordingListener();
        lobby.Bind(old);

        // The host's restart names a new round, and its opener lands before the guest's session is freed.
        guest.Deliver(0, Bytes(new CoopFlowMessage(NetCoopScreen.InMission, 3, 2, 1, 0, 2, 0, false, 0, 0, 0)));
        guest.Deliver(0, Bytes(new CoopWingmanMessage(7, default)));
        guest.Deliver(0, Handshake(9));
        Assert.True(lobby.FlightOver);
        Assert.Empty(old.Payloads);
        Assert.Equal(1, lobby.Held);
        Assert.Equal(new CoopWingmanMessage(7, default), lobby.Wingman);

        // The freed session releases the carrier, then the door reclaims it.
        lobby.Release(old);
        lobby.Unbind();
        Assert.Equal(1, lobby.Held);

        var next = new RecordingListener();
        lobby.Bind(next);
        Assert.Single(next.Payloads);
        Assert.False(lobby.FlightOver);

        // ABLE-TO-FAIL CONTROL: with no new round, an unbind still drops what was held.
        lobby.Unbind();
        guest.Deliver(0, Handshake(10));
        lobby.Unbind();
        Assert.Equal(0, lobby.Held);
    }

    // A host polls nothing while it builds. Its first poll then hands over the guest's pick, and a quick
    // guest's loaded word, ahead of the old flight's last samples.
    [Fact]
    public void ARestartedGuestsOldSamplesAreDroppedUntilTheHostSendsItTheStart()
    {
        var carrier = new RecordingTransport(localPeer: 1);
        var host = new NetLobby(carrier, mods: NetModSet.None);
        carrier.Connect(3);
        carrier.Connect(7);
        host.Bind(new RecordingListener());
        host.AwaitPicks();
        host.Unbind();
        var session = new RecordingListener();
        host.Bind(session);

        carrier.Deliver(3, Bytes(new CoopPickMessage(2, false, 7)));
        carrier.Deliver(3, Bytes(StartGateMessage.LoadedWord(0)));
        carrier.Deliver(3, Bytes(Sample(1, 400)));
        carrier.Deliver(3, Bytes(new FireMessage(1, 0, 90, default, default, 0)));
        Assert.Single(session.Payloads);
        Assert.True(StartGateMessage.TryRead(session.Payloads[0], out _));

        // A guest asks for the host's clock while its start is held, and that still arrives.
        carrier.Deliver(3, Bytes(new ClockPingMessage(1f)));
        Assert.Equal(2, session.Payloads.Count);

        // The host's hold names the round and lifts nothing. Its start does, for the peer it went to.
        host.Send(3, Bytes(new StartGateMessage(NetStartWord.Hold, 5)), NetReliability.Reliable);
        carrier.Deliver(3, Bytes(Sample(1, 401)));
        Assert.Equal(2, session.Payloads.Count);
        host.Send(3, Bytes(new StartGateMessage(NetStartWord.Start, 5)), NetReliability.Reliable);
        carrier.Deliver(3, Bytes(Sample(1, 0)));
        Assert.Equal(3, session.Payloads.Count);

        // Peer 7 never says it has loaded. The start the host sends it after its longest wait is enough.
        carrier.Deliver(7, Bytes(new CoopPickMessage(2, false, 7)));
        carrier.Deliver(7, Bytes(Sample(2, 90)));
        Assert.Equal(3, session.Payloads.Count);
        host.Send(7, Bytes(new StartGateMessage(NetStartWord.Start, 5)), NetReliability.Reliable);
        carrier.Deliver(7, Bytes(Sample(2, 0)));
        Assert.Equal(4, session.Payloads.Count);

        // A guest that leaves inside a restart comes back unmarked.
        host.AwaitPicks();
        carrier.Drop(3);
        carrier.Connect(3);
        host.Unbind();
        var later = new RecordingListener();
        host.Bind(later);
        carrier.Deliver(3, Bytes(Sample(1, 0)));
        Assert.Single(later.Payloads);
    }

    // Three machines over the host's star. Each one's last sample of the first flight lands after the new
    // sessions stand. One taken there would hold that aeroplane still for as long as the flight lasted.
    [Fact]
    public void AfterARestartNoMachineTakesASampleOfTheFlightBefore()
    {
        var mesh = LoopbackTransport.Mesh(3, Clean, new Random(11));
        mesh[1].Disconnect(2);
        var lobbies = mesh.Select(end => new NetLobby(end)).ToArray();
        var sessions = new NetSession[3];
        var poses = new RemotePoseBuffer[3, 3];

        void StepAll(double dt)
        {
            foreach (var lobby in lobbies)
            {
                lobby.Step(dt);
            }
        }

        void Listen(int end, NetSession session)
        {
            sessions[end] = session;
            for (int seat = 0; seat < 3; seat++)
            {
                poses[end, seat] = new RemotePoseBuffer();
            }

            session.On<AircraftStateMessage>((_, sample) => poses[end, sample.Seat].Receive(sample));
        }

        void OpenHost(byte round)
        {
            foreach (int peer in lobbies[0].AllPeers)
            {
                lobbies[0].Tell(peer, new CoopFlowMessage(NetCoopScreen.InMission, 3, round, (byte)peer, 0, 3, 0, false, 0, 0, 0));
            }

            var roster = NetSeats.Field(0, new[] { "player_bhawk" }, lobbies[0].AllPeers, "player_bhawk");
            Listen(0, NetSession.Host(lobbies[0], roster, seed: 5));
            sessions[0].RequireSeatOwner<AircraftStateMessage>(sample => sample.Seat);
            sessions[0].RelayToOthers<AircraftStateMessage>();
        }

        void SendAll(ushort sequence)
        {
            for (int end = 0; end < 3; end++)
            {
                sessions[end].Broadcast(Sample((byte)end, sequence), NetChannels.ForSeat(end));
            }
        }

        // What each machine's copy of each plane flown elsewhere took and dropped as stale.
        IEnumerable<(int Accepted, int Stale)> Taken() =>
            from end in Enumerable.Range(0, 3)
            from seat in Enumerable.Range(0, 3)
            where end != seat
            select (poses[end, seat].Tally.Accepted, poses[end, seat].Tally.Stale);

        OpenHost(1);
        StepAll(0.01);
        Listen(1, NetSession.Guest(lobbies[1]));
        Listen(2, NetSession.Guest(lobbies[2]));
        for (ushort sequence = 0; sequence < 20; sequence++)
        {
            SendAll(sequence);
            StepAll(0.01);
            StepAll(0.01);
        }

        Assert.All(Taken(), taken => Assert.Equal((20, 0), taken));

        // The first flight's last samples, still on the link when every new session has bound.
        var slow = new LoopbackConditions(0.1, 0.0, 0.0);
        mesh[0].SetConditions(1, slow);
        mesh[0].SetConditions(2, slow);
        mesh[1].SetConditions(0, slow);
        mesh[2].SetConditions(0, slow);
        SendAll(20);
        mesh[0].SetConditions(1, Clean);
        mesh[0].SetConditions(2, Clean);
        mesh[1].SetConditions(0, Clean);
        mesh[2].SetConditions(0, Clean);
        lobbies[0].AwaitPicks();
        sessions[0].Release();
        OpenHost(2);
        for (int end = 1; end < 3; end++)
        {
            lobbies[end].Step(0.01);
            Assert.True(lobbies[end].FlightOver);
            sessions[end].Release();
            lobbies[end].Tell(0, new CoopPickMessage(2, false, 7));
            Listen(end, NetSession.Guest(lobbies[end]));
            Assert.True(sessions[end].Joined);
            sessions[end].Send(0, StartGateMessage.LoadedWord(0));
        }

        StepAll(0.2);
        StepAll(0.2);
        Assert.All(Taken(), taken => Assert.Equal((0, 0), taken));

        // ABLE-TO-FAIL CONTROL: from the start word on, every machine takes every new sample.
        sessions[0].Broadcast(new StartGateMessage(NetStartWord.Start, 9));
        StepAll(0.01);
        for (ushort sequence = 0; sequence < 10; sequence++)
        {
            SendAll(sequence);
            StepAll(0.01);
            StepAll(0.01);
        }

        Assert.All(Taken(), taken => Assert.Equal((10, 0), taken));
    }

    // Only a host sends these words. A guest sending them must not end the host's flight, grow its
    // persist table or set its career text; the guest's own pick still lands.
    [Fact]
    public void AHostIgnoresAGuestSpeakingTheHostsWords()
    {
        var carrier = new RecordingTransport(localPeer: 1);
        var host = new NetLobby(carrier, mods: NetModSet.None);
        carrier.Connect(3);
        carrier.Deliver(3, Bytes(new CoopFlowMessage(NetCoopScreen.InMission, 3, 1, 1, 0, 2, 0, false, 0, 0, 0)));
        var session = new RecordingListener();
        host.Bind(session);
        carrier.Deliver(3, Bytes(new CoopFlowMessage(NetCoopScreen.InMission, 3, 2, 1, 0, 2, 0, false, 0, 0, 0)));
        for (int node = 0; node < 50; node++)
        {
            carrier.Deliver(3, Bytes(new CoopPersistMessage(6, false, 0, node, 0f)));
        }

        carrier.Deliver(3, Bytes(new CoopCareerMessage(1, "{}", CoopCareerKind.Draft)));
        carrier.Deliver(3, Bytes(new CoopCareerMessage(1, "{}", CoopCareerKind.Pick)));
        carrier.Deliver(3, Handshake(4));

        Assert.False(host.FlightOver);
        Assert.Null(host.Flow);
        Assert.Empty(host.Persisted);
        Assert.Null(host.CareerDraft);
        Assert.True(host.CareerPicks.ContainsKey(3));
        Assert.Single(session.Payloads);

        // ABLE-TO-FAIL CONTROL: a guest hears the same flows from its host and ends that flight.
        var link = new RecordingTransport(localPeer: 2);
        var guest = new NetLobby(link);
        link.Connect(0);
        link.Deliver(0, Bytes(new CoopFlowMessage(NetCoopScreen.InMission, 3, 1, 1, 0, 2, 0, false, 0, 0, 0)));
        guest.Bind(new RecordingListener());
        link.Deliver(0, Bytes(new CoopFlowMessage(NetCoopScreen.InMission, 3, 2, 1, 0, 2, 0, false, 0, 0, 0)));
        link.Deliver(0, Bytes(new CoopPersistMessage(6, false, 0, 7, 0f)));
        Assert.True(guest.FlightOver);
        Assert.Single(guest.Persisted);
    }

    [Fact]
    public void EachLaunchsPersistLogReplacesTheLastOneAndNeverMergesIntoIt()
    {
        var guest = new RecordingTransport(localPeer: 2);
        var lobby = new NetLobby(guest);
        guest.Connect(0);
        void Launch(params CoopPersistMessage[] log)
        {
            foreach (var word in CoopPersistMessage.Batch(log))
            {
                guest.Deliver(0, Bytes(word));
            }
        }

        // One profile's log: two objects, kept by chapter and node.
        var bridge = new CoopPersistMessage(6, true, 0, 3021, 0f);
        var tower = new CoopPersistMessage(6, false, 0, 3040, 4f);
        Launch(bridge, tower);
        Assert.Equal(new[] { bridge, tower }, lobby.Persisted.OrderBy(s => s.Node));

        // ABLE-TO-FAIL CONTROL: a word that does not open a launch merges into what is held.
        var yacht = new CoopPersistMessage(2, true, 1, 77, 0f);
        guest.Deliver(0, Bytes(yacht));
        Assert.Equal(3, lobby.Persisted.Count);

        // Another profile's launch replaces the whole set, and an empty log empties it.
        var other = new CoopPersistMessage(6, true, 0, 3051, 0f);
        Launch(other);
        Assert.Equal(new[] { other }, lobby.Persisted);
        Launch();
        Assert.Empty(lobby.Persisted);
    }

    [Fact]
    public void ChatPastTheCapDropsTheOldestLinesAndKeepsTheRestInOrder()
    {
        var host = new RecordingTransport(localPeer: 1);
        var lobby = new NetLobby(host);
        host.Connect(3);
        int sent = NetLobby.HeldPayloads + 6;
        for (int i = 0; i < sent; i++)
        {
            host.Deliver(3, Bytes(new LobbyChatMessage("Lucy", i.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }

        var lines = lobby.TakeChat();
        Assert.Equal(NetLobby.HeldPayloads, lines.Count);
        Assert.Equal("6", lines[0].Line.Text);
        Assert.Equal((sent - 1).ToString(System.Globalization.CultureInfo.InvariantCulture), lines[^1].Line.Text);

        // ABLE-TO-FAIL CONTROL: taking the lines empties the queue.
        Assert.Empty(lobby.TakeChat());
    }

    [Fact]
    public void CoopFlowsAndPicksAreKeptByTheLobbyAndNeverPassedOn()
    {
        var host = new RecordingTransport(localPeer: 1);
        var lobby = new NetLobby(host);
        host.Connect(3);
        var session = new RecordingListener();
        lobby.Bind(session);

        var flow = new CoopFlowMessage(NetCoopScreen.FlightCheck, 4, 2, 1, 0b10, 2, 3, false, 0b100000, 0, 0);
        host.Deliver(3, Bytes(flow));
        host.Deliver(3, Bytes(flow));
        host.Deliver(3, Bytes(new CoopPickMessage(2, true, 7)));

        Assert.Equal(flow, lobby.Flow);
        Assert.Equal(2, lobby.Flows);
        Assert.Equal(new CoopPickMessage(2, true, 7), lobby.Picks[3]);

        // A seat fit is kept by seat, and a later launch's word for the seat replaces it.
        var fit = CoopFit.Of(new[] { 1 }, new[] { 4 });
        host.Deliver(3, Bytes(new CoopSeatFitMessage(2, default)));
        host.Deliver(3, Bytes(new CoopSeatFitMessage(2, fit)));
        Assert.Equal(fit, lobby.SeatFits[2]);

        // A film word is kept as the latest, the end replacing the start it names.
        host.Deliver(3, Bytes(new CoopFilmMessage(1, true, NetCoopFilm.Chapter, 2)));
        host.Deliver(3, Bytes(new CoopFilmMessage(1, false, NetCoopFilm.Chapter, 2)));
        Assert.Equal(new CoopFilmMessage(1, false, NetCoopFilm.Chapter, 2), lobby.Film);

        Assert.Empty(session.Payloads);

        // A departing guest's pick goes with it, and its leaving reaches the session it flew in.
        host.Drop(3);
        Assert.False(lobby.Picks.ContainsKey(3));
        Assert.Equal(new[] { 3 }, session.Disconnected);

        // ABLE-TO-FAIL CONTROL: a peer that never belonged to the session leaves it untold.
        host.Connect(9);
        host.Drop(9);
        Assert.Equal(new[] { 3 }, session.Disconnected);
    }

    [Fact]
    public void EverythingButTheAdvertIsHeldUntilASessionBindsThenReplayedInOrder()
    {
        var mesh = LoopbackTransport.Mesh(2, Clean, new Random(3));
        var guest = new NetLobby(mesh[1]);
        Span<byte> buffer = stackalloc byte[HandshakeMessage.Size];
        Span<byte> advert = stackalloc byte[SessionAdvertMessage.Size];
        new HandshakeMessage(1, 0.0, 1).Write(buffer);
        mesh[0].Send(1, buffer, NetReliability.Reliable);
        new SessionAdvertMessage(NetSessionKind.CampaignCoop, 0, 2, "h").Write(advert);
        mesh[0].Send(1, advert, NetReliability.Reliable);
        new HandshakeMessage(2, 0.0, 1).Write(buffer);
        mesh[0].Send(1, buffer, NetReliability.Reliable);
        guest.Step(0.016);

        Assert.Equal(2, guest.Held);
        Assert.NotNull(guest.Advert);

        var session = new RecordingListener();
        guest.Bind(session);
        Assert.Equal(new[] { 0 }, session.Connected);
        Assert.Equal(2, session.Payloads.Count);
        Assert.True(HandshakeMessage.TryRead(session.Payloads[0], out var first));
        Assert.True(HandshakeMessage.TryRead(session.Payloads[1], out var second));
        Assert.Equal(1UL, first.Seed);
        Assert.Equal(2UL, second.Seed);
        Assert.Equal(0, guest.Held);
        Assert.Throws<InvalidOperationException>(() => guest.Bind(new RecordingListener()));
    }

    [Fact]
    public void TheHoldIsBoundedAndDropsTheOldest()
    {
        var mesh = LoopbackTransport.Mesh(2, Clean, new Random(5));
        var guest = new NetLobby(mesh[1]);
        Span<byte> buffer = stackalloc byte[HandshakeMessage.Size];
        for (int i = 0; i < NetLobby.HeldPayloads + 3; i++)
        {
            new HandshakeMessage((ulong)i, 0.0, 1).Write(buffer);
            mesh[0].Send(1, buffer, NetReliability.Reliable);
        }

        guest.Step(0.016);
        Assert.Equal(NetLobby.HeldPayloads, guest.Held);

        var session = new RecordingListener();
        guest.Bind(session);
        Assert.True(HandshakeMessage.TryRead(session.Payloads[0], out var oldest));
        Assert.Equal(3UL, oldest.Seed);
    }

    [Fact]
    public void AHostSessionOverTheLobbySeatsARemoteGuestTheGuestSessionHears()
    {
        var mesh = LoopbackTransport.Mesh(2, Clean, new Random(7));
        var hostLobby = new NetLobby(mesh[0]);
        var guestLobby = new NetLobby(mesh[1]);
        hostLobby.Advertise(new SessionAdvertMessage(NetSessionKind.CampaignCoop, 0, 2, "Zachary"));

        var roster = NetSeats.Field(hostLobby.LocalPeer, new[] { "player_bhawk" }, hostLobby.Peers, "player_bhawk");
        Assert.Equal(2, roster.Length);
        Assert.True(roster[0].FlownHere);
        Assert.False(roster[1].FlownHere);
        Assert.Equal(1, roster[1].PeerId);

        _ = NetSession.Host(hostLobby, roster, seed: 99);
        guestLobby.Step(0.016);
        var guest = NetSession.Guest(guestLobby);
        guestLobby.Step(0.016);

        Assert.True(guest.Joined);
        Assert.Equal(1, guest.LocalSeat);
        Assert.Equal(0, guest.DroppedUnknown);
    }

    private static AircraftStateMessage Sample(byte seat, ushort sequence) =>
        new(seat, sequence, default, Godot.Quaternion.Identity, default, 1f, 0f, 0f, 0f, false);

    private static byte[] Handshake(ulong seed)
    {
        var bytes = new byte[HandshakeMessage.Size];
        new HandshakeMessage(seed, 0.0, 1).Write(bytes);
        return bytes;
    }

    private static byte[] Bytes<T>(in T message)
        where T : struct, INetMessage<T>
    {
        var bytes = new byte[256];
        int length = message.Write(bytes);
        return bytes.AsSpan(0, length).ToArray();
    }

    // A carrier that records its sends and connects a peer on demand.
    private sealed class RecordingTransport : INetTransport
    {
        private readonly List<int> _peers = new();
        private INetTransportListener? _listener;

        public RecordingTransport(int localPeer) => LocalPeer = localPeer;

        public List<(int Peer, byte[] Bytes)> Sent { get; } = new();

        public int LocalPeer { get; }

        public IReadOnlyList<int> Peers => _peers;

        public void Bind(INetTransportListener listener) => _listener = listener;

        public void Connect(int peer)
        {
            _peers.Add(peer);
            _listener?.OnPeerConnected(peer);
        }

        public void Deliver(int peer, byte[] payload) => _listener?.OnPayload(peer, 0, payload);

        public void Drop(int peer)
        {
            _peers.Remove(peer);
            _listener?.OnPeerDisconnected(peer);
        }

        public void Send(int peer, ReadOnlySpan<byte> payload, NetReliability reliability, int channel = 0) =>
            Sent.Add((peer, payload.ToArray()));

        public void Disconnect(int peer) => _peers.Remove(peer);

        public void Step(double dt)
        {
        }
    }

    // A session stand-in that keeps what it was told.
    private sealed class RecordingListener : INetTransportListener
    {
        public List<int> Connected { get; } = new();

        public List<byte[]> Payloads { get; } = new();

        public List<int> Disconnected { get; } = new();

        public void OnPeerConnected(int peer) => Connected.Add(peer);

        public void OnPeerDisconnected(int peer) => Disconnected.Add(peer);

        public void OnPayload(int peer, int channel, ReadOnlySpan<byte> payload) => Payloads.Add(payload.ToArray());
    }
}
