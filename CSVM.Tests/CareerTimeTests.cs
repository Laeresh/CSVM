using System;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Menu;
using Xunit;

namespace CSVM.Tests;

/// <summary>Time in the career: a refit's work hours, the queue's daily hours, a hurt captain's
/// grounding and the skip to the next event. Days pass only by a wait, a skip or a sortie, and the work
/// on a grounded plane goes on over each of them. Every figure is worked by hand from the default tunes.</summary>
public class CareerTimeTests
{
    private const ulong Seed = 0xA6;

    [Fact]
    public void RefitHours_FollowEachJobKind()
    {
        var state = Gang();
        var plane = state.Planes[0];
        int Hours(Action<PlaneInstance> change)
        {
            var after = Copy(plane);
            change(after);
            return state.Workshop.RefitHours(plane, after);
        }

        // An engine: into an empty bay 8 h, a swap 12 h (1.5 x 8), taken off 4 h. A damaged engine
        // swapped for a whole one of the same kind is a swap.
        var bare = Copy(plane);
        bare.Build.Engine = CustomPlaneDef.EngineNone;
        Assert.Equal(8, state.Workshop.RefitHours(bare, plane));
        Assert.Equal(12, Hours(p => p.Build.Engine = 2));
        Assert.Equal(4, Hours(p => p.Build.Engine = CustomPlaneDef.EngineNone));
        Assert.Equal(12, Hours(p => p.DamagedParts = PlaneParts.Engine));

        // A gun: into an empty slot 3 h, a swap 5 h (4.5 rounded up), taken off 2 h (1.5 rounded up).
        Assert.Equal(3, Hours(p => p.Build.Guns[2] = new GunChoice(1, false)));
        Assert.Equal(5, Hours(p => p.Build.Guns[0] = new GunChoice(2, true)));
        Assert.Equal(2, Hours(p => p.Build.Guns[1] = default));

        // Armour: a press (5 units) on at 3 an hour is 2 h; a press off is half that, rounded up to 1 h.
        Assert.Equal(2, Hours(p => p.Build.ArmourNose++));
        Assert.Equal(1, Hours(p => p.Build.ArmourTail--));

        // Hardpoints: 2 h each, added or taken off. Paint: nothing.
        Assert.Equal(6, Hours(p => (p.Build.LeftHardpoints, p.Build.RightHardpoints) = (plane.Build.LeftHardpoints + 2, plane.Build.RightHardpoints + 1)));
        Assert.Equal(0, Hours(p => (p.Build.PaintPattern, p.Build.PaintColours[0]) = (p.Build.PaintPattern + 1, p.Build.PaintColours[0] + 1)));

        // A whole visit sums its jobs.
        Assert.Equal(12 + 3 + 2, Hours(p =>
        {
            p.Build.Engine = 2;
            p.Build.Guns[2] = new GunChoice(1, false);
            p.Build.ArmourNose++;
        }));
    }

    [Fact]
    public void ARefit_WithAMechanic_GroundsThePlaneInTheQueueAndLeavesItsDamage()
    {
        var state = Gang();
        var plane = state.Planes[0];
        var before = Copy(plane);
        plane.Build.Engine = 2;
        int damage = plane.TotalZoneDamage;
        int cash = state.Ledger.Cash;

        Assert.Equal(12, state.Workshop.QueueRefit(0, before));

        Assert.Equal(new[] { new ShopJob("Rusty", 0, 12, Repair: false) }, state.Workshop.Shop);
        Assert.False(plane.CanFly);
        Assert.Equal(12, state.Workshop.ShopHoursLeft(0));

        // Ten hours a day: the twelve take two days. The wear the plane came in with is not touched.
        state.AdvanceDays(1);
        Assert.Equal(new ShopJob("Rusty", 10, 12, Repair: false), state.Workshop.Shop[0]);
        state.AdvanceDays(1);
        Assert.Empty(state.Workshop.Shop);
        Assert.True(plane.CanFly);
        Assert.Equal(damage, plane.TotalZoneDamage);
        Assert.Equal(cash, state.Ledger.Cash);
    }

    [Fact]
    public void ARepairQueuedOnARefit_IsWorkedFirstAndDroppingItKeepsTheRefit()
    {
        var state = Gang();
        var plane = state.Planes[0];
        plane.Repair();
        plane.Damage(ArmourZone.Nose, 3);
        var before = Copy(plane);
        plane.Build.Guns[2] = new GunChoice(1, false);
        Assert.Equal(3, state.Workshop.QueueRefit(0, before));
        Assert.False(state.Workshop.QueuedForRepair(0));

        Assert.True(state.Workshop.QueueRepair(0));
        Assert.True(state.Workshop.QueuedForRepair(0));
        Assert.Equal(1 + 3, state.Workshop.ShopHoursLeft(0));
        Assert.True(state.Workshop.UnqueueRepair(0));
        Assert.Equal(new[] { new ShopJob("Rusty", 0, 3, Repair: false) }, state.Workshop.Shop);

        Assert.True(state.Workshop.QueueRepair(0));
        state.AdvanceDays(1);
        Assert.False(plane.NeedsRepair);
        Assert.True(plane.CanFly);
    }

