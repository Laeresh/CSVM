using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The one work queue, Careful and the quartermaster (A5, decision 27). A repair splits into
/// fixes priced as the yard prices them. A fit mechanic works the queue in order, several small fixes
/// in a day, cheaper than the yard; a queued plane cannot fly. Without a mechanic the port's crew works
/// it at the yard's price. A Careful last pilot cuts any repair; a fit quartermaster moves every price.
/// Every figure is worked by hand from the default tunes with the port's work factor at 1, which
/// CareerTimeTests covers.</summary>
public class CareerShopTests
{
    private const ulong Seed = 0xA5;

    [Fact]
    public void AMechanic_WorksTenHoursAtSkillFour()
    {
        var tunes = CareerTunes.Default;
        Assert.Equal(6, tunes.MechanicHoursFor(0));
        Assert.Equal(9, tunes.MechanicHoursFor(3));
        Assert.Equal(10, tunes.MechanicHoursFor(4));
        Assert.Equal(15, tunes.MechanicHoursFor(9));
        Assert.Equal(10, Gang().ShopHoursPerDay);
    }

    [Fact]
    public void Fixes_ComeEngineZonesGunsAndCarryTheYardsPrice()
    {
        var plane = Gang().Planes[0];
        plane.Repair();
        plane.Damage(ArmourZone.Nose, 7);
        plane.Damage(ArmourZone.Tail, 2);
        plane.DamagedParts = PlaneParts.Engine | PlaneParts.Gun1;
        int engine = (int)Math.Round(HangarEconomy.EngineLine(10, 1).Cost * 0.5, MidpointRounding.AwayFromZero);

        var fixes = plane.Fixes(CareerTunes.Default);

        // Seven units at three an hour take three hours; a .50 wing gun's $410 repairs for half.
        Assert.Equal(
            new[]
            {
                new RepairFix(PlaneParts.Engine, default, engine, 8),
                new RepairFix(PlaneParts.None, ArmourZone.Nose, 35, 3),
                new RepairFix(PlaneParts.None, ArmourZone.Tail, 10, 1),
                new RepairFix(PlaneParts.Gun1, default, 205, 3),
            },
            fixes);
        plane.Mend(fixes[1]);
        Assert.Equal(0, plane.ZoneDamage(ArmourZone.Nose));
        plane.Mend(fixes[0]);
        Assert.Equal(PlaneParts.Gun1, plane.DamagedParts);
    }

    [Fact]
    public void SmallFixes_FinishInOneDayCheaperThanTheYard()
    {
        var state = Gang();
        var plane = state.Planes[0];
        plane.Repair();
        state.Planes[1].Repair();
        plane.Damage(ArmourZone.Nose, 3);
        plane.DamagedParts = PlaneParts.Gun1;

        // The yard prices $15 and $205; the mechanic three quarters of each, in four hours.
        Assert.Equal((11 + 154, 4), state.ShopQuote(0));
        Assert.True(state.QueueRepair(0));
        Assert.False(state.QueueRepair(0));
        Assert.True(plane.InShop);
        Assert.False(plane.CanFly);
        int cash = state.Ledger.Cash;

        state.AdvanceDays(1);

        Assert.False(plane.NeedsRepair);
        Assert.False(plane.InShop);
        Assert.True(plane.CanFly);
        Assert.Empty(state.Shop);
        Assert.Equal(cash - 165, state.Ledger.Cash);
        Assert.Equal(2, state.Ledger.Entries.Count(e => e.Category == LedgerCategory.Repair));
    }

    [Fact]
    public void TheQueue_IsWorkedInOrderAndCarriesHoursOver()
    {
        var state = Gang();
        var (wreck, light) = (state.Planes[0], state.Planes[1]);
        wreck.Wreck();
        light.Repair();
        light.Damage(ArmourZone.Nose, 3);
        Assert.True(state.QueueRepair(0));
        Assert.True(state.QueueRepair(1));

        // Day 1, ten hours: the engine's eight, two into the nose's seven; the light plane waits.
        state.AdvanceDays(1);
        Assert.False(wreck.DamagedParts.HasFlag(PlaneParts.Engine));
        Assert.Equal(new ShopJob("Rusty", 2), state.Shop[0]);
        Assert.Equal(3, light.ZoneDamage(ArmourZone.Nose));
        Assert.False(state.MoveRepairUp(0));
        Assert.True(state.MoveRepairUp(1));
        Assert.Equal("Old Faithful", state.Shop[0].Plane);

        // Day 2: the light plane's hour, then five more on the nose and four into the tail's five.
        state.AdvanceDays(1);
        Assert.True(light.CanFly);
        Assert.Equal(0, wreck.ZoneDamage(ArmourZone.Nose));
        Assert.Equal(15, wreck.ZoneDamage(ArmourZone.Tail));
        Assert.Equal(new[] { new ShopJob("Rusty", 4) }, state.Shop);

        // Out of the queue, the fixes done stay done and the hours on the tail are lost.
        Assert.True(state.UnqueueRepair(0));
        Assert.False(state.UnqueueRepair(0));
        Assert.False(wreck.InShop);
        Assert.Empty(state.Shop);
        Assert.Equal(15, wreck.ZoneDamage(ArmourZone.Tail));
    }

