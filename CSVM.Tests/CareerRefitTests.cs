using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career hangar's fit operations (C22). Engines and guns come out of the hold and go
/// back to it as they were, a twin taking two barrels. Armour and hardpoints are bought at the
/// catalogue price and refund nothing, armour never coming off below its damage. A refusal for cash
/// or weight changes nothing. Apply to the gang copies the paint scheme, not the decals.</summary>
public class CareerRefitTests
{
    private const ulong Seed = 0xC22;

    [Fact]
    public void FittingAnEngine_TakesItFromTheHoldAndReturnsTheOldAsItWas()
    {
        var state = Gang(50_000);
        var plane = state.Planes[0];
        plane.DamagedParts = PlaneParts.Engine;
        var spare = EngineStock.Of(10, 2);
        state.Hold.AddEngines(spare, 1);
        state.Hold.AddEngines(EngineStock.Of(0, 2), 1);

        // Its own engine, none, then the hold's engine that fits; the light engine does not.
        Assert.Equal(new EngineStock?[] { EngineStock.Of(10, 1, damaged: true), null, spare }, state.Workshop.EngineChoices(0));

        Assert.True(state.Workshop.FitEngine(0, spare));
        Assert.Equal(2, plane.Build.Engine);
        Assert.False(plane.DamagedParts.HasFlag(PlaneParts.Engine));
        Assert.Equal(1, state.Hold.EnginesOf(EngineStock.Of(10, 1, damaged: true)));
        Assert.Equal(0, state.Hold.EnginesOf(spare));

        Assert.False(state.Workshop.FitEngine(0, spare));
        Assert.False(state.Workshop.FitEngine(0, EngineStock.Of(0, 2)));
        Assert.True(state.Workshop.FitEngine(0, null));
        Assert.Equal(CustomPlaneDef.EngineNone, plane.Build.Engine);
        Assert.False(plane.CanFly);
        Assert.Equal(1, state.Hold.EnginesOf(spare));

        // The damaged engine goes back in damaged.
        Assert.True(state.Workshop.FitEngine(0, EngineStock.Of(10, 1, damaged: true)));
        Assert.True(plane.DamagedParts.HasFlag(PlaneParts.Engine));
    }

    [Fact]
    public void FittingAGun_TakesBarrelsFromTheHoldATwinTwo()
    {
        var state = Gang(50_000);
        var plane = state.Planes[0];
        var fifty = new GunStock(2);
        state.Hold.AddGuns(fifty, 1);

        // The slot's own .50 and the hold's make a twin; the hold's alone a single.
        var choices = state.Workshop.GunChoices(0, 0);
        Assert.Equal((new GunChoice(2, false), false), choices[0]);
        Assert.Equal((default(GunChoice), false), choices[1]);
        Assert.Contains((new GunChoice(2, true), false), choices);
        Assert.DoesNotContain(choices, c => c.Gun.Calibre == 4);

        Assert.True(state.Workshop.FitGun(0, 0, new GunChoice(2, true), false));
        Assert.Equal(0, state.Hold.GunsOf(fifty));
        Assert.Equal(new GunChoice(2, true), plane.Build.Guns[0]);

        Assert.False(state.Workshop.FitGun(0, 1, new GunChoice(4, false), false));
        Assert.True(plane.Build.Guns[1].IsEmpty);

        // Off it comes, both barrels back; a damaged barrel mounts damaged.
        Assert.True(state.Workshop.FitGun(0, 0, default, false));
        Assert.Equal(2, state.Hold.GunsOf(fifty));
        state.Hold.AddGuns(fifty.As(true), 1);
        Assert.True(state.Workshop.FitGun(0, 3, new GunChoice(2, false), true));
        Assert.True(plane.DamagedParts.HasFlag(PlaneInstance.GunPart(3)));
        Assert.Equal(0, state.Hold.GunsOf(fifty.As(true)));
    }

    [Fact]
    public void ArmourAndHardpoints_AreBoughtRefundNothingAndKeepTheirDamage()
    {
        var state = Gang(50_000);
        var plane = state.Planes[0];
        int damage = plane.ZoneDamage(ArmourZone.Nose);
        Assert.True(damage > 0);
        int cash = state.Ledger.Cash;

        Assert.True(state.Workshop.FitArmour(0, ArmourZone.Nose, 6));
        Assert.Equal(cash - (2 * HangarEconomy.ArmourStepCost), state.Ledger.Cash);
        Assert.Equal(damage, plane.ZoneDamage(ArmourZone.Nose));
        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Fitting);

