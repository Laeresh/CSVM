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
/// The logbook's gang roster, the CAREER door: the saved gangs' logs stand spine out on a bookshelf, the blank one
/// last. The last flown one leans out on its ribbon. A press on a spine picks its log, which comes off the shelf and
/// lies open over it, the career logbook's open log made smaller. A gang's log shows its figures, options and what's
/// next, with OPEN and SCUTTLE; the blank log holds the name box, option rows and START. A press off the log, or
/// Back, puts it back. The rows keep <see cref="CareerRosterPage"/>'s keys, and OPEN, START, the box and its Enter are that page's presses.
/// </summary>
internal sealed class CareerRosterShelf : CareerLogbookPage
{
    /// <summary>The blank log's spine, the picked log's OPEN and SCUTTLE, and the open log's area.</summary>
    public const string BlankKey = "LB_BLANK";
    public const string OpenKey = "LB_OPEN";
    public const string ScuttleKey = "LB_SCUTTLE";
    public const string OpenLogKey = "LB_OPEN_LOG";

    /// <summary>A standing log's body, the gap between two and the row's top.</summary>
    internal const float SpineWidth = 84f;
    internal const float SpineHeight = 400f;
    internal const float SpineGap = 16f;
    internal const float SpineY = 70f;

    /// <summary>The open log: the career logbook's open log at this scale, so the same book, centred on the board.</summary>
    internal const float OpenScale = 0.62f;
    internal const float OpenHalf = CareerLogbookChrome.LogHalf * OpenScale;
    internal const float OpenHeight = CareerLogbookChrome.LogHeight * OpenScale;
    internal const float OpenX = (BoardFit.WideWidth / 2f) - OpenHalf;
    internal const float OpenY = (BoardFit.AuthoredHeight - OpenHeight) / 2f;

    /// <summary>The bookshelf's frame on the board, the spines' feet on its board's top edge (<c>slots.json</c>'s shelf).</summary>
    internal const float ShelfX = 40f;
    internal const float ShelfY = 24f;
    internal const float ShelfWidth = 1007f;
    internal const float ShelfHeight = 516f;

    /// <summary>The last flown gang's ribbon: its frame's left edge from the spine's, its frame's size, and how far its
    /// top tucks under the spine's foot. Then the log's lean, in degrees clockwise.</summary>
    internal const float RibbonX = 44f;
    internal const float RibbonWidth = 24f;
    internal const float RibbonHeight = 84f;
    internal const float RibbonTuck = 8f;
    internal const float Lean = 2f;

    // Eight gangs' logs and the blank one fill the shelf.
    private const int ListedGangs = 8;

    // The writing's inset on the open log's pages, the line pitch, the plaques' height and the name box's.
    private const float Inset = 16f;
    private const float Pitch = 16f;
    private const float PlaqueHeight = 26f;
    private const float BoxHeight = 24f;

    // The blank log's option rows: their arrows' size, the first row's drop to the name box's level and the pitch.
    private const float StepButton = 22f;
    private const float OptionTop = 48f;
    private const float OptionPitch = 28f;

    // The veil over the shelf under the open log, the career log's.
    private const float Veil = 0.5f;

    private readonly CareerRosterPage _roster;

    // The picked gang and its save as read, never the open career, or the blank log opened.
    private string? _pick;
    private (CareerState State, DateTime Saved)? _peek;
    private bool _blank;

    /// <summary>The roster of <paramref name="router"/>'s; <paramref name="roster"/> holds the typed name and the presses.</summary>
    public CareerRosterShelf(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome, CareerRosterPage roster)
        : base(router, career, chrome, OriginalScreen.CareerRoster, spread: false) =>
        _roster = roster ?? throw new ArgumentNullException(nameof(roster));

    /// <summary>The picked gang's name, or null.</summary>
    public string? Picked => _pick;

    private static ((float X, float Y, float Width, float Height) Left, (float X, float Y, float Width, float Height) Right) Pages =>
        CareerLogbookChrome.OpenPages(OpenX, OpenY, OpenHalf, OpenHeight);

    private bool Open => _pick != null || _blank;

    /// <summary>Where the log <paramref name="index"/> of <paramref name="count"/> stands: the row is centred on the board.</summary>
    public static float SpineX(int index, int count) =>
        ((BoardFit.WideWidth - (count * SpineWidth) - ((count - 1) * SpineGap)) / 2f) + (index * (SpineWidth + SpineGap));

