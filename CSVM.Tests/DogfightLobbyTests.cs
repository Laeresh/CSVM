using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Net;
using CSVM.Session.Roster;
using CSVM.Spec;
using CSVM.UI.Menu;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The Dogfight lobby over a loopback mesh. The host owns the options and a greyed option cannot be
/// set. Launch waits for every pilot, and a pilot who leaves drops out of the count. A guest's pick
/// and chat reach the host.
/// </summary>
[Trait("Tier", "Quick")]
public sealed class DogfightLobbyTests
{
    private static readonly LoopbackConditions Clean = new(0.0, 0.0, 0.0);

    // Each host lobby's sockets, the host's first, so a settle steps every end.
    private static readonly Dictionary<DogfightLobby, List<NetLobby>> Steps = new();

    [Fact]
    public void AGuestsOptionSetIsRefusedAndItReadsTheHostsOptions()
    {
        var (host, guests, _) = Lobbies(2);
        var guest = guests[0];

        Assert.False(guest.SetEnvironment(3));
        Assert.False(guest.SetTimeMinutes(5));
        Assert.False(guest.SetLimitedLives(true));

        // ABLE-TO-FAIL CONTROL: the same calls on the host take, and the guest reads them.
        Assert.True(host.SetEnvironment(3));
        Assert.True(host.SetTimeMinutes(5));
        Assert.True(host.SetLimitedLives(true));
        Settle(host, guests);
        Assert.True(guest.HasOptions);
        Assert.Equal(3, guest.Options.Environment);
        Assert.Equal(5, guest.Options.TimeMinutes);
        Assert.True(guest.Options.LimitedLives);
    }

    [Fact]
    public void AGreyedOptionCannotBeSet()
    {
        var (host, _, _) = Lobbies(1);

        Assert.False(host.SetMissionType((DogfightMissionType)DogfightLobby.TypeCount));
        Assert.False(host.SetOutlawed(NetPlaneRules.Flags, true));
        Assert.Equal((byte)DogfightMissionType.Deathmatch, host.Options.MissionType);

        // ABLE-TO-FAIL CONTROL: the live type is accepted.
        Assert.True(host.SetMissionType(DogfightMissionType.Deathmatch));
    }

    [Fact]
    public void LaunchIsRefusedUntilEveryPilotIsReadyAndAnOptionChangeClearsTheMarks()
    {
        var (host, guests, _) = Lobbies(3);
        Settle(host, guests);
        Assert.False(host.CanLaunch);

        host.SetReady(true);
        guests[0].SetReady(true);
        Settle(host, guests);
        Assert.False(host.CanLaunch);
        Assert.Equal(new[] { true, true, false }, host.Players.Select(p => p.Ready));

        // ABLE-TO-FAIL CONTROL: the last mark lets the host launch, and a guest never can.
        guests[1].SetReady(true);
        Settle(host, guests);
        Assert.True(host.CanLaunch);
        Assert.False(guests[0].CanLaunch);
        Assert.True(guests[0].AllReady);

        // A new round from the host clears every mark, its own included.
        Assert.True(host.SetScore(12));
        Settle(host, guests);
        Assert.False(host.Ready);
        Assert.False(guests[0].Ready);
        Assert.False(host.CanLaunch);
    }

    [Fact]
    public void ADisconnectDropsThePeerOutOfTheCount()
    {
        var (host, guests, mesh) = Lobbies(3);
        Settle(host, guests);
        host.SetReady(true);
        guests[0].SetReady(true);
        Settle(host, guests);
        Assert.Equal(3, host.Players.Count);
        Assert.False(host.CanLaunch);

        mesh[0].Disconnect(2);
        Settle(host, guests);

        // The unready pilot left, so the two still here are every pilot.
        Assert.Equal(2, host.Players.Count);
        Assert.Equal(2, guests[0].Players.Count);
        Assert.True(host.CanLaunch);
    }

    [Fact]
    public void AGuestsPickReachesTheHostsListUnderItsName()
    {
        var (host, guests, _) = Lobbies(2, "Lucy");
        var fit = CoopFit.Of(new[] { 2, 1 }, new[] { 0, 3 });
        Assert.True(guests[0].Pick(1, fit));
        Assert.False(guests[0].Pick(DogfightLobby.AirframeCount, default));
        Settle(host, guests);

        Assert.Equal("Lucy", host.Players[1].Name);
        Assert.Equal(1, host.Players[1].Airframe);
        Assert.Equal(1, guests[0].You);
        Assert.Equal("Lucy", guests[0].Players[guests[0].You].Name);
    }

    [Fact]
    public void AReadyGuestsChangedPickReachesTheHostAndClearsItsReady()
    {
        var (host, guests, _) = Lobbies(2);
        Settle(host, guests);
        guests[0].SetReady(true);
        Settle(host, guests);
        Assert.True(host.Players[1].Ready);

        // Control: the same pick again is no change, so the guest stays Ready on both ends.
        Assert.True(guests[0].Pick(guests[0].Airframe, guests[0].Fit));
        Settle(host, guests);
        Assert.True(guests[0].Ready);
        Assert.True(host.Players[1].Ready);

        int other = (guests[0].Airframe + 1) % DogfightLobby.AirframeCount;
        Assert.True(guests[0].Pick(other, default));
        Settle(host, guests);

        Assert.False(guests[0].Ready);
        Assert.False(host.Players[1].Ready);
        Assert.Equal(other, host.Players[1].Airframe);
    }

    [Fact]
    public void AGuestNoLobbyScreenShowsSendsNoPick()
    {
        var mesh = LoopbackTransport.Mesh(2, Clean, new Random(7));
        var hostWire = new NetLobby(mesh[0]);
        var guestWire = new NetLobby(mesh[1]);
        var host = new DogfightLobby(hostWire, () => "Host");
        var guest = new DogfightLobby(guestWire, () => "Lucy", 0);
        Steps[host] = new List<NetLobby> { hostWire, guestWire };
        var guests = new List<DogfightLobby> { guest };
        guest.Pick(3, default);
        Settle(host, guests);
        Assert.Empty(hostWire.Picks);
        Assert.Equal(DogfightLobbySeat.NoPick, host.Players[1].Airframe);

        // ABLE-TO-FAIL CONTROL: once a lobby screen stands on it, the same guest's pick arrives.
        guest.Show();
        Settle(host, guests);
        Assert.Equal(3, host.Players[1].Airframe);
        Assert.Equal("Lucy", host.Players[1].Name);
    }

    [Fact]
    public void ANewLobbyRefusesACustomPlaneAtReadyUntilTheHostAllowsThem()
    {
        var (host, guests, _) = Lobbies(2);
        var guest = guests[0];
        var build = new NetPlaneBuild { Name = "Bee", Airframe = 2, Engine = 1 };
        Assert.True(guest.PickCustom(build, default));
        Settle(host, guests);

        Assert.Equal(PlaneRefusal.CustomBarred, guest.Refusal);
        Assert.False(guest.SetReady(true));
        Assert.False(guest.Ready);
        Assert.False(guests[0].SetAllowCustomPlanes(true));

        Assert.True(host.SetAllowCustomPlanes(true));
        Settle(host, guests);
        Assert.True(guest.Rules.AllowCustom);
        Assert.True(guest.SetReady(true));
        Settle(host, guests);
        Assert.True(host.Players[1].Ready);
        Assert.Equal(build, ((NetLobby)Steps[host][0]).BuildAt(1, 0));
    }

    [Fact]
    public void AGuestsOwnDecalLeavesItOnlyOnceTheHostAllowsThem()
    {
        var (host, guests, _) = Lobbies(2);
        var guest = guests[0];
        var build = new NetPlaneBuild { Name = "Bee", Airframe = 2, Engine = 1 };
        build.CustomDecals[1] = new byte[CSVM.Mech3.Paint.DecalPixels.Bytes];
        Assert.True(host.SetAllowCustomPlanes(true));
        Assert.True(guest.PickCustom(build, default));
        Settle(host, guests);
        var wire = (NetLobby)Steps[host][0];
        Assert.Equal("Bee", wire.BuildAt(1, 0)?.Name);
        Assert.Null(wire.BuildAt(1, 0)!.CustomDecals[1]);

        // ABLE-TO-FAIL CONTROL: ticking Allow Custom Decals sends the picture after all.
        Assert.True(host.SetAllowCustomDecals(true));
        Settle(host, guests);
        Assert.Equal(build, wire.BuildAt(1, 0));
    }

    [Fact]
    public void EachSeatOfAMachineFliesItsOwnCustomPlaneUnderTheHostsRules()
    {
        var (host, guests, _) = Lobbies(2, "Lucy", localSeats: 2, guestSeats: 2);
        var guest = guests[0];
        Assert.True(host.SetAllowCustomPlanes(true));
        Settle(host, guests);
        var first = new NetPlaneBuild { Name = "Bee", Airframe = 2, Engine = 1 };
        var second = new NetPlaneBuild { Name = "Moth", Airframe = 3, Engine = 1 };
        var hosts = new NetPlaneBuild { Name = "Wasp", Airframe = 6, Engine = 1 };
        Assert.True(guest.PickCustom(first, default));
        Assert.True(guest.PickCustom(second, default, local: 1));
        Assert.True(host.PickCustom(hosts, default, local: 1));
        Assert.False(guest.PickCustom(second, default, local: 4));
        Settle(host, guests);

        // The second seat's build reaches the host under its own place, beside the first's.
        var wire = (NetLobby)Steps[host][0];
        Assert.Equal((first, second), (wire.BuildAt(1, 0), wire.BuildAt(1, 1)));
        string[] planes = { "", "Wasp", "Bee", "Moth" };
        Assert.Equal(planes, host.Players.Select(p => p.Plane));
        Assert.Equal(planes, guest.Players.Select(p => p.Plane));
        Assert.Equal((3, second), (guest.SeatPick(1).Airframe, guest.SeatPick(1).Build));

        Assert.True(host.SetReady(true) && guest.SetReady(true));
        Settle(host, guests);
        Assert.True(host.CanLaunch);

        // Outlawing the second seat's airframe refuses that seat on both ends, the first's standing.
        Assert.True(host.SetOutlawComponents(true));
        Assert.True(host.SetOutlawed(NetPlaneRules.AirframeFlag + second.Airframe, true));
        Settle(host, guests);
        Assert.False(guest.SetReady(true));
        Assert.Equal(new[] { PlaneRefusal.Airframe }, guest.ReadyRefusals);
        Assert.True(host.SetReady(true));
        Settle(host, guests);
        Assert.False(host.CanLaunch);

        // A stock pick on another airframe clears the second seat's build at the host.
        Assert.True(guest.PickSeat(1, 4, default));
        Settle(host, guests);
        Assert.Equal((first, (NetPlaneBuild?)null), (wire.BuildAt(1, 0), wire.BuildAt(1, 1)));
        Assert.True(guest.SetReady(true));
        Settle(host, guests);
        Assert.True(host.CanLaunch);
    }