        // Presses come off down to the damage, for nothing; never below it.
        cash = state.Ledger.Cash;
        Assert.False(state.Workshop.FitArmour(0, ArmourZone.Nose, 0));
        Assert.True(state.Workshop.FitArmour(0, ArmourZone.Nose, 1));
        Assert.Equal(cash, state.Ledger.Cash);
        Assert.Equal(1, plane.Build.ArmourNose);

        // A wing sets both wings, each press charged.
        Assert.True(state.Workshop.FitArmour(0, ArmourZone.RightWing, 2));
        Assert.Equal((2, 2), (plane.Build.ArmourLeftWing, plane.Build.ArmourRightWing));
        Assert.Equal(cash - (4 * HangarEconomy.ArmourStepCost), state.Ledger.Cash);

        cash = state.Ledger.Cash;
        Assert.True(state.Workshop.FitHardpoints(0, 1, 2));
        Assert.Equal(cash - (2 * HangarEconomy.HardpointCost), state.Ledger.Cash);
        Assert.True(state.Workshop.FitHardpoints(0, 1, 0));
        Assert.Equal(cash - (2 * HangarEconomy.HardpointCost), state.Ledger.Cash);
    }

    [Fact]
    public void ARefusal_ForCashOrWeightChangesNothing()
    {
        var broke = Gang(10);
        Assert.False(broke.Workshop.FitHardpoints(0, 0, 1));
        Assert.Equal("Not enough cash", broke.Workshop.FitRefusal);
        Assert.False(broke.Workshop.FitArmour(0, ArmourZone.Tail, 3));
        Assert.Equal(0, broke.Planes[0].Build.LeftHardpoints);
        Assert.Equal(10, broke.Ledger.Cash);

        // Armour off below its damage names the damage.
        Assert.False(broke.Workshop.FitArmour(0, ArmourZone.Nose, 0));
        Assert.Equal("The armour taken off is damaged: repair it first", broke.Workshop.FitRefusal);

        // The Fury carries 4160 lb: full armour and one wing's four hardpoints sink it.
        var light = new CustomPlaneDef { Name = "Light", Airframe = 0, Engine = 1, ArmourNose = 12, ArmourTail = 12, ArmourLeftWing = 12, ArmourRightWing = 12 };
        var state = CareerState.New("Heavy", Seed, new[] { light }, new CareerTunes { StartingCash = 50_000, StartingWear = 0 });
        int cash = state.Ledger.Cash;
        Assert.False(state.Workshop.FitHardpoints(0, 0, 4));
        Assert.Equal("The plane would be overweight", state.Workshop.FitRefusal);
        Assert.Equal(0, light.LeftHardpoints);
        Assert.Equal(cash, state.Ledger.Cash);
        Assert.True(state.Workshop.FitArmour(0, ArmourZone.Nose, 11));
        Assert.Null(state.Workshop.FitRefusal);
    }

    [Fact]
    public void ApplyToTheGang_CopiesTheSchemeAndKeepsEachPlanesDecals()
    {
        var state = Gang(50_000);
        var from = state.Planes[0].Build;
        var to = state.Planes[1].Build;
        from.PaintPattern = 3;
        from.SetPaintColour(0, 7);
        from.PaintShades[2] = 1;
        from.NoseDecal = 12;
        to.NoseDecal = 30;

        Assert.True(state.Workshop.PaintGang(0));

        Assert.Equal(from.PaintColours, to.PaintColours);
        Assert.Equal(from.PaintShades, to.PaintShades);
        Assert.Equal(HangarPaintTables.Default.Available(3, to.Airframe) ? 3 : to.PaintPattern, to.PaintPattern);
        Assert.Equal(30, to.NoseDecal);

        // The save keeps the paint and the fitting's ledger line.
        state.Workshop.FitHardpoints(0, 0, 1);
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(from.PaintColours, loaded.Planes[1].Build.PaintColours);
        Assert.Contains(loaded.Ledger.Entries, e => e.Category == LedgerCategory.Fitting);
    }

    // A two-plane gang: a worn Warhawk with a .50 in slot one, and a Brigand.
    private static CareerState Gang(int cash)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        var brigand = new CustomPlaneDef { Name = "Old Faithful", Airframe = 4, Engine = 0, ArmourNose = 2 };
        return CareerState.New("Refit Gang", Seed, new[] { warhawk, brigand }, new CareerTunes { StartingCash = cash });
    }
}
