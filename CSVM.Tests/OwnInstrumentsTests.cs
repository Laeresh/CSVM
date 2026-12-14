using CSVM.Flight.Hud;
using CSVM.Utils;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>CSVM's own HUD instruments, engine-free: the two options' words, and where the heading
/// tape and the gauge put a mark. The drawn controls are the engine suites'.</summary>
public class OwnInstrumentsTests
{
    [Fact]
    public void BothOptionsStartOnTheNewInstrumentsAndAnswerTheirFlagUnderDet()
    {
        Assert.Equal(new[] { "new", "original" }, InstrumentsSetting.Words);
        Assert.Equal(new[] { "off", "horizon", "horizonCompass" }, HorizonGaugeSetting.Words);
        var det = new SettingContext(true, false, 1);
        foreach (var (lookup, start, other) in new[]
        {
            (InstrumentsSetting.Lookup, "new", "original"), (HorizonGaugeSetting.Lookup, "horizon", "off"),
        })
        {
            Assert.Contains(lookup, WordSettings.All);
            Assert.Equal(start, lookup.Fallback(det).Word);
            Assert.Equal(other, lookup.Resolve(other, start, null, start).Word);
            var read = OptionsStore.Deserialize(OptionsStore.Serialize(new OptionsDef { Words = { [lookup] = other } }));
            Assert.Equal(other, read!.Words[lookup]);
        }
    }

    [Fact]
    public void TheTapeRunsEastToTheRightOfNorthAndWrapsThroughIt()
    {
        Assert.Equal(0f, HeadingTape.CardX(0f, 0f));
        Assert.True(HeadingTape.CardX(45f, 0f) > 0f);
        Assert.True(HeadingTape.CardX(315f, 0f) < 0f);

        // At 350 North stands ten degrees right of the centre line, the same place 20 takes at 10.
        Assert.Equal(HeadingTape.CardX(20f, 10f)!.Value, HeadingTape.CardX(0f, 350f)!.Value, 3);
        Assert.Equal(HeadingTape.CardX(350f, 0f)!.Value, HeadingTape.CardX(340f, 350f)!.Value, 3);
        Assert.Null(HeadingTape.CardX(180f, 0f));
        Assert.Null(HeadingTape.CardX(85f, 0f));
    }

    // A target ahead, to the right, behind either way and across North, off a diagonal nose.
    [Theory]
    [InlineData(135f, 135f, 0, false)]
    [InlineData(170f, 135f, 1, false)]
    [InlineData(100f, 135f, -1, false)]
    [InlineData(10f, 340f, 1, false)]
    [InlineData(225f, 135f, 1, true)]
    [InlineData(310f, 135f, 1, true)]
    [InlineData(320f, 135f, -1, true)]
    public void TheTargetIsMarkedOnItsOwnSideAndByAnArrowPastTheCard(float bearing, float heading, int side, bool off)
    {
        var mark = HeadingTape.MarkerAt(bearing, heading);
        Assert.Equal(off, mark.Off);
        Assert.Equal(side, Mathf.Sign(mark.X));
        if (!off)
        {
            Assert.Equal(HeadingTape.CardX(bearing, heading)!.Value, mark.X, 3);
        }
    }

    [Theory]
    [InlineData(0f, "000")]
    [InlineData(7.4f, "007")]
    [InlineData(225f, "225")]
    [InlineData(359.7f, "000")]
    public void TheCounterReadsThreeDigitsAndNever360(float heading, string digits) =>
        Assert.Equal(digits, HeadingTape.Counter(heading));

    // The attitude signs off real attitudes, each at a diagonal heading. A right bank raises the
    // horizon's right end, a climb shows more sky, and inverted the sky is below.
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0f, 35f)]
    [InlineData(12f, -35f)]
    [InlineData(-20f, 50f)]
    [InlineData(8f, 180f)]
    public void TheBallShowsTheHorizonAWindowInThePanelWould(float climbDeg, float rightBankDeg)
    {
        var attitude = new Basis(Vector3.Up, Mathf.DegToRad(-130f)) * new Basis(Vector3.Right, Mathf.DegToRad(climbDeg))
            * new Basis(Vector3.Back, Mathf.DegToRad(-rightBankDeg));
        var read = GaugeCluster.HorizonAngles(attitude);
        var right = HorizonGauge.BallPoint(1f, 0f, read);
        var left = HorizonGauge.BallPoint(-1f, 0f, read);
        Assert.Equal(-2f * Mathf.Sin(Mathf.DegToRad(rightBankDeg)), right.Y - left.Y, 3);

        // The middle of the line is below the dial's centre in a climb, on the pilot's own down axis.
        var down = Vector2.Down.Rotated(Mathf.DegToRad(-rightBankDeg));
        Assert.Equal(climbDeg / 32f, ((left + right) / 2f).Dot(down), 3);
        Assert.Equal(Vector2.Zero, HorizonGauge.BallPoint(0f, climbDeg, read).Snapped(new Vector2(0.001f, 0.001f)));
    }

    [Fact]
    public void TheRingRunsEastClockwiseOfNorthUnderTheFixedPointer()
    {
        Assert.Equal(0f, HorizonGauge.RingTurn(225f, 225f));
        Assert.Equal(Mathf.Pi / 2f, HorizonGauge.RingTurn(90f, 0f), 4);
        Assert.True(Vector2.Up.Rotated(HorizonGauge.RingTurn(45f, 350f)).X > 0f);
    }

    // The run and match status lines start at reference pixel 100, High subtitles at 115.
    [Fact]
    public void TheTapeEndsAboveTheStatusLines() =>
        Assert.True(HeadingTape.RefTopMargin + HeadingTape.RefHeight < 100f);
}
