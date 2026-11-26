using System;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Mech3;
using CSVM.Session.Career;
using CSVM.Spec;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>How a career sortie ends: the reserve's timed trigger, what a quit pays, and the fly-out
/// after the ending. The director steps with no engine and no aircraft. An objective over a
/// wave no enemy flies is met on the first step; one over targets none stand never is.</summary>
public class CareerSortieEndTests
{
    private static readonly MissionObjective FirstWave = new(ObjectiveKind.DestroyWave, true);
    private static readonly MissionObjective ReserveWave = new(ObjectiveKind.DestroyWave, false, EnemyWave.Reserve);

    [Fact]
    public void ATimedReserve_ComesAtItsDelayOrWithTheFirstWaveDown_WhicheverIsFirst()
    {
        var patrol = Mission(ReserveTrigger.TimeElapsed, FirstWave);
        var strike = Mission(ReserveTrigger.FirstTargetDestroyed, Targets(true));

        Assert.False(CareerDirector.ReserveDue(patrol, 23.6f, firstWaveDown: false, targetDown: false));
        Assert.True(CareerDirector.ReserveDue(patrol, 23.6f, firstWaveDown: true, targetDown: false));
        Assert.True(CareerDirector.ReserveDue(patrol, patrol.ReserveDelaySeconds, firstWaveDown: false, targetDown: false));
        Assert.False(CareerDirector.ReserveDue(strike, 500f, firstWaveDown: true, targetDown: false));
        Assert.True(CareerDirector.ReserveDue(strike, 1f, firstWaveDown: false, targetDown: true));
    }

    [Fact]
    public void AQuitAfterThePrimary_PaysThePrimaryAndEachSecondaryMet()
    {
        var (state, contract) = Gang();
        var director = Director(contract, FirstWave, ReserveWave, Targets(false));
        director.Step(1f);
        Assert.Null(director.Ending);

        director.Quit();
        var ending = director.Ending!;
        var outcome = state.CompleteSortie(ending.Result);

        Assert.True(ending.Quit && ending.PrimaryMet && director.FlownOut);
        Assert.Equal((true, 1), (ending.Result.PrimaryMet, ending.Result.SecondariesMet));
        Assert.Equal(contract.Fee, outcome.Fee);
        Assert.True(outcome.Bonus > 0);
    }

    [Fact]
    public void AQuitBeforeThePrimary_IsAFailureThatPaysNothing()
    {
        var (state, contract) = Gang();
        var director = Director(contract, Targets(true), ReserveWave);
        director.Step(1f);

        director.Quit();
        var outcome = state.CompleteSortie(director.Ending!.Result);

        Assert.False(director.Ending.PrimaryMet || director.Ending.Result.PrimaryMet);
        Assert.Equal(0, outcome.Paid);
    }

    [Fact]
    public void TheFlyOut_RunsInstantActionsHold_FadingAtItsEnd_AndChangesNothingSettled()
    {
        var director = Director(Gang().Contract, FirstWave);
        Assert.Equal(0f, director.LeavingFade);
        director.Step(1f);
        var ending = director.Ending!;
        Assert.False(ending.Quit);

        director.Step(CareerDirector.FlyOutSeconds - CareerDirector.FlyOutFadeSeconds - 0.01f);
        Assert.False(director.FlownOut);
        Assert.Equal(0f, director.LeavingFade);
        director.Step(CareerDirector.FlyOutFadeSeconds / 2f);
        Assert.InRange(director.LeavingFade, 0.3f, 0.7f);

        // A quit in the fly-out settles nothing more.
        director.Quit();
        director.Step(CareerDirector.FlyOutFadeSeconds);

        Assert.True(director.FlownOut);
        Assert.Equal(1f, director.LeavingFade);
        Assert.Same(ending, director.Ending);
        Assert.False(director.Ending!.Quit);
        Assert.Equal(3f, CareerDirector.FlyOutSeconds);
    }

    private static MissionObjective Targets(bool primary) => new(ObjectiveKind.DestroyTargets, primary);

    // A two-plane gang on its first offer, the contract the sortie flies.
    private static (CareerState State, Contract Contract) Gang()
    {
        var starters = new[] { 0, 1 }.Select(i => new CustomPlaneDef { Name = "Plane " + i, Airframe = 5, Engine = 1 });
        var state = CareerState.New("End Gang", 7, starters, CareerTunes.Default);
        var contract = state.Board.Offers[0];
        state.Accept(contract.Id);
        return (state, contract);
    }

    private static CareerDirector Director(Contract contract, params MissionObjective[] objectives) =>
        new(SessionSpec.Parse(new[] { "--career-seed=7" }), contract, Mission(ReserveTrigger.TimeElapsed, objectives),
            SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>()));

    private static MissionSpec Mission(ReserveTrigger trigger, params MissionObjective[] objectives) => new()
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
        ReserveTrigger = trigger,
        ReserveDelaySeconds = 120,
        Budget = 0,
        Spent = 0,
    };
}
