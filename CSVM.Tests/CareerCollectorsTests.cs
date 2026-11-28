using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The moneylender's collectors (A8, decisions 4 and 11): the missed instalment, the warning and its payment.
/// Then the collectors on their own stream, a won and a lost fight, the finished career and the hunt.</summary>
public class CareerCollectorsTests
{
    [Fact]
    public void ServiceDebt_ReportsWhatCashCouldNotCover_AndChargesAsBefore()
    {
        var tunes = CareerTunes.Default;
        var paid = new Ledger(5_000, 10_000);
        Assert.Equal(0, paid.ServiceDebt(7, tunes));
        Assert.Equal((4_000, 9_200), (paid.Cash, paid.Debt));

        var broke = new Ledger(300, 10_000);
        Assert.Equal(700, broke.ServiceDebt(7, tunes));
        Assert.Equal((0, 9_900), (broke.Cash, broke.Debt));
        Assert.Equal(0, new Ledger(0, 0).ServiceDebt(7, tunes));
    }

    [Fact]
    public void TheFirstMiss_Warns_AndASecondWhileItStands_SendsTheCollectors_OnTheirOwnStream()
    {
        var state = Broke();
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.Equal(1_000, state.MissedInstalment);
        Assert.Equal(CareerEvents.DebtWarning, state.PendingEvent?.Id);
        Assert.Null(state.PendingDefence);

        Assert.Equal("Not this week", state.AnswerEvent(1)!.Text);
        state.AdvanceDays(CareerTunes.DaysPerWeek);

        Assert.Same(state.Voyage.Moored, state.PendingDefence);
        Assert.Equal(DefenceKind.Collectors, state.PendingDefenceKind);
        ulong ambushSeed = CareerDice.For(state.Seed, "defence", state.Day).Next(0);
        Assert.NotEqual(ambushSeed, state.DefenceContract!.Seed);

        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal((DefenceKind.Collectors, 1_000), (loaded.PendingDefenceKind, loaded.MissedInstalment));

        // A file without the kind reads an ambush, whose seed is the "defence" stream's as before.
        var json = JsonNode.Parse(CareerStore.Serialize(state))!.AsObject();
        json.Remove("defenceKind");
        var older = CareerStore.Deserialize(json.ToJsonString())!;
        Assert.Equal(DefenceKind.Ambush, older.PendingDefenceKind);
        Assert.Equal(ambushSeed, older.DefenceContract!.Seed);
    }

    [Fact]
    public void TheWarningPaid_ClearsIt_OnlyWhenCashCoversTheShortAndThePenalty()
    {
        var state = Broke();
        state.AdvanceDays(CareerTunes.DaysPerWeek);

        state.AnswerEvent(0);
        Assert.Null(state.PendingEvent);
        Assert.Equal((1_000, 1_500), (state.MissedInstalment, state.ArrearsDue));

        state.PendingEvent = new PendingEvent(CareerEvents.DebtWarning, state.Day);
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 2_000);
        int debt = state.Ledger.Debt;
        state.AnswerEvent(0);

