using System;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Campaign;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Phase 4 B18: a contract's bonus objectives tracked by a stepped director with no engine.
/// The career pays them and the debrief names them, the hidden ones too. An objective over a wave no
/// enemy flies is met on the first step, so one step wins the sortie.</summary>
public class CareerBonusTests
{
    private static readonly CareerTunes Tunes = CareerTunes.Default;
    private static readonly MissionObjective FirstWave = new(ObjectiveKind.DestroyWave, true);

    [Fact]
    public void FinishUnderATime_IsMetByAWinOnTheClock_AndMissedPastIt()
    {
        var bonus = new BonusObjective(BonusKind.UnderTime, 100, Seconds: 300);
        var quick = Director(bonus);
        quick.Step(1f);
        var slow = Director(bonus);
        slow.Step(301f);

        Assert.Equal(new[] { BonusKind.UnderTime }, quick.Ending!.Result.BonusesMet);
        Assert.True(slow.Ending!.PrimaryMet);
        Assert.Empty(slow.Ending.Result.BonusesMet);
    }

    [Theory]
    [InlineData(BonusWeapon.Guns)]
    [InlineData(BonusWeapon.Rockets)]
    public void AWeaponKill_IsMetOnlyByTheCaptainsKillWithThatWeapon(BonusWeapon asked)
    {
        var bonus = new BonusObjective(BonusKind.WeaponKill, 100, Weapon: asked);
        var other = asked == BonusWeapon.Guns ? BonusWeapon.Rockets : BonusWeapon.Guns;
        var wrong = Director(bonus);
        wrong.GangFlight.CaptainKill(other);
        wrong.GangFlight.CaptainKill(null);
        wrong.Step(1f);
        var right = Director(bonus);
        right.GangFlight.CaptainKill(asked);
        right.Step(1f);

        Assert.Empty(wrong.Ending!.Result.BonusesMet);
        Assert.Equal(new[] { BonusKind.WeaponKill }, right.Ending!.Result.BonusesMet);
    }

    [Fact]
    public void NoTransportLost_HoldsWhileNothingFriendlyFalls_AndCaptureNeedsABoarding()
    {
        // The stepped director flies no hull: nothing is lost and nothing boarded.
        var director = Director(new BonusObjective(BonusKind.NoTransportLost, 100), new BonusObjective(BonusKind.CaptureInsteadOfDestroy, 100));
        director.Step(1f);
        Assert.Equal(new[] { BonusKind.NoTransportLost }, director.Ending!.Result.BonusesMet);

        var transport = new BonusObjective(BonusKind.NoTransportLost, 100);
        var capture = new BonusObjective(BonusKind.CaptureInsteadOfDestroy, 100);
        Assert.False(transport.Met(new BonusFacts(true, 10f, TransportLost: true), Tunes));
        Assert.True(capture.Met(new BonusFacts(true, 10f, Captured: true), Tunes));
        Assert.False(capture.Met(new BonusFacts(true, 10f), Tunes));
    }

    [Theory]
    [InlineData(69, false)]
    [InlineData(70, false)]
    [InlineData(71, true)]
    public void ADuelsHitRate_MustBeAboveSeventyPercent(int hits, bool met)
    {
        var bonus = new BonusObjective(BonusKind.HitRate, 100);
        Assert.Equal(met, bonus.Met(new BonusFacts(true, 60f, GunShots: 100, GunHits: hits), Tunes));
        Assert.False(bonus.Met(new BonusFacts(true, 60f), Tunes));

        // A director with no projectile pool counts no rounds, so it never meets it.
        var director = Director(bonus);
        director.Step(1f);
        Assert.Empty(director.Ending!.Result.BonusesMet);
    }

    [Fact]
    public void ADuelRollsTheHitRateInTheWeaponKillsPlace_AndAnAssaultMayRollTheCapture()
    {
        var duels = Contracts().Select(c => c with { Job = JobType.Duel }).SelectMany(c => ContractModifiers.Roll(c, CareerWeather.None, Tunes).Bonuses).ToList();
        var assaults = Contracts().Select(c => c with { Job = JobType.ZeppelinAssault }).SelectMany(c => ContractModifiers.Roll(c, CareerWeather.None, Tunes).Bonuses).ToList();

        Assert.Equal(new[] { BonusKind.UnderTime, BonusKind.HitRate }, duels.Select(b => b.Kind).Distinct().OrderBy(k => k));
        Assert.Contains(assaults, b => b.Kind == BonusKind.CaptureInsteadOfDestroy);
        Assert.DoesNotContain(assaults, b => b.Kind is BonusKind.HitRate or BonusKind.NoTransportLost);
        Assert.All(Enum.GetValues<BonusKind>(), k => Assert.False(Tunes.Contracts.BonusSuits(k, JobType.Defence)));
    }

    [Fact]
    public void NothingIsMet_WhenThePrimaryIsNot()
    {
        var director = Director(new[] { new BonusObjective(BonusKind.UnderTime, 100, Seconds: 300) }, new MissionObjective(ObjectiveKind.DestroyTargets, true));
        director.Step(1f);
        director.Quit();

        Assert.False(director.Ending!.PrimaryMet);
        Assert.Empty(director.Ending.Result.BonusesMet);
    }

