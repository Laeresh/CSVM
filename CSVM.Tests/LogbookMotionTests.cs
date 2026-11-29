using System;
using CSVM.UI.Boards;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>The logbook's flat motion: its clock, its easing, the arrival a screen change plays, and the settled pin
/// every deterministic run takes.</summary>
public class LogbookMotionTests
{
    [Fact]
    public void ARunningClock_ReadsEachMotionByTheSecondsSinceItsArrival()
    {
        var motion = new LogbookMotion(null);
        motion.Advance(3.0);
        motion.Arrive(LogbookArrival.Open);

        Assert.True(motion.Advance(0.25));
        Assert.Equal(0.25, motion.Since, 6);
        Assert.Equal(0.5f, motion.Progress(LogbookArrival.Open, 0d, 0.5), 4);
        Assert.Equal(0f, motion.Progress(LogbookArrival.Open, 0.3, 0.5));

        // A motion of another arrival reads finished, so nothing else moves.
        Assert.Equal(1f, motion.Progress(LogbookArrival.Hub, 0d, 0.5));
        Assert.NotNull(motion.Flying(LogbookArrival.Open));
        motion.Advance(0.3);
        Assert.Null(motion.Flying(LogbookArrival.Open));
    }

    [Fact]
    public void TheSettledPin_ReadsEveryMotionFinished_AndEveryLoopAtRest()
    {
        var motion = new LogbookMotion(LogbookMotion.Settled);
        motion.Arrive(LogbookArrival.Unroll);

        Assert.False(motion.Advance(1.0));
        Assert.True(motion.Still);
        Assert.Equal(1f, motion.Progress(LogbookArrival.Unroll, LogbookMotion.StampDelay, LogbookMotion.StampTime));
        Assert.Equal(1f, motion.Unroll);
        Assert.Null(motion.Flying(LogbookArrival.Unroll));
        Assert.Equal(0f, motion.Bob);
        Assert.Equal(0f, motion.March);
        Assert.Null(motion.Pulse);

        motion.Arrive(LogbookArrival.Hub);
        Assert.Equal(1f, motion.Hands);
        var card = new BoardLayers();
        motion.Drop(card, LogbookArrival.Hub, 0d, LogbookMotion.NoteTime);
        Assert.Equal(default, card.Shift);
        Assert.Equal(1f, card.Fade);
    }

    [Fact]
    public void ThePinnedClock_ReadsOneTimeForEveryMotion_AndRunsNoFurther()
    {
        var motion = new LogbookMotion(LogbookMotion.HandDelay + (LogbookMotion.HandTime / 2d));
        motion.Arrive(LogbookArrival.Hub);
        motion.Advance(5.0);

        // The hands sweep up in whole ticks: half way through their sweep they stand at 9 of 18.
        Assert.Equal(0.5f, motion.Hands);
        Assert.Equal(LogbookMotion.HandDelay + (LogbookMotion.HandTime / 2d), motion.Loop, 6);
        Assert.NotNull(motion.Pulse);
    }

