using System;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The Articles' wages and shares, and each member's morale and what moves it. Then the
/// low-morale skill step, leavers, the mutiny fact, the traitor roll, the appended traits and the save.</summary>
public class CareerArticlesTests
{
    private const ulong Seed = 51234;

    [Theory]
    [InlineData(ArticlesMode.Wages)]
    [InlineData(ArticlesMode.Shares)]
    [InlineData(ArticlesMode.Mixed)]
    public void EachMode_PaysItsWeeklyBillAndItsDebriefShare(ArticlesMode mode)
    {
        var state = NewCareer(3, PaidBoard.Tunes);
        var tunes = state.Tunes;
        state.Hands.SetArticles(mode);
        Assert.Equal(mode, state.Hands.ArticlesMode);
        Assert.Null(state.Hands.ArticlesSigned);
        double wage = mode switch { ArticlesMode.Wages => 1, ArticlesMode.Shares => 0, _ => tunes.Crew.MixedWageShare };
        double share = mode switch { ArticlesMode.Wages => 0, ArticlesMode.Shares => tunes.Crew.SharesShare, _ => tunes.Crew.MixedShare };
        Assert.Equal(state.Hands.Crew.Sum(c => (int)Math.Round(c.Wage * wage, MidpointRounding.AwayFromZero)), state.Hands.WageBill);

        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        state.CompleteSortie(new SortieResult { PrimaryMet = true });

        // Each of the three members past the captain takes the mode's share, in one Shares line.
        int pay = state.Ledger.Entries.Single(e => e.Category == LedgerCategory.ContractFee).Cash;
        var shares = state.Ledger.Entries.Where(e => e.Category == LedgerCategory.Shares).ToList();
        if (share == 0)
        {
            Assert.Empty(shares);
        }
        else
        {
            Assert.Equal(-(int)Math.Round(pay * Enumerable.Repeat(share, 3).Sum(), MidpointRounding.AwayFromZero), Assert.Single(shares).Cash);
        }

        int bill = state.Hands.WageBill;
        state.AdvanceDays(CareerTunes.DaysPerWeek - state.Day);
        Assert.Equal(bill == 0 ? 0 : 1, state.Ledger.Entries.Count(e => e.Category == LedgerCategory.Wages && e.Cash == -bill));
        Assert.Equal(bill == 0 ? 0 : 1, state.Ledger.Entries.Count(e => e.Category == LedgerCategory.Wages));
    }

    [Fact]
    public void ASharesGreedyHand_TakesTheBiggerShare()
    {
        var state = NewCareer(2);
        state.Hands.SetArticles(ArticlesMode.Shares);
        var pilot = state.Hands.Crew[1];
        pilot.Traits = PilotTraits.Greedy;

        Assert.Equal(state.Tunes.Crew.SharesShare * state.Tunes.Crew.GreedyShareFactor, Articles.ShareOf(pilot, state.Hands.ArticlesMode, state.Tunes), 9);
        Assert.Equal(state.Tunes.Crew.SharesShare, Articles.ShareOf(state.Hands.Crew[2], state.Hands.ArticlesMode, state.Tunes), 9);
        Assert.Equal(0, Articles.ShareOf(state.Hands.Captain, state.Hands.ArticlesMode, state.Tunes));
    }

    [Fact]
    public void SignedArticles_TakeEffectAtTheNextPayday()
    {
        var state = NewCareer(2);
        state.AdvanceDays(1);
        int bill = state.Hands.WageBill;

        state.Hands.SetArticles(ArticlesMode.Shares);
        Assert.Equal(ArticlesMode.Wages, state.Hands.ArticlesMode);
        Assert.Equal(ArticlesMode.Shares, state.Hands.ArticlesSigned);
        Assert.Equal(bill, state.Hands.WageBill);

        // The week signed on wages is paid on wages, then the shares hold.
        state.AdvanceDays(CareerTunes.DaysPerWeek - 1);
        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Wages && e.Cash == -bill);
        Assert.Equal(ArticlesMode.Shares, state.Hands.ArticlesMode);
        Assert.Null(state.Hands.ArticlesSigned);
        Assert.Equal(0, state.Hands.WageBill);

