using System.Collections.Generic;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Spec;
using CSVM.UI.Menu;
using CSVM.Utils;
using Godot;

namespace CSVM.Launch;

/// <summary>
/// The multiplayer door and the wire a flight carries across the launcher's sessions. It builds
/// the door the menu host registers and opens the command line's socket on a headless run. A menu
/// launch's wire it takes with the field <see cref="SeatFields"/> builds. In flight it steps
/// the door, and at the end it hands the wire back to the door or closes it. The launcher reads
/// the session's network context off it and routes the two exits it asks for. Module notes:
/// docs/architecture/Launch.md.
/// </summary>
internal sealed class NetFlight
{
    // How long a --net-host/--net-join launch waits at the socket for the other end before it
    // gives up and flies alone. Wall seconds, because ENet is on the wall clock. Long enough for
    // a second process to reach its own launch, short enough to bound a scripted run. TUNE.
    private const double NetLinkWaitSeconds = 30.0;

    // The launcher's two exits, which a flight's upkeep takes when the other end ends it.
    private readonly System.Action<MenuReturnDestination> _returnToMenu;
    private readonly System.Action _exitSession;

    // The open wire the last launch carried, which end of it this machine is, and, on a host,
    // the field the door saw. Null on every local launch.
    private Net.INetTransport? _wire;
    private Net.NetSeat[]? _roster;
    private bool _isHost;

    // Whether the flight under way is a co-op campaign's, whose door keeps stepping in flight.
    private bool _coopFlight;

    // Whether the flight under way came out of the Dogfight lobby, whose seats carry picked fits.
    private bool _lobbyFlight;

    // Set by a lobby flight landing on its lobby, so the door keeps the wire for it.
    private bool _keepLobby;

    // Set by a guest leaving its held start, so the door gives the wire up even in co-op.
    private bool _leaving;

    // A host's fit and custom plane for each seat, by seat, as its launch told the guests. A
    // guest reads its host's word off the door instead.
    private Net.CoopFit[] _seatFits = System.Array.Empty<Net.CoopFit>();
    private Net.NetPlaneBuild?[] _seatBuilds = System.Array.Empty<Net.NetPlaneBuild?>();
    private StockLoadouts? _stock;

    // A co-op career flight's sortie, whose seats give every human seat its plane, build and loads on
    // both ends. Null on every other flight.
    private Session.Career.CareerCoopWord? _career;

    // A co-op career air race's bots, its AI wingmen and rivals, seated after the guests again on a restart. Empty otherwise.
    private IReadOnlyList<Net.SeatedBot> _raceBots = System.Array.Empty<Net.SeatedBot>();

    /// <summary>A flight's network state over the launcher's two exits, the menu at a destination
    /// and the session's own exit.</summary>
    public NetFlight(System.Action<MenuReturnDestination> returnToMenu, System.Action exitSession)
    {
        _returnToMenu = returnToMenu;
        _exitSession = exitSession;
    }

    /// <summary>The landing of a start or a game the host called off: the lobby itself, with its
    /// players, teams and planes. Its last scores stay standing.</summary>
    public static LobbyReturn CalledOff => new(System.Array.Empty<DogfightScore>(), Cancelled: true);

    /// <summary>Whether the flight under way came out of the Dogfight lobby with a pilot on a team,
    /// which picks the load screen's team dialog.</summary>
    public bool TeamedLobbyFlight => _lobbyFlight && Door?.Dogfight is { Teamed: true };

    /// <summary>The seat roster the next session flies, null for none. Internal for career-air-race.</summary>
    internal IReadOnlyList<Net.NetSeat>? Roster => _roster;

    // The multiplayer door, held here as well as on the menu host because the socket it opens
    // outlives the board. Null until OpenDoor, and on a launch with no menu.
    private NetPlayFeature? Door { get; set; }
    /// <summary>Whether a co-op guest's flight is over. Its host named another board or restarted
    /// the mission, or the link to the host is gone and the door has failed.</summary>
    public static bool CoopGuestFlightOver(NetPlayFeature door) => door.CoopFlightOver;

