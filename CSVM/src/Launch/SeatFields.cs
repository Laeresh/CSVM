using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Session.Campaign;
using CSVM.Spec;
using CSVM.Utils;

namespace CSVM.Launch;

/// <summary>
/// Who sits where at a launch, flying what. Each builder is one host's roster (co-op, lobby
/// Dogfight, command line, or a local match with bots), with each seat's fit and plane. They are
/// pure rules over the door, the wire and the spec. A suite builds a field without a launcher.
/// The flight's own copy of what they build is <see cref="NetFlight"/>'s.
/// Module notes: docs/architecture/Launch.md.
/// </summary>
internal static class SeatFields
{
    /// <summary>The fit a co-op seat flown elsewhere carries: from <paramref name="launched"/> on
    /// the host that launched it, or the host's word through <paramref name="door"/> on a guest.
    /// Stock where neither names one.</summary>
    internal static LoadoutChoice? CoopSeatFitFor(int seat, IReadOnlyList<Net.CoopFit>? launched,
        UI.Menu.NetPlayFeature? door, StockLoadouts stock)
    {
        var fit = launched != null
            ? seat >= 0 && seat < launched.Count ? launched[seat] : default
            : door?.CoopSeatFits.TryGetValue(seat, out var told) == true ? told : default;
        return CampaignLoadout.For(fit, stock);
    }

    /// <summary>The campaign wingman a co-op host's launch names to its guests, read off
    /// <paramref name="profile"/> as the host's own director reads it. A launch with no profile
    /// flies the fresh profile a director without one binds.</summary>
    internal static Net.CoopWingmanMessage CoopWingmanFor(string profile, string? profilesDir)
    {
        var def = profile.Length == 0
            ? CampaignProfileDef.NewProfile(CampaignDirector.CoopGuestPilot)
            : CampaignProfileStore.ForSession(profilesDir).Load(profile);
        if (def == null)
        {
            Log.Warn("core", $"net: co-op profile '{profile}' cannot be read, so no wingman aeroplane is named to the guests");
            return new Net.CoopWingmanMessage(Net.CoopWingmanMessage.NoAirframe, default);
        }

        return CampaignDirector.CoopWingmanOf(def);
    }

    /// <summary>The persist log a co-op host's launch names to its guests, read off
    /// <paramref name="profile"/> as the host's own director loads it. Empty with no profile or an
    /// unreadable one, whose director carries nothing either.</summary>
    internal static List<Net.CoopPersistMessage> CoopPersistedFor(string profile, string? profilesDir) =>
        profile.Length > 0 && CampaignProfileStore.ForSession(profilesDir).Load(profile) is { } def
            ? CampaignDirector.CoopPersistedOf(def)
            : new List<Net.CoopPersistMessage>();

    /// <summary>A co-op host's field and each seat's fit, by seat. Its own seats come first, with
    /// the fits its launch carried, the first named by the door's callsign. Then comes every seat a
    /// guest still on the wire was given, in the plane, fit and name its pick carried. A machine's
    /// seats sit side by side.</summary>
    internal static (Net.NetSeat[] Roster, Net.CoopFit[] SeatFits) CoopLaunchField(
        UI.Menu.NetPlayFeature door, Net.INetTransport wire, IReadOnlyList<string> planes,
        IReadOnlyList<LoadoutChoice?> fits, StockLoadouts stock)
    {
        var guests = new List<(int Peer, string Plane, string Name)>();
        var voices = new List<byte>();
        var seatFits = new List<Net.CoopFit>();
        for (int i = 0; i < planes.Count; i++)
        {
            seatFits.Add(CampaignLoadout.FitOf(i < fits.Count ? fits[i] : null, stock));
        }

        foreach (var guest in door.CoopGuests)
        {
            if (System.Linq.Enumerable.Contains(wire.Peers, guest.Peer))
            {
                // A hangar plane on a plane mod keeps the parent's airframe; its build names the mod.
                int row = guest.Build is { ModRow: > 0 } onMod ? onMod.ModRow : guest.Airframe;
                guests.Add((guest.Peer, NodeOf(wire, row), guest.Name));
                voices.Add(UI.Menu.PilotVoices.Wire(guest.Voice));
                seatFits.Add(guest.Fit);
            }
        }

        string hostName = Net.SeatRosterMessage.Carried(door.Identity.PlayerName.Trim()).Trim();
        var roster = Net.NetSeats.CoopField(wire.LocalPeer, planes, guests, hostName);
        // The host's first seat is the scripted player and speaks as Nathan Zachary. Its splitscreen
        // seats have no voice, and each guest speaks in the voice its pick carried.
        for (int seat = 0; seat < roster.Length; seat++)
        {
            int guest = seat - planes.Count;
            byte voice = seat == 0 ? UI.Menu.PilotVoices.Wire(UI.Menu.PilotVoices.CoopHost)
                : guest >= 0 && guest < voices.Count ? voices[guest] : (byte)0;
            roster[seat] = roster[seat] with { Voice = voice };
        }

        return (roster, seatFits.ToArray());
    }

