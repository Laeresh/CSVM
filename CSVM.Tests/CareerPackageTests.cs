using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Session;
using CSVM.Session.Career;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>Rounds and rockets in packages (PLAN-career-logbook C38). A rounds package is a twin gun's full load, a rocket
/// package one rack, each at the unit prices. The shelf rolls whole packages. BUY takes packages, BUY ALL what the cash
/// covers. SELL takes a package or the part left, pro rata, and ALL takes everything.</summary>
[Trait("Tier", "Quick")]
public class CareerPackageTests
{
    private const ulong Seed = 0xC38;

    [Fact]
    public void APackage_IsATwinGunsFullLoad_AndARackOfRockets_AtTheUnitPrices()
    {
        var tunes = CareerTunes.Default;
        Assert.Equal(new[] { 2800, 2400, 2000, 1600, 1200 }, Enumerable.Range(0, 5).Select(PortShelf.RoundsPerPackage));
        for (int calibre = 0; calibre < 5; calibre++)
        {
            Assert.Equal(PortShelf.RoundsPerPackage(calibre), SortieOrder.FullLoad(new GunChoice(calibre, true), AmmoKind.DumDum, _ => PortShelf.RoundsPerPackage(calibre)));
        }

        // .50 armour-piercing: $12 a hundred times 3, 2,000 rounds.
        Assert.Equal(720, PortShelf.PackagePrice(new AmmoLine(2, AmmoKind.ArmourPiercing), tunes));
        Assert.Equal(3 * 60, PortShelf.RackPrice("wep_06", tunes));
        Assert.Equal(1, tunes.Market.RocketRack("wep_unknown"));
    }

    [Fact]
    public void TheShelf_RollsWholePackages_WithinTheTunes()
    {
        var tunes = CareerTunes.Default;
        for (int week = 0; week < 20; week++)
        {
            var shelf = new PortShelf();
            shelf.Restock(Seed, week, tunes);
            Assert.All(shelf.SpecialistStock, p =>
            {
                int per = PortShelf.RoundsPerPackage(p.Key.Calibre);
                Assert.Equal(0, p.Value % per);
                Assert.InRange(p.Value / per, 1, tunes.Market.MaxRoundPackages);
            });
            Assert.All(shelf.RocketStock, p =>
            {
                Assert.Equal(0, p.Value % tunes.Market.RocketRack(p.Key));
                Assert.InRange(shelf.RacksOf(p.Key, tunes), 1, tunes.Market.MaxRocketRacks);
            });
        }
    }

    [Fact]
    public void BuyingAPackage_FillsTheHoldWithIt_AndARackItsRockets()
    {
        var state = Gang(50_000);
        var line = state.Voyage.Shelf.SpecialistStock.First().Key;
        int packages = state.Voyage.Shelf.PackagesOf(line), cash = state.Ledger.Cash;

        Assert.False(state.Market.BuyRounds(line, packages + 1));
        Assert.True(state.Market.BuyRounds(line, 1));
        Assert.Equal(PortShelf.RoundsPerPackage(line.Calibre), state.Hold.RoundsOf(line));
        Assert.Equal(cash - state.Market.PackageBuyPrice(line), state.Ledger.Cash);
        Assert.Equal(packages - 1, state.Voyage.Shelf.PackagesOf(line));

        string rocket = state.Voyage.Shelf.RocketStock.First().Key;
        cash = state.Ledger.Cash;
        Assert.True(state.Market.BuyRockets(rocket, 1));
        Assert.Equal(state.Tunes.Market.RocketRack(rocket), state.Hold.RocketsOf(rocket));
        Assert.Equal(cash - state.Market.RackBuyPrice(rocket), state.Ledger.Cash);
    }

    [Fact]
    public void BuyAll_TakesWhatTheCashCovers_UpToTheShelf()
    {
        var state = Gang(1_000);
        Assert.Equal(2, state.Market.Affordable(400, 5));
        Assert.Equal(5, state.Market.Affordable(100, 5));
        Assert.Equal(0, state.Market.Affordable(1_001, 5));
        Assert.Equal(0, state.Market.Affordable(100, 0));
    }

    [Fact]
    public void Selling_TakesAPackageOrThePartLeft_ProRata_AndAllTakesEverything()
    {
        var state = Gang(0);
        var line = new AmmoLine(2, AmmoKind.ArmourPiercing);
        int per = PortShelf.RoundsPerPackage(2);
        state.Hold.AddRounds(line, per + 500);

        // A whole package at the sell rate: $720 at 40 %.
        Assert.True(state.Market.SellRounds(line, 1));
        Assert.Equal((288, 500), (state.Ledger.Cash, state.Hold.RoundsOf(line)));

        // The part left: 500 of 2,000 is a quarter of $288.
        Assert.True(state.Market.SellRounds(line, 1));
        Assert.Equal((288 + 72, 0), (state.Ledger.Cash, state.Hold.RoundsOf(line)));
        Assert.False(state.Market.SellRounds(line, 1));

        // ALL: every rocket, two racks and one more.
        int rack = state.Tunes.Market.RocketRack("wep_06");
        state.Hold.AddRockets("wep_06", (2 * rack) + 1);
        int cash = state.Ledger.Cash;
        Assert.True(state.Market.SellRockets("wep_06", int.MaxValue));
        Assert.Equal((cash + state.Market.RocketsSalePrice("wep_06", (2 * rack) + 1), 0), (state.Ledger.Cash, state.Hold.RocketsOf("wep_06")));
        Assert.False(state.Market.SellRounds(new AmmoLine(2, AmmoKind.Slug), int.MaxValue));
    }

    [Theory]
    [InlineData(2800, 2800, "1")]
    [InlineData(4000, 2800, "1.4")]
    [InlineData(10, 2800, "0.1")]
    [InlineData(2799, 2800, "0.9")]
    [InlineData(0, 3, "0")]
    [InlineData(7, 3, "2.3")]
    public void TheHoldsCount_IsInPackages_APartToOneDecimalNeverRoundedUp(int units, int per, string shown) =>
        Assert.Equal(shown, CareerWords.Packages(units, per));

    /// <summary>The shelf's packages are the shipped weapons' allotments. Each gun weapon's <c>CLUSTER_SIZE</c> is its
    /// calibre's package, every kind alike, and each stocked rocket's is its rack.</summary>
    [ExtractedDataFact]
    public void ThePackages_AreTheShippedClusterSizes()
    {
        var weapons = WeaponDefs.Load(TestZrdr.Root);
        for (int calibre = 0; calibre < 5; calibre++)
        {
            foreach (var kind in new[] { AmmoKind.Slug, AmmoKind.DumDum, AmmoKind.ArmourPiercing, AmmoKind.Magnesium })
            {
                Assert.Equal(PortShelf.RoundsPerPackage(calibre), weapons.Get(SortieOrder.GunWeapon(calibre, kind))!.ClusterSize);
            }
        }

        Assert.Equal(CareerTunes.Default.Market.RocketPrices.Keys.Order(), CareerTunes.Default.Market.RocketRacks.Keys.Order());
        Assert.All(CareerTunes.Default.Market.RocketRacks, p => Assert.Equal(p.Value, weapons.Get(p.Key)!.ClusterSize));
    }

    // An unarmed Warhawk with the cash given and no broker anywhere.
    private static CareerState Gang(int cash) => CareerState.New(
        "Package Gang",
        Seed,
        new[] { new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4 } },
        new CareerTunes { StartingCash = cash, Market = new() { BrokerChance = 0 } });
}
