using System;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Net;
using CSVM.Session.Career;
using CSVM.Spec;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// A co-op flight of authored spawns scales its enemy aircraft's hull pair by half again per guest.
/// Those flights are a campaign mission, a Legends act and a career scenario. The count comes off the session's net
/// roster, which a guest reads from its host, so every machine flies the same hulls. Friendly
/// aircraft and neutrals keep theirs, solo play is unchanged, and a contract keeps its budget rule.
/// </summary>
public class CoopEnemyScaleTests
{
    private const ulong PatrolSeed = 14136;

    [Fact]
    public void EachGuestAddsHalfTheHull()
    {
        Assert.Equal(1f, Difficulty.CoopGuestFactor(0));
        Assert.Equal(1.5f, Difficulty.CoopGuestFactor(1));
        Assert.Equal(2.5f, Difficulty.CoopGuestFactor(3));
        Assert.Equal(1f, Difficulty.CoopGuestFactor(-2));
    }

    [Fact]
    public void OnlyAHostileSpawnTakesTheGuestsOnTopOfTheTier()
    {
        Assert.Equal(1.5f, Difficulty.FactorForSpawn(2, null, Difficulty.Hard, coopGuests: 1));
        Assert.Equal(0.75f * 2f, Difficulty.FactorForSpawn(null, null, Difficulty.Normal, coopGuests: 2));
        Assert.Equal(1f, Difficulty.FactorForSpawn(AimAssist.PlayerTeam, null, Difficulty.Hard, coopGuests: 3));
        Assert.Equal(1f, Difficulty.FactorForSpawn(AimAssist.NeutralTeam, null, Difficulty.Hard, coopGuests: 3));
        Assert.Equal(Difficulty.FactorForSpawn(2, null, Difficulty.Normal), Difficulty.FactorForSpawn(2, null, Difficulty.Normal, coopGuests: 0));
    }

    [Fact]
    public void TheFactorReachesAnEnemyHullAndNotAFriendlyOne()
    {
        var airframe = new PlaneStats { VehicleHealth = 72f, VehicleArmor = 40f };

        var enemy = airframe.WithEnemyDurability(Difficulty.FactorForSpawn(2, null, Difficulty.Hard, coopGuests: 2));
        var wingman = airframe.WithEnemyDurability(Difficulty.FactorForSpawn(AimAssist.PlayerTeam, null, Difficulty.Hard, coopGuests: 2));

        Assert.Equal((144f, 80f), (enemy.VehicleHealth!.Value, enemy.VehicleArmor!.Value));
        Assert.Same(airframe, wingman);
    }

    // Each roster flies a host bot after its people, peer 0 the host's machine.
    [Theory]
    [InlineData(new[] { 0, 0, 1 }, 2)]
    [InlineData(new[] { 0, 1, 1 }, 2)]
    [InlineData(new[] { 0, 0, 1, 2 }, 3)]
    [InlineData(new[] { 0, 1 }, 1)]
    public void HostAndGuestsCountEveryHumanSeatPastTheFirstOffTheRosterTheWireCarries(int[] peers, int guests)
    {
        int machines = peers.Max() + 1;
        var mesh = LoopbackTransport.Mesh(machines, LoopbackConditions.Perfect, new Random(588));
        for (int a = 1; a < machines; a++)
        {
            for (int b = a + 1; b < machines; b++)
            {
                mesh[a].Disconnect(b);
            }
        }

        var roster = peers.Append(0).Select((peer, seat) => new NetSeat
        {
            PeerId = peer,
            SeatIndex = seat,
            FlownHere = peer == 0,
            Pilot = seat == peers.Length ? NetPilot.Bot : NetPilot.Human,
        }).ToArray();
        var sessions = mesh.Select((wire, i) => i == 0 ? NetSession.Host(wire, roster, 588UL) : NetSession.Guest(wire)).ToArray();
        for (int i = 0; i < 4; i++)
        {
            foreach (var session in sessions)
            {
                session.Step(0.016);
            }
        }

        Assert.True(sessions.All(s => s.Joined));
        Assert.All(sessions, s => Assert.Equal(guests, NetSeats.Guests(s.Seats)));
    }

    [Fact]
    public void ASoloRosterHasNoGuests()
    {
        Assert.Equal(0, NetSeats.Guests(new[] { new NetSeat { SeatIndex = 0, FlownHere = true } }));
        Assert.Equal(0, NetSeats.Guests(System.Array.Empty<NetSeat>()));
    }

    [Fact]
    public void OnlyAuthoredSpawnsTakeTheGuests()
    {
        var cli = SessionSpec.Parse(new[] { "--mute" });
        var roster = GuestRoster(1);
        var sortie = Sortie();

        Assert.Equal(1, SessionSpec.FromCampaign(cli, "Host", 0, new[] { "player_bhawk" }, 1).WithCoopGuests(roster).Match.CoopGuests);
        Assert.Equal(1, SessionSpec.FromLegends(cli, 1, sortie, new[] { "player_bhawk" }).WithCoopGuests(roster).Match.CoopGuests);
        Assert.Equal(1, Career(cli, sortie with { Scenario = "pinned" }).WithCoopGuests(roster).Match.CoopGuests);
        Assert.Equal(1, Career(cli, sortie with { Preset = 0 }).WithCoopGuests(roster).Match.CoopGuests);
        Assert.Equal(0, Career(cli, sortie).WithCoopGuests(roster).Match.CoopGuests);
        Assert.Equal(0, cli.WithCoopGuests(roster).Match.CoopGuests);
        Assert.Equal(0, cli.Match.CoopGuests);
    }

    [Fact]
    public void AScenarioGuestBuiltFromItsHostsWordScalesAsItsHostDoes()
    {
        var cli = SessionSpec.Parse(new[] { "--mute" });
        var seated = CareerSorties.SeatGuests(Sortie() with { Scenario = "pinned" }, new[] { 1 });
        var host = Career(cli, seated);

        var word = CareerCoop.Read(CareerCoop.Write(CareerCoop.Of(host.World)!))!;
        var guest = CareerCoop.GuestSpec(cli, word, 1)!;

        var roster = GuestRoster(1);
        Assert.Equal(1, host.WithCoopGuests(roster).Match.CoopGuests);
        Assert.Equal(1, guest.WithCoopGuests(roster).Match.CoopGuests);
    }

    private static SessionSpec Career(SessionSpec cli, CareerSortieSpec sortie) =>
        SessionSpec.FromCareer(cli, "C3", sortie, new[] { "player_devastator" });

    private static CareerSortieSpec Sortie()
    {
        var seats = CareerSorties.FreshGangSeats(null).ToList();
        return CareerSorties.SortieOf(ContractBoard.FirstOffer(PatrolSeed), seats.Count - 1) with { Seats = seats };
    }

    private static NetSeat[] GuestRoster(int guests) =>
        Enumerable.Range(0, 1 + guests).Select(s => new NetSeat { SeatIndex = s, PeerId = s, FlownHere = s == 0 }).ToArray();
}
