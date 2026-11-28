using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>Heat and fame: each source's gain, the No questions term, the weekly decay and the law's
/// fee, and the closed ports and the hunted region. Then fame lifting the board and the recruits, and the save.</summary>
public class CareerHeatTests
{
    private const ulong Seed = 0xA3;

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    private static readonly Contract Patrol = new(1, JobType.Patrol, EmployerKind.Corporation, 2, 3000, 0, 5, 77,
        EmployerFaction: "blake-aviation", TargetFaction: "black-hat");

    [Fact]
    public void EachSource_AddsItsOwnHeat_AndABaseDefenceNone()
    {
        var won = new SortieResult { PrimaryMet = true };
        Assert.Equal(0, Heat.GainOf(Patrol, won, Tunes, Factions.Shipped));
        Assert.Equal(Tunes.HeatBrokerWork, Heat.GainOf(Patrol with { Employer = EmployerKind.Broker }, won, Tunes, Factions.Shipped));
        Assert.Equal(Tunes.HeatNationTarget, Heat.GainOf(Patrol with { TargetFaction = "Pacifica" }, won, Tunes, Factions.Shipped));
        Assert.Equal(Tunes.HeatCivilianJob, Heat.GainOf(Patrol with { Job = JobType.CargoRaid }, won, Tunes, Factions.Shipped));
        var boarded = new SortieResult { PrimaryMet = true, Prizes = { new CapturedPrize(PrizeKind.Zeppelin, "cargozep1", 3) } };
        Assert.Equal(Tunes.HeatPerPrize, Heat.GainOf(Patrol, boarded, Tunes, Factions.Shipped));
        Assert.Equal(Tunes.HeatSeenFailed, Heat.GainOf(Patrol, new SortieResult { PrimaryMet = false }, Tunes, Factions.Shipped));
        var witnesses = new SortieResult { PrimaryMet = true, EnemyDowns = { Down(bailed: true), Down(bailed: true), Down(bailed: false) } };
        Assert.Equal(2 * Tunes.HeatPerWitness, Heat.GainOf(Patrol, witnesses, Tunes, Factions.Shipped));

        var defence = Patrol with { Job = JobType.Defence, Employer = EmployerKind.Broker, TargetFaction = "Pacifica" };
        Assert.Equal(0, Heat.GainOf(defence, new SortieResult { PrimaryMet = false }, Tunes, Factions.Shipped));
    }

    [Fact]
    public void NoQuestions_CutsTheContractsHeatByAShareAPoint_NeverBelowNone()
    {
        var dirty = Patrol with { Employer = EmployerKind.Broker, TargetFaction = "Pacifica" };
        var won = new SortieResult { PrimaryMet = true };
        int full = Heat.GainOf(dirty, won, Tunes, Factions.Shipped);

        Assert.Equal(Tunes.HeatBrokerWork + Tunes.HeatNationTarget, full);
        Assert.Equal((int)Math.Round(full * 0.5, MidpointRounding.AwayFromZero), Heat.GainOf(dirty with { Terms = new Negotiation(0, 0, 0, 2) }, won, Tunes, Factions.Shipped));
        Assert.Equal(0, Heat.GainOf(dirty with { Terms = new Negotiation(0, 0, 0, 5) }, won, Tunes, Factions.Shipped));
        Assert.Equal(0.0, new Negotiation(0, 0, 0, 5).HeatShare(Tunes));
        Assert.Equal(5, new Negotiation(1, 1, 1, 2).Points);
    }

    [Fact]
    public void Fame_ComesWithAMetContract_AnAceAndEachPrize()
    {
        var prize = new CapturedPrize(PrizeKind.Transport, "cargozep2");
        Assert.Equal(Tunes.FamePerContract, Heat.FameOf(Patrol, new SortieResult { PrimaryMet = true }, Tunes));
        Assert.Equal(Tunes.FamePerContract + Tunes.FamePerAce, Heat.FameOf(Patrol with { Job = JobType.Duel }, new SortieResult { PrimaryMet = true }, Tunes));
        Assert.Equal(0, Heat.FameOf(Patrol with { Job = JobType.Bounty }, new SortieResult { PrimaryMet = false }, Tunes));
        Assert.Equal(Tunes.FamePerPrize, Heat.FameOf(Patrol, new SortieResult { PrimaryMet = false, Prizes = { prize } }, Tunes));
    }

    [Fact]
    public void TheDebrief_AddsTheSortiesHeatAndFame_AndMarksTheWeekAndTheRegion()
    {
        var state = Gang();
        var contract = state.Accept(state.Board.Offers[0].Id)!;
        var failed = new SortieResult { PrimaryMet = false };
        int gain = Heat.GainOf(contract, failed, state.Tunes, Factions.Shipped);
        Assert.True(gain > 0);

        state.CompleteSortie(failed);

        Assert.Equal(gain, state.Heat);
        Assert.Equal(0, state.Fame);
        Assert.Equal(CareerPorts.Start.Region, state.HeatRegion);
        Assert.True(state.HeatThisWeek);

        var won = Gang();
        var offer = won.Accept(won.Board.Offers[0].Id)!;
        won.CompleteSortie(new SortieResult { PrimaryMet = true });
        Assert.Equal(Heat.FameOf(offer, new SortieResult { PrimaryMet = true }, won.Tunes), won.Fame);
    }

