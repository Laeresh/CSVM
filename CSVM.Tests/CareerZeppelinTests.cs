using System;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The zeppelin's six modules. Shipyard upgrades cost money and days, and levels above 1 add
/// upkeep. The hangar deck and crew quarters cap adding. The machine shop, engines, gun deck and gas
/// cells give their factors. Wrecked cells mend at a shipyard or by the mechanic. Version 3 saves it
/// as an optional field.</summary>
public class CareerZeppelinTests
{
    private const ulong Seed = 0x2E_99;

    [Fact]
    public void ANewZeppelin_HasEveryModuleAtLevelOne_AndTheOldUpkeep()
    {
        var state = Gang();

        Assert.All(Enum.GetValues<ZeppelinModule>(), m => Assert.Equal(1, state.Zeppelin.Level(m)));
        Assert.Equal(800, state.Zeppelin.WeeklyUpkeep);
        Assert.Equal((3, 6), (state.Zeppelin.HangarDeckCap, state.Zeppelin.CrewQuartersCap));
        Assert.Equal((1.0, 1.0, 1.0, 1.0), (state.Zeppelin.TravelDaysFactor, state.Zeppelin.FuelPerDayFactor, state.Zeppelin.GunDeckFactor, state.Zeppelin.GasCellsHullFactor));
        Assert.False(state.Zeppelin.InYard);
        Assert.False(state.Zeppelin.GasCellsWrecked);
    }