    [Fact]
    public void AShownHostOpensWithCustomPlanesAllowedAndAnUnshownOneDoesNot()
    {
        var (host, guests, _) = Lobbies(2);
        Assert.False(host.Rules.AllowCustom);

        host.Show();
        Settle(host, guests);
        Assert.True(host.Rules.AllowCustom);
        Assert.True(guests[0].Rules.AllowCustom);

        // ABLE-TO-FAIL CONTROL: a later showing does not tick the box the host cleared.
        Assert.True(host.SetAllowCustomPlanes(false));
        host.Show();
        Assert.False(host.Rules.AllowCustom);
    }

    [Fact]
    public void ARulesChangeClearsEveryReadyAndAnOutlawedPartIsRefused()
    {
        var (host, guests, _) = Lobbies(2);
        var guest = guests[0];
        host.SetAllowCustomPlanes(true);
        var build = new NetPlaneBuild { Name = "Bee", Airframe = 2, Engine = 4 };
        build.Guns[0] = 1;
        guest.PickCustom(build, default);
        Settle(host, guests);
        Assert.True(guest.SetReady(true));
        Settle(host, guests);
        Assert.True(host.Players[1].Ready);

        // Outlawing nitro with the list not in force changes nothing a pick is judged on.
        Assert.True(host.SetOutlawed(NetPlaneRules.NitroFlag, true));
        Settle(host, guests);
        Assert.Equal(PlaneRefusal.None, guest.Refusal);
        Assert.False(host.Players[1].Ready);

        Assert.True(host.SetOutlawComponents(true));
        Assert.True(host.SetOutlawed(NetPlaneRules.NitroFlag, true));
        Settle(host, guests);
        Assert.Equal(PlaneRefusal.Engine, guest.Refusal);
        Assert.False(guest.SetReady(true));

        // ABLE-TO-FAIL CONTROL: a stock engine under the same list is admitted.
        build.Engine = NetPlaneBuild.StockEngine;
        guest.PickCustom(build, default);
        Assert.Equal(PlaneRefusal.None, guest.Refusal);
        host.SetOutlawed(NetPlaneRules.GunFlag + 1, true);
        Settle(host, guests);
        Assert.Equal(PlaneRefusal.Gun, guest.Refusal);
    }

    [Fact]
    public void AnOutlawedAmmunitionRefusesReadyOnceAndResetsEveryGunToNone()
    {
        var (host, guests, _) = Lobbies(2);
        var guest = guests[0];
        var fit = CoopFit.Of(new[] { 3, 0 }, new[] { 5 });
        guest.Pick(1, fit);
        host.SetOutlawed(NetPlaneRules.AmmoFlag + 3, true);
        Settle(host, guests);
        Assert.Equal(fit, guest.LaunchFit);

        host.SetOutlawComponents(true);
        host.SetOutlawed(NetPlaneRules.AmmoFlag + 3, true);
        Settle(host, guests);
        Assert.Equal(NetPlaneRules.NoAmmo, guest.LaunchFit.AmmoAt(1));
        Assert.False(guest.SetReady(true));
        Assert.Equal(new[] { PlaneRefusal.Ammo }, guest.ReadyRefusals);
        Assert.Equal(NetPlaneRules.NoAmmo, guest.Fit.AmmoAt(0));
        Assert.Equal(5, guest.Fit.OrdnanceAt(0));

        // ABLE-TO-FAIL CONTROL: the reset fit is Ready at the second press, and the host sees it.
        Assert.True(guest.SetReady(true));
        Assert.Empty(guest.ReadyRefusals);
        Settle(host, guests);
        Assert.True(host.Players[1].Ready);
    }

    [Fact]
    public void TogglingOutlawComponentsEitherWayEmptiesTheListInOneRound()
    {
        RulesCounter? counter = null;
        var (host, guests, _) = Lobbies(2, hostCarrier: inner => counter = new RulesCounter(inner));
        var guest = guests[0];
        host.SetOutlawed(NetPlaneRules.AirframeFlag + 4, true);
        host.SetOutlawed(NetPlaneRules.NitroFlag, true);
        host.SetOutlawed(NetPlaneRules.AllAmmoFlag, true);
        Settle(host, guests);
        Assert.True(host.SetReady(true));
        Assert.True(guest.SetReady(true));
        Settle(host, guests);
        Assert.All(host.Players, p => Assert.True(p.Ready));
        int epoch = host.Options.Epoch;
        int sent = counter!.Sent;

        Assert.True(host.SetOutlawComponents(true));
        Settle(host, guests);
        Assert.Equal(new NetPlaneRules(false, true, 0), host.Rules);
        Assert.Equal(host.Rules, guest.Rules);
        Assert.Equal(epoch + 1, host.Options.Epoch);
        Assert.Equal(sent + 1, counter.Sent);
        Assert.False(host.Ready);
        Assert.False(guest.Ready);
        Assert.All(host.Players, p => Assert.False(p.Ready));

        // Clearing the tick empties a list set under it too.
        host.SetOutlawed(NetPlaneRules.GunFlag + 2, true);
        host.SetOutlawed(NetPlaneRules.RocketFlag + 5, true);
        Settle(host, guests);
        epoch = host.Options.Epoch;
        sent = counter.Sent;
        Assert.True(host.SetOutlawComponents(false));
        Settle(host, guests);
        Assert.Equal(default(NetPlaneRules), guest.Rules);
        Assert.Equal(epoch + 1, guest.Options.Epoch);
        Assert.Equal(sent + 1, counter.Sent);

        // ABLE-TO-FAIL CONTROL: setting the tick it already holds keeps the list and the round.
        host.SetOutlawed(NetPlaneRules.NitroFlag, true);
        epoch = host.Options.Epoch;
        Assert.True(host.SetOutlawComponents(false));
        Assert.True(host.Rules.Has(NetPlaneRules.NitroFlag));
        Assert.Equal(epoch, host.Options.Epoch);
    }

    [Fact]
    public void OutlawAllRocketsResetsThePylonsWithoutRefusingReady()
    {
        var (host, guests, _) = Lobbies(2);
        guests[0].Pick(1, CoopFit.Of(null, new[] { 5, 3 }));
        host.SetOutlawComponents(true);
        host.SetOutlawed(NetPlaneRules.AllRocketsFlag, true);
        Settle(host, guests);

        Assert.True(guests[0].SetReady(true));
        Assert.Equal(NetPlaneRules.NoRocket + 1, guests[0].Fit.OrdnanceAt(1));
    }

    [Fact]
    public void TheScoresNameEachSeatOffTheLaunchListBestFirst()
    {
        var match = new CSVM.Flight.Modes.VersusMatch(3, killTarget: 0, timeLimit: 60f);
        match.RegisterKill(2, 0);
        match.RegisterKill(2, 1);
        match.RegisterKill(1, 0);
        var names = new[] { "Zachary", "Nathan" };

        var scores = DogfightLobby.ScoresOf(match.Standings(), names);

        Assert.Equal(new[] { "P3", "Nathan", "Zachary" }, scores.Select(s => s.Name));
        Assert.Equal(new DogfightScore("P3", 2, 2, 0), scores[0]);
        Assert.Equal(2, scores[2].Deaths);
    }

    // A host flying two panes beside one bot: three seats on two lobby rows. The lobby's list and
    // the session's roster disagree from seat 1 on.
    [Fact]
    public void TheScoresNameEachSeatOffTheSessionsRosterAndMarkItsBots()
    {
        var match = new CSVM.Flight.Modes.VersusMatch(3, killTarget: 0, timeLimit: 60f);
        match.RegisterKill(2, 0);
        match.RegisterKill(2, 0);
        match.RegisterKill(1, 2);
        var launchNames = new[] { "Zachary", "Crawford" };
        var seats = new[]
        {
            new NetSeat { SeatIndex = 0, Callsign = "Zachary", FlownHere = true },
            new NetSeat { SeatIndex = 1, Callsign = "P2", FlownHere = true },
            NetSeats.Bot(0, 2, "Crawford", StockAirframes.Node(7)),
        };

        var scores = DogfightLobby.ScoresOf(match, seats);

        Assert.Equal(new[] { "Crawford", "P2", "Zachary" }, scores.Select(s => s.Name));
        Assert.Equal(new DogfightScore("Crawford", 2, 2, 1, IsBot: true), scores[0]);
        Assert.Equal(new[] { true, false, false }, scores.Select(s => s.IsBot));

        // ABLE-TO-FAIL CONTROL: the lobby's list names the second pane's line after the bot and the
        // bot's by its player tag, untagged.
        var listed = DogfightLobby.ScoresOf(match, launchNames);
        Assert.Equal(new[] { "P3", "Crawford", "Zachary" }, listed.Select(s => s.Name));
        Assert.DoesNotContain(listed, s => s.IsBot);
    }

    [Fact]
    public void ATeamMatchTagsABotsLineUnderItsTeam()
    {
        var match = new CSVM.Flight.Modes.VersusMatch(2, killTarget: 0, timeLimit: 60f);
        match.AssignTeams(new[] { 1, 2 }, new Dictionary<int, string> { [1] = "Blue", [2] = "Red" });
        match.RegisterKill(1, 0);
        var seats = new[] { new NetSeat { SeatIndex = 0, Callsign = "Zachary", FlownHere = true }, NetSeats.Bot(0, 1, "Tex", StockAirframes.Node(2)) };

        var lines = DogfightLobby.ScoresOf(match, seats);

        Assert.Equal(new[] { "Red", "Tex", "Blue", "Zachary" }, lines.Select(l => l.Name));
        Assert.Equal(new[] { false, true, false, false }, lines.Select(l => l.IsBot));
    }

    [Fact]
    public void TheListCountsItsPeopleApartFromItsBotsOnBothEnds()
    {
        var (host, guests, _) = Lobbies(2);
        Settle(host, guests);

        // ABLE-TO-FAIL CONTROL: with no bot row every row is a person.
        Assert.Equal((2, 0), (host.PeopleListed, host.BotsListed));
        Assert.Equal(4, host.FillTo(6));
        Settle(host, guests);

        Assert.Equal((2, 4), (host.PeopleListed, host.BotsListed));
        Assert.Equal((2, 4), (guests[0].PeopleListed, guests[0].BotsListed));
    }

