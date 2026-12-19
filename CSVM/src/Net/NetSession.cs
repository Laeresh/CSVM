using System;
using System.Collections.Generic;
using CSVM.Utils;

namespace CSVM.Net;

/// <summary>
/// The one object a session owns to talk to its peers. It holds the transport, routes an arrival
/// to the handler registered on its type, and sends under the class the type itself declares.
/// The only meaning it knows is the join: a host answers a peer with the handshake and the
/// roster, and a guest applies them. Everything else is a handler the session registers, so no
/// rule about aircraft, scores or missions lives here.
/// ⚠ Nothing arrives until <see cref="Step"/> runs. A session steps this before its own
/// simulation step, so a payload is applied on the step that follows its arrival.
/// </summary>
public sealed class NetSession : INetTransportListener
{
    /// <summary>The send scratch's width, set by the widest messages, a full roster and a racer
    /// line of <see cref="RaceStandingMessage.MaxZones"/> splits. One buffer per session rather
    /// than one per send, since a send completes inside the call.</summary>
    public const int SendBufferBytes = 2048;

    /// <summary>What a peer lookup returns when nothing on the transport answers to it.</summary>
    public const int NoPeer = -1;

    private readonly INetTransport _transport;
    private readonly Dictionary<NetMessageType, Handler> _handlers = new();
    private readonly Dictionary<NetMessageType, Relay> _relays = new();
    private readonly Dictionary<NetMessageType, Claim> _claims = new();
    // Each peer and type a forgery was logged for, so a flood costs one line rather than one a packet.
    private readonly HashSet<(int Peer, NetMessageType Type)> _forgeriesLogged = new();
    private readonly List<NetSeat> _seats = new();
    private readonly List<NetSeatEntry> _received = new();
    private readonly List<(int Peer, StartGateMessage Word)> _earlyStartWords = new();
    private readonly NetModSet _mods;
    private readonly Func<double> _clock;
    private readonly byte[] _scratch = new byte[SendBufferBytes];
    private readonly ulong _seed;

    private NetHandshake? _handshake;
    private bool _rosterArrived;
    private int _hostPeer = NoPeer;
    private int _extraSeats;

    private NetSession(INetTransport transport, bool isHost, ulong seed, Func<double>? clock,
        IReadOnlyList<NetSeat>? roster, NetModSet? mods)
    {
        ArgumentNullException.ThrowIfNull(transport);
        _transport = transport;
        IsHost = isHost;
        _seed = seed;
        _clock = clock ?? (() => 0.0);
        _mods = mods ?? NetModSet.None;
        if (roster != null)
        {
            _seats.AddRange(roster);
            LocalSeat = SeatOf(transport.LocalPeer);
        }

        if (!isHost)
        {
            Route<ModSetMessage>(TakeModSet);
            Route<HandshakeMessage>(TakeHandshake);
            Route<SeatRosterMessage>(TakeRoster);
            Route<StartGateMessage>((peer, word) => _earlyStartWords.Add((peer, word)));
        }

        // Last, and only once every field stands. Bind announces the peers the transport already
        // has, and a host answers each of them from inside that call.
        _transport.Bind(this);
    }

    /// <summary>One payload as it arrived, routed to the deserialiser its type word names. A
    /// delegate rather than a generic handler list because a span cannot be a type argument.
    /// </summary>
    private delegate void Handler(int peer, ReadOnlySpan<byte> payload);

    /// <summary>One arrival offered to the star's relay before its own handler sees it. The
    /// channel rides along because a forward keeps the one it arrived on.</summary>
    private delegate void Relay(int from, int channel, ReadOnlySpan<byte> payload);

    // The seat one arrival speaks for, false when its body will not read. An unreadable body is
    // left to the handler, which counts it malformed.
    private delegate bool Claim(ReadOnlySpan<byte> payload, out int seat);

    /// <summary>Raised when a peer drops off the transport. Its seats stay on the roster; what
    /// leaving means for the aeroplanes it flew is the session's rule.</summary>
    public event Action<int>? PeerLeft;

