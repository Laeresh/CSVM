using System;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>A crashed flier's injury roll, recovery over the days, the surgeon and the hurt captain's
/// grounding. Most tests make one odds row certain, so each outcome is pinned without a seed
/// that happens to roll it.</summary>
public class CareerInjuryTests
{
    private const ulong Seed = 7711;

    // Armour 4 presses a zone, 80 units in all, so 40 lost is shot to pieces.
    private static readonly int[] Heavy = { 40, 0, 0, 0 };

    private static readonly (double, double, double) Wounds = (1, 0, 0);
    private static readonly (double, double, double) Maims = (0, 1, 0);
    private static readonly (double, double, double) Kills = (0, 0, 1);
    private static readonly (double, double, double) Spares = (0, 0, 0);

    [Theory]
    [InlineData(true, false, InjuryOutcome.Wounded)]
    [InlineData(true, true, InjuryOutcome.BadlyHurt)]
    [InlineData(false, false, InjuryOutcome.Unhurt)]
    [InlineData(false, true, InjuryOutcome.Killed)]
    public void TheOddsRow_FollowsTheBailAndTheDamage(bool bailed, bool heavy, InjuryOutcome expected)
    {
        var tunes = new CareerTunes
        {
            Crew = new()
            {
                BailedInjuryOdds = Wounds,
                BailedHeavyInjuryOdds = Maims,
                RodeDownInjuryOdds = Spares,
                RodeDownHeavyInjuryOdds = Kills,
                BadlyHurtSkillLossChance = 0,
            },
        };
        var state = Career(tunes);
        var pilot = state.Hands.Crew[1];

        var outcome = Fly(state, new PlaneReport { Plane = 1, Pilot = pilot.Id, Crashed = true, Bailed = bailed, ZoneDamage = heavy ? Heavy : new int[4] });

        var injury = Assert.Single(outcome.Injuries);
        Assert.Same(pilot, injury.Member);
        Assert.Equal(expected, injury.Outcome);
    }

    [Fact]
    public void BailingOut_HurtsFarLessOftenThanRidingItDown()
    {
        // Quiet, so no event stops the days that key each roll.
        var state = Career(CareerTunes.Quiet);
        var captain = state.Hands.Captain;
        int Hurt(bool bailed)
        {
            int hurt = 0;
            for (int i = 0; i < 400; i++)
            {
                state.AdvanceDays(1);
                hurt += state.Hands.RollInjury(new PlaneReport { Plane = 0, Pilot = captain.Id, Crashed = true, Bailed = bailed })!.Outcome == InjuryOutcome.Unhurt ? 0 : 1;
            }

            return hurt;
        }

        // The defaults hurt 26 % of light bail-outs and 65 % of light ride-downs.
        Assert.InRange(Hurt(true), 70, 140);
        Assert.InRange(Hurt(false), 220, 300);
    }

    [Fact]
    public void TheCaptain_IsNeverKilledAndAHurtOneGroundsTheGangWithoutMovingTheCalendar()
    {
        var state = Career(new CareerTunes { Crew = new() { RodeDownInjuryOdds = Kills, BadlyHurtDays = (14, 14) } });
        var captain = state.Hands.Captain;

        var outcome = Fly(state, new PlaneReport { Plane = 0, Pilot = captain.Id, Crashed = true });

        var injury = Assert.Single(outcome.Injuries);
        Assert.Equal((InjuryOutcome.BadlyHurt, 14, (PilotSkill?)null), (injury.Outcome, injury.Days, injury.SkillLost));
        Assert.Same(captain, state.Hands.Captain);

        // Only the sortie's two days pass; twelve remain, and no payday came.
        Assert.Equal(2, state.Day);
        Assert.Equal(12, state.Hands.CaptainDaysToFit);
        Assert.DoesNotContain(state.Ledger.Entries, e => e.Category == LedgerCategory.Wages);

        // A contract can be taken but not flown while the captain is hurt.
        Assert.NotNull(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));
        Assert.True(state.AnyPlaneCanFly);
        Assert.False(state.Jobs.CanFlyContract);
        Assert.Null(SortieOrder.Create(state, new[] { SeatPick.Slug(1) }, _ => 1, out string? refusal));
        Assert.Equal("The captain is hurt, fit in 12 days", refusal);
        Assert.Equal(2, state.Day);