    [Fact]
    public void ABotThatGivesItsPlaceToAPersonSaysSoInTheChatOnBothEnds()
    {
        var admitted = new HashSet<int>();
        var (host, guests, _) = Lobbies(2, "Lucy", seated: admitted.Contains);
        Settle(host, guests);
        host.FillTo(NetSeats.MaxPlayers);
        string newest = host.Bots[^1].Callsign;
        string line = DogfightLobby.YieldLine(newest);

        // ABLE-TO-FAIL CONTROL: a full field with nobody waiting posts nothing.
        Settle(host, guests);
        Assert.DoesNotContain(host.Chat, said => said.Text == line);

        admitted.Add(1);
        Settle(host, guests);
        Assert.Equal($"[{newest} left the game to make room for a player.]", line);
        Assert.Single(host.Chat, said => said.Text == line && said.Name.Length == 0);
        Assert.Single(guests[0].Chat, said => said.Text == line);
    }

    [Fact]
    public void AGuestWaitsOnTheMatchOnlyWhileItsHostFliesOneAndNoOptionsHaveCome()
    {
        var (host, guests, _) = Lobbies(2);
        var guest = guests[0];

        Assert.True(guest.WaitsOnMatch(NetSessionStatus.InMission));
        Assert.False(guest.WaitsOnMatch(NetSessionStatus.Waiting));
        Assert.False(guest.WaitsOnMatch(null));
        Assert.False(host.WaitsOnMatch(NetSessionStatus.InMission));

        // ABLE-TO-FAIL CONTROL: once the host's options land the guest is in the lobby proper.
        Settle(host, guests);
        Assert.False(guest.WaitsOnMatch(NetSessionStatus.InMission));
    }

    [Fact]
    public void LandingShowsTheScoresAndOpensANewRoundThatClearsEveryReady()
    {
        var (host, guests, _) = Lobbies(2);
        Settle(host, guests);
        host.SetReady(true);
        guests[0].SetReady(true);
        Settle(host, guests);
        Assert.True(host.CanLaunch);
        Assert.Empty(host.Scores);

        var scores = new[] { new DogfightScore("Host", 3, 3, 1) };
        host.Land(scores);
        guests[0].Land(scores);
        Settle(host, guests);

        Assert.Equal(scores, host.Scores);
        Assert.Equal(scores, guests[0].Scores);
        Assert.False(host.Ready);
        Assert.False(guests[0].Ready);
        Assert.Equal(new[] { false, false }, host.Players.Select(p => p.Ready));

        // ABLE-TO-FAIL CONTROL: both mark Ready under the new round and the host can launch again.
        host.SetReady(true);
        guests[0].SetReady(true);
        Settle(host, guests);
        Assert.True(host.CanLaunch);
    }

    [Fact]
    public void ARaceLandsItsTableOnGameScoresAndTheNextMatchReplacesIt()
    {
        var (host, _, _) = Lobbies(1);
        Assert.False(host.HasScores);
        var table = new[]
        {
            new RaceTableRow("1st  Blue", "Kestrel", "0:41.2", "", "2/3", Left: true),
            new RaceTableRow("2nd  Red", "Bloodhawk", "0:44.0", "+2.8", "1/1"),
        };
        host.Land(Array.Empty<DogfightScore>(), table);
        Assert.True(host.HasScores);
        Assert.Empty(host.Scores);
        Assert.Equal(table, host.RaceScores);
        Assert.False(host.Ready);

        // ABLE-TO-FAIL CONTROL: a Dogfight landed after it clears the race's table.
        host.Land(new[] { new DogfightScore("Host", 1, 1, 0) });
        Assert.Empty(host.RaceScores);
        Assert.True(host.HasScores);
    }

    [Fact]
    public void OneChatLineArrivesOnceOnEveryEnd()
    {
        var (host, guests, _) = Lobbies(3);
        Settle(host, guests);
        Assert.True(guests[0].Say("hello"));
        Settle(host, guests);
        Settle(host, guests);

        Assert.Single(host.Chat);
        Assert.Single(guests[0].Chat);
        Assert.Single(guests[1].Chat);
        Assert.Equal("hello", guests[1].Chat[0].Text);

        // ABLE-TO-FAIL CONTROL: an empty or overlong line is refused.
        Assert.False(host.Say("   "));
        Assert.False(host.Say(new string('x', LobbyChatMessage.MaxChars + 1)));
    }

    [Fact]
    public void AGuestsChatLineCarriesItsListNameNotTheNameItWrote()
    {
        var (host, guests, mesh) = Lobbies(3, "Lucy");
        Settle(host, guests);
        Steps[host][1].Tell(mesh[0].LocalPeer, new LobbyChatMessage("Host", "I am the host"));
        Settle(host, guests);
        Settle(host, guests);

        Assert.Equal("Lucy", Assert.Single(host.Chat).Name);
        Assert.Equal("Lucy", Assert.Single(guests[1].Chat).Name);

        // ABLE-TO-FAIL CONTROL: the host's own line keeps the host's name.
        Assert.True(host.Say("welcome"));
        Assert.Equal("Host", host.Chat[^1].Name);
    }

    [Fact]
    public void TheRulesCarryOnlyTheChosenVictoryAndTheLivesWhenLimited()
    {
        var options = new DogfightOptionsMessage(1, 2, 1, DogfightVictory.Time, 5, 40, true, 2, false);
        var rules = DogfightLobby.RulesOf(options);
        Assert.Equal(0, rules.KillTarget);
        Assert.Equal(5, rules.TimeLimitMinutes);
        Assert.Equal(2, rules.Lives);
        Assert.False(rules.AutoRespawn);

        var scored = DogfightLobby.RulesOf(options with { Victory = DogfightVictory.Score, LimitedLives = false });
        Assert.Equal(40, scored.KillTarget);
        Assert.Equal(0, scored.TimeLimitMinutes);
        Assert.Equal(0, scored.Lives);
    }

    [Fact]
    public void TheLivesBoxIsGreyedUntilLimitedAndClampsToOneToNinetyNine()
    {
        var (host, _, _) = Lobbies(1);
        Assert.False(host.Options.LimitedLives);
        Assert.True(host.Options.AutoRespawn);
        Assert.False(host.SetLives(5));

        Assert.True(host.SetLimitedLives(true));
        Assert.Equal(DogfightLobby.DefaultLives, host.Options.Lives);
        Assert.True(host.SetLives(0));
        Assert.Equal(1, host.Options.Lives);
        Assert.True(host.SetLives(250));
        Assert.Equal(DogfightLobby.MaxLives, host.Options.Lives);
        Assert.Equal(1, DogfightLobby.RulesOf(host.Options with { Lives = 0 }).Lives);

        // ABLE-TO-FAIL CONTROL: a count inside the range is taken as typed.
        Assert.True(host.SetLives(7));
        Assert.Equal(7, host.Options.Lives);
    }

    [Fact]
    public void BothLimitsArmTogetherAndTheLastOneCannotBeCleared()
    {
        var options = new DogfightOptionsMessage(1, 2, 1, DogfightVictory.Both, 5, 40, false, 3, true);
        var rules = DogfightLobby.RulesOf(options);
        Assert.Equal(40, rules.KillTarget);
        Assert.Equal(5, rules.TimeLimitMinutes);

        Assert.Equal(DogfightVictory.Both, DogfightLobby.Toggled(DogfightVictory.Time, DogfightVictory.Score));
        Assert.Equal(DogfightVictory.Score, DogfightLobby.Toggled(DogfightVictory.Both, DogfightVictory.Time));
        Assert.Equal(DogfightVictory.Time, DogfightLobby.Toggled(DogfightVictory.Both, DogfightVictory.Score));

        // ABLE-TO-FAIL CONTROL: a press on the only armed limit leaves it armed.
        Assert.Equal(DogfightVictory.Time, DogfightLobby.Toggled(DogfightVictory.Time, DogfightVictory.Time));
        Assert.Equal(DogfightVictory.Score, DogfightLobby.Toggled(DogfightVictory.Score, DogfightVictory.Score));
    }

    [Fact]
    public void GuestsFormTeamsThroughTheHostAndEveryEndReadsThem()
    {
        var (host, guests, _) = Lobbies(3, "Lucy");
        Settle(host, guests);

        Assert.True(guests[0].CreateTeam("Red Skulls"));
        Settle(host, guests);
        var teams = guests[1].Teams;
        Assert.Single(teams);
        Assert.Equal("Red Skulls", teams[0].Name);
        Assert.Equal(teams[0].Number, guests[0].OwnTeam);
        Assert.True(host.Players[1].Captain);

        Assert.True(guests[1].JoinTeam(teams[0].Number));
        Assert.True(host.CreateTeam("Blue"));
        Settle(host, guests);
        Assert.Equal(teams[0].Number, guests[1].OwnTeam);
        Assert.Equal(2, host.Teams.Count);
        Assert.Equal(host.OwnTeam, guests[0].Players[0].Team);
        Assert.Contains(guests[0].Chat, line => line.Text == "[Lucy joined team Red Skulls.]");

        // ABLE-TO-FAIL CONTROL: a pilot on a team can neither create nor join another.
        Assert.False(guests[1].CreateTeam("Other"));
        Assert.False(guests[1].JoinTeam(host.OwnTeam));
    }

    [Fact]
    public void ACaptainsLeaveDisbandsItsTeamOnEveryEnd()
    {
        var (host, guests, _) = Lobbies(3, "Lucy");
        Settle(host, guests);
        guests[0].CreateTeam("Aces");
        Settle(host, guests);
        guests[1].JoinTeam(guests[0].OwnTeam);
        Settle(host, guests);
        Assert.Equal(2, host.Players.Count(p => p.Team != 0));

        Assert.True(guests[0].LeaveTeam());
        Settle(host, guests);
        Assert.Empty(guests[1].Teams);
        Assert.All(host.Players, p => Assert.Equal(0, p.Team));
        Assert.Contains(host.Chat, line => line.Text == "[Aces disbanded.]");
    }

    [Fact]
    public void ACaptainWhoLeavesTheGameTakesItsTeamWithIt()
    {
        var (host, guests, mesh) = Lobbies(3);
        Settle(host, guests);
        guests[1].CreateTeam("Gone");
        Settle(host, guests);
        guests[0].JoinTeam(guests[1].OwnTeam);
        Settle(host, guests);
        Assert.Single(host.Teams);

        mesh[0].Disconnect(2);
        Settle(host, guests);
        Assert.Empty(host.Teams);
        Assert.Equal(0, guests[0].OwnTeam);
    }

    [Fact]
    public void AReadyPilotCannotChangeItsTeam()
    {
        var (host, guests, _) = Lobbies(2);
        Settle(host, guests);
        host.SetReady(true);
        Assert.False(host.CreateTeam("Late"));
        host.SetReady(false);
        Assert.True(host.CreateTeam("Early"));
        host.SetReady(true);
        Assert.False(host.LeaveTeam());
    }

