using System.Collections.Generic;
using CSVM.Display;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>The test board of <c>--debug-page-overlay</c>. Paper notes with text lie on a wide
/// table, an open log is laid over them (<see cref="BoardLayers.AddPage"/>), a dialog over both. Its
/// rows cover the log. No screen draws it; it shows the mechanism before a career page uses it.</summary>
internal static class PageOverlayProbe
{
    /// <summary>The open log's area, between the notes at its sides.</summary>
    internal const float LogX = 233f, LogY = 60f, LogWidth = 600f, LogHeight = 480f;

    /// <summary>The words of the note wholly under the log, which must not show.</summary>
    internal const string HiddenTitle = "UNDER THE LOG";

    /// <summary>The dialog's words, over the log.</summary>
    internal const string DialogText = "A DIALOG OVER BOTH";

    /// <summary>The heading of the log's left page.</summary>
    internal const string PageTitle = "THE LOG, LEFT PAGE";

    private const float PlaqueWidth = 162f, PlaqueHeight = 28f;

    // The notes: two at each side of the log, one wholly under it and one across its left edge.
    private static readonly (float X, float Y, float W, float H, string Title)[] Notes =
    {
        (24f, 90f, 190f, 200f, "STANDING ORDERS"),
        (360f, 200f, 300f, 200f, HiddenTitle),
        (130f, 330f, 220f, 200f, "HALF UNDER"),
        (853f, 90f, 190f, 200f, "FIGURES"),
        (853f, 330f, 190f, 200f, "THE WEEK"),
    };

    /// <summary>The board, its plaques drawn from <paramref name="plaque"/> where there is one.</summary>
    internal static ComposedBoard Compose(BoardArt? plaque)
    {
        var layers = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        layers.Fills.Add(new BoardFill(0, 0, BoardFit.WideWidth, BoardFit.AuthoredHeight, 70, 52, 36));
        foreach (var (x, y, w, h, title) in Notes)
        {
            layers.Fills.Add(new BoardFill(x, y, w, h, 226, 214, 180));
            layers.Lines.Add(new BoardLine(title, x + 10, y + 10, w - 20, 16f, BoardInk.Heading));
            layers.Notes.Add(new BoardNote(
                new[] { "This note's text must not show through the log.", "A second entry." },
                x + 10, y + 40, w - 20, h - 90, 4f, 13f, BoardInk.Row));
            if (plaque != null)
            {
                layers.Plaques.Add(new BoardPlaque(plaque, x + 10, y + h - 40, -1, 1, "NOTE", BoardInk.LabelNormal));
            }
        }

        var page = new BoardLayers();
        page.Fills.Add(new BoardFill(LogX, LogY, LogWidth, LogHeight, 110, 40, 30));
        float half = LogWidth / 2f;
        page.Fills.Add(new BoardFill(LogX + 10, LogY + 10, half - 12, LogHeight - 20, 240, 232, 210));
        page.Fills.Add(new BoardFill(LogX + half + 2, LogY + 10, half - 12, LogHeight - 20, 240, 232, 210));
        page.Strokes.Add(new BoardStroke(LogX + half, LogY + 10, LogX + half, LogY + LogHeight - 10, 90, 70, 50));
        page.Lines.Add(new BoardLine(PageTitle, LogX + 26, LogY + 26, half - 52, 18f, BoardInk.Heading));
        page.Lines.Add(new BoardLine("THE LOG, RIGHT PAGE", LogX + half + 18, LogY + 26, half - 52, 18f, BoardInk.Heading));
        page.Notes.Add(new BoardNote(
            new[] { "The page's own text, over clean paper.", "No note's words show between these lines." },
            LogX + 26, LogY + 70, half - 52, 300f, 6f, 14f, BoardInk.Row));
        if (plaque != null)
        {
            page.Plaques.Add(new BoardPlaque(plaque, LogX + half + 18, LogY + LogHeight - 60, -1, 1, "ON THE PAGE", BoardInk.LabelNormal));
        }

        layers.AddPage(page, 0.6f);
        layers.Overlays.Add(new BoardPanel(
            new[] { new BoardFill(383, 250, 300, 100, 20, 20, 20), new BoardFill(386, 253, 294, 94, 60, 70, 90) },
            System.Array.Empty<BoardPicture>(),
            new[] { new BoardLine(DialogText, 393, 288, 280, 18f, BoardInk.Dialog, Justify: BoardJustify.Center) }));
        return new ComposedBoard(layers.Pictures, layers.Strokes, layers.Lines, layers.Plaques, layers.Notes,
            layers.Backdrop, layers.Fills, layers.Overlays)
        {
            AuthoredWidth = layers.AuthoredWidth,
        };
    }

    /// <summary>The rows in the order a page lists them: a row per note, the log's cover, then the
    /// log's own plaque.</summary>
    internal static IReadOnlyList<OriginalRow> Rows()
    {
        var rows = new List<OriginalRow>();
        for (int i = 0; i < Notes.Length; i++)
        {
            var (x, y, w, h, title) = Notes[i];
            rows.Add(new OriginalRow("note" + i, title, OriginalRowKind.ListRow, x, y, w, h, true, 0, null));
        }

        rows.Add(OriginalRow.Cover("log", LogX, LogY, LogWidth, LogHeight));
        rows.Add(new OriginalRow("page", "ON THE PAGE", OriginalRowKind.TextButton,
            LogX + (LogWidth / 2f) + 18, LogY + LogHeight - 60, PlaqueWidth, PlaqueHeight, true, 0, null));
        return rows;
    }
}
