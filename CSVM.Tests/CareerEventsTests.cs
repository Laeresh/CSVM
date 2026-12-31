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

/// <summary>The events between sorties: the committed table, the blocking pending event and its save, and each trigger's hook.
/// Then the draw's purity and conditions, the cooldown, the quiet tunes and what each kind of answer applies.</summary>
public class CareerEventsTests
{
    private const ulong Seed = 0xA6;

    // Every trigger always fires, no cooldown, no ambush to pre-empt a trip's event, cash for every trip's fuel.
    private static readonly CareerTunes Eventful = new()
    {
        StartingCash = 100_000,
        Travel = new()
        {
            EventChances = Enum.GetValues<EventTrigger>().ToDictionary(t => t, _ => 1.0),
            AmbushChance = 0,
            AmbushChancePerThreatFloor = 0,
        },
        Contracts = new() { EventCooldownDays = 0 },
    };

    [Fact]
    public void TheShippedFile_LoadsEveryEventWithKnownOutcomes()
    {
        string path = Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_events.json");
        int rows = JsonNode.Parse(File.ReadAllText(path))!["events"]!.AsArray().Count;
        var table = CareerEvents.Parse(File.ReadAllText(path));

        Assert.Equal(rows, table.All.Count);
        Assert.InRange(table.All.Count, 15, 24);
        Assert.Equal(table.All.Count, table.All.Select(e => e.Id).Distinct().Count());
        Assert.All(table.All, e =>
        {
            Assert.InRange(e.Choices.Count, 2, 3);
            // Only the debt warning, a treasure's buyer and the agreements, which the career raises itself, are never drawn.
            Assert.True((e.Weight > 0) != (e.Id is CareerEvents.DebtWarning or CareerEvents.TreasureBuyer or CareerEvents.LetterOffer or CareerEvents.LetterEnd or CareerEvents.ServiceOffer or CareerEvents.ServiceEnd) && e.Text.Length > 0, e.Id);
            Assert.All(e.Choices, c => Assert.False(string.IsNullOrWhiteSpace(c.Text), e.Id));
        });
        Assert.Equal(Enum.GetValues<EventTrigger>(), table.All.Select(e => e.Trigger).Distinct().OrderBy(t => t));
    }

    [Fact]
    public void AnUnknownKey_FailsTheFile()
    {
        Assert.Throws<JsonException>(() => CareerEvents.Parse(
            """{ "events": [ { "id": "x", "trigger": "Payday", "choices": [ { "text": "a", "cassh": 5 } ] } ] }"""));
        Assert.Throws<JsonException>(() => CareerEvents.Parse(
            """{ "events": [ { "id": "x", "trigger": "Payday", "choices": [ { "text": "a", "sortie": "Picnic" } ] } ] }"""));
    }

    [Fact]
    public void APendingEvent_BlocksAcceptWaitAndTravel_UntilAnswered()
    {
        var state = Gang(CareerTunes.Quiet);
        state.Jobs.PendingEvent = new PendingEvent("camera-plane", 0);
        int offer = state.Voyage.Board.Offers[0].Id;

        Assert.Null(state.Jobs.Accept(offer));
        state.AdvanceDays(1);
        Assert.Equal(0, state.Day);
        Assert.Equal("An event waits for an answer", state.Voyage.TripQuote(CareerPorts.All[1].Id).Refusal);
        Assert.Equal(new CareerEvent(CareerEventKind.Event, 0), state.NextEvent());
        Assert.Null(state.Jobs.AnswerEvent(2));

        Assert.Equal("Take the studio's offer", state.Jobs.AnswerEvent(0)!.Text);
        Assert.Null(state.Jobs.PendingEvent);
        Assert.Equal(EventSortieKind.CameraPlane, state.Jobs.PendingEventSortie);
        Assert.NotNull(state.Jobs.Accept(offer));
        state.AdvanceDays(1);
        Assert.Equal(1, state.Day);
    }