    [Fact]
    public void TheTeamMatchesAreCaptureTheFlagZeppelinsAndATeamedOrRestrictedDeathmatch()
    {
        var deathmatch = DogfightLobby.OpeningOptions;
        Assert.False(DogfightLobby.NeedsTeams(deathmatch, teamsStand: false));
        Assert.True(DogfightLobby.NeedsTeams(deathmatch, teamsStand: true));
        Assert.True(DogfightLobby.NeedsTeams(deathmatch with { RestrictTeams = true, MinTeams = 1 }, teamsStand: false));
        Assert.False(DogfightLobby.NeedsTeams(deathmatch with { RestrictTeams = true, MinTeams = 0 }, teamsStand: false));
        Assert.True(DogfightLobby.NeedsTeams(deathmatch with { MissionType = (byte)DogfightMissionType.CaptureTheFlag }, teamsStand: false));
        Assert.True(DogfightLobby.NeedsTeams(deathmatch with { MissionType = (byte)DogfightMissionType.ZeppelinVsZeppelin }, teamsStand: false));
        Assert.False(DogfightLobby.NeedsTeams(deathmatch with { MissionType = (byte)DogfightMissionType.StuntRace }, teamsStand: true));
    }

    [Fact]
    public void ATeamlessPilotCannotStandReadyInATeamMatchAndTheHostRefusesAForgedMark()
    {
        var (host, guests, _) = Lobbies(2, "Lucy");
        Assert.True(host.SetMissionType(DogfightMissionType.CaptureTheFlag));
        Settle(host, guests);
        var guest = guests[0];
        Assert.True(guest.NeedsTeam);
        Assert.True(host.NeedsTeam);
        Assert.False(guest.SetReady(true));
        Assert.False(host.SetReady(true));
        Assert.False(guest.Ready);

        // A guest that skips its own gate is still not Ready on the host's list.
        Steps[host][1].Tell(0, new CoopPickMessage(guest.Options.Epoch, true, guest.Airframe, guest.Fit, "Lucy"));
        Settle(host, guests);
        Assert.False(host.Players[1].Ready);

        // ABLE-TO-FAIL CONTROL: on a team the same forged mark stands, and each end's own Ready takes.
        Assert.True(guest.CreateTeam("Blue"));
        Assert.True(host.CreateTeam("Red"));
        Settle(host, guests);
        Assert.False(guest.NeedsTeam);
        Assert.True(host.Players[1].Ready);
        Assert.True(guest.SetReady(true));
        Assert.True(host.SetReady(true));
    }

    [Fact]
    public void ADeathmatchAsksForATeamOnlyOnceOneStandsAndTheLostMarkStaysLost()
    {
        var (host, guests, _) = Lobbies(2);
        Settle(host, guests);
        var guest = guests[0];

        // ABLE-TO-FAIL CONTROL: a free-for-all takes a teamless Ready.
        Assert.True(guest.SetReady(true));
        Settle(host, guests);
        Assert.True(host.Players[1].Ready);

        Assert.True(host.CreateTeam("Red"));
        Settle(host, guests);
        Assert.True(guest.NeedsTeam);
        Assert.False(guest.Ready);
        Assert.False(host.Players[1].Ready);

        // Joining a team does not bring the old mark back; the pilot marks Ready again.
        Assert.True(guest.JoinTeam(host.OwnTeam));
        Settle(host, guests);
        Assert.False(guest.Ready);
        Assert.True(guest.SetReady(true));
        Settle(host, guests);
        Assert.True(host.Players[1].Ready);
    }

    [Fact]
    public void TheLaunchIsRefusedOnUnevenTeamsAndOnRestrict()
    {
        var (host, guests, _) = Lobbies(4);
        Settle(host, guests);
        Assert.Equal(TeamLaunchRefusal.None, host.LaunchRefusal);

        host.CreateTeam("Home");
        guests[0].CreateTeam("Away");
        Settle(host, guests);
        guests[1].JoinTeam(host.OwnTeam);
        guests[2].JoinTeam(host.OwnTeam);
        Settle(host, guests);
        Assert.Equal(TeamLaunchRefusal.Unbalanced, host.LaunchRefusal);

        guests[2].LeaveTeam();
        Settle(host, guests);
        Assert.Equal(TeamLaunchRefusal.Teamless, host.LaunchRefusal);

        guests[2].JoinTeam(guests[0].OwnTeam);
        Settle(host, guests);
        Assert.Equal(TeamLaunchRefusal.None, host.LaunchRefusal);

        // Restrict Number of Teams to three or more refuses two teams.
        Assert.False(host.SetMinTeams(3));
        Assert.True(host.SetRestrictTeams(true));
        Assert.True(host.SetMinTeams(3));
        Settle(host, guests);
        Assert.Equal(TeamLaunchRefusal.TooFewTeams, host.LaunchRefusal);
        Assert.Equal(3, guests[0].Options.MinTeams);
        Assert.True(guests[0].Options.RestrictTeams);
    }

    [Fact]
    public void TheTeamCountBoxesHoldTheMinimumAtOrBelowTheMaximum()
    {
        var (host, _, _) = Lobbies(1);
        Assert.True(host.SetRestrictTeams(true));
        Assert.Equal(DogfightOptionsMessage.DefaultMinTeams, host.Options.MinTeams);
        Assert.Equal(DogfightOptionsMessage.DefaultMaxTeams, host.Options.MaxTeams);
        Assert.True(host.SetMinTeams(9));
        Assert.Equal(host.Options.MaxTeams, host.Options.MinTeams);
        Assert.True(host.SetMaxTeams(1));
        Assert.Equal(host.Options.MinTeams, host.Options.MaxTeams);
        Assert.True(host.SetMaxTeams(99));
        Assert.Equal(DogfightLobby.MaxTeams, host.Options.MaxTeams);
    }

    [Fact]
    public void CaptureTheFlagFixesTwoTeamsAndGreysTheTwoEnvironmentsWithNoFlags()
    {
        var (host, guests, _) = Lobbies(2);
        Assert.True(host.SetEnvironment(0));

        Assert.True(host.SetMissionType(DogfightMissionType.CaptureTheFlag));
        Settle(host, guests);

        // Above the Clouds has no MP2 map, so the pick moves to the first environment with one.
        Assert.Equal(1, host.Options.Environment);
        Assert.False(host.SetEnvironment(0));
        Assert.False(host.SetEnvironment(5));
        Assert.True(host.SetEnvironment(4));
        Assert.True(host.Options.RestrictTeams);
        Assert.Equal(DogfightLobby.CtfTeams, host.Options.MinTeams);
        Assert.Equal(DogfightLobby.CtfTeams, host.Options.MaxTeams);
        Assert.False(host.SetRestrictTeams(false));
        Assert.False(host.SetMaxTeams(4));
        Assert.True(host.SetFlagHomeToCapture(true));
        Settle(host, guests);
        Assert.True(guests[0].Options.FlagHomeToCapture);
        var rules = DogfightLobby.RulesOf(guests[0].Options);
        Assert.Equal(DogfightMissionType.CaptureTheFlag, rules.MissionType);
        Assert.True(rules.FlagHomeToCapture);

        // ABLE-TO-FAIL CONTROL: back on Deathmatch every environment and the team boxes are live.
        Assert.True(host.SetMissionType(DogfightMissionType.Deathmatch));
        Assert.True(host.SetEnvironment(0));
        Assert.True(host.SetMaxTeams(4));
        Assert.False(host.SetFlagHomeToCapture(false));
        Assert.NotEqual(DogfightMissionType.CaptureTheFlag, DogfightLobby.RulesOf(host.Options).MissionType);
    }

    /// <summary>Each Environment row flies the world its row's number names (0x413c08). Above the
    /// Clouds is C1C, not Instant Action's C2B.</summary>
    [Fact]
    public void EachEnvironmentFliesTheChapterWhoseWorldNumberItsRowWrites()
    {
        Assert.Equal(
            new[] { "C1C", "C3", "C2", "C5", "C1", "C1B", "C4" },
            Enumerable.Range(0, DogfightLobby.EnvironmentCount).Select(DogfightLobby.ChapterOf));
        Assert.Equal(0, DogfightLobby.EnvironmentOf("C1C"));
        Assert.Equal(-1, DogfightLobby.EnvironmentOf("C2B"));
    }

    /// <summary>Every row's chapter ships MP1 for a Deathmatch and MP3 for Zeppelin vs Zeppelin. It
    /// ships MP2 exactly where the Type box offers the row to Capture the Flag.</summary>
    [ExtractedDataFact]
    public void EveryEnvironmentShipsTheMapsOfTheTypesItOffers()
    {
        static bool Ships(string chapter, string mission)
        {
            return TestZrdr.Mission(chapter, mission).Exists;
        }

        for (int environment = 0; environment < DogfightLobby.EnvironmentCount; environment++)
        {
            string chapter = DogfightLobby.ChapterOf(environment);
            Assert.True(Ships(chapter, "MP1"), $"{chapter} ships MP1");
            Assert.True(Ships(chapter, "MP3"), $"{chapter} ships MP3");
            Assert.Equal(DogfightLobby.Offers(DogfightMissionType.CaptureTheFlag, environment), Ships(chapter, "MP2"));
        }
    }

    [Fact]
    public void CaptureTheFlagRefusesATeamNumberedPastTheTwoFlags()
    {
        var (host, guests, _) = Lobbies(3);
        Assert.True(host.SetMissionType(DogfightMissionType.CaptureTheFlag));
        host.CreateTeam("One");
        Settle(host, guests);
        guests[0].CreateTeam("Two");
        Settle(host, guests);
        guests[1].CreateTeam("Three");
        Settle(host, guests);
        Assert.Equal(TeamLaunchRefusal.TooManyTeams, host.LaunchRefusal);

        // Team 1 disbands, which leaves two teams standing, numbered 2 and 3.
        host.LeaveTeam();
        Settle(host, guests);
        host.JoinTeam(guests[0].OwnTeam);
        Settle(host, guests);
        Assert.Equal(new byte[] { 2, 2, 3 }, host.Players.Select(p => p.Team).OrderBy(t => t));
        Assert.Equal(TeamLaunchRefusal.TooFewTeams, host.LaunchRefusal);

        // ABLE-TO-FAIL CONTROL: the same two teams launch a Deathmatch.
        Assert.True(host.SetMissionType(DogfightMissionType.Deathmatch));
        Assert.True(host.SetRestrictTeams(false));
        Assert.Equal(TeamLaunchRefusal.None, host.LaunchRefusal);
    }

