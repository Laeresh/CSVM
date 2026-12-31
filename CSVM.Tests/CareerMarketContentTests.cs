using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>The Market tab's content (PLAN-career-logbook C39): one line a stock across the shelf and the hold, in packages.
/// Then its prices, the buys and sales a press makes, and its flavour text, the data file's over the original's.</summary>
[Trait("Tier", "Quick")]
public class CareerMarketContentTests
{
    private const ulong Seed = 0xC39;

    [Fact]
    public void AStockOnTheShelfAndInTheHold_IsOneLine_AndTheHoldsOtherRoundsAreListedToo()
    {
        var (career, state) = Gang();
        var line = state.Voyage.Shelf.SpecialistStock.First().Key;
        state.Planes[0].Build.Guns[0] = new GunChoice(line.Calibre, false);
        state.Hold.AddRounds(line, 10);
        var other = new AmmoLine((line.Calibre + 1) % 5, AmmoKind.Magnesium);
        state.Hold.AddRounds(other, 5);
        state.Hold.AddRounds(new AmmoLine(0, AmmoKind.Slug), 500);

        var items = CareerMarketContent.Items(career, state, MarketFilter.Ammunition);
        Assert.Single(items, i => i.Rounds == line && i.Held == 10 && i.Shelf > 0);
        Assert.Single(items, i => i.Rounds == other && i.Held == 5);
        Assert.DoesNotContain(items, i => i.Rounds is { Kind: AmmoKind.Slug });
        Assert.Equal(new[] { "0.1", "-" }, new[] { CareerMarketContent.Cells(state, items.Single(i => i.Rounds == other))[0], "-" });
    }

    [Fact]
    public void ThePortsCheapGoods_AreOnTheShelf_AndAHeldCrateSellsAtThePortsPrice()
    {
        var (career, state) = Gang();
        var cheap = state.Voyage.Moored.Cheap![0];
        state.Spoils.StowCrates(GoodsKind.Fuel, state.Zeppelin.CargoHoldCap);
        var items = CareerMarketContent.Items(career, state, MarketFilter.Cargo);
        var crate = Assert.Single(items, i => i.Crate == GoodsKind.Fuel);
        Assert.Equal(state.Market.CargoPrice(GoodsKind.Fuel), CareerMarketContent.Price(state, crate));
        Assert.Equal("-", CareerMarketContent.Cells(state, crate)[2]);

        // The port's own goods stand on the shelf at the buy price; a full hold refuses them.
        var goods = Assert.Single(items, i => i.Crate == cheap);
        Assert.Equal((0, state.Voyage.Shelf.CratesOf(cheap)), (goods.Held, goods.Shelf));
        Assert.Equal(state.Market.CargoBuyPrice(cheap), CareerMarketContent.Price(state, goods));
        Assert.Equal(0, CareerMarketContent.BuyCount(state, goods, CareerMarketContent.Ten));
        Assert.Equal("The cargo hold is full", CareerMarketContent.BuyRefusal(state, goods));

        Assert.True(CareerMarketContent.Sell(career, crate, CareerMarketContent.Ten));
        goods = Assert.Single(CareerMarketContent.Items(career, state, MarketFilter.Cargo), i => i.Crate == cheap);
        int n = Math.Min(goods.Shelf, state.Zeppelin.CargoHoldCap);
        Assert.Equal(n, CareerMarketContent.BuyCount(state, goods, CareerMarketContent.Ten));
        Assert.True(CareerMarketContent.Buy(career, state, goods, CareerMarketContent.Ten));
        Assert.Equal(n, state.Spoils.Crates[cheap]);
    }

    [Fact]
    public void TheText_IsTheDataFilesEntry_ElseTheOriginalsProse()
    {
        var (career, state) = Gang();
        state.Hold.AddRounds(new AmmoLine(2, AmmoKind.ArmourPiercing), 10);
        state.Hold.AddGuns(new GunStock(1), 1);
        var items = CareerMarketContent.Items(career, state, MarketFilter.Everything);
        var strings = UiStrings.Parse(
            "[{\"id\":3372,\"text\":\"Original AP words.\",\"dll\":\"langui\"},{\"id\":3331,\"text\":\"Original .40 gun words.\",\"dll\":\"langui\"}]");
        var rounds = items.Single(i => i.Rounds is { Calibre: 2, Kind: AmmoKind.ArmourPiercing });
        var gun = items.Single(i => i.Gun is { Calibre: 1 } && i.Held > 0);

        Assert.Equal("Original AP words.", CareerMarketContent.Prose(career, rounds, strings, CareerMarketTexts.None));
        Assert.Equal("Original .40 gun words.", CareerMarketContent.Prose(career, gun, strings, CareerMarketTexts.None));
        var own = CareerMarketTexts.Parse("{\"texts\":{\"ammo:ArmourPiercing\":\"Our own words.\"}}");
        Assert.Equal("Our own words.", CareerMarketContent.Prose(career, rounds, strings, own));
        Assert.Equal("Original .40 gun words.", CareerMarketContent.Prose(career, gun, strings, own));
    }

