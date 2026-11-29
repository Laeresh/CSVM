using System;
using System.Collections.Generic;
using CSVM.Display;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// A clipboard in a sortie step's document column: the board, a sheet over a second, the clip and plaques under the
/// board. It holds the sheet showing, the top sheet by default. A press lifts it
/// to another for a subject, such as a seat, and a pick or Back drops it again. A lifted sheet's list scrolls in
/// <see cref="List"/>. The flight check's roster is the first; the debrief's report copies it.
/// </summary>
/// <typeparam name="TSheet">The page's sheets, its default the top sheet.</typeparam>
internal sealed class CareerClipboard<TSheet>
    where TSheet : struct, Enum
{
    /// <summary>A sheet's writing inset from its edges.</summary>
    public const float Inset = 14f;

    // The frames round the board's, the sheet's and the clip's bodies. Then the sheet's and the clip's bodies on the
    // board's frame, and the board body's height (slots.json).
    private const float BoardMargin = 20f;
    private const float SheetMargin = 4f;
    private const float ClipMargin = 6f;
    private const float SheetOnBoardX = 30f;
    private const float SheetOnBoardY = 45f;
    private const float ClipOnBoardX = 167.3f;
    private const float ClipOnBoardY = 11.7f;
    private const float BoardHeight = 477f;

    // The sheet beneath peeks out by this much at the top sheet's right and foot.
    private const float Beneath = 3f;

    private readonly string _listKey;

    /// <summary>A clipboard whose lifted sheets' lists are keyed <paramref name="listKey"/>.</summary>
    public CareerClipboard(string listKey)
    {
        _listKey = listKey ?? throw new ArgumentNullException(nameof(listKey));
        List = NewList();
    }

    /// <summary>The top sheet's body on the board, in the document column.</summary>
    public static (float X, float Y, float Width, float Height) Sheet { get; } =
        (CareerSortiePage.Document.X - BoardMargin + SheetOnBoardX, CareerSortiePage.Document.Y - BoardMargin + SheetOnBoardY, 383.3f, 441.7f);

    /// <summary>Where a sheet's writing runs: its body less <see cref="Inset"/> each side.</summary>
    public static float WritingX => Sheet.X + Inset;

    public static float WritingWidth => Sheet.Width - (2f * Inset);

    /// <summary>A lifted sheet's list: entries from under its heading to above its foot line.</summary>
    public static float ListTop => Sheet.Y + 40f;

    public static float ListFoot => Sheet.Y + Sheet.Height - 26f;

    /// <summary>The sheet showing; the default is the top sheet.</summary>
    public TSheet Showing { get; private set; }

    /// <summary>Whom the lifted sheet is for, such as a seat.</summary>
    public int Subject { get; private set; }

    /// <summary>Whether a sheet beneath the top one shows.</summary>
    public bool Lifted => !EqualityComparer<TSheet>.Default.Equals(Showing, default);

    /// <summary>The lifted sheet's list, at its top on each lift.</summary>
    public CareerLogbookChrome.Scroll List { get; private set; }

    /// <summary>Plaque <paramref name="slot"/> of <paramref name="count"/> under the board, sharing its width.</summary>
    public static OriginalRow Plaque(string key, string label, int slot, int count, bool enabled)
    {
        var doc = CareerSortiePage.Document;
        float width = (doc.Width - ((count - 1) * FootPlaqueGap)) / count;
        return new OriginalRow(key, label, OriginalRowKind.TextButton, doc.X + (slot * (width + FootPlaqueGap)), doc.Y + BoardHeight + 12f,
            width, FootPlaqueHeight, enabled, 0, null);
    }

    /// <summary>A sheet's heading across its top, with its count against the right.</summary>
    public static void Heading(BoardLayers layers, string heading, string count)
    {
        ArgumentNullException.ThrowIfNull(layers);
        float y = Sheet.Y + 12f;
        Write(layers, heading, WritingX, y, WritingWidth - 110f, RowSize, bold: true);
        layers.Lines.Add(new BoardLine(count, WritingX, y + 2f, WritingWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Faded));
    }

    /// <summary>Lifts the top sheet to <paramref name="sheet"/> for <paramref name="subject"/>.</summary>
    public void Lift(TSheet sheet, int subject)
    {
        (Showing, Subject) = (sheet, subject);
        List = NewList();
    }

    /// <summary>Drops a lifted sheet back, the top sheet showing.</summary>
    public void Drop() => Showing = default;

    /// <summary>Lays the board, the sheet beneath and the showing sheet in the <paramref name="sheetSlot"/> art, then the
    /// clip, as one page of <paramref name="layers"/>. Answers the layers for the sheet's writing, which the caller lays
    /// over it with <see cref="BoardLayers.AddPage"/>, so its fills draw over the paper.</summary>
    public BoardLayers Compose(BoardLayers layers, string sheetSlot = "sheet_blank")
    {
        ArgumentNullException.ThrowIfNull(layers);
        var doc = CareerSortiePage.Document;
        float sheetX = Sheet.X - SheetMargin, sheetY = Sheet.Y - SheetMargin;
        var board = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        board.Pictures.Add(Picture("clipboard", doc.X - BoardMargin, doc.Y - BoardMargin, 443f, 517f));
        board.Pictures.Add(Picture("sheet_blank", sheetX + Beneath, sheetY + Beneath, 392f, 450f));
        board.Pictures.Add(Picture(sheetSlot, sheetX, sheetY, 392f, 450f));
        board.Pictures.Add(Picture("clipboard_clip", doc.X - BoardMargin + ClipOnBoardX - ClipMargin, doc.Y - BoardMargin + ClipOnBoardY - ClipMargin, 120f, 50f));
        layers.AddPage(board, 0f);
        return new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
    }

    private CareerLogbookChrome.Scroll NewList() => new(_listKey, WritingX, WritingWidth, ListTop, ListFoot);
}