    /// <summary>A co-op career host's field. Each guest seat of <paramref name="roster"/>, in join order, takes the wingman
    /// seat <paramref name="guestSeats"/> names (<c>CareerSorties.SeatGuests</c>) and flies that career plane's airframe. A
    /// guest left without one flies the next of <paramref name="spares"/> in a wingman seat added after the flying ones,
    /// else a loaner on <paramref name="stock"/>. A Legends act, which names no guest seats, seats its guests in
    /// <paramref name="spares"/> alone. Answers the roster and the sortie so seated.</summary>
    internal static (Net.NetSeat[] Roster, CareerSortieSpec Sortie) CareerGuestField(IReadOnlyList<Net.NetSeat> roster,
        CareerSortieSpec sortie, IReadOnlyList<int>? guestSeats, IReadOnlyList<CareerSeatSpec>? spares = null, StockLoadouts? stock = null)
    {
        var guests = Enumerable.Range(0, roster.Count).Where(s => !roster[s].FlownHere).ToList();
        var seated = guestSeats == null && spares != null
            ? Session.Career.CareerSorties.SeatLegendsGuests(sortie, guests, spares)
            : Session.Career.CareerSorties.SeatGuests(sortie, guests, guestSeats, spares, stock);
        return (CareerRoster(roster, seated), seated);
    }

    /// <summary><paramref name="roster"/> with each guest seat on the airframe of the career plane
    /// <paramref name="sortie"/> gives it, the node every copy of the seat builds from.</summary>
    internal static Net.NetSeat[] CareerRoster(IReadOnlyList<Net.NetSeat> roster, CareerSortieSpec sortie) =>
        roster.Select((seat, i) => !seat.FlownHere && CareerSeatFor(sortie, i) is { } flown
            ? seat with { PlaneNode = Flight.Hangar.StockAirframes.Node(flown.Build.Airframe) }
            : seat).ToArray();

    /// <summary><paramref name="roster"/> with <paramref name="bots"/> after its people, the host <paramref name="hostPeer"/> flying them.</summary>
    internal static Net.NetSeat[] WithBots(IReadOnlyList<Net.NetSeat> roster, IReadOnlyList<Net.SeatedBot> bots, int hostPeer)
    {
        var seats = roster.ToList();
        WarnBotsLeftOut(Net.NetSeats.AddBots(seats, hostPeer, bots), "race bot(s)", "guests");
        Net.NetSeats.Validate(seats, hostPeer);
        return seats.ToArray();
    }

    /// <summary>The career seat network seat <paramref name="seat"/> flies in <paramref name="sortie"/>: the captain's
    /// at seat 0, else the one its guest was given. Null for neither.</summary>
    internal static CareerSeatSpec? CareerSeatFor(CareerSortieSpec sortie, int seat) =>
        sortie.Seats is { } seats ? seat == 0 ? seats.FirstOrDefault() : seats.FirstOrDefault(s => s.Guest == seat) : null;