    /// <summary>A co-op host's restart, the door's half. The door takes the wire back from the
    /// flight that ends, then launches again under a new round. That round ends every guest's
    /// flight and holds the next opener for it. Null when the door will not launch.</summary>
    public static MenuNetLaunch? CoopRelaunch(NetPlayFeature door)
    {
        door.Reclaim();
        return door.IsCoopHost ? door.BuildLaunch() : null;
    }

    /// <summary>Where a finished lobby Dogfight or stunt race lands: its lobby's Game Scores. A
    /// match's seat is named by its callsign on <paramref name="seats"/>, the session's own roster,
    /// and a bot's line is marked. It is read while the session lives, before the lobby can move a
    /// seat. A launch with no roster names seats off the lobby's list at the launch. A race lands
    /// its board's own table. Null for any other flight, one left before its end, or a lobby no
    /// screen stood on.</summary>
    public static LobbyReturn? LobbyLanding(bool lobbyFlight, DogfightLobby? lobby, Flight.Modes.VersusMatch? match,
        IReadOnlyList<Net.NetSeat>? seats = null, Flight.Modes.StuntRace? race = null)
    {
        if (!lobbyFlight || lobby is not { Shown: true })
        {
            return null;
        }

        if (match is { Completed: true })
        {
            return new LobbyReturn(seats is { Count: > 0 }
                ? DogfightLobby.ScoresOf(match, seats)
                : DogfightLobby.ScoresOf(match, lobby.LaunchNames));
        }

        return RaceLanding(race) is { } table ? new LobbyReturn(System.Array.Empty<DogfightScore>(), table) : null;
    }

    /// <summary>A lobby game left before its end: whether it goes back to the lobby, landing on
    /// <see cref="CalledOff"/>. A host whose lobby a screen stands on calls the game off here. That
    /// sends the call-off to every guest and drops each one deaf to it
    /// (<see cref="SessionNet.CancelStart"/>). A guest answers whether it heard that; one leaving
    /// alone gives its wire up.</summary>
    public static bool CallGameOff(bool lobbyFlight, DogfightLobby? lobby, SessionNet wire) =>
        lobbyFlight && (wire.Link is { IsHost: true }
            ? lobby is { Shown: true } && wire.CancelStart()
            : wire.GameCalledOff);

    /// <summary>The landing <see cref="Landing(GameSession)"/> picks, off the flight's own lobby.
    /// ⚠ The ended game's Game Scores come first. A host calling off a match that already ended
    /// sends every machine to the lobby's first tab.</summary>
    public static LobbyReturn? Landing(bool lobbyFlight, DogfightLobby? lobby, GameSession session) =>
        LobbyLanding(lobbyFlight, lobby, session.Dogfight?.Match, session.NetSeats, session.RaceDirector?.Race)
            ?? (CallGameOff(lobbyFlight, lobby, session.Wire) ? CalledOff : null);

    /// <summary>Whether a lobby flight's match ends on Game Scores rather than on a results board.
    /// The host's presentation decides for every machine. A host lands when a lobby screen stands on
    /// its lobby, and a guest when its host's options say so.</summary>
    public static bool LandsOnScores(bool isHost, DogfightLobby? lobby) =>
        lobby != null && (isHost ? lobby.Shown : lobby.Options.HostLandsOnScores);

    /// <summary>An ended stunt race's table as the lobby's Game Scores draws it, a pilot who left
    /// marked; null for no race or one still running.</summary>
    public static IReadOnlyList<RaceTableRow>? RaceLanding(Flight.Modes.StuntRace? race) =>
        race is { Ended: true } ? UI.Menu.Original.OriginalRaceTable.Rows(race.Standings(), race.ZoneCount, race.Laps) : null;

    /// <summary>Whether a lobby Dogfight guest's host left its flight. The door, stepped in
    /// flight, has failed on a close notice or a lost link.</summary>
    public static bool VersusGuestFlightOver(NetPlayFeature door) =>
        door.Stage == NetDoorStage.Failed;

