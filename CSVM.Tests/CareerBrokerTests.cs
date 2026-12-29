using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The broker (phase 3's A6) without the salvage mark (PLAN-career-logbook C38). A broker is rolled at each port's
/// restock. It pays its rate for every hold part, salvaged or bought alike; rounds and rockets sell at the port's rate. The
/// save keeps the brokers, and an older save's salvage marks are read past with every count whole.</summary>
public class CareerBrokerTests
{
    private const ulong Seed = 0xC21;

    // The .70 wing gun's $580 at the port's 40 % and the broker's 60 %.
    private const int PortPrice = 232;
    private const int BrokerPrice = 348;

    private static readonly GunStock Seventy = new(4);

    [Fact]
    public void ASalvagedGun_SellsAtTheBrokersRateOnlyWithABrokerThere()
    {
        var withBroker = Salvaged(brokerChance: 1);
        Assert.True(withBroker.Market.BrokerInPort);
        int cash = withBroker.Ledger.Cash;
        Assert.True(withBroker.Market.SellGuns(Seventy, 1));
        Assert.Equal(cash + BrokerPrice, withBroker.Ledger.Cash);

        var without = Salvaged(brokerChance: 0);
        Assert.False(without.Market.BrokerInPort);
        cash = without.Ledger.Cash;
        Assert.True(without.Market.SellGuns(Seventy, 1));
        Assert.Equal(cash + PortPrice, without.Ledger.Cash);
    }

    [Fact]
    public void ABoughtGun_SellsAsASalvagedOneDoes()
    {
        foreach (var (chance, price) in new[] { (0.0, PortPrice), (1.0, BrokerPrice) })
        {
            var state = Gang(chance);
            state.Hold.AddGuns(Seventy, 2);
            int cash = state.Ledger.Cash;
            Assert.True(state.Market.SellGuns(Seventy, 2));
            Assert.Equal(cash + (2 * price), state.Ledger.Cash);
            Assert.Equal(0, state.Hold.GunsOf(Seventy));
        }
    }

    [Fact]
    public void AnEngine_SellsAtTheBrokersRate_AndRoundsAndRocketsNever()
    {
        var engine = EngineStock.Of(10, 2);
        var line = new AmmoLine(2, AmmoKind.ArmourPiercing);
        int package = PortShelf.RoundsPerPackage(2);
        foreach (double chance in new[] { 0.0, 1.0 })
        {
            var state = Gang(chance);
            double rate = chance > 0 ? state.Tunes.Market.BrokerSellRate : state.Tunes.Market.SellRate;
            state.Hold.AddEngines(engine, 1);
            int cash = state.Ledger.Cash;
            Assert.True(state.Market.SellEngine(engine));
            Assert.Equal(cash + (int)System.Math.Round(engine.CataloguePrice * rate, System.MidpointRounding.AwayFromZero), state.Ledger.Cash);

            state.Hold.AddRounds(line, package);
            state.Hold.AddRockets("wep_07", state.Tunes.Market.RocketRack("wep_07"));
            cash = state.Ledger.Cash;
            Assert.True(state.Market.SellRounds(line, 1));
            Assert.True(state.Market.SellRockets("wep_07", 1));
            int port = state.Market.SellPrice(PortShelf.PackagePrice(line, state.Tunes)) + state.Market.SellPrice(PortShelf.RackPrice("wep_07", state.Tunes));
            Assert.Equal(cash + port, state.Ledger.Cash);
        }
    }

    [Fact]
    public void TheBrokerRoll_IsPureInTheSeedPortAndWeek_AndNearItsChance()
    {
        var a = Gang(CareerTunes.Default.Market.BrokerChance);
        var b = Gang(CareerTunes.Default.Market.BrokerChance);
        Assert.All(a.Voyage.Ports, p => Assert.Equal(a.Market.BrokerAt(p.Port), b.Market.BrokerAt(p.Port)));
        Assert.All(a.Voyage.Ports, p => Assert.Equal(Market.RollsBroker(p.Seed, 0, a.Tunes), a.Market.BrokerAt(p.Port)));

        // The payday restock rolls the new week's.
        a.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.All(a.Voyage.Ports, p => Assert.Equal(Market.RollsBroker(p.Seed, 1, a.Tunes), a.Market.BrokerAt(p.Port)));

        int weeks = 1000;
        int brokers = a.Voyage.Ports.Sum(p => Enumerable.Range(0, weeks).Count(w => Market.RollsBroker(p.Seed, w, a.Tunes)));
        double share = brokers / (double)(weeks * a.Voyage.Ports.Count);
        Assert.InRange(share, 0.27, 0.33);
    }

    [Fact]
    public void TheSave_KeepsTheBrokers_AndAnOlderFilesSalvageMarksAreReadPast()
    {
        var state = Salvaged(brokerChance: 1);
        state.Hold.AddRockets("wep_07", 3);
        string text = CareerStore.Serialize(state);
        Assert.DoesNotContain("salvaged", text);

        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.True(loaded.Voyage.Ports.All(p => loaded.Market.BrokerAt(p.Port)));

        // A file written before C38 carries the marked share of the counts; it loads with every count whole.
        var old = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
        var hold = old["hold"]!.AsObject();
        hold["salvaged"] = new System.Text.Json.Nodes.JsonObject
        {
            ["rockets"] = hold["rockets"]!.DeepClone(),
            ["guns"] = hold["guns"]!.DeepClone(),
        };
        foreach (var (_, port) in old["ports"]!.AsObject())
        {
            port!.AsObject().Remove("broker");
        }

        var before = CareerStore.Deserialize(old.ToJsonString())!;
        Assert.Equal((1, 3), (before.Hold.GunsOf(Seventy), before.Hold.RocketsOf("wep_07")));
        Assert.False(before.Voyage.Ports.Any(p => before.Market.BrokerAt(p.Port)));
        Assert.DoesNotContain("salvaged", CareerStore.Serialize(before));
    }

    [Fact]
    public void TheDeals_ArePureInTheSeedAndWeek_InTheirBands_AndSometimesAPlane()
    {
        var tunes = CareerTunes.Default;
        var all = Enumerable.Range(0, 400).SelectMany(w => Broker.Roll(0xBEEF, w, tunes).Select(d => (Week: w, Deal: d))).ToList();
        Assert.Equal(Broker.Roll(0xBEEF, 7, tunes), Broker.Roll(0xBEEF, 7, tunes));
        Assert.All(Enumerable.Range(0, 400).Select(w => Broker.Roll(0xBEEF, w, tunes).Count), n => Assert.InRange(n, tunes.Market.BrokerDeals.Min, tunes.Market.BrokerDeals.Max));
        Assert.All(all, d => Assert.InRange(d.Deal.Discount, 20, 40));
        Assert.All(all, d => Assert.InRange(d.Deal.LastDay - d.Deal.FirstDay + 1, tunes.Market.BrokerDealDays.Min, tunes.Market.BrokerDealDays.Max));
        Assert.All(all, d => Assert.True(d.Deal.FirstDay >= d.Week * CareerTunes.DaysPerWeek && d.Deal.LastDay < (d.Week + 1) * CareerTunes.DaysPerWeek));
        Assert.All(all, d => Assert.True(d.Deal.Lot.Count > 0));
        double planes = all.Count(d => d.Deal.Lot.Goods == BrokerGoods.Plane) / (double)all.Count;
        Assert.InRange(planes, 0.10, 0.20);
        Assert.All(new[] { BrokerGoods.Guns, BrokerGoods.Engine, BrokerGoods.Rockets }, g => Assert.Contains(all, d => d.Deal.Lot.Goods == g));
    }

    [Fact]
    public void TheDeals_OpenOnTheirOwnDays_SoAPortWithABrokerOffersSomethingOnMostDays_TheWeeksLastToo()
    {
        var tunes = CareerTunes.Default;
        var covered = Enumerable.Range(0, CareerTunes.DaysPerWeek).Select(weekday => Enumerable.Range(0, 400)
            .Count(w => Broker.Roll(0xBEEF, w, tunes).Any(d => d.OpenOn((w * CareerTunes.DaysPerWeek) + weekday))) / 400.0).ToList();
        Assert.All(covered, share => Assert.True(share >= 0.5, string.Join(", ", covered)));
        Assert.True(covered.Average() >= 0.75, string.Join(", ", covered));
    }

    [Fact]
    public void ADeal_SellsUnderTheMarketPriceInPort_Once_AndOnlyOnItsDays()
    {
        var none = Gang(brokerChance: 0);
        Assert.Empty(none.Broker.Deals);
        Assert.Equal("No broker in port", none.Broker.Refusal);

        // Each day of the week the port offers exactly its roll's deals open that day; the payday rolls the new week's.
        var state = Gang(brokerChance: 1);
        ulong seed = state.Voyage.PortAt(state.Voyage.Moored.Id)!.Seed;
        for (int day = 0; day <= CareerTunes.DaysPerWeek; day++)
        {
            state.AdvanceDays(day - state.Day);
            Assert.Equal(Broker.Roll(seed, state.Week, state.Tunes).Where(d => d.OpenOn(day)), state.Broker.Deals);
        }

        var deal = OpenPartsDeal(state = Gang(brokerChance: 1));
        Assert.False(state.Broker.BuyDeal(Broker.Roll(seed, 0, state.Tunes).FirstOrDefault(d => !d.OpenOn(state.Day)) is { } shut ? shut.Index : -1, "Used"));
        int price = state.Broker.DealPrice(deal);
        int market = state.Broker.MarketPrice(deal.Lot);
        Assert.Equal((int)System.Math.Round(market * (100 - deal.Discount) / 100.0, System.MidpointRounding.AwayFromZero), price);
        Assert.True(price < market);

        int cash = state.Ledger.Cash;
        Assert.True(state.Broker.BuyDeal(deal.Index, "Used"));
        Assert.Equal(cash - price, state.Ledger.Cash);
        Assert.Equal(deal.Lot.Count, deal.Lot.Goods switch
        {
            BrokerGoods.Guns => state.Hold.GunsOf(new GunStock(deal.Lot.Calibre)),
            BrokerGoods.Engine => state.Hold.EnginesOf(deal.Lot.Engine),
            _ => state.Hold.RocketsOf(deal.Lot.Rocket!) / state.Tunes.Market.RocketRack(deal.Lot.Rocket!),
        });
        Assert.Null(state.Broker.OpenDeal(deal.Index));
        Assert.False(state.Broker.BuyDeal(deal.Index, "Used"));
    }

    [Fact]
    public void APlaneDeal_JoinsTheGang_AndAFullHangarDeckRefusesIt()
    {
        var state = Gang(brokerChance: 1, planeChance: 1);
        var deal = OpenDeal(state);
        Assert.Equal(BrokerGoods.Plane, deal.Lot.Goods);
        int market = state.Broker.MarketPrice(deal.Lot);
        Assert.Equal(market, state.Market.UsedPlaneBuyPrice(deal.Lot.Plane.Plane(null)));
        int cash = state.Ledger.Cash;
        Assert.True(state.Broker.BuyDeal(deal.Index, "Used"));
        Assert.Equal(cash - state.Broker.DealPrice(deal), state.Ledger.Cash);
        Assert.True(state.Broker.DealPrice(deal) < market);
        Assert.Equal("Used 1", state.Planes[^1].Build.Name);
        Assert.Equal(deal.Lot.Plane.Plane(null).ZoneDamage(ArmourZone.Nose), state.Planes[^1].ZoneDamage(ArmourZone.Nose));

        var full = Gang(brokerChance: 1, planeChance: 1);
        deal = OpenDeal(full);
        while (!full.HangarFull)
        {
            full.AddPlane(new PlaneInstance(CareerState.Starter(0, 0, null)));
        }

        cash = full.Ledger.Cash;
        Assert.False(full.Broker.BuyDeal(deal.Index, "Used"));
        Assert.Equal(cash, full.Ledger.Cash);
        Assert.NotNull(full.Broker.OpenDeal(deal.Index));
    }

    [Fact]
    public void ASearchRequest_IsPaidAtTheMarkup_AndReachesTheHoldOnItsDay_EvenUnderWay()
    {
        var state = Gang(brokerChance: 1);
        var lot = state.Broker.Searchable.First(l => l.Goods == BrokerGoods.Guns && l.Calibre == 4);
        int price = state.Broker.SearchPrice(lot);
        Assert.Equal((int)System.Math.Round(state.Market.BuyPrice(Seventy.CataloguePrice) * 1.5, System.MidpointRounding.AwayFromZero), price);
        Assert.DoesNotContain(state.Broker.Searchable, l => l.Goods == BrokerGoods.Plane);

        int cash = state.Ledger.Cash;
        Assert.True(state.Broker.Search(lot));
        Assert.Equal(cash - price, state.Ledger.Cash);
        Assert.Equal(state.Day + state.Tunes.Market.BrokerSearchDays, Assert.Single(state.Broker.Searches).Due);

        // The request survives the save, and a file without one loads with none.
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(state.Broker.Searches, loaded.Broker.Searches);
        Assert.Equal(CareerStore.Serialize(state), CareerStore.Serialize(loaded));

        loaded.AdvanceDays(state.Tunes.Market.BrokerSearchDays - 1);
        Assert.Equal(0, loaded.Hold.GunsOf(Seventy));
        loaded.AdvanceDays(1);
        Assert.Equal(1, loaded.Hold.GunsOf(Seventy));
        Assert.Empty(loaded.Broker.Searches);

        var none = Gang(brokerChance: 0);
        Assert.False(none.Broker.Search(lot));
        Assert.Empty(none.Broker.Searches);
    }

    [Fact]
    public void ASearchRequest_OfOtherThanOne_OrOfAnUnpricedRocket_IsRefused()
    {
        var state = Gang(brokerChance: 1);
        int cash = state.Ledger.Cash;
        var gun = state.Broker.Searchable.First(l => l.Goods == BrokerGoods.Guns);
        var rack = state.Broker.Searchable.First(l => l.Goods == BrokerGoods.Rockets);

        Assert.False(state.Broker.Search(gun with { Count = 1_000_000 }));
        Assert.False(state.Broker.Search(gun with { Count = 2 }));
        Assert.False(state.Broker.Search(rack with { Rocket = "made-up" }));
        Assert.Equal(cash, state.Ledger.Cash);
        Assert.Empty(state.Broker.Searches);

        // ABLE-TO-FAIL CONTROL: the searchable rack itself is placed.
        Assert.True(state.Broker.Search(rack));
    }

    [Fact]
    public void TheRadio_ReportsDealsAtOtherPortsWithinItsReach_SetByTheRoomAndTheOperator()
    {
        var state = Gang(brokerChance: 1);
        Assert.True(state.Voyage.MoorAt("hollywood"));
        Assert.Equal(0, state.Broker.RadioReachKm);
        Assert.Empty(state.Broker.Reports);

        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 0 });
        Assert.Equal(300, state.Broker.RadioReachKm);
        Assert.Equal(new[] { "catalina", "barstow" }, InReach(state, 300, withFrom: false));
        Assert.Equal(Expected(state, 300, withFrom: false), state.Broker.Reports);

        state = Gang(brokerChance: 1);
        Assert.True(state.Voyage.MoorAt("hollywood"));
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, 3);
        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 5 });
        Assert.Equal(3500, state.Broker.RadioReachKm);
        Assert.Contains("sky-haven", InReach(state, 3500, withFrom: false));
        Assert.Equal(Expected(state, 3500, withFrom: false), state.Broker.Reports);
    }

    [Fact]
    public void UnderWay_TheRadioMeasuresFromThePortAhead_AndReportsItsDealsToo()
    {
        var state = Gang(brokerChance: 1);
        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 0 });
        Assert.True(state.Voyage.MoorAt("hollywood"));
        state.Voyage.Held = (CareerPorts.Of("sky-haven")!, new Trip(2, 400, null, Ambush: true));
        Assert.Empty(state.Broker.Deals);
        Assert.Equal(new[] { "hollywood", "catalina", "barstow" }, InReach(state, 300, withFrom: true));
        Assert.Equal(Expected(state, 300, withFrom: true), state.Broker.Reports);
    }

    [Fact]
    public void ABoughtDeal_StaysBoughtThroughTheSave()
    {
        var state = Gang(brokerChance: 1);
        var deal = OpenPartsDeal(state);
        Assert.True(state.Broker.BuyDeal(deal.Index, "Used"));
        string text = CareerStore.Serialize(state);
        Assert.Contains("dealsTaken", text);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(state.Broker.Deals, loaded.Broker.Deals);
        Assert.Null(loaded.Broker.OpenDeal(deal.Index));
        Assert.Equal(text, CareerStore.Serialize(loaded));
    }

    // The ports within `km` of the mooring, nearest first; the mooring itself only `withFrom`.
    private static List<string> InReach(CareerState state, int km, bool withFrom) => state.Voyage.Ports
        .Select(p => (p.Port, Km: (int)System.Math.Round(CareerTravel.Km(state.Voyage.Moored, p.Port), System.MidpointRounding.AwayFromZero)))
        .Where(p => p.Km <= km && (withFrom || p.Port != state.Voyage.Moored)).OrderBy(p => p.Km).Select(p => p.Port.Id).ToList();

    // Every open deal at those ports, nearest first, as the radio should report them.
    private static List<DealReport> Expected(CareerState state, int km, bool withFrom) => InReach(state, km, withFrom)
        .Select(id => CareerPorts.Of(id)!)
        .SelectMany(p => state.Broker.DealsAt(p).Select(d => new DealReport(p, (int)System.Math.Round(CareerTravel.Km(state.Voyage.Moored, p), System.MidpointRounding.AwayFromZero), d)))
        .ToList();

    // The first open deal, the days passed within the week until one opens.
    private static Deal OpenDeal(CareerState state, System.Func<Deal, bool>? pick = null)
    {
        while (state.Day < CareerTunes.DaysPerWeek - 1 && !state.Broker.Deals.Any(pick ?? (_ => true)))
        {
            state.AdvanceDays(1);
        }

        return state.Broker.Deals.First(pick ?? (_ => true));
    }

    private static Deal OpenPartsDeal(CareerState state) => OpenDeal(state, d => d.Lot.Goods != BrokerGoods.Plane);

    // A gang with one .70 wing gun picked from salvage into the hold.
    private static CareerState Salvaged(double brokerChance)
    {
        var state = Gang(brokerChance);
        state.Spoils.RestoreSalvage(new[] { new SalvageItem(SalvageKind.Gun, 10, Gun: new GunChoice(4, false)) }, 1);
        Assert.True(state.Spoils.PickSalvage(0, sell: false));
        Assert.Equal(1, state.Hold.GunsOf(Seventy));
        return state;
    }

    // An unarmed Warhawk, rich enough for anything, with a broker at every port or none.
    private static CareerState Gang(double brokerChance, double planeChance = 0.15) => CareerState.New(
        "Broker Gang",
        Seed,
        new[] { new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4 } },
        new CareerTunes { StartingCash = 50_000, Market = new() { BrokerChance = brokerChance, BrokerDealPlaneChance = planeChance } });
}
