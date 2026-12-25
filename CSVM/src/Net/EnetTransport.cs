using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using CSVM.Utils;
using Godot;

namespace CSVM.Net;

/// <summary>
/// The shipped carrier: <see cref="INetTransport"/> over Godot's ENet peer, which is UDP with
/// ENet's own three delivery classes. Every roster change and every payload is reported from
/// inside <see cref="Step"/>, so nothing arrives between steps, as on the loopback. A host is
/// peer 1 and a guest takes the id ENet assigns it, which is the id every peer addresses it by.
/// A host opens one socket per address of <see cref="ListenAddresses"/>, merged into one roster.
/// A service thread polls ENet while the main thread does not step, so a blocking load does not
/// read as a dead link (docs/architecture/Net.md).
/// ⚠ This is the only type under <c>CSVM/</c> that may name a Godot networking type;
/// <c>CSVM.Tests/NetNamespaceDependencyTests.cs</c> asserts that over compiled metadata.
/// </summary>
public sealed class EnetTransport : INetTransport, INetLink, INetPeerAddress, IDisposable
{
    /// <summary>How many channels a connection carries, 0 to one below this. ENet fixes the count
    /// during its handshake, so both ends ask for the same number. It is the reliable events
    /// channel and a state and a fire channel per seat, as <see cref="NetChannels"/> lays them
    /// out. A send past the count is a programming error rather than a dropped payload.</summary>
    public const int ChannelCount = NetChannels.Count;

    /// <summary>The bind address that means every interface.</summary>
    public const string Wildcard = "*";

    /// <summary>How long the main thread may go without a step before the service thread polls in
    /// its place. Several frames at any playable rate, so a stepping end is never polled twice.
    /// </summary>
    public const double ServiceGapSeconds = 0.1;

    /// <summary>How often the service thread looks, in milliseconds. Far inside ENet's timeout
    /// floor, so the acknowledgements it sends keep a stalled end alive.</summary>
    public const int ServiceIntervalMs = 10;

    // ENet's own throttle interval and acceleration. The deceleration beside them is zero.
    // ⚠ Do not let ENet thin unreliable sends. A load's late acknowledgements read as a round-trip
    // jump, and the state channel then drops samples after every load.
    private const int ThrottleIntervalMs = 5000;
    private const int ThrottleAcceleration = 2;

    // A stall at least this long is logged once the step resumes. A player's log then shows which
    // loads the service thread carried.
    private const double StallLogSeconds = 1.0;

    // Every transport not yet closed, for CloseAll. Its service thread already keeps each alive.
    private static readonly List<EnetTransport> OpenTransports = new();

    // ⚠ Every touch of an ENet peer happens under this gate. The service thread polls them, and
    // Godot's ENet peer is not safe to use from two threads at once.
    private readonly object _gate = new();
    private readonly Listener[] _sockets;
    private readonly Dictionary<int, Listener> _owner = new();
    private readonly List<int> _peers = new();
    private readonly List<(int Peer, bool Joined, Listener From)> _roster = new();
    private readonly Queue<(int Peer, int Channel, NetReliability Reliability, byte[] Bytes)> _held = new();
    private readonly Stopwatch _wall = Stopwatch.StartNew();
    private readonly Keepalive _keepalive;
    private readonly int _local;
    private readonly int _maxPeers;
    private INetTransportListener? _listener;
    private bool _closed;
    private bool _frozen;
    private double _steppedAt;
    private int _servicePolls;

    private EnetTransport(IReadOnlyList<ENetMultiplayerPeer> sockets, Keepalive keepalive, int maxPeers)
    {
        _keepalive = keepalive;
        _maxPeers = maxPeers;
        _sockets = new Listener[sockets.Count];
        for (int i = 0; i < sockets.Count; i++)
        {
            var socket = new Listener(sockets[i]);
            socket.Joined = id => OnEnetPeerConnected(socket, id);
            socket.Left = id => _roster.Add(((int)id, false, socket));
            socket.Peer.PeerConnected += socket.Joined;
            socket.Peer.PeerDisconnected += socket.Left;
            _sockets[i] = socket;
        }

        _local = _sockets[0].Peer.GetUniqueId();
        lock (OpenTransports)
        {
            OpenTransports.Add(this);
        }

        var service = new Thread(Serve) { IsBackground = true, Name = "enet-service" };
        service.Start();
    }

