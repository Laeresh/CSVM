using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Session.Career;
using CSVM.Session.World;
using Xunit;

namespace CSVM.Tests;

/// <summary>Cargo, prizes and the fitted-plane find. Crates fill the cargo hold to its cap and the
/// rest sell at once; ports pay their own price per goods. A captured transport may carry a fitted
/// plane, which waits for the captain's call with the hangar deck full. A captured zeppelin is sold
/// or ransomed. Every waiting prize survives the store, and an older save loads with none.</summary>
public class CareerCargoTests
{
    private const ulong Seed = 0xA4;

    private static readonly StockLoadouts Stock =
        StockLoadouts.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "stock_loadouts.json"));

    [Fact]
    public void Crates_FillTheHoldDearestFirst_AndTheRestSellAtOnceAtHalfTheBase()
    {
        var state = Gang(2);
        Assert.Equal(4, state.Zeppelin.CargoHoldCap);

        var outcome = Fly(state, Crates((GoodsKind.Fuel, 3), (GoodsKind.Valuables, 2), (GoodsKind.Liquor, 1))).Prizes!;

        Assert.Equal(4, state.Spoils.CrateCount);
        Assert.Equal(2, state.Spoils.Crates[GoodsKind.Valuables]);
        Assert.Equal(1, state.Spoils.Crates[GoodsKind.Liquor]);
        Assert.Equal(1, state.Spoils.Crates[GoodsKind.Fuel]);
        Assert.Equal(2, Assert.Single(outcome.SoldAtOnce).Value);
        Assert.Equal(2 * 75, outcome.SoldAtOnceCash);
        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Sale && e.Cash == 150 && e.Note.StartsWith("cargo", System.StringComparison.Ordinal));

        // A full hold sells every crate at once.
        Assert.Equal(1, Fly(state, Crates((GoodsKind.Medicine, 1))).Prizes!.SoldAtOnce[GoodsKind.Medicine]);
        Assert.Equal(4, state.Spoils.CrateCount);
    }

    [Fact]
    public void EachPort_PaysMoreForSomeGoodsAndLessForOthers()
    {
        var tunes = CareerTunes.Default;
        var kinds = System.Enum.GetValues<GoodsKind>();
        Assert.All(kinds, k => Assert.True(Cargo.BasePrice(k, tunes) > 0, $"{k} has a base price"));
        foreach (var port in CareerPorts.All)
        {
            Assert.True(port.Dear is { Count: > 0 } && port.Cheap is { Count: > 0 }, $"{port.Id} names dear and cheap goods");
            var factors = kinds.Select(k => Cargo.PortFactor(k, port, tunes)).ToList();
            Assert.Equal(port.Dear!.Distinct().Count(), factors.Count(f => f == tunes.CargoDearFactor));
            Assert.Equal(port.Cheap!.Distinct().Count(), factors.Count(f => f == tunes.CargoCheapFactor));
            Assert.All(port.Dear, k => Assert.Equal((int)System.Math.Round(Cargo.BasePrice(k, tunes) * tunes.CargoDearFactor, System.MidpointRounding.AwayFromZero), Cargo.PortPrice(k, port, tunes)));
        }
    }

    // Whatever a port sells cheap, another port pays dear for, so a crate carried on has a better market.
    [Fact]
    public void EachPortsCheapGoods_AreAnotherPortsDear()
    {
        Assert.All(CareerPorts.All, p => Assert.All(p.Cheap!, k => Assert.Contains(CareerPorts.All, q => q != p && q.Dear?.Contains(k) == true)));
    }

    // A save names a crate's kind, and a captured hull draws over the enum's count, so kinds are only ever appended.
    [Fact]
    public void TheGoodsKinds_KeepTheirPlaces_CoalAppendedLast()
    {
        Assert.Equal(
            new[] { "Fuel", "Munitions", "MachineParts", "Liquor", "Medicine", "Valuables", "Grain", "Cattle", "Helium", "Coal" },
            System.Enum.GetValues<GoodsKind>().Select(k => k.ToString()));
        Assert.Equal(9, (int)GoodsKind.Coal);
    }

    // G19: Bluefield's coal is cheap at the pithead and dear in Manhattan, the region's city.
    [Fact]
    public void Coal_IsCheapAtBluefield_AndDearAtManhattan()
    {
        var tunes = CareerTunes.Default;
        Assert.Equal(new[] { "bluefield" }, CareerPorts.All.Where(p => p.Cheap?.Contains(GoodsKind.Coal) == true).Select(p => p.Id));
        Assert.Equal(new[] { "manhattan" }, CareerPorts.All.Where(p => p.Dear?.Contains(GoodsKind.Coal) == true).Select(p => p.Id));
        Assert.True(Cargo.PortPrice(GoodsKind.Coal, CareerPorts.Of("bluefield")!, tunes) < Cargo.PortPrice(GoodsKind.Coal, CareerPorts.Of("manhattan")!, tunes));
    }

    [Fact]
    public void EachPortsGoods_ReadFromTheTable()
    {
        const string Row = "\"id\": \"x\", \"name\": \"X\", \"world\": \"C3\", \"region\": \"Hawaii\", \"lat\": 0, \"lon\": 0, \"shipyard\": false, \"nation\": \"N\"";
        var port = CareerPorts.Parse("{ \"ports\": [ { " + Row + ", \"dear\": [\"Helium\"], \"cheap\": [\"Grain\", \"Cattle\"] } ] }")[0];
        Assert.Equal(new[] { GoodsKind.Helium }, port.Dear);
        Assert.Equal(new[] { GoodsKind.Grain, GoodsKind.Cattle }, port.Cheap);
        Assert.Equal(CareerTunes.Default.CargoCheapFactor, Cargo.PortFactor(GoodsKind.Cattle, port, CareerTunes.Default));
        Assert.Throws<System.Text.Json.JsonException>(() => CareerPorts.Parse("{ \"ports\": [ { " + Row + ", \"dear\": [\"Grain\"], \"cheap\": [\"Grain\"] } ] }"));

        // A port naming no goods sells every kind at the base.
        var plain = CareerPorts.Start with { Dear = null, Cheap = null };
        Assert.All(System.Enum.GetValues<GoodsKind>(), k => Assert.Equal(1.0, Cargo.PortFactor(k, plain, CareerTunes.Default)));
    }

    [Fact]
    public void SellingCargo_PaysTheMooredPortsPrice()
    {
        var state = Gang(2);
        Fly(state, Crates((GoodsKind.Fuel, 3)));
        int cash = state.Ledger.Cash;

        Assert.False(state.Market.SellCargo(GoodsKind.Fuel, 4));
        Assert.False(state.Market.SellCargo(GoodsKind.Liquor, 1));
        Assert.True(state.Market.SellCargo(GoodsKind.Fuel, 2));

        Assert.Equal(cash + (2 * 195), state.Ledger.Cash);
        Assert.Equal(1, state.Spoils.Crates[GoodsKind.Fuel]);
        Assert.True(state.Market.SellCargo(GoodsKind.Fuel, 1));
        Assert.Empty(state.Spoils.Crates);
    }

    [Fact]
    public void APort_OffersItsCheapGoodsAndGrain_InsideTheStockLimit()
    {
        var state = Gang(2);
        foreach (var port in state.Voyage.Ports)
        {
            Assert.Equal(port.Port.Cheap!.Append(GoodsKind.Grain).Distinct().Order(), port.Shelf.Goods.Select(g => g.Key));
            Assert.All(port.Shelf.Goods, g => Assert.InRange(g.Value, 1, state.Tunes.MaxGoodsCrates));
        }

        // Past grain only a cheap good is bought: one the port pays the base or more for is refused.
        Assert.False(state.Market.BuyCargo(GoodsKind.Fuel, 1));
        Assert.Equal(0, state.Voyage.Shelf.CratesOf(GoodsKind.Fuel));

        // Over many weeks every count from 1 to the limit turns up.
        var shelf = new PortShelf();
        var counts = Enumerable.Range(0, 200).Select(w =>
        {
            shelf.RestockGoods(Seed, w, new[] { GoodsKind.Liquor }, state.Tunes);
            return shelf.CratesOf(GoodsKind.Liquor);
        }).ToList();
        Assert.Equal(Enumerable.Range(1, state.Tunes.MaxGoodsCrates), counts.Distinct().Order());
    }

    [Fact]
    public void BuyingCrates_TakesCashAndHoldSpace_AndRecordsAMarketLine()
    {
        var state = Rich(Gang(2));
        var kind = state.Voyage.Moored.Cheap![0];
        int stock = state.Voyage.Shelf.CratesOf(kind);
        int price = state.Market.CargoBuyPrice(kind);
        int cash = state.Ledger.Cash;

        // The cheap port's own crate price at the buy price, never under what it pays for one.
        Assert.Equal(state.Market.BuyPrice(Cargo.PortPrice(kind, state.Voyage.Moored, state.Tunes)), price);
        Assert.True(price >= state.Market.CargoPrice(kind));
        Assert.False(state.Market.BuyCargo(kind, stock + 1));

        Assert.True(state.Market.BuyCargo(kind, 1));

        Assert.Equal(cash - price, state.Ledger.Cash);
        Assert.Equal(new LedgerEntry(state.Day, LedgerCategory.Market, -price, 0, $"1 x {kind} crate"), state.Ledger.Entries[^1]);
        Assert.Equal(1, state.Spoils.Crates[kind]);
        Assert.Equal(stock - 1, state.Voyage.Shelf.CratesOf(kind));
        Assert.Equal(state.Zeppelin.CargoHoldCap - 1, state.Market.CargoRoom);

        // A full hold refuses, changing nothing.
        state.Spoils.StowCrates(GoodsKind.Fuel, state.Market.CargoRoom);
        cash = state.Ledger.Cash;
        Assert.False(state.Market.BuyCargo(kind, 1));
        Assert.Equal(cash, state.Ledger.Cash);
        Assert.Equal(stock - 1, state.Voyage.Shelf.CratesOf(kind));
    }

    [Fact]
    public void TheStock_HoldsForTheWeek_AndRefreshesAtThePayday()
    {
        var state = Rich(Gang(2));
        var port = state.Voyage.PortAt(state.Voyage.Moored.Id)!;
        var kind = port.Port.Cheap![0];
        int stock = port.Shelf.CratesOf(kind);
        Assert.True(state.Market.BuyCargo(kind, stock));
        Assert.False(state.Market.BuyCargo(kind, 1));

        state.AdvanceDays(CareerTunes.DaysPerWeek - 1);
        Assert.Equal(0, port.Shelf.CratesOf(kind));

        state.AdvanceDays(1);
        var rolled = new PortShelf();
        rolled.RestockGoods(port.Seed, state.Week, port.Port.Cheap, state.Tunes, state.Tunes.StandingStockFactors[state.Standing.TierOf(port.Port.Nation, state.Tunes)]);
        Assert.Equal(1, state.Week);
        Assert.Equal(rolled.Goods, port.Shelf.Goods);
        Assert.True(port.Shelf.CratesOf(kind) > 0);

        // The store keeps what is left on every shelf.
        Assert.True(state.Market.BuyCargo(kind, 1));
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.All(state.Voyage.Ports, p => Assert.Equal(p.Shelf.Goods, loaded.Voyage.PortAt(p.Port.Id)!.Shelf.Goods));
        Assert.Equal(state.Spoils.Crates, loaded.Spoils.Crates);

        // A save from before the goods rolls this week's.
        var old = System.Text.Json.Nodes.JsonNode.Parse(CareerStore.Serialize(state))!.AsObject();
        old["ports"]![port.Port.Id]!["shelf"]!.AsObject().Remove("goods");
        rolled.RestockGoods(port.Seed, state.Week, port.Port.Cheap, state.Tunes);
        Assert.Equal(rolled.Goods, CareerStore.Deserialize(old.ToJsonString())!.Voyage.PortAt(port.Port.Id)!.Shelf.Goods);
    }

    [Fact]
    public void ACrateBoughtCheap_SoldAtADearPort_PaysMoreThanItCost()
    {
        var state = Rich(Gang(2));
        var kind = state.Voyage.Moored.Cheap![0];
        var dear = CareerPorts.All.First(p => p.Dear?.Contains(kind) == true);
        int cash = state.Ledger.Cash;
        Assert.True(state.Market.BuyCargo(kind, 1));

        Assert.True(state.Voyage.MoorAt(dear.Id));
        Assert.True(state.Market.SellCargo(kind, 1));

        Assert.True(state.Ledger.Cash > cash, $"bought for {cash - state.Ledger.Cash + state.Market.CargoPrice(kind)}, sold for {state.Market.CargoPrice(kind)}");
        Assert.Equal(Cargo.PortPrice(kind, dear, state.Tunes), state.Market.CargoPrice(kind));
    }

    [Fact]
    public void BuyingCrates_IsRefusedWhileRaidersHoldTheTrip()
    {
        var state = Rich(Gang(2));
        var kind = state.Voyage.Moored.Cheap![0];
        state.Voyage.Held = (state.Voyage.Moored, new Trip(2, 10, null, Ambush: true));
        int cash = state.Ledger.Cash;

        Assert.False(state.Market.BuyCargo(kind, 1));

        Assert.Equal(cash, state.Ledger.Cash);
        Assert.Empty(state.Spoils.Crates);
    }

    [Fact]
    public void TheGoodsStock_MovesNoOtherDraw()
    {
        // Two careers whose goods roll differently draw every other stock, board and pool alike, week on week.
        var a = Gang(2);
        var b = CareerState.New("Cargo Gang", Seed, Enumerable.Range(0, 2).Select(i =>
            new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, ArmourNose = 2, PaintPattern = CustomPlaneDef.StockPattern }),
            new CareerTunes { FittedPlaneChance = 0, StartingWear = 0, MaxGoodsCrates = 1 });
        for (int week = 0; week < 3; week++)
        {
            Assert.Equal(WithoutGoods(a), WithoutGoods(b));
            a.AdvanceDays(CareerTunes.DaysPerWeek);
            b.AdvanceDays(CareerTunes.DaysPerWeek);
        }

        Assert.NotEqual(CareerStore.Serialize(a), CareerStore.Serialize(b));
    }

    [Fact]
    public void TheFind_IsFivePercentOverManySeeds_AndPureInTheSeed()
    {
        var tunes = CareerTunes.Default;
        var finds = Enumerable.Range(0, 20000).Select(s => Cargo.FoundAirframe((ulong)s, 3, 0, tunes)).ToList();

        Assert.InRange(finds.Count(f => f != null) / 20000.0, 0.045, 0.055);
        Assert.All(finds.OfType<int>(), a => Assert.InRange(a, 0, HangarEconomy.Airframes.Length - 1));
        Assert.True(finds.OfType<int>().Distinct().Count() > 3);
        Assert.Equal(finds.Take(500), Enumerable.Range(0, 500).Select(s => Cargo.FoundAirframe((ulong)s, 3, 0, tunes)));
    }

    [Fact]
    public void AFoundPlane_JoinsTheHangarFitted_AndOnlyATransportRollsIt()
    {
        var state = Gang(2, find: 1);

        var found = Assert.Single(Fly(state, Prize(PrizeKind.Transport)).Prizes!.Found);

        Assert.Same(found, state.Planes[2]);
        Assert.Empty(state.Spoils.FoundPlanes);
        Assert.Equal(0, found.TotalZoneDamage);
        Assert.True(found.CanFly);
        var stock = Stock.ForModel(StockAirframes.Node(found.Build.Airframe));
        Assert.NotNull(stock);
        Assert.Contains(found.Build.Guns, g => !g.IsEmpty);
        var expected = CareerState.Starter(found.Build.Airframe, 0, stock);
        Assert.Equal(expected.Guns, found.Build.Guns);
        Assert.Equal(expected.ArmourNose, found.Build.ArmourNose);
        Assert.StartsWith(stock?.Display is { Length: > 0 } d ? d : "Plane", found.Build.Name, System.StringComparison.Ordinal);

        Assert.Empty(Fly(Gang(2, find: 1), Prize(PrizeKind.Zeppelin)).Prizes!.Found);
    }

    [Fact]
    public void WithTheDeckFull_TheFoundPlaneWaits_AndBlocksAContract()
    {
        var state = Gang(3, find: 1);
        Fly(state, Prize(PrizeKind.Transport));

        Assert.Equal(3, state.Planes.Count);
        Assert.Single(state.Spoils.FoundPlanes);
        Assert.True(state.Spoils.PrizePending);
        Assert.Null(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));
        Assert.False(state.Spoils.KeepFoundPlane(0));
    }

    [Fact]
    public void TheFullDeckChoice_SellTheFoundPlane()
    {
        var state = Gang(3, find: 1);
        Fly(state, Prize(PrizeKind.Transport));
        int cash = state.Ledger.Cash;
        int price = state.Spoils.FoundPlaneSalePrice(0);
        Assert.Equal(state.Market.SellPrice(state.Spoils.FoundPlanes[0].WholeValue), price);

        Assert.True(state.Spoils.SellFoundPlane(0));

        // Sold whole: the price is the fitted plane's, and nothing reaches the hold.
        Assert.Equal(cash + price, state.Ledger.Cash);
        Assert.Empty(state.Hold.Guns);
        Assert.Empty(state.Hold.Engines);
        Assert.Empty(state.Spoils.FoundPlanes);
        Assert.Equal(3, state.Planes.Count);
        Assert.NotNull(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));
    }

    [Fact]
    public void TheFullDeckChoice_SellOneOfYours_KeepsTheFoundPlane()
    {
        var state = Gang(3, find: 1);
        Fly(state, Prize(PrizeKind.Transport));
        var found = state.Spoils.FoundPlanes[0];
        var sold = state.Planes[1];
        int cash = state.Ledger.Cash;
        int price = state.Market.PlaneSalePrice(1);

        Assert.False(state.Spoils.KeepFoundPlane(0, sell: 7));
        Assert.True(state.Spoils.KeepFoundPlane(0, sell: 1));

        Assert.Equal(cash + price, state.Ledger.Cash);
        Assert.DoesNotContain(sold, state.Planes);
        Assert.Same(found, state.Planes[^1]);
        Assert.Equal(3, state.Planes.Count);
        Assert.False(state.Spoils.PrizePending);
    }

    [Fact]
    public void ACapturedZeppelin_SellsForItsPrice_OrRansomsForTheShare()
    {
        var state = Gang(2);
        int threat = state.Voyage.Board.Offers[0].Threat;
        Fly(state, Prize(PrizeKind.Zeppelin), Prize(PrizeKind.Zeppelin));
        var prize = state.Spoils.ZeppelinPrizes[0];
        Assert.Equal(threat * 15000, prize.Price);
        Assert.Equal((int)System.Math.Round(prize.Price * 0.6, System.MidpointRounding.AwayFromZero), prize.Ransom(state.Tunes));
        Assert.Null(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));
        int cash = state.Ledger.Cash;

        Assert.True(state.Spoils.SettleZeppelinPrize(0, ransom: false));
        Assert.Equal(cash + prize.Price, state.Ledger.Cash);
        Assert.True(state.Spoils.SettleZeppelinPrize(0, ransom: true));
        Assert.Equal(cash + prize.Price + prize.Ransom(state.Tunes), state.Ledger.Cash);
        Assert.Equal(LedgerCategory.Ransom, state.Ledger.Entries[^1].Category);
        Assert.False(state.Spoils.SettleZeppelinPrize(0, ransom: true));
        Assert.False(state.Spoils.PrizePending);
    }

    [Fact]
    public void AKeptZeppelin_BecomesItsClass_SellsTheOldHull_AndCostsStandingAndHeat()
    {
        var state = Gang(2);
        state.Zeppelin.SetLevel(ZeppelinModule.Engines, 2);
        Fly(state, Prize(PrizeKind.Zeppelin));
        var prize = state.Spoils.ZeppelinPrizes[0];
        Assert.NotNull(prize.Owner);
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(prize, loaded.Spoils.ZeppelinPrizes[0]);
        int cash = state.Ledger.Cash, standing = state.Standing.Of(prize.Owner), heat = state.Notoriety.Heat;
        int sale = (int)System.Math.Round(state.Zeppelin.ClassPrice(state.Zeppelin.Class) * 0.5, System.MidpointRounding.AwayFromZero);

        Assert.Null(state.Spoils.KeepRefusal(0));
        Assert.True(state.Spoils.KeepZeppelinPrize(0));
        Assert.Equal("sealth", state.Zeppelin.Class);
        Assert.Equal(2, state.Zeppelin.Level(ZeppelinModule.Engines));
        Assert.True(state.Zeppelin.GasCellsWrecked);
        Assert.Equal(cash + sale, state.Ledger.Cash);
        Assert.Equal((standing - 20, System.Math.Min(100, heat + 50)), (state.Standing.Of(prize.Owner), state.Notoriety.Heat));
        Assert.False(state.Spoils.PrizePending);
        Assert.False(state.Spoils.KeepZeppelinPrize(0));
    }

    [Fact]
    public void ACapturedClassHull_IsKeptAsItself_UnlessItHasNoHangarDeck()
    {
        var state = Gang(2);
        string bare = ZeppelinCatalogue.Shipped.Classes.Values.First(c => c.Reserve == 0).Name;
        state.Spoils.RestorePrizes(new System.Collections.Generic.Dictionary<GoodsKind, int>(), System.Array.Empty<PlaneInstance>(), new[] { new ZeppelinPrize("kyritz", 9000), new ZeppelinPrize(bare, 9000) });

        Assert.NotNull(state.Spoils.KeepRefusal(1));
        Assert.True(state.Spoils.KeepZeppelinPrize(0));
        Assert.Equal("kyritz", state.Zeppelin.Class);
    }

    [Fact]
    public void EveryKeptZeppelinClass_IsOneTheShipyardsSell()
    {
        Assert.All(CareerTunes.Default.KeptZeppelinClasses.Values, c => Assert.Contains(c, Zeppelin.ClassesForSale));
    }

    [Fact]
    public void TheStore_KeepsTheCratesAndEveryWaitingPrize()
    {
        var state = Gang(3, find: 1);
        Fly(state, Crates((GoodsKind.Medicine, 2)), Prize(PrizeKind.Transport), Prize(PrizeKind.Zeppelin));
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(2, loaded.Spoils.Crates[GoodsKind.Medicine]);
        Assert.Equal(state.Spoils.FoundPlanes[0].Build.Name, Assert.Single(loaded.Spoils.FoundPlanes).Build.Name);
        Assert.Equal(state.Spoils.ZeppelinPrizes, loaded.Spoils.ZeppelinPrizes);
        Assert.True(loaded.Spoils.PrizePending);
        Assert.Null(loaded.Jobs.Accept(loaded.Voyage.Board.Offers[0].Id));
        Assert.Equal(text, CareerStore.Serialize(loaded));
    }

    [Fact]
    public void AnOlderSave_LoadsWithAnEmptyCargoHoldAndNoPrize()
    {
        string text = CareerStore.Serialize(Gang(2));
        foreach (string key in new[] { "\"cargo\"", "\"foundPlanes\"", "\"zeppelinPrizes\"" })
        {
            Assert.DoesNotContain(key, text, System.StringComparison.Ordinal);
        }

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Empty(loaded.Spoils.Crates);
        Assert.Empty(loaded.Spoils.FoundPlanes);
        Assert.Empty(loaded.Spoils.ZeppelinPrizes);
        Assert.False(loaded.Spoils.PrizePending);
    }

    private static SortieResult Crates(params (GoodsKind Kind, int N)[] crates) =>
        new() { PrimaryMet = false, Crates = crates.ToDictionary(c => c.Kind, c => c.N) };

    private static SortieResult Prize(PrizeKind kind) =>
        new() { PrimaryMet = false, Prizes = { new CapturedPrize(kind, kind == PrizeKind.Zeppelin ? "multiplayer1zep" : "cargozep1", 1) } };

    // Flies the moored board's first offer with the capture of every part merged into one result.
    private static SortieOutcome Fly(CareerState state, params SortieResult[] parts)
    {
        var result = new SortieResult
        {
            PrimaryMet = false,
            Crates = parts.SelectMany(p => p.Crates).GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.Sum(c => c.Value)),
            Prizes = parts.SelectMany(p => p.Prizes).ToList(),
        };
        Assert.NotNull(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));
        return state.CompleteSortie(result, a => Stock.ForModel(StockAirframes.Node(a)));
    }

    private static CareerState Rich(CareerState state)
    {
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        return state;
    }

    // The save with every shelf's goods left out.
    private static string WithoutGoods(CareerState state)
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(CareerStore.Serialize(state))!.AsObject();
        foreach (var (_, port) in root["ports"]!.AsObject())
        {
            port!["shelf"]!.AsObject().Remove("goods");
        }

        return root.ToJsonString();
    }

    private static CareerState Gang(int planes, double find = 0)
    {
        var builds = Enumerable.Range(0, planes).Select(i =>
            new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, ArmourNose = 2, PaintPattern = CustomPlaneDef.StockPattern });
        return CareerState.New("Cargo Gang", Seed, builds, new CareerTunes { FittedPlaneChance = find, StartingWear = 0 });
    }
}
