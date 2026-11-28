using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's market (C21). The hold counts guns by the barrel and engines by id and
/// size, damaged apart. A bought airframe is a bare plane that cannot fly. The market rolls pure in
/// the seed and the week, common airframes more often. Sales pay the sell rate, half again damaged,
/// never for slug, and a plane's sale returns its parts and never grounds the gang. The save keeps
/// all of it, and a save without it loads.</summary>
public class CareerMarketTests
{
    private const ulong Seed = 0xC21;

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
    public void ABoughtAirframe_IsABarePlaneThatCannotFly()
    {
        var state = Market(out int airframe);
        int cash = state.Ledger.Cash;

        var plane = state.Market.BuyAirframe(airframe, "Plane");

        Assert.NotNull(plane);
        Assert.Equal(cash - HangarEconomy.Airframes[airframe].Cost, state.Ledger.Cash);
        Assert.Same(plane, state.Planes[^1]);
        Assert.Equal("Plane 1", plane!.Build.Name);
        Assert.Equal(CustomPlaneDef.EngineNone, plane.Build.Engine);
        Assert.All(plane.Build.Guns, g => Assert.True(g.IsEmpty));

        // Stock paint, the hangar's fresh build's, which every airframe may wear.
        Assert.Equal(CustomPlaneDef.StockPattern, plane.Build.PaintPattern);
        Assert.True(HangarPaintTables.Default.Available(plane.Build.PaintPattern, airframe));
        Assert.Equal(HangarPaintTables.Default.PatternEntry(CustomPlaneDef.StockPattern)!.Colours, plane.Build.PaintColours);
        var starter = CareerState.Starter(5, 0, null);
        Assert.Equal(CustomPlaneDef.StockPattern, starter.PaintPattern);
        Assert.Equal(plane.Build.PaintColours, starter.PaintColours);
        Assert.False(plane.CanFly);
        Assert.False(plane.NeedsRepair);

        // A wreck of a bare plane marks no engine it does not have.
        plane.Wreck();
        Assert.Equal(PlaneParts.None, plane.DamagedParts);
        plane.Build.Engine = 1;
        Assert.True(plane.CanFly);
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
        Assert.Equal(CareerTunes.Default.MarketAirframes, a.Airframes.Sum(p => p.Value));
        Assert.Equal(CareerTunes.Default.MarketEngines, a.Engines.Sum(p => p.Value));
        Assert.All(a.Guns, p => Assert.InRange(p.Value, 1, CareerTunes.Default.MaxMarketGuns));

        // The Devastator (availability 1) against the Warhawk (19), over two hundred weeks.
        int devastators = 0;
        int warhawks = 0;
        for (int week = 0; week < 200; week++)
        {
            a.RestockMarket(Seed, week, CareerTunes.Default);
            devastators += a.AirframesOf(5);
            warhawks += a.AirframesOf(10);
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
        // A lot of .40 AP $30: 12. Two wep_07 at $70: 56.
        Assert.Equal(cash + 232 + 116 + 681 + 12 + 56, state.Ledger.Cash);
        Assert.Equal(50, state.Hold.RoundsOf(ap));
        Assert.Empty(state.Hold.Guns);
        Assert.Empty(state.Hold.Engines);
    }

    [Fact]
    public void SellingAPlane_ReturnsItsPartsAndNeverGroundsTheGang()
    {
        var state = Market(out int airframe);
        var sold = state.Planes[1];
        sold.Build.Guns[0] = new GunChoice(3, true);
        sold.DamagedParts = PlaneParts.Gun1 | PlaneParts.Engine;
        int price = state.Market.SellPrice(sold.BareValue);
        int cash = state.Ledger.Cash;
        state.Market.BuyAirframe(airframe, "Bare");
        cash -= HangarEconomy.Airframes[airframe].Cost;

        Assert.True(state.Market.SellPlane(1));

        Assert.Equal(cash + price, state.Ledger.Cash);
        Assert.Equal(2, state.Hold.GunsOf(new GunStock(3, Damaged: true)));
        Assert.Equal(1, state.Hold.EnginesOf(EngineStock.Of(sold.Build.Airframe, sold.Build.Engine, damaged: true)));
        Assert.Equal(new[] { "Rusty", "Bare 1" }, state.Planes.Select(p => p.Build.Name));

        // The bare plane cannot fly, so the last flyer stays; the bare one can go.
        Assert.False(state.Market.CanSellPlane(0));
        Assert.False(state.Market.SellPlane(0));
        Assert.True(state.Market.SellPlane(1));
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
        Assert.False(loaded.Planes[^1].CanFly);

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

    // A two-plane gang rich enough for any airframe, and the cheapest airframe its market offers.
    private static CareerState Market(out int airframe)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, LeftHardpoints = 1 };
        warhawk.Guns[0] = new GunChoice(2, false);
        var brigand = new CustomPlaneDef { Name = "Old Faithful", Airframe = 4, Engine = 0, ArmourNose = 2 };
        var state = CareerState.New("Test Gang", Seed, new[] { warhawk, brigand }, new CareerTunes { StartingCash = 50_000 });
        airframe = state.Voyage.Shelf.Airframes.Select(p => p.Key).MinBy(a => HangarEconomy.Airframes[a].Cost);
        return state;
    }
}
