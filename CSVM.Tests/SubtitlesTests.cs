using System.IO;
using System.IO.Compression;
using CSVM.Display;
using CSVM.Extraction;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Utils;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The subtitle table's folder rules, segment timing and allegiance, and the caption's wording,
/// wrap, name colour and placement.
/// </summary>
public class SubtitlesTests
{
    [Fact]
    public void FilesLoadInNameOrderAndKeyLikeASound()
    {
        var root = TestData.TempDir();
        var dir = Directory.CreateDirectory(Path.Combine(root, "Subtitles")).FullName;
        File.WriteAllText(Path.Combine(dir, "a.json"), """
            {
              "VO_c1-HA-m1_Betty_12.wav": { "speaker": "Betty", "text": "first" },
              "VO_id12_HIT.wav": { "text": "bark" },
              "VO_empty.wav": { "speaker": "Nobody" }
            }
            """);
        File.WriteAllText(Path.Combine(dir, "b.json"), """{ "vo_c1-ha-m1_betty_12": { "speaker": "Betty", "text": "fixed" } }""");
        File.WriteAllText(Path.Combine(dir, "c.json"), "not json");

        var table = Subtitles.Open(root, "Subtitles");

        Assert.Equal(2, table.Count);
        Assert.Equal(new Subtitles.Line("Betty", "fixed"), table.At("VO_C1-HA-M1_Betty_12.WAV", 0));
        Assert.Equal(new Subtitles.Line("Betty", "fixed"), table.At("VO_c1-HA-m1_Betty_12.wav", 99));
        Assert.Equal(new Subtitles.Line(null, "bark"), table.At("VO_id12_HIT.wav", 0));
        Assert.Null(table.At("VO_empty.wav", 0));
        Assert.Null(table.At(null, 0));
        Assert.Equal(0, Subtitles.Open(root, "Missing").Count);
    }

