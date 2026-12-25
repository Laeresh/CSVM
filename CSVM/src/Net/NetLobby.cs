using System;
using System.Collections.Generic;
using System.Linq;

namespace CSVM.Net;

/// <summary>
/// A carrier's first listener, standing between a socket and the session that later binds it.
/// A carrier binds once and the menu reads the advert before any session exists, so this binds it
/// at once as the session's transport. Its <see cref="Advertise"/> reaches every peer on connect and on
/// each change, and a lobby message that arrives is kept here and never passed on. Any other payload
/// is held until a listener binds, then replayed behind the roster announcement. A bound session
/// sees only the peers present when it bound, and <see cref="Unbind"/> frees the carrier for the
/// next. A refused peer (a clashing build, a banned address, a wrong password, a full game) leaves
/// every peer list; only its close notice is read.
/// </summary>
public sealed class NetLobby : INetTransport, INetTransportListener, IDisposable
{
    /// <summary>How many payloads are held for a session that has not bound yet. The socket's own
    /// depth, for the same reason: deep enough for the join answer and the openers behind it.
    /// </summary>
    public const int HeldPayloads = 64;

    /// <summary>How long a host with a password waits for a peer's answer before turning it away.
    /// A build a patch older never answers, so it is refused rather than admitted.</summary>
    public const double PasswordWaitSeconds = 10.0;

    /// <summary>The most guests' career requests a host holds untaken; more are dropped.</summary>
    public const int MaxCareerRequests = 32;

    // The lobby words only a host sends. A career word is the host's too, unless a guest's pick or
    // request, so its kind is checked where it is read.
    private static readonly HashSet<NetMessageType> HostWords = new()
    {
        NetMessageType.SessionAdvert, NetMessageType.SessionClosed, NetMessageType.CoopFlow, NetMessageType.CoopHangar,
        NetMessageType.CoopSeatFit, NetMessageType.CoopWingman, NetMessageType.CoopPersist, NetMessageType.CoopFilm,
        NetMessageType.DogfightOptions, NetMessageType.LobbyCourse, NetMessageType.LobbyTeams, NetMessageType.DogfightRoster,
        NetMessageType.LobbyPlaneRules,
    };

    private readonly INetTransport _inner;
    private readonly NetBuildVersion _version;
    private readonly string _hostPassword;
    private readonly string? _joinPassword;
    private readonly Dictionary<int, NetBuildVersion> _heard = new();
    private readonly List<int> _clashing = new();
    private readonly Dictionary<int, double> _waiting = new();
    private readonly List<(int Peer, NetCloseReason Why)> _turnedAway = new();
    private readonly HashSet<string> _banned = new(StringComparer.Ordinal);
    private readonly HashSet<int> _answered = new();
    private readonly List<(int Peer, int Channel, byte[] Bytes)> _held = new();
    private readonly List<int> _bound = new();
    private readonly Dictionary<int, CoopPickMessage> _picks = new();
    private readonly Dictionary<int, CoopPickMessage?[]> _seatPicks = new();
    private readonly Dictionary<int, CoopCareerMessage> _careerPicks = new();
    private readonly List<(int Peer, CoopCareerMessage Word)> _careerRequests = new();
    private readonly Dictionary<int, CoopFit> _seatFits = new();
    private readonly Dictionary<int, NetPlaneBuild?[]> _pickBuilds = new();
    private readonly Dictionary<int, NetPlaneBuild?> _seatBuilds = new();
    private readonly NetDecalInbox _decals = new();
    private readonly NetPaintShare _paint;
    private readonly List<int> _unpicked = new();

    // The peers whose unreliable payloads are dropped, from a restart to the host's start word: each guest
    // on a host, the host on a guest.
    // ⚠ Do not lift it at a guest's pick or loaded word. A carrier may hand both over ahead of the old
    // flight's last samples, whose high sequences then drop every new one as stale.
    private readonly HashSet<int> _unstarted = new();
    private readonly List<CoopHangarMessage?> _hangar = new();
    private readonly Dictionary<(byte Chapter, int Node), CoopPersistMessage> _persisted = new();

    private readonly Queue<(int Peer, LobbyChatMessage Line)> _chat = new();
    private readonly List<(int Peer, LobbyTeamActionMessage Action)> _teamActions = new();

    // The guests whose loaded word reached a called-off start unmarked, dropped after the step.
    private readonly List<int> _deafToCallOff = new();

    // Wide enough for the widest lobby message, a course at its limit.
    private readonly byte[] _scratch = new byte[Math.Max(Math.Max(Math.Max(Math.Max(DogfightRosterMessage.Size, LobbyTeamsMessage.Size), LobbyCourseMessage.MaxSize), ModSetMessage.MaxSize), Math.Max(PlaneDecalMessage.MaxSize, PaintPartMessage.MaxSize))];

    // Whether this end was handed its own mods, a host's. It then never takes a peer's set, so no
    // guest can push one through it.
    private readonly bool _hosting;
    private INetTransportListener? _listener;
    private SessionAdvertMessage? _advertising;