    [Fact]
    public void WithoutAMechanic_ThePortsCrewWorksTheQueueAtTheYardsPrice()
    {
        var state = Gang();
        Assert.True(state.QueueRepair(0));
        var mechanic = state.Crew.First(c => c.Role == CrewRole.Mechanic);

        // The last mechanic's leaving keeps the queue; the port's crew works it 12 h a day.
        Assert.True(state.Dismiss(mechanic.Id));
        Assert.Equal(new[] { new ShopJob("Rusty", 0) }, state.Shop);
        Assert.False(state.MechanicAboard);
        Assert.Equal(12, state.ShopHoursPerDay);
        Assert.True(state.CanQueueRepair(1));

        // Rusty's starting wear (5, 4, 5 and 5 units) is 8 hours, billed at the yard's $5 a unit.
        Assert.Equal((95, 8), state.ShopQuote(0));
        int cash = state.Ledger.Cash;
        state.AdvanceDays(1);
        Assert.False(state.Planes[0].NeedsRepair);
        Assert.True(state.Planes[0].CanFly);
        Assert.Equal(cash - 95, state.Ledger.Cash);
    }

    [Fact]
    public void AHurtMechanic_LeavesTheQueueToThePortsCrew()
    {
        var state = Gang();
        Assert.True(state.QueueRepair(0));
        var mechanic = state.Crew.First(c => c.Role == CrewRole.Mechanic);
        mechanic.Injury = InjuryState.Wounded;

        state.AdvanceDays(1);

        Assert.False(state.Planes[0].NeedsRepair);
        Assert.Empty(state.Shop);
    }

    [Fact]
    public void TheNameRowQueuesAsQueueDoes_AndASaleTakesAPlaneOut()
    {
        var state = Gang();
        Assert.True(state.QueueRepair(1));
        Assert.True(state.SellPlane(1));
        Assert.Empty(state.Shop);

        Assert.True(state.Repair(0));
        Assert.True(state.QueuedForRepair(0));
        Assert.False(state.Repair(0));
        Assert.False(state.AnyPlaneCanFly);
        state.AdvanceDays(1);
        Assert.True(state.AnyPlaneCanFly);
    }

    [Fact]
    public void TheShop_RefusesWhatCashCannotCoverWhileAPlaneFlies()
    {
        var state = CareerState.New("Short", Seed, new[] { Warhawk(), Brigand() }, new CareerTunes { StartingCash = 10, StartingSkill = (4, 4) });
        Assert.False(state.CanQueueRepair(0));
        state.Planes[1].Wreck();
        state.Planes[0].Wreck();

        // A grounded gang queues on credit; the unpaid bill becomes debt as each fix is done.
        Assert.True(state.QueueRepair(0));
        int debt = state.Ledger.Debt;
        state.AdvanceDays(1);
        Assert.True(state.Ledger.Debt > debt);
    }

    [Fact]
    public void ACarefulLastPilot_CutsTheYardAndTheShop()
    {
        var state = Gang();
        var pilot = state.Crew.First(c => c.IsPilot);
        state.RestoreCrew(Array.Empty<CrewMember>(), state.NextCrewId, new Dictionary<string, int> { ["Rusty"] = pilot.Id });
        var plane = state.Planes[0];
        plane.Repair();
        plane.DamagedParts = PlaneParts.Gun1;
        Assert.Equal((154, 3), state.ShopQuote(0));

        pilot.Traits = PilotTraits.Careful;

        // In-house 205 x 0.75 x 0.8 is 123.
        Assert.Equal((123, 3), state.ShopQuote(0));
        Assert.True(state.QueueRepair(0));
        int cash = state.Ledger.Cash;
        state.AdvanceDays(1);
        Assert.Equal(cash - 123, state.Ledger.Cash);

        // Without a mechanic the yard's $205 at 0.8 is 164; gone from the crew, the pilot cuts nothing.
        plane.DamagedParts = PlaneParts.Gun1;
        Assert.True(state.Dismiss(state.Crew.First(c => c.Role == CrewRole.Mechanic).Id));
        Assert.Equal(164, state.ShopQuote(0).Cost);
        Assert.True(state.Dismiss(pilot.Id));
        Assert.Equal(205, state.ShopQuote(0).Cost);
    }