        state.AdvanceDays(12);
        Assert.True(captain.IsFit);
        Assert.True(state.Jobs.CanFlyContract);
    }

    [Fact]
    public void AHurtCaptain_FliesABaseDefence_SinceTheRaidHoldsTheDaysTheyHealIn()
    {
        var state = Career(new CareerTunes());
        (state.Hands.Captain.Injury, state.Hands.Captain.InjuryDaysLeft) = (InjuryState.Wounded, 5);
        state.Jobs.PendingDefence = state.Voyage.Moored;

        Assert.NotNull(state.Jobs.TakeDefence());
        Assert.True(state.Jobs.CanFlyContract);
        SortieOrder.Create(state, new[] { SeatPick.Slug(0) }, _ => 1, out string? refusal);
        Assert.Null(refusal);
    }

    [Fact]
    public void AKilledWingman_LeavesTheCrewAndTheWageBill()
    {
        var state = Career(new CareerTunes { Crew = new() { RodeDownInjuryOdds = Kills } });
        var pilot = state.Hands.Crew[1];
        int bill = state.Hands.WageBill;

        var outcome = Fly(state, new PlaneReport { Plane = 1, Pilot = pilot.Id, Crashed = true, Kills = 1 });

        Assert.Equal(InjuryOutcome.Killed, Assert.Single(outcome.Injuries).Outcome);
        Assert.DoesNotContain(pilot, state.Hands.Crew);
        Assert.Equal(bill - pilot.Wage, state.Hands.WageBill);

        // The last sortie was credited before the pilot left.
        Assert.Equal(1, pilot.Kills);
    }

    [Theory]
    [InlineData(1.0, 1)]
    [InlineData(0.0, 0)]
    public void BadlyHurt_MayCostOneSkillPoint(double chance, int lost)
    {
        var state = Career(new CareerTunes { Crew = new() { RodeDownInjuryOdds = Maims, BadlyHurtSkillLossChance = chance } });
        var pilot = state.Hands.Crew[1];
        var before = Enum.GetValues<PilotSkill>().Select(s => pilot[s]).ToArray();

        var injury = Assert.Single(Fly(state, new PlaneReport { Plane = 1, Pilot = pilot.Id, Crashed = true }).Injuries);

        Assert.Equal(InjuryState.BadlyHurt, pilot.Injury);
        Assert.Equal(before.Sum() - lost, Enum.GetValues<PilotSkill>().Sum(s => pilot[s]));
        Assert.Equal(lost == 1, injury.SkillLost is { } skill && pilot[skill] == before[(int)skill] - 1);
    }

    [Fact]
    public void TheBestSurgeon_ShortensTheRecoveryBySkill()
    {
        var tunes = new CareerTunes { Crew = new() { RodeDownInjuryOdds = Wounds, WoundedDays = (10, 10) } };
        int DaysOut(params int[] surgeons)
        {
            var state = Career(tunes);
            foreach (int skill in surgeons)
            {
                state.Hands.Enlist(new CrewMember("Doc", CrewRole.Surgeon) { Skill = skill });
            }

            return Assert.Single(Fly(state, new PlaneReport { Plane = 1, Pilot = state.Hands.Crew[1].Id, Crashed = true }).Injuries).Days;
        }

        Assert.Equal(10, DaysOut());
        Assert.Equal(6, DaysOut(2, 8)); // 10 x (1 - 8 x 0.05)
    }

    [Fact]
    public void Recovery_CountsDownADayAtATime()
    {
        var state = Career(CareerTunes.Default);
        var pilot = state.Hands.Crew[1];
        pilot.Injury = InjuryState.Wounded;
        pilot.InjuryDaysLeft = 3;

        state.AdvanceDays(2);
        Assert.Equal((InjuryState.Wounded, 1), (pilot.Injury, pilot.InjuryDaysLeft));
        state.AdvanceDays(1);
        Assert.Equal((InjuryState.None, 0), (pilot.Injury, pilot.InjuryDaysLeft));
        Assert.True(pilot.IsFit);
    }

    [Fact]
    public void APlaneThatCameHome_RollsNothing()
    {
        var state = Career(new CareerTunes { Crew = new() { RodeDownInjuryOdds = Kills } });
        var outcome = Fly(state, new PlaneReport { Plane = 1, Pilot = state.Hands.Crew[1].Id, ZoneDamage = Heavy }, new PlaneReport { Plane = 0, Crashed = true });

        Assert.Empty(outcome.Injuries);
        Assert.Equal(3, state.Hands.Crew.Count);
    }

    private static SortieOutcome Fly(CareerState state, params PlaneReport[] reports)
    {
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var result = new SortieResult { PrimaryMet = true };
        result.Planes.AddRange(reports);
        return state.CompleteSortie(result);
    }

    private static CareerState Career(CareerTunes tunes) => CareerState.New("Hurt Gang", Seed, Enumerable.Range(0, 2).Select(i => new CustomPlaneDef
    {
        Name = $"Plane {i}",
        Airframe = 5,
        Engine = 1,
        ArmourNose = 4,
        ArmourTail = 4,
        ArmourLeftWing = 4,
        ArmourRightWing = 4,
    }), tunes);
}
