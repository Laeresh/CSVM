using System;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>Travel between ports: days from the great-circle distance, fuel at departure and the
/// refusals. The mechanic works the queue on the way; without one nobody does. The ambush roll leaves a base defence
/// pending through a save.</summary>
public class CareerTravelTests
{
    private const ulong Seed = 0x7A_3E1;

    [Theory]
    [InlineData("hollywood", "neah-bay", 1, 0, 3)]
    [InlineData("hollywood", "manhattan", 1, 0, 5)]
    [InlineData("kapuai", "hollywood", 1, 0, 6)]
    [InlineData("kapuai", "manhattan", 1, 0, 6)]
    [InlineData("hollywood", "neah-bay", 3, 5, 2)]
    [InlineData("hollywood", "manhattan", 3, 5, 3)]
    [InlineData("kapuai", "hollywood", 3, 5, 3)]
    [InlineData("neah-bay", "la-push", 3, 9, 1)]
    public void ATripsDays_ComeFromTheDistance_ClampedThenCutByEnginesAndNavigator(string from, string to, int engines, int navigator, int days)
    {
        var state = Gang(cash: 100_000);
        Assert.True(state.Voyage.MoorAt(from));
        state.Zeppelin.SetLevel(ZeppelinModule.Engines, engines);
        if (navigator > 0)
        {
            state.Hands.Enlist(new CrewMember("Vera Tanaka", CrewRole.Navigator) { Skill = navigator });
        }

        var trip = state.Voyage.TripQuote(to);

        Assert.Null(trip.Refusal);
        Assert.Equal(days, trip.Days);
        Assert.Equal((int)Math.Round(days * 200 * state.Zeppelin.FuelPerDayFactor, MidpointRounding.AwayFromZero), trip.Fuel);
    }

    [Fact]
    public void TheDistances_AreGreatCircleKm_AndTheHawaiiLegClampsToSixDays()
    {
        var tunes = CareerTunes.Default;
        double Km(string a, string b) => CareerTravel.Km(CareerPorts.Of(a)!, CareerPorts.Of(b)!);

        Assert.InRange(Km("hollywood", "neah-bay"), 1600, 1700);
        Assert.InRange(Km("hollywood", "manhattan"), 3900, 4000);
        Assert.InRange(Km("kapuai", "manhattan"), 8700, 8900);
        Assert.Equal(Km("hollywood", "manhattan"), Km("manhattan", "hollywood"), 6);
        Assert.Equal(1, CareerTravel.BaseDays(0, tunes));
        Assert.Equal(6, CareerTravel.BaseDays(Km("kapuai", "manhattan"), tunes));
    }

    [Fact]
    public void WreckedCells_DoubleATripsDays()
    {
        var state = Gang(cash: 100_000);
        Assert.True(state.Voyage.MoorAt("hollywood"));
        state.Zeppelin.WreckGasCells();

        Assert.Equal(10, state.Voyage.TripQuote("manhattan").Days);
    }

    [Fact]
    public void Travel_ChargesFuelOnceAtDeparture_PassesTheDays_AndMoorsThere()
    {
        var state = Gang(cash: 100_000);
        Assert.True(state.Voyage.MoorAt("hollywood"));
        state.Zeppelin.SetLevel(ZeppelinModule.Engines, 3);

        var trip = state.Travel("manhattan");

        // Five days at 0.7 is 3.5, rounded to 4; four days at $200 times 1.3.
        Assert.Equal((4, 1040), (trip.Days, trip.Fuel));
        Assert.Equal("manhattan", state.Voyage.Moored.Id);
        Assert.Equal(4, state.Day);
        var fuel = Assert.Single(state.Ledger.Entries, e => e.Category == LedgerCategory.Fuel);
        Assert.Equal((0, -1040), (fuel.Day, fuel.Cash));
    }

    [Fact]
    public void Travel_IsRefusedForEachReason_ChangingNothing()
    {
        var state = Gang(cash: 999);
        Assert.Equal("Unknown port", state.Travel("atlantis").Refusal);
        Assert.Equal("Already moored here", state.Travel("kapuai").Refusal);

        Assert.True(state.Voyage.MoorAt("hollywood"));
        Assert.Equal(1000, state.Voyage.TripQuote("manhattan").Fuel);
        Assert.Equal("Not enough cash for fuel", state.Travel("manhattan").Refusal);
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 30_000);