    [Fact]
    public void ZeppelinVsZeppelinFixesTwoTeamsOnEveryEnvironmentAndLaunchesAnyTwoNumbers()
    {
        var (host, guests, _) = Lobbies(3);
        Assert.True(host.SetEnvironment(0));

        Assert.True(host.SetMissionType(DogfightMissionType.ZeppelinVsZeppelin));
        Settle(host, guests);

        // Every chapter ships MP3, so no environment is greyed.
        Assert.Equal(0, host.Options.Environment);
        Assert.True(host.SetEnvironment(5));
        Assert.True(host.Options.RestrictTeams);
        Assert.Equal(DogfightLobby.CtfTeams, host.Options.MinTeams);
        Assert.Equal(DogfightLobby.CtfTeams, host.Options.MaxTeams);
        Assert.False(host.SetRestrictTeams(false));
        Assert.False(host.SetMinTeams(1));
        Assert.False(host.SetFlagHomeToCapture(true));
        var rules = DogfightLobby.RulesOf(guests[0].Options);
        Assert.Equal(DogfightMissionType.ZeppelinVsZeppelin, rules.MissionType);

        // Two teams numbered 2 and 3 launch: the sides follow lobby order, not the numbers.
        host.CreateTeam("One");
        Settle(host, guests);
        guests[0].CreateTeam("Two");
        Settle(host, guests);
        guests[1].CreateTeam("Three");
        Settle(host, guests);
        Assert.Equal(TeamLaunchRefusal.TooManyTeams, host.LaunchRefusal);
        host.LeaveTeam();
        Settle(host, guests);
        host.JoinTeam(guests[0].OwnTeam);
        Settle(host, guests);
        Assert.Equal(TeamLaunchRefusal.None, host.LaunchRefusal);

        // ABLE-TO-FAIL CONTROL: back on Deathmatch the rules name no zeppelins.
        Assert.True(host.SetMissionType(DogfightMissionType.Deathmatch));
        Assert.NotEqual(DogfightMissionType.ZeppelinVsZeppelin, DogfightLobby.RulesOf(host.Options).MissionType);
    }

    [Fact]
    public void AStuntRaceGreysAboveTheCloudsAndEveryOptionButTheTime()
    {
        var (host, guests, _) = Lobbies(2);
        Assert.True(host.SetEnvironment(0));
        Assert.True(host.SetTimeMinutes(12));
        Assert.True(host.SetVictory(DogfightVictory.Both));

        Assert.True(host.SetMissionType(DogfightMissionType.StuntRace));
        Settle(host, guests);

        // Above the Clouds has no course, so the pick moves to the next environment with one.
        var heard = guests[0].Options;
        Assert.Equal(DogfightMissionType.StuntRace, DogfightLobby.TypeOf(heard));
        Assert.Equal(1, heard.Environment);
        Assert.Equal(DogfightLobby.StuntRaceDefaultMinutes, heard.TimeMinutes);
        Assert.Equal(DogfightVictory.Time, heard.Victory);
        for (int environment = 0; environment < DogfightLobby.EnvironmentCount; environment++)
        {
            Assert.Equal(MenuChapters.DangerZonesFor(DogfightLobby.ChapterOf(environment)), DogfightLobby.Offers(DogfightMissionType.StuntRace, environment));
        }

        Assert.False(host.SetEnvironment(0));
        Assert.True(host.SetEnvironment(4));
        Assert.True(host.SetTimeMinutes(7));
        Assert.False(host.SetVictory(DogfightVictory.Score));
        Assert.False(host.SetScore(20));
        Assert.False(host.SetLimitedLives(true));
        Assert.False(host.SetAutoRespawn(false));
        Assert.False(host.SetRestrictTeams(true));
        Assert.False(host.SetAllowCustomPlanes(false));
        Assert.False(host.SetOutlawComponents(true));
        Assert.False(host.SetOutlawed(NetPlaneRules.NitroFlag, true));

        // Picking the race again keeps the typed window.
        Assert.True(host.SetMissionType(DogfightMissionType.StuntRace));
        Settle(host, guests);
        var rules = DogfightLobby.RulesOf(guests[0].Options);
        Assert.Equal(new VersusRules(0, 7, 0, true, DogfightMissionType.StuntRace), rules);
        Assert.Equal(MenuMode.Stunt, DogfightLobby.LaunchMode(guests[0].Options));
        Assert.Equal("C1", DogfightLobby.ChapterOf(guests[0].Options.Environment));

        // ABLE-TO-FAIL CONTROL: back on Deathmatch the options and Above the Clouds are live again.
        Assert.True(host.SetMissionType(DogfightMissionType.Deathmatch));
        Assert.Equal(MenuMode.Versus, DogfightLobby.LaunchMode(host.Options));
        Assert.True(host.SetEnvironment(0));
        Assert.True(host.SetVictory(DogfightVictory.Score));
        Assert.True(host.SetLimitedLives(true));
        Assert.NotEqual(DogfightMissionType.StuntRace, DogfightLobby.RulesOf(host.Options).MissionType);
    }

    [Fact]
    public void AStuntRaceLaunchesWhateverTeamsTheGreyedBoxesStoodOn()
    {
        var (host, guests, _) = Lobbies(3);
        Assert.True(host.SetMissionType(DogfightMissionType.CaptureTheFlag));
        host.CreateTeam("One");
        Settle(host, guests);
        Assert.NotEqual(TeamLaunchRefusal.None, host.LaunchRefusal);

        Assert.True(host.SetMissionType(DogfightMissionType.StuntRace));
        Assert.True(host.Options.RestrictTeams);
        Assert.Equal(TeamLaunchRefusal.None, host.LaunchRefusal);

        // ABLE-TO-FAIL CONTROL: the same lobby on Capture the Flag is refused again.
        Assert.True(host.SetMissionType(DogfightMissionType.CaptureTheFlag));
        Assert.NotEqual(TeamLaunchRefusal.None, host.LaunchRefusal);
    }

    [Fact]
    public void AStuntRaceCrossesTheWireAsTypeThree()
    {
        var sent = new DogfightOptionsMessage(4, 4, (byte)DogfightMissionType.StuntRace, DogfightVictory.Time, 7, 40, false, 3, true);
        var wire = new byte[DogfightOptionsMessage.Size];
        Assert.Equal(DogfightOptionsMessage.Size, sent.Write(wire));
        Assert.Equal(3, wire[NetMessage.HeaderBytes + 2]);
        Assert.True(DogfightOptionsMessage.TryRead(wire, out var heard));
        Assert.Equal(sent, heard);
        Assert.Equal(DogfightMissionType.StuntRace, DogfightLobby.TypeOf(heard));
        Assert.True(DogfightLobby.IsStuntRace(heard));

        // ABLE-TO-FAIL CONTROL: the byte past the box's four flies nothing.
        Assert.False(DogfightLobby.Flies(DogfightLobby.TypeOf(heard with { MissionType = DogfightLobby.TypeCount })));
        Assert.True(DogfightLobby.Flies(DogfightLobby.TypeOf(heard)));
    }

    [Fact]
    public void AGuestReadsWhetherItsHostLandsOnGameScores()
    {
        var (host, guests, _) = Lobbies(2);
        var guest = guests[0];
        Settle(host, guests);

        // ABLE-TO-FAIL CONTROL: an unshown host, one whose lobby screen never stood, ends on its results board.
        Assert.False(guest.Options.HostLandsOnScores);

        host.Show();
        Settle(host, guests);
        Assert.True(guest.Options.HostLandsOnScores);
        Assert.Equal(host.Options.Epoch, guest.Options.Epoch);

        var wire = new byte[DogfightOptionsMessage.Size];
        guest.Options.Write(wire);
        Assert.True(DogfightOptionsMessage.TryRead(wire, out var heard));
        Assert.Equal(guest.Options, heard);
    }

    [Fact]
    public void AStuntRaceLaunchFliesTheChaptersIa1WithTheLobbysWindow()
    {
        var cli = SessionSpec.Parse(new[] { "--mission=MP2" });
        var race = SessionSpec.FromMenu(cli, "C1", new[] { "player_bhawk" }, MenuMode.Stunt, vsTimeMinutes: 7,
            missionType: DogfightMissionType.StuntRace);
        Assert.Equal(DogfightMissionType.StuntRace, race.Match.MissionType);
        Assert.Equal(SessionSpec.StuntRaceMission, race.World.Mission);
        Assert.True(race.Kind.Stunt);
        Assert.False(race.Kind.Versus);
        Assert.Equal(7, race.Match.StuntRaceMinutes);
        Assert.Equal("stunt_flying", race.World.Scenario);
        Assert.Null(race.World.IaDef);

        // ABLE-TO-FAIL CONTROL: each other type flies its own map, and no other launch races.
        var types = new[] { DogfightMissionType.Deathmatch, DogfightMissionType.CaptureTheFlag, DogfightMissionType.ZeppelinVsZeppelin };
        var maps = new[] { SessionSpec.DeathmatchMission, SessionSpec.CtfMission, SessionSpec.ZvzMission };
        for (int i = 0; i < types.Length; i++)
        {
            var dogfight = SessionSpec.FromMenu(cli, "C1", new[] { "player_bhawk" }, MenuMode.Versus, vsTimeMinutes: 7, missionType: types[i]);
            Assert.Equal(types[i], dogfight.Match.MissionType);
            Assert.Equal(maps[i], dogfight.World.Mission);
            Assert.Equal(InstantActionDef.DefaultRaceWindowMinutes, dogfight.Match.StuntRaceMinutes);
        }

        var asVersus = SessionSpec.FromMenu(cli, "C1", new[] { "player_bhawk" }, MenuMode.Versus, missionType: DogfightMissionType.StuntRace);
        Assert.Equal(DogfightMissionType.Deathmatch, asVersus.Match.MissionType);
        var solo = SessionSpec.FromMenu(cli, "C1", new[] { "player_bhawk" }, MenuMode.Stunt, vsTimeMinutes: 7);
        Assert.Equal(DogfightMissionType.Deathmatch, solo.Match.MissionType);
        Assert.Equal("MP2", solo.World.Mission);
        Assert.Equal(InstantActionDef.DefaultRaceWindowMinutes, solo.Match.StuntRaceMinutes);
    }

    [Fact]
    public void AnAddedBotIsBalancedAcrossTheTeamsUntilTheHostPlacesIt()
    {
        var (host, guests, _) = Lobbies(3);
        Settle(host, guests);

        // No team stands: the bot flies the free-for-all, on a Random plane at veteran, Ready.
        Assert.True(host.AddBot());
        var first = host.Bots[0];
        Assert.Equal((byte)0, first.Team);
        Assert.True(first.RandomPlane);
        Assert.Equal(NetBotSkill.Veteran, first.Skill);
        Assert.True(host.Players[3] is { IsBot: true, Ready: true });
        Assert.True(host.RemoveBot(first.Id));

        Assert.True(host.CreateTeam("Home"));
        Assert.True(guests[0].CreateTeam("Away"));
        Settle(host, guests);
        Assert.True(guests[1].JoinTeam(host.OwnTeam));
        Settle(host, guests);
        byte home = host.OwnTeam;
        byte away = host.Players[1].Team;

        // Home holds two and Away one, so the bot goes Away; then two and two, the first created wins.
        Assert.True(host.AddBot());
        Assert.Equal(away, host.Bots[0].Team);
        Assert.True(host.AddBot());
        Assert.Equal(home, host.Bots[1].Team);

        // The host places a bot, and the other rebalances around it: three Home against one Away.
        Assert.True(host.SetBotTeam(host.Bots[0].Id, home));
        Assert.Equal((home, true), (host.Bots[0].Team, host.Bots[0].Placed));
        Assert.Equal(away, host.Bots[1].Team);

        // Nothing moves the placed bot when the teams change after.
        Assert.True(guests[1].LeaveTeam());
        Settle(host, guests);
        Assert.Equal(home, host.Bots[0].Team);

        // ABLE-TO-FAIL CONTROL: a team that does not stand is refused. Auto hands the bot back to the
        // balancing, which now puts one bot on each side.
        Assert.False(host.SetBotTeam(host.Bots[0].Id, 9));
        Assert.True(host.SetBotTeam(host.Bots[0].Id, 0));
        Assert.False(host.Bots[0].Placed);
        Assert.Equal(new[] { home, away }, host.Bots.Select(bot => bot.Team));
    }

