using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The bounty hunters: their chance from heat 50 and the trail they lose for a while once met.
/// Each one downed takes heat off, more once all are down. The trip event's hunters hold the same trail and relief.</summary>
public class CareerBountyHunterTests
{
    private const ulong Seed = 0xB7;

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    private static readonly Contract Patrol = new(1, JobType.Patrol, EmployerKind.Corporation, 2, 3000, 0, 5, 77,
        EmployerFaction: "blake-aviation", TargetFaction: "hollywood-knight");

    [Fact]
    public void TheChance_RisesFromItsLineToItsTop_AndOffTheTrailIsNone()
    {
        Assert.Equal((0.10, 0.25), (Tunes.Contracts.HunterChanceAtLine, Tunes.Contracts.HunterChanceAtMax));
        Assert.Equal(0.0, Rate(Heat.HuntersLine - 1, quiet: false));
        Assert.InRange(Rate(Heat.HuntersLine, quiet: false), Tunes.Contracts.HunterChanceAtLine - 0.02, Tunes.Contracts.HunterChanceAtLine + 0.02);
        Assert.InRange(Rate(Heat.Max, quiet: false), Tunes.Contracts.HunterChanceAtMax - 0.03, Tunes.Contracts.HunterChanceAtMax + 0.03);
        Assert.Equal(0.0, Rate(Heat.Max, quiet: true));
    }

    [Fact]
    public void EachHunterTheGangDowns_TakesHeatOff_AndAllDownTakesMore()
    {
        Assert.Equal(0, Heat.HunterRelief(new SortieResult { PrimaryMet = true }, Tunes));
        var one = new SortieResult { PrimaryMet = false, HuntersFlown = 3, EnemyDowns = { Hunter(byGang: true) } };
        Assert.Equal(Tunes.Heat.HeatPerHunterDown, Heat.HunterRelief(one, Tunes));

        // Every hunter flown down, whoever downed the last, clears the trail whatever the contract did.
        var all = new SortieResult { PrimaryMet = false, HuntersFlown = 3, EnemyDowns = { Hunter(byGang: true), Hunter(byGang: true), Hunter(byGang: false) } };
        Assert.Equal((2 * Tunes.Heat.HeatPerHunterDown) + Tunes.Heat.HeatHuntersCleared, Heat.HunterRelief(all, Tunes));

        // None by the gang earns nothing, and a plain enemy is no hunter.
        var nobody = new SortieResult { PrimaryMet = true, HuntersFlown = 1, EnemyDowns = { Hunter(byGang: false), Down(bailed: false) } };
        Assert.Equal(0, Heat.HunterRelief(nobody, Tunes));
    }

    [Fact]
    public void AHunterWhoBailsOut_IsNoWitness()
    {
        var bailed = new SortieResult { PrimaryMet = true, HuntersFlown = 2, EnemyDowns = { Hunter(byGang: true, bailed: true), Down(bailed: true) } };
        Assert.Equal(Tunes.Heat.HeatPerWitness, Heat.GainOf(Patrol, bailed, Tunes, Factions.Shipped));
    }

    [Fact]
    public void TheDebrief_CoolsTheHeat_AndTheHuntersLoseTheTrail()
    {
        var state = Gang();
        var contract = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id)!;
        state.Notoriety.Heat = 80;
        var result = new SortieResult { PrimaryMet = true, HuntersFlown = 2, EnemyDowns = { Hunter(byGang: true), Hunter(byGang: true) } };
        int gain = Heat.GainOf(contract, result, state.Tunes, Factions.Shipped);
        int day = state.Day;

        state.CompleteSortie(result);

