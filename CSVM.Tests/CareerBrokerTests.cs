using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The broker and the salvage mark (phase 3's A6). A part picked from salvage into the hold
/// carries the mark and a bought one never does. A broker, rolled at each port's restock, pays its
/// rate for marked parts; a fitted part loses the mark. The save keeps the marks and the brokers.</summary>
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
        Assert.Equal(1, withBroker.Hold.SalvagedGunsOf(Seventy));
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
    public void ABoughtGun_SellsAtThePortsRateEitherWay()
    {
        foreach (double chance in new[] { 0.0, 1.0 })
        {
            var state = Gang(chance);
            var bought = new GunStock(state.Voyage.Shelf.Guns.First().Key);
            Assert.True(state.Market.BuyGuns(bought.Calibre, 1));
            Assert.Equal(0, state.Hold.SalvagedGunsOf(bought));

            state.Hold.AddGuns(Seventy, 1);
            int cash = state.Ledger.Cash;
            Assert.True(state.Market.SellGuns(Seventy, 1));
            Assert.Equal(cash + PortPrice, state.Ledger.Cash);
        }
    }

    [Fact]
    public void ASale_TakesTheMarkedFirstWithABrokerAndTheBoughtFirstWithout()
    {
        var broker = Salvaged(brokerChance: 1);
        broker.Hold.AddGuns(Seventy, 1);
        int cash = broker.Ledger.Cash;
        Assert.True(broker.Market.SellGuns(Seventy, 1));
        Assert.Equal(cash + BrokerPrice, broker.Ledger.Cash);
        Assert.Equal((1, 0), (broker.Hold.GunsOf(Seventy), broker.Hold.SalvagedGunsOf(Seventy)));

        var none = Salvaged(brokerChance: 0);
        none.Hold.AddGuns(Seventy, 1);
        Assert.True(none.Market.SellGuns(Seventy, 1));
        Assert.Equal((1, 1), (none.Hold.GunsOf(Seventy), none.Hold.SalvagedGunsOf(Seventy)));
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
    public void AFittedPart_LosesTheMark_AndARefitNeverMarksABoughtOne()
    {
        var state = Gang(1);
        var fifty = new GunStock(2);
        state.Hold.AddGuns(fifty, 1);
        state.Hold.AddGuns(fifty, 1, salvaged: true);

        // Fitting takes the bought barrel first, so the marked one waits for the broker.
        Assert.True(state.Workshop.FitGun(0, 0, new GunChoice(2, false), false));
        Assert.Equal((1, 1), (state.Hold.GunsOf(fifty), state.Hold.SalvagedGunsOf(fifty)));
        Assert.True(state.Workshop.FitGun(0, 0, default, false));
        Assert.Equal((2, 1), (state.Hold.GunsOf(fifty), state.Hold.SalvagedGunsOf(fifty)));

        // A twin takes both, the marked one too; off again, both come back unmarked.
        Assert.True(state.Workshop.FitGun(0, 0, new GunChoice(2, true), false));
        Assert.Equal((0, 0), (state.Hold.GunsOf(fifty), state.Hold.SalvagedGunsOf(fifty)));
        Assert.True(state.Workshop.FitGun(0, 0, default, false));
        Assert.Equal((2, 0), (state.Hold.GunsOf(fifty), state.Hold.SalvagedGunsOf(fifty)));
        Assert.Empty(state.Hold.SalvagedGuns);
    }

    [Fact]
    public void TheSave_KeepsTheMarksAndTheBrokers_AndAnOlderFileLoadsWithNeither()
    {
        var state = Salvaged(brokerChance: 1);
        state.Hold.AddRockets("wep_07", 3, salvaged: true);
        state.Hold.AddEngines(EngineStock.Of(10, 2), 1, salvaged: true);
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.Equal(1, loaded.Hold.SalvagedGunsOf(Seventy));
        Assert.Equal(3, loaded.Hold.SalvagedRocketsOf("wep_07"));
        Assert.Equal(1, loaded.Hold.SalvagedEnginesOf(EngineStock.Of(10, 2)));
        Assert.True(loaded.Voyage.Ports.All(p => loaded.Market.BrokerAt(p.Port)));

        var old = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
        old["hold"]!.AsObject().Remove("salvaged");
        foreach (var (_, port) in old["ports"]!.AsObject())
        {
            port!.AsObject().Remove("broker");
        }

        var before = CareerStore.Deserialize(old.ToJsonString())!;
        Assert.Equal(1, before.Hold.GunsOf(Seventy));
        Assert.Empty(before.Hold.SalvagedGuns);
        Assert.Empty(before.Hold.SalvagedRockets);
        Assert.Empty(before.Hold.SalvagedEngines);
        Assert.False(before.Voyage.Ports.Any(p => before.Market.BrokerAt(p.Port)));
    }

    // A gang with one .70 wing gun picked from salvage into the hold.
    private static CareerState Salvaged(double brokerChance)
    {
        var state = Gang(brokerChance);
        state.Spoils.RestoreSalvage(new[] { new SalvageItem(SalvageKind.Gun, 10, Gun: new GunChoice(4, false)) }, 1);
        Assert.True(state.Spoils.PickSalvage(0, sell: false));
        return state;
    }

    // An unarmed Warhawk, rich enough for anything, with a broker at every port or none.
    private static CareerState Gang(double brokerChance) => CareerState.New(
        "Broker Gang",
        Seed,
        new[] { new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4 } },
        new CareerTunes { StartingCash = 50_000, BrokerChance = brokerChance });
}
