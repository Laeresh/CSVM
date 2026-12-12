using System;
using System.Collections.Generic;
using System.Globalization;
using CSVM.Net;
using CSVM.Utils;

namespace CSVM.UI.Menu;

/// <summary>Which device a host's copy hint names: the one the menu's seat last moved. A keyboard
/// copies on <see cref="CoopDoorText.CopyPress"/>; a pad and a pointer press the COPY control beside
/// the code, so their lines name no key.</summary>
public enum CopyWay
{
    /// <summary>The keyboard, whose hint is <see cref="CoopDoorText.CopyPress"/>.</summary>
    Keys,

    /// <summary>A pad, which walks to the COPY control and presses it.</summary>
    Pad,

    /// <summary>A mouse or a touch screen, which clicks or taps the code or its COPY control.</summary>
    Pointer,
}

/// <summary>
/// The words the campaign's network door is shown in, on both of its ends. A host's campaign
/// boards carry a band naming its join code, or without one the port and the address guests reach
/// it at. A guest's join board names the session a host advertised, and its waiting board says
/// what it is waiting for. Engine-free and built off the door alone, so a presentation draws the same words
/// a unit test reads. The mission's long name is the caller's, since only it holds the langui
/// table.
/// </summary>
public static class CoopDoorText
{
    // The longest line a host is told why it has no code in, so a long fault fits the band.
    private const int InternetLineLimit = 76;

    /// <summary>The waiting board's heading.</summary>
    public static string WaitingHeading => Lines.Text("net.waiting_heading");

    /// <summary>The waiting board's one row, which closes the link.</summary>
    public static string LeaveRow => Lines.Text("net.leave_row");

    /// <summary>The Network board's last row once a campaign host has answered, in place of the
    /// Dogfight's way on to the map.</summary>
    public static string WaitRow => Lines.Text("net.wait_row");

    /// <summary>The press that opens and closes the door on a campaign board, as its footers name
    /// it.</summary>
    public static string TogglePress => Lines.Text("net.toggle_press");

    /// <summary>A guest's word when its host closed the session and said so.</summary>
    public static string HostClosed => Lines.Text("net.host_closed");

    /// <summary>A guest's word when its link to the host dropped without a close notice.</summary>
    public static string HostLeft => Lines.Text("net.host_left");

    /// <summary>A guest's word when the host had no seat left for it.</summary>
    public static string GameFull => Lines.Text("net.game_full");

    /// <summary>A guest's word when the host booted it, or refused its return after a boot. The
    /// original's own notice (langui 10500) names the player to the others instead.</summary>
    public static string Booted => Lines.Text("net.booted");

    /// <summary>A guest's word when the host refused its password: the original's messagebox text
    /// for a wrong password, MSG_DPERR_INVALIDPASSWORD (7041).</summary>
    public static string WrongPassword => Lines.Text("net.wrong_password");

    /// <summary>A guest's word while a host that asks a password has not admitted it yet.</summary>
    public static string AwaitingAdmission => Lines.Text("net.awaiting_admission");

    /// <summary>Why a co-op host's FLY MISSION does not leave yet: a seated guest is not Ready. The
    /// Original host greys the button instead, so these words are remake-only.</summary>
    public static string GuestsNotReady => Lines.Text("net.guests_not_ready");

    /// <summary>The games list's Status for a game that asks a password, the original's langui
    /// 10141.</summary>
    public static string NeedPassword => Lines.Text("net.need_password");

    /// <summary>The co-op host's cabin plaque that boots a guest.</summary>
    public static string BootButton => Lines.Text("net.boot_button");

    /// <summary>The question a co-op guest's Back asks on the host's boards.</summary>
    public static string LeaveQuestion => Lines.Text("net.leave_question");

    /// <summary>The cabin's door while it is shut.</summary>
    public static string HostCoopButton => Lines.Text("net.host_coop");

