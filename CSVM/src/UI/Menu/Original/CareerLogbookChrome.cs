using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook chrome every 16:9 career screen draws with. It holds the wide layout: the table, the brass tab rail with the gang,
/// the day and the cash, and the open log's two pages. Placement is the prototype's design D at
/// 1/1.2 (<c>analysis/career-ui-prototype/index.html</c>); the art is <c>data/logbook/</c>'s, drawn
/// at half its pixel size (<c>slots.json</c>).
/// </summary>
internal sealed class CareerLogbookChrome
{
    /// <summary>A page's scrolled list's key: the market's, the crew's, the standing table's and the like.</summary>
    public const string ListKey = "CR_LIST";

    /// <summary>The rail's height over the table, where the veil under an open log starts.</summary>
    internal const float RailHeight = 48f;

    /// <summary>The veil's opacity under the open log.</summary>
    internal const float LogVeil = 0.5f;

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

    /// <summary>A string tag's body, pinned at a corner (<see cref="ComposeTag"/>).</summary>
    internal const float TagWidth = 195f;
    internal const float TagHeight = 117f;

    /// <summary>A tag pin's head inset from a corner or a row's end, and a tag's gap from the row it hangs beside.</summary>
    internal const float TagPinInset = 8f;
    internal const float TagGap = 22f;

    private const string Art = "res://data/logbook/";

    // A slot's file holds it at twice its authored size (slots.json's scale).
    private const float ArtScale = 2f;

    // A log board's frame reaches this far round its leather for the drop shadow (slots.json body).
    private const float BoardMargin = 42f;

    // The rail's gang and cash panes, inset as the prototype's padding, and the day's line under the gang.
    private const float GangX = 10f;
    private const float DayY = 27f;

    // The rail art's brass posts either side of the plates. A control hint stands HintGap outside a post or a tab row's end,
    // its key's words HintWordScale of the line's size in HintRoom. Its glyph is HintGlyphScale of the line's size and about
    // HintGlyphWidth of its own size wide. TUNE.
    private const float RailPostLeft = 142f;
    private const float RailPostRight = 889f;
    private const float HintGap = 4f;
    private const float HintRoom = 70f;
    private const float HintWordScale = 0.75f;
    private const float HintGlyphScale = 1.6f;
    private const float HintGlyphWidth = 1.15f;
    private const float CashRight = 1057f;
    private const float OdoWidth = 150f;

    // The plaque's and the cover's frames reach this far round their bodies (slots.json body).
    private const float PlaqueMargin = 4f;

    // The plaque slot's size and its rounded end: the 4 px margin and the pill's half height, kept unstretched.
    private const float PlaqueArtWidth = 130f, PlaqueArtHeight = 36f, PlaqueCap = 18f;
    private const float CoverMargin = 24f;

    // A focus mark clear of the plaque art over it, which the board draws above every fill.
    private const float FocusOutset = 3f;

    // The stopwatch hand's middle above its pivot: the hand's frame is 38 tall about a pivot 30 down.
    private const float HandReach = 11f;

    // A string tag's frame round its body, its text's inset and its title's room. The title shrinks to fit a box of
    // TitleBox lines. Then the block's pitch, the foot under it and the least body height. A glyph's mean width, a
    // share of its type's size, feeds the wrap's estimate (WrapRows).
    private const float TagMargin = 20f;
    private const float TagPad = 6f;
    private const float TagInset = 10f;
    private const float TagTitleRoom = 21f;
    private const float TitleBox = 1.6f;
    private const float TagPitch = 12f;
    private const float TagFoot = 8f;
    private const float TagMinHeight = 48f;
    private const float TagGlyph = 0.48f;

    // A tag's pushpins are the briefing's pin art without its number, small. The head stands up and aside of the
    // needle's tip, the needle a thin smoothed grey stroke; the corner's tip is inset onto the card. The thread is the
    // old string's brown, sagging by a share of its span, drawn as short smoothed strokes.
    private const float TagPinSize = 20f;
    private const float NeedleRun = 7f;
    private const float NeedleRise = 16f;
    private const float NeedleWidth = 1.4f;
    private const float TagTipInset = 3f;
    private const float ThreadSag = 0.12f;
    private const int ThreadSegments = 16;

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
    private static readonly BoardTint ThreadInk = new(110, 74, 37);
    private static readonly BoardTint NeedleInk = new(64, 66, 72);

    // The screen last seen and the visits counted, which every Scroll reads to open at its top (Visit).
    private OriginalScreen _visited;
    private int _visits;

    /// <summary>The chrome over <paramref name="host"/>.</summary>
    public CareerLogbookChrome(IOriginalScreenHost host) => Host = host ?? throw new ArgumentNullException(nameof(host));

    /// <summary>The shell the pages draw over and call back into.</summary>
    public IOriginalScreenHost Host { get; }

    /// <summary>The clock and the arrival every page's motion reads, which the router advances.</summary>
    public LogbookMotion Motion { get; } = new(LogbookMotion.LaunchPin);

    /// <summary>The ink of the writing on the table's paper.</summary>
    internal static BoardTint Ink { get; } = new(40, 28, 20);

    /// <summary>The paler ink of a row that is off and of the lines under a row.</summary>
    internal static BoardTint Faded { get; } = new(104, 86, 64);