    [Fact]
    public void ADroppingCard_FallsSolidFromAbove_AndAStamp_ShrinksOntoThePaper()
    {
        // A card starts solid above its place and a little larger, growing about the middle a square one is given.
        var motion = new LogbookMotion(0d);
        motion.Arrive(LogbookArrival.Hub);
        var card = new BoardLayers();
        motion.Drop(card, LogbookArrival.Hub, 0d, LogbookMotion.NoteTime, (40f, 50f));
        Assert.Equal((0f, -LogbookMotion.DropHeight), card.Shift);
        Assert.Equal(LogbookMotion.DropSwell, card.Scale);
        Assert.Equal((40f, 50f), card.Pivot);
        Assert.Equal(1f, card.Fade);

        // One whose turn has not come is not drawn yet; a document sliding in starts off the right edge.
        var waiting = new BoardLayers();
        motion.Drop(waiting, LogbookArrival.Hub, 0.2, LogbookMotion.NoteTime);
        Assert.Equal(0f, waiting.Fade);
        var pinned = new LogbookMotion(LogbookMotion.DocumentDelay);
        pinned.Arrive(LogbookArrival.Unroll);
        var clipboard = new BoardLayers();
        pinned.DropDocument(clipboard, (800f, 300f), 470f);
        Assert.Equal((470f, 0f), clipboard.Shift);
        Assert.Equal(1f, clipboard.Scale);
        Assert.Equal(1f, clipboard.Fade);

        motion.Arrive(LogbookArrival.Unroll);
        var stamp = new BoardLayers();
        motion.Stamp(stamp, 0);
        Assert.Equal(LogbookMotion.StampSwell, stamp.Scale);

        var landed = new BoardLayers();
        new LogbookMotion(LogbookMotion.Settled).Stamp(landed, 3);
        Assert.Equal(1f, landed.Scale);
        Assert.Equal(1f, landed.Fade);
    }

    [Fact]
    public void AGrowingPage_CarriesTheCardsLaidIntoIt()
    {
        // A card turned about (10, 10) inside a page grown twice about (0, 0) and moved 5 right: its middle lands at (25, 20).
        var card = new BoardLayers { Revs = 0.1f, Pivot = (10f, 10f) };
        var page = new BoardLayers { Scale = 2f, Shift = (5f, 0f), Fade = 0.5f };
        page.AddPage(card, 0f);
        var board = new BoardLayers();
        board.AddPage(page, 0f);

        var laid = board.Overlays[^1];
        Assert.Equal(2f, laid.Scale);
        Assert.Equal((15f, 10f), laid.Shift);
        Assert.Equal(0.5f, laid.Fade);
        Assert.Equal(25f, laid.Pivot.X + laid.Shift.X);
        Assert.Equal(20f, laid.Pivot.Y + laid.Shift.Y);
    }

    [Fact]
    public void TheEasing_RunsFromNoneToAll_AsCssDrawsIt()
    {
        Assert.Equal(0f, LogbookMotion.Ease(0f));
        Assert.Equal(1f, LogbookMotion.Ease(1f));
        Assert.Equal(1f, LogbookMotion.Ease(2f));

        // CSS's ease stands at about 0.802 half way across; the flight's curve is further on, the unroll's behind.
        Assert.InRange(LogbookMotion.Ease(0.5f), 0.795f, 0.81f);
        Assert.True(LogbookMotion.EaseFlight(0.5f) > LogbookMotion.Ease(0.5f));
        float last = 0f;
        for (int i = 1; i <= 20; i++)
        {
            float next = LogbookMotion.Ease(i / 20f);
            Assert.True(next >= last);
            last = next;
        }
    }