    [Fact]
    public void TheShippedTexts_NameEveryCargoKindGunAndEngine_AndOnlyKeysAnItemCanHave()
    {
        var keys = Enum.GetValues<GoodsKind>().Select(k => "cargo:" + k)
            .Concat(Enumerable.Range(0, HangarEconomy.GunTable.Length).Select(c => "gun:" + c))
            .Concat(
                from size in Enumerable.Range(0, EngineStock.Sizes)
                from id in Enumerable.Range(0, HangarEconomy.EngineCostOffsets.Length)
                select "engine:" + size + "-" + id);
        foreach (string key in keys)
        {
            Assert.False(string.IsNullOrWhiteSpace(CareerMarketTexts.Shipped.For(key)), key);
        }

        string json = File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "market_texts.json"));
        var shipped = System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("texts").EnumerateObject().Select(p => p.Name);
        Assert.All(shipped, k => Assert.Matches("^(ammo|rocket|gun|engine|cargo):", k));
    }

    [Fact]
    public void TheFigures_AreTheWeaponsOwn_EachAShareOfItsClassesMost()
    {
        var weapons = new Dictionary<string, WeaponDef>
        {
            ["wep_50"] = new() { ArmorDamage = 4f, HealthDamage = 4f, FireRate = 8f },
            ["wep_52"] = new() { ArmorDamage = 6f, HealthDamage = 2f, FireRate = 8f },
            ["wep_70"] = new() { ArmorDamage = 8f, HealthDamage = 8f, FireRate = 4f },
        };
        var (career, state) = Gang();
        state.Hold.AddRounds(new AmmoLine(2, AmmoKind.ArmourPiercing), 10);
        var item = CareerMarketContent.Items(career, state, MarketFilter.Ammunition).Single(i => i.Rounds != null && i.Held > 0);
        var stats = CareerMarketContent.Stats(item, id => weapons.GetValueOrDefault(id));
        Assert.Equal(new[] { "Armour damage", "Health damage", "Fire rate" }, stats.Select(s => s.Label));
        Assert.Equal(new[] { 0.75f, 0.25f, 1f }, stats.Select(s => s.Share));
        Assert.Equal("8 a second", stats[2].Figure);
        Assert.Empty(CareerMarketContent.Stats(item, _ => null));
    }

    [Fact]
    public void TheBrokerFilter_ListsTheDealsAndSearches_AndBUYTakesThem_TheOrderBecomingALine()
    {
        var (career, state) = Gang();
        Assert.DoesNotContain(CareerMarketContent.Items(career, state, MarketFilter.Broker), i => i.Deal is { Index: < 100 });
        Assert.DoesNotContain(CareerMarketContent.Items(career, state, MarketFilter.Everything), i => i.Kind == MarketFilter.Broker);

        state.Standing.Change(state.Broker.At(state.Voyage.Moored)[0].Id, 25);
        while (state.Day < CareerTunes.DaysPerWeek - 1 && !state.Broker.Deals.Any(d => d.Lot.Goods != BrokerGoods.Plane))
        {
            state.AdvanceDays(1);
        }

        var items = CareerMarketContent.Items(career, state, MarketFilter.Broker);
        var deal = items.First(i => i.Deal is { Lot.Goods: not BrokerGoods.Plane });
        Assert.Equal(state.Broker.Deals.Count, items.Count(i => i.Deal != null));
        Assert.Equal(state.Broker.DealPrice(deal.Deal!.Value), CareerMarketContent.Price(state, deal));
        Assert.StartsWith("Deal: ", deal.Name);
        Assert.Equal(1, CareerMarketContent.BuyCount(state, deal, CareerMarketContent.Ten));
        int cash = state.Ledger.Cash;
        Assert.True(CareerMarketContent.Buy(career, state, deal, 1));
        Assert.Equal(cash - deal.Cost, state.Ledger.Cash);
        Assert.DoesNotContain(CareerMarketContent.Items(career, state, MarketFilter.Broker), i => i.Key == deal.Key);

        var search = CareerMarketContent.Items(career, state, MarketFilter.Broker).First(i => i.Search != null);
        Assert.True(CareerMarketContent.Buy(career, state, search, CareerMarketContent.Ten));
        var ordered = Assert.Single(CareerMarketContent.Items(career, state, MarketFilter.Broker), i => i.Ordered != null);
        Assert.Equal(0, CareerMarketContent.BuyCount(state, ordered, 1));
        Assert.Equal("day " + (state.Day + state.Tunes.Market.BrokerSearchDays), CareerMarketContent.Cells(state, ordered)[3]);
    }

    /// <summary>Binds <see cref="CareerMarketTexts.Shipped"/> to the repository's file before any test runs.</summary>
    [ModuleInitializer]
    internal static void BindShipped() =>
        CareerMarketTexts.Shipped = CareerMarketTexts.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "market_texts.json"));

    // A two-plane gang, gunless, rich, with no broker, and the feature it is open in.
    private static (CareerFeature Career, CareerState State) Gang()
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        var career = new CareerFeature(() => store, newSeed: () => Seed);
        Assert.True(career.Start("Market Gang"));
        var state = career.Current!;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 50_000, "test");
        return (career, state);
    }
}
