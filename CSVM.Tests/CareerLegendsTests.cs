using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The Legends calendar (PLAN-career-legends-coop A3): five acts on fixed days, started moored in their region or
/// skipped. Also what an act refuses and holds, a mission's result, giving up, and the save.</summary>
public class CareerLegendsTests
{
    private const ulong Seed = 0x1E6_E2D5;

    [Fact]
    public void TheShippedActs_AreTheStorysFiveInOrder_EveryMissionOnce()
    {
        var acts = Legends.Shipped;
        Assert.Equal(new[] { CareerRegion.Hawaii, CareerRegion.Northwest, CareerRegion.Hollywood, CareerRegion.Colorado, CareerRegion.Manhattan }, acts.Select(a => a.Region));
        Assert.Equal(Enumerable.Range(0, 24), acts.SelectMany(a => a.Missions));
        Assert.Throws<JsonException>(() => Legends.Parse("""{ "acts": [ { "id": "a", "region": "Hawaii", "missions": [0], "fee": 1 } ] }"""));
        Assert.Throws<JsonException>(() => Legends.Parse("""{ "acts": [ { "id": "a", "region": "Hawaii", "missions": [] } ] }"""));
    }

    [Fact]
    public void Defaults_LayTheActsOnWeeks4To28_TheirStopsOnPaydays()
    {
        var gang = Gang(CareerTunes.Default);
        Assert.Equal(new[] { 21, 63, 105, 147, 189 }, gang.Legends.Acts.Select(a => a.Day));
        Assert.All(gang.Legends.Acts, a => Assert.Equal(ActOutcome.Ahead, a.Outcome));

        // Every warning and act day falls on a payday, so a default career's skip stops where it did before the acts.
        Assert.All(gang.Legends.Acts, a => Assert.Equal(0, a.Day % CareerTunes.DaysPerWeek));
        Assert.Equal(0, CareerTunes.Default.LegendsWarningDays % CareerTunes.DaysPerWeek);
        Assert.Equal(new CareerEvent(CareerEventKind.Payday, 7), gang.NextEvent());
        Assert.Null(gang.Legends.Warned);
    }