    [Fact]
    public void TheChartsRoute_RunsOnlyWhileAPortIsPicked_AndMarchesTowardIt()
    {
        var moored = CSVM.Session.Career.CareerPorts.All[0];
        var picked = CSVM.Session.Career.CareerPorts.All[^1];
        var nations = CSVM.Session.Career.CareerNations.None;
        var none = new BoardLayers();
        CareerChartPage.Sheets.Compose(none, nations, moored, null, march: 0f);
        Assert.Empty(none.Strokes);

        // At rest the route still runs, its dashes where a march of 0 puts them.
        var still = new BoardLayers();
        CareerChartPage.Sheets.Compose(still, nations, moored, picked, march: new LogbookMotion(LogbookMotion.Settled).March);
        Assert.NotEmpty(still.Strokes);

        // Half a second in, the dashes stand that share of a run further on. A 3 px march moves every dash 3 px toward the port.
        Assert.Equal(0.5 / LogbookMotion.MarchTime * LogbookMotion.MarchRun, new LogbookMotion(0.5).March, 3);
        var moved = new BoardLayers();
        CareerChartPage.Sheets.Compose(moved, nations, moored, picked, march: 3f);
        var (to, from) = (CareerChartPage.Sheets.PinAt(picked), CareerChartPage.Sheets.PinAt(moored));
        float Along(BoardStroke s) => ((s.X1 - from.X) * (to.X - from.X)) + ((s.Y1 - from.Y) * (to.Y - from.Y));
        float length = MathF.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)));
        Assert.InRange((Along(moved.Strokes[0]) - Along(still.Strokes[0])) / length, 2.9f, 3.1f);
    }

    [Fact]
    public void AnUnrollingPicture_IsCroppedAtTheEdge_AndWholePastIt()
    {
        var picture = new BoardPicture(new BoardArt(BoardArtLibrary.Loose, "sheet"), 100f, 0f, Width: 200f, Height: 50f, Crop: new BoardCrop(0f, 0f, 400f, 100f));

        Assert.Same(picture, LogbookMotion.Unrolled(picture, 300f));
        Assert.Null(LogbookMotion.Unrolled(picture, 100f));
        var half = LogbookMotion.Unrolled(picture, 200f)!;
        Assert.Equal(100f, half.Width);
        Assert.Equal(200f, half.Crop!.Value.Width);
    }

    [Theory]
    [InlineData((int)LogbookPlace.Off, OriginalScreen.CareerRoster, (int)LogbookPlace.Chart, OriginalScreen.CareerBridge, (int)LogbookArrival.Hub)]
    [InlineData((int)LogbookPlace.Chart, OriginalScreen.CareerBridge, (int)LogbookPlace.Spread, OriginalScreen.CareerContracts, (int)LogbookArrival.Open)]
    [InlineData((int)LogbookPlace.Spread, OriginalScreen.CareerContracts, (int)LogbookPlace.Chart, OriginalScreen.CareerBridge, (int)LogbookArrival.Close)]
    [InlineData((int)LogbookPlace.Spread, OriginalScreen.CareerContracts, (int)LogbookPlace.Spread, OriginalScreen.CareerHangar, (int)LogbookArrival.Turn)]
    [InlineData((int)LogbookPlace.Spread, OriginalScreen.CareerContracts, (int)LogbookPlace.Spread, OriginalScreen.CareerContracts, (int)LogbookArrival.None)]
    [InlineData((int)LogbookPlace.Spread, OriginalScreen.CareerContracts, (int)LogbookPlace.Sortie, OriginalScreen.CareerBriefing, (int)LogbookArrival.Unroll)]
    [InlineData((int)LogbookPlace.Sortie, OriginalScreen.CareerBriefing, (int)LogbookPlace.Sortie, OriginalScreen.CareerFlightCheck, (int)LogbookArrival.Step)]
    [InlineData((int)LogbookPlace.Sortie, OriginalScreen.CareerBriefing, (int)LogbookPlace.Chart, OriginalScreen.CareerBridge, (int)LogbookArrival.Hub)]
    [InlineData((int)LogbookPlace.Spread, OriginalScreen.CareerHangar, (int)LogbookPlace.Refit, OriginalScreen.CareerHangar, (int)LogbookArrival.Unroll)]
    [InlineData((int)LogbookPlace.Refit, OriginalScreen.CareerHangar, (int)LogbookPlace.Spread, OriginalScreen.CareerHangar, (int)LogbookArrival.Open)]
    [InlineData((int)LogbookPlace.Chart, OriginalScreen.CareerBridge, (int)LogbookPlace.Off, OriginalScreen.CareerRoster, (int)LogbookArrival.None)]
    public void AScreenChange_PlaysTheArrivalThePrototypePlays(int from, OriginalScreen fromScreen, int to, OriginalScreen toScreen, int arrival) =>
        Assert.Equal((LogbookArrival)arrival, LogbookMotion.ArrivalFor((LogbookPlace)from, fromScreen, (LogbookPlace)to, toScreen));
}