    /// <summary>Puts the open log back with the cursor left alone.</summary>
    public void Close() => (_pick, _peek, _blank) = (null, null, false);

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var gangs = Career.Careers.Take(ListedGangs).ToList();
        if (_pick != null && !gangs.Contains(_pick))
        {
            (_pick, _peek) = (null, null);
        }

        if (!Open)
        {
            for (int i = 0; i < gangs.Count; i++)
            {
                rows.Add(new OriginalRow(CareerRosterPage.GangRowPrefix + i.ToString(CultureInfo.InvariantCulture), CareerRosterContent.GangLabel(Career, gangs[i]),
                    OriginalRowKind.TextButton, SpineX(i, gangs.Count + 1), SpineY, SpineWidth, SpineHeight, true, 0, null));
            }

            rows.Add(new OriginalRow(BlankKey, _roster.Draft, OriginalRowKind.TextButton, SpineX(gangs.Count, gangs.Count + 1), SpineY, SpineWidth, SpineHeight, true, 0, null));
            return;
        }

        // Only the open log's rows stand: a press on the log's paper does nothing, and one off it finds no row and closes
        // it (CloseDropdown). The area is a dead row rather than a cover, whose hit would read as off the log.
        rows.Add(new OriginalRow(OpenLogKey, string.Empty, OriginalRowKind.TextButton, OpenX, OpenY, 2f * OpenHalf, OpenHeight, false, 0, null));
        var (left, right) = Pages;
        float width = (right.Width - (2f * Inset) - 8f) / 2f, y = right.Y + right.Height - Inset - PlaqueHeight;
        if (_blank)
        {
            rows.Add(new OriginalRow(CareerRosterPage.NameKey, _roster.Draft, OriginalRowKind.TextField, left.X + Inset, left.Y + Inset + 48f,
                left.Width - (2f * Inset), BoxHeight, true, 0, null));
            rows.Add(new OriginalRow(CareerRosterPage.StartKey, Lines.Text("career.start"), OriginalRowKind.TextButton, right.X + right.Width - Inset - width, y, width,
                PlaqueHeight, Career.NameRefusal(_roster.Draft) == null, 0, null));

            // Each option row's two arrows, as the Contracts terms' minus and plus, level with the name box downward.
            for (int i = 0; i < CareerRosterContent.OptionRows; i++)
            {
                bool live = CareerRosterContent.Steps(_roster.Options, i);
                float oy = OptionY(i);
                rows.Add(OptionRow(CareerRosterPage.LessPrefix, i, "<", right.X + Inset, oy, live));
                rows.Add(OptionRow(CareerRosterPage.MorePrefix, i, ">", right.X + Inset + StepButton + 4f, oy, live));
            }

            return;
        }

        rows.Add(new OriginalRow(OpenKey, Lines.Text("career.open"), OriginalRowKind.TextButton, right.X + Inset, y, width, PlaqueHeight, _peek != null, 0, null));
        rows.Add(new OriginalRow(ScuttleKey, Lines.Text("career.scuttle"), OriginalRowKind.TextButton, right.X + Inset + width + 8f, y, width, PlaqueHeight, true, 0, null));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var gangs = Career.Careers;
        if (OriginalWidgets.Indexed(row.Key, CareerRosterPage.GangRowPrefix) is { } gang)
        {
            if (gang < gangs.Count)
            {
                (_pick, _peek) = (gangs[gang], Career.Peek(gangs[gang]));
                Chrome.Host.FocusKey(OpenKey);
            }

            return;
        }