    [Fact]
    public void ARefit_WithoutAMechanic_IsQueuedForThePortsCrew()
    {
        var state = Gang();
        var plane = state.Planes[0];
        Assert.True(state.Hands.Dismiss(state.Hands.Crew.First(c => c.Role == CrewRole.Mechanic).Id));
        var before = Copy(plane);
        plane.Build.Engine = 2;
        plane.Build.Guns[2] = new GunChoice(1, false);

        // Fifteen hours at the port crew's twelve a day are two days.
        Assert.Equal(15, state.Workshop.QueueRefit(0, before));
        Assert.Equal(new[] { new ShopJob("Rusty", 0, 15, Repair: false) }, state.Workshop.Shop);
        Assert.False(plane.CanFly);
        state.AdvanceDays(1);
        Assert.Equal(new ShopJob("Rusty", 12, 15, Repair: false), state.Workshop.Shop[0]);
        state.AdvanceDays(1);
        Assert.True(plane.CanFly);
    }

    [Fact]
    public void TheLastMechanicLeaving_KeepsAQueuedRefit()
    {
        var state = Gang();
        var plane = state.Planes[0];
        var before = Copy(plane);
        plane.Build.Engine = 2;
        state.Workshop.QueueRefit(0, before);

        Assert.True(state.Hands.Dismiss(state.Hands.Crew.First(c => c.Role == CrewRole.Mechanic).Id));

        Assert.Equal(new[] { new ShopJob("Rusty", 0, 12, Repair: false) }, state.Workshop.Shop);
        Assert.False(plane.CanFly);
    }

    [Fact]
    public void TheQueuesHours_AreFasterInPort_FastestAtAShipyard_AndTheYardsWithoutAMechanic()
    {
        // The default factors: a ten-hour mechanic works 10 on a trip, 15 moored at Kapuai, 20 at Hollywood's shipyard.
        var state = CareerState.New("Factor Gang", Seed, new[] { Warhawk(), Brigand() }, new CareerTunes { Crew = new() { StartingSkill = (4, 4) } });
        Assert.True(state.Hands.MechanicAboard);
        Assert.Equal((10, 15), (state.Workshop.WorkHoursPerDay(inPort: false), state.Workshop.ShopHoursPerDay));
        Assert.True(state.Voyage.MoorAt("hollywood"));
        Assert.Equal(20, state.Workshop.ShopHoursPerDay);

        // The skip reads the moored rate: Rusty's 8 hours of starting wear take one day here.
        Assert.True(state.Workshop.QueueRepair(0));
        Assert.Equal(new CareerEvent(CareerEventKind.ShopDone, 1, "Rusty"), state.NextEvent());

        // Without a mechanic the port's crew works 12 h at any port and nobody works on a trip.
        Assert.True(state.Hands.Dismiss(state.Hands.Crew.First(c => c.Role == CrewRole.Mechanic).Id));
        Assert.False(state.Hands.MechanicAboard);
        Assert.Equal((0, 12), (state.Workshop.WorkHoursPerDay(inPort: false), state.Workshop.ShopHoursPerDay));
        Assert.True(state.Voyage.MoorAt("kapuai"));
        Assert.Equal(12, state.Workshop.ShopHoursPerDay);
    }

    [Fact]
    public void Cancel_UndoesTheVisitAndItsQueuedHours()
    {
        var feature = Feature();
        var state = feature.Current!;
        state.Hold.AddEngines(EngineStock.Of(state.Planes[0].Build.Airframe, 4), 1);
        string entry = feature.Snapshot()!;

        Assert.True(feature.FitEngine(0, EngineStock.Of(state.Planes[0].Build.Airframe, 4)));
        Assert.True(feature.CommitRefit(0, entry));
        Assert.Single(feature.Current!.Workshop.Shop);

        feature.Restore(entry);

        Assert.Empty(feature.Current!.Workshop.Shop);
        Assert.True(feature.Current.Planes[0].CanFly);

        // A visit that changed nothing, or changed only paint, queues nothing.
        Assert.False(feature.CommitRefit(0, feature.Snapshot()!));
    }