    /// <inheritdoc/>
    public int LocalPeer => _local;

    /// <inheritdoc/>
    public IReadOnlyList<int> Peers => _peers;

    /// <inheritdoc/>
    /// <remarks>A guest opens on <see cref="NetLinkState.Connecting"/> and reaches
    /// <see cref="NetLinkState.Up"/> on the step that announces the host. A link that fails or is
    /// hung up on reads <see cref="NetLinkState.Down"/> and stays there.</remarks>
    public NetLinkState LinkState
    {
        get
        {
            lock (_gate)
            {
                return _closed
                    ? NetLinkState.Down
                    : _sockets[0].Peer.GetConnectionStatus() switch
                    {
                        MultiplayerPeer.ConnectionStatus.Connected => NetLinkState.Up,
                        MultiplayerPeer.ConnectionStatus.Connecting => NetLinkState.Connecting,
                        _ => NetLinkState.Down,
                    };
            }
        }
    }

    /// <inheritdoc/>
    public int PendingPayloads => _held.Count;

    /// <summary>How many sockets this end listens on. A guest and an explicit bind have one; a
    /// wildcard host has one per opened address.</summary>
    public int Sockets => _sockets.Length;

    /// <summary>Opens a listen server on <paramref name="port"/> for up to
    /// <paramref name="maxPeers"/> guests, on the sockets <see cref="ListenAddresses"/> names for
    /// <paramref name="bindAddress"/>. A suite binds loopback, so a run never asks the firewall
    /// for anything. Throws when the first socket will not open (a taken port or a bad address).
    /// <paramref name="keepalive"/> is <see cref="Keepalive.Shipped"/> unless a suite shortens it.
    /// </summary>
    public static EnetTransport Host(int port, int maxPeers, string bindAddress = Wildcard, Keepalive? keepalive = null) =>
        Host(port, maxPeers,
            ListenAddresses(bindAddress, bindAddress == Wildcard ? HostAddress.StableGlobalIPv6() : null), keepalive);

