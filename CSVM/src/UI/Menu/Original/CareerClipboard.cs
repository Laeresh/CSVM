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

    // The sheet_flip strip's frame and the top sheet's body on it (slots.json): wide for the turning sheet's nearness, cut at the rail.
    private const float FlipWidth = 457f;
    private const float FlipHeight = 481f;
    private const float FlipSheetX = 37f;
    private const float FlipSheetY = 34f;

    // The flip's frames that lie within about 20 degrees of flat (logbook_scene.py's posing: frame 8 at 17 degrees, 9 at 24).
    private const int FlatFrames = 9;

    private readonly string _listKey;
    private readonly CareerLogbookChrome _chrome;
    private readonly LogbookMotion _motion;

    // The art of the sheet last lifted to, which a sheet laid back turns down over.
    private string _under = "sheet_blank";

    // The writing last laid, and the one the sheet showing before a flip carried, which keeps showing until covered.
    private BoardLayers? _writing;
    private BoardLayers? _leaving;

    /// <summary>A clipboard whose lifted sheets' lists are keyed <paramref name="listKey"/>, its sheets flipping on <paramref name="chrome"/>'s motion.</summary>
    public CareerClipboard(string listKey, CareerLogbookChrome chrome)
    {
        _listKey = listKey ?? throw new ArgumentNullException(nameof(listKey));
        _chrome = chrome ?? throw new ArgumentNullException(nameof(chrome));
        _motion = chrome.Motion;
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

    /// <summary>The board, the sheet beneath, the top sheet in the <paramref name="sheetSlot"/> art and the clip, as one page of
    /// <paramref name="layers"/>. No sheet is held: a still clipboard, as the scenario editor lays one.</summary>
    public static void LayBoard(BoardLayers layers, string sheetSlot = "sheet_blank")
    {
        ArgumentNullException.ThrowIfNull(layers);
        float sheetX = Sheet.X - SheetMargin, sheetY = Sheet.Y - SheetMargin;
        var board = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        board.Pictures.Add(Picture("clipboard", CareerSortiePage.Document.X - BoardMargin, CareerSortiePage.Document.Y - BoardMargin, 443f, 517f));
        board.Pictures.Add(Picture("sheet_blank", sheetX + Beneath, sheetY + Beneath, 392f, 450f));
        board.Pictures.Add(Picture(sheetSlot, sheetX, sheetY, 392f, 450f));
        board.Pictures.Add(Clip());
        layers.AddPage(board, 0f);
    }

    /// <summary>Lifts the top sheet to <paramref name="sheet"/> for <paramref name="subject"/>: the top sheet turns up over the clip.</summary>
    public void Lift(TSheet sheet, int subject)
    {
        if (!Lifted)
        {
            _leaving = _writing;
            _motion.Arrive(LogbookArrival.Flip);
        }

        (Showing, Subject) = (sheet, subject);
        List = NewList();
    }

    /// <summary>Drops a lifted sheet back, the top sheet showing: it turns down over the lifted one.</summary>
    public void Drop()
    {
        if (Lifted)
        {
            _leaving = _writing;
            _motion.Arrive(LogbookArrival.Flip, backward: true);
        }

        Showing = default;
    }

    /// <summary>Shows <paramref name="sheet"/> as a screen of its own does, with no motion of its own: the router's arrival flips it.</summary>
    public void Show(TSheet sheet)
    {
        if (!EqualityComparer<TSheet>.Default.Equals(Showing, sheet))
        {
            (_leaving, Showing) = (_writing, sheet);
        }
    }

    /// <summary>Lays the board, the sheet beneath and the showing sheet in the <paramref name="sheetSlot"/> art, then the
    /// clip, as one page of <paramref name="layers"/>. Answers the layers for the sheet's writing, which the caller lays
    /// over it with <see cref="BoardLayers.AddPage"/>, so its fills draw over the paper.</summary>
    public BoardLayers Compose(BoardLayers layers, string sheetSlot = "sheet_blank")
    {
        LayBoard(layers, sheetSlot);
        _under = Lifted ? sheetSlot : _under;
        return new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
    }

    /// <summary>Lays the sheet's writing over <see cref="Compose"/>'s board, then the top sheet where a flip or a lifted sheet puts
    /// it, and the clip over it. A lifted sheet's top sheet lies turned up over the clip, under the clip, its back showing. Turning
    /// up, it uncovers the writing under it as it goes. Turning down, it covers the lifted sheet's writing as it goes, and the top
    /// sheet's writing appears as it lands. No writing rides the turning sheet.</summary>
    public void Lay(BoardLayers layers, BoardLayers writing)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(writing);
        layers.AddPage(writing, 0f);
        _writing = writing;
        // The pose in the strip's own order: -1 flat on the sheet under it, the last frame turned up over the clip.
        int? frame = _motion.Strip(LogbookArrival.Flip, 0d, LogbookMotion.FlipTime, LogbookMotion.FlipFrames);
        if (frame == null && !Lifted)
        {
            return;
        }

        int pose = frame ?? LogbookMotion.FlipFrames;
        bool back = frame != null && _motion.Backward;
        float sheetX = Sheet.X - SheetMargin, sheetY = Sheet.Y - SheetMargin;
        if (back ? pose >= 0 : pose < 0)
        {
            var under = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
            // The sheet the flip leaves keeps its writing until the top sheet covers it. That is the top one before it turns up,
            // or the lifted one while the top one turns down over it.
            under.Pictures.Add(Picture(back ? _under : "sheet_blank", sheetX, sheetY, 392f, 450f));
            if (_leaving != null)
            {
                under.AddPage(Part(_leaving, Sheet), 0f);
            }

            layers.AddPage(under, 0f);
        }

        var cover = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };

        // Every clipboard's top sheet is plain paper, the strip's; flat it is the board's own sheet.
        if (pose >= 0)
        {
            cover.Pictures.Add(Picture("sheet_flip", Sheet.X - FlipSheetX, Sheet.Y - FlipSheetY, FlipWidth, FlipHeight, pose, scale: 1f));
        }

        // While the top sheet still lies nearly flat its own writing rides it: the leaving one's turning up, the arriving one's landing.
        if (frame != null && pose is >= 0 and < FlatFrames && (back ? writing : _leaving) is { } own)
        {
            cover.AddPage(Part(own, Sheet), 0f);
        }

        var clip = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        clip.Pictures.Add(Clip());
        layers.AddPage(cover, 0f);
        layers.AddPage(clip, 0f);
    }

    private static BoardPicture Clip()
    {
        var doc = CareerSortiePage.Document;
        return Picture("clipboard_clip", doc.X - BoardMargin + ClipOnBoardX - ClipMargin, doc.Y - BoardMargin + ClipOnBoardY - ClipMargin, 120f, 50f);
    }

    private CareerLogbookChrome.Scroll NewList() => new(_chrome, _listKey, WritingX, WritingWidth, ListTop, ListFoot);
}
