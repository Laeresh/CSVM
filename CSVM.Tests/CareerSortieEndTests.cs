using System;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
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

    // A pause-menu Restart during a crash (Launcher.RestartSession): the crash's down already applied
    // and saved its failure. The career as snapshotted at the launch is put back, and the restarted
    // sortie's own ending then applies on the same contract.
    [Fact]
    public void ARestart_PutsBackACrashsAppliedFailure_SoTheRestartedSortieIsPaid()
    {
        var store = new CareerStore(System.IO.Path.Combine(TestData.TempDir(), "Careers"));
        var feature = new UI.Menu.CareerFeature(() => store, newSeed: () => 7);
        feature.Start("Restart Gulls");
        var contract = feature.Current!.Voyage.Board.Offers[0];
        feature.Accept(contract.Id);
        string launch = feature.Snapshot()!;
        int cash = feature.Current.Ledger.Cash;
        var crash = new SortieResult { PrimaryMet = false, Planes = { new PlaneReport { Plane = 0, Crashed = true } } };
        var win = new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0 } } };

        Assert.NotNull(feature.CompleteSortie(contract, crash));
        Assert.Null(feature.CompleteSortie(contract, win));

        feature.Restore(launch);
        Assert.Equal(cash, feature.Current.Ledger.Cash);
        var outcome = feature.CompleteSortie(contract, win);

        Assert.NotNull(outcome);
        Assert.Equal(contract.Fee, outcome.Fee);
        Assert.Null(store.Load("Restart Gulls")!.Jobs.ActiveContract);
    }

    [Fact]
    public void ATimedReserve_ComesAtItsDelayOrWithTheFirstWaveDown_WhicheverIsFirst()
    {
        var patrol = Mission(ReserveTrigger.TimeElapsed, FirstWave);
        var strike = Mission(ReserveTrigger.FirstTargetDestroyed, Targets(true));

        Assert.False(CareerSorties.ReserveDue(patrol, 23.6f, firstWaveDown: false, targetDown: false));
        Assert.True(CareerSorties.ReserveDue(patrol, 23.6f, firstWaveDown: true, targetDown: false));
        Assert.True(CareerSorties.ReserveDue(patrol, patrol.ReserveDelaySeconds, firstWaveDown: false, targetDown: false));
        Assert.False(CareerSorties.ReserveDue(strike, 500f, firstWaveDown: true, targetDown: false));
        Assert.True(CareerSorties.ReserveDue(strike, 1f, firstWaveDown: false, targetDown: true));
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

    [Fact]
    public void ANearWin_FliesHomeOpen_AndTheHookupEndsItWithNoFerry()
    {
        var director = Director(Gang().Contract, FirstWave);
        director.Mooring.HookArmed = true;
        SortieEnding? handed = null;
        director.Ended += e => handed = e;
        director.HookUp();
        Assert.Null(handed);

        director.Step(1f);
        Assert.True(director.Ending is { PrimaryMet: true } && director.HookOpen && !director.FlownOut);
        Assert.Null(handed);
        director.Step(CareerTunes.Default.Sortie.HomewardSeconds - 1f);
        Assert.Null(handed);

        director.HookUp();
        Assert.Same(director.Ending, handed);
        Assert.False(handed!.Result.Ferried);
        Assert.True(director.LeavingOnHook && !director.HookOpen);
        director.Step(CareerDirector.FlyOutFadeSeconds);
        Assert.True(director.FlownOut);
    }

    [Fact]
    public void ANearSortieEndedOtherwise_IsFerried_AndAFarOneNever()
    {
        // The way home running out, a quit on it, and a quit before the objectives.
        var homeward = Director(Gang().Contract, FirstWave);
        homeward.Mooring.HookArmed = true;
        homeward.Step(1f);
        homeward.Step(CareerTunes.Default.Sortie.HomewardSeconds);
        var quitHome = Director(Gang().Contract, FirstWave);
        quitHome.Mooring.HookArmed = true;
        quitHome.Step(1f);
        quitHome.Quit();
        var quitEarly = Director(Gang().Contract, Targets(true));
        quitEarly.Mooring.HookArmed = true;
        quitEarly.Quit();
        var far = Director(Gang().Contract, FirstWave);
        far.Step(1f);

        Assert.True(homeward.FlownOut && homeward.Ending!.Result.Ferried);
        Assert.True(quitHome.FlownOut && quitHome.Ending!.Result.Ferried);
        Assert.True(quitEarly.Ending!.Result.Ferried);
        Assert.True(far.Ending is { Result.Ferried: false } && !far.HookOpen);
    }

    // zeppelin-travel decision 30: $50 a plane per skull. An unferried result, a hookup's or a far sortie's, pays none.
    [Theory]
    [InlineData(1, 50)]
    [InlineData(5, 250)]
    public void AFerriedResult_ChargesFiftyAPlanePerSkull_AndAnUnferriedOneNothing(int threat, int per)
    {
        var state = AtThreat(threat);
        var outcome = state.CompleteSortie(Flown(ferried: true));
        var home = AtThreat(threat);
        var hooked = home.CompleteSortie(Flown(ferried: false));

        Assert.Equal(2 * per, outcome.Ferry);
        Assert.Contains(state.Ledger.Entries, e => e.Category == LedgerCategory.Ferry && e.Cash == -2 * per);
        Assert.Equal(0, hooked.Ferry);
        Assert.DoesNotContain(home.Ledger.Entries, e => e.Category == LedgerCategory.Ferry);
        Assert.Equal(outcome.Paid, hooked.Paid);
    }

    // A won sortie both planes flew home from, ferried or not.
    private static SortieResult Flown(bool ferried) => new()
    {
        PrimaryMet = true,
        Ferried = ferried,
        Planes = { new PlaneReport { Plane = 0 }, new PlaneReport { Plane = 1 } },
    };

    private static MissionObjective Targets(bool primary) => new(ObjectiveKind.DestroyTargets, primary);

    // Gang's career with its accepted contract's threat set, through the save.
    private static CareerState AtThreat(int threat)
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(CareerStore.Serialize(Gang().State))!;
        json["activeContract"]!["threat"] = threat;
        return CareerStore.Deserialize(json.ToJsonString())!;
    }

    // A two-plane gang on its first offer, the contract the sortie flies.
    private static (CareerState State, Contract Contract) Gang()
    {
        var starters = new[] { 0, 1 }.Select(i => new CustomPlaneDef { Name = "Plane " + i, Airframe = 5, Engine = 1 });
        var state = CareerState.New("End Gang", 7, starters, CareerTunes.Default);
        var contract = state.Voyage.Board.Offers[0];
        state.Jobs.Accept(contract.Id);
        return (state, contract);
    }

    private static CareerDirector Director(Contract contract, params MissionObjective[] objectives) =>
        new(SessionSpec.Parse(new[] { "--career-seed=7" }).World, new ProbeSpec(), contract, Mission(ReserveTrigger.TimeElapsed, objectives),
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
