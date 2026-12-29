using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's market (C21). The hold counts guns by the barrel and engines by id and
/// size, damaged apart. A bought plane comes in its stock fit at airframe plus parts. The market rolls
/// pure in the seed and the week, common airframes more often. Sales pay the sell rate, half again
/// damaged, never for slug; a plane sells whole, less its repair quote, and never grounds the gang.
/// The save keeps all of it, and a save without it loads.</summary>
public class CareerMarketTests
{
    private const ulong Seed = 0xC21;

    private static readonly StockLoadouts Stock =
        StockLoadouts.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "stock_loadouts.json"));

    [Fact]
    public void TheHold_CountsGunsByTheBarrelAndEnginesBySize()
    {
        var hold = new Hold();
        hold.AddGun(new GunChoice(2, true), damaged: false);
        hold.AddGun(new GunChoice(2, false), damaged: true);
        hold.AddGun(default, damaged: false);

        Assert.Equal(2, hold.GunsOf(new GunStock(2)));
        Assert.Equal(1, hold.GunsOf(new GunStock(2, Damaged: true)));
        Assert.Equal(2, hold.Guns.Count());

        // Three sizes, and an engine's price is the hangar's engine line on every airframe it fits.
        Assert.Equal(3, EngineStock.Sizes);
        for (int airframe = 0; airframe < HangarEconomy.Airframes.Length; airframe++)
        {
            for (int id = 0; id < CustomPlaneDef.EngineNone; id++)
            {
                var engine = EngineStock.Of(airframe, id);
                Assert.True(engine.Fits(airframe));
                Assert.Equal(HangarEconomy.EngineLine(airframe, id).Cost, engine.CataloguePrice);
            }
        }

        Assert.False(EngineStock.Of(0, 1).Fits(10));
        Assert.Equal(1, hold.TakeGuns(new GunStock(2, Damaged: true), 5));
        Assert.Equal(0, hold.GunsOf(new GunStock(2, Damaged: true)));
    }

    [Fact]
    public void ABoughtPlane_ComesInItsStockFit_AtAirframePlusParts()
    {
        var state = Market(out int airframe);
        var fit = Stock.ForModel(StockAirframes.Node(airframe));
        Assert.NotNull(fit);
        int cash = state.Ledger.Cash;
        int shelf = state.Voyage.Shelf.AirframesOf(airframe);

        var plane = state.Market.BuyAirframe(airframe, "Plane", fit);

        // The found plane's build: the stock guns and hardpoints, the middle engine and stock armour.
        Assert.NotNull(plane);
        Assert.Same(plane, state.Planes[^1]);
        Assert.Equal("Plane 1", plane!.Build.Name);
        var stock = CareerState.Starter(airframe, 0, fit);
        Assert.Equal(stock.Guns, plane.Build.Guns);
        Assert.Contains(plane.Build.Guns, g => !g.IsEmpty);
        Assert.Equal((stock.Engine, stock.ArmourNose, stock.ArmourTail, stock.ArmourLeftWing, stock.ArmourRightWing, stock.LeftHardpoints, stock.RightHardpoints),
            (plane.Build.Engine, plane.Build.ArmourNose, plane.Build.ArmourTail, plane.Build.ArmourLeftWing, plane.Build.ArmourRightWing, plane.Build.LeftHardpoints, plane.Build.RightHardpoints));
        Assert.True(plane.CanFly);
        Assert.False(plane.NeedsRepair);
        Assert.Equal(shelf - 1, state.Voyage.Shelf.AirframesOf(airframe));

        // The ledger charges the airframe plus every part at the buy rate, as one entry.
        var stats = HangarEconomy.StatsFor(airframe, null);
        int parts = HangarEconomy.EngineLine(airframe, stock.Engine).Cost
            + Enumerable.Range(0, CustomPlaneDef.GunSlots).Sum(s => HangarEconomy.GunLine(stats, stock.Guns[s], s).Cost)
            + ((stock.ArmourNose + stock.ArmourTail + stock.ArmourLeftWing + stock.ArmourRightWing) * HangarEconomy.ArmourStepCost)
            + ((stock.LeftHardpoints + stock.RightHardpoints) * HangarEconomy.HardpointCost);
        int price = state.Market.MarkedUp(state.Market.BuyPrice(HangarEconomy.Airframes[airframe].Cost + parts));
        Assert.True(parts > 0);
        Assert.Equal(price, state.Market.PlaneBuyPrice(airframe, fit));
        Assert.Equal(cash - price, state.Ledger.Cash);
        Assert.Equal(new LedgerEntry(state.Day, LedgerCategory.Market, -price, 0, "Plane 1"), state.Ledger.Entries[^1]);

        // Stock paint, the hangar's fresh build's, which every airframe may wear.
        Assert.Equal(CustomPlaneDef.StockPattern, plane.Build.PaintPattern);
        Assert.True(HangarPaintTables.Default.Available(plane.Build.PaintPattern, airframe));
        Assert.Equal(HangarPaintTables.Default.PatternEntry(CustomPlaneDef.StockPattern)!.Colours, plane.Build.PaintColours);

        // A wreck of a bare plane, as salvage yields it, marks no engine it does not have.
        var bare = new PlaneInstance(CareerState.Bare(airframe, "Bare"));
        Assert.False(bare.CanFly);
        bare.Wreck();
        Assert.Equal(PlaneParts.None, bare.DamagedParts);
        bare.Build.Engine = 1;
        Assert.True(bare.CanFly);
    }

    [Fact]
    public void TheMarket_RollsPureInTheSeedAndFavoursCommonAirframes()
    {
        var a = new PortShelf();
        var b = new PortShelf();
        a.RestockMarket(Seed, 3, CareerTunes.Default);
        b.RestockMarket(Seed, 3, CareerTunes.Default);
        Assert.Equal(a.Airframes, b.Airframes);
        Assert.Equal(a.Guns, b.Guns);
        Assert.Equal(a.Engines, b.Engines);
        Assert.Equal(a.Used, b.Used);
        Assert.Equal(CareerTunes.Default.Market.MarketAirframes, a.Airframes.Sum(p => p.Value) + a.Used.Count);
        Assert.Equal(CareerTunes.Default.Market.MarketEngines, a.Engines.Sum(p => p.Value));
        Assert.All(a.Guns, p => Assert.InRange(p.Value, 1, CareerTunes.Default.Market.MaxMarketGuns));

        // The Devastator (availability 1) against the Warhawk (19), over two hundred weeks, new and used.
        int devastators = 0;
        int warhawks = 0;
        for (int week = 0; week < 200; week++)
        {
            a.RestockMarket(Seed, week, CareerTunes.Default);
            devastators += a.AirframesOf(5) + a.Used.Count(u => u.Airframe == 5);
            warhawks += a.AirframesOf(10) + a.Used.Count(u => u.Airframe == 10);
        }

        Assert.True(devastators > warhawks * 5, $"{devastators} Devastators, {warhawks} Warhawks");
    }

    [Fact]
    public void BuyingAPart_ChargesItsCataloguePriceAndRefusesWhatTheShelfLacks()
    {
        var state = Market(out _);
        var (calibre, guns) = state.Voyage.Shelf.Guns.First();
        int cash = state.Ledger.Cash;

        Assert.False(state.Market.BuyGuns(calibre, guns + 1));
        Assert.True(state.Market.BuyGuns(calibre, 1));
        Assert.Equal(cash - HangarEconomy.GunTable[calibre].WingCost, state.Ledger.Cash);
        Assert.Equal(1, state.Hold.GunsOf(new GunStock(calibre)));
        Assert.Equal(guns - 1, state.Voyage.Shelf.GunsOf(calibre));

        var engine = state.Voyage.Shelf.Engines.First().Key;
        cash = state.Ledger.Cash;
        Assert.True(state.Market.BuyEngine(engine));
        Assert.Equal(cash - engine.CataloguePrice, state.Ledger.Cash);
        Assert.Equal(1, state.Hold.EnginesOf(engine));
        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Market);
    }

    [Fact]
    public void Selling_PaysTheSellRateHalfThatDamagedAndNeverForSlug()
    {
        var state = Market(out _);
        state.Hold.AddGuns(new GunStock(4), 1);
        state.Hold.AddGuns(new GunStock(4, Damaged: true), 1);
        var engine = EngineStock.Of(10, 5, damaged: true);
        state.Hold.AddEngines(engine, 1);
        var ap = new AmmoLine(1, AmmoKind.ArmourPiercing);
        state.Hold.AddRounds(ap, 150);
        state.Hold.AddRounds(new AmmoLine(1, AmmoKind.Slug), 500);
        state.Hold.AddRockets("wep_07", 2);
        int cash = state.Ledger.Cash;

        Assert.True(state.Market.SellGuns(new GunStock(4), 1));
        Assert.True(state.Market.SellGuns(new GunStock(4, Damaged: true), 1));
        Assert.False(state.Market.SellGuns(new GunStock(4), 1));
        Assert.True(state.Market.SellEngine(engine));
        Assert.True(state.Market.SellRounds(ap, 1));
        Assert.False(state.Market.SellRounds(ap, 1));
        Assert.False(state.Market.SellRounds(new AmmoLine(1, AmmoKind.Slug), 1));
        Assert.True(state.Market.SellRockets("wep_07", 2));

        // .70 wing gun $580: 232 whole, 116 damaged. Heavy nitrous engine $3405: 681 damaged.
        // 150 .40 AP, a part-package of 2,400 at $720: 18 pro rata. Two wep_07 at $70, short of a rack of 4: 56.
        Assert.Equal(cash + 232 + 116 + 681 + 18 + 56, state.Ledger.Cash);
        Assert.Equal(0, state.Hold.RoundsOf(ap));
        Assert.Empty(state.Hold.Guns);
        Assert.Empty(state.Hold.Engines);
    }

    [Fact]
    public void SellingAPlane_PaysItsWholeValueLessItsRepairQuote_AndLeavesTheHold()
    {
        var state = Market(out _);
        var sold = state.Planes[1];
        sold.Build.Guns[0] = new GunChoice(3, true);
        foreach (var zone in System.Enum.GetValues<ArmourZone>())
        {
            sold.SetZoneDamage(zone, 0);
        }

        // Mended of the starting wear, it fetches its whole value at the sell rate.
        int whole = state.Market.SellPrice(HangarEconomy.Price(sold.Build, null).Total.Cost);
        Assert.Equal(0, state.Workshop.ShopQuote(1).Cost);
        Assert.Equal(whole, state.Market.PlaneSalePrice(1));

        // Wear lowers the price by exactly the hangar's quote for mending it.
        sold.DamagedParts = PlaneParts.Gun1 | PlaneParts.Engine;
        sold.SetZoneDamage(ArmourZone.Nose, 3);
        int quote = state.Workshop.ShopQuote(1).Cost;
        Assert.True(quote > 0);
        Assert.Equal(whole - quote, state.Market.PlaneSalePrice(1));
        int cash = state.Ledger.Cash;

        Assert.True(state.Market.SellPlane(1));

        Assert.Equal(cash + whole - quote, state.Ledger.Cash);
        Assert.Equal(new LedgerEntry(state.Day, LedgerCategory.Sale, whole - quote, 0, "Old Faithful"), state.Ledger.Entries[^1]);
        Assert.Empty(state.Hold.Guns);
        Assert.Empty(state.Hold.Engines);
        Assert.Equal(new[] { "Rusty" }, state.Planes.Select(p => p.Build.Name));

        // The last flyer stays.
        Assert.False(state.Market.CanSellPlane(0));
        Assert.False(state.Market.SellPlane(0));
    }

    [Fact]
    public void AWreckWhoseQuotePassesItsValue_SellsForNothing()
    {
        var state = CareerState.New("Test Gang", Seed, new[] { CareerState.Starter(10, 0, null), CareerState.Starter(10, 1, null) },
            new CareerTunes { StartingCash = 50_000, Market = new() { SellRate = 0.01 } });
        state.Planes[1].Wreck();
        Assert.True(state.Workshop.ShopQuote(1).Cost > state.Market.SellPrice(state.Planes[1].WholeValue));
        Assert.Equal(0, state.Market.PlaneSalePrice(1));
        int cash = state.Ledger.Cash;

        Assert.True(state.Market.SellPlane(1));

        Assert.Equal(cash, state.Ledger.Cash);
        Assert.Single(state.Planes);
    }

    [Fact]
    public void TheStore_RoundTripsTheMarketAndLoadsASaveWithoutIt()
    {
        var state = Market(out int airframe);
        state.Market.BuyAirframe(airframe, "Bare");
        state.Hold.AddGuns(new GunStock(0, Damaged: true), 3);
        state.Hold.AddEngines(EngineStock.Of(4, 2), 1);
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.Equal(3, loaded.Hold.GunsOf(new GunStock(0, Damaged: true)));
        Assert.Equal(state.Voyage.Shelf.Airframes, loaded.Voyage.Shelf.Airframes);
        Assert.Equal(state.Voyage.Shelf.Used, loaded.Voyage.Shelf.Used);
        Assert.True(loaded.Planes[^1].CanFly);

        // A save written before the market: no loose parts, and the week's market rolled from the seed.
        var old = System.Text.Json.Nodes.JsonNode.Parse(CareerStore.Serialize(Market(out _)))!.AsObject();
        foreach (var owner in new[] { old["hold"]!, old["ports"]![CareerPorts.Start.Id]!["shelf"]! })
        {
            var o = owner.AsObject();
            o.Remove("guns");
            o.Remove("engines");
            o.Remove("airframes");
        }

        var before = CareerStore.Deserialize(old.ToJsonString())!;
        Assert.Empty(before.Hold.Guns);
        Assert.Empty(before.Hold.Engines);
        Assert.Equal(Market(out _).Voyage.Shelf.Airframes, before.Voyage.Shelf.Airframes);
    }

    [Fact]
    public void UsedOffers_ComeOutOfTheWeeksAirframes_OnAStreamOfTheirOwn()
    {
        // With no used share the shelf is the market's roll alone; the used share only splits those airframes.
        var none = new PortShelf();
        var some = new PortShelf();
        int used = 0;
        for (int week = 0; week < 50; week++)
        {
            none.RestockMarket(Seed, week, new CareerTunes { Market = new() { UsedPlaneShare = 0 } });
            some.RestockMarket(Seed, week, CareerTunes.Default);
            Assert.Empty(none.Used);
            Assert.Equal(none.Guns, some.Guns);
            Assert.Equal(none.Engines, some.Engines);
            for (int airframe = 0; airframe < HangarEconomy.Airframes.Length; airframe++)
            {
                Assert.Equal(none.AirframesOf(airframe), some.AirframesOf(airframe) + some.Used.Count(u => u.Airframe == airframe));
            }

            used += some.Used.Count;
        }

        // About half of the hundred and fifty airframes come used at the default share.
        Assert.InRange(used, 50, 100);
    }

    [Fact]
    public void AUsedOffer_RollsOneOrTwoPartsTheHangarFits_WithinCapacity()
    {
        for (int airframe = 0; airframe < HangarEconomy.Airframes.Length; airframe++)
        {
            var fit = Stock.ForModel(StockAirframes.Node(airframe));
            var stock = CareerState.Starter(airframe, 0, fit);
            for (ulong seed = 0; seed < 40; seed++)
            {
                var plane = new UsedOffer(airframe, seed).Plane(fit);
                var build = plane.Build;
                Assert.Equal(CustomPlaneStore.Serialize(build), CustomPlaneStore.Serialize(new UsedOffer(airframe, seed).Plane(fit).Build));
                Assert.InRange(Changed(stock, build).Count, 1, 2);
                Assert.False(Workshop.Overweight(build, HangarEconomy.Price(stock, null).Total.Weight));
                Assert.NotEqual(CustomPlaneDef.EngineNone, build.Engine);
                Assert.All(build.Guns.Where((g, slot) => g != stock.Guns[slot]), g => Assert.False(g.IsEmpty));
                string before = CustomPlaneStore.Serialize(build);
                Assert.Equal(before, CustomPlaneStore.Serialize(build.Clamp()));
                if (seed < 8)
                {
                    Assert.Equal(before, CustomPlaneStore.Serialize(Refitted(airframe, fit, build)));
                }
            }
        }
    }

    [Fact]
    public void AUsedOffer_IsWornFromNearlyNewToGrounded()
    {
        var fit = Stock.ForModel(StockAirframes.Node(5));
        var planes = Enumerable.Range(0, 400).Select(s => new UsedOffer(5, (ulong)s).Plane(fit)).ToList();
        Assert.All(planes, p => Assert.All(System.Enum.GetValues<ArmourZone>(), z => Assert.InRange(p.ZoneDamage(z), 0, p.ZoneCapacity(z))));
        Assert.Contains(planes, p => p.DamagedParts == PlaneParts.None && p.TotalZoneDamage <= 5);
        Assert.Contains(planes, p => !p.CanFly);
        Assert.Contains(planes, p => p.CanFly && p.NeedsRepair);

        // Most fly: the depth is squared, and a part is damaged at the depth squared.
        Assert.InRange(planes.Count(p => !p.CanFly), 20, 140);
    }

    [Fact]
    public void AUsedPlane_CostsItsValueLessItsQuote_NeverUnderTheFloor()
    {
        // Dear repairs, so a wreck's quote passes its value.
        var state = Used(out var fit, repairCostPerUnit: 400);
        int airframe = state.Voyage.Shelf.Used[0].Airframe;
        int floor = state.Market.UsedPlaneFloor(airframe, fit);
        Assert.Equal((int)System.Math.Round(state.Market.PlaneBuyPrice(airframe, fit) * 0.25, System.MidpointRounding.AwayFromZero), floor);

        // Mended, it costs its whole value at the buy price; worn, that less the quote; either with the trader's markup.
        var plane = state.Market.UsedPlane(0, "Plane", fit);
        plane.Repair();
        Assert.Equal(state.Market.MarkedUp(state.Market.BuyPrice(plane.WholeValue)), state.Market.UsedPlaneBuyPrice(plane, fit));
        plane.Damage(System.Enum.GetValues<ArmourZone>().MaxBy(plane.ZoneCapacity), 5);
        int quote = state.Workshop.ShopQuote(plane).Cost;
        Assert.True(quote > 0);
        Assert.Equal(state.Market.MarkedUp(state.Market.BuyPrice(plane.WholeValue) - quote), state.Market.UsedPlaneBuyPrice(plane, fit));

        // A wreck whose quote passes its value costs the floor, a quarter of a new one.
        plane.Wreck();
        Assert.True(state.Market.MarkedUp(state.Market.BuyPrice(plane.WholeValue) - state.Workshop.ShopQuote(plane).Cost) < floor);
        Assert.Equal(floor, state.Market.UsedPlaneBuyPrice(plane, fit));
    }

    [Fact]
    public void AUsedPlaneBought_ArrivesExactlyAsShown_AndTheOfferHoldsThroughTheWeek()
    {
        var state = Used(out var fit);
        var offers = state.Voyage.Shelf.Used.ToList();
        state.AdvanceDays(1);
        Assert.Equal(offers, state.Voyage.Shelf.Used);
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(offers, loaded.Voyage.Shelf.Used);

        var shown = state.Market.UsedPlane(0, "Plane", fit);
        int price = state.Market.UsedPlaneBuyPrice(shown, fit);
        int cash = state.Ledger.Cash;
        var bought = state.Market.BuyUsedPlane(0, "Plane", fit);

        Assert.NotNull(bought);
        Assert.Same(bought, state.Planes[^1]);
        Assert.Equal(CustomPlaneStore.Serialize(shown.Build), CustomPlaneStore.Serialize(bought!.Build));
        Assert.Equal(shown.DamagedParts, bought.DamagedParts);
        Assert.Equal(System.Enum.GetValues<ArmourZone>().Select(shown.ZoneDamage), System.Enum.GetValues<ArmourZone>().Select(bought.ZoneDamage));
        Assert.Equal(cash - price, state.Ledger.Cash);
        Assert.Equal(new LedgerEntry(state.Day, LedgerCategory.Market, -price, 0, bought.Build.Name), state.Ledger.Entries[^1]);
        Assert.Equal(offers.Skip(1), state.Voyage.Shelf.Used);
        Assert.Null(state.Market.BuyUsedPlane(offers.Count - 1, "Plane", fit));

        // A save from before used offers has none.
        var old = System.Text.Json.Nodes.JsonNode.Parse(CareerStore.Serialize(state))!.AsObject();
        old["ports"]![CareerPorts.Start.Id]!["shelf"]!.AsObject().Remove("used");
        Assert.Empty(CareerStore.Deserialize(old.ToJsonString())!.Voyage.Shelf.Used);
    }

    [Fact]
    public void TheTradersMarkup_IsPureInThePortAndWeek_AndDrawnInsideItsBand()
    {
        var a = Market(out _);
        var b = Market(out _);
        Assert.Equal(CSVM.Session.Career.Market.PlaneMarkupOf(a.Voyage.Ports[0].Seed, 0, a.Tunes), a.Market.PlaneMarkup);
        Assert.All(a.Voyage.Ports, p => Assert.Equal(CSVM.Session.Career.Market.PlaneMarkupOf(p.Seed, 3, a.Tunes), CSVM.Session.Career.Market.PlaneMarkupOf(b.Voyage.PortAt(p.Port.Id)!.Seed, 3, b.Tunes)));

        // The payday restock brings the new week's.
        a.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.Equal(CSVM.Session.Career.Market.PlaneMarkupOf(a.Voyage.Ports[0].Seed, 1, a.Tunes), a.Market.PlaneMarkup);

        // Every whole percent from 20 to 40 turns up, and ports differ in a week as weeks do at a port.
        var drawn = a.Voyage.Ports.SelectMany(p => Enumerable.Range(0, 100).Select(w => CSVM.Session.Career.Market.PlaneMarkupOf(p.Seed, w, a.Tunes))).ToList();
        Assert.All(drawn, m => Assert.InRange(m, 20, 40));
        Assert.Equal(Enumerable.Range(20, 21), drawn.Distinct().Order());
        Assert.True(a.Voyage.Ports.Select(p => CSVM.Session.Career.Market.PlaneMarkupOf(p.Seed, 0, a.Tunes)).Distinct().Count() > 1);
        Assert.True(Enumerable.Range(0, 10).Select(w => CSVM.Session.Career.Market.PlaneMarkupOf(a.Voyage.Ports[0].Seed, w, a.Tunes)).Distinct().Count() > 1);
    }

    [Fact]
    public void TheTradersMarkup_PricesEveryPlaneThePortSells_AndMovesNoOtherPriceOrDraw()
    {
        // The same career without a markup: every draw, the shelf's, board's and pool's, is the same.
        var marked = Market(out int airframe);
        var bare = Market(out _, markup: 0);
        Assert.Equal(CareerStore.Serialize(bare), CareerStore.Serialize(marked));
        int percent = marked.Market.PlaneMarkup;
        Assert.InRange(percent, 20, 40);
        Assert.Equal(0, bare.Market.PlaneMarkup);

        var fit = Stock.ForModel(StockAirframes.Node(airframe));
        int price = bare.Market.PlaneBuyPrice(airframe, fit);
        Assert.Equal((int)System.Math.Round(price * (1 + (percent / 100.0)), System.MidpointRounding.AwayFromZero), marked.Market.PlaneBuyPrice(airframe, fit));

        // Every other buy and every sale stands, the gang's planes' included.
        var line = new AmmoLine(2, AmmoKind.ArmourPiercing);
        Assert.Equal(bare.Market.PackageBuyPrice(line), marked.Market.PackageBuyPrice(line));
        Assert.Equal(bare.Market.RackBuyPrice("wep_07"), marked.Market.RackBuyPrice("wep_07"));
        Assert.Equal(bare.Market.BuyPrice(new GunStock(2).CataloguePrice), marked.Market.BuyPrice(new GunStock(2).CataloguePrice));
        Assert.Equal(Enumerable.Range(0, bare.Planes.Count).Select(bare.Market.PlaneSalePrice), Enumerable.Range(0, marked.Planes.Count).Select(marked.Market.PlaneSalePrice));

        // A bought plane costs the marked-up price, and the ledger records it.
        int cash = marked.Ledger.Cash;
        var plane = marked.Market.BuyAirframe(airframe, "Plane", fit);
        Assert.NotNull(plane);
        int paid = marked.Market.PlaneBuyPrice(airframe, fit);
        Assert.Equal(cash - paid, marked.Ledger.Cash);
        Assert.Equal(new LedgerEntry(marked.Day, LedgerCategory.Market, -paid, 0, "Plane 1"), marked.Ledger.Entries[^1]);

        // Its resale pays the same whatever it cost.
        Assert.NotNull(bare.Market.BuyAirframe(airframe, "Plane", fit));
        Assert.Equal(bare.Market.PlaneSalePrice(bare.Planes.Count - 1), marked.Market.PlaneSalePrice(marked.Planes.Count - 1));

        // Weeks on, the two careers still draw alike.
        marked.AdvanceDays(3 * CareerTunes.DaysPerWeek);
        bare.AdvanceDays(3 * CareerTunes.DaysPerWeek);
        Assert.Equal(bare.Voyage.Shelf.Airframes, marked.Voyage.Shelf.Airframes);
        Assert.Equal(bare.Voyage.Board.Offers.Select(o => o.Seed), marked.Voyage.Board.Offers.Select(o => o.Seed));
    }

    // The part kinds a used build changed from the stock one: engine, guns, armour, hardpoints.
    private static System.Collections.Generic.List<string> Changed(CustomPlaneDef stock, CustomPlaneDef build) => new[]
    {
        stock.Engine != build.Engine ? "engine" : null,
        !stock.Guns.SequenceEqual(build.Guns) ? "guns" : null,
        (stock.ArmourNose, stock.ArmourTail, stock.ArmourLeftWing, stock.ArmourRightWing) != (build.ArmourNose, build.ArmourTail, build.ArmourLeftWing, build.ArmourRightWing) ? "armour" : null,
        (stock.LeftHardpoints, stock.RightHardpoints) != (build.LeftHardpoints, build.RightHardpoints) ? "hardpoints" : null,
    }.OfType<string>().ToList();

    // The stock plane of airframe refitted to build through the hangar's own fits, each part bought into the hold first.
    private static CustomPlaneDef Refitted(int airframe, LoadoutDef? fit, CustomPlaneDef build)
    {
        var state = CareerState.New("Refit Gang", Seed, new[] { CareerState.Starter(airframe, 0, fit) }, new CareerTunes { StartingCash = 1_000_000 });
        var shop = state.Workshop;
        state.Planes[0].Repair();
        var fits = new System.Collections.Generic.List<System.Func<bool>>
        {
            () => shop.FitArmour(0, ArmourZone.Nose, build.ArmourNose) || state.Planes[0].Build.ArmourNose == build.ArmourNose,
            () => shop.FitArmour(0, ArmourZone.Tail, build.ArmourTail) || state.Planes[0].Build.ArmourTail == build.ArmourTail,
            () => shop.FitArmour(0, ArmourZone.LeftWing, build.ArmourLeftWing) || state.Planes[0].Build.ArmourLeftWing == build.ArmourLeftWing,
            () => shop.FitHardpoints(0, 0, build.LeftHardpoints) || state.Planes[0].Build.LeftHardpoints == build.LeftHardpoints,
            () => shop.FitHardpoints(0, 1, build.RightHardpoints) || state.Planes[0].Build.RightHardpoints == build.RightHardpoints,
        };
        if (build.Engine != state.Planes[0].Build.Engine)
        {
            state.Hold.AddEngines(EngineStock.Of(airframe, build.Engine), 1);
            fits.Add(() => shop.FitEngine(0, EngineStock.Of(airframe, build.Engine)));
        }

        for (int slot = 0; slot < CustomPlaneDef.GunSlots; slot++)
        {
            var gun = build.Guns[slot];
            if (gun != state.Planes[0].Build.Guns[slot] && gun.Calibre is { } calibre)
            {
                int s = slot;
                state.Hold.AddGuns(new GunStock(calibre), gun.Twin ? 2 : 1);
                fits.Add(() => shop.FitGun(0, s, gun, false));
            }
        }

        // A lighter part may have to go on before a heavier one, so a refused fit is tried again on a second pass.
        for (int pass = 0; pass < 2; pass++)
        {
            fits.RemoveAll(f => f());
        }

        Assert.True(fits.Count == 0, $"{shop.FitRefusal}: {CustomPlaneStore.Serialize(state.Planes[0].Build)} to {CustomPlaneStore.Serialize(build)}");
        return state.Planes[0].Build;
    }

    // A rich career whose every offer is used, and the stock loadout of its first used offer.
    private static CareerState Used(out LoadoutDef? fit, int repairCostPerUnit = 5)
    {
        var tunes = new CareerTunes { StartingCash = 1_000_000, Market = new() { UsedPlaneShare = 1 }, RepairCostPerUnit = repairCostPerUnit };
        var state = CareerState.New("Used Gang", Seed, new[] { CareerState.Starter(10, 0, null) }, tunes);
        Assert.Empty(state.Voyage.Shelf.Airframes);
        fit = Stock.ForModel(StockAirframes.Node(state.Voyage.Shelf.Used[0].Airframe));
        return state;
    }

    // A two-plane gang rich enough for any airframe, and the cheapest airframe its market offers.
    // No broker at any port, so a part sells at the port's rate (CareerBrokerTests has the broker's).
    // A markup pins the trader's band to that one percent.
    private static CareerState Market(out int airframe, int? markup = null)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, LeftHardpoints = 1 };
        warhawk.Guns[0] = new GunChoice(2, false);
        var brigand = new CustomPlaneDef { Name = "Old Faithful", Airframe = 4, Engine = 0, ArmourNose = 2 };
        var tunes = markup is { } m
            ? new CareerTunes { StartingCash = 50_000, Market = new() { BrokerChance = 0, PlaneMarkupMin = m, PlaneMarkupMax = m } }
            : new CareerTunes { StartingCash = 50_000, Market = new() { BrokerChance = 0 } };
        var state = CareerState.New("Test Gang", Seed, new[] { warhawk, brigand }, tunes);
        airframe = state.Voyage.Shelf.Airframes.Select(p => p.Key).MinBy(a => HangarEconomy.Airframes[a].Cost);
        return state;
    }
}