    // A bot's hand-set airframe answers to the outlaw list as a person's stock pick does. A bot has
    // no Ready to refuse, so a rules change puts one on a now-outlawed airframe back on Random.
    [Fact]
    public void ABotsHandSetAirframeIsHeldToTheOutlawList()
    {
        var (host, _, _) = Lobbies(1);
        Assert.True(host.AddBot() && host.AddBot());
        int fury = StockAirframes.IdOf("player_fury")!.Value;
        int warhawk = StockAirframes.IdOf("player_warhawk")!.Value;
        Assert.True(host.SetBotAirframe(host.Bots[0].Id, fury));
        Assert.True(host.SetBotAirframe(host.Bots[1].Id, warhawk));

        Assert.True(host.SetOutlawComponents(true));
        Assert.True(host.SetOutlawed(NetPlaneRules.AirframeFlag + fury, true));
        Assert.True(host.Bots[0].RandomPlane);
        Assert.Equal(warhawk, host.Bots[1].Airframe);
        Assert.False(host.SetBotAirframe(host.Bots[1].Id, fury));
        Assert.Equal(warhawk, host.Bots[1].Airframe);

        // The bot's plane list greys and steps over exactly what the setter refuses.
        Assert.False(host.AdmitsBotAirframe(fury));
        foreach (int airframe in Enumerable.Range(0, DogfightLobby.AirframeCount).Append(DogfightLobbySeat.RandomAirframe))
        {
            Assert.Equal(host.AdmitsBotAirframe(airframe), host.SetBotAirframe(host.Bots[0].Id, airframe));
        }

        // A stock gun's calibre refuses the airframe too: the Warhawk's guns are .50 and .70.
        Assert.True(host.SetOutlawed(NetPlaneRules.GunFlag + 2, true));
        Assert.True(host.Bots[1].RandomPlane);

        // ABLE-TO-FAIL CONTROL: with the list out of force the same picks take.
        Assert.True(host.SetOutlawComponents(false));
        Assert.True(host.SetBotAirframe(host.Bots[0].Id, fury));
        Assert.True(host.SetBotAirframe(host.Bots[1].Id, warhawk));
    }

    [Fact]
    public void ASoloHostsBotsOpenASecondTeamAndTheHostSetsTheOdds()
    {
        var (host, _, _) = Lobbies(1);
        Assert.True(host.CreateTeam("Me"));
        byte me = host.OwnTeam;
        Assert.Equal(4, host.FillTo(5));
        byte bots = host.Teams.Single(team => team.Name == DogfightLobby.BotTeamName).Number;
        Assert.Equal(2, host.Teams.Count);
        Assert.Equal(new[] { bots, me, bots, me }, host.Bots.Select(bot => bot.Team));
        Assert.Equal(TeamLaunchRefusal.None, host.LaunchRefusal);

        // The host puts every bot against itself: one against four launches, the odds being its own.
        foreach (var bot in host.Bots.ToList())
        {
            Assert.True(host.SetBotTeam(bot.Id, bots));
        }

        Assert.Equal(new byte[] { me, bots, bots, bots, bots }, host.Players.Select(player => player.Team));
        Assert.Equal(TeamLaunchRefusal.None, host.LaunchRefusal);

        // ABLE-TO-FAIL CONTROL: with nobody on a team and every bot on Auto, the bots fly the
        // free-for-all and their team is gone.
        Assert.True(host.LeaveTeam());
        foreach (var bot in host.Bots.ToList())
        {
            Assert.True(host.SetBotTeam(bot.Id, 0));
        }

        Assert.Empty(host.Teams);
        Assert.False(host.Teamed);
    }

    [Fact]
    public void ABotsTeamGivesWayOncePeopleFormTwoTeams()
    {
        var (host, guests, _) = Lobbies(2);
        Settle(host, guests);
        Assert.True(host.CreateTeam("Home"));
        Assert.Equal(2, host.FillTo(4));
        Settle(host, guests);
        Assert.Contains(host.Teams, team => team.Name == DogfightLobby.BotTeamName);

        // The guest's own team makes two sides of people, so the bots join them and theirs goes.
        Assert.True(guests[0].CreateTeam("Away"));
        Settle(host, guests);
        Assert.Equal(new[] { "Home", "Away" }, host.Teams.Select(team => team.Name));
        Assert.Equal(new[] { host.OwnTeam, host.Players[1].Team }, host.Bots.Select(bot => bot.Team));

        // ABLE-TO-FAIL CONTROL: a Stunt Race flies no teams, so it puts no bot on one.
        Assert.True(host.SetMissionType(DogfightMissionType.StuntRace));
        Settle(host, guests);
        Assert.All(host.Bots, bot => Assert.Equal(0, bot.Team));
    }

    [Fact]
    public void FillToStopsAtItsCountAndAtSixteenPilots()
    {
        var (host, guests, _) = Lobbies(3);
        host.CallsignPool = new[] { "Winthrop", "Crawford", "Steele", "Tex" };
        Settle(host, guests);

        Assert.Equal(3, host.FillTo(6));
        Assert.Equal(6, host.FieldSeats);
        Assert.Equal(0, host.FillTo(5));
        Assert.Equal(3, host.Bots.Count);

        // Sixteen pilots at most, however many the count asks, and Add stops there too.
        Assert.Equal(10, host.FillTo(40));
        Assert.Equal(NetSeats.MaxPlayers, host.FieldSeats);
        Assert.Equal(0, host.BotRoom);
        Assert.False(host.AddBot());

        // Four pool names, then "Bot n"; no two rows share a name.
        var names = host.Bots.Select(b => b.Callsign).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(4, names.Count(n => host.CallsignPool.Contains(n)));
        Assert.All(names, n => Assert.True(n.Length <= BotSeats.CallsignLimit));

        // ABLE-TO-FAIL CONTROL: a host flying two splitscreen seats has one bot fewer of room.
        var (split, _, _) = Lobbies(1, localSeats: 2);
        Assert.Equal(14, split.FillTo(NetSeats.MaxPlayers));
    }

    [Fact]
    public void ABotRowIsEditedAndRemovedOnTheHostAloneWhileItIsNotReady()
    {
        var (host, guests, _) = Lobbies(2, "Lucy");
        Settle(host, guests);
        host.FillTo(4);
        var (a, b) = (host.Bots[0].Id, host.Bots[1].Id);

        Assert.True(host.SetBotAirframe(a, 7));
        Assert.True(host.SetBotSkill(a, NetBotSkill.Ace));
        Assert.True(host.SetBotCallsign(a, "  The Red Baron Jr  "));
        Assert.Equal(new DogfightBot(a, "The Red Baro", 7, NetBotSkill.Ace, 0), host.BotById(a));
        Assert.Equal(a, host.BotAt(2));
        Assert.Equal(b, host.BotAt(3));
        Assert.Equal(-1, host.BotAt(1));

        // A blank name, a person's name, another bot's, a plane past the eleven and a guest's edit are refused.
        Assert.False(host.SetBotCallsign(a, "   "));
        Assert.False(host.SetBotCallsign(a, "lucy"));
        Assert.False(host.SetBotCallsign(b, "the red baro"));
        Assert.False(host.SetBotAirframe(a, DogfightLobby.AirframeCount));
        Assert.False(guests[0].AddBot());
        Assert.False(guests[0].RemoveBot(a));

        Assert.True(host.RemoveBot(a));
        Assert.Null(host.BotById(a));
        Assert.Equal(b, host.BotAt(2));
        Assert.False(host.RemoveBot(a));

        // ABLE-TO-FAIL CONTROL: a Ready host's bot rows are locked, as its options are.
        host.SetReady(true);
        Assert.False(host.AddBot());
        Assert.False(host.SetBotSkill(b, NetBotSkill.Novice));
        Assert.False(host.RemoveBot(b));
        host.SetReady(false);
        Assert.True(host.RemoveBot(b));
        Assert.Empty(host.Bots);
    }

    [Fact]
    public void BotRowsSurviveAMatchAndItsReturnToTheLobby()
    {
        var (host, guests, _) = Lobbies(2, "Lucy");
        Settle(host, guests);
        host.FillTo(4);
        Assert.True(host.SetBotAirframe(host.Bots[1].Id, 3));
        var kept = host.Bots.ToArray();

        host.Launched();
        Assert.Equal(new[] { "Host", "Lucy", kept[0].Callsign, kept[1].Callsign }, host.LaunchNames);
        host.Land(new[] { new DogfightScore("Lucy", 2, 2, 0) });
        Settle(host, guests);

        Assert.Equal(kept, host.Bots);
        Assert.Equal(4, guests[0].Players.Count);
        Assert.True(guests[0].Players[3] is { IsBot: true, Airframe: 3 });

        // ABLE-TO-FAIL CONTROL: the lobby's own round moved on, so the rows were not frozen with it.
        Assert.False(host.Ready);
        Assert.True(host.AddBot());
    }