    /// <summary>A network Dogfight host's field and each seat's fit, by seat. Its own seats lead, then
    /// each guest's in <paramref name="owners"/> (one each when null), each in its seat's pick.
    /// A further seat is named as its lobby row is (<see cref="Net.NetSeats.FurtherSeatName"/>).
    /// ⚠ A guest with no pick on the wire, one whose lobby screen never stood, flies the host's first
    /// airframe on the stock fit. Each seat takes its machine's lobby team from
    /// <paramref name="teamOf"/>, by peer, else 0. A bot draws only a pair <paramref name="botArms"/> admits.</summary>
    internal static (Net.NetSeat[] Roster, Net.CoopFit[] SeatFits) VersusLaunchField(
        Net.INetTransport wire, IReadOnlyList<string> planes, IReadOnlyList<LoadoutChoice?> fits, StockLoadouts stock,
        Net.NetPlaneRules? rules = null, System.Func<int, byte>? teamOf = null,
        IReadOnlyList<VsBotEntry>? bots = null, IReadOnlyList<string>? callsignPool = null, System.Random? draws = null,
        DogfightMissionType mission = DogfightMissionType.Deathmatch, IReadOnlyList<(int Peer, int Local)>? owners = null,
        System.Func<byte, string, bool>? botArms = null)
    {
        teamOf ??= _ => 0;
        var seats = new List<Net.NetSeat>(planes.Count + wire.Peers.Count);
        var seatFits = new List<Net.CoopFit>(seats.Capacity);
        var lobby = wire as Net.NetLobby;
        // Cut to the roster's width, so the host's kill lines read what each guest's copy reads.
        string hostName = Net.SeatRosterMessage.Carried((lobby?.LocalCallsign ?? "").Trim()).Trim();
        for (int i = 0; i < planes.Count; i++)
        {
            seats.Add(new Net.NetSeat
            {
                PeerId = wire.LocalPeer,
                SeatIndex = seats.Count,
                TeamId = teamOf(wire.LocalPeer),
                FlownHere = true,
                // A host with no callsign is named as its lobby row is; every marker still reads it
                // Unknown, as the original reads a nameless player.
                Callsign = i > 0 ? Net.NetSeats.FurtherSeatName(hostName, host: true, local: i)
                    : Net.NetSeats.ShownName(hostName, host: true),
                Unnamed = i == 0 && hostName.Length == 0,
                PlaneNode = planes[i],
                // Only the first seat has a Player Information answer; a splitscreen seat has none.
                Voice = i == 0 && lobby != null ? lobby.LocalVoice : (byte)0,
            });
            seatFits.Add(CampaignLoadout.FitOf(i < fits.Count ? fits[i] : null, stock));
        }

        // A lobby's launch seats the guests its rows name; any other seats each peer once.
        var guests = owners == null
            ? System.Linq.Enumerable.Select(wire.Peers, peer => (Peer: peer, Local: 0))
            : System.Linq.Enumerable.Where(owners, owner => owner.Peer != wire.LocalPeer && System.Linq.Enumerable.Contains(wire.Peers, owner.Peer));
        foreach (var (peer, local) in guests)
        {
            if (seats.Count >= Net.NetSeats.MaxPlayers)
            {
                break;
            }

            var pick = lobby?.PickAt(peer, local);
            var chosen = pick ?? default;
            string name = pick != null ? chosen.Name.Trim() : "";
            seats.Add(new Net.NetSeat
            {
                PeerId = peer,
                SeatIndex = seats.Count,
                TeamId = teamOf(peer),
                Callsign = local > 0 ? Net.NetSeats.FurtherSeatName(lobby?.PickAt(peer, 0)?.Name, host: false, local: local)
                    : name.Length > 0 ? name
                    : $"guest {peer.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
                Unnamed = name.Length == 0 && local == 0,
                PlaneNode = pick != null ? NodeOf(wire, chosen.Airframe) : planes[0],
                Voice = pick != null ? chosen.Voice : (byte)0,
            });
            // The guest's own lobby flies its pick through the same rules, so both ends agree.
            seatFits.Add(pick != null ? rules?.Enforce(chosen.Fit) ?? chosen.Fit : default);
        }

        // The lobby's bots follow every guest on the stock fit the rules allow. Random planes and
        // missing callsigns are drawn here, on the host alone, so a guest reads a real plane off the
        // roster. The rules bind the bots as they bind the people.
        if (bots is { Count: > 0 })
        {
            var resolved = Session.Roster.BotSeats.Resolve(bots, System.Linq.Enumerable.Select(seats, seat => seat.Callsign),
                callsignPool ?? System.Array.Empty<string>(), draws ?? new System.Random(Rng.IntSeedFor(Rng.BotField)),
                oneTorpedoPerTeam: mission == DogfightMissionType.ZeppelinVsZeppelin, rules, botArms);
            int people = seats.Count;
            int left = Net.NetSeats.AddBots(seats, wire.LocalPeer, resolved);
            for (int seat = people; seat < seats.Count; seat++)
            {
                seatFits.Add(rules is { } outlaws ? Session.Roster.BotSeats.LegalFit(outlaws) : default);
            }

            WarnBotsLeftOut(left, "lobby bot(s)", "people");
            if (resolved.Count < bots.Count)
            {
                Log.Warn("core", $"net: {bots.Count - resolved.Count} lobby bot(s) left out, the plane rules refuse every stock airframe");
            }
        }

        Net.NetSeats.Validate(seats, wire.LocalPeer);
        return (seats.ToArray(), seatFits.ToArray());
    }

