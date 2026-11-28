using System;
using System.IO;
using System.Linq;
using CSVM.Display;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's 16:9 logbook behind <c>--career-logbook</c>. A started gang lands on the Chart
/// tab of a 1067-wide board. The ten tabs are cursor rows, and a click, LB and RB change the highlighted
/// tab. Back closes a spread, then the career. Without the flag nothing moves.</summary>
public class OriginalLogbookTests
{
    [Fact]
    public void AStartedGang_LandsOnTheChartTab_OfAWideBoard()
    {
        var shell = Bridge(logbook: true, out _);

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
    public void TheChart_KeepsTheLogShut_AndATab_OpensAnEmptySpread()
    {
        var shell = Bridge(logbook: true, out _);
        Assert.DoesNotContain(shell.Rows, r => r.Key == OriginalLogbookScreen.LogCoverKey);

        Press(shell, OriginalLogbookScreen.TabKey(1));

        Assert.Equal(OriginalScreen.CareerContracts, shell.Screen);
        Assert.Contains(shell.Rows, r => r.Key == OriginalLogbookScreen.LogCoverKey && r.Covers);
        var board = shell.Compose();
        Assert.Contains(board.Overlays.SelectMany(o => o.Pictures), p => p.Art.Name.EndsWith("page_right.png.bin", StringComparison.Ordinal));
        Assert.DoesNotContain(board.Overlays.SelectMany(o => o.Lines), l => l.Text.Length > 0);
    }

    [Fact]
    public void AClick_ChangesTheHighlightedTab()
    {
        var shell = Bridge(logbook: true, out _);

        Press(shell, OriginalLogbookScreen.TabKey(5));

        Assert.Equal(OriginalScreen.CareerAircraft, shell.Screen);
        Assert.Equal(5, Highlighted(shell));
        Assert.Equal(OriginalLogbookScreen.TabKey(5), shell.FocusedKey);
    }

    [Fact]
    public void PreviousAndNextTab_StepAlongTheRail_AndStopAtItsEnds()
    {
        var shell = Bridge(logbook: true, out _);

        shell.Step(new MenuCommands { PreviousTab = true });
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
        Assert.Equal(9, Highlighted(shell));

        shell.Step(new MenuCommands { PreviousTab = true });
        Assert.Equal(OriginalScreen.CareerLedger, shell.Screen);
        Assert.Equal(8, Highlighted(shell));
    }

    [Fact]
    public void TheTabs_AreCursorRows()
    {
        var shell = Bridge(logbook: true, out _);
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
    public void Back_ClosesASpreadOntoTheChart_ThenLeavesTheCareer()
    {
        var shell = Bridge(logbook: true, out var career);
        Press(shell, OriginalLogbookScreen.TabKey(7));

        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.NotNull(career.Current);

        shell.Step(new MenuCommands { Back = true });
        Assert.Equal(OriginalScreen.TopLevel, shell.Screen);
        Assert.Null(career.Current);
    }

    [Fact]
    public void WithoutTheFlag_TheBridgeIsTheScrapbooks()
    {
        var shell = Bridge(logbook: false, out _);

        Assert.Null(shell.Logbook);
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
        Assert.Equal(BoardFit.AuthoredWidth, shell.Compose().AuthoredWidth);
        Assert.Contains(shell.Rows, r => r.Key == CareerBridgePage.ContractsKey);
        Assert.False(shell.Step(new MenuCommands { NextTab = true }).Changed);
        Assert.Equal(OriginalScreen.CareerBridge, shell.Screen);
    }

    [Fact]
    public void AMessageBox_StandsCentredOverTheWideBoard_AndAnswersThere()
    {
        var narrow = Shell(logbook: true, out _);
        narrow.ShowNotice("A notice.");
        narrow.Compose();
        var wide = Bridge(logbook: true, out _);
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
    public void TheChart_LaysTheWideSheetBelowTheRail_WithANationRowSetOfItsOwn()
    {
        var nations = CareerNations.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_nations.json"));
        var scrapbook = new BoardLayers();
        CareerMapPage.Sheets.Compose(scrapbook, nations, CareerPorts.All[0], null);
        var shell = Bridge(logbook: true, out _, nations: () => nations);
        var board = shell.Compose();
        var chart = CareerMapPage.Chart;

        // One sheet: the map and its paper, below the rail and inside the table.
        var sheet = Assert.Single(board.Backdrop.Where(p => p.Art.Name.StartsWith("res://data/career_map_", StringComparison.Ordinal)));
        Assert.Equal(CareerMapPage.ChartArt, sheet.Art.Name);
        Assert.True(sheet.Y >= CareerLogbookChrome.RailHeight && sheet.Y + sheet.Height <= BoardFit.AuthoredHeight, $"{sheet.Y}+{sheet.Height}");
        Assert.True(sheet.X >= 0f && sheet.X + sheet.Width <= 1066f, $"{sheet.X}+{sheet.Width}");

        // The chart's nation rows are its own, inside its window, not the 4:3 page's.
        var rows = board.Fills.Where(f => f.Height == 1f && !f.Border).ToList();
        Assert.True(rows.Count > 1000, $"{rows.Count} nation rows");
        Assert.All(rows, f => Assert.True(f.X >= chart.X && f.X + f.Width <= chart.X + chart.Width + 0.01f && f.Y >= chart.Y && f.Y < chart.Y + chart.Height));
        Assert.NotEqual(scrapbook.Fills.Count(f => f.Height == 1f && !f.Border), rows.Count);

        // Every port, Kapuai too, stands on the one sheet, clear of its edges, with a tag's width beside it.
        foreach (var port in CareerPorts.All)
        {
            Assert.Equal(chart, CareerMapPage.ChartSheets.WindowOf(port));
            var (x, y) = CareerMapPage.ChartSheets.PinAt(port);
            Assert.True(y - chart.Y >= 40f && chart.Y + chart.Height - y >= 40f, $"{port.Name} at {y}");
            Assert.True(Math.Max(x - chart.X, chart.X + chart.Width - x) >= 250f && Math.Min(x - chart.X, chart.X + chart.Width - x) >= 40f, $"{port.Name} at {x}");
            Assert.Contains(board.Fills, f => !f.Border && f.Height >= 6f && f.X <= x && x <= f.X + f.Width && f.Y <= y && y <= f.Y + f.Height);
        }

        // A degree of longitude is three quarters of one of latitude, as on the 4:3 mainland.
        double lon = chart.Width / (chart.East - chart.West), lat = chart.Height / (chart.North - chart.South);
        Assert.InRange(lon / lat, 0.745, 0.755);
    }

    // The tab whose plate shows its lit frame, the slot's second, right of the first.
    private static int Highlighted(OriginalShell shell)
    {
        var lit = shell.Compose().Pictures.Where(p => p.Art.Name.EndsWith("tab_plate.png.bin", StringComparison.Ordinal) && p.Crop is { X: > 0f }).ToList();
        Assert.Single(lit);
        return shell.Rows.ToList().FindIndex(r => r.X == lit[0].X && r.Key.StartsWith(OriginalLogbookScreen.TabKeyPrefix, StringComparison.Ordinal));
    }

    private static OriginalShell Bridge(bool logbook, out CareerFeature career, Func<CareerNations>? nations = null)
    {
        var shell = Shell(logbook, out career, nations);
        Press(shell, OriginalShell.CareerKey);
        Press(shell, CareerRosterPage.NameKey);
        shell.Step(new MenuCommands { Typed = "Rusty Gulls" });
        Press(shell, CareerRosterPage.StartKey);
        return shell;
    }

    private static OriginalShell Shell(bool logbook, out CareerFeature career, Func<CareerNations>? nations = null)
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        career = new CareerFeature(() => store, newSeed: () => 7, nations: nations);
        var setup = new PlayerSetupFeature();
        setup.SetRoster(OriginalPresentation.Roster(Array.Empty<CustomPlaneDef>()));
        setup.Join(new ScriptedMenuSeat());
        return new OriginalShell(MenuLayoutReaderTests.OriginalLayout(), new FreeFlightFeature(), setup, _ => null, career: career, logbook: logbook);
    }

    private static OriginalRow Row(OriginalShell shell, string key) => shell.Rows.Single(r => r.Key == key);

    // A pointer press and release on the row.
    private static void Press(OriginalShell shell, string key)
    {
        var row = Row(shell, key);
        float x = row.X + 2f;
        float y = row.Y + (row.Height / 2f);
        shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, true, true) });
        shell.Step(new MenuCommands { Pointer = new MenuPointer(x, y, false, false) });
    }
}