    /// <summary>Opens one listen server over several sockets on one port, which the session sees
    /// as one carrier with one peer roster. The first address must open; a later one that will
    /// not is logged and left out. <paramref name="maxPeers"/> caps the roster across them all.
    /// </summary>
    public static EnetTransport Host(int port, int maxPeers, IReadOnlyList<string> bindAddresses, Keepalive? keepalive = null)
    {
        RequirePort(port);
        ArgumentNullException.ThrowIfNull(bindAddresses);
        if (maxPeers < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxPeers), maxPeers, "a host admits at least one guest");
        }

        if (bindAddresses.Count == 0)
        {
            throw new ArgumentException("a host binds at least one address", nameof(bindAddresses));
        }

        var opened = new List<ENetMultiplayerPeer>();
        var bound = new List<string>();
        foreach (string address in bindAddresses)
        {
            var peer = new ENetMultiplayerPeer();
            peer.SetBindIP(address);
            var error = peer.CreateServer(port, maxPeers, ChannelCount);
            if (error == Error.Ok)
            {
                opened.Add(peer);
                bound.Add(address);
                continue;
            }

            peer.Dispose();
            if (opened.Count == 0)
            {
                throw new InvalidOperationException(Lines.Format("net.cannot_host", address, port, error));
            }

            Log.Warn("core", $"net: host socket on {address} port {port} did not open ({error}); hosting without it");
        }

        Log.Info("core", $"net: hosting on port {port} at {string.Join(", ", bound)}");
        return new EnetTransport(opened, keepalive ?? Keepalive.Shipped, maxPeers);
    }

    /// <summary>The sockets a host bound to <paramref name="bindAddress"/> opens. An explicit
    /// address is one socket. The wildcard is IPv4's any address, then
    /// <paramref name="stableIpv6"/> when there is one, then the IPv6 loopback.</summary>
    /// <remarks>⚠ Do not bind IPv6's wildcard. A reply from it leaves from whichever address
    /// Windows picks, by default a privacy address. The guest drops a reply from an address it did
    /// not dial, and ENet cannot set a reply's source.</remarks>
    public static IReadOnlyList<string> ListenAddresses(string bindAddress, string? stableIpv6)
    {
        if (bindAddress != Wildcard)
        {
            return new[] { bindAddress };
        }

        var addresses = new List<string> { "0.0.0.0" };
        if (!string.IsNullOrEmpty(stableIpv6))
        {
            addresses.Add(stableIpv6);
        }

        addresses.Add("::1");
        return addresses;
    }

    /// <summary>Starts a join to <paramref name="address"/> on <paramref name="port"/>. The
    /// returned transport is usable at once but not yet connected. The host arrives as an
    /// <see cref="INetTransportListener.OnPeerConnected"/> for peer 1 on a later
    /// <see cref="Step"/>, and a join that fails ends at <see cref="NetLinkState.Down"/>.</summary>
    public static EnetTransport Join(string address, int port, Keepalive? keepalive = null) =>
        Join(address, port, keepalive, null, 0);

    /// <summary>Closes every transport still open, whoever holds it. The launcher's quit calls it
    /// ahead of the engine's teardown. That teardown disposes every Godot wrapper, these sockets
    /// among them, while a service thread may still be polling (docs/architecture/Net.md).
    /// Answers how many it closed.</summary>
    public static int CloseAll()
    {
        EnetTransport[] open;
        lock (OpenTransports)
        {
            open = OpenTransports.ToArray();
        }

        foreach (var transport in open)
        {
            transport.Close();
        }

        return open.Length;
    }

    /// <inheritdoc/>
    /// <remarks>The peers this end already has are announced from inside the call, and so is
    /// every payload taken while nothing was bound, in arrival order. ⚠ Do not drop the replay.
    /// A join board steps the socket to show its link. The host's answer can land in that
    /// window, before the session that owns the wire exists.</remarks>
    public void Bind(INetTransportListener listener)
    {
        if (_listener != null)
        {
            throw new InvalidOperationException($"peer {_local} already has a listener bound");
        }

        _listener = listener ?? throw new ArgumentNullException(nameof(listener));
        foreach (int peer in _peers.ToArray())
        {
            listener.OnPeerConnected(peer);
        }

        var held = _held.ToArray();
        _held.Clear();
        foreach (var (peer, channel, reliability, bytes) in held)
        {
            INetClassedListener.Deliver(listener, peer, channel, reliability, bytes);
        }
    }

    /// <inheritdoc/>
    public void Send(int peer, ReadOnlySpan<byte> payload, NetReliability reliability, int channel = 0)
    {
        if (channel is < 0 or >= ChannelCount)
        {
            throw new ArgumentOutOfRangeException(nameof(channel), channel, $"a channel is 0 to {ChannelCount - 1}");
        }

        Error error;
        lock (_gate)
        {
            if (LinkState != NetLinkState.Up || SocketOf(peer) is not { } socket)
            {
                return;
            }

            var enet = socket.Peer;
            enet.SetTargetPeer(peer);
            enet.TransferMode = ModeFor(reliability);
            enet.TransferChannel = channel;
            error = enet.PutPacket(payload);
        }

        if (error != Error.Ok)
        {
            Log.Warn("core", $"net send refused peer={peer} channel={channel} bytes={payload.Length} error={error}");
        }
    }

    /// <summary>Hangs up on <paramref name="peer"/>. ENet asks the other end and waits for its
    /// answer, so the roster change lands on a later <see cref="Step"/> rather than inside this
    /// call. A peer that has already gone costs a timeout first.</summary>
    public void Disconnect(int peer)
    {
        lock (_gate)
        {
            if (LinkState == NetLinkState.Down || SocketOf(peer) is not { } socket)
            {
                return;
            }

            socket.Peer.DisconnectPeer(peer);
        }
    }

    /// <inheritdoc/>
    public string? AddressOf(int peer)
    {
        lock (_gate)
        {
            if (_closed || SocketOf(peer) is not { } socket)
            {
                return null;
            }

            string? address = socket.Peer.GetPeer(peer)?.GetRemoteAddress();
            return string.IsNullOrEmpty(address) ? null : address;
        }
    }

    /// <summary>Polls ENet once and reports what it and the service thread's polls produced since
    /// the last step. The joins and departures come first, then every arrived payload. Its
    /// <paramref name="dt"/> is checked and then unused, because ENet times its retransmissions
    /// off the wall clock rather than off a caller's step.</summary>
    public void Step(double dt)
    {
        if (dt < 0.0 || double.IsNaN(dt))
        {
            throw new ArgumentOutOfRangeException(nameof(dt), dt, "a transport does not step backwards");
        }

        lock (_gate)
        {
            NoteStep();
            if (_closed)
            {
                return;
            }

            PollAll();

            // Before the payloads, which is the order a single poll reports them in. A departure
            // the service thread heard mid-load is reported here, on the first step after it.
            AnnounceRoster();
            foreach (var socket in _sockets)
            {
                Drain(socket);
            }
        }
    }

    /// <summary>Drops the whole link and releases the socket. The departures are not reported to
    /// the listener, because this end is the one leaving. A peer that wants the roster emptied
    /// hangs up first and steps until it is. The service thread ends on its next look.</summary>
    public void Close()
    {
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            foreach (var socket in _sockets)
            {
                socket.Peer.PeerConnected -= socket.Joined;
                socket.Peer.PeerDisconnected -= socket.Left;
                socket.Peer.Close();
                socket.Peer.Dispose();
            }

            _owner.Clear();
            _peers.Clear();
            _roster.Clear();
            _held.Clear();
        }

        lock (OpenTransports)
        {
            OpenTransports.Remove(this);
        }
    }

    /// <inheritdoc cref="Close"/>
    public void Dispose() => Close();

    /// <summary>Which ENet delivery carries a reliability class. An unsequenced packet carries
    /// <see cref="NetReliability.Unreliable"/>, and a reliable ordered one carries
    /// <see cref="NetReliability.Reliable"/>. ENet's sequenced unreliable delivery carries
    /// <see cref="NetReliability.UnreliableSequenced"/>, and itself discards a payload older than
    /// the newest on its channel.</summary>
    internal static MultiplayerPeer.TransferModeEnum ModeFor(NetReliability reliability) => reliability switch
    {
        NetReliability.Unreliable => MultiplayerPeer.TransferModeEnum.Unreliable,
        NetReliability.UnreliableSequenced => MultiplayerPeer.TransferModeEnum.UnreliableOrdered,
        NetReliability.Reliable => MultiplayerPeer.TransferModeEnum.Reliable,
        _ => throw new ArgumentOutOfRangeException(nameof(reliability), reliability, "not a reliability class"),
    };

    /// <summary>A join sent from <paramref name="fromAddress"/> and <paramref name="fromPort"/>
    /// rather than from whatever the system picks. For a suite that must choose the address a
    /// host's reply is checked against.</summary>
    internal static EnetTransport Join(string address, int port, Keepalive? keepalive, string? fromAddress, int fromPort)
    {
        RequirePort(port);
        if (string.IsNullOrWhiteSpace(address))
        {
            throw new ArgumentException("a join needs an address", nameof(address));
        }

        var peer = new ENetMultiplayerPeer();
        if (fromAddress != null)
        {
            peer.SetBindIP(fromAddress);
        }

        var error = peer.CreateClient(address, port, ChannelCount, 0, 0, fromPort);
        if (error != Error.Ok)
        {
            peer.Dispose();
            throw new InvalidOperationException(Lines.Format("net.cannot_join", address, port, error));
        }

        return new EnetTransport(new[] { peer }, keepalive ?? Keepalive.Shipped, int.MaxValue);
    }

    /// <summary>Stops the service thread without closing the socket or telling anyone. With the
    /// stepping stopped too, that is a crashed process as the other end sees it. For a suite;
    /// nothing in the game calls it.</summary>
    internal void Freeze()
    {
        lock (_gate)
        {
            _frozen = true;
        }
    }

    private static void RequirePort(int port)
    {
        if (port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port), port, "a port is 1 to 65535");
        }
    }

    // The inverse of ModeFor, for a packet that arrived.
    private static NetReliability ClassOf(MultiplayerPeer.TransferModeEnum mode) => mode switch
    {
        MultiplayerPeer.TransferModeEnum.Reliable => NetReliability.Reliable,
        MultiplayerPeer.TransferModeEnum.UnreliableOrdered => NetReliability.UnreliableSequenced,
        _ => NetReliability.Unreliable,
    };

    // A payload nobody is bound to take yet, kept for the listener that binds next. The oldest
    // goes first at the cap: a held payload is a join answer, and the newest is the one still
    // worth having.
    private void Hold(int peer, int channel, NetReliability reliability, byte[] payload)
    {
        if (_held.EnqueueDroppingOldest((peer, channel, reliability, payload), INetLink.HeldPayloads))
        {
            Log.Warn("core", $"net: {INetLink.HeldPayloads} payloads held with no listener bound, dropping the oldest");
        }
    }

    // Raised inside a poll, on whichever thread polled, so it only queues. The main thread's step
    // is the one place the roster changes and the listener hears of it.
    private void OnEnetPeerConnected(Listener socket, long id)
    {
        int peer = (int)id;
        var link = socket.Peer.GetPeer(peer);
        link?.SetTimeout(_keepalive.TimeoutLimit, _keepalive.TimeoutMinimumMs, _keepalive.TimeoutMaximumMs);
        link?.ThrottleConfigure(ThrottleIntervalMs, ThrottleAcceleration, 0);
        _roster.Add((peer, true, socket));
    }

    // ⚠ Never hand ENet a peer whose departure is still queued: it has dropped that peer already and
    // prints an engine error. The service thread can queue one between two steps.
    private bool HasLeft(int peer, Listener socket) => _roster.Contains((peer, false, socket));

    private Listener? SocketOf(int peer) =>
        _owner.TryGetValue(peer, out var socket) && !HasLeft(peer, socket) ? socket : null;

    private void HangUp(int peer, Listener socket)
    {
        if (!HasLeft(peer, socket))
        {
            socket.Peer.DisconnectPeer(peer);
        }
    }

    // Each socket numbers its own peers. A guest past the cap, or numbered as another socket's
    // guest already is, is hung up on unannounced. Its departure is then ignored.
    private void AnnounceRoster()
    {
        for (int i = 0; i < _roster.Count && !_closed; i++)
        {
            var (peer, joined, socket) = _roster[i];
            if (joined && !_peers.Contains(peer))
            {
                if (_peers.Count >= _maxPeers)
                {
                    HangUp(peer, socket);
                    continue;
                }

                _owner[peer] = socket;
                _peers.Add(peer);
                _listener?.OnPeerConnected(peer);
            }
            else if (joined && _owner.TryGetValue(peer, out var holder) && holder != socket)
            {
                Log.Warn("core", $"net: two host sockets numbered a guest {peer}; hanging up on the later one");
                HangUp(peer, socket);
            }
            else if (!joined && _owner.TryGetValue(peer, out var owner) && owner == socket && _peers.Remove(peer))
            {
                _owner.Remove(peer);
                _listener?.OnPeerDisconnected(peer);
            }
        }

        _roster.Clear();
    }

    private void PollAll()
    {
        foreach (var socket in _sockets)
        {
            if (socket.Peer.GetConnectionStatus() != MultiplayerPeer.ConnectionStatus.Disconnected)
            {
                socket.Peer.Poll();
            }
        }
    }

    // A payload from a peer not admitted through that socket is dropped. Such a peer is a guest
    // hung up on for its number or the cap.
    private void Drain(Listener socket)
    {
        var enet = socket.Peer;
        while (!_closed && enet.GetConnectionStatus() != MultiplayerPeer.ConnectionStatus.Disconnected
               && enet.GetAvailablePacketCount() > 0)
        {
            // ⚠ Read the source, the channel and the mode before taking the packet. All three
            // answer about the one still at the head of the queue, which taking it pops.
            int from = enet.GetPacketPeer();
            int channel = enet.GetPacketChannel();
            var reliability = ClassOf(enet.GetPacketMode());
            byte[] payload = enet.GetPacket();
            if (!_owner.TryGetValue(from, out var owner) || owner != socket)
            {
                continue;
            }

            if (_listener is { } listener)
            {
                INetClassedListener.Deliver(listener, from, channel, reliability, payload);
            }
            else
            {
                Hold(from, channel, reliability, payload);
            }
        }
    }

    private void NoteStep()
    {
        double now = _wall.Elapsed.TotalSeconds;
        double gap = now - _steppedAt;
        _steppedAt = now;
        if (_servicePolls > 0 && gap >= StallLogSeconds)
        {
            Log.Info("core", $"net: the service thread kept the link up through a {gap:0.00} s stall ({_servicePolls} poll(s))");
        }

        _servicePolls = 0;
    }

    // The service thread's whole life. It polls only once the main thread has missed a gap, and
    // gives up past the ceiling, so a hung game still drops its link.
    private void Serve()
    {
        while (true)
        {
            Thread.Sleep(ServiceIntervalMs);
            lock (_gate)
            {
                if (_closed)
                {
                    return;
                }

                // ⚠ Do not catch ObjectDisposedException around these polls. A socket disposed under
                // one can also be an uncatchable access violation, and the catch would hide the
                // open transport from enet-quit-close.
                double idle = _wall.Elapsed.TotalSeconds - _steppedAt;
                if (!_keepalive.Service || _frozen || idle < ServiceGapSeconds || idle > _keepalive.CeilingSeconds
                    || _sockets[0].Peer.GetConnectionStatus() == MultiplayerPeer.ConnectionStatus.Disconnected)
                {
                    continue;
                }

                PollAll();
                _servicePolls++;
            }
        }
    }

    /// <summary>How a link rides out silence: when ENet gives a peer up, and how long a stall the
    /// service thread covers.</summary>
    /// <param name="TimeoutLimit">ENet's retry limit, a power of two, which arms the floor.</param>
    /// <param name="TimeoutMinimumMs">How old an unacknowledged send may be once the limit is hit.</param>
    /// <param name="TimeoutMaximumMs">How old an unacknowledged send may ever be.</param>
    /// <param name="CeilingSeconds">The longest main-thread stall the service thread covers.</param>
    /// <param name="Service">Whether the service thread polls at all.</param>
    public readonly record struct Keepalive(
        int TimeoutLimit, int TimeoutMinimumMs, int TimeoutMaximumMs, double CeilingSeconds, bool Service = true)
    {
        /// <summary>What a match runs on, set explicitly on every peer: Godot's own ENet limit and maximum. Its 5 s
        /// floor is raised to ride out a wifi reassociation, measured at 7 s. The five-minute ceiling is far past
        /// the longest measured mission load.</summary>
        public static Keepalive Shipped => new(32, 15000, 30000, 300.0);
    }

    // One ENet socket and the two handlers it raises into this carrier, kept so Close can unhook
    // exactly those.
    private sealed class Listener
    {
        public Listener(ENetMultiplayerPeer peer) => Peer = peer;

        public ENetMultiplayerPeer Peer { get; }

        public MultiplayerPeer.PeerConnectedEventHandler Joined { get; set; } = null!;

        public MultiplayerPeer.PeerDisconnectedEventHandler Left { get; set; } = null!;
    }
}