    [Fact]
    public void AnUpgrade_IsRefusedWithoutAShipyard_WithoutCash_AndWhileAnotherWorks()
    {
        var state = Gang(cash: 7999);
        Assert.Equal("No shipyard at this port", state.Zeppelin.UpgradeRefusal(ZeppelinModule.Engines));
        Assert.False(state.Zeppelin.Upgrade(ZeppelinModule.Engines));

        Assert.True(state.Voyage.MoorAt("hollywood"));
        Assert.Equal("Not enough cash", state.Zeppelin.UpgradeRefusal(ZeppelinModule.Engines));
        Assert.False(state.Zeppelin.Upgrade(ZeppelinModule.Engines));
        Assert.Equal(7999, state.Ledger.Cash);

        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 30_000);
        Assert.True(state.Zeppelin.Upgrade(ZeppelinModule.Engines));
        Assert.Equal("The shipyard is already at work", state.Zeppelin.UpgradeRefusal(ZeppelinModule.GunDeck));
        Assert.False(state.Zeppelin.Upgrade(ZeppelinModule.Engines));
        Assert.Equal(37_999 - 8000, state.Ledger.Cash);
    }

    [Fact]
    public void AnUpgrade_AppliesWhenItsDaysPass_AndContractsStillFlyMeanwhile()
    {
        var state = Gang(cash: 100_000);
        Assert.True(state.Voyage.MoorAt("sky-haven"));
        Assert.Equal((8000, 5), state.Zeppelin.UpgradeQuote(ZeppelinModule.HangarDeck));
        Assert.True(state.Zeppelin.Upgrade(ZeppelinModule.HangarDeck));
        Assert.True(state.Zeppelin.InYard);
        Assert.NotNull(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));

        state.AdvanceDays(4);
        Assert.Equal(1, state.Zeppelin.Level(ZeppelinModule.HangarDeck));
        state.AdvanceDays(1);
        Assert.Equal(2, state.Zeppelin.Level(ZeppelinModule.HangarDeck));
        Assert.False(state.Zeppelin.InYard);
        Assert.Equal(5, state.Zeppelin.HangarDeckCap);

        Assert.Equal((20_000, 10), state.Zeppelin.UpgradeQuote(ZeppelinModule.HangarDeck));
        Assert.True(state.Zeppelin.Upgrade(ZeppelinModule.HangarDeck));
        state.AdvanceDays(10);
        Assert.Equal(3, state.Zeppelin.Level(ZeppelinModule.HangarDeck));
        Assert.Equal("At its top level", state.Zeppelin.UpgradeRefusal(ZeppelinModule.HangarDeck));
    }

    [Fact]
    public void TheUpkeep_IsTwoPercentOfTheClassesPrice()
    {
        var state = Gang();
        string big = Zeppelin.ClassesForSale[^1];
        state.Zeppelin.Class = big;
        Assert.Equal((int)Math.Round(state.Zeppelin.ClassPrice(big) * 0.02, MidpointRounding.AwayFromZero), state.Zeppelin.WeeklyUpkeep);
        Assert.True(state.Zeppelin.WeeklyUpkeep > 800);
    }

    [Fact]
    public void TheUpkeep_AddsItsShare_PerLevelAboveOne_OnPayday()
    {
        var state = Gang(cash: 100_000);
        state.Zeppelin.SetLevel(ZeppelinModule.Engines, 3);
        state.Zeppelin.SetLevel(ZeppelinModule.GunDeck, 2);
        Assert.Equal(800 + (3 * 150), state.Zeppelin.WeeklyUpkeep);

        state.AdvanceDays(CareerTunes.DaysPerWeek);

        Assert.Equal(-1250, state.Ledger.Entries.Single(e => e.Category == LedgerCategory.Upkeep && e.Note.Length == 0).Cash);
        int planes = state.Planes.Sum(p => (int)Math.Round(p.WholeValue * 0.01, MidpointRounding.AwayFromZero));
        Assert.Equal((planes, -planes), (state.PlaneUpkeep, state.Ledger.Entries.Single(e => e.Note == "2 planes").Cash));
        Assert.True(planes > 0);
    }

    [Fact]
    public void AFullHangarDeck_RefusesABuyAndAKeptSalvageAirframe_ButASaleWorks()
    {
        var state = Gang(cash: 1_000_000);
        var (airframe, _) = state.Voyage.Shelf.Airframes.First();
        Assert.NotNull(state.Market.BuyAirframe(airframe, "Bought"));
        Assert.True(state.HangarFull);
        Assert.All(state.Voyage.Shelf.Airframes.Where(a => a.Value > 0), a => Assert.Null(state.Market.BuyAirframe(a.Key, "Bought")));
        Assert.Equal(3, state.Planes.Count);

        state.Spoils.RestoreSalvage(new[] { new SalvageItem(SalvageKind.Airframe, 5), new SalvageItem(SalvageKind.Airframe, 4) }, 100);
        Assert.False(state.Spoils.PickSalvage(0, sell: false));
        int cash = state.Ledger.Cash;
        Assert.True(state.Spoils.PickSalvage(0, sell: true));
        Assert.True(state.Ledger.Cash > cash);

        Assert.True(state.Market.SellPlane(2));
        Assert.False(state.HangarFull);
        Assert.True(state.Spoils.PickSalvage(0, sell: false));
        Assert.Equal(3, state.Planes.Count);
    }

    [Fact]
    public void FullCrewQuarters_RefuseAHire()
    {
        var state = Gang();
        while (state.Hands.Crew.Count < state.Zeppelin.CrewQuartersCap)
        {
            state.Hands.Enlist(new CrewMember("Hand " + state.Hands.Crew.Count, CrewRole.Quartermaster));
        }

        Assert.True(state.Hands.QuartersFull);
        Assert.Null(state.Hands.Hire(state.Voyage.Recruits.Candidates[0]));
        Assert.Equal(state.Zeppelin.CrewQuartersCap, state.Hands.Crew.Count);

        state.Zeppelin.SetLevel(ZeppelinModule.CrewQuarters, 2);
        Assert.NotNull(state.Hands.Hire(state.Voyage.Recruits.Candidates[0]));
    }

    [Fact]
    public void ASaveOverItsCaps_KeepsEveryPlaneAndMember()
    {
        var state = Gang(cash: 1_000_000);
        state.Zeppelin.SetLevel(ZeppelinModule.HangarDeck, 3);
        for (int i = 0; i < 2; i++)
        {
            Assert.NotNull(state.Voyage.Shelf.Airframes.FirstOrDefault() is { Value: > 0 } offer
                ? state.Market.BuyAirframe(offer.Key, "Bought")
                : state.Market.BuyUsedPlane(0, "Bought"));
        }

        while (state.Hands.Crew.Count < 8)
        {
            state.Hands.Enlist(new CrewMember("Hand " + state.Hands.Crew.Count, CrewRole.Surgeon));
        }

        state.Zeppelin.SetLevel(ZeppelinModule.HangarDeck, 1);

        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;

        Assert.Equal(4, loaded.Planes.Count);
        Assert.Equal(8, loaded.Hands.Crew.Count);
        Assert.True(loaded.HangarFull);
        Assert.True(loaded.Hands.QuartersFull);
        Assert.Null(loaded.Voyage.Shelf.Airframes.FirstOrDefault() is { Value: > 0 } left
            ? loaded.Market.BuyAirframe(left.Key, "Bought")
            : loaded.Market.BuyUsedPlane(0, "Bought"));
        Assert.True(loaded.Market.SellPlane(3));
    }

    [Fact]
    public void TheZeppelin_RoundTripsInVersionThree_AndAFileWithoutItLoadsAtLevelOne()
    {
        var state = Gang(cash: 100_000);
        Assert.True(state.Voyage.MoorAt("manhattan"));
        state.Zeppelin.SetLevel(ZeppelinModule.GunDeck, 3);
        state.Zeppelin.SetLevel(ZeppelinModule.MachineShop, 2);
        Assert.True(state.Zeppelin.Upgrade(ZeppelinModule.Engines));
        state.AdvanceDays(2);
        state.Zeppelin.WreckGasCells();
        Assert.True(state.Workshop.QueueGasCells());
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.Equal(3, (int)JsonNode.Parse(text)!["version"]!);
        Assert.Equal(new YardWork(ZeppelinModule.Engines, 3), loaded.Zeppelin.Work);
        Assert.True(loaded.Zeppelin.GasCellsWrecked);
        Assert.Equal(Workshop.GasCellsJob, loaded.Workshop.Shop.Single().Plane);
        Assert.Equal(3, loaded.Zeppelin.Level(ZeppelinModule.GunDeck));

        // A version 3 file from before the zeppelin, and a version 2 file, have every module at level 1.
        var json = JsonNode.Parse(text)!.AsObject();
        json.Remove("zeppelin");
        var older = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.All(Enum.GetValues<ZeppelinModule>(), m => Assert.Equal(1, older.Zeppelin.Level(m)));
        Assert.Null(older.Zeppelin.Work);
        Assert.Empty(older.Workshop.Shop);

        var kapuai = json["ports"]![CareerPorts.Start.Id]!.AsObject();
        foreach (string key in new[] { "shelf", "recruits", "board" })
        {
            json[key] = kapuai[key]!.DeepClone();
        }

        json.Remove("ports");
        json.Remove("port");
        json["version"] = 2;
        var two = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.All(Enum.GetValues<ZeppelinModule>(), m => Assert.Equal(1, two.Zeppelin.Level(m)));
        Assert.Equal(800, two.Zeppelin.WeeklyUpkeep);
    }

    [Fact]
    public void WreckedCells_HalveTravelSpeed_UntilTheShipyardMendsThem()
    {
        var state = Gang(cash: 2999);
        Assert.Equal("The gas cells are sound", state.Zeppelin.GasCellsRepairRefusal());
        state.Zeppelin.WreckGasCells();
        Assert.Equal(2.0, state.Zeppelin.TravelDaysFactor);
        Assert.Equal("No shipyard at this port", state.Zeppelin.GasCellsRepairRefusal());
        Assert.True(state.Voyage.MoorAt("hollywood"));
        Assert.Equal("Not enough cash", state.Zeppelin.GasCellsRepairRefusal());
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 1);
        Assert.True(state.Workshop.QueueGasCells());

        Assert.True(state.Zeppelin.RepairGasCells());

        Assert.Equal(0, state.Ledger.Cash);
        Assert.Empty(state.Workshop.Shop);
        Assert.False(state.Workshop.QueueGasCells());
        Assert.Equal("The shipyard is already at work", state.Zeppelin.UpgradeRefusal(ZeppelinModule.Engines));
        Assert.Equal(new CareerEvent(CareerEventKind.UpgradeDone, 3), state.NextEvent());
        state.AdvanceDays(3);
        Assert.False(state.Zeppelin.GasCellsWrecked);
        Assert.Equal(1.0, state.Zeppelin.TravelDaysFactor);
    }

    [Fact]
    public void TheMechanic_MendsWreckedCells_AsAQueueJob()
    {
        var state = Gang(cash: 100_000);
        state.Zeppelin.WreckGasCells();
        Assert.True(state.Workshop.QueueGasCells());
        Assert.False(state.Workshop.QueueGasCells());
        int hours = state.Workshop.ShopHoursPerDay;
        int days = (state.Tunes.GasCellsShopHours + hours - 1) / hours;
        Assert.Equal(new CareerEvent(CareerEventKind.ShopDone, days, Workshop.GasCellsJob), state.NextEvent());

        state.SkipToNextEvent();

        Assert.False(state.Zeppelin.GasCellsWrecked);
        Assert.Empty(state.Workshop.Shop);
        Assert.Equal(-2250, state.Ledger.Entries.Single(e => e.Category == LedgerCategory.Repair).Cash);
    }

    [Fact]
    public void TheMachineShop_MultipliesTheMechanicsHours_AndLeavesTheYardAlone()
    {
        // On a trip, where no port factor applies.
        var state = Gang();
        int hours = state.Tunes.Market.MechanicHoursFor(state.Hands.Crew.Single(c => c.Role == CrewRole.Mechanic).Skill);
        Assert.Equal(hours, state.Workshop.WorkHoursPerDay(inPort: false));
        state.Zeppelin.SetLevel(ZeppelinModule.MachineShop, 2);
        Assert.Equal((int)Math.Round(hours * 1.25, MidpointRounding.AwayFromZero), state.Workshop.WorkHoursPerDay(inPort: false));
        state.Zeppelin.SetLevel(ZeppelinModule.MachineShop, 3);
        Assert.Equal((int)Math.Round(hours * 1.5, MidpointRounding.AwayFromZero), state.Workshop.WorkHoursPerDay(inPort: false));

        Assert.True(state.Hands.Dismiss(state.Hands.Crew.Single(c => c.Role == CrewRole.Mechanic).Id));
        Assert.Equal(state.Tunes.Market.YardHoursPerDay, state.Workshop.ShopHoursPerDay);
    }

    [Fact]
    public void TheEnginesGunDeckAndGasCells_GiveTheirLevelsFactors()
    {
        var state = Gang();
        state.Zeppelin.SetLevel(ZeppelinModule.Engines, 3);
        state.Zeppelin.SetLevel(ZeppelinModule.GunDeck, 2);
        state.Zeppelin.SetLevel(ZeppelinModule.GasCells, 3);

        Assert.Equal(0.7, state.Zeppelin.TravelDaysFactor);
        Assert.Equal(1.3, state.Zeppelin.FuelPerDayFactor);
        Assert.Equal(1.35, state.Zeppelin.GunDeckFactor);
        Assert.Equal(1.75, state.Zeppelin.GasCellsHullFactor);
        Assert.Equal(10.0, state.Zeppelin.GasCellsSealRate);
        state.Zeppelin.SetLevel(ZeppelinModule.GasCells, 2);
        Assert.Equal((1.75, 0.0), (state.Zeppelin.GasCellsHullFactor, state.Zeppelin.GasCellsSealRate));
        state.Zeppelin.SetLevel(ZeppelinModule.GasCells, 1);
        Assert.Equal((1.0, 0.0), (state.Zeppelin.GasCellsHullFactor, state.Zeppelin.GasCellsSealRate));
        state.Zeppelin.WreckGasCells();
        Assert.Equal(1.4, state.Zeppelin.TravelDaysFactor, 9);
    }

    // zeppelin-travel decision 32: a 120 hp bag at level 3 survives one torpedo and seals before a second spaced well
    // apart. A quick pair still bursts it.
    [Theory]
    [InlineData(10f, true)]
    [InlineData(20f, true)]
    [InlineData(30f, false)]
    [InlineData(60f, false)]
    public void Level3Cells_SealBetweenSpacedTorpedoes_NotQuickOnes(float gap, bool bursts)
    {
        var tunes = CareerTunes.Default;
        float max = 120f * (float)CareerTunes.AtLevel(tunes.Travel.GasCellsHullFactors, 3);
        float rate = (float)CareerTunes.AtLevel(tunes.Travel.GasCellsSealRates, 3);
        const float torpedo = 200f;
        const float dt = 1f / 60f;
        float health = max - torpedo;
        float quiet = 0f;
        for (float t = 0f; t < gap; t += dt)
        {
            quiet += dt;
            health = ZeppelinDamage.Sealed(health, max, quiet, (float)tunes.Sortie.GasCellsSealDelaySeconds, rate, dt);
        }

        Assert.Equal(bursts, health - torpedo <= 0f);
        Assert.True(health <= max);
    }

    [Fact]
    public void TheNextEvent_NamesTheShipyard_AfterPaydayOnATie()
    {
        var state = Gang(cash: 100_000);
        Assert.True(state.Voyage.MoorAt("hollywood"));
        Assert.True(state.Zeppelin.Upgrade(ZeppelinModule.Engines));
        Assert.Equal(new CareerEvent(CareerEventKind.UpgradeDone, 5), state.NextEvent());
        Assert.Equal(CareerEventKind.UpgradeDone, state.SkipToNextEvent().Kind);
        Assert.Equal(2, state.Zeppelin.Level(ZeppelinModule.Engines));

        // From day 9 a five-day upgrade ends on the day 14 payday, which names payday.
        state.AdvanceDays(CareerTunes.DaysPerWeek + 2 - state.Day);
        Assert.True(state.Zeppelin.Upgrade(ZeppelinModule.GunDeck));
        Assert.Equal(new CareerEvent(CareerEventKind.Payday, 5), state.NextEvent());
        state.SkipToNextEvent();
        Assert.Equal(2, state.Zeppelin.Level(ZeppelinModule.GunDeck));
    }

    private static CareerState Gang(int cash = 6000)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        var brigand = new CustomPlaneDef { Name = "Old Faithful", Airframe = 4, Engine = 0, ArmourNose = 2, ArmourTail = 2 };
        brigand.Guns[0] = new GunChoice(3, false);
        return CareerState.New("Zeppelin Gang", Seed, new[] { warhawk, brigand }, new CareerTunes { StartingCash = cash });
    }
}