    /// <summary>The palest ink, of a chit's load the hold cannot fill. It drops back from the <see cref="Faded"/> column heads (G66).</summary>
    internal static BoardTint Spent { get; } = new(168, 152, 126);

    /// <summary>The red ink of a refusal.</summary>
    internal static BoardTint Alarm { get; } = new(150, 32, 22);

    /// <summary>The type on a page: its heading, a row's own words, and the lines under a row.</summary>
    internal static float HeadingSize { get; } = ChromeType.Size(ChromeSize.Title);

    internal static float RowSize { get; } = ChromeType.Size(ChromeSize.Text);

    internal static float DetailSize { get; } = ChromeType.Size(ChromeSize.Caption);

    /// <summary>The plaque's look for a Godot button drawn as one, the scenario editor's. It gives the art file, its height and
    /// unstretched end in authored pixels, the word's ink live and off, and the art's tint while off.</summary>
    internal static (string Art, float Height, float Cap, BoardTint Ink, BoardTint Off, BoardTint OffTint) PlaqueLook =>
        (ArtPath("plaque"), PlaqueArtHeight, PlaqueCap, PlaqueInk, PlaqueOff, PlaqueOffTint);

    /// <summary>Where a page's writing starts: the left page's, or the right's.</summary>
    public static float TextX(bool right) => (right ? RightPageX : LeftPageX) + PageInset;

    /// <summary>A page's heading at its top.</summary>
    public static void ComposeHeading(BoardLayers layers, string text, bool right) =>
        Write(layers, text, TextX(right), HeadingTop, TextWidth, HeadingSize, bold: true);

    /// <summary>A name box with <paramref name="text"/> in it, the caret at its end while it is <paramref name="typing"/>.</summary>
    public static void ComposeNameBox(BoardLayers layers, string text, float x, float y, float width, float height, bool typing)
    {
        ArgumentNullException.ThrowIfNull(layers);
        layers.Fills.Add(new BoardFill(x, y, width, height, 255, 252, 240, 0.8f));
        layers.Fills.Add(new BoardFill(x, y, width, height, Faded.R, Faded.G, Faded.B, Border: true));
        layers.Lines.Add(new BoardLine(text, x + 4f, BoardLine.InkCentredTop(y, height, RowSize), width - 8f, RowSize, BoardInk.Row,
            Caret: typing ? new BoardCaret(Ink.R, Ink.G, Ink.B, 1.5f, RowSize) : null, Bold: true, Colour: Ink)
        { KeepEnd = true });
    }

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

    /// <summary>A string tag whose body's top left stands at (x, y), <paramref name="height"/> tall or fitted to its
    /// lines (<see cref="TagHeightFor"/>). Its first line is bold, the rest one block under it; each shrinks rather
    /// than being cut. A pushpin's needle stands on <paramref name="anchor"/>, what the tag labels, another in the tag's corner
    /// nearest it, a sagging thread between their heads. Into turned layers the anchor is still a point on the board.</summary>
    public static void ComposeTag(BoardLayers layers, float x, float y, IReadOnlyList<string> lines, (float X, float Y) anchor, float height = 0f)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(lines);
        float tall = height > 0f ? height : TagHeightFor(lines);
        TagCard(layers, x, y, tall);
        float title = ChromeType.Size(ChromeSize.Body), note = ChromeType.Size(ChromeSize.Note);
        layers.Lines.Add(new BoardLine(lines[0], x + TagInset, y + TagPad, TagWidth - (2f * TagInset), title, BoardInk.Row, Bold: true, Colour: Ink)
        { Height = title * TitleBox });
        float body = y + TagPad + TagTitleRoom;
        layers.Lines.Add(new BoardLine(string.Join("\n", lines.Skip(1)), x + TagInset, body, TagWidth - (2f * TagInset), note, BoardInk.Row,
            Leading: TagPitch, Colour: Ink)
        { Height = y + tall - TagFoot - body });

        // The anchor in the layers' own frame, so the turn lays it back where it stands on the board. Each pin's head
        // leans up and toward the other end of the thread, its needle's tip on its spot.
        var at = Unturned(layers, anchor);
        var corner = TagCorner(x, y, tall, at);
        var heads = (Anchor: PinHead(at, corner.X >= at.X ? 1f : -1f), Corner: PinHead(corner, corner.X < x + (TagWidth / 2f) ? -1f : 1f));
        // Laid into the layers, the thread and the pins take their turn.
        var thread = new BoardLayers { AuthoredWidth = layers.AuthoredWidth, Pivot = layers.Pivot };
        var pins = new BoardLayers { AuthoredWidth = layers.AuthoredWidth, Pivot = layers.Pivot };
        foreach (var (tip, head) in new[] { (at, heads.Anchor), (corner, heads.Corner) })
        {
            thread.Strokes.Add(new BoardStroke(tip.X, tip.Y, head.X, head.Y, NeedleInk.R, NeedleInk.G, NeedleInk.B) { Smooth = true, Width = NeedleWidth });
            pins.Pictures.Add(Picture("pin_objective", head.X - (TagPinSize / 2f), head.Y - (TagPinSize / 2f), 38f, 38f, drawnWidth: TagPinSize, drawnHeight: TagPinSize));
        }