    /// <summary>The door's half of a network flight's end. A co-op door, or a lobby flight that
    /// lands on its lobby, takes <paramref name="wire"/> back, unless a guest is
    /// <paramref name="leaving"/> its held start. A host otherwise closes through its door, which
    /// tells every guest first. Anything else disposes the wire and shuts the door.</summary>
    public static void EndNetWire(NetPlayFeature? door, Net.INetTransport wire, bool keepLobby, bool leaving = false)
    {
        if (!leaving && door != null && (door.IsCoopHost || door.IsCoopGuest || keepLobby) && door.Reclaim())
        {
            return;
        }

        // ⚠ Do not dispose a host's wire here. The door's close sends every guest the close notice
        // first; a bare dispose leaves a guest flying on until its link drops.
        if (door is { IsHost: true } && door.Reclaim())
        {
            Log.Info("core", $"net: left the flight as host, telling {door.Peers} guest(s) the session closed");
            door.Close();
            return;
        }

        if (wire is System.IDisposable open)
        {
            open.Dispose();
        }

        // A door that failed keeps its fault, which the games list then names.
        if (door is { Stage: not NetDoorStage.Failed } shut)
        {
            shut.Close();
        }
    }

    /// <summary>Builds the multiplayer door the menu host registers. The carrier and the router
    /// arrive as delegates, which keeps the feature and every board over it clear of the socket
    /// and the engine. Which carrier they open is <c>Net/NetCarrier.cs</c>'s.</summary>
    public NetPlayFeature OpenDoor(SessionSpec spec)
    {
        var version = Net.NetBuildVersion.Parse(BuildVersion.Current);
        var master = MasterServer(spec);
        Door = new NetPlayFeature(
            (port, guests, bind) => Net.NetCarrier.HostListed(port, guests, bind, master == null ? null : () => MasterServerLink.Open(master)),
            (address, port) => Net.NetCarrier.Join(address, port),
            new Net.RouterAccess(
                Net.NetCarrier.PortMap,
                Net.NetCarrier.PortUnmap,
                // The pinhole opens for the stable address, the one the IPv6 socket binds and the
                // board shows. A temporary address would rotate away from under the router's rule.
                Net.NetCarrier.Pinhole(HostAddress.StableGlobalIPv6),
                Net.NetCarrier.PinholeClose),
            Net.NetCarrier.Lan)
        {
            Version = version,
            Lan = { Networks = LocalNetworks.Ipv4 },
            Reach =
            {
                StableIpv6 = Net.NetCarrier.StableIpv6,
                LanIpv4 = Net.NetCarrier.LanIpv4,
                CopyText = DisplayServer.ClipboardSet,
            },
            Internet =
            {
                Master = master == null ? null : new Net.MasterDirectory(cancel => MasterServerLink.FetchGames(master, cancel)),
                OpenCode = master == null ? null : code => Net.NetCarrier.JoinCode(() => MasterServerLink.Open(master), code, version),
                WebRtcReady = Net.WebRtcTransport.Available,
            },
        };
        return Door;
    }

    /// <summary>The command line's own way onto a wire, for a scripted or headless run. It opens
    /// the socket, waits for the other end on the WALL clock, and leaves the fields a menu launch
    /// leaves. A socket that will not open leaves the launch local, with the reason logged. A
    /// smoke that flies alone reads better than one that never starts.</summary>
    public void OpenCli(SessionSpec spec, Messages messages)
    {
        if (spec.Match.NetHostPort == null && spec.Match.NetJoin == null)
        {
            return;
        }

        try
        {
            if (spec.Match.NetHostPort is { } port)
            {
                _wire = Net.NetCarrier.Host(port, Net.NetSeats.MaxPlayers - 1, spec.Match.NetHostBind);
                _isHost = true;
            }
            else
            {
                var (address, joinPort) = MatchSpec.ParseJoin(spec.Match.NetJoin!, Net.NetPorts.Game);
                _wire = Net.NetCarrier.Join(address, joinPort);
                _isHost = false;
            }
        }
        catch (System.Exception e) when (e is System.InvalidOperationException or System.ArgumentException)
        {
            Log.Error("core", $"net: the command line's socket would not open: {e.Message}");
            _wire = null;
            return;
        }

        if (spec.Match.NetShape is { } shape)
        {
            _wire = Net.ShapedTransport.OnWallClock(_wire, shape);
            Log.Info("core", $"net: shaping this end's link both ways, {Net.ShapedTransport.Describe(shape)}, on top of the real link's own delay and loss");
        }

        AwaitCliLink(spec, messages);
    }