    // The co-op flow a guest's session bound under, and whether the host has since opened another
    // flight. ⚠ Past that point nothing reaches or leaves the bound session. The host's next
    // opener is held for the next bind, and the old flight says nothing into the new one.
    private CoopFlowMessage? _boundFlow;
    private bool _flightOver;

    // Set by a host that called its held start off, until the next session binds. A start word
    // arriving meanwhile is that start's, from a guest whose build has just ended.
    private bool _startCalledOff;

    /// <summary>A lobby over <paramref name="inner"/>, which it binds at once. It names this build
    /// to every peer as <paramref name="version"/>. A host's <paramref name="hostPassword"/>, when
    /// not empty, is asked of every peer before it is admitted. A guest's
    /// <paramref name="joinPassword"/> answers a host whose advert asks one; null answers nothing.
    /// A host's <paramref name="mods"/> are named to every peer on connect.
    /// </summary>
    public NetLobby(INetTransport inner, NetBuildVersion version = default, string hostPassword = "", string? joinPassword = null,
        NetModSet? mods = null)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _version = version;
        _hosting = mods != null;
        Mods = mods ?? NetModSet.None;
        _hostPassword = hostPassword ?? "";
        _joinPassword = joinPassword;
        _paint = new NetPaintShare(this);
        _inner.Bind(this);
    }

    /// <summary>The carrier under this lobby, for the link readout a real socket offers.</summary>
    public INetTransport Inner => _inner;

    /// <summary>The session's plane mods: a host's own, or on a guest the set its host last named,
    /// empty until one arrives. Every lobby airframe byte is a row of it.</summary>
    public NetModSet Mods { get; private set; }

    /// <summary>The build version this end names to its peers.</summary>
    public NetBuildVersion Version => _version;

    /// <summary>The connected peers whose named version does not play with this one, in the order
    /// they named it. None of them is on any other peer list.</summary>
    public IReadOnlyList<int> Clashing => _clashing;

    /// <summary>Whether this host asks a password of every peer before admitting it.</summary>
    public bool AsksPassword => _hostPassword.Length > 0;

    /// <summary>The connected peers this host has not admitted yet because their password has not
    /// arrived. None of them is on any other peer list.</summary>
    public IReadOnlyCollection<int> AwaitingPassword => _waiting.Keys;

    /// <summary>The connected peers this host turned away, in order, each with its close notice's
    /// reason: a banned address, a wrong password or a full game. None is on any other peer list.
    /// </summary>
    public IReadOnlyList<(int Peer, NetCloseReason Why)> TurnedAway => _turnedAway;

    /// <summary>How many addresses a boot banned from this session.</summary>
    public int Banned => _banned.Count;

    /// <summary>Whether this guest's host has admitted it after its password. False on a host, and
    /// on a guest of a session that asks none.</summary>
    public bool Admitted { get; private set; }

    /// <summary>The last advert a peer sent here, or null while none has arrived.</summary>
    public SessionAdvertMessage? Advert { get; private set; }

    /// <summary>The close notice a host sent here, or null while none has arrived. Kept here like the
    /// advert, so the notice reaches a guest board whether or not a session has bound.</summary>
    public SessionClosedMessage? Closed { get; private set; }

    /// <summary>The co-op host's latest word about its boards, or null while none has arrived.
    /// </summary>
    public CoopFlowMessage? Flow { get; private set; }

    /// <summary>How many co-op flows have arrived, so a board can tell a repeat from news.</summary>
    public int Flows { get; private set; }

    /// <summary>Each connected guest's latest co-op pick for its first seat, by peer.</summary>
    public IReadOnlyDictionary<int, CoopPickMessage> Picks => _picks;

    /// <summary>The co-op host's hangar as its latest words name it, in hangar order. Empty until
    /// every plane of it has arrived.</summary>
    public IReadOnlyList<CoopHangarMessage> Hangar
    {
        get
        {
            var planes = new List<CoopHangarMessage>(_hangar.Count);
            foreach (var plane in _hangar)
            {
                if (plane is not { } word)
                {
                    return Array.Empty<CoopHangarMessage>();
                }

                planes.Add(word);
            }

            return planes;
        }
    }

    /// <summary>Each seat's fit as the co-op host last launched it, by seat. A launch names every
    /// seat again, so an entry from an earlier flight is always overwritten before it is read.
    /// </summary>
    public IReadOnlyDictionary<int, CoopFit> SeatFits => _seatFits;

    /// <summary>Each seat's custom plane as the host last launched it, by seat, null for a stock
    /// seat. A launch names every seat again, as it does its fit.</summary>
    public IReadOnlyDictionary<int, NetPlaneBuild?> SeatBuilds => _seatBuilds;

    /// <summary>The Dogfight host's latest plane rules, or null while none has arrived.</summary>
    public LobbyPlaneRulesMessage? PlaneRules { get; private set; }

    /// <summary>The plane rules this end hands out as a Dogfight host, null on a guest and in co-op.</summary>
    public LobbyPlaneRulesMessage? HostRules { get; set; }

    /// <summary>The peer <see cref="PlaneRules"/> came from.</summary>
    public int RulesFrom { get; private set; } = NetSession.NoPeer;

    /// <summary>The paint jobs crossing this lobby.</summary>
    public NetPaintShare Paint => _paint;

    /// <summary>The campaign wingman's aeroplane as the co-op host last launched it, or null while
    /// no host has named one. Every launch names it again before its opener.</summary>
    public CoopWingmanMessage? Wingman { get; private set; }

    /// <summary>The co-op host's latest career sortie, or null while none has arrived. A career launch
    /// names it again, under its own round, before its opener.</summary>
    public CoopCareerMessage? Career { get; private set; }

    /// <summary>The co-op host's latest career sortie draft (<see cref="CoopCareerKind.Draft"/>), or null while none has arrived.</summary>
    public CoopCareerMessage? CareerDraft { get; private set; }

    /// <summary>The co-op host's career as it last saved it (<see cref="CoopCareerKind.Saved"/>), or null while none has arrived.</summary>
    public CoopCareerMessage? CareerSaved { get; private set; }

    /// <summary>The own decals the co-op host's career words name, by key, as they arrived ahead of the words.</summary>
    public IReadOnlyDictionary<string, byte[]> CareerPictures => _decals.Career;

    /// <summary>The co-op host's last debrief (<see cref="CoopCareerKind.Debrief"/>), under the round it was sent in; null while none has arrived.</summary>
    public CoopCareerMessage? CareerDebrief { get; private set; }

    /// <summary>Each guest's latest career pick (<see cref="CoopCareerKind.Pick"/>) on this host, by peer.</summary>
    public IReadOnlyDictionary<int, CoopCareerMessage> CareerPicks => _careerPicks;

    /// <summary>The co-op host's persist log as its latest launch named it, one state per chapter and
    /// node. A launch's opening word drops the earlier launch's whole log, whatever profile flew it.
    /// </summary>
    public IReadOnlyCollection<CoopPersistMessage> Persisted => _persisted.Values;

    /// <summary>The co-op host's latest film word, a start or an end, or null while none has
    /// arrived.</summary>
    public CoopFilmMessage? Film { get; private set; }

    /// <summary>The Dogfight host's latest Mission Options, or null while none has arrived.</summary>
    public DogfightOptionsMessage? DogfightOptions { get; private set; }

    /// <summary>The Dogfight host's latest player list, or null while none has arrived.</summary>
    public DogfightRosterMessage? DogfightRoster { get; private set; }

    /// <summary>The Dogfight host's latest team list, or null while none has arrived.</summary>
    public LobbyTeamsMessage? Teams { get; private set; }

    /// <summary>The Stunt Race host's latest course, or null while none has arrived and once the
    /// host's word is that it flies the Danger Zones.</summary>
    public LobbyCourseMessage? LobbyCourse { get; private set; }

    /// <summary>The advert this end hands out, or null while it hands out none.</summary>
    public SessionAdvertMessage? Advertising => _advertising;

    /// <summary>The callsign this machine's player flies under, which a host's roster names its own
    /// first seat by. Empty for a player with none, whose seat then takes its player tag. It is
    /// not the advert's name, which is the game's.</summary>
    public string LocalCallsign { get; set; } = "";

    /// <summary>The pilot voice this machine's player chose, in the pick's form, 0 for none. A
    /// Dogfight host's own first seat speaks in it.</summary>
    public byte LocalVoice { get; set; }

    /// <summary>Payloads waiting for a listener. A guest's first held payload is the host's join
    /// answer, which is how a guest board learns that the host has launched.</summary>
    public int Held => _held.Count;

    /// <summary>How many times a peer came or went, or a payload was kept here. A bound session's
    /// own traffic and a dropped payload do not count, so a board repaints on news alone.</summary>
    public int Changes { get; private set; }

    /// <summary>Whether a session has bound this lobby.</summary>
    public bool Bound => _listener != null;

    /// <summary>Whether the co-op host opened another flight while a session was bound here. That
    /// session then hears nothing more, and what arrives is held for the next bind. The mark stands
    /// until that bind, however often the carrier is unbound meanwhile.</summary>
    public bool FlightOver => _flightOver;

    /// <inheritdoc/>
    public int LocalPeer => _inner.LocalPeer;

    /// <summary>The peers a bound session flies with: those present when it bound and still
    /// connected. Every connected peer while nothing is bound. A peer arriving mid-flight waits
    /// here with the advert, since no guest joins a mission in flight.</summary>
    public IReadOnlyList<int> Peers => _listener != null ? _bound : AllPeers;

    /// <summary>Every connected peer, a bound session's or not: the count a host's advert reads. A
    /// peer on <see cref="Clashing"/>, <see cref="AwaitingPassword"/> or <see cref="TurnedAway"/>
    /// is left out.</summary>
    public IReadOnlyList<int> AllPeers
    {
        get
        {
            var peers = _inner.Peers;
            if (_clashing.Count == 0 && _waiting.Count == 0 && _turnedAway.Count == 0)
            {
                return peers;
            }

            var playing = new List<int>(peers.Count);
            for (int i = 0; i < peers.Count; i++)
            {
                if (!Outside(peers[i]))
                {
                    playing.Add(peers[i]);
                }
            }

            return playing;
        }
    }

    /// <summary>The version <paramref name="peer"/> named on connect. False while it has named
    /// none.</summary>
    public bool TryVersionOf(int peer, out NetBuildVersion version) => _heard.TryGetValue(peer, out version);

    /// <summary>The guests' career requests (<see cref="CoopCareerKind.Request"/>) this host has heard and not yet taken, each
    /// with its peer, in arrival order. Taking them empties the queue; with none queued it allocates nothing.</summary>
    public IReadOnlyList<(int Peer, CoopCareerMessage Word)> TakeCareerRequests()
    {
        if (_careerRequests.Count == 0)
        {
            return Array.Empty<(int, CoopCareerMessage)>();
        }

        var requests = _careerRequests.ToArray();
        _careerRequests.Clear();
        return requests;
    }

    /// <summary>How many seats <paramref name="peer"/>'s latest picks ask for: its first, and one
    /// more for each pick that says another follows. A peer that has picked nothing asks one.</summary>
    public int SeatsWanted(int peer)
    {
        if (!_seatPicks.TryGetValue(peer, out var picks))
        {
            return 1;
        }

        int seats = 1;
        while (seats <= CoopPickMessage.MaxLocal && picks[seats - 1] is { More: true })
        {
            seats++;
        }

        return seats;
    }

    /// <summary>The latest pick <paramref name="peer"/> sent for its seat <paramref name="local"/>,
    /// counted from 0 among its own, or null while none has arrived.</summary>
    public CoopPickMessage? PickAt(int peer, int local) =>
        _seatPicks.TryGetValue(peer, out var picks) && local >= 0 && local < picks.Length ? picks[local] : null;

    /// <summary>The custom plane <paramref name="peer"/> picked for its seat <paramref name="local"/>,
    /// counted from 0 among its own, or null for a stock pick.</summary>
    public NetPlaneBuild? BuildAt(int peer, int local) =>
        _pickBuilds.TryGetValue(peer, out var builds) && local >= 0 && local < builds.Length ? builds[local] : null;

    /// <summary>The paint jobs the planes <paramref name="peer"/> picked wear, by hash.</summary>
    public IReadOnlyList<string> PaintOf(int peer) => _pickBuilds.TryGetValue(peer, out var builds)
        ? builds.Select(b => b?.PaintJob).OfType<string>().ToList() : Array.Empty<string>();

    /// <summary>Hands <paramref name="advert"/> to every peer now and to every peer that connects
    /// later. Sent only when it differs from the last one, so a board may call this every frame.
    /// </summary>
    public void Advertise(SessionAdvertMessage advert)
    {
        if (_advertising == advert)
        {
            return;
        }

        _advertising = advert;
        var peers = _inner.Peers;
        for (int i = 0; i < peers.Count; i++)
        {
            SendAdvert(peers[i]);
        }
    }

    /// <inheritdoc/>
    public void Bind(INetTransportListener listener)
    {
        if (_listener != null)
        {
            throw new InvalidOperationException("a lobby hands its carrier to one session at a time");
        }

        _listener = listener ?? throw new ArgumentNullException(nameof(listener));
        _boundFlow = Flow;
        _flightOver = false;
        _startCalledOff = false;
        _paint.InFlight = false;
        _bound.Clear();
        _bound.AddRange(AllPeers);
        foreach (int peer in new List<int>(_bound))
        {
            listener.OnPeerConnected(peer);
        }

        var held = _held.ToArray();
        _held.Clear();
        foreach (var (peer, channel, bytes) in held)
        {
            listener.OnPayload(peer, channel, bytes);
        }
    }

    /// <summary>Takes the carrier back from the session that bound it, so the next flight can bind
    /// it again. What was held for the old session is dropped with it. What arrived after the host
    /// opened another flight is kept, since it is that flight's opener.</summary>
    public void Unbind()
    {
        _listener = null;
        _paint.InFlight = false;
        _bound.Clear();
        if (!_flightOver)
        {
            _held.Clear();
        }

        // ⚠ The mark outlives this unbind, since a freed session unbinds and its door unbinds again.
        // Were it cleared here, that second unbind would drop the opener. The next bind clears it.
        _boundFlow = null;
    }

    /// <summary>Unbinds only when <paramref name="listener"/> is the session bound here. A session
    /// being freed calls this, so a carrier a door already took back is left alone.</summary>
    public void Release(INetTransportListener listener)
    {
        if (_listener != null && ReferenceEquals(_listener, listener))
        {
            Unbind();
        }
    }

    /// <summary>Hands over every chat line that arrived since the last call, with the peer that
    /// sent it, and forgets them.</summary>
    public IReadOnlyList<(int Peer, LobbyChatMessage Line)> TakeChat()
    {
        if (_chat.Count == 0)
        {
            return Array.Empty<(int, LobbyChatMessage)>();
        }

        var lines = _chat.ToArray();
        _chat.Clear();
        return lines;
    }

    /// <summary>Hands over every team action a guest asked since the last call, with the peer that
    /// asked it, and forgets them. Only a host acts on them.</summary>
    public IReadOnlyList<(int Peer, LobbyTeamActionMessage Action)> TakeTeamActions()
    {
        if (_teamActions.Count == 0)
        {
            return Array.Empty<(int, LobbyTeamActionMessage)>();
        }

        var actions = _teamActions.ToArray();
        _teamActions.Clear();
        return actions;
    }

    /// <summary>A host called its held start off. Until the next session binds, no start word is
    /// held for it. An older build never hears a call-off. Its loaded word carries no cancel mark,
    /// and drops that guest's link, which sends it down its lost-link path.</summary>
    public void CallOffStart() => _startCalledOff = true;

    /// <summary>Drops every held payload. A guest does this whenever the host names a board. What
    /// trails in from a flight that ended is not the next flight's join answer.</summary>
    public void DropHeld() => _held.Clear();

    /// <inheritdoc/>
    public void Send(int peer, ReadOnlySpan<byte> payload, NetReliability reliability, int channel = 0)
    {
        if (!_flightOver)
        {
            LiftAtStart(peer, payload);
            _inner.Send(peer, payload, reliability, channel);
        }
    }

    /// <summary>Sends one lobby message to <paramref name="peer"/>, outside any session.</summary>
    /// <typeparam name="T">The message being sent.</typeparam>
    public void Tell<T>(int peer, in T message, int channel = NetChannels.Events)
        where T : struct, INetMessage<T>
    {
        int length = message.Write(_scratch);
        _inner.Send(peer, _scratch.AsSpan(0, length), T.Reliability, channel);
    }

    /// <summary>Sends <paramref name="build"/> under <paramref name="seat"/> to <paramref name="peer"/>,
    /// each custom decal's parts and its paint job's hash first, so the build arrives wearing them.</summary>
    public void TellBuild(int peer, byte seat, NetPlaneBuild? build)
    {
        for (int slot = 0; build != null && slot < NetPlaneBuild.PaintSlots; slot++)
        {
            if (build.CustomDecals[slot] is { } pixels)
            {
                foreach (var part in PlaneDecalMessage.For(seat, slot, pixels))
                {
                    Tell(peer, part);
                }
            }
        }

        string? paint = _paint.Tells(peer) ? build?.PaintJob : null;
        if (paint != null)
        {
            Tell(peer, new PlanePaintMessage(seat, paint));
        }

        // A guest offers a job only once the host heard which seat wears it, or the host drops the offer.
        if (PlaneBuildMessage.LocalOf(seat) is >= 0 and var local)
        {
            _paint.Wear(local, paint);
        }

        Tell(peer, new PlaneBuildMessage(seat, build));
    }

    /// <inheritdoc/>
    public void Disconnect(int peer) => _inner.Disconnect(peer);

    /// <inheritdoc/>
    public void Step(double dt)
    {
        _inner.Step(dt);
        foreach (int peer in _deafToCallOff)
        {
            _inner.Disconnect(peer);
        }

        _deafToCallOff.Clear();
        foreach (int peer in new List<int>(_waiting.Keys))
        {
            double waited = _waiting[peer] + dt;
            _waiting[peer] = waited;
            if (waited >= PasswordWaitSeconds)
            {
                TurnAway(peer, NetCloseReason.WrongPassword);
            }
        }

        _paint.Step(dt);
    }

    /// <summary>The address <paramref name="peer"/> reached this end from, or null when the carrier
    /// does not name one.</summary>
    public string? AddressOf(int peer) => (_inner as INetPeerAddress)?.AddressOf(peer);

    /// <summary>Turns <paramref name="peer"/> away as booted and bans the address it connected
    /// from, so a later connection from there is turned away too until this lobby closes. False
    /// when the carrier names no address, and the peer's return then cannot be refused.</summary>
    public bool Boot(int peer)
    {
        string? address = AddressOf(peer);
        if (address != null)
        {
            _banned.Add(address);
        }

        TurnAway(peer, NetCloseReason.Booted);
        return address != null;
    }

    /// <summary>Whether a connection from <paramref name="address"/> is turned away.</summary>
    public bool IsBanned(string address) => _banned.Contains(address ?? "");

    /// <summary>Turns <paramref name="peer"/> away for <paramref name="why"/>: Booted, WrongPassword
    /// or Full. It leaves every peer list at once, as a clashing one does, while the carrier's
    /// hang-up may land steps later. The door sends it the close notice and hangs up.</summary>
    public void TurnAway(int peer, NetCloseReason why)
    {
        _waiting.Remove(peer);
        if (Outside(peer))
        {
            return;
        }

        _turnedAway.Add((peer, why));
        _held.RemoveAll(held => held.Peer == peer);
        ForgetPicks(peer);
        Changes++;
        if (_listener != null && _bound.Remove(peer))
        {
            _listener.OnPeerDisconnected(peer);
        }
    }

    /// <inheritdoc/>
    public void OnPeerConnected(int peer)
    {
        // The version goes first, then the advert, so a guest names the session before the join
        // answer lands. Nothing more: a bound session's field was fixed when it bound, so a
        // newcomer never reaches it. An unbound lobby announces every peer when a session binds.
        Tell(peer, new BuildVersionMessage(_version));
        SendAdvert(peer);
        if (Mods.Mods.Count > 0)
        {
            Tell(peer, new ModSetMessage(Mods));
        }

        Changes++;

        // A banned address is refused before its password is asked, so the right password does
        // not buy a booted player back in.
        if (AddressOf(peer) is { } address && _banned.Contains(address))
        {
            TurnAway(peer, NetCloseReason.Booted);
        }
        else if (AsksPassword)
        {
            _waiting[peer] = 0.0;
        }
    }

    /// <inheritdoc/>
    public void OnPeerDisconnected(int peer)
    {
        Changes++;
        _heard.Remove(peer);
        _clashing.Remove(peer);
        _waiting.Remove(peer);
        _turnedAway.RemoveAll(away => away.Peer == peer);
        _answered.Remove(peer);
        _held.RemoveAll(held => held.Peer == peer);
        ForgetPicks(peer);
        _unpicked.Remove(peer);
        _unstarted.Remove(peer);
        _teamActions.RemoveAll(asked => asked.Peer == peer);
        if (_listener != null && _bound.Remove(peer))
        {
            _listener.OnPeerDisconnected(peer);
        }
    }

    /// <summary>A co-op host's restart: every guest's flight payloads are dropped until that guest
    /// picks under the new round. From then its unreliable ones are dropped until the host's start word
    /// goes to it. What its old session sent meanwhile never reaches the new one.</summary>
    public void AwaitPicks()
    {
        _unpicked.Clear();
        _unpicked.AddRange(AllPeers);
        _unstarted.UnionWith(_unpicked);
        _held.Clear();
    }

    /// <inheritdoc/>
    public void OnPayload(int peer, int channel, ReadOnlySpan<byte> payload)
    {
        if (Keep(peer, channel, payload))
        {
            Changes++;
        }
    }

    /// <summary>Tells <paramref name="peer"/> why it is being sent away, with this end's version and
    /// the one the peer named. The caller still hangs up; the notice only lets the guest's board
    /// name the reason.</summary>
    public void Farewell(int peer, NetCloseReason reason)
    {
        _heard.TryGetValue(peer, out var theirs);
        Tell(peer, new SessionClosedMessage(reason, _version, theirs));
    }

    /// <summary>Closes the carrier underneath, when it is one that can be closed.</summary>
    public void Dispose()
    {
        _held.Clear();
        (_inner as IDisposable)?.Dispose();
    }

    // Whether a restart drops this payload until the start word: every known type not sent reliably. A clock
    // question or answer passes. One is asked while the start is held, and an old one is told by its own stamp.
    private static bool DroppedUntilStart(ReadOnlySpan<byte> payload) =>
        NetMessage.TryReadHeader(payload, out var type, out _) && type != NetMessageType.ClockPing
        && Enum.IsDefined(type) && NetMessage.ReliabilityOf(type) != NetReliability.Reliable;

    // Takes one payload into the lobby's state, and says whether it was kept here. A payload passed
    // to a bound session, or dropped, is not.
    private bool Keep(int peer, int channel, ReadOnlySpan<byte> payload)
    {
        // ⚠ A guest that speaks a host's word could end the host's flight or grow its tables. The
        // host's own words go out through Tell and never come back here.
        if (_hosting && NetMessage.TryReadHeader(payload, out var type, out _) && HostWords.Contains(type))
        {
            return false;
        }

        if (BuildVersionMessage.TryRead(payload, out var named))
        {
            Heard(peer, named.Version);
            return true;
        }

        // A refused guest reads why it was refused, so a close notice is taken from any peer.
        if (SessionClosedMessage.TryRead(payload, out var closed))
        {
            Closed = closed;
            return true;
        }

        // The password step is read from a peer not yet admitted, since it is what admits it.
        if (JoinPasswordMessage.TryRead(payload, out var answer))
        {
            TakePassword(peer, answer);
            return true;
        }

        if (Outside(peer))
        {
            return false;
        }

        if (ModSetMessage.TryRead(payload, out var mods))
        {
            if (!_hosting)
            {
                Mods = mods.Set;
            }

            return true;
        }

        if (SessionAdvertMessage.TryRead(payload, out var advert))
        {
            Advert = advert;
            if (advert.Password && _joinPassword != null && _answered.Add(peer))
            {
                Tell(peer, new JoinPasswordMessage(false, _joinPassword));
            }

            return true;
        }

        if (CoopFlowMessage.TryRead(payload, out var flow))
        {
            Flow = flow;
            Flows++;
            // A flight under a new round is the host's restart. The ending of a flight names a
            // board instead, and a bound session still hears that flight's tail.
            if (_listener != null && _boundFlow is { Screen: NetCoopScreen.InMission } under
                && flow.Screen == NetCoopScreen.InMission && flow.Epoch != under.Epoch)
            {
                _flightOver = true;
                _unstarted.Add(peer);
            }

            return true;
        }

        if (CoopHangarMessage.TryRead(payload, out var hangar))
        {
            // Each word names the hangar's size, so one from a smaller hangar drops the planes past it.
            while (_hangar.Count > hangar.Count)
            {
                _hangar.RemoveAt(_hangar.Count - 1);
            }

            while (_hangar.Count < hangar.Count)
            {
                _hangar.Add(null);
            }

            if (hangar.Index < _hangar.Count)
            {
                _hangar[hangar.Index] = hangar;
            }

            return true;
        }

        if (CoopPickMessage.TryRead(payload, out var pick))
        {
            // A guest picks only on a board, so whatever it sent before is a flight's that ended.
            TakePick(peer, pick);
            _held.RemoveAll(held => held.Peer == peer);
            _unpicked.Remove(peer);
            return true;
        }

        if (_paint.Take(peer, payload))
        {
            return false;
        }

        if (PlaneBuildMessage.TryRead(payload, out var built))
        {
            TakeBuild(peer, built);
            return true;
        }

        // ⚠ A host files a guest's parts under that guest's own seat bytes alone. Any other byte would
        // let one guest hold up to 256 seats' decals here.
        if (PlaneDecalMessage.TryRead(payload, out var decal))
        {
            if (!_hosting || PlaneBuildMessage.LocalOf(decal.Seat) >= 0)
            {
                _decals.Take(peer, decal);
            }

            return true;
        }

        // A guest's career pick is a pick too, heard before the host's own words wait on one.
        if (CoopCareerMessage.TryRead(payload, out var career))
        {
            if (career.Kind == CoopCareerKind.Pick)
            {
                if (_hosting)
                {
                    _careerPicks[peer] = career;
                }
            }
            else if (career.Kind == CoopCareerKind.Request)
            {
                // A host that takes none for a while, off the logbook, keeps the oldest; a guest presses one at a time.
                if (_hosting && _careerRequests.Count < MaxCareerRequests)
                {
                    _careerRequests.Add((peer, career));
                }
            }
            else if (_hosting)
            {
                return false;
            }
            else if (career.Kind == CoopCareerKind.Draft)
            {
                CareerDraft = career;
            }
            else if (career.Kind == CoopCareerKind.Saved)
            {
                CareerSaved = career;
            }
            else if (career.Kind == CoopCareerKind.Debrief)
            {
                CareerDebrief = career;
            }
            else if (!_unpicked.Contains(peer))
            {
                Career = career;
            }

            return true;
        }

        LiftAtStart(peer, payload);
        if (_unpicked.Contains(peer) || (_unstarted.Contains(peer) && DroppedUntilStart(payload)))
        {
            return false;
        }

        if (CoopSeatFitMessage.TryRead(payload, out var seatFit))
        {
            _seatFits[seatFit.Seat] = seatFit.Fit;
            return true;
        }

        if (CoopWingmanMessage.TryRead(payload, out var wingman))
        {
            Wingman = wingman;
            return true;
        }

        if (CoopPersistMessage.TryRead(payload, out var persisted))
        {
            if (persisted.Opens)
            {
                _persisted.Clear();
            }

            if (persisted.Node != CoopPersistMessage.NoNode)
            {
                _persisted[(persisted.Chapter, persisted.Node)] = persisted with { Opens = false };
            }

            return true;
        }

        if (CoopFilmMessage.TryRead(payload, out var film))
        {
            Film = film;
            return true;
        }

        if (TakeDogfight(peer, payload))
        {
            return true;
        }

        if (_listener != null && !_flightOver)
        {
            if (_bound.Contains(peer))
            {
                _listener.OnPayload(peer, channel, payload);
            }

            return false;
        }

        // Dropped once this step is through, since a carrier delivers from inside its own step.
        if (_startCalledOff && StartGateMessage.TryRead(payload, out var word))
        {
            if (word.Word == NetStartWord.Loaded && !word.AnswersCancel && !_deafToCallOff.Contains(peer))
            {
                _deafToCallOff.Add(peer);
            }

            return true;
        }

        // Past the depth the oldest goes. A lobby nobody ever binds must not grow without bound.
        if (_held.Count >= HeldPayloads)
        {
            _held.RemoveAt(0);
        }

        _held.Add((peer, channel, payload.ToArray()));
        return true;
    }

    // The host's start word to or from a peer opens its unreliable stream. The host sends one to every
    // guest it flies with, a guest that never said it had loaded included.
    private void LiftAtStart(int peer, ReadOnlySpan<byte> payload)
    {
        if (_unstarted.Contains(peer) && StartGateMessage.TryRead(payload, out var word) && word.Word == NetStartWord.Start)
        {
            _unstarted.Remove(peer);
        }
    }

    // The Dogfight lobby's seven messages. A chat or team action inbox past the held depth drops its
    // oldest entry, so a lobby nobody reads cannot grow without bound.
    private bool TakeDogfight(int peer, ReadOnlySpan<byte> payload)
    {
        if (DogfightOptionsMessage.TryRead(payload, out var options))
        {
            DogfightOptions = options;
            return true;
        }

        // A host never reaches here with a course (Keep drops a host's word from a guest). A guest
        // takes its course from its host alone, the one end it is linked to.
        if (LobbyCourseMessage.TryRead(payload, out var course))
        {
            LobbyCourse = course.IsNone ? null : course;
            return true;
        }

        if (LobbyTeamsMessage.TryRead(payload, out var teams))
        {
            Teams = teams;
            return true;
        }

        if (LobbyTeamActionMessage.TryRead(payload, out var action))
        {
            if (_teamActions.Count >= HeldPayloads)
            {
                _teamActions.RemoveAt(0);
            }

            _teamActions.Add((peer, action));
            return true;
        }

        if (DogfightRosterMessage.TryRead(payload, out var roster))
        {
            DogfightRoster = roster;
            return true;
        }

        if (LobbyPlaneRulesMessage.TryRead(payload, out var rules))
        {
            PlaneRules = rules;
            RulesFrom = peer;
            return true;
        }

        if (!LobbyChatMessage.TryRead(payload, out var line))
        {
            return false;
        }

        _chat.EnqueueDroppingOldest((peer, line), HeldPayloads);
        return true;
    }

    // Whether a connected peer stands off every peer list: a clashing build, one not yet admitted,
    // or one turned away.
    private bool Outside(int peer)
    {
        if (_clashing.Contains(peer) || _waiting.ContainsKey(peer))
        {
            return true;
        }

        foreach (var (away, _) in _turnedAway)
        {
            if (away == peer)
            {
                return true;
            }
        }

        return false;
    }

    // ⚠ Compared on the host alone and ordinally. A guest's word that it is admitted is never read
    // as its admission, so no guest can let itself in.
    private void TakePassword(int peer, JoinPasswordMessage answer)
    {
        if (answer.Admitted)
        {
            Admitted = true;
            return;
        }

        if (!_waiting.ContainsKey(peer))
        {
            return;
        }

        if (string.Equals(answer.Password, _hostPassword, StringComparison.Ordinal))
        {
            _waiting.Remove(peer);
            Tell(peer, new JoinPasswordMessage(true, ""));
            return;
        }

        TurnAway(peer, NetCloseReason.WrongPassword);
    }

    // A peer that clashes leaves the peer lists at once, and the bound session with it. What it
    // sent before is dropped, since none of it was meant for a build of this version.
    private void Heard(int peer, NetBuildVersion version)
    {
        _heard[peer] = version;
        if (version.PlaysWith(_version) || _clashing.Contains(peer))
        {
            return;
        }

        _clashing.Add(peer);
        _held.RemoveAll(held => held.Peer == peer);
        ForgetPicks(peer);
        if (_listener != null && _bound.Remove(peer))
        {
            _listener.OnPeerDisconnected(peer);
        }
    }

    // A pick is kept by peer and by its seat among that peer's own. The first seat's is also the
    // peer's pick every one-seat reader takes.
    private void TakePick(int peer, CoopPickMessage pick)
    {
        if (!_seatPicks.TryGetValue(peer, out var picks))
        {
            picks = new CoopPickMessage?[CoopPickMessage.MaxLocal + 1];
            _seatPicks[peer] = picks;
        }

        int local = Math.Min((int)pick.Local, CoopPickMessage.MaxLocal);
        picks[local] = pick;
        if (local == 0)
        {
            _picks[peer] = pick;
        }
    }

    private void ForgetPicks(int peer)
    {
        _picks.Remove(peer);
        _seatPicks.Remove(peer);
        _careerPicks.Remove(peer);
        _careerRequests.RemoveAll(r => r.Peer == peer);
        _pickBuilds.Remove(peer);
        _decals.Forget(peer);
        _paint.Forget(peer);
    }

    // A guest's own build goes with its seat's pick, by peer and place. A host's build names a seat
    // of its launch.
    private void TakeBuild(int peer, PlaneBuildMessage built)
    {
        if (built.Build is { } build)
        {
            _decals.Dress(peer, built.Seat, build);
            build.PaintJob = _paint.NameOf(peer, built.Seat);
        }

        int local = PlaneBuildMessage.LocalOf(built.Seat);
        if (local < 0)
        {
            _seatBuilds[built.Seat] = built.Build;
            return;
        }

        if (!_pickBuilds.TryGetValue(peer, out var builds))
        {
            builds = new NetPlaneBuild?[CoopPickMessage.MaxLocal + 1];
            _pickBuilds[peer] = builds;
        }

        builds[local] = built.Build;
    }

    private void SendAdvert(int peer)
    {
        if (_advertising is { } advert)
        {
            Tell(peer, advert);
        }
    }
}