    [Fact]
    public void AFitQuartermaster_LowersBuysAndRaisesSales()
    {
        var state = Gang();
        Assert.Equal(1000, state.BuyPrice(1000));
        Assert.Equal(400, state.SellPrice(1000));

        var quartermaster = state.Enlist(new CrewMember("Ida Quill", CrewRole.Quartermaster) { Skill = 9 });
        state.Enlist(new CrewMember("Gus Vance", CrewRole.Quartermaster) { Skill = 4 });

        // The best one counts: 18 % off, and 40 % of the price raised by 22.5 %.
        Assert.Equal(820, state.BuyPrice(1000));
        Assert.Equal(490, state.SellPrice(1000));
        Assert.Equal(245, state.SellPrice(1000, damaged: true));

        // A hurt quartermaster does not haggle; the next best does.
        quartermaster.Injury = InjuryState.Wounded;
        Assert.Equal(920, state.BuyPrice(1000));
        Assert.Equal(440, state.SellPrice(1000));
    }

    [Fact]
    public void TheStore_RoundTripsTheQueueAndLoadsASaveWithoutIt()
    {
        var state = Gang();
        state.Planes[0].Wreck();
        Assert.True(state.QueueRepair(0));
        Assert.True(state.QueueRepair(1));
        state.AdvanceDays(1);
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.Equal(state.Shop, loaded.Shop);
        Assert.True(loaded.Planes[0].InShop);
        Assert.False(loaded.Planes[0].CanFly);

        // A save from before the queue has none; a job whose plane left the gang is dropped.
        var json = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
        json.Remove("shop");
        var before = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.Empty(before.Shop);
        Assert.All(before.Planes, p => Assert.False(p.InShop));
        json["shop"] = System.Text.Json.Nodes.JsonNode.Parse("[{\"plane\": \"Gone\", \"worked\": 1}, {\"plane\": \"Rusty\", \"worked\": 2}]");
        Assert.Equal(new[] { new ShopJob("Rusty", 2) }, CareerStore.Deserialize(json.ToJsonString())!.Shop);
    }

    [Fact]
    public void QueueAll_TakesEveryWornPlaneAndFirstPutsAJobAtTheFront()
    {
        var state = Gang();
        var (rusty, faithful) = (state.Planes[0], state.Planes[1]);
        rusty.Repair();
        faithful.Repair();
        Assert.Equal("Nothing to repair", state.QueueRepairRefusal(0));
        Assert.Equal(0, state.QueueAllRepairs());

        // Both worn: QUEUE ALL queues them in the gang's order, then nothing is left to take.
        rusty.Damage(ArmourZone.Nose, 3);
        faithful.Damage(ArmourZone.Nose, 1);
        Assert.Equal(2, state.QueueAllRepairs());
        Assert.Equal(new[] { "Rusty", "Old Faithful" }, state.Shop.Select(j => j.Plane));
        Assert.Equal("In the queue", state.QueueRepairRefusal(0));
        Assert.Equal(0, state.QueueAllRepairs());

        // FIRST jumps the gas cells and the first plane, each job keeping its worked hours.
        state.Zeppelin.WreckGasCells();
        Assert.True(state.QueueGasCells());
        Assert.False(state.MoveRepairFirst(0));
        Assert.True(state.MoveRepairFirst(1));
        Assert.Equal(new[] { "Old Faithful", "Rusty", CareerState.GasCellsJob }, state.Shop.Select(j => j.Plane));
        Assert.False(state.MoveRepairFirst(1));
    }

    [Fact]
    public void QueueRepair_IsRefusedForCashWhileAPlaneCanFly()
    {
        var state = Gang();
        state.Planes[1].Repair();
        state.Ledger.TrySpend(state.Day, LedgerCategory.Upkeep, state.Ledger.Cash, "spent");
        Assert.True(state.Planes[0].NeedsRepair);
        Assert.Equal("Not enough cash", state.QueueRepairRefusal(0));
        Assert.Equal(0, state.QueueAllRepairs());
        Assert.Empty(state.Shop);
    }

    // Two planes, the default tunes, every rolled skill 4: a ten-hour mechanic, no faster in port.
    private static CareerState Gang() =>
        CareerState.New("Test Gang", Seed, new[] { Warhawk(), Brigand() }, new CareerTunes { StartingSkill = (4, 4), PortWorkFactor = 1.0 });

    private static CustomPlaneDef Warhawk()
    {
        var def = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        def.Guns[0] = new GunChoice(2, false);
        def.Guns[1] = new GunChoice(1, false);
        return def;
    }

    private static CustomPlaneDef Brigand()
    {
        var def = new CustomPlaneDef { Name = "Old Faithful", Airframe = 4, Engine = 0, ArmourNose = 2, ArmourTail = 2 };
        def.Guns[0] = new GunChoice(3, false);
        return def;
    }
}