    /// <summary>A local Dogfight with bots flies a seat roster with no wire. The roster outlives a
    /// restart, and <see cref="Close"/> clears it. A launch on a wire keeps the field it has.
    /// A Random bot draws only a plane the course admits.</summary>
    public void SeatLocalField(SessionSpec spec, Messages messages, Flight.Modes.CourseLibrary courses) =>
        _roster = _wire == null ? SeatFields.LocalVersusField(spec.Aircraft, spec.Match, messages, SeatFields.CourseRules(spec.Kind, courses)) : _roster;

    /// <summary>A career air race's field (<see cref="Session.Career.CareerSorties.RaceSpec"/>): the local one with no wire, else
    /// the spec's bots after a co-op host's seats and its guests'.</summary>
    public void SeatRaceBots(SessionSpec spec, Messages messages, Flight.Modes.CourseLibrary courses)
    {
        if (_wire == null)
        {
            SeatLocalField(spec, messages, courses);
        }
        else if (_coopFlight && _isHost && _roster != null)
        {
            _raceBots = SeatFields.ResolveBots(spec.Match, _roster, messages, SeatFields.CourseRules(spec.Kind, courses));
            _roster = SeatFields.WithBots(_roster, _raceBots, _wire.LocalPeer);
        }
    }

    /// <summary>The wire a menu launch carried, kept for the session build. A host also builds the
    /// match's field here: the transport's peer list is the field, and only the door has seen it.
    /// A guest builds none, since the host's roster replaces it. A lobby host sends every seat's
    /// fit and custom plane to every guest before the session's opener.</summary>
    public void TakeLaunch(MenuNetLaunch? net, IReadOnlyList<string> planes, IReadOnlyList<LoadoutChoice?> fits,
        IReadOnlyList<Flight.Hangar.CustomPlaneDef?> customs, Messages messages, ZrdrSet zrdr)
    {
        _wire = net?.Transport;
        _isHost = net?.IsHost ?? false;
        _roster = null;
        _seatFits = System.Array.Empty<Net.CoopFit>();
        _seatBuilds = System.Array.Empty<Net.NetPlaneBuild?>();
        _lobbyFlight = _wire != null && Door is { Dogfight: not null };
        if (_wire == null || !_isHost)
        {
            return;
        }

        var rules = _lobbyFlight ? Door!.Dogfight!.Rules : (Net.NetPlaneRules?)null;
        System.Func<int, byte>? teamOf = _lobbyFlight ? Door!.Dogfight!.TeamOfPeer : null;
        var bots = _lobbyFlight ? Door!.Dogfight!.LaunchBots : System.Array.Empty<VsBotEntry>();
        var pool = bots.Count > 0 ? Session.Roster.BotSeats.CallsignPool(messages) : null;
        var mission = _lobbyFlight ? (DogfightMissionType)Door!.Dogfight!.Options.MissionType : DogfightMissionType.Deathmatch;
        var owners = _lobbyFlight ? Door!.Dogfight!.SeatOwners : null;
        var stock = _stock ??= StockLoadouts.Load();
        var botArms = bots.Count > 0 ? SeatFields.BotArmsUnder(rules, zrdr, messages, stock) : null;
        (_roster, _seatFits) = SeatFields.VersusLaunchField(_wire, planes, fits, stock, rules, teamOf,
            bots, pool, mission: mission, owners: owners, botArms: botArms);
        _seatBuilds = SeatFields.SeatBuildsFor(_roster, customs, _wire, rules);
        if (_lobbyFlight)
        {
            Door!.TellSeatFits(_seatFits);
            Door.TellSeatBuilds(_seatBuilds);
        }
    }

