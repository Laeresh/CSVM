using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using CSVM.Spec;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Phase 5 B13: a contract may hide its employer's double-cross (living-sky decision 9), rolled at the board on the
/// <c>"cross"</c> stream. It comes more often on broker work and with a disliked or hated employer. The radio reveals it
/// as it reveals the ambush; in flight the employer's planes wait inert until the primary, and the debrief drops its standing.</summary>
public class CareerDoubleCrossTests
{
    // Every pinned --career-seed= suite seed (CareerSuites); career-double-cross forces its cross onto seed 10.
    private static readonly ulong[] SuiteSeeds = { 14136, 10, 70, 3, 129, 2963, 1086, 32, 47, 9, 51, 46 };

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    [Fact]
    public void EveryPinnedSuiteSeed_DrawsNoDoubleCross_AndTheAmbushSeedKeepsItsAmbush()
    {
        foreach (ulong seed in SuiteSeeds)
        {
            var contract = ContractBoard.FirstOffer(seed);
            Assert.False(contract.DoubleCross, $"seed {seed} rolls no double-cross");
            Assert.False(Roll(contract).DoubleCross);
        }

        Assert.True(Roll(ContractBoard.FirstOffer(46)).Ambush);
    }

    [Fact]
    public void TheChance_RisesOnBrokerWork_AndWithAWorseTier_AtTheTunes()
    {
        double Rate(EmployerKind kind, int tier) =>
            Enumerable.Range(1, 6000).Count(s => ContractModifiers.Crosses(Patrol((ulong)s) with { Employer = kind }, tier, Tunes)) / 6000.0;

        Assert.InRange(Rate(EmployerKind.Corporation, Standing.Neutral), Tunes.Contracts.DoubleCrossChance - 0.015, Tunes.Contracts.DoubleCrossChance + 0.015);
        Assert.InRange(Rate(EmployerKind.Broker, Standing.Neutral), Tunes.Contracts.DoubleCrossChance + Tunes.Contracts.DoubleCrossBrokerChance - 0.02, Tunes.Contracts.DoubleCrossChance + Tunes.Contracts.DoubleCrossBrokerChance + 0.02);
        double hated = Tunes.Contracts.DoubleCrossChance + Tunes.Contracts.DoubleCrossBrokerChance + Tunes.Contracts.DoubleCrossTierChances[0];
        Assert.InRange(Rate(EmployerKind.Broker, 0), hated - 0.025, hated + 0.025);
        Assert.Equal(Rate(EmployerKind.Corporation, Standing.Neutral), Rate(EmployerKind.Corporation, Standing.Trusted));
    }

    [Fact]
    public void TheDefencesTheEscortAndTheDuel_NeverCross_NorAContractWithNoEmployer()
    {
        foreach (var job in new[] { JobType.Duel, JobType.Defence, JobType.ClientDefence, JobType.Escort, JobType.GroundDefence })
        {
            Assert.All(Enumerable.Range(1, 2000), s => Assert.False(ContractModifiers.Crosses(Patrol((ulong)s) with { Job = job, Employer = EmployerKind.Broker }, 0, Tunes)));
            Assert.False(Roll(Patrol(1) with { Job = job, DoubleCross = true }).DoubleCross);
        }

        Assert.All(Enumerable.Range(1, 2000), s => Assert.False(ContractModifiers.Crosses(Patrol((ulong)s) with { EmployerFaction = null, Employer = EmployerKind.Broker }, 0, Tunes)));
    }

    [Fact]
    public void ADisliked_EmployersBoard_CrossesMore_AndOnlyTheCrossDiffers()
    {
        var hated = new Standing();
        foreach (var f in Factions.Shipped.All)
        {
            hated.Change(f.Id, Standing.Min);
        }

        int plain = 0;
        int disliked = 0;
        for (ulong seed = 1; seed <= 200; seed++)
        {
            var a = new ContractBoard();
            var b = new ContractBoard();
            a.Refresh(seed, 1, Tunes.Paid());
            b.Refresh(seed, 1, Tunes.Paid(), hated);
            plain += a.Offers.Count(o => o.DoubleCross);
            disliked += b.Offers.Count(o => o.DoubleCross);
            Assert.All(a.Offers.Zip(b.Offers), p => Assert.True(!p.First.DoubleCross || p.Second.DoubleCross));
        }

        Assert.True(disliked > plain, $"{disliked} crosses on a hated board, {plain} on a neutral one");
    }

