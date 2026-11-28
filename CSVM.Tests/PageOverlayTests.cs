using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Display;
using CSVM.UI.Boards;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>A page laid over a screen (<see cref="BoardLayers.AddPage"/>) draws over every layer of
/// the screen, text included. A dialog draws over the page, and a press on it reaches no row under it.
/// </summary>
public class PageOverlayTests
{
    private static readonly BoardLine[] NoLines = Array.Empty<BoardLine>();
    private static readonly BoardPicture[] NoPictures = Array.Empty<BoardPicture>();

    [Fact]
    public void ABoardWithoutAPageDrawsInItsLayerOrderThenItsOverlays()
    {
        var backdrop = new BoardPicture(new BoardArt(BoardArtLibrary.Ui, "back"), 0, 0);
        var fill = new BoardFill(0, 0, 1, 1, 0, 0, 0);
        var picture = new BoardPicture(new BoardArt(BoardArtLibrary.Ui, "pic"), 0, 0);
        var stroke = new BoardStroke(0, 0, 1, 1, 0, 0, 0);
        var line = new BoardLine("line", 0, 0, 10, 12, BoardInk.Row);
        var note = new BoardNote(new[] { "entry" }, 0, 0, 10, 10, 0, 12, BoardInk.Row);
        var plaque = new BoardPlaque(new BoardArt(BoardArtLibrary.Ui, "plaque", 4), 0, 0, 0, 1, "P", BoardInk.LabelNormal);
        var listFill = new BoardFill(1, 1, 1, 1, 0, 0, 0);
        var listLine = new BoardLine("list", 0, 0, 10, 12, BoardInk.Row);
        var dialogPicture = new BoardPicture(new BoardArt(BoardArtLibrary.Ui, "dialog"), 0, 0);
        var board = new ComposedBoard(new[] { picture }, new[] { stroke }, new[] { line }, new[] { plaque }, new[] { note },
            new[] { backdrop }, new[] { fill },
            new[] { new BoardPanel(new[] { listFill }, NoPictures, new[] { listLine }), new BoardPanel(Array.Empty<BoardFill>(), new[] { dialogPicture }, NoLines) });

        Assert.Equal(
            new object[] { backdrop, fill, picture, stroke, line, note, plaque, listFill, listLine, dialogPicture },
            board.InDrawOrder().ToArray());
    }

    [Fact]
    public void TheLogDrawsOverEveryNoteAndTheDialogOverTheLog()
    {
        var plaque = new BoardArt(BoardArtLibrary.Ui, "plaque", 4);
        var shapes = PageOverlayProbe.Compose(plaque).InDrawOrder().ToList();
        int logPaper = shapes.FindIndex(s => s is BoardFill f && f.X == PageOverlayProbe.LogX && f.Y == PageOverlayProbe.LogY);
        int pageTitle = shapes.FindIndex(s => s is BoardLine l && l.Text == PageOverlayProbe.PageTitle);
        int dialog = shapes.FindIndex(s => s is BoardLine l && l.Text == PageOverlayProbe.DialogText);

        // Every shape of the screen draws before the log's paper: its text, notes and plaques.
        Assert.True(shapes.FindIndex(s => s is BoardLine l && l.Text == PageOverlayProbe.HiddenTitle) < logPaper);
        Assert.True(shapes.FindLastIndex(s => s is BoardNote n && n.Entries[0].StartsWith("This note", StringComparison.Ordinal)) < logPaper);
        Assert.True(shapes.FindLastIndex(s => s is BoardPlaque p && p.Label == "NOTE") < logPaper);
        Assert.True(logPaper < pageTitle);
        Assert.True(shapes.FindIndex(s => s is BoardPlaque p && p.Label == "ON THE PAGE") > logPaper);
        Assert.True(pageTitle < dialog);
        Assert.Equal(BoardFit.WideWidth, PageOverlayProbe.Compose(null).AuthoredWidth);
    }

    [Fact]
    public void AddPageDimsTheScreenThenLaysThePageThenItsOwnOverlays()
    {
        var screen = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        var page = new BoardLayers();
        var paper = new BoardPicture(new BoardArt(BoardArtLibrary.Ui, "paper"), 0, 0);
        var plaque = new BoardPlaque(new BoardArt(BoardArtLibrary.Ui, "plaque", 4), 0, 0, 0, 1, "P", BoardInk.LabelNormal);
        page.Backdrop.Add(paper);
        page.Plaques.Add(plaque);
        var list = new BoardPanel(Array.Empty<BoardFill>(), NoPictures, NoLines);
        page.Overlays.Add(list);

        screen.AddPage(page, 0.5f);

        Assert.Equal(3, screen.Overlays.Count);
        var dim = Assert.Single(screen.Overlays[0].Fills);
        Assert.Equal((0f, 0f, (float)BoardFit.WideWidth, (float)BoardFit.AuthoredHeight, 0.5f), (dim.X, dim.Y, dim.Width, dim.Height, dim.Opacity));
        Assert.Equal(new object[] { paper, plaque }, screen.Overlays[1].InDrawOrder().ToArray());
        Assert.Same(list, screen.Overlays[2]);

        var undimmed = new BoardLayers();
        undimmed.AddPage(new BoardLayers(), 0f);
        Assert.Single(undimmed.Overlays);
    }

    [Fact]
    public void APressOnTheLogReachesNoNoteUnderIt()
    {
        IReadOnlyList<OriginalRow> rows = PageOverlayProbe.Rows();
        int Hit(float x, float y) => OriginalRow.HitTest(rows, x, y);
        int Key(string key) => rows.ToList().FindIndex(r => r.Key == key);

        // The note across the log's left edge answers on its own side and not under the log.
        Assert.Equal(Key("note2"), Hit(150, 400));
        Assert.Equal(-1, Hit(300, 400));

        // The note wholly under the log never answers; the log's own plaque does.
        Assert.Equal(-1, Hit(500, 300));
        Assert.Equal(Key("page"), Hit(PageOverlayProbe.LogX + 320, PageOverlayProbe.LogY + 430));

        // The notes at the log's sides answer as before, and bare table is nobody's.
        Assert.Equal(Key("note0"), Hit(100, 150));
        Assert.Equal(Key("note3"), Hit(900, 150));
        Assert.Equal(-1, Hit(5, 5));
    }
}