    /// <summary>Whether this peer owns the match: the seed, the roster and every host-authoritative
    /// rule. A guest holds the mirror of what it is told.</summary>
    public bool IsHost { get; }

    /// <summary>The first seat this machine flies, or <see cref="NetMessage.NoSeat"/> before a guest
    /// has been given one. A host reads it off its own roster at construction.</summary>
    public int LocalSeat { get; private set; } = NetMessage.NoSeat;

    /// <summary>How many of this machine's players hold a seat, counted from <see cref="LocalSeat"/>
    /// on a guest: one per pane. A host's bots are flown here but hold no pane, so they are not
    /// counted. 0 before a guest has been given a seat.</summary>
    public int LocalSeatCount
    {
        get
        {
            int count = 0;
            foreach (var seat in _seats)
            {
                count += seat.HasPane ? 1 : 0;
            }

            return count;
        }
    }

    /// <summary>The whole match's roster in seat order: the host's own, or the guest's copy of it.
    /// Empty on a guest until the join lands.</summary>
    public IReadOnlyList<NetSeat> Seats => _seats;

    /// <summary>The seed and host clock a guest was joined with, or what a host would send now.
    /// </summary>
    public NetHandshake Handshake => _handshake ?? new NetHandshake(_seed, _clock());

    /// <summary>Whether this session has everything it needs to build. A host always does. A guest
    /// does once the handshake and the roster have arrived and the roster holds the guest's seat.
    /// </summary>
    public bool Joined => IsHost || (RefusedMods.Count == 0 && _handshake != null && _rosterArrived && HoldsLocalSeat());

    /// <summary>The host's plane mods this guest lacks or holds under another hash, in the host's
    /// order. A guest with any never joins. Empty on a host and before the host's set arrives.</summary>
    public IReadOnlyList<NetMod> RefusedMods { get; private set; } = Array.Empty<NetMod>();

    /// <summary>The host's start words a guest's lobby held and handed over as this session bound, ahead of
    /// any <see cref="On{T}"/> for them.</summary>
    public IReadOnlyList<(int Peer, StartGateMessage Word)> EarlyStartWords => _earlyStartWords;

    /// <summary>Every peer this session can send to, this end excluded.</summary>
    public IReadOnlyList<int> Peers => _transport.Peers;

    /// <summary>This end's own peer id on the transport.</summary>
    public int LocalPeer => _transport.LocalPeer;

    /// <summary>Payloads handed to the transport since construction.</summary>
    public int Sent { get; private set; }

    /// <summary>Payloads the transport delivered here, malformed and unrouted ones included.
    /// </summary>
    public int Received { get; private set; }

    /// <summary>Arrivals this host forwarded to another peer on the star. Counted apart from
    /// <see cref="Sent"/>, which stays what this machine said itself.</summary>
    public int Relayed { get; private set; }

    /// <summary>The peer the host is reached through: a guest's link to it, or a host's own id.
    /// <see cref="NoPeer"/> before a guest's join lands.</summary>
    public int HostPeer => IsHost ? _transport.LocalPeer : _hostPeer;

    /// <summary>Payloads discarded because no handler claimed the type word, because the header did
    /// not describe the buffer, or because the channel is past <see cref="NetChannels.Count"/>. The
    /// counter a suite reads to prove a handler is bound.</summary>
    public int DroppedUnknown { get; private set; }

    /// <summary>Payloads a host dropped because the peer that sent them does not fly the seat they
    /// speak for (<see cref="RequireSeatOwner"/>). Neither relayed nor handled.</summary>
    public int Forged { get; private set; }

    /// <summary>Payloads whose type was routed but whose body would not deserialise. Separate from
    /// <see cref="DroppedUnknown"/>: an unclaimed type is a missing handler, this is bad bytes.
    /// </summary>
    public int Malformed { get; private set; }

    /// <summary>The desync counters over everything this end sent and every arrival it admitted,
    /// fed before any handler or relay sees one.</summary>
    public NetInstruments Instruments { get; } = new();