    /// <summary>A co-op campaign launch's wire. The host's roster is its own seats and then each
    /// guest the door seated, under its name. Every seat's fit and build, the campaign wingman's
    /// aeroplane and the persist log go to every guest before the session's opener. The wingman
    /// given here is the cabin's, when it kept one off its saved plane.
    /// </summary>
    public void TakeCoopLaunch(MenuNetLaunch? net, IReadOnlyList<string> planes,
        IReadOnlyList<LoadoutChoice?> fits, IReadOnlyList<Flight.Hangar.CustomPlaneDef?> customs, string profile,
        string? profilesDir, Net.CoopWingmanMessage? wingman)
    {
        _wire = net?.Transport;
        _isHost = net?.IsHost ?? false;
        _roster = null;
        _seatFits = System.Array.Empty<Net.CoopFit>();
        _seatBuilds = System.Array.Empty<Net.NetPlaneBuild?>();
        _coopFlight = _wire != null && Door is { IsCoopHost: true } or { IsCoopGuest: true };
        if (_wire == null || !_isHost || Door == null)
        {
            return;
        }

        (_roster, _seatFits) = SeatFields.CoopLaunchField(Door, _wire, planes, fits, _stock ??= StockLoadouts.Load());
        _seatBuilds = SeatFields.CoopSeatBuilds(_roster, customs, Door, _wire);
        Door.TellSeatFits(_seatFits);
        Door.TellSeatBuilds(_seatBuilds);
        Door.TellCoopWingman(wingman ?? SeatFields.CoopWingmanFor(profile, profilesDir));
        Door.TellCoopPersisted(SeatFields.CoopPersistedFor(profile, profilesDir));
        Log.Info("core", $"net: co-op launch with {_roster.Length - planes.Count} guest(s)");
    }

    /// <summary>A co-op career host's wire, <see cref="TakeCoopLaunch"/>'s field. Each guest takes
    /// the wingman seat <paramref name="guestSeats"/> names (<c>CareerSorties.SeatGuests</c>) and flies its career plane.
    /// Answers <paramref name="sortie"/> so seated, which the launch spec flies and <see cref="TellCareer"/> tells. A Legends
    /// act's guests fly <paramref name="spares"/> beside the gang's seats instead. Any other guest left without a wingman seat flies the next of them, after the flying ones.</summary>
    public CareerSortieSpec TakeCareerCoopLaunch(MenuNetLaunch? net, IReadOnlyList<string> planes, IReadOnlyList<LoadoutChoice?> fits,
        IReadOnlyList<Flight.Hangar.CustomPlaneDef?> customs, CareerSortieSpec sortie, IReadOnlyList<int>? guestSeats,
        IReadOnlyList<CareerSeatSpec>? spares = null)
    {
        TakeCoopLaunch(net, planes, fits, customs, "", null, null);
        _career = null;
        _raceBots = System.Array.Empty<Net.SeatedBot>();
        if (!_coopFlight || !_isHost || _roster == null)
        {
            return sortie;
        }

        (_roster, var seated) = SeatFields.CareerGuestField(_roster, sortie, guestSeats, spares, _stock);
        _career = new Session.Career.CareerCoopWord("", null, seated);
        return seated;
    }

    /// <summary>Tells every co-op guest the career sortie <paramref name="spec"/> flies, the host's launch spec whole,
    /// before the session's opener. An air race, which flies no career sortie, tells the seated sortie
    /// <see cref="TakeCareerCoopLaunch"/> kept on the race's world. Nothing on a flight that is not a co-op career host's.</summary>
    public void TellCareer(SessionSpec spec)
    {
        var told = spec.World.CareerRace == null ? Session.Career.CareerCoop.Of(spec.World) : _career is { } race ? race with { Chapter = spec.World.Chapter } : null;
        if (_career != null && _isHost && Door != null && told is { } word)
        {
            _career = word;
            var pictures = new Dictionary<string, byte[]>();
            Door.TellCoopCareer(Session.Career.CareerCoop.Write(word, Door.HostFlow.DecalText(pictures)), pictures);
        }
    }