        switch (row.Key)
        {
            case BlankKey:
                _blank = true;
                Chrome.Host.FocusKey(CareerRosterPage.NameKey);
                break;
            case CareerRosterPage.NameKey or CareerRosterPage.StartKey when Career.NameRefusal(_roster.Draft) == null:
                // START, or Enter in the box, goes on to the captain. Back from there finds this log open.
                _roster.Activate(row with { Key = CareerRosterPage.StartKey });
                break;
            case var key when _blank && key.StartsWith(CareerRosterPage.OptionPrefix, StringComparison.Ordinal):
                _roster.Activate(row);
                break;
            case OpenKey when _pick != null && gangs.ToList().IndexOf(_pick) is >= 0 and var index:
                // The roster's own open, so a pool left unpicked still waits for its picks.
                (_pick, _peek) = (null, null);
                _roster.Activate(row with { Key = CareerRosterPage.GangRowPrefix + index.ToString(CultureInfo.InvariantCulture) });
                break;
            case ScuttleKey when _pick != null:
                Router.Bridge.AskScuttle(_pick);
                break;
        }
    }

    /// <summary>Back, or a press off the open log, puts the log back on the shelf with the cursor on it. With no log open
    /// it leaves to the router.</summary>
    public override bool Back()
    {
        if (!Open)
        {
            return false;
        }

        string spine = _blank ? BlankKey : CareerRosterPage.GangRowPrefix + Career.Careers.ToList().IndexOf(_pick!).ToString(CultureInfo.InvariantCulture);
        Close();
        Chrome.Host.FocusKey(spine);
        return true;
    }

    /// <inheritdoc/>
    public override bool ClickOff() => Back();

    /// <summary>The panelled wall the shelf hangs on.</summary>
    public override void ComposeTable(BoardLayers table)
    {
        ArgumentNullException.ThrowIfNull(table);
        table.Backdrop.Add(CareerLogbookChrome.Picture("wall", 0f, 0f, BoardFit.WideWidth, BoardFit.AuthoredHeight));
    }

    /// <summary>The logs on the bookshelf, the last flown one leaning out on its ribbon. While one is open, the picked
    /// one's place is empty and its log lies over a veil.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        string? focused = focus >= 0 && focus < rows.Count && !Chrome.Host.DialogOpen ? rows[focus].Key : null;
        var gangs = Career.Careers.Take(ListedGangs).ToList();
        string? flown = CareerRosterContent.LastFlown(Career, gangs);
        layers.Pictures.Add(CareerLogbookChrome.Picture("shelf", ShelfX, ShelfY, ShelfWidth, ShelfHeight));
        for (int i = 0; i <= gangs.Count; i++)
        {
            float x = SpineX(i, gangs.Count + 1);
            var row = rows.FirstOrDefault(r => r.X == x && r.Y == SpineY);
            var mark = row != null && row.Key == focused ? row : null;
            if (i == gangs.Count)
            {
                // The blank log's label shows the name typed so far, or what it asks for; opened, its place is empty.
                bool empty = _roster.Draft.Length == 0;
                if (!_blank)
                {
                    Chrome.ComposeSpine(layers, x, SpineY, blank: true, empty ? Lines.Text("career.name_the_gang") : _roster.Draft, mark,
                        colour: empty ? CareerLogbookChrome.Faded : null);
                }
            }
            else if (gangs[i] != _pick)
            {
                // The ribbon hangs out of the log's foot, drawn first so the spine covers its tucked top.
                bool marked = gangs[i] == flown;
                if (marked)
                {
                    layers.Pictures.Add(CareerLogbookChrome.Picture("ribbon", x + RibbonX, SpineY + SpineHeight - RibbonTuck, RibbonWidth, RibbonHeight));
                }

                Chrome.ComposeSpine(layers, x, SpineY, blank: false, CareerRosterContent.GangLabel(Career, gangs[i]), mark, lean: marked ? Lean : 0f);
            }
        }

        if (!Open)
        {
            return;
        }

        var log = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        log.Fills.Add(new BoardFill(0f, 0f, BoardFit.WideWidth, BoardFit.AuthoredHeight, 26, 15, 8, Veil));
        CareerLogbookChrome.ComposeOpenLog(log, OpenX, OpenY, OpenHalf, OpenHeight);
        if (_blank)
        {
            ComposeBlank(log, rows, focused);
        }
        else
        {
            ComposeGang(log);
        }

        foreach (var row in rows.Where(r => r.Key is OpenKey or ScuttleKey or CareerRosterPage.StartKey || r.Key.StartsWith(CareerRosterPage.OptionPrefix, StringComparison.Ordinal)))
        {
            Chrome.ComposePlaque(row, row.Key == focused, log);
        }

        layers.AddPage(log, 0f);
    }

    // Option row `row`'s top on the right page.
    private static float OptionY(int row) => Pages.Right.Y + Inset + OptionTop + (row * OptionPitch);

    // One arrow of an option row, a small plaque.
    private static OriginalRow OptionRow(string prefix, int row, string label, float x, float y, bool enabled) =>
        new(prefix + row.ToString(CultureInfo.InvariantCulture), label, OriginalRowKind.TextButton, x, y, StepButton, StepButton, enabled, 0, null);

    // The picked gang's name over its figures on the left page, what's next on the right.
    private void ComposeGang(BoardLayers log)
    {
        var (left, right) = Pages;
        float width = left.Width - (2f * Inset);
        CareerLogbookChrome.Write(log, _pick!.ToUpperInvariant(), left.X + Inset, left.Y + Inset, width, CareerLogbookChrome.RowSize, bold: true);
        CareerLogbookChrome.Write(log, Lines.Text("career.whats_next"), right.X + Inset, right.Y + Inset, width, CareerLogbookChrome.RowSize, bold: true);
        if (_peek is not { } peek)
        {
            CareerLogbookChrome.Write(log, Lines.Text("career.the_save_does_not"), left.X + Inset, left.Y + Inset + 26f, width, CareerLogbookChrome.DetailSize, bold: false);
            return;
        }

        var summary = CareerRosterContent.Summary(peek.State, peek.Saved);
        CareerLogbookChrome.Block(log, summary, left.X + Inset, left.Y + Inset + 26f, width, Pitch);
        CareerLogbookChrome.Block(log, CareerRosterContent.Options(peek.State.Options), left.X + Inset, left.Y + Inset + 34f + (summary.Count * Pitch), width, Pitch);
        CareerLogbookChrome.Block(log, CareerRosterContent.Next(peek.State), right.X + Inset, right.Y + Inset + 26f, width, Pitch);
    }

    // The blank log's left page: its heading, the prompt and the name box, with the name's refusal
    // in red under it. The right page holds the option rows' words beside their arrows, and START at its foot.
    private void ComposeBlank(BoardLayers log, IReadOnlyList<OriginalRow> rows, string? focused)
    {
        var (left, right) = Pages;
        float width = left.Width - (2f * Inset);
        CareerLogbookChrome.Write(log, Lines.Text("career.a_new_gang"), left.X + Inset, left.Y + Inset, width, CareerLogbookChrome.RowSize, bold: true);
        CareerLogbookChrome.Write(log, Lines.Text("career.name_the_gang_prompt"), left.X + Inset, left.Y + Inset + 28f, width, CareerLogbookChrome.DetailSize, bold: false);
        float words = right.X + Inset + (2f * StepButton) + 12f;
        for (int i = 0; i < CareerRosterContent.OptionRows; i++)
        {
            CareerLogbookChrome.Write(log, CareerRosterContent.OptionLine(_roster.Options, i), words, OptionY(i) + 4f, right.X + right.Width - Inset - words,
                CareerLogbookChrome.DetailSize, bold: false, CareerRosterContent.Steps(_roster.Options, i) ? null : CareerLogbookChrome.Faded);
        }

        if (rows.FirstOrDefault(r => r.Key == CareerRosterPage.NameKey) is not { } box)
        {
            return;
        }

        // The box is ruled in ink, since a fill lies under the page's picture; the focus mark stands round it.
        var ink = CareerLogbookChrome.Faded;
        float bx = box.X, by = box.Y, br = box.X + box.Width, bb = box.Y + box.Height;
        foreach (var (x1, y1, x2, y2) in new[] { (bx, by, br, by), (br, by, br, bb), (br, bb, bx, bb), (bx, bb, bx, by) })
        {
            log.Strokes.Add(new BoardStroke(x1, y1, x2, y2, ink.R, ink.G, ink.B, 1f));
        }

        bool typing = box.Key == focused;
        log.Lines.Add(new BoardLine(box.Label, bx + 6f, BoardLine.InkCentredTop(by, box.Height, CareerLogbookChrome.RowSize), box.Width - 12f,
            CareerLogbookChrome.RowSize, BoardInk.Row, Caret: typing ? new BoardCaret(40, 28, 20, 1f, box.Height - 6f) : null, Bold: true,
            Colour: CareerLogbookChrome.Ink));
        if (typing)
        {
            Chrome.ComposeFocus(box with { X = bx - 3f, Y = by - 3f, Width = box.Width + 6f, Height = box.Height + 6f }, log);
        }

        if (CareerRosterContent.Refusal(Career, _roster.Draft) is { } refusal)
        {
            CareerLogbookChrome.Write(log, refusal, box.X, box.Y + box.Height + 8f, width, CareerLogbookChrome.DetailSize, bold: true,
                CareerLogbookChrome.Alarm);
        }
    }
}
