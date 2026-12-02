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
            double rate = chance > 0 ? state.Tunes.BrokerSellRate : state.Tunes.SellRate;
            state.Hold.AddEngines(engine, 1);
            int cash = state.Ledger.Cash;
            Assert.True(state.Market.SellEngine(engine));
            Assert.Equal(cash + (int)System.Math.Round(engine.CataloguePrice * rate, System.MidpointRounding.AwayFromZero), state.Ledger.Cash);

            state.Hold.AddRounds(line, package);
            state.Hold.AddRockets("wep_07", state.Tunes.RocketRack("wep_07"));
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
        var a = Gang(CareerTunes.Default.BrokerChance);
        var b = Gang(CareerTunes.Default.BrokerChance);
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
    private static CareerState Gang(double brokerChance) => CareerState.New(
        "Broker Gang",
        Seed,
        new[] { new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4 } },
        new CareerTunes { StartingCash = 50_000, BrokerChance = brokerChance });
}
