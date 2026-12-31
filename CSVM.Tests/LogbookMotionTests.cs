using System;
using System.Collections.Generic;
using System.Linq;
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
        var pinned = new LogbookMotion(0d);
        pinned.Arrive(LogbookArrival.Unroll);
        var clipboard = new BoardLayers();
        pinned.DropDocument(clipboard, (800f, 300f), 470f);
        Assert.Equal((470f, LogbookMotion.SlideLow), clipboard.Shift);
        Assert.Equal(LogbookMotion.SlideTurn, clipboard.Revs);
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
    public void ASlidingClipboard_CurvesInWithTheUnroll_AndLandsWithIt()
    {
        const float slide = 470f;
        var mid = new LogbookMotion(LogbookMotion.UnrollTime / 2d);
        mid.Arrive(LogbookArrival.Unroll);
        var clipboard = new BoardLayers();
        mid.DropDocument(clipboard, (800f, 300f), slide);

        // Across as far as the sheet has unrolled, and below the straight line from its start to its place: an arc.
        float rest = clipboard.Shift.X / slide;
        Assert.Equal(1f - mid.Unroll, rest, 4);
        Assert.InRange(rest, 0.05f, 0.95f);
        Assert.True(clipboard.Shift.Y < (LogbookMotion.SlideLow * rest) - 1f);
        Assert.InRange(clipboard.Revs, LogbookMotion.SlideTurn, -0.001f);
        Assert.Equal((800f, 300f), clipboard.Pivot);

        // At the unroll's end both have landed: the clipboard square in its place, the dropping slip too.
        var landed = new LogbookMotion(LogbookMotion.UnrollTime);
        landed.Arrive(LogbookArrival.Unroll);
        var board = new BoardLayers();
        landed.DropDocument(board, (800f, 300f), slide);
        Assert.Equal(1f, landed.Unroll);
        Assert.Equal(default, board.Shift);
        Assert.Equal(0f, board.Revs);
        var slip = new BoardLayers();
        landed.DropDocument(slip, (800f, 300f));
        Assert.Equal(default, slip.Shift);
        Assert.Equal(1f, slip.Scale);
        Assert.Equal(LogbookMotion.UnrollTime, LogbookMotion.DocumentDelay + LogbookMotion.DocumentTime, 6);
    }

    [Fact]
    public void AStrip_ShowsTheFrameItsTimeReaches_EachFramePosedOnItsEasing_AndABackwardOne_RunsBack()
    {
        // Frame k is the pose at (k + 1) / 9 of the time. The start's still art comes before frame 0, the end's after frame 7.
        Assert.Equal(-1, LogbookMotion.Frame(0f, 8));
        Assert.Equal(0, LogbookMotion.Frame(1f / 9f, 8));
        Assert.Equal(7, LogbookMotion.Frame(8f / 9f, 8));
        Assert.Equal(8, LogbookMotion.Frame(1f, 8));
        Assert.Equal(0f, LogbookMotion.Posed(-1, 8, LogbookMotion.EaseSwing));
        Assert.Equal(LogbookMotion.EaseSwing(3f / 9f), LogbookMotion.Posed(2, 8, LogbookMotion.EaseSwing));
        Assert.Equal(1f, LogbookMotion.Posed(8, 8, LogbookMotion.EaseSwing));

        double at = LogbookMotion.TurnTime / 3d;
        var forward = new LogbookMotion(at);
        forward.Arrive(LogbookArrival.Turn);
        var back = new LogbookMotion(at);
        back.Arrive(LogbookArrival.Turn, backward: true);
        int? ahead = forward.Strip(LogbookArrival.Turn, 0d, LogbookMotion.TurnTime, LogbookMotion.TurnFrames);
        int? behind = back.Strip(LogbookArrival.Turn, 0d, LogbookMotion.TurnTime, LogbookMotion.TurnFrames);
        Assert.Equal(LogbookMotion.Frame(1f / 3f, LogbookMotion.TurnFrames), ahead);
        Assert.Equal(LogbookMotion.Frame(2f / 3f, LogbookMotion.TurnFrames), behind);
        Assert.True(ahead < behind);

        // Landed, on another arrival and under the settled pin, no strip shows.
        var done = new LogbookMotion(LogbookMotion.TurnTime);
        done.Arrive(LogbookArrival.Turn);
        Assert.Null(done.Strip(LogbookArrival.Turn, 0d, LogbookMotion.TurnTime, LogbookMotion.TurnFrames));
        Assert.Null(forward.Strip(LogbookArrival.Flip, 0d, LogbookMotion.FlipTime, LogbookMotion.FlipFrames));
        var settled = new LogbookMotion(LogbookMotion.Settled);
        settled.Arrive(LogbookArrival.Open);
        Assert.Null(settled.Strip(LogbookArrival.Open, LogbookMotion.FlightTime, LogbookMotion.SwingTime, LogbookMotion.OpenFrames));
    }

    [Theory]
    [InlineData("log_open", LogbookMotion.SwingTime, LogbookMotion.OpenFrames, 2)]
    [InlineData("leaf_turn", LogbookMotion.TurnTime, LogbookMotion.TurnFrames, 2)]
    [InlineData("sheet_flip", LogbookMotion.FlipTime, LogbookMotion.FlipFrames, 1)]
    public void AStrip_PlayedOnA60HzScreen_ChangesFrameEveryRefreshItsCountAllows_NeverSkippingOne(string strip, double duration, int frames, int refreshes)
    {
        // The user: "animation could use more frames, does not look smooth even when running at 60fps".
        var motion = new LogbookMotion(null);
        motion.Arrive(LogbookArrival.Turn);
        var shown = new List<int>();
        while (motion.Strip(LogbookArrival.Turn, 0d, duration, frames) is { } frame)
        {
            shown.Add(frame);
            motion.Advance(1d / 60d);
        }

        // Every frame in order from the start's still art; a refresh landing on a frame's edge may hold it one refresh more.
        Assert.Equal(-1, shown[0]);
        Assert.All(shown.Zip(shown.Skip(1)), step => Assert.InRange(step.Second - step.First, 0, 1));
        Assert.InRange(shown[^1], frames - 1, frames);
        Assert.All(shown.GroupBy(f => f), held => Assert.InRange(held.Count(), 1, refreshes + 1));
        Assert.True(duration / (frames + 1) <= (refreshes / 60d) + 1e-9, $"{strip}'s frame lasts {duration / (frames + 1):F4} s");
    }

    [Fact]
    public void ATurnedPage_CarriesTheCardsLaidIntoIt()
    {
        // A page turned a quarter clockwise about (0, 0): a card whose middle stands at (10, 0) lands at (0, 10), turned with it.
        var card = new BoardLayers { Revs = 0.1f, Pivot = (10f, 0f) };
        var page = new BoardLayers { Revs = 0.25f };
        page.AddPage(card, 0f);
        var board = new BoardLayers();
        board.AddPage(page, 0f);

        var laid = board.Overlays[^1];
        Assert.Equal(0.35f, laid.Revs, 5);
        Assert.Equal(0f, laid.Pivot.X + laid.Shift.X, 4);
        Assert.Equal(10f, laid.Pivot.Y + laid.Shift.Y, 4);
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
        static BoardPanel Flown(LogbookMotion motion, CSVM.Session.Career.Port moored, CSVM.Session.Career.Port? picked)
        {
            var layers = new BoardLayers();
            CareerChartPage.Sheets.Compose(layers, moored, picked, motion);
            Assert.Empty(layers.Strokes);
            return Assert.Single(layers.Overlays, o => o.Pictures.Count > 0);
        }

        Assert.Empty(Flown(new LogbookMotion(0d), moored, null).Strokes);

        // At rest the route still runs, its dashes where a march of 0 puts them.
        var still = Flown(new LogbookMotion(LogbookMotion.Settled), moored, picked).Strokes;
        Assert.NotEmpty(still);

        // Half a second in, the dashes stand that share of a run further on. A 3 px march moves every dash 3 px toward the port.
        Assert.Equal(0.5 / LogbookMotion.MarchTime * LogbookMotion.MarchRun, new LogbookMotion(0.5).March, 3);
        var moved = Flown(new LogbookMotion(3d / LogbookMotion.MarchRun * LogbookMotion.MarchTime), moored, picked).Strokes;
        var (to, from) = (CareerChartPage.Sheets.PinAt(picked), CareerChartPage.Sheets.PinAt(moored));
        float Along(BoardStroke s) => ((s.X1 - from.X) * (to.X - from.X)) + ((s.Y1 - from.Y) * (to.Y - from.Y));
        float length = MathF.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)));
        Assert.InRange((Along(moved[0]) - Along(still[0])) / length, 2.9f, 3.1f);
    }

    [Fact]
    public void AnArrival_AsksForComposesUntilItsLastMotionWasDrawnLanded_AndTheLoopsAskForNone()
    {
        var motion = new LogbookMotion(null);
        motion.Arrive(LogbookArrival.Unroll);
        float Compose() => MathF.Min(motion.Unroll, motion.Progress(LogbookArrival.Unroll, LogbookMotion.StampDelay, LogbookMotion.StampTime));

        // The last compose asked for shows both motions at their ends, and the clock runs on without asking again.
        int composes = 1;
        float shown = Compose();
        while (motion.Advance(1d / 60d))
        {
            Assert.InRange(++composes, 0, 600);
            shown = Compose();
        }

        Assert.Equal(1f, shown);
        Assert.InRange(motion.Since, LogbookMotion.StampDelay + LogbookMotion.StampTime, LogbookMotion.StampDelay + LogbookMotion.StampTime + 0.1);
        float march = motion.March;
        Assert.False(motion.Advance(1d / 60d));
        Assert.True(motion.March > march);

        // An arrival no motion plays on is composed once.
        motion.Arrive(LogbookArrival.None);
        Assert.True(motion.Advance(1d / 60d));
        Assert.False(motion.Advance(1d / 60d));
    }

    [Fact]
    public void AMovingPanel_IsDrawnAnewAtItsClock_AndKeepsThePlaceItsPageGaveIt()
    {
        float at = 1f;
        var page = new BoardLayers { Shift = (5f, 0f), Fade = 0.5f };
        page.AddMoving(now => now.Fills.Add(new BoardFill(at, 0f, 1f, 1f, 0, 0, 0)));
        var board = new BoardLayers();
        board.AddPage(page, 0f);

        at = 2f;
        var laid = board.Overlays[^1];
        Assert.Equal(1f, Assert.Single(laid.Fills).X);
        var moved = laid.Reposed();
        Assert.Equal(2f, Assert.Single(moved.Fills).X);
        Assert.Equal((laid.Shift, laid.Fade), (moved.Shift, moved.Fade));
        Assert.Equal(((5f, 0f), 0.5f), (moved.Shift, moved.Fade));

        // A panel that stands still is its own next pose.
        Assert.Same(board.Overlays[0], board.Overlays[0].Reposed());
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