        Thread(thread, heads.Anchor, heads.Corner);
        layers.AddPage(thread, 0f);
        layers.AddPage(pins, 0f);
    }
    /// <summary>A card thrown on a chart: layers turned <paramref name="degrees"/> clockwise about (x, y), its
    /// middle. Compose the card into them, then lay them with <see cref="BoardLayers.AddPage"/>, so its words turn
    /// with it. Each card keeps a fixed angle of its own.</summary>
    public static BoardLayers Card(float degrees, float x, float y) =>
        new() { AuthoredWidth = BoardFit.WideWidth, Revs = degrees / 360f, Pivot = (x, y) };

    /// <summary>A list row at (x, y), keyed by <paramref name="prefix"/> and its index, at a default size its page resizes.</summary>
    public static OriginalRow ListRow(string prefix, int index, string label, float x, float y, bool enabled = true) =>
        new(prefix + index.ToString(CultureInfo.InvariantCulture), label, OriginalRowKind.ListRow, x, y, 300f, 22f, enabled, 0, null);

    /// <summary>A tab plate's row rectangle on the rail.</summary>
    public static OriginalRow TabRow(string key, string label, int tab) =>
        new(key, label, OriginalRowKind.TextButton, TabX + (tab * TabPitch), TabY, TabWidth, TabHeight, true, 0, null);

    /// <summary>The table under everything, then the rail with the gang, its day and its cash. A <paramref name="day"/> stands
    /// for the career's own while a voyage counts up to it.</summary>
    public static void ComposeTable(CareerState? state, BoardLayers layers, int? day = null)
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
            Lines.Format("career.day_week", day ?? state.Day, ((day ?? state.Day) / CareerTunes.DaysPerWeek) + 1),
            GangX, DayY, 142f - (2f * GangX), small, BoardInk.Row, Colour: RailText));
        float odo = ChromeType.Size(ChromeSize.Body);
        layers.Fills.Add(new BoardFill(CashRight - OdoWidth, 12f, OdoWidth, 24f, 11, 11, 11));
        layers.Fills.Add(new BoardFill(CashRight - OdoWidth, 12f, OdoWidth, 24f, 90, 74, 42, Border: true));
        layers.Lines.Add(new BoardLine(state.Finished ? CareerFeature.Over : CareerWords.Money(state.Ledger.Cash),
            CashRight - OdoWidth, BoardLine.InkCentredTop(12f, 24f, odo), OdoWidth - 6f, odo, BoardInk.Row,
            Justify: BoardJustify.Right, Bold: true, Colour: Odometer)
        { Marquee = true });
    }

    /// <summary>The tab commands' controls at the rail's ends, on the day's line outside the brass posts. The previous
    /// tab's stands left of the plates, the next tab's right of them, and the plates keep their places.</summary>
    public static void ComposeRailHints(BoardLayers layers, ControlLine previous, ControlLine next)
    {
        float size = ChromeType.Size(ChromeSize.Note);
        ComposeHint(layers, previous, RailPostLeft - HintGap, DayY, size, leftEnd: true);
        ComposeHint(layers, next, RailPostRight + HintGap, DayY, size, leftEnd: false);
    }

    /// <summary>One control's hint in the rail's ink: its glyph, or its key's words where the glyph set draws none. A
    /// <paramref name="leftEnd"/> hint ends at x, another starts there. An empty one draws nothing.</summary>
    public static void ComposeHint(BoardLayers layers, ControlLine hint, float x, float y, float size, bool leftEnd)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(hint);
        if (hint.IsEmpty)
        {
            return;
        }

        if (hint.Glyph is { } glyph)
        {
            // A shoulder's or a trigger's glyph inks about half its line's height, so it is drawn larger, its middle on the
            // words' capitals. Only the renderer measures one, the width being an estimate.
            float big = size * HintGlyphScale;
            layers.Lines.Add(new BoardLine(BoardLine.GlyphSlot, leftEnd ? x - (big * HintGlyphWidth) : x, y + ((size - big) * (1f - BoardLine.CapsMiddle)),
                0f, big, BoardInk.Row, Colour: RailText)
            { Glyph = glyph });
            return;
        }

        // A key's words stand smaller on the line's baseline, so they clear a long day beside them.
        float small = size * HintWordScale;
        layers.Lines.Add(new BoardLine(hint.Text, leftEnd ? x - HintRoom : x, y + size - small, HintRoom, small, BoardInk.Row,
            Justify: leftEnd ? BoardJustify.Right : BoardJustify.Left, Colour: RailText)
        { Marquee = true });
    }

    /// <summary>The open log into a page's own layers. A veil darkens the table below the rail, and the
    /// leather's two halves carry the two blank pages. Without its <paramref name="left"/> half, the log is opening.</summary>
    public static void ComposeLog(BoardLayers log, bool left = true)
    {
        ArgumentNullException.ThrowIfNull(log);
        ComposeVeil(log, LogVeil);
        if (left)
        {
            log.Pictures.Add(Picture("log_board_left", LogX - BoardMargin, LogY - BoardMargin, 493f, 578f));
        }

        log.Pictures.Add(Picture("log_board_right", RightPageX - BoardMargin, LogY - BoardMargin, 493f, 578f));
        if (left)
        {
            log.Pictures.Add(Picture("page_left", LeftPageX, PageY, PageWidth, PageHeight));
        }

        log.Pictures.Add(Picture("page_right", RightPageX, PageY, PageWidth, PageHeight));
    }

    /// <summary>The veil darkening the table below the rail at <paramref name="opacity"/>.</summary>
    public static void ComposeVeil(BoardLayers layers, float opacity)
    {
        ArgumentNullException.ThrowIfNull(layers);
        layers.Fills.Add(new BoardFill(0f, RailHeight, BoardFit.WideWidth, BoardFit.AuthoredHeight - RailHeight, 26, 15, 8, opacity));
    }

    /// <summary>The row a page lists over the open log, so no press reaches the table under it.</summary>
    public static OriginalRow LogCover(string key) => OriginalRow.Cover(key, LogX, LogY, 2f * LogHalf, LogHeight);

    /// <summary>A pocket stopwatch whose case's top left stands at (x, y), its word and figure on the face. The
    /// hand turns once for 0 to 100 and keeps turning past it; the rim's band marks each 25. A <paramref name="sweep"/>
    /// under 1 holds the hand that share of the way up from 0.</summary>
    public static void ComposeStopwatch(BoardLayers layers, string label, int value, float x, float y, float sweep = 1f)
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
        float revs = (value % 100) / 100f * sweep;
        double angle = revs * 2.0 * Math.PI;
        float midX = faceX + 35f + (float)(HandReach * Math.Sin(angle));
        float midY = faceY + 35f - (float)(HandReach * Math.Cos(angle));
        layers.Pictures.Add(Picture("watch_hand", midX - 2f, midY - 19f, 4f, 38f) with { Revs = revs });
    }

    /// <summary>The closed log's cover stretched round <paramref name="body"/>, as it flies between its corner and the
    /// open log's right half. Its plate's words grow with it.</summary>
    public static void ComposeCover(BoardLayers layers, (float X, float Y, float Width, float Height) body, string label, string gang)
    {
        ArgumentNullException.ThrowIfNull(layers);
        float sx = body.Width / CareerChartPage.ClosedLog.Width, sy = body.Height / CareerChartPage.ClosedLog.Height;
        float left = body.X - (CoverMargin * sx), top = body.Y - (CoverMargin * sy);
        layers.Pictures.Add(Picture("cover", left, top, 173f, 211f, drawnWidth: 173f * sx, drawnHeight: 211f * sy));
        ComposeCoverWords(layers, body, label, gang);
    }

    /// <summary>The words <see cref="ComposeCover"/> writes on the cover's plate, alone: the opening log lays them over its
    /// rendered plate.</summary>
    public static void ComposeCoverWords(BoardLayers layers, (float X, float Y, float Width, float Height) body, string label, string gang)
    {
        ArgumentNullException.ThrowIfNull(layers);
        float sx = body.Width / CareerChartPage.ClosedLog.Width, sy = body.Height / CareerChartPage.ClosedLog.Height, type = Math.Min(sx, sy);
        float plateX = body.X + ((38.5f - CoverMargin) * sx), plateY = body.Y + ((86.5f - CoverMargin) * sy);
        layers.Lines.Add(new BoardLine(label, plateX, plateY + (6f * sy), 96f * sx, ChromeType.Size(ChromeSize.Note) * type, BoardInk.Row,
            Justify: BoardJustify.Center, Bold: true, Colour: PlateInk));
        layers.Lines.Add(new BoardLine(gang, plateX + (3f * sx), plateY + (22f * sy), 90f * sx, ChromeType.Size(ChromeSize.Readout) * type, BoardInk.Row,
            Justify: BoardJustify.Center, Colour: PlateInk)
        { Marquee = true });
    }

    /// <summary>A tab plate stretched round its row with its word and the focus mark, on while its tab is the screen
    /// showing. It greys while the row is off. A sortie's steps take wider plates.</summary>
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
    /// row is off, with the focus mark. Only the art's middle stretches to the width; its rounded ends keep their shape.</summary>
    public void ComposePlaque(OriginalRow row, bool focused, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        float x = row.X - PlaqueMargin, y = row.Y - PlaqueMargin, width = row.Width + (2f * PlaqueMargin), height = row.Height + (2f * PlaqueMargin);
        float cap = Math.Min(PlaqueCap * height / PlaqueArtHeight, width / 2f), middle = width - (2f * cap);
        var art = Picture("plaque", x, y, PlaqueArtWidth, PlaqueArtHeight) with { Tint = row.Enabled ? null : PlaqueOffTint };
        float capSource = PlaqueCap * ArtScale, artHeight = PlaqueArtHeight * ArtScale;
        layers.Pictures.Add(art with { Width = cap, Height = height, Crop = new BoardCrop(0f, 0f, capSource, artHeight) });
        // ⚠ Do not lay a middle of no width. A picture of width 0 draws at its art's own size, a brass strip past a small button.
        if (middle > 0f)
        {
            layers.Pictures.Add(art with { X = x + cap, Width = middle, Height = height, Crop = new BoardCrop(capSource, 0f, (PlaqueArtWidth * ArtScale) - (2f * capSource), artHeight) });
        }

        layers.Pictures.Add(art with { X = x + width - cap, Width = cap, Height = height, Crop = new BoardCrop((PlaqueArtWidth * ArtScale) - capSource, 0f, capSource, artHeight) });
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
    /// off, under the focus mark. The lines under the words are the page's. A <paramref name="plain"/> row's words are
    /// in the plain detail type, as a ledger's entries are.</summary>
    public void ComposeListRow(OriginalRow row, bool focused, bool picked, BoardLayers layers, bool plain = false)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        if (picked)
        {
            layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 255, 255, 255, PickedWash));
        }

        Write(layers, row.Label, row.X + 4f, row.Y + 2f, row.Width - 8f, plain ? DetailSize : RowSize, bold: !plain, row.Enabled ? Ink : Faded);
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
        ComposeCover(layers, (row.X, row.Y, row.Width, row.Height), row.Label, gang);
        if (focused)
        {
            Outline(row, 0f, layers);
        }
    }

    /// <summary>The focus mark round a row that draws nothing else.</summary>
    public void ComposeFocus(OriginalRow row, BoardLayers layers) => Outline(row, 0f, layers);

    /// <summary>A closed log standing spine out with its body's top left at (x, y), a saved gang's or the
    /// <paramref name="blank"/> one. Its <paramref name="words"/> run down the label, top to bottom as a spine reads.
    /// They stand centred, or from the top as a name box's with a <paramref name="caret"/>. <paramref name="focus"/> outlines a row on it.
    /// A log that <paramref name="lean"/>s turns that many degrees clockwise about its foot's right corner, words and all.</summary>
    public void ComposeSpine(BoardLayers layers, float x, float y, bool blank, string words, OriginalRow? focus, BoardCaret? caret = null, BoardTint? colour = null,
        float lean = 0f)
    {
        ArgumentNullException.ThrowIfNull(layers);
        double angle = lean * Math.PI / 180.0;
        (float X, float Y) foot = (x + 84f, y + 400f);
        (float X, float Y) Turn(float px, float py) => lean == 0f ? (px, py) : (foot.X + (float)(((px - foot.X) * Math.Cos(angle)) - ((py - foot.Y) * Math.Sin(angle))),
            foot.Y + (float)(((px - foot.X) * Math.Sin(angle)) + ((py - foot.Y) * Math.Cos(angle))));

        // The view spins a picture about its middle, so the frame's middle goes where the turn carries it.
        var middle = Turn(x + 42f, y + 202f);
        layers.Pictures.Add(Picture("spine", middle.X - 50f, middle.Y - 208f, 100f, 416f, frame: blank ? 1 : 0) with { Revs = lean / 360f });
        var (lx, ly, lw, lh) = SpineLabel(x, y);
        float size = ChromeType.Size(ChromeSize.Body);
        var (midX, midY) = Turn(lx + (lw / 2f), ly + (lh / 2f));
        var card = Card(90f + lean, midX, midY);
        card.Lines.Add(new BoardLine(words.ToUpperInvariant(), midX - (lh / 2f) + 8f, BoardLine.InkCentredTop(midY - (lw / 2f), lw, size), lh - 16f, size, BoardInk.Row,
            Justify: caret == null ? BoardJustify.Center : BoardJustify.Left, Caret: caret, Bold: true, Colour: colour ?? PlateInk)
        { Marquee = caret == null });
        layers.AddPage(card, 0f);
        if (focus == null)
        {
            return;
        }

        // The focus mark leans with the log.
        var mark = Host.FocusMark(focus);
        var corners = new[] { Turn(focus.X, focus.Y), Turn(focus.X + focus.Width, focus.Y), Turn(focus.X + focus.Width, focus.Y + focus.Height), Turn(focus.X, focus.Y + focus.Height) };
        for (int i = 0; i < corners.Length; i++)
        {
            var (from, to) = (corners[i], corners[(i + 1) % corners.Length]);
            layers.Strokes.Add(new BoardStroke(from.X, from.Y, to.X, to.Y, mark.R, mark.G, mark.B, mark.Opacity) { Smooth = lean != 0f });
        }
    }

    /// <summary>The top of a tag <paramref name="height"/> tall hung over a page's list beside <paramref name="row"/>.
    /// It hangs under the row while it stays above the page's foot, else over it, never on it.</summary>
    internal static float TagTop(OriginalRow row, float height)
    {
        ArgumentNullException.ThrowIfNull(row);
        float below = row.Y + row.Height + TagGap;
        return below + height <= PageFoot ? below : row.Y - TagGap - height;
    }

    /// <summary>A tag body's height for its lines: the title, the block's lines as the tag's width wraps them, and the
    /// margins, no less than <see cref="TagMinHeight"/>. The wrap is estimated, so the block shrinks if it runs over.</summary>
    internal static float TagHeightFor(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        int rows = lines.Skip(1).Sum(l => WrapRows(l, TagWidth - (2f * TagInset), ChromeType.Size(ChromeSize.Note)));
        return Math.Max(TagMinHeight, TagPad + TagTitleRoom + (rows * TagPitch) + TagFoot);
    }

    /// <summary>The lines <paramref name="text"/> wraps to at <paramref name="width"/> in type of <paramref name="size"/>,
    /// estimated from a mean glyph's width. A block given that many lines' height shrinks if the real wrap runs over.</summary>
    internal static int WrapRows(string text, float width, float size) =>
        Math.Max(1, (int)Math.Ceiling(text.Length * TagGlyph * size / width));

    /// <summary>The lines <paramref name="text"/> wraps to at <paramref name="width"/> in type of <paramref name="size"/>,
    /// broken as the renderer breaks them. Each glyph is <paramref name="glyph"/> of the size wide, a Japanese one twice that. A page lays
    /// the lines under a block of type too small to shrink from it.</summary>
    internal static int WordRows(string text, float width, float size, float glyph)
    {
        ArgumentNullException.ThrowIfNull(text);
        glyph *= size;
        int rows = 0;
        foreach (string paragraph in text.Split('\n'))
        {
            rows++;
            float run = 0f;
            foreach (var (word, spaced) in Utils.LineBreaks.Pieces(paragraph))
            {
                float wide = word.Length * glyph * (Utils.LineBreaks.HasWide(word) ? 2f : 1f), gap = spaced ? glyph : 0f;
                if (run > 0f && run + gap + wide > width)
                {
                    (rows, run) = (rows + 1, wide);
                }
                else
                {
                    run += (run > 0f ? gap : 0f) + wide;
                }
            }
        }

        return rows;
    }

    /// <summary>The top left of line <paramref name="line"/> of the block under a tag's title, for the tag's body at (x, y).</summary>
    internal static (float X, float Y) TagLine(float x, float y, int line) => (x + TagInset, y + TagPad + TagTitleRoom + (line * TagPitch));

    /// <summary>Where the corner pin's needle stands on a tag <paramref name="height"/> tall at (x, y). It is just
    /// inside the corner nearest <paramref name="anchor"/>, clear of the text.</summary>
    internal static (float X, float Y) TagCorner(float x, float y, float height, (float X, float Y) anchor)
    {
        float cx = anchor.X < x + (TagWidth / 2f) ? x + TagTipInset : x + TagWidth - TagTipInset;
        float cy = anchor.Y < y + (height / 2f) ? y + TagTipInset : y + height - TagTipInset;
        return (cx, cy);
    }

    /// <summary>A log lying open on the table, its leather's top left at (x, y), each half <paramref name="half"/> wide and
    /// <paramref name="height"/> tall. It is <see cref="ComposeLog"/>'s boards and pages stretched, with no veil.</summary>
    internal static void ComposeOpenLog(BoardLayers layers, float x, float y, float half, float height)
    {
        ArgumentNullException.ThrowIfNull(layers);
        float sx = half / LogHalf, sy = height / LogHeight;
        layers.Pictures.Add(Picture("log_board_left", x - (BoardMargin * sx), y - (BoardMargin * sy), 493f, 578f, drawnWidth: 493f * sx, drawnHeight: 578f * sy));
        layers.Pictures.Add(Picture("log_board_right", x + half - (BoardMargin * sx), y - (BoardMargin * sy), 493f, 578f, drawnWidth: 493f * sx, drawnHeight: 578f * sy));
        var (left, right) = OpenPages(x, y, half, height);
        layers.Pictures.Add(Picture("page_left", left.X, left.Y, PageWidth, PageHeight, drawnWidth: left.Width, drawnHeight: left.Height));
        layers.Pictures.Add(Picture("page_right", right.X, right.Y, PageWidth, PageHeight, drawnWidth: right.Width, drawnHeight: right.Height));
    }

    /// <summary>The two pages of <see cref="ComposeOpenLog"/>'s log, left then right.</summary>
    internal static ((float X, float Y, float Width, float Height) Left, (float X, float Y, float Width, float Height) Right) OpenPages(
        float x, float y, float half, float height)
    {
        float sx = half / LogHalf, sy = height / LogHeight;
        (float X, float Y, float Width, float Height) left = (x + (17f * sx), y + (16f * sy), PageWidth * sx, PageHeight * sy);
        return (left, left with { X = x + half });
    }

    /// <summary>A standing log's label, where its words run, for the body's top left at (x, y) (<c>slots.json</c>'s spine).</summary>
    internal static (float X, float Y, float Width, float Height) SpineLabel(float x, float y) => (x + 20f, y + 60f, 44f, 280f);

    /// <summary>Where a pushpin's head stands over its needle's <paramref name="tip"/>, seen at an angle: up, and to the
    /// side <paramref name="lean"/> (1 right, -1 left).</summary>
    internal static (float X, float Y) PinHead((float X, float Y) tip, float lean) => (tip.X + (lean * NeedleRun), tip.Y - NeedleRise);

    /// <summary>The art file of logbook slot <paramref name="slot"/> (<c>slots.json</c>).</summary>
    internal static string ArtPath(string slot) => Art + slot + ".png.bin";

    /// <summary>One frame of a logbook slot at its authored size, or stretched to a drawn size. A slot's frames
    /// run left to right, where a board's strip stacks them, so a frame is a crop of the file. A strip's file is at
    /// <paramref name="scale"/> 1 (<c>slots.json</c>).</summary>
    internal static BoardPicture Picture(string slot, float x, float y, float width, float height, int frame = 0, float drawnWidth = 0f, float drawnHeight = 0f,
        float scale = ArtScale) =>
        new(new BoardArt(BoardArtLibrary.Loose, ArtPath(slot)), x, y,
            Width: drawnWidth > 0f ? drawnWidth : width, Height: drawnHeight > 0f ? drawnHeight : height,
            Crop: new BoardCrop(frame * width * scale, 0f, width * scale, height * scale));

    /// <summary>What of <paramref name="source"/> stands inside <paramref name="area"/>: one page of a spread's writing, or one sheet's.
    /// A shape stands where its top left does, a laid page where its pivot or its first shape does.</summary>
    internal static BoardLayers Part(BoardLayers source, (float X, float Y, float Width, float Height) area)
    {
        ArgumentNullException.ThrowIfNull(source);
        bool In(float x, float y) => x >= area.X && x < area.X + area.Width && y >= area.Y && y < area.Y + area.Height;
        var part = new BoardLayers { AuthoredWidth = source.AuthoredWidth };
        part.Backdrop.AddRange(source.Backdrop.Where(p => In(p.X, p.Y)));
        part.Fills.AddRange(source.Fills.Where(f => In(f.X, f.Y)));
        part.Pictures.AddRange(source.Pictures.Where(p => In(p.X, p.Y)));
        part.Strokes.AddRange(source.Strokes.Where(s => In(s.X1, s.Y1)));
        part.Lines.AddRange(source.Lines.Where(l => In(l.X, l.Y)));
        part.Plaques.AddRange(source.Plaques.Where(p => In(p.X, p.Y)));
        part.Notes.AddRange(source.Notes.Where(n => In(n.X, n.Y)));
        part.Overlays.AddRange(source.Overlays.Where(o => Anchor(o) is { } at && In(at.X, at.Y)));
        return part;
    }

    /// <summary>The visits so far, counting one when the screen showing is not the one last seen. A <see cref="Scroll"/>
    /// that finds the count moved since it last looked opens at its top. The router looks every frame, so a screen left
    /// and come back to counts even where none of its lists was read in between.</summary>
    internal int Visit()
    {
        if (Host.Screen != _visited)
        {
            (_visited, _visits) = (Host.Screen, _visits + 1);
        }

        return _visits;
    }

    /// <summary>Counts a visit on the screen showing whose writing is new: a leaf turned inside a tab, a new debrief.</summary>
    internal void Turn() => _visits++;

    // Where a laid page stands: its pivot moved by its shift, or its first shape's top left.
    private static (float X, float Y)? Anchor(BoardPanel page)
    {
        (float X, float Y)? at = page.Pivot != default ? page.Pivot
            : page.Pictures.Count > 0 ? (page.Pictures[0].X, page.Pictures[0].Y)
            : page.Fills.Count > 0 ? (page.Fills[0].X, page.Fills[0].Y)
            : page.Lines.Count > 0 ? (page.Lines[0].X, page.Lines[0].Y)
            : null;
        return at is { } point ? (point.X + page.Shift.X, point.Y + page.Shift.Y) : null;
    }
    // A board point in turned layers' own frame: the turn about the pivot undone, so laying the layers turns it back.
    private static (float X, float Y) Unturned(BoardLayers layers, (float X, float Y) point)
    {
        if (layers.Revs == 0f)
        {
            return point;
        }

        double angle = -layers.Revs * 2.0 * Math.PI;
        float dx = point.X - layers.Pivot.X, dy = point.Y - layers.Pivot.Y;
        return (layers.Pivot.X + (float)((dx * Math.Cos(angle)) - (dy * Math.Sin(angle))),
            layers.Pivot.Y + (float)((dx * Math.Sin(angle)) + (dy * Math.Cos(angle))));
    }

    // The tag's card at any height, in three crops of its slot. The top and the foot draw as they are, each its margin
    // of shadow and an edge of body. The plain middle stretches between them.
    private static void TagCard(BoardLayers layers, float x, float y, float height)
    {
        var art = new BoardArt(BoardArtLibrary.Loose, Art + "string_tag.png.bin");
        const float frame = 235f, edge = 2f * TagMargin, foot = 157f - edge;
        float middle = height - edge;
        layers.Pictures.Add(new BoardPicture(art, x - TagMargin, y - TagMargin, Width: frame, Height: edge, Crop: new BoardCrop(0f, 0f, frame * ArtScale, edge * ArtScale)));
        layers.Pictures.Add(new BoardPicture(art, x - TagMargin, y + TagMargin, Width: frame, Height: middle,
            Crop: new BoardCrop(0f, edge * ArtScale, frame * ArtScale, (foot - edge) * ArtScale)));
        layers.Pictures.Add(new BoardPicture(art, x - TagMargin, y + height - TagMargin, Width: frame, Height: edge,
            Crop: new BoardCrop(0f, foot * ArtScale, frame * ArtScale, edge * ArtScale)));
    }

    // A thread from a to b sagging under its own weight. It is a quadratic curve whose middle hangs below the chord
    // by a share of its span, drawn as short smoothed strokes.
    private static void Thread(BoardLayers layers, (float X, float Y) a, (float X, float Y) b)
    {
        float span = MathF.Sqrt(((b.X - a.X) * (b.X - a.X)) + ((b.Y - a.Y) * (b.Y - a.Y)));
        (float X, float Y) control = (((a.X + b.X) / 2f), ((a.Y + b.Y) / 2f) + (2f * ThreadSag * span));
        var last = a;
        for (int i = 1; i <= ThreadSegments; i++)
        {
            float t = i / (float)ThreadSegments, u = 1f - t;
            (float X, float Y) next = ((u * u * a.X) + (2f * u * t * control.X) + (t * t * b.X), (u * u * a.Y) + (2f * u * t * control.Y) + (t * t * b.Y));
            layers.Strokes.Add(new BoardStroke(last.X, last.Y, next.X, next.Y, ThreadInk.R, ThreadInk.G, ThreadInk.B) { Smooth = true });
            last = next;
        }
    }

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
    /// scroll a row at a time, by the wheel and by a walk off either end.
    /// The walk (<see cref="OriginalFocus.Move"/>) lands on the entry now where the focus stood, which needs the one
    /// pitch. The page keeps one per list and draws only <see cref="Shown"/>'s entries. Each visit the chrome counts
    /// (<see cref="Visit"/>) opens the list at its top; within one visit it keeps where the reader left it.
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

        private readonly CareerLogbookChrome _chrome;
        private readonly string _key;
        private readonly float _x;
        private readonly float _width;
        private readonly float _from;
        private float _foot;
        private int _top;

        // The chrome's visit the list last saw, and the pick Follow last scrolled into view in it.
        private int _visit;
        private int? _followed;

        /// <summary>A list keyed <paramref name="key"/> down the right page or the left, from <paramref name="from"/> to <paramref name="foot"/>.</summary>
        public Scroll(CareerLogbookChrome chrome, string key, bool right, float from, float foot)
            : this(chrome, key, TextX(right), TextWidth, from, foot)
        {
        }

        /// <summary>A list keyed <paramref name="key"/> whose writing starts at <paramref name="x"/>, <paramref name="width"/>
        /// wide, as on a clipboard's sheet.</summary>
        public Scroll(CareerLogbookChrome chrome, string key, float x, float width, float from, float foot) =>
            (_chrome, _key, _x, _width, _from, _foot) = (chrome ?? throw new ArgumentNullException(nameof(chrome)), key, x, width, from, foot);

        /// <summary>The first entry showing.</summary>
        public int Top => Seen()._top;

        /// <summary>Moves the list's foot to <paramref name="foot"/>, for a block under it that grows and shrinks.</summary>
        public void Cut(float foot) => _foot = foot;

        /// <summary>How many entries at <paramref name="pitch"/> fit the list's run.</summary>
        public int Fits(float pitch) => Math.Max(1, (int)((_foot - _from) / pitch));

        /// <summary>The entries of <paramref name="count"/> that show, the top clamped to the list.</summary>
        public IEnumerable<int> Shown(int count, float pitch)
        {
            int window = Fits(pitch);
            _top = Math.Clamp(Seen()._top, 0, Math.Max(0, count - window));
            return Enumerable.Range(_top, Math.Min(window, count - _top));
        }

        /// <summary>The top of entry <paramref name="index"/>'s block, where a showing one stands.</summary>
        public float Y(int index, float pitch) => _from + ((index - Seen()._top) * pitch);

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
            _top = Math.Clamp(Math.Clamp(Seen()._top, index - rows + 1, index), 0, Math.Max(0, count - rows));
        }

        /// <summary>Scrolls entry <paramref name="index"/> into view when <paramref name="pick"/> is not the one it last
        /// followed this visit. So a new pick, or the page come back to, shows it without undoing the reader's scroll. A
        /// negative index scrolls nothing.</summary>
        public void Follow(int? pick, int index, int count, float pitch)
        {
            if (pick != Seen()._followed && index >= 0)
            {
                Reveal(index, count, pitch);
            }

            _followed = pick;
        }

        /// <summary>"1 to 5 of 7" against the right end of the page's heading line, while entries lie past the window.</summary>
        public void ComposeCount(BoardLayers layers, int count, float pitch)
        {
            ArgumentNullException.ThrowIfNull(layers);
            int rows = Fits(pitch);
            if (count > rows)
            {
                _top = Math.Clamp(Seen()._top, 0, count - rows);
                layers.Lines.Add(new BoardLine(Lines.Format("career.list_range", _top + 1, _top + rows, count),
                    _x, HeadingTop + 6f, _width, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Faded));
            }
        }

        // The rows' span over the entries that show, the bar's track the same height in the margin right of the writing.
        private ListWindow Window(int count, float pitch)
        {
            int rows = Math.Min(count, Fits(pitch));
            float x = _x - 4f, width = _width + 8f, height = rows * pitch, top = _from - 2f;
            _top = Math.Clamp(Seen()._top, 0, Math.Max(0, count - rows));
            float thumb = ListWindow.ThumbHeightFor(height, rows, count, ThumbFloor);
            return new ListWindow(x, top, width, height, _x + _width + BarGap, ListWindow.ThumbYFor(top, height, thumb, _top, count - rows),
                count > rows ? BarHit : 0f, thumb, top, height, count, rows, _top);
        }

        // The list at its top, nothing followed, on a visit it has not seen yet.
        private Scroll Seen()
        {
            if (_chrome.Visit() is var visit && visit != _visit)
            {
                (_visit, _top, _followed) = (visit, 0, null);
            }

            return this;
        }
    }
}
