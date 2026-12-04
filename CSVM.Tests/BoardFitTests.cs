using System;
using CSVM.Display;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The fit of the 800x600 board and of the 1067x600 career board (<see cref="BoardFit"/>). At a 16:9
/// window the wide board samples the art on the 4:3 board's grid. Its scale there is the 4:3 board's
/// bit for bit, and it fills the window from column 0.
/// </summary>
[Trait("Tier", "Quick")]
public class BoardFitTests
{
    [Theory]
    [InlineData(1280f, 720f)]
    [InlineData(1366f, 768f)]
    [InlineData(1600f, 900f)]
    [InlineData(1920f, 1080f)]
    [InlineData(2560f, 1440f)]
    [InlineData(3200f, 1800f)]
    [InlineData(3840f, 2160f)]
    [InlineData(5120f, 2880f)]
    [InlineData(7680f, 4320f)]
    public void AtA16By9WindowTheWideBoardTakesTheNarrowBoardsScale(float w, float h)
    {
        var narrow = BoardFit.For(w, h);
        var wide = BoardFit.For(w, h, BoardFit.WideWidth);
        Assert.Equal(narrow.Scale, wide.Scale);
        Assert.Equal(narrow.OriginY, wide.OriginY);
        Assert.Equal(0f, wide.OriginY);
        if (w * 9f == h * 16f)
        {
            Assert.Equal(0f, wide.OriginX);
        }
        else
        {
            // 1366x768 is a hair wider than 16:9, so a third of a pixel stands at either side.
            Assert.InRange(wide.OriginX, 0f, 0.5f);
        }
    }

    // A taller window letterboxes the wide board top and bottom: 60 px bars at 16:10, 150 at 4:3.
    [Theory]
    [InlineData(1920f, 1200f, 1.8f, 60f)]
    [InlineData(1600f, 1200f, 1.5f, 150f)]
    public void ATallerWindowBarsTheWideBoardTopAndBottom(float w, float h, float scale, float bar)
    {
        var fit = BoardFit.For(w, h, BoardFit.WideWidth);
        Assert.Equal(scale, fit.Scale, 5);
        Assert.Equal(bar, fit.OriginY, 3);
        Assert.Equal(0f, fit.OriginX, 3);
    }

    // The 800 board's fit is the two-argument one, so no 4:3 board moves.
    [Theory]
    [InlineData(1280f, 720f)]
    [InlineData(1920f, 1200f)]
    [InlineData(1600f, 1200f)]
    [InlineData(640f, 720f)]
    [InlineData(0f, 0f)]
    public void TheNarrowBoardKeepsItsFit(float w, float h)
    {
        Assert.Equal(BoardFit.For(w, h), BoardFit.For(w, h, BoardFit.AuthoredWidth));
    }

    [Fact]
    public void TheWideBoardFallsBackToOneToOneWithNoArea()
    {
        Assert.Equal(1f, BoardFit.For(0f, 0f, BoardFit.WideWidth).Scale);
    }

    [Fact]
    public void AnyOtherWidthIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BoardFit.For(1920f, 1080f, 1000));
    }
}