    /// <summary>Opens the match's own end: <paramref name="roster"/> is the whole field as this
    /// machine has it, <paramref name="seed"/> the master every peer draws from, and
    /// <paramref name="clock"/> what the handshake stamps. Every peer already on the transport is
    /// answered at once. <paramref name="mods"/> are this host's plane mods, named to each joiner.</summary>
    public static NetSession Host(INetTransport transport, IReadOnlyList<NetSeat> roster,
        ulong seed, Func<double>? clock = null, NetModSet? mods = null)
    {
        ArgumentNullException.ThrowIfNull(roster);
        return new NetSession(transport, isHost: true, seed, clock, roster, mods);
    }

    /// <summary>Opens a joining end, which knows nothing until the host answers.
    /// <paramref name="mods"/> are this machine's plane mods. They must hold every mod the host
    /// names (<see cref="RefusedMods"/>).</summary>
    public static NetSession Guest(INetTransport transport, NetModSet? mods = null)
        => new(transport, isHost: false, seed: 0, clock: null, roster: null, mods);

    /// <summary>Hands a lobby's carrier back when this session still holds it, so the next flight
    /// can bind it. A bare carrier binds once for its life and is left as it is.</summary>
    public void Release() => (_transport as NetLobby)?.Release(this);

    /// <summary>Routes <typeparamref name="T"/> to <paramref name="handler"/>, replacing any
    /// handler already on that type. The join's two types are this class's own and are refused, so
    /// a later feature cannot unhook the join by registering over it.</summary>
    /// <typeparam name="T">The message this handler takes.</typeparam>
    public void On<T>(Action<int, T> handler)
        where T : struct, INetMessage<T>
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (T.Type is NetMessageType.Handshake or NetMessageType.SeatRoster)
        {
            throw new ArgumentException($"{T.Type} is the join, which NetSession owns", nameof(handler));
        }