        Assert.NotNull(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));
        Assert.Equal("Fly the contract or abandon it first", state.Travel("manhattan").Refusal);
        state.Jobs.AbandonContract();

        Assert.True(state.Zeppelin.Upgrade(ZeppelinModule.Engines));
        Assert.Equal("The shipyard is at work", state.Travel("manhattan").Refusal);
        state.Zeppelin.Work = null;

        state.Jobs.PendingDefence = CareerPorts.Of("hollywood");
        Assert.Equal("Raiders are closing in", state.Travel("manhattan").Refusal);

        Assert.Equal(("hollywood", 0), (state.Voyage.Moored.Id, state.Day));
        Assert.DoesNotContain(state.Ledger.Entries, e => e.Category == LedgerCategory.Fuel);
        Assert.Equal(30_999 - 8000, state.Ledger.Cash);
    }

    [Fact]
    public void OnTheWay_TheQueueRunsAtTheTripRate_AndPaydayFalls()
    {
        // Three days first, so the six-day leg to Hollywood crosses the day 7 payday.
        var state = Gang(cash: 100_000);
        state.AdvanceDays(3);
        Assert.True(state.Workshop.QueueRepair(0));
        state.Workshop.RestoreYardDays(1, 10);
        int first = state.Workshop.ShopHoursLeft(0);
        int rate = state.Workshop.WorkHoursPerDay(inPort: false);
        Assert.InRange(first, 1, 6 * rate);
        state.Hands.Captain.Injury = InjuryState.Wounded;
        state.Hands.Captain.InjuryDaysLeft = 10;

        var trip = state.Travel("hollywood");

        // The mechanic's own hours each day, no port factor: the fix, then the rest into the refit.
        Assert.Equal(6, trip.Days);
        Assert.Equal(9, state.Day);
        Assert.False(state.Planes[0].NeedsRepair);
        Assert.Equal(new[] { new ShopJob("Old Faithful", (6 * rate) - first, 120, Repair: false) }, state.Workshop.Shop);
        Assert.Equal(4, state.Hands.Captain.InjuryDaysLeft);
        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Wages && e.Day == CareerTunes.DaysPerWeek);
        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Upkeep && e.Day == CareerTunes.DaysPerWeek);
    }

    [Fact]
    public void OnTheWay_WithoutAMechanic_NobodyWorksTheQueue()
    {
        var state = Gang(cash: 100_000);
        Assert.True(state.Hands.Dismiss(state.Hands.Crew.Single(c => c.Role == CrewRole.Mechanic).Id));
        Assert.True(state.Workshop.QueueRepair(0));
        Assert.Equal(0, state.Workshop.WorkHoursPerDay(inPort: false));

        state.Travel("hollywood");

        Assert.Equal(new[] { new ShopJob("Rusty", 0) }, state.Workshop.Shop);
        Assert.True(state.Planes[0].NeedsRepair);
    }

    [Theory]
    [InlineData(1, 0, 0.075)]
    [InlineData(3, 0, 0.125)]
    [InlineData(3, 5, 0.075)]
    public void TheAmbushOdds_OverManySeeds_MatchTheFloorAndTheNavigator(int floor, int navigator, double chance)
    {
        var tunes = CareerTunes.Default;
        double odds = CareerTravel.AmbushChance(floor, tunes.Crew.NavigatorAmbushCutPerSkill * navigator, tunes);
        Assert.Equal(chance, odds, 9);

        var manhattan = CareerPorts.Of("manhattan")!;
        int hits = Enumerable.Range(0, 20_000).Count(s => CareerTravel.Ambushed((ulong)s, s % 50, manhattan, odds));
        Assert.InRange(hits / 20_000.0, chance - 0.01, chance + 0.01);
    }

    [Fact]
    public void TheAmbushChance_NeverFallsBelowZero_AndManhattansFloorIsThree()
    {
        var tunes = CareerTunes.Default;
        Assert.Equal(0.0, CareerTravel.AmbushChance(1, 0.5, tunes));
        Assert.Equal(3, tunes.ThreatFloorOf(CareerRegion.Manhattan));
    }

    [Fact]
    public void APendingAmbush_SurvivesTheStore_AndBlocksAcceptTravelAndTheSkip()
    {
        var manhattan = CareerPorts.Of("manhattan")!;
        double chance = CareerTravel.AmbushChance(3, 0, CareerTunes.Default);
        ulong seed = Enumerable.Range(0, 1000).Select(s => (ulong)s).First(s => CareerTravel.Ambushed(s, 0, manhattan, chance));
        var state = Gang(cash: 100_000, seed: seed);

        var trip = state.Travel("manhattan");
        Assert.True(trip.Ambush);
        Assert.Same(manhattan, state.Jobs.PendingDefence);

        string text = CareerStore.Serialize(state);
        Assert.Equal("manhattan", JsonNode.Parse(text)!["defence"]!.GetValue<string>());
        Assert.Equal(0, JsonNode.Parse(text)!["ambushDay"]!.GetValue<int>());
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.Same(manhattan, loaded.Jobs.PendingDefence);
        Assert.Equal(0, loaded.Voyage.LastAmbushDay);

        // Held between ports, the gang finds no board to take an offer from (#501).
        int day = loaded.Day;
        Assert.Empty(loaded.Voyage.Board.Offers);
        Assert.Equal("Raiders are closing in", loaded.Travel("hollywood").Refusal);
        Assert.Equal(new CareerEvent(CareerEventKind.BaseDefence, 0), loaded.NextEvent());
        Assert.Equal(CareerEventKind.BaseDefence, loaded.SkipToNextEvent().Kind);
        Assert.Equal(day, loaded.Day);

        // The base defence's seam clears it; then the trip lands, and the gang trades and travels again.
        loaded.Jobs.PendingDefence = null;
        Assert.True(loaded.ContinueTravel());
        Assert.NotEqual(CareerEventKind.BaseDefence, loaded.NextEvent().Kind);
        Assert.NotNull(loaded.Jobs.Accept(loaded.Voyage.Board.Offers[0].Id));
        Assert.False(JsonNode.Parse(CareerStore.Serialize(loaded))!.AsObject().ContainsKey("defence"));
    }

    [Fact]
    public void AnAmbush_HoldsTheTripBetweenPorts_ThroughTheStore_UntilContinueTravelLandsItAfterTheFight()
    {
        var manhattan = CareerPorts.Of("manhattan")!;
        double chance = CareerTravel.AmbushChance(3, 0, CareerTunes.Default);
        ulong seed = Enumerable.Range(0, 1000).Select(s => (ulong)s).First(s => CareerTravel.Ambushed(s, 0, manhattan, chance));
        var state = Gang(cash: 100_000, seed: seed);
        var from = state.Voyage.Moored;

        var trip = state.Travel("manhattan");

        // The days, fuel and mooring are the trip's, as an unheld one's; between ports the board, recruits and yard offer nothing.
        Assert.Equal((from, trip), state.Voyage.Held);
        Assert.Equal((manhattan, trip.Days), (state.Voyage.Moored, state.Day));
        Assert.Equal(-trip.Fuel, Assert.Single(state.Ledger.Entries, e => e.Category == LedgerCategory.Fuel).Cash);
        Assert.Empty(state.Voyage.Board.Offers);
        Assert.Empty(state.Voyage.Recruits.Candidates);
        Assert.Equal("The zeppelin is under way", state.Zeppelin.UpgradeRefusal(ZeppelinModule.Engines));

        // A save made while held reloads held; an older file, without the keys, reads moored.
        string text = CareerStore.Serialize(state);
        var json = JsonNode.Parse(text)!.AsObject();
        Assert.Equal((from.Id, trip.Days, trip.Fuel), (json["heldFrom"]!.GetValue<string>(), json["heldDays"]!.GetValue<int>(), json["heldFuel"]!.GetValue<int>()));
        state = CareerStore.Deserialize(text)!;
        Assert.Equal(text, CareerStore.Serialize(state));
        Assert.Equal((from, trip), state.Voyage.Held);
        json.Remove("heldFrom");
        json.Remove("heldDays");
        json.Remove("heldFuel");
        Assert.Null(CareerStore.Deserialize(json.ToJsonString())!.Voyage.Held);

        // The raiders are fought first; the trip goes on only once their fight is over, and nowhere else.
        Assert.False(state.ContinueTravel());
        Assert.NotNull(state.Jobs.TakeDefence());
        Assert.False(state.ContinueTravel());
        state.CompleteSortie(new SortieResult { PrimaryMet = true });
        Assert.Equal("The zeppelin is under way", state.Travel("hollywood").Refusal);
        Assert.Null(state.Jobs.TakeEventSortie());

        Assert.True(state.ContinueTravel());
        Assert.Null(state.Voyage.Held);
        Assert.Equal((manhattan, trip.Days + state.Tunes.Contracts.SortieDays), (state.Voyage.Moored, state.Day));
        Assert.Single(state.Ledger.Entries, e => e.Category == LedgerCategory.Fuel);
        Assert.NotEmpty(state.Voyage.Board.Offers);
        Assert.False(state.ContinueTravel());
    }

    [Fact]
    public void ATripWithoutAnAmbush_LeavesNoDefence_AndAnUnknownDefencePortDoesNotLoad()
    {
        var manhattan = CareerPorts.Of("manhattan")!;
        ulong seed = Enumerable.Range(0, 1000).Select(s => (ulong)s).First(s => !CareerTravel.Ambushed(s, 0, manhattan, CareerTravel.AmbushChance(3, 0, CareerTunes.Default)));
        var state = Gang(cash: 100_000, seed: seed);

        Assert.False(state.Travel("manhattan").Ambush);
        Assert.Null(state.Jobs.PendingDefence);
        Assert.Null(state.Voyage.Held);
        Assert.False(state.ContinueTravel());

        // An older save, or one never ambushed, reads no last ambush, so no cooldown runs, and no held trip.
        var json = JsonNode.Parse(CareerStore.Serialize(state))!.AsObject();
        Assert.False(json.ContainsKey("ambushDay"));
        Assert.False(json.ContainsKey("heldFrom"));
        Assert.Null(CareerStore.Deserialize(json.ToJsonString())!.Voyage.LastAmbushDay);
        json["defence"] = "atlantis";
        Assert.Null(CareerStore.Deserialize(json.ToJsonString()));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void TheRaidersRate_OverManyCareers_IsTheHalvedBasePlusEachHostileGangsShare(int hostile)
    {
        var tunes = CareerTunes.Default;
        var gangs = Factions.Shipped.All.Where(f => f.Kind == FactionKind.PirateGang).ToList();
        Assert.Equal(4, gangs.Count);
        double chance = CareerTravel.AmbushChance(1, 0, tunes, hostile);
        Assert.Equal(0.075 + (0.05 * hostile), chance, 9);

        // The rate over many careers' first trips, on the roll's own keyed stream.
        var neahBay = CareerPorts.Of("neah-bay")!;
        int hits = Enumerable.Range(0, 20_000).Count(s => CareerTravel.Ambushed((ulong)s, 0, neahBay, chance));
        Assert.InRange(hits / 20_000.0, chance - 0.01, chance + 0.01);

        // A career's roll is that one, its hostile gangs counted from the standing.
        for (ulong seed = 0; seed < 40; seed++)
        {
            var state = Gang(cash: 100_000, seed: seed);
            foreach (var gang in gangs.Take(hostile))
            {
                state.Standing.Change(gang.Id, tunes.Heat.StandingTierFloors[tunes.Travel.AmbushHostileTier] - 1);
            }

            Assert.Equal(hostile, state.Voyage.HostileGangs);
            foreach (var to in CareerPorts.All)
            {
                state.Voyage.LastAmbushDay = null;
                double odds = CareerTravel.AmbushChance(tunes.ThreatFloorOf(to.Region), 0, tunes, hostile);
                Assert.Equal(CareerTravel.Ambushed(seed, 0, to, odds), state.Voyage.Ambushes(to, 0));
            }
        }
    }

    [Fact]
    public void AGangOnlyDisliked_IsHostile_ANeutralOneIsNot()
    {
        var state = Gang();
        state.Standing.Change("black-hat", -25);
        Assert.Equal(0, state.Voyage.HostileGangs);
        state.Standing.Change("black-hat", -1);
        state.Standing.Change("british", -100);
        Assert.Equal(1, state.Voyage.HostileGangs);
    }

    [Fact]
    public void OverManyCareers_NoTwoTripAmbushesFallInsideTheCooldown_ThoughTheRollWouldHaveHit()
    {
        var tunes = new CareerTunes { StartingCash = 10_000_000, Travel = new() { EventChances = CareerTunes.Quiet.Travel.EventChances }, Heat = new() { LegendsOn = false } };
        var gangs = Factions.Shipped.All.Where(f => f.Kind == FactionKind.PirateGang).ToList();
        int ambushes = 0, held = 0;
        for (ulong seed = 0; seed < 15; seed++)
        {
            var state = CareerState.New("Cooldown Gang", seed, new[] { new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1 } }, tunes);
            gangs.ForEach(g => state.Standing.Change(g.Id, -100));
            Assert.True(state.Voyage.MoorAt("hollywood"));
            int? last = null;
            for (int i = 0; i < 30; i++)
            {
                var to = CareerPorts.Of(i % 2 == 0 ? "neah-bay" : "hollywood")!;
                int day = state.Day;
                var trip = state.Travel(to.Id);
                Assert.Null(trip.Refusal);
                if (last is { } l && day - l < tunes.Travel.AmbushCooldownDays)
                {
                    Assert.False(trip.Ambush, $"seed {seed}: ambushed on day {day}, {day - l} days after the last");
                    held += CareerTravel.Ambushed(seed, day, to, CareerTravel.AmbushChance(tunes.ThreatFloorOf(to.Region), 0, tunes, 4)) ? 1 : 0;
                }

                if (trip.Ambush)
                {
                    (last, ambushes) = (day, ambushes + 1);
                    Assert.Equal(day, state.Voyage.LastAmbushDay);
                    state.Jobs.PendingDefence = null;
                    Assert.True(state.ContinueTravel());
                }
            }
        }

        Assert.True(ambushes > 15 && held > 5,$"{ambushes} ambushes, {held} rolls the cooldown held off");
    }

    [Fact]
    public void TheHuntersRoll_StandsOutsideTheCooldown_AndStartsNone()
    {
        var haven = CareerPorts.Of("sky-haven")!;
        int hunted = 0;
        for (ulong seed = 0; seed < 100; seed++)
        {
            var state = Gang(cash: 100_000, seed: seed);
            state.Notoriety.Heat = Heat.ClosedLine;
            state.Notoriety.HeatRegion = haven.Region;
            state.Voyage.LastAmbushDay = state.Day;
            bool expected = Heat.Hunted(seed, state.Day, haven, state.Tunes);
            hunted += expected ? 1 : 0;
            Assert.Equal(expected, state.Voyage.Ambushes(haven, 0));
            Assert.Equal(state.Day, state.Voyage.LastAmbushDay);

            state.Voyage.LastAmbushDay = null;
            bool raiders = CareerTravel.Ambushed(seed, state.Day, haven, CareerTravel.AmbushChance(state.Tunes.ThreatFloorOf(haven.Region), 0, state.Tunes));
            Assert.Equal(raiders || expected, state.Voyage.Ambushes(haven, 0));
            Assert.Equal(raiders ? state.Day : (int?)null, state.Voyage.LastAmbushDay);
        }

        Assert.InRange(hunted, 5, 95);
    }

    private static CareerState Gang(int cash = 6000, ulong seed = Seed)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        var brigand = new CustomPlaneDef { Name = "Old Faithful", Airframe = 4, Engine = 0, ArmourNose = 2, ArmourTail = 2 };
        brigand.Guns[0] = new GunChoice(3, false);
        return CareerState.New("Travel Gang", seed, new[] { warhawk, brigand }, new CareerTunes { StartingCash = cash });
    }
}