    /// <summary>A co-op guest's wire for its host's career sortie <paramref name="word"/>, whose seats carry every
    /// human seat's plane, build and loads.</summary>
    public void TakeCareerGuestLaunch(MenuNetLaunch? net, Session.Career.CareerCoopWord word)
    {
        TakeCoopLaunch(net, System.Array.Empty<string>(), System.Array.Empty<LoadoutChoice?>(),
            System.Array.Empty<Flight.Hangar.CustomPlaneDef?>(), "", null, null);
        _career = _coopFlight && !_isHost ? word : null;
    }

    /// <summary>Whether a restart must leave the flight under way flying, said in the log. Only a
    /// local flight or a co-op host's restarts. A second session on a carrier the first still holds
    /// throws, and the load screen never comes down.</summary>
    public bool RefusesRestart()
    {
        if (_wire == null || (_coopFlight && _isHost && Door is { IsCoopHost: true }))
        {
            return false;
        }

        Log.Warn("core", $"restart: this network flight has no co-op door to relaunch through, it flies on");
        return true;
    }

    /// <summary>The network half of a restart, once the old session is freed. A co-op host's door
    /// takes the wire back and launches again on the co-op retry's own path. Every guest follows
    /// into the new round, flown from <paramref name="spec"/>'s settings. A door that will not
    /// launch sends this machine to the menu, and the answer is false.</summary>
    public bool Restart(SessionSpec spec)
    {
        if (_wire == null)
        {
            return true;
        }

        _wire = null;
        if (CoopRelaunch(Door!) is not { } launch)
        {
            Log.Warn("core", $"restart: the co-op door would not launch again, back at the menu");
            _returnToMenu(MenuReturnDestination.TopLevel);
            return false;
        }

        var career = _career;
        TakeCoopLaunch(launch, spec.Aircraft.PlaneNames, spec.Aircraft.MenuLoadouts, spec.Aircraft.MenuCustomPlanes, spec.World.CampaignProfile ?? "",
            spec.World.ProfilesDir, spec.World.CampaignWingman);

        // A career sortie keeps its guests' seats and tells them the sortie again under the new round.
        if (career != null && _coopFlight && _roster != null)
        {
            _career = career;
            _roster = SeatFields.WithBots(SeatFields.CareerRoster(_roster, career.Sortie), _raceBots, _wire!.LocalPeer);
            TellCareer(spec);
        }

        return true;
    }

    /// <summary>A copy of <paramref name="context"/> carrying the flight's network slice. That is the
    /// wire, the roster, the per-seat fit and plane lookups, a co-op guest's wingman and a lobby's
    /// team names. A match that lands on Game Scores also takes <paramref name="lobbyLanding"/>.
    /// </summary>
    public LauncherContext WithNet(LauncherContext context, System.Action? lobbyLanding) => context with
    {
        NetTransport = _wire,
        NetHost = _isHost,
        NetSeats = _roster,
        NetSeatFit = _coopFlight || _lobbyFlight ? SeatFit : null,
        NetSeatBuild = _coopFlight || _lobbyFlight ? SeatBuild : null,
        NetCoopWingman = _coopFlight && !_isHost && Door is { } coopDoor ? () => coopDoor.CoopWingman : null,
        NetCoopPersisted = _coopFlight && !_isHost && Door is { } logDoor ? () => logDoor.CoopPersisted : null,
        NetLobbyCourse = _lobbyFlight && Door?.Dogfight is { } courseLobby ? () => courseLobby.LobbyCourse : null,
        NetTeamNames = _lobbyFlight && Door?.Dogfight is { } teamLobby ? SeatFields.TeamNames(teamLobby.Teams) : null,
        VersusLobbyLanding = _lobbyFlight && LandsOnScores(_isHost, Door?.Dogfight) ? lobbyLanding : null,
    };

    /// <summary>Ctrl+C on a menu: a hosting door's join code, else its address, to the clipboard.
    /// </summary>
    public void CopyForGuests() => Door?.Reach.CopyForGuests();