    // Off by default until an act can be flown and given up in the game: a default career passes every act day unchanged.
    [Fact]
    public void ByDefault_TheActsStayShut_PastDay21ContractsStayOpen()
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        var gang = CareerState.New("Default Gang", Seed, new[] { warhawk }, CareerTunes.Quiet);
        Assert.False(CareerTunes.Default.LegendsOn);
        gang.AdvanceDays(22);
        Assert.Null(gang.Legends.Running);
        Assert.All(gang.Legends.Acts, a => Assert.Equal(ActOutcome.Ahead, a.Outcome));
        Assert.Equal(CareerEventKind.Payday, gang.NextEvent().Kind);
        Assert.NotNull(gang.Jobs.Accept(gang.Voyage.Board.Offers[0].Id));
        Assert.Contains("\"legends\"", CareerStore.Serialize(gang), StringComparison.Ordinal);
    }

    [Fact]
    public void TheSkip_StopsAtTheWarning_ThenTheActStartsOnItsDay()
    {
        var gang = Gang(CareerTunes.Quiet with { LegendsWarningDays = 10 });
        gang.AdvanceDays(10);
        Assert.Equal(new CareerEvent(CareerEventKind.LegendsWarning, 1), gang.NextEvent());
        gang.SkipToNextEvent();
        Assert.Same(gang.Legends.Acts[0], gang.Legends.Warned);

        while (gang.Day < 21)
        {
            gang.SkipToNextEvent();
        }

        Assert.Same(gang.Legends.Acts[0], gang.Legends.Running);
        Assert.Equal(0, gang.Legends.Running!.NextMission);
        Assert.Same(gang.Legends.Acts[1], gang.Legends.Next);
    }

    [Fact]
    public void AwayFromTheRegion_TheActIsSkipped_AndAFarStartTravelsEarly()
    {
        var away = Gang(CareerTunes.Quiet, new CareerOptions(Region: CareerRegion.Colorado));
        away.AdvanceDays(21);
        Assert.Equal(ActOutcome.Skipped, away.Legends.Acts[0].Outcome);
        Assert.Null(away.Legends.Running);
        Assert.Equal(ActOutcome.Ahead, away.Legends.Acts[1].Outcome);

        var early = Gang(CareerTunes.Quiet, new CareerOptions(Region: CareerRegion.Colorado));
        var trip = early.Travel("kapuai");
        Assert.Null(trip.Refusal);
        Assert.True(early.Day < 21, "the trip arrives before the act's day");
        early.AdvanceDays(21 - early.Day);
        Assert.Same(early.Legends.Acts[0], early.Legends.Running);
    }

    [Fact]
    public void DuringAnAct_ContractsAndTripsOutOfItsRegionAreRefused()
    {
        var gang = Running(CareerTunes.Quiet);
        Assert.Null(gang.Jobs.Accept(gang.Voyage.Board.Offers[0].Id));
        Assert.Equal("The act keeps the zeppelin in Hawaii", gang.Voyage.TripQuote("neah-bay").Refusal);
        Assert.Null(gang.Voyage.TripQuote("waimea").Refusal);

        Assert.True(gang.Legends.GiveUp());
        Assert.NotNull(gang.Jobs.Accept(gang.Voyage.Board.Offers[0].Id));
    }

    [Fact]
    public void AFailure_KeepsTheActOnItsMission_AMetOneMovesItOn()
    {
        var gang = Running(CareerTunes.Quiet);
        int day = gang.Day;
        var act = gang.CompleteLegendsMission(met: false)!;
        Assert.Equal((ActOutcome.Running, 0, day + CareerTunes.Default.SortieDays), (act.Outcome, act.NextMission, gang.Day));

        gang.CompleteLegendsMission(met: true);
        Assert.Equal(1, act.NextMission);
        for (int i = 1; i < act.Act.Missions.Count; i++)
        {
            gang.CompleteLegendsMission(met: true);
        }

        Assert.Equal(ActOutcome.Done, act.Outcome);
        Assert.Null(gang.CompleteLegendsMission(met: true));
    }

    [Fact]
    public void GivingUp_EndsTheAct_AndTheLaterActsStay()
    {
        var gang = Running(CareerTunes.Quiet);
        gang.CompleteLegendsMission(met: true);
        Assert.True(gang.Legends.GiveUp());
        Assert.Equal(ActOutcome.GivenUp, gang.Legends.Acts[0].Outcome);
        Assert.Null(gang.Legends.Running);
        Assert.False(gang.Legends.GiveUp());
        Assert.All(gang.Legends.Acts.Skip(1), a => Assert.Equal(ActOutcome.Ahead, a.Outcome));
        Assert.Same(gang.Legends.Acts[1], gang.Legends.Next);
    }

    // The settled order: an act and a payday's event on one day open the act first, so the act holds the event.
    [Fact]
    public void AnActAndAnEventOnOneDay_TheActFirst_TheEventDueAtItsEnd()
    {
        var gang = Gang(CareerTunes.Quiet with { EventChances = new Dictionary<EventTrigger, double> { [EventTrigger.Payday] = 1.0 }, LegendsFirstWeek = 2 });

        // A grievance holds on a sullen crew, so the payday's event fires.
        foreach (var member in gang.Hands.Crew.Skip(1))
        {
            member.Morale = 0;
        }

        gang.AdvanceDays(7);
        Assert.Same(gang.Legends.Acts[0], gang.Legends.Running);
        var held = gang.Legends.HeldEvent;
        Assert.NotNull(held);
        Assert.Null(gang.Jobs.PendingEvent);
        Assert.NotEqual(CareerEventKind.Event, gang.NextEvent().Kind);

        foreach (int _ in gang.Legends.Running!.Act.Missions)
        {
            gang.CompleteLegendsMission(met: true);
        }

        Assert.Equal(ActOutcome.Done, gang.Legends.Acts[0].Outcome);
        Assert.Equal(held, gang.Jobs.PendingEvent);
        Assert.Null(gang.Legends.HeldEvent);
    }

    [Fact]
    public void TheCollectors_HeldThroughAnAct_StillComeDueAtItsEnd()
    {
        var gang = Gang(CareerTunes.Quiet with { Collectors = true, LegendsFirstWeek = 2 });
        gang.Ledger.TrySpend(gang.Day, LedgerCategory.Event, gang.Ledger.Cash, "broke");
        gang.AdvanceDays(14);
        Assert.Same(gang.Legends.Acts[0], gang.Legends.Running);
        Assert.Equal(CareerEvents.DebtWarning, gang.Legends.HeldEvent?.Id);
        Assert.Equal(DefenceKind.Collectors, gang.Legends.HeldDefence);
        Assert.Null(gang.Jobs.PendingDefence);

        // The hunt raised after them does not displace them.
        gang.Jobs.RaiseDefence(DefenceKind.Hunt);
        Assert.Equal(DefenceKind.Collectors, gang.Legends.HeldDefence);

        Assert.True(gang.Legends.GiveUp());
        Assert.Equal((gang.Voyage.Moored, DefenceKind.Collectors), (gang.Jobs.PendingDefence, gang.Jobs.PendingDefenceKind));
        Assert.Equal(CareerEvents.DebtWarning, gang.Jobs.PendingEvent?.Id);
        Assert.Null(gang.Legends.HeldDefence);
    }

    [Fact]
    public void TheCalendar_RoundTripsTheStore_AndAnOlderSaveLoadsTheDefaultOne()
    {
        var gang = Running(CareerTunes.Quiet);
        gang.CompleteLegendsMission(met: true);
        gang.CompleteLegendsMission(met: true);
        gang.Legends.HeldEvent = new PendingEvent(CareerEvents.DebtWarning, gang.Day);
        gang.Jobs.RaiseDefence(DefenceKind.Hunt);
        string text = CareerStore.Serialize(gang);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.Equal((2, gang.Legends.HeldEvent, DefenceKind.Hunt), (loaded.Legends.Running!.Next, loaded.Legends.HeldEvent, loaded.Legends.HeldDefence));

        // A save from before the calendar loads the default one, the acts whose day it is past skipped.
        var json = JsonNode.Parse(text)!.AsObject();
        json.Remove("legends");
        json["day"] = 30;
        var older = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.Equal(new[] { ActOutcome.Skipped, ActOutcome.Ahead, ActOutcome.Ahead, ActOutcome.Ahead, ActOutcome.Ahead }, older.Legends.Acts.Select(a => a.Outcome));
        Assert.Equal(63, older.Legends.Next!.Day);
    }

    /// <summary>Binds <see cref="Legends.Shipped"/> to the repository's file before any test runs.</summary>
    [ModuleInitializer]
    internal static void BindShipped() =>
        Legends.Shipped = Legends.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_legends.json"));

    // A Kapuai gang on its first act's day, the act running.
    private static CareerState Running(CareerTunes tunes)
    {
        var gang = Gang(tunes);
        gang.AdvanceDays(21);
        Assert.NotNull(gang.Legends.Running);
        return gang;
    }

    private static CareerState Gang(CareerTunes tunes, CareerOptions? options = null)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        return CareerState.New("Legends Gang", Seed, new[] { warhawk }, tunes with { LegendsOn = true }, options);
    }
}
