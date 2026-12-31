using System;
using System.Collections.Generic;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Ledger tab, the ledger page as a spread. THIS WEEK down the left page: the week's cash in and out, then
/// each kind of entry's total. THE LEDGER down the right: the cash and the debt, then every day's entries summed by kind,
/// newest first, a line each. Every line is <see cref="CareerLedgerContent"/>'s. The lines are writing that takes no
/// cursor (F71), scrolled like a page by the wheel, the right stick and an up or down press.
/// </summary>
internal sealed class CareerLedgerSpread : CareerLogbookPage
{
    // A line of the totals, the cash and the debt. A kind's, low enough for a week of every kind. An entry's. The gap under the totals.
    private const float LinePitch = 17f;
    private const float KindPitch = 15f;
    private const float EntryPitch = 20f;
    private const float Gap = 10f;
    private const float ListTop = BodyTop + (2f * LinePitch) + Gap;

    private readonly Scroll _entries;

    /// <summary>The Ledger spread of <paramref name="router"/>'s.</summary>
    public CareerLedgerSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerLedger) =>
        _entries = new(chrome, CareerLogbookChrome.ListKey, right: true, ListTop, PageFoot);

    /// <inheritdoc/>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (Career.Current is { } state)
        {
            lists.Add(_entries.List(CareerLedgerContent.Entries(state).Count, EntryPitch));
        }
    }

    /// <summary>Up or down scrolls the entries a line while they can, whatever the cursor stands on. The page has no row
    /// of its own, so the press would move nothing else.</summary>
    public override bool StepVertical(int direction)
    {
        if (Career.Current is not { } state || direction == 0)
        {
            return false;
        }

        var list = _entries.List(CareerLedgerContent.Entries(state).Count, EntryPitch);
        int top = list.Window.TopAfterWheel(Math.Sign(direction));
        if (top == list.Window.Top)
        {
            return false;
        }

        list.ScrollTo(top);
        return true;
    }

    /// <summary>The week's totals and kinds on the left; the cash, the debt and each showing entry on the right.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        float left = TextX(right: false), right = TextX(right: true);
        ComposeHeading(layers, Lines.Text("career.this_week"), right: false);
        var (moneyIn, moneyOut) = CareerLedgerContent.Week(state);
        Write(layers, moneyIn, left, BodyTop, TextWidth, RowSize, bold: true);
        Write(layers, moneyOut, left, BodyTop + LinePitch, TextWidth, RowSize, bold: true);
        float y = ListTop;
        foreach (var (kind, amount, cost) in CareerLedgerContent.WeekByKind(state))
        {
            Write(layers, kind, left, y, TextWidth, DetailSize, bold: false);
            Amount(layers, amount, cost, left, y);
            y += KindPitch;
        }

        ComposeHeading(layers, Lines.Text("career.the_ledger"), right: true);
        Write(layers, Lines.Format("career.cash", CareerWords.Money(state.Ledger.Cash)), right, BodyTop, TextWidth, RowSize, bold: true);
        Write(layers, Lines.Format("career.debt", CareerWords.Money(state.Ledger.Debt)), right, BodyTop + LinePitch, TextWidth, RowSize, bold: true);
        var entries = CareerLedgerContent.Entries(state);
        _entries.ComposeBar(layers, entries.Count, EntryPitch);
        foreach (int n in _entries.Shown(entries.Count, EntryPitch))
        {
            float top = _entries.Y(n, EntryPitch);
            Write(layers, entries[n].Head, right, top, TextWidth, DetailSize, bold: false);
            Amount(layers, entries[n].Amount, entries[n].Cost, right, top);
        }
    }

    // An amount against the writing's right edge, red where it cost the gang.
    private static void Amount(BoardLayers layers, string amount, bool cost, float x, float y) =>
        layers.Lines.Add(new BoardLine(amount, x, y, TextWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: cost ? Alarm : Ink));
}
