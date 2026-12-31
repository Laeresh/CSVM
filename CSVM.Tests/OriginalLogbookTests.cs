using System;
using System.IO;
using System.Linq;
using CSVM.Bindings;
using CSVM.Display;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's 16:9 logbook, the CAREER door's screens. A started gang lands on the Chart tab of a
/// 1067-wide board. The ten tabs are cursor rows, and a click, LB and RB change the highlighted tab. Back closes a
/// spread, then the career.</summary>
public class OriginalLogbookTests
{
    // The rocket the armourer's chit tests stock, a rack of 4 on their drafts.
    private const string ChitRocket = "wep_06";

    [Fact]
    public void AStartedGang_LandsOnTheChartTab_OfAWideBoard()
    {
        var shell = Bridge(out _);

        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.Equal(0, shell.Logbook!.Tab);
        Assert.Equal(BoardFit.WideWidth, shell.Compose().AuthoredWidth);
        var tabs = shell.Rows.Take(10).ToList();
        Assert.Equal(Enumerable.Range(0, 10).Select(OriginalLogbookScreen.TabKey), tabs.Select(r => r.Key));
        Assert.Equal(new[] { "CHART", "CONTRACTS", "HANGAR", "CREW", "MARKET", "AIRCRAFT", "ZEPPELIN", "STANDING", "LEDGER", "TIMELINE" },
            tabs.Select(r => r.Label));
        Assert.All(tabs, r => Assert.True(r.Enabled && r.X + r.Width <= BoardFit.WideWidth));
        Assert.Equal(0, Highlighted(shell));
    }

    [Fact]
    public void TheChart_KeepsTheLogShut_AndATab_OpensTheLog()
    {
        var shell = Bridge(out _);
        Assert.DoesNotContain(shell.Rows, r => r.Key == OriginalLogbookScreen.LogCoverKey);

        // Every tab past the Chart has its spread now; the Aircraft tab stands for them.
        Press(shell, OriginalLogbookScreen.TabKey(5));

        Assert.Equal(OriginalScreen.CareerAircraft, shell.Screen);
        Assert.Contains(shell.Rows, r => r.Key == OriginalLogbookScreen.LogCoverKey && r.Covers);
        var board = shell.Compose();
        Assert.Contains(board.Overlays.SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("page_right.png.bin", StringComparison.Ordinal));
    }

    [Fact]
    public void APressWhileTheLogFlies_ActsOnThePageArriving()
    {
        var shell = Bridge(out _);
        var motion = shell.Logbook!.Motion;
        motion.Pin = null;
        shell.Compose();

        // A tab opened: the cover flies to the centre over the coming veil and the spread waits, its rows already live.
        Press(shell, OriginalLogbookScreen.TabKey(1));
        shell.Compose();
        shell.Logbook.Advance(0.1);
        var flying = shell.Compose();
        Assert.DoesNotContain(flying.Overlays.SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("page_right.png.bin", StringComparison.Ordinal));
        var cover = flying.Overlays.SelectMany(o => o.Pictures).Single(p => p.Art.Name.EndsWith("cover.png.bin", StringComparison.Ordinal));
        Assert.InRange(cover.Width, 174f, 560f);
        Assert.Contains(shell.Rows, r => r.Key == OriginalLogbookScreen.LogCoverKey);

        // Back mid-flight is the spread's: the log flies home to the Chart, whose closed log already opens the spread again.
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        shell.Compose();
        shell.Logbook.Advance(0.1);
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("cover.png.bin", StringComparison.Ordinal) && p.Width > 174f);
        Press(shell, OriginalLogbookScreen.ClosedLogKey);
        Assert.Equal(OriginalScreen.CareerContracts, shell.Screen);

        // Landed, the spread shows.
        shell.Compose();
        shell.Logbook.Advance(1.0);
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("page_right.png.bin", StringComparison.Ordinal));
    }

    [Fact]
    public void TheLog_OpensOnItsSpine_ItsPlateWordsRiding_AndEachPagesTextShowsAsTheCoverClearsIt()
    {
        var shell = Bridge(out _);
        var motion = shell.Logbook!.Motion;
        shell.Compose();

        // Early in the opening the cover's plate faces up and carries its words, grown and narrowed with the plate.
        double early = LogbookMotion.FlightTime + (0.3 * LogbookMotion.SwingTime);
        motion.Pin = early;
        Press(shell, OriginalLogbookScreen.TabKey(1));
        Assert.InRange(LogbookMotion.Posed(LogbookMotion.Frame(0.3f, LogbookMotion.OpenFrames), LogbookMotion.OpenFrames, LogbookMotion.EaseSwing), 0f, 0.3f);
        var board = shell.Compose();
        int strip = Overlay(board, o => o.Pictures.Any(p => Named(p, "log_open")));
        var words = Assert.Single(board.Overlays.Skip(strip + 1), o => o.Lines.Any(l => l.Text == "FLIGHT LOG"));
        Assert.InRange(words.Scale, 0.3f, 1f);
        Assert.DoesNotContain("CONTRACT BOARD", Text(board));

        // Half way the cover has swung off the right page, whose text shows; the left page's waits under the cover's landing.
        motion.Pin = LogbookMotion.FlightTime + (LogbookMotion.SwingTime / 2d);
        board = shell.Compose();
        var strip2 = Assert.Single(Pictures(board), p => Named(p, "log_open"));
        Assert.Equal(LogbookMotion.Frame(0.5f, LogbookMotion.OpenFrames) * 910f, strip2.Crop!.Value.X);
        Assert.DoesNotContain(Pictures(board), p => Named(p, "page_left"));
        Assert.Contains("THE JOB", Text(board));
        Assert.DoesNotContain("CONTRACT BOARD", Text(board));

        // Landed, and under the settled pin, the spread shows whole with its writing.
        motion.Pin = LogbookMotion.FlightTime + LogbookMotion.SwingTime;
        board = shell.Compose();
        Assert.DoesNotContain(Pictures(board), p => Named(p, "log_open"));
        Assert.Contains("CONTRACT BOARD", Text(board));
        motion.Pin = LogbookMotion.Settled;
        Assert.Contains(Pictures(shell.Compose()), p => Named(p, "page_left"));
    }

    [Fact]
    public void TheArtAMotionFirstDrawsPartWay_IsWarmedWhileTheCareerShows()
    {
        // Decoded on the frame that first drew it, the opening's strip stalled that frame about 80 ms (F61).
        var shell = Bridge(out _);
        var motion = shell.Logbook!.Motion;
        motion.Pin = LogbookMotion.Settled;
        var seen = Pictures(shell.Compose()).Select(p => p.Art.Name).ToHashSet();
        var warmed = OriginalLogbookScreen.WarmArt.ToHashSet();
        void Drawn(params double[] pins)
        {
            foreach (double pin in pins)
            {
                motion.Pin = pin;
                // A file's art only: a live capture such as the leaf's writing is rendered, not decoded.
                var fresh = Pictures(shell.Compose()).Where(p => p.Art.Library == BoardArtLibrary.Loose).Select(p => p.Art.Name).Where(n => seen.Add(n)).ToHashSet();
                Assert.Subset(warmed, fresh);
            }
        }

        // The opening, then a leaf's turn: everything first drawn after the flight's start is warmed.
        Press(shell, OriginalLogbookScreen.TabKey(1));
        Drawn(LogbookMotion.FlightTime, LogbookMotion.FlightTime + (LogbookMotion.SwingTime / 2d), LogbookMotion.FlightTime + LogbookMotion.SwingTime);
        Press(shell, OriginalLogbookScreen.TabKey(3));
        Drawn(LogbookMotion.TurnTime / 2d);
        Assert.Contains(CareerLogbookChrome.ArtPath("log_open"), seen);
        Assert.Contains(CareerLogbookChrome.ArtPath("leaf_turn"), seen);

        // The clipboard's sheet turning up.
        var check = Checked(out _);
        check.Logbook!.Motion.Pin = LogbookMotion.FlipTime / 2d;
        Press(check, CareerSortieFlightCheck.PilotKeyPrefix + "1");
        Assert.Contains(Pictures(check.Compose()), p => Named(p, "sheet_flip") && warmed.Contains(p.Art.Name));
    }

    [Theory]
    [InlineData("bridge")]
    [InlineData("chart")]
    [InlineData("event")]
    [InlineData("contracts")]
    [InlineData("hangar")]
    [InlineData("refit")]
    [InlineData("crew")]
    [InlineData("zeppelin")]
    [InlineData("ledger")]
    [InlineData("briefing")]
    [InlineData("briefing-sites")]
    [InlineData("briefing-waypoints")]
    [InlineData("flight-check")]
    [InlineData("debrief")]
    [InlineData("debrief-sites")]
    [InlineData("salvage")]
    [InlineData("legends-act")]
    public void OnceTheArrivalHasLanded_NoComposeIsAsked_AndThePanelsOnTheClockAloneShowWhatOneWouldDraw(string aid)
    {
        var shell = Shell(out _);
        var logbook = shell.Logbook!;
        Assert.True(logbook.Pose(CareerPoseAid.Aid + ":" + aid));
        logbook.Motion.Pin = null;
        var board = shell.Compose();
        int composes = 1;
        while (logbook.Advance(1d / 60d))
        {
            Assert.InRange(++composes, 0, 600);
            board = shell.Compose();
        }

        // The clock runs on over the standing board. A compose now would draw the still panels as they stand and each moving one
        // as it poses itself, so asking for none loses nothing.
        Assert.False(logbook.Advance(0.7));
        var stood = board.Panels().ToList();
        var now = shell.Compose().Panels().ToList();
        Assert.Equal(now.Select(p => p.Repose != null), stood.Select(p => p.Repose != null));
        foreach (var (was, fresh) in stood.Zip(now))
        {
            Assert.Equal((fresh.Revs, fresh.Pivot, fresh.Scale, fresh.Shift, fresh.Fade, fresh.Linear), (was.Revs, was.Pivot, was.Scale, was.Shift, was.Fade, was.Linear));
            Assert.Equal(fresh.InDrawOrder(), was.Reposed().InDrawOrder());
        }

        // The zeppelin bobs in every one of them, so the loops do move.
        Assert.Contains(stood, p => p.Repose != null && !p.InDrawOrder().SequenceEqual(p.Reposed().InDrawOrder()));
    }

    [Fact]
    public void ALeaf_TurnsForwardOrBack_ByTabOrder_ThePageItLandsOnKeepingItsText_AndThePageItUncoversShowingTheNew()
    {
        var shell = Bridge(out _);
        var motion = shell.Logbook!.Motion;
        Press(shell, OriginalLogbookScreen.TabKey(1));
        Assert.DoesNotContain(Pictures(shell.Compose()), p => Named(p, "leaf_turn"));

        // To a tab right of the last the leaf turns forward. The left page keeps the Contracts board until the leaf lands there,
        // and the right page it has uncovered shows the Crew spread's recruits.
        motion.Pin = LogbookMotion.TurnTime / 2d;
        Press(shell, OriginalLogbookScreen.TabKey(3));
        var board = shell.Compose();
        var forward = Assert.Single(Pictures(board), p => Named(p, "leaf_turn"));
        Assert.Equal((LogbookArrival.Turn, false), (motion.Arrival, motion.Backward));
        Assert.Equal(LogbookMotion.Frame(0.5f, LogbookMotion.TurnFrames) * 812f, forward.Crop!.Value.X);
        var text = Text(board);
        Assert.Contains("CONTRACT BOARD", text);
        Assert.Contains("RECRUITS", text);
        Assert.DoesNotContain("THE JOB", text);
        Assert.DoesNotContain(text, l => l.StartsWith("THE CREW", StringComparison.Ordinal));
        Assert.True(Overlay(board, o => o.Pictures.Any(p => Named(p, "leaf_turn"))) > Overlay(board, o => o.Lines.Any(l => l.Text == "RECRUITS")));

        // To one left of it the leaf turns back, its strip run backward: the right page keeps the Crew's recruits.
        motion.Pin = LogbookMotion.TurnTime / 3d;
        Press(shell, OriginalLogbookScreen.TabKey(2));
        board = shell.Compose();
        var back = Assert.Single(Pictures(board), p => Named(p, "leaf_turn"));
        Assert.Equal((LogbookArrival.Turn, true), (motion.Arrival, motion.Backward));
        Assert.Equal(LogbookMotion.Frame(2f / 3f, LogbookMotion.TurnFrames) * 812f, back.Crop!.Value.X);
        Assert.Contains("RECRUITS", Text(board));
        Assert.DoesNotContain(Text(board), l => l.StartsWith("THE CREW", StringComparison.Ordinal));

        motion.Pin = LogbookMotion.TurnTime;
        board = shell.Compose();
        Assert.DoesNotContain(Pictures(board), p => Named(p, "leaf_turn"));
        Assert.DoesNotContain("RECRUITS", Text(board));
    }

    [Fact]
    public void ATurningLeaf_CarriesBothItsFacesWriting_CapturedOncePerTurn()
    {
        var shell = Bridge(out _);
        var logbook = shell.Logbook!;
        Press(shell, OriginalLogbookScreen.TabKey(1));
        shell.Compose();
        Assert.Null(logbook.LeafFaces);

        // Its faces are the Contracts spread's right page, which it lifts, and the Crew's left, which it lands as.
        logbook.Motion.Pin = LogbookMotion.TurnTime / 2d;
        Press(shell, OriginalLogbookScreen.TabKey(3));
        var board = shell.Compose();
        var faces = logbook.LeafFaces!;
        var written = faces.Overlays.SelectMany(o => o.Lines).Select(l => l.Text).ToList();
        Assert.Contains("THE JOB", written);
        Assert.Contains(written, l => l.StartsWith("THE CREW", StringComparison.Ordinal));
        Assert.Contains(Pictures(board), p => p.Art.Name == OriginalLogbookScreen.LeafFacesName);

        // Composed again mid-turn, it keeps the one capture; a settled spread drops it.
        shell.Compose();
        Assert.Same(faces, logbook.LeafFaces);
        logbook.Motion.Pin = LogbookMotion.Settled;
        Assert.DoesNotContain(Pictures(shell.Compose()), p => p.Art.Name == OriginalLogbookScreen.LeafFacesName);
    }

    [Fact]
    public void TheClipboardsTopSheet_TurnsUpOverTheClip_StaysThere_AndTurnsBackDownOverTheSheetUnderIt()
    {
        var shell = Checked(out _);
        var motion = shell.Logbook!.Motion;
        shell.Compose();
        Assert.DoesNotContain(Pictures(shell.Compose()), p => Named(p, "sheet_flip"));

        // Lifting a seat's pilot list turns the roster up over the clip. While it is still nearly flat its writing rides it.
        motion.Pin = 0.3 * LogbookMotion.FlipTime;
        Press(shell, CareerSortieFlightCheck.PilotKeyPrefix + "1");
        Assert.InRange(LogbookMotion.Frame(0.3f, LogbookMotion.FlipFrames), 0, 8);
        var board = shell.Compose();
        Assert.True(Overlay(board, o => o.Lines.Any(l => l.Text == "FLIGHT ROSTER")) > Overlay(board, o => o.Pictures.Any(p => Named(p, "sheet_flip"))));

        // Once it lifts, the list's writing lies under it, uncovered as it goes.
        motion.Pin = LogbookMotion.FlipTime / 2d;
        board = shell.Compose();
        Assert.Equal((LogbookArrival.Flip, false), (motion.Arrival, motion.Backward));
        int flip = Overlay(board, o => o.Pictures.Any(p => Named(p, "sheet_flip")));
        Assert.True(flip > Overlay(board, o => o.Lines.Any(l => l.Text.StartsWith("WINGMAN 1", StringComparison.Ordinal))));
        Assert.Equal(LogbookMotion.Frame(0.5f, LogbookMotion.FlipFrames) * 457f,
            board.Overlays[flip].Pictures.Single(p => Named(p, "sheet_flip")).Crop!.Value.X);
        Assert.True(Overlay(board, o => o.Pictures.Any(p => Named(p, "clipboard_clip")) && !o.Pictures.Any(p => Named(p, "clipboard"))) > flip);

        // At rest the roster stays turned up over the clip, under it: the strip's last frame.
        motion.Pin = LogbookMotion.Settled;
        var rest = Assert.Single(Pictures(shell.Compose()), p => Named(p, "sheet_flip"));
        Assert.Equal(LogbookMotion.FlipFrames * 457f, rest.Crop!.Value.X);

        // Back drops it: the roster turns down over the list, whose writing stays until the roster covers it. The roster's own
        // writing lies under the list's paper until it lands.
        motion.Pin = LogbookMotion.FlipTime / 2d;
        shell.Step(new MenuCommands { Back = true });
        board = shell.Compose();
        Assert.Equal((LogbookArrival.Flip, true), (motion.Arrival, motion.Backward));
        flip = Overlay(board, o => o.Pictures.Any(p => Named(p, "sheet_flip")));
        int list = Overlay(board, o => o.Lines.Any(l => l.Text.StartsWith("WINGMAN 1", StringComparison.Ordinal)));
        int paper = Overlay(board, o => o.Pictures.Any(p => Named(p, "sheet_blank")) && !o.Pictures.Any(p => Named(p, "clipboard")));
        Assert.True(Overlay(board, o => o.Lines.Any(l => l.Text == "FLIGHT ROSTER")) < paper && paper < list && list < flip);

        // Nearly flat as it lands, the roster carries its own writing again.
        motion.Pin = 0.7 * LogbookMotion.FlipTime;
        Assert.InRange(LogbookMotion.Frame(0.3f, LogbookMotion.FlipFrames), 0, 8);
        board = shell.Compose();
        Assert.True(board.Overlays.ToList().FindLastIndex(o => o.Lines.Any(l => l.Text == "FLIGHT ROSTER")) > Overlay(board, o => o.Pictures.Any(p => Named(p, "sheet_flip"))));

        motion.Pin = LogbookMotion.Settled;
        Assert.DoesNotContain(Pictures(shell.Compose()), p => Named(p, "sheet_flip"));
    }

    [Fact]
    public void TheDebriefsReport_TurnsUpOverItsSalvage_WhileTheClipboardStays()
    {
        var shell = Shell(out _);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":debrief"));
        var motion = shell.Logbook.Motion;
        shell.Compose();
        motion.Pin = LogbookMotion.FlipTime / 2d;

        Press(shell, CareerSortieDebrief.ContinueKey);
        var board = shell.Compose();
        Assert.Equal((LogbookArrival.Flip, false), (motion.Arrival, motion.Backward));
        Assert.Contains(Pictures(board), p => Named(p, "sheet_flip"));
        Assert.All(board.Overlays.Where(o => o.Pictures.Any(p => Named(p, "clipboard"))), o => Assert.Equal(default, o.Shift));

        Press(shell, CareerSortiePage.Key("DEBRIEF"));
        shell.Compose();
        Assert.Equal((LogbookArrival.Flip, true), (motion.Arrival, motion.Backward));
    }
    [Fact]
    public void AClick_ChangesTheHighlightedTab()
    {
        var shell = Bridge(out _);

        Press(shell, OriginalLogbookScreen.TabKey(5));

        Assert.Equal(OriginalScreen.CareerAircraft, shell.Screen);
        Assert.Equal(5, Highlighted(shell));
        Assert.Equal(OriginalLogbookScreen.TabKey(5), shell.FocusedKey);
    }

    [Fact]
    public void PreviousAndNextTab_StepAlongTheRail_AndWrapRoundItsEnds()
    {
        var shell = Bridge(out _);

        Assert.Contains(OriginalCues.Click, shell.Step(new MenuCommands { PreviousTab = true }).Cues);
        Assert.Equal(OriginalScreen.CareerTimeline, shell.Screen);
        Assert.Equal(9, Highlighted(shell));
        shell.Step(new MenuCommands { NextTab = true });
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.Equal(0, Highlighted(shell));
        for (int tab = 1; tab < 10; tab++)
        {
            Assert.Contains(OriginalCues.Click, shell.Step(new MenuCommands { NextTab = true }).Cues);
            Assert.Equal(tab, Highlighted(shell));
            Assert.Equal(OriginalLogbookScreen.TabKey(tab), shell.FocusedKey);
        }

        Assert.Equal(OriginalScreen.CareerTimeline, shell.Screen);
        shell.Step(new MenuCommands { NextTab = true });
        Assert.Equal(0, Highlighted(shell));
        Assert.Equal(OriginalLogbookScreen.TabKey(0), shell.FocusedKey);

        shell.Step(new MenuCommands { PreviousTab = true });
        shell.Step(new MenuCommands { PreviousTab = true });
        Assert.Equal(OriginalScreen.CareerLedger, shell.Screen);
        Assert.Equal(8, Highlighted(shell));
    }

    [Fact]
    public void TheRail_NamesTheTabCommands_AtItsEnds_OnTheSeatsDevice()
    {
        var shell = Bridge(out _);
        var plates = shell.Rows.Take(10).ToList();
        float first = plates[0].X, last = plates[9].X + plates[9].Width;
        var map = DefaultBindings.MapFor(InputContext.Menu, MenuInput.SeatPads);

        // A pad seat: LB left of the first plate, RB right of the last.
        shell.Hints = Seat(map, DeviceSide.Pad);
        var rail = RailHints(shell);
        Assert.Equal(2, rail.Count);
        Assert.Contains(rail, l => Names(l, ControlKind.Button, (int)Godot.JoyButton.LeftShoulder) && l.X < first);
        Assert.Contains(rail, l => Names(l, ControlKind.Button, (int)Godot.JoyButton.RightShoulder) && l.X >= last);
        Assert.Equal(plates, shell.Rows.Take(10));

        // A keyboard seat: its keys' words, nothing of the pad's.
        shell.Hints = Seat(map, DeviceSide.Keyboard);
        rail = RailHints(shell);
        Assert.Equal(2, rail.Count);
        Assert.Contains(rail, l => l.Text == "Pageup" && l.Glyph == null && l.X + l.Width <= first);
        Assert.Contains(rail, l => l.Text == "Pagedown" && l.Glyph == null && l.X >= last);

        // A seat with neither bound, on either device: nothing.
        foreach (var side in new[] { DeviceSide.Pad, DeviceSide.Keyboard })
        {
            shell.Hints = Seat(Unbound(map), side);
            Assert.Empty(RailHints(shell));
        }
    }

    [Fact]
    public void TheMarketsFilterTabs_NameTheFilterCommands_EitherSide_OnTheSeatsDevice()
    {
        var shell = Bridge(out _);
        Press(shell, OriginalLogbookScreen.TabKey(4));
        var tabs = shell.Rows.Where(r => r.Key.StartsWith(CareerMarketSpread.FilterPrefix, StringComparison.Ordinal)).ToList();
        float first = tabs[0].X, last = tabs[^1].X + tabs[^1].Width;
        var map = DefaultBindings.MapFor(InputContext.Menu, MenuInput.SeatPads);

        shell.Hints = Seat(map, DeviceSide.Pad);
        var hints = FilterHints(shell, tabs[0]);
        Assert.Equal(2, hints.Count);
        Assert.Contains(hints, l => Names(l, ControlKind.Axis, (int)Godot.JoyAxis.TriggerLeft) && l.X < first);
        Assert.Contains(hints, l => Names(l, ControlKind.Axis, (int)Godot.JoyAxis.TriggerRight) && l.X >= last);

        // The shipped keyboard binds no filter key, so a keyboard seat sees none, and a key it binds shows as words.
        shell.Hints = Seat(map, DeviceSide.Keyboard);
        Assert.Empty(FilterHints(shell, tabs[0]));
        var keyed = map.Clone();
        keyed.Add(InputAction.MenuNextFilter, new Binding(DeviceId.Keyboard, BindingControl.Key((int)Godot.Key.Period)));
        shell.Hints = Seat(keyed, DeviceSide.Keyboard);
        Assert.Contains(FilterHints(shell, tabs[0]), l => l.Text == "." && l.Glyph == null && l.X >= last);

        shell.Hints = Seat(Unbound(map), DeviceSide.Pad);
        Assert.Empty(FilterHints(shell, tabs[0]));
    }

    [Fact]
    public void TheTabs_AreCursorRows()
    {
        var shell = Bridge(out _);
        Assert.Equal(OriginalLogbookScreen.TabKey(0), shell.FocusedKey);

        shell.Step(new MenuCommands { MoveX = 1 });
        shell.Step(new MenuCommands { MoveX = 1 });
        Assert.Equal(OriginalLogbookScreen.TabKey(2), shell.FocusedKey);
        Assert.Equal(0, Highlighted(shell));

        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(OriginalScreen.CareerHangar, shell.Screen);
        Assert.Equal(2, Highlighted(shell));
    }

    [Fact]
    public void Back_ClosesASpreadOntoTheChart_ThenAsks_AndOkPutsTheLogBackOnTheShelf()
    {
        var shell = Bridge(out var career);
        var back = new MenuCommands { Back = true };
        foreach (int tab in new[] { 1, 7, 9 })
        {
            Press(shell, OriginalLogbookScreen.TabKey(tab));
            shell.Step(back);
            Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
            Assert.Null(shell.Dialog);
        }

        // B on the Chart asks; B again, or Cancel, stays on the Chart with the gang open.
        shell.Step(back);
        Assert.Equal("Close the log of Rusty Gulls?", shell.Dialog!.Message);
        shell.Step(back);
        Assert.Null(shell.Dialog);
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        shell.Step(back);
        Press(shell, OriginalShell.DialogNoKey);
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.NotNull(career.Current);

        // OK closes the log onto the roster shelf, the cursor on its spine; B there leaves the career.
        shell.Step(back);
        Press(shell, OriginalShell.DialogYesKey);
        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);
        Assert.Null(career.Current);
        Assert.Equal(GangKey(career, "Rusty Gulls"), shell.FocusedKey);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerRosterShelf.OpenKey);
        shell.Step(back);
        Assert.Equal(OriginalScreen.TopLevel, shell.Screen);
    }

    [Fact]
    public void AMessageBox_StandsCentredOverTheWideBoard_AndAnswersThere()
    {
        var narrow = Shell(out _);
        narrow.ShowNotice("A notice.");
        narrow.Compose();
        var wide = Bridge(out _);
        wide.Compose();
        wide.ShowNotice("A notice.");
        var board = wide.Compose();

        float shift = (BoardFit.WideWidth - BoardFit.AuthoredWidth) / 2f;
        var ok = Row(wide, OriginalShell.DialogOkKey);
        Assert.Equal(Row(narrow, OriginalShell.DialogOkKey).X + shift, ok.X);
        Assert.Contains(board.Overlays.SelectMany(o => o.Lines), l => l.Text == "A notice." && l.X > shift);

        Press(wide, OriginalShell.DialogOkKey);
        Assert.Null(wide.Dialog);
        Assert.Equal(OriginalScreen.CareerBridge, wide.Screen);
    }

    [Fact]
    public void TheChart_LaysTheWideSheetBelowTheRail()
    {
        var board = Bridge(out _).Compose();
        var chart = CareerChartPage.Chart;

        // One sheet: the map and its paper, below the rail and inside the table.
        var sheet = Assert.Single(board.Backdrop.Where(p => p.Art.Name.StartsWith("res://data/career_map_", StringComparison.Ordinal)));
        Assert.Equal(CSVM.UI.Campaign.CareerSortieDraft.ChartArt, sheet.Art.Name);
        Assert.True(sheet.Y >= CareerLogbookChrome.RailHeight && sheet.Y + sheet.Height <= BoardFit.AuthoredHeight, $"{sheet.Y}+{sheet.Height}");
        Assert.True(sheet.X >= 0f && sheet.X + sheet.Width <= 1066f, $"{sheet.X}+{sheet.Width}");

        // Every port, Kapuai too, stands on the one sheet, clear of its edges, with a tag's width beside it.
        foreach (var port in CareerPorts.All)
        {
            Assert.Equal(chart, CareerChartPage.Sheets.WindowOf(port));
            var (x, y) = CareerChartPage.Sheets.PinAt(port);
            Assert.True(y - chart.Y >= 40f && chart.Y + chart.Height - y >= 40f, $"{port.Name} at {y}");
            Assert.True(Math.Max(x - chart.X, chart.X + chart.Width - x) >= 250f && Math.Min(x - chart.X, chart.X + chart.Width - x) >= 40f, $"{port.Name} at {x}");
            Assert.Contains(board.Panels().SelectMany(p => p.Fills), f => !f.Border && f.Height >= 6f && f.X <= x && x <= f.X + f.Width && f.Y <= y && y <= f.Y + f.Height);
        }

        // A degree of longitude is three quarters of one of latitude.
        double lon = chart.Width / (chart.East - chart.West), lat = chart.Height / (chart.North - chart.South);
        Assert.InRange(lon / lat, 0.745, 0.755);
    }

    [Fact]
    public void TheChart_NamesItsPortsInTheChartSerif_AndLaysTheCitiesOverTheNames()
    {
        var board = Bridge(out _).Compose();
        (float X, float Y) Pin(string id) => CareerChartPage.Sheets.PinAt(CareerPorts.All.First(p => p.Id == id));
        BoardLine Named(string text) => Assert.Single(board.InDrawOrder().OfType<BoardLine>(), l => l.Text == text);
        float Middle(BoardLine line) => line.X + (line.Width / 2f);

        // Each name once, bold, in the chart's own serif.
        foreach (string text in new[] { "KAPUAI", "NEAH BAY", "LOS ANGELES", "SKY HAVEN", "MANHATTAN" })
        {
            var line = Named(text);
            Assert.True(line.Bold && line.Face == LanguiFace.Chart(bold: true), text);
        }

        // Under its pin, west or east of it, or between two pins.
        Assert.True(Named("KAPUAI").Y > Pin("kapuai").Y);
        Assert.Equal(Pin("kapuai").X, Middle(Named("KAPUAI")), 1);
        Assert.True(Middle(Named("NEAH BAY")) < Pin("neah-bay").X - 30f, $"{Middle(Named("NEAH BAY"))}");
        Assert.True(Named("SKY HAVEN").X > Pin("sky-haven").X + 6f, $"{Named("SKY HAVEN").X}");
        float between = Named("LOS ANGELES").Y + (Named("LOS ANGELES").Size / 2f);
        Assert.InRange(between, Pin("hollywood").Y, Pin("catalina").Y);

        // The cities are a page over the names.
        var order = board.InDrawOrder().ToList();
        int name = order.FindLastIndex(s => s is BoardLine { Text: "MANHATTAN" });
        int city = order.FindIndex(s => s is BoardFill { R: 160, G: 20, B: 20 });
        Assert.True(name < city, $"name {name}, city {city}");
    }

    [Fact]
    public void ASpread_LaysTheChartsSheetUnderTheLog_DimmedByItsVeil()
    {
        var shell = Bridge(out _);
        Press(shell, OriginalLogbookScreen.TabKey(3));
        Assert.Equal(OriginalScreen.CareerCrew, shell.Screen);
        var order = shell.Compose().InDrawOrder().ToList();
        int sheet = order.FindIndex(s => s is BoardPicture p && p.Art.Name == CSVM.UI.Campaign.CareerSortieDraft.ChartArt);
        int veil = order.FindIndex(s => s is BoardFill { R: 26, G: 15, B: 8, Opacity: 0.5f });
        int page = order.FindIndex(s => s is BoardPicture p && p.Art.Name.EndsWith("page_left.png.bin", StringComparison.Ordinal));
        Assert.True(sheet >= 0 && sheet < veil && veil < page, $"sheet {sheet}, veil {veil}, page {page}");
    }

    [Fact]
    public void ASpread_LaysTheChartsNotesAroundTheLog_AndNoneOfTheirTextOverIt()
    {
        var shell = Bridge(out var career);
        Press(shell, OriginalLogbookScreen.TabKey(3));
        var order = shell.Compose().InDrawOrder().ToList();
        int veil = order.FindIndex(s => s is BoardFill { R: 26, G: 15, B: 8, Opacity: 0.5f });
        var chart = new[] { "STANDING ORDERS", "COMING EVENTS", "FLIGHT LOG" }.Concat(CareerChartContent.Orders(career.Current!)).ToList();

        // The telegram's heading starts left of the log, under the veil; the closed log's plate is written too.
        var under = order.Take(veil).OfType<BoardLine>().ToList();
        Assert.Contains(under, l => l.Text == "STANDING ORDERS" && l.X < CareerLogbookChrome.LogX);
        Assert.Contains(under, l => l.Text == "FLIGHT LOG");

        // From the veil on, the log and its spread: no chart text is written over them.
        Assert.DoesNotContain(order.Skip(veil).OfType<BoardLine>(), l => chart.Contains(l.Text));
    }

    [Fact]
    public void ASpread_ListsNoRowOfTheChart_SoAPressBesideTheLogClosesTheSpreadOntoTheChart()
    {
        var shell = Bridge(out var career);
        Press(shell, OriginalLogbookScreen.TabKey(3));
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerChartPage.PortRowPrefix, StringComparison.Ordinal)
            || r.Key is CareerChartPage.TravelKey or CareerChartPage.ComingKey or OriginalLogbookScreen.ClosedLogKey
                or CareerBridgePage.WaitKey or CareerBridgePage.SkipKey or CareerBridgePage.EventSortieKey);

        // A press on the telegram left of the log, or on the closed log's part right of it, presses nothing of the chart's.
        // It closes the spread onto the Chart.
        foreach (var (x, y) in new[] { (60f, 120f), (1000f, 500f) })
        {
            Press(shell, OriginalLogbookScreen.TabKey(3));
            Click(shell, x, y);
            Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
            Assert.DoesNotContain(shell.Rows, r => r.Key == CareerChartPage.TravelKey);
            Assert.NotNull(career.Current);
        }
    }

    [Fact]
    public void AClickOffTheLog_PutsASheetAwayFirst_ThenClosesTheSpread_ButOnItsPaperOrOnTheChartLeavesNothing()
    {
        var shell = Bridge(out var career);
        var log = CareerLogbookChrome.LogCover(OriginalLogbookScreen.LogCoverKey);
        var (paperX, paperY) = (log.X + 8f, log.Y + (log.Height / 2f));
        const float OffX = 60f, OffY = 120f;

        // On the Chart a click on no row stays on the Chart, the career open.
        Assert.Equal(-1, OriginalRow.HitTest(shell.Rows, 4f, 4f));
        Click(shell, 4f, 4f);
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.NotNull(career.Current);

        // A click on the paper beside every row keeps the spread.
        Press(shell, OriginalLogbookScreen.TabKey(3));
        Assert.True(log.Contains(paperX, paperY) && !log.Contains(OffX, OffY));
        Assert.Equal(-1, OriginalRow.HitTest(shell.Rows, paperX, paperY));
        Click(shell, paperX, paperY);
        Assert.Equal(OriginalScreen.CareerCrew, shell.Screen);

        // With a personnel file open, the first click off the log puts the file away and the second closes the spread.
        Press(shell, CareerCrewSpread.MemberRowPrefix + "0");
        Assert.Contains("PERSONNEL FILE", Lines(shell));
        Click(shell, OffX, OffY);
        Assert.Equal(OriginalScreen.CareerCrew, shell.Screen);
        Assert.DoesNotContain("PERSONNEL FILE", Lines(shell));
        Click(shell, OffX, OffY);
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
    }

    [Fact]
    public void TheHub_PicksAPortOnItsPin_AndTravelOnItsTagSavesTheArrival()
    {
        var shell = Bridge(out var career);
        var pins = shell.Rows.Where(r => r.Key.StartsWith(CareerChartPage.PortRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(CareerPorts.All.Select(p => p.Name), pins.Select(r => r.Label));
        Assert.All(pins.Zip(CareerPorts.All), pin => Assert.True(pin.First.Contains(CareerChartPage.Sheets.PinAt(pin.Second).X, CareerChartPage.Sheets.PinAt(pin.Second).Y)));
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerChartPage.TravelKey);

        // The moored port's tag refuses TRAVEL and says why.
        Press(shell, CareerChartPage.PortRowPrefix + "0");
        Assert.False(Row(shell, CareerChartPage.TravelKey).Enabled);
        Assert.Contains("Already moored here", Lines(shell));

        Press(shell, CareerChartPage.PortRowPrefix + PortIndex("hollywood"));
        var travel = Row(shell, CareerChartPage.TravelKey);
        var (tx, ty) = CareerChartPage.TagAt(CareerPorts.Of("hollywood")!);
        Assert.True(travel.Enabled);
        Assert.True(travel.X >= tx && travel.Y >= ty && travel.X + travel.Width <= tx + CareerChartPage.TagWidth && travel.Y + travel.Height <= ty + CareerChartPage.TagHeight);
        Assert.Contains("6 days, fuel $1,200", Lines(shell));

        Press(shell, CareerChartPage.TravelKey);

        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.Equal(("hollywood", 6), (career.Current!.Voyage.Moored.Id, career.Current.Day));
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerChartPage.TravelKey);
        Assert.Contains("Moored at Hollywood", Lines(shell));
        Assert.Contains("6 days passed on the way", Lines(shell));
        Assert.Contains("Fuel paid $1,200", Lines(shell));
        bool raided = career.Current.Jobs.PendingDefence != null;
        Assert.True(career.Open(career.Current.Name));
        Assert.Equal(("hollywood", 6, raided), (career.Current!.Voyage.Moored.Id, career.Current.Day, career.Current.Jobs.PendingDefence != null));
    }

    [Fact]
    public void AVoyage_GlidesTheZeppelinWhileTheRailsDaysTick_TheCareerArrivedAtOnce_AndAPressLandsIt()
    {
        var shell = Bridge(out var career);
        var motion = shell.Logbook!.Motion;
        var from = career.Current!.Voyage.Moored;
        var to = CareerPorts.Of("hollywood")!;
        shell.Compose();
        motion.Pin = LogbookMotion.VoyageTime(CareerTravel.Km(from, to)) / 2d;
        Press(shell, CareerChartPage.PortRowPrefix + PortIndex("hollywood"));
        Press(shell, CareerChartPage.TravelKey);

        // Halfway the zeppelin flies nose first between the two moorings and the rail reads the voyage's middle day.
        // The moored note waits for the landing.
        Assert.Equal(("hollywood", 6), (career.Current.Voyage.Moored.Id, career.Current.Day));
        var zeppelin = Assert.Single(Pictures(shell.Compose()), p => p.Art.Name.Contains("NW-m1wv_icon", StringComparison.Ordinal));
        var (a, b) = (CareerChartPage.Sheets.Lifted(from), CareerChartPage.Sheets.Lifted(to));
        Assert.InRange(zeppelin.X, Math.Min(a.X, b.X) + 1f, Math.Max(a.X, b.X) - 1f);
        Assert.Equal(MathF.Atan2(b.X - a.X, a.Y - b.Y) / MathF.Tau, zeppelin.Revs, 4);
        Assert.Contains("Day 3, week 1", Lines(shell));
        Assert.DoesNotContain("Moored at Hollywood", Lines(shell));

        // A press lands it: the rail reads the arrival's day, the zeppelin stands moored and the note is laid.
        shell.Step(new MenuCommands { Accept = true });
        Assert.Contains("Day 6, week 1", Lines(shell));
        Assert.Contains("Moored at Hollywood", Lines(shell));
        zeppelin = Assert.Single(Pictures(shell.Compose()), p => p.Art.Name.Contains("NW-m1wv_icon", StringComparison.Ordinal));
        Assert.Equal(CareerChartPage.Sheets.Lifted(to).X, zeppelin.X);
    }

    [Fact]
    public void APad_WalksTheChartsPorts_ToTheNearestPinThatWay_AndAOpensItsPin()
    {
        var shell = Bridge(out _);
        string Port(string id) => CareerChartPage.PortRowPrefix + PortIndex(id);
        void Walk(int x, int y, string to)
        {
            shell.Step(new MenuCommands { MoveX = x, MoveY = y, OnPad = true });
            Assert.Equal(Port(to), shell.FocusedKey);
        }

        // B on Hollywood's open pin leaves the cursor on Hollywood.
        Press(shell, Port("hollywood"));
        shell.Step(new MenuCommands { Back = true, OnPad = true });
        Assert.Equal(Port("hollywood"), shell.FocusedKey);

        // East along the coast and across: Barstow beside Hollywood, then Sky Haven, Amarillo, Bluefield and Manhattan, and back
        // west. Barstow's pin stands nudged north-east, so Sky Haven is its nearer east. North of Amarillo is Sky Haven, and
        // south of Sky Haven, Amarillo. South of Hollywood is Catalina, west of it Waimea.
        Walk(1, 0, "barstow");
        Walk(1, 0, "sky-haven");
        Walk(1, 0, "amarillo");
        Walk(1, 0, "bluefield");
        Walk(1, 0, "manhattan");
        Walk(-1, 0, "bluefield");
        Walk(-1, 0, "amarillo");
        Walk(0, -1, "sky-haven");
        Walk(0, 1, "amarillo");
        Assert.Equal(PortIndex("hollywood"), CareerChartPage.Toward(int.Parse(PortIndex("barstow"), System.Globalization.CultureInfo.InvariantCulture), 0, 1)
            ?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(PortIndex("catalina"), CareerChartPage.Toward(int.Parse(PortIndex("hollywood"), System.Globalization.CultureInfo.InvariantCulture), 0, 1)
            ?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(PortIndex("waimea"), CareerChartPage.Toward(int.Parse(PortIndex("hollywood"), System.Globalization.CultureInfo.InvariantCulture), -1, 0)
            ?.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // No port lies east of Manhattan, so that press is the spatial walk's and leaves the ports.
        Assert.Null(CareerChartPage.Toward(int.Parse(PortIndex("manhattan"), System.Globalization.CultureInfo.InvariantCulture), 1, 0));

        // A opens the pin with TRAVEL under the cursor; A again travels.
        shell.Step(new MenuCommands { Accept = true, OnPad = true });
        Assert.Equal(CareerChartPage.TravelKey, shell.FocusedKey);
        Assert.Contains("Amarillo", Lines(shell));
    }

    [Fact]
    public void TheTravelPin_ClosesOnB_AndOnAClickOffThePorts_ButTheCareerStaysOpen()
    {
        var shell = Bridge(out var career);
        string hollywood = CareerChartPage.PortRowPrefix + PortIndex("hollywood");

        // B (Esc on the keyboard) closes the pin onto its port.
        Press(shell, hollywood);
        Assert.Contains(shell.Rows, r => r.Key == CareerChartPage.TravelKey);
        shell.Step(new MenuCommands { Back = true });
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerChartPage.TravelKey);
        Assert.Equal(hollywood, shell.FocusedKey);
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);

        // A click on the open sea, on no row, closes it too; so does a press on another row of the chart.
        Press(shell, hollywood);
        Assert.Equal(-1, OriginalRow.HitTest(shell.Rows, 300f, 150f));
        Click(shell, 300f, 150f);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerChartPage.TravelKey);
        Press(shell, hollywood);
        Press(shell, CareerChartPage.ComingKey);
        Press(shell, OriginalLogbookScreen.TabKey(0));
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerChartPage.TravelKey);

        // With no pin open, B asks before closing the log (F69).
        Assert.NotNull(career.Current);
        shell.Step(new MenuCommands { Back = true });
        Assert.NotNull(shell.Dialog);
        Assert.NotNull(career.Current);
    }

    [Fact]
    public void APortsTag_DrawsASkullPerThreatPoint_ACraneAtAShipyard_AndCountsItsDays()
    {
        var tunes = new CareerTunes
        {
            ThreatFloors = new System.Collections.Generic.Dictionary<CareerRegion, int>
            {
                [CareerRegion.Hawaii] = 1, [CareerRegion.Northwest] = 1, [CareerRegion.Hollywood] = 5, [CareerRegion.Colorado] = 2, [CareerRegion.Manhattan] = 3,
            },
        };
        var state = CareerState.New("Tag Gang", 7, new[] { new CustomPlaneDef { Name = "Tagger", Airframe = 5, Engine = 1 } }, tunes);
        var (hollywood, neahBay) = (CareerPorts.Of("hollywood")!, CareerPorts.Of("neah-bay")!);
        Assert.Equal((5, true), CareerMapContent.Marks(state, hollywood));
        Assert.Equal((1, false), CareerMapContent.Marks(state, neahBay));

        // The name, the marks' blank line, then the trip; no region line and no threat floor in words.
        foreach (var port in CareerPorts.All)
        {
            var lines = CareerMapContent.PortTag(state, port);
            Assert.Equal((port.Name, CareerMapContent.MarksLine), (lines[0], lines[1]));
            Assert.DoesNotContain(lines, l => l.StartsWith("Region", StringComparison.Ordinal) || l.Contains("Threat", StringComparison.Ordinal)
                || l.Contains("shipyard", StringComparison.Ordinal) || l.Contains("day(s)", StringComparison.Ordinal));
        }

        // A one-day trip reads "1 day", a three-day trip "3 days", from the first mooring that has one.
        foreach (int days in new[] { 1, 3 })
        {
            var port = CareerPorts.All.Select(from => state.Voyage.MoorAt(from.Id) ? CareerPorts.All.FirstOrDefault(p => state.Voyage.TripQuote(p.Id).Days == days) : null)
                .First(p => p != null)!;
            var trip = state.Voyage.TripQuote(port.Id);
            Assert.Equal(days == 1 ? "1 day, fuel " + CareerWords.Money(trip.Fuel) : "3 days, fuel " + CareerWords.Money(trip.Fuel), CareerMapContent.PortTag(state, port)[2]);
        }

        Assert.Equal(("1 day", "3 days"), (CareerWords.Days(1), CareerWords.Days(3)));
    }

    [Fact]
    public void ThePortsTagOnTheChart_DrawsItsMarksInInk_OnTheTurnedCard()
    {
        var shell = Bridge(out var career);
        Press(shell, CareerChartPage.PortRowPrefix + PortIndex("hollywood"));
        var tag = Assert.Single(shell.Compose().Overlays, o => o.Pictures.Any(p => p.Art.Name.EndsWith("string_tag.png.bin", StringComparison.Ordinal)));
        var alone = new BoardLayers();
        var (skulls, crane) = CareerMapContent.Marks(career.Current!, CareerPorts.Of("hollywood")!);
        Assert.Equal((2, true), (skulls, crane));
        CareerChartPage.ComposeMarks(alone, 0f, 0f, skulls, crane);
        static bool Marked(BoardStroke s) => (s.R, s.G, s.B) is (40, 28, 20) or (255, 230, 170);
        Assert.Equal(alone.Strokes.Count, tag.Strokes.Count(Marked));
        Assert.NotEqual(0f, tag.Revs);

        // One skull fewer draws fewer strokes, and no crane fewer still.
        var fewer = new BoardLayers();
        CareerChartPage.ComposeMarks(fewer, 0f, 0f, 1, false);
        Assert.True(fewer.Strokes.Count < alone.Strokes.Count);
    }

    [Fact]
    public void AVoyagesGlide_GrowsWithItsDistance_BetweenItsBounds()
    {
        Assert.Equal(LogbookMotion.VoyageShortest, LogbookMotion.VoyageTime(0d));
        Assert.True(LogbookMotion.VoyageTime(2000d) > LogbookMotion.VoyageTime(1000d));
        Assert.Equal(LogbookMotion.VoyageLongest, LogbookMotion.VoyageTime(100000d));
    }

    [Fact]
    public void TheHub_WaitsSkipsAndAnswersThroughTheBridgesRows()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;

        Press(shell, CareerBridgePage.WaitKey);
        Assert.Equal(1, state.Day);
        Assert.Equal("SKIP TO PAYDAY (6 DAYS)", Row(shell, CareerBridgePage.SkipKey).Label);
        Press(shell, CareerBridgePage.SkipKey);
        Assert.Equal(7, state.Day);
        Assert.True(career.Open(state.Name));
        Assert.Equal(7, career.Current!.Day);

        // A waiting event greys WAIT, names itself on the skip and stands as the box once pressed.
        state = career.Current;
        state.Jobs.PendingEvent = new PendingEvent(CareerEvents.DebtWarning, state.Day);
        state.Jobs.MissedInstalment = 400;
        Assert.False(Row(shell, CareerBridgePage.WaitKey).Enabled);
        Assert.Equal("ANSWER THE EVENT", Row(shell, CareerBridgePage.SkipKey).Label);
        Assert.Contains("An event waits on the bridge.", Lines(shell));
        Press(shell, CareerBridgePage.SkipKey);
        Assert.NotNull(shell.Dialog);
        Press(shell, OriginalShell.DialogYesKey);
        Assert.Null(state.Jobs.PendingEvent);

        // A pending event sortie gets its plaque; the box stands again on coming back to the chart.
        state.Jobs.PendingEventSortie = EventSortieKind.MerchantDefence;
        Assert.Equal("FLY THE EVENT: MERCHANT DEFENCE", Row(shell, CareerBridgePage.EventSortieKey).Label);
        state.Jobs.PendingEvent = new PendingEvent(CareerEvents.DebtWarning, state.Day);
        Press(shell, OriginalLogbookScreen.TabKey(3));
        Assert.Null(shell.Dialog);
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.NotNull(shell.Dialog);
    }

    [Fact]
    public void TheChart_OffersNoScuttle_AndTheRosterScuttlesThePickedGangOnly_AfterAsking()
    {
        var shell = Bridge(out var career);
        Assert.DoesNotContain(shell.Rows, r => r.Label == "SCUTTLE");
        shell.Step(new MenuCommands { Back = true });
        Press(shell, OriginalShell.DialogYesKey);
        StartGang(shell, "Black Kestrels");
        shell.Step(new MenuCommands { Back = true });
        Press(shell, OriginalShell.DialogYesKey);

        // No log is picked yet, so neither OPEN nor SCUTTLE stands.
        Assert.DoesNotContain(shell.Rows, r => r.Key is CareerRosterShelf.OpenKey or CareerRosterShelf.ScuttleKey);
        Press(shell, GangKey(career, "Black Kestrels"));
        Press(shell, CareerRosterShelf.ScuttleKey);
        Assert.Equal("Scuttle Black Kestrels? The gang and its save are gone for good.", shell.Dialog!.Message);
        Press(shell, OriginalShell.DialogNoKey);
        Assert.Equal(2, career.Careers.Count);
        Press(shell, CareerRosterShelf.ScuttleKey);
        Press(shell, OriginalShell.DialogYesKey);

        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);
        Assert.Null(career.Current);
        Assert.Equal(new[] { "Rusty Gulls" }, career.Careers);
        Assert.Equal(new[] { CareerRosterPage.GangRowPrefix + "0", CareerRosterShelf.BlankKey }, shell.Rows.Select(r => r.Key));
    }

    [Fact]
    public void TheRoster_PicksALogOnAPress_APressOffItOrBackPutsItBack_AndOpenOpensIt()
    {
        var shell = Shell(out var career);
        Assert.True(career.Start("Black Kestrels"));
        Assert.True(career.Start("Rusty Gulls"));
        career.Close();
        Press(shell, OriginalShell.CareerKey);

        Press(shell, GangKey(career, "Rusty Gulls"));
        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);
        Assert.Null(career.Current);
        Assert.Equal("RUSTY GULLS", OpenLogHeading(shell));
        Assert.Equal(CareerRosterShelf.OpenKey, shell.FocusedKey);

        // A press on the log's paper keeps it open; a press off it, on the table or a spine behind the veil, puts it back.
        var log = Row(shell, CareerRosterShelf.OpenLogKey);
        Click(shell, log.X + 30f, log.Y + log.Height - 20f);
        Assert.Contains(shell.Rows, r => r.Key == CareerRosterShelf.OpenKey);
        Click(shell, 4f, 4f);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerRosterShelf.OpenKey);
        Assert.Equal(GangKey(career, "Rusty Gulls"), shell.FocusedKey);
        Press(shell, GangKey(career, "Rusty Gulls"));
        Click(shell, CareerRosterShelf.SpineX(0, 3) + 4f, CareerRosterShelf.SpineY + 4f);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerRosterShelf.OpenKey);
        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);

        // Back (B) puts it back too, and a second Back leaves the career.
        Press(shell, GangKey(career, "Black Kestrels"));
        Assert.Equal("BLACK KESTRELS", OpenLogHeading(shell));
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerRosterShelf.OpenKey);

        // OPEN opens the picked gang onto the Chart; coming back, no log lies open.
        Press(shell, GangKey(career, "Black Kestrels"));
        Press(shell, CareerRosterShelf.OpenKey);
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.Equal(0, shell.Logbook!.Tab);
        Assert.Equal("Black Kestrels", career.Current!.Name);
        shell.Step(new MenuCommands { Back = true });
        Press(shell, OriginalShell.DialogYesKey);
        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerRosterShelf.OpenKey);
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.TopLevel, shell.Screen);
    }

    [Fact]
    public void TheOpenLog_IsTheCareerLogbooksOpenLog_Smaller()
    {
        var shell = Shell(out var career);
        Assert.True(career.Start("Rusty Gulls"));
        career.Close();
        Press(shell, OriginalShell.CareerKey);
        Press(shell, GangKey(career, "Rusty Gulls"));

        var log = Row(shell, CareerRosterShelf.OpenLogKey);
        float career16x9 = 2f * CareerLogbookChrome.LogHalf / CareerLogbookChrome.LogHeight;
        Assert.InRange(log.Width - (career16x9 * log.Height), -1f, 1f);
        Assert.True(log.X >= 0f && log.X + log.Width <= BoardFit.WideWidth && log.Y >= 0f && log.Y + log.Height <= BoardFit.AuthoredHeight);
        var (left, right) = CareerLogbookChrome.OpenPages(log.X, log.Y, log.Width / 2f, log.Height);
        Assert.InRange((left.Width / left.Height) - (CareerLogbookChrome.PageWidth / CareerLogbookChrome.PageHeight), -0.01f, 0.01f);
        Assert.Equal(left.Width, right.Width);
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("page_right.png.bin", StringComparison.Ordinal));
    }

    [Fact]
    public void ThePickedLog_ShowsTheSavesFigures_AndWhatsNext()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var before = DateTime.Now.AddSeconds(-2);
        Assert.True(career.Wait());
        var after = DateTime.Now.AddSeconds(2);
        shell.Step(new MenuCommands { Back = true });
        Press(shell, OriginalShell.DialogYesKey);

        // Last saved is the save file's write time: the save holds no time of its own.
        var saved = career.Peek("Rusty Gulls")!.Value.Saved;
        Assert.InRange(saved, before, after);
        Press(shell, GangKey(career, "Rusty Gulls"));

        var summary = CareerRosterContent.Summary(career.Peek("Rusty Gulls")!.Value.State, saved);
        Assert.Equal(new[]
        {
            "Last saved " + saved.ToString("d MMM yyyy, HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            "Day 1, week 1",
            "Cash " + CareerWords.Money(state.Ledger.Cash),
            "Planes " + state.Planes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "Crew " + state.Hands.Crew.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
        }, summary);
        var lines = Lines(shell);
        Assert.All(summary, l => Assert.Contains(l, lines));
        Assert.Contains("WHAT'S NEXT", lines);

        // With no contract taken, what's next is the Chart's first coming event; with one, its two telegram lines.
        var read = career.Peek("Rusty Gulls")!.Value.State;
        Assert.Equal(new[] { CareerChartContent.Coming(read)[0] }, CareerRosterContent.Next(read));
        Assert.Equal("Next payday: day 7", CareerRosterContent.Next(read)[0]);
        Assert.Contains("Next payday: day 7", lines);
        Assert.True(career.Open("Rusty Gulls") && career.Accept(career.Current!.Voyage.Board.Offers[0].Id));
        career.Close();
        var taken = career.Peek("Rusty Gulls")!.Value.State;
        Assert.Equal(CareerChartContent.Orders(taken).Take(2), CareerRosterContent.Next(taken));
        Assert.StartsWith("Contract: ", CareerRosterContent.Next(taken)[0]);
        Assert.Null(career.Current);
    }

    [Fact]
    public void TheRoster_StandsTheGangsSpinesOnTheBareWideTable_TheBlankLogOpensOnItsNameBox_AndStartOrEnterStartsTheGang()
    {
        var shell = Shell(out var career);
        Press(shell, OriginalShell.CareerKey);
        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);
        var board = shell.Compose();
        Assert.Equal(BoardFit.WideWidth, board.AuthoredWidth);
        Assert.DoesNotContain(board.Pictures, p => p.Art.Name.EndsWith("rail.png.bin", StringComparison.Ordinal));
        Assert.Equal(new[] { CareerRosterShelf.BlankKey }, shell.Rows.Select(r => r.Key));

        // The blank book opens on its name box, which takes typing and an erase; Enter with no name starts nothing.
        Press(shell, CareerRosterShelf.BlankKey);
        Assert.Equal(CareerRosterPage.NameKey, shell.FocusedKey);
        // START stands inside the open log at the right page's foot, greyed until the name is allowed; no hint is written.
        var start = Row(shell, CareerRosterPage.StartKey);
        var log = Row(shell, CareerRosterShelf.OpenLogKey);
        Assert.False(start.Enabled);
        Assert.True(start.X > log.X + (log.Width / 2f) && start.X + start.Width < log.X + log.Width && start.Y + start.Height < log.Y + log.Height);
        Assert.Contains("A NEW GANG", Lines(shell));
        Assert.DoesNotContain("Enter starts the gang.", Lines(shell));
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);
        Assert.Empty(career.Careers);
        Press(shell, CareerRosterPage.NameKey);
        Assert.True(shell.CapturingText);
        shell.Step(new MenuCommands { Typed = "Rusty Gullz" });
        shell.Step(new MenuCommands { Erase = true });
        shell.Step(new MenuCommands { Typed = "s" });
        Assert.Equal("Rusty Gulls", Row(shell, CareerRosterPage.NameKey).Label);
        Assert.True(Row(shell, CareerRosterPage.StartKey).Enabled);
        Press(shell, CareerRosterPage.StartKey);
        Assert.Equal(OriginalScreen.CareerCaptain, shell.Screen);
        Assert.Empty(career.Careers);
        Press(shell, CareerCaptainPage.RandomKey);
        Press(shell, CareerCaptainPage.StartKey);
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.Equal(new[] { "Rusty Gulls" }, career.Careers);

        // A taken name is refused in red under the box, and Enter starts nothing.
        shell.Step(new MenuCommands { Back = true });
        Press(shell, OriginalShell.DialogYesKey);
        Assert.DoesNotContain(shell.Rows, r => r.Key is CareerRosterShelf.OpenKey or CareerRosterPage.NameKey);
        Press(shell, CareerRosterShelf.BlankKey);
        Press(shell, CareerRosterPage.NameKey);
        shell.Step(new MenuCommands { Typed = "Rusty Gulls" });
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Lines),
            l => l.Text == CareerRosterContent.Refusal(career, "Rusty Gulls") && l.Colour == CareerLogbookChrome.Alarm);
        Assert.False(Row(shell, CareerRosterPage.StartKey).Enabled);
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);
        Assert.Single(career.Careers);

        // Back puts the blank log back, its spine showing the name typed so far; the saved spine stands left of it.
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(CareerRosterShelf.BlankKey, shell.FocusedKey);
        Assert.Contains("RUSTY GULLS", Lines(shell));
        var spine = Row(shell, CareerRosterPage.GangRowPrefix + "0");
        Assert.Equal("Rusty Gulls", spine.Label);
        Assert.True(spine.X + spine.Width < Row(shell, CareerRosterShelf.BlankKey).X && spine.X > 0f);
    }

    [Fact]
    public void TheBlankLog_StepsTheNewGangsOptions_IronmanGreysSecondChances_AndStartPassesThem()
    {
        var shell = Shell(out var career);
        Press(shell, OriginalShell.CareerKey);
        Press(shell, CareerRosterShelf.BlankKey);

        // The defaults stand picked, each option a row of two arrows on the right page.
        Assert.Equal(new[] { "Region: Hawaii", "Position: Debt-ridden", "Economy: Standard", "Pilot death: on", "Second chances: on", "Ironman: off" },
            Enumerable.Range(0, CareerRosterContent.OptionRows).Select(i => CareerRosterContent.OptionLine(CareerOptions.Default, i)));
        var log = Row(shell, CareerRosterShelf.OpenLogKey);
        var lines = Lines(shell);
        for (int i = 0; i < CareerRosterContent.OptionRows; i++)
        {
            string n = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var (less, more) = (Row(shell, CareerRosterPage.LessPrefix + n), Row(shell, CareerRosterPage.MorePrefix + n));
            Assert.True(less.Enabled && more.Enabled && less.X > log.X + (log.Width / 2f) && less.X + less.Width < more.X);
            Assert.True(more.Y + more.Height < Row(shell, CareerRosterPage.StartKey).Y);
            Assert.Contains(CareerRosterContent.OptionLine(CareerOptions.Default, i), lines);
        }

        // Each row steps and wraps; a switch flips either way.
        Press(shell, CareerRosterPage.LessPrefix + "0");
        Assert.Contains("Region: Manhattan", Lines(shell));
        Press(shell, CareerRosterPage.MorePrefix + "0");
        Press(shell, CareerRosterPage.MorePrefix + "0");
        Press(shell, CareerRosterPage.MorePrefix + "1");
        Press(shell, CareerRosterPage.MorePrefix + "2");
        Press(shell, CareerRosterPage.LessPrefix + "3");
        Press(shell, CareerRosterPage.MorePrefix + "4");
        Assert.Contains("Second chances: off", Lines(shell));
        Press(shell, CareerRosterPage.LessPrefix + "4");
        Assert.All(new[] { "Region: Northwest", "Position: Privateer", "Economy: Harsh", "Pilot death: off", "Second chances: on" }, l => Assert.Contains(l, Lines(shell)));

        // Ironman turns second chances off and greys its row; Ironman off gives them back.
        Press(shell, CareerRosterPage.MorePrefix + "5");
        Assert.Contains("Ironman: on", Lines(shell));
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Lines), l => l.Text == "Second chances: off" && l.Colour == CareerLogbookChrome.Faded);
        Assert.False(Row(shell, CareerRosterPage.LessPrefix + "4").Enabled || Row(shell, CareerRosterPage.MorePrefix + "4").Enabled);
        Press(shell, CareerRosterPage.LessPrefix + "5");
        Assert.Contains("Second chances: on", Lines(shell));
        Assert.True(Row(shell, CareerRosterPage.MorePrefix + "4").Enabled);
        Press(shell, CareerRosterPage.MorePrefix + "5");

        // START starts the gang on the picks, and the roster opens on the defaults again.
        Press(shell, CareerRosterPage.NameKey);
        shell.Step(new MenuCommands { Typed = "Rusty Gulls" });
        Press(shell, CareerRosterPage.StartKey);
        Press(shell, CareerCaptainPage.RandomKey);
        Press(shell, CareerCaptainPage.StartKey);
        Assert.Equal(new CareerOptions(CareerRegion.Northwest, StartingPosition.Privateer, CareerEconomy.Harsh, PilotDeath: false, Ironman: true), career.Current!.Options);
        shell.Step(new MenuCommands { Back = true });
        Press(shell, OriginalShell.DialogYesKey);
        Press(shell, CareerRosterShelf.BlankKey);
        Assert.Contains("Region: Hawaii", Lines(shell));
        Assert.Contains("Ironman: off", Lines(shell));
    }

    [Fact]
    public void TheCaptainPage_OnTheController_AsksFiveQuestions_PlacesFourPoints_AndItsStartSavesTheGang()
    {
        var shell = Captain(out var career, out var store);
        Assert.Equal(CareerCaptainPage.AnswerPrefix + "0", shell.FocusedKey);
        Assert.False(Row(shell, CareerCaptainPage.StartKey).Enabled);
        Assert.NotEmpty(Row(shell, CareerCaptainPage.FirstKey).Label);
        Assert.NotEmpty(Row(shell, CareerCaptainPage.LastKey).Label);

        // Drawn, the article's sentences take a press, and the cursor stays where it was.
        Article(shell).Light((_, _) => 20f);
        Assert.Contains(shell.Rows, r => r.Key == CareerCaptainPage.SentencePrefix + "0");
        Assert.Equal(CareerCaptainPage.AnswerPrefix + "0", shell.FocusedKey);

        // Down to the second answer, which prints lit before it is picked, and Accept goes on to the next question.
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.Equal(CareerCaptainPage.AnswerPrefix + "1", shell.FocusedKey);
        var print = Article(shell);
        Assert.Equal(1, print.Lit!.Value.Entry);
        Assert.Contains("harbour", print.Entries[1], StringComparison.Ordinal);
        shell.Step(new MenuCommands { Accept = true });
        Assert.Contains("QUESTION 2 OF 5", Lines(shell));
        Assert.Contains("harbour", Article(shell).Entries[1], StringComparison.Ordinal);
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(CareerCaptainPage.AnswerPrefix + "0", shell.FocusedKey);
            shell.Step(new MenuCommands { Accept = true });
        }

        // The stats follow. The answers gave Constitution 4 of the 6 a stat may start at, so two points more shut it.
        Assert.Equal(CareerCaptainPage.StatUpPrefix + "0", shell.FocusedKey);
        Assert.Contains("Points to place: 4", Lines(shell));
        Assert.False(Row(shell, CareerCaptainPage.StatDownPrefix + "0").Enabled);
        shell.Step(new MenuCommands { Accept = true });
        shell.Step(new MenuCommands { Accept = true });
        Assert.False(Row(shell, CareerCaptainPage.StatUpPrefix + "0").Enabled);

        // The cursor goes on to the next stat, and a point taken back leaves it beside where it was.
        Assert.Equal(CareerCaptainPage.StatUpPrefix + "1", shell.FocusedKey);
        shell.Step(new MenuCommands { Accept = true });
        ((IOriginalScreenHost)shell).FocusKey(CareerCaptainPage.StatDownPrefix + "1");
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(CareerCaptainPage.StatUpPrefix + "1", shell.FocusedKey);
        shell.Step(new MenuCommands { Accept = true });
        Assert.False(Row(shell, CareerCaptainPage.StartKey).Enabled);
        shell.Step(new MenuCommands { Accept = true });

        // The last point lands on START, which writes the save.
        Assert.Equal(CareerCaptainPage.StartKey, shell.FocusedKey);
        Assert.Empty(career.Careers);
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        var captain = store.Load("Rusty Gulls")!.OwnCaptain!;
        Assert.Equal(new[] { "harbour", "mail", "unpaid", "hero", "debts" }, Enum.GetValues<CaptainQuestion>().Select(q => captain.Answers[q]));
        Assert.Equal(captain.Name, career.Current!.Hands.Captain.Name);
        Assert.Equal(new[] { 6, 4, 1, 2, 3, 2 }, Enum.GetValues<PilotSkill>().Select(s => store.Load("Rusty Gulls")!.Hands.Captain[s]));
    }

    [Fact]
    public void TheCaptainsPoints_ComeBackWhereAnAnswerFillsTheStat_AndRandomPlacesThemAll()
    {
        var shell = Captain(out var career, out _);

        // The mine, the militia and the friend give Dead eye 4, and the menace the fifth. Two points on 4 are one too many then.
        foreach (string answer in new[] { "3", "2", "3", "1", "0" })
        {
            Press(shell, CareerCaptainPage.AnswerPrefix + answer);
        }

        Assert.Contains("Points to place: 4", Lines(shell));
        Press(shell, CareerCaptainPage.StatUpPrefix + "2");
        Assert.False(Row(shell, CareerCaptainPage.StatUpPrefix + "2").Enabled);
        Press(shell, CareerCaptainPage.StatDownPrefix + "2");
        Press(shell, CareerCaptainPage.QuestionBackKey);
        Press(shell, CareerCaptainPage.QuestionBackKey);
        Press(shell, CareerCaptainPage.AnswerPrefix + "0");
        Press(shell, CareerCaptainPage.QuestionOnKey);
        Press(shell, CareerCaptainPage.StatUpPrefix + "2");
        Press(shell, CareerCaptainPage.StatUpPrefix + "2");
        Assert.Contains("Points to place: 2", Lines(shell));
        Press(shell, CareerCaptainPage.QuestionBackKey);
        Press(shell, CareerCaptainPage.QuestionBackKey);
        Press(shell, CareerCaptainPage.AnswerPrefix + "1");
        Press(shell, CareerCaptainPage.QuestionOnKey);
        Assert.Contains("Points to place: 3", Lines(shell));

        // By pad the cursor stays on RANDOM, which leaves nothing to place.
        ((IOriginalScreenHost)shell).FocusKey(CareerCaptainPage.RandomKey);
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(CareerCaptainPage.RandomKey, shell.FocusedKey);
        Assert.Contains("Points to place: 0", Lines(shell));
        Press(shell, CareerCaptainPage.StartKey);
        var captain = career.Current!.Hands.Captain;
        Assert.Equal(18, Enum.GetValues<PilotSkill>().Sum(s => captain[s]));
    }

    [Fact]
    public void TheCaptainsFile_RaisesTheirStats_AndEditNeverMovesThem()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        int Rating(PilotSkill skill) => career.Current!.Hands.Captain[skill];
        string Raise(PilotSkill skill) => CareerCrewPage.RaiseRowPrefix + (int)skill;
        Press(shell, OriginalLogbookScreen.TabKey(3));
        Press(shell, CareerCrewSpread.MemberRowPrefix + "0");
        Assert.False(Row(shell, Raise(PilotSkill.SixthSense)).Enabled);
        state.Hands.Captain.StatPoints = 1;
        int before = Rating(PilotSkill.SixthSense);
        Press(shell, Raise(PilotSkill.SixthSense));
        Assert.Equal((before + 1, 0), (Rating(PilotSkill.SixthSense), career.Current!.Hands.Captain.StatPoints));

        // The tag says what the stat does in the player's hands. A pilot's says it of a guest, after what the pilot does with it.
        foreach (var skill in Enum.GetValues<PilotSkill>())
        {
            ((IOriginalScreenHost)shell).FocusKey(CareerCrewSpread.FileSkillKey(skill));
            AssertTagLinesWhole(shell, CareerCrewContent.CaptainTip((int)skill));
        }

        Assert.EndsWith(CareerCrewContent.PlayerTip(5), CareerCrewContent.SkillTip(5)[2], StringComparison.Ordinal);

        // Other answers change the article alone, and the page shows the stats without arrows.
        Press(shell, CareerCrewSpread.EditKey);
        for (int i = 0; i < 5; i++)
        {
            Press(shell, CareerCaptainPage.AnswerPrefix + "0");
        }

        Press(shell, CareerCaptainPage.QuestionOnKey);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerCaptainPage.StatUpPrefix, StringComparison.Ordinal));
        Assert.DoesNotContain(Lines(shell), l => l.StartsWith("Points to place", StringComparison.Ordinal));
        var stats = Enum.GetValues<PilotSkill>().Select(Rating).ToArray();
        Press(shell, CareerCaptainPage.RandomKey);
        Press(shell, CareerCaptainPage.StartKey);
        Assert.Equal(stats, Enum.GetValues<PilotSkill>().Select(Rating));

        // A guest's copy shows them, and raises nothing.
        career.Current!.Hands.Captain.StatPoints = 1;
        Assert.True(career.Follow(CareerStore.Serialize(career.Current!, _ => null)));
        Assert.Equal(stats, Enum.GetValues<PilotSkill>().Select(Rating));
        Assert.False(Row(shell, Raise(PilotSkill.SixthSense)).Enabled);
    }

    [Fact]
    public void TheCaptainPage_TakesTypedNamesAndWords_AndNeedsAName()
    {
        var shell = Captain(out var career, out _);
        Press(shell, CareerCaptainPage.RandomKey);
        Assert.Contains("SKILLS", Lines(shell));
        Assert.True(Row(shell, CareerCaptainPage.StartKey).Enabled);
        foreach (string box in new[] { CareerCaptainPage.FirstKey, CareerCaptainPage.CallKey, CareerCaptainPage.LastKey })
        {
            Press(shell, box);
            Assert.True(shell.CapturingText);
            for (int i = 0; i < OwnCaptain.MaxLast; i++)
            {
                shell.Step(new MenuCommands { Erase = true });
            }
        }

        // A question gone back to shows its picked answer marked, and another pick replaces the sentence.
        for (int i = 0; i < 5; i++)
        {
            Press(shell, CareerCaptainPage.QuestionBackKey);
        }

        foreach (var (answer, word) in new[] { ("0", "farm"), ("1", "harbour") })
        {
            Press(shell, CareerCaptainPage.AnswerPrefix + answer);
            Press(shell, CareerCaptainPage.QuestionBackKey);
            var row = Row(shell, CareerCaptainPage.AnswerPrefix + answer);
            Assert.Single(shell.Compose().Overlays.SelectMany(o => o.Fills), f => (f.X, f.Y, f.R, f.G, f.B) == (row.X, row.Y, 230, 212, 154));
            Assert.Contains(word, Article(shell).Entries[1], StringComparison.Ordinal);
        }

        for (int i = 0; i < 4; i++)
        {
            Press(shell, CareerCaptainPage.QuestionOnKey);
        }

        // Nobody without a name starts, and the page still draws. A name is cut to its box, and Enter goes down the card.
        Assert.False(Row(shell, CareerCaptainPage.StartKey).Enabled);
        Assert.StartsWith("... has taken", Article(shell).Entries[0], StringComparison.Ordinal);
        Press(shell, CareerCaptainPage.FirstKey);
        shell.Step(new MenuCommands { Typed = "J\u00f6rg-Maximilian" });
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(CareerCaptainPage.CallKey, shell.FocusedKey);
        Press(shell, CareerCaptainPage.PronounPrefix + "2");
        Press(shell, CareerCaptainPage.WordsKey);
        shell.Step(new MenuCommands { Typed = "Mind the {gang}." });
        Assert.Contains("\"Mind the {gang}.\"", Article(shell).Entries[5], StringComparison.Ordinal);

        // Enter goes on to the stats. Picking an answer drops the player's own words.
        ((IOriginalScreenHost)shell).FocusKey(CareerCaptainPage.WordsKey);
        PlaceRest(shell);
        Press(shell, CareerCaptainPage.QuestionBackKey);
        Press(shell, CareerCaptainPage.AnswerPrefix + "2");
        Press(shell, CareerCaptainPage.QuestionBackKey);
        Assert.Empty(Row(shell, CareerCaptainPage.WordsKey).Label);
        Press(shell, CareerCaptainPage.StartKey);
        Assert.Equal(("J\u00f6rg-Maximil", CaptainPronoun.They, null, "taller"),
            (career.Current!.OwnCaptain!.Name, career.Current.OwnCaptain.Pronoun, career.Current.OwnCaptain.Words, career.Current.OwnCaptain.Answers[CaptainQuestion.Words]));
    }

    [Fact]
    public void TheCaptainPage_BackKeepsTheCaptainAndTheOptions_AndTheNextGangStartsFresh()
    {
        var shell = Captain(out var career, out _);
        string First() => Row(shell, CareerCaptainPage.FirstKey).Label + Row(shell, CareerCaptainPage.LastKey).Label;
        string rolled = First();
        Press(shell, CareerCaptainPage.RandomKey);
        string random = First();
        Assert.NotEqual(rolled, random);

        // A click on the bare wood changes nothing.
        Click(shell, 625f, 300f);
        Assert.Equal(OriginalScreen.CareerCaptain, shell.Screen);
        string photo = Photo(shell);
        Press(shell, CareerCaptainPage.PhotoOnKey);
        Assert.NotEqual(photo, Photo(shell));
        Press(shell, CareerCaptainPage.PhotoBackKey);
        Assert.Equal(photo, Photo(shell));

        // Back finds the gang's log open as it was left, and START the same captain.
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal((OriginalScreen.CareerRoster, CareerRosterPage.StartKey), (shell.Screen, shell.FocusedKey));
        Assert.Equal("Rusty Gulls", Row(shell, CareerRosterPage.NameKey).Label);
        Assert.Empty(career.Careers);
        Press(shell, CareerRosterPage.StartKey);
        Assert.Equal((random, photo), (First(), Photo(shell)));
        Press(shell, CareerCaptainPage.StartKey);

        // The next gang's log is shut and its captain another, with nothing answered.
        shell.Step(new MenuCommands { Back = true });
        Press(shell, OriginalShell.DialogYesKey);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerRosterPage.NameKey);
        Press(shell, CareerRosterShelf.BlankKey);
        Press(shell, CareerRosterPage.NameKey);
        shell.Step(new MenuCommands { Typed = "Red Mesa Flyers" });
        shell.Step(new MenuCommands { Accept = true });
        Assert.NotEqual(random, First());
        Assert.False(Row(shell, CareerCaptainPage.StartKey).Enabled);
        Assert.Contains("QUESTION 1 OF 5", Lines(shell));
    }

    [Fact]
    public void TheCaptainPagesSentences_OpenTheirQuestionsOnThePickedAnswer()
    {
        var shell = Captain(out _, out _);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerCaptainPage.SentencePrefix, StringComparison.Ordinal));
        shell.Step(new MenuCommands { MoveY = 1 });
        shell.Step(new MenuCommands { Accept = true });

        // Drawn at 20 a sentence, the first stands under the opening. By pad it opens on its picked answer, by a click it only opens.
        Article(shell).Light((_, _) => 20f);
        ((IOriginalScreenHost)shell).FocusKey(CareerCaptainPage.SentencePrefix + "0");
        shell.Step(new MenuCommands { Accept = true });
        Assert.Contains("QUESTION 1 OF 5", Lines(shell));
        Assert.Equal(CareerCaptainPage.AnswerPrefix + "1", shell.FocusedKey);
        Press(shell, CareerCaptainPage.SentencePrefix + "3");
        Assert.Contains("QUESTION 4 OF 5", Lines(shell));
        Assert.Contains("harbour", Article(shell).Entries[1], StringComparison.Ordinal);
    }

    [Fact]
    public void TheCaptainPagesRows_StandOnTheirPapersAndApart()
    {
        var shell = Captain(out _, out _);
        Press(shell, CareerCaptainPage.RandomKey);
        Article(shell).Light((_, _) => 60f);
        Apart(30);

        // By pad the arrow back stays under the cursor, and the arrow on leaves it there once it is shut on the last card.
        ((IOriginalScreenHost)shell).FocusKey(CareerCaptainPage.QuestionBackKey);
        shell.Step(new MenuCommands { Accept = true });
        Assert.Contains("QUESTION 5 OF 5", Lines(shell));
        Assert.Equal(CareerCaptainPage.QuestionBackKey, shell.FocusedKey);
        Apart(24);
        ((IOriginalScreenHost)shell).FocusKey(CareerCaptainPage.QuestionOnKey);
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(CareerCaptainPage.QuestionBackKey, shell.FocusedKey);

        void Apart(int count)
        {
            var rows = shell.Rows;
            Assert.Equal(count, rows.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                Assert.True(rows[i].X >= 0f && rows[i].X + rows[i].Width <= BoardFit.WideWidth && rows[i].Y + rows[i].Height <= BoardFit.AuthoredHeight, rows[i].Key);
                for (int j = i + 1; j < rows.Count; j++)
                {
                    Assert.True(rows[i].X + rows[i].Width <= rows[j].X || rows[j].X + rows[j].Width <= rows[i].X
                        || rows[i].Y + rows[i].Height <= rows[j].Y || rows[j].Y + rows[j].Height <= rows[i].Y, rows[i].Key + " on " + rows[j].Key);
                }
            }
        }
    }

    [Fact]
    public void TheBlankLogsOptionRows_StepOnTheController()
    {
        var shell = Shell(out _);
        Press(shell, OriginalShell.CareerKey);
        Press(shell, CareerRosterShelf.BlankKey);
        Assert.Equal(CareerRosterPage.NameKey, shell.FocusedKey);

        // Across from the name box the cursor lands on an option's arrow, and Accept steps that option.
        shell.Step(new MenuCommands { MoveX = 1 });
        string key = shell.FocusedKey!;
        Assert.StartsWith(CareerRosterPage.OptionPrefix, key, StringComparison.Ordinal);
        var before = Lines(shell);
        shell.Step(new MenuCommands { Accept = true });
        Assert.NotEqual(before, Lines(shell));
        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.StartsWith(CareerRosterPage.OptionPrefix, shell.FocusedKey!, StringComparison.Ordinal);
        Assert.NotEqual(key, shell.FocusedKey);
    }

    [Fact]
    public void ThePickedLog_ShowsTheGangsOptions()
    {
        var shell = Shell(out var career);
        var options = new CareerOptions(CareerRegion.Colorado, StartingPosition.Notorious, CareerEconomy.Generous, PilotDeath: false, SecondChances: false);
        Assert.True(career.Start("Rusty Gulls") && career.Start("Black Kestrels", options));
        career.Close();

        // The options stand under the figures: region and position, economy, then what is not the default.
        Assert.Equal(new[] { "Colorado, Notorious", "Generous economy", "Pilot death off", "Second chances off" }, CareerRosterContent.Options(options));
        Assert.Equal(new[] { "Hawaii, Debt-ridden", "Standard economy", "Ironman" }, CareerRosterContent.Options(new CareerOptions(Ironman: true)));
        Press(shell, OriginalShell.CareerKey);
        Press(shell, GangKey(career, "Black Kestrels"));
        Assert.All(CareerRosterContent.Options(options), l => Assert.Contains(l, Lines(shell)));
        shell.Step(new MenuCommands { Back = true });
        Press(shell, GangKey(career, "Rusty Gulls"));
        var lines = Lines(shell);
        Assert.Contains("Hawaii, Debt-ridden", lines);
        Assert.Contains("Standard economy", lines);
        Assert.DoesNotContain(lines, l => l is "Ironman" or "Pilot death off" or "Second chances off");
    }

    [Fact]
    public void TheRoster_ShelvesEightGangsAndTheBlankLog_AcrossTheBoard()
    {
        var shell = Shell(out var career);
        for (int i = 0; i < 9; i++)
        {
            Assert.True(career.Start("Gang " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        career.Close();
        Press(shell, OriginalShell.CareerKey);

        var spines = shell.Rows.Where(r => r.Key.StartsWith(CareerRosterPage.GangRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(8, spines.Count);
        var blank = Row(shell, CareerRosterShelf.BlankKey);
        Assert.True(spines[0].X > 0f && blank.X + blank.Width < BoardFit.WideWidth);
        Assert.All(spines.Zip(spines.Skip(1)), p => Assert.True(p.First.X + p.First.Width < p.Second.X));
        Assert.True(spines[^1].X + spines[^1].Width < blank.X);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerRosterPage.StartKey);

        // The empty blank log asks for a name.
        Assert.Equal(spines[0].Key, shell.FocusedKey);
        Assert.Contains(Lines(shell), l => l == "NAME THE GANG");

        // The last gang's open log stands on the board; only its rows remain while it is open.
        Press(shell, spines[^1].Key);
        Assert.Equal(new[] { CareerRosterShelf.OpenLogKey, CareerRosterShelf.OpenKey, CareerRosterShelf.ScuttleKey }, shell.Rows.Select(r => r.Key));
        Assert.True(Row(shell, CareerRosterShelf.OpenKey).Enabled && Row(shell, CareerRosterShelf.ScuttleKey).Enabled);
    }

    [Fact]
    public void TheShelf_HangsTheRibbonOnTheLastSavedGang_WhoseLogLeansOut_AndNeverOnTheBlankLog()
    {
        var shell = Shell(out var career, out var store);
        static bool Is(BoardPicture p, string slot) => p.Art.Name.EndsWith(slot + ".png.bin", StringComparison.Ordinal);

        // The blank log alone stands on the shelf, which hangs on the panelled wall, not over the table; no ribbon, no lean.
        Assert.Null(CareerRosterContent.LastFlown(career, career.Careers));
        Press(shell, OriginalShell.CareerKey);
        var board = shell.Compose();
        Assert.Contains(board.Pictures, p => Is(p, "shelf"));
        Assert.Contains(board.Backdrop, p => Is(p, "wall"));
        Assert.DoesNotContain(board.Backdrop.Concat(board.Pictures), p => Is(p, "table"));
        Assert.DoesNotContain(board.Pictures, p => Is(p, "ribbon"));
        Assert.All(board.Pictures.Where(p => Is(p, "spine")), p => Assert.Equal(0f, p.Revs));
        shell.Step(new MenuCommands { Back = true });

        Assert.True(career.Start("Rusty Gulls") && career.Start("Black Kestrels"));
        career.Close();
        Press(shell, OriginalShell.CareerKey);
        foreach (var (latest, other) in new[] { ("Rusty Gulls", "Black Kestrels"), ("Black Kestrels", "Rusty Gulls") })
        {
            File.SetLastWriteTime(store.PathFor(other), DateTime.Now.AddHours(-2));
            File.SetLastWriteTime(store.PathFor(latest), DateTime.Now.AddHours(-1));
            Assert.Equal(latest, CareerRosterContent.LastFlown(career, career.Careers));

            // The ribbon hangs from the latest's foot, and its log alone leans.
            board = shell.Compose();
            var spine = Row(shell, GangKey(career, latest));
            var ribbon = Assert.Single(board.Pictures, p => Is(p, "ribbon"));
            Assert.Equal((spine.X + CareerRosterShelf.RibbonX, spine.Y + spine.Height - CareerRosterShelf.RibbonTuck), (ribbon.X, ribbon.Y));
            var leaning = Assert.Single(board.Pictures, p => Is(p, "spine") && p.Revs != 0f);
            Assert.InRange(leaning.X, spine.X - 20f, spine.X + 10f);
        }
    }

    [Fact]
    public void TheHubsPaper_WritesTheCareersOwnState()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Assert.Equal(new[] { "No contract taken" }, CareerChartContent.Orders(state));
        Assert.Equal(new[] { "Next payday: day 7" }, CareerChartContent.Coming(state));
        Assert.Equal(state.Planes.Count + 1, CareerChartContent.Figures(state).Count);
        Assert.StartsWith("Debt $", CareerChartContent.Figures(state)[0], StringComparison.Ordinal);
        Assert.Contains("STANDING ORDERS", Lines(shell));

        career.Accept(state.Voyage.Board.Offers[0].Id);
        state.Hands.Captain.Injury = InjuryState.Wounded;
        state.Hands.Captain.InjuryDaysLeft = 3;
        Assert.StartsWith("Contract: ", CareerChartContent.Orders(state)[0], StringComparison.Ordinal);
        Assert.Contains("Captain hurt: fit to fly in 3 days", CareerChartContent.Coming(state));
        Assert.Contains(CareerChartContent.Orders(state)[1], Lines(shell));
    }

    [Fact]
    public void TheHubsPaper_CoversNoPin_AndNoPortsTag()
    {
        var chart = CareerChartPage.Chart;
        static bool Overlap((float X, float Y, float W, float H) a, (float X, float Y, float W, float H) b) =>
            a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;
        foreach (var port in CareerPorts.All)
        {
            var (px, py) = CareerChartPage.Sheets.PinAt(port);
            var pin = (px - 7f, py - 7f, 14f, 14f);
            Assert.DoesNotContain(CareerChartPage.Furniture, f => Overlap(f, pin));

            var (tx, ty) = CareerChartPage.TagAt(port);
            var tag = (tx, ty, CareerChartPage.TagWidth, CareerChartPage.TagHeight);
            Assert.True(tx >= chart.X && ty >= chart.Y && tx + tag.TagWidth <= chart.X + chart.Width && ty + tag.TagHeight <= chart.Y + chart.Height, port.Name);
            Assert.DoesNotContain(CareerChartPage.Furniture, f => Overlap(f, tag));
            Assert.DoesNotContain(CareerPorts.All.Where(o => o != port), o =>
                Overlap(tag, (CareerChartPage.Sheets.PinAt(o).X - 7f, CareerChartPage.Sheets.PinAt(o).Y - 7f, 14f, 14f)));
        }
    }

    [Fact]
    public void TheStopwatches_TurnTheirHandsOnceForAHundred()
    {
        var shell = Bridge(out var career);
        career.Current!.Notoriety.Heat = 30;
        career.Current.Notoriety.Fame = 125;

        var hands = shell.Compose().InDrawOrder().OfType<BoardPicture>().Where(p => p.Art.Name.EndsWith("watch_hand.png.bin", StringComparison.Ordinal)).ToList();

        Assert.Equal(new[] { 0.3f, 0.25f }, hands.Select(h => h.Revs));
        Assert.Contains("125", Lines(shell));

        // The hand's pivot, 30 down its 38, stays on the face's middle however it turns.
        foreach (var (hand, (x, y)) in hands.Zip(CareerChartPage.Watches))
        {
            double a = hand.Revs * 2.0 * Math.PI;
            float pivotX = hand.X + 2f - (float)(11.0 * Math.Sin(a)), pivotY = hand.Y + 19f + (float)(11.0 * Math.Cos(a));
            Assert.Equal(x + 56f, pivotX, 3);
            Assert.Equal(y + 86f, pivotY, 3);
        }
    }

    [Fact]
    public void TheClosedLog_OpensTheLastSpreadShown()
    {
        var shell = Bridge(out _);

        Press(shell, OriginalLogbookScreen.ClosedLogKey);
        Assert.Equal(OriginalScreen.CareerContracts, shell.Screen);

        Press(shell, OriginalLogbookScreen.TabKey(3));
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Press(shell, OriginalLogbookScreen.ClosedLogKey);
        Assert.Equal(OriginalScreen.CareerCrew, shell.Screen);
        Assert.Equal(3, Highlighted(shell));
    }

    [Fact]
    public void TheContractsSpread_PicksNegotiatesAcceptsAndAbandons_ThroughTheBoardsRows()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(1));

        // The offers down the left page with the board's keys and heads, the plaques at the right page's foot.
        var offers = shell.Rows.Where(r => r.Key.StartsWith(CareerContractsPage.OfferRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(state.Voyage.Board.Offers.Count, offers.Count);
        Assert.Equal(state.Voyage.Board.Offers.Select(o => CareerContractsContent.BoardHead(state, o, career.Weather).Words), offers.Select(r => r.Label));
        Assert.All(offers, r => Assert.True(OnPage(r, right: false), r.Key));
        Assert.All(new[] { CareerContractsPage.AcceptKey, CareerContractsPage.FlyKey, CareerContractsPage.AbandonKey }, k => Assert.True(OnPage(Row(shell, k), right: true), k));
        Assert.False(Row(shell, CareerContractsPage.AcceptKey).Enabled);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerContractsPage.MoreRowPrefix, StringComparison.Ordinal));
        Assert.Contains("CONTRACT BOARD", Lines(shell));
        Assert.Contains(CareerContractsContent.BoardTerms(state, state.Voyage.Board.Offers[0], career.Weather), Lines(shell));

        // A pick washes its row, shows THE JOB and its terms, and a point goes on the fee.
        var offer = state.Voyage.Board.Offers[0];
        Press(shell, CareerContractsPage.OfferRowPrefix + "0");
        Assert.Null(state.Jobs.ActiveContract);
        Assert.True(Row(shell, CareerContractsPage.AcceptKey).Enabled);
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Fills), f => f is { R: 255, G: 255, B: 255 } && f.X == offers[0].X && f.Y == offers[0].Y);
        Assert.Contains("2 of 2 negotiation points left", Lines(shell));
        Assert.All(shell.Rows.Where(r => r.Key.StartsWith(CareerContractsPage.LessRowPrefix, StringComparison.Ordinal)), r => Assert.True(!r.Enabled && OnPage(r, right: true)));
        Press(shell, CareerContractsPage.MoreRowPrefix + "0");
        Assert.Contains("1 of 2 negotiation points left", Lines(shell));
        Assert.True(Row(shell, CareerContractsPage.LessRowPrefix + "0").Enabled);

        // ACCEPT takes it on its terms, saved; the offers grey, FLY and ABANDON go live.
        Press(shell, CareerContractsPage.AcceptKey);
        Assert.Equal(offer.Id, state.Jobs.ActiveContract!.Id);
        Assert.Equal(new Negotiation(1, 0, 0), state.Jobs.ActiveContract.Terms);
        Assert.All(shell.Rows.Where(r => r.Key.StartsWith(CareerContractsPage.OfferRowPrefix, StringComparison.Ordinal)), r => Assert.False(r.Enabled));
        Assert.True(Row(shell, CareerContractsPage.FlyKey).Enabled);
        Assert.Contains("Negotiated: Fee 1", Lines(shell));
        Assert.True(career.Open(state.Name));
        Assert.Equal(offer.Id, career.Current!.Jobs.ActiveContract!.Id);

        state = career.Current;
        Press(shell, CareerContractsPage.AbandonKey);
        Assert.Null(state.Jobs.ActiveContract);
        Assert.False(Row(shell, CareerContractsPage.AbandonKey).Enabled);
        Assert.Equal(OriginalScreen.CareerContracts, shell.Screen);
    }

    [Fact]
    public void TheContractsSpread_GaugesThePickedJobsSides_AboveItsTerms()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(1));
        int at = state.Voyage.Board.Offers.ToList().FindIndex(o => o.EmployerFaction != null && o.TargetFaction != null);
        Assert.True(at >= 0);
        var offer = state.Voyage.Board.Offers[at];
        string Name(string id) => Factions.Shipped.Of(id)?.Name ?? id;
        Assert.DoesNotContain(Name(offer.EmployerFaction!) + ", employer", Lines(shell));

        // The pick names each side with its standing and draws its gauge, both above the points line.
        state.Standing.Change(offer.EmployerFaction, -30);
        Press(shell, CareerContractsPage.OfferRowPrefix + at.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var lines = shell.Compose().Overlays.SelectMany(o => o.Lines).ToList();
        var employer = Assert.Single(lines, l => l.Text == Name(offer.EmployerFaction!) + ", employer");
        var target = Assert.Single(lines, l => l.Text == Name(offer.TargetFaction!) + ", target");
        var points = Assert.Single(lines, l => l.Text.EndsWith("negotiation points left", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Text == "disliked -30" && l.Y == employer.Y);
        Assert.True(employer.Y < target.Y && target.Y < points.Y);
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Fills), f => f.Y > employer.Y && f.Y < target.Y && f.Width > 300f);
    }

    [Fact]
    public void AJobsHead_DrawsItsThreatAsSkulls_InAColumnBetweenTheTitleAndTheFee()
    {
        var layers = new BoardLayers();
        var head = new CareerContractsContent.ContractHead("STRIKE", 3, "$3,910");
        CareerContractsSpread.ComposeHead(layers, head, 100f, 50f, 344f, CareerLogbookChrome.RowSize, CareerLogbookChrome.Ink);

        // Three skulls of 15 strokes each, between the title's box and the fee's; no asterisk anywhere.
        Assert.Equal(3 * 15, layers.Strokes.Count);
        var title = Assert.Single(layers.Lines, l => l.Text == "STRIKE");
        var fee = Assert.Single(layers.Lines, l => l.Text == "$3,910");
        Assert.Equal(BoardJustify.Right, fee.Justify);
        Assert.All(layers.Strokes, s => Assert.True(Math.Min(s.X1, s.X2) > title.X + title.Width && Math.Max(s.X1, s.X2) < fee.X, "a skull stands between the columns"));
        Assert.DoesNotContain(layers.Lines, l => l.Text.Contains('*', StringComparison.Ordinal));
        Assert.Equal("STRIKE  $3,910", head.Words);
    }

    [Fact]
    public void TheContractsSpread_OffersNoQuestions_OnlyOnAJobThatDrawsHeat()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var lawful = state.Voyage.Board.Offers[0] with
        {
            Id = 300, Job = JobType.Patrol, Employer = EmployerKind.Corporation, EmployerFaction = "blake-aviation", TargetFaction = "black-hat",
        };
        state.Voyage.Board.Restore(400, new[] { lawful, lawful with { Id = 301, Employer = EmployerKind.Broker } });
        Press(shell, OriginalLogbookScreen.TabKey(1));

        // Against a pirate gang for a lawful employer the job draws no heat, so the term's row and line are not there.
        Press(shell, CareerContractsPage.OfferRowPrefix + "0");
        Assert.Contains(shell.Rows, r => r.Key == CareerContractsPage.MoreRowPrefix + "2");
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerContractsPage.MoreRowPrefix + "3" || r.Key == CareerContractsPage.LessRowPrefix + "3");
        Assert.DoesNotContain(Lines(shell), l => l.StartsWith("No questions", StringComparison.Ordinal));
        // A press on the term's key all the same spends nothing.
        string full = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} of {0} negotiation points left", state.Jobs.NegotiationPointsFor(lawful));
        Assert.Contains(full, Lines(shell));
        shell.Logbook!.Activate(new OriginalRow(CareerContractsPage.MoreRowPrefix + "3", "+", OriginalRowKind.TextButton, 0f, 0f, 0f, 0f, true, 0, null));
        Assert.Contains(full, Lines(shell));

        // Broker work draws heat, so the term stands and takes a point.
        Press(shell, CareerContractsPage.OfferRowPrefix + "1");
        Assert.Contains(Lines(shell), l => l.StartsWith("No questions 0", StringComparison.Ordinal));
        Press(shell, CareerContractsPage.MoreRowPrefix + "3");
        Assert.Contains(Lines(shell), l => l.StartsWith("No questions 1", StringComparison.Ordinal));

        // Two points spare all the heat, so a third is refused with points left.
        var dirty = state.Voyage.Board.Offers[1];
        Assert.True(CareerContractsContent.CanSpend(state, dirty, new Negotiation(0, 0, 0, 1), 3));
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, 3);
        Assert.False(CareerContractsContent.CanSpend(state, dirty, new Negotiation(0, 0, 0, 2), 3));
        Assert.True(CareerContractsContent.CanSpend(state, dirty, new Negotiation(0, 0, 0, 2), 0));

        // The Expenses line carries dollars once a sortie's cost is known.
        state.Jobs.SortieCosts = new[] { 1000, 3000 };
        Assert.EndsWith("50 % of the costs, about $1,000", CareerContractsContent.TermText(state, dirty, new Negotiation(0, 0, 2), 2), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(JobType.Patrol)]
    [InlineData(JobType.ClientDefence)]
    [InlineData(JobType.Escort)]
    [InlineData(JobType.ZeppelinAssault)]
    [InlineData(JobType.CargoRaid)]
    public void TheJobsLines_NeverOverlap_UnderTheLongestStoryInThePool_PickedOrTaken(JobType job)
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, Zeppelin.MaxLevel);
        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });

        // The longest story a nation's job draws over a run of seeds, the pool's longest templates, with its ship's name in it.
        var offer = state.Voyage.Board.Offers[0];
        var longest = Enumerable.Range(0, 300).Select(s => offer with
            {
                Id = 300, Job = job, Seed = (ulong)s, Employer = EmployerKind.Nation, EmployerFaction = "Pacifica", TargetFaction = "hollywood-knight",
            })
            .MaxBy(c => CareerContractsContent.Story(state, c, career.Weather)?.Length ?? 0)!;
        Assert.True(CareerContractsContent.Story(state, longest, career.Weather)!.Length > 380);
        state.Voyage.Board.Restore(400, new[] { longest });
        Press(shell, OriginalLogbookScreen.TabKey(1));

        Press(shell, CareerContractsPage.OfferRowPrefix + "0");
        AssertApart(Lines(shell, page: true).ToList());
        Press(shell, CareerContractsPage.MoreRowPrefix + "0");
        Press(shell, CareerContractsPage.AcceptKey);
        Assert.NotNull(state.Jobs.ActiveContract);
        AssertApart(Lines(shell, page: true).ToList());

        // Two lines on one row are its columns, as a side's name and its standing; any other two boxes stand apart.
        static void AssertApart(System.Collections.Generic.List<BoardLine> lines)
        {
            Assert.Contains(lines, l => l.Height > 0f);
            foreach (var a in lines)
            {
                foreach (var b in lines.Where(b => b.Y > a.Y))
                {
                    bool across = a.X < b.X + Math.Max(b.Width, 1f) && b.X < a.X + Math.Max(a.Width, 1f);
                    Assert.False(across && b.Y < a.Y + (a.Height > 0f ? a.Height : a.Size), $"'{a.Text}' at {a.Y} runs into '{b.Text}' at {b.Y}");
                }
            }
        }
    }

    [Fact]
    public void TheContractsSpread_FliesTheTakenContract_OntoTheFlightCheck()
    {
        var shell = Bridge(out var career);
        Press(shell, OriginalLogbookScreen.TabKey(1));
        Press(shell, CareerContractsPage.OfferRowPrefix
            + career.Current!.Voyage.Board.Offers.ToList().FindIndex(o => o.Job != JobType.Duel).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Press(shell, CareerContractsPage.AcceptKey);

        Press(shell, CareerContractsPage.FlyKey);
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        Press(shell, nameof(BoardButton.GoToFlightCheck));
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);
        Assert.NotNull(shell.Logbook!.Draft);
    }

    [Fact]
    public void TheChartsFly_StandsUnderTheSkipWhileAContractIsTaken_AndFliesItAsContractsFlyDoes()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerBridgePage.FlyKey);
        Assert.True(career.Accept(state.Voyage.Board.Offers.First(o => o.Job != JobType.Duel).Id));

        var (skip, fly) = (Row(shell, CareerBridgePage.SkipKey), Row(shell, CareerBridgePage.FlyKey));
        Assert.Equal("FLY", fly.Label);
        Assert.True(fly.Enabled);
        Assert.Equal(skip.X, fly.X);
        Assert.Equal(shell.Rows.ToList().IndexOf(skip) + 1, shell.Rows.ToList().IndexOf(fly));
        Assert.InRange(fly.Y - skip.Y, skip.Height, 2f * skip.Height);

        // A hurt captain greys it, as CONTRACTS' FLY.
        var captain = state.Hands.Captain;
        (captain.Injury, captain.InjuryDaysLeft) = (InjuryState.Wounded, 3);
        Assert.False(Row(shell, CareerBridgePage.FlyKey).Enabled);
        Press(shell, CareerBridgePage.FlyKey);
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        (captain.Injury, captain.InjuryDaysLeft) = (InjuryState.None, 0);

        Press(shell, CareerBridgePage.FlyKey);
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        Press(shell, nameof(BoardButton.GoToFlightCheck));
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);
        Assert.NotNull(shell.Logbook!.Draft);
    }

    [Fact]
    public void TheChartsFly_StandsForNoTakenDefence_WhichTheRaidRowFlies()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Jobs.PendingDefence = state.Voyage.Moored;
        Assert.True(career.TakeDefence());
        Assert.Equal(JobType.Defence, state.Jobs.ActiveContract!.Job);

        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerBridgePage.FlyKey);
        Assert.Equal("FIGHT THE RAIDERS", Row(shell, CareerBridgePage.SkipKey).Label);
        Press(shell, CareerBridgePage.SkipKey);
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
    }

    [Fact]
    public void AnAmbushedTrip_HoldsTheChartMidRoute_OffersNoPortPage_FliesTheFight_AndContinueTravelArrives()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;

        // A port this career's raiders strike a trip to, the days passing until one does.
        Port? Struck() => CareerPorts.All.FirstOrDefault(p => state.Voyage.TripQuote(p.Id).Refusal == null && CareerTravel.Ambushed(state.Seed, state.Day, p,
            CareerTravel.AmbushChance(state.Tunes.ThreatFloorOf(p.Region), state.Hands.NavigatorAmbushCut, state.Tunes, state.Voyage.HostileGangs)));
        for (int day = 0; day < 60 && Struck() == null; day++)
        {
            state.Jobs.PendingEvent = null;
            state.AdvanceDays(1);
        }

        (state.Jobs.PendingEvent, state.Jobs.PendingDefence) = (null, null);
        var (from, to, departed) = (state.Voyage.Moored, Struck()!, state.Day);
        Press(shell, CareerChartPage.PortRowPrefix + PortIndex(to.Id));
        Press(shell, CareerChartPage.TravelKey);

        // The zeppelin waits where the raiders struck, the rail on the strike's day, and the note offers the fight.
        var trip = state.Voyage.Held!.Value.Trip;
        var zeppelin = Assert.Single(Pictures(shell.Compose()), p => p.Art.Name.Contains("NW-m1wv_icon", StringComparison.Ordinal));
        var (a, b) = (CareerChartPage.Sheets.Lifted(from), CareerChartPage.Sheets.Lifted(to));
        Assert.Equal(a.X + ((b.X - a.X) * CareerChartPage.StrikeShare), zeppelin.X, 3);
        Assert.Equal(departed + (int)MathF.Round(CareerChartPage.StrikeShare * trip.Days), CareerChartPage.HeldDay(state));
        Assert.Contains("Under way to " + to.Name, Lines(shell));
        Assert.DoesNotContain(Lines(shell), l => l.StartsWith("Moored at", StringComparison.Ordinal));
        Assert.Equal("FIGHT THE RAIDERS", Row(shell, CareerBridgePage.SkipKey).Label);
        Assert.False(Row(shell, CareerBridgePage.WaitKey).Enabled);

        // No port page: MARKET and AIRCRAFT are closed to a press and to the rail's step, the board and the recruits are empty.
        Assert.False(Row(shell, OriginalLogbookScreen.TabKey(4)).Enabled || Row(shell, OriginalLogbookScreen.TabKey(5)).Enabled);
        Press(shell, OriginalLogbookScreen.TabKey(3));
        Assert.True(shell.Logbook!.StepTab(1));
        Assert.Equal(OriginalScreen.CareerZeppelin, shell.Screen);
        shell.Logbook.OpenTab(4);
        Assert.Equal(OriginalScreen.CareerZeppelin, shell.Screen);
        Assert.Empty(state.Voyage.Board.Offers);
        Assert.Empty(state.Voyage.Recruits.Candidates);
        Press(shell, OriginalLogbookScreen.TabKey(0));

        // The fight flies from there; won, the Chart offers CONTINUE TRAVEL and the zeppelin still waits.
        Press(shell, CareerBridgePage.SkipKey);
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        Assert.NotNull(career.CompleteSortie(state.Jobs.ActiveContract!, new SortieResult { PrimaryMet = true }));
        shell.Logbook.Sortie.LeaveDebrief();
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.Equal("CONTINUE TRAVEL", Row(shell, CareerBridgePage.SkipKey).Label);
        Assert.Contains("Under way to " + to.Name, Lines(shell));

        // CONTINUE TRAVEL lands the trip with its days and fuel, and the port's pages open again.
        Press(shell, CareerBridgePage.SkipKey);
        Assert.Null(state.Voyage.Held);
        Assert.Equal((to, departed + trip.Days + state.Tunes.Contracts.SortieDays), (state.Voyage.Moored, state.Day));
        Assert.Contains("Moored at " + to.Name, Lines(shell));
        Assert.Contains(CareerWords.Days(trip.Days) + " passed on the way", Lines(shell));
        Assert.Contains("Fuel paid " + CareerWords.Money(trip.Fuel), Lines(shell));
        zeppelin = Assert.Single(Pictures(shell.Compose()), p => p.Art.Name.Contains("NW-m1wv_icon", StringComparison.Ordinal));
        Assert.Equal(b.X, zeppelin.X);
        Assert.True(Row(shell, OriginalLogbookScreen.TabKey(4)).Enabled && Row(shell, OriginalLogbookScreen.TabKey(5)).Enabled);
        Assert.NotEmpty(state.Voyage.Board.Offers);
        Assert.True(career.Open(state.Name));
        Assert.Null(career.Current!.Voyage.Held);
    }

    [Fact]
    public void TheStandingOrders_OpenContracts_OnAClickAndOnA()
    {
        var shell = Bridge(out _);
        var orders = Row(shell, CareerChartPage.OrdersKey);
        Assert.Equal(CareerChartPage.Telegram, (orders.X, orders.Y, orders.Width, orders.Height));

        Click(shell, orders.X + (orders.Width / 2f), orders.Y + (orders.Height / 2f));
        Assert.Equal(OriginalScreen.CareerContracts, shell.Screen);
        shell.Step(new MenuCommands { Back = true });
        ((IOriginalScreenHost)shell).FocusKey(CareerChartPage.OrdersKey);
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(OriginalScreen.CareerContracts, shell.Screen);
    }

    [Fact]
    public void APendingRaid_StandsOnContractsRightPage_AsAnOffersTermsDo()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        (state.Jobs.PendingDefence, state.Jobs.PendingDefenceKind) = (state.Voyage.Moored, DefenceKind.Crossing);
        Press(shell, OriginalLogbookScreen.TabKey(1));
        var raid = state.Jobs.DefenceContract!;
        var right = Lines(shell, page: true).Select(l => l.Text).ToList();
        Assert.Contains("AMBUSH", right);
        Assert.Equal(raid.Threat, CareerContractsContent.JobHead(state, raid, career.Weather).Threat);
        Assert.Contains("Raiders under no flag", right);
        Assert.Contains(right, l => l.StartsWith("Over the open sea", StringComparison.Ordinal));
        Assert.Contains("No fee", right);

        // The board waits while the raid stands, as under a taken contract: no offer picks, ACCEPT stays grey.
        Assert.All(shell.Rows.Where(r => r.Key.StartsWith(CareerContractsPage.OfferRowPrefix, StringComparison.Ordinal)), r => Assert.False(r.Enabled));
        Assert.Null(CareerContractsContent.Picked(state, state.Voyage.Board.Offers[0].Id));
        Assert.False(Row(shell, CareerContractsPage.AcceptKey).Enabled);

        // The collectors name their firm and come to the mooring; taken, the raid still heads the page.
        state.Jobs.PendingDefenceKind = DefenceKind.Collectors;
        raid = state.Jobs.DefenceContract!;
        string firm = CareerSorties.DefenceFaction(DefenceKind.Collectors, state.Voyage.Moored, state.Notoriety.HeatRegion, raid.Seed)!;
        Assert.Equal(new[] { "Raiders of " + Factions.Shipped.Of(firm)!.Name, "Round the zeppelin at " + state.Voyage.Moored.Name, "No fee" },
            CareerContractsContent.RaidLines(state, raid, CareerWeather.None));
        Assert.True(career.TakeDefence());
        right = Lines(shell, page: true).Select(l => l.Text).ToList();
        Assert.Contains("BASE DEFENCE", right);
        Assert.Contains("Raiders of " + Factions.Shipped.Of(firm)!.Name, right);

        // An overland ambush is fought over its region's generated ground.
        var inland = CareerPorts.All.First(p => CareerPorts.BiomeOf(p.Region) != null);
        state.Jobs.AbandonContract();
        (state.Jobs.PendingDefence, state.Jobs.PendingDefenceKind) = (inland, DefenceKind.Overland);
        raid = state.Jobs.DefenceContract!;
        Assert.StartsWith("Over " + CareerPorts.PlaceOf(raid.Generated), CareerContractsContent.RaidLines(state, raid, CareerWeather.None)[1], StringComparison.Ordinal);
        Assert.Equal("AMBUSH", CareerContractsContent.RaidHead(state, raid).Title);

        // FLY flies the raid as FIGHT THE RAIDERS does, a hurt captain too; ACCEPT and ABANDON stay grey.
        (state.Jobs.PendingDefence, state.Jobs.PendingDefenceKind) = (state.Voyage.Moored, DefenceKind.Ambush);
        (state.Hands.Captain.Injury, state.Hands.Captain.InjuryDaysLeft) = (InjuryState.Wounded, 3);
        Assert.True(Row(shell, CareerContractsPage.FlyKey).Enabled);
        Assert.False(Row(shell, CareerContractsPage.AcceptKey).Enabled || Row(shell, CareerContractsPage.AbandonKey).Enabled);
        Press(shell, CareerContractsPage.FlyKey);
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        Assert.Equal(JobType.Defence, state.Jobs.ActiveContract!.Job);
    }

    [Fact]
    public void TheContractsSpread_HangsTheRadiosRevealsOnAFocusedOtherOffer()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, Zeppelin.MaxLevel);
        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });
        Press(shell, OriginalLogbookScreen.TabKey(1));
        int revealing = state.Voyage.Board.Offers.ToList().FindIndex(o => CareerContractsContent.Revealed(state, o, career.Weather).Count > 0);
        Assert.True(revealing >= 0, "no offer on the board hides anything");

        ((IOriginalScreenHost)shell).FocusKey(CareerContractsPage.OfferRowPrefix + revealing.ToString(System.Globalization.CultureInfo.InvariantCulture));

        var tag = TagBody(shell);
        Assert.True(tag.X >= CareerLogbookChrome.LeftPageX && tag.X + CareerLogbookChrome.TagWidth <= CareerLogbookChrome.LeftPageX + CareerLogbookChrome.PageWidth);
        Assert.Contains(CareerContractsContent.Revealed(state, state.Voyage.Board.Offers[revealing], career.Weather)[0], Lines(shell));
    }

    [Fact]
    public void TheSortieFrame_LaysTheSheetOverTheChart_WithItsTitleCard_ClearOfTheDocument()
    {
        var shell = Briefed(out var career);
        Press(shell, CareerSortiePage.StepKey(2));

        // LAUNCH is not on the rail, only the clipboard's plaque under the board.
        Assert.Equal(new[] { "CHART", "BRIEFING", "FLIGHT CHECK" }, shell.Rows.Take(3).Select(r => r.Label));
        Assert.Equal(Enumerable.Range(0, 3).Select(CareerSortiePage.StepKey), shell.Rows.Take(3).Select(r => r.Key));
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerSortiePage.StepKeyPrefix, StringComparison.Ordinal) && r.Label == "LAUNCH");
        Assert.Equal(2, LitStep(shell));
        Assert.Equal(CareerSortiePage.StepKey(2), shell.FocusedKey);

        // The chart's map on the table, the sheet laid over it as one page, no writing on it.
        var board = shell.Compose();
        Assert.Equal(BoardFit.WideWidth, board.AuthoredWidth);
        Assert.Contains(board.Backdrop, p => p.Art.Name.Contains("career_map_chart", StringComparison.Ordinal));
        var page = Assert.Single(board.Overlays, o => o.Pictures.Any(p => p.Art.Name.EndsWith("sortie_sheet.png.bin", StringComparison.Ordinal)));
        Assert.Empty(page.Lines);

        // The title card lies on it tilted, naming the chart's place, the port flying the chapter's world. The heat and
        // fame watches stay on the Chart.
        var cards = board.Overlays.SkipWhile(o => o != page).Skip(1).Where(o => o.Revs != 0f).ToList();
        var card = Assert.Single(cards);
        Assert.Contains(card.Pictures, p => p.Art.Name.EndsWith("sortie_title.png.bin", StringComparison.Ordinal));
        Assert.DoesNotContain(cards.SelectMany(c => c.Pictures), p => p.Art.Name.EndsWith("watch_case.png.bin", StringComparison.Ordinal));
        var state = career.Current!;
        string place = CareerPorts.All.Single(p => p.Biome == null && p.World == state.Jobs.ActiveContract!.Chapter).Name;
        Assert.Equal(place, shell.Logbook!.Draft!.ChartName);
        Assert.Equal(new[] { place.ToUpperInvariant() }, card.Lines.Select(l => l.Text));
        var doc = CareerSortiePage.Document;
        Assert.DoesNotContain(cards.Prepend(page).SelectMany(c => c.Pictures), p => p.X + p.Width > doc.X && p.X < doc.X + doc.Width);
        Assert.True(doc.Y >= CareerLogbookChrome.RailHeight && doc.X + doc.Width <= BoardFit.WideWidth && doc.Y + doc.Height <= BoardFit.AuthoredHeight);
    }

    [Fact]
    public void TheBriefing_TypesTheOrdersSlip_AndItsPlaquesLeadToTheFlightCheckAndBackToTheLog()
    {
        var shell = Briefed(out var career);
        var state = career.Current!;

        // The slip is a card tilted beside the sheet.
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        Assert.Equal(new[] { "FLIGHT CHECK", "BACK TO THE LOG" }, shell.Rows.Skip(3).Select(r => r.Label));
        var slip = Assert.Single(shell.Compose().Overlays, o => o.Pictures.Any(p => p.Art.Name.EndsWith("orders_slip.png.bin", StringComparison.Ordinal)));
        Assert.InRange(slip.Revs * 360f, 0.5f, 1f);
        var lines = slip.Lines.SelectMany(l => l.Text.Split('\n')).ToList();
        var job = state.Jobs.ActiveContract!;
        Assert.Equal("SORTIE ORDERS", lines[0]);
        var head = CareerContractsContent.BoardHead(state, job, career.Weather);
        Assert.Equal(new[] { head.Title, head.Fee }, lines.Skip(1).Take(2));
        Assert.DoesNotContain(lines, l => l.Contains('*', StringComparison.Ordinal));
        Assert.Contains(shell.Logbook!.Draft!.Briefing[0], lines);
        // Nothing revealed and no point bought, so the threats stand alone under the text.
        Assert.Equal(new[] { "KNOWN THREATS" }, lines.Where(l => l is "OBJECTIVES" or "KNOWN THREATS" or "TERMS"));
        Assert.All(shell.Rows.Skip(3), r => Assert.True(r.Y >= CareerSortieBriefing.Slip.Y + CareerSortieBriefing.Slip.Height && r.Y + r.Height <= BoardFit.AuthoredHeight));

        Press(shell, CareerSortieBriefing.FlightCheckKey);
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);
        Press(shell, nameof(BoardButton.ReturnToBriefing));
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        Press(shell, CareerSortieBriefing.LogKey);
        Assert.Equal(OriginalScreen.CareerContracts, shell.Screen);
    }

    [Fact]
    public void TheBriefing_PinsEachObjectiveOnItsSite_AndTheKnownThreats_ButNoAmbush()
    {
        var shell = Briefed(out var career);
        var map = new EscapeMap("c2map", new BriefingPoint(16, 19), new EscapeRect(211, 51, 784, 551), new EscapeRect(-4000, 4000, 4000, -4000));
        var mission = Sortie(JobType.Strike) with
        {
            PlayerStart = new Godot.Vector3(300f, 900f, 1400f),
            Targets = new[]
            {
                new TargetPlacement("supply_dump", -600f, 300f, 1), new TargetPlacement("supply_dump", -500f, 500f, 1),
                new TargetPlacement(MissionGenerator.FlakPrefab, -550f, -700f, 1), new TargetPlacement(MissionGenerator.FlakPrefab, -560f, -690f, 1),
            },
            Enemies = new[]
            {
                new EnemyFlight(0, SkillTier.Regular, new Godot.Vector3(400f, 900f, -200f), 0f, null, EnemyWave.Initial, 1),
                new EnemyFlight(0, SkillTier.Regular, new Godot.Vector3(2000f, 900f, -1500f), 0f, null, EnemyWave.Reserve, 1),
                new EnemyFlight(0, SkillTier.Regular, new Godot.Vector3(300f, 900f, 300f), 0f, null, EnemyWave.Ambush, 1),
            },
            Objectives = new[] { new MissionObjective(ObjectiveKind.DestroyTargets, true), new MissionObjective(ObjectiveKind.DestroyWave, false), new MissionObjective(ObjectiveKind.DestroyWave, false, EnemyWave.Reserve) },
        };
        shell.Logbook!.OpenSortie(new CSVM.UI.Campaign.CareerSortieDraft(career, mission, map, _ => 0));

        // One pin per objective with its count, and one per clump of threats: the two dumps, the fighter, the two flak.
        var overlays = shell.Compose().Overlays.ToList();
        var page = Assert.Single(overlays, o => o.Pictures.Any(p => p.Art.Name.EndsWith("sortie_sheet.png.bin", StringComparison.Ordinal)));
        var (route, onChart) = (overlays[overlays.IndexOf(page) + 1], overlays[overlays.IndexOf(page) + 2]);
        var chart = Assert.Single(page.Pictures, p => p.Art.Name == "c2map");
        var pins = onChart.Pictures.Where(p => p.Art.Name.EndsWith("pin_objective.png.bin", StringComparison.Ordinal)).ToList();
        var threat = Assert.Single(onChart.Pictures, p => p.Art.Name.EndsWith("pin_threat.png.bin", StringComparison.Ordinal));
        Assert.Equal(2, pins.Count);
        Assert.Equal(new[] { "1", "x2", "2", "x2" }, onChart.Lines.Select(l => l.Text));

        // Each pin's head, carried back through the window's crop, lands where the whole sheet shows the middle of its
        // sites. The start mark, the ring of pencil strokes first on the sheet, lands on the start.
        var sheet = CSVM.UI.Campaign.CareerSortieDraft.OnSheet(map);
        var ring = page.Strokes.Take(CareerSortieBriefing.MarkSegments).ToList();
        var mark = (X: ring.Average(s => s.X1), Y: ring.Average(s => s.Y1));
        var sites = new[] { ((-550f, 400f), (X: pins[0].X + 19f, Y: pins[0].Y + 19f)), ((400f, -200f), (pins[1].X + 19f, pins[1].Y + 19f)),
            ((-555f, -695f), (threat.X + 19f, threat.Y + 19f)), ((300f, 1400f), mark) };
        var crop = chart.Crop!.Value;
        foreach (var ((x, z), (ax, ay)) in sites)
        {
            Assert.True(sheet.TryProject(x, z, out var on));
            Assert.InRange(crop.X + ((ax - chart.X) / chart.Width * crop.Width) - on.X, -2f, 2f);
            Assert.InRange(crop.Y + ((ay - chart.Y) / chart.Height * crop.Height) - on.Y, -2f, 2f);
        }

        // The pencil line marches on from the mark to the first objective's pin, on a panel of its own under the pins.
        Assert.NotNull(route.Repose);
        float Reach(BoardStroke s) => MathF.Sqrt(((s.X1 - mark.X) * (s.X1 - mark.X)) + ((s.Y1 - mark.Y) * (s.Y1 - mark.Y)));
        Assert.InRange(route.Strokes.Min(Reach), Reach(ring[0]), Reach(ring[0]) + 4f);
        Assert.InRange(route.Strokes[^1].X2, Math.Min(mark.X, pins[0].X), Math.Max(mark.X, pins[0].X + 38f));

        // The window keeps the sheet's scale: as wide as the chart frame, its height the window's shape.
        Assert.Equal(CareerSortiePage.MapWindow.Width / CareerSortiePage.MapWindow.Height, chart.Crop!.Value.Width / chart.Crop.Value.Height, 3);
    }

    [Fact]
    public void TheBriefing_ListsOnlyTheRevealedBonusesAndTheBoughtTerms_UnderTheStory()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, Zeppelin.MaxLevel);
        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });
        bool Reveals(Contract o) => o.Job != JobType.Duel && CareerContractsContent.Revealed(state, o, career.Weather).Any(l => l.StartsWith("Bonus: ", StringComparison.Ordinal));

        // La Push first, else the first port whose board reveals a bonus.
        string? port = CareerPorts.All.Select(p => p.Id).Prepend("la-push").FirstOrDefault(id =>
        {
            state.Voyage.MoorAt(id);
            return state.Voyage.Board.Offers.Any(Reveals);
        });
        Assert.True(port != null, "no port's board reveals a bonus");
        Press(shell, OriginalLogbookScreen.TabKey(1));
        var offers = state.Voyage.Board.Offers.ToList();
        int at = offers.FindIndex(Reveals);
        Press(shell, CareerContractsPage.OfferRowPrefix + at.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Press(shell, CareerContractsPage.MoreRowPrefix + "1");
        Press(shell, CareerContractsPage.AcceptKey);
        Press(shell, CareerContractsPage.FlyKey);
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        shell.Logbook!.OpenSortie(new CSVM.UI.Campaign.CareerSortieDraft(career, Sortie(JobType.Strike), null, _ => 0));

        var slip = Assert.Single(shell.Compose().Overlays, o => o.Pictures.Any(p => p.Art.Name.EndsWith("orders_slip.png.bin", StringComparison.Ordinal)));
        var lines = slip.Lines.SelectMany(l => l.Text.Split('\n')).ToList();
        var job = state.Jobs.ActiveContract!;
        var bonuses = CareerContractsContent.Revealed(state, job, career.Weather).Where(l => l.StartsWith("Bonus: ", StringComparison.Ordinal))
            .Select(l => char.ToUpperInvariant(l["Bonus: ".Length]) + l[("Bonus: ".Length + 1)..]).ToList();

        // The story is the briefing's one line; the bonuses follow OBJECTIVES, and TERMS holds the salvage point alone.
        var story = Assert.Single(shell.Logbook!.Draft!.Briefing);
        Assert.StartsWith(CareerContractsContent.Story(state, job, career.Weather)!, story, StringComparison.Ordinal);
        int objectives = lines.IndexOf("OBJECTIVES");
        Assert.Equal(bonuses, lines.Skip(objectives + 1).Take(bonuses.Count));
        Assert.Equal(new[] { CareerContractsContent.TermText(state, job, job.Terms, 1) }, lines.SkipWhile(l => l != "TERMS").Skip(1));
    }

    [Fact]
    public void TheBriefing_NamesTheEmployerTheTargetAndEachObjective_ForAPatrolAStrikeAndAnAmbush()
    {
        // A patrol along three waypoints then its fighters, and a strike on two sites with a reserve to down, as the
        // generator writes them. Each flies under the taken contract's sides.
        var shell = Briefed(out var career);
        var state = career.Current!;
        var job = state.Jobs.ActiveContract!;
        string Name(string? id) => Factions.Shipped.Of(id!)?.Name ?? id!;
        var patrol = Sortie(JobType.Patrol) with
        {
            Objectives = new[]
            {
                new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: 0), new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: 1),
                new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: 2), new MissionObjective(ObjectiveKind.DestroyWave, true),
            },
        };
        var strike = Sortie(JobType.Strike) with
        {
            Objectives = new[]
            {
                new MissionObjective(ObjectiveKind.DestroyTargets, true, Site: 0), new MissionObjective(ObjectiveKind.DestroyTargets, true, Site: 1),
                new MissionObjective(ObjectiveKind.DestroyWave, false, EnemyWave.Reserve),
            },
        };
        var sides = new[] { job.EmployerFaction is { } e ? "Employer: " + Name(e) : null, job.TargetFaction is { } t ? "Target: " + Name(t) : null }.OfType<string>().ToList();
        Assert.NotEmpty(sides);
        AssertSlip(patrol, sides, new[]
        {
            "1  Primary: reach waypoint 1", "2  Primary: reach waypoint 2", "3  Primary: reach waypoint 3", "4  Primary: shoot down the enemy fighters",
        });
        AssertSlip(strike, sides, new[]
        {
            "1  Primary: destroy every ground target at site 1", "2  Primary: destroy every ground target at site 2", "3  Secondary: shoot down the reserve fighters",
        });

        // An ambush on the crossing has no employer; its target is whoever raids, and its fighters are the objective.
        var raided = Bridge(out var raidedCareer);
        var raidedState = raidedCareer.Current!;
        (raidedState.Jobs.PendingDefence, raidedState.Jobs.PendingDefenceKind) = (raidedState.Voyage.Moored, DefenceKind.Crossing);
        Assert.NotNull(raidedState.Jobs.TakeDefence());
        var ambush = new CSVM.UI.Campaign.CareerSortieDraft(raidedCareer, Sortie(JobType.Defence) with
        {
            OnTheWay = DefenceKind.Crossing,
            Objectives = new[] { new MissionObjective(ObjectiveKind.DestroyWave, true), new MissionObjective(ObjectiveKind.DestroyWave, false, EnemyWave.Reserve) },
        }, null, _ => 0);
        Assert.Null(ambush.Sides.Employer);
        (shell, career) = (raided, raidedCareer);
        AssertSlip(ambush.Mission!, new[] { "Target: " + (ambush.Sides.Target ?? "raiders under no flag") }, new[] { "1  Primary: shoot down the enemy fighters", "2  Secondary: shoot down the reserve fighters" });

        // The slip's lines: the sides under the job's head, the objectives under OBJECTIVES, every line inside the slip.
        // The generated text no longer repeats the objectives or the sides.
        void AssertSlip(MissionSpec mission, System.Collections.Generic.IReadOnlyList<string> named, string[] objectives)
        {
            var draft = new CSVM.UI.Campaign.CareerSortieDraft(career, mission, null, _ => 0);
            shell.Logbook!.OpenSortie(draft);
            Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
            var slip = Assert.Single(shell.Compose().Overlays, o => o.Pictures.Any(p => p.Art.Name.EndsWith("orders_slip.png.bin", StringComparison.Ordinal)));
            var lines = slip.Lines.SelectMany(l => l.Text.Split('\n')).ToList();
            var head = CareerContractsContent.JobHead(career.Current!, career.Current!.Jobs.ActiveContract!, career.Weather);
            Assert.Equal(head.Title, lines[1]);
            Assert.Equal(named, lines.Skip(head.Fee.Length > 0 ? 3 : 2).Take(named.Count));
            Assert.Equal(objectives, lines.SkipWhile(l => l != "OBJECTIVES").Skip(1).Take(objectives.Length));
            Assert.DoesNotContain(draft.Briefing, l => l.StartsWith("Primary: ", StringComparison.Ordinal) || l.StartsWith("For ", StringComparison.Ordinal) || l.StartsWith("Against ", StringComparison.Ordinal));
            var body = CareerSortieBriefing.Slip;
            Assert.All(slip.Lines, l => Assert.True(l.Y >= body.Y && l.Y + Math.Max(l.Size, l.Height) <= body.Y + body.Height, l.Text));
            var text = slip.Lines.Single(l => l.Text == string.Join("\n", draft.Briefing));
            Assert.True(text.Y >= slip.Lines.Single(l => l.Text == named[^1]).Y + 15f, "the briefing's text starts under the sides");
        }
    }

    [Fact]
    public void TheBriefing_PinsAStrikeOnEachBasePadItsBuildingsStandOn()
    {
        var shell = Briefed(out var career);
        var map = new EscapeMap("c2map", new BriefingPoint(16, 19), new EscapeRect(211, 51, 784, 551), new EscapeRect(-4000, 4000, 4000, -4000));
        var pads = new[]
        {
            new PadSite(CSVM.Mech3.Generated.GeneratedWorld.PadSize.Medium, new Godot.Vector3(-1500f, 0f, 300f), 85f, 0f),
            new PadSite(CSVM.Mech3.Generated.GeneratedWorld.PadSize.Small, new Godot.Vector3(1200f, 0f, -900f), 30f, 0f),
        };
        var mission = Sortie(JobType.Strike) with
        {
            Targets = new[]
            {
                new TargetPlacement("supply_dump", -1450f, 300f, 1), new TargetPlacement("supply_dump", -1550f, 320f, 1),
                new TargetPlacement("supply_dump", 1210f, -890f, 1),
            },
            Objectives = new[] { new MissionObjective(ObjectiveKind.DestroyTargets, true) },
        };

        // Off the pads, as on a chapter world, one pin at the middle of the three; on them, one per pad with its own count.
        Assert.Equal(new[] { (-596.6667f, -90f, 3) }, CSVM.UI.Campaign.CareerSortieDraft.PinGroups(mission, CSVM.UI.Campaign.CareerSortieDraft.Sites(mission, mission.Objectives[0]))
            .Select(g => ((float)Math.Round(g.X, 4), g.Z, g.Count)));
        mission = mission with { Pads = pads };
        Assert.Equal(new[] { (-1500f, 300f, 2), (1200f, -900f, 1) }, CSVM.UI.Campaign.CareerSortieDraft.PinGroups(mission, CSVM.UI.Campaign.CareerSortieDraft.Sites(mission, mission.Objectives[0])));

        // The chart carries the objective's pin on each pad, the first with its count, the second without.
        shell.Logbook!.OpenSortie(new CSVM.UI.Campaign.CareerSortieDraft(career, mission, map, _ => 0));
        var overlays = shell.Compose().Overlays.ToList();
        var page = Assert.Single(overlays, o => o.Pictures.Any(p => p.Art.Name.EndsWith("sortie_sheet.png.bin", StringComparison.Ordinal)));
        var (route, onChart) = (overlays[overlays.IndexOf(page) + 1], overlays[overlays.IndexOf(page) + 2]);
        Assert.Equal(2, onChart.Pictures.Count(p => p.Art.Name.EndsWith("pin_objective.png.bin", StringComparison.Ordinal)));
        Assert.Equal(new[] { "1", "x2", "1" }, onChart.Lines.Select(l => l.Text));

        // The strike's route marches from the start by the first pad to the second.
        Assert.NotNull(route.Repose);
        Assert.NotEmpty(route.Strokes);
    }

    [Fact]
    public void AGeneratedWorldsWindow_CropsItsChart_SoEachPointLandsWhereTheMapDrawsIt()
    {
        var shell = Briefed(out var career);
        var (map, chart) = CSVM.UI.Campaign.CareerSortieDraft.GeneratedChart("c2map", "map.png");
        var centre = CSVM.Mech3.Generated.GeneratedMap.Extent.GetCenter();
        var mission = Sortie(JobType.Strike) with
        {
            Targets = new[] { new TargetPlacement("supply_dump", centre.X + 3000f, centre.Y + 6000f, 1) },
            Objectives = new[] { new MissionObjective(ObjectiveKind.DestroyTargets, true) },
        };
        var draft = new CSVM.UI.Campaign.CareerSortieDraft(career, mission with { PlayerStart = new Godot.Vector3(centre.X - 4000f, 900f, centre.Y + 2000f) }, map, _ => 0, chart);

        var (picture, world) = draft.Window(CareerSortiePage.MapWindow.Width / CareerSortiePage.MapWindow.Height)!.Value;

        Assert.Equal("map.png", picture.Art.Name);
        var crop = picture.Crop!.Value;
        var window = new EscapeMap(string.Empty, new BriefingPoint(0, 0), new EscapeRect(0, 0, 560, 410), world);
        foreach (var (x, z) in new[] { (centre.X + 3000f, centre.Y + 6000f), (centre.X - 4000f, centre.Y + 2000f) })
        {
            Assert.True(window.TryProject(x, z, out var at));
            var (mx, my) = CSVM.Mech3.Generated.GeneratedMap.MapPixel(x, z, 1024);
            Assert.InRange(crop.X + (at.X / 560f * crop.Width) - mx, -2f, 2f);
            Assert.InRange(crop.Y + (at.Y / 410f * crop.Height) - my, -2f, 2f);
        }

        // On the page, the start mark lands where the chart draws the start.
        shell.Logbook!.OpenSortie(draft);
        var page = Assert.Single(shell.Compose().Overlays, o => o.Pictures.Any(p => p.Art.Name.EndsWith("sortie_sheet.png.bin", StringComparison.Ordinal)));
        var drawn = Assert.Single(page.Pictures, p => p.Art.Name == "map.png");
        var ring = page.Strokes.Take(CareerSortieBriefing.MarkSegments).ToList();
        var (sx, sy) = CSVM.Mech3.Generated.GeneratedMap.MapPixel(centre.X - 4000f, centre.Y + 2000f, 1024);
        Assert.InRange(drawn.Crop!.Value.X + ((ring.Average(s => s.X1) - drawn.X) / drawn.Width * drawn.Crop.Value.Width) - sx, -2f, 2f);
        Assert.InRange(drawn.Crop.Value.Y + ((ring.Average(s => s.Y1) - drawn.Y) / drawn.Height * drawn.Crop.Value.Height) - sy, -2f, 2f);
    }

    [Fact]
    public void TheTitleCard_NamesAGeneratedWorldsPlace_AndIsNotLaidWithNoName()
    {
        var shell = Briefed(out var career);
        var contract = career.Current!.Jobs.ActiveContract!;

        shell.Logbook!.OpenSortie(new CSVM.UI.Campaign.CareerSortieDraft(career, null, null, _ => 0, contract: contract with { Generated = new CSVM.Mech3.Generated.GeneratedStage("desert", 5, false) }));
        Assert.Equal("THE MOJAVE DESERT", Assert.Single(TitleCard(shell).Lines).Text);

        // A chapter no port flies has no name, so no card is laid.
        shell.Logbook.OpenSortie(new CSVM.UI.Campaign.CareerSortieDraft(career, null, null, _ => 0, contract: contract with { Chapter = "C9" }));
        Assert.DoesNotContain(shell.Compose().Overlays.SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("sortie_title.png.bin", StringComparison.Ordinal));
    }

    [Fact]
    public void PreviousAndNextTab_StepThroughTheSortiesSteps_AndLaunchIsOnlyAPress()
    {
        var shell = Briefed(out var career);

        Assert.Contains(OriginalCues.Click, shell.Step(new MenuCommands { NextTab = true }).Cues);
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);
        Assert.Equal(2, LitStep(shell));
        Assert.Equal(CareerSortiePage.StepKey(2), shell.FocusedKey);

        // RB on the flight check never steps onto LAUNCH; LB walks back to the briefing, then the chart.
        var held = shell.Step(new MenuCommands { NextTab = true });
        Assert.Null(held.Exit);
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);
        shell.Step(new MenuCommands { PreviousTab = true });
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        Assert.Equal(1, LitStep(shell));
        shell.Step(new MenuCommands { PreviousTab = true });
        Assert.Equal(0, shell.Logbook!.Tab);

        // Back on the briefing goes to the Contracts spread, as the briefing board's does.
        Press(shell, OriginalLogbookScreen.TabKey(1));
        Press(shell, CareerContractsPage.FlyKey);
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerContracts, shell.Screen);

        // LAUNCH is the flight check's plaque alone: it refuses while the picks make no order, and leaves with the order
        // once they do.
        Press(shell, CareerContractsPage.FlyKey);
        Press(shell, CareerSortieBriefing.FlightCheckKey);
        Assert.Equal(3, shell.Rows.Count(r => r.Key.StartsWith(CareerSortiePage.StepKeyPrefix, StringComparison.Ordinal)));
        var plane = career.Current!.Planes[shell.Logbook.Draft!.Picks[0].Plane];
        plane.DamagedParts = PlaneParts.Engine;
        Assert.False(Row(shell, CareerSortieFlightCheck.LaunchKey).Enabled);
        Assert.Null(PressFor(shell, CareerSortieFlightCheck.LaunchKey));
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);

        plane.DamagedParts = PlaneParts.None;
        Assert.True(Row(shell, CareerSortieFlightCheck.LaunchKey).Enabled);
        var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, CareerSortieFlightCheck.LaunchKey));
        Assert.Equal(career.Current.Jobs.ActiveContract, exit.Contract);
    }

    [Fact]
    public void ACareerAirRace_Launches_WithItsOrdersBoard()
    {
        var shell = Checked(out _, s => s.Jobs.ActiveContract = s.Jobs.ActiveContract! with { Job = JobType.AirRace });
        var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, CareerSortieFlightCheck.LaunchKey));
        Assert.Equal(JobType.AirRace, exit.Contract.Job);
        Assert.True(exit.Contract.Stake > 0);
        Assert.IsType<CSVM.UI.Boards.ComposedBoard>(exit.Orders);
    }

    [Fact]
    public void ACareerCoopHost_SeatsItsGuestOnAWingmansSeat_LaunchesWithTheWire_AndTellsItsResult()
    {
        var shell = Checked(out _);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guest = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]);
        guest.Identity.PlayerName = "Lucy";
        shell.StandInNetDoor(host);
        try
        {
            // The door opens from the Chart's CO-OP page.
            shell.Logbook!.ToggleCoop();
            Assert.False(host.IsCoopHost);
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            Assert.True(host.IsCoopHost);
            guest.OpenJoin();
            for (int i = 0; i < 40; i++)
            {
                shell.StepNet(0.0);
                guest.Step(0.0);
            }

            Assert.True(guest.IsCoopGuest && guest.FollowsCareer);
            var sortie = shell.Logbook!.Sortie;
            Assert.Single(sortie.Guests);
            int slot = sortie.Guests[0].Slot;

            // The guest takes the first wingman's seat, and the pilot list can move it to the third.
            Assert.Equal(slot, sortie.GuestAt(1)?.Slot);
            Assert.Equal("the captain's seat", sortie.GuestRefusal(0));
            Assert.True(sortie.SeatGuest(3, slot));
            Assert.Null(sortie.GuestAt(1));

            // The guest hears the host's draft, and LAUNCH waits for it to be Ready, as the campaign's FLY MISSION does.
            Assert.NotNull(guest.CoopCareerDraft);
            Assert.False(Row(shell, CareerSortieFlightCheck.LaunchKey).Enabled);
            Assert.Contains(Lines(shell), l => l.Contains("Not ready", StringComparison.Ordinal));
            guest.Pick.Set(guest.Pick.Airframe, true);
            for (int i = 0; i < 10; i++)
            {
                guest.Step(0.0);
                shell.StepNet(0.0);
            }

            Assert.True(Row(shell, CareerSortieFlightCheck.LaunchKey).Enabled);
            var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, CareerSortieFlightCheck.LaunchKey));
            Assert.NotNull(exit.Net);
            Assert.Equal(new[] { 3 }, exit.GuestSeats);

            // Back from the flight, the debrief tells the guest its own kills, the result and the fee.
            Assert.True(host.Reclaim());
            var result = new SortieResult
            {
                PrimaryMet = true,
                Planes = { new PlaneReport { Plane = 0, Kills = 5 }, new PlaneReport { Plane = 3, Guest = slot, Kills = 2 } },
            };
            shell.Logbook.TellGuests(new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 0f, result), 4_000);

            // The host's flight check names its board to the guests; the result goes once it shows another.
            Press(shell, CareerSortiePage.StepKey(0));
            for (int i = 0; i < 10; i++)
            {
                shell.StepNet(0.0);
                guest.Step(0.0);
            }

            Assert.Equal(new[] { "Mission completed", "Kills: 2", "Fee: " + CareerWords.Money(4_000) }, CareerGuestPage.ResultLines(guest.CoopFlow!.Value));
        }
        finally
        {
            guest.Discard();
            host.Discard();
        }
    }

    [Fact]
    public void ACareerCoopDuel_SeatsEachGuestBesideTheCaptain_AndLaunchesWithNoAiWingman()
    {
        // A draft built bare, since a duel's opening reads the ace names through Godot.
        var shell = Checked(out var career);
        career.Current!.Jobs.ActiveContract = career.Current.Jobs.ActiveContract! with { Job = JobType.Duel };
        shell.Logbook!.OpenSortie(new CSVM.UI.Campaign.CareerSortieDraft(career, null, null, _ => 200));
        Press(shell, CareerSortieBriefing.FlightCheckKey);
        var draft = shell.Logbook.Draft!;
        Assert.Single(draft.Picks);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guest = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]);
        shell.StandInNetDoor(host);
        try
        {
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            guest.OpenJoin();
            for (int i = 0; i < 40; i++)
            {
                shell.StepNet(0.0);
                guest.Step(0.0);
            }

            // The duel takes a seat for the guest, a gang plane its pilot hands over, and the guest's READY goes live on it.
            var sortie = shell.Logbook.Sortie;
            int slot = Assert.Single(sortie.Guests).Slot;
            Assert.Equal(2, draft.Picks.Count);
            Assert.NotNull(draft.Picks[1].Pilot);
            Assert.Equal(slot, sortie.GuestAt(1)?.Slot);
            Assert.Equal(1, CareerCoop.ReadDraft(guest.CoopCareerDraft!)!.Guests.Single(g => g.Slot == slot).Seat);

            Assert.False(Row(shell, CareerSortieFlightCheck.LaunchKey).Enabled);
            guest.Pick.Set(guest.Pick.Airframe, true);
            for (int i = 0; i < 10; i++)
            {
                guest.Step(0.0);
                shell.StepNet(0.0);
            }

            Assert.True(Row(shell, CareerSortieFlightCheck.LaunchKey).Enabled);
            var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, CareerSortieFlightCheck.LaunchKey));
            Assert.Equal(JobType.Duel, exit.Contract.Job);
            Assert.Equal(1, exit.Wingmen);
            Assert.Equal(new[] { 1 }, exit.GuestSeats);
        }
        finally
        {
            guest.Discard();
            host.Discard();
        }
    }

    // A generated contract seats a guest left without a wingman seat as a duel does. It flies a hangar spare the order
    // leaves aboard, else a loaner.
    [Theory]
    [InlineData(JobType.Duel, false)]
    [InlineData(JobType.Patrol, false)]
    [InlineData(JobType.Patrol, true)]
    public void ACareerCoopContract_WithNoWingmanSeat_LaunchesItsTwoGuestsOnSparesOrLoaners(JobType job, bool spares)
    {
        var shell = Checked(out var career);
        var state = career.Current!;
        state.Jobs.ActiveContract = state.Jobs.ActiveContract! with { Job = job };
        shell.Logbook!.OpenSortie(new CSVM.UI.Campaign.CareerSortieDraft(career, null, null, _ => 200));
        var draft = shell.Logbook.Draft!;
        foreach (var plane in state.Planes.Where((_, i) => !spares && i != draft.Picks[0].Plane))
        {
            plane.DamagedParts = PlaneParts.Engine;
        }

        // A patrol's wingman seats fly no pilot, so they stay out of the order and take no guest.
        for (int s = 1; s < draft.Picks.Count; s++)
        {
            draft.Picks[s] = draft.Picks[s] with { Pilot = null };
        }

        Press(shell, CareerSortieBriefing.FlightCheckKey);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(3, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guests = new[] { 1, 2 }.Select(i => new NetPlayFeature((_, _, _) => mesh[i], (_, _) => mesh[i])).ToList();
        shell.StandInNetDoor(host);
        try
        {
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            foreach (var guest in guests)
            {
                guest.OpenJoin();
                for (int i = 0; i < 40; i++)
                {
                    shell.StepNet(0.0);
                    guests.ForEach(g => g.Step(0.0));
                }
            }

            // The order flies the captain alone, and each guest is listed with no draft seat, its READY live.
            Assert.Equal(2, shell.Logbook.Sortie.Guests.Count);
            Assert.Single(draft.Picks.Where(p => p.Pilot != null));
            var word = CareerCoop.ReadDraft(guests[1].CoopCareerDraft!)!;
            Assert.Equal(new[] { CareerDraftGuest.Spare, CareerDraftGuest.Spare }, word.Guests.Select(g => g.Seat));

            guests.ForEach(g => g.Pick.Set(g.Pick.Airframe, true));
            for (int i = 0; i < 10; i++)
            {
                guests.ForEach(g => g.Step(0.0));
                shell.StepNet(0.0);
            }

            Assert.True(Row(shell, CareerSortieFlightCheck.LaunchKey).Enabled);
            var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, CareerSortieFlightCheck.LaunchKey));
            Assert.Equal((job, 0), (exit.Contract.Job, exit.Wingmen));
            Assert.Equal(new[] { 0, 0 }, exit.GuestSeats);

            // The launch seats both on distinct spares, else loaners, as wingman seats the mission's slots count.
            var seated = CareerSorties.SeatGuests(CareerSorties.SortieOf(exit.Order!, state), new[] { 1, 2 }, exit.GuestSeats, exit.Spares);
            var seats = seated.Seats!;
            Assert.Equal(2, seated.Wingmen);
            Assert.Equal(new int?[] { 1, 2 }, seats.Skip(1).Take(2).Select(s => s.Guest));
            Assert.All(seats.Skip(1).Take(2), s => Assert.True(s.Pilot == null && (spares ? s.Plane >= 0 && s.Plane != seats[0].Plane : s.Plane < 0)));
            Assert.NotEqual(seats[1].Plane, seats[2].Plane);
        }
        finally
        {
            guests.ForEach(g => g.Discard());
            host.Discard();
        }
    }

    // A one-seat scenario, such as an Instant Action recon brought into the library, seats its captain alone. Each guest
    // flies a spare beside it, else a loaner, and the scenario's own seat stays as authored.
    [Fact]
    public void ACareerCoopOneSeatScenario_LaunchesItsTwoGuestsOnASpareAndALoaner()
    {
        var shell = Checked(out var career);
        var state = career.Current!;
        state.Jobs.ActiveContract = state.Jobs.ActiveContract! with { Job = JobType.Recon, Scenario = "solo-recon", ScenarioHash = "0" };
        shell.Logbook!.OpenSortie(new CSVM.UI.Campaign.CareerSortieDraft(career, null, null, _ => 200, loans: new CustomPlaneDef?[] { null }));
        var draft = shell.Logbook.Draft!;
        int captain = draft.Picks[0].Plane;
        int spare = Enumerable.Range(0, state.Planes.Count).First(p => p != captain);
        foreach (var plane in state.Planes.Where((_, i) => i != captain && i != spare))
        {
            plane.DamagedParts = PlaneParts.Engine;
        }

        Press(shell, CareerSortieBriefing.FlightCheckKey);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(3, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guests = new[] { 1, 2 }.Select(i => new NetPlayFeature((_, _, _) => mesh[i], (_, _) => mesh[i])).ToList();
        shell.StandInNetDoor(host);
        try
        {
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            foreach (var guest in guests)
            {
                guest.OpenJoin();
                for (int i = 0; i < 40; i++)
                {
                    shell.StepNet(0.0);
                    guests.ForEach(g => g.Step(0.0));
                }
            }

            // The draft keeps the scenario's one seat, and each guest is listed on a spare, its READY live.
            Assert.Equal(2, shell.Logbook.Sortie.Guests.Count);
            Assert.Single(draft.Picks);
            var word = CareerCoop.ReadDraft(guests[1].CoopCareerDraft!)!;
            Assert.Equal(new[] { CareerDraftGuest.Spare, CareerDraftGuest.Spare }, word.Guests.Select(g => g.Seat));
            Assert.False(Row(shell, CareerSortieFlightCheck.LaunchKey).Enabled);

            guests.ForEach(g => g.Pick.Set(g.Pick.Airframe, true));
            for (int i = 0; i < 10; i++)
            {
                guests.ForEach(g => g.Step(0.0));
                shell.StepNet(0.0);
            }

            Assert.True(Row(shell, CareerSortieFlightCheck.LaunchKey).Enabled);
            var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, CareerSortieFlightCheck.LaunchKey));
            Assert.Equal((JobType.Recon, 0), (exit.Contract.Job, exit.Wingmen));
            Assert.Equal(new[] { 0, 0 }, exit.GuestSeats);
            Assert.Equal(spare, exit.Spares![0].Plane);
            Assert.True(exit.Spares[1].Plane < 0);

            // The launch seats the first on the spare and the second on a loaner, as wingman seats after the captain's.
            var sortie = CareerSorties.SortieOf(exit.Order!, state);
            var seated = CareerSorties.SeatGuests(sortie, new[] { 1, 2 }, exit.GuestSeats, exit.Spares);
            Assert.Equal(2, seated.Wingmen);
            Assert.Equal(sortie.Seats![0], seated.Seats![0]);
            Assert.Equal(new[] { (spare, (int?)1), (exit.Spares[1].Plane, (int?)2) }, seated.Seats.Skip(1).Take(2).Select(s => (s.Plane, s.Guest)));
            Assert.DoesNotContain(seated.Seats.Skip(3), s => s.Plane == spare);
        }
        finally
        {
            guests.ForEach(g => g.Discard());
            host.Discard();
        }
    }

    // A scenario that authors every wingman seat still seats each guest. Its three AI wingmen keep their seats, and the three
    // guests fly seats added after them, in formation slots of their own.
    [Fact]
    public void ACareerCoopFullScenario_LaunchesItsThreeGuestsInSeatsAddedPastItsThreeWingmen()
    {
        var shell = Checked(out var career);
        var state = career.Current!;
        state.Jobs.ActiveContract = state.Jobs.ActiveContract! with { Job = JobType.Recon, Scenario = "full-recon", ScenarioHash = "0" };
        shell.Logbook!.OpenSortie(new CSVM.UI.Campaign.CareerSortieDraft(career, null, null, _ => 200, loans: new CustomPlaneDef?[SortieOrder.MaxSeats]));
        Press(shell, CareerSortieBriefing.FlightCheckKey);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(4, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guests = new[] { 1, 2, 3 }.Select(i => new NetPlayFeature((_, _, _) => mesh[i], (_, _) => mesh[i])).ToList();
        shell.StandInNetDoor(host);
        try
        {
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            foreach (var guest in guests)
            {
                guest.OpenJoin();
                for (int i = 0; i < 40; i++)
                {
                    shell.StepNet(0.0);
                    guests.ForEach(g => g.Step(0.0));
                }
            }

            guests.ForEach(g => g.Pick.Set(g.Pick.Airframe, true));
            for (int i = 0; i < 10; i++)
            {
                guests.ForEach(g => g.Step(0.0));
                shell.StepNet(0.0);
            }

            Assert.Equal(SortieOrder.MaxSeats, shell.Logbook.Draft!.Picks.Count);
            Assert.Equal(3, shell.Logbook.Sortie.Guests.Count);
            Assert.True(Row(shell, CareerSortieFlightCheck.LaunchKey).Enabled);
            var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, CareerSortieFlightCheck.LaunchKey));
            Assert.Equal(3, exit.Wingmen);
            Assert.Equal(new[] { 0, 0, 0 }, exit.GuestSeats);

            // The three authored wingmen stay as they are and the three guests fly seats 4 to 6 on planes of their own.
            var sortie = CareerSorties.SortieOf(exit.Order!, state);
            var seated = CareerSorties.SeatGuests(sortie, new[] { 1, 2, 3 }, exit.GuestSeats, exit.Spares);
            var seats = seated.Seats!;
            Assert.Equal(6, seated.Wingmen);
            Assert.Equal(sortie.Seats!.Take(4), seats.Take(4));
            Assert.Equal(new int?[] { 1, 2, 3 }, seats.Skip(4).Take(3).Select(s => s.Guest));
            Assert.Equal(3, seats.Skip(4).Take(3).Select(s => s.Plane).Distinct().Count());

            // Each of the six wingman seats, slot 6 the fan's last, stands in a slot of its own off the captain.
            var slots = Enumerable.Range(0, seated.Wingmen)
                .Select(i => CSVM.Session.InstantAction.InstantActionRuntime.WingmanSlotFor(i).Off(Godot.Vector3.Zero, Godot.Vector3.Forward)).ToList();
            Assert.Equal(seated.Wingmen, slots.Distinct().Count());
            Assert.DoesNotContain(Godot.Vector3.Zero, slots);
        }
        finally
        {
            guests.ForEach(g => g.Discard());
            host.Discard();
        }
    }

    [Fact]
    public void TwoGuestsPickingTheSamePlaneInTurn_TheFirstHoldsIt_AndTheSecondTakesItOnceFreed()
    {
        var shell = Checked(out _);
        var draft = shell.Logbook!.Draft!;
        Assert.True(draft.SwapPilot(3, null));
        int spare = draft.Picks[3].Plane;
        var mine = draft.Picks[1];
        var pick = draft.Picks[3] with { Pilot = null };

        Func<int, bool> guests = s => s is 1 or 2;

        Assert.Null(draft.SettleGuestPick(1, pick, guests));
        Assert.Equal(spare, draft.Picks[1].Plane);
        var second = draft.Picks[2];
        Assert.Equal("Another seat flies that plane", draft.SettleGuestPick(2, pick, guests));
        Assert.Equal(second, draft.Picks[2]);
        Assert.Equal(1, draft.PlaneHolder(2, spare));

        // The first guest goes back to its own plane, which frees the spare for the second.
        Assert.Null(draft.SettleGuestPick(1, mine, guests));
        Assert.Null(draft.SettleGuestPick(2, pick, guests));
        Assert.Equal(spare, draft.Picks[2].Plane);
        Assert.Equal("Another seat's pilot", draft.SettleGuestPick(1, draft.Picks[1] with { Pilot = draft.Picks[2].Pilot }, guests));
    }

    [Fact]
    public void AGuestPickingAnAiWingmansPlane_SwapsTheTwo_AndAPlayersPlaneStaysRefused()
    {
        var shell = Armed(out _);
        var draft = shell.Logbook!.Draft!;
        Func<int, bool> guests = s => s is 1 or 2;
        var before = draft.Picks.ToList();
        var mine = before[1];

        // The captain's plane and the other guest's are refused, and no seat moves.
        Assert.Equal("Another seat flies that plane", draft.SettleGuestPick(1, mine with { Plane = before[0].Plane }, guests));
        Assert.Equal("Another seat flies that plane", draft.SettleGuestPick(1, mine with { Plane = before[2].Plane }, guests));
        Assert.Equal(before, draft.Picks);

        // The hold still checks the swap: a load it cannot fill puts both seats back.
        var magnesium = Enumerable.Repeat(AmmoKind.Magnesium, mine.Guns.Count).ToArray();
        Assert.Equal("The hold cannot load that", draft.SettleGuestPick(1, mine with { Plane = before[3].Plane, Guns = magnesium }, guests));
        Assert.Equal(before, draft.Picks);

        // The AI wingman's plane swaps: it flies the guest's old plane, each seat keeping its pilot.
        Assert.Null(draft.SettleGuestPick(1, mine with { Plane = before[3].Plane }, guests));
        Assert.Equal((before[3].Plane, mine.Pilot), (draft.Picks[1].Plane, draft.Picks[1].Pilot));
        Assert.Equal((mine.Plane, before[3].Pilot), (draft.Picks[3].Plane, draft.Picks[3].Pilot));
    }

    [Fact]
    public void ACareerHostsGuest_FollowsTheHostsDraftOntoItsBriefing_AndReadiesItsOwnSeatAlone()
    {
        var shell = Checked(out var career);
        string draft = shell.Logbook!.Sortie.DraftWord(NetDoorAid.HostName, new[]
        {
            new CareerDraftGuest(1, 1, NetDoorAid.GuestNames[0], false, 0, null),
            new CareerDraftGuest(2, 2, NetDoorAid.GuestNames[1], true, 0, "Another seat flies that plane"),
        })!;
        var flow = CareerGuestPage.SampleFlow(result: false) with { Screen = CSVM.Net.NetCoopScreen.FlightCheck };
        var door = NetDoorAid.CoopGuest(flow, ready: false, careerDraft: draft);
        shell.StandInNetDoor(door);
        Assert.True(shell.Logbook.OpenGuest());
        Assert.Null(career.Current);

        // The host's draft opens its career unsaved and its briefing, LEAVE in BACK TO THE LOG's place.
        shell.StepNet(0.0);
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        Assert.True(career.Following);
        Assert.Equal(1, shell.Logbook.Sortie.OwnSeat);
        Assert.Contains(shell.Rows, r => r.Label == "LEAVE");

        // The flight check edits only the guest's own seat, and READY stands in LAUNCH's place.
        Press(shell, CareerSortieBriefing.FlightCheckKey);
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerSortieFlightCheck.LaunchKey);
        Assert.True(Row(shell, CareerSortieFlightCheck.LoadKey(1)).Enabled);
        Assert.False(Row(shell, CareerSortieFlightCheck.LoadKey(2)).Enabled);
        Assert.False(Row(shell, CareerSortieFlightCheck.LoadKey(0)).Enabled);
        Assert.Equal("READY", Row(shell, CareerSortieFlightCheck.ReadyKey).Label);
        var lines = Lines(shell);
        Assert.Contains(NetDoorAid.GuestNames[1], lines);
        Assert.Contains("Another seat flies that plane", lines);

        // The lists name each other seat's holder: the host on the captain's, the other guest on its seat, the AI wingman's pilot on its own.
        var followed = shell.Logbook.Draft!;
        Assert.Equal(NetDoorAid.HostName, shell.Logbook.Sortie.Holder(0));
        Assert.Equal(NetDoorAid.GuestNames[1], shell.Logbook.Sortie.Holder(2));
        Assert.Equal(followed.State.Hands.Crew.First(c => c.Id == followed.Picks[3].Pilot).Name, shell.Logbook.Sortie.Holder(3));
        Press(shell, CareerSortieFlightCheck.ReadyKey);
        Assert.True(door.CoopReady);
        Assert.Equal("CANCEL READY", Row(shell, CareerSortieFlightCheck.ReadyKey).Label);
    }

    // A guest that still makes its host's world stands under the same box: none of the rows a host's leave keeps live acts.
    // In the end the link goes, or the world is made while LEAVE's question stands.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACareerCoopGuest_MakingItsHostsWorld_StandsUnderTheLoadingBox_AndItsLeaveAsksFirst(bool made)
    {
        using var gate = new System.Threading.ManualResetEventSlim();
        var shell = Bridge(out var career);
        TakeGenerated(career);
        var lucy = Shell(out _, out _, data: Gated(gate));
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var door = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]);
        shell.StandInNetDoor(host);
        lucy.StandInNetDoor(door);
        void Run(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                shell.StepNet(0.0);
                lucy.StepNet(0.0);
            }
        }

        try
        {
            host.OpenCoopHost(1);
            door.OpenJoin();
            Run(40);
            Assert.True(lucy.Logbook!.OpenGuest());
            host.HostFlow.SetGuestActs(Assert.Single(host.CoopGuests).Peer, true);
            Run(20);
            lucy.Logbook.OpenTab(4);
            var market = lucy.Rows.Select(r => (r.Key, r.Enabled)).ToList();
            Assert.Contains((CareerMarketSpread.BuyKey, true), market);

            // The draft arrives while she stands on the Market.
            void HostOpens()
            {
                shell.Logbook!.OpenSortie(new CSVM.UI.Campaign.CareerSortieDraft(career, null, null, _ => 200));
                Run(10);
            }

            HostOpens();
            Assert.Equal((OriginalScreen.CareerPort, true), (lucy.Screen, LoadingStands(lucy)));

            // LEAVE asks, as it does on the briefing, and No stands the box again.
            Press(lucy, OriginalShell.DialogCancelKey);
            Assert.Equal(new[] { OriginalShell.DialogYesKey, OriginalShell.DialogNoKey }, lucy.Rows.Select(r => r.Key));
            Assert.Equal(OriginalShell.DialogNoKey, lucy.FocusedKey);
            Press(lucy, OriginalShell.DialogNoKey);
            Run(1);
            Assert.True(LoadingStands(lucy));

            // The host leaves its sortie: the page is hers again. The same sortie opened once more stands the box again.
            shell.Logbook!.OpenTab(1);
            Run(10);
            Assert.Equal(market, lucy.Rows.Select(r => (r.Key, r.Enabled)));
            HostOpens();
            Assert.True(LoadingStands(lucy));

            if (made)
            {
                // The briefing waits for the answer, so the cursor stays on No.
                Press(lucy, OriginalShell.DialogCancelKey);
                gate.Set();
                Assert.True(System.Threading.SpinWait.SpinUntil(
                    () =>
                    {
                        Run(1);
                        return !lucy.Logbook.Sortie.AwaitsWorld;
                    },
                    TimeSpan.FromSeconds(60)));
                Run(5);
                Assert.Equal((OriginalScreen.CareerPort, OriginalShell.DialogNoKey), (lucy.Screen, lucy.FocusedKey));
                Press(lucy, OriginalShell.DialogNoKey);
                Run(1);
                Assert.Equal((OriginalScreen.CareerBriefing, false), (lucy.Screen, lucy.Dialog != null));
                return;
            }

            // The link ends under the box: she lands on the games list without it.
            host.Close();
            Run(10);
            Assert.Equal((OriginalScreen.Connection, false), (lucy.Screen, LoadingStands(lucy)));
        }
        finally
        {
            gate.Set();
            door.Discard();
            host.Discard();
        }
    }

    // A contract or a page changed under the box ends the wait, and the world made later opens nothing.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLoadingBox_ComesDownWithNothingOpened_WhenTheContractOrThePageChangesUnderIt(bool page)
    {
        using var gate = new System.Threading.ManualResetEventSlim();
        var shell = Loading(gate, out var career);
        try
        {
            var jobs = career.Current!.Jobs;
            if (page)
            {
                shell.Logbook!.OpenTab(4);
            }
            else
            {
                jobs.ActiveContract = jobs.ActiveContract! with { Id = jobs.ActiveContract.Id + 1 };
            }

            var stands = (page ? OriginalScreen.CareerPort : OriginalScreen.CareerContracts, false);
            shell.Logbook!.Advance(1d / 60d);
            Assert.Equal(stands, (shell.Screen, LoadingStands(shell)));
            Assert.Equal(page ? OriginalLogbookScreen.TabKey(0) : CareerContractsPage.FlyKey, shell.FocusedKey);

            gate.Set();
            System.Threading.Thread.Sleep(50);
            for (int i = 0; i < 3; i++)
            {
                shell.Logbook.Advance(1d / 60d);
            }

            Assert.Equal(stands, (shell.Screen, LoadingStands(shell)));
            Assert.Null(shell.Logbook.Draft);
        }
        finally
        {
            gate.Set();
        }
    }

    [Fact]
    public void AWorldThatFailsOnItsWorker_OpensTheBriefingWithNoMission_AndTheNextFlyMakesItAgain()
    {
        using var gate = new System.Threading.ManualResetEventSlim();
        var shell = Loading(gate, out _);
        try
        {
            gate.Set();
            Assert.True(System.Threading.SpinWait.SpinUntil(() => shell.Logbook!.Advance(1d / 60d) && !LoadingStands(shell), TimeSpan.FromSeconds(30)));
            Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
            Assert.Null(shell.Logbook!.Draft!.Mission);

            gate.Reset();
            shell.Logbook.OpenTab(1);
            Press(shell, CareerContractsPage.FlyKey);
            Assert.True(LoadingStands(shell));
        }
        finally
        {
            gate.Set();
        }
    }

    // #482: a guest picks another AI wingman's seat on its flight check, the host's roster shows it there and the launch seats
    // it there. Two guests asking for one seat at once leave it to the first, and the host's own pick overrides a guest's.
    [Fact]
    public void ACareerCoopGuest_PicksAnAiWingmansSeat_TheHostSeesItAndCanMoveIt_AndTwoGuestsCannotShareOne()
    {
        var shell = Checked(out var career);
        var lucy = Shell(out _, out _);
        var nat = Shell(out _, out _);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(3, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var lucyDoor = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]) { Identity = { PlayerName = "Lucy" } };
        var natDoor = new NetPlayFeature((_, _, _) => mesh[2], (_, _) => mesh[2]) { Identity = { PlayerName = "Nat" } };
        shell.StandInNetDoor(host);
        lucy.StandInNetDoor(lucyDoor);
        nat.StandInNetDoor(natDoor);
        void Run(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                shell.StepNet(0.0);
                lucy.StepNet(0.0);
                nat.StepNet(0.0);
            }
        }

        try
        {
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            lucyDoor.OpenJoin();
            Run(40);
            natDoor.OpenJoin();
            Run(40);
            Assert.True(lucy.Logbook!.OpenGuest() && nat.Logbook!.OpenGuest());
            Run(10);
            var sortie = shell.Logbook!.Sortie;
            int lucySlot = sortie.Guests[0].Slot, natSlot = sortie.Guests[1].Slot;
            Press(lucy, CareerSortieBriefing.FlightCheckKey);
            Press(nat, CareerSortieBriefing.FlightCheckKey);
            Assert.Equal(OriginalScreen.CareerFlightCheck, lucy.Screen);

            // Unplaced, Lucy flies the first wingman's seat and Nat the second. Lucy's roster offers the third seat alone:
            // not the captain's, not Nat's, and her own lifts its pilot list as before.
            Assert.Equal(1, lucy.Logbook.Sortie.OwnSeat);
            Assert.Equal(new[] { false, true, false, true }, Enumerable.Range(0, 4).Select(s => Row(lucy, CareerSortieFlightCheck.PilotKeyPrefix + s).Enabled));
            Assert.True(lucy.Logbook.Sortie.TakesSeat(3) && !lucy.Logbook.Sortie.TakesSeat(2) && !lucy.Logbook.Sortie.TakesSeat(0));

            // Her press on the third seat reaches the host: its roster names her there, with that seat's pilot and plane.
            var third = career.Current!.Hands.Crew.First(c => c.Id == shell.Logbook.Draft!.Picks[3].Pilot).Name;
            Press(lucy, CareerSortieFlightCheck.PilotKeyPrefix + "3");
            Run(10);
            string lucyName = CareerSortieHost.GuestName(sortie.Guests[0]);
            Assert.Equal(lucySlot, sortie.GuestAt(3)?.Slot);
            Assert.Equal(lucyName, Row(shell, CareerSortieFlightCheck.PilotKeyPrefix + "3").Label);
            var shown = Lines(shell);
            Assert.Equal("Not ready", shown[shown.IndexOf(third) + 1]);
            Assert.Equal(3, lucy.Logbook.Sortie.OwnSeat);
            Assert.Equal(lucyName, Row(nat, CareerSortieFlightCheck.PilotKeyPrefix + "3").Label);

            // The host opens the sortie afresh: her ask was for the one before, so she is unplaced again until she asks anew.
            var before = shell.Logbook.Draft;
            shell.Logbook.OpenTab(1);
            Run(10);
            Press(shell, CareerContractsPage.FlyKey);
            Press(shell, CareerSortieBriefing.FlightCheckKey);
            Run(10);
            Press(lucy, CareerSortieBriefing.FlightCheckKey);
            Press(nat, CareerSortieBriefing.FlightCheckKey);
            Assert.NotSame(before, shell.Logbook.Draft);
            Assert.Equal(OriginalScreen.CareerFlightCheck, lucy.Screen);
            Assert.Null(sortie.GuestAt(3));
            Assert.Equal(lucySlot, sortie.GuestAt(1)?.Slot);
            Assert.Equal(1, lucy.Logbook.Sortie.OwnSeat);
            Press(lucy, CareerSortieFlightCheck.PilotKeyPrefix + "3");
            Run(10);
            Assert.Equal(lucySlot, sortie.GuestAt(3)?.Slot);
            Assert.Equal(3, lucy.Logbook.Sortie.OwnSeat);

            // Nat keeps the second seat; the first is free now. Both ask for it in one frame: Lucy joined first and takes it,
            // Nat is refused and keeps his seat.
            Assert.Equal(natSlot, sortie.GuestAt(2)?.Slot);
            Assert.True(lucy.Logbook.Sortie.TakesSeat(1) && nat.Logbook.Sortie.TakesSeat(1));
            Press(lucy, CareerSortieFlightCheck.PilotKeyPrefix + "1");
            Press(nat, CareerSortieFlightCheck.PilotKeyPrefix + "1");
            Run(10);
            Assert.Equal(lucySlot, sortie.GuestAt(1)?.Slot);
            Assert.Equal(natSlot, sortie.GuestAt(2)?.Slot);
            Assert.Equal(2, nat.Logbook.Sortie.OwnSeat);
            Assert.Equal("a guest already flies it", nat.Logbook.Sortie.GuestState(2)?.Refusal);
            Assert.False(Row(nat, CareerSortieFlightCheck.PilotKeyPrefix + "1").Enabled);

            // The host moves Lucy back to the third seat, its pilot list's pick; her standing ask does not undo it.
            Assert.True(sortie.SeatGuest(3, lucySlot));
            Run(10);
            Assert.Equal(lucySlot, sortie.GuestAt(3)?.Slot);
            Assert.Equal(3, lucy.Logbook.Sortie.OwnSeat);

            // Nat now takes the first seat by his own pick, and the launch seats both guests where the roster shows them.
            Press(nat, CareerSortieFlightCheck.PilotKeyPrefix + "1");
            Run(10);
            Assert.Equal(1, nat.Logbook.Sortie.OwnSeat);

            // Nat's plane list greys the captain's plane and Lucy's but offers the AI wingman's on the second seat. His pick
            // swaps the two on the host: the wingman flies Nat's old plane, and each seat keeps its pilot.
            var picks = shell.Logbook.Draft!.Picks.ToList();
            Press(nat, CareerSortieFlightCheck.PlaneKey(1));
            Assert.Equal(new[] { false, false, true }, new[] { 0, 3, 2 }.Select(s => Row(nat, Pick(picks[s].Plane)).Enabled));
            Press(nat, Pick(picks[2].Plane));
            Run(10);
            var swapped = shell.Logbook.Draft!.Picks;
            Assert.Equal((picks[2].Plane, picks[1].Pilot), (swapped[1].Plane, swapped[1].Pilot));
            Assert.Equal((picks[1].Plane, picks[2].Pilot), (swapped[2].Plane, swapped[2].Pilot));
            Assert.Null(nat.Logbook.Sortie.GuestState(1)?.Refusal);
            Assert.Equal(picks[2].Plane, nat.Logbook.Draft!.Picks[1].Plane);
            Press(lucy, CareerSortieFlightCheck.ReadyKey);
            Press(nat, CareerSortieFlightCheck.ReadyKey);
            Run(10);
            var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, CareerSortieFlightCheck.LaunchKey));
            Assert.Equal(new[] { 3, 1 }, exit.GuestSeats);

            // Nat leaves the host's pages for the gang roster, which closes the followed career, before the mission starts.
            nat.Logbook.Open();
            Assert.False(nat.Logbook.FollowsHost);

            // The host tells its sortie and its session opens. Each guest's frame sees the mission start and closes the
            // followed draft. Its launch on any page still loads and pauses behind the host's chart and orders.
            static string[] Text(object? board)
            {
                var b = Assert.IsType<ComposedBoard>(board);
                return b.Lines.Concat(b.Overlays.SelectMany(p => p.Lines)).Select(l => l.Text).ToArray();
            }

            var word = new CareerCoopWord("C2", null, CareerSorties.SortieOf(exit.Contract, exit.Wingmen));
            host.TellCoopCareer(CareerCoop.Write(word));
            var transport = exit.Net!.Transport;
            _ = CSVM.Net.NetSession.Host(transport, CSVM.Net.NetSeats.Field(transport.LocalPeer, new[] { "plane" }, transport.Peers, "plane"), seed: 5);
            for (int i = 0; i < 10; i++)
            {
                host.Step(0.0);
                lucy.StepNet(0.0);
                nat.StepNet(0.0);
            }

            Assert.Null(lucy.Logbook.Sortie.Sortie);
            Assert.Contains("SORTIE ORDERS", Text(exit.Orders));
            Assert.Equal(Text(exit.Orders), Text(Assert.IsType<CareerGuestExit>(lucy.TakeNetExit()).Orders));
            Assert.Equal(Text(exit.Orders), Text(Assert.IsType<CareerGuestExit>(nat.TakeNetExit()).Orders));

            // An air race of the same contract brings them too; an act and another contract bring none.
            Assert.NotNull(lucy.Logbook.Sortie.GuestOrders(word with { Sortie = word.Sortie with { Job = (int)JobType.AirRace } }));
            Assert.Null(lucy.Logbook.Sortie.GuestOrders(word with { Legends = 0 }));
            Assert.Null(lucy.Logbook.Sortie.GuestOrders(word with { Sortie = word.Sortie with { Seed = word.Sortie.Seed + 1 } }));
        }
        finally
        {
            natDoor.Discard();
            lucyDoor.Discard();
            host.Discard();
        }
    }

    // A guest leaves for the gang roster before the host opens its flight check, and the host changes contract. The guest
    // still launches behind the host's chart and orders for the contract it launched.
    [Fact]
    public void ACareerCoopGuest_AwayFromTheHostsPages_LaunchesBehindTheOrdersOfTheContractTheHostLaunched()
    {
        var shell = Checked(out var career);
        var lucy = Shell(out _, out _);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var lucyDoor = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]) { Identity = { PlayerName = "Lucy" } };
        shell.StandInNetDoor(host);
        lucy.StandInNetDoor(lucyDoor);
        void Run(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                shell.StepNet(0.0);
                lucy.StepNet(0.0);
            }
        }

        static string[] Text(object? board)
        {
            var b = Assert.IsType<ComposedBoard>(board);
            return b.Lines.Concat(b.Overlays.SelectMany(p => p.Lines)).Select(l => l.Text).ToArray();
        }

        try
        {
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            lucyDoor.OpenJoin();
            Run(40);
            Assert.True(lucy.Logbook!.OpenGuest());
            Run(10);

            // The host steps back to its contracts, and Lucy leaves for the gang roster before it flies again.
            shell.Logbook.OpenTab(1);
            Run(10);
            lucy.Logbook.Open();
            Run(10);
            Assert.False(lucy.Logbook.FollowsHost);

            // The host opens a flight check, steps back, changes the contract and opens the flight check again.
            Press(shell, CareerContractsPage.FlyKey);
            Press(shell, CareerSortieBriefing.FlightCheckKey);
            Run(10);
            shell.Logbook.OpenTab(1);
            Run(10);
            var state = career.Current!;
            ulong changed = state.Jobs.ActiveContract!.Seed + 1;
            state.Jobs.ActiveContract = state.Jobs.ActiveContract with { Seed = changed };
            Press(shell, CareerContractsPage.FlyKey);
            Press(shell, CareerSortieBriefing.FlightCheckKey);
            Run(10);
            lucyDoor.Pick.Set(lucyDoor.Pick.Airframe, true);
            Run(10);
            Assert.False(lucy.Logbook.FollowsHost);
            var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, CareerSortieFlightCheck.LaunchKey));
            Assert.Equal(changed, exit.Contract.Seed);
            host.TellCoopCareer(CareerCoop.Write(new CareerCoopWord("C2", null, CareerSorties.SortieOf(exit.Contract, exit.Wingmen))));
            var transport = exit.Net!.Transport;
            _ = CSVM.Net.NetSession.Host(transport, CSVM.Net.NetSeats.Field(transport.LocalPeer, new[] { "plane" }, transport.Peers, "plane"), seed: 5);
            for (int i = 0; i < 10; i++)
            {
                host.Step(0.0);
                lucy.StepNet(0.0);
            }

            Assert.Contains("SORTIE ORDERS", Text(exit.Orders));
            Assert.Equal(Text(exit.Orders), Text(Assert.IsType<CareerGuestExit>(lucy.TakeNetExit()).Orders));
        }
        finally
        {
            lucyDoor.Discard();
            host.Discard();
        }
    }

    [Fact]
    public void ACareerHostsGuest_WaitsOnItsOwnPage_AndBackLeavesWithNoDoor()
    {
        var shell = Shell(out _);
        shell.StandInNetDoor(NetDoorAid.CoopGuest(CareerGuestPage.SampleFlow(result: true), ready: false));
        Assert.True(shell.Logbook!.OpenGuest());
        Assert.Equal(OriginalScreen.CareerGuest, shell.Screen);
        var lines = Lines(shell);
        Assert.Contains("Players: 3", lines);
        Assert.Contains("Kills: 4", lines);
        Assert.Contains("Mission completed", lines);
        Assert.Null(shell.Logbook.GuestLaunch());

        // LEAVE asks before the guest leaves its host.
        Press(shell, CareerGuestPage.LeaveKey);
        Assert.Equal(CoopDoorText.LeaveQuestion, shell.Dialog?.Message);
    }

    // G68: between sorties a co-op guest opens its host's career on all ten tabs from its CO-OP page and sees what the host
    // sees. Every row that acts is greyed and every action refused, nothing saved on the guest, and a host's save reaches it.
    [Fact]
    public void ACareerHostsGuest_BrowsesTheHostsCareerOnEveryTab_ActsOnNothing_AndHearsEachSave()
    {
        var shell = Bridge(out var career);
        var guestShell = Shell(out var followed, out var guestStore);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guest = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]);
        shell.StandInNetDoor(host);
        guestShell.StandInNetDoor(guest);
        void Run(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                shell.StepNet(0.0);
                guestShell.StepNet(0.0);
            }
        }

        try
        {
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            guest.OpenJoin();
            Run(40);
            Assert.True(guestShell.Logbook!.OpenGuest());
            Run(5);

            // The host's saved career has arrived, so the guest lands on its Chart.
            var state = career.Current!;
            Assert.Equal(OriginalScreen.CareerBridge, guestShell.Screen);
            Assert.True(followed.Following);
            Assert.Equal(career.Snapshot(), followed.Snapshot());

            for (int tab = 0; tab < OriginalLogbookScreen.Tabs.Length; tab++)
            {
                Press(shell, OriginalLogbookScreen.TabKey(tab));
                Press(guestShell, OriginalLogbookScreen.TabKey(tab));
                Assert.Equal(OriginalLogbookScreen.Tabs[tab].Screen, guestShell.Screen);
                // The host's Chart alone carries CO-OP.
                var lines = Lines(guestShell);
                var hostRows = shell.Rows.Where(r => r.Key != CareerChartPage.CoopKey).ToList();
                Assert.Equal(tab == 0, shell.Rows.Count != hostRows.Count);
                Assert.Equal(Lines(shell).Where(l => l != "CO-OP"), lines);
                Assert.Contains(CareerWords.Money(state.Ledger.Cash), lines);
                Assert.Equal(hostRows.Select(r => (r.Key, r.Label)), guestShell.Rows.Select(r => (r.Key, r.Label)));

                // Every live row of the host's that acts is greyed on the guest, and pressing what is live there changes nothing.
                var acting = hostRows.Where(r => r.Enabled && !guestShell.Rows.Single(g => g.Key == r.Key).Enabled).Select(r => r.Key).ToList();
                Assert.DoesNotContain(acting, k => k.StartsWith(OriginalLogbookScreen.TabKeyPrefix, StringComparison.Ordinal));
                Assert.True(tab != 0 || acting.Contains(CareerBridgePage.WaitKey));
                foreach (var row in guestShell.Rows.Where(r => r.Enabled && r.Visible && !r.Key.StartsWith(OriginalLogbookScreen.TabKeyPrefix, StringComparison.Ordinal)).ToList())
                {
                    guestShell.Logbook.OpenTab(tab);
                    if (guestShell.Rows.Any(r => r.Key == row.Key && r.Enabled))
                    {
                        Press(guestShell, row.Key);
                    }
                }

                guestShell.Logbook.OpenTab(tab);
                Assert.Equal(career.Snapshot(), followed.Snapshot());
            }

            // The tabs show the host's gang, its crew and its offers, and the actions on them are refused at the career.
            Press(guestShell, OriginalLogbookScreen.TabKey(3));
            Assert.Contains(state.Hands.Crew[0].Name, guestShell.Rows.Select(r => r.Label));
            Press(guestShell, OriginalLogbookScreen.TabKey(1));
            var offer = state.Voyage.Board.Offers[0];
            Press(guestShell, CareerContractsPage.OfferRowPrefix + "0");
            Press(shell, OriginalLogbookScreen.TabKey(1));
            Press(shell, CareerContractsPage.OfferRowPrefix + "0");
            Assert.True(Row(shell, CareerContractsPage.AcceptKey).Enabled);
            Assert.False(Row(guestShell, CareerContractsPage.AcceptKey).Enabled);
            Assert.Equal(state.Name, followed.Current!.Name);
            Assert.False(followed.Accept(offer.Id));
            Assert.False(followed.Wait());
            Assert.Null(followed.Travel("hollywood"));
            Assert.Equal(career.Snapshot(), followed.Snapshot());
            Assert.Empty(guestStore.List());

            // A host's save reaches the guest on the tab it shows, the host's day and cash with it.
            Assert.True(career.Wait());
            Run(5);
            Assert.Equal(OriginalScreen.CareerContracts, guestShell.Screen);
            Assert.Equal(career.Current!.Day, followed.Current!.Day);
            Assert.Equal(career.Snapshot(), followed.Snapshot());
            Assert.Empty(guestStore.List());

            // Back closes the spread onto the Chart, and the Chart onto the CO-OP page; the career stays followed.
            guestShell.Logbook.Back();
            guestShell.Logbook.Back();
            Run(5);
            Assert.Equal(OriginalScreen.CareerGuest, guestShell.Screen);
            Assert.True(followed.Following);
            Assert.True(guest.IsCoopGuest);

            // FLIGHT LOG opens the Chart again.
            Press(guestShell, CareerGuestPage.LogKey);
            Assert.Equal(OriginalScreen.CareerBridge, guestShell.Screen);
        }
        finally
        {
            guest.Discard();
            host.Discard();
        }
    }

    // The host's TRAVEL glides on a guest's Chart that shows as its save lands, to the host's port and day. A guest on
    // another page lands moored when it turns to the Chart.
    [Fact]
    public void ACareerHostsTravel_GlidesOnTheGuestsChart_ToTheSamePortAndDay_AndAGuestElsewhereLandsMoored()
    {
        var shell = Bridge(out var career);
        var guestShell = Shell(out var followed, out _);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guest = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]);
        shell.StandInNetDoor(host);
        guestShell.StandInNetDoor(guest);
        void Run(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                shell.StepNet(0.0);
                guestShell.StepNet(0.0);
            }
        }

        try
        {
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            guest.OpenJoin();
            Run(40);
            Assert.True(guestShell.Logbook!.OpenGuest());
            Run(5);
            Assert.Equal(OriginalScreen.CareerBridge, guestShell.Screen);
            guestShell.Compose();

            // Halfway the guest's zeppelin flies between the moorings and its rail reads the voyage's middle day.
            var from = career.Current!.Voyage.Moored;
            var to = CareerPorts.Of("hollywood")!;
            guestShell.Logbook.Motion.Pin = LogbookMotion.VoyageTime(CareerTravel.Km(from, to)) / 2d;
            Assert.True(career.Travel(to.Id) is { Refusal: null });
            Run(5);
            Assert.Equal(("hollywood", 6), (followed.Current!.Voyage.Moored.Id, followed.Current.Day));
            var zeppelin = Assert.Single(Pictures(guestShell.Compose()), p => p.Art.Name.Contains("NW-m1wv_icon", StringComparison.Ordinal));
            var (a, b) = (CareerChartPage.Sheets.Lifted(from), CareerChartPage.Sheets.Lifted(to));
            Assert.InRange(zeppelin.X, Math.Min(a.X, b.X) + 1f, Math.Max(a.X, b.X) - 1f);
            Assert.Contains("Day 3, week 1", Lines(guestShell));
            Assert.DoesNotContain("Moored at Hollywood", Lines(guestShell));

            // The glide ends where the host's career stands.
            guestShell.Logbook.Motion.Pin = LogbookMotion.Settled;
            Assert.Contains("Day 6, week 1", Lines(guestShell));
            Assert.Contains("Moored at Hollywood", Lines(guestShell));
            Assert.Contains("6 days passed on the way", Lines(guestShell));
            Assert.Contains("Fuel paid $1,200", Lines(guestShell));
            zeppelin = Assert.Single(Pictures(guestShell.Compose()), p => p.Art.Name.Contains("NW-m1wv_icon", StringComparison.Ordinal));
            Assert.Equal(b.X, zeppelin.X);

            // On another tab when the host leaves, the guest turns to a Chart already moored at the new port.
            Press(guestShell, OriginalLogbookScreen.TabKey(1));
            guestShell.Logbook.Motion.Pin = 0d;
            Assert.True(career.Current.Jobs.PendingDefence == null && career.Travel(from.Id) is { Refusal: null });
            Run(5);
            Press(guestShell, OriginalLogbookScreen.TabKey(0));
            Assert.Equal((from.Id, career.Current.Day), (followed.Current!.Voyage.Moored.Id, followed.Current.Day));
            Assert.Contains($"Moored at {from.Name}", Lines(guestShell));
            zeppelin = Assert.Single(Pictures(guestShell.Compose()), p => p.Art.Name.Contains("NW-m1wv_icon", StringComparison.Ordinal));
            Assert.Equal(a.X, zeppelin.X);
        }
        finally
        {
            guest.Discard();
            host.Discard();
        }
    }

    // A save that moves nothing glides nothing on a guest's Chart. A raided trip glides to the strike and CONTINUE TRAVEL on
    // from it, as on the host's Chart. The moored note then tells of the whole trip.
    [Fact]
    public void ACareerHostsRaidedTripAndContinueTravel_GlideOnTheGuestsChart_AndASaveThatMovesNothingDoesNot()
    {
        var shell = Bridge(out var career);
        var guestShell = Shell(out var followed, out _);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guest = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]);
        shell.StandInNetDoor(host);
        guestShell.StandInNetDoor(guest);
        void Run(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                shell.StepNet(0.0);
                guestShell.StepNet(0.0);
            }
        }

        float Zeppelin() => Assert.Single(Pictures(guestShell.Compose()), p => p.Art.Name.Contains("NW-m1wv_icon", StringComparison.Ordinal)).X;

        try
        {
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            guest.OpenJoin();
            Run(40);
            Assert.True(guestShell.Logbook!.OpenGuest());
            Run(5);
            guestShell.Compose();
            var motion = guestShell.Logbook.Motion;
            var state = career.Current!;

            // A day waited moves nothing: the zeppelin stands at its mooring however the clock is pinned.
            motion.Pin = 0d;
            Assert.True(career.Wait());
            Run(5);
            Assert.Equal(state.Day, followed.Current!.Day);
            Assert.NotEqual(LogbookArrival.Voyage, motion.Arrival);
            Assert.Equal(CareerChartPage.Sheets.Lifted(state.Voyage.Moored).X, Zeppelin());

            // The days pass until this career's raiders strike a trip, each one saved to the guest.
            Port? Struck() => CareerPorts.All.FirstOrDefault(p => state.Voyage.TripQuote(p.Id).Refusal == null && CareerTravel.Ambushed(state.Seed, state.Day, p,
                CareerTravel.AmbushChance(state.Tunes.ThreatFloorOf(p.Region), state.Hands.NavigatorAmbushCut, state.Tunes, state.Voyage.HostileGangs)));
            for (int day = 0; day < 60 && Struck() == null; day++)
            {
                state.Jobs.PendingEvent = null;
                state.AdvanceDays(1);
            }

            (state.Jobs.PendingEvent, state.Jobs.PendingDefence) = (null, null);
            Run(5);
            var (from, to) = (state.Voyage.Moored, Struck()!);
            var (a, b) = (CareerChartPage.Sheets.Lifted(from), CareerChartPage.Sheets.Lifted(to));
            float At(float share) => a.X + ((b.X - a.X) * share);

            // Halfway to the strike the guest's zeppelin stands at a quarter of the route, then waits at the strike.
            motion.Pin = LogbookMotion.VoyageTime(CareerTravel.Km(from, to)) * CareerChartPage.StrikeShare / 2d;
            Assert.True(career.Travel(to.Id) is { Refusal: null } && state.Voyage.Held != null);
            Run(5);
            Assert.Equal(At(CareerChartPage.StrikeShare / 2f), Zeppelin(), 1);
            motion.Pin = LogbookMotion.Settled;
            Assert.Equal(At(CareerChartPage.StrikeShare), Zeppelin(), 1);
            Assert.Contains("Under way to " + to.Name, Lines(guestShell));

            // CONTINUE TRAVEL glides on from the strike to the port, where the note tells of the trip.
            var trip = state.Voyage.Held!.Value.Trip;
            state.Jobs.PendingDefence = null;
            motion.Pin = LogbookMotion.VoyageTime(CareerTravel.Km(from, to)) * (1f - CareerChartPage.StrikeShare) / 2d;
            Assert.True(career.ContinueTravel());
            Run(5);
            Assert.Equal(At((CareerChartPage.StrikeShare + 1f) / 2f), Zeppelin(), 1);
            motion.Pin = LogbookMotion.Settled;
            Assert.Equal(b.X, Zeppelin(), 1);
            Assert.Equal((to.Id, state.Day), (followed.Current!.Voyage.Moored.Id, followed.Current.Day));
            Assert.Contains("Moored at " + to.Name, Lines(guestShell));
            Assert.Contains(CareerWords.Days(trip.Days) + " passed on the way", Lines(guestShell));
            Assert.Contains("Fuel paid " + CareerWords.Money(trip.Fuel), Lines(guestShell));
        }
        finally
        {
            guest.Discard();
            host.Discard();
        }
    }

    // A host's switch for its guest by callsign lets the guest's Market BUY act. The press crosses to the host, which buys through its own career.
    // The host's save brings the purchase back to the guest. Off, the guest's BUY greys.
    [Fact]
    public void ACareerHostsGuest_BuysOnTheMarketOnlyWhileTheHostLetsItAct()
    {
        var shell = Bridge(out var career);
        var guestShell = Shell(out var followed, out var guestStore);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guest = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]);
        shell.StandInNetDoor(host);
        guestShell.StandInNetDoor(guest);
        void Run(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                shell.StepNet(0.0);
                guestShell.StepNet(0.0);
            }
        }

        try
        {
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            guest.Identity.PlayerName = "Gull";
            guest.OpenJoin();
            Run(40);
            Assert.True(guestShell.Logbook!.OpenGuest());
            Run(5);
            Press(guestShell, OriginalLogbookScreen.TabKey(4));
            var gun = new GunStock(career.Current!.Voyage.Shelf.Guns.First().Key);
            int cash = career.Current.Ledger.Cash;
            PickMarket(guestShell, followed, i => i.Gun == gun);
            Assert.False(Row(guestShell, CareerMarketSpread.BuyKey).Enabled);

            Press(shell, OriginalLogbookScreen.TabKey(0));
            Press(shell, CareerChartPage.CoopKey);
            Assert.Equal("GULL ACTS: OFF", Row(shell, CareerCoopPage.GuestKey(0)).Label);
            Press(shell, CareerCoopPage.GuestKey(0));
            Assert.Equal("GULL ACTS: ON", Row(shell, CareerCoopPage.GuestKey(0)).Label);
            Run(5);
            Assert.True(Row(guestShell, CareerMarketSpread.BuyKey).Enabled);
            Press(guestShell, CareerMarketSpread.BuyKey);
            Assert.Equal(cash, followed.Current!.Ledger.Cash);
            Run(5);

            Assert.True(career.Current.Ledger.Cash < cash);
            Assert.Equal(1, career.Current.Hold.GunsOf(gun));
            Assert.Equal(career.Snapshot(), followed.Snapshot());
            Assert.Empty(guestStore.List());
        }
        finally
        {
            guest.Discard();
            host.Discard();
        }
    }

    // The Chart's CO-OP opens the host's co-op page. Its HOST CO-OP asks the network boxes and opens the door. The joined
    // guest stands in the player list with its switch. CLOSE NETWORK shuts the door, and Back lands on CO-OP.
    [Fact]
    public void ACareerHost_OpensAndClosesTheNetworkFromItsCoopPage()
    {
        var shell = Bridge(out _);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guest = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]);
        guest.Identity.PlayerName = "Gull";
        shell.StandInNetDoor(host);
        try
        {
            Press(shell, CareerChartPage.CoopKey);
            Assert.Equal((OriginalScreen.CareerCoop, CareerCoopPage.NetworkKey), (shell.Screen, shell.FocusedKey));
            Assert.Equal(CoopDoorText.HostCoopButton, Row(shell, CareerCoopPage.NetworkKey).Label);
            Press(shell, CareerCoopPage.NetworkKey);
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            Assert.True(host.IsCoopHost);
            Assert.Equal(CoopDoorText.CloseNetworkButton, Row(shell, CareerCoopPage.NetworkKey).Label);
            guest.OpenJoin();
            for (int i = 0; i < 40; i++)
            {
                shell.StepNet(0.0);
                guest.Step(0.0);
            }

            Assert.Contains("Player 2: Gull", Lines(shell));
            Assert.Equal("GULL ACTS: OFF", Row(shell, CareerCoopPage.GuestKey(0)).Label);
            Assert.Equal("CUSTOM DECALS: OFF", Row(shell, CareerCoopPage.DecalsKey).Label);
            Press(shell, CareerCoopPage.DecalsKey);
            Assert.True(host.HostFlow.AllowDecals);
            Assert.Equal("CUSTOM DECALS: ON", Row(shell, CareerCoopPage.DecalsKey).Label);
            Press(shell, CareerCoopPage.NetworkKey);
            Assert.False(host.IsCoopHost);
            Assert.Equal(CoopDoorText.HostCoopButton, Row(shell, CareerCoopPage.NetworkKey).Label);
            Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerCoopPage.GuestsKey, StringComparison.Ordinal) || r.Key == CareerCoopPage.DecalsKey);
            Assert.False(host.HostFlow.AllowDecals);

            shell.StepSeat(0, new MenuCommands { Back = true });
            Assert.Equal((OriginalScreen.CareerBridge, CareerChartPage.CoopKey), (shell.Screen, shell.FocusedKey));
        }
        finally
        {
            guest.Discard();
            host.Discard();
        }
    }

    // A door the games list opened stays its own: the CO-OP page greys HOST CO-OP while it stands.
    [Fact]
    public void ACareerHostsCoopPage_GreysHostCoop_WhileAnotherDoorStands()
    {
        var shell = Bridge(out _);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var door = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        shell.StandInNetDoor(door);
        try
        {
            door.OpenJoin();
            Assert.NotEqual(NetDoorStage.Shut, door.Stage);
            Press(shell, CareerChartPage.CoopKey);
            Assert.False(Row(shell, CareerCoopPage.NetworkKey).Enabled);
        }
        finally
        {
            door.Discard();
        }
    }

    // With three guests seated, a contract taken and a Legends act running, the Chart's column ends on the chart and CO-OP
    // stands clear. The CO-OP page's three switches are each reached from its network plaque.
    [Fact]
    public void TheChartsColumn_FitsWithThreeGuestsAndAnAct()
    {
        // The worst case: a board contract taken on the act's warning, then the act begun, which puts FLY over its two rows.
        var shell = Shell(out var career);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":legends-warning"));
        var state = career.Current!;
        Assert.True(career.Accept(state.Voyage.Board.Offers.First(o => o.Job is not (JobType.Duel or JobType.Defence)).Id));
        for (int day = 0; day < 60 && state.Legends.Running == null; day++)
        {
            state.AdvanceDays(1);
            (state.Jobs.PendingEvent, state.Jobs.PendingDefence) = (null, null);
        }

        Assert.NotNull(state.Legends.Running);
        Assert.NotNull(state.Jobs.ActiveContract);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(4, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guests = Enumerable.Range(1, 3).Select(i => new NetPlayFeature((_, _, _) => mesh[i], (_, _) => mesh[i])).ToList();
        shell.StandInNetDoor(host);
        try
        {
            shell.Logbook.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            foreach (var (guest, i) in guests.Select((g, i) => (g, i)))
            {
                guest.Identity.PlayerName = "Gull" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                guest.OpenJoin();
                for (int frame = 0; frame < 40; frame++)
                {
                    shell.StepNet(0.0);
                    guests.ForEach(g => g.Step(0.0));
                }
            }

            Assert.Equal(3, host.CoopGuests.Count);
            Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
            Assert.Contains(shell.Rows, r => r.Key == CareerBridgePage.GiveUpKey);
            Assert.Contains(shell.Rows, r => r.Key == CareerBridgePage.FlyKey);
            var chart = CareerChartPage.Chart;
            var column = shell.Rows.Where(r => r.X == CareerChartPage.ColumnX).ToList();
            Assert.Equal(5, column.Count);
            Assert.True(column.Max(r => r.Y + r.Height) <= chart.Y + chart.Height, "the column ends on the chart");
            var coop = Row(shell, CareerChartPage.CoopKey);
            Assert.True(coop.Y + coop.Height <= chart.Y + chart.Height && column.All(r => r.X + r.Width <= coop.X), "CO-OP stands clear of the column");

            // CO-OP is reached by the arrow walk from the column's top plaque and from the closed log.
            var chartRows = shell.Rows.ToList();
            int coopAt = chartRows.FindIndex(r => r.Key == CareerChartPage.CoopKey);
            foreach (string from in new[] { CareerBridgePage.WaitKey, OriginalLogbookScreen.ClosedLogKey })
            {
                var walked = CSVM.Testing.OriginalWalk.Reachable(chartRows, shell.Lists, chartRows.FindIndex(r => r.Key == from),
                    new System.Collections.Generic.HashSet<string>());
                Assert.True(walked.Contains(coopAt), $"CO-OP is reached from {from}");
            }

            Press(shell, CareerChartPage.CoopKey);
            var rows = shell.Rows;
            var reached = CSVM.Testing.OriginalWalk.Reachable(rows, shell.Lists, shell.Focus, new System.Collections.Generic.HashSet<string>());
            for (int i = 0; i < 3; i++)
            {
                int at = rows.ToList().FindIndex(r => r.Key == CareerCoopPage.GuestKey(i));
                Assert.True(at >= 0 && rows[at].Enabled && reached.Contains(at), $"switch {i} stands and is reached");
            }

            Assert.Contains(rows.ToList().FindIndex(r => r.Key == CareerCoopPage.ChartKey), reached);
        }
        finally
        {
            guests.ForEach(g => g.Discard());
            host.Discard();
        }
    }

    // A guest with leave opens REFIT. When the host starts a sortie the guest's visit ends unbooked. The guest's copy follows
    // the host again, no pick crosses, and the visit is off the guest's Hangar.
    [Fact]
    public void ACareerHostsGuest_RefitsWithLeave_AndTheHostsSortieEndsAnOpenVisitUnbooked()
    {
        var shell = Bridge(out var career, hangar: true);
        var guestShell = Shell(out var followed, out _, hangar: true);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guest = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]);
        shell.StandInNetDoor(host);
        guestShell.StandInNetDoor(guest);
        void Run(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                shell.StepNet(0.0);
                guestShell.StepNet(0.0);
            }
        }

        try
        {
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            guest.Identity.PlayerName = "Gull";
            guest.OpenJoin();
            Run(40);
            Assert.True(guestShell.Logbook!.OpenGuest());
            Run(5);
            Press(shell, OriginalLogbookScreen.TabKey(0));
            Press(shell, CareerChartPage.CoopKey);
            Press(shell, CareerCoopPage.GuestKey(0));
            Press(shell, CareerCoopPage.ChartKey);
            Run(5);

            Press(guestShell, OriginalLogbookScreen.TabKey(2));
            Assert.True(Row(guestShell, CareerHangarPage.RefitRowPrefix + "0").Enabled);
            Press(guestShell, CareerHangarPage.RefitRowPrefix + "0");
            Assert.True(Row(guestShell, CareerRefitPage.BookKey).Enabled);
            int nose = career.Current!.Planes[0].ZoneCapacity(ArmourZone.Nose);
            Assert.True(followed.FitArmour(0, ArmourZone.Nose, (nose / HangarEconomy.ArmourUnitsPerStep) + 1));

            // The host takes a contract and flies it while the visit lies open.
            Assert.True(career.Accept(career.Current.Voyage.Board.Offers.First(o => o.Job != JobType.Duel).Id));
            Press(shell, CareerBridgePage.FlyKey);
            Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
            Run(10);

            Assert.Equal(OriginalScreen.CareerBriefing, guestShell.Screen);
            Assert.Equal(nose, followed.Current!.Planes[0].ZoneCapacity(ArmourZone.Nose));
            Assert.Equal(career.Current.Jobs.ActiveContract?.Id, followed.Current.Jobs.ActiveContract?.Id);
            Assert.Equal(nose, career.Current.Planes[0].ZoneCapacity(ArmourZone.Nose));
            Assert.False(followed.FitArmour(0, ArmourZone.Nose, (nose / HangarEconomy.ArmourUnitsPerStep) + 1));
            Assert.DoesNotContain(guestShell.Rows, r => r.Key == CareerRefitPage.BookKey);
        }
        finally
        {
            guest.Discard();
            host.Discard();
        }
    }

    // G69: back from a co-op contract the guest opens its host's debrief. Its lines are the host's with the guest's own
    // plane's block first in the flight. Nothing on it acts or saves, and CO-OP goes back to its page for good.
    [Fact]
    public void ACareerHostsGuest_OpensTheHostsDebrief_ItsOwnPlaneFirst_ActingOnNothing()
    {
        var shell = Checked(out var career);
        var guestShell = Shell(out var followed, out var guestStore);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guest = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]);
        shell.StandInNetDoor(host);
        guestShell.StandInNetDoor(guest);
        void Run(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                shell.StepNet(0.0);
                guestShell.StepNet(0.0);
            }
        }

        try
        {
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            guest.OpenJoin();
            Run(40);
            Assert.True(guestShell.Logbook!.OpenGuest());
            Run(10);

            // Both are briefed on one charted strike, as both machines build the same draft from the host's career (G70).
            var (map, charted) = ChartedStrike();
            shell.Logbook!.OpenSortie(new CSVM.UI.Campaign.CareerSortieDraft(career, charted, map, _ => 0));
            Press(shell, CareerSortieBriefing.FlightCheckKey);
            guestShell.Logbook!.Sortie.Open(new CSVM.UI.Campaign.CareerSortieDraft(followed, charted, map, _ => 0));
            Run(10);
            int slot = Assert.Single(shell.Logbook!.Sortie.Guests).Slot;
            guest.Pick.Set(guest.Pick.Airframe, true);
            Run(10);
            var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, CareerSortieFlightCheck.LaunchKey));
            int seat = Assert.Single(exit.GuestSeats!);

            // The flight: the captain, an AI wingman and the guest, the guest's plane reported last. A wreck over land leaves salvage.
            Assert.True(host.Reclaim());
            Assert.True(guestShell.Logbook.OpenGuest());
            var state = career.Current!;
            var contract = state.Jobs.ActiveContract!;
            var seats = exit.Order!.Seats;
            int wingman = Enumerable.Range(1, seats.Count - 1).First(s => s != seat);
            int flown = seats[seat].Plane;
            var result = new SortieResult
            {
                PrimaryMet = true,
                Planes =
                {
                    new PlaneReport { Plane = seats[0].Plane, Pilot = state.Hands.Captain.Id, Kills = 3 },
                    new PlaneReport { Plane = seats[wingman].Plane, Pilot = seats[wingman].Pilot?.Id, Kills = 1, ZoneDamage = new[] { 2, 0, 0, 0 } },
                    new PlaneReport { Plane = flown, Guest = slot, Kills = 2, ZoneDamage = new[] { 0, 4, 0, 0 }, PartsHit = PlaneParts.Engine },
                },
                EnemyDowns = { new EnemyDown(0, new GunChoice[4], 1, new System.Collections.Generic.Dictionary<string, int>(), OverLand: true, Bailed: false, ByGang: true, At: (400f, -200f)) },
                Ambush = (300f, 300f),
            };
            string name = state.Planes[flown].Build.Name;
            var outcome = career.CompleteSortie(contract, result)!;

            // A pool for the host's salvage, whatever the one wreck's rolls left.
            state.Spoils.EndSalvage();
            state.Spoils.RestoreSalvage(new[] { new SalvageItem(SalvageKind.Gun, 0, Gun: new GunChoice(2, false)) }, 1);
            Assert.True(shell.Logbook.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 300f, result), outcome)));
            Run(10);

            // The guest's report is the host's, the guest's plane's block moved to the head of THE FLIGHT.
            Assert.Equal(OriginalScreen.CareerDebrief, guestShell.Screen);
            var hostLines = CareerSortieDebrief.Report(shell.Logbook.Debrief!).ToList();
            int at = hostLines.FindIndex(l => l.Text.StartsWith(name + ": 2 kill(s)", StringComparison.Ordinal));
            int end = hostLines.FindIndex(at + 1, l => !l.Text.StartsWith("    ", StringComparison.Ordinal));
            int flight = hostLines.FindIndex(l => l.Text == "THE FLIGHT") + 1;
            Assert.True(at > flight);
            var expected = hostLines.Take(flight).Concat(hostLines.Skip(at).Take(end - at)).Concat(hostLines.Skip(flight).Take(at - flight)).Concat(hostLines.Skip(end)).ToList();
            var report = guestShell.Logbook.Sortie.Report!.Value;
            Assert.Equal(expected, report.Lines);
            Assert.Equal(shell.Logbook.Debrief!.Results.Outcome, report.Outcome);
            var shown = Lines(guestShell);
            Assert.Contains("AFTER-ACTION REPORT", shown);
            Assert.Contains(hostLines[at].Text, shown);
            Assert.Equal(shown.IndexOf("THE FLIGHT") + 1, shown.IndexOf(hostLines[at].Text));

            // The guest's chart is the host's: its title card, the cross where the enemy fell, the ambush ring and both stamps.
            var marks = ChartMarks(shell);
            Assert.Equal(new[] { 2, 16, 1, 1, 1 }, new[] { "cross", "ring", "AMBUSH", "MET", "MISSED" }.Select(k => marks.Count(m => m.StartsWith(k + " ", StringComparison.Ordinal))));
            Assert.Contains(marks, m => m.StartsWith("title ", StringComparison.Ordinal));
            Assert.Equal(marks, ChartMarks(guestShell));

            // The guest's SALVAGE shows the host's pool read-only: each item's name and price, no TAKE or SELL, CO-OP its one row.
            var pool = state.Spoils.Salvage.Select(i => (CareerSalvageContent.Name(career, i), CareerSalvageContent.SellText(state, i))).ToList();
            Assert.NotEmpty(pool);
            Assert.Equal(pool, guestShell.Logbook.Sortie.HeardDebrief!.Salvage);
            Press(guestShell, CareerSortiePage.Key("SALVAGE"));
            Assert.Equal(OriginalScreen.CareerSalvage, guestShell.Screen);
            var sheet = Lines(guestShell);
            Assert.All(pool, p => Assert.Contains(p.Item1, sheet));
            Assert.All(pool, p => Assert.Contains(p.Item2, sheet));
            Assert.DoesNotContain(guestShell.Rows, r => r.Key.StartsWith(CareerSortieDebrief.SalvageTakePrefix, StringComparison.Ordinal) || r.Key.StartsWith(CareerSortieDebrief.SalvageSellPrefix, StringComparison.Ordinal));
            Assert.Equal("TO THE CHART", Row(guestShell, CareerSortieDebrief.SalvageDoneKey).Label);
            Press(guestShell, CareerSortiePage.Key("DEBRIEF"));
            Assert.Equal(OriginalScreen.CareerDebrief, guestShell.Screen);

            // The host's CONTINUE turns to its salvage; the guest's QUEUE ALL is greyed, CO-OP its one way on.
            Assert.Equal("SALVAGE", Row(shell, CareerSortieDebrief.ContinueKey).Label);
            Assert.False(Row(guestShell, CareerSortieDebrief.QueueAllKey).Enabled);
            Assert.DoesNotContain(guestShell.Rows, r => r.Key == CareerSortieDebrief.FlyAgainKey);
            Assert.Equal("TO THE CHART", Row(guestShell, CareerSortieDebrief.ContinueKey).Label);
            foreach (var row in guestShell.Rows.Where(r => r.Key != CareerSortieDebrief.ContinueKey && !r.Key.StartsWith(CareerSortiePage.StepKeyPrefix, StringComparison.Ordinal)).ToList())
            {
                Press(guestShell, row.Key);
            }

            Assert.Equal(OriginalScreen.CareerDebrief, guestShell.Screen);
            Assert.True(followed.Following);
            Assert.Equal(career.Snapshot(), followed.Snapshot());
            Assert.Empty(guestStore.List());

            // The way on lands on the host's Chart, and the debrief left does not open again.
            Press(guestShell, CareerSortieDebrief.ContinueKey);
            Run(10);
            Assert.Equal(OriginalScreen.CareerBridge, guestShell.Screen);
            Assert.Empty(guestStore.List());
        }
        finally
        {
            guest.Discard();
            host.Discard();
        }
    }

    // A career host that closes its network sends its guest to the games list once, whatever page the guest is on. The box
    // saying why stands across frames, so the mouse can press it, and the main menu stays up afterwards.
    [Theory]
    [InlineData("page")]
    [InlineData("log")]
    [InlineData("sortie")]
    [InlineData("debrief")]
    public void ACareerHostClosingItsNetwork_LandsTheGuestOnTheGamesListOnce(string on)
    {
        var shell = Checked(out var career);
        var guestShell = Shell(out var followed, out _);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guest = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]);
        shell.StandInNetDoor(host);
        guestShell.StandInNetDoor(guest);
        void Run(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                shell.StepNet(0.0);
                guestShell.StepNet(0.0);
            }
        }

        try
        {
            var contract = career.Current!.Jobs.ActiveContract!;
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            guest.OpenJoin();
            Run(40);
            Assert.True(guestShell.Logbook!.OpenGuest());
            if (on != "sortie")
            {
                shell.Logbook.OpenTab(1);
            }

            Run(10);
            if (on == "page")
            {
                guestShell.Logbook.Back();
                Assert.Equal(OriginalScreen.CareerGuest, guestShell.Screen);
            }
            else if (on == "debrief")
            {
                var result = new SortieResult { PrimaryMet = true };
                var outcome = career.CompleteSortie(contract, result)!;
                Assert.True(shell.Logbook.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 300f, result), outcome)));
            }

            Run(10);
            Assert.True(guestShell.Logbook.FollowsHost);
            Assert.Equal(on == "debrief", guestShell.Logbook.Sortie.HeardDebrief != null);
            Assert.Equal(on == "sortie", guestShell.Logbook.Sortie.HostDraft != null);

            host.Close();
            for (int i = 0; i < 40 && guest.Stage != NetDoorStage.Failed; i++)
            {
                guestShell.StepNet(0.0);
            }

            Assert.Equal(NetDoorStage.Failed, guest.Stage);
            guestShell.StepNet(0.0);
            Assert.Equal(OriginalScreen.Connection, guestShell.Screen);
            var box = guestShell.Dialog;
            Assert.Equal(guest.Fault, box?.Message);
            guestShell.StepNet(0.0);
            Assert.Same(box, guestShell.Dialog);
            Assert.False(guestShell.Logbook.FollowsHost);
            Assert.False(followed.Following);
            Assert.Null(guestShell.Logbook.Sortie.HostDraft);

            Press(guestShell, OriginalShell.DialogOkKey);
            guestShell.Open(OriginalScreen.TopLevel);
            guestShell.StepNet(0.0);
            Assert.Equal(OriginalScreen.TopLevel, guestShell.Screen);
        }
        finally
        {
            guest.Discard();
            host.Discard();
        }
    }

    [Fact]
    public void TheFlightCheck_IsTheRosterClipboard_FourSeatsWithTheCaptainsPilotCellClosed()
    {
        var shell = Checked(out var career);
        var state = career.Current!;
        var draft = shell.Logbook!.Draft!;

        Assert.Equal(4, draft.Picks.Count);
        for (int seat = 0; seat < 4; seat++)
        {
            Assert.Equal(seat > 0, Row(shell, CareerSortieFlightCheck.PilotKeyPrefix + seat.ToString(System.Globalization.CultureInfo.InvariantCulture)).Enabled);
            Assert.True(Row(shell, CareerSortieFlightCheck.PlaneKey(seat)).Enabled);
            Assert.True(Row(shell, CareerSortieFlightCheck.LoadKey(seat)).Enabled);
        }

        Assert.Equal(state.Hands.Captain.Name, Row(shell, CareerSortieFlightCheck.PilotKeyPrefix + "0").Label);
        Assert.Equal("ChangePlane:2", CareerSortieFlightCheck.PlaneKey(2));
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("clipboard.png.bin", StringComparison.Ordinal));
        var lines = Lines(shell);
        Assert.Contains("FLIGHT ROSTER", lines);
        Assert.Contains("4 of 4 seats fly", lines);
        Assert.Contains("Captain", lines);

        // LAUNCH and BRIEFING stand under the board; the captain's pilot cell lifts nothing.
        Assert.All(new[] { CareerSortieFlightCheck.LaunchKey, CareerSortieFlightCheck.BriefingKey },
            k => Assert.True(Row(shell, k).Y > CareerClipboard<CareerSortieFlightCheck.FlightSheet>.Sheet.Y + CareerClipboard<CareerSortieFlightCheck.FlightSheet>.Sheet.Height));
        Press(shell, CareerSortieFlightCheck.PilotKeyPrefix + "0");
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerSortieFlightCheck.RosterKey);
        Press(shell, CareerSortieFlightCheck.BriefingKey);
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
    }

    [Fact]
    public void TheFlightChecksPilotList_SeatsAFreePilot_AndAPilotWithASeatSwapsPlaces()
    {
        var shell = Checked(out var career, s => s.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(s.Seed, "test-crew", 0), s.Tunes.Crew.StartingSkill, s.Tunes)));
        var state = career.Current!;
        var draft = shell.Logbook!.Draft!;
        var pilots = state.Hands.Crew.Where(c => c.IsPilot).ToList();
        var free = Assert.Single(pilots, p => draft.Picks.All(s => s.Pilot != p.Id));

        // The pilot cell lifts the roster to the list: no pilot, then every pilot, the seat's own washed.
        Press(shell, CareerSortieFlightCheck.PilotKeyPrefix + "1");
        Assert.True(Row(shell, CareerSortieFlightCheck.RosterKey).Enabled);
        Assert.Equal(new[] { "No pilot" }.Concat(pilots.Select(p => p.Name)), shell.Rows.Where(r => r.Key.StartsWith(CareerSortieFlightCheck.PickKeyPrefix, StringComparison.Ordinal)).Select(r => r.Label));
        Assert.Contains("free", Lines(shell));
        Press(shell, Pick(pilots.IndexOf(free) + 1));
        Assert.Equal(free.Id, draft.Picks[1].Pilot);
        Assert.Equal(CareerSortieFlightCheck.PilotKeyPrefix + "1", shell.FocusedKey);

        // Wingman 1 takes wingman 2's pilot, and wingman 2 takes wingman 1's.
        int? one = draft.Picks[1].Pilot, two = draft.Picks[2].Pilot;
        Press(shell, CareerSortieFlightCheck.PilotKeyPrefix + "1");
        Press(shell, Pick(pilots.FindIndex(p => p.Id == two) + 1));
        Assert.Equal((two, one), (draft.Picks[1].Pilot, draft.Picks[2].Pilot));
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerSortieFlightCheck.RosterKey);
    }

    [Fact]
    public void TheFlightChecksPlaneList_SeatsAFreePlane_AndAPlaneWithASeatSwapsPlaces()
    {
        // The last plane grounded as the sortie opens, so three seats fly; then it is mended and stands free.
        var shell = Checked(out var career, s => s.Planes[^1].DamagedParts = PlaneParts.Engine);
        var state = career.Current!;
        var draft = shell.Logbook!.Draft!;
        Assert.Equal(3, draft.Picks.Count);
        Assert.Contains("No seat", Lines(shell));
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerSortieFlightCheck.PlaneKey(3));
        state.Planes[^1].DamagedParts = PlaneParts.None;
        int spare = state.Planes.Count - 1;

        Press(shell, CareerSortieFlightCheck.PlaneKey(1));
        Assert.Equal(state.Planes.Select(p => p.Build.Name), shell.Rows.Where(r => r.Key.StartsWith(CareerSortieFlightCheck.PickKeyPrefix, StringComparison.Ordinal)).Select(r => r.Label));
        Press(shell, Pick(spare));
        Assert.Equal(spare, draft.Picks[1].Plane);
        Assert.Equal(CareerSortieFlightCheck.PlaneKey(1), shell.FocusedKey);

        // Wingman 1 takes the captain's plane, and the captain takes wingman 1's.
        int captains = draft.Picks[0].Plane;
        Press(shell, CareerSortieFlightCheck.PlaneKey(1));
        Press(shell, Pick(captains));
        Assert.Equal((captains, spare), (draft.Picks[1].Plane, draft.Picks[0].Plane));
    }

    [Fact]
    public void TheFlightChecksLists_GreyAHurtPilotAndAPlaneInTheShop_WithWhy()
    {
        var shell = Checked(out var career, s =>
        {
            var hurt = s.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(s.Seed, "test-crew", 0), s.Tunes.Crew.StartingSkill, s.Tunes));
            (hurt.Injury, hurt.InjuryDaysLeft) = (InjuryState.Wounded, 6);
            int last = s.Planes.Count - 1;
            s.Planes[last].DamagedParts = PlaneParts.Engine;
            s.Ledger.Earn(s.Day, LedgerCategory.Sale, s.Workshop.ShopQuote(last).Cost, "test");
            Assert.True(s.Workshop.QueueRepair(last));
        });
        var state = career.Current!;
        int hurtAt = state.Hands.Crew.Where(c => c.IsPilot).ToList().FindIndex(c => !c.IsFit) + 1;

        Press(shell, CareerSortieFlightCheck.PilotKeyPrefix + "1");
        Assert.False(Row(shell, Pick(hurtAt)).Enabled);
        Assert.Contains("Wounded, 6 days left", Lines(shell));
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerSortieFlightCheck.RosterKey);

        Press(shell, CareerSortieFlightCheck.PlaneKey(1));
        Assert.False(Row(shell, Pick(state.Planes.Count - 1)).Enabled);
        Assert.Contains("grounded: in the shop", Lines(shell));
    }

    [Fact]
    public void TheFlightChecksLongPilotList_ScrollsOnTheSheet()
    {
        var shell = Checked(out var career, s =>
        {
            s.Zeppelin.SetLevel(ZeppelinModule.CrewQuarters, Zeppelin.MaxLevel);
            for (int n = 0; n < 10; n++)
            {
                s.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(s.Seed, "test-crew", n), s.Tunes.Crew.StartingSkill, s.Tunes));
            }
        });
        int entries = career.Current!.Hands.Crew.Count(c => c.IsPilot) + 1;

        Press(shell, CareerSortieFlightCheck.PilotKeyPrefix + "1");
        var shown = shell.Rows.Where(r => r.Key.StartsWith(CareerSortieFlightCheck.PickKeyPrefix, StringComparison.Ordinal)).ToList();
        Assert.InRange(shown.Count, 2, entries - 1);
        Assert.All(shown, r => Assert.True(r.Y + r.Height <= CareerClipboard<CareerSortieFlightCheck.FlightSheet>.ListFoot + 2f, r.Key));
        Assert.True(Assert.Single(shell.Lists).Window.Scrolls);
        ((IOriginalScreenHost)shell).FocusKey(shown[^1].Key);
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.Equal(Pick(shown.Count), shell.FocusedKey);
    }

    [Fact]
    public void TheFlightChecksLaunch_IsRefusedWhereTheFlightCheckRefuses_AndLaunchesWhereItAllows()
    {
        var shell = Checked(out var career);
        var state = career.Current!;
        var draft = shell.Logbook!.Draft!;
        var pilot = state.Hands.Crew.First(c => c.Id == draft.Picks[1].Pilot);

        (pilot.Injury, pilot.InjuryDaysLeft) = (InjuryState.Wounded, 3);
        Assert.Null(draft.Order(out string? refusal));
        Assert.False(Row(shell, CareerSortieFlightCheck.LaunchKey).Enabled);
        Assert.Contains(refusal!, Lines(shell));
        Assert.Null(PressFor(shell, CareerSortieFlightCheck.LaunchKey));

        (pilot.Injury, pilot.InjuryDaysLeft) = (InjuryState.None, 0);
        Assert.True(Row(shell, CareerSortieFlightCheck.LaunchKey).Enabled);
        var exit = Assert.IsType<CareerSortieExit>(PressFor(shell, CareerSortieFlightCheck.LaunchKey));
        Assert.Equal(3, exit.Wingmen);
    }

    [Fact]
    public void TheFlightChecksLoadCell_LiftsTheArmourersChit_ARowPerMountAndTheFocusedMountsHoldUnderThem()
    {
        var shell = Armed(out var career, s => s.Hold.AddRockets(ChitRocket, 4));
        var draft = shell.Logbook!.Draft!;
        Assert.Equal(draft.LoadLine(2), Row(shell, CareerSortieFlightCheck.LoadKey(2)).Label);

        Press(shell, CareerSortieFlightCheck.LoadKey(2));
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);
        Assert.Equal(2, draft.AmmoSeat);
        Assert.Contains("ARMOURER'S CHIT", Lines(shell));
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("sheet_chit.png.bin", StringComparison.Ordinal));

        // One row per mount, the ammo board's field keys: each gun group with a gun, then the four pylons (two a wing).
        var build = career.Current!.Planes[draft.Picks[2].Plane].Build;
        var guns = Enumerable.Range(0, CustomPlaneDef.GunSlots).Where(g => build.Guns[g].Calibre != null).ToList();
        var mounts = guns.Concat(new[] { 0, 1, 4, 5 }.Select(c => CustomPlaneDef.GunSlots + c)).ToList();
        Assert.Equal(mounts.Select(Field), shell.Rows.Where(r => r.Key.StartsWith(OriginalWidgets.FieldKeyPrefix, StringComparison.Ordinal)).Select(r => r.Key));
        Assert.Equal(Field(guns[0]), shell.FocusedKey);
        Assert.Equal(Enum.GetValues<AmmoKind>().Select(career.AmmoLabel), Entries(shell).Select(r => r.Label));

        // A pylon pressed: the hold's list turns to the rockets, none first, with the action for every hardpoint.
        Press(shell, Field(CustomPlaneDef.GunSlots));
        Assert.Equal(new[] { "None", career.RocketLabel(ChitRocket) }, Entries(shell).Select(r => r.Label));
        Assert.False(Row(shell, CareerSortieFlightCheck.AllPylonsKey).Enabled);

        // Loads are live, so no ACCEPT: BACK TO THE ROSTER drops the chit onto the roster with the cursor on the load cell.
        Assert.DoesNotContain(shell.Rows, r => r.Key == nameof(BoardButton.AcceptLoadout));
        Press(shell, CareerSortieFlightCheck.RosterKey);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(OriginalWidgets.FieldKeyPrefix, StringComparison.Ordinal));
        Assert.Equal(CareerSortieFlightCheck.LoadKey(2), shell.FocusedKey);
    }

    [Fact]
    public void TheChit_StepsALoadPastTypesTheHoldIsShortOf_AndAPickedLineSetsIt_WhichTheRosterLists()
    {
        var shell = Armed(out var career, s =>
        {
            foreach (int bore in s.Planes.SelectMany(p => p.Build.Guns).Select(g => g.Calibre).OfType<int>().Distinct())
            {
                s.Hold.AddRounds(new AmmoLine(bore, AmmoKind.DumDum), 50);
                s.Hold.AddRounds(new AmmoLine(bore, AmmoKind.Magnesium), 5000);
            }
        });
        var draft = shell.Logbook!.Draft!;
        const int seat = 1;
        var build = career.Current!.Planes[draft.Picks[seat].Plane].Build;
        int gun = Enumerable.Range(0, CustomPlaneDef.GunSlots).First(g => build.Guns[g].Calibre != null), calibre = build.Guns[gun].Calibre!.Value;
        Press(shell, CareerSortieFlightCheck.LoadKey(seat));

        // Short of a full load, dum-dum and armour-piercing stay listed, greyed, dum-dum with the 50 the hold has.
        ((IOriginalScreenHost)shell).FocusKey(Field(gun));
        Assert.Equal(new[] { true, false, false, true }, Entries(shell).Select(r => r.Enabled));
        Assert.Contains("50", Lines(shell));

        // Right steps over both to magnesium, left back to slug, each step written into the seat's order at once.
        shell.Step(new MenuCommands { MoveX = 1 });
        Assert.Equal(AmmoKind.Magnesium, draft.Picks[seat].Guns[gun]);
        Assert.Equal(Field(gun), shell.FocusedKey);
        shell.Step(new MenuCommands { MoveX = -1 });
        Assert.Equal(AmmoKind.Slug, draft.Picks[seat].Guns[gun]);

        // A picked line sets it live; a greyed one does nothing. Back keeps it.
        Press(shell, Entry((int)AmmoKind.DumDum));
        Assert.Equal(AmmoKind.Slug, draft.Picks[seat].Guns[gun]);
        Press(shell, Entry((int)AmmoKind.Magnesium));
        Assert.Equal(AmmoKind.Magnesium, draft.Picks[seat].Guns[gun]);
        var (rounds, cost) = draft.Mount(seat, draft.Picks[seat], gun);
        Assert.True(cost > 0);
        Assert.Equal(5000 - rounds, draft.Left(seat, draft.Picks[seat], new AmmoLine(calibre, AmmoKind.Magnesium)));
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(CareerSortieFlightCheck.LoadKey(seat), shell.FocusedKey);
        Assert.Equal(AmmoKind.Magnesium, draft.Picks[seat].Guns[gun]);

        // The roster's load cell lists the gun's round by the game's abbreviation, on the plane's first gun's row.
        Assert.Equal("EX", draft.LoadRows(seat)[0].Gun);
        Assert.Contains("EX", Lines(shell));
    }

    [Fact]
    public void TheChitOfASeatThatStaysHome_GreysARoundTheHoldHasNoneOf_AndTheStepSkipsIt()
    {
        var shell = Armed(out var career, s =>
        {
            foreach (int bore in s.Planes.SelectMany(p => p.Build.Guns).Select(g => g.Calibre).OfType<int>().Distinct())
            {
                s.Hold.AddRounds(new AmmoLine(bore, AmmoKind.Magnesium), 5000);
            }
        });
        var draft = shell.Logbook!.Draft!;
        const int seat = 1;
        Assert.True(draft.SwapPilot(seat, null));
        Press(shell, CareerSortieFlightCheck.LoadKey(seat));
        int gun = Enumerable.Range(0, CustomPlaneDef.GunSlots).First(g => career.Current!.Planes[draft.Picks[seat].Plane].Build.Guns[g].Calibre != null);

        // Dum-dum and armour-piercing, none in the hold, grey though the seat flies no order; right steps over both.
        ((IOriginalScreenHost)shell).FocusKey(Field(gun));
        Assert.Equal(new[] { true, false, false, true }, Entries(shell).Select(r => r.Enabled));
        shell.Step(new MenuCommands { MoveX = 1 });
        Assert.Equal(AmmoKind.Magnesium, draft.Picks[seat].Guns[gun]);
    }

    [Fact]
    public void TheChit_GreysAMountsLine_WhoseKeptRackTheHoldCannotFill()
    {
        var shell = Armed(out var career, s =>
        {
            foreach (var plane in s.Planes)
            {
                plane.Rockets[0] = ChitRocket;
            }
        });
        Press(shell, CareerSortieFlightCheck.LoadKey(1));
        var lines = shell.Compose().Overlays.SelectMany(o => o.Lines).ToList();
        Assert.Equal(CareerLogbookChrome.Spent, Assert.Single(lines, l => l.Text == career.RocketLabel(ChitRocket)).Colour);
        Assert.Equal(CareerLogbookChrome.Ink, Assert.Single(lines, l => l.Text == "Right wing 1").Colour);
    }

    [Fact]
    public void TheChit_HoverOnlyHighlightsAMount_AClickOpensItsList_AndThePadStepsMountsWithItsButtonsBeside()
    {
        var shell = Armed(out var career, s => s.Hold.AddRockets(ChitRocket, 12));
        Press(shell, CareerSortieFlightCheck.LoadKey(1));
        var guns =Enum.GetValues<AmmoKind>().Select(career.AmmoLabel).ToList();
        var rockets = new[] { "None", career.RocketLabel(ChitRocket) };
        Assert.Equal(guns, Entries(shell).Select(r => r.Label));

        // The pointer over a pylon and off it again leaves the gun's list standing; only a click turns it.
        var pylon = Row(shell, Field(CustomPlaneDef.GunSlots));
        shell.Step(new MenuCommands { Pointer = new MenuPointer(pylon.X + 4f, pylon.Y + 4f, false, false) });
        Assert.Equal(guns, Entries(shell).Select(r => r.Label));
        shell.Step(new MenuCommands { Pointer = new MenuPointer(0f, 0f, false, false) });
        Assert.Equal(guns, Entries(shell).Select(r => r.Label));
        Press(shell, Field(CustomPlaneDef.GunSlots));
        Assert.Equal(rockets, Entries(shell).Select(r => r.Label));

        // Keys step the mounts and the list follows; A on a mount goes into its list at its load. B comes back out.
        ((IOriginalScreenHost)shell).FocusKey(Field(0));
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.Equal(Field(1), shell.FocusedKey);
        Assert.Equal(guns, Entries(shell).Select(r => r.Label));
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.Equal(Field(CustomPlaneDef.GunSlots), shell.FocusedKey);
        Assert.Equal(rockets, Entries(shell).Select(r => r.Label));
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(Entry(0), shell.FocusedKey);
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(Field(CustomPlaneDef.GunSlots), shell.FocusedKey);

        // On the pad the focused mount's load carries the d-pad's left and right.
        Assert.DoesNotContain(shell.Compose().Overlays.SelectMany(o => o.Lines), l => l.Glyph != null);
        shell.Step(new MenuCommands { MoveY = -1, OnPad = true });
        var glyphs = shell.Compose().Overlays.SelectMany(o => o.Lines).Select(l => l.Glyph).OfType<GlyphKey>().ToList();
        Assert.Equal(new[] { ControlGlyphs.PadSideways }, glyphs);
    }

    [Fact]
    public void TheChitsAllHardpointsAction_PutsTheFocusedRocketOnEveryPylonTheHoldFills()
    {
        // Three racks in the hold for four pylons.
        var shell = Armed(out var career, s => s.Hold.AddRockets(ChitRocket, 12));
        var draft = shell.Logbook!.Draft!;
        Press(shell, CareerSortieFlightCheck.LoadKey(1));
        Press(shell, Field(CustomPlaneDef.GunSlots));
        Press(shell, Entry(1));
        Assert.True(Row(shell, CareerSortieFlightCheck.AllPylonsKey).Enabled);

        Press(shell, CareerSortieFlightCheck.AllPylonsKey);
        var pylons = draft.Picks[1].Pylons;
        Assert.Equal(new[] { ChitRocket, ChitRocket, null, null, ChitRocket, null, null, null }, pylons);
        Assert.Equal(0, draft.Left(1, draft.Picks[1], ChitRocket));
        Assert.Equal((4, 4 * career.Current!.Tunes.Market.RocketPrice(ChitRocket)), draft.Mount(1, draft.Picks[1], CustomPlaneDef.GunSlots + 4));

        // On the fourth pylon the rocket stays listed, greyed with what the hold keeps, and a step skips it.
        Press(shell, Field(CustomPlaneDef.GunSlots + 5));
        Assert.False(Row(shell, Entry(1)).Enabled);
        shell.Step(new MenuCommands { MoveX = 1 });
        Assert.Null(draft.Picks[1].Pylons[5]);
    }

    [Fact]
    public void TheChitsRearm_ShowsItsCost_BuysWhatTheKeptLoadsLack_ThenGreys_AndIsRefusedWhileTheTripIsHeld()
    {
        var ap = new AmmoLine(2, AmmoKind.ArmourPiercing);
        var shell = Armed(out var career, s =>
        {
            foreach (var plane in s.Planes)
            {
                plane.GunAmmo[1] = AmmoKind.ArmourPiercing;
            }

            s.Voyage.Shelf.Restore(new[] { new System.Collections.Generic.KeyValuePair<AmmoLine, int>(ap, 3 * PortShelf.RoundsPerPackage(2)) },
                Array.Empty<System.Collections.Generic.KeyValuePair<string, int>>());
        });
        var state = career.Current!;
        var draft = shell.Logbook!.Draft!;
        Press(shell, CareerSortieFlightCheck.LoadKey(1));

        // The kept armour-piercing flies slug for want of stock; one package covers every seat's .50.
        Assert.Equal(AmmoKind.Slug, draft.Picks[1].Guns[1]);
        var rearm = Row(shell, CareerSortieFlightCheck.RearmKey);
        Assert.Equal(("REARM " + CareerWords.Money(state.Market.PackageBuyPrice(ap)), true), (rearm.Label, rearm.Enabled));

        // Raiders holding the trip close the market: REARM greys with the refusal on the chit's foot.
        state.Voyage.Held = (state.Voyage.Moored, new Trip(2, 10, null, Ambush: true));
        shell.Step(new MenuCommands());
        Assert.False(Row(shell, CareerSortieFlightCheck.RearmKey).Enabled);
        Assert.Contains(state.Market.RearmRefusal!, Lines(shell));
        state.Voyage.Held = null;
        shell.Step(new MenuCommands());

        Press(shell, CareerSortieFlightCheck.RearmKey);
        Assert.Equal(PortShelf.RoundsPerPackage(2), state.Hold.RoundsOf(ap));
        Assert.All(draft.Picks.Where((p, seat) => seat == 0 || p.Pilot != null), p => Assert.Equal(AmmoKind.ArmourPiercing, p.Guns[1]));
        rearm = Row(shell, CareerSortieFlightCheck.RearmKey);
        Assert.Equal(("REARM", false), (rearm.Label, rearm.Enabled));
    }

    [Fact]
    public void TheDebrief_StampsEachObjectivesPin_AndPencilsTheWrecksAndTheAmbushWhereTheyCameDown()
    {
        var (shell, map) = Debriefed(out _, result =>
        {
            result.EnemyDowns.Add(Down((400f, -200f)));
            result.EnemyDowns.Add(Down((-1500f, 1000f)));
            result.Ambush = (300f, 300f);
        });

        Assert.Equal(OriginalScreen.CareerDebrief, shell.Screen);
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("clipboard.png.bin", StringComparison.Ordinal));
        Assert.Contains("AFTER-ACTION REPORT", Lines(shell));
        Assert.Contains("Mission Completed", Lines(shell));

        // The primary met, the secondary missed: each pin's stamp hangs under its head.
        var overlays = shell.Compose().Overlays.ToList();
        var page = Assert.Single(overlays, o => o.Pictures.Any(p => p.Art.Name.EndsWith("sortie_sheet.png.bin", StringComparison.Ordinal)));
        var pins = overlays.SelectMany(o => o.Pictures).Where(p => p.Art.Name.EndsWith("pin_objective.png.bin", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, pins.Count);
        var met = Assert.Single(overlays, o => o.Lines.Any(l => l.Text == "MET"));
        var missed = Assert.Single(overlays, o => o.Lines.Any(l => l.Text == "MISSED"));
        foreach (var (stamp, pin) in new[] { (met, pins[0]), (missed, pins[1]) })
        {
            Assert.NotEqual(0f, stamp.Revs);
            Assert.InRange(stamp.Pivot.X - (pin.X + 19f), -0.5f, 0.5f);
            Assert.InRange(stamp.Pivot.Y - (pin.Y + 19f + 15f), -0.5f, 0.5f);
        }

        // A cross for each recorded wreck, and the ring where the ambush came in. Each, carried back through the window's
        // crop, lands where the whole sheet shows it.
        var sheet = CSVM.UI.Campaign.CareerSortieDraft.OnSheet(map);
        var chart = Assert.Single(page.Pictures, p => p.Art.Name == "c2map");
        var crop = chart.Crop!.Value;
        void AssertOn((float X, float Z) world, (float X, float Y) drawn)
        {
            Assert.True(sheet.TryProject(world.X, world.Z, out var on));
            Assert.InRange(crop.X + ((drawn.X - chart.X) / chart.Width * crop.Width) - on.X, -2f, 2f);
            Assert.InRange(crop.Y + ((drawn.Y - chart.Y) / chart.Height * crop.Height) - on.Y, -2f, 2f);
        }

        var crosses = page.Strokes.Where(s => Math.Abs(Math.Abs(s.X2 - s.X1) - 10f) < 0.01f && Math.Abs(Math.Abs(s.Y2 - s.Y1) - 10f) < 0.01f).ToList();
        Assert.Equal(4, crosses.Count);
        AssertOn((400f, -200f), ((crosses[0].X1 + crosses[0].X2) / 2f, (crosses[0].Y1 + crosses[0].Y2) / 2f));
        AssertOn((-1500f, 1000f), ((crosses[2].X1 + crosses[2].X2) / 2f, (crosses[2].Y1 + crosses[2].Y2) / 2f));
        var ring = page.Strokes.Where(s => s.R == CareerLogbookChrome.Alarm.R && s.G == CareerLogbookChrome.Alarm.G).ToList();
        Assert.Equal(16, ring.Count);
        AssertOn((300f, 300f), (ring.Average(s => s.X1), ring.Average(s => s.Y1)));
        Assert.Contains(overlays.SelectMany(o => o.Lines), l => l.Text == "AMBUSH");
    }

    [Fact]
    public void ADebriefWithNoRecordedPositions_PencilsNoCrossAndNoAmbush()
    {
        var (shell, _) = Debriefed(out _, result => result.EnemyDowns.Add(Down(null)));

        var page = Assert.Single(shell.Compose().Overlays, o => o.Pictures.Any(p => p.Art.Name.EndsWith("sortie_sheet.png.bin", StringComparison.Ordinal)));
        Assert.DoesNotContain(page.Strokes, s => Math.Abs(Math.Abs(s.X2 - s.X1) - 10f) < 0.01f && Math.Abs(Math.Abs(s.Y2 - s.Y1) - 10f) < 0.01f);
        Assert.DoesNotContain(page.Strokes, s => s.R == CareerLogbookChrome.Alarm.R && s.G == CareerLogbookChrome.Alarm.G);
        Assert.DoesNotContain("AMBUSH", Text(shell.Compose()));

        // A stamp still stands on each pin.
        Assert.Contains(shell.Compose().Overlays, o => o.Lines.Any(l => l.Text == "MET"));
    }

    [Fact]
    public void TheDebriefStamps_ReadThePrimaryAsTheReportDoes_AndEachSecondaryAsTheEndingCountsIt()
    {
        var mission = Sortie(JobType.Patrol) with
        {
            Objectives = new[]
            {
                new MissionObjective(ObjectiveKind.DestroyWave, true), new MissionObjective(ObjectiveKind.DestroyWave, false, EnemyWave.Reserve),
                new MissionObjective(ObjectiveKind.DestroyAce, false),
            },
        };
        var result = new SortieResult { PrimaryMet = true };

        Assert.Equal(new[] { true, true, false }, CareerSortieDebrief.Stamps(mission, new SortieEnding(true, new[] { mission.Objectives[1] }, false, false, 1f, result)));
        Assert.Equal(new[] { false, false, true }, CareerSortieDebrief.Stamps(mission, new SortieEnding(false, new[] { mission.Objectives[0], mission.Objectives[2] }, false, false, 1f, result)));
    }

    [Fact]
    public void AMultiSiteStrike_PinsAndStampsEachSiteOnItsOwn_AndItsRouteRunsOnToTheNextSite()
    {
        var map = new EscapeMap("c2map", new BriefingPoint(16, 19), new EscapeRect(211, 51, 784, 551), new EscapeRect(-4000, 4000, 4000, -4000));
        var sites = new[]
        {
            new MissionObjective(ObjectiveKind.DestroyTargets, true, Site: 0), new MissionObjective(ObjectiveKind.DestroyTargets, true, Site: 1),
            new MissionObjective(ObjectiveKind.DestroyWave, false),
        };
        var mission = Sortie(JobType.Strike) with
        {
            PlayerStart = new Godot.Vector3(-3000f, 0f, 2000f),
            Targets = new[] { new TargetPlacement("supply_dump", -1000f, 0f, 0), new TargetPlacement("supply_dump", 2000f, -1000f, 0, 1), new TargetPlacement("flak_battery", 2200f, -1000f, 1500, 1) },
            Objectives = sites,
        };

        Assert.Equal(new[] { (-1000f, 0f) }, CSVM.UI.Campaign.CareerSortieDraft.Sites(mission, sites[0]));
        Assert.Equal(new[] { (2000f, -1000f) }, CSVM.UI.Campaign.CareerSortieDraft.Sites(mission, sites[1]));
        Assert.Equal("destroy every ground target at site 2", CareerBriefing.Objective(sites[1]));

        // The first site met and the second not: each stamp reads its own site, though the primary as a whole is unmet.
        var ending = new SortieEnding(false, new[] { sites[0] }, false, true, 1f, new SortieResult { PrimaryMet = false });
        Assert.Equal(new[] { true, false, false }, CareerSortieDebrief.Stamps(mission, ending));

        // The route's dashes run on from the first site's pin to the second's.
        var layers = new BoardLayers();
        var pins = CareerSortieBriefing.ComposePins(map, layers, mission);
        var (a, b) = (pins.First(p => p.Objective == 0), pins.First(p => p.Objective == 1));
        var leg = layers.Strokes.Where(s => OnSegment(s.X1, s.Y1) && OnSegment(s.X2, s.Y2)).ToList();
        Assert.True(leg.Count >= 3, $"{leg.Count} dashes between the site pins at ({a.X:0},{a.Y:0}) and ({b.X:0},{b.Y:0})");

        bool OnSegment(float x, float y)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y, t = (((x - a.X) * dx) + ((y - a.Y) * dy)) / ((dx * dx) + (dy * dy));
            float px = a.X + (t * dx) - x, py = a.Y + (t * dy) - y;
            return t > 0f && t < 1f && ((px * px) + (py * py)) < 0.25f;
        }
    }

    [Fact]
    public void AWaypointPatrol_PinsAndStampsEachWaypoint_AndItsRouteRunsFromWaypointToWaypoint()
    {
        var map = new EscapeMap("c2map", new BriefingPoint(16, 19), new EscapeRect(211, 51, 784, 551), new EscapeRect(-4000, 4000, 4000, -4000));
        var objectives = new[]
        {
            new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: 0), new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: 1),
            new MissionObjective(ObjectiveKind.DestroyWave, true), new MissionObjective(ObjectiveKind.DestroyWave, false, EnemyWave.Reserve),
        };
        var mission = Sortie(JobType.Patrol) with
        {
            PlayerStart = new Godot.Vector3(-3000f, 0f, 2000f),
            Waypoints = new[] { new Godot.Vector3(-1000f, 400f, -500f), new Godot.Vector3(2000f, 400f, -1500f) },
            Objectives = objectives,
        };

        Assert.Equal(new[] { (-1000f, -500f) }, CSVM.UI.Campaign.CareerSortieDraft.Sites(mission, objectives[0]));
        Assert.Equal(new[] { (2000f, -1500f) }, CSVM.UI.Campaign.CareerSortieDraft.Sites(mission, objectives[1]));
        Assert.Equal("reach waypoint 2", CareerBriefing.Objective(objectives[1]));

        // A quit past the first waypoint with the first wave down: each waypoint and the wave read their own, though the primary is unmet.
        var quit = new SortieEnding(false, new[] { objectives[0], objectives[2] }, false, true, 1f, new SortieResult { PrimaryMet = false });
        Assert.Equal(new[] { true, false, true, false }, CareerSortieDebrief.Stamps(mission, quit));
        var won = new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 1f, new SortieResult { PrimaryMet = true });
        Assert.Equal(new[] { true, true, true, false }, CareerSortieDebrief.Stamps(mission, won));

        // The route's dashes run on from the first waypoint's pin to the second's.
        var layers = new BoardLayers();
        var pins = CareerSortieBriefing.ComposePins(map, layers, mission);
        var (a, b) = (pins.First(p => p.Objective == 0), pins.First(p => p.Objective == 1));
        var leg = layers.Strokes.Where(s => OnSegment(s.X1, s.Y1) && OnSegment(s.X2, s.Y2)).ToList();
        Assert.True(leg.Count >= 3, $"{leg.Count} dashes between the waypoint pins at ({a.X:0},{a.Y:0}) and ({b.X:0},{b.Y:0})");

        bool OnSegment(float x, float y)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y, t = (((x - a.X) * dx) + ((y - a.Y) * dy)) / ((dx * dx) + (dy * dy));
            float px = a.X + (t * dx) - x, py = a.Y + (t * dy) - y;
            return t > 0f && t < 1f && ((px * px) + (py * py)) < 0.25f;
        }
    }

    [Fact]
    public void AnExhibitionsDangerZones_ArePinnedEach_WithNoNumberOrRoute()
    {
        var map = new EscapeMap("c2map", new BriefingPoint(16, 19), new EscapeRect(211, 51, 784, 551), new EscapeRect(-4000, 4000, 4000, -4000));
        var mission = Sortie(JobType.Exhibition) with
        {
            PlayerStart = new Godot.Vector3(-3000f, 0f, 2000f),
            Waypoints = new[] { new Godot.Vector3(-1000f, 400f, -500f), new Godot.Vector3(2000f, 400f, -1500f), new Godot.Vector3(500f, 400f, 2500f) },
            Objectives = new[] { new MissionObjective(ObjectiveKind.FlyZones, true) },
        };
        var layers = new BoardLayers();
        Assert.Equal(3, CareerSortieBriefing.ComposePins(map, layers, mission).Count);

        // The start's own mark is every stroke there is: no line leads to a zone or between two.
        var bare = new BoardLayers();
        CareerSortieBriefing.ComposePins(map, bare, mission with { Waypoints = Array.Empty<Godot.Vector3>() });
        Assert.Equal(bare.Strokes.Count, layers.Strokes.Count);
    }

    [Fact]
    public void AWaypointPastTheChartsWindow_IsPinnedAtItsEdge()
    {
        var map = new EscapeMap("c2map", new BriefingPoint(16, 19), new EscapeRect(211, 51, 784, 551), new EscapeRect(-4000, 4000, 4000, -4000));
        var objectives = new[] { new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: 0), new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: 1) };
        var mission = Sortie(JobType.Recon) with
        {
            PlayerStart = new Godot.Vector3(-3000f, 0f, 2000f),
            Waypoints = new[] { new Godot.Vector3(-1000f, 100f, -500f), new Godot.Vector3(9000f, 100f, -1500f) },
            Objectives = objectives,
        };

        var pins = CareerSortieBriefing.ComposePins(map, new BoardLayers(), mission);

        Assert.Equal(new[] { 0, 1 }, pins.Select(p => p.Objective));
        var far = pins.Single(p => p.Objective == 1);
        Assert.InRange(far.X, map.ScreenX1 - 40f, map.ScreenX1);
        Assert.InRange(far.Y, map.ScreenY0, map.ScreenY1);
    }

    [Fact]
    public void TheContractsAid_MoorsAtAnyPortOfTheTable_AndOpensItsBoard()
    {
        foreach (string port in CareerPorts.All.Select(p => p.Id))
        {
            var shell = Shell(out var career);
            Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":contracts-" + port));
            Assert.Equal((OriginalScreen.CareerContracts, port), (shell.Screen, career.Current!.Voyage.Moored.Id));
        }
    }

    // C22: the Legends aids pose the act's pages. FLY THE ACT stands on the Chart while the act runs. LAUNCH leaves for the
    // story mission, and the debrief bills the act's pay, FLY AGAIN on a failure.
    [Theory]
    [InlineData("legends-warning", OriginalScreen.CareerBridge)]
    [InlineData("legends-act", OriginalScreen.CareerBridge)]
    [InlineData("legends-briefing", OriginalScreen.CareerBriefing)]
    [InlineData("legends-flight-check", OriginalScreen.CareerFlightCheck)]
    [InlineData("legends-debrief", OriginalScreen.CareerDebrief)]
    [InlineData("legends-failed", OriginalScreen.CareerDebrief)]
    public void TheLegendsAids_PoseTheActsPages(string aid, OriginalScreen screen)
    {
        var shell = Shell(out var career);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":" + aid));
        Assert.Equal(screen, shell.Screen);
        bool running = aid != "legends-warning";
        Assert.True(screen != OriginalScreen.CareerBridge || running == shell.Rows.Any(r => r.Key == CareerBridgePage.ActKey));
        if (aid == "legends-flight-check")
        {
            var exit = Assert.IsType<LegendsMissionExit>(shell.Logbook.Launch());
            Assert.Equal((0, (Contract?)null), (exit.MissionSeq, exit.Order!.Contract));
        }

        if (shell.Logbook.Debrief is { } debrief)
        {
            Assert.Contains(debrief.BillRows, r => r.Title == "Legends fee");
            Assert.Equal(aid == "legends-failed", shell.Logbook.FlyAgain);
            Assert.Equal(aid == "legends-failed", shell.Rows.Any(r => r.Key == CareerSortieDebrief.FlyAgainKey));
        }

        Assert.NotNull(career.Current!.Legends.Running ?? (running ? null : career.Current.Legends.Warned));
    }

    // #474: the briefing step plays a Legends mission's original briefing on the campaign briefing's own timeline. Arriving
    // starts the reveal and asks for the mission's narration. A twin campaign briefing run on the same frames stands at the
    // same beat. The reveal ends on the end state the later steps show. REPLAY and the contents binding start both over;
    // the flight check reads no narration, and coming back plays it afresh.
    [GameFilesFact(AlsoExtracted = true)]
    public void ALegendsBriefing_PlaysTheCampaignsRevealAndNarration_ReplaysAndStopsOffThePage()
    {
        var data = LegendsData(sounds: true);
        var shell = Shell(out _, out _, data: data);
        var logbook = shell.Logbook!;
        Assert.True(logbook.Pose(CareerPoseAid.Aid + ":legends-briefing"));
        var story = logbook.Draft!.Story!;
        var playing = Assert.IsType<CampaignBriefing>(story.Playing);
        var twin = CampaignBriefing.Load(data, data.Messages, data.Sounds, story.Mission.Seq)!;
        Assert.Equal(twin.NarrationWav, playing.NarrationWav);
        Assert.NotEqual(string.Empty, playing.NarrationWav);
        Assert.Contains(shell.Rows, r => r.Key == CareerSortieBriefing.ReplayKey);

        Assert.True(logbook.AdvanceBriefing(0.05));
        int starts = logbook.NarrationStarts;
        Assert.True(starts > 0);
        Assert.Equal(playing.NarrationWav, logbook.NarrationWav);
        Assert.Equal(0d, playing.Reveal!.Clock);
        Assert.True(UI.Campaign.LegendsBriefing.Frame(playing.Reveal).Pictures.Count < story.Pictures.Count);
        Assert.DoesNotContain(Text(shell.Compose()), l => l.Contains(story.Objectives[0], StringComparison.Ordinal));

        for (int frame = 0; frame < 4000 && !twin.Complete; frame++)
        {
            logbook.AdvanceBriefing(0.05);
            twin.Advance(0.05);
            Assert.Equal((twin.Reveal!.Clock, twin.Reveal.Elements.Count, twin.Reveal.BlockedOnMarker),
                (playing.Reveal.Clock, playing.Reveal.Elements.Count, playing.Reveal.BlockedOnMarker));
        }

        Assert.True(twin.Complete);
        Assert.False(logbook.AdvanceBriefing(0.05));
        Assert.Equal(story.Pictures.Count, UI.Campaign.LegendsBriefing.Frame(playing.Reveal).Pictures.Count);
        Assert.Contains(Text(shell.Compose()), l => l.Contains(story.Objectives[^1], StringComparison.Ordinal));

        Press(shell, CareerSortieBriefing.ReplayKey);
        Assert.Equal((0d, starts + 1), (playing.Reveal.Clock, logbook.NarrationStarts));
        logbook.AdvanceBriefing(1.0);
        shell.Step(new MenuCommands { Contents = true });
        Assert.Equal((0d, starts + 2), (playing.Reveal.Clock, logbook.NarrationStarts));

        Press(shell, CareerSortieBriefing.FlightCheckKey);
        Assert.False(logbook.AdvanceBriefing(0.05));
        Assert.Equal((0, string.Empty), (logbook.NarrationStarts, logbook.NarrationWav));
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        logbook.AdvanceBriefing(1.0);
        Assert.Equal((0d, starts + 3), (playing.Reveal.Clock, logbook.NarrationStarts));
    }

    // #474: without the narration wav a Legends briefing has no cue points to time its reveal. It keeps the end state and
    // offers no REPLAY.
    [ExtractedDataFact]
    public void ALegendsBriefingWithoutItsNarration_ShowsTheEndState()
    {
        var shell = Shell(out _, out _, data: LegendsData(sounds: false));
        var logbook = shell.Logbook!;
        Assert.True(logbook.Pose(CareerPoseAid.Aid + ":legends-briefing"));
        var story = logbook.Draft!.Story!;
        Assert.Null(story.Playing);
        Assert.NotEmpty(story.Pictures);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerSortieBriefing.ReplayKey);
        Assert.False(logbook.AdvanceBriefing(0.05));
        Assert.Equal(0, logbook.NarrationStarts);
    }

    // C22 over C23's seams: a co-op host's act launches its guest in a spare with the wire and the page's order. The guest
    // follows the act's draft onto its own flight check and readies there, though it flies a spare and no draft seat (G59).
    // The act's debrief tells the guest the Legends fee.
    [Fact]
    public void ACoopHostsAct_LaunchesItsGuestInASpare_AndTellsTheLegendsFee()
    {
        var shell = Shell(out var career);
        var guestShell = Shell(out var followed);
        var mesh = CSVM.Net.LoopbackTransport.Mesh(2, CSVM.Net.LoopbackConditions.Perfect, new Random(1));
        var host = new NetPlayFeature((_, _, _) => mesh[0], (_, _) => mesh[0]);
        var guest = new NetPlayFeature((_, _, _) => mesh[1], (_, _) => mesh[1]);
        shell.StandInNetDoor(host);
        guestShell.StandInNetDoor(guest);
        try
        {
            Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":legends-flight-check"));
            const string rocket = "wep_06";
            career.Current!.Hold.AddRockets(rocket, 48);
            foreach (var plane in career.Current.Planes)
            {
                plane.Build.LeftHardpoints = 2;
            }

            career.Save();
            shell.Logbook!.ToggleCoop();
            shell.NetInfo.Draft.GameName = "Gulls";
            Press(shell, OriginalNetInfoBox.OkKey);
            shell.NetInfo.Draft.Callsign = "Captain";
            Press(shell, OriginalNetInfoBox.OkKey);
            guest.OpenJoin();
            for (int i = 0; i < 40; i++)
            {
                shell.StepNet(0.0);
                guest.Step(0.0);
            }

            int slot = Assert.Single(shell.Logbook.Sortie.Guests).Slot;

            // The guest follows the act's draft onto its briefing and flight check, where READY is live.
            Assert.True(guestShell.Logbook!.OpenGuest());
            for (int i = 0; i < 10; i++)
            {
                shell.StepNet(0.0);
                guestShell.StepNet(0.0);
            }

            Assert.Equal(OriginalScreen.CareerBriefing, guestShell.Screen);
            Assert.True(followed.Following);
            Assert.NotNull(guestShell.Logbook.Draft!.Story);
            Press(guestShell, CareerSortieBriefing.FlightCheckKey);
            Assert.Equal(OriginalScreen.CareerFlightCheck, guestShell.Screen);
            Assert.DoesNotContain(guestShell.Rows, r => r.Key.StartsWith(CareerSortieFlightCheck.PilotKeyPrefix, StringComparison.Ordinal) && r.Enabled);

            // Its spare has a seat after the gang's, whose plane and load it alone picks, the rockets out of the host's hold.
            var draft = guestShell.Logbook.Draft!;
            int own = guestShell.Logbook.Sortie.OwnSeat!.Value;
            Assert.True(draft.IsSpare(own));
            Assert.Equal(draft.Picks.Count - 1, own);
            Assert.DoesNotContain(draft.Picks[own].Plane, draft.Picks.Take(own).Select(p => p.Plane));
            Assert.Contains("Spare plane", string.Join("\n", Lines(guestShell)), StringComparison.Ordinal);
            Assert.True(Row(guestShell, CareerSortieFlightCheck.LoadKey(own)).Enabled);
            Assert.False(Row(guestShell, CareerSortieFlightCheck.LoadKey(0)).Enabled);
            Assert.False(Row(shell, CareerSortieFlightCheck.LoadKey(own)).Enabled);
            int cell = Enumerable.Range(0, 8).First(c => SortieOrder.HasPylon(draft.BuildOf(draft.Picks[own].Plane), c));
            var pylons = new string?[8];
            pylons[cell] = rocket;
            draft.Picks[own] = draft.Picks[own] with { Pylons = pylons };
            guestShell.Logbook.Sortie.Picked();
            for (int i = 0; i < 10; i++)
            {
                shell.StepNet(0.0);
                guestShell.StepNet(0.0);
            }

            var hosts = shell.Logbook.Draft!;
            Assert.Equal(rocket, hosts.Picks[own].Pylons[cell]);
            Assert.Null(guestShell.Logbook.Sortie.GuestState(own)!.Value.Refusal);

            // The host taking the guest's spare hands the guest the plane it gives up.
            var (first, second) = (hosts.Picks[0].Plane, hosts.Picks[own].Plane);
            Assert.True(hosts.SeatPlane(0, second));
            hosts.SeatSpareGuests(1);
            Assert.Equal((second, first), (hosts.Picks[0].Plane, hosts.Picks[own].Plane));
            Assert.True(hosts.SeatPlane(0, first));

            // LAUNCH waits for the guest's Ready, as the campaign's FLY MISSION does.
            Assert.False(Row(shell, CareerSortieFlightCheck.LaunchKey).Enabled);
            Assert.True(Row(guestShell, CareerSortieFlightCheck.ReadyKey).Enabled);
            Press(guestShell, CareerSortieFlightCheck.ReadyKey);
            Assert.True(guest.CoopReady);
            for (int i = 0; i < 10; i++)
            {
                shell.StepNet(0.0);
                guestShell.StepNet(0.0);
            }

            Assert.Equal("LAUNCH", Row(shell, CareerSortieFlightCheck.LaunchKey).Label);
            var exit = Assert.IsType<LegendsMissionExit>(PressFor(shell, CareerSortieFlightCheck.LaunchKey));
            Assert.NotNull(exit.Net);
            Assert.NotNull(exit.Order);
            var spare = Assert.Single(exit.Spares!);
            Assert.Equal(second, spare.Plane);

            Assert.True(host.Reclaim());
            var result = new SortieResult
            {
                PrimaryMet = true,
                Planes = { new PlaneReport { Plane = 0, Pilot = career.Current!.Hands.Captain.Id, Kills = 3 }, new PlaneReport { Plane = spare.Plane, Guest = slot, Kills = 1 } },
            };
            var legends = career.CompleteLegends(result)!;
            var ending = new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 300f, result);
            Assert.True(shell.Logbook.ShowDebrief(new CareerDebriefReturn(null, ending, legends.Flown!, Legends: legends)));
            for (int i = 0; i < 10; i++)
            {
                shell.StepNet(0.0);
                guest.Step(0.0);
            }

            Assert.Equal(new[] { "Mission completed", "Kills: 1", "Fee: " + CareerWords.Money(legends.Fee + legends.Bonus) },
                CareerGuestPage.ResultLines(guest.CoopFlow!.Value));

            // Back from the act, the guest's debrief leads its flight with the spare it flew (G69).
            Assert.True(guestShell.Logbook.OpenGuest());
            for (int i = 0; i < 10; i++)
            {
                shell.StepNet(0.0);
                guestShell.StepNet(0.0);
            }

            Assert.Equal(OriginalScreen.CareerDebrief, guestShell.Screen);
            var lines = guestShell.Logbook.Sortie.Report!.Value.Lines.Select(l => l.Text).ToList();
            Assert.StartsWith(career.Current!.Planes[spare.Plane].Build.Name + ": 1 kill(s)", lines[lines.IndexOf("THE FLIGHT") + 1], StringComparison.Ordinal);
            Assert.Equal(CareerSortieDebrief.Report(shell.Logbook.Debrief!).Count, lines.Count);
        }
        finally
        {
            guest.Discard();
            host.Discard();
        }
    }

    // C22: after a flight the menu is built afresh with no draft. The act's debrief rebuilds the flown mission's chart and
    // name from the result's seq, since the act has moved on.
    [Fact]
    public void TheActsDebrief_FromAFreshReturn_RebuildsTheFlownMissionsChart()
    {
        var shell = Shell(out var career);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":legends-act"));
        Assert.Null(shell.Logbook.Draft);
        var state = career.Current!;
        var result = new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0, Pilot = state.Hands.Captain.Id, ZoneDamage = new[] { 0, 0, 0, 0 } } } };
        var legends = career.CompleteLegends(result)!;
        Assert.Equal((0, 1), (legends.Seq, legends.Act.Next));

        var ending = new SortieEnding(true, Array.Empty<MissionObjective>(), false, false, 300f, result);
        Assert.True(shell.Logbook.ShowDebrief(new CareerDebriefReturn(null, ending, legends.Flown!, Legends: legends)));
        Assert.Equal(OriginalScreen.CareerDebrief, shell.Screen);
        Assert.Equal(0, shell.Logbook.Draft?.Story?.Mission.Seq);
        Assert.Equal(new[] { "Legends, Hawaii act:", shell.Logbook.Draft!.Story!.Name + "." }, shell.Logbook.Debrief!.ObjectiveLines.Take(2));    }

    [Fact]
    public void TheContractsAid_RefusesAnUnknownPort_AsAnUnknownPage()
    {
        var shell = Shell(out _);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":contracts-atlantis"));
        Assert.Equal(OriginalScreen.CareerRoster, shell.Screen);
    }

    [Theory]
    [InlineData("debrief")]
    [InlineData("debrief-fates")]
    [InlineData("last-debrief")]
    public void TheDebriefsReport_GivesEveryLineOfTheDebrief_AndScrolls(string aid)
    {
        var shell = Shell(out var career);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":" + aid));
        Assert.Equal(OriginalScreen.CareerDebrief, shell.Screen);
        var debrief = shell.Logbook!.Debrief!;
        var report = CareerSortieDebrief.Report(debrief).Select(l => l.Text + (l.Value.Length > 0 ? " " + l.Value : string.Empty)).ToList();

        // Every line of today's debrief has its place, under the four headings.
        var today = debrief.ObjectiveLines.Concat(debrief.FlightLines).Concat(debrief.BillRows.Select(r => r.Title + (r.Value.Length > 0 ? " " + r.Value : string.Empty)))
            .Concat(debrief.Results.Rows.Select(r => r.Title + " " + r.Value)).ToList();
        Assert.Equal(new[] { "OBJECTIVES", "THE FLIGHT", "THE BILL", "RESULTS" }, report.Except(today));
        Assert.Equal(today.Count + 4, report.Count);
        string expected = aid switch
        {
            "debrief" => "Primary met: ",
            "debrief-fates" => "Double-cross: ",
            _ => "The collectors took the zeppelin. The career is over.",
        };
        Assert.Contains(report, l => l.StartsWith(expected, StringComparison.Ordinal));
        if (aid == "debrief-fates")
        {
            Assert.Contains(report, l => l.EndsWith("gone with the traitor", StringComparison.Ordinal));
            Assert.Contains(report, l => l.EndsWith(" was killed.", StringComparison.Ordinal));
            Assert.Contains(report, l => l.StartsWith("Bounty hunters of ", StringComparison.Ordinal));
        }

        // The sheet shows the report's head, and a report past it scrolls. Its lines are text: no row of the document
        // stands but the two buttons.
        Assert.Contains("OBJECTIVES", Lines(shell));
        var window = Assert.Single(shell.Lists).Window;
        Assert.Equal(report.Count > window.Rows, window.Scrolls);
        Assert.DoesNotContain(shell.Rows, r => window.Contains(r.X + (r.Width / 2f), r.Y + (r.Height / 2f)));
        if (aid == "last-debrief")
        {
            Assert.True(career.Current!.Finished);
            Assert.False(Row(shell, CareerSortieDebrief.QueueAllKey).Enabled);
        }
    }

    [Fact]
    public void AFailedSortiesDebrief_OffersFlyAgainFirst_EvenOnAFinishedCareer_AndAWonOneDoesNot()
    {
        var shell = Shell(out var career);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":last-debrief"));
        Assert.True(career.Current!.Finished);
        var again = Row(shell, CareerSortieDebrief.FlyAgainKey);
        Assert.True(again.Enabled);
        Assert.True(again.X < Row(shell, CareerSortieDebrief.QueueAllKey).X);
        Assert.IsType<CareerFlyAgainExit>(PressFor(shell, CareerSortieDebrief.FlyAgainKey));

        var won = Shell(out _);
        Assert.True(won.Logbook!.Pose(CareerPoseAid.Aid + ":debrief"));
        Assert.DoesNotContain(won.Rows, r => r.Key == CareerSortieDebrief.FlyAgainKey);
    }

    [Fact]
    public void TheDebriefsReport_TakesNoCursor_AndScrollsUnderItsButtons()
    {
        var shell = Shell(out _);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":debrief-fates"));
        var window = Assert.Single(shell.Lists).Window;
        Assert.True(window.Scrolls);

        // One press down from the rail's plate reaches the buttons, past every line of the report.
        ((IOriginalScreenHost)shell).FocusKey(CareerSortiePage.Key("DEBRIEF"));
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.Contains(shell.FocusedKey, new[] { CareerSortieDebrief.QueueAllKey, CareerSortieDebrief.ContinueKey });
        string button = shell.FocusedKey!;

        // On a button, down scrolls the report a line to its foot, the cursor staying put; up scrolls it back to its head.
        for (int i = 0; i < window.LastTop; i++)
        {
            shell.Step(new MenuCommands { MoveY = 1 });
            Assert.Equal(button, shell.FocusedKey);
            Assert.Equal(i + 1, Assert.Single(shell.Lists).Window.Top);
        }

        for (int i = window.LastTop; i > 0; i--)
        {
            shell.Step(new MenuCommands { MoveY = -1 });
            Assert.Equal(button, shell.FocusedKey);
            Assert.Equal(i - 1, Assert.Single(shell.Lists).Window.Top);
        }

        // At the head, up walks on to the rail.
        shell.Step(new MenuCommands { MoveY = -1 });
        Assert.StartsWith(CareerSortiePage.StepKeyPrefix, shell.FocusedKey!, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRightStick_ScrollsTheDebriefsReport_WhereverTheCursorStands()
    {
        var shell = Shell(out _);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":debrief-fates"));
        int last = Assert.Single(shell.Lists).Window.LastTop;
        Assert.True(last > 0);

        // The cursor on the rail's plate, outside the report: the stick scrolls the report and the cursor stays put.
        string plate = CareerSortiePage.Key("DEBRIEF");
        ((IOriginalScreenHost)shell).FocusKey(plate);
        for (int i = 0; i < last + 2; i++)
        {
            shell.Step(new MenuCommands { ScrollY = 1 });
            Assert.Equal(plate, shell.FocusedKey);
        }

        Assert.Equal(last, Assert.Single(shell.Lists).Window.Top);
        shell.Step(new MenuCommands { ScrollY = -1 });
        Assert.Equal(last - 1, Assert.Single(shell.Lists).Window.Top);
        Assert.Equal(plate, shell.FocusedKey);
    }

    [Fact]
    public void TheDebrief_GoesFromTheReportToTheSalvage_ThenToTheChart()
    {
        var shell = Shell(out var career);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":debrief"));
        var state = career.Current!;
        Assert.True(state.Spoils.Salvage.Count > 0);
        Assert.Equal("SALVAGE", Row(shell, CareerSortieDebrief.ContinueKey).Label);

        Press(shell, CareerSortieDebrief.ContinueKey);
        Assert.Equal(OriginalScreen.CareerSalvage, shell.Screen);
        Assert.Contains("SALVAGE", Lines(shell));
        Assert.Contains(CareerSalvageContent.PointsLine(state), Lines(shell));

        // The report's plate turns back to it; Back on the salvage is DONE, the employer taking the rest.
        Press(shell, CareerSortiePage.Key("DEBRIEF"));
        Assert.Equal(OriginalScreen.CareerDebrief, shell.Screen);
        Press(shell, CareerSortieDebrief.ContinueKey);
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(0, shell.Logbook.Tab);
        Assert.Empty(state.Spoils.Salvage);
        Assert.Null(shell.Logbook!.Debrief);
    }

    [Fact]
    public void TheDebriefsSalvageSheet_TakesAndSells_RefusesAnAirframeOnAFullDeck_AndItsLastPickLandsOnTheChart()
    {
        var shell = Shell(out var career);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":salvage"));
        Assert.Equal(OriginalScreen.CareerSalvage, shell.Screen);
        var state = career.Current!;
        state.Zeppelin.SetLevel(ZeppelinModule.HangarDeck, 1);
        Assert.True(state.HangarFull);
        state.Spoils.EndSalvage();
        state.Spoils.RestoreSalvage(
            new[] { new SalvageItem(SalvageKind.Airframe, 2), new SalvageItem(SalvageKind.Gun, 5, Gun: new GunChoice(2, true)), new SalvageItem(SalvageKind.Gun, 5, Gun: new GunChoice(1, false)) }, 35);
        shell.Step(new MenuCommands());
        var items = state.Spoils.Salvage.ToList();
        int airframe = items.FindIndex(i => i.Kind == SalvageKind.Airframe);
        Assert.True(airframe >= 0);

        Assert.False(Row(shell, CareerSortieDebrief.SalvageTakePrefix + airframe).Enabled);
        Assert.Contains(CareerSalvageContent.CostLine(state, items[airframe]), Lines(shell));
        Assert.Equal(CareerSalvageContent.SellText(state, items[0]), Row(shell, CareerSortieDebrief.SalvageSellPrefix + "0").Label);

        // A part taken goes into the hold, its points spent; sales that leave points for nothing more land on the Chart.
        int points = state.Spoils.SalvagePoints, take = items.FindIndex(i => i.Kind != SalvageKind.Airframe && state.Spoils.CanAfford(i));
        Assert.True(take >= 0);
        Press(shell, CareerSortieDebrief.SalvageTakePrefix + take);
        Assert.Equal(points - items[take].Points(state.Tunes), state.Spoils.SalvagePoints);
        Assert.Equal(state.Spoils.Salvage.Count, items.Count - 1);
        Assert.Equal(OriginalScreen.CareerSalvage, shell.Screen);
        for (int n = 0; n < 20 && shell.Screen == OriginalScreen.CareerSalvage; n++)
        {
            Press(shell, shell.Rows.First(r => r.Enabled && r.Key.StartsWith(CareerSortieDebrief.SalvageSellPrefix, StringComparison.Ordinal)).Key);
        }

        Assert.Equal(0, shell.Logbook.Tab);
        Assert.Empty(state.Spoils.Salvage);
    }

    [Fact]
    public void TheDebriefsSalvageSheet_ScrollsALongPool_ByTheWheelAndTheWalk()
    {
        var shell = Shell(out var career);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":salvage-long"));
        Assert.Equal(OriginalScreen.CareerSalvage, shell.Screen);
        var pool = career.Current!.Spoils.Salvage;
        var list = Assert.Single(shell.Lists);
        Assert.True(list.Window.LastTop > 0, "the long pool fits its page");
        string Sell(int i) => CareerSortieDebrief.SalvageSellPrefix + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.DoesNotContain(shell.Rows, r => r.Key == Sell(pool.Count - 1));

        // A walk down off the last showing item scrolls a row and lands on the next item.
        int last = shell.Rows.Select(r => OriginalWidgets.Indexed(r.Key, CareerSortieDebrief.SalvageSellPrefix)).OfType<int>().Max();
        ((IOriginalScreenHost)shell).FocusKey(Sell(last));
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.Equal(1, Assert.Single(shell.Lists).Window.Top);
        Assert.Equal(Sell(last + 1), shell.FocusedKey);

        // The stick scrolls on to the pool's end, its last item a row.
        for (int i = 0; i < pool.Count; i++)
        {
            shell.Step(new MenuCommands { ScrollY = 1 });
        }

        Assert.Contains(shell.Rows, r => r.Key == Sell(pool.Count - 1));
    }

    [Fact]
    public void TheSalvageList_OpensAtItsTop_ForANewDebrief()
    {
        var shell = Shell(out _);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":salvage-long"));
        int Top() => Assert.Single(shell.Lists).Window.Top;
        for (int i = 0; i < 40; i++)
        {
            shell.Step(new MenuCommands { ScrollY = 1 });
        }

        Assert.True(Top() > 0);

        // Another sortie's pool, posed straight over the scrolled one.
        Assert.True(shell.Logbook.Pose(CareerPoseAid.Aid + ":salvage-long"));
        Assert.Equal(OriginalScreen.CareerSalvage, shell.Screen);
        Assert.Equal(0, Top());
    }

    [Fact]
    public void ACareerPagesList_KeepsItsScrollWhileOpen_AndOpensAtItsTopWhenComeBackTo()
    {
        var shell = Shell(out _);
        Assert.True(shell.Logbook!.Pose(CareerPoseAid.Aid + ":crew-scrolled"));
        Assert.Equal(OriginalScreen.CareerCrew, shell.Screen);
        OriginalList Members() => shell.Lists.Single(l => l.Key == CareerLogbookChrome.ListKey);
        Assert.True(Members().Window.LastTop > 0, "the crew fits its page");

        void Away()
        {
            Press(shell, OriginalLogbookScreen.TabKey(1));
            Press(shell, OriginalLogbookScreen.TabKey(3));
            Assert.Equal(OriginalScreen.CareerCrew, shell.Screen);
        }

        // The last member's file lies open: come back to, the list scrolls that pick into view.
        ((IOriginalScreenHost)shell).FocusKey(OriginalLogbookScreen.TabKey(1));
        Members().ScrollTo(0);
        Away();
        Assert.Equal(Members().Window.LastTop, Members().Window.Top);

        // With no file open, the focus moving on the open page, off the list, keeps the reader's scroll.
        shell.Step(new MenuCommands { Back = true });
        ((IOriginalScreenHost)shell).FocusKey(OriginalLogbookScreen.TabKey(1));
        Members().ScrollTo(1);
        shell.Step(new MenuCommands());
        ((IOriginalScreenHost)shell).FocusKey(OriginalLogbookScreen.TabKey(2));
        shell.Step(new MenuCommands());
        Assert.Equal(1, Members().Window.Top);

        // Another tab and back: the list stands at its top.
        Away();
        Assert.Equal(0, Members().Window.Top);
    }

    [Fact]
    public void TheChartsCards_LieTilted_AndTravelTurnsWithItsTag()
    {
        var shell = Bridge(out _);
        Press(shell, CareerChartPage.PortRowPrefix + PortIndex("hollywood"));

        // The telegram, the two notes, the moored note, the two watches and the tag, each at an angle of its own.
        // The tag's thread and pins are two more panels at the tag's own angle.
        var turned = shell.Compose().Overlays.Where(o => o.Revs != 0f).ToList();
        Assert.Equal(9, turned.Count);
        Assert.Equal(7, turned.Select(o => o.Revs).Distinct().Count());
        Assert.All(turned, o => Assert.InRange(Math.Abs(o.Revs * 360f), 0.5f, 5f));
        Assert.Contains(turned, o => o.Lines.Any(l => l.Text == "STANDING ORDERS"));

        // TRAVEL's plaque lies on the tag's card; its row keeps its square hit box and presses as before.
        var tag = Assert.Single(turned, o => o.Pictures.Any(p => p.Art.Name.EndsWith("string_tag.png.bin", StringComparison.Ordinal)));
        Assert.Contains(tag.Lines, l => l.Text == "TRAVEL");
        Assert.True(Row(shell, CareerChartPage.TravelKey).Enabled);

        // Two pushpins at the tag's angle. Turned onto the board, one needle's tip stands within a pixel of Hollywood's
        // marker, its head above it. The other's tip is in a corner of the card, and the thread runs head to head.
        var pinPanel = Assert.Single(turned, o => o.Pictures.Any(p => p.Art.Name.EndsWith("pin_objective.png.bin", StringComparison.Ordinal)));
        var threadPanel = Assert.Single(turned, o => o.Strokes.Any(s => s.Smooth && s.Width < 2f));
        Assert.Equal(tag.Revs, pinPanel.Revs);
        Assert.Equal(tag.Revs, threadPanel.Revs);
        var marker = CareerChartPage.Sheets.PinAt(CareerPorts.All.Single(p => p.Id == "hollywood"));
        var needles = threadPanel.Strokes.Where(s => s.Width < 2f).ToList();
        Assert.Equal(2, needles.Count);
        var tip = Turned(threadPanel, (needles[0].X1, needles[0].Y1));
        Assert.True(Math.Abs(tip.X - marker.X) <= 1f && Math.Abs(tip.Y - marker.Y) <= 1f, $"the needle's tip stands at {tip}, the marker at {marker}");
        Assert.All(needles, n => Assert.Contains(pinPanel.Pictures, p => Math.Abs(p.X + (p.Width / 2f) - n.X2) < 0.01f && Math.Abs(p.Y + (p.Height / 2f) - n.Y2) < 0.01f));
        var body = tag.Pictures.Where(p => p.Art.Name.EndsWith("string_tag.png.bin", StringComparison.Ordinal)).MinBy(p => p.Y)!;
        float left = body.X + 20f, top = body.Y + 20f;
        Assert.Equal(CareerLogbookChrome.TagCorner(left, top, CareerLogbookChrome.TagHeight, (needles[0].X1, needles[0].Y1)), (needles[1].X1, needles[1].Y1));
        Assert.Contains(threadPanel.Strokes, s => s.Width >= 2f && Math.Abs(s.X1 - needles[0].X2) < 0.01f && Math.Abs(s.Y1 - needles[0].Y2) < 0.01f);
    }

    [Fact]
    public void TheHoldBookmark_TurnsToTheHoldsStock_AndTheHangarPlateTurnsBack()
    {
        var shell = Bridge(out var career, hangar: true);
        var hold = career.Current!.Hold;
        hold.AddRounds(new AmmoLine(2, AmmoKind.ArmourPiercing), 1500);
        hold.AddEngines(EngineStock.Of(career.Current.Planes[0].Build.Airframe, career.Current.Planes[0].Build.Engine), 1);
        Press(shell, OriginalLogbookScreen.TabKey(2));

        // The bookmark stands out of the log's right edge; a press turns to the hold, its stock by kind with counts.
        var mark = Row(shell, CareerHangarSpread.HoldKey);
        Assert.True(mark.X + mark.Width > CareerLogbookChrome.LogX + (2f * CareerLogbookChrome.LogHalf), $"the bookmark ends at {mark.X + mark.Width}");
        Press(shell, CareerHangarSpread.HoldKey);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerHangarSpread.PlaneRowPrefix, StringComparison.Ordinal));
        var lines = Lines(shell);
        Assert.Contains("ROUNDS", lines);
        Assert.Contains("ENGINES", lines);
        Assert.DoesNotContain("ROCKETS", lines);
        Assert.Contains("1,500", lines);

        // The HANGAR plate turns back to the deck, and the bookmark again to the hold; Back then turns to the deck.
        Press(shell, OriginalLogbookScreen.TabKey(2));
        Assert.Contains(shell.Rows, r => r.Key.StartsWith(CareerHangarSpread.PlaneRowPrefix, StringComparison.Ordinal));
        Press(shell, CareerHangarSpread.HoldKey);
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerHangar, shell.Screen);
        Assert.Contains(shell.Rows, r => r.Key.StartsWith(CareerHangarSpread.PlaneRowPrefix, StringComparison.Ordinal));
    }

    [Fact]
    public void TheTreasureBookmark_ListsTheTreasuresToSell_AndTheCollection()
    {
        var shell = Bridge(out var career, hangar: true);
        career.Current!.Spoils.StowTreasure(new Treasure(Treasure.Ids[0], 18_000));
        career.Current.Spoils.StowTreasure(new Treasure(Treasure.Ids[1], 21_000, AskedOn: 0));
        Press(shell, OriginalLogbookScreen.TabKey(2));
        Press(shell, CareerHangarSpread.TreasureKey);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerHangarSpread.TreasureKey);
        var lines = Lines(shell);
        Assert.Contains("1, worth $18,000", lines);
        Assert.Contains("1, worth $21,000", lines);
        Assert.Contains("THE COLLECTION", lines);

        // The hold is one press away, and from there the deck, whose cursor lands on the hold's bookmark.
        Press(shell, CareerHangarSpread.HoldKey);
        Assert.Contains("THE HOLD", Lines(shell));
        Press(shell, CareerHangarSpread.HangarKey);
        Assert.Equal(CareerHangarSpread.HoldKey, shell.FocusedKey);
    }

    [Fact]
    public void TheHold_HidesItsBookmark_AndAHangarBookmarkOnTheLeftTurnsBackToTheDeck()
    {
        var shell = Bridge(out _, hangar: true);
        Press(shell, OriginalLogbookScreen.TabKey(2));
        Press(shell, CareerHangarSpread.HoldKey);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerHangarSpread.HoldKey);
        var mark = Row(shell, CareerHangarSpread.HangarKey);
        Assert.Equal("HANGAR", mark.Label);
        Assert.True(mark.X < CareerLogbookChrome.LogX, $"the bookmark starts at {mark.X}");
        Assert.Equal(CareerHangarSpread.HangarKey, shell.FocusedKey);

        Press(shell, CareerHangarSpread.HangarKey);
        Assert.Contains(shell.Rows, r => r.Key.StartsWith(CareerHangarSpread.PlaneRowPrefix, StringComparison.Ordinal));
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerHangarSpread.HangarKey);
        Assert.Equal(CareerHangarSpread.HoldKey, shell.FocusedKey);
    }

    [Fact]
    public void TheHangarSpread_ListsTheDeck_AndReportsOnThePickedPlane()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(2));

        // The planes down the left page by name; the first is shown until another is picked. Under its fit
        // stand the empty queue and the planes whose repair waits, and the four plaques at the right page's foot.
        var planes = shell.Rows.Where(r => r.Key.StartsWith(CareerHangarSpread.PlaneRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(state.Planes.Select(p => p.Build.Name), planes.Select(r => r.Label));
        Assert.All(planes, r => Assert.True(OnPage(r, right: false), r.Key));
        Assert.All(new[] { CareerHangarPage.QueueRowPrefix + "0", CareerHangarPage.QueueAllKey, CareerHangarPage.RefitRowPrefix + "0", CareerHangarPage.StripRowPrefix + "0" },
            k => Assert.True(OnPage(Row(shell, k), right: true), k));
        Assert.Equal("QUEUE REPAIR", Row(shell, CareerHangarPage.QueueRowPrefix + "0").Label);
        Assert.Contains(CareerHangarContent.DeckHeading(state), Lines(shell));
        Assert.Contains(CareerHangarContent.PlaneText(state, 1).State, Lines(shell));
        Assert.Contains(state.Planes[0].Build.Name, Lines(shell));
        Assert.All(CareerHangarContent.FitLines(state, 0), l => Assert.Contains(l, Lines(shell)));
        Assert.Contains(CareerHangarContent.DamageLine(state, 0), Lines(shell));
        Assert.Contains("SHOP QUEUE", Lines(shell));
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerHangarSpread.TicketRowPrefix, StringComparison.Ordinal));
        Assert.Contains(CareerHangarContent.NotQueued(state)!, Lines(shell));
        Assert.All(state.Planes, p => Assert.Contains(p.Build.Name + ", repair ", CareerHangarContent.NotQueued(state)!, StringComparison.Ordinal));

        // A pick washes its row and turns the fit and the plaques to that plane.
        Press(shell, CareerHangarSpread.PlaneRowPrefix + "1");
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Fills), f => f is { R: 255, G: 255, B: 255 } && f.X == planes[1].X && f.Y == planes[1].Y);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerHangarPage.QueueRowPrefix + "0");
        Assert.True(Row(shell, CareerHangarPage.QueueRowPrefix + "1").Enabled);
        Assert.All(CareerHangarContent.FitLines(state, 1), l => Assert.Contains(l, Lines(shell)));
    }

    [Fact]
    public void TheRefitBlueprint_PinsTheTopViewsParts_WithShortWords_AndBackTakesItUp()
    {
        var shell = Bridge(out var career, hangar: true);
        var plane = career.Current!.Planes[0];
        plane.Build.Guns[0] = new GunChoice(2, true);
        plane.DamagedParts = PlaneInstance.GunPart(0);
        var (view, markers, engine) = HoldBlueprint(plane);
        shell.Logbook!.ShowBlueprint(0);

        // The log lies shut on the Hangar tab: no cover and none of the spread's rows.
        Assert.Equal(2, Highlighted(shell));
        Assert.DoesNotContain(shell.Rows, r => r.Key == OriginalLogbookScreen.LogCoverKey || r.Key.StartsWith(CareerHangarSpread.PlaneRowPrefix, StringComparison.Ordinal));

        // A pin on each muzzle of W1 with no line joining them, one on the engine, one under each wing's pylons.
        var board = shell.Compose();
        var pins = Pins(board);
        (float X, float Y) At(Godot.Vector3 v) => CareerRefitBlueprint.OnBoard(view, view.Pixel(v));
        bool Pinned((float X, float Y) at) => pins.Any(p => Math.Abs(p.X + (p.Width / 2f) - at.X) < 0.01f && Math.Abs(p.Y + (p.Height / 2f) - at.Y) < 0.01f);
        Assert.True(Pinned(At(markers["firepoint7"])) && Pinned(At(markers["firepoint8"])) && Pinned(At(engine)));
        Assert.DoesNotContain(board.Overlays.SelectMany(o => o.Strokes), s => Math.Abs(s.X1 - At(markers["firepoint7"]).X) < 0.01f
            && Math.Abs(s.X2 - At(markers["firepoint8"]).X) < 0.01f);
        // The top view's own page is square and sampled smoothly; the paper under it is not.
        var drawing = Assert.Single(board.Overlays, o => o.Linear);
        Assert.Equal(0f, drawing.Revs);
        Assert.DoesNotContain(board.Overlays.Where(o => o.Smooth).SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("blueprint.png.bin", StringComparison.Ordinal));

        // Each parts row is one line in short words; the zones and the per-wing hardpoints label the drawing.
        var lines = Lines(shell);
        Assert.Contains(CareerHangarContent.ShortEngineWords(plane), lines);
        Assert.Equal("Twin ." + HangarEconomy.Calibre(2).ToString(System.Globalization.CultureInfo.InvariantCulture) + ", damaged", CareerHangarContent.ShortGunWords(plane, 0));
        var parts = board.Overlays.SelectMany(o => o.Lines).Where(l => l.X >= CareerRefitBlueprint.Parts.X + 20f && l.X < CareerRefitBlueprint.Parts.X + 40f).ToList();
        Assert.Contains(parts, l => l.Text == CareerHangarContent.ShortGunWords(plane, 0));
        Assert.All(parts, l => Assert.True(l.Marquee && !l.Text.Contains('\n', StringComparison.Ordinal), l.Text));
        Assert.StartsWith("Engine: ", CareerHangarContent.ShortEngineWords(plane), StringComparison.Ordinal);
        Assert.DoesNotContain(" engine ", CareerHangarContent.ShortEngineWords(plane), StringComparison.Ordinal);
        Assert.Contains("NOSE " + CareerHangarContent.ZoneWords(plane, ArmourZone.Nose), lines);
        Assert.Contains("Left hardpoints: " + plane.Build.LeftHardpoints.ToString(System.Globalization.CultureInfo.InvariantCulture), lines);
        Assert.Contains("Right hardpoints: " + plane.Build.RightHardpoints.ToString(System.Globalization.CultureInfo.InvariantCulture), lines);
        Assert.Contains("REFIT SHEET", lines);

        // Back takes the blueprint up and the spread lies open again.
        shell.Step(new MenuCommands { Back = true });
        Assert.Contains(shell.Rows, r => r.Key == OriginalLogbookScreen.LogCoverKey);
    }

    [Fact]
    public void TheRefitPins_AreNoStops_TheFocusedSlotsLight_AndAnEmptySlotsFade()
    {
        var shell = Bridge(out var career, hangar: true);
        var plane = career.Current!.Planes[0];
        plane.Build.Guns[0] = new GunChoice(2, false);
        plane.Build.Guns[3] = default;
        var (view, markers, engine) = HoldBlueprint(plane);
        shell.Logbook!.ShowBlueprint(0);
        (float X, float Y) At(Godot.Vector3 v) => CareerRefitBlueprint.OnBoard(view, view.Pixel(v));
        BoardPicture PinAt(Godot.Vector3 v) =>
            Pins(shell.Compose()).Single(p => Math.Abs(p.X + (p.Width / 2f) - At(v).X) < 0.01f && Math.Abs(p.Y + (p.Height / 2f) - At(v).Y) < 0.01f);
        static bool Lit(BoardPicture pin) => pin.Crop is { X: > 0f };

        // The cursor's stops past the tabs are the work order's: the name box, the nine slots and the two plaques.
        Assert.Equal(
            new[] { CareerRefitPage.NameKey }.Concat(Enumerable.Range(0, CareerRefitBlueprint.Slots).Select(CareerRefitPage.SlotKey))
                .Concat(new[] { CareerRefitPage.BookKey, CareerRefitPage.ScrapKey }),
            shell.Rows.Skip(OriginalLogbookScreen.Tabs.Length).Select(r => r.Key));
        Assert.Equal(CareerRefitPage.SlotKey(CareerRefitBlueprint.EngineSlot), shell.FocusedKey);

        // The engine's pin lights with the focus on its row; a step down to gun 1 lights both its muzzles instead.
        Assert.True(Lit(PinAt(engine)));
        Assert.False(Lit(PinAt(markers["firepoint7"])));
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.Equal(CareerRefitPage.SlotKey(1), shell.FocusedKey);
        Assert.True(Lit(PinAt(markers["firepoint7"])) && Lit(PinAt(markers["firepoint8"])));
        Assert.False(Lit(PinAt(engine)));

        // Gun 4 is empty: its two pins are faded, gun 1's are not.
        Assert.All(new[] { "firepoint1", "firepoint2" }, m => Assert.Equal(0.45f, PinAt(markers[m]).Opacity));
        Assert.Equal(1f, PinAt(markers["firepoint7"]).Opacity);
    }

    [Fact]
    public void TheWorkOrder_ListsEachSlotsChangeHoursAndCost_FromTheWorkshop_EachPickSavedAtOnce()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        var plane = state.Planes[0];
        plane.Build.Guns[0] = new GunChoice(2, false);
        int nose = plane.Build.ArmourNose;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 50000, "test");
        var before = CareerStore.Deserialize(CareerStore.Serialize(state))!.Planes[0];
        int cash = state.Ledger.Cash, held = state.Hold.GunsOf(new GunStock(2)) + 1;
        shell.Logbook!.ShowBlueprint(0);

        // Gun 1's row lifts the parts sheet; its second part, none, takes the gun off into the hold and drops the sheet.
        Press(shell, CareerRefitPage.SlotKey(1));
        Assert.Equal(CareerRefitPage.PickKeyPrefix + "0", shell.FocusedKey);
        Press(shell, CareerRefitPage.PickKeyPrefix + "1");
        Assert.True(plane.Build.Guns[0].IsEmpty);
        Assert.Equal(held, state.Hold.GunsOf(new GunStock(2)));
        Assert.Equal(CareerRefitPage.SlotKey(1), shell.FocusedKey);

        // The armour row lifts the presses; the nose's + buys a press at the catalogue price.
        Press(shell, CareerRefitPage.SlotKey(CareerRefitBlueprint.ArmourSlot));
        Press(shell, CareerRefitPage.StepKey(0, more: true));
        Assert.True(nose + 1 == plane.Build.ArmourNose, state.Workshop.FitRefusal);
        int paid = cash - state.Ledger.Cash;
        Assert.Equal(state.Market.BuyPrice(HangarEconomy.ArmourStepCost), paid);
        Press(shell, CareerRefitPage.BackKey);

        // Saved at once: the store holds both picks before anything is booked.
        Assert.True(career.Open(state.Name));
        Assert.True(career.Current!.Planes[0].Build.Guns[0].IsEmpty);
        Assert.Equal(nose + 1, career.Current.Planes[0].Build.ArmourNose);
        state = career.Current;

        // Each row: what was fitted, the change, the workshop's hours for it and what it paid; the totals under them.
        var parts = state.Workshop.RefitParts(before, state.Planes[0]);
        var lines = Lines(shell);
        Assert.Contains("WORK ORDER", lines);
        Assert.Contains(CareerHangarContent.ShortGunWords(before, 0), lines);
        Assert.Contains(parts.Guns[0].ToString(System.Globalization.CultureInfo.InvariantCulture), lines);
        Assert.Contains(parts.Armour.ToString(System.Globalization.CultureInfo.InvariantCulture), lines);
        Assert.True(parts.Guns[0] > 0 && parts.Armour > 0);
        Assert.Contains(CareerWords.Money(paid), lines);
        Assert.Contains(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} hours in the shop", state.Workshop.RefitHours(before, state.Planes[0])), lines);
        var bill = HangarEconomy.Price(state.Planes[0].Build);
        Assert.Contains(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:N0} of {1:N0} lb", bill.Total.Weight, bill.Capacity), lines);
        Assert.Contains("no change", lines);
    }

    [Fact]
    public void ARefusedPick_IsNamedInRed_AndChangesNothing()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        state.Ledger.TrySpend(state.Day, LedgerCategory.Market, state.Ledger.Cash);
        int nose = state.Planes[0].Build.ArmourNose;
        string saved = career.Snapshot()!;
        shell.Logbook!.ShowBlueprint(0);
        Press(shell, CareerRefitPage.SlotKey(CareerRefitBlueprint.ArmourSlot));

        Press(shell, CareerRefitPage.StepKey(0, more: true));

        Assert.Equal(nose, state.Planes[0].Build.ArmourNose);
        Assert.NotNull(state.Workshop.FitRefusal);
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Lines), l => l.Text == state.Workshop.FitRefusal && l.Colour == CareerLogbookChrome.Alarm);
        Assert.Equal(saved, career.Snapshot());
        Assert.Contains(shell.Rows, r => r.Key == CareerRefitPage.StepKey(0, more: true));
    }

    [Fact]
    public void TheArmourSheet_PressesEachWingsHardpointsApart_AndTheWingsArmourTogether()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        var build = state.Planes[0].Build;
        (build.LeftHardpoints, build.RightHardpoints) = (0, 0);
        int wing = build.ArmourLeftWing;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 50000, "test");
        string entry = career.Snapshot()!;
        shell.Logbook!.ShowBlueprint(0);
        Press(shell, CareerRefitPage.SlotKey(CareerRefitBlueprint.LeftSlot));
        Assert.Equal(CareerRefitPage.StepKey(3, more: true), shell.FocusedKey);

        Press(shell, CareerRefitPage.StepKey(3, more: true));
        Assert.Equal((1, 0), (build.LeftHardpoints, build.RightHardpoints));
        Press(shell, CareerRefitPage.StepKey(4, more: true));
        Press(shell, CareerRefitPage.StepKey(4, more: true));
        Assert.Equal((1, 2), (build.LeftHardpoints, build.RightHardpoints));
        Press(shell, CareerRefitPage.StepKey(4, more: false));
        Assert.Equal((1, 1), (build.LeftHardpoints, build.RightHardpoints));
        Press(shell, CareerRefitPage.StepKey(1, more: false));
        Assert.True((wing - 1, wing - 1) == (build.ArmourLeftWing, build.ArmourRightWing), state.Workshop.FitRefusal);

        // The hardpoints' hours are each wing's own on the work order.
        Press(shell, CareerRefitPage.BackKey);
        var tunes = state.Tunes;
        Assert.Equal(tunes.Market.HardpointHours, state.Workshop.RefitParts(CareerStore.Deserialize(entry)!.Planes[0], state.Planes[0]).LeftHardpoints);
    }

    [Fact]
    public void ThePaintSheet_ChangesThePaintAsThePaintTabDoes_AndApplyToGangCopiesIt()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        Assert.True(state.Planes.Count > 1);
        var build = state.Planes[0].Build;
        shell.Logbook!.ShowBlueprint(0);
        Press(shell, CareerRefitPage.SlotKey(CareerRefitBlueprint.PaintSlot));

        // Ten dropdown boxes, as the paint tab's: the pattern, three colours, three shades and three decals.
        Assert.Equal(Enumerable.Range(0, CareerRefitPage.PaintControls).Select(CareerRefitPage.PaintKey).Order(),
            shell.Rows.Where(r => r.Kind == OriginalRowKind.Dropdown).Select(r => r.Key).Order());
        Assert.Equal(CareerRefitPage.PaintKey(0), shell.FocusedKey);

        // The tab's own rule applied to a copy of the build, which the refit's pick must match.
        void Matches(string before, Func<CustomPlaneDef, bool> tab)
        {
            var twin = CustomPlaneStore.Deserialize(before)!;
            tab(twin);
            Assert.Equal(CustomPlaneStore.Serialize(twin), CustomPlaneStore.Serialize(build));
        }

        // A box opens its list alone, the cursor on the pick standing; a pick changes the paint and closes it.
        int lastSwatch = HangarPaintTables.Default.Swatches.Count - 1;
        foreach (var (control, item, tab) in new (int, int, Func<CustomPlaneDef, bool>)[]
        {
            (0, 1, b => HangarPaint.SetPattern(b, HangarPaint.WearablePatterns(b.Airframe)[1])),
            (1, lastSwatch, b => HangarPaint.SetColour(b, 0, lastSwatch)),
            (4, 2, b => HangarPaint.SetShade(b, 0, 2)),
            (8, 40, b => HangarPaint.SetDecal(b, 1, 40)),
        })
        {
            string before = CustomPlaneStore.Serialize(build);
            Press(shell, CareerRefitPage.PaintKey(control));
            Assert.DoesNotContain(shell.Rows, r => r.Key == CareerRefitPage.BackKey || r.Kind == OriginalRowKind.Dropdown);
            Assert.StartsWith(CareerRefitPage.ItemKeyPrefix, shell.FocusedKey, StringComparison.Ordinal);
            Press(shell, CareerRefitPage.ItemKey(item));
            Matches(before, tab);
            Assert.Equal(CareerRefitPage.PaintKey(control), shell.FocusedKey);
        }

        Assert.False(state.Planes[0].ShippedSkins);

        // Right on a box steps its pick, wrapping, as the tab's sideways step: the last colour steps to the first.
        string last = CustomPlaneStore.Serialize(build);
        Press(shell, CareerRefitPage.PaintKey(1));
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(CareerRefitPage.PaintKey(1), shell.FocusedKey);
        shell.Step(new MenuCommands { MoveX = 1 });
        Matches(last, b => HangarPaint.SetColour(b, 0, 0));
        Assert.Equal(CareerRefitPage.PaintKey(1), shell.FocusedKey);

        Press(shell, CareerRefitPage.GangKey);
        Assert.False(Row(shell, CareerRefitPage.GangKey).Enabled);
        Assert.All(state.Planes.Skip(1), p => Assert.Equal(build.PaintColours, p.Build.PaintColours));
        Assert.True(career.Open(state.Name));
        Assert.Equal(build.PaintColours, career.Current!.Planes[1].Build.PaintColours);

        // The next paint change makes APPLY TO GANG live again.
        Press(shell, CareerRefitPage.PaintKey(8));
        Press(shell, CareerRefitPage.ItemKey(41));
        Assert.True(Row(shell, CareerRefitPage.GangKey).Enabled);
    }

    [Fact]
    public void APaintPick_KeepsTheBlueprintsTopView_EveryFrameComposingTheSettledPagesLayers()
    {
        var shell = Bridge(out var career, hangar: true);
        var plane = career.Current!.Planes[0];
        HoldBlueprint(plane);
        shell.Logbook!.ShowBlueprint(0);
        Press(shell, CareerRefitPage.SlotKey(CareerRefitBlueprint.PaintSlot));
        int settled = shell.Compose().Overlays.Count;

        // Each frame keeps the top view's page and the settled page's count, with no condition report on the paper.
        void Frame(string step)
        {
            var board = shell.Compose();
            Assert.True(settled == board.Overlays.Count, step);
            Assert.True(board.Overlays.Count(o => o.Linear) == 1, step);
            Assert.True(!board.Overlays.SelectMany(o => o.Lines).Any(l => l.X == CareerRefitBlueprint.Drawing.X + 20f && l.Y == CareerRefitBlueprint.Drawing.Y + 20f), step);
        }

        int lastSwatch = HangarPaintTables.Default.Swatches.Count - 1;
        foreach (var (control, item) in new[] { (0, 1), (1, lastSwatch), (4, 2), (8, 40) })
        {
            Press(shell, CareerRefitPage.PaintKey(control));
            Press(shell, CareerRefitPage.ItemKey(item));
            Frame($"box {control}, item {item}");
            shell.Step(new MenuCommands { MoveX = 1 });
            Frame($"box {control} stepped");
        }
    }

    [Fact]
    public void ThePaintSheet_DrawsItsSwatchesAndDecalTiles_AndItsListsEverySwatchAndDecal()
    {
        var shell = Bridge(out var career, hangar: true);
        var build = career.Current!.Planes[0].Build;
        build.NoseDecal = 12;
        shell.Logbook!.ShowBlueprint(0);
        Press(shell, CareerRefitPage.SlotKey(CareerRefitBlueprint.PaintSlot));

        var board = shell.Compose();
        var tables = HangarPaintTables.Default;
        var shade = tables.Resolve(build.PaintColours[0], build.PaintShades[0]);
        var box = Row(shell, CareerRefitPage.PaintKey(4));
        Assert.Contains(board.Overlays.SelectMany(o => o.Fills), f => Math.Abs(f.X - box.X - 2f) < 0.01f && !f.Border && (f.R, f.G, f.B) == (shade.R, shade.G, shade.B));
        Assert.Contains(board.Overlays.SelectMany(o => o.Pictures), p => p.Art.Name == CareerDecalGrid.DecalArt && p.Frame == 12);

        // A colour's list holds every swatch in its default shade, as the tab's 27-row list.
        Press(shell, CareerRefitPage.PaintKey(1));
        Assert.Equal(tables.Swatches.Count, shell.Rows.Count(r => r.Key.StartsWith(CareerRefitPage.ItemKeyPrefix, StringComparison.Ordinal)));
        var fills = shell.Compose().Overlays.SelectMany(o => o.Fills).Where(f => !f.Border).ToList();
        Assert.All(Enumerable.Range(0, tables.Swatches.Count), i => Assert.Contains(fills, f =>
            (f.R, f.G, f.B) == (tables.Resolve(i, tables.DefaultShadeFor(i)).R, tables.Resolve(i, tables.DefaultShadeFor(i)).G, tables.Resolve(i, tables.DefaultShadeFor(i)).B)));

        // A click off closes it; the nose decal's grid lays all fifty tiles inside the sheet.
        Assert.True(shell.Logbook.CloseDropdown());
        Assert.Equal(CareerRefitPage.PaintKey(1), shell.FocusedKey);
        Press(shell, CareerRefitPage.PaintKey(7));
        var tiles = shell.Rows.Where(r => r.Key.StartsWith(CareerRefitPage.ItemKeyPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(HangarPaintTables.DecalCount, tiles.Count);
        Assert.Equal(CareerRefitPage.ItemKey(12), shell.FocusedKey);
        var sheet = CareerClipboard<CareerRefitPage.RefitSheet>.Sheet;
        Assert.All(tiles, t => Assert.True(t.Y >= sheet.Y && t.Y + t.Height <= sheet.Y + sheet.Height && t.X + t.Width <= sheet.X + sheet.Width, t.Key));
        var frames = shell.Compose().Overlays.SelectMany(o => o.Pictures).Where(p => p.Art.Name == CareerDecalGrid.DecalArt).Select(p => p.Frame).ToHashSet();
        Assert.True(Enumerable.Range(0, HangarPaintTables.DecalCount).All(frames.Contains));
    }

    [Fact]
    public void ThePartsSheet_DescribesTheFocusedPart_WithTheHangarsFigures_ForAnEngineAndAGun()
    {
        var shell = Bridge(out var career, hangar: true);
        var build = career.Current!.Planes[0].Build;
        (build.Engine, build.Guns[0]) = (4, new GunChoice(2, true));
        shell.Logbook!.ShowBlueprint(0);

        // The fitted engine's top speed and nitro, as the hangar's ENGINE box reads them.
        Press(shell, CareerRefitPage.SlotKey(CareerRefitBlueprint.EngineSlot));
        var lines = Lines(shell);
        Assert.Contains(string.Format(System.Globalization.CultureInfo.InvariantCulture, "TOP SPEED: {0} m.p.h.", HangarEconomy.PowerStat(build.Airframe, 4)), lines);
        Assert.Contains("NITRO-BOOST: Yes", lines);
        Press(shell, CareerRefitPage.BackKey);

        // Gun 1's fitted twin .50: its calibre, fire rate, range and ammunition.
        Press(shell, CareerRefitPage.SlotKey(1));
        var gun = HangarEconomy.GunFigures(build.Guns[0]);
        lines = Lines(shell);
        Assert.Contains("CALIBER: " + HangarEconomy.Calibre(2).ToString(System.Globalization.CultureInfo.InvariantCulture), lines);
        Assert.Contains("FIRE RATE: " + gun.Rate.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "/sec.", lines);
        Assert.Contains(string.Format(System.Globalization.CultureInfo.InvariantCulture, "RANGE: {0} ft.", gun.Range), lines);
        Assert.Contains(string.Format(System.Globalization.CultureInfo.InvariantCulture, "AMMO: {0} rounds", gun.Ammo), lines);
    }

    [Fact]
    public void TheWorkOrder_NamesEachGunSlotByTheAirframesOwnTitle()
    {
        // IDS_AIRFRAMEGUNGROUPNAMES, 3060 to 3079 (docs/formats/markers.md).
        string[] names =
        {
            "Nose Turret", "Inner Wing Guns", "Outer Wing Guns", "Lower Nose Guns", "Upper Nose Guns", "Center Guns", "Right Fuselage Guns",
            "Right Wing Guns", "Left Wing Guns", "Outer Wing Guns 2", "Inner Wing Guns 2", "Nose Guns", "Nose Guns 2", "Rear Turret",
            "Low Inner Wing Guns", "Low Outer Wing Guns", "Upper Inner Wing Guns", "Upper Outer Wing Guns", "Center Guns 2", "Middle Wing Guns",
        };
        var strings = CSVM.Mech3.Files.UiStrings.Parse(System.Text.Json.JsonSerializer.Serialize(
            names.Select((text, i) => new { id = 3060 + i, dll = CSVM.Mech3.Files.UiStrings.Table, text })));
        var shell = Bridge(out var career, hangar: true, strings: strings);
        var stats = HangarEconomy.StatsFor(career.Current!.Planes[0].Build);
        shell.Logbook!.ShowBlueprint(0);

        var titles = Enumerable.Range(0, 4).Select(slot => names[stats.SlotTitle(slot) - 3060]).ToList();
        Assert.Equal(titles, Enumerable.Range(1, 4).Select(slot => Row(shell, CareerRefitPage.SlotKey(slot)).Label));
        Assert.All(titles, title => Assert.Contains(title, Lines(shell)));
        Press(shell, CareerRefitPage.SlotKey(1));
        Assert.Contains(titles[0].ToUpperInvariant(), Lines(shell));
    }

    [Fact]
    public void TheNameBox_RenamesThePlane_AndRefusesAnotherPlanesName()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        string other = state.Planes[1].Build.Name;
        shell.Logbook!.ShowBlueprint(0);
        Press(shell, CareerRefitPage.NameKey);
        Assert.True(shell.CapturingText);

        shell.Step(new MenuCommands { Typed = "x" });
        Assert.EndsWith("x", state.Planes[0].Build.Name, StringComparison.Ordinal);
        Assert.True(career.Open(state.Name));
        Assert.EndsWith("x", career.Current!.Planes[0].Build.Name, StringComparison.Ordinal);
        state = career.Current;

        // Another plane's name stays in the box with its reason in red; the plane keeps its last good name.
        for (int i = 0; i < 40; i++)
        {
            shell.Step(new MenuCommands { Erase = true });
        }

        shell.Step(new MenuCommands { Typed = other });
        Assert.Equal(other, Row(shell, CareerRefitPage.NameKey).Label);
        Assert.NotEqual(other, state.Planes[0].Build.Name);
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Lines), l => l.Text == "Another plane carries that name" && l.Colour == CareerLogbookChrome.Alarm);
    }

    [Fact]
    public void EveryWayOutOfTheRefit_AsksFirstWhenTheCareerChanged_AndLeavesAtOnceWhenNot()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        state.Planes[0].Build.Guns[0] = new GunChoice(2, false);
        string entry = career.Snapshot()!;
        var hangar = OriginalScreen.CareerHangar;
        var ways = new (Action Leave, OriginalScreen Lands)[]
        {
            (() => Press(shell, CareerRefitPage.ScrapKey), hangar),
            (() => shell.Step(new MenuCommands { Back = true }), hangar),
            (() => Press(shell, OriginalLogbookScreen.TabKey(3)), OriginalLogbookScreen.Tabs[3].Screen),
            (() => shell.Step(new MenuCommands { NextTab = true }), OriginalLogbookScreen.Tabs[3].Screen),
            (() => shell.Step(new MenuCommands { PreviousTab = true }), OriginalLogbookScreen.Tabs[1].Screen),
        };
        bool OnTheTable() => shell.Rows.Any(r => r.Key == CareerRefitPage.ScrapKey);

        foreach (var (leave, lands) in ways)
        {
            // Nothing changed: no box, the visit is off the table at once.
            shell.Logbook!.ShowBlueprint(0);
            leave();
            Assert.Null(shell.Dialog);
            Assert.False(OnTheTable());
            Assert.Equal(lands, shell.Screen);

            // A gun taken off: the box asks. Stay keeps the visit and its change; Scrap it puts the career back and leaves.
            shell.Logbook.ShowBlueprint(0);
            Press(shell, CareerRefitPage.SlotKey(1));
            Press(shell, CareerRefitPage.PickKeyPrefix + "1");
            leave();
            Assert.NotNull(shell.Dialog);
            Press(shell, OriginalShell.DialogNoKey);
            Assert.True(OnTheTable() && career.Current!.Planes[0].Build.Guns[0].IsEmpty && shell.Screen == hangar);
            leave();
            Press(shell, OriginalShell.DialogOkKey);
            Assert.Equal(entry, career.Snapshot());
            Assert.False(OnTheTable());
            Assert.Equal(lands, shell.Screen);
        }

        // Book it keeps the change and queues its hours, then goes where the press was going.
        shell.Logbook!.ShowBlueprint(0);
        Press(shell, CareerRefitPage.SlotKey(1));
        Press(shell, CareerRefitPage.PickKeyPrefix + "1");
        shell.Step(new MenuCommands { NextTab = true });
        Press(shell, OriginalShell.DialogYesKey);
        Assert.Equal(OriginalLogbookScreen.Tabs[3].Screen, shell.Screen);
        Assert.True(career.Current!.Planes[0].Build.Guns[0].IsEmpty);
        Assert.Single(career.Current.Workshop.Shop);
    }

    [Fact]
    public void BookTheWork_QueuesItsHours()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        state.Planes[0].Build.Guns[0] = new GunChoice(2, false);
        string entry = career.Snapshot()!;

        // BOOK THE WORK keeps the gun off and queues the hours of taking it off; the spread lies open on REFIT.
        shell.Logbook!.ShowBlueprint(0);
        Press(shell, CareerRefitPage.SlotKey(1));
        Press(shell, CareerRefitPage.PickKeyPrefix + "1");
        Press(shell, CareerRefitPage.BookKey);
        Assert.Contains(shell.Rows, r => r.Key == OriginalLogbookScreen.LogCoverKey);
        Assert.True(career.Open(state.Name));
        var booked = career.Current!;
        Assert.True(booked.Planes[0].Build.Guns[0].IsEmpty);
        int hours = booked.Workshop.RefitHours(CareerStore.Deserialize(entry)!.Planes[0], booked.Planes[0]);
        Assert.Equal(new ShopJob(booked.Planes[0].Build.Name, 0, hours, Repair: false), Assert.Single(booked.Workshop.Shop));
    }
    [Fact]
    public void TheRefitBlueprint_BeforeItsTopViewLands_WritesTheConditionReportOnTheBarePaper()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        state.Planes[0].Build.LeftHardpoints = 3;
        shell.Logbook!.ShowBlueprint(0);

        var lines = Lines(shell);
        Assert.All(CareerHangarContent.FitLines(state, 0), l => Assert.Contains(l, lines));
        Assert.DoesNotContain(shell.Compose().Overlays.SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("slot_pin.png.bin", StringComparison.Ordinal));
    }

    [Fact]
    public void TheHangarSpread_QueuesMovesUpDropsAndQueuesAll_OnThePickedTicket()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var names = state.Planes.Select(p => p.Build.Name).ToList();
        Press(shell, OriginalLogbookScreen.TabKey(2));
        Assert.All(state.Planes, p => Assert.True(p.NeedsRepair));
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerHangarPage.RefitRowPrefix, StringComparison.Ordinal));
        Assert.False(Row(shell, CareerHangarPage.StripRowPrefix + "0").Enabled);

        // QUEUE REPAIR makes the first ticket, picked, with UP and FIRST greyed at the front and DROP live.
        Press(shell, CareerHangarPage.QueueRowPrefix + "0");
        Assert.True(state.Workshop.QueuedForRepair(0));
        Assert.False(Row(shell, CareerHangarPage.QueueRowPrefix + "0").Enabled);
        Assert.Equal(names[0], Row(shell, CareerHangarSpread.TicketRowPrefix + "0").Label);
        Assert.True(OnPage(Row(shell, CareerHangarSpread.TicketRowPrefix + "0"), right: true));
        Assert.False(Row(shell, CareerHangarPage.UpRowPrefix + "0").Enabled);
        Assert.False(Row(shell, CareerHangarPage.FirstRowPrefix + "0").Enabled);
        Assert.True(Row(shell, CareerHangarPage.DropRowPrefix + "0").Enabled);

        // The second plane's ticket joins behind and carries the buttons once picked; UP takes it to the front.
        Press(shell, CareerHangarSpread.PlaneRowPrefix + "1");
        Press(shell, CareerHangarPage.QueueRowPrefix + "1");
        Assert.Equal(names, state.Workshop.Shop.Select(j => j.Plane));
        Assert.Equal(names, shell.Rows.Where(r => r.Key.StartsWith(CareerHangarSpread.TicketRowPrefix, StringComparison.Ordinal)).Select(r => r.Label));
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerHangarPage.DropRowPrefix + "0");
        Assert.False(Row(shell, CareerHangarPage.QueueAllKey).Enabled);
        Press(shell, CareerHangarPage.UpRowPrefix + "1");
        Assert.Equal(names[1], state.Workshop.Shop[0].Plane);
        Assert.Equal(names[1], Row(shell, CareerHangarSpread.TicketRowPrefix + "0").Label);

        // A press on the second ticket picks its plane, and FIRST takes it back to the front; saved.
        Press(shell, CareerHangarSpread.TicketRowPrefix + "1");
        Assert.True(Row(shell, CareerHangarPage.FirstRowPrefix + "0").Enabled);
        Press(shell, CareerHangarPage.FirstRowPrefix + "0");
        Assert.Equal(names, state.Workshop.Shop.Select(j => j.Plane));
        Assert.True(career.Open(state.Name));
        Assert.Equal(names, career.Current!.Workshop.Shop.Select(j => j.Plane));

        // DROP takes the picked ticket out and names its plane under the tickets; both out, no ticket stands.
        state = career.Current;
        Press(shell, CareerHangarPage.DropRowPrefix + "0");
        Assert.Equal(new[] { names[1] }, state.Workshop.Shop.Select(j => j.Plane));
        Assert.Contains(Lines(shell), l => l.StartsWith("Not queued: " + names[0] + ", repair ", StringComparison.Ordinal));
        Press(shell, CareerHangarSpread.TicketRowPrefix + "0");
        Press(shell, CareerHangarPage.DropRowPrefix + "1");
        Assert.Empty(state.Workshop.Shop);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerHangarSpread.TicketRowPrefix, StringComparison.Ordinal));
        Press(shell, CareerHangarPage.QueueAllKey);
        Assert.Equal(names, state.Workshop.Shop.Select(j => j.Plane));
    }

    [Fact]
    public void TheHangarSpread_TicketsShowEachWorkOrdersJobHoursAndDoneDay_OneTicketForARepairAndARefit()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        CareerPoseAid.FillSeats(state);
        state.Planes[2].DamagedParts = PlaneParts.Engine;
        Assert.True(state.Workshop.QueueRepair(0));
        Assert.True(state.Workshop.Strip(0));
        Assert.True(state.Workshop.Strip(1));
        Assert.True(state.Workshop.QueueRepair(2));
        Press(shell, OriginalLogbookScreen.TabKey(2));

        // Three work orders, the first plane's repair and refit one order: one ticket each, in work order.
        var tickets = CareerHangarContent.Tickets(state);
        Assert.Equal(new[] { 1, 2, 3 }, tickets.Select(t => t.Number));
        Assert.Equal(new[] { 0, 1, 2 }, tickets.Select(t => t.Plane));
        Assert.Equal(new[] { "repair and refit", "refit", "repair" }, tickets.Select(t => t.Job));
        Assert.Equal(tickets.Select(t => t.Name), shell.Rows.Where(r => r.Key.StartsWith(CareerHangarSpread.TicketRowPrefix, StringComparison.Ordinal)).Select(r => r.Label));
        Assert.All(tickets, t => Assert.Contains(t.Job + ", " + t.Hours, Lines(shell)));
        Assert.Contains(CareerHangarContent.RateLine(state), Lines(shell));
        Assert.StartsWith("Damaged: ", CareerHangarContent.DamageLine(state, 0), StringComparison.Ordinal);
        Assert.EndsWith(
            string.Format(System.Globalization.CultureInfo.InvariantCulture, " armour; repair {0} h, {1} and refit {2} h.",
                state.Workshop.ShopQuote(0).Hours, CareerWords.Money(state.Workshop.ShopQuote(0).Cost), state.Workshop.Shop[0].Refit),
            CareerHangarContent.DamageLine(state, 0), StringComparison.Ordinal);
        Assert.Equal("Damaged: engine; repair " + state.Workshop.ShopQuote(2).Hours + " h, " + CareerWords.Money(state.Workshop.ShopQuote(2).Cost) + ".",
            CareerHangarContent.DamageLine(state, 2));

        // The tickets stand on the planes left out, the last nearest the plaques, a short queue growing upward.
        var rows = shell.Rows.Where(r => r.Key.StartsWith(CareerHangarSpread.TicketRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.True(rows.Zip(rows.Skip(1)).All(p => p.First.Y < p.Second.Y));
        Assert.True(rows[^1].Y + rows[^1].Height < Row(shell, CareerHangarPage.QueueRowPrefix + "0").Y - 30f);

        // Each ticket's hours are its job's left. Its done day is the day the queue, worked day by day, lets the plane go.
        var orders = state.Workshop.WorkOrders();
        Assert.Equal(Enumerable.Range(0, 3).Select(state.Workshop.ShopHoursLeft), orders.Select(o => o.HoursLeft));
        Assert.All(tickets.Zip(orders), p => Assert.StartsWith(p.Second.HoursLeft + " h, done day " + p.Second.DoneDay, p.First.Hours, StringComparison.Ordinal));
        var done = new int?[3];
        for (int day = 0; day < 120 && done.Any(d => d == null); day++)
        {
            state.Jobs.PendingEvent = null;
            state.AdvanceDays(1);
            for (int i = 0; i < 3; i++)
            {
                done[i] ??= state.Planes[i].InShop ? null : state.Day;
            }
        }

        Assert.Equal(orders.Select(o => o.DoneDay), done);
    }

    [Fact]
    public void TheHangarSpread_RefitStripsAGunIntoTheHold_AndTheReportFindsItThere()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        var plane = state.Planes[0];
        const int slot = 0;
        plane.Build.Guns[slot] = new GunChoice(2, false);
        var stock = new GunStock(2);
        int held = state.Hold.GunsOf(stock) + 1;
        Press(shell, OriginalLogbookScreen.TabKey(2));

        // REFIT opens the plane's work order on the table; the gun's parts sheet's second part, past the mounted gun, takes it off.
        Press(shell, CareerHangarPage.RefitRowPrefix + "0");
        Assert.Equal(OriginalScreen.CareerHangar, shell.Screen);
        Assert.Contains("WORK ORDER", Lines(shell));
        Press(shell, CareerRefitPage.SlotKey(slot + 1));
        Press(shell, CareerRefitPage.PickKeyPrefix + "1");
        Assert.True(plane.Build.Guns[slot].IsEmpty);
        Assert.Equal(held, state.Hold.GunsOf(stock));

        // BOOK THE WORK lands back on the spread with the gun in the hold, saved, and the taking-off queued as refit work.
        Press(shell, CareerRefitPage.BookKey);
        Assert.Equal(OriginalScreen.CareerHangar, shell.Screen);
        Press(shell, CareerHangarSpread.HoldKey);
        Assert.Equal(held, HeldCount(shell, CareerWords.GunName(stock)));
        Assert.True(career.Open(state.Name));
        Assert.Equal(held, career.Current!.Hold.GunsOf(stock));
        Assert.True(career.Current.Planes[0].Build.Guns[slot].IsEmpty);
        Assert.Equal(plane.Build.Name, Assert.Single(career.Current.Workshop.Shop).Plane);
    }

    [Fact]
    public void TheHangarSpread_StripAllTakesEveryGunAndTheEngineIntoTheHold_AndQueuesTheWork()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        var plane = state.Planes[0];
        plane.Build.Guns[0] = new GunChoice(2, true);
        plane.Build.Guns[1] = new GunChoice(1, false);
        plane.DamagedParts = PlaneInstance.GunPart(0);
        Assert.NotEqual(CustomPlaneDef.EngineNone, plane.Build.Engine);
        var engine = EngineStock.Of(plane.Build.Airframe, plane.Build.Engine);
        var (damaged, whole) = (new GunStock(2, true), new GunStock(1));
        var held = (state.Hold.GunsOf(damaged) + 2, state.Hold.GunsOf(whole) + 1, state.Hold.EnginesOf(engine) + 1);
        var kept = (plane.Build.ArmourNose, plane.Build.LeftHardpoints, plane.Build.RightHardpoints);
        var tunes = state.Tunes;
        int hours = (2 * (int)Math.Ceiling(tunes.Market.GunFixHours * tunes.Market.RefitRemoveShare)) + (int)Math.Ceiling(tunes.Market.EngineFixHours * tunes.Market.RefitRemoveShare);
        Press(shell, OriginalLogbookScreen.TabKey(2));
        Assert.True(Row(shell, CareerHangarPage.StripRowPrefix + "0").Enabled);

        Press(shell, CareerHangarPage.StripRowPrefix + "0");

        // The damaged twin lands as two damaged barrels, the rest whole; armour and hardpoints stay; the work is queued.
        Assert.False(Row(shell, CareerHangarPage.StripRowPrefix + "0").Enabled);
        Press(shell, CareerHangarSpread.HoldKey);
        Assert.Equal(held.Item1, HeldCount(shell, CareerWords.GunName(damaged)));
        Assert.True(career.Open(state.Name));
        var saved = career.Current!;
        Assert.All(saved.Planes[0].Build.Guns, g => Assert.True(g.IsEmpty));
        Assert.Equal(CustomPlaneDef.EngineNone, saved.Planes[0].Build.Engine);
        Assert.Equal(held, (saved.Hold.GunsOf(damaged), saved.Hold.GunsOf(whole), saved.Hold.EnginesOf(engine)));
        Assert.Equal(kept, (saved.Planes[0].Build.ArmourNose, saved.Planes[0].Build.LeftHardpoints, saved.Planes[0].Build.RightHardpoints));
        Assert.Equal(new ShopJob(plane.Build.Name, 0, hours, Repair: false), Assert.Single(saved.Workshop.Shop));
    }

    [Fact]
    public void TheStandingSpread_GaugesEveryFaction_WithTheRivalsOnTheRightPage_AndWritesOnlyItsKindAndStanding()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        (state.Notoriety.Heat, state.Notoriety.Fame) = (60, 7);
        string nation = CareerPorts.All[1].Nation;
        state.Standing.Change(nation, -70);
        var captive = state.Rivals.Aces[1];
        captive.State = AceState.Captive;
        Press(shell, OriginalLogbookScreen.TabKey(7));
        Assert.Equal(OriginalScreen.CareerReputation, shell.Screen);

        // No heat or fame: the chart's stopwatches carry them.
        Assert.DoesNotContain(Lines(shell), l => l.StartsWith("Heat ", StringComparison.Ordinal) || l.StartsWith("At 75", StringComparison.Ordinal));

        // Every faction met and every rival is a row keyed in the scrapbook's order: the others on the left, the rivals on the
        // right. The two lists hold them all, and a list may scroll.
        var gauged = CareerReputationContent.Gauged(state);
        string Key(string faction) => CareerStandingSpread.StandingRowPrefix + gauged.IndexOf(faction).ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(gauged.Count, shell.Lists.Where(l => l.Key is CareerLogbookChrome.ListKey or CareerStandingSpread.RivalListKey).Sum(l => l.Window.Count));
        Assert.Equal(CareerReputationContent.Met(state), gauged.Take(CareerReputationContent.Met(state).Count));
        foreach (var rival in state.Rivals.All)
        {
            var row = Shown(Key(rival.Faction), right: true);
            Assert.Equal(CareerReputationContent.Gang(state, rival, career.AirframeLabel)[0], row.Label);
            Assert.True(OnPage(row, right: true), row.Key);
            Assert.Contains(CareerReputationContent.Gang(state, rival, career.AirframeLabel)[1], Lines(shell));
        }

        Shown(Key(captive.Gang), right: true);
        Assert.Contains(Lines(shell), l => l.Contains("Lt " + captive.Name + ", " + career.AirframeLabel(captive.Airframe) + ", captive", StringComparison.Ordinal));

        // The hated nation is a rival: its row on the right page, its kind and standing, a red fill 70 of 200 long.
        string hatedKey = Key(nation);
        var hated = Shown(hatedKey, right: true);
        Assert.Equal(CareerReputationContent.Gang(state, state.Rivals.Of(nation)!, career.AirframeLabel)[0], hated.Label);
        Assert.True(OnPage(hated, right: true));
        Assert.Contains("Nation -70", Lines(shell));
        var fills = shell.Compose().Overlays.SelectMany(o => o.Fills).ToList();
        Assert.Contains(fills, f => f.R == CareerLogbookChrome.Alarm.R && f.Opacity == 1f && Math.Abs(f.Width - (CareerLogbookChrome.TextWidth * 0.35f)) < 0.01f);

        // No tag, focused or hovered, and no tier word, facts or page count (G88): the rival's strength line, then its aces.
        ((IOriginalScreenHost)shell).FocusKey(hatedKey);
        var hatedRow = Row(shell, hatedKey);
        shell.Step(new MenuCommands { Pointer = new MenuPointer(hatedRow.X + 10f, hatedRow.Y + 10f, false, false, 0) });
        Assert.DoesNotContain(shell.Compose().Overlays.SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("string_tag.png.bin", StringComparison.Ordinal));
        Assert.DoesNotContain(Lines(shell), l => CareerReputationContent.TierWords.Any(w => l.Contains(w, StringComparison.OrdinalIgnoreCase))
            || System.Text.RegularExpressions.Regex.IsMatch(l, @"^\d+ to \d+ of \d+$"));
        var under = Lines(shell, page: true).Where(l => l.Y > Row(shell, hatedKey).Y + 20f).OrderBy(l => l.Y).Select(l => l.Text).ToList();
        Assert.StartsWith("Strength ", under[0], StringComparison.Ordinal);
        Assert.Matches("^(Ldr|Lt) ", under[1]);

        // A faction's block holds its name row with its kind and standing, and the gauge: no line under it.
        string neutral = gauged.First(f => f != nation && state.Standing.Of(f) == 0 && CareerStandingSpread.RivalOf(state, f) == null);
        var neutralRow = Shown(Key(neutral), right: false);
        Assert.Contains(CareerStandingSpread.KindLine(state, neutral), Lines(shell));
        Assert.Empty(Lines(shell, page: false).Where(l => l.Y > neutralRow.Y + 20f && l.Y + l.Size <= neutralRow.Y + neutralRow.Height));
        Assert.Matches("^(Nation|Corporation|Security company|Militia|Pirate gang) 0$", CareerStandingSpread.KindLine(state, neutral));

        // No two rows overlap, and every line stays above its page's foot.
        var rows = shell.Rows.Where(r => r.Key.StartsWith(CareerStandingSpread.StandingRowPrefix, StringComparison.Ordinal)).ToList();
        foreach (var (a, b) in rows.SelectMany((a, i) => rows.Skip(i + 1).Select(b => (a, b))))
        {
            Assert.False(a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height, $"{a.Key} overlaps {b.Key}");
        }

        Assert.All(Lines(shell, page: false).Concat(Lines(shell, page: true)), l => Assert.True(l.Y + l.Size <= CareerLogbookChrome.PageFoot, l.Text));

        // A faction's row brought into view on its page: the wheel to the list's top, then a block at a time.
        OriginalRow Shown(string key, bool right)
        {
            var window = shell.Lists.Single(l => l.Key == (right ? CareerStandingSpread.RivalListKey : CareerLogbookChrome.ListKey)).Window;
            shell.Step(new MenuCommands { Pointer = new MenuPointer(window.X + 10f, window.Y + 10f, false, false, -50) });
            for (int n = 0; n < window.Count && !shell.Rows.Any(r => r.Key == key); n++)
            {
                shell.Step(new MenuCommands { Pointer = new MenuPointer(window.X + 10f, window.Y + 10f, false, false, 1) });
            }

            return Row(shell, key);
        }
    }

    [Fact]
    public void TheStandingSpread_ScrollsEachPagesList_AWalkOffItsEndBringingTheNextRowIntoView()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;

        // Every faction met (13 others, past the left page's ten) and a rival with two defectors (past the right page's three).
        foreach (var faction in Factions.Shipped.All.Where(f => state.Rivals.Of(f.Id) == null))
        {
            state.Standing.Change(faction.Id, 10);
        }

        string gang = state.Rivals.All[^1].Faction;
        for (int n = 0; n < 2; n++)
        {
            state.Rivals.Join(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "test", n), state.Tunes.Crew.StartingSkill, state.Tunes), gang, state.Planes[0].Build.Airframe, state.Tunes);
        }

        Press(shell, OriginalLogbookScreen.TabKey(7));
        var gauged = CareerReputationContent.Gauged(state);
        var others = gauged.Where(f => state.Rivals.Of(f) == null).ToList();
        var rivals = gauged.Where(f => state.Rivals.Of(f) != null).ToList();
        string Key(string faction) => CareerStandingSpread.StandingRowPrefix + gauged.IndexOf(faction).ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var (list, right) in new[] { (others, false), (rivals, true) })
        {
            var shown = StandingRows(shell, right);
            Assert.True(shown.Count < list.Count, $"{list.Count} on the {(right ? "right" : "left")} page show {shown.Count}");
            Assert.DoesNotContain(shell.Rows, r => r.Key == Key(list[shown.Count]));
            Assert.DoesNotContain("1 to " + shown.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of " + list.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), Lines(shell));

            // The bar's thumb stands at the head of its track. A walk down off the last row showing scrolls the list a row.
            // It lands on the next row, now on the page, and the thumb moves down.
            var thumb = Thumb(shell, right)!;
            Assert.Equal(shell.Lists.Single(l => l.Key == (right ? CareerStandingSpread.RivalListKey : CareerLogbookChrome.ListKey)).Window.TrackTop, thumb.Y);
            ((IOriginalScreenHost)shell).FocusKey(shown[^1].Key);
            shell.Step(new MenuCommands { MoveY = 1 });
            Assert.Equal(Key(list[shown.Count]), shell.FocusedKey);
            Assert.True(Thumb(shell, right)!.Y > thumb.Y);
            Assert.All(StandingRows(shell, right), r => Assert.True(OnPage(r, right) && r.Y + r.Height <= CareerLogbookChrome.PageFoot, r.Key));
            Assert.All(Lines(shell, page: right), l => Assert.True(l.Y + l.Size <= CareerLogbookChrome.PageFoot, l.Text));

            // The wheel takes it back to its top.
            var window = shell.Lists.Single(l => l.Key == (right ? CareerStandingSpread.RivalListKey : CareerLogbookChrome.ListKey)).Window;
            shell.Step(new MenuCommands { Pointer = new MenuPointer(window.X + 10f, window.Y + 10f, false, false, -50) });
            Assert.Equal(Key(list[0]), StandingRows(shell, right)[0].Key);
        }
    }

    [Fact]
    public void TheContractsSpread_FillsItsPageWithSevenOffers_AndScrollsANinthOfferBoard()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var offers = state.Voyage.Board.Offers.ToList();
        state.Voyage.Board.Restore(200, offers.Concat(Enumerable.Range(0, 7 - offers.Count).Select(k => offers[k % offers.Count] with { Id = 100 + k })));
        Press(shell, OriginalLogbookScreen.TabKey(1));

        // Seven fill the left page at B15's pitch: no count, no bar.
        Assert.Equal(7, shell.Rows.Count(r => r.Key.StartsWith(CareerContractsPage.OfferRowPrefix, StringComparison.Ordinal)));
        Assert.Null(Thumb(shell, right: false));

        // Nine scroll: seven show, the walk off the seventh brings the eighth into view and moves the thumb.
        state.Voyage.Board.Restore(300, offers.Concat(Enumerable.Range(0, 9 - offers.Count).Select(k => offers[k % offers.Count] with { Id = 100 + k })));
        var shown = shell.Rows.Where(r => r.Key.StartsWith(CareerContractsPage.OfferRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(7, shown.Count);
        Assert.Contains("1 to 7 of 9", Lines(shell));
        var thumb = Thumb(shell, right: false)!;
        Assert.Equal(shown[0].Y, thumb.Y);
        Assert.Equal(7f / 9f * 7f * (shown[1].Y - shown[0].Y), thumb.Height, 2);
        ((IOriginalScreenHost)shell).FocusKey(shown[^1].Key);
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.Equal(CareerContractsPage.OfferRowPrefix + "7", shell.FocusedKey);
        Assert.True(Thumb(shell, right: false)!.Y > thumb.Y);
        var rows = shell.Rows.Where(r => r.Key.StartsWith(CareerContractsPage.OfferRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(Enumerable.Range(1, 7).Select(i => CareerContractsPage.OfferRowPrefix + i.ToString(System.Globalization.CultureInfo.InvariantCulture)), rows.Select(r => r.Key));
        Assert.All(rows, r => Assert.True(OnPage(r, right: false) && r.Y + r.Height <= CareerLogbookChrome.PageFoot, r.Key));

        // The wheel takes it back to its top.
        shell.Step(new MenuCommands { Pointer = new MenuPointer(rows[0].X + 10f, rows[0].Y + 10f, false, false, -50) });
        Assert.Equal(CareerContractsPage.OfferRowPrefix + "0", shell.Rows.First(r => r.Key.StartsWith(CareerContractsPage.OfferRowPrefix, StringComparison.Ordinal)).Key);
    }

    [Fact]
    public void TheContractsSpread_HangsTheTagBesideTheFocusedOffer_BelowWhereItFitsElseAbove_PinnedToTheRow()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Zeppelin.SetLevel(ZeppelinModule.RadioRoom, Zeppelin.MaxLevel);
        state.Hands.Enlist(new CrewMember("Ida Moreau", CrewRole.RadioOperator) { Skill = 7 });
        var hiding = state.Voyage.Board.Offers.MaxBy(o => CareerContractsContent.Revealed(state, o, career.Weather).Count)!;
        Assert.NotEmpty(CareerContractsContent.Revealed(state, hiding, career.Weather));
        state.Voyage.Board.Restore(200, Enumerable.Range(0, 7).Select(k => hiding with { Id = 100 + k }));
        Press(shell, OriginalLogbookScreen.TabKey(1));

        // First, middle and last: the tag never lies on its row, hangs below while it fits on the page, else above.
        foreach (int at in new[] { 0, 3, 6 })
        {
            var row = Row(shell, CareerContractsPage.OfferRowPrefix + at.ToString(System.Globalization.CultureInfo.InvariantCulture));
            ((IOriginalScreenHost)shell).FocusKey(row.Key);
            var body = TagBody(shell);
            Assert.False(body.Y < row.Y + row.Height && row.Y < body.Y + body.Height, $"the tag covers offer {at}");
            Assert.Equal(at < 6, body.Y > row.Y);
            Assert.True(body.Y >= CareerLogbookChrome.PageY && body.Y + body.Height <= CareerLogbookChrome.PageFoot, $"offer {at}'s tag leaves the page");
            AssertTagPinned(shell, (row.X + row.Width - CareerLogbookChrome.TagPinInset, at < 6 ? row.Y + row.Height : row.Y));
            AssertTagLinesWhole(shell, CareerContractsContent.Revealed(state, hiding, career.Weather).Prepend(CareerContractsContent.BoardHead(state, hiding, career.Weather).Words).ToList());
        }

        // A tag sizes to its lines: two under five.
        Assert.True(CareerLogbookChrome.TagHeightFor(new[] { "A", "b" }) < CareerLogbookChrome.TagHeightFor(new[] { "A", "b", "c", "d", "e" }));
    }

    [Fact]
    public void TheComingEvents_NameTheHuntedRegion_OnlyWhileTheHuntIsOn()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Assert.DoesNotContain(Lines(shell), l => l.StartsWith("Hunted region", StringComparison.Ordinal));

        (state.Notoriety.Heat, state.Notoriety.HeatRegion) = (80, CareerRegion.Northwest);
        Assert.Contains("Hunted region: Northwest", CareerChartContent.Coming(state));
        Assert.Contains("Hunted region: Northwest", Lines(shell));

        // Below the closed line the region is only where the heat was earned; no hunt, no line.
        state.Notoriety.Heat = 60;
        Assert.DoesNotContain(Lines(shell), l => l.StartsWith("Hunted region", StringComparison.Ordinal));
    }

    [Fact]
    public void TheTimeline_PutsEachKnownFactOnItsDay_ThisWeekLeft_NextWeekRight_AndLaterAtTheFoot()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Assert.True(career.Accept(state.Voyage.Board.Offers[0].Id));
        var taken = state.Jobs.ActiveContract!;
        Assert.True(state.Workshop.QueueRepair(0));
        state.Jobs.PendingDefence = state.Voyage.Moored;
        state.Jobs.PendingEvent = new PendingEvent("stowaway", state.Day);
        (state.Hands.Captain.Injury, state.Hands.Captain.InjuryDaysLeft) = (InjuryState.Wounded, 3);
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        (pilot.Injury, pilot.InjuryDaysLeft) = (InjuryState.BadlyHurt, 20);
        state.Zeppelin.Work = new YardWork(ZeppelinModule.RadioRoom, 9);

        // One fact of each kind on its day: each scheduled kind, the shop's done day from its work order and a pilot's
        // return. The contract's and every offer's last day too.
        var entries = CareerTimelineContent.Entries(state);
        int done = state.Workshop.WorkOrders()[0].DoneDay!.Value;
        Assert.Contains((0, "Raiders are closing in!"), entries);
        Assert.Contains((0, "An event waits on the bridge."), entries);
        Assert.Contains((done, state.Planes[0].Build.Name + " out of shop"), entries);
        Assert.Contains((3, "Captain fit to fly"), entries);
        Assert.Contains((20, pilot.Name + " fit to fly"), entries);
        Assert.Contains((7, "Payday"), entries);
        Assert.Contains((9, "Shipyard done: Radio room to level 2"), entries);
        Assert.Contains(entries, e => e.Day == taken.ExpiresOn && e.Text.StartsWith("Contract ends: " + CareerBriefing.Title(taken.Job), StringComparison.Ordinal));
        Assert.All(state.Voyage.Board.Offers, o => Assert.Contains(entries, e => e.Day == o.ExpiresOn && e.Text.StartsWith("Offer ends: " + CareerBriefing.Title(o.Job), StringComparison.Ordinal)));
        Assert.Equal(entries.OrderBy(e => e.Day).Select(e => e.Day), entries.Select(e => e.Day));
        Assert.Equal((new CareerTimelineContent.Week("WEEK 1", 0, 6), new CareerTimelineContent.Week("WEEK 2", 7, 13)), CareerTimelineContent.Weeks(state));

        // The spread: today in red on the left with the raiders, the payday and the yard on the right, the pilot later.
        Press(shell, OriginalLogbookScreen.TabKey(9));
        Assert.Equal(OriginalScreen.CareerTimeline, shell.Screen);
        var left = Lines(shell, page: false).ToList();
        var right = Lines(shell, page: true).ToList();
        Assert.Equal("WEEK 1", left[0].Text);
        Assert.Contains(left, l => l.Text == "Day 0" && l.Colour == CareerLogbookChrome.Alarm);
        Assert.Contains(left, l => l.Text == "Raiders are closing in!");
        Assert.Contains(left, l => l.Text == "Captain fit to fly");
        Assert.Equal("WEEK 2", right[0].Text);
        Assert.Contains(right, l => l.Text == "Payday");
        Assert.Contains(right, l => l.Text == "Shipyard done: Radio room to level 2");
        Assert.Contains(right, l => l.Text == "Later, day 20: " + pilot.Name + " fit to fly");
        Assert.All(left, l => Assert.True(l.Y + l.Size <= CareerLogbookChrome.PageFoot, l.Text));

        // The crowded right page closes its pitch above the foot's plaques.
        var plaques = new[] { Row(shell, CareerBridgePage.WaitKey), Row(shell, CareerBridgePage.SkipKey) };
        Assert.All(right.Where(l => !plaques.Any(p => p.Label == l.Text)), l => Assert.True(l.Y + l.Size <= plaques[0].Y, l.Text));
    }

    [Fact]
    public void TheTimeline_WaitsAndSkipsThroughTheBridgesPlaquesAtTheRightPagesFoot()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(9));

        // Both plaques stand on the right page's foot in the bridge's words, each written on its plaque.
        var wait = Row(shell, CareerBridgePage.WaitKey);
        var skip = Row(shell, CareerBridgePage.SkipKey);
        Assert.Equal(("WAIT A DAY", "SKIP TO PAYDAY (7 DAYS)"), (wait.Label, skip.Label));
        Assert.True(wait.Enabled && skip.Enabled);
        Assert.All(new[] { wait, skip }, p => Assert.True(OnPage(p, right: true) && p.Y + p.Height == CareerLogbookChrome.PageFoot, p.Key));
        Assert.True(wait.X + wait.Width < skip.X);
        var right = Lines(shell, page: true).ToList();
        Assert.Contains(right, l => l.Text == wait.Label && l.Y >= wait.Y && l.Y < wait.Y + wait.Height);
        Assert.Contains(right, l => l.Text == skip.Label && l.Y >= skip.Y && l.Y < skip.Y + skip.Height);

        // WAIT A DAY turns the day, and today's red word moves with it; the Timeline stays open.
        Press(shell, CareerBridgePage.WaitKey);
        Assert.Equal((1, OriginalScreen.CareerTimeline), (state.Day, shell.Screen));
        var left = Lines(shell, page: false).ToList();
        Assert.Contains(left, l => l.Text == "Day 1" && l.Colour == CareerLogbookChrome.Alarm);
        Assert.DoesNotContain(left, l => l.Text == "Day 0");

        // SKIP TO goes to the next event's day.
        Assert.Equal("SKIP TO PAYDAY (6 DAYS)", Row(shell, CareerBridgePage.SkipKey).Label);
        Press(shell, CareerBridgePage.SkipKey);
        Assert.Equal(7, state.Day);
        Assert.Contains(Lines(shell, page: false), l => l.Text == "Day 7" && l.Colour == CareerLogbookChrome.Alarm);

        // As on the bridge, a waiting event greys WAIT and names itself on the skip; the greyed press does nothing.
        state.Jobs.PendingEvent = new PendingEvent(CareerEvents.DebtWarning, state.Day);
        state.Jobs.MissedInstalment = 400;
        Assert.False(Row(shell, CareerBridgePage.WaitKey).Enabled);
        Assert.Equal("ANSWER THE EVENT", Row(shell, CareerBridgePage.SkipKey).Label);
        Press(shell, CareerBridgePage.WaitKey);
        Assert.Equal(7, state.Day);
    }

    [Fact]
    public void TheChartsComingEvents_OpenTheTimeline()
    {
        var shell = Bridge(out _);
        var note = Row(shell, CareerChartPage.ComingKey);
        Assert.Equal((CareerChartPage.ComingNote.X, CareerChartPage.ComingNote.Y), (note.X, note.Y));

        Press(shell, CareerChartPage.ComingKey);

        Assert.Equal(OriginalScreen.CareerTimeline, shell.Screen);
        Assert.Equal(9, Highlighted(shell));
    }

    [Fact]
    public void TheLedgerSpread_TotalsTheWeekOnTheLeft_AndListsTheCashTheDebtAndEveryEntryOnTheRight()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.AdvanceDays(CareerTunes.DaysPerWeek + 1);
        state.Ledger.Earn(state.Day, LedgerCategory.ContractFee, 6700, "test");
        state.Ledger.Charge(state.Day, LedgerCategory.Repair, 300, "test");
        state.Ledger.Owe(state.Day, LedgerCategory.Event, 50, "test");
        Press(shell, OriginalLogbookScreen.TabKey(8));
        Assert.Equal(OriginalScreen.CareerLedger, shell.Screen);

        // The left page: the week's in and out, then each kind's total, money in before money out before debt alone.
        var left = Lines(shell, page: false).Select(l => l.Text).ToList();
        var (moneyIn, moneyOut) = CareerLedgerContent.Week(state);
        Assert.Equal(new[] { "THIS WEEK", moneyIn, moneyOut }, left.Take(3));
        var kinds = CareerLedgerContent.WeekByKind(state);
        Assert.Equal(("Contract fee", "$6,700", false), kinds[0]);
        Assert.Contains(("Repair", "-$300", true), kinds);
        Assert.Equal(("Event", "debt $50", true), kinds[^1]);
        Assert.All(kinds, k => Assert.Contains(k.Kind, left));
        Assert.Contains(Lines(shell, page: false), l => l.Text == "-$300" && l.Colour == CareerLogbookChrome.Alarm);
        Assert.Contains(Lines(shell, page: false), l => l.Text == "$6,700" && l.Colour == CareerLogbookChrome.Ink);

        // The right page: the ledger's cash and debt, then every entry a line, newest first, in the page's order.
        var right = Lines(shell, page: true).Select(l => l.Text).ToList();
        Assert.Contains("Cash " + CareerWords.Money(state.Ledger.Cash), right);
        Assert.Contains("Debt " + CareerWords.Money(state.Ledger.Debt), right);
        var entries = CareerLedgerContent.Entries(state);
        var heads = right.Where(t => t.StartsWith("day ", StringComparison.Ordinal)).ToList();
        Assert.Equal(entries.Take(heads.Count).Select(e => e.Head), heads);
        Assert.Equal("day " + state.Day.ToString(System.Globalization.CultureInfo.InvariantCulture) + "  Event", heads[0]);
        Assert.Contains("debt $50", right);

        // Plain entries: an entry's words in the left page's plain type, as its amount and the kinds are, not bold row type.
        var label = Lines(shell, page: true).First(l => l.Text == heads[0]);
        Assert.Equal((CareerLogbookChrome.DetailSize, false), (label.Size, label.Bold));
        Assert.Contains(Lines(shell, page: false), l => l.Text == kinds[0].Kind && l.Size == label.Size && !l.Bold);

        // No heat or fame, and no row on the page: the rail's tabs and the log's cover are the screen's only rows.
        Assert.DoesNotContain(Lines(shell), l => l.StartsWith("Heat", StringComparison.Ordinal) || l.StartsWith("Fame", StringComparison.Ordinal));
        Assert.All(shell.Rows, r => Assert.True(r.Key.StartsWith(OriginalLogbookScreen.TabKeyPrefix, StringComparison.Ordinal) || r.Key == OriginalLogbookScreen.LogCoverKey, r.Key));
    }

    [Fact]
    public void TheLedgerSpread_FitsAWeekOfEveryKind_AndScrollsItsEntries()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var all = Enum.GetValues<LedgerCategory>();
        for (int i = 0; i < all.Length; i++)
        {
            if (i % 3 == 0)
            {
                state.Ledger.Earn(state.Day, all[i], 100 + i);
            }
            else if (i % 3 == 1)
            {
                state.Ledger.Charge(state.Day, all[i], 10 + i);
            }
            else
            {
                state.Ledger.Owe(state.Day, all[i], 5 + i);
            }
        }

        Press(shell, OriginalLogbookScreen.TabKey(8));

        // Every kind has its line, and none passes the page's foot.
        Assert.Equal(all.Length, CareerLedgerContent.WeekByKind(state).Count);
        Assert.All(Lines(shell, page: false), l => Assert.True(l.Y + l.Size <= CareerLogbookChrome.PageFoot, l.Text));

        // The entries run past the right page with a bar and no count, each line within the page.
        var entries = CareerLedgerContent.Entries(state);
        System.Collections.Generic.List<string> Heads() => Lines(shell, page: true).Select(l => l.Text).Where(t => t.StartsWith("day ", StringComparison.Ordinal)).ToList();
        int shown = Heads().Count;
        Assert.True(shown < entries.Count, $"{entries.Count} entries show {shown}");
        Assert.DoesNotContain(Lines(shell), l => l.Contains(" of " + entries.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
        Assert.NotNull(Thumb(shell, right: true));
        Assert.All(Lines(shell, page: true), l => Assert.True(l.Y + l.Size <= CareerLogbookChrome.PageFoot, l.Text));

        // With no row to walk, down on the pad's d-pad scrolls a line and the cursor stays on the LEDGER tab; up takes it back.
        string tab = OriginalLogbookScreen.TabKey(8);
        Assert.Equal(tab, shell.FocusedKey);
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.Equal(entries.Skip(1).Take(shown).Select(e => e.Head), Heads());
        Assert.Equal(tab, shell.FocusedKey);
        shell.Step(new MenuCommands { MoveY = -1 });
        Assert.Equal(entries[0].Head, Heads()[0]);

        // The right stick scrolls it too, and leaves the cursor on the tab.
        shell.Step(new MenuCommands { ScrollY = 1 });
        Assert.Equal(entries[1].Head, Heads()[0]);
        Assert.Equal(tab, shell.FocusedKey);

        // Down at the list's end moves nothing and the cursor stays.
        for (int n = 0; n < entries.Count; n++)
        {
            shell.Step(new MenuCommands { MoveY = 1 });
        }

        Assert.Equal(entries[^1].Head, Heads()[^1]);
        Assert.Equal(tab, shell.FocusedKey);

        // The wheel takes it back to its top.
        var window = shell.Lists.Single(l => l.Key == CareerLogbookChrome.ListKey).Window;
        shell.Step(new MenuCommands { Pointer = new MenuPointer(window.X + 10f, window.Y + 10f, false, false, -50) });
        Assert.Equal(entries[0].Head, Heads()[0]);
    }

    [Fact]
    public void TheLedgerSpread_SumsOneDaysEntriesOfAKind_IntoOneLine()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        int day = state.Day;
        state.Ledger.Earn(day, LedgerCategory.Sale, 840);
        state.Ledger.Charge(day, LedgerCategory.Repair, 300);
        state.Ledger.Earn(day, LedgerCategory.Sale, 400);
        state.AdvanceDays(1);
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 60);
        Press(shell, OriginalLogbookScreen.TabKey(8));

        // The two sales of the first day make one line, the next day's sale its own; a day's kinds keep their latest order.
        string Day(int d) => "day " + d.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var entries = CareerLedgerContent.Entries(state);
        Assert.Equal(new[] { (Day(day + 1) + "  Sale", "$60", false), (Day(day) + "  Sale", "$1,240", false), (Day(day) + "  Repair", "-$300", true) }, entries.Take(3));
        Assert.Single(Lines(shell, page: true), l => l.Text == Day(day) + "  Sale");
        Assert.Contains(Lines(shell, page: true), l => l.Text == "$1,240");

        // A bill with no cash left: its own line paid nothing, its arrears add the debt.
        state.Ledger.TrySpend(state.Day, LedgerCategory.Market, state.Ledger.Cash);
        state.Ledger.Charge(state.Day, LedgerCategory.Wages, 40);
        Assert.Equal(new[] { (Day(day + 1) + "  Arrears", "debt $40", true), (Day(day + 1) + "  Wages", "$0", false) }, CareerLedgerContent.Entries(state).Take(2));
    }

    [Fact]
    public void TheCrewSpread_ListsTheCrew_ShowsThePicksFile_AndRaisesASkill()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var pilot = state.Hands.Crew.Single(c => c.IsPilot);
        int index = state.Hands.Crew.ToList().IndexOf(pilot);
        pilot[PilotSkill.NaturalTouch] = CrewMember.MaxSkill;
        int rating = pilot[PilotSkill.DeadEye];
        pilot.StatPoints = 1;
        Press(shell, OriginalLogbookScreen.TabKey(3));

        // The crew down the left page by name over the Articles and CHANGE. Nobody is picked, so the right page holds the
        // recruits, and there is no FIRE and no raise.
        var members = shell.Rows.Where(r => r.Key.StartsWith(CareerCrewSpread.MemberRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(state.Hands.Crew.Select(c => c.Name), members.Select(r => r.Label));
        Assert.All(members.Append(Row(shell, CareerCrewSpread.ChangeKey)), r => Assert.True(OnPage(r, right: false), r.Key));
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerCrewPage.FireRowPrefix, StringComparison.Ordinal) || r.Key.StartsWith(CareerCrewPage.RaiseRowPrefix, StringComparison.Ordinal));
        Assert.Contains(shell.Rows, r => r.Key.StartsWith(CareerCrewPage.HireRowPrefix, StringComparison.Ordinal));
        var lines = Lines(shell);
        Assert.Contains("RECRUITS", lines);
        Assert.DoesNotContain("PERSONNEL FILE", lines);
        Assert.Contains(CareerCrewContent.CrewHeading(state), lines);
        Assert.All(state.Hands.Crew, c => Assert.Contains(CareerCrewContent.ListLine(state, c), lines));
        Assert.Contains("THE ARTICLES", lines);
        Assert.Contains(CareerCrewContent.WageBillLine(state), lines);
        Assert.Contains(CareerCrewContent.ArticlesLine(state, hint: false), lines);
        Assert.Contains(CareerCrewContent.ArticlesPay(state.Tunes, ArticlesMode.Wages), lines);

        // A pick washes its row and lays its personnel file over the right page, hiding the recruits. The file holds the
        // name, the photo box and the six stats on six ruled stat rows, with the caption lines below them. FIRE and the
        // raises stand on it, a skill at 9 with its raise greyed.
        string pick = CareerCrewSpread.MemberRowPrefix + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Press(shell, pick);
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Fills), f => f is { R: 255, G: 255, B: 255 } && f.Y == Row(shell, pick).Y);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerCrewPage.HireRowPrefix, StringComparison.Ordinal));
        Assert.DoesNotContain("RECRUITS", Lines(shell));
        Assert.DoesNotContain(state.Voyage.Recruits.Candidates[0].Name, Lines(shell));
        var sheet = shell.Compose().Overlays.Single(o => o.Revs != 0f && o.Lines.Any(l => l.Text == "PERSONNEL FILE"));
        Assert.All(new[] { pilot.Name, "Pilot", "BIOGRAPHY", "Const", "Draw", "Eye", "Hand", "Touch", "Sense" }, t => Assert.Contains(sheet.Lines, l => l.Text == t));
        Assert.Single(sheet.Pictures, p => p.Art.Name == CrewFiles.Shipped.PhotoPath(pilot.File!));
        var rules = sheet.Strokes.Where(s => s.Y1 == s.Y2 && s.Width <= 1f).GroupBy(s => s.X2 - s.X1).OrderByDescending(g => g.Key).First().ToList();
        Assert.Equal(CareerCrewSpread.StatRows, rules.Count);
        Assert.Contains(sheet.Lines, l => l.Text == Biography(pilot));
        Assert.All(CareerCrewContent.CrewLines(state, pilot), l => Assert.True(sheet.Lines.Single(s => s.Text == l).Y > rules.Max(r => r.Y1), l));
        Assert.True(OnPage(Row(shell, CareerCrewPage.FireRowPrefix + index.ToString(System.Globalization.CultureInfo.InvariantCulture)), right: true));
        Assert.False(Row(shell, CrewRaise(index, PilotSkill.NaturalTouch)).Enabled);
        Assert.True(Row(shell, CrewRaise(index, PilotSkill.DeadEye)).Enabled);

        Press(shell, CrewRaise(index, PilotSkill.DeadEye));

        Assert.Equal((rating + 1, 0), (pilot[PilotSkill.DeadEye], pilot.StatPoints));
        Assert.All(shell.Rows.Where(r => r.Key.StartsWith(CareerCrewPage.RaiseRowPrefix, StringComparison.Ordinal)), r => Assert.False(r.Enabled));
        Assert.True(career.Open(state.Name));
        Assert.Equal(rating + 1, career.Current!.Hands.Crew.Single(c => c.IsPilot)[PilotSkill.DeadEye]);

        // Back puts the file away and the recruits come back.
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerCrew, shell.Screen);
        Assert.Contains(shell.Rows, r => r.Key.StartsWith(CareerCrewPage.HireRowPrefix, StringComparison.Ordinal));
        Assert.DoesNotContain("PERSONNEL FILE", Lines(shell));

        // The mechanic's file has FIRE and its one skill but no raises; a click on the bare paper puts it away.
        var mechanic = career.Current.Hands.Crew.ToList().FindIndex(c => c.Role == CrewRole.Mechanic);
        Press(shell, CareerCrewSpread.MemberRowPrefix + mechanic.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains(shell.Rows, r => r.Key == CareerCrewPage.FireRowPrefix + mechanic.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerCrewPage.RaiseRowPrefix, StringComparison.Ordinal));
        Assert.Contains("Skill", Lines(shell));
        Assert.Contains(Biography(career.Current.Hands.Crew[mechanic]), Lines(shell));

        // The captain is on no list of files, and theirs has nothing to fire.
        Press(shell, CareerCrewSpread.MemberRowPrefix + "0");
        Assert.Null(career.Current.Hands.Captain.File);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerCrewPage.FireRowPrefix, StringComparison.Ordinal));
        var blank = (X: CareerLogbookChrome.TextX(right: false) + 20f, Y: shell.Rows.Where(r => r.Key.StartsWith(CareerCrewSpread.MemberRowPrefix, StringComparison.Ordinal)).Max(r => r.Y + r.Height) + 20f);
        shell.Step(new MenuCommands { Pointer = new MenuPointer(blank.X, blank.Y, true, true) });
        shell.Step(new MenuCommands { Pointer = new MenuPointer(blank.X, blank.Y, false, false) });
        Assert.Contains(shell.Rows, r => r.Key.StartsWith(CareerCrewPage.HireRowPrefix, StringComparison.Ordinal));
        Assert.DoesNotContain("PERSONNEL FILE", Lines(shell));
    }

    [Fact]
    public void TheCaptainsFile_HoldsTheClipping_WhichOpensTheArticle()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var captain = state.OwnCaptain!;
        var article = CaptainStory.Shipped.Print(captain, state.Name, state.Options);
        Press(shell, OriginalLogbookScreen.TabKey(3));

        // By pad the pick goes on to the clipping, which stands in the biography's place beside the captain's photo.
        ((IOriginalScreenHost)shell).FocusKey(CareerCrewSpread.MemberRowPrefix + "0");
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(CareerCrewSpread.ClippingKey, shell.FocusedKey);
        Assert.Contains(article.Headline, Lines(shell));
        Assert.DoesNotContain("BIOGRAPHY", Lines(shell));
        Assert.Contains(captain.Photo!, Photo(shell), StringComparison.Ordinal);

        // The article lies over the log with every sentence, and only its CLOSE and the rail take a press.
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(CareerCrewSpread.CloseKey, shell.FocusedKey);
        Assert.Equal(article.Sentences, Article(shell).Entries);
        Assert.All(shell.Rows.Where(r => r.Enabled), r => Assert.True(r.Key == CareerCrewSpread.CloseKey || r.Y < CareerLogbookChrome.LogY, r.Key));

        // CLOSE, Back and a click anywhere on the log put it back into the file, which stays open.
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(CareerCrewSpread.ClippingKey, shell.FocusedKey);
        Assert.DoesNotContain(shell.Compose().Overlays, o => o.Notes.Count > 0);
        shell.Step(new MenuCommands { Accept = true });
        shell.Step(new MenuCommands { Back = true });
        Assert.Contains(shell.Rows, r => r.Key == CareerCrewSpread.EditKey && r.Enabled);
        Press(shell, CareerCrewSpread.ClippingKey);
        Click(shell, CareerLogbookChrome.LogX + 40f, CareerLogbookChrome.PageY + 60f);
        Assert.Contains(shell.Rows, r => r.Key == CareerCrewSpread.EditKey && r.Enabled);
        Assert.Equal(OriginalScreen.CareerCrew, shell.Screen);
    }

    [Fact]
    public void EditInTheCaptainsFile_ChangesTheCaptainOnDoneAlone()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var before = state.OwnCaptain!;
        string worn = state.Hands.Crew.First(c => c.IsPilot).File!.Photo!;
        void Edit()
        {
            Press(shell, OriginalLogbookScreen.TabKey(3));
            Press(shell, CareerCrewSpread.MemberRowPrefix + "0");
            Press(shell, CareerCrewSpread.EditKey);
            Assert.Equal(OriginalScreen.CareerCaptain, shell.Screen);
        }

        // The page opens on the captain as they are, and Back changes nothing.
        Edit();
        Assert.Contains(before.Photo!, Photo(shell), StringComparison.Ordinal);
        Assert.Equal(CaptainStory.Shipped.Print(before, state.Name, state.Options).Sentences, Article(shell).Entries);
        Press(shell, CareerCaptainPage.RandomKey);
        Press(shell, CareerCaptainPage.BackKey);
        Assert.Equal((OriginalScreen.CareerCrew, CareerCrewSpread.EditKey), (shell.Screen, shell.FocusedKey));
        Assert.Same(before, state.OwnCaptain);

        // No photo the crew wears is on offer.
        Edit();
        var offered = new System.Collections.Generic.HashSet<string>();
        while (offered.Add(Photo(shell)))
        {
            Press(shell, CareerCaptainPage.PhotoOnKey);
        }

        Assert.DoesNotContain(offered, p => p.Contains(worn, StringComparison.Ordinal));
        ((IOriginalScreenHost)shell).FocusKey(CareerCaptainPage.CallKey);
        for (int i = 0; i < OwnCaptain.MaxCall; i++)
        {
            shell.Step(new MenuCommands { Erase = true });
        }

        shell.Step(new MenuCommands { Typed = "Magpie" });
        Assert.Equal("DONE", Row(shell, CareerCaptainPage.StartKey).Label);
        Press(shell, CareerCaptainPage.StartKey);
        Assert.Equal((OriginalScreen.CareerCrew, CareerCrewSpread.EditKey), (shell.Screen, shell.FocusedKey));
        Assert.Equal("Magpie", career.Peek(state.Name)!.Value.State.OwnCaptain!.Call);
        Assert.Contains("'Magpie'", Row(shell, CareerCrewSpread.MemberRowPrefix + "0").Label, StringComparison.Ordinal);
    }

    [Fact]
    public void ARolledCaptainsFile_StaysEmpty_UntilTheirFirstEdit()
    {
        var shell = Bridge(out var career);
        Assert.True(career.Start("Old Hands"));
        string name = career.Current!.Hands.Captain.Name;
        Press(shell, OriginalLogbookScreen.TabKey(3));
        ((IOriginalScreenHost)shell).FocusKey(CareerCrewSpread.MemberRowPrefix + "0");
        shell.Step(new MenuCommands { Accept = true });
        Assert.Contains("PHOTO", Lines(shell));
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerCrewSpread.ClippingKey);
        Assert.Equal(CareerCrewSpread.EditKey, shell.FocusedKey);

        // Their name stands on the page, and DONE waits for the interview.
        shell.Step(new MenuCommands { Accept = true });
        Assert.Contains(name, Lines(shell));
        Assert.False(Row(shell, CareerCaptainPage.StartKey).Enabled);
        for (int i = 0; i < 5; i++)
        {
            Press(shell, CareerCaptainPage.AnswerPrefix + "0");
        }

        PlaceRest(shell);
        Press(shell, CareerCaptainPage.StartKey);
        Assert.True(career.Current!.Hands.Captain.Settled);
        Assert.Equal(name, career.Peek("Old Hands")!.Value.State.OwnCaptain!.Name);
        Assert.Contains(shell.Rows, r => r.Key == CareerCrewSpread.ClippingKey);

        // A guest reads the host's clipping and edits nothing.
        Assert.True(career.Follow(career.Snapshot()!));
        Assert.True(Row(shell, CareerCrewSpread.ClippingKey).Enabled);
        Assert.False(Row(shell, CareerCrewSpread.EditKey).Enabled);
        Assert.False(career.EditCaptain(career.Current!.OwnCaptain! with { Words = "Mine." }));
    }

    [Fact]
    public void EveryTrait_HasATag_ThatSaysWhatItDoes()
    {
        _ = Bridge(out var career);
        var state = career.Current!;
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        pilot.Rival = state.Rivals.All[0].Faction;
        foreach (var trait in Enum.GetValues<PilotTraits>().Where(t => t != PilotTraits.None))
        {
            var tip = CareerCrewContent.TraitTip(state, pilot, trait);
            Assert.Equal(CareerWords.Words(trait), tip[0]);
            Assert.True(tip.Length >= 2 && tip.All(l => l.Length > 0), trait.ToString());
        }

        Assert.Contains("+" + state.Tunes.GunslingerDeadEyeBonus.ToString(System.Globalization.CultureInfo.InvariantCulture),
            CareerCrewContent.TraitTip(state, pilot, PilotTraits.Gunslinger)[1], StringComparison.Ordinal);
        Assert.Contains(Factions.Shipped.Of(pilot.Rival)!.Name, CareerCrewContent.TraitTip(state, pilot, PilotTraits.RivalAce)[1], StringComparison.Ordinal);
    }

    [Fact]
    public void TheCrewSpread_NamesTheCauseOfEachMembersLastMoraleMove_UnderItsMoraleCell()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var pilot = state.Hands.Crew.Single(c => c.IsPilot);
        pilot.MoveMorale(-20, MoraleCause.Unpaid);
        var others = state.Hands.Crew.Where(c => c != pilot).ToList();
        Assert.All(others, c => Assert.Equal(MoraleCause.None, c.MoraleCause));
        Press(shell, OriginalLogbookScreen.TabKey(3));

        // The cause stands right on the line under the morale cell; a member whose morale never moved shows none.
        var row = Row(shell, CareerCrewSpread.MemberRowPrefix + state.Hands.Crew.ToList().IndexOf(pilot).ToString(System.Globalization.CultureInfo.InvariantCulture));
        var cause = Assert.Single(Lines(shell, page: false), l => l.Text == "wages unpaid");
        Assert.True(cause.Y > row.Y && cause.Y < row.Y + row.Height, "the cause stands inside its member's row");
        Assert.Equal(BoardJustify.Right, cause.Justify);
        Assert.All(Enum.GetValues<MoraleCause>().Where(c => c != MoraleCause.None), c => Assert.NotNull(CareerCrewContent.MoraleCauseWords(new CrewMember("X", CrewRole.Pilot) { MoraleCause = c })));
        Assert.Null(CareerCrewContent.MoraleCauseWords(others[0]));
    }

    [Fact]
    public void TheCrewSpread_ShowsAPilotsCrashes_AndTagsEachTrait_OnTheFileAndTheRecruits()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var pilot = state.Hands.Crew.First(c => c.IsPilot);
        (pilot.Sorties, pilot.Kills, pilot.Crashes, pilot.Traits) = (5, 2, 3, PilotTraits.Gunslinger | PilotTraits.Loyal);
        var recruit = state.Voyage.Recruits.Candidates[0];
        recruit.Traits = PilotTraits.Greedy;
        int index = state.Hands.Crew.ToList().IndexOf(pilot);
        Press(shell, OriginalLogbookScreen.TabKey(3));

        // A recruit's trait is a cell of its own on the right page, wearing its tag while focused.
        string greedy = CareerCrewSpread.TraitRowPrefix + "3";
        Assert.True(OnPage(Row(shell, greedy), right: true));
        ((IOriginalScreenHost)shell).FocusKey(greedy);
        AssertTagLinesWhole(shell, CareerCrewContent.TraitTip(state, recruit, PilotTraits.Greedy));

        // The pilot's file counts the crashes beside the sorties and kills, and each trait is a cell; pressing one does nothing.
        Press(shell, CareerCrewSpread.MemberRowPrefix + index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains("Record: sorties 5, kills 2, crashes 3", CareerCrewContent.CrewLines(state, pilot));
        Assert.Contains("Record: sorties 5, kills 2, crashes 3", Lines(shell));
        int file = CareerCrewSpread.FileOwner * 8;
        var cells = shell.Rows.Where(r => r.Key.StartsWith(CareerCrewSpread.TraitRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(new[] { file + 0, file + 4 }.Select(i => CareerCrewSpread.TraitRowPrefix + i.ToString(System.Globalization.CultureInfo.InvariantCulture)), cells.Select(r => r.Key));
        Assert.All(new[] { "Gunslinger", "Loyal" }, w => Assert.Contains(w, Lines(shell)));
        Press(shell, cells[1].Key);
        Assert.Contains("PERSONNEL FILE", Lines(shell));
        Assert.Equal(cells[1].Key, shell.FocusedKey);
        AssertTagLinesWhole(shell, CareerCrewContent.TraitTip(state, pilot, PilotTraits.Loyal));
    }

    [Fact]
    public void TheCrewSpread_TagsEachSkillOnAPilotsFile_AndARecruitsSkillLine()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        int slot = state.Voyage.Recruits.Candidates.ToList().FindIndex(r => r.IsPilot);
        Press(shell, OriginalLogbookScreen.TabKey(3));
        string Key(int owner, int s) => CareerCrewSpread.SkillRowPrefix + ((owner * 8) + s).ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(slot >= 0, "the seeded pool holds a pilot");
        ((IOriginalScreenHost)shell).FocusKey(Key(slot, 0));
        Assert.Equal(Key(slot, 0), shell.FocusedKey);
        AssertTagLinesWhole(shell, CareerCrewContent.SkillsTip());

        int index = state.Hands.Crew.ToList().FindIndex(c => c.IsPilot);
        Press(shell, CareerCrewSpread.MemberRowPrefix + index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        for (int s = 0; s < CareerCrewContent.Skills.Length; s++)
        {
            ((IOriginalScreenHost)shell).FocusKey(Key(CareerCrewSpread.FileOwner, s));
            AssertTagLinesWhole(shell, CareerCrewContent.SkillTip(s));
        }

        Press(shell, Key(CareerCrewSpread.FileOwner, 0));
        Assert.Contains("PERSONNEL FILE", Lines(shell));
    }

    [Fact]
    public void TheCrewSpread_HiresARecruit_AndFiresAMemberAfterAsking()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(3));
        var pool = state.Voyage.Recruits.Candidates.ToList();
        var hires = shell.Rows.Where(r => r.Key.StartsWith(CareerCrewPage.HireRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(pool.Count, hires.Count);
        Assert.All(hires, r => Assert.True(OnPage(r, right: true) && r.Enabled, r.Key));
        Assert.Contains(pool[0].Name, Lines(shell));
        Assert.All(CareerCrewContent.RecruitLines(pool[0]), l => Assert.Contains(l, Lines(shell)));
        Assert.Contains(string.Format(System.Globalization.CultureInfo.InvariantCulture, "fee ${0:N0}", state.Hands.HireFee(pool[0])), Lines(shell));
        int bill = state.Hands.WageBill, cash = state.Ledger.Cash;

        Press(shell, CareerCrewPage.HireRowPrefix + "0");

        Assert.Contains(pool[0], state.Hands.Crew);
        Assert.Equal(cash - state.Hands.HireFee(pool[0]), state.Ledger.Cash);
        Assert.Equal(pool.Count - 1, shell.Rows.Count(r => r.Key.StartsWith(CareerCrewPage.HireRowPrefix, StringComparison.Ordinal)));
        Assert.Contains(CareerCrewContent.WageBillLine(state), Lines(shell));
        Assert.Contains(pool[0].Name, shell.Rows.Where(r => r.Key.StartsWith(CareerCrewSpread.MemberRowPrefix, StringComparison.Ordinal)).Select(r => r.Label));

        // FIRE on the hire's file asks; Keep leaves them, Fire takes them off the crew and the save.
        string hired = state.Hands.Crew.ToList().IndexOf(pool[0]).ToString(System.Globalization.CultureInfo.InvariantCulture);
        Press(shell, CareerCrewSpread.MemberRowPrefix + hired);
        Press(shell, CareerCrewPage.FireRowPrefix + hired);
        Press(shell, OriginalShell.DialogNoKey);
        Assert.Contains(pool[0], state.Hands.Crew);
        Press(shell, CareerCrewPage.FireRowPrefix + hired);
        Press(shell, OriginalShell.DialogYesKey);
        Assert.DoesNotContain(pool[0], state.Hands.Crew);
        Assert.Equal(bill, state.Hands.WageBill);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerCrewSpread.SheetKey);
        Assert.Contains(shell.Rows, r => r.Key.StartsWith(CareerCrewPage.HireRowPrefix, StringComparison.Ordinal));
        Assert.True(career.Open(state.Name));
        Assert.DoesNotContain(career.Current!.Hands.Crew, c => c.Id == pool[0].Id);

        // With the cash gone every HIRE greys, and the refusal foots the right page.
        career.Current.Ledger.TrySpend(career.Current.Day, LedgerCategory.Market, career.Current.Ledger.Cash);
        Assert.All(shell.Rows.Where(r => r.Key.StartsWith(CareerCrewPage.HireRowPrefix, StringComparison.Ordinal)), r => Assert.False(r.Enabled));
        Assert.Contains(CareerWords.NoCash + ".", Lines(shell));
    }

    [Fact]
    public void ARecruitsName_OpensTheirFile_WithHireOnIt()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(3));
        var pool = state.Voyage.Recruits.Candidates.ToList();
        string name = CareerCrewSpread.RecruitRowPrefix + "1", hire = CareerCrewPage.HireRowPrefix + "1";
        Assert.Equal(pool.Select(r => r.Name), shell.Rows.Where(r => r.Key.StartsWith(CareerCrewSpread.RecruitRowPrefix, StringComparison.Ordinal)).Select(r => r.Label));

        // The file covers the list and holds the recruit's name, fee, notes and HIRE, where the cursor goes.
        Press(shell, name);
        var sheet = shell.Compose().Overlays.Single(o => o.Revs != 0f && o.Lines.Any(l => l.Text == "PERSONNEL FILE"));
        string fee = string.Format(System.Globalization.CultureInfo.InvariantCulture, "fee ${0:N0}", state.Hands.HireFee(pool[1]));
        Assert.All(new[] { pool[1].Name, fee, "BIOGRAPHY", Biography(pool[1]), CareerCrewContent.RecruitLines(pool[1])[0] }, t => Assert.Contains(sheet.Lines, l => l.Text == t));
        Assert.Single(sheet.Pictures, p => p.Art.Name == CrewFiles.Shipped.PhotoPath(pool[1].File!));
        Assert.DoesNotContain("RECRUITS", Lines(shell));
        Assert.Equal(hire, Assert.Single(shell.Rows, r => r.Key.StartsWith(CareerCrewPage.HireRowPrefix, StringComparison.Ordinal)).Key);
        Assert.Equal(hire, shell.FocusedKey);

        // Back returns to the name in the list; HIRE on the file enlists the recruit with that file and closes it.
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal((OriginalScreen.CareerCrew, name), (shell.Screen, shell.FocusedKey));
        Press(shell, name);
        var file = pool[1].File;
        Press(shell, hire);
        Assert.Contains(pool[1], state.Hands.Crew);
        Assert.Contains("RECRUITS", Lines(shell));
        Assert.True(career.Open(state.Name));
        Assert.Equal(file, career.Current!.Hands.Crew.Single(c => c.Name == pool[1].Name).File);

        // With the cash gone the file's HIRE greys under its refusal.
        state = career.Current;
        state.Ledger.TrySpend(state.Day, LedgerCategory.Market, state.Ledger.Cash);
        Press(shell, CareerCrewSpread.RecruitRowPrefix + "0");
        Assert.False(Row(shell, CareerCrewPage.HireRowPrefix + "0").Enabled);
        Assert.Contains(shell.Compose().Overlays.SelectMany(o => o.Lines), l => l.Text == CareerWords.NoCash + "." && l.Colour == CareerLogbookChrome.Alarm);
    }

    [Fact]
    public void TheCrewSpread_ChangeOpensTheArticlesChoice_WhichSignsAndCloses()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(3));
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerCrewPage.ArticlesRowPrefix, StringComparison.Ordinal));

        // CHANGE opens the three choices at the left page's foot, the cursor on the Articles in force, wearing its tag.
        Press(shell, CareerCrewSpread.ChangeKey);
        var choices = shell.Rows.Where(r => r.Key.StartsWith(CareerCrewPage.ArticlesRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(new[] { "WAGES", "SHARES", "MIXED" }, choices.Select(r => r.Label));
        Assert.All(choices, r => Assert.True(OnPage(r, right: false), r.Key));
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerCrewSpread.ChangeKey);
        Assert.Equal(CareerCrewPage.ArticlesRowPrefix + "0", shell.FocusedKey);
        AssertTagLinesWhole(shell, CareerCrewContent.ArticlesTip(state, ArticlesMode.Wages));

        // Back closes it unsigned. On day 0 a choice takes effect at once and the choice closes onto CHANGE.
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal((OriginalScreen.CareerCrew, CareerCrewSpread.ChangeKey), (shell.Screen, shell.FocusedKey));
        Press(shell, CareerCrewSpread.ChangeKey);
        Press(shell, CareerCrewPage.ArticlesRowPrefix + "1");
        Assert.Equal(ArticlesMode.Shares, state.Hands.ArticlesMode);
        Assert.Equal(CareerCrewSpread.ChangeKey, shell.FocusedKey);
        Assert.Contains("Shares in force.", Lines(shell));
        Assert.Contains(CareerCrewContent.ArticlesPay(state.Tunes, ArticlesMode.Shares), Lines(shell));
        Assert.Contains("Wage bill $0 a week", Lines(shell));

        // A day on: signed for the next payday, the Shares still in force; both saved.
        Assert.True(career.Wait());
        Press(shell, CareerCrewSpread.ChangeKey);
        Assert.Equal(CareerCrewPage.ArticlesRowPrefix + "1", shell.FocusedKey);
        Press(shell, CareerCrewPage.ArticlesRowPrefix + "2");
        Assert.Equal((ArticlesMode.Shares, ArticlesMode.Mixed), (state.Hands.ArticlesMode, state.Hands.ArticlesSigned));
        Assert.Contains($"Shares in force; Mixed from payday, day {state.NextPayday}.", Lines(shell));
        Assert.True(career.Open(state.Name));
        Assert.Equal((ArticlesMode.Shares, ArticlesMode.Mixed), (career.Current!.Hands.ArticlesMode, career.Current.Hands.ArticlesSigned));
    }

    [Fact]
    public void TheCrewSpread_ScrollsALargeCrew_WithNothingOverlappingOrPassingThePage()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        CareerPoseAid.FillSeats(state);
        for (int n = 0; n < 4; n++)
        {
            var pilot = state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "test-crew", n), (9, 9), state.Tunes));
            (pilot.Traits, pilot.Experience, pilot.Sorties, pilot.Kills, pilot.Morale) = (PilotTraits.Gunslinger | PilotTraits.Careful | PilotTraits.Hothead, 9999, 999, 999, 8);
            (pilot.Injury, pilot.InjuryDaysLeft) = (InjuryState.BadlyHurt, 28);
        }

        Press(shell, OriginalLogbookScreen.TabKey(3));
        string Key(int i) => CareerCrewSpread.MemberRowPrefix + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var shown = shell.Rows.Where(r => r.Key.StartsWith(CareerCrewSpread.MemberRowPrefix, StringComparison.Ordinal)).ToList();
        int total = state.Hands.Crew.Count;
        Assert.True(shown.Count < total, $"{total} members show {shown.Count}");
        Assert.Contains("1 to " + shown.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of " + total.ToString(System.Globalization.CultureInfo.InvariantCulture), Lines(shell));
        Assert.NotNull(Thumb(shell, right: false));

        // Walking down off the last row showing brings the next into view; picking the last shows its whole file.
        ((IOriginalScreenHost)shell).FocusKey(shown[^1].Key);
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.Equal(Key(shown.Count), shell.FocusedKey);
        var list = shell.Lists.Single(l => l.Key == CareerLogbookChrome.ListKey).Window;
        shell.Step(new MenuCommands { Pointer = new MenuPointer(list.X + 10f, list.Y + 10f, false, false, 50) });
        Press(shell, Key(total - 1));
        Assert.All(CareerCrewContent.CrewLines(state, state.Hands.Crew[^1]), l => Assert.Contains(l, Lines(shell)));

        // No row lies over another, no member's line passes the Articles, and nothing passes the page's foot.
        var rows = shell.Rows.Skip(OriginalLogbookScreen.Tabs.Length + 1).Where(r => r.Key != CareerCrewSpread.SheetKey).ToList();
        foreach (var (a, b) in rows.SelectMany((a, i) => rows.Skip(i + 1).Select(b => (a, b))))
        {
            Assert.False(a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height, $"{a.Key} overlaps {b.Key}");
        }

        var articles = Lines(shell, page: false).Single(l => l.Text == "THE ARTICLES");
        Assert.All(Lines(shell, page: false).Where(l => l.Y < articles.Y), l => Assert.True(l.Y + l.Size <= articles.Y, l.Text));
        Assert.All(Lines(shell, page: false).Concat(Lines(shell, page: true)), l => Assert.True(l.Y + l.Size <= CareerLogbookChrome.PageFoot, l.Text));

        // The wheel takes the list back to its top.
        var window = shell.Lists.Single(l => l.Key == CareerLogbookChrome.ListKey).Window;
        shell.Step(new MenuCommands { Pointer = new MenuPointer(window.X + 10f, window.Y + 10f, false, false, -50) });
        Assert.Equal(Key(0), shell.Rows.First(r => r.Key.StartsWith(CareerCrewSpread.MemberRowPrefix, StringComparison.Ordinal)).Key);
    }

    [Fact]
    public void TheCrewSpread_ListsTheBrig_AndRansomsRecruitsAndReleasesFromACaptivesFile()
    {
        var shell = Brig(out var career);
        var state = career.Current!;
        var captives = state.Spoils.Captives.ToList();
        Assert.Equal(state.Zeppelin.BrigCap, captives.Count);

        // The brig between the crew list and the Articles, a captive a row by name with its faction and ransom. A full brig leaves the
        // list its scroll, and no row lies over another.
        var held = CaptiveRows(shell);
        Assert.Equal(captives.Select(c => c.Name(career.Names)), held.Select(r => r.Label));
        Assert.All(held, r => Assert.True(OnPage(r, right: false), r.Key));
        Assert.Contains(string.Format(System.Globalization.CultureInfo.InvariantCulture, "THE BRIG, {0} OF {0}", captives.Count), Lines(shell));
        var ransom = Lines(shell, page: false).First(l => l.Text == CareerWords.Money(captives[0].Ransom));
        Assert.InRange(ransom.Y, held[0].Y, held[0].Y + held[0].Height);
        Assert.Contains(Lines(shell, page: false), l => l.Y == ransom.Y && l.Text.Length > 0 && l != ransom);
        var members = shell.Rows.Where(r => r.Key.StartsWith(CareerCrewSpread.MemberRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.True(members.Max(r => r.Y + r.Height) <= held.Min(r => r.Y), "the list runs into the brig");
        var articles = Lines(shell, page: false).Single(l => l.Text == "THE ARTICLES");
        Assert.True(held.Max(r => r.Y + r.Height) <= articles.Y, "the brig runs into the Articles");
        var rows = shell.Rows.Skip(OriginalLogbookScreen.Tabs.Length + 1).ToList();
        foreach (var (a, b) in rows.SelectMany((a, i) => rows.Skip(i + 1).Select(b => (a, b))))
        {
            Assert.False(a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height, $"{a.Key} overlaps {b.Key}");
        }

        // A pick lays its file over the right page and hides the recruits. The file holds the name, what it was, the ransom,
        // PHOTO and BIOGRAPHY, the skills RECRUIT would enlist and the tag's terms. The sale page's three controls stand on it.
        Press(shell, CareerCrewSpread.CaptiveRowPrefix + "0");
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerCrewPage.HireRowPrefix, StringComparison.Ordinal));
        Assert.DoesNotContain("RECRUITS", Lines(shell));
        var sheet = shell.Compose().Overlays.Single(o => o.Revs != 0f && o.Lines.Any(l => l.Text == "CAPTIVE"));
        var tag = CareerPrizesContent.CaptiveLines(career, state)[0].Tag;
        var recruit = captives[0].Recruit(state.Spoils.CapturedAce(captives[0]), AceNames.Shipped, state.Tunes);
        Assert.True(recruit.IsPilot);
        var texts = new[] { tag[0], tag[1], "ransom " + CareerWords.Money(captives[0].Ransom), "BIOGRAPHY", "Const", "Draw", "Eye", "Hand", "Touch", "Sense", CareerCrewContent.RecruitLines(recruit)[0], Biography(recruit) };
        Assert.All(texts.Concat(tag.Skip(2)), t => Assert.Contains(sheet.Lines, l => l.Text == t));
        Assert.Single(sheet.Pictures, p => p.Art.Name == CrewFiles.Shipped.PhotoPath(captives[0].File!));
        Assert.Equal(new[] { "RANSOM", "RECRUIT", "RELEASE" }, Enumerable.Range(0, 3).Select(k => Row(shell, CaptiveControl(state, 0, k)).Label));
        Assert.All(Enumerable.Range(0, 3), k => Assert.True(Row(shell, CaptiveControl(state, 0, k)) is { Enabled: true } r && OnPage(r, right: true), k.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        // RANSOM pays the ransom and takes the captive from the brig, closing the file onto the recruits.
        int cash = state.Ledger.Cash;
        Press(shell, CaptiveControl(state, 0, 0));
        Assert.Equal(cash + captives[0].Ransom, state.Ledger.Cash);
        Assert.DoesNotContain(captives[0], state.Spoils.Captives);
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerCrewSpread.SheetKey);
        Assert.Contains(shell.Rows, r => r.Key.StartsWith(CareerCrewPage.HireRowPrefix, StringComparison.Ordinal));

        // RECRUIT enlists the next and takes it from the brig; the crew's heading counts it.
        int crew = state.Hands.Crew.Count;
        Press(shell, CareerCrewSpread.CaptiveRowPrefix + "0");
        Press(shell, CaptiveControl(state, 0, 1));
        Assert.Equal(crew + 1, state.Hands.Crew.Count);
        Assert.DoesNotContain(captives[1], state.Spoils.Captives);
        Assert.Contains(CareerCrewContent.CrewHeading(state), Lines(shell));

        // RELEASE frees the next for the fame the tag names.
        int fame = state.Notoriety.Fame;
        Press(shell, CareerCrewSpread.CaptiveRowPrefix + "0");
        Press(shell, CaptiveControl(state, 0, 2));
        Assert.DoesNotContain(captives[2], state.Spoils.Captives);
        Assert.Equal(fame + state.Tunes.Market.CaptiveReleaseFame, state.Notoriety.Fame);
        Assert.Equal(captives.Count - 3, CaptiveRows(shell).Count);
        Assert.True(career.Open(state.Name));
        Assert.Equal((captives.Count - 3, crew + 1), (career.Current!.Spoils.Captives.Count, career.Current.Hands.Crew.Count));
    }

    [Fact]
    public void TheCrewSpread_GreysARefusedRecruit_UnderTheContentsWords()
    {
        var shell = Brig(out var career);
        var state = career.Current!;
        for (int n = 0; !state.Hands.QuartersFull; n++)
        {
            state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "test-crew", n), state.Tunes.Crew.StartingSkill, state.Tunes));
        }

        Press(shell, CareerCrewSpread.CaptiveRowPrefix + "0");
        Assert.False(Row(shell, CaptiveControl(state, 0, 1)).Enabled);
        Assert.True(Row(shell, CaptiveControl(state, 0, 0)).Enabled && Row(shell, CaptiveControl(state, 0, 2)).Enabled);
        var refusal = shell.Compose().Overlays.SelectMany(o => o.Lines).Single(l => l.Text == "RECRUIT: " + CareerWords.QuartersFull);
        Assert.Equal(CareerLogbookChrome.Alarm, refusal.Colour);
    }

    [Fact]
    public void TheMarketSpread_ReadsTheStockLoadoutsOnce_AcrossFrames()
    {
        // Every BUY line's label and every airframe's price asks for the stock fits. A source read per ask parsed
        // the file hundreds of times a frame and held the Market tab near 6 fps.
        int loads = 0;
        string path = Path.Combine(TestData.RepoRoot, "CSVM", "data", "stock_loadouts.json");
        var shell = Bridge(out var career, stock: () =>
        {
            loads++;
            return StockLoadouts.Load(path);
        });
        var state = career.Current!;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        Mount(state);
        Press(shell, OriginalLogbookScreen.TabKey(4));
        Assert.Equal(OriginalScreen.CareerPort, shell.Screen);
        for (int frame = 0; frame < 10; frame++)
        {
            shell.Step(new MenuCommands());
            shell.Compose();
        }

        Assert.InRange(loads, 0, 1);
    }

    [Fact]
    public void TheMarketSpread_KeptTable_ShowsABuyOnTheNextFrame()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        var line = Mount(state);
        Press(shell, OriginalLogbookScreen.TabKey(4));
        int before = state.Voyage.Shelf.PackagesOf(line);
        PickMarket(shell, career, i => i.Rounds == line);
        Assert.Contains(Lines(shell), l => l.StartsWith("On the shelf: " + before.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));

        Press(shell, CareerMarketSpread.BuyKey);
        Assert.Contains(Lines(shell), l => l.StartsWith("On the shelf: " + (before - 1).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
    }

    [Fact]
    public void TheMarketSpread_IsOneTable_OfTheShelfAndTheHold_UnderFiveFilters()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var line = Mount(state);
        state.Hold.AddRounds(line, PortShelf.RoundsPerPackage(line.Calibre) * 7 / 5);
        state.Hold.AddGuns(new GunStock(2, Damaged: true), 1);
        state.Spoils.StowCrates(GoodsKind.Liquor, 2);
        Press(shell, OriginalLogbookScreen.TabKey(4));

        // The five paper tabs stand over the left page, ALL on: one line a stock, the rounds' Hold and Shelf both.
        var tabs = Enumerable.Range(0, 5).Select(f => Row(shell, CareerMarketSpread.FilterPrefix + f.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToList();
        Assert.Equal(new[] { "ALL", "AMMO", "PARTS", "CARGO", "BROKER" }, tabs.Select(r => r.Label));
        Assert.All(tabs, r => Assert.True(r.Y < CareerLogbookChrome.PageY && r.X >= CareerLogbookChrome.LeftPageX, r.Key));
        var items = CareerMarketContent.Items(career, state, MarketFilter.Everything);
        Assert.Equal(items.Take(MarketRows(shell).Count).Select(i => i.Name), MarketRows(shell).Select(r => r.Label));
        Assert.Single(items, i => i.Rounds == line);
        var rounds = items.Single(i => i.Rounds == line);
        Assert.Equal("1.4", CareerMarketContent.Cells(state, rounds)[0]);
        Assert.Equal(state.Voyage.Shelf.PackagesOf(line).ToString(System.Globalization.CultureInfo.InvariantCulture), CareerMarketContent.Cells(state, rounds)[2]);
        Assert.Contains(items, i => i.Gun is { Damaged: true } && i.Shelf == 0);
        Assert.Contains("Hold", Lines(shell));
        Assert.Contains("Shelf", Lines(shell));

        // Each filter keeps its kind; the triggers step them, wrapping.
        foreach (var (filter, kind) in new[] { (1, MarketFilter.Ammunition), (2, MarketFilter.Parts), (3, MarketFilter.Cargo) })
        {
            Press(shell, CareerMarketSpread.FilterPrefix + filter.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var shown = CareerMarketContent.Items(career, state, kind);
            Assert.NotEmpty(shown);
            Assert.All(shown, i => Assert.Equal(kind, i.Kind));
            Assert.Equal(shown.Take(MarketRows(shell).Count).Select(i => i.Name), MarketRows(shell).Select(r => r.Label));
        }

        // On over the brokers' lines, the tip first, to ALL, and back to the cargo.
        shell.Step(new MenuCommands { NextFilter = true });
        Assert.StartsWith("Tip: ", MarketRows(shell)[0].Label, StringComparison.Ordinal);
        shell.Step(new MenuCommands { NextFilter = true });
        Assert.Equal(items.Take(MarketRows(shell).Count).Select(i => i.Name), MarketRows(shell).Select(r => r.Label));
        shell.Step(new MenuCommands { PreviousFilter = true });
        shell.Step(new MenuCommands { PreviousFilter = true });
        Assert.Equal(new[] { "Liquor", "Grain" }, MarketRows(shell).Select(r => r.Label));
    }

    [Fact]
    public void TheMarketSpread_BuysAPackageARackAGunAndAnEngine_AndSellsAPackageAndAll()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        var line = Mount(state);
        Press(shell, OriginalLogbookScreen.TabKey(4));
        int per = PortShelf.RoundsPerPackage(line.Calibre);

        int cash = state.Ledger.Cash;
        PickMarket(shell, career, i => i.Rounds == line);
        Press(shell, CareerMarketSpread.BuyKey);
        Assert.Equal((cash - state.Market.PackageBuyPrice(line), per), (state.Ledger.Cash, state.Hold.RoundsOf(line)));

        string rocket = state.Voyage.Shelf.RocketStock.First(p => state.Voyage.Shelf.RacksOf(p.Key, state.Tunes) > 0).Key;
        cash = state.Ledger.Cash;
        PickMarket(shell, career, i => i.Rocket == rocket);
        Press(shell, CareerMarketSpread.BuyKey);
        Assert.Equal((cash - state.Market.RackBuyPrice(rocket), state.Tunes.Market.RocketRack(rocket)), (state.Ledger.Cash, state.Hold.RocketsOf(rocket)));

        var gun = new GunStock(state.Voyage.Shelf.Guns.First().Key);
        cash = state.Ledger.Cash;
        PickMarket(shell, career, i => i.Gun == gun);
        Press(shell, CareerMarketSpread.BuyKey);
        Assert.Equal((cash - state.Market.BuyPrice(gun.CataloguePrice), 1), (state.Ledger.Cash, state.Hold.GunsOf(gun)));

        var engine = state.Voyage.Shelf.Engines.First().Key;
        PickMarket(shell, career, i => i.Engine == engine);
        Press(shell, CareerMarketSpread.BuyKey);
        Assert.Equal(1, state.Hold.EnginesOf(engine));

        // SELL takes a package, the part left after it, then nothing; SELL ALL empties a line.
        state.Hold.AddRounds(line, per / 2);
        cash = state.Ledger.Cash;
        PickMarket(shell, career, i => i.Rounds == line);
        Press(shell, CareerMarketSpread.SellKey);
        Assert.Equal((cash + state.Market.RoundsSalePrice(line, per), per / 2), (state.Ledger.Cash, state.Hold.RoundsOf(line)));
        Press(shell, CareerMarketSpread.SellAllKey);
        Assert.Equal(0, state.Hold.RoundsOf(line));

        state.Hold.AddGuns(gun, 2);
        PickMarket(shell, career, i => i.Gun == gun);
        Press(shell, CareerMarketSpread.SellAllKey);
        Assert.Equal(0, state.Hold.GunsOf(gun));
        Assert.True(career.Open(state.Name));
        Assert.Equal((state.Tunes.Market.RocketRack(rocket), 1), (career.Current!.Hold.RocketsOf(rocket), career.Current.Hold.EnginesOf(engine)));
    }

    [Fact]
    public void TheMarketSpread_BuyAll_TakesWhatTheCashCovers()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var line = Mount(state);
        int price = state.Market.PackageBuyPrice(line);
        Assert.True(state.Voyage.Shelf.PackagesOf(line) >= 2, "the pose needs two packages on the shelf");
        state.Ledger.TrySpend(state.Day, LedgerCategory.Market, state.Ledger.Cash - ((2 * price) - 1));
        Press(shell, OriginalLogbookScreen.TabKey(4));
        PickMarket(shell, career, i => i.Rounds == line);

        Press(shell, CareerMarketSpread.BuyAllKey);
        Assert.Equal(PortShelf.RoundsPerPackage(line.Calibre), state.Hold.RoundsOf(line));
        Assert.Equal(price - 1, state.Ledger.Cash);
    }

    [Fact]
    public void TheMarketSpread_GreysABuyTheCashCannotCover_UnderTheRefusal()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Ledger.TrySpend(state.Day, LedgerCategory.Market, state.Ledger.Cash);
        Press(shell, OriginalLogbookScreen.TabKey(4));
        PickMarket(shell, career, i => i.Gun != null);

        Assert.False(Row(shell, CareerMarketSpread.BuyKey).Enabled);
        Assert.False(Row(shell, CareerMarketSpread.BuyAllKey).Enabled);
        Assert.False(Row(shell, CareerMarketSpread.SellKey).Enabled);
        Assert.Contains(Lines(shell, page: true), l => l.Text == CareerWords.NoCash + "." && l.Colour == CareerLogbookChrome.Alarm);
        int entries = state.Ledger.Entries.Count;
        Press(shell, CareerMarketSpread.BuyKey);
        Assert.Equal(entries, state.Ledger.Entries.Count);
    }

    [Fact]
    public void TheMarketSpread_APressFromThePad_GoesOnToBuy_ThenRightToBuyAll_AndDownToSell()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        var line = Mount(state);
        state.Hold.AddRounds(line, 10);
        Press(shell, OriginalLogbookScreen.TabKey(4));
        int at = PickMarket(shell, career, i => i.Rounds == line);
        Assert.Equal(CareerMarketSpread.ItemRowPrefix + at.ToString(System.Globalization.CultureInfo.InvariantCulture), shell.FocusedKey);

        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(CareerMarketSpread.BuyKey, shell.FocusedKey);
        shell.Step(new MenuCommands { MoveX = 1 });
        Assert.Equal(CareerMarketSpread.BuyAllKey, shell.FocusedKey);
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.Equal(CareerMarketSpread.SellAllKey, shell.FocusedKey);
        shell.Step(new MenuCommands { MoveX = -1 });
        Assert.Equal(CareerMarketSpread.SellKey, shell.FocusedKey);
    }

    [Fact]
    public void TheMarketSpread_BuyAllFromThePad_ReturnsTheFocusToTheItem()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        var line = Mount(state);
        Press(shell, OriginalLogbookScreen.TabKey(4));
        string item = CareerMarketSpread.ItemRowPrefix + PickMarket(shell, career, i => i.Rounds == line).ToString(System.Globalization.CultureInfo.InvariantCulture);

        shell.Step(new MenuCommands { Accept = true });
        shell.Step(new MenuCommands { MoveX = 1 });
        Assert.Equal(CareerMarketSpread.BuyAllKey, shell.FocusedKey);
        shell.Step(new MenuCommands { Accept = true });
        Assert.True(state.Hold.RoundsOf(line) > 0);
        Assert.Equal(item, shell.FocusedKey);

        // The shelf bought out, a press goes on to SELL; SELL ALL comes back to the line as well.
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(CareerMarketSpread.SellKey, shell.FocusedKey);
        shell.Step(new MenuCommands { MoveX = 1 });
        Assert.Equal(CareerMarketSpread.SellAllKey, shell.FocusedKey);
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(0, state.Hold.RoundsOf(line));
        Assert.Equal(item, shell.FocusedKey);
    }

    [Fact]
    public void TheMarketSpread_BuyFromThePad_StaysOnBuy_UntilTheLastOneReturnsToTheItem()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        var line = Mount(state);
        int packages = state.Voyage.Shelf.PackagesOf(line);
        Assert.True(packages >= 2, "the pose needs two packages on the shelf");
        Press(shell, OriginalLogbookScreen.TabKey(4));
        string item = CareerMarketSpread.ItemRowPrefix + PickMarket(shell, career, i => i.Rounds == line).ToString(System.Globalization.CultureInfo.InvariantCulture);

        shell.Step(new MenuCommands { Accept = true });
        for (int i = 1; i < packages; i++)
        {
            shell.Step(new MenuCommands { Accept = true });
            Assert.Equal(CareerMarketSpread.BuyKey, shell.FocusedKey);
        }

        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(0, state.Voyage.Shelf.PackagesOf(line));
        Assert.Equal(item, shell.FocusedKey);
    }

    [Fact]
    public void TheMarketSpread_BackOnABuyButton_ReturnsToTheItem_AndKeepsTheLogOpen()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        var line = Mount(state);
        Press(shell, OriginalLogbookScreen.TabKey(4));
        string item = CareerMarketSpread.ItemRowPrefix + PickMarket(shell, career, i => i.Rounds == line).ToString(System.Globalization.CultureInfo.InvariantCulture);

        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(CareerMarketSpread.BuyKey, shell.FocusedKey);
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerPort, shell.Screen);
        Assert.Equal(item, shell.FocusedKey);
    }

    [Fact]
    public void TheMarketSpread_ADoubleClickOnTheShelfBuys_OnTheHoldSells_AndShiftMovesTen()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        Mount(state);
        var gun = new GunStock(state.Voyage.Shelf.Guns.First().Key);
        Press(shell, OriginalLogbookScreen.TabKey(4));
        int at = PickMarket(shell, career, i => i.Gun == gun);
        var row = Row(shell, CareerMarketSpread.ItemRowPrefix + at.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var (holdEnd, shelfStart, shelfEnd) = CareerMarketSpread.CellBounds(row.X);
        float y = row.Y + (row.Height / 2f), shelfX = (shelfStart + shelfEnd) / 2f, holdX = holdEnd - 6f;

        // A single click picks and moves nothing; its double buys one off the shelf.
        ClickWith(shell, shelfX, y);
        Assert.Equal(0, state.Hold.GunsOf(gun));
        ClickWith(shell, shelfX, y, doubled: true);
        Assert.Equal(1, state.Hold.GunsOf(gun));

        // A double on the Hold cell sells it back.
        ClickWith(shell, holdX, y, doubled: true);
        Assert.Equal(0, state.Hold.GunsOf(gun));

        // Shift on the Shelf cell buys ten, as far as the shelf goes; Shift on SELL sells ten, as far as the hold goes.
        int shelf = state.Voyage.Shelf.GunsOf(gun.Calibre);
        ClickWith(shell, shelfX, y, shift: true);
        Assert.Equal(Math.Min(10, shelf), state.Hold.GunsOf(gun));
        var sell = Row(shell, CareerMarketSpread.SellKey);
        ClickWith(shell, sell.X + 4f, sell.Y + (sell.Height / 2f), shift: true);
        Assert.Equal(0, state.Hold.GunsOf(gun));
    }

    [Fact]
    public void TheMarketSpread_WritesTheDataFilesTextOverTheOriginals_AndCargoFromIt()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Spoils.StowCrates(GoodsKind.Medicine, 1);
        Press(shell, OriginalLogbookScreen.TabKey(4));
        PickMarket(shell, career, i => i.Crate == GoodsKind.Medicine);
        string text = CareerMarketTexts.Shipped.For("cargo:Medicine")!;
        var spread = shell.Compose().Overlays.SelectMany(o => o.Lines).Where(l => l.Italic).Select(l => l.Text.Replace('\n', ' ')).ToList();
        Assert.Contains(text, spread);
        Assert.Contains(Lines(shell), l => l.StartsWith("The port pays " + CareerWords.Money(state.Market.CargoPrice(GoodsKind.Medicine)), StringComparison.Ordinal));
    }

    [Fact]
    public void TheAircraftSpread_BuysAStockFittedPlaneIntoAFreeDeckPlace_AtItsPrice_AndRefusesOnAFullDeck()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        Press(shell, OriginalLogbookScreen.TabKey(5));
        Assert.Equal(OriginalScreen.CareerAircraft, shell.Screen);

        // BUY lists the shelf's airframes by type, then its used offers; the first is picked and its sheet stands on the right with BUY.
        var lines = CareerPortContent.AircraftLines(career, state, sell: false);
        var airframes = state.Voyage.Shelf.Airframes.Select(a => a.Key).ToList();
        var used = state.Voyage.Shelf.Used.Select(u => career.AirframeLabel(u.Airframe) + ", used");
        Assert.Equal(airframes.Select(career.AirframeLabel).Concat(used), AircraftRows(shell).Select(r => r.Label));
        Assert.Contains("AIRCRAFT ON OFFER", Lines(shell));
        Assert.All(CareerHangarContent.FitLines(lines[0].Plane), l => Assert.Contains(l, Lines(shell)));
        var buy = Row(shell, lines[0].Key);
        Assert.Equal("BUY", buy.Label);
        Assert.True(OnPage(buy, right: true) && buy.Enabled);
        Assert.Equal(CareerPortPage.TradeRowPrefix + "0", buy.Key);

        // The press buys the plane stock-fitted at the market's price, saved.
        int price = state.Market.PlaneBuyPrice(airframes[0], career.StockFit(airframes[0]));
        Assert.Contains("Price " + CareerWords.Money(price), Lines(shell));
        int cash = state.Ledger.Cash, planes = state.Planes.Count;
        Press(shell, buy.Key);
        Assert.Equal((planes + 1, cash - price), (state.Planes.Count, state.Ledger.Cash));
        var stock = CareerState.Starter(airframes[0], 0, career.StockFit(airframes[0]));
        Assert.Equal((stock.Airframe, stock.Engine), (state.Planes[^1].Build.Airframe, state.Planes[^1].Build.Engine));
        Assert.True(career.Open(state.Name));
        Assert.Equal(planes + 1, career.Current!.Planes.Count);

        // The deck is full now: BUY greys under the red refusal and a press changes nothing.
        state = career.Current;
        Assert.True(state.HangarFull);
        Assert.False(Row(shell, lines[0].Key).Enabled);
        Assert.Contains(Lines(shell, page: true), l => l.Text == CareerWords.DeckFull + "." && l.Colour == CareerLogbookChrome.Alarm);
        int entries = state.Ledger.Entries.Count;
        Press(shell, lines[0].Key);
        Assert.Equal((planes + 1, entries), (state.Planes.Count, state.Ledger.Entries.Count));
    }

    [Fact]
    public void TheAircraftSpread_ShowsAUsedOfferWornAndPriced_AndBuysThatPlane()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        Assert.NotEmpty(state.Voyage.Shelf.Used);
        Press(shell, OriginalLogbookScreen.TabKey(5));

        // The used line follows the new ones; its sheet names it used, with its condition, quote and price.
        var lines = CareerPortContent.AircraftLines(career, state, sell: false);
        int at = lines.FindIndex(l => l.Used);
        Press(shell, CareerAircraftSpread.ItemRowPrefix + at.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var shown = lines[at].Plane;
        int airframe = shown.Build.Airframe;
        string type = career.AirframeLabel(airframe);
        int price = state.Market.UsedPlaneBuyPrice(shown, career.StockFit(airframe));
        Assert.Contains(type + ", used", Lines(shell));
        Assert.Contains(CareerHangarContent.ConditionLine(state, shown), Lines(shell));
        Assert.Contains("Price " + CareerWords.Money(price), Lines(shell));

        // BUY takes that plane, worn as shown, at that price.
        int cash = state.Ledger.Cash;
        Press(shell, lines[at].Key);
        Assert.Equal(cash - price, state.Ledger.Cash);
        Assert.Equal(CustomPlaneStore.Serialize(shown.Build), CustomPlaneStore.Serialize(state.Planes[^1].Build));
        Assert.Equal((shown.DamagedParts, shown.TotalZoneDamage), (state.Planes[^1].DamagedParts, state.Planes[^1].TotalZoneDamage));
        Assert.Equal(lines.Count(l => l.Used) - 1, state.Voyage.Shelf.Used.Count);
    }

    [Fact]
    public void TheAircraftSpread_SellsAPlaneWhole_AtItsValueLessTheRepairQuote_ButNeverTheLastThatFlies()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(5));
        Press(shell, CareerAircraftSpread.SellKey);

        // SELL lists the gang's planes; the second is picked and its sheet shows the sale's sum.
        Assert.Equal(state.Planes.Select(p => p.Build.Name), AircraftRows(shell).Select(r => r.Label));
        Assert.Contains("THE DECK", Lines(shell));
        Press(shell, CareerAircraftSpread.ItemRowPrefix + "1");
        var plane = state.Planes[1];
        int quote = state.Workshop.ShopQuote(plane).Cost;
        Assert.True(quote > 0, "the starter carries wear");
        int price = state.Market.SellPrice(plane.WholeValue) - quote;
        Assert.Equal(state.Market.PlaneSalePrice(1), price);
        Assert.Contains("The port pays " + CareerWords.Money(price), Lines(shell));
        Assert.Contains(CareerHangarContent.ConditionLine(state, plane), Lines(shell));
        var line = CareerPortContent.AircraftLines(career, state, sell: true)[1];
        var sell = Row(shell, line.Key);
        Assert.Equal("SELL", sell.Label);

        // Sold whole: the cash takes the price, the hold stays empty.
        int cash = state.Ledger.Cash;
        Press(shell, sell.Key);
        Assert.Equal(cash + price, state.Ledger.Cash);
        Assert.DoesNotContain(plane, state.Planes);
        Assert.Empty(state.Hold.Engines);
        Assert.Empty(state.Hold.Guns);

        // The last plane able to fly is refused, named in red.
        Press(shell, CareerAircraftSpread.ItemRowPrefix + "0");
        var last = CareerPortContent.AircraftLines(career, state, sell: true)[0];
        Assert.Equal(CareerWords.NoFlier, last.Why);
        Assert.False(Row(shell, last.Key).Enabled);
        Assert.Contains(Lines(shell, page: true), l => l.Text == CareerWords.NoFlier + "." && l.Colour == CareerLogbookChrome.Alarm);
        Press(shell, last.Key);
        Assert.Single(state.Planes);
    }

    [Fact]
    public void TheAircraftSpread_ListsFoundPlanesMarkedPrize_AndSellsOneAndKeepsAnother()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Zeppelin.SetLevel(ZeppelinModule.HangarDeck, CSVM.Session.Career.Zeppelin.MaxLevel);
        int airframe = state.Voyage.Shelf.Airframes.First().Key;
        var found = new[] { "Prize 1", "Prize 2" }.Select(n =>
        {
            var build = CareerState.Starter(airframe, 0, null);
            build.Name = n;
            return new PlaneInstance(build);
        }).ToList();
        state.Spoils.RestorePrizes(Array.Empty<System.Collections.Generic.KeyValuePair<GoodsKind, int>>(), found, Array.Empty<ZeppelinPrize>());
        Press(shell, OriginalLogbookScreen.TabKey(5));
        Press(shell, CareerAircraftSpread.SellKey);

        // The prizes lead the gang's planes, each marked PRIZE; the first is picked with SELL and KEEP.
        Assert.Equal(found.Select(p => p.Build.Name).Concat(state.Planes.Select(p => p.Build.Name)), AircraftRows(shell).Select(r => r.Label));
        Assert.Equal(2, Lines(shell, page: false).Count(l => l.Text == "PRIZE"));
        var lines = CareerPortContent.AircraftLines(career, state, sell: true);
        Assert.Equal(("SELL", "KEEP"), (Row(shell, lines[0].Key).Label, Row(shell, lines[0].KeepKey!).Label));

        // SELL takes the first's whole price; KEEP puts the second on the deck.
        int cash = state.Ledger.Cash, price = state.Spoils.FoundPlaneSalePrice(0);
        Press(shell, lines[0].Key);
        Assert.Equal(cash + price, state.Ledger.Cash);
        Assert.Equal(new[] { found[1] }, state.Spoils.FoundPlanes);
        int planes = state.Planes.Count;
        Press(shell, CareerPortContent.AircraftLines(career, state, sell: true)[0].KeepKey!);
        Assert.Empty(state.Spoils.FoundPlanes);
        Assert.Equal(planes + 1, state.Planes.Count);
        Assert.Contains(found[1], state.Planes);
        Assert.DoesNotContain(Lines(shell, page: false), l => l.Text == "PRIZE");
    }

    [Fact]
    public void TheAircraftSpread_KeepOnAFullDeck_AsksWhichPlaneToSell_CancelAndBackChangeNothing()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        var contract = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id)!;
        Assert.NotNull(career.CompleteSortie(contract, CareerPoseAid.PrizeHaul(state)));
        var found = state.Spoils.FoundPlanes.Single();
        Assert.True(state.HangarFull);
        Press(shell, OriginalLogbookScreen.TabKey(5));
        Press(shell, CareerAircraftSpread.SellKey);

        // KEEP lays the question over the right page: a SELL with its price for each gang plane, then CANCEL.
        string keep = CareerPortContent.AircraftLines(career, state, sell: true)[0].KeepKey!;
        Press(shell, keep);
        Assert.Contains("THE DECK IS FULL", Lines(shell));
        Assert.Contains("Sell a plane to keep " + found.Build.Name + ".", Lines(shell));
        var asks = state.Planes.Select((p, i) => Row(shell, CareerPortPage.TradeRowPrefix + i.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToList();
        Assert.Equal(state.Planes.Select((p, i) => "SELL " + p.Build.Name + ", " + CareerWords.Money(state.Market.PlaneSalePrice(i))), asks.Select(r => r.Label));
        Assert.All(asks, r => Assert.True(OnPage(r, right: true), r.Key));
        string cancel = CareerPortPage.TradeRowPrefix + state.Planes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("CANCEL", Row(shell, cancel).Label);

        // CANCEL, then Back, puts it away with the prize still waiting and the deck as it was.
        Press(shell, cancel);
        Assert.DoesNotContain("THE DECK IS FULL", Lines(shell));
        Assert.Same(found, state.Spoils.FoundPlanes.Single());
        Press(shell, keep);
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerAircraft, shell.Screen);
        Assert.DoesNotContain("THE DECK IS FULL", Lines(shell));

        // A SELL on the question sells that plane whole and keeps the prize in its place.
        Press(shell, keep);
        var sold = state.Planes[0];
        int cash = state.Ledger.Cash, price = state.Market.PlaneSalePrice(0);
        Press(shell, CareerPortPage.TradeRowPrefix + "0");
        Assert.Equal(cash + price, state.Ledger.Cash);
        Assert.Contains(found, state.Planes);
        Assert.DoesNotContain(sold, state.Planes);
        Assert.Empty(state.Spoils.FoundPlanes);
        Assert.DoesNotContain("THE DECK IS FULL", Lines(shell));
    }

    [Fact]
    public void TheZeppelinSpread_ListsEveryModuleAndTheCellRows_AndAPickHighlightsItsFrameOnTheCutaway()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(6));

        // Every module's row in the content's words down the left page, the zeppelin's lines under them; no cell rows while sound.
        var modules = shell.Rows.Where(r => r.Key.StartsWith(CareerZeppelinSpread.ModuleRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(Enum.GetValues<ZeppelinModule>().Length, modules.Count);
        Assert.Equal(CareerZeppelinContent.Rows(career, state).Select(r => r.Text), modules.Select(r => r.Label));
        Assert.All(modules, r => Assert.True(OnPage(r, right: false), r.Key));
        Assert.All(CareerZeppelinContent.Lines(state), l => Assert.Contains(l, Lines(shell)));
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerZeppelinSpread.CellsRowPrefix, StringComparison.Ordinal));

        // The hangar deck is picked first: its frame lies on the cutaway, its name heads the right page, UPGRADE at its foot.
        Assert.Equal(0, HighlightFrame(shell));
        Assert.Contains("Hangar deck", Lines(shell));
        Assert.True(OnPage(Row(shell, CareerPortPage.ModuleRowPrefix + "0"), right: true));
        Assert.Equal("UPGRADE", Row(shell, CareerPortPage.ModuleRowPrefix + "0").Label);

        Press(shell, CareerZeppelinSpread.ModuleRowPrefix + ((int)ZeppelinModule.RadioRoom).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal((int)ZeppelinModule.RadioRoom, HighlightFrame(shell));
        Assert.Contains("Radio room", Lines(shell));
        Assert.Contains("Listening in pays: a better hand", Lines(shell));
        Assert.DoesNotContain(shell.Rows, r => r.Key == CareerPortPage.ModuleRowPrefix + "0");

        // Wrecked cells add the yard's and the shop's rows; either picks the cells, whose foot holds both repairs.
        state.Zeppelin.WreckGasCells();
        Assert.Equal(new[] { "Repair at yard", "Repair in shop" },
            shell.Rows.Where(r => r.Key.StartsWith(CareerZeppelinSpread.CellsRowPrefix, StringComparison.Ordinal)).Select(r => r.Label.Split('\t')[1]));
        Press(shell, CareerZeppelinSpread.CellsRowPrefix + "1");
        Assert.Equal((int)ZeppelinModule.GasCells, HighlightFrame(shell));
        Assert.Equal(new[] { "UPGRADE", "REPAIR AT YARD", "REPAIR IN SHOP" },
            new[] { CareerPortPage.ModuleRowPrefix + ((int)ZeppelinModule.GasCells).ToString(System.Globalization.CultureInfo.InvariantCulture), CareerPortPage.CellsYardKey, CareerPortPage.CellsQueueKey }
                .Select(k => Row(shell, k).Label));
        Assert.Contains("Gas cells wrecked, travel at half speed", Lines(shell));
    }

    [Fact]
    public void TheZeppelinSpreadsNameBox_RenamesTheShip_AndAnEmptiedOneIsThePandoraAgain()
    {
        var shell = Bridge(out var career);
        Press(shell, OriginalLogbookScreen.TabKey(6));
        Assert.False(shell.CapturingText);
        Assert.Equal("Pandora", Row(shell, CareerZeppelinSpread.NameKey).Label);
        Assert.True(OnPage(Row(shell, CareerZeppelinSpread.NameKey), right: false));

        // The keyboard's and the pad's step up from the first module both reach the box, which takes typing once it is pressed.
        foreach (bool pad in new[] { false, true })
        {
            Press(shell, CareerZeppelinSpread.ModuleRowPrefix + "0");
            ((IOriginalScreenHost)shell).FocusKey(CareerZeppelinSpread.ModuleRowPrefix + "0");
            shell.Step(new MenuCommands { MoveY = -1, OnPad = pad });
            Assert.Equal(CareerZeppelinSpread.NameKey, shell.FocusedKey);
            Assert.False(shell.CapturingText);
            shell.Step(new MenuCommands { Typed = "s" });
            Assert.Equal("Pandora", career.Current!.Zeppelin.Name);
            shell.Step(new MenuCommands { Accept = true, OnPad = pad });
            Assert.True(shell.CapturingText);

            // Back gives the ship the name it had and stays on the page; a second press keeps the new one.
            shell.Step(new MenuCommands { Typed = "s" });
            Assert.Equal("Pandoras", career.Current.Zeppelin.Name);
            shell.Step(new MenuCommands { Back = true, OnPad = pad });
            Assert.Equal((false, OriginalScreen.CareerZeppelin, "Pandora"), (shell.CapturingText, shell.Screen, career.Current.Zeppelin.Name));
            shell.Step(new MenuCommands { Accept = true, OnPad = pad });
            shell.Step(new MenuCommands { Typed = "x" });
            shell.Step(new MenuCommands { Accept = true, OnPad = pad });
            Assert.Equal((false, "Pandorax"), (shell.CapturingText, career.Current.Zeppelin.Name));
            Assert.True(career.RenameZeppelin(string.Empty));
        }

        shell.Step(new MenuCommands { Accept = true });

        void Erase(int times)
        {
            for (int i = 0; i < times; i++)
            {
                shell.Step(new MenuCommands { Erase = true });
            }
        }

        // Emptied, the box stays empty under the cursor while the ship is the Pandora again; each keystroke is saved.
        Erase(40);
        Assert.Equal("Pandora", career.Current!.Zeppelin.Name);
        Assert.DoesNotContain("Pandora", Lines(shell));
        shell.Step(new MenuCommands { Typed = "Grüße <1> " });
        Assert.Equal("Grüße 1", career.Current.Zeppelin.Name);
        shell.Step(new MenuCommands { Typed = "x" });
        Assert.Equal("Grüße 1 x", Row(shell, CareerZeppelinSpread.NameKey).Label);
        shell.Step(new MenuCommands { Typed = new string('y', 40) });
        Assert.Equal(ShipNames.MaxLength, career.Current.Zeppelin.Name.Length);
        string name = career.Current.Zeppelin.Name;
        Assert.True(career.Open(career.Current.Name));
        Assert.Equal(name, career.Current!.Zeppelin.Name);

        // Off the box, typing goes nowhere and an emptied box shows the ship's name.
        Erase(40);
        shell.Step(new MenuCommands { MoveY = 1 });
        Assert.False(shell.CapturingText);
        Assert.Contains("Pandora", Lines(shell));
        shell.Step(new MenuCommands { Typed = "z" });
        Assert.Equal("Pandora", career.Current.Zeppelin.Name);

        // Back on the box, the cursor alone does not open it again.
        shell.Step(new MenuCommands { MoveY = -1 });
        Assert.Equal((CareerZeppelinSpread.NameKey, false), (shell.FocusedKey, shell.CapturingText));

        // A finished career renames nothing, so its box greys.
        Assert.True(Row(shell, CareerZeppelinSpread.NameKey).Enabled);
        career.Current.Finished = true;
        Assert.False(Row(shell, CareerZeppelinSpread.NameKey).Enabled);
    }

    [Fact]
    public void TheZeppelinSpread_UpgradesAndRepairsAtAShipyard_WithTheCashChecked()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Assert.True(state.Voyage.MoorAt("hollywood"));
        Press(shell, OriginalLogbookScreen.TabKey(6));

        // Short of the hangar deck's price: UPGRADE greys under the content's refusal, and a press changes nothing.
        var (cost, _) = state.Zeppelin.UpgradeQuote(ZeppelinModule.HangarDeck);
        Assert.True(state.Ledger.TrySpend(state.Day, LedgerCategory.Market, Math.Max(0, state.Ledger.Cash - cost + 1)));
        string upgrade = CareerPortPage.ModuleRowPrefix + "0";
        Assert.False(Row(shell, upgrade).Enabled);
        Assert.Contains("UPGRADE: Not enough cash", Lines(shell));

        // With the cash, UPGRADE pays the quote and sets the yard to work; saved. The next upgrade waits for the yard.
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 20_000);
        int cash = state.Ledger.Cash;
        Press(shell, upgrade);
        Assert.Equal(cash - cost, state.Ledger.Cash);
        Assert.Equal(ZeppelinModule.HangarDeck, state.Zeppelin.Work!.Value.Module);
        Assert.Contains("UPGRADE: The shipyard is already at work", Lines(shell));
        Assert.True(career.Open(state.Name));
        Assert.Equal(ZeppelinModule.HangarDeck, career.Current!.Zeppelin.Work!.Value.Module);

        // A fresh gang at the yard with wrecked cells: REPAIR AT YARD pays the yard's price and the shop's repair stands down.
        shell = Bridge(out career);
        state = career.Current!;
        Assert.True(state.Voyage.MoorAt("hollywood"));
        state.Zeppelin.WreckGasCells();
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 20_000);
        Press(shell, OriginalLogbookScreen.TabKey(6));
        Press(shell, CareerZeppelinSpread.CellsRowPrefix + "0");
        cash = state.Ledger.Cash;
        Press(shell, CareerPortPage.CellsYardKey);
        Assert.Equal(cash - state.Tunes.GasCellsRepairCost, state.Ledger.Cash);
        Assert.True(state.Zeppelin.Work is { Repair: true });
        Assert.False(Row(shell, CareerPortPage.CellsQueueKey).Enabled);
        Assert.Contains("REPAIR IN SHOP: The shipyard is mending them", Lines(shell));
    }

    [Fact]
    public void TheZeppelinSpread_AwayFromAShipyard_ShowsTheContentsRefusals_QueuesTheShopsRepair_AndSettlesAPrize()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Assert.False(state.Voyage.Moored.Shipyard);
        state.Zeppelin.WreckGasCells();
        state.Spoils.RestorePrizes(Array.Empty<System.Collections.Generic.KeyValuePair<GoodsKind, int>>(), Array.Empty<PlaneInstance>(), new[] { new ZeppelinPrize("kyritz", 9000, "Eismöwe") });
        Press(shell, OriginalLogbookScreen.TabKey(6));
        Press(shell, CareerZeppelinSpread.ModuleRowPrefix + ((int)ZeppelinModule.GasCells).ToString(System.Globalization.CultureInfo.InvariantCulture));

        // The tab is reachable at any port: the yard's controls grey under the content's own refusal.
        Assert.False(Row(shell, CareerPortPage.ModuleRowPrefix + ((int)ZeppelinModule.GasCells).ToString(System.Globalization.CultureInfo.InvariantCulture)).Enabled);
        Assert.False(Row(shell, CareerPortPage.CellsYardKey).Enabled);
        Assert.Contains("UPGRADE: No shipyard at this port", Lines(shell));
        Assert.Contains("REPAIR AT YARD: No shipyard at this port", Lines(shell));

        // The mechanic's repair needs no shipyard: it joins the shop queue.
        Assert.True(state.Hands.MechanicAboard);
        Assert.True(Row(shell, CareerPortPage.CellsQueueKey).Enabled);
        Press(shell, CareerPortPage.CellsQueueKey);
        Assert.Contains(state.Workshop.Shop, j => j.Plane == Workshop.GasCellsJob);
        Assert.Contains("REPAIR IN SHOP: " + CareerWords.QueuedCells, Lines(shell));

        // The captured zeppelin's SELL, RANSOM and KEEP in the sale page's words; RANSOM pays its ransom and the rows go.
        var prizes = shell.Rows.Where(r => r.Key.StartsWith(CareerZeppelinSpread.PrizeRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(CareerPrizesContent.ZeppelinLines(career, state).Select(p => p.Text), prizes.Select(r => r.Label));
        Assert.Contains("Eismöwe: SELL", prizes[0].Label, StringComparison.Ordinal);
        Assert.All(prizes, r => Assert.True(OnPage(r, right: false), r.Key));
        int cash = state.Ledger.Cash, ransom = state.Spoils.ZeppelinPrizes[0].Ransom(state.Tunes);
        Press(shell, CareerZeppelinSpread.PrizeRowPrefix + "1");
        Assert.Equal(cash + ransom, state.Ledger.Cash);
        Assert.Empty(state.Spoils.ZeppelinPrizes);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerZeppelinSpread.PrizeRowPrefix, StringComparison.Ordinal));
    }

    [Fact]
    public void TheZeppelinSpread_HullRow_ListsTheClassesOnTheRight_AndAPressBuysOne()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Assert.True(state.Voyage.MoorAt("hollywood"));
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 400_000);
        Press(shell, OriginalLogbookScreen.TabKey(6));
        Assert.Equal("\tHull: Echo, Small\t", Row(shell, CareerZeppelinSpread.HullKey).Label);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerZeppelinSpread.ClassRowPrefix, StringComparison.Ordinal));

        Press(shell, CareerZeppelinSpread.HullKey);
        var classes = shell.Rows.Where(r => r.Key.StartsWith(CareerZeppelinSpread.ClassRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(CareerZeppelinContent.ClassRows(career, state).Select(c => c.Text), classes.Select(r => r.Label));
        Assert.All(classes, r => Assert.True(OnPage(r, right: true), r.Key));
        Assert.Equal(state.Tunes.Travel.ShipyardClasses + 1, classes.Count);
        Assert.Contains("ZEPPELIN CLASSES", Lines(shell));

        int cash = state.Ledger.Cash;
        string bought = state.Zeppelin.ClassesOnOffer[0];
        Press(shell, CareerZeppelinSpread.ClassRowPrefix + "0");
        Assert.Equal(bought, state.Zeppelin.Class);
        Assert.Equal(cash - state.Zeppelin.ClassPrice(bought), state.Ledger.Cash);
        Assert.Equal(CareerZeppelinContent.HullRow(state), Row(shell, CareerZeppelinSpread.HullKey).Label);
    }

    [Fact]
    public void TheZeppelinSpread_HullList_EndsOnTheStrafeWires_AndAPressBuysThemOnce()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Assert.True(state.Voyage.MoorAt("hollywood"));
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 50_000);
        Press(shell, OriginalLogbookScreen.TabKey(6));
        Press(shell, CareerZeppelinSpread.HullKey);
        string key = CareerZeppelinSpread.ClassRowPrefix + state.Zeppelin.ClassesOnOffer.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("\tStrafe wires\t$10,000", Row(shell, key).Label);
        Assert.True(Row(shell, key).Enabled);

        int cash = state.Ledger.Cash;
        Press(shell, key);
        Assert.True(state.Zeppelin.Wires);
        Assert.Equal(cash - state.Tunes.Travel.ZeppelinWiresPrice, state.Ledger.Cash);
        Assert.Equal("\tStrafe wires\tOwned", Row(shell, key).Label);
        Assert.False(Row(shell, key).Enabled);
    }

    [Fact]
    public void TheZeppelinSpread_LiveryRow_ListsTheLiveriesOnTheRight_AndAPressPicksOneFree()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(6));
        Assert.Equal("\tLivery: Fortune Hunters, Diagonals\t", Row(shell, CareerZeppelinSpread.LiveryKey).Label);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerZeppelinSpread.LiveryRowPrefix, StringComparison.Ordinal));

        Press(shell, CareerZeppelinSpread.LiveryKey);
        var liveries = shell.Rows.Where(r => r.Key.StartsWith(CareerZeppelinSpread.LiveryRowPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(Zeppelin.Liveries.Count, liveries.Count);
        Assert.All(liveries, r => Assert.True(OnPage(r, right: true), r.Key));
        Assert.Equal("\tFortune Hunters\tWorn, Diagonals", liveries[0].Label);
        Press(shell, liveries[0].Key);
        Assert.Equal("sanjacinto", state.Zeppelin.Paint);
        Assert.Equal("\tFortune Hunters\tWorn, Solid", Row(shell, liveries[0].Key).Label);
        Assert.Contains("HULL LIVERIES", Lines(shell));

        int cash = state.Ledger.Cash;
        int black = Zeppelin.Liveries.ToList().FindIndex(f => f.Id == "black-hat");
        string key = CareerZeppelinSpread.LiveryRowPrefix + black.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Press(shell, key);
        Assert.Equal("black-hat", state.Zeppelin.Livery);
        Assert.Equal(cash, state.Ledger.Cash);
        Assert.Null(state.Zeppelin.Paint);
        Assert.Equal("\tLivery: Black Hat, Diagonals\t", Row(shell, CareerZeppelinSpread.LiveryKey).Label);
        Assert.Equal("\tBlack Hat\tWorn, Diagonals", Row(shell, key).Label);
    }

    [Fact]
    public void ThePadRule_OnZeppelin_AFocusesUpgrade_BReturnsToTheRow_AndBOnTheRowClosesOntoTheChart()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Assert.True(state.Voyage.MoorAt("hollywood"));
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        Press(shell, OriginalLogbookScreen.TabKey(6));
        string row = CareerZeppelinSpread.ModuleRowPrefix + "0", upgrade = CareerPortPage.ModuleRowPrefix + "0";
        Assert.True(Row(shell, upgrade).Enabled);

        PadPick(shell, row);
        Assert.Equal(upgrade, shell.FocusedKey);
        AssertBackChain(shell, row, OriginalScreen.CareerZeppelin);
    }

    [Fact]
    public void ThePadRule_OnZeppelin_AGreyedUpgradeGoesOnToTheFirstLiveRepair_AndNoneLiveStaysOnTheRow()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Assert.False(state.Voyage.Moored.Shipyard);
        state.Zeppelin.WreckGasCells();
        Press(shell, OriginalLogbookScreen.TabKey(6));

        // Away from a yard the hangar deck's UPGRADE is its only action and greys, so A stays on the row.
        string deck = CareerZeppelinSpread.ModuleRowPrefix + "0";
        PadPick(shell, deck);
        Assert.False(Row(shell, CareerPortPage.ModuleRowPrefix + "0").Enabled);
        Assert.Equal(deck, shell.FocusedKey);

        // The shop's repair row: UPGRADE and the yard's repair grey, the shop's stays live; B comes back to the row pressed.
        string shop = CareerZeppelinSpread.CellsRowPrefix + "1";
        PadPick(shell, shop);
        Assert.False(Row(shell, CareerPortPage.CellsYardKey).Enabled);
        Assert.Equal(CareerPortPage.CellsQueueKey, shell.FocusedKey);
        AssertBackChain(shell, shop, OriginalScreen.CareerZeppelin);
    }

    [Fact]
    public void ThePadRule_OnAircraft_AFocusesBuy_OrSellOnTheSellPage_AndBReturnsToTheRow()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 100_000, "test");
        Press(shell, OriginalLogbookScreen.TabKey(5));
        string item = CareerAircraftSpread.ItemRowPrefix + "1";
        PadPick(shell, item);
        string buy = CareerPortContent.AircraftLines(career, state, sell: false)[1].Key;
        Assert.Equal("BUY", Row(shell, buy).Label);
        Assert.Equal(buy, shell.FocusedKey);
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(item, shell.FocusedKey);

        Press(shell, CareerAircraftSpread.SellKey);
        PadPick(shell, item);
        string sell = CareerPortContent.AircraftLines(career, state, sell: true)[1].Key;
        Assert.Equal("SELL", Row(shell, sell).Label);
        Assert.Equal(sell, shell.FocusedKey);
        AssertBackChain(shell, item, OriginalScreen.CareerAircraft);
    }

    [Fact]
    public void ThePadRule_OnContracts_AFocusesTheFeesPlus_AndBReturnsToTheOffer()
    {
        var shell = Bridge(out var career);
        Press(shell, OriginalLogbookScreen.TabKey(1));
        string offer = CareerContractsPage.OfferRowPrefix + "1";
        PadPick(shell, offer);
        Assert.Equal(CareerContractsPage.MoreRowPrefix + "0", shell.FocusedKey);
        AssertBackChain(shell, offer, OriginalScreen.CareerContracts);
    }

    [Fact]
    public void ThePadRule_OnContracts_SpendsThePoints_ThenAccepts_ThenFlies_NeverLeavingThePage()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(1));
        int at = state.Voyage.Board.Offers.ToList().FindIndex(o => o.Job != JobType.Duel && state.Jobs.NegotiationPointsFor(o) >= 2);
        Assert.True(at >= 0);
        int points = state.Jobs.NegotiationPointsFor(state.Voyage.Board.Offers[at]);
        PadPick(shell, CareerContractsPage.OfferRowPrefix + at.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // Each A spends a point on the fee and stays on its plus; the last greys it, so the focus goes on to ACCEPT.
        for (int n = 1; n < points; n++)
        {
            shell.Step(new MenuCommands { Accept = true });
            Assert.Equal(CareerContractsPage.MoreRowPrefix + "0", shell.FocusedKey);
        }

        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(CareerContractsPage.AcceptKey, shell.FocusedKey);

        // ACCEPT takes the job and greys, so A goes on to FLY.
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(points, state.Jobs.ActiveContract!.Terms.Fee);
        Assert.Equal(CareerContractsPage.FlyKey, shell.FocusedKey);
    }

    [Fact]
    public void ThePadRule_OnHangar_AFocusesQueueRepair_OrRefitWhileNoRepairQueues_AndBReturnsToThePlane()
    {
        var shell = Bridge(out var career, hangar: true);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(2));
        string plane = CareerHangarSpread.PlaneRowPrefix + "1", queue = CareerHangarPage.QueueRowPrefix + "1";
        PadPick(shell, plane);
        Assert.True(Row(shell, queue).Enabled, "the starter carries wear");
        Assert.Equal(queue, shell.FocusedKey);

        // Queued, the repair greys, so the next A goes on to REFIT.
        shell.Step(new MenuCommands { Accept = true });
        Assert.True(state.Workshop.QueuedForRepair(1));
        PadPick(shell, plane);
        Assert.Equal(CareerHangarPage.RefitRowPrefix + "1", shell.FocusedKey);
        AssertBackChain(shell, plane, OriginalScreen.CareerHangar);
    }

    [Fact]
    public void ThePadRule_OnCrew_AFocusesTheFilesFirstLiveAction_BReturnsToTheMember_ThenClosesTheFile()
    {
        var shell = Bridge(out var career);
        var state = career.Current!;
        Press(shell, OriginalLogbookScreen.TabKey(3));
        string member = CareerCrewSpread.MemberRowPrefix + "1";
        Assert.NotEqual(CrewRole.Captain, state.Hands.Crew[1].Role);
        PadPick(shell, member);
        string fire = CareerCrewPage.FireRowPrefix + "1";
        string expected = shell.Rows.FirstOrDefault(r => r.Key.StartsWith(CareerCrewPage.RaiseRowPrefix, StringComparison.Ordinal) && r.Enabled)?.Key ?? fire;
        Assert.Equal(expected, shell.FocusedKey);

        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(member, shell.FocusedKey);
        Assert.Contains(shell.Rows, r => r.Key == fire);
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerCrew, shell.Screen);
        Assert.DoesNotContain(shell.Rows, r => r.Key == fire);
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
    }

    // The notes of a filed hand as the page writes them.
    private static string Biography(CrewMember hand)
    {
        string text = string.Join(" ", CrewFiles.Shipped.Notes(hand.File!, hand.Role));
        Assert.NotEmpty(text);
        return text;
    }

    // A click on `key`, which picks the row and leaves the focus on it, then the pad's A.
    private static void PadPick(OriginalShell shell, string key)
    {
        Press(shell, key);
        Assert.Equal(key, shell.FocusedKey);
        shell.Step(new MenuCommands { Accept = true });
    }

    // B from the right page's action comes back to `row` on the same spread, then B there closes the spread onto the Chart.
    private static void AssertBackChain(OriginalShell shell, string row, OriginalScreen spread)
    {
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal((spread, row), (shell.Screen, shell.FocusedKey));
        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.Null(shell.Dialog);
    }

    // The Aircraft spread's table rows.
    private static System.Collections.Generic.List<OriginalRow> AircraftRows(OriginalShell shell) =>
        shell.Rows.Where(r => r.Key.StartsWith(CareerAircraftSpread.ItemRowPrefix, StringComparison.Ordinal)).ToList();

    // A fresh gang's Crew spread after a won prize haul with the brig at its top, so the brig is full.
    private static OriginalShell Brig(out CareerFeature career)
    {
        var shell = Bridge(out career);
        var state = career.Current!;
        state.Zeppelin.SetLevel(ZeppelinModule.Brig, Zeppelin.MaxLevel);
        var contract = state.Jobs.Accept(state.Voyage.Board.Offers[0].Id)!;
        Assert.NotNull(career.CompleteSortie(contract, CareerPoseAid.PrizeHaul(state)));
        Press(shell, OriginalLogbookScreen.TabKey(3));
        return shell;
    }

    // The brig's rows on the Crew spread.
    private static System.Collections.Generic.List<OriginalRow> CaptiveRows(OriginalShell shell) =>
        shell.Rows.Where(r => r.Key.StartsWith(CareerCrewSpread.CaptiveRowPrefix, StringComparison.Ordinal)).ToList();

    // Captive `index`'s RANSOM, RECRUIT or RELEASE (`k` 0 to 2), keyed as the sale page's row.
    private static string CaptiveControl(CareerState state, int index, int k) =>
        CareerPortPage.TradeRowPrefix + (CareerPrizesContent.CaptiveTop(state) + (3 * index) + k).ToString(System.Globalization.CultureInfo.InvariantCulture);

    // The shelf's first rounds mounted on the first plane, so the shelf offers their calibre (the test gang flies gunless).
    private static AmmoLine Mount(CareerState state)
    {
        var line = state.Voyage.Shelf.SpecialistStock.First().Key;
        state.Planes[0].Build.Guns[0] = new GunChoice(line.Calibre, false);
        return line;
    }

    // The Market spread's table rows.
    private static System.Collections.Generic.List<OriginalRow> MarketRows(OriginalShell shell) =>
        shell.Rows.Where(r => r.Key.StartsWith(CareerMarketSpread.ItemRowPrefix, StringComparison.Ordinal)).ToList();

    // Picks the Market table's line that `match` finds under EVERYTHING, scrolled into view, and answers its index.
    private static int PickMarket(OriginalShell shell, CareerFeature career, Func<MarketItem, bool> match)
    {
        Press(shell, CareerMarketSpread.FilterPrefix + "0");
        int at = CareerMarketContent.Items(career, career.Current!, MarketFilter.Everything).FindIndex(i => match(i));
        Assert.True(at >= 0, "no such line");
        shell.Lists.Single(l => l.Key == CareerLogbookChrome.ListKey).ScrollTo(at);
        Press(shell, CareerMarketSpread.ItemRowPrefix + at.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return at;
    }

    // A pointer press and release at an authored point, the press a double-click's second or with Shift held.
    private static void ClickWith(OriginalShell shell, float x, float y, bool doubled = false, bool shift = false)
    {
        shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, true, true, DoubleClicked: doubled, Shift: shift) });
        shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, false, false) });
    }

    // The cutaway's highlight frame drawn on the Zeppelin spread.
    private static int HighlightFrame(OriginalShell shell)
    {
        var frame = Assert.Single(shell.Compose().Overlays.SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("zeppelin_highlight.png.bin", StringComparison.Ordinal));
        return (int)Math.Round(frame.Crop!.Value.X / frame.Crop.Value.Width);
    }

    // A pilot's raise row key on the crew page and its spread.
    private static string CrewRaise(int member, PilotSkill skill) =>
        CareerCrewPage.RaiseRowPrefix + ((member * CareerCrewContent.Skills.Length) + (int)skill).ToString(System.Globalization.CultureInfo.InvariantCulture);

    // The opaque thumb of a scrolled list's bar in the margin right of a page's writing, or null without a bar. It is in the
    // faded ink, which tells it from a city on the chart under the log.
    private static BoardFill? Thumb(OriginalShell shell, bool right)
    {
        float edge = CareerLogbookChrome.TextX(right) + CareerLogbookChrome.TextWidth;
        var faded = CareerLogbookChrome.Faded;
        return shell.Compose().Overlays.SelectMany(o => o.Fills)
            .SingleOrDefault(f => f.X > edge && f.X < edge + 24f && f.Width < 8f && f.Opacity == 1f && (f.R, f.G, f.B) == (faded.R, faded.G, faded.B));
    }

    // A point of a turned panel where the turn about its pivot lays it on the board.
    private static (float X, float Y) Turned(CSVM.UI.Boards.BoardPanel panel, (float X, float Y) point)
    {
        double angle = panel.Revs * 2.0 * Math.PI;
        float dx = point.X - panel.Pivot.X, dy = point.Y - panel.Pivot.Y;
        return (panel.Pivot.X + (float)((dx * Math.Cos(angle)) - (dy * Math.Sin(angle))), panel.Pivot.Y + (float)((dx * Math.Sin(angle)) + (dy * Math.Cos(angle))));
    }

    // The string tag's body: its top left inside the top crop's margin, and its height to the foot crop's.
    private static (float X, float Y, float Height) TagBody(OriginalShell shell)
    {
        var slices = shell.Compose().Overlays.SelectMany(o => o.Pictures).Where(p => p.Art.Name.EndsWith("string_tag.png.bin", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, slices.Count);
        float top = slices.Min(p => p.Y) + 20f;
        return (slices[0].X + 20f, top, slices.Max(p => p.Y) + 20f - top);
    }

    // A square panel's tag: a needle's tip within a pixel of the anchor, another's in the tag's corner nearest it. A pin
    // head stands on each needle's other end, and a smoothed thread runs head to head.
    private static void AssertTagPinned(OriginalShell shell, (float X, float Y) anchor)
    {
        var body = TagBody(shell);
        var corner = CareerLogbookChrome.TagCorner(body.X, body.Y, body.Height, anchor);
        var board = shell.Compose();
        var heads = board.Overlays.SelectMany(o => o.Pictures).Where(p => p.Art.Name.EndsWith("pin_objective.png.bin", StringComparison.Ordinal))
            .Select(p => (X: p.X + (p.Width / 2f), Y: p.Y + (p.Height / 2f))).ToList();
        var strokes = board.Overlays.SelectMany(o => o.Strokes).Where(s => s.Smooth).ToList();
        var needles = strokes.Where(s => s.Width < 2f).ToList();
        Assert.Equal(2, needles.Count);
        Assert.Equal(2, heads.Count);
        Assert.True(Math.Abs(needles[0].X1 - anchor.X) <= 1f && Math.Abs(needles[0].Y1 - anchor.Y) <= 1f, $"the needle's tip stands at {needles[0].X1}, {needles[0].Y1}");
        Assert.True(Math.Abs(needles[1].X1 - corner.X) < 0.01f && Math.Abs(needles[1].Y1 - corner.Y) < 0.01f);
        Assert.All(needles, n => Assert.Contains(heads, h => Math.Abs(h.X - n.X2) < 0.01f && Math.Abs(h.Y - n.Y2) < 0.01f));
        Assert.True(needles[0].Y2 < needles[0].Y1, "the head stands above its needle's tip");
        var thread = strokes.Where(s => s.Width >= 2f).ToList();
        Assert.True(Math.Abs(thread[0].X1 - needles[0].X2) < 0.01f && Math.Abs(thread[0].Y1 - needles[0].Y2) < 0.01f);
        Assert.True(Math.Abs(thread[^1].X2 - needles[1].X2) < 0.01f && Math.Abs(thread[^1].Y2 - needles[1].Y2) < 0.01f);
    }

    // The tag's own lines, each whole. The title is the first content line, shrunk to its box rather than scrolled or
    // cut; the block is the rest.
    private static void AssertTagLinesWhole(OriginalShell shell, System.Collections.Generic.IReadOnlyList<string> lines)
    {
        var body = TagBody(shell);
        var tag = shell.Compose().Overlays.Single(o => o.Pictures.Any(p => p.Art.Name.EndsWith("string_tag.png.bin", StringComparison.Ordinal)));
        var title = tag.Lines.Single(l => Math.Abs(l.Y - (body.Y + 6f)) < 0.01f);
        Assert.Equal(lines[0], title.Text);
        Assert.False(title.Marquee);
        Assert.True(title.Height > 0f && title.Width >= CareerLogbookChrome.TagWidth - 20f);
        Assert.Contains(tag.Lines, l => l.Text == string.Join("\n", lines.Skip(1)) && !l.Marquee && l.Height > 0f);
        Assert.Equal(CareerLogbookChrome.TagHeightFor(lines), body.Height, 2);
    }
    // The Standing spread's faction rows on one page.
    private static System.Collections.Generic.List<OriginalRow> StandingRows(OriginalShell shell, bool right) =>
        shell.Rows.Where(r => r.Key.StartsWith(CareerStandingSpread.StandingRowPrefix, StringComparison.Ordinal) && OnPage(r, right)).ToList();

    // The lines written on one page of the open log, its overlays' included: from the log's paper on, so not the chart's under it.
    private static System.Collections.Generic.IEnumerable<BoardLine> Lines(OriginalShell shell, bool page)
    {
        float x = page ? CareerLogbookChrome.RightPageX : CareerLogbookChrome.LeftPageX;
        return shell.Compose().Overlays.SkipWhile(o => !o.Pictures.Any(p => p.Art.Name.EndsWith("page_left.png.bin", StringComparison.Ordinal))).SelectMany(o => o.Lines).Where(l => l.X >= x && l.X < x + CareerLogbookChrome.PageWidth && l.Y > CareerLogbookChrome.PageY);
    }

    // The count the hold's page writes at the end of a stock's line.
    private static int HeldCount(OriginalShell shell, string name)
    {
        var lines = Lines(shell, page: true).ToList();
        lines = lines.Any(l => l.Text == name) ? lines : Lines(shell, page: false).ToList();
        var line = lines.Single(l => l.Text == name);
        return int.Parse(lines.Single(l => l.Y == line.Y && l.Text != name).Text, System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.InvariantCulture);
    }

    // A taken contract flown from the Contracts spread onto its briefing, `setup` run on the career before FLY.
    private static OriginalShell Briefed(out CareerFeature career, Action<CareerState>? setup = null)
    {
        var shell = Bridge(out career);
        Press(shell, OriginalLogbookScreen.TabKey(1));
        Press(shell, CareerContractsPage.OfferRowPrefix
            + career.Current!.Voyage.Board.Offers.ToList().FindIndex(o => o.Job != JobType.Duel).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Press(shell, CareerContractsPage.AcceptKey);
        setup?.Invoke(career.Current!);
        Press(shell, CareerContractsPage.FlyKey);
        Assert.Equal(OriginalScreen.CareerBriefing, shell.Screen);
        ((IOriginalScreenHost)shell).FocusKey(CareerSortiePage.StepKey(1));
        return shell;
    }

    // A briefed sortie's flight check with every seat the aid fills, `setup` run on the career before FLY.
    private static OriginalShell Checked(out CareerFeature career, Action<CareerState>? setup = null)
    {
        var shell = Briefed(out career, s =>
        {
            CareerPoseAid.FillSeats(s);
            setup?.Invoke(s);
        });
        Press(shell, CareerSortieBriefing.FlightCheckKey);
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);
        return shell;
    }

    // The flight check over a draft whose racks hold 4 rockets and whose guns load 200 or 100 rounds. Every plane has a
    // twin .30 and a single .50, and two pylons a wing; `setup` runs on the career before FLY.
    private static OriginalShell Armed(out CareerFeature career, Action<CareerState>? setup = null)
    {
        var shell = Checked(out career, s =>
        {
            foreach (var plane in s.Planes)
            {
                (plane.Build.Guns[0], plane.Build.Guns[1]) = (new GunChoice(0, true), new GunChoice(2, false));
                (plane.Build.LeftHardpoints, plane.Build.RightHardpoints) = (2, 2);
            }

            setup?.Invoke(s);
        });
        shell.Logbook!.OpenSortie(new CSVM.UI.Campaign.CareerSortieDraft(career, null, null, id => id == ChitRocket ? 4 : 200));
        Press(shell, CareerSortieBriefing.FlightCheckKey);
        Assert.Equal(OriginalScreen.CareerFlightCheck, shell.Screen);
        return shell;
    }

    // The chit's mount row and hold line keys, the ammo board's field and list entry keys, and the hold's lines that show.
    private static string Field(int row) => OriginalWidgets.FieldKeyPrefix + row.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Entry(int entry) => OriginalWidgets.EntryKeyPrefix + entry.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static System.Collections.Generic.List<OriginalRow> Entries(OriginalShell shell) =>
        shell.Rows.Where(r => r.Key.StartsWith(OriginalWidgets.EntryKeyPrefix, StringComparison.Ordinal)).ToList();

    // The sortie sheet's title card, the overlay its art lies in.
    private static BoardPanel TitleCard(OriginalShell shell) =>
        Assert.Single(shell.Compose().Overlays, o => o.Pictures.Any(p => p.Art.Name.EndsWith("sortie_title.png.bin", StringComparison.Ordinal)));

    // A briefed strike on a C2-sized chart, two dumps and a fighter pinned, flown to a won primary and a missed secondary.
    // The record action fills the result before the career applies it. The debrief then opens as the return opens it.
    private static (OriginalShell Shell, EscapeMap Map) Debriefed(out CareerFeature career, Action<SortieResult> record)
    {
        var shell = Briefed(out career);
        var contract = career.Current!.Jobs.ActiveContract!;
        var (map, mission) = ChartedStrike();
        shell.Logbook!.OpenSortie(new CSVM.UI.Campaign.CareerSortieDraft(career, mission, map, _ => 0));
        var result = new SortieResult { PrimaryMet = true, Planes = { new PlaneReport { Plane = 0, Pilot = career.Current.Hands.Captain.Id, Kills = 2 } } };
        record(result);
        var outcome = career.CompleteSortie(contract, result)!;
        Assert.True(shell.Logbook!.ShowDebrief(new CareerDebriefReturn(contract, new SortieEnding(true, new[] { mission.Objectives[0] }, false, false, 200f, result), outcome)));
        return (shell, map);
    }

    // A strike on a C2-sized chart, two dumps and a fighter pinned, its primary the dumps and its secondary the fighter.
    private static (EscapeMap Map, MissionSpec Mission) ChartedStrike() =>
        (new EscapeMap("c2map", new BriefingPoint(16, 19), new EscapeRect(211, 51, 784, 551), new EscapeRect(-4000, 4000, 4000, -4000)),
            Sortie(JobType.Strike) with
            {
                PlayerStart = new Godot.Vector3(300f, 900f, 1400f),
                Targets = new[] { new TargetPlacement("supply_dump", -600f, 300f, 1), new TargetPlacement("supply_dump", -500f, 500f, 1) },
                Enemies = new[] { new EnemyFlight(0, SkillTier.Regular, new Godot.Vector3(1200f, 900f, -1500f), 0f, null, EnemyWave.Initial, 1) },
                Objectives = new[] { new MissionObjective(ObjectiveKind.DestroyTargets, true), new MissionObjective(ObjectiveKind.DestroyWave, false) },
            });

    // The debrief chart's marks as drawn: the kill crosses, the ambush ring and word, the title card and each stamp's pivot.
    private static System.Collections.Generic.List<string> ChartMarks(OriginalShell shell)
    {
        var overlays = shell.Compose().Overlays.ToList();
        var sheet = Assert.Single(overlays, o => o.Pictures.Any(p => p.Art.Name.EndsWith("sortie_sheet.png.bin", StringComparison.Ordinal)));
        string At(float x, float y) => FormattableString.Invariant($"{x:0.##},{y:0.##}");
        return sheet.Strokes.Where(s => Math.Abs(Math.Abs(s.X2 - s.X1) - 10f) < 0.01f && Math.Abs(Math.Abs(s.Y2 - s.Y1) - 10f) < 0.01f).Select(s => "cross " + At(s.X1, s.Y1) + " " + At(s.X2, s.Y2))
            .Concat(sheet.Strokes.Where(s => s.R == CareerLogbookChrome.Alarm.R && s.G == CareerLogbookChrome.Alarm.G).Select(s => "ring " + At(s.X1, s.Y1)))
            .Concat(overlays.SelectMany(o => o.Lines).Where(l => l.Text == "AMBUSH").Select(l => "AMBUSH " + At(l.X, l.Y)))
            .Concat(TitleCard(shell).Lines.Select(l => "title " + l.Text))
            .Concat(overlays.SelectMany(o => o.Lines.Where(l => l.Text is "MET" or "MISSED").Select(l => l.Text + " " + At(o.Pivot.X, o.Pivot.Y))))
            .ToList();
    }

    // An enemy down at sea, by no one of the gang, so it leaves no salvage, fallen at `at` or nowhere recorded.
    private static EnemyDown Down((float X, float Z)? at) =>
        new(0, new GunChoice[4], 1, new System.Collections.Generic.Dictionary<string, int>(), OverLand: false, Bailed: false, ByGang: false, At: at);

    // A flight check pick list's entry.
    private static string Pick(int entry) => CareerSortieFlightCheck.PickKeyPrefix + entry.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // A sortie of `job` with nothing in it, which a test fills.
    private static MissionSpec Sortie(JobType job) => new()
    {
        Job = job,
        Threat = 1,
        Seed = 1,
        Centre = Godot.Vector3.Zero,
        PlayerStart = Godot.Vector3.Zero,
        PlayerHeadingDeg = 0f,
        WingmanSeats = 0,
        Enemies = Array.Empty<EnemyFlight>(),
        Targets = Array.Empty<TargetPlacement>(),
        Objectives = Array.Empty<MissionObjective>(),
        ReserveTrigger = ReserveTrigger.TimeElapsed,
        ReserveDelaySeconds = 120,
        Budget = 0,
        Spent = 0,
    };

    // The sortie step whose plate shows its lit frame.
    private static int LitStep(OriginalShell shell)
    {
        var lit = Assert.Single(shell.Compose().Pictures, p => p.Art.Name.EndsWith("tab_plate.png.bin", StringComparison.Ordinal) && p.Crop is { X: > 0f });
        return shell.Rows.ToList().FindIndex(r => r.X == lit.X && r.Key.StartsWith(CareerSortiePage.StepKeyPrefix, StringComparison.Ordinal));
    }

    // Whether a row lies in a page's writing, the left page's or the right's.
    private static bool OnPage(OriginalRow row, bool right)
    {
        float x = right ? CareerLogbookChrome.RightPageX : CareerLogbookChrome.LeftPageX;
        return row.X >= x && row.X + row.Width <= x + CareerLogbookChrome.PageWidth
            && row.Y >= CareerLogbookChrome.PageY && row.Y + row.Height <= CareerLogbookChrome.PageY + CareerLogbookChrome.PageHeight;
    }

    // The tab whose plate shows its lit frame, the slot's second, right of the first.
    private static int Highlighted(OriginalShell shell)
    {
        var lit = shell.Compose().Pictures.Where(p => p.Art.Name.EndsWith("tab_plate.png.bin", StringComparison.Ordinal) && p.Crop is { X: > 0f }).ToList();
        Assert.Single(lit);
        return shell.Rows.ToList().FindIndex(r => r.X == lit[0].X && r.Key.StartsWith(OriginalLogbookScreen.TabKeyPrefix, StringComparison.Ordinal));
    }

    // A first seat on `side` over `map`, naming that side's binding alone, as the presentation hands it to the shell.
    private static Func<string, InputAction, ControlLine> Seat(ActionMap map, DeviceSide side) =>
        (template, action) => ControlLine.For(template, map, action, side, readsKeyboard: true, otherSide: false);

    // The map with the tab and filter commands bound to nothing.
    private static ActionMap Unbound(ActionMap map)
    {
        var bare = map.Clone();
        foreach (var action in new[] { InputAction.MenuPreviousTab, InputAction.MenuNextTab, InputAction.MenuPreviousFilter, InputAction.MenuNextFilter })
        {
            bare.Clear(action);
        }

        return bare;
    }

    private static bool Names(BoardLine line, ControlKind kind, int index) => line.Glyph is { } glyph && glyph.Kind == kind && glyph.Index == index;

    // The rail's control hints: a glyph on the rail, or the shipped keys' words.
    private static System.Collections.Generic.List<BoardLine> RailHints(OriginalShell shell) =>
        shell.Compose().Lines.Where(l => l.Y < CareerLogbookChrome.RailHeight && (l.Glyph != null || l.Text is "Pageup" or "Pagedown")).ToList();

    // The control hints level with the Market's filter tabs, the period bound by the test included.
    private static System.Collections.Generic.List<BoardLine> FilterHints(OriginalShell shell, OriginalRow tab)
    {
        var board = shell.Compose();
        return board.Lines.Concat(board.Overlays.SelectMany(o => o.Lines))
            .Where(l => l.Y > tab.Y - 10f && l.Y < tab.Y + tab.Height && (l.Glyph != null || l.Text == ".")).ToList();
    }

    private static OriginalShell Bridge(
        out CareerFeature career, Func<CareerNations>? nations = null, bool hangar = false, CSVM.Mech3.Files.UiStrings? strings = null, Func<StockLoadouts?>? stock = null)
    {
        var shell = Shell(out career, out _, nations, hangar, strings, stock);
        Press(shell, OriginalShell.CareerKey);
        StartGang(shell, "Rusty Gulls");
        PaidBoard.Convert(career.Current!);
        return shell;
    }

    // On the logbook's roster: the blank book opened, the name typed into its box and Enter, then a random captain and START.
    private static void StartGang(OriginalShell shell, string gang)
    {
        Press(shell, CareerRosterShelf.BlankKey);
        Press(shell, CareerRosterPage.NameKey);
        shell.Step(new MenuCommands { Typed = gang });
        shell.Step(new MenuCommands { Accept = true });
        Press(shell, CareerCaptainPage.RandomKey);
        Press(shell, CareerCaptainPage.StartKey);
    }

    // The captain page of a new gang named Rusty Gulls.
    private static OriginalShell Captain(out CareerFeature career, out CareerStore store)
    {
        var shell = Shell(out career, out store);
        Press(shell, OriginalShell.CareerKey);
        Press(shell, CareerRosterShelf.BlankKey);
        Press(shell, CareerRosterPage.NameKey);
        shell.Step(new MenuCommands { Typed = "Rusty Gulls" });
        shell.Step(new MenuCommands { Accept = true });
        Assert.Equal(OriginalScreen.CareerCaptain, shell.Screen);
        return shell;
    }

    // The points left to place on the captain page, on whichever stats take them.
    private static void PlaceRest(OriginalShell shell)
    {
        while (shell.Rows.All(r => !r.Key.StartsWith(CareerCaptainPage.StatUpPrefix, StringComparison.Ordinal)))
        {
            Press(shell, CareerCaptainPage.QuestionOnKey);
        }

        while (shell.Rows.FirstOrDefault(r => r.Enabled && r.Key.StartsWith(CareerCaptainPage.StatUpPrefix, StringComparison.Ordinal)) is { } up)
        {
            Press(shell, up.Key);
        }
    }

    // The captain page's article and the shipped photo beside it.
    private static BoardNote Article(OriginalShell shell) => shell.Compose().Overlays.SelectMany(o => o.Notes).Single();

    private static string Photo(OriginalShell shell) =>
        shell.Compose().Overlays.SelectMany(o => o.Pictures).Single(p => p.Art.Name.Contains("crew_photos", StringComparison.Ordinal)).Art.Name;

    // A pointer press and release at an authored point.
    private static void Click(OriginalShell shell, float x, float y)
    {
        shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, true, true) });
        shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, false, false) });
    }

    private static OriginalShell Shell(out CareerFeature career, Func<CareerNations>? nations = null, bool hangar = false, CSVM.Mech3.Files.UiStrings? strings = null) =>
        Shell(out career, out _, nations, hangar, strings);

    private static OriginalShell Shell(
        out CareerFeature career, out CareerStore store, Func<CareerNations>? nations = null, bool hangar = false, CSVM.Mech3.Files.UiStrings? strings = null,
        Func<StockLoadouts?>? stock = null, Spec.GameData? data = null)
    {
        store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        var saves = store;
        career = new CareerFeature(() => saves, stock, newSeed: () => 7, nations: nations);
        var setup = new PlayerSetupFeature();
        setup.SetRoster(OriginalPresentation.Roster(Array.Empty<CustomPlaneDef>()));
        setup.Join(new ScriptedMenuSeat());
        return new OriginalShell(MenuLayoutReaderTests.OriginalLayout(), new FreeFlightFeature(), setup, _ => null,
            hangar: hangar ? new HangarFeature(strings ?? CSVM.Mech3.Files.UiStrings.Empty, StockAirframes.Node) : null, career: career, data: data);
    }

    private static OriginalRow Row(OriginalShell shell, string key) => shell.Rows.Single(r => r.Key == key);

    // The extraction's readers, with the install's sound archive where `sounds` asks, as the campaign briefing's tests read them.
    private static Spec.GameData LegendsData(bool sounds) => TestZrdr.Readers(new Spec.GameData
    {
        Messages = TestExtracted.Data(TestData.DataRoot).Messages,
        Rimage = TestExtracted.Rimage(TestData.DataRoot),
        Sounds = sounds ? CSVM.Mech3.Files.SoundZbd.Load(GameFilesData.Source, Spec.GameData.SoundsPath) : null,
    });

    // FLY pressed on a contract over a generated world whose making waits for `gate` and then fails: the Loading box stands.
    private static OriginalShell Loading(System.Threading.ManualResetEventSlim gate, out CareerFeature career)
    {
        var shell = Shell(out career, out _, data: Gated(gate));
        Press(shell, OriginalShell.CareerKey);
        StartGang(shell, "Rusty Gulls");
        TakeGenerated(career);
        shell.Logbook!.OpenTab(1);
        Press(shell, CareerContractsPage.FlyKey);
        Assert.Equal((OriginalScreen.CareerContracts, true), (shell.Screen, LoadingStands(shell)));
        return shell;
    }

    // An install whose chapters read only once `gate` opens, and then do not read.
    private static Spec.GameData Gated(System.Threading.ManualResetEventSlim gate) => new()
    {
        LoadChapter = (_, _) =>
        {
            gate.Wait();
            throw new InvalidDataException("no chapter");
        },
    };

    // The first offer taken, over a generated world.
    private static void TakeGenerated(CareerFeature career)
    {
        var jobs = career.Current!.Jobs;
        Assert.True(career.Accept(career.Current.Voyage.Board.Offers.First(o => o.Job != JobType.Duel).Id));
        jobs.ActiveContract = jobs.ActiveContract! with { Generated = new CSVM.Mech3.Generated.GeneratedStage("desert", 5, false) };
    }

    private static bool LoadingStands(OriginalShell shell) => shell.Rows.Count == 1 && shell.Rows[0].Key == OriginalShell.DialogCancelKey;

    // The heading on the roster's open log's left page: the picked gang's name.
    private static string OpenLogHeading(OriginalShell shell)
    {
        var log = Row(shell, CareerRosterShelf.OpenLogKey);
        return shell.Compose().Overlays.SelectMany(o => o.Lines)
            .First(l => l.Y >= log.Y && l.Y < log.Y + 40f && l.X >= log.X && l.X < log.X + (log.Width / 2f)).Text;
    }

    // The roster's spine of a saved gang.
    private static string GangKey(CareerFeature career, string gang) =>
        CareerRosterPage.GangRowPrefix + career.Careers.ToList().IndexOf(gang).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string PortIndex(string id) =>
        CareerPorts.All.ToList().FindIndex(p => p.Id == id).ToString(System.Globalization.CultureInfo.InvariantCulture);

    // Every line the board writes, its overlays' included, a block's split at its line breaks.
    private static System.Collections.Generic.List<string> Lines(OriginalShell shell)
    {
        var board = shell.Compose();
        return board.Lines.Concat(board.Overlays.SelectMany(o => o.Lines)).SelectMany(l => l.Text.Split('\n')).ToList();
    }

    // A pointer press and release on the row.
    private static void Press(OriginalShell shell, string key) => PressFor(shell, key);

    // Every picture over the board's page layers, a logbook slot's by its name, and the first overlay that matches.
    private static System.Collections.Generic.List<BoardPicture> Pictures(ComposedBoard board) => board.Overlays.SelectMany(o => o.Pictures).ToList();

    private static bool Named(BoardPicture picture, string slot) => picture.Art.Name.EndsWith("/" + slot + ".png.bin", StringComparison.Ordinal);

    private static int Overlay(ComposedBoard board, Func<BoardPanel, bool> match) => board.Overlays.ToList().FindIndex(o => match(o));

    // Every line of text on the board, its own and its laid pages'.
    private static System.Collections.Generic.List<string> Text(ComposedBoard board) => board.Lines.Concat(board.Overlays.SelectMany(o => o.Lines)).Select(l => l.Text).ToList();

    // The board's refit pins.
    private static System.Collections.Generic.List<BoardPicture> Pins(ComposedBoard board) =>
        board.Overlays.SelectMany(o => o.Pictures).Where(p => p.Art.Name.EndsWith("slot_pin.png.bin", StringComparison.Ordinal)).ToList();

    // A top view held as the plane's blueprint: W1's and W4's muzzles, a pylon a wing and an engine aft of the middle.
    private static (CSVM.UI.Hangar.BlueprintView View, System.Collections.Generic.Dictionary<string, Godot.Vector3> Markers, Godot.Vector3 Engine) HoldBlueprint(PlaneInstance plane)
    {
        var view = new CSVM.UI.Hangar.BlueprintView(0f, 0f, 40f, CSVM.UI.Hangar.HangarBlueprint.Width, CSVM.UI.Hangar.HangarBlueprint.Height);
        var markers = new System.Collections.Generic.Dictionary<string, Godot.Vector3>(StringComparer.OrdinalIgnoreCase)
        {
            ["firepoint7"] = new(-2f, 0f, -1f),
            ["firepoint8"] = new(2f, 0f, -1f),
            ["firepoint1"] = new(-6f, 0f, 1.5f),
            ["firepoint2"] = new(6f, 0f, 1.5f),
            ["pylon1"] = new(-4f, 0f, 0.5f),
            ["pylon2"] = new(4f, 0f, 0.5f),
        };
        var engine = new Godot.Vector3(0f, 0f, 2.5f);
        CSVM.UI.Hangar.HangarBlueprint.Hold(CareerRefitBlueprint.Pose(plane),
            new CSVM.UI.Hangar.Blueprint(null, view, markers, new Godot.Aabb(new(-7f, -1f, -3f), new(14f, 2f, 6f)), new[] { engine }));
        return (view, markers, engine);
    }

    // A pointer press and release on the row, and the exit either took.
    private static MenuExit? PressFor(OriginalShell shell, string key)
    {
        var row = Row(shell, key);
        float x = row.X + 2f;
        float y = row.Y + (row.Height / 2f);
        var down = shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, true, true) }).Exit;
        return shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, false, false) }).Exit ?? down;
    }
}