    [Fact]
    public void TheSkip_StopsAtPaydayAndChargesIt()
    {
        var state = Gang();
        state.Planes.ToList().ForEach(p => p.Repair());

        var next = state.SkipToNextEvent();

        Assert.Equal(new CareerEvent(CareerEventKind.Payday, 7), next);
        Assert.Equal(7, state.Day);
        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Wages && e.Day == 7);
    }

    [Fact]
    public void TheSkip_StopsWhenTheShopHandsAPlaneBack()
    {
        var state = Gang();
        var before = Copy(state.Planes[0]);
        state.Planes[0].Build.Engine = 2;
        state.Workshop.QueueRefit(0, before);

        Assert.Equal(new CareerEvent(CareerEventKind.ShopDone, 2, "Rusty"), state.SkipToNextEvent());
        Assert.Equal(2, state.Day);
        Assert.True(state.Planes[0].CanFly);
    }

    [Fact]
    public void TheSkip_StopsWhenTheQueueHandsAPlaneBackBeforeAHurtCaptainIsFit()
    {
        var state = Gang();
        (state.Hands.Captain.Injury, state.Hands.Captain.InjuryDaysLeft) = (InjuryState.Wounded, 5);
        Assert.True(state.Hands.Dismiss(state.Hands.Crew.First(c => c.Role == CrewRole.Mechanic).Id));
        Assert.True(state.Workshop.Repair(1));

        Assert.Equal(new CareerEvent(CareerEventKind.ShopDone, 1, "Old Faithful"), state.SkipToNextEvent());
        Assert.True(state.Planes[1].CanFly);
        Assert.Equal(1, state.Day);

        Assert.Equal(new CareerEvent(CareerEventKind.CaptainFit, 4), state.SkipToNextEvent());
        Assert.True(state.Hands.Captain.IsFit);
        Assert.Equal(5, state.Day);
    }

    [Fact]
    public void ASortiesDays_WorkTheQueueWhileTheOthersFlyAndLeaveTheFliersDamage()
    {
        var state = Gang();
        var (flier, queued) = (state.Planes[0], state.Planes[1]);
        flier.Repair();
        queued.Repair();
        queued.Damage(ArmourZone.Nose, 9);
        Assert.True(state.Workshop.QueueRepair(1));
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var result = new SortieResult { PrimaryMet = false };
        result.Planes.Add(new PlaneReport { Plane = 0, ZoneDamage = new[] { 6, 0, 0, 0 } });

        state.CompleteSortie(result);

        // Only the sortie's two days pass, and the queued plane's three hours are done in them. The
        // flier comes home with its six units lost, neither queued nor mended.
        Assert.Equal(state.Tunes.Contracts.SortieDays, state.Day);
        Assert.False(queued.NeedsRepair);
        Assert.True(queued.CanFly);
        Assert.Equal(6, flier.ZoneDamage(ArmourZone.Nose));
        Assert.False(flier.InShop);
    }

    [Fact]
    public void TheStore_RoundTripsTheWorkAndLoadsAVersionTwoSaveWithoutIt()
    {
        var state = Gang();
        var before = Copy(state.Planes[0]);
        state.Planes[0].Build.Engine = 2;
        state.Workshop.QueueRefit(0, before);
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.Equal(state.Workshop.Shop, loaded.Workshop.Shop);

        // A save from before the work fields: the job is a repair with no refit.
        var json = JsonNode.Parse(text)!.AsObject();
        Assert.Equal(CareerStore.Version, (int)json["version"]!);
        json["shop"] = JsonNode.Parse("[{\"plane\": \"Rusty\", \"worked\": 2}]");
        var old = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.Equal(new[] { new ShopJob("Rusty", 2) }, old.Workshop.Shop);
        Assert.True(old.Workshop.QueuedForRepair(0));
        Assert.True(old.Planes[1].CanFly);
    }

    [Fact]
    public void AVersionThreeSavesYardDays_LoadAsRefitHoursInTheQueue()
    {
        var state = Gang();
        var before = Copy(state.Planes[0]);
        state.Planes[0].Build.Engine = 2;
        state.Workshop.QueueRefit(0, before);
        var json = JsonNode.Parse(CareerStore.Serialize(state))!.AsObject();
        json["planes"]![0]!["yardDays"] = 1;
        json["planes"]![1]!["yardDays"] = 2;

        var loaded = CareerStore.Deserialize(json.ToJsonString())!;

        // A day at the yard's 12 h: onto a queued plane's job, or a refit-only job at the end.
        Assert.Equal(new[] { new ShopJob("Rusty", 0, 12 + 12, Repair: false), new ShopJob("Old Faithful", 0, 24, Repair: false) }, loaded.Workshop.Shop);
        Assert.False(loaded.Planes[1].CanFly);
        Assert.DoesNotContain("yardDays", CareerStore.Serialize(loaded), StringComparison.Ordinal);
    }

    private static PlaneInstance Copy(PlaneInstance plane) =>
        new(CustomPlaneStore.Deserialize(CustomPlaneStore.Serialize(plane.Build))!) { DamagedParts = plane.DamagedParts };

    // Two planes, the default tunes, every rolled skill 4: a ten-hour mechanic, no faster in port.
    private static CareerState Gang() =>
        CareerState.New("Test Gang", Seed, new[] { Warhawk(), Brigand() }, new CareerTunes { Crew = new() { StartingSkill = (4, 4) }, Market = new() { PortWorkFactor = 1.0 } });

    private static CareerFeature Feature()
    {
        var store = new CareerStore(System.IO.Path.Combine(TestData.TempDir(), "Careers"));
        var feature = new CareerFeature(() => store, newSeed: () => Seed);
        Assert.True(feature.Start("Time Gang"));
        return feature;
    }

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