    [Fact]
    public void AHostAndItsBotsOnOneTeamAreRefusedAsOneStandingTeam()
    {
        var (host, _, _) = Lobbies(1);
        Assert.True(host.CreateTeam("Solo"));
        Assert.Equal(TeamLaunchRefusal.NotEnoughPlayers, host.LaunchRefusal);

        // The host places the bot on its own team, two players on one team: langui 10519.
        Assert.True(host.AddBot());
        Assert.True(host.SetBotTeam(host.Bots[0].Id, host.OwnTeam));
        Assert.Single(host.Teams);
        Assert.Equal(TeamLaunchRefusal.TooFewTeams, host.LaunchRefusal);
        Assert.True(host.Teamed);

        // ABLE-TO-FAIL CONTROL: on Auto the bot opens a second team, and with no team standing the
        // two fly a free-for-all.
        Assert.True(host.SetBotTeam(host.Bots[0].Id, 0));
        Assert.Equal(TeamLaunchRefusal.None, host.LaunchRefusal);
        Assert.True(host.LeaveTeam());
        Assert.False(host.Teamed);
        Assert.Equal(TeamLaunchRefusal.None, host.LaunchRefusal);

        // Bots on two people's teams balance them. A host placing both on its own team still launches,
        // since with bots in the field the host sets the odds.
        var (mixed, others, _) = Lobbies(2);
        Settle(mixed, others);
        mixed.CreateTeam("Home");
        others[0].CreateTeam("Away");
        Settle(mixed, others);
        Assert.Equal(2, mixed.FillTo(4));
        Assert.Equal(TeamLaunchRefusal.None, mixed.LaunchRefusal);
        Assert.True(mixed.SetBotTeam(mixed.Bots[0].Id, mixed.OwnTeam));
        Assert.True(mixed.SetBotTeam(mixed.Bots[1].Id, mixed.OwnTeam));
        Assert.Equal(TeamLaunchRefusal.None, mixed.LaunchRefusal);
    }

    [Fact]
    public void BotRowsFlyEveryType()
    {
        var (host, _, _) = Lobbies(1);
        Assert.True(host.AddBot());
        Assert.Single(host.LaunchBots);

        // Zeppelin vs Zeppelin, Capture the Flag and the Stunt Race give their bots objectives. Each
        // takes a new row and launches every row standing.
        int rows = 1;
        foreach (var type in new[] { DogfightMissionType.ZeppelinVsZeppelin, DogfightMissionType.CaptureTheFlag, DogfightMissionType.StuntRace })
        {
            Assert.True(host.SetMissionType(type));
            Assert.True(host.AddBot());
            rows++;
            Assert.Equal(rows, host.LaunchBots.Count);
        }

        // ABLE-TO-FAIL CONTROL: the rows a Stunt Race launches are the rows standing, so a removed one goes.
        Assert.True(host.RemoveBot(host.Bots[0].Id));
        Assert.Equal(rows - 1, host.LaunchBots.Count);
    }

    [Fact]
    public void AGuestReadsTheHostsBotRowsAndCannotTouchThem()
    {
        var (host, guests, _) = Lobbies(2, "Lucy");
        host.CreateTeam("Home");
        Settle(host, guests);
        host.FillTo(3);
        Assert.True(host.SetBotSkill(host.Bots[0].Id, NetBotSkill.Novice));
        Settle(host, guests);

        var guest = guests[0];
        var row = guest.Players[2];
        Assert.True(row.IsBot);
        Assert.Equal((host.Bots[0].Callsign, DogfightLobbySeat.RandomAirframe, NetBotSkill.Novice, host.Bots[0].Team, true),
            (row.Name, row.Airframe, row.Skill, row.Team, row.Ready));
        Assert.False(guest.Players[1].IsBot);
        Assert.Empty(guest.Bots);
        Assert.Equal(-1, guest.BotAt(2));

        // ABLE-TO-FAIL CONTROL: a bot edit on the host reaches the guest's row on the next step.
        Assert.True(host.SetBotAirframe(host.Bots[0].Id, 9));
        Settle(host, guests);
        Assert.Equal(9, guest.Players[2].Airframe);
    }

    [Fact]
    public void ALaunchDrawsRandomPlanesOnTheHostAndSeatsTheBotsAfterTheGuests()
    {
        var (host, guests, _) = Lobbies(3, "Lucy");
        Settle(host, guests);
        host.FillTo(6);
        Assert.True(host.SetBotAirframe(host.Bots[1].Id, 7));

        var entries = host.LaunchBots;
        Assert.Equal(new string?[] { null, StockAirframes.Node(7), null }, entries.Select(e => e.Plane));
        Assert.Equal(host.Bots.Select(b => b.Callsign), entries.Select(e => e.Callsign));

        // The host's field as the launch builds it: its seat, each guest's, then the bots.
        var people = new List<NetSeat>
        {
            new() { PeerId = 0, SeatIndex = 0, FlownHere = true, Callsign = "Host", PlaneNode = StockAirframes.Node(0) },
            new() { PeerId = 1, SeatIndex = 1, Callsign = "Lucy", PlaneNode = StockAirframes.Node(1) },
            new() { PeerId = 2, SeatIndex = 2, Callsign = "Lucy2", PlaneNode = StockAirframes.Node(2) },
        };
        var resolved = BotSeats.Resolve(entries, people.Select(s => s.Callsign), Array.Empty<string>(), new Random(5));
        Assert.Equal(0, NetSeats.AddBots(people, 0, resolved));
        NetSeats.Validate(people, 0);
        Assert.Equal(new[] { false, false, false, true, true, true }, people.Select(s => s.IsBot));
        Assert.All(people.Skip(3), seat => Assert.Contains(seat.PlaneNode, StockAirframes.Nodes));
        Assert.Equal(StockAirframes.Node(7), people[4].PlaneNode);
        Assert.Equal(host.Bots.Select(b => b.Callsign), people.Skip(3).Select(s => s.Callsign));

        // ABLE-TO-FAIL CONTROL: a guest's lobby hands the launch no bots of its own.
        Assert.Empty(guests[0].LaunchBots);
    }

    // A host's plane mods are rows of every lobby. A guest hears the set on connect and picks the
    // mod's row, and the host's launch seats the mod's id. A bot on a mod row launches on it and is
    // listed under that row.
    [Fact]
    public void AHostsPlaneModIsALobbyRowTheLaunchSeatsByItsId()
    {
        var mods = new NetModSet(new[] { new NetMod("avenger_e1c", new string('e', 64), 4) });
        var (host, guests, _) = Lobbies(2, "Lucy", hostMods: mods);
        Settle(host, guests);
        Assert.Equal(12, guests[0].Mods.Rows);
        Assert.True(guests[0].Pick(11, default));
        host.FillTo(3);
        Assert.True(host.SetBotAirframe(host.Bots[0].Id, 11));
        Settle(host, guests);

        var stock = Flight.Weapons.StockLoadouts.Load(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "stock_loadouts.json"));
        var (roster, _) = Launch.SeatFields.VersusLaunchField(Steps[host][0], new[] { "player_fury" }, new Flight.Weapons.LoadoutChoice?[] { null }, stock);
        Assert.Equal(new[] { "player_fury", "avenger_e1c" }, roster.Select(s => s.PlaneNode));
        Assert.Equal(new string?[] { "avenger_e1c" }, host.LaunchBots.Select(b => b.Plane));
        Assert.Equal((byte)4, host.Bots[0].Airframe);
        Assert.Contains(guests[0].Players, row => row.IsBot && row.Airframe == 11);