    /// <summary>Each seat's custom plane, by seat, null for a stock one. This machine's seats take
    /// <paramref name="customs"/> in menu order. Each guest seat takes the build its lobby pick sent
    /// for that seat when <paramref name="rules"/> admit it. Without rules a guest's pick seats no
    /// build; a co-op guest's comes from its host's hangar instead (<see cref="CoopSeatBuilds"/>).
    /// Every guest is sent these, so decals and paint stay only under rules that allow them.</summary>
    internal static Net.NetPlaneBuild?[] SeatBuildsFor(IReadOnlyList<Net.NetSeat> roster,
        IReadOnlyList<Flight.Hangar.CustomPlaneDef?> customs, Net.INetTransport wire, Net.NetPlaneRules? rules)
    {
        var builds = new Net.NetPlaneBuild?[roster.Count];
        var lobby = wire as Net.NetLobby;
        int local = 0;
        for (int seat = 0; seat < roster.Count; seat++)
        {
            // A machine's seats stand side by side in the roster. A seat's place among them is the
            // count of same-peer seats directly before it.
            local = seat > 0 && roster[seat - 1].PeerId == roster[seat].PeerId ? local + 1 : 0;
            if (roster[seat].HasPane)
            {
                int menu = Net.NetSeats.LocalOrdinal(roster, seat);
                builds[seat] = menu >= 0 && menu < customs.Count ? Flight.Hangar.CustomPlaneWire.Build(customs[menu], ModsOf(wire)) : null;
                continue;
            }

            // A bot flies a stock plane, and its peer is the host's, whose picks name no bot.
            if (roster[seat].IsBot || rules is not { } admitting || lobby?.BuildAt(roster[seat].PeerId, local) is not { } build)
            {
                continue;
            }

            // Unreachable from a lobby, which launches only on admitted planes; the log names the case.
            var refusal = admitting.Refuses(build.Airframe, build, Flight.Hangar.CustomPlaneWire.Overweight(build, ModsOf(wire)));
            if (refusal != Net.PlaneRefusal.None)
            {
                Log.Warn("core", $"net: seat {seat.ToString(System.Globalization.CultureInfo.InvariantCulture)}'s custom plane '{build.Name}' is refused ({refusal}), so it flies stock");
                continue;
            }

            builds[seat] = build;
        }

        for (int seat = 0; seat < builds.Length; seat++)
        {
            builds[seat] = builds[seat]?.Copy(rules is { AllowDecals: true }, rules is { AllowPaint: true });
        }

        return builds;
    }