    [Fact]
    public void ANewGangsEmployer_KeepsFaith_ForTheCaptainsFirstSorties_ThroughASave()
    {
        foreach (int flown in new[] { 0, 2, 3 })
        {
            var (state, offer) = Crossed();
            state.Hands.Captain.Sorties = flown;
            state = CareerStore.Deserialize(CareerStore.Serialize(state))!;
            Assert.Equal(flown >= 3, state.Jobs.AsFlown(offer).DoubleCross);
            Assert.Equal(flown >= 3, state.Jobs.Accept(offer.Id)!.DoubleCross);
        }
    }

    [Fact]
    public void ACross_IsAHiddenItem_InTheAmbushesPlace_RevealedFirst()
    {
        var contract = Enumerable.Range(1, 2000).Select(s => Patrol((ulong)s)).First(c => Roll(c).Ambush && Roll(c).Bonuses.Count > 0);
        var plain = Roll(contract);
        var crossed = Roll(contract with { DoubleCross = true });

        Assert.True(crossed.DoubleCross);
        Assert.False(crossed.Ambush);
        Assert.Equal(plain.Bonuses, crossed.Bonuses);
        Assert.Equal(plain.Weather, crossed.Weather);
        Assert.Equal(plain.Hidden, crossed.Hidden);
        Assert.False(crossed.DoubleCrossShown(0));
        Assert.True(crossed.DoubleCrossShown(1));
        Assert.Empty(crossed.BonusesShown(1));
        Assert.Equal(plain.Bonuses.Take(1), crossed.BonusesShown(2));
    }

    [Fact]
    public void TheEmployersFlight_FliesItsPlanes_OnTheEnemyTeam_OutsideTheContractsSortie()
    {
        var contract = Patrol(5);
        var plain = MissionGenerator.WithThirdParties(Spec(contract), contract with { Support = true });
        var spec = MissionGenerator.WithDoubleCross(plain, contract.EmployerFaction);
        var cross = spec.ThirdParties.Where(f => f.Wave == EnemyWave.DoubleCross).ToList();

        Assert.NotEmpty(cross);
        Assert.Equal(plain.ThirdParties, spec.ThirdParties.Take(plain.ThirdParties.Count));
        Assert.Equal(plain.Enemies, spec.Enemies);
        Assert.Equal(plain.Objectives, spec.Objectives);
        Assert.Equal((plain.Budget, plain.Spent), (spec.Budget, spec.Spent));
        Assert.All(cross, f =>
        {
            Assert.Equal(InstantActionRuntime.EnemyTeam, f.Team);
            Assert.Equal(contract.EmployerFaction, f.Faction);
            Assert.Contains(f.Airframe, MissionGenerator.EnemyAirframes(contract.EmployerFaction, contract.Threat, Tunes));
            Assert.Equal(spec.PlayerStart.Y, f.Position.Y, 1);
        });
        int share = (int)(contract.Threat * Tunes.Contracts.BudgetPerSkull * Tunes.Contracts.DoubleCrossBudgetShare);
        Assert.True(cross.Count == 1 || cross.Sum(f => f.Value) <= share);
        Assert.Equal(cross, MissionGenerator.WithDoubleCross(plain, contract.EmployerFaction).ThirdParties.Where(f => f.Wave == EnemyWave.DoubleCross));
    }

    [Fact]
    public void AMenuSortie_AndASeedLaunch_CarryTheCrossBackIntoTheirContract()
    {
        var contract = Patrol(9) with { DoubleCross = true };
        var menu = SessionSpec.Parse(Array.Empty<string>()).WithCareerSortie(CareerSorties.SortieOf(contract, 1));
        Assert.True(CareerSorties.ContractFor(menu.World)!.Value.Contract.DoubleCross);

        var seeded = SessionSpec.Parse(new[] { "--career-seed=10" });
        seeded = seeded.WithCareerSortie(CareerSorties.SortieOf(ContractBoard.FirstOffer(10), 1) with { DoubleCross = true });
        Assert.True(CareerSorties.ContractFor(seeded.World)!.Value.Contract.DoubleCross);
    }

