using System;
using System.Globalization;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook chrome every 16:9 career screen draws with, beside the scrapbook's
/// <see cref="CareerChrome"/>. It holds the wide layout: the table, the brass tab rail with the gang,
/// the day and the cash, and the open log's two pages. Placement is the prototype's design D at
/// 1/1.2 (<c>analysis/career-ui-prototype/index.html</c>); the art is <c>data/logbook/</c>'s, drawn
/// at half its pixel size (<c>slots.json</c>).
/// </summary>
internal sealed class CareerLogbookChrome
{
    /// <summary>The rail's height over the table, where the veil under an open log starts.</summary>
    internal const float RailHeight = 48f;

    /// <summary>The ten tab plates: the first's left edge, the pitch, the top and the size.</summary>
    internal const float TabX = 148.5f;
    internal const float TabPitch = 73.5f;
    internal const float TabY = 7.5f;
    internal const float TabWidth = 71f;
    internal const float TabHeight = 38f;

    /// <summary>The open log's leather, both halves, which its pages and a cover row lie on.</summary>
    internal const float LogX = 124.5f;
    internal const float LogY = 79f;
    internal const float LogHalf = 409f;
    internal const float LogHeight = 494f;

    /// <summary>The open log's two pages, which every spread lays its text and plaques out in.</summary>
    internal const float LeftPageX = LogX + 17f;
    internal const float RightPageX = LogX + LogHalf;
    internal const float PageY = LogY + 16f;
    internal const float PageWidth = 392f;
    internal const float PageHeight = 462f;

    private const string Art = "res://data/logbook/";

    // A slot's file holds it at twice its authored size (slots.json's scale).
    private const float ArtScale = 2f;

    // A log board's frame reaches this far round its leather for the drop shadow (slots.json body).
    private const float BoardMargin = 42f;

    // The rail's gang and cash panes, inset as the prototype's padding.
    private const float GangX = 10f;
    private const float CashRight = 1057f;
    private const float OdoWidth = 150f;

    private static readonly BoardTint Brass = new(240, 216, 144);
    private static readonly BoardTint RailText = new(201, 192, 168);
    private static readonly BoardTint TabOff = new(217, 203, 164);
    private static readonly BoardTint TabOn = new(32, 23, 10);
    private static readonly BoardTint Odometer = new(243, 234, 210);

    /// <summary>The chrome over <paramref name="host"/>.</summary>
    public CareerLogbookChrome(IOriginalScreenHost host) => Host = host ?? throw new ArgumentNullException(nameof(host));

    /// <summary>The shell the pages draw over and call back into.</summary>
    public IOriginalScreenHost Host { get; }

    /// <summary>A tab plate's row rectangle on the rail.</summary>
    public static OriginalRow TabRow(string key, string label, int tab) =>
        new(key, label, OriginalRowKind.TextButton, TabX + (tab * TabPitch), TabY, TabWidth, TabHeight, true, 0, null);

    /// <summary>The table under everything, then the rail with the gang, its day and its cash.</summary>
    public static void ComposeTable(CareerState? state, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        layers.Backdrop.Add(Picture("table", 0f, 0f, BoardFit.WideWidth, BoardFit.AuthoredHeight));
        layers.Pictures.Add(Picture("rail", 0f, 0f, BoardFit.WideWidth, 49f));
        if (state == null)
        {
            return;
        }

        float body = ChromeType.Size(ChromeSize.Caption);
        float small = ChromeType.Size(ChromeSize.Note);
        layers.Lines.Add(new BoardLine(state.Name.ToUpperInvariant(), GangX, 8f, 142f - (2f * GangX), body, BoardInk.Row,
            Bold: true, Colour: Brass)
        { Marquee = true });
        layers.Lines.Add(new BoardLine(
            string.Format(CultureInfo.InvariantCulture, "Day {0}, week {1}", state.Day, (state.Day / CareerTunes.DaysPerWeek) + 1),
            GangX, 27f, 142f - (2f * GangX), small, BoardInk.Row, Colour: RailText));
        float odo = ChromeType.Size(ChromeSize.Body);
        layers.Fills.Add(new BoardFill(CashRight - OdoWidth, 12f, OdoWidth, 24f, 11, 11, 11));
        layers.Fills.Add(new BoardFill(CashRight - OdoWidth, 12f, OdoWidth, 24f, 90, 74, 42, Border: true));
        layers.Lines.Add(new BoardLine(state.Finished ? CareerFeature.Over : CareerWords.Money(state.Ledger.Cash),
            CashRight - OdoWidth, BoardLine.InkCentredTop(12f, 24f, odo), OdoWidth - 6f, odo, BoardInk.Row,
            Justify: BoardJustify.Right, Bold: true, Colour: Odometer));
    }

    /// <summary>The open log into a page's own layers. A veil darkens the table below the rail, and the
    /// leather's two halves carry the two blank pages.</summary>
    public static void ComposeLog(BoardLayers log)
    {
        ArgumentNullException.ThrowIfNull(log);
        log.Fills.Add(new BoardFill(0f, RailHeight, BoardFit.WideWidth, BoardFit.AuthoredHeight - RailHeight, 26, 15, 8, 0.5f));
        log.Pictures.Add(Picture("log_board_left", LogX - BoardMargin, LogY - BoardMargin, 493f, 578f));
        log.Pictures.Add(Picture("log_board_right", RightPageX - BoardMargin, LogY - BoardMargin, 493f, 578f));
        log.Pictures.Add(Picture("page_left", LeftPageX, PageY, PageWidth, PageHeight));
        log.Pictures.Add(Picture("page_right", RightPageX, PageY, PageWidth, PageHeight));
    }

    /// <summary>The row a page lists over the open log, so no press reaches the table under it.</summary>
    public static OriginalRow LogCover(string key) => OriginalRow.Cover(key, LogX, LogY, 2f * LogHalf, LogHeight);

    /// <summary>A tab plate, on while its tab is the screen showing, with its word and the focus mark.</summary>
    public void ComposeTab(OriginalRow row, bool on, bool focused, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        layers.Pictures.Add(Picture("tab_plate", row.X, row.Y, row.Width, row.Height, frame: on ? 1 : 0));
        float size = ChromeType.Size(ChromeSize.Note);
        layers.Lines.Add(new BoardLine(row.Label, row.X, BoardLine.InkCentredTop(row.Y, row.Height, size), row.Width, size, BoardInk.Row,
            Justify: BoardJustify.Center, Bold: true, Colour: on ? TabOn : TabOff));
        if (focused)
        {
            layers.Fills.Add(Host.FocusMark(row));
        }
    }

    /// <summary>One frame of a logbook slot at its authored size. A slot's frames run left to right,
    /// where a board's strip stacks them, so a frame is a crop of the file.</summary>
    private static BoardPicture Picture(string slot, float x, float y, float width, float height, int frame = 0) =>
        new(new BoardArt(BoardArtLibrary.Loose, Art + slot + ".png.bin"), x, y, Width: width, Height: height,
            Crop: new BoardCrop(frame * width * ArtScale, 0f, width * ArtScale, height * ArtScale));
}