        // ABLE-TO-FAIL CONTROL: past the host's rows nothing is picked, and a lobby whose host holds no
        // mod offers the stock eleven alone.
        Assert.False(guests[0].Pick(12, default));
        var (plain, plainGuests, _) = Lobbies(2, "Ann");
        Settle(plain, plainGuests);
        Assert.Equal(11, plainGuests[0].Mods.Rows);
        Assert.False(plainGuests[0].Pick(11, default));
    }

    // Seated stands in for the door's admission, so a test can seat a guest after the field fills.
    [Fact]
    public void AGuestSeatedOnAFullFieldTakesTheNewestBotsPlaceInJoinOrder()
    {
        var admitted = new HashSet<int>();
        var (host, guests, mesh) = Lobbies(3, "Lucy", seated: admitted.Contains);
        Settle(host, guests);
        Assert.Equal(NetSeats.MaxPlayers - 1, host.FillTo(NetSeats.MaxPlayers));
        var full = host.Bots.ToArray();
        Assert.Equal(full.Max(b => b.Id), full[^1].Id);

        // ABLE-TO-FAIL CONTROL: a lobby nobody steps, as a host's door leaves it in flight, lets no
        // bot go however many people are seated.
        admitted.Add(1);
        Steps[host].ForEach(wire => wire.Step(0.016));
        Assert.Equal(full, host.Bots);
        Assert.Equal(NetSeats.MaxPlayers + 1, host.FieldSeats);

        Settle(host, guests);
        Assert.Equal(full.Take(14), host.Bots);
        Assert.Equal(NetSeats.MaxPlayers, host.FieldSeats);
        Assert.Equal(NetSeats.MaxPlayers, guests[0].Players.Count);
        Assert.Equal(1, guests[0].You);
        Assert.Equal(("Lucy", false), (guests[0].Players[1].Name, guests[0].Players[1].IsBot));
        Assert.DoesNotContain(guests[0].Players, row => row.Name == full[^1].Callsign);

        // A second guest takes the next newest; then a guest who leaves is not replaced.
        admitted.Add(2);
        Settle(host, guests);
        Assert.Equal(full.Take(13), host.Bots);
        Assert.Equal(2, guests[1].You);
        mesh[0].Disconnect(1);
        Settle(host, guests);
        Assert.Equal(full.Take(13), host.Bots);
        Assert.Equal(1, host.BotRoom);
    }

    // A bot named while the person was not yet seated, the case AddBot's own check cannot see.
    [Fact]
    public void ABotWhoseCallsignAJoiningPersonHoldsDrawsAFreshOne()
    {
        var admitted = new HashSet<int>();
        var (host, guests, _) = Lobbies(3, "Lucy", seated: admitted.Contains);
        Settle(host, guests);
        Assert.True(host.AddBot() && host.AddBot());
        int named = host.Bots[0].Id;
        Assert.True(host.SetBotCallsign(named, "lucy"));
        string other = host.Bots[1].Callsign;

        // ABLE-TO-FAIL CONTROL: with nobody seated under the name, the bot keeps it.
        Settle(host, guests);
        Assert.Equal("lucy", host.Bots[0].Callsign);

        admitted.Add(1);
        Settle(host, guests);
        Assert.Equal(named, host.Bots[0].Id);
        Assert.NotEqual("lucy", host.Bots[0].Callsign, StringComparer.OrdinalIgnoreCase);
        Assert.NotEqual(other, host.Bots[0].Callsign);
        Assert.Equal(other, host.Bots[1].Callsign);
        Assert.Single(guests[0].Players, row => string.Equals(row.Name, "Lucy", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ABotYieldsOnlyWhenTheFieldIsFullCountingTheHostsSplitscreenSeats()
    {
        // ABLE-TO-FAIL CONTROL: a guest seated where the field has room takes no bot's place.
        var room = new HashSet<int>();
        var (roomy, others, _) = Lobbies(2, seated: room.Contains);
        Settle(roomy, others);
        Assert.Equal(14, roomy.FillTo(NetSeats.MaxPlayers - 1));
        room.Add(1);
        Settle(roomy, others);
        Assert.Equal(14, roomy.Bots.Count);
        Assert.Equal(NetSeats.MaxPlayers, roomy.FieldSeats);

        // A host flying two seats fills to sixteen pilots, a row each, and a guest still frees one.
        var admitted = new HashSet<int>();
        var (split, guests, _) = Lobbies(2, localSeats: 2, seated: admitted.Contains);
        Settle(split, guests);
        Assert.Equal(14, split.FillTo(NetSeats.MaxPlayers));
        admitted.Add(1);
        Settle(split, guests);
        Assert.Equal(13, split.Bots.Count);
        Assert.Equal(NetSeats.MaxPlayers, split.FieldSeats);
        Assert.Equal(NetSeats.MaxPlayers, split.Players.Count);
        Assert.Equal("Host P2", split.Players[1].Name);
    }

    [Fact]
    public void EverySeatAMachineFliesHasItsOwnRowPickAndReady()
    {
        var (host, guests, mesh) = Lobbies(2, "Lucy", localSeats: 2, guestSeats: 2);
        var guest = guests[0];
        Settle(host, guests);
        Assert.True(guest.PickSeat(1, 7, default));
        Assert.False(guest.PickSeat(0, 7, default));
        Settle(host, guests);

        Assert.Equal(new[] { "Host", "Host P2", "Lucy", "Lucy P2" }, host.Players.Select(p => p.Name));
        Assert.Equal(new[] { "Host", "Host P2", "Lucy", "Lucy P2" }, guest.Players.Select(p => p.Name));
        Assert.Equal((4, 2, 2), (host.FieldSeats, guest.You, guest.SeatsFlown));
        Assert.Equal(7, host.Players[3].Airframe);
        Assert.Equal((-1, mesh[1].LocalPeer, mesh[1].LocalPeer), (host.PeerAt(1), host.PeerAt(2), host.PeerAt(3)));

        // One Ready stands for every seat of its machine, and the host waits on each row.
        Assert.True(host.SetReady(true));
        Settle(host, guests);
        Assert.False(host.CanLaunch);
        Assert.True(guest.SetReady(true));
        Settle(host, guests);
        Assert.True(host.Players.All(p => p.Ready) && host.CanLaunch);

        // A changed further seat clears its machine's Ready on both ends.
        Assert.True(guest.PickSeat(1, 3, default));
        Settle(host, guests);
        Assert.False(guest.Ready);
        Assert.Equal((3, false), (host.Players[3].Airframe, host.Players[3].Ready));

        // ABLE-TO-FAIL CONTROL: a guest asking one seat stands on one row.
        var (single, alone, _) = Lobbies(2, "Lucy", localSeats: 2);
        Settle(single, alone);
        Assert.Equal(new[] { "Host", "Host P2", "Lucy" }, single.Players.Select(p => p.Name));
        Assert.Equal(1, alone[0].SeatsFlown);
    }

    [Fact]
    public void AFurtherSeatReadsItsMachinesCallsignAndItsPaneNumber()
    {
        // A guest that has not heard the host's list names its own seats the same way.
        var (host, guests, _) = Lobbies(2, "Gabriel", localSeats: 2, guestSeats: 3);
        Assert.Equal(new[] { "Gabriel", "Gabriel P2", "Gabriel P3" }, guests[0].Players.Select(p => p.Name));
        Settle(host, guests);

        // Each further seat counts its pane on its own machine, never its place in the whole list.
        string[] names = { "Host", "Host P2", "Gabriel", "Gabriel P2", "Gabriel P3" };
        Assert.Equal(names, host.Players.Select(p => p.Name));
        Assert.Equal(names, guests[0].Players.Select(p => p.Name));
        Assert.Equal((2, 3), (guests[0].You, guests[0].SeatsFlown));

        // Machines with no callsign: each further seat reads the name its first row shows, before
        // the guest hears the host's list and after.
        var (bare, unnamed, _) = Lobbies(2, localSeats: 2, guestSeats: 3, hostName: "");
        Assert.Equal(new[] { "Pilot", "Pilot P2", "Pilot P3" }, unnamed[0].Players.Select(p => p.Name));
        Settle(bare, unnamed);
        string[] stand = { "Host", "Host P2", "Pilot", "Pilot P2", "Pilot P3" };
        Assert.Equal(stand, bare.Players.Select(p => p.Name));
        Assert.Equal(stand, unnamed[0].Players.Select(p => p.Name));
    }

    [Fact]
    public void AFurtherSeatsWholeNameRidesTheRosterAndTheList()
    {
        Assert.Equal("Gabriel P2", NetSeats.FurtherSeatName("Gabriel", host: false, local: 1));
        Assert.Equal("Host P2", NetSeats.FurtherSeatName(" ", host: true, local: 1));
        Assert.Equal("Pilot P3", NetSeats.FurtherSeatName(null, host: false, local: 2));

        // The widest name the Callsign box allows, twelve three-byte characters, keeps its pane tag
        // on both wires.
        string widest = NetSeats.FurtherSeatName(new string('€', NetPlayerInfo.CallsignLimit), host: false, local: 3);
        var roster = new byte[SeatRosterMessage.SizeFor(1)];
        new SeatRosterMessage(1u, new[] { new NetSeatEntry(0, 0, "plane0", true, widest) }).Write(roster);
        Assert.True(SeatRosterMessage.TryRead(roster, out var seats));
        Assert.Equal(widest, seats.Seats[0].Callsign);
        var list = new byte[DogfightRosterMessage.Size];
        new DogfightRosterMessage(1, 0, new[] { new DogfightLobbySeat(widest, 0, false, false) }).Write(list);
        Assert.True(DogfightRosterMessage.TryRead(list, out var rows));
        Assert.Equal(widest, rows.Rows[0].Name);
        Assert.True(SeatRosterMessage.SizeFor(SeatRosterMessage.MaxSeats) <= NetSession.SendBufferBytes);
    }

    [Fact]
    public void ASeatGivenAfterTheReadyClearsItAndFliesNothingUnpicked()
    {
        // A guest joined with two seats and given one marks Ready on it; the host can launch.
        int given = 1;
        var (host, guests, _) = Lobbies(2, "Lucy", guestSeats: 2, seatsOf: _ => given);
        var guest = guests[0];
        Settle(host, guests);
        Assert.Equal(1, guest.SeatsFlown);
        Assert.True(host.SetReady(true));
        Assert.True(guest.SetReady(true));
        Settle(host, guests);
        Assert.True(host.CanLaunch);

        // The second seat is given. On the host's very next step its row stands not Ready, since
        // the guest's mark never covered it, and the guest's own mark clears.
        given = 2;
        host.Step();
        Assert.Equal(3, host.Players.Count);
        Assert.False(host.Players[2].Ready);
        Assert.False(host.CanLaunch);
        Settle(host, guests);
        Assert.Equal(2, guest.SeatsFlown);
        Assert.False(guest.Ready);
        Assert.False(host.Players[1].Ready);

        // Ready again over both seats stands for both.
        Assert.True(guest.SetReady(true));
        Settle(host, guests);
        Assert.True(host.CanLaunch);

        // A seat taken away clears the mark too, and given back it stays cleared: no Ready returns
        // without a new mark.
        given = 1;
        Settle(host, guests);
        Assert.False(guest.Ready);
        Assert.False(host.CanLaunch);
        given = 2;
        Settle(host, guests);
        Assert.False(guest.Ready);
        Assert.False(host.Players[1].Ready || host.Players[2].Ready);
        Assert.False(host.CanLaunch);
    }

    [Fact]
    public void TheTeamSizesCountEverySeatOfAGuestsMachine()
    {
        foreach (var (seats, refusal) in new[] { (3, TeamLaunchRefusal.Unbalanced), (2, TeamLaunchRefusal.None) })
        {
            // A one-seat host on Red against a guest's machine on Blue; two seats is the control.
            var (host, guests, _) = Lobbies(2, "Lucy", guestSeats: seats);
            Settle(host, guests);
            Assert.True(host.CreateTeam("Red"));
            Settle(host, guests);
            Assert.True(guests[0].CreateTeam("Blue"));
            Settle(host, guests);
            Assert.Equal(seats + 1, host.Players.Count);
            Assert.Equal(refusal, host.LaunchRefusal);
        }
    }

    private static (DogfightLobby Host, List<DogfightLobby> Guests, IReadOnlyList<LoopbackTransport> Mesh) Lobbies(
        int players, string guestName = "", Func<INetTransport, INetTransport>? hostCarrier = null, int localSeats = 1,
        Func<int, bool>? seated = null, int guestSeats = 1, Func<int, int>? seatsOf = null, string hostName = "Host",
        NetModSet? hostMods = null)
    {
        var mesh = LoopbackTransport.Mesh(players, Clean, new Random(players));
        var hostWire = new NetLobby(hostCarrier?.Invoke(mesh[0]) ?? mesh[0], mods: hostMods);
        var host = new DogfightLobby(hostWire, () => hostName)
        {
            LocalSeats = () => localSeats,
            SeatsOf = seatsOf ?? hostWire.SeatsWanted,
            BotDraws = new Random(players),
            Seated = seated ?? (_ => true),
        };
        var guests = new List<DogfightLobby>();
        var wires = new List<NetLobby> { hostWire };
        for (int i = 1; i < players; i++)
        {
            var wire = new NetLobby(mesh[i]);
            wires.Add(wire);
            var guest = new DogfightLobby(wire, () => guestName, 0) { LocalSeats = () => guestSeats };
            guest.Show();
            guests.Add(guest);
        }

        Steps[host] = wires;
        return (host, guests, mesh);
    }

    // Every end steps its socket and then its lobby, four times over, which settles a relayed line.
    private static void Settle(DogfightLobby host, List<DogfightLobby> guests)
    {
        var wires = Steps[host];
        for (int round = 0; round < 4; round++)
        {
            wires[0].Step(0.016);
            host.Step();
            for (int i = 0; i < guests.Count; i++)
            {
                wires[i + 1].Step(0.016);
                guests[i].Step();
            }
        }
    }

    // The host's carrier, counting the plane rules messages it sends.
    private sealed class RulesCounter : INetTransport
    {
        private readonly INetTransport _inner;

        public RulesCounter(INetTransport inner) => _inner = inner;

        public int Sent { get; private set; }

        public int LocalPeer => _inner.LocalPeer;

        public IReadOnlyList<int> Peers => _inner.Peers;

        public void Bind(INetTransportListener listener) => _inner.Bind(listener);

        public void Send(int peer, ReadOnlySpan<byte> payload, NetReliability reliability, int channel = 0)
        {
            if (NetMessage.TryReadHeader(payload, out var type, out _) && type == NetMessageType.LobbyPlaneRules)
            {
                Sent++;
            }

            _inner.Send(peer, payload, reliability, channel);
        }

        public void Disconnect(int peer) => _inner.Disconnect(peer);

        public void Step(double dt) => _inner.Step(dt);
    }
}