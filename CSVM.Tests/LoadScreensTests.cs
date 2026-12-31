using System.IO;
using System.Linq;
using CSVM;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.UI.Boards;
using CSVM.UI.Screens;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The mission load screen off engine: which dialog a mission type reads, the four texts that
/// dialog places and where, and what a mode of ours takes instead. The authored side is
/// <c>Loading.zrd</c> and <c>messages.json</c>, so these read the extraction rather than restating
/// it (docs/org/loading-screen.md).
/// </summary>
public class LoadScreensTests
{
    /// <summary>The mission-type letter that completes the dialog name, the exe's own five-entry
    /// table. Free flight and a Dogfight carry no Instant Action mission type and resolve to none.
    /// </summary>
    [Fact]
    public void EachMissionTypeNamesItsOwnDialogAndOurModesNameNone()
    {
        Assert.Equal('a', LoadScreens.LetterFor("dogfight_ace"));
        Assert.Equal('d', LoadScreens.LetterFor("dogfight_squadron"));
        Assert.Equal('s', LoadScreens.LetterFor("stunt_flying"));
        Assert.Equal('z', LoadScreens.LetterFor("zeppelin_run"));
        Assert.Null(LoadScreens.LetterFor(null));
        Assert.Null(LoadScreens.LetterFor("free_flight"));
    }

    /// <summary>A mode of ours takes the heading alone at the mode heading's authored place: no
    /// shipped dialog describes free flight or a dogfight, and a borrowed blurb would state a win
    /// condition neither has.</summary>
    [Fact]
    public void AModeOfOursWritesItsHeadingAloneAtTheAuthoredPlace()
    {
        var lines = LoadScreens.Texts(null, "FREE FLIGHT", ZrdrSet.None, new Messages());

        var only = Assert.Single(lines);
        Assert.Equal("FREE FLIGHT", only.Text);
        Assert.Equal((70f, 35f), (only.X, only.Y));
        Assert.Equal(0f, only.Width);
        Assert.False(only.Bold);
    }

    /// <summary>The stunt screen, the one the reference shot names: four texts at the dialog's own
    /// positions, the blurb and the win condition in the body face, and the mission type in the
    /// dialog's empty default face, which is the one weight the board draws twice.</summary>
    [ExtractedDataFact]
    public void TheStuntDialogPlacesItsFourTextsAtTheirAuthoredPositions()
    {
        var lines = Texts("stunt_flying");

        Assert.Equal(4, lines.Count);
        Assert.Equal(
            new[] { (70f, 35f), (325f, 35f), (360f, 135f), (360f, 215f) },
            lines.Select(l => (l.X, l.Y)));
        Assert.Equal(new[] { 0f, 400f, 400f, 0f }, lines.Select(l => l.Width));
        Assert.Equal("INSTANT ACTION", lines[0].Text);
        Assert.Equal("STUNT FLYING", lines[1].Text);
        Assert.StartsWith("Any knucklehead", lines[2].Text);
        Assert.Equal("Fly through all the Danger Zones to win!", lines[3].Text);
        Assert.Equal(new[] { false, true, false, false }, lines.Select(l => l.Bold));
        Assert.Equal(new[] { BoardInk.Heading, BoardInk.Heading, BoardInk.Row, BoardInk.Row },
            lines.Select(l => l.Ink));
    }

    /// <summary>The other three families write the same four widgets, and the ace duel's heading
    /// sits at its own 365 rather than the 325 every other family authors.</summary>
    [ExtractedDataFact]
    public void EveryFamilyWritesItsOwnHeadingBlurbAndWinCondition()
    {
        var squadron = Texts("dogfight_squadron");
        var zeppelin = Texts("zeppelin_run");
        var ace = Texts("dogfight_ace");

        Assert.Equal("SQUADRON", squadron[1].Text);
        Assert.Equal("Destroy all enemy fighters to win!", squadron[3].Text);
        Assert.Equal("ZEPPELIN RUN", zeppelin[1].Text);
        Assert.Equal("Destroy the zeppelin's engines to win!", zeppelin[3].Text);
        Assert.Equal("DOGFIGHT AN ACE.", ace[1].Text);
        Assert.Equal(365f, ace[1].X);
        Assert.Equal(325f, squadron[1].X);
        Assert.All(new[] { squadron, zeppelin, ace }, f => Assert.Equal("INSTANT ACTION", f[0].Text));
        Assert.All(new[] { squadron, zeppelin, ace }, f => Assert.False(f[1].Bold));
    }

    /// <summary>The blackboard carries the dialog's four texts and its three photographs; the
    /// campaign sheet writes no words of ours and takes its content from its own dialog.</summary>
    [ExtractedDataFact]
    public void TheBlackboardTakesItsDialogAndTheSheetTakesTheMissionsOwn()
    {
        var blackboard = LoadScreens.For(false, "unused", "zeppelin_run", Zrdr(), MessagesPath());
        var sheet = LoadScreens.For(true, "unused", null, Zrdr(), MessagesPath(), Filmed());

        Assert.Equal(4, blackboard.Lines.Count);
        Assert.Equal(6, blackboard.Pictures.Count);
        Assert.Empty(blackboard.Backdrop);
        Assert.Equal(new[] { "Objectives" }, sheet.Lines.Select(l => l.Text));
        Assert.Equal("loadframe", Assert.Single(sheet.Backdrop).Art.Name);
    }

    /// <summary>The filmed mission's sheet: its own chart at the crop the dialog authors, the
    /// parchment with the mission's four objectives unmarked, the memento over the shadow the
    /// script centres under it, the propeller's first frame and the unlit bar.</summary>
    [ExtractedDataFact]
    public void TheCampaignSheetDrawsTheMissionsChartParchmentMementoAndBar()
    {
        var board = LoadScreens.For(true, "unused", null, Zrdr(), MessagesPath(), Filmed());

        var chart = Picture(board, "HA-m1MAP");
        Assert.Equal(new BoardCrop(211, 51, 573, 500), chart.Crop);
        Assert.Equal((16f, 19f), (chart.X, chart.Y));
        var note = Assert.Single(board.Notes);
        Assert.Equal(4, note.Entries.Count);
        Assert.StartsWith("1)", note.Entries[0]);
        Assert.Null(note.Marked);
        Assert.Equal((580f, 50f), (note.X, note.Y));
        Assert.Equal((533f, 326f), At(board, "ms_p_initialpinup1"));
        Assert.Equal((661f, 454f), At(board, "momento_shad"));
        Assert.Equal((435f, 535f), At(board, "prp0"));
        Assert.Equal((90f, 548f), At(board, "prog_blkload"));
    }

    /// <summary>The pins the filmed mission's script places: the reference still's three
    /// question marks and one numbered four, each centred on its authored point, and the Pandora
    /// icon the loading script authors where the pause screen's own does not.</summary>
    [ExtractedDataFact]
    public void TheCampaignSheetPlacesEveryFlagAndTheMissionsDeviceIcon()
    {
        var board = LoadScreens.For(true, "unused", null, Zrdr(), MessagesPath(), Filmed());

        var flags = board.Pictures
            .Where(p => p.Art.Name.StartsWith("pin", System.StringComparison.Ordinal))
            .ToArray();
        Assert.Equal(
            new[] { ("pin6", 506f, 149f), ("pin6", 396f, 254f), ("pin6", 181f, 244f), ("pin4", 106f, 319f) },
            flags.Select(p => (p.Art.Name, p.X, p.Y)));
        Assert.All(flags, p => Assert.True(p.Centered));
        Assert.Equal((106f, 419f), At(board, "NW-m1pda_icon"));
    }

    /// <summary>The load screen places neither world icon: its own constructor binds no
    /// <c>OWNSHIP</c> and no <c>MYZEP</c>, its script turns neither on, and the pause screen's
    /// constructor is the only one that does.</summary>
    [ExtractedDataFact]
    public void TheCampaignSheetPlacesNeitherOwnshipNorZeppelinIcon()
    {
        var sheet = Filmed();
        var board = LoadScreens.For(true, "unused", null, Zrdr(), MessagesPath(), sheet);

        Assert.Equal("singledev", sheet.Shared.OwnShip);
        Assert.Equal("NW-m1wv_icon", sheet.Shared.MyZep);
        Assert.Null(sheet.Reveal.Element("OWNSHIP"));
        Assert.Null(sheet.Reveal.Element("MYZEP"));
        Assert.DoesNotContain(sheet.Shared.OwnShip, board.Pictures.Select(p => p.Art.Name));
    }

    /// <summary>An extraction the sheet could not be read out of leaves the frame and the bar
    /// standing rather than throwing out of a screen shown while everything else loads.</summary>
    [Fact]
    public void AnUnreadableSheetKeepsTheFrameAndTheBar()
    {
        Assert.Null(LoadSheet.Load(ZrdrSet.None, new Messages(), ZrdrSet.None, "loading_c61", "none"));

        var board = LoadScreens.For(true, "unused", null, ZrdrSet.None, new Messages());

        Assert.Equal("loadframe", Assert.Single(board.Backdrop).Art.Name);
        Assert.Equal("prog_blkload", Assert.Single(board.Pictures).Art.Name);
        Assert.Empty(board.Lines);
        Assert.Empty(board.Notes);
    }

    /// <summary>The blackboard under a build draws one propeller at every frame of the cycle. The
    /// pumped board leaves the still frame to the moving layer. A still capture keeps that one
    /// still frame.</summary>
    [Fact]
    public void TheBlackboardDrawsOnePropellerWhetherPumpedOrStill()
    {
        var motion = LoadScreens.MotionFor(false, null);
        var pumped = LoadScreens.For(false, "FREE FLIGHT", null, ZrdrSet.None, new Messages(), pumped: true);
        var still = LoadScreens.For(false, "FREE FLIGHT", null, ZrdrSet.None, new Messages());

        Assert.Equal(1, PropellerDraws(still, motion));
        Assert.Equal(0, PropellerDraws(pumped, motion));
        for (int frame = 0; frame < motion.Propeller.Count; frame++)
        {
            var painted = LoadScreens.Painted(pumped, motion, 236f, 12f, 0.5f, frame);
            Assert.Equal(1, PropellerDraws(painted, motion));
        }
    }

    /// <summary>A held start's line is the original's waiting row with the other players and the
    /// count in its name slot. Before a count arrives it has none. It is written over the board
    /// in an overlay, leaving the board's own lines as they were.</summary>
    [Fact]
    public void AHeldStartWritesTheWaitingRowWithTheCountOverTheBoard()
    {
        var messages = Messages.ParseExtracted(
            "{\"entries\": [{\"key\": \"MSG_MP_WAITING\", \"id\": 7062, \"value\": \"Waiting for %1\"}]}");
        Assert.Equal("Waiting for other players (2/4)", LoadScreens.WaitingText(messages, (2, 4)));
        Assert.Equal("Waiting for other players", LoadScreens.WaitingText(messages, null));

        var still = LoadScreens.For(false, "FREE FLIGHT", null, ZrdrSet.None, new Messages(), pumped: true);
        var written = LoadScreens.Written(still, false, "Waiting");
        Assert.Equal(still.Lines, written.Lines);
        Assert.Equal(still.Overlays.Count + 1, written.Overlays.Count);
        var line = Assert.Single(written.Overlays[^1].Lines);
        Assert.Equal("Waiting", line.Text);
        Assert.Equal("Viner Hand ITC", line.Face?.Family);
        Assert.Equal(BoardInk.Heading, line.Ink);
        Assert.True(line.Y > 300f, $"an empty lower board takes the line in its band ({line.Y})");

        // A board whose rows fill the band takes the line on the column heads' row instead.
        var full = new ComposedBoard(
            still.Pictures, still.Strokes,
            still.Lines.Append(new BoardLine("row", 360f, 373f, 400f, 13f, BoardInk.Row)).ToArray(),
            still.Plaques);
        var heads = LoadScreens.Written(full, false, "Waiting").Overlays[^1].Lines[0];
        Assert.True(heads.Y < 100f && heads.Size < line.Size, $"heads row at {heads.Y}, {heads.Size} px");
        Assert.NotEqual(line.Y, LoadScreens.Written(still, true, "Waiting").Overlays[^1].Lines[0].Y);
    }

    /// <summary>The chart sheet under a build draws one propeller at every frame of its script's
    /// cycle. The cycle element is left out, and every other scripted picture stays. The still
    /// capture keeps its one first frame.</summary>
    [ExtractedDataFact]
    public void TheCampaignSheetDrawsOnePropellerWhetherPumpedOrStill()
    {
        var sheet = Filmed();
        var motion = LoadScreens.MotionFor(true, sheet);
        var pumped = LoadScreens.For(true, "unused", null, Zrdr(), MessagesPath(), sheet, pumped: true);
        var still = LoadScreens.For(true, "unused", null, Zrdr(), MessagesPath(), sheet);

        Assert.Equal(6, motion.Propeller.Count);
        Assert.Equal(1, PropellerDraws(still, motion));
        Assert.Equal(0, PropellerDraws(pumped, motion));
        Assert.Equal(still.Pictures.Count - 1, pumped.Pictures.Count);
        for (int frame = 0; frame < motion.Propeller.Count; frame++)
        {
            var painted = LoadScreens.Painted(pumped, motion, 338f, 12f, 0.5f, frame);
            Assert.Equal(1, PropellerDraws(painted, motion));
        }
    }

    /// <summary>An absent extraction leaves the board standing with no words rather than throwing
    /// out of a screen that exists to be shown while everything else is still loading.</summary>
    [Fact]
    public void AMissingExtractionWritesNothingRatherThanThrowing()
    {
        Assert.Empty(LoadScreens.Texts("stunt_flying", "unused", ZrdrSet.None, new Messages()));
    }

    /// <summary>A Dogfight's dialog name. It is the number the original's session setup writes for
    /// the lobby row (0x413c08), then the mode letter (0x004a201c). Above the Clouds writes 3, C1C's
    /// world number, and a chapter no row flies (C2B, Instant Action's clouds) names none.</summary>
    [Fact]
    public void ADogfightNamesItsDialogByTheOriginalsEnvironmentNumberAndModeLetter()
    {
        Assert.Equal(
            new[] { 3, 6, 4, 8, 1, 2, 7 },
            Enumerable.Range(0, UI.Menu.DogfightLobby.EnvironmentCount)
                .Select(UI.Menu.DogfightLobby.EnvironmentNumber));
        Assert.Equal(
            new[] { 'd', 't', 'c', 'z', 'd', 'd' },
            new[] { 1, 2, 3, 4, 0, 5 }.Select(LoadScreens.MultiplayerLetter));
        Assert.Equal("loading_m3d", LoadScreens.MultiplayerKey("C1C", Spec.DogfightMissionType.Deathmatch, false));
        Assert.Equal("loading_m6t", LoadScreens.MultiplayerKey("c3", Spec.DogfightMissionType.Deathmatch, true));
        Assert.Equal("loading_m4c", LoadScreens.MultiplayerKey("C2", Spec.DogfightMissionType.CaptureTheFlag, true));
        Assert.Equal("loading_m7z", LoadScreens.MultiplayerKey("C4", Spec.DogfightMissionType.ZeppelinVsZeppelin, true));
        Assert.Null(LoadScreens.MultiplayerKey("C2B", Spec.DogfightMissionType.Deathmatch, false));
    }

    /// <summary>Every dialog a lobby launch can name is in <c>Loading.zrd</c>, so no Dogfight falls
    /// back to the bare heading. That is seven environments by four modes, less the two rows Capture
    /// the Flag greys out.</summary>
    [ExtractedDataFact]
    public void EveryLobbyLaunchFindsItsOwnBriefing()
    {
        int boards = 0;
        for (int environment = 0; environment < UI.Menu.DogfightLobby.EnvironmentCount; environment++)
        {
            string chapter = UI.Menu.DogfightLobby.ChapterOf(environment);
            foreach (var (type, teamed) in new[]
            {
                (Spec.DogfightMissionType.Deathmatch, false), (Spec.DogfightMissionType.Deathmatch, true), (Spec.DogfightMissionType.CaptureTheFlag, true), (Spec.DogfightMissionType.ZeppelinVsZeppelin, true),
            })
            {
                if (!UI.Menu.DogfightLobby.Offers(type, environment))
                {
                    continue;
                }

                var board = Briefing(LoadScreens.MultiplayerKey(chapter, type, teamed)!);
                Assert.Equal("loadframempt", board.Pictures[0].Art.Name);
                Assert.True(board.Lines.Count >= 8, $"{chapter} writes {board.Lines.Count} texts");
                Assert.All(board.Lines, l => Assert.DoesNotContain("MSG_", l.Text));
                boards++;
            }
        }

        Assert.Equal(26, boards);
    }

    /// <summary>The Deathmatch briefing writes its heading, blurb, column heads and instructions. The
    /// two point rows the shipped text prints stand beside them, over its own three photographs.
    /// </summary>
    [ExtractedDataFact]
    public void TheDeathmatchBriefingWritesItsPointsBesideItsInstructions()
    {
        var board = Briefing("loading_m6d");

        Assert.Equal("DEATHMATCH", board.Lines[0].Text);
        Assert.Equal((60f, 35f), (board.Lines[0].X, board.Lines[0].Y));
        Assert.Equal(("POINTS", "INSTRUCTIONS"), (board.Lines[2].Text, board.Lines[3].Text));
        Assert.Equal(
            new[] { ("2", 280f, 135f), ("-2", 280f, 215f) },
            PointRows(board));
        Assert.Equal(
            new[] { ("MP-shotdown", 147f, 147f), ("MP-crash", 147f, 257f), ("mp-dangerzone2", 147f, 377f) },
            board.Pictures.Where(p => p.Art.Name.StartsWith("MP-") || p.Art.Name.StartsWith("mp-"))
                .Select(p => (p.Art.Name, p.X, p.Y)));
        Assert.Equal((564f, 546f), At(board, "prog_blk"));
    }

    /// <summary>Each mode's own rows and photographs: team Deathmatch's, Capture the Flag's four point
    /// rows beside its six instructions, and Zeppelin vs Zeppelin's three.</summary>
    [ExtractedDataFact]
    public void EachModesBriefingWritesItsOwnPointRows()
    {
        var team = Briefing("loading_m1t");
        var ctf = Briefing("loading_m1c");
        var zvz = Briefing("loading_m3z");

        Assert.Equal("TEAM DEATHMATCH", team.Lines[0].Text);
        Assert.Equal(new[] { "2", "-2" }, PointRows(team).Select(r => r.Text));
        Assert.Equal("CAPTURE THE FLAG", ctf.Lines[0].Text);
        Assert.Equal(
            new[] { ("10", 280f, 215f), ("8", 280f, 365f), ("2", 280f, 445f), ("-2", 280f, 525f) },
            PointRows(ctf));
        Assert.Contains(ctf.Pictures, p => p.Art.Name == "MP-flagcapture");
        Assert.Equal("ZEPPELIN vs. ZEPPELIN", zvz.Lines[0].Text);
        Assert.Equal(new[] { "10", "2", "-2" }, PointRows(zvz).Select(r => r.Text));
        Assert.Contains(zvz.Pictures, p => p.Art.Name == "MP-gasbag");
    }

    /// <summary>A briefing under a build draws one propeller at every frame, as the blackboard does.
    /// The pumped board leaves the script's cycle out, and the still one keeps its first frame.
    /// </summary>
    [ExtractedDataFact]
    public void TheBriefingDrawsOnePropellerWhetherPumpedOrStill()
    {
        var motion = LoadScreens.MotionFor(false, null);
        var pumped = LoadScreens.For(
            false, "DOGFIGHT", null, Zrdr(), MessagesPath(), pumped: true, briefing: "loading_m1d");
        var still = Briefing("loading_m1d");

        Assert.Equal(1, PropellerDraws(still, motion));
        Assert.Equal((506f, 549f), At(still, "prp0"));
        Assert.Equal(0, PropellerDraws(pumped, motion));
        var painted = LoadScreens.Painted(pumped, motion, 236f, 12f, 0.5f, 3);
        Assert.Equal(1, PropellerDraws(painted, motion));
    }

    /// <summary>A key the file does not carry keeps the heading rather than drawing the file's bare
    /// default frame.</summary>
    [ExtractedDataFact]
    public void AnUnknownBriefingKeepsTheHeading()
    {
        var board = LoadScreens.For(false, "DOGFIGHT", null, Zrdr(), MessagesPath(), briefing: "loading_m9d");

        Assert.Equal("DOGFIGHT", Assert.Single(board.Lines).Text);
        Assert.Equal("loadframempt2", board.Pictures[0].Art.Name);
    }

    /// <summary>On a multiplayer board an unwrapped body row takes the dialog's widest body wrap.
    /// Each column's lowest row keeps its point and is boxed to the room above the furniture.</summary>
    [Fact]
    public void ALowestRowWithRoomKeepsItsPointAndIsBoxedToTheFurniture()
    {
        var set = LoadScreens.OnBoard(Rows(), 546f);

        Assert.Equal(new[] { 0f, 0f, 400f, 400f, 400f, 400f }, set.Select(l => l.Width));
        Assert.Equal(new[] { 35f, 525f, 445f, 445f, 525f, 525f }, set.Select(l => l.Y));
        Assert.Equal(new[] { 0f, 0f, 0f, 0f, 21f, 21f }, set.Select(l => l.Height));
    }

    /// <summary>A lowest row whose first line is under the furniture stacks a pitch under the next
    /// row up in its own column. That row rises half a pitch to leave a gap. A title at the same
    /// height stays where it is.</summary>
    [Fact]
    public void ARowUnderTheFurnitureStacksUnderTheRowAboveInItsColumn()
    {
        var set = LoadScreens.OnBoard(Rows(), 510f);

        Assert.Equal(new[] { 35f, 525f, 438f, 438f, 458f, 458f }, set.Select(l => l.Y));
        Assert.Equal(52f, set[4].Height);
    }

    // A heading, a title level with the last row, then two rows of an instruction beside its
    // points. The last row authors no wrap.
    private static BoardLine[] Rows() => new[]
    {
        new BoardLine("HEAD", 60f, 35f, 0f, 17f, BoardInk.Heading),
        new BoardLine("TITLE", 600f, 525f, 0f, 17f, BoardInk.Heading),
        new BoardLine("row five", 360f, 445f, 400f, 13f, BoardInk.Row, Leading: 13f),
        new BoardLine("2", 280f, 445f, 0f, 13f, BoardInk.Row, Leading: 13f),
        new BoardLine("row six", 360f, 525f, 0f, 13f, BoardInk.Row, Leading: 13f),
        new BoardLine("-2", 280f, 525f, 0f, 13f, BoardInk.Row, Leading: 13f),
    };

    private static ComposedBoard Briefing(string key) =>
        LoadScreens.For(false, "DOGFIGHT", null, Zrdr(), MessagesPath(), briefing: key);

    // The point column: every text the dialog places at x 280.
    private static (string Text, float X, float Y)[] PointRows(ComposedBoard board) =>
        board.Lines.Where(l => l.X == 280f).Select(l => (l.Text, l.X, l.Y)).ToArray();

    private static System.Collections.Generic.IReadOnlyList<BoardLine> Texts(string missionType) =>
        LoadScreens.Texts(missionType, "unused", Zrdr(), MessagesPath());

    // C3/M01, the mission the reference still frames, whose dialog key is loading_c61.
    private static LoadSheet Filmed() =>
        LoadSheet.Load(
            Zrdr(), MessagesPath(),
            TestZrdr.Mission("C3", "M01"),
            "loading_c61", "ms_p_initialpinup1")!;

    // Every picture on the board, still layers and overlays alike, that is one of the cycle's
    // frames: how many propellers a watcher sees.
    private static int PropellerDraws(ComposedBoard board, LoadMotion motion) =>
        board.Backdrop.Concat(board.Pictures)
            .Concat(board.Overlays.SelectMany(o => o.Pictures))
            .Count(p => motion.Propeller.Contains(p.Art.Name));

    private static BoardPicture Picture(ComposedBoard board, string name) =>
        Assert.Single(board.Pictures.Where(p => p.Art.Name == name));

    private static (float X, float Y) At(ComposedBoard board, string name)
    {
        var picture = Picture(board, name);
        return (picture.X, picture.Y);
    }

    private static ZrdrSet Zrdr() => TestZrdr.Root;

    private static Messages MessagesPath() =>
        Messages.FromExtracted(Path.Combine(TestData.ExtractedRoot!, "messages.json"));
}
