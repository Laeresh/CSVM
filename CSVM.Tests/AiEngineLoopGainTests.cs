using CSVM.Flight.Ai;
using CSVM.Mech3.Files;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// Another aircraft's engine, whine and nitro loops take the decoded positional law at the
/// session's range scale, as a world emitter does. The radii are every shipped <c>engine_sound</c>'s, <c>RANGE [130, 1020]</c>.
/// </summary>
public class AiEngineLoopGainTests
{
    private static readonly SoundDef Engine = new() { RangeMin = 130f, RangeMax = 1020f, Is3D = true };

    [Fact]
    public void InsideTheShelfTheLoopPlaysAtItsOwnLevel()
    {
        Assert.Equal(0f, AiEngineAudio.LoopGainDb(Engine, 100f, 1f, 1f));
        // The slot's linear gain converts on the original's ten-decibels-per-doubling scale.
        Assert.Equal(-10f, AiEngineAudio.LoopGainDb(Engine, 100f, 0.5f, 1f), 3);
    }

    [Fact]
    public void PastTheShelfTheLoopFollowsTheDecodedRamp()
    {
        // Shelf 111.25 m past 130: 10 log2(111.25 / 370) at 500 m, 10 log2(111.25 / 870) at 1000 m.
        Assert.Equal(-17.34f, AiEngineAudio.LoopGainDb(Engine, 500f, 1f, 1f), 2);
        Assert.Equal(-29.67f, AiEngineAudio.LoopGainDb(Engine, 1000f, 1f, 1f), 2);
        // Past 1.1 x the audible radius the loop is silent, well inside the 2000 m engine cull.
        Assert.Equal(SoundFalloff.FloorDb, AiEngineAudio.LoopGainDb(Engine, 1200f, 1f, 1f));
    }

    [Fact]
    public void TheRangeScaleMovesTheLoopsRadii()
    {
        // At 2.5 x the radii are [325, 2550], so 500 m sits inside the shelf.
        Assert.Equal(0f, AiEngineAudio.LoopGainDb(Engine, 500f, 1f, 2.5f));
        Assert.Equal(-12.79f, AiEngineAudio.LoopGainDb(Engine, 1000f, 1f, 2.5f), 2);
    }

    [Fact]
    public void AFlatDefinitionTakesNoDistanceTerm()
    {
        var flat = new SoundDef { RangeMin = 130f, RangeMax = 1020f, Is3D = false, Volume = 0.5f };
        Assert.Equal(-10f, AiEngineAudio.LoopGainDb(flat, 5000f, 0.5f, 1f), 3);
    }
}