    [Fact]
    public void AZipAddsItsJsonFilesInNameOrderWithTheLooseOnes()
    {
        var root = TestData.TempDir();
        var dir = Directory.CreateDirectory(Path.Combine(root, "Subtitles")).FullName;
        File.WriteAllText(Path.Combine(dir, "a.json"), """{ "one.wav": { "text": "loose" }, "two.wav": { "text": "loose" } }""");
        using (var zip = ZipFile.Open(Path.Combine(dir, "b.zip"), ZipArchiveMode.Create))
        {
            Add(zip, "pack/z.json", """{ "two.wav": { "text": "zip z" } }""");
            Add(zip, "pack/y.json", """{ "two.wav": { "text": "zip y" }, "three.wav": { "text": "zip" } }""");
            Add(zip, "pack/README.md", "not read");
        }

        File.WriteAllText(Path.Combine(dir, "c.zip"), "not a zip");

        var table = Subtitles.Open(root, "Subtitles");

        Assert.Equal(3, table.Count);
        Assert.Equal("loose", table.At("one.wav", 0)?.Text);
        Assert.Equal("zip z", table.At("two.wav", 0)?.Text);
        Assert.Equal("zip", table.At("three.wav", 0)?.Text);

        static void Add(ZipArchive zip, string name, string text)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(text);
        }
    }

    [Fact]
    public void ASegmentShowsUntilTheNextStartsOrItsHoldRunsOut()
    {
        var root = TestData.TempDir();
        var dir = Directory.CreateDirectory(Path.Combine(root, "Subtitles")).FullName;
        File.WriteAllText(Path.Combine(dir, "b.json"), """
            { "brief.wav": { "speaker": "Boss", "segments": [
                { "start": 5.0, "end": 6.0, "text": "two", "speaker": "Jack" },
                { "start": 1.0, "end": 2.0, "text": "one" },
                { "start": 6.5, "end": 8.0, "text": "three" } ] },
              "open.wav": { "segments": [ { "start": 1.0, "text": "a" }, { "start": 9.0, "text": "b" } ] } }
            """);

        var table = Subtitles.Open(root, "Subtitles");

        Assert.Null(table.At("brief.wav", 0.5));
        Assert.Equal(new Subtitles.Line("Boss", "one"), table.At("brief.wav", 1.0));
        Assert.Equal("one", table.At("brief.wav", 2.9)?.Text);
        Assert.Null(table.At("brief.wav", 3.1));
        Assert.Equal(new Subtitles.Line("Jack", "two"), table.At("brief.wav", 6.4));
        Assert.Equal("three", table.At("brief.wav", 6.5)?.Text);
        Assert.Null(table.At("brief.wav", 9.1));
        Assert.Equal("a", table.At("open.wav", 8.9)?.Text);
        Assert.Equal("b", table.At("open.wav", 60.0)?.Text);
    }

    [Fact]
    public void AnAllegianceTagsTheSpeakerCaseIgnored()
    {
        var root = TestData.TempDir();
        var dir = Directory.CreateDirectory(Path.Combine(root, "Subtitles")).FullName;
        File.WriteAllText(Path.Combine(dir, "a.json"), """
            { "one.wav": { "speaker": "A", "allegiance": "FRIEND", "text": "x" },
              "two.wav": { "speaker": "B", "allegiance": "pirate", "text": "x" },
              "three.wav": { "speaker": "C", "allegiance": "Enemy", "segments": [
                { "start": 0, "text": "own" },
                { "start": 1, "speaker": "D", "text": "other" },
                { "start": 2, "speaker": "C", "text": "repeated" },
                { "start": 3, "speaker": "E", "allegiance": "neutral", "text": "tagged" } ] } }
            """);

        var table = Subtitles.Open(root, "Subtitles");

        Assert.Equal(Subtitles.Allegiance.Friend, table.At("one.wav", 0)?.Allegiance);
        Assert.Null(table.At("two.wav", 0)?.Allegiance);
        Assert.Equal(Subtitles.Allegiance.Enemy, table.At("three.wav", 0.5)?.Allegiance);
        // A segment naming a speaker, even the clip's own, takes no allegiance it does not carry.
        Assert.Null(table.At("three.wav", 1.5)?.Allegiance);
        Assert.Null(table.At("three.wav", 2.5)?.Allegiance);
        Assert.Equal(Subtitles.Allegiance.Neutral, table.At("three.wav", 3.5)?.Allegiance);
    }

    [Fact]
    public void AnAllegianceColoursTheNameAndUntaggedKeepsTheHudYellow()
    {
        Assert.NotEqual(SubtitleLine.NameColor(null), SubtitleLine.NameColor(Subtitles.Allegiance.Neutral));
        Assert.Equal(1f, SubtitleLine.NameColor(Subtitles.Allegiance.Friend).B);
        Assert.Equal(1f, SubtitleLine.NameColor(Subtitles.Allegiance.Enemy).R);
        Assert.Equal(new Color(1f, 1f, 64f / 255f), SubtitleLine.NameColor(null));
    }

    [Fact]
    public void BottomStandsTheBlockOnTheArea()
    {
        // Three lines 50 px apart, the area ending at 860.
        Assert.Equal(760f, SubtitleLine.FirstBaseline(false, 1f, 0f, 860f, 3, 50f, 40f));
        Assert.Equal(860f, SubtitleLine.FirstBaseline(false, 1f, 0f, 860f, 1, 50f, 40f));
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    public void FullScreenOutsideARaceTwoLinesStandBetweenTheStatusLineAndTheKillLines(float textScale)
    {
        var at = Place(players: 1, sideBySide: false, statusLines: 1, textScale);

        Assert.Equal(((HudMetrics.StatusLineTop + 12f) * at.Scale) + at.Status, at.Top, 2);
        Assert.True(at.Top + (2f * at.Pitch) <= at.SlotTop(0), $"two lines from {at.Top} meet the kill lines at {at.SlotTop(0)}");
    }

    // Three status lines are a race's: the run's own, the leaderboard and the racer watched. The text
    // sizes are the status text multiplier's range and its middle.
    [Theory]
    [InlineData(1, false, 3, 0.5f)]
    [InlineData(1, false, 3, 1f)]
    [InlineData(1, false, 3, 2f)]
    [InlineData(2, false, 1, 0.5f)]
    [InlineData(2, false, 1, 1f)]
    [InlineData(2, false, 1, 2f)]
    [InlineData(2, true, 1, 0.5f)]
    [InlineData(2, true, 1, 1f)]
    [InlineData(2, true, 1, 2f)]
    [InlineData(4, false, 1, 0.5f)]
    [InlineData(4, false, 1, 1f)]
    [InlineData(4, false, 1, 2f)]
    [InlineData(2, false, 3, 1f)]
    [InlineData(2, true, 3, 2f)]
    [InlineData(4, false, 3, 2f)]
    public void TopHangsBelowARacesLinesAndASplitPanesKillLines(int players, bool sideBySide, int statusLines, float textScale)
    {
        var at = Place(players, sideBySide, statusLines, textScale);

        for (int line = 0; line < statusLines; line++)
        {
            float end = StuntRunHud.LineTop(line, at.Scale, at.Status) + at.Status;
            Assert.True(at.Top > end, $"first line top {at.Top} meets status line {line}, which ends at {end}");
        }

        // Slot -1 is the warning line above the stack.
        for (int slot = -1; players > 1 && slot < HudMessages.Slots; slot++)
        {
            float end = at.SlotTop(slot) + at.Message;
            Assert.True(at.Top > end, $"first line top {at.Top} meets message slot {slot}, which ends at {end}");
        }

        Assert.True(at.Top + (2f * at.Pitch) < at.Pane.Y, $"two lines from {at.Top} leave the {at.Pane.Y} pane");
    }

    // A 3P or 4P pane is a quarter of its window. sideBySide picks the 3440-wide window. Its quarters
    // are 21:9 like it and hold the largest text between the dials.
    [Theory]
    [InlineData(4, false, 1, 0.5f)]
    [InlineData(4, false, 1, 1f)]
    [InlineData(4, false, 3, 1f)]
    [InlineData(4, true, 1, 1f)]
    [InlineData(4, true, 3, 2f)]
    [InlineData(3, false, 1, 1f)]
    [InlineData(3, false, 3, 0.5f)]
    public void AQuarterPanesTopCaptionWrapsBetweenTheDials(int players, bool sideBySide, int statusLines, float textScale)
    {
        var at = Place(players, sideBySide, statusLines, textScale);
        var (left, right) = (at.Dials(HudElement.LeftDials), at.Dials(HudElement.RightDials));
        float gap = 12f * at.Scale;

        Assert.True(at.Top + at.Pitch > left.Position.Y, $"the first line ends {at.Top + at.Pitch}, above the dials at {left.Position.Y}");
        Assert.True(at.Left >= left.End.X + gap - 0.01f, $"a line from {at.Left} meets the left dials, which end at {left.End.X}");
        Assert.True(at.Right <= right.Position.X - gap + 0.01f, $"a line to {at.Right} meets the right dials at {right.Position.X}");
        Assert.True(at.Width > 0.95f * (right.Position.X - left.End.X - (2f * gap)), $"the {at.Width} wrap leaves room beside the dials unused");
    }

    // The wrap follows the dials' own layout: a left column lifted level with a full view's caption
    // narrows it. A full view, both 2P layouts and the Sides preset leave it 70 % of the pane. So do dials
    // that leave too little room for words, near the middle or at 1.5x text and more.
    [Theory]
    [InlineData(1, 0.5f)]
    [InlineData(1, 1f)]
    [InlineData(1, 2f)]
    [InlineData(3, 1f)]
    [InlineData(3, 2f)]
    public void OnlyDialsLevelWithATopCaptionNarrowIt(int statusLines, float textScale)
    {
        var lifted = LeftColumnAt(HudAnchor.Start, 420f);
        var at = Place(1, false, statusLines, textScale, lifted);
        Assert.Equal(at.Dials(HudElement.LeftDials).End.X + (12f * at.Scale), at.Left, 2);

        foreach (var kept in new[]
        {
            Place(1, false, statusLines, textScale),
            Place(2, false, statusLines, textScale),
            Place(2, true, statusLines, textScale),
            Place(4, false, statusLines, textScale, HudLayoutPlacement.Sides),
            Place(1, false, statusLines, textScale, LeftColumnAt(HudAnchor.Centre, -100f)),
            Place(4, false, statusLines, 1.5f),
            Place(4, false, statusLines, 2f),
        })
        {
            Assert.Equal(kept.Pane.X * 0.7f, kept.Width, 2);
        }

        // The left column from the pane's top edge at the given place across it.
        static HudLayout LeftColumnAt(HudAnchor x, float dx) =>
            HudLayoutPlacement.Sides.With(HudElement.LeftDials, new HudPlacement(x, HudAnchor.Start, dx, 0f));
    }

    // A High block too tall for the room under the message stack ends at Low's foot, not off the pane.
    [Fact]
    public void ATopBlockTooTallForItsPaneStandsOnTheFoot()
    {
        Assert.Equal(340f, SubtitleLine.FirstBaseline(true, 1f, 288f, 860f, 2, 50f, 40f));
        Assert.Equal(260f, SubtitleLine.FirstBaseline(true, 1f, 288f, 860f, 13, 50f, 40f));
    }

    // System.Text.Json reads 1e400 as infinity rather than throwing, so the segment simply never starts.
    [Fact]
    public void ATimeOutsideDoubleRangeNeverShowsAndTheTableStillLoads()
    {
        var root = TestData.TempDir();
        var dir = Directory.CreateDirectory(Path.Combine(root, "Subtitles")).FullName;
        File.WriteAllText(Path.Combine(dir, "a.json"), """{ "fine.wav": { "text": "kept" } }""");
        File.WriteAllText(Path.Combine(dir, "b.json"), """{ "bad.wav": { "segments": [ { "start": 1e400, "text": "x" } ] } }""");

        var table = Subtitles.Open(root, "Subtitles");

        Assert.Equal("kept", table.At("fine.wav", 0)?.Text);
        Assert.Null(table.At("bad.wav", 0));
    }

    [Fact]
    public void ACaptionNamesItsSpeakerAndWrapsAtWords()
    {
        Assert.Equal("Betty: hello", SubtitleLine.Compose(new Subtitles.Line("Betty", "hello")));
        Assert.Equal("hello", SubtitleLine.Compose(new Subtitles.Line(null, "hello")));

        // A bark the table names nobody for takes the speaking aircraft's name; a named line keeps its own.
        Assert.Equal(new Subtitles.Line("Medusa Kestrel", "bark"), SubtitleLine.Named(new Subtitles.Line(null, "bark"), "Medusa Kestrel"));
        Assert.Equal(new Subtitles.Line("Zachary", "line"), SubtitleLine.Named(new Subtitles.Line("Zachary", "line"), "Bloodhawk"));
        Assert.Null(SubtitleLine.Named(null, "Bloodhawk"));

        // One unit per character, so the width is the length.
        Assert.Equal(new[] { "aaa bb", "cccc", "dddddddddd", "e" },
            SubtitleLine.Wrap("aaa bb  cccc dddddddddd e", 6f, t => t.Length));
        Assert.Empty(SubtitleLine.Wrap("   ", 6f, t => t.Length));
        // Japanese runs without spaces and breaks between characters, never before 。 or after 「.
        Assert.Equal(new[] { "宝のあり", "かを守", "る。「援", "軍」", "MKIII" },
            SubtitleLine.Wrap("宝のありかを守る。「援軍」 MKIII", 4f, t => t.Length));
    }

    // A two-line High caption in the first pane of a 1440-line window, 2:1 or wider where the panes
    // stand side by side. The HUD scale falls with the root of the pane's share of the window. The
    // face is the default one near enough: a line height of 1.4 em and an ascent of 1.1.
    private static Placed Place(int players, bool sideBySide, int statusLines, float textScale, HudLayout? layout = null)
    {
        const float Em = 1.4f;
        var window = new Vector2(sideBySide ? 3440f : 2560f, 1440f);
        var pane = players == 1 ? window : SplitScreen.PaneRect(0, players, window, sideBySide).Size;
        float s = window.Y / HudMetrics.ReferenceHeight * Mathf.Sqrt(pane.Y / window.Y);
        float status = StuntRunHud.StatusFontSize(s * textScale) * Em;
        float message = HudMessages.FontSize(s * textScale) * Em;
        float size = 40f * s * textScale;
        float ascent = size * 1.1f;
        float block = SubtitleLine.TopBlockEnd(pane, window, statusLines, s, status, message);
        float baseline = SubtitleLine.FirstBaseline(true, s, block, pane.Y * 0.86f, 2, size * Em, ascent);
        float width = SubtitleLine.TopWidth(pane, window, layout, s, block, size * Em);
        return new Placed(pane, window, layout, s, status, message, size * Em, baseline - ascent, width);
    }

    // Where the caption's first line starts, the width its lines wrap at, and the line heights of what
    // it is judged against.
    private sealed record Placed(Vector2 Pane, Vector2 Window, HudLayout? Layout, float Scale, float Status, float Message,
        float Pitch, float Top, float Width)
    {
        public float Left => (Pane.X - Width) / 2f;

        public float Right => (Pane.X + Width) / 2f;

        public Rect2 Dials(HudElement column) =>
            HudLayoutPlacement.Place(column, Layout, HudMetrics.ReadingBox(Pane, Window), Pane, Scale);

        public float SlotTop(int slot) => HudMessages.SlotAnchor(Pane, slot, Scale).Y;
    }
}