    /// <summary>The cabin's door while it is open.</summary>
    public static string CloseNetworkButton => Lines.Text("net.close_network");

    /// <summary>The press that copies a host's address, as its boards name it.</summary>
    public static string CopyPress => Lines.Text("net.copy_press");

    /// <summary>The Original presentation's control beside a host's code or address that copies it.
    /// </summary>
    public static string CopyButton => Lines.Text("net.copy_button");

    /// <summary>A host's word when this machine holds no stable global IPv6 address.</summary>
    public static string NoIpv6 => Lines.Text("net.no_ipv6");

    /// <summary>The name a Dogfight host's pinned lines (<see cref="HostLobbyLines"/>) stand under
    /// in its lobby chat.</summary>
    public static string NoteName => Lines.Text("net.note_name");

    /// <summary>Why a host with a master server set has no join code when its build cannot open
    /// the WebRTC carrier the code is reached over.</summary>
    public static string NoWebRtc => Lines.Text("net.no_webrtc");

    /// <summary>What the games list says when the master server no longer serves this build's
    /// protocol version.</summary>
    public static string MasterOutdated => Lines.Text("net.master_outdated");

    /// <summary>Why a guest cannot join by code when no master server is set to look the code up.
    /// </summary>
    public static string NoMasterServer => Lines.Text("net.no_master_server");

    /// <summary>A host's word while the master server has not answered with a code yet.</summary>
    public static string AwaitingCode => Lines.Text("net.awaiting_code");

    /// <summary>Game Information's Public choice, which lists the game.</summary>
    public static string PublicWord => Lines.Text("net.public");

    /// <summary>Game Information's Private choice, which keeps the game off the games list.</summary>
    public static string PrivateWord => Lines.Text("net.private");

    /// <summary>The games list's Game Name: the name the host's Game Information box gave it, or
    /// what it holds open when the advert names none.</summary>
    public static string GameName(SessionAdvertMessage advert)
    {
        if (advert.Host.Length > 0)
        {
            return advert.Host;
        }

        return advert.Kind switch
        {
            NetSessionKind.CampaignCoop => Lines.Text("net.campaign"),
            NetSessionKind.Dogfight => Lines.Text("net.dogfight"),
            _ => Lines.Text("net.game"),
        };
    }

