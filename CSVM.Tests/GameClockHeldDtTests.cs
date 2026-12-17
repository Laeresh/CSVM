using CSVM.Utils;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The time a frame gives the mission radio while the simulation stands still. The original pumps
/// its radio under the pause screen and a cutscene's hold. The radio runs on exactly where the
/// session step does not carry it.
/// </summary>
[Trait("Tier", "Quick")]
public class GameClockHeldDtTests
{
    private const double Wall = 0.05;

    [Fact]
    public void ARunningClockLeavesTheRadioToTheSimulationStep()
    {
        var clock = new GameClock();
        clock.BeginFrame(Wall);
        Assert.Equal(0f, clock.HeldDt(Wall));
    }

    [Fact]
    public void APauseGivesTheWallDeltaEveryFrame()
    {
        var clock = new GameClock { Halted = true };
        for (int i = 0; i < 600; i++)
        {
            clock.BeginFrame(Wall);
            Assert.Equal((float)Wall, clock.HeldDt(Wall));
        }
    }

    [Fact]
    public void AStepThroughAHaltIsTheSimulationsOwn()
    {
        var clock = new GameClock { Halted = true };
        clock.StepOnce();
        clock.BeginFrame(Wall);
        Assert.Equal(0f, clock.HeldDt(Wall));
    }

    [Fact]
    public void AFixedModePauseCountsOneStepAFrame()
    {
        var clock = new GameClock { Mode = GameClock.RunMode.FixedStep, Halted = true };
        clock.BeginFrame(Wall);
        Assert.Equal(GameClock.FixedDt, clock.HeldDt(Wall));
    }

    [Fact]
    public void ACutsceneHoldGivesTheFrameTime()
    {
        var clock = new GameClock { SimHeld = true };
        clock.BeginFrame(Wall);
        Assert.Equal((float)Wall, clock.HeldDt(Wall));
    }

    [Fact]
    public void TheMissionEndHoldAScriptedHoldAndALoadingStartGiveNothing()
    {
        var ending = new GameClock { SimHeld = true, AuthoredAnimationHeld = true };
        var scripted = new GameClock { ScriptHeld = true, Halted = true };
        var start = new GameClock { StartHeld = true, Halted = true };
        foreach (var clock in new[] { ending, scripted, start })
        {
            clock.BeginFrame(Wall);
            Assert.Equal(0f, clock.HeldDt(Wall));
        }
    }
}