        Assert.Equal(80 + gain - (2 * Tunes.Heat.HeatPerHunterDown) - Tunes.Heat.HeatHuntersCleared, state.Notoriety.Heat);
        Assert.InRange(state.Notoriety.HuntersQuietUntil - day, Tunes.Heat.HunterTrailDays.Min, Tunes.Heat.HunterTrailDays.Max);
        Assert.False(state.Notoriety.HuntersOnTrail);
        state.AdvanceDays(state.Notoriety.HuntersQuietDays);
        Assert.Equal(state.Notoriety.HuntersOut, state.Notoriety.HuntersOnTrail);
    }

    [Fact]
    public void ASortieTheHuntersNeverReached_KeepsThemOnTheTrail()
    {
        var state = Gang();
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        state.Notoriety.Heat = 80;
        state.CompleteSortie(new SortieResult { PrimaryMet = true });
        Assert.Equal(0, state.Notoriety.HuntersQuietUntil);
        Assert.True(state.Notoriety.HuntersOnTrail);
    }

    [Fact]
    public void TheTripEvent_NeedsTheHuntersOnTheTrail_AndAnsweringItLosesItThem()
    {
        var tunes = new CareerTunes { Contracts = new() { EventCooldownDays = 0 } };
        int OnTrail(bool quiet) => Enumerable.Range(0, 400).Count(s =>
        {
            var gang = Gang((ulong)s, tunes);
            gang.Notoriety.Heat = Heat.Max;
            gang.Notoriety.HuntersQuietUntil = quiet ? gang.Day + 7 : 0;
            return CareerEvents.Shipped.Roll(gang, EventTrigger.Trip)?.Id == "bounty-hunters";
        });
        Assert.True(OnTrail(quiet: false) > 0);
        Assert.Equal(0, OnTrail(quiet: true));

        // Paying them off loses them the trail as surely as fighting them.
        var state = Gang(Seed, tunes);
        state.Notoriety.Heat = Heat.Max;
        state.Jobs.PendingEvent = new PendingEvent("bounty-hunters", state.Day);
        Assert.NotNull(state.Jobs.AnswerEvent(1));
        Assert.InRange(state.Notoriety.HuntersQuietDays, Tunes.Heat.HunterTrailDays.Min, Tunes.Heat.HunterTrailDays.Max);
    }

    [Fact]
    public void TheStore_RoundTripsTheTrail_AndAnOlderSaveReadsItOn()
    {
        var fresh = Gang();
        string plain = CareerStore.Serialize(fresh);
        Assert.DoesNotContain("\"huntersQuietUntil\"", plain, StringComparison.Ordinal);
        Assert.Equal(0, CareerStore.Deserialize(plain)!.Notoriety.HuntersQuietUntil);

        fresh.Notoriety.HuntersQuietUntil = 19;
        Assert.Equal(19, CareerStore.Deserialize(CareerStore.Serialize(fresh))!.Notoriety.HuntersQuietUntil);
    }

    // The share of 4000 patrols the hunters join at heat.
    private static double Rate(int heat, bool quiet) => Enumerable.Range(1, 4000).Count(s =>
    {
        var contract = Factions.Shipped.Assign(new Contract(1, JobType.Patrol, EmployerKind.Corporation, 3, 1000, 0, 5, (ulong)s), Tunes);
        var spec = new MissionSpec
        {
            Job = JobType.Patrol, Threat = 3, Seed = (ulong)s, Centre = new Vector3(0f, 400f, 0f), PlayerStart = new Vector3(0f, 400f, Tunes.Contracts.StartDistance), PlayerHeadingDeg = 0f,
            WingmanSeats = 1, Enemies = Array.Empty<EnemyFlight>(), Targets = Array.Empty<TargetPlacement>(), Objectives = Array.Empty<MissionObjective>(),
            ReserveTrigger = ReserveTrigger.TimeElapsed, ReserveDelaySeconds = 0, Budget = 0, Spent = 0,
        };
        return MissionGenerator.WithThirdParties(spec, contract, heat, huntersQuiet: quiet).ThirdParties.Any(f => f.Team == InstantActionRuntime.EnemyTeam);
    }) / 4000.0;

    private static CareerState Gang(ulong seed = Seed, CareerTunes? tunes = null)
    {
        var starters = new[] { 0, 1 }.Select(i =>
            new CustomPlaneDef { Name = "Plane " + i, Airframe = 5, Engine = 1, ArmourNose = 2, PaintPattern = CustomPlaneDef.StockPattern });
        return CareerState.New("Hunted Gang", seed, starters, tunes ?? Tunes);
    }

    private static EnemyDown Hunter(bool byGang, bool bailed = false) =>
        new(5, new[] { new GunChoice(2, true), default, default, default }, 1, new Dictionary<string, int>(), OverLand: true, Bailed: bailed, ByGang: byGang, Hunter: true);

    private static EnemyDown Down(bool bailed) =>
        new(5, new[] { new GunChoice(2, true), default, default, default }, 1, new Dictionary<string, int>(), OverLand: true, Bailed: bailed, ByGang: true);
}