    /// <summary>A co-op flight's upkeep. The door still seats, advertises and follows the host
    /// while the session carries its wire. A guest's flight ends when its host names any other
    /// board, or when the link to the host is gone.</summary>
    public void TickCoop(double delta, GameSession? session)
    {
        if (!_coopFlight || Door is not { } door || _wire == null || session is not { InSession: true })
        {
            return;
        }

        door.Step(delta);
        if (_isHost)
        {
            // A guest that walked out through its pause sheet keeps its link, so its word is the
            // only sign. Its seat leaves at once rather than flying on frozen.
            foreach (var guest in door.CoopGuests)
            {
                if (guest.Left)
                {
                    session.Wire.TakeGuestLeft(guest.Peer);
                }
            }

            return;
        }

        if (CoopGuestFlightOver(door))
        {
            Log.Info("core", $"net: co-op flight over, {(door.IsCoopGuest ? "the host named another board" : $"the link ended ({door.Fault})")}");
            // The host's ending reaches the guest's director inside the host's own hold. A result
            // is therefore banked here whenever the host went on to its debrief.
            _returnToMenu(new CoopGuestReturn(session.Campaign?.Result?.Attempt));
        }
    }

    /// <summary>A lobby Dogfight's or stunt race's upkeep in flight; the session steps the wire,
    /// never the door. A host's door still advertises, so a player who joins mid-match waits in the
    /// lobby. A guest's door watches its host, and a host that leaves ends the flight here. A host
    /// that takes an ended race to the lobby takes this guest there, the race's table with it. One
    /// that calls its game off takes it to the lobby itself.
    /// </summary>
    public void TickVersus(double delta, GameSession? session)
    {
        if (!_lobbyFlight || Door is not { } door || _wire == null || session is not { InSession: true })
        {
            return;
        }

        door.Step(delta);
        if (!_isHost && VersusGuestFlightOver(door))
        {
            Log.Info("core", $"net: versus flight over, the host left ({door.Fault})");
            _returnToMenu(new LobbyReturn(System.Array.Empty<DogfightScore>()));
        }
        else if (!_isHost && (session.Wire.Race is { LobbyCalled: true } || session.Wire.GameCalledOff))
        {
            Log.Info("core", $"net: the host took the {(session.Wire.GameCalledOff ? "game" : "race")} back to the lobby");
            _exitSession();
        }
    }

    /// <summary>Where the live <paramref name="session"/> lands when it leaves: its lobby's Game
    /// Scores (<see cref="LobbyLanding"/>), or the lobby itself for a game called off. On a host
    /// that call-off is made here and sent (<see cref="CallGameOff"/>). Null lands on the launch's
    /// own destination. A landing keeps the wire for the lobby when the flight closes.</summary>
    public LobbyReturn? Landing(GameSession session)
    {
        var landing = Landing(_lobbyFlight, Door?.Dogfight, session);
        _keepLobby = landing != null;
        return landing;
    }

    /// <summary>Where a held start the host called off lands this machine. A lobby flight lands on
    /// its lobby, the wire kept for it and the last scores left standing. A flight from no lobby
    /// lands on <paramref name="otherwise"/>; a co-op door keeps its wire anyway.</summary>
    public MenuReturnDestination CancelledLanding(MenuReturnDestination otherwise)
    {
        if (!_lobbyFlight)
        {
            return otherwise;
        }

        _keepLobby = true;
        return CalledOff;
    }

    /// <summary>A guest leaves its held start for the games list. The flight's close then gives the
    /// wire up rather than handing it back to the door.</summary>
    public void LeaveMatch() => _leaving = true;

    /// <summary>A co-op guest leaving a flight its host still flies says so before the wire goes
    /// back. The door ignores this once the host has named any other board.</summary>
    public void LeaveCoopMission(GameSession? session)
    {
        if (_coopFlight && !_isHost && session is { Campaign.Result: null } or { Career.Ending: null })
        {
            Door?.LeaveCoopMission();
        }
    }