    [Fact]
    public void APendingEvent_SurvivesASaveAndLoad()
    {
        var state = Gang(CareerTunes.Quiet);
        state.Jobs.PendingEvent = new PendingEvent("crew-grievance", 0, state.Hands.Crew[1].Id, "Kingdom of Hawaii", "medusa");
        state.Jobs.LastEventDay = 0;
        state.Jobs.PendingEventSortie = EventSortieKind.Mutiny;
        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(state.Jobs.PendingEvent, loaded.Jobs.PendingEvent);
        Assert.Equal((0, EventSortieKind.Mutiny), (loaded.Jobs.LastEventDay!.Value, loaded.Jobs.PendingEventSortie!.Value));
        Assert.Equal(text, CareerStore.Serialize(loaded));

        // A file without the keys has nothing pending, and an event the table no longer holds reads as none.
        var json = JsonNode.Parse(text)!.AsObject();
        json["event"]!["id"] = "retired-event";
        Assert.Null(CareerStore.Deserialize(json.ToJsonString())!.Jobs.PendingEvent);
        json.Remove("event");
        json.Remove("eventDay");
        json.Remove("eventSortie");
        var older = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.Equal((null, null, null), (older.Jobs.PendingEvent, older.Jobs.LastEventDay, older.Jobs.PendingEventSortie));
    }

    [Fact]
    public void APayday_RollsItsEvent_InPortOnly()
    {
        var state = Gang(Eventful);
        state.Hands.Crew[1].Morale = 20;
        state.AdvanceDays(CareerTunes.DaysPerWeek);

        Assert.Equal(EventTrigger.Payday, state.Jobs.PendingEventDef!.Trigger);
        Assert.Equal(CareerTunes.DaysPerWeek, state.Jobs.LastEventDay);

        // A trip over a payday rolls no payday event: the trip's own fires on mooring.
        var away = Gang(Eventful);
        away.Hands.Crew[1].Morale = 20;
        away.AdvanceDays(CareerTunes.DaysPerWeek - 1);
        var far = CareerPorts.All.Where(p => p != away.Voyage.Moored).OrderByDescending(p => CareerTravel.Km(away.Voyage.Moored, p)).First();
        Assert.Null(away.Travel(far.Id).Refusal);
        Assert.Equal(EventTrigger.Trip, away.Jobs.PendingEventDef!.Trigger);
    }

    [Fact]
    public void ATrip_RollsItsEventAheadOfTheArrivals()
    {
        var state = Gang(Eventful);
        Assert.Null(state.Travel(CareerPorts.All[1].Id).Refusal);
        Assert.Equal(EventTrigger.Trip, state.Jobs.PendingEventDef!.Trigger);

        var arrival = Gang(new CareerTunes { Travel = new() { EventChances = new Dictionary<EventTrigger, double> { [EventTrigger.Arrival] = 1 }, AmbushChance = 0, AmbushChancePerThreatFloor = 0 } });
        Assert.Null(arrival.Travel(CareerPorts.All[1].Id).Refusal);
        Assert.Equal(EventTrigger.Arrival, arrival.Jobs.PendingEventDef!.Trigger);
    }

    [Fact]
    public void TheSameSeedAndDay_PickTheSameEvent()
    {
        var a = Gang(Eventful);
        var b = Gang(Eventful);
        var picks = Enumerable.Range(0, 4).Select(_ =>
        {
            a.Travel(CareerPorts.All.First(p => p != a.Voyage.Moored).Id);
            b.Travel(CareerPorts.All.First(p => p != b.Voyage.Moored).Id);
            Assert.Equal(a.Jobs.PendingEvent, b.Jobs.PendingEvent);
            var id = a.Jobs.PendingEvent?.Id;
            a.Jobs.AnswerEvent(0);
            b.Jobs.AnswerEvent(0);
            return id;
        }).ToList();

        Assert.All(picks, Assert.NotNull);
        Assert.Equal(CareerEvents.Shipped.Roll(a, EventTrigger.Arrival), CareerEvents.Shipped.Roll(a, EventTrigger.Arrival));
    }

    [Fact]
    public void TheCooldown_HoldsTheNextEvent()
    {
        var tunes = new CareerTunes { Travel = new() { EventChances = Eventful.Travel.EventChances, AmbushChance = 0, AmbushChancePerThreatFloor = 0 }, Contracts = new() { EventCooldownDays = 30 } };
        var state = Gang(tunes);
        state.Travel(CareerPorts.All[1].Id);
        Assert.NotNull(state.Jobs.PendingEvent);
        state.Jobs.AnswerEvent(0);

        state.Travel(CareerPorts.All[0].Id);
        Assert.Null(state.Jobs.PendingEvent);
    }