    [Fact]
    public void NoQuestions_IsAcceptedWithinThePoints_AndAppliedAtTheDebrief()
    {
        var state = Gang();
        int id = state.Board.Offers[0].Id;
        Assert.Null(state.Accept(id, new Negotiation(0, 0, 0, 3)));
        Assert.Null(state.Accept(id, new Negotiation(1, 0, 0, 2)));
        Assert.Null(state.Accept(id, new Negotiation(0, 0, 0, -1)));
        var terms = new Negotiation(0, 0, 0, 2);
        Assert.Equal(terms, state.Accept(id, terms)!.Terms);

        var plain = Gang();
        plain.Accept(plain.Board.Offers[0].Id);
        plain.CompleteSortie(new SortieResult { PrimaryMet = false });
        state.CompleteSortie(new SortieResult { PrimaryMet = false });

        Assert.Equal((int)Math.Round(plain.Heat * 0.5, MidpointRounding.AwayFromZero), state.Heat);
    }

    [Fact]
    public void AQuietWeek_CoolsTheHeat_AndAWeekWithAGainDoesNot()
    {
        var state = Gang();
        state.Heat = 30;
        state.AdvanceDays(state.NextPayday - state.Day);
        Assert.Equal(30 - Tunes.HeatDecayPerWeek, state.Heat);

        state.Heat = 30;
        state.HeatThisWeek = true;
        state.AdvanceDays(state.NextPayday - state.Day);
        Assert.Equal(30, state.Heat);
        Assert.False(state.HeatThisWeek);

        // Cooled to nothing, the gang is hunted nowhere.
        state.Heat = 2;
        state.HeatRegion = CareerRegion.Hawaii;
        state.AdvanceDays(state.NextPayday - state.Day);
        Assert.Equal((0, (CareerRegion?)null), (state.Heat, state.HeatRegion));
    }

    [Fact]
    public void ALawfulPort_ChargesItsFeeFrom25_OnAPaydaySpentMoored()
    {
        Assert.True(Heat.Lawful(CareerPorts.Start, Factions.Shipped));
        Assert.False(Heat.Lawful(CareerPorts.Start, Factions.None));

        var cool = Gang();
        cool.Heat = Heat.FeeLine - 1;
        cool.AdvanceDays(cool.NextPayday - cool.Day);
        Assert.DoesNotContain(cool.Ledger.Entries, e => e.Category == LedgerCategory.LawFee);

        var wanted = Gang();
        wanted.Heat = 30;
        Assert.Equal(30 * Tunes.LawFeePerHeat, wanted.LawFee);
        wanted.AdvanceDays(wanted.NextPayday - wanted.Day);
        Assert.Equal(-30 * Tunes.LawFeePerHeat, Assert.Single(wanted.Ledger.Entries, e => e.Category == LedgerCategory.LawFee).Cash);

        // A payday on the road is spent away from any port.
        var away = Gang();
        away.AdvanceDays(away.NextPayday - away.Day - 1);
        away.Heat = 30;
        Assert.Null(away.Travel("manhattan").Refusal);
        Assert.DoesNotContain(away.Ledger.Entries, e => e.Category == LedgerCategory.LawFee);
    }

    [Fact]
    public void From75_LawfulPortsRefuseMooring_AndTheLastGainsRegionIsHunted()
    {
        var state = Gang();
        state.Heat = Heat.ClosedLine - 1;
        state.HeatRegion = CareerRegion.Northwest;
        Assert.Null(state.TripQuote("neah-bay").Refusal);
        Assert.Null(state.HuntedRegion);
        Assert.False(state.PortsClosed);

        state.Heat = Heat.ClosedLine;
        Assert.Equal("The law has closed the port", state.TripQuote("neah-bay").Refusal);
        Assert.Equal(CareerRegion.Northwest, state.HuntedRegion);
        Assert.True(state.HuntersOut);
        Assert.False(state.HuntOn);
        state.Heat = Heat.HuntLine;
        Assert.True(state.HuntOn);
    }

    [Fact]
    public void SkyHaven_IsLawless_SoAWantedGangCanAlwaysRunThere()
    {
        var haven = CareerPorts.Of("sky-haven")!;
        Assert.False(Heat.Lawful(haven, Factions.Shipped));
        Assert.Single(CareerPorts.All, p => p.Lawless);

        var state = Gang();
        state.Heat = Heat.HuntLine;
        state.Standing.Change(haven.Nation, -100);
        Assert.Equal("The law has closed the port", state.TripQuote("neah-bay").Refusal);
        Assert.Null(state.TripQuote("sky-haven").Refusal);
    }