        // Signing the Articles in force withdraws a change.
        state.Hands.SetArticles(ArticlesMode.Mixed);
        state.Hands.SetArticles(ArticlesMode.Shares);
        Assert.Null(state.Hands.ArticlesSigned);
    }

    [Fact]
    public void Payday_RaisesMoraleForPayMetTheWeekInPortAndTheWellKeptZeppelin()
    {
        var state = NewCareer(2);
        var tunes = state.Tunes;
        state.Zeppelin.SetLevel(ZeppelinModule.CrewQuarters, 3);

        state.AdvanceDays(CareerTunes.DaysPerWeek);

        int week = tunes.Crew.MoralePayMet + tunes.Crew.MoraleWeekInPort + tunes.Crew.MoraleWellKept + (2 * tunes.MoralePerQuartersLevel);
        Assert.All(Hands(state), m => Assert.Equal((tunes.Crew.StartingMorale + week, MoraleCause.Payday), (m.Morale, m.MoraleCause)));
        Assert.Equal(tunes.Crew.StartingMorale, state.Hands.Captain.Morale);
    }

    [Fact]
    public void UnpaidWages_CostMoraleAndWreckedCellsKeepNothing()
    {
        var state = NewCareer(2);
        state.Ledger.TrySpend(0, LedgerCategory.Upkeep, state.Ledger.Cash);
        state.Zeppelin.WreckGasCells();

        state.AdvanceDays(CareerTunes.DaysPerWeek);

        int week = -state.Tunes.Crew.MoraleUnpaid + state.Tunes.Crew.MoraleWeekInPort;
        Assert.All(Hands(state), m => Assert.Equal((state.Tunes.Crew.StartingMorale + week, MoraleCause.Unpaid), (m.Morale, m.MoraleCause)));
    }

    [Theory]
    [InlineData(0.6, -1)]
    [InlineData(1.0, 0)]
    [InlineData(1.5, 1)]
    public void Shares_WellUnderTheWage_CostMoraleAtThePayday_AndWellOverItRaiseIt(double part, int way)
    {
        var state = NewCareer(2);
        var tunes = state.Tunes;
        state.Hands.SetArticles(ArticlesMode.Shares);
        state.AdvanceDays(CareerTunes.DaysPerWeek);
        Assert.Equal(ArticlesMode.Shares, state.Hands.ArticlesMode);
        var before = Hands(state).Select(m => m.Morale).ToList();

        int asked = state.Hands.Crew.Sum(c => c.Wage);
        state.Ledger.Earn(state.Day, LedgerCategory.ContractFee, 10 * asked);
        state.Ledger.Charge(state.Day, LedgerCategory.Shares, (int)(2 * asked * part));
        state.AdvanceDays(CareerTunes.DaysPerWeek);

        Assert.Equal(part, state.Hands.SharesAgainstWages, 2);
        int move = way < 0 ? -tunes.Crew.MoraleThinShares : way > 0 ? tunes.Crew.MoraleRichShares : 0;
        Assert.Equal(before.Select(m => m + move + tunes.Crew.MoraleWeekInPort + tunes.Crew.MoraleWellKept), Hands(state).Select(m => m.Morale));
        Assert.All(Hands(state), m => Assert.Equal(way < 0 ? MoraleCause.ThinShares : way > 0 ? MoraleCause.RichShares : MoraleCause.Payday, m.MoraleCause));
    }

    [Fact]
    public void AWinHeartensTheCrewAndADeathCostsTheSurvivors()
    {
        var state = NewCareer(3);
        var tunes = state.Tunes;
        var (dead, alive) = (state.Hands.Crew[1], state.Hands.Crew[2]);
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var result = new SortieResult { PrimaryMet = true };
        result.Planes.Add(new PlaneReport { Plane = 1, Pilot = dead.Id, Crashed = true, Injury = InjuryOutcome.Killed });

        state.CompleteSortie(result);

        Assert.DoesNotContain(dead, state.Hands.Crew);
        Assert.All(Hands(state), m => Assert.Equal(tunes.Crew.StartingMorale - tunes.Crew.MoraleDeath + tunes.Crew.MoraleWin, m.Morale));
        Assert.All(Hands(state), m => Assert.Equal(MoraleCause.Killed, m.MoraleCause));
        Assert.Contains(alive, state.Hands.Crew);
    }

    [Fact]
    public void AFailedPrimary_CostsEveryHandButTheCaptain()
    {
        var state = NewCareer(3);
        var tunes = state.Tunes;
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);

        state.CompleteSortie(new SortieResult { PrimaryMet = false });

        Assert.All(Hands(state), m => Assert.Equal((tunes.Crew.StartingMorale - tunes.Crew.MoraleFailed, MoraleCause.Failed), (m.Morale, m.MoraleCause)));
        Assert.Equal((tunes.Crew.StartingMorale, MoraleCause.None), (state.Hands.Captain.Morale, state.Hands.Captain.MoraleCause));
    }

    [Fact]
    public void AWingmanShotDownAlive_CostsTheCrewEachTime_ButTheCaptainDownCostsNothing()
    {
        var state = NewCareer(3);
        var tunes = state.Tunes;
        var (hurt, unhurt) = (state.Hands.Crew[1], state.Hands.Crew[2]);
        Assert.True(hurt.IsPilot && unhurt.IsPilot);
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var result = new SortieResult { PrimaryMet = true };
        result.Planes.Add(new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, Crashed = true, Injury = InjuryOutcome.Wounded });
        result.Planes.Add(new PlaneReport { Plane = 1, Pilot = hurt.Id, Crashed = true, Injury = InjuryOutcome.Wounded });
        result.Planes.Add(new PlaneReport { Plane = 2, Pilot = unhurt.Id, Crashed = true, Injury = InjuryOutcome.Unhurt });

        state.CompleteSortie(result);

        int expected = tunes.Crew.StartingMorale + tunes.Crew.MoraleWin - (2 * tunes.Crew.MoraleWingmanDown);
        Assert.All(Hands(state), m => Assert.Equal((expected, MoraleCause.WingmanDown), (m.Morale, m.MoraleCause)));
        Assert.True(tunes.Crew.MoraleDeath > tunes.Crew.MoraleWingmanDown);
    }

    [Fact]
    public void AnAbandonedContract_CostsTheCrew()
    {
        var state = NewCareer(3);
        var tunes = state.Tunes;
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);

        state.Jobs.AbandonContract();

        Assert.All(Hands(state), m => Assert.Equal((tunes.Crew.StartingMorale - tunes.Crew.MoraleAbandoned, MoraleCause.Abandoned), (m.Morale, m.MoraleCause)));
        Assert.Equal(tunes.Crew.StartingMorale, state.Hands.Captain.Morale);
    }

    [Fact]
    public void AMoveOfNothing_KeepsTheLastCause()
    {
        var member = new CrewMember("Ida Quill", CrewRole.Mechanic);
        member.MoveMorale(-3, MoraleCause.LongTrip);
        member.MoveMorale(0, MoraleCause.Won);
        Assert.Equal((CareerTunes.Default.Crew.StartingMorale - 3, MoraleCause.LongTrip), (member.Morale, member.MoraleCause));
    }

    [Fact]
    public void ACargoRaid_BreaksALoyalHandsCode()
    {
        var state = NewCareer(3);
        var (loyal, plain) = (state.Hands.Crew[1], state.Hands.Crew[2]);
        loyal.Traits = PilotTraits.Loyal;
        for (int day = 0; day < 365 && state.Voyage.Board.Offers.All(o => o.Job != JobType.CargoRaid); day++)
        {
            state.AdvanceDays(1);
        }

        var raid = state.Voyage.Board.Offers.First(o => o.Job == JobType.CargoRaid);
        (loyal.Morale, plain.Morale) = (50, 50);
        state.Jobs.Accept(raid.Id);
        state.CompleteSortie(new SortieResult { PrimaryMet = false });

        // Any payday in the sortie's days moved both alike.
        Assert.Equal(plain.Morale - state.Tunes.Crew.MoraleCodeBroken, loyal.Morale);
        Assert.Equal(MoraleCause.CodeBroken, loyal.MoraleCause);
        Assert.False(Articles.BreaksCode(plain, JobType.CargoRaid, state.Tunes));
        Assert.False(Articles.BreaksCode(loyal, JobType.Patrol, state.Tunes));
    }

    [Fact]
    public void ALongTripCostsMorale_AndALeaverGoesAtTheNextPort()
    {
        var state = NewCareer(3);
        var tunes = state.Tunes;
        var (stays, leaves) = (state.Hands.Crew[1], state.Hands.Crew[2]);
        leaves.Morale = 0;
        var far = CareerPorts.All.Where(p => p != state.Voyage.Moored).MaxBy(p => state.Voyage.TripQuote(p.Id).Days)!;
        int days = state.Voyage.TripQuote(far.Id).Days;
        Assert.True(days > tunes.Crew.LongTripDays);

        Assert.Null(state.Travel(far.Id).Refusal);

        // A payday on the trip pays and keeps, but the week was not spent in port.
        int paydays = days / CareerTunes.DaysPerWeek;
        Assert.Equal(tunes.Crew.StartingMorale + (paydays * (tunes.Crew.MoralePayMet + tunes.Crew.MoraleWellKept)) - tunes.Crew.MoraleLongTrip, stays.Morale);
        Assert.Equal(MoraleCause.LongTrip, stays.MoraleCause);
        Assert.Contains(stays, state.Hands.Crew);
        Assert.DoesNotContain(leaves, state.Hands.Crew);
        Assert.Contains(state.Ledger.Entries, e => e.Note == $"{leaves.Name} left the crew at {far.Name}");
        Assert.Equal(days % CareerTunes.DaysPerWeek, state.Hands.DaysAway);
    }

    [Fact]
    public void ALowMoraleWingman_FliesEverySkillAStepLower()
    {
        var state = NewCareer(2);
        var tunes = state.Tunes;
        var pilot = state.Hands.Crew[1];
        var skills = Enum.GetValues<PilotSkill>().Select(s => pilot[s]).ToArray();

        // A fresh crew starts above the line, so a pinned suite's wingmen fly their own skills.
        Assert.True(tunes.Crew.StartingMorale >= tunes.Crew.LowMoraleLine);
        Assert.Equal(skills, SortieOrder.PilotOf(pilot, tunes).Skills);
        Assert.Equal(pilot.Name, SortieOrder.PilotOf(pilot, tunes).Name);

        pilot.Morale = tunes.Crew.LowMoraleLine - 1;
        Assert.Equal(skills.Select(s => s - tunes.Crew.LowMoraleSkillStep), SortieOrder.PilotOf(pilot, tunes).Skills);
        pilot[PilotSkill.SixthSense] = 0;
        Assert.Equal(0, SortieOrder.PilotOf(pilot, tunes).Skills[(int)PilotSkill.SixthSense]);
        pilot.Morale = tunes.Crew.LowMoraleLine;
        Assert.Equal(skills[0], SortieOrder.PilotOf(pilot, tunes).Skills[0]);
    }

    [Fact]
    public void AngryCrewBrewAMutiny_ButALoyalHandNeverJoinsOrTurns()
    {
        var state = NewCareer(3);
        var tunes = state.Tunes;
        var (first, second) = (state.Hands.Crew[1], state.Hands.Crew[2]);
        Assert.False(state.Hands.MutinyBrewing);

        first.Morale = 0;
        Assert.Equal(new[] { first }, state.Hands.AngryCrew);
        Assert.False(state.Hands.MutinyBrewing);
        second.Morale = 0;
        Assert.True(state.Hands.MutinyBrewing);

        second.Traits = PilotTraits.Loyal;
        Assert.DoesNotContain(second, state.Hands.AngryCrew);
        Assert.False(state.Hands.MutinyBrewing);
        Assert.Equal(0, Articles.TraitorChance(second, tunes));
        state.Hands.Captain.Morale = 0;
        Assert.DoesNotContain(state.Hands.Captain, state.Hands.AngryCrew);
    }

    [Fact]
    public void TheTraitorChance_RisesAsMoraleFalls()
    {
        var tunes = CareerTunes.Default;
        var member = new CrewMember("Jack Malone", CrewRole.Pilot) { Morale = CrewMember.MaxMorale };
        Assert.Equal(tunes.Crew.TraitorChanceAtFullMorale, Articles.TraitorChance(member, tunes), 9);
        member.Morale = 0;
        Assert.Equal(tunes.Crew.TraitorChanceAtNoMorale, Articles.TraitorChance(member, tunes), 9);
        member.Morale = 50;
        Assert.Equal((tunes.Crew.TraitorChanceAtFullMorale + tunes.Crew.TraitorChanceAtNoMorale) / 2, Articles.TraitorChance(member, tunes), 9);
        Assert.Equal(0, Articles.TraitorChance(new CrewMember("Cap", CrewRole.Captain) { Morale = 0 }, tunes));
    }

    [Theory]
    [InlineData(1.0, true)]
    [InlineData(0.0, false)]
    public void ThePaydayRollsEachMembersTraitorChance_SparingTheLoyalAndTheCaptain(double chance, bool turns)
    {
        var state = NewCareer(3, new CareerTunes { Crew = new() { TraitorChanceAtFullMorale = chance, TraitorChanceAtNoMorale = chance } });
        var (loyal, plain, mechanic) = (state.Hands.Crew[1], state.Hands.Crew[2], state.Hands.Crew[3]);
        loyal.Traits = PilotTraits.Loyal;

        state.AdvanceDays(CareerTunes.DaysPerWeek);

        Assert.Equal(turns, plain.Traitor);
        Assert.Equal(turns, mechanic.Traitor);
        Assert.False(loyal.Traitor);
        Assert.False(state.Hands.Captain.Traitor);
    }

    [Fact]
    public void AppendedTraits_KeepEveryEarlierRecruitsDraws()
    {
        var tunes = CareerTunes.Default;
        var first = new[] { PilotTraits.Gunslinger, PilotTraits.Careful, PilotTraits.Hothead };
        var firstMask = PilotTraits.Gunslinger | PilotTraits.Careful | PilotTraits.Hothead;
        var appended = PilotTraits.None;
        for (int week = 0; week < 80; week++)
        {
            var pool = new RecruitPool();
            pool.Restock(Seed, week, tunes);
            for (int slot = 0; slot < pool.Candidates.Count; slot++)
            {
                var c = pool.Candidates[slot];
                if (!c.IsPilot)
                {
                    continue;
                }

                // The rule before the appended traits, drawn the same way.
                var pick = CareerDice.For(Seed, "recruit-pick", week, slot);
                var old = PilotTraits.None;
                for (int t = 0; t < first.Length; t++)
                {
                    if (pick.Unit(2 + t) < tunes.Crew.RecruitTraitChance && first.Count(f => old.HasFlag(f)) < tunes.Crew.RecruitMaxTraits)
                    {
                        old |= first[t];
                    }
                }

                Assert.Equal(old, c.Traits & firstMask);
                int asking = tunes.Crew.WageFor(c.Role, Enum.GetValues<PilotSkill>().Average(s => c[s]));
                Assert.Equal(c.Traits.HasFlag(PilotTraits.Greedy) ? (int)Math.Round(asking * tunes.Crew.GreedyWageFactor, MidpointRounding.AwayFromZero) : asking, c.Wage);
                appended |= c.Traits & ~firstMask;
            }
        }

        Assert.Equal(PilotTraits.Greedy | PilotTraits.Loyal | PilotTraits.RivalAce, appended);
    }

    [Fact]
    public void TheStore_KeepsTheArticlesMoraleAndTraitors()
    {
        var state = NewCareer(3);
        state.Hands.SetArticles(ArticlesMode.Mixed);
        state.AdvanceDays(1);
        state.Hands.SetArticles(ArticlesMode.Shares);
        state.Hands.DaysAway = 2;
        var pilot = state.Hands.Crew[1];
        (pilot.Morale, pilot.Traitor, pilot.Rival, pilot.Traits) = (17, true, "medusa", PilotTraits.Greedy | PilotTraits.Loyal | PilotTraits.RivalAce);
        pilot.MoraleCause = MoraleCause.WingmanDown;

        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal((ArticlesMode.Mixed, ArticlesMode.Shares, 2), (loaded.Hands.ArticlesMode, loaded.Hands.ArticlesSigned, loaded.Hands.DaysAway));
        var back = loaded.Hands.Crew[1];
        Assert.Equal((17, true, "medusa", pilot.Traits, MoraleCause.WingmanDown), (back.Morale, back.Traitor, back.Rival, back.Traits, back.MoraleCause));
        Assert.Equal(state.Hands.Crew.Select(c => c.Morale), loaded.Hands.Crew.Select(c => c.Morale));
        Assert.Equal(text, CareerStore.Serialize(loaded));
    }

    [Fact]
    public void AVersion3SaveWithoutThem_LoadsOnWagesAtTheStartingMorale()
    {
        var state = NewCareer(2);
        state.Hands.Crew[1].MoveMorale(-55, MoraleCause.Unpaid);
        var json = JsonNode.Parse(CareerStore.Serialize(state))!;
        Assert.Equal(3, json["version"]!.GetValue<int>());
        foreach (var member in json["crew"]!["members"]!.AsArray())
        {
            member!.AsObject().Remove("morale");
            member.AsObject().Remove("moraleCause");
        }

        var loaded = CareerStore.Deserialize(json.ToJsonString())!;

        Assert.Equal(ArticlesMode.Wages, loaded.Hands.ArticlesMode);
        Assert.Null(loaded.Hands.ArticlesSigned);
        Assert.Equal(0, loaded.Hands.DaysAway);
        Assert.All(loaded.Hands.Crew, c => Assert.Equal(CareerTunes.Default.Crew.StartingMorale, c.Morale));
        Assert.All(loaded.Hands.Crew, c => Assert.Equal(MoraleCause.None, c.MoraleCause));
        Assert.All(loaded.Hands.Crew, c => Assert.False(c.Traitor));
        Assert.Equal(state.Hands.WageBill, loaded.Hands.WageBill);
    }

    private static CrewMember[] Hands(CareerState state) => state.Hands.Crew.Where(c => c.Role != CrewRole.Captain).ToArray();

    private static CareerState NewCareer(int planes, CareerTunes? tunes = null) => CareerState.New("Articles Gang", Seed, Enumerable.Range(0, planes)
        .Select(i => new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern }).ToArray(), tunes);
}