    /// <summary>The end of a network flight: the wire is dropped, and the door gives the router's
    /// forwarded port back. The door never closes a transport it handed over, so the flight closes
    /// it here. A co-op door takes its wire back instead, since its session outlives a flight, and
    /// so does a lobby flight that lands on its lobby.</summary>
    public void Close()
    {
        // A local field's roster has no wire, and a later launch that takes none (a solo career sortie) would fly it.
        _roster = null;
        _raceBots = System.Array.Empty<Net.SeatedBot>();
        if (_wire == null)
        {
            return;
        }

        var wire = _wire;
        bool keepLobby = _keepLobby;
        bool leaving = _leaving;
        EndCareerFlight();
        _wire = null;
        _isHost = false;
        _coopFlight = false;
        _lobbyFlight = false;
        _keepLobby = false;
        _leaving = false;
        EndNetWire(Door, wire, keepLobby, leaving);
    }

    // The master server the door lists on. --master-server= beats the saved option, which beats the
    // project's default. A pinned run takes neither of the last two, so no suite or golden ever asks
    // a server anything.
    private static System.Uri? MasterServer(SessionSpec spec)
    {
        var master = spec.Det
            ? MasterAddress.Parse(spec.Match.MasterServer)
            : MasterAddress.Choose(spec.Match.MasterServer, OptionsStore.UserOptions().Load().NetMasterServer);
        if (master != null)
        {
            string webRtc = Net.WebRtcTransport.Available ? "loaded" : "not installed, so no internet host or join";
            Log.Info("core", $"net: master server {master} (WebRTC library {webRtc})");
        }

        return master;
    }

    // The wall-clock wait a command-line join needs. ENet times itself off real seconds, so the
    // session's own tight step loop cannot carry a handshake. The link is waited for here, once,
    // before anything builds. A host waits for its first guest, a guest for its host.
    private void AwaitCliLink(SessionSpec spec, Messages messages)
    {
        if (_wire is not { } wire)
        {
            return;
        }

        // The link readout is the socket's. A carrier without one counts as linked once a peer is
        // on the roster, which is the door's own fallback rule.
        var link = wire as Net.INetLink;
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.Elapsed.TotalSeconds < NetLinkWaitSeconds)
        {
            wire.Step(0.001);
            if (wire.Peers.Count > 0 && (link == null || link.LinkState == Net.NetLinkState.Up))
            {
                Log.Info("core", $"net: linked as {(_isHost ? "host" : "guest")} after {waited.Elapsed.TotalSeconds.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} s, {wire.Peers.Count} peer(s)");
                if (_isHost)
                {
                    _roster = SeatFields.CliHostField(spec.Aircraft, spec.Match, wire, messages);
                }

                return;
            }

            OS.DelayMsec(1);
        }

        Log.Error("core", $"net: nobody on the wire after {NetLinkWaitSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)} s, flying this session alone");
        (wire as System.IDisposable)?.Dispose();
        _wire = null;
        _isHost = false;
    }

    // A co-op career host's flight is over: its door names the debrief, which ends each guest's flight.
    private void EndCareerFlight()
    {
        if (_career != null && _isHost && Door is { IsCoopHost: true } door)
        {
            door.ShowCoop(Net.NetCoopScreen.Debrief, Net.SessionAdvertMessage.NoMission, 0, 0);
        }

        _career = null;
    }

    private CareerSeatSpec? CareerSeatOf(int seat) => _career is { } career ? SeatFields.CareerSeatFor(career.Sortie, seat) : null;

    // The fit a seat flown elsewhere carries: a host's own launch word, or a guest's door's. A career
    // sortie's seats carry their own loads, whole, on both ends.
    private LoadoutChoice? SeatFit(int seat) =>
        _career != null ? CareerSeatOf(seat)?.Fit
            : SeatFields.CoopSeatFitFor(seat, _isHost ? _seatFits : null, Door, _stock ??= StockLoadouts.Load());

    // The custom plane a seat flown elsewhere carries, by the same split.
    private Flight.Hangar.CustomPlaneDef? SeatBuild(int seat) =>
        _career != null ? CareerSeatOf(seat)?.Build : SeatFields.SeatBuildFor(seat, _isHost ? _seatBuilds : null, Door);
}
