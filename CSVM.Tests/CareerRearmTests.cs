using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The flight check's REARM (#462): one press buys the whole packages and racks the seats' chosen loads lack in the hold.
/// It buys through the Market tab's prices, ledger line and stock.</summary>
[Trait("Tier", "Quick")]
public class CareerRearmTests
{
    private const string Rocket = "wep_06";
    private static readonly AmmoLine Ap = new(2, AmmoKind.ArmourPiercing);

    [Fact]
    public void AShortHold_IsFilledExactly_ByWholePackages_AsMarketBuys()
    {
        var state = Gang(100_000);
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        state.Hold.AddRounds(Ap, 500);
        state.Hold.AddRockets(Rocket, 1);
        var seats = Seats(state);
        int cash = state.Ledger.Cash, entries = state.Ledger.Entries.Count;

        // Two seats of two single .50s at 1,000 rounds a gun claim 4,000 against the hold's 500: two packages of 2,000.
        // Seat 0's rack of three against the one rocket held: one rack.
        var lines = state.Market.Rearm(seats, Cluster);
        Assert.Equal(new[] { new RearmLine(Ap, null, 2, 2 * state.Market.PackageBuyPrice(Ap), null), new RearmLine(null, Rocket, 1, state.Market.RackBuyPrice(Rocket), null) }, lines);
        Assert.Equal((4500, 4), (state.Hold.RoundsOf(Ap), state.Hold.RocketsOf(Rocket)));
        Assert.Equal((3, 2), (state.Voyage.Shelf.PackagesOf(Ap), state.Voyage.Shelf.RacksOf(Rocket, state.Tunes)));
        Assert.Equal(cash - lines.Sum(l => l.Cost), state.Ledger.Cash);
        Assert.All(state.Ledger.Entries.Skip(entries), e => Assert.Equal(LedgerCategory.Ammunition, e.Category));
        Assert.Equal(2, state.Ledger.Entries.Count - entries);

        // The loads now stand as chosen, and a second press finds nothing short.
        var order = SortieOrder.Create(state, seats, Cluster, out _)!;
        Assert.All(order.Seats.SelectMany(s => s.Guns).OfType<GunLoad>(), g => Assert.Equal(Ap, g.Line));
        Assert.Equal(new RocketLoad(Rocket, 3), order.Seats[0].Pylons[0]);
        Assert.Empty(state.Market.RearmLines(seats, Cluster));
    }

    [Fact]
    public void AShortShelf_NamesItsLine_AndTheRestIsBought()
    {
        var state = Gang(100_000, packages: 1);
        var lines = state.Market.Rearm(Seats(state), Cluster);

        Assert.Equal("the shelf is short", Assert.Single(lines, l => l.Rounds == Ap).Short);
        Assert.Equal((0, 3), (state.Hold.RoundsOf(Ap), state.Hold.RocketsOf(Rocket)));
    }

    [Fact]
    public void AShortPurse_NamesTheLineItCannotPay_AndBuysTheRest()
    {
        var probe = Gang(0);
        int rounds = 2 * probe.Market.PackageBuyPrice(Ap);
        var state = Gang(rounds + probe.Market.RackBuyPrice(Rocket) - 1);

        var lines = state.Market.Rearm(Seats(state), Cluster);
        Assert.Equal("the cash is short", Assert.Single(lines, l => l.Rocket == Rocket).Short);
        Assert.Equal((4000, 0), (state.Hold.RoundsOf(Ap), state.Hold.RocketsOf(Rocket)));
        Assert.Equal(probe.Market.RackBuyPrice(Rocket) - 1, state.Ledger.Cash);
    }

    [Fact]
    public void NothingShort_BuysNothing_AndSlugIsNeverBought()
    {
        var state = Gang(100_000);
        state.Hold.AddRounds(Ap, 4000);
        state.Hold.AddRockets(Rocket, 3);
        int cash = state.Ledger.Cash;

        Assert.Empty(state.Market.Rearm(Seats(state), Cluster));
        Assert.Empty(state.Market.Rearm(new[] { SeatPick.Slug(0) }, Cluster));
        Assert.Equal(cash, state.Ledger.Cash);
    }

    [Fact]
    public void WhileRaidersHoldTheTrip_RearmIsRefused_AndBuysNothing()
    {
        var state = Gang(100_000);
        state.Voyage.Held = (state.Voyage.Moored, new Trip(2, 10, null, Ambush: true));
        int cash = state.Ledger.Cash;

        Assert.NotNull(state.Market.RearmRefusal);
        Assert.Empty(state.Market.Rearm(Seats(state), Cluster));
        Assert.Equal((0, cash), (state.Hold.RoundsOf(Ap), state.Ledger.Cash));
    }

    // A gun's cluster is its calibre's package and a rocket's its rack, as the shipped weapons have them.
    private static int Cluster(string weapon) =>
        AmmoLine.OfWeapon(weapon) is { } line ? PortShelf.RoundsPerPackage(line.Calibre) : CareerTunes.Default.Market.RocketRack(weapon);

    // Both planes flying armour-piercing in both guns, the captain's with a rack on its first pylon.
    private static SeatPick[] Seats(CareerState state)
    {
        var guns = new[] { AmmoKind.ArmourPiercing, AmmoKind.ArmourPiercing, AmmoKind.Slug, AmmoKind.Slug };
        var pilot = state.Hands.Crew.First(c => c.IsPilot).Id;
        return new[]
        {
            SeatPick.Slug(0) with { Guns = guns, Pylons = new string?[] { Rocket, null, null, null, null, null, null, null } },
            SeatPick.Slug(1) with { Guns = guns, Pilot = pilot },
        };
    }

    // Two Warhawks, the cash given, and a shelf of five .50 armour-piercing packages and three racks.
    private static CareerState Gang(int cash, int packages = 5)
    {
        var state = CareerState.New("Rearm Gang", 0x462, new[] { Warhawk("A"), Warhawk("B") }, new CareerTunes { StartingCash = cash, Market = new() { BrokerChance = 0 } });
        state.Voyage.Shelf.Restore(
            new[] { new KeyValuePair<AmmoLine, int>(Ap, packages * PortShelf.RoundsPerPackage(2)) },
            new[] { new KeyValuePair<string, int>(Rocket, 3 * state.Tunes.Market.RocketRack(Rocket)) });
        return state;
    }

    // Two single .50s in groups 1 and 2, two pylons a wing.
    private static CustomPlaneDef Warhawk(string name)
    {
        var def = new CustomPlaneDef { Name = name, Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 4, ArmourLeftWing = 4, ArmourRightWing = 4, LeftHardpoints = 2, RightHardpoints = 2 };
        def.Guns[0] = new GunChoice(2, false);
        def.Guns[1] = new GunChoice(2, false);
        return def;
    }
}