    [Fact]
    public void TheHuntedRoll_IsItsOwnStream_AtItsChance()
    {
        var to = CareerPorts.Of("neah-bay")!;
        int hunted = Enumerable.Range(0, 4000).Count(day => Heat.Hunted(Seed, day, to, Tunes));
        Assert.InRange(hunted / 4000.0, Tunes.HuntedAmbushChance - 0.03, Tunes.HuntedAmbushChance + 0.03);
        Assert.Equal(Heat.Hunted(Seed, 12, to, Tunes), Heat.Hunted(Seed, 12, to, Tunes));
    }

    [Fact]
    public void Fame_LiftsSomeOffersThreat_AndMovesNothingElse()
    {
        Assert.False(Heat.ReachesHigh(Seed, 1, 0, Tunes));
        int lifted = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var plain = new ContractBoard();
            var famous = new ContractBoard();
            plain.Refresh(seed, 1, Tunes);
            famous.Refresh(seed, 1, Tunes, fame: 100);
            foreach (var (a, b) in plain.Offers.Zip(famous.Offers))
            {
                Assert.Equal((a.Id, a.Job, a.Employer, a.Seed, a.ExpiresOn), (b.Id, b.Job, b.Employer, b.Seed, b.ExpiresOn));
                Assert.True(b.Threat >= a.Threat);
                lifted += b.Threat > a.Threat ? 1 : 0;
            }
        }

        Assert.True(lifted > 0);
    }

    [Fact]
    public void Fame_LiftsTheRecruitsBandWhole_WithinTheTopSkill()
    {
        Assert.Equal((0, 1, 2), (Heat.RecruitLift(19, Tunes), Heat.RecruitLift(20, Tunes), Heat.RecruitLift(45, Tunes)));
        var plain = new RecruitPool();
        var lifted = new RecruitPool();
        plain.Restock(Seed, 3, Tunes);
        lifted.Restock(Seed, 3, Tunes, lift: 5);

        Assert.Equal(CrewMember.MaxSkill - Tunes.RecruitSkill.Max, lifted.SkillLift);
        foreach (var (a, b) in plain.Candidates.Zip(lifted.Candidates))
        {
            Assert.Equal((a.Name, a.Role, a.Traits), (b.Name, b.Role, b.Traits));
            Assert.Equal(a.Skill + (a.IsGroundCrew ? lifted.SkillLift : 0), b.Skill);
            Assert.All(Enum.GetValues<PilotSkill>(), s => Assert.Equal(a[s] + (a.IsPilot ? lifted.SkillLift : 0), b[s]));
        }

        // A payday rolls every pool on the gang's fame.
        var state = Gang();
        state.Fame = 40;
        state.AdvanceDays(state.NextPayday - state.Day);
        Assert.All(state.Ports, p => Assert.Equal(2, p.Recruits.SkillLift));
    }

    [Fact]
    public void TheStore_RoundTripsHeatFameAndTheLift_AndAnOlderSaveReadsNone()
    {
        var fresh = Gang();
        string plain = CareerStore.Serialize(fresh);
        foreach (string key in new[] { "\"heat\"", "\"fame\"", "\"heatRegion\"", "\"heatThisWeek\"", "\"lift\"", "\"noQuestions\"" })
        {
            Assert.DoesNotContain(key, plain, StringComparison.Ordinal);
        }

        var older = CareerStore.Deserialize(plain)!;
        Assert.Equal((0, 0, (CareerRegion?)null, false), (older.Heat, older.Fame, older.HeatRegion, older.HeatThisWeek));

        var state = Gang();
        state.Fame = 40;
        state.AdvanceDays(state.NextPayday - state.Day);
        state.Heat = 42;
        state.HeatRegion = CareerRegion.Hawaii;
        state.HeatThisWeek = true;
        state.Accept(state.Board.Offers[0].Id, new Negotiation(1, 0, 0, 1));
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal((42, 40, (CareerRegion?)CareerRegion.Hawaii, true), (loaded.Heat, loaded.Fame, loaded.HeatRegion, loaded.HeatThisWeek));
        Assert.Equal(new Negotiation(1, 0, 0, 1), loaded.ActiveContract!.Terms);
        Assert.Equal(state.Recruits.Candidates.Select(c => c.Skill), loaded.Recruits.Candidates.Select(c => c.Skill));
        Assert.Equal(text, CareerStore.Serialize(loaded));
    }

    private static CareerState Gang()
    {
        var starters = new[] { 0, 1 }.Select(i =>
            new CustomPlaneDef { Name = "Plane " + i, Airframe = 5, Engine = 1, ArmourNose = 2, PaintPattern = CustomPlaneDef.StockPattern });
        return CareerState.New("Wanted Gang", Seed, starters);
    }

    private static EnemyDown Down(bool bailed) =>
        new(5, new[] { new GunChoice(2, true), default, default, default }, 1, new Dictionary<string, int>(), OverLand: true, Bailed: bailed, ByGang: true);
}