    /// <summary>A co-op host's custom planes, by seat, null for a stock one. Its own seats take
    /// <paramref name="customs"/> in menu order. Each guest's seat takes the build of the hangar
    /// plane it flies, never one the guest brought. A guest's seats are matched in order, so each
    /// of a machine's players flies its own plane. Co-op relays no custom decals and no paint job.</summary>
    internal static Net.NetPlaneBuild?[] CoopSeatBuilds(IReadOnlyList<Net.NetSeat> roster,
        IReadOnlyList<Flight.Hangar.CustomPlaneDef?> customs, UI.Menu.NetPlayFeature door, Net.INetTransport wire)
    {
        var builds = SeatBuildsFor(roster, customs, wire, null);
        var guests = door.CoopGuests;
        for (int seat = 0; seat < roster.Count; seat++)
        {
            if (roster[seat].FlownHere)
            {
                continue;
            }

            int local = 0;
            for (int earlier = seat - 1; earlier >= 0 && roster[earlier].PeerId == roster[seat].PeerId; earlier--)
            {
                local++;
            }

            foreach (var guest in guests)
            {
                if (guest.Peer == roster[seat].PeerId && guest.Local == local)
                {
                    builds[seat] = guest.Build?.Copy(decals: false, paint: false);
                }
            }
        }

        return builds;
    }

    /// <summary>The custom plane a seat flown elsewhere carries: from <paramref name="launched"/> on
    /// the host that launched it, or the host's word through <paramref name="door"/> on a guest.
    /// Null for a stock seat. Its custom decals and paint job are dropped while the player hides others'
    /// (<see cref="OthersDecalsSetting"/>).</summary>
    internal static Flight.Hangar.CustomPlaneDef? SeatBuildFor(int seat, IReadOnlyList<Net.NetPlaneBuild?>? launched,
        UI.Menu.NetPlayFeature? door)
    {
        var build = launched != null
            ? seat >= 0 && seat < launched.Count ? launched[seat] : null
            : door?.SeatBuilds.TryGetValue(seat, out var told) == true ? told : null;
        return Flight.Hangar.CustomPlaneWire.Def(OthersDecalsSetting.Hidden ? build?.Copy(decals: false, paint: false) : build, door?.Mods);
    }

    /// <summary>A lobby's team names by team number, the form a session reads them in.</summary>
    internal static Dictionary<int, string> TeamNames(IReadOnlyList<Net.LobbyTeamName> teams)
    {
        var names = new Dictionary<int, string>();
        foreach (var team in teams)
        {
            names[team.Number] = team.Name;
        }

        return names;
    }

    /// <summary>A local Dogfight's or stunt race's seat roster, flown here with no wire. Its panes come
    /// first, then the spec's bots, the command line's or the join board's. Null without bots, so such a
    /// launch keeps its panes as its seats. Random planes and blank callsigns are drawn as a host draws
    /// them, under <paramref name="rules"/> where given (<see cref="CourseRules"/>), plane mods included.</summary>
    internal static Net.NetSeat[]? LocalVersusField(AircraftSpec aircraft, MatchSpec match, Messages messages, Net.NetPlaneRules? rules = null)
    {
        if (match.VsBots.Count == 0)
        {
            return null;
        }

        var seats = Net.NetSeats.LocalPanes(aircraft.Players);
        int left = Net.NetSeats.AddBots(seats, Net.NetSeats.OfflinePeer, ResolveBots(match, seats, messages, rules));
        Net.NetSeats.Validate(seats, Net.NetSeats.OfflinePeer);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        Log.Info("core", $"local roster of {seats.Count} seat(s), {seats.Count - aircraft.Players} of them bots{(left > 0 ? $", {left.ToString(inv)} left out of the {Net.NetSeats.MaxPlayers.ToString(inv)}-seat field" : "")}");
        LogBotSeats("local", seats);
        return seats.ToArray();
    }