        Route(handler);
    }

    /// <summary>Sends one message to <paramref name="peer"/> under the class its own type
    /// declares, on <paramref name="channel"/>. The bytes are packed into this session's scratch
    /// and copied by the transport, so nothing is retained.</summary>
    /// <typeparam name="T">The message being sent.</typeparam>
    public void Send<T>(int peer, in T message, int channel = 0)
        where T : struct, INetMessage<T>
    {
        int length = message.Write(_scratch);
        _transport.Send(peer, _scratch.AsSpan(0, length), T.Reliability, channel);
        Instruments.Said(_scratch.AsSpan(0, length));
        Sent++;
    }

    /// <summary>Sends one message to every peer on the roster. The instruments hear it once,
    /// since it is one thing this machine said however many peers it reached.</summary>
    /// <typeparam name="T">The message being sent.</typeparam>
    public void Broadcast<T>(in T message, int channel = 0)
        where T : struct, INetMessage<T>
    {
        int length = message.Write(_scratch);
        var peers = _transport.Peers;
        for (int i = 0; i < peers.Count; i++)
        {
            _transport.Send(peers[i], _scratch.AsSpan(0, length), T.Reliability, channel);
            Sent++;
        }

        Instruments.Said(_scratch.AsSpan(0, length));
    }

    /// <summary>The peer <paramref name="seat"/> is reached through, <see cref="NoPeer"/> for a
    /// seat this roster does not hold. A guest's every other seat reads as the host, which is what
    /// makes a send to a seat a send into the relay.</summary>
    public int PeerOfSeat(int seat)
    {
        foreach (var entry in _seats)
        {
            if (entry.SeatIndex == seat)
            {
                return entry.PeerId;
            }
        }

        return NoPeer;
    }

    /// <summary>Sends one message to the machine that owns <paramref name="seat"/>, through the
    /// host when that owner is not a peer of this end. False when the seat is flown here or is not
    /// on the roster, which is the caller's cue that nothing left the machine.</summary>
    /// <typeparam name="T">The message being sent.</typeparam>
    public bool SendToSeat<T>(int seat, in T message, int channel = 0)
        where T : struct, INetMessage<T>
    {
        int peer = PeerOfSeat(seat);
        if (peer == NoPeer || peer == _transport.LocalPeer)
        {
            return false;
        }

        Send(peer, message, channel);
        return true;
    }

    /// <summary>Forwards every arriving <typeparamref name="T"/> to the other guests, byte for
    /// byte. The payload is untouched, so the seat inside it stays the sender's own. The peer
    /// it came from is never sent its own message back.</summary>
    /// <typeparam name="T">The message being relayed.</typeparam>
    public void RelayToOthers<T>()
        where T : struct, INetMessage<T>
    {
        RequireHostRelay();
        _relays[T.Type] = (from, channel, payload) =>
        {
            var peers = _transport.Peers;
            for (int i = 0; i < peers.Count; i++)
            {
                if (peers[i] != from)
                {
                    Forward(peers[i], T.Type, channel, payload);
                }
            }
        };
    }

    /// <summary>Forwards every arriving <typeparamref name="T"/> to the one machine that owns the
    /// seat <paramref name="seatOf"/> reads out of it, and to nobody else. Nothing is forwarded
    /// when that seat is flown on the host or by the sender itself.</summary>
    /// <typeparam name="T">The message being relayed.</typeparam>
    public void RelayToSeatOwner<T>(Func<T, int> seatOf)
        where T : struct, INetMessage<T>
    {
        ArgumentNullException.ThrowIfNull(seatOf);
        RequireHostRelay();
        _relays[T.Type] = (from, channel, payload) =>
        {
            if (!T.TryRead(payload, out var message))
            {
                return;
            }

            int peer = PeerOfSeat(seatOf(message));
            if (peer != NoPeer && peer != from && peer != _transport.LocalPeer)
            {
                Forward(peer, T.Type, channel, payload);
            }
        };
    }

    /// <summary>Forwards every arriving <typeparamref name="T"/> to each other guest that
    /// <paramref name="admits"/> takes, byte for byte, once per machine however many seats it flies.
    /// The predicate is handed the message, the peer it came from and the peer it would go to. The
    /// sender is never sent its own message.</summary>
    /// <typeparam name="T">The message being relayed.</typeparam>
    public void RelayToPeers<T>(Func<T, int, int, bool> admits)
        where T : struct, INetMessage<T>
    {
        ArgumentNullException.ThrowIfNull(admits);
        RequireHostRelay();
        _relays[T.Type] = (from, channel, payload) =>
        {
            if (!T.TryRead(payload, out var message))
            {
                return;
            }

            var peers = _transport.Peers;
            for (int i = 0; i < peers.Count; i++)
            {
                if (peers[i] != from && admits(message, from, peers[i]))
                {
                    Forward(peers[i], T.Type, channel, payload);
                }
            }
        };
    }

    /// <summary>Drops every arriving <typeparamref name="T"/> whose seat, as <paramref name="seatOf"/>
    /// reads it, the sending peer does not fly, before its relay or its handler sees it. Host only:
    /// a guest hears its host alone, which speaks for every seat it relays.</summary>
    /// <typeparam name="T">The message whose sender is checked.</typeparam>
    public void RequireSeatOwner<T>(Func<T, int> seatOf)
        where T : struct, INetMessage<T>
    {
        ArgumentNullException.ThrowIfNull(seatOf);
        if (!IsHost)
        {
            throw new InvalidOperationException("only the host checks a seat's owner; a guest hears its host alone");
        }

        _claims[T.Type] = (ReadOnlySpan<byte> payload, out int seat) =>
        {
            bool read = T.TryRead(payload, out var message);
            seat = read ? seatOf(message) : NetMessage.NoSeat;
            return read;
        };
    }

    /// <summary>Whether <paramref name="peer"/> seats a person on lobby team <paramref name="team"/>,
    /// which is the whole of a team line's addressing. A host's bot reads no chat, so its team does
    /// not admit the host to another team's lines. A seat's team number is never a team id.
    /// </summary>
    public bool FliesOnTeam(int peer, int team)
    {
        foreach (var seat in _seats)
        {
            if (seat.PeerId == peer && seat.TeamId == team && !seat.IsBot)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Advances the transport by <paramref name="dt"/> seconds, which is where every
    /// arrival is handed to its handler. The one place this session does anything on its own.
    /// </summary>
    public void Step(double dt) => _transport.Step(dt);

    /// <summary>Drops the link to <paramref name="peer"/>, which then takes its own lost-link path.
    /// </summary>
    public void Disconnect(int peer) => _transport.Disconnect(peer);

    /// <inheritdoc/>
    public void OnPeerConnected(int peer)
    {
        if (IsHost)
        {
            SendJoin(peer);
        }
    }

    /// <inheritdoc/>
    public void OnPeerDisconnected(int peer)
    {
        // The seat stays in the roster: every seat-indexed table is addressed by the index
        // directly, so closing a gap would renumber the field mid-match (NetSeats.Validate).
        PeerLeft?.Invoke(peer);
    }

    /// <inheritdoc/>
    public void OnPayload(int peer, int channel, ReadOnlySpan<byte> payload)
    {
        Received++;
        // ⚠ Check the channel before anything can forward it. A carrier's send throws past
        // NetChannels.Count, and a relay would raise that inside the host's physics step.
        if (channel < 0 || channel >= NetChannels.Count
            || !NetMessage.TryReadHeader(payload, out var type, out int length) || length != payload.Length)
        {
            DroppedUnknown++;
            return;
        }

        if (_claims.TryGetValue(type, out var claim))
        {
            // An unreadable claimed body names no seat to check, so it must not reach the relay.
            if (!claim(payload, out int seat))
            {
                Malformed++;
                return;
            }

            if (PeerOfSeat(seat) != peer)
            {
                DropForged(peer, type, seat);
                return;
            }
        }

        Instruments.Arrived(payload);

        // The relay runs before the handler, and on the bytes as they arrived. A host that also
        // flies the message's subject still applies it below.
        if (_relays.TryGetValue(type, out var relay))
        {
            relay(peer, channel, payload);
        }

        if (!_handlers.TryGetValue(type, out var handler))
        {
            DroppedUnknown++;
            return;
        }

        handler(peer, payload);
    }

    // NetSeats.Validate's numbering, host-at-seat-0 and host-owned-bot rules, asked of the wire's
    // entries rather than thrown.
    private static bool WellFormed(IReadOnlyList<NetSeatEntry> seats)
    {
        if (seats.Count == 0 || seats.Count > NetSeats.MaxPlayers)
        {
            return false;
        }

        Span<bool> seen = stackalloc bool[NetSeats.MaxPlayers];
        foreach (var entry in seats)
        {
            bool bot = entry.Pilot == NetPilot.Bot;
            if (entry.Seat >= seats.Count || seen[entry.Seat] || (entry.Seat == 0 && (!entry.IsHost || bot))
                || (bot && !entry.IsHost))
            {
                return false;
            }

            seen[entry.Seat] = true;
        }

        return true;
    }

    private void DropForged(int peer, NetMessageType type, int seat)
    {
        Forged++;
        if (_forgeriesLogged.Add((peer, type)))
        {
            Log.Warn("core", $"net: dropped a {type} from peer {peer} for seat {seat}, which it does not fly; later ones from it are dropped unlogged");
        }
    }

    private void Forward(int peer, NetMessageType type, int channel, ReadOnlySpan<byte> payload)
    {
        _transport.Send(peer, payload, NetMessage.ReliabilityOf(type), channel);
        Relayed++;
    }

    private void RequireHostRelay()
    {
        if (!IsHost)
        {
            throw new InvalidOperationException("only the host relays; a guest talks to the host alone");
        }
    }

    private void Route<T>(Action<int, T> handler)
        where T : struct, INetMessage<T>
    {
        _handlers[T.Type] = (peer, payload) =>
        {
            if (T.TryRead(payload, out var message))
            {
                handler(peer, message);
            }
            else
            {
                Malformed++;
            }
        };
    }

    // The host's answer to one joining peer, handshake first: it names the seats, and the roster
    // that follows is read against them. Reliable, so the order the guest sees is this order. A host
    // with plane mods names them before either, so a guest without them refuses before it builds.
    private void SendJoin(int peer)
    {
        if (_mods.Mods.Count > 0)
        {
            Send(peer, new ModSetMessage(_mods));
        }

        int seat = SeatOf(peer);
        Send(peer, new HandshakeMessage(_seed, _clock(), (byte)seat, (byte)ExtraSeatsOf(peer, seat)));
        Send(peer, new SeatRosterMessage((uint)_seed, RosterEntries()));
    }

    // The seats a peer flies past its first, which NetSeats.CoopField seats in one unbroken run.
    private int ExtraSeatsOf(int peer, int first)
    {
        int extra = 0;
        while (first >= 0 && PeerOfSeat(first + extra + 1) == peer)
        {
            extra++;
        }

        return extra;
    }

    private NetSeatEntry[] RosterEntries()
    {
        var entries = new NetSeatEntry[_seats.Count];
        for (int i = 0; i < _seats.Count; i++)
        {
            var seat = _seats[i];
            entries[i] = new NetSeatEntry(
                (byte)seat.SeatIndex, (byte)seat.TeamId, seat.PlaneNode,
                seat.PeerId == _transport.LocalPeer, seat.Callsign, seat.Voice, seat.Unnamed,
                seat.Pilot, seat.Skill, seat.Militia, seat.Accent);
        }

        return entries;
    }

    private int SeatOf(int peer)
    {
        foreach (var seat in _seats)
        {
            if (seat.PeerId == peer)
            {
                return seat.SeatIndex;
            }
        }

        return NetMessage.NoSeat;
    }

    // ⚠ Refuse a seat past the tables and a roster that is not numbered 0 upward without a gap.
    // Either would index every seat-wide table past its end once the guest builds its field.
    private void TakeHandshake(int peer, HandshakeMessage message)
    {
        if (message.Seat != NetMessage.NoSeat && message.Seat + message.Extra >= NetSeats.SeatCapacity)
        {
            Malformed++;
            return;
        }

        _handshake = new NetHandshake(message.Seed, message.HostClock);
        LocalSeat = message.Seat;
        _extraSeats = message.Seat == NetMessage.NoSeat ? 0 : message.Extra;
        RebuildSeats(peer);
    }

    private void TakeRoster(int peer, SeatRosterMessage message)
    {
        if (!WellFormed(message.Seats))
        {
            Malformed++;
            return;
        }

        _received.Clear();
        _received.AddRange(message.Seats);
        _rosterArrived = true;
        RebuildSeats(peer);
    }

    // A guest's roster, rebuilt whenever either half of the join lands, because the seats the
    // handshake names are what decide which entries this machine flies. Every other seat is reached
    // through the peer that sent the roster, which in a listen server is the host for all of them.
    // A bot entry is never flown here, whatever the handshake names: only its host flies one.
    private void RebuildSeats(int from)
    {
        _hostPeer = from;
        if (!_rosterArrived)
        {
            return;
        }

        _seats.Clear();
        foreach (var entry in _received)
        {
            bool local = LocalSeat != NetMessage.NoSeat && entry.Seat >= LocalSeat && entry.Seat <= LocalSeat + _extraSeats
                && entry.Pilot == NetPilot.Human;
            _seats.Add(new NetSeat
            {
                PeerId = local ? _transport.LocalPeer : from,
                SeatIndex = entry.Seat,
                TeamId = entry.Team,
                FlownHere = local,
                Pilot = entry.Pilot,
                Skill = entry.Skill,
                Callsign = entry.Callsign,
                Unnamed = entry.Unnamed,
                PlaneNode = entry.Plane,
                Voice = entry.Voice,
                Militia = entry.Militia,
                Accent = entry.Accent,
            });
        }
    }

    private bool HoldsLocalSeat()
    {
        foreach (var seat in _seats)
        {
            if (seat.HasPane)
            {
                return true;
            }
        }

        return false;
    }

    private void TakeModSet(int peer, ModSetMessage message) => RefusedMods = message.Set.MissingFrom(_mods);
}