        Assert.Equal((0, 500, debt - 1_000), (state.MissedInstalment, state.Ledger.Cash, state.Ledger.Debt));
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.Null(state.PendingDefence);
        Assert.Equal(CareerEvents.DebtWarning, state.PendingEvent?.Id);
    }

    [Fact]
    public void ACollectorsWin_ClearsTheWarning_AndLeavesTheirWrecks()
    {
        var state = Collected();
        state.TakeDefence();
        var raider = new EnemyDown(4, new[] { new GunChoice(2, false), default, default, default }, 1, new Dictionary<string, int>(), OverLand: true, Bailed: true, ByGang: true);

        state.CompleteSortie(new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0 } }, EnemyDowns = { raider } });

        Assert.Equal((0, false, DefenceKind.Ambush), (state.MissedInstalment, state.Finished, state.PendingDefenceKind));
        Assert.Null(state.PendingDefence);
        Assert.NotEmpty(state.Spoils.Salvage);
    }

    [Fact]
    public void ACollectorsLoss_WithTheHullDown_FinishesTheCareer_AndTheSaveReadsFinished()
    {
        var state = Collected();
        state.TakeDefence();
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 5_000);

        var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = false, HullLost = true, Planes = { new PlaneReport { Plane = 0 } } });

        Assert.True(state.Finished);
        Assert.Equal((0, 5_000), (outcome.Plunder, state.Ledger.Cash));
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.True(loaded.Finished);
        foreach (var s in new[] { state, loaded })
        {
            int day = s.Day;
            s.AdvanceDays(CareerTunes.DaysPerWeek);
            s.SkipToNextEvent();
            Assert.Equal(day, s.Day);
            Assert.Null(s.Accept(s.Voyage.Board.Offers[0].Id));
            Assert.Equal("The career is over", s.Voyage.TripQuote(CareerPorts.All.First(p => p != s.Voyage.Moored).Id).Refusal);
            Assert.Null(s.Hands.Hire(s.Voyage.Recruits.Candidates[0]));
            Assert.Equal("The career is over", s.Workshop.QueueRepairRefusal(0));
            Assert.Equal("The career is over", s.Zeppelin.UpgradeRefusal(ZeppelinModule.Engines));
            var (rocket, _) = s.Voyage.Shelf.RocketStock.First();
            Assert.False(s.Market.BuyRockets(rocket, 1));
            Assert.Null(s.TakeDefence());
            s.PendingEvent = new PendingEvent("camera-plane", s.Day);
            Assert.Null(s.AnswerEvent(0));
        }
    }

    [Fact]
    public void ACollectorsLoss_WithTheHullUp_Cripples_AndTheWarningStands()
    {
        var state = Collected();
        state.TakeDefence();
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 4_000);

        var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = false, Planes = { new PlaneReport { Plane = 0 } } });

        Assert.False(state.Finished);
        Assert.Equal((1_000, true), (outcome.Plunder, state.Zeppelin.GasCellsWrecked));
        Assert.Equal(1_000, state.MissedInstalment);
    }

    [Fact]
    public void AnAmbushOrAHuntLost_WithTheHullDown_OnlyCripples()
    {
        foreach (var kind in new[] { DefenceKind.Ambush, DefenceKind.Hunt })
        {
            var state = Gang(cash: 8_000);
            state.PendingDefence = state.Voyage.Moored;
            state.PendingDefenceKind = kind;
            state.TakeDefence();

            var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = false, HullLost = true, Planes = { new PlaneReport { Plane = 0 } } });

            Assert.False(state.Finished, kind.ToString());
            Assert.True(outcome.Plunder > 0 && outcome.CellsWrecked, kind.ToString());
        }
    }

    [Fact]
    public void APaydayAtHeat100_RaisesTheHunt_AtTheMooring()
    {
        var state = Gang(cash: 50_000);
        state.Notoriety.Heat = Heat.Max;
        state.Notoriety.HeatThisWeek = true;

        state.AdvanceDays(CareerTunes.DaysPerWeek);

        Assert.Same(state.Voyage.Moored, state.PendingDefence);
        Assert.Equal(DefenceKind.Hunt, state.PendingDefenceKind);
        Assert.NotEqual(CareerDice.For(state.Seed, "defence", state.Day).Next(0), state.DefenceContract!.Seed);
    }

    [Fact]
    public void CollectorsRaisedOnATrip_MeetTheZeppelinAtItsMooring()
    {
        var state = Gang(cash: 0, new CareerTunes { StartingCash = 0, EventChances = CareerTunes.Quiet.EventChances, AmbushChance = 0, AmbushChancePerThreatFloor = 0 });
        state.MissedInstalment = 1_000;
        state.AdvanceDays(CareerTunes.DaysPerWeek - 1);
        var to = CareerPorts.All.Where(p => p != state.Voyage.Moored).OrderByDescending(p => CareerTravel.Km(state.Voyage.Moored, p)).First();
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, state.Voyage.TripQuote(to.Id).Fuel);

        Assert.False(state.Travel(to.Id).Ambush);

        Assert.Same(to, state.PendingDefence);
        Assert.Equal(DefenceKind.Collectors, state.PendingDefenceKind);
    }

    // A gang with no cash: its first payday misses the whole instalment.
    private static CareerState Broke() => Gang(cash: 0);

    // A gang the collectors wait for at the mooring, after two missed instalments.
    private static CareerState Collected()
    {
        var state = Broke();
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        state.AnswerEvent(1);
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.Equal(DefenceKind.Collectors, state.PendingDefenceKind);
        return state;
    }

    private static CareerState Gang(int cash, CareerTunes? tunes = null)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        return CareerState.New("Collected Gang", 0xA8, new[] { warhawk }, tunes ?? new CareerTunes { StartingCash = cash, EventChances = CareerTunes.Quiet.EventChances });
    }
}