    /// <summary>A command-line host's roster: this machine's own seats, then one per peer that got
    /// in, then the spec's bots. The remote seats fly the local pilot's airframe, the same limit a
    /// menu host has.</summary>
    internal static Net.NetSeat[] CliHostField(AircraftSpec aircraft, MatchSpec match, Net.INetTransport wire, Messages messages)
    {
        var seats = new List<Net.NetSeat>();
        for (int i = 0; i < aircraft.Players && seats.Count < Net.NetSeats.MaxPlayers; i++)
        {
            seats.Add(new Net.NetSeat
            {
                PeerId = wire.LocalPeer,
                SeatIndex = seats.Count,
                FlownHere = true,
                Callsign = Net.NetSeats.PlayerTag(i),
                Unnamed = i == 0,
                PlaneNode = i < aircraft.PlaneNames.Count ? aircraft.PlaneNames[i] : aircraft.PlaneName,
            });
        }

        foreach (int peer in wire.Peers)
        {
            if (seats.Count >= Net.NetSeats.MaxPlayers)
            {
                break;
            }

            seats.Add(new Net.NetSeat
            {
                PeerId = peer,
                SeatIndex = seats.Count,
                Callsign = $"guest {peer.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
                Unnamed = true,
                PlaneNode = aircraft.PlaneName,
            });
        }

        // The command line's bots, after every guest. Random planes and callsigns are drawn here,
        // on the host alone. The roster carries real ones to every guest, which seats no bot.
        int left = Net.NetSeats.AddBots(seats, wire.LocalPeer, ResolveBots(match, seats, messages));
        WarnBotsLeftOut(left, "bot(s)", "guests");
        Net.NetSeats.Validate(seats, wire.LocalPeer);
        Log.Info("core", $"net: host roster of {seats.Count} seat(s), {System.Linq.Enumerable.Count(seats, s => s.IsBot)} of them bots");
        LogBotSeats("net", seats);
        return seats.ToArray();
    }

    /// <summary>The spec's bots resolved for a field whose people are
    /// <paramref name="people"/>. The pilot names are read once from the message table, which
    /// nothing has loaded before the session builds; a missing table seats "Bot n". The draws take
    /// a stream of their own, a function of the master seed alone. A bot may fly a registered plane
    /// mod, named or drawn; every guest holds the host's (<see cref="Net.NetModSet"/>).</summary>
    internal static IReadOnlyList<Net.SeatedBot> ResolveBots(
        MatchSpec match, IReadOnlyList<Net.NetSeat> people, Messages messages, Net.NetPlaneRules? rules = null)
    {
        if (match.VsBots.Count == 0)
        {
            return System.Array.Empty<Net.SeatedBot>();
        }

        var pool = Session.Roster.BotSeats.CallsignPool(messages);
        return Session.Roster.BotSeats.Resolve(match.VsBots,
            System.Linq.Enumerable.Select(people, seat => seat.Callsign), pool,
            new System.Random(Rng.IntSeedFor(Rng.BotField)),
            oneTorpedoPerTeam: match.MissionType == DogfightMissionType.ZeppelinVsZeppelin, rules);
    }

    /// <summary>The rules a local race's bots draw under: the airframes the session's course leaves
    /// out barred (<see cref="Flight.Modes.Course.Limits"/>). Null where no course limits its planes.</summary>
    internal static Net.NetPlaneRules? CourseRules(ModeSpec kind, Flight.Modes.CourseLibrary library) =>
        kind is { Course: { } wanted, CourseRefusal: null }
        && library.Load(wanted.Chapter, wanted.Name, out _) is { Planes: not null } course
            ? course.Limits(default)
            : null;