    [Fact]
    public void AHiddenBonus_IsPaidAtItsRolledPay_AndNamedAtTheDebrief()
    {
        var (state, contract, bonuses) = WithBonuses();
        Assert.Equal(0, state.Jobs.Reveals(ContractModifiers.Roll(contract, CareerWeather.None, Tunes).Hidden));
        var first = bonuses[0];
        var director = Director(contract, new[] { FirstWave }, bonuses.ToArray());
        if (first.Kind == BonusKind.WeaponKill)
        {
            director.GangFlight.CaptainKill(first.Weapon);
        }

        director.Step(1f);
        var ending = director.Ending!;
        // The session's contract carries no fee, so the career pays from its own roll.
        var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = true, BonusesMet = { first.Kind } });

        Assert.Contains(first.Kind, ending.Result.BonusesMet);
        Assert.Equal(contract.Fee + first.Pay, outcome.Paid);
        Assert.Equal((int)Math.Round(contract.Fee * Tunes.Contracts.BonusPayShare, MidpointRounding.AwayFromZero), first.Pay);
        Assert.Equal(bonuses.Count, outcome.Bonuses.Count);
        Assert.True(outcome.Bonuses[0] is { Met: true, Revealed: false });
        Assert.All(outcome.Bonuses.Skip(1), b => Assert.False(b.Met));

        var page = new CareerDebriefPage(state, contract, ending, outcome, CampaignLayout.Fallback, _ => "rounds", id => id);
        var text = page.ObjectiveLines;
        Assert.Contains(text, t => t.Contains("Bonus met: " + CareerBriefing.Bonus(first) + ", $", StringComparison.Ordinal)
            && t.Contains("(hidden).", StringComparison.Ordinal));
        Assert.All(bonuses.Skip(1), b => Assert.Contains(text, t => t.Contains("Bonus missed: " + CareerBriefing.Bonus(b), StringComparison.Ordinal)));
    }

    [Fact]
    public void ARevealedBonus_IsMarkedRevealed_AndALostSortiePaysNoBonus()
    {
        var (state, contract, bonuses) = WithBonuses();
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, 3);
        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });
        var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = false, BonusesMet = bonuses.Select(b => b.Kind).ToList() });

        Assert.All(outcome.Bonuses, b => Assert.True(b.Revealed && !b.Met));
        Assert.Equal(0, outcome.Paid);
        Assert.DoesNotContain(state.Ledger.Entries, e => e.Category == LedgerCategory.ContractFee);
    }

    [Fact]
    public void TheRolledWeather_AddsItsShareOfTheBaseFee()
    {
        var (state, contract) = Gang(7);
        var clear = Gang(7).State.CompleteSortie(new SortieResult { PrimaryMet = true });
        var rain = state.CompleteSortie(new SortieResult { PrimaryMet = true, WeatherFlown = true });

        Assert.Equal(contract.Fee, clear.Fee);
        Assert.Equal(contract.Fee + (int)Math.Round(contract.Fee * Tunes.Contracts.WeatherFeeShare, MidpointRounding.AwayFromZero), rain.Fee);
    }

    private static System.Collections.Generic.IEnumerable<Contract> Contracts() =>
        Enumerable.Range(1, 400).Select(s => new Contract(s, JobType.Patrol, EmployerKind.Broker, 2, 3000, 1, 5, (ulong)s, "C3"));

    // A gang whose accepted contract rolled a bonus the stepped director can meet first, the radio
    // room at level 1.
    private static (CareerState State, Contract Contract, System.Collections.Generic.IReadOnlyList<BonusObjective> Bonuses) WithBonuses()
    {
        for (ulong seed = 1; ; seed++)
        {
            var (state, contract) = Gang(seed);
            var bonuses = ContractModifiers.Roll(contract, CareerWeather.None, Tunes).Bonuses;
            if (bonuses.Count > 0 && bonuses[0].Kind is BonusKind.UnderTime or BonusKind.WeaponKill)
            {
                return (state, contract, bonuses);
            }
        }
    }

    // A two-plane gang on its first offer, the contract the sortie flies.
    private static (CareerState State, Contract Contract) Gang(ulong seed)
    {
        var starters = new[] { 0, 1 }.Select(i => new CustomPlaneDef { Name = "Plane " + i, Airframe = 5, Engine = 1 });
        var state = CareerState.New("Bonus Gang", seed, starters, Tunes);
        var contract = state.Voyage.Board.Offers[0];
        state.Jobs.Accept(contract.Id);
        return (state, contract);
    }

    private static CareerDirector Director(params BonusObjective[] bonuses) => Director(bonuses, FirstWave);

    private static CareerDirector Director(BonusObjective[] bonuses, params MissionObjective[] objectives) =>
        Director(Gang(7).Contract, objectives, bonuses);

    private static CareerDirector Director(Contract contract, MissionObjective[] objectives, BonusObjective[] bonuses) =>
        new(SessionSpec.Parse(new[] { "--career-seed=7" }).World, new ProbeSpec(), contract, new MissionSpec
        {
            Job = JobType.Patrol,
            Threat = 3,
            Seed = 1,
            Centre = Vector3.Zero,
            PlayerStart = Vector3.Zero,
            PlayerHeadingDeg = 0f,
            WingmanSeats = 0,
            Enemies = Array.Empty<EnemyFlight>(),
            Targets = Array.Empty<TargetPlacement>(),
            Objectives = objectives,
            ReserveTrigger = ReserveTrigger.TimeElapsed,
            ReserveDelaySeconds = 120,
            Budget = 0,
            Spent = 0,
            Bonuses = bonuses,
        }, SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>()));
}
