using CSVM.Launch;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The mission time the launcher hands the battle hold each frame, read off the campaign
/// objectives' clock. A frame where that clock stood still (a pause, a cutscene hold, the player's
/// death) spends none of the hold, whatever wall time passed.
/// </summary>
[Trait("Tier", "Quick")]
public class MusicMissionStepTests
{
    [Fact]
    public void ARunningClockHandsOnWhatItAdvanced()
    {
        float? last = null;
        Assert.Equal(0f, LaunchAudio.MissionStep(ref last, 10f, 0.5f));
        Assert.Equal(0.25f, LaunchAudio.MissionStep(ref last, 10.25f, 0.5f), 4);
    }

    [Fact]
    public void AStoppedClockHandsOnNothingWhileWallTimeRuns()
    {
        float? last = null;
        LaunchAudio.MissionStep(ref last, 10f, 0.1f);
        for (int i = 0; i < 300; i++)
        {
            Assert.Equal(0f, LaunchAudio.MissionStep(ref last, 10f, 0.1f));
        }
    }

    [Fact]
    public void ARestartedClockCountsFromItsNewZero()
    {
        float? last = null;
        LaunchAudio.MissionStep(ref last, 300f, 0.1f);
        Assert.Equal(0f, LaunchAudio.MissionStep(ref last, 0.1f, 0.1f));
        Assert.Equal(0.1f, LaunchAudio.MissionStep(ref last, 0.2f, 0.1f), 4);
    }

    [Fact]
    public void OutsideAMissionTheHoldRunsOnWallTime()
    {
        float? last = 5f;
        Assert.Equal(0.1f, LaunchAudio.MissionStep(ref last, null, 0.1f));
        Assert.Null(last);
    }
}