    /// <summary>Why <paramref name="course"/> refuses the planes <paramref name="aircraft"/> names for each pane and
    /// <paramref name="match"/> for each bot that is not Random, or null where it admits them all (<see cref="Flight.Modes.Course.Refuses"/>).</summary>
    internal static string? CoursePlaneRefusal(AircraftSpec aircraft, MatchSpec match, Flight.Modes.Course course) =>
        course.Refuses(System.Linq.Enumerable.Concat(aircraft.PlaneNames.Count > 0 ? aircraft.PlaneNames : new[] { aircraft.PlaneName },
            System.Linq.Enumerable.OfType<string>(System.Linq.Enumerable.Select(match.VsBots, bot => bot.Plane))));

    /// <summary>Remake-only rule (docs/org/multiplayer-messages.md, the bot outlaw paragraph).
    /// The militia/airframe pairs whose def's weapons <paramref name="rules"/> allow whole
    /// (<see cref="Session.Roster.BotSeats.ArmsAdmitted"/>), read once from the install. Null while
    /// the outlaw list is not in force, which leaves the draw's candidates the whole table.</summary>
    internal static System.Func<byte, string, bool>? BotArmsUnder(Net.NetPlaneRules? rules, ZrdrSet zrdr,
        Messages messages, StockLoadouts stock)
    {
        if (rules is not { Outlawing: true } outlaws)
        {
            return null;
        }

        try
        {
            var militias = MilitiaFits.Load(zrdr, messages);
            var weapons = WeaponDefs.Load(zrdr);
            var admitted = new HashSet<(byte, string)>();
            foreach (var (militia, plane) in Session.Roster.BotSeats.Pairs)
            {
                if (Session.Roster.BotSeats.ArmsAdmitted(outlaws, militias.WeaponsFor(InstantAction.Militias[militia].Name, plane),
                        weapons, stock.Options.PylonOrdnance))
                {
                    admitted.Add((militia, plane));
                }
            }

            return (militia, plane) => admitted.Contains((militia, plane));
        }
        catch (System.Exception e)
        {
            // Fails closed: no shipped def is titled for Fortune Hunter, so the flight's own reader
            // finds it no def either, and its bots fly LegalFit.
            Log.Warn("core", $"net: cannot read the militias' defs, so every bot flies for Fortune Hunter: {e.Message}");
            return (militia, _) => InstantAction.Militias[militia].Name == InstantAction.PlayerMilitia;
        }
    }

    // The session's plane mods as the lobby under the wire holds them; none on a bare carrier.
    private static Net.NetModSet ModsOf(Net.INetTransport wire) => (wire as Net.NetLobby)?.Mods ?? Net.NetModSet.None;

    // The node a lobby airframe byte names: a row of the session's mods, read as a stock id past them.
    private static string NodeOf(Net.INetTransport wire, int row) =>
        ModsOf(wire).NodeOf(row) is { Length: > 0 } node ? node : Flight.Hangar.StockAirframes.Node(row);

    // One line per bot seat of a roster just built, prefixed by where it was built.
    private static void LogBotSeats(string where, IReadOnlyList<Net.NetSeat> seats)
    {
        foreach (var bot in seats)
        {
            if (bot.IsBot)
            {
                string militia = InstantAction.MilitiaAt(bot.Militia)?.Name ?? "no militia";
                Log.Info("core", $"{where}: bot seat {bot.SeatIndex} '{bot.Callsign}' flies {bot.PlaneNode} for {militia} (accent {bot.Accent}) at {bot.Skill.ToString().ToLowerInvariant()}");
            }
        }
    }

    // The warning for the bots a full field left out once the people named took their seats.
    private static void WarnBotsLeftOut(int left, string bots, string people)
    {
        if (left > 0)
        {
            Log.Warn("core", $"net: {left} {bots} left out, the {people} filled the {Net.NetSeats.MaxPlayers}-seat field");
        }
    }
}