    [Fact]
    public void QuietTunes_NeverFireAnEvent()
    {
        var state = Gang(CareerTunes.Quiet);
        state.Hands.Crew[1].Morale = 20;
        for (int i = 0; i < 4; i++)
        {
            state.Travel(CareerPorts.All[(i % 2) + 1].Id);
            state.Jobs.PendingDefence = null;
            state.AdvanceDays(CareerTunes.DaysPerWeek);
        }

        Assert.Null(state.Jobs.PendingEvent);
        Assert.Null(state.Jobs.LastEventDay);
    }

    [Fact]
    public void AnAnswer_AppliesItsOutcome()
    {
        var state = Gang(CareerTunes.Quiet);
        var hand = state.Hands.Crew[1];
        hand.Morale = 20;
        int cash = state.Ledger.Cash;

        state.Jobs.PendingEvent = new PendingEvent("crew-grievance", 0, hand.Id);
        state.Jobs.AnswerEvent(0);
        Assert.Equal((cash - 300, 40), (state.Ledger.Cash, hand.Morale));
        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Event && e.Cash == -300);

        int crew = state.Hands.Crew.Count;
        state.Jobs.PendingEvent = new PendingEvent("crew-grievance", 0, hand.Id);
        state.Jobs.AnswerEvent(2);
        Assert.Equal(crew - 1, state.Hands.Crew.Count);
        Assert.DoesNotContain(hand, state.Hands.Crew);

        state.Jobs.PendingEvent = new PendingEvent("deserter-return", 0);
        state.Jobs.AnswerEvent(0);
        Assert.Equal(crew, state.Hands.Crew.Count);
        Assert.Equal(CrewRole.Pilot, state.Hands.Crew[^1].Role);

        int debt = state.Ledger.Debt;
        state.Jobs.PendingEvent = new PendingEvent("collectors-call", 0);
        state.Jobs.AnswerEvent(0);
        Assert.Equal((debt - 2400, cash - 2300), (state.Ledger.Debt, state.Ledger.Cash));

        state.Jobs.PendingEvent = new PendingEvent("rival-taunt", 0, Rival: state.Rivals.All[0].Faction);
        state.Jobs.AnswerEvent(0);
        Assert.Equal((10, 1), (state.Rivals.All[0].Grudge, state.Notoriety.Fame));

        state.Jobs.PendingEvent = new PendingEvent("law-bribe", 0, Faction: state.Voyage.Moored.Nation);
        state.Jobs.AnswerEvent(1);
        Assert.Equal(-3, state.Standing.Of(state.Voyage.Moored.Nation));

        state.Jobs.PendingEvent = new PendingEvent("leaking-cell", 0);
        state.Jobs.AnswerEvent(1);
        Assert.True(state.Zeppelin.GasCellsWrecked);
    }

    [Fact]
    public void AnEventDraw_HoldsItsConditions()
    {
        var gangs = Enumerable.Range(0, 40).Select(s => Gang(Eventful, (ulong)s)).ToList();
        var arrivals = gangs.Select(g => CareerEvents.Shipped.Roll(g, EventTrigger.Arrival)!.Id).ToList();
        Assert.DoesNotContain(arrivals, id => id is "law-bribe" or "faction-envoy");

        // The mutiny outweighs every other payday event once it brews.
        foreach (var member in gangs.SelectMany(g => g.Hands.Crew.Skip(1)))
        {
            member.Morale = 0;
        }

        Assert.All(gangs, g => Assert.True(g.Hands.MutinyBrewing));
        var paydays = gangs.Select(g => CareerEvents.Shipped.Roll(g, EventTrigger.Payday)!.Id).ToList();
        Assert.True(paydays.Count(id => id == "mutiny") > paydays.Count / 2, string.Join(", ", paydays));
    }

    /// <summary>Binds <see cref="CareerEvents.Shipped"/> to the repository's file before any test runs.</summary>
    [ModuleInitializer]
    internal static void BindShipped() =>
        CareerEvents.Shipped = CareerEvents.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_events.json"));

    private static CareerState Gang(CareerTunes tunes, ulong seed = Seed)
    {
        var starters = new[] { 0, 1, 2 }.Select(i =>
            new CustomPlaneDef { Name = "Plane " + i, Airframe = 5, Engine = 1, ArmourNose = 2, PaintPattern = CustomPlaneDef.StockPattern });
        return CareerState.New("Event Gang", seed, starters, tunes);
    }
}