    [Fact]
    public void TheDebrief_PaysTheFee_AndDropsTheEmployersStanding_InPlaceOfItsGain()
    {
        var (state, crossed) = Crossed();
        state.Jobs.Accept(crossed.Id);
        Assert.True(state.Jobs.ActiveContract!.DoubleCross);

        var outcome = state.CompleteSortie(new SortieResult { PrimaryMet = true, Planes = new() });
        Assert.True(outcome.Fee > 0);
        Assert.Equal(-Tunes.DoubleCrossStandingLoss, state.Standing.Of(crossed.EmployerFaction));
        Assert.Equal(-Tunes.Heat.StandingTargetLoss, state.Standing.Of(crossed.TargetFaction));
    }

    [Fact]
    public void AFailedCrossedContract_LosesOnlyTheFailedStanding()
    {
        var (state, crossed) = Crossed();
        state.Jobs.Accept(crossed.Id);
        state.CompleteSortie(new SortieResult { PrimaryMet = false, Planes = new() });
        Assert.Equal(-Tunes.Heat.StandingFailedLoss, state.Standing.Of(crossed.EmployerFaction));
    }

    [Fact]
    public void TheStore_RoundTripsTheCross_AndAnOfferSavedWithoutItHasNone()
    {
        var (state, crossed) = Crossed();
        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(state.Voyage.Board.Offers, loaded.Voyage.Board.Offers);
        Assert.Contains(loaded.Voyage.Board.Offers, o => o.Id == crossed.Id && o.DoubleCross);

        Assert.Contains("\"cross\"", text, StringComparison.Ordinal);
        var older = CareerStore.Deserialize(text.Replace("\"cross\": true", "\"cross\": false", StringComparison.Ordinal)
            .Replace("\"cross\":true", "\"cross\":false", StringComparison.Ordinal))!;
        Assert.DoesNotContain(older.Voyage.Board.Offers, o => o.DoubleCross);
    }

    // The first career whose start board offers a double-cross, its captain past the first sorties, and that offer.
    private static (CareerState State, Contract Offer) Crossed()
    {
        for (ulong seed = 1; ; seed++)
        {
            var state = CareerState.New("Crossed Gang", seed, Starters(), Tunes);
            if (state.Voyage.Board.Offers.FirstOrDefault(o => o.DoubleCross) is { } offer)
            {
                state.Hands.Captain.Sorties = Tunes.Contracts.DoubleCrossGraceSorties;
                return (state, offer);
            }
        }
    }

    private static IEnumerable<CustomPlaneDef> Starters() => Enumerable.Range(0, 2).Select(i => new CustomPlaneDef
    {
        Name = "Plane " + i,
        Airframe = 5,
        Engine = 1,
        ArmourNose = 4,
        ArmourTail = 4,
        ArmourLeftWing = 4,
        ArmourRightWing = 4,
    });

    private static ContractModifiers Roll(Contract contract) => ContractModifiers.Roll(contract, CareerWeather.None, Tunes);

    private static Contract Patrol(ulong seed) =>
        Factions.Shipped.Assign(new Contract(1, JobType.Patrol, EmployerKind.Corporation, 3, 1000, 0, 5, seed), Tunes);

    // The fields the employer's flight reads: the threat, seed, centre and the flight's start.
    private static MissionSpec Spec(Contract contract) => new()
    {
        Job = contract.Job,
        Threat = contract.Threat,
        Seed = contract.Seed,
        Centre = new Vector3(0f, 400f, 0f),
        PlayerStart = new Vector3(0f, 400f, Tunes.Contracts.StartDistance),
        PlayerHeadingDeg = 0f,
        WingmanSeats = 1,
        Enemies = Array.Empty<EnemyFlight>(),
        Targets = Array.Empty<TargetPlacement>(),
        Objectives = Array.Empty<MissionObjective>(),
        ReserveTrigger = ReserveTrigger.TimeElapsed,
        ReserveDelaySeconds = 0,
        Budget = 0,
        Spent = 0,
    };
}
