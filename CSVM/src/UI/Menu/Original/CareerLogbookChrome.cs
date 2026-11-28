using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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

    /// <summary>A spread's metrics, alike on every page. The writing stands inset from the paper's edges, under a
    /// heading, above the foot. They are the prototype's page padding at its 0.75 scale.</summary>
    internal const float PageInset = 24f;
    internal const float TextWidth = PageWidth - (2f * PageInset);
    internal const float HeadingTop = PageY + 18f;
    internal const float BodyTop = HeadingTop + 34f;
    internal const float PageFoot = PageY + PageHeight - 16f;

    /// <summary>The plaques along a page's foot, sharing its writing width.</summary>
    internal const float FootPlaqueHeight = 26f;
    internal const float FootPlaqueGap = 8f;

    /// <summary>A string tag's body, its eyelet at the top left.</summary>
    internal const float TagWidth = 195f;
    internal const float TagHeight = 117f;

    private const string Art = "res://data/logbook/";

    // A slot's file holds it at twice its authored size (slots.json's scale).
    private const float ArtScale = 2f;

    // A log board's frame reaches this far round its leather for the drop shadow (slots.json body).
    private const float BoardMargin = 42f;

    // The rail's gang and cash panes, inset as the prototype's padding.
    private const float GangX = 10f;
    private const float CashRight = 1057f;
    private const float OdoWidth = 150f;

    // The plaque's and the cover's frames reach this far round their bodies (slots.json body).
    private const float PlaqueMargin = 4f;
    private const float CoverMargin = 24f;

    // A focus mark clear of the plaque art over it, which the board draws above every fill.
    private const float FocusOutset = 3f;

    // The stopwatch hand's middle above its pivot: the hand's frame is 38 tall about a pivot 30 down.
    private const float HandReach = 11f;

    // A string tag's frame round its body, and its text's inset and pitch.
    private const float TagMargin = 20f;
    private const float TagPad = 6f;
    private const float TagPitch = 12f;

    // A picked row's wash over the paper, the prototype's white at 22 %.
    private const float PickedWash = 0.22f;

    private static readonly BoardTint Brass = new(240, 216, 144);
    private static readonly BoardTint RailText = new(201, 192, 168);
    private static readonly BoardTint TabOff = new(217, 203, 164);
    private static readonly BoardTint TabOn = new(32, 23, 10);
    private static readonly BoardTint Odometer = new(243, 234, 210);
    private static readonly BoardTint PlaqueInk = new(30, 34, 40);
    private static readonly BoardTint PlaqueOff = new(72, 76, 82);
    private static readonly BoardTint PlateInk = new(35, 26, 10);
    private static readonly BoardTint PlaqueOffTint = new(170, 170, 170);

    /// <summary>The chrome over <paramref name="host"/>.</summary>
    public CareerLogbookChrome(IOriginalScreenHost host) => Host = host ?? throw new ArgumentNullException(nameof(host));

    /// <summary>The shell the pages draw over and call back into.</summary>
    public IOriginalScreenHost Host { get; }

    /// <summary>The ink of the writing on the table's paper.</summary>
    internal static BoardTint Ink { get; } = new(40, 28, 20);

    /// <summary>The paler ink of a row that is off and of the lines under a row.</summary>
    internal static BoardTint Faded { get; } = new(104, 86, 64);

    /// <summary>The red ink of a refusal.</summary>
    internal static BoardTint Alarm { get; } = new(150, 32, 22);

    /// <summary>The type on a page: its heading, a row's own words, and the lines under a row.</summary>
    internal static float HeadingSize { get; } = ChromeType.Size(ChromeSize.Title);

    internal static float RowSize { get; } = ChromeType.Size(ChromeSize.Text);

    internal static float DetailSize { get; } = ChromeType.Size(ChromeSize.Caption);

    /// <summary>Where a page's writing starts: the left page's, or the right's.</summary>
    public static float TextX(bool right) => (right ? RightPageX : LeftPageX) + PageInset;

    /// <summary>A page's heading at its top.</summary>
    public static void ComposeHeading(BoardLayers layers, string text, bool right) =>
        Write(layers, text, TextX(right), HeadingTop, TextWidth, HeadingSize, bold: true);

    /// <summary>Plaque <paramref name="slot"/> of <paramref name="count"/> along a page's foot, the right page's
    /// unless <paramref name="right"/> is false.</summary>
    public static OriginalRow FootPlaque(string key, string label, int slot, int count, bool enabled, bool right = true)
    {
        float width = (TextWidth - ((count - 1) * FootPlaqueGap)) / count;
        return new OriginalRow(key, label, OriginalRowKind.TextButton, TextX(right) + (slot * (width + FootPlaqueGap)),
            PageFoot - FootPlaqueHeight, width, FootPlaqueHeight, enabled, 0, null);
    }

    /// <summary>One line in the paper's ink, kept to its width: a longer one scrolls.</summary>
    public static void Write(BoardLayers layers, string text, float x, float y, float width, float size, bool bold, BoardTint? colour = null)
    {
        ArgumentNullException.ThrowIfNull(layers);
        layers.Lines.Add(new BoardLine(text, x, y, width, size, BoardInk.Row, Bold: bold, Colour: colour ?? Ink) { Marquee = true });
    }

    /// <summary>Lines in the paper's ink as one block at one pitch, each wrapped to the width.</summary>
    public static void Block(BoardLayers layers, IEnumerable<string> lines, float x, float y, float width, float pitch)
    {
        ArgumentNullException.ThrowIfNull(layers);
        layers.Lines.Add(new BoardLine(string.Join("\n", lines), x, y, width, ChromeType.Size(ChromeSize.Note), BoardInk.Row,
            Leading: pitch, Colour: Ink));
    }

    /// <summary>A string tag whose body's top left stands at (x, y): its first line bold beside the eyelet, the
    /// rest in one block under it.</summary>
    public static void ComposeTag(BoardLayers layers, float x, float y, IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(lines);
        layers.Pictures.Add(Picture("string_tag", x - TagMargin, y - TagMargin, 235f, 157f));
        Write(layers, lines[0], x + 20f, y + TagPad, TagWidth - 26f, ChromeType.Size(ChromeSize.Body), bold: true);
        Block(layers, lines.Skip(1), x + 10f, y + TagPad + 19f, TagWidth - 16f, TagPitch);
    }

    /// <summary>A card thrown on a chart: layers turned <paramref name="degrees"/> clockwise about (x, y), its
    /// middle. Compose the card into them, then lay them with <see cref="BoardLayers.AddPage"/>, so its words turn
    /// with it. Each card keeps a fixed angle of its own.</summary>
    public static BoardLayers Card(float degrees, float x, float y) =>
        new() { AuthoredWidth = BoardFit.WideWidth, Revs = degrees / 360f, Pivot = (x, y) };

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

    /// <summary>A pocket stopwatch whose case's top left stands at (x, y), its word and figure on the face. The
    /// hand turns once for 0 to 100 and keeps turning past it; the rim's band marks each 25.</summary>
    public static void ComposeStopwatch(BoardLayers layers, string label, int value, float x, float y)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(label);
        layers.Pictures.Add(Picture("watch_case", x, y, 112f, 144f));
        float faceX = x + 21f, faceY = y + 51f;
        layers.Pictures.Add(Picture("watch_face", faceX, faceY, 70f, 70f));
        // The word between the dial's 100 and the pivot, the figure between the pivot and its 50.
        layers.Lines.Add(new BoardLine(label.ToUpperInvariant(), faceX, faceY + 20f, 70f, ChromeType.Size(ChromeSize.Readout), BoardInk.Row,
            Justify: BoardJustify.Center, Bold: true, Colour: Ink));
        layers.Lines.Add(new BoardLine(value.ToString(CultureInfo.InvariantCulture), faceX, faceY + 38f, 70f, ChromeType.Size(ChromeSize.Note),
            BoardInk.Row, Justify: BoardJustify.Center, Bold: true, Colour: Ink));

        // The view spins a picture about its middle, so the hand's middle goes where a turn about the face's
        // pivot carries it. At 0 it stands HandReach above the pivot; y runs down, so the turn is clockwise.
        float revs = (value % 100) / 100f;
        double angle = revs * 2.0 * Math.PI;
        float midX = faceX + 35f + (float)(HandReach * Math.Sin(angle));
        float midY = faceY + 35f - (float)(HandReach * Math.Cos(angle));
        layers.Pictures.Add(Picture("watch_hand", midX - 2f, midY - 19f, 4f, 38f) with { Revs = revs });
    }

    /// <summary>A tab plate stretched round its row with its word and the focus mark, on while its tab is the screen
    /// showing. It greys while the row is off. A sortie's four steps take wider plates.</summary>
    public void ComposeTab(OriginalRow row, bool on, bool focused, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        layers.Pictures.Add(Picture("tab_plate", row.X, row.Y, TabWidth, TabHeight, frame: on ? 1 : 0, drawnWidth: row.Width, drawnHeight: row.Height) with
        { Tint = row.Enabled ? null : PlaqueOffTint });
        float size = ChromeType.Size(ChromeSize.Note);
        layers.Lines.Add(new BoardLine(row.Label, row.X, BoardLine.InkCentredTop(row.Y, row.Height, size), row.Width, size, BoardInk.Row,
            Justify: BoardJustify.Center, Bold: true, Colour: on ? TabOn : TabOff));
        if (focused)
        {
            Outline(row, 0f, layers);
        }
    }

    /// <summary>A plaque under a row: the plaque art round the row's rectangle and its word, greyed while the
    /// row is off, with the focus mark. The art stretches to any width.</summary>
    public void ComposePlaque(OriginalRow row, bool focused, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        layers.Pictures.Add(Picture("plaque", row.X - PlaqueMargin, row.Y - PlaqueMargin, 130f, 36f,
            drawnWidth: row.Width + (2f * PlaqueMargin), drawnHeight: row.Height + (2f * PlaqueMargin)) with
        { Tint = row.Enabled ? null : PlaqueOffTint });
        float size = ChromeType.Size(ChromeSize.Note);
        layers.Lines.Add(new BoardLine(row.Label, row.X + 4f, BoardLine.InkCentredTop(row.Y, row.Height, size), row.Width - 8f, size, BoardInk.Row,
            Justify: BoardJustify.Center, Bold: true, Colour: row.Enabled ? PlaqueInk : PlaqueOff)
        { Marquee = true });
        if (focused)
        {
            Outline(row, FocusOutset, layers);
        }
    }

    /// <summary>A list row on a page, washed while <paramref name="picked"/>. Its words stand at its top, faded while
    /// off, under the focus mark. The lines under the words are the page's.</summary>
    public void ComposeListRow(OriginalRow row, bool focused, bool picked, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        if (picked)
        {
            layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 255, 255, 255, PickedWash));
        }

        Write(layers, row.Label, row.X + 4f, row.Y + 2f, row.Width - 8f, RowSize, bold: true, row.Enabled ? Ink : Faded);
        if (focused)
        {
            Outline(row, 0f, layers);
        }
    }

    /// <summary>The closed log on the table: its cover round the row's rectangle with the words on its brass plate.</summary>
    public void ComposeClosedLog(OriginalRow row, string gang, bool focused, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        layers.Pictures.Add(Picture("cover", row.X - CoverMargin, row.Y - CoverMargin, 173f, 211f));
        float plateX = row.X - CoverMargin + 38.5f, plateY = row.Y - CoverMargin + 86.5f;
        layers.Lines.Add(new BoardLine(row.Label, plateX, plateY + 6f, 96f, ChromeType.Size(ChromeSize.Note), BoardInk.Row,
            Justify: BoardJustify.Center, Bold: true, Colour: PlateInk));
        layers.Lines.Add(new BoardLine(gang, plateX + 3f, plateY + 22f, 90f, ChromeType.Size(ChromeSize.Readout), BoardInk.Row,
            Justify: BoardJustify.Center, Colour: PlateInk)
        { Marquee = true });
        if (focused)
        {
            Outline(row, 0f, layers);
        }
    }

    /// <summary>One frame of a logbook slot at its authored size, or stretched to a drawn size. A slot's frames
    /// run left to right, where a board's strip stacks them, so a frame is a crop of the file.</summary>
    internal static BoardPicture Picture(string slot, float x, float y, float width, float height, int frame = 0, float drawnWidth = 0f, float drawnHeight = 0f) =>
        new(new BoardArt(BoardArtLibrary.Loose, Art + slot + ".png.bin"), x, y,
            Width: drawnWidth > 0f ? drawnWidth : width, Height: drawnHeight > 0f ? drawnHeight : height,
            Crop: new BoardCrop(frame * width * ArtScale, 0f, width * ArtScale, height * ArtScale));

    // The focus mark round a row, outset clear of it, as four strokes. A board draws strokes over its
    // pictures, and a fill under them.
    private void Outline(OriginalRow row, float outset, BoardLayers layers)
    {
        var mark = Host.FocusMark(row);
        float left = row.X - outset, top = row.Y - outset, right = row.X + row.Width + outset, bottom = row.Y + row.Height + outset;
        foreach (var (x1, y1, x2, y2) in new[] { (left, top, right, top), (right, top, right, bottom), (right, bottom, left, bottom), (left, bottom, left, top) })
        {
            layers.Strokes.Add(new BoardStroke(x1, y1, x2, y2, mark.R, mark.G, mark.B, mark.Opacity));
        }
    }

    /// <summary>
    /// A list down one page at a fixed pitch from <c>from</c> to <c>foot</c>. As many entries as fit show. The rest
    /// scroll as the scrapbook's tables do (<see cref="CareerChrome.Shown"/>), by the wheel and by a walk off either end.
    /// The walk (<see cref="OriginalFocus.Move"/>) lands on the entry now where the focus stood, which needs the one
    /// pitch. The page keeps one per list and draws only <see cref="Shown"/>'s entries.
    /// </summary>
    internal sealed class Scroll
    {
        // The bar in the page's margin: its gap from the writing and its drawn width. The thumb's wider grip and least
        // height, and the track's faint bed.
        private const float BarGap = 6f;
        private const float BarWidth = 4f;
        private const float BarHit = 12f;
        private const float ThumbFloor = 14f;
        private const float BarBed = 0.2f;

        private readonly string _key;
        private readonly bool _right;
        private readonly float _from;
        private readonly float _foot;
        private int _top;

        /// <summary>A list keyed <paramref name="key"/> down the right page or the left, from <paramref name="from"/> to <paramref name="foot"/>.</summary>
        public Scroll(string key, bool right, float from, float foot) => (_key, _right, _from, _foot) = (key, right, from, foot);

        /// <summary>The first entry showing.</summary>
        public int Top => _top;

        /// <summary>How many entries at <paramref name="pitch"/> fit the list's run.</summary>
        public int Fits(float pitch) => Math.Max(1, (int)((_foot - _from) / pitch));

        /// <summary>The entries of <paramref name="count"/> that show, the top clamped to the list.</summary>
        public IEnumerable<int> Shown(int count, float pitch) => CareerChrome.Shown(ref _top, count, Fits(pitch));

        /// <summary>The top of entry <paramref name="index"/>'s block, where a showing one stands.</summary>
        public float Y(int index, float pitch) => _from + ((index - _top) * pitch);

        /// <summary>The list for the shell's wheel, walk and thumb drag, its window the rows' span over the entries that
        /// show. A list that runs past its window has a bar in the paper's margin beside the writing.</summary>
        public OriginalList List(int count, float pitch) => new(_key, Window(count, pitch), top => _top = top);

        /// <summary>The bar beside a list that scrolls, in plain fills: a faint track the window's height. On it the
        /// thumb is sized and placed as the part that shows. Nothing while the whole list fits.</summary>
        public void ComposeBar(BoardLayers layers, int count, float pitch)
        {
            ArgumentNullException.ThrowIfNull(layers);
            var window = Window(count, pitch);
            if (!window.Scrolls)
            {
                return;
            }

            float x = window.ThumbX + ((window.ThumbWidth - BarWidth) / 2f);
            layers.Fills.Add(new BoardFill(x, window.TrackTop, BarWidth, window.TrackHeight, Faded.R, Faded.G, Faded.B, BarBed));
            layers.Fills.Add(new BoardFill(x, window.ThumbY, BarWidth, window.ThumbHeight, Faded.R, Faded.G, Faded.B));
        }

        /// <summary>Scrolls entry <paramref name="index"/> into view, the least way.</summary>
        public void Reveal(int index, int count, float pitch)
        {
            int rows = Fits(pitch);
            _top = Math.Clamp(Math.Clamp(_top, index - rows + 1, index), 0, Math.Max(0, count - rows));
        }

        /// <summary>"1 to 5 of 7" against the right end of the page's heading line, while entries lie past the window.</summary>
        public void ComposeCount(BoardLayers layers, int count, float pitch)
        {
            ArgumentNullException.ThrowIfNull(layers);
            int rows = Fits(pitch);
            if (count > rows)
            {
                _top = Math.Clamp(_top, 0, count - rows);
                layers.Lines.Add(new BoardLine(string.Format(CultureInfo.InvariantCulture, "{0} to {1} of {2}", _top + 1, _top + rows, count),
                    TextX(_right), HeadingTop + 6f, TextWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Faded));
            }
        }

        // The rows' span over the entries that show, the bar's track the same height in the margin right of the writing.
        private ListWindow Window(int count, float pitch)
        {
            int rows = Math.Min(count, Fits(pitch));
            float x = TextX(_right) - 4f, width = TextWidth + 8f, height = rows * pitch, top = _from - 2f;
            _top = Math.Clamp(_top, 0, Math.Max(0, count - rows));
            float thumb = ListWindow.ThumbHeightFor(height, rows, count, ThumbFloor);
            return new ListWindow(x, top, width, height, TextX(_right) + TextWidth + BarGap, ListWindow.ThumbYFor(top, height, thumb, _top, count - rows),
                count > rows ? BarHit : 0f, thumb, top, height, count, rows, _top);
        }
    }
}