    /// <summary>The games list's # of Players, as "2/4". An advert naming no cap takes its kind's.
    /// </summary>
    public static string PlayerCount(SessionAdvertMessage advert)
    {
        int cap = advert.Cap > 0 ? advert.Cap : NetPlayerInfo.PlayerCap(advert.Kind);
        return $"{advert.Players.ToString(CultureInfo.InvariantCulture)}/{cap.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>The games list's Mission Type.</summary>
    public static string MissionType(SessionAdvertMessage advert) => advert.Kind switch
    {
        NetSessionKind.CampaignCoop => Lines.Text("net.campaign_coop"),
        NetSessionKind.Dogfight => Lines.Text("net.dogfight"),
        _ => Lines.Text("net.unknown"),
    };

    /// <summary>The games list's Mission Environment: a campaign mission's long name through
    /// <paramref name="missionName"/>, or its shortcode, such as "C2/M03", when
    /// <paramref name="fits"/> says the name overflows the column. A Dogfight names its lobby's
    /// environment in <paramref name="strings"/>, and one from a host with no lobby names none.
    /// </summary>
    public static string Environment(
        SessionAdvertMessage advert, Func<int, string> missionName, Func<string, bool> fits, Mech3.UiStrings? strings = null)
    {
        ArgumentNullException.ThrowIfNull(missionName);
        ArgumentNullException.ThrowIfNull(fits);
        if (advert.Kind == NetSessionKind.Dogfight)
        {
            return DogfightLobby.EnvironmentName(advert.MissionSeq, strings);
        }

        if (advert.Kind != NetSessionKind.CampaignCoop || !advert.HasMission)
        {
            return "";
        }

        string name = missionName(advert.MissionSeq);
        return fits(name) ? name : Shortcode(advert);
    }

    /// <summary>A campaign mission's shortcode, chapter and mission, as "C2/M03".</summary>
    public static string Shortcode(SessionAdvertMessage advert) =>
        $"C{advert.Chapter.ToString(CultureInfo.InvariantCulture)}/M{advert.MissionInChapter.ToString("00", CultureInfo.InvariantCulture)}";

    /// <summary>The games list's Status. A game that asks a password reads
    /// <see cref="NeedPassword"/> unless it is full, as the original's list marks it
    /// (FUN_00402f40).</summary>
    public static string Status(SessionAdvertMessage advert) => advert.Status switch
    {
        NetSessionStatus.Full => Lines.Text("net.status_full"),
        _ when advert.Password => NeedPassword,
        NetSessionStatus.Waiting => Lines.Text("net.status_waiting"),
        NetSessionStatus.InMission => Lines.Text("net.status_in_mission"),
        _ => "",
    };

    /// <summary>The games list's Status for a game heard on the LAN. A game of a version this build
    /// does not play with reads as that version, such as "Version 0.7", in place of its status.
    /// </summary>
    public static string Status(LanGame game, NetBuildVersion own) =>
        own.PlaysWith(game.Version) ? Status(game.Advert) : Lines.Format("net.version", game.Version);

    /// <summary>Why a guest and a host of versions that do not play together were kept apart,
    /// naming both, as "Host runs 0.7, you run 0.6".</summary>
    public static string VersionMismatch(NetBuildVersion host, NetBuildVersion own) =>
        Lines.Format("net.version_mismatch", host, own);

    /// <summary>Why a guest refused a host whose plane mods it lacks or holds in another version,
    /// naming each mod to install from the host.</summary>
    public static string ModsMissing(IReadOnlyList<NetMod> missing) =>
        Lines.Format("net.mods_missing", string.Join(", ", System.Linq.Enumerable.Select(missing, mod => mod.Id)));

    /// <summary>Whether a games list row may be picked: a session this build knows, with a seat.
    /// </summary>
    public static bool Joinable(SessionAdvertMessage advert) =>
        advert.Kind != NetSessionKind.Unknown && advert.Status is NetSessionStatus.Waiting or NetSessionStatus.InMission;

    /// <summary>What an advert names: the kind of session and, for a campaign, the chapter, the
    /// mission within it and the mission's long name through <paramref name="missionName"/>.
    /// </summary>
    public static string SessionName(SessionAdvertMessage advert, Func<int, string> missionName)
    {
        ArgumentNullException.ThrowIfNull(missionName);
        return advert.Kind switch
        {
            NetSessionKind.CampaignCoop when advert.HasMission =>
                Lines.Format("net.coop_mission", advert.Chapter, advert.MissionInChapter, missionName(advert.MissionSeq)),
            NetSessionKind.CampaignCoop => Lines.Text("net.campaign_coop"),
            NetSessionKind.Dogfight => Lines.Text("net.dogfight"),
            _ => Lines.Text("net.unknown_session"),
        };
    }

    /// <summary>A player count as a phrase, "1 player" or "3 players".</summary>
    public static string Players(int count) =>
        count == 1 ? Lines.Text("net.players_one") : Lines.Format("net.players_many", count);

    /// <summary>The Network board's status once a join has landed. It names the session once the
    /// advert arrives.
    /// <paramref name="link"/> is the board's own link readout, appended after the address.
    /// </summary>
    public static string JoinedStatus(NetPlayFeature net, string link, Func<int, string> missionName)
    {
        ArgumentNullException.ThrowIfNull(net);
        string linked = net.LinkedTo + link;
        if (net.Advert is not { } advert)
        {
            return net.HostStarted
                ? Lines.Format("net.joined_started", linked)
                : Lines.Format("net.joined_waiting", linked);
        }

        string session = advert.Host.Length > 0
            ? Lines.Format("net.session_game", SessionName(advert, missionName), advert.Host, Players(advert.Players))
            : Lines.Format("net.session_players", SessionName(advert, missionName), Players(advert.Players));
        return advert.Kind == NetSessionKind.CampaignCoop
            ? Lines.Format("net.joined_coop", linked, session)
            : net.HostStarted
                ? Lines.Format("net.joined_session_started", linked, session)
                : Lines.Format("net.joined_session_waiting", linked, session);
    }

    /// <summary>The waiting board's status line: the mission, the host, the field, and whether
    /// the host has launched yet.</summary>
    public static string WaitingStatus(NetPlayFeature net, Func<int, string> missionName)
    {
        ArgumentNullException.ThrowIfNull(net);
        if (net.Advert is not { } advert)
        {
            return Lines.Format("net.waiting_session", net.LinkedTo);
        }

        string state = net.HostStarted
            ? Lines.Text("net.host_launched")
            : Lines.Text("net.host_not_launched");
        return advert.Host.Length > 0
            ? Lines.Format("net.waiting_game", SessionName(advert, missionName), advert.Host, Players(advert.Players), net.LinkedTo, state)
            : Lines.Format("net.waiting_players", SessionName(advert, missionName), Players(advert.Players), net.LinkedTo, state);
    }

    /// <summary>A campaign host's band. With a join code it names the guests, the code and the copy
    /// key <paramref name="way"/> offers, and on a second line whether the game is listed. Without
    /// one it names the port, the router's address and the guests, then
    /// <see cref="HostFallbackLines"/>. A local player the cap sits out is named last
    /// (<see cref="NetPlayFeature.SeatsShort"/>). Empty while the door is not a campaign host.</summary>
    public static string HostBand(NetPlayFeature net, CopyWay way = CopyWay.Keys)
    {
        ArgumentNullException.ThrowIfNull(net);
        if (!net.IsCoopHost)
        {
            return "";
        }

        int guests = net.Peers;
        string joined = guests == 1 ? Lines.Text("net.guests_one") : Lines.Format("net.guests_many", guests);
        string shortLine = net.SeatsShort.Length > 0 ? "\n" + net.SeatsShort : "";

        // A code reaches this host from anywhere, so the address a guest would type is not shown.
        if (net.Internet.JoinCode is { } code)
        {
            return Lines.Format("net.band_code", joined, code, CopyMark(net, code, way)) + $"\n{Listing(net.Identity.Private)}{shortLine}";
        }

        string port = net.Port.ToString(CultureInfo.InvariantCulture);
        string where = net.Router.PortMap switch
        {
            { IsMapped: true } map => $"{map.ExternalAddress}:{map.Port.ToString(CultureInfo.InvariantCulture)}",
            { Outcome: UpnpPortMapOutcome.NoPublicAddress } => Lines.Format("net.port_no_ipv4", port),
            not null => Lines.Format("net.port_lan", port),
            null => Lines.Format("net.port", port),
        };
        var lines = new List<string> { Lines.Format("net.band_open", where, joined) };
        lines.AddRange(HostFallbackLines(net, way));
        return string.Join("\n", lines) + shortLine;
    }

    /// <summary>What a host without a join code shows in its place. While the master server is still
    /// answering it is <see cref="AwaitingCode"/> alone. After that it is the address guests type
    /// (<see cref="HostAddressLine"/>), then why there is no code (<see cref="InternetLine"/>). Each
    /// is left out when empty. Empty with a code and while not hosting.</summary>
    public static IReadOnlyList<string> HostFallbackLines(NetPlayFeature net, CopyWay way = CopyWay.Keys)
    {
        ArgumentNullException.ThrowIfNull(net);
        if (!net.IsHost || net.Internet.JoinCode != null)
        {
            return Array.Empty<string>();
        }

        // ⚠ Do not name the address while the master server is answering. A code may still come,
        // and a host shows the address only when none will.
        if (net.Internet.AwaitingCode)
        {
            return new[] { AwaitingCode };
        }

        var lines = new List<string> { HostAddressLine(net, way), InternetLine(net) };
        lines.RemoveAll(line => line.Length == 0);
        return lines;
    }

    /// <summary>A Dogfight host's lines pinned over its lobby chat under <see cref="NoteName"/>. With
    /// a join code they are <see cref="HostCodeLine"/> alone, and without one
    /// <see cref="HostFallbackLines"/>, which wait for the master server's outcome. Empty while not
    /// hosting.</summary>
    public static IReadOnlyList<string> HostLobbyLines(NetPlayFeature net, CopyWay way = CopyWay.Keys)
    {
        ArgumentNullException.ThrowIfNull(net);
        return net.Internet.JoinCode != null ? new[] { HostCodeLine(net, way) } : HostFallbackLines(net, way);
    }

    /// <summary>What a host's COPY control copies, the text <see cref="HostReach.CopyForGuests"/>
    /// puts on the clipboard: the join code, else the address <see cref="HostAddressLine"/> names.
    /// Empty where no line of the host's carries a copy mark, while the master server is answering,
    /// and while not hosting.</summary>
    public static string CopyTarget(NetPlayFeature net)
    {
        ArgumentNullException.ThrowIfNull(net);
        if (!net.IsHost || net.Internet.AwaitingCode)
        {
            return "";
        }

        return net.Internet.JoinCode ?? (net.Reach.NamesHostAddress ? net.Reach.GuestAddress : "");
    }

    /// <summary>A Dogfight host's standing line about internet guests: its code, whether it is
    /// listed and the copy key <paramref name="way"/> offers, or why there is no code. Empty while
    /// the door is not hosting or no master server is set.</summary>
    public static string HostCodeLine(NetPlayFeature net, CopyWay way = CopyWay.Keys)
    {
        ArgumentNullException.ThrowIfNull(net);
        if (!net.IsHost)
        {
            return "";
        }

        if (net.Internet.JoinCode is not { } code)
        {
            return InternetLine(net);
        }

        string copy = net.Reach.Copied == code ? Lines.Text("net.code_copied")
            : way == CopyWay.Keys ? Lines.Format("net.code_copies", CopyPress) : "";
        return net.Identity.Private
            ? Lines.Format("net.code_private", code, copy)
            : Lines.Format("net.code_public", code, copy);
    }

    /// <summary>Why a host has no join code yet: still asking, or the fault, cut to one band line.
    /// Empty with a code, while not hosting, and when no master server is set.</summary>
    public static string InternetLine(NetPlayFeature net)
    {
        ArgumentNullException.ThrowIfNull(net);
        if (net.Internet.AwaitingCode)
        {
            return AwaitingCode;
        }

        if (net.Internet.InternetFault is not { Length: > 0 } why)
        {
            return "";
        }

        string line = Lines.Format("net.no_code", why);
        return line.Length <= InternetLineLimit ? line : $"{line[..(InternetLineLimit - 3)].TrimEnd()}...";
    }

    /// <summary>What a guest's way in by code says in place of its description while
    /// <paramref name="why"/> keeps it shut. One reads "No master server is set, so joining by code
    /// is unavailable."</summary>
    public static string CodeJoinUnavailable(string why) => Lines.Format("net.code_join_unavailable", why);

    /// <summary>Game Information's Public/Private row as it reads.</summary>
    public static string ListingWord(bool isPrivate) => isPrivate ? PrivateWord : PublicWord;

    /// <summary>A host band's second line: the IPv6 address a guest outside this network types,
    /// and the copy key <paramref name="way"/> offers. Without one it says so and names the LAN
    /// address. Empty while the door is not hosting or names no address.</summary>
    public static string HostAddressLine(NetPlayFeature net, CopyWay way = CopyWay.Keys)
    {
        ArgumentNullException.ThrowIfNull(net);
        if (!net.IsHost || !net.Reach.NamesHostAddress)
        {
            return "";
        }

        string copy = net.Reach.GuestAddress.Length == 0 ? "" : CopyMark(net, net.Reach.GuestAddress, way);
        if (net.Reach.HostIpv6 is { } v6)
        {
            return Lines.Format("net.address_ipv6", net.Reach.Dial(v6), copy);
        }

        string lan = net.Reach.HostLanIpv4 is { } v4 ? Lines.Format("net.address_lan", net.Reach.Dial(v4)) : "";
        return $"{NoIpv6}{lan}{copy}";
    }

    /// <summary>The Network board's sentences about a host's address: what a guest types, on this
    /// network and outside it, and how to copy it. Empty while the door is not hosting or names no
    /// address.</summary>
    public static string HostAddressStatus(NetPlayFeature net)
    {
        ArgumentNullException.ThrowIfNull(net);
        if (!net.IsHost || !net.Reach.NamesHostAddress)
        {
            return "";
        }

        string lan = net.Reach.HostLanIpv4 is { } v4 ? net.Reach.Dial(v4) : "";
        string copy = net.Reach.GuestAddress.Length == 0 ? ""
            : net.Reach.Copied == net.Reach.GuestAddress ? Lines.Format("net.address_copied", net.Reach.GuestAddress)
            : Lines.Format("net.address_copies", CopyPress, net.Reach.GuestAddress);
        if (net.Reach.HostIpv6 is { } v6)
        {
            return lan.Length > 0
                ? Lines.Format("net.guests_type_both", net.Reach.Dial(v6), lan, copy)
                : Lines.Format("net.guests_type", net.Reach.Dial(v6), copy);
        }

        return lan.Length > 0
            ? Lines.Format("net.guests_type_lan", lan, copy)
            : Lines.Format("net.machine_no_ipv6", copy);
    }

    /// <summary>What the router said about a host's port, as a sentence for the door's status
    /// line. Every outcome but a mapping says guests on this network still join.</summary>
    public static string RouterStatus(UpnpPortMapResult map)
    {
        string port = map.Port.ToString(CultureInfo.InvariantCulture);
        string kind = IgdAddress.Word(IgdAddress.Kind(map.ExternalAddress));
        return map.Outcome switch
        {
            UpnpPortMapOutcome.Mapped => Lines.Format("net.router_mapped", port, map.ExternalAddress),
            UpnpPortMapOutcome.NoPublicAddress =>
                Lines.Format("net.router_no_public", map.ExternalAddress, kind, port),
            UpnpPortMapOutcome.NoGateway => Lines.Format("net.router_none", port),
            UpnpPortMapOutcome.TimedOut => Lines.Format("net.router_timeout", port),
            _ => Lines.Format("net.router_declined", port),
        };
    }

    /// <summary>What the router said about a host's IPv6 pinhole, as one clause for the door's
    /// status line after <see cref="RouterStatus"/>.</summary>
    public static string PinholeStatus(UpnpPinholeResult pinhole)
    {
        string port = pinhole.Port.ToString(CultureInfo.InvariantCulture);
        return pinhole.Outcome switch
        {
            UpnpPinholeOutcome.Opened => Lines.Format("net.pinhole_opened", port, pinhole.Address),
            UpnpPinholeOutcome.FirewallOff => Lines.Format("net.pinhole_firewall_off", port),
            UpnpPinholeOutcome.Disallowed =>
                Lines.Format("net.pinhole_disallowed", port),
            UpnpPinholeOutcome.NoService => Lines.Format("net.pinhole_no_service", port),
            UpnpPinholeOutcome.NoAddress => Lines.Text("net.pinhole_no_address"),
            _ => Lines.Format("net.pinhole_failed", port, pinhole.Detail),
        };
    }

    /// <summary>The door's pinhole clause, or empty when no pinhole was asked for. Where
    /// <see cref="HostAddressStatus"/> already names the address, the clause leaves it out, so the
    /// status line names it once.</summary>
    public static string HostPinholeStatus(NetPlayFeature net)
    {
        ArgumentNullException.ThrowIfNull(net);
        if (net.Router.Pinhole is not { } pinhole)
        {
            return "";
        }

        bool named = net.IsHost && net.Reach.NamesHostAddress;
        if (named && pinhole.Outcome == UpnpPinholeOutcome.Opened && pinhole.Address == net.Reach.HostIpv6)
        {
            return Lines.Format("net.pinhole_opened_here", pinhole.Port);
        }

        return named && net.Reach.HostIpv6 == null && pinhole.Outcome == UpnpPinholeOutcome.NoAddress ? "" : PinholeStatus(pinhole);
    }

    /// <summary>A co-op guest's band over the host's boards. It says whose campaign it follows and
    /// what the host is doing, or on the flight check what the guest still owes. Empty while the
    /// door is not a co-op guest's or the host has named no board yet.</summary>
    public static string GuestBand(NetPlayFeature net)
    {
        ArgumentNullException.ThrowIfNull(net);
        if (!net.IsCoopGuest || net.CoopFlow is not { } flow)
        {
            return "";
        }

        // The advert names the game rather than its host, so the band says "the host".
        string doing = flow.Screen switch
        {
            NetCoopScreen.Briefing => Lines.Text("net.host_briefing"),
            NetCoopScreen.FlightCheck => net.CoopSeatsReady
                ? Lines.Text("net.ready_waiting")
                : Lines.Text("net.pick_then_ready"),
            NetCoopScreen.InMission => Lines.Text("net.host_in_mission"),
            NetCoopScreen.Debrief => flow.Won ? Lines.Text("net.mission_won") : Lines.Text("net.mission_failed"),
            _ => Lines.Text("net.host_cabin"),
        };
        string shortLine = net.SeatsShort;
        string band = Lines.Format("net.guest_band", doing);
        return shortLine.Length > 0 ? $"{band}\n{shortLine}" : band;
    }

    /// <summary>What a guest or a host is told when the cap gave its machine
    /// <paramref name="given"/> seats for its <paramref name="players"/> players.</summary>
    public static string SeatsShort(int given, int players)
    {
        bool oneWaits = players - given == 1;
        if (given == 1)
        {
            return oneWaits
                ? Lines.Format("net.seats_one_one", players)
                : Lines.Format("net.seats_one_many", given + 1, players);
        }

        return oneWaits
            ? Lines.Format("net.seats_many_one", given, players)
            : Lines.Format("net.seats_many_many", given, given + 1, players);
    }

    /// <summary>What every player is told when a guest's link drops mid-mission.</summary>
    public static string Left(string name) => name.Length > 0 ? Lines.Format("net.left", name) : Lines.Text("net.guest_left");

    /// <summary>The lobby chat's notice that a player was booted, the original's langui 10500.
    /// ⚠ English on purpose: the host sends it to every machine.</summary>
    public static string BootedLine(string name) => $"[{(name.Length > 0 ? name : "A guest")} was booted from the game.]";

    /// <summary>The co-op host's question before its cabin's BOOT removes a guest.</summary>
    public static string BootQuestion(string name) =>
        name.Length > 0 ? Lines.Format("net.boot_question", name) : Lines.Text("net.boot_guest_question");

    // A pad's and a pointer's way is the COPY control the screen draws beside the line, so they
    // name no key.
    private static string CopyMark(NetPlayFeature net, string shown, CopyWay way) =>
        net.Reach.Copied == shown ? Lines.Text("net.copied") : way == CopyWay.Keys ? $"  {CopyPress}" : "";

    private static string Listing(bool isPrivate) =>
        isPrivate ? Lines.Text("net.listing_private") : Lines.Text("net.listing_public");
}
