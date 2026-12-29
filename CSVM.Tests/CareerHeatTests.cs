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

    // A patrol against a militia, whose prizes, failure and witnesses the law hears of.
    private static readonly Contract Militia = Patrol with { TargetFaction = "hollywood-knight" };

    [Fact]
    public void EachSource_AddsItsOwnHeat_AndABaseDefenceNone()
    {
        var won = new SortieResult { PrimaryMet = true };
        Assert.Equal(0, Heat.GainOf(Patrol, won, Tunes, Factions.Shipped));
        Assert.Equal(Tunes.Heat.HeatBrokerWork, Heat.GainOf(Patrol with { Employer = EmployerKind.Broker }, won, Tunes, Factions.Shipped));
        Assert.Equal(Tunes.Heat.HeatNationTarget, Heat.GainOf(Patrol with { TargetFaction = "Pacifica" }, won, Tunes, Factions.Shipped));
        Assert.Equal(Tunes.Heat.HeatCivilianJob, Heat.GainOf(Patrol with { Job = JobType.CargoRaid }, won, Tunes, Factions.Shipped));
        var boarded = new SortieResult { PrimaryMet = true, Prizes = { new CapturedPrize(PrizeKind.Zeppelin, "cargozep1", 3) } };
        Assert.Equal(Tunes.Heat.HeatPerPrize, Heat.GainOf(Militia, boarded, Tunes, Factions.Shipped));
        Assert.Equal(Tunes.Heat.HeatSeenFailed, Heat.GainOf(Militia, new SortieResult { PrimaryMet = false }, Tunes, Factions.Shipped));
        var witnesses = new SortieResult { PrimaryMet = true, EnemyDowns = { Down(bailed: true), Down(bailed: true), Down(bailed: false) } };
        Assert.Equal(2 * Tunes.Heat.HeatPerWitness, Heat.GainOf(Militia, witnesses, Tunes, Factions.Shipped));

        var defence = Patrol with { Job = JobType.Defence, Employer = EmployerKind.Broker, TargetFaction = "Pacifica" };
        Assert.Equal(0, Heat.GainOf(defence, new SortieResult { PrimaryMet = false }, Tunes, Factions.Shipped));
    }

    [Fact]
    public void APirateTarget_ReportsNothingToTheLaw_ButABrokerStillDoes()
    {
        var failed = new SortieResult { PrimaryMet = false, Prizes = { new CapturedPrize(PrizeKind.Zeppelin, "cargozep1", 3) }, EnemyDowns = { Down(bailed: true) } };
        Assert.Equal(0, Heat.GainOf(Patrol, failed, Tunes, Factions.Shipped));
        Assert.Equal(Tunes.Heat.HeatBrokerWork, Heat.GainOf(Patrol with { Employer = EmployerKind.Broker }, failed, Tunes, Factions.Shipped));

        // A witness is anyone's but a pirate's, whatever the contract: the rival gang's pilot is none, a militia's escort one.
        var mixed = new SortieResult { PrimaryMet = true, EnemyDowns = { Down(bailed: true) with { Faction = "black-swan" }, Down(bailed: true) with { Faction = "hollywood-knight" } } };
        Assert.Equal(Tunes.Heat.HeatPerWitness, Heat.GainOf(Patrol, mixed, Tunes, Factions.Shipped));
        Assert.Equal(Tunes.Heat.HeatPerWitness, Heat.GainOf(Militia, mixed, Tunes, Factions.Shipped));
    }

    [Fact]
    public void CanDraw_IsWhetherTheContractsOwnSourcesDrawHeat_SoNoQuestionsBuysSomething()
    {
        // A lawful patrol against a pirate gang and a base defence draw none, whatever the sortie. Broker work, a nation
        // target, a civilian job and a militia target can.
        var none = new[] { Patrol, Patrol with { Job = JobType.Defence, Employer = EmployerKind.Broker, TargetFaction = "Pacifica" } };
        var some = new[] { Patrol with { Employer = EmployerKind.Broker }, Patrol with { TargetFaction = "Pacifica" }, Patrol with { Job = JobType.CargoRaid }, Militia };
        Assert.All(none, c => Assert.False(Heat.CanDraw(c, Tunes, Factions.Shipped)));
        Assert.All(some, c => Assert.True(Heat.CanDraw(c, Tunes, Factions.Shipped)));
        var failed = new SortieResult { PrimaryMet = false, Prizes = { new CapturedPrize(PrizeKind.Zeppelin, "cargozep1", 3) } };
        Assert.All(none, c => Assert.Equal(0, Heat.GainOf(c, failed, Tunes, Factions.Shipped)));
        Assert.All(some, c => Assert.True(Heat.GainOf(c, failed, Tunes, Factions.Shipped) > 0));
    }

    [Fact]
    public void NoQuestions_CutsTheContractsHeatByAShareAPoint_NeverBelowNone()
    {
        var dirty = Patrol with { Employer = EmployerKind.Broker, TargetFaction = "Pacifica" };
        var won = new SortieResult { PrimaryMet = true };
        int full = Heat.GainOf(dirty, won, Tunes, Factions.Shipped);

        Assert.Equal(Tunes.Heat.HeatBrokerWork + Tunes.Heat.HeatNationTarget, full);
        Assert.Equal((int)Math.Round(full * 0.5, MidpointRounding.AwayFromZero), Heat.GainOf(dirty with { Terms = new Negotiation(0, 0, 0, 2) }, won, Tunes, Factions.Shipped));
        Assert.Equal(0, Heat.GainOf(dirty with { Terms = new Negotiation(0, 0, 0, 5) }, won, Tunes, Factions.Shipped));
        Assert.Equal(0.0, new Negotiation(0, 0, 0, 5).HeatShare(Tunes));
        Assert.Equal(5, new Negotiation(1, 1, 1, 2).Points);
    }

    [Fact]
    public void Fame_ComesWithAMetContract_AnAceAndEachPrize()
    {
        var prize = new CapturedPrize(PrizeKind.Transport, "cargozep2");
        Assert.Equal(Tunes.Heat.FamePerContract, Heat.FameOf(Patrol, new SortieResult { PrimaryMet = true }, Tunes));
        Assert.Equal(Tunes.Heat.FamePerContract + Tunes.Heat.FamePerAce, Heat.FameOf(Patrol with { Job = JobType.Duel }, new SortieResult { PrimaryMet = true }, Tunes));
        Assert.Equal(0, Heat.FameOf(Patrol with { Job = JobType.Bounty }, new SortieResult { PrimaryMet = false }, Tunes));
        Assert.Equal(Tunes.Heat.FamePerPrize, Heat.FameOf(Patrol, new SortieResult { PrimaryMet = false, Prizes = { prize } }, Tunes));
    }

    [Fact]
    public void TheDebrief_AddsTheSortiesHeatAndFame_AndMarksTheWeekAndTheRegion()
    {
        var state = Gang();
        var contract = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id)!;
        var failed = new SortieResult { PrimaryMet = false };
        int gain = Heat.GainOf(contract, failed, state.Tunes, Factions.Shipped);
        Assert.True(gain > 0);

        state.CompleteSortie(failed);

        Assert.Equal(gain, state.Notoriety.Heat);
        Assert.Equal(0, state.Notoriety.Fame);
        Assert.Equal(CareerPorts.Start.Region, state.Notoriety.HeatRegion);

        var won = Gang();
        var offer = won.Jobs.Accept(won.Voyage.Board.Offers[0].Id)!;
        won.CompleteSortie(new SortieResult { PrimaryMet = true });
        Assert.Equal(Heat.FameOf(offer, new SortieResult { PrimaryMet = true }, won.Tunes), won.Notoriety.Fame);
    }

    [Fact]
    public void NoQuestions_IsAcceptedWithinThePoints_AndAppliedAtTheDebrief()
    {
        var state = Gang();
        int id = state.Voyage.Board.Offers[0].Id;
        Assert.Null(state.Jobs.Accept(id, new Negotiation(0, 0, 0, 3)));
        Assert.Null(state.Jobs.Accept(id, new Negotiation(1, 0, 0, 2)));
        Assert.Null(state.Jobs.Accept(id, new Negotiation(0, 0, 0, -1)));
        var terms = new Negotiation(0, 0, 0, 2);
        Assert.Equal(terms, state.Jobs.Accept(id, terms)!.Terms);

        var plain = Gang();
        plain.Jobs.Accept(plain.Voyage.Board.Offers[0].Id);
        plain.CompleteSortie(new SortieResult { PrimaryMet = false });
        state.CompleteSortie(new SortieResult { PrimaryMet = false });

        Assert.Equal((int)Math.Round(plain.Notoriety.Heat * 0.5, MidpointRounding.AwayFromZero), state.Notoriety.Heat);
    }

    [Fact]
    public void EveryPayday_CoolsTheHeat_AWeekWithAGainToo()
    {
        var state = Gang();
        state.Notoriety.Heat = 30;
        state.AdvanceDays(state.NextPayday - state.Day);
        Assert.Equal(30 - Tunes.Heat.HeatDecayPerWeek, state.Notoriety.Heat);

        state.Notoriety.Heat = 30;
        state.Notoriety.Add(3);
        state.AdvanceDays(state.NextPayday - state.Day);
        Assert.Equal(33 - Tunes.Heat.HeatDecayPerWeek, state.Notoriety.Heat);

        // Cooled to nothing, the gang is hunted nowhere.
        state.Notoriety.Heat = 2;
        state.Notoriety.HeatRegion = CareerRegion.Hawaii;
        state.AdvanceDays(state.NextPayday - state.Day);
        Assert.Equal((0, (CareerRegion?)null), (state.Notoriety.Heat, state.Notoriety.HeatRegion));
    }

    [Fact]
    public void ALawfulPort_ChargesItsFeeFrom25_OnAPaydaySpentMoored()
    {
        Assert.True(Heat.Lawful(CareerPorts.Start, Factions.Shipped));
        Assert.False(Heat.Lawful(CareerPorts.Start, Factions.None));

        var cool = Gang();
        cool.Notoriety.Heat = Heat.FeeLine - 1;
        cool.AdvanceDays(cool.NextPayday - cool.Day);
        Assert.DoesNotContain(cool.Ledger.Entries, e => e.Category == LedgerCategory.LawFee);

        var wanted = Gang();
        wanted.Notoriety.Heat = 30;
        Assert.Equal(30 * Tunes.Heat.LawFeePerHeat, wanted.Notoriety.LawFee);
        wanted.AdvanceDays(wanted.NextPayday - wanted.Day);
        Assert.Equal(-30 * Tunes.Heat.LawFeePerHeat, Assert.Single(wanted.Ledger.Entries, e => e.Category == LedgerCategory.LawFee).Cash);

        // A payday on the road is spent away from any port.
        var away = Gang();
        away.AdvanceDays(away.NextPayday - away.Day - 1);
        away.Notoriety.Heat = 30;
        Assert.Null(away.Travel("manhattan").Refusal);
        Assert.DoesNotContain(away.Ledger.Entries, e => e.Category == LedgerCategory.LawFee);
    }

    [Fact]
    public void From75_LawfulPortsRefuseMooring_AndTheLastGainsRegionIsHunted()
    {
        var state = Gang();
        state.Notoriety.Heat = Heat.ClosedLine - 1;
        state.Notoriety.HeatRegion = CareerRegion.Northwest;
        Assert.Null(state.Voyage.TripQuote("neah-bay").Refusal);
        Assert.Null(state.Notoriety.HuntedRegion);
        Assert.False(state.Notoriety.PortsClosed);

        state.Notoriety.Heat = Heat.ClosedLine;
        Assert.Equal("The law has closed the port", state.Voyage.TripQuote("neah-bay").Refusal);
        Assert.Equal(CareerRegion.Northwest, state.Notoriety.HuntedRegion);
        Assert.True(state.Notoriety.HuntersOut);
        Assert.False(state.Notoriety.HuntOn);
        state.Notoriety.Heat = Heat.HuntLine;
        Assert.True(state.Notoriety.HuntOn);
    }

    [Fact]
    public void SkyHaven_IsLawless_SoAWantedGangCanAlwaysRunThere()
    {
        var haven = CareerPorts.Of("sky-haven")!;
        Assert.False(Heat.Lawful(haven, Factions.Shipped));
        Assert.Single(CareerPorts.All, p => p.Lawless);

        var state = Gang();
        state.Notoriety.Heat = Heat.HuntLine;
        state.Standing.Change(haven.Nation, -100);
        Assert.Equal("The law has closed the port", state.Voyage.TripQuote("neah-bay").Refusal);
        Assert.Null(state.Voyage.TripQuote("sky-haven").Refusal);
    }

    [Fact]
    public void TheHuntedRoll_IsItsOwnStream_AtItsChance()
    {
        var to = CareerPorts.Of("neah-bay")!;
        int hunted = Enumerable.Range(0, 4000).Count(day => Heat.Hunted(Seed, day, to, Tunes));
        Assert.InRange(hunted / 4000.0, Tunes.Heat.HuntedAmbushChance - 0.03, Tunes.Heat.HuntedAmbushChance + 0.03);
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
        state.Notoriety.Fame = 40;
        state.AdvanceDays(state.NextPayday - state.Day);
        Assert.All(state.Voyage.Ports, p => Assert.Equal(2, p.Recruits.SkillLift));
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
        Assert.Equal((0, 0, (CareerRegion?)null), (older.Notoriety.Heat, older.Notoriety.Fame, older.Notoriety.HeatRegion));

        var state = Gang();
        state.Notoriety.Fame = 40;
        state.AdvanceDays(state.NextPayday - state.Day);
        state.Notoriety.Heat = 42;
        state.Notoriety.HeatRegion = CareerRegion.Hawaii;
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id, new Negotiation(1, 0, 0, 1));
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal((42, 40, (CareerRegion?)CareerRegion.Hawaii), (loaded.Notoriety.Heat, loaded.Notoriety.Fame, loaded.Notoriety.HeatRegion));
        Assert.Equal(new Negotiation(1, 0, 0, 1), loaded.Jobs.ActiveContract!.Terms);
        Assert.Equal(state.Voyage.Recruits.Candidates.Select(c => c.Skill), loaded.Voyage.Recruits.Candidates.Select(c => c.Skill));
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
