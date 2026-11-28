using System;
using System.Collections.Generic;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Ledger tab, the ledger page as a spread. THIS WEEK down the left page: the week's cash in and out, then
/// each kind of entry's total. THE LEDGER down the right: the cash and the debt, then every entry, newest first, a row
/// each, scrolled once they run past the page. Every line is <see cref="CareerLedgerContent"/>'s. The rows do nothing
/// on a press; the scrapbook page's REPUTATION is the Standing tab and its BACK the Back command.
/// </summary>
internal sealed class CareerLedgerSpread : CareerLogbookPage
{
    /// <summary>An entry's row key ahead of its index, newest first, as <c>CL_ENTRY_0</c>.</summary>
    public const string EntryRowPrefix = "CL_ENTRY_";

    // A line of the totals, the kinds, the cash and the debt; an entry's row; the gap under the two totals.
    private const float LinePitch = 17f;
    private const float EntryPitch = 20f;
    private const float Gap = 10f;
    private const float ListTop = BodyTop + (2f * LinePitch) + Gap;

    private readonly Scroll _entries = new(CareerScrapbookPage.ListKey, right: true, ListTop, PageFoot);

    /// <summary>The Ledger spread of <paramref name="router"/>'s.</summary>
    public CareerLedgerSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerLedger)
    {
    }

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        var entries = CareerLedgerContent.Entries(state);
        float x = TextX(right: true) - 4f;
        foreach (int n in _entries.Shown(entries.Count, EntryPitch))
        {
            rows.Add(CareerChrome.ListRow(EntryRowPrefix, n, entries[n].Head, x, _entries.Y(n, EntryPitch) - 2f) with { Width = TextWidth + 8f, Height = EntryPitch - 2f });
        }
    }

    /// <inheritdoc/>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (Career.Current is { } state)
        {
            lists.Add(_entries.List(state.Ledger.Entries.Count, EntryPitch));
        }
    }

    /// <summary>The week's totals and kinds on the left; the cash, the debt and each showing entry's amount on the right.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        float left = TextX(right: false), right = TextX(right: true);
        ComposeHeading(layers, "THIS WEEK", right: false);
        var (moneyIn, moneyOut) = CareerLedgerContent.Week(state);
        Write(layers, moneyIn, left, BodyTop, TextWidth, RowSize, bold: true);
        Write(layers, moneyOut, left, BodyTop + LinePitch, TextWidth, RowSize, bold: true);
        float y = ListTop;
        foreach (var (kind, amount, cost) in CareerLedgerContent.WeekByKind(state))
        {
            Write(layers, kind, left, y, TextWidth, DetailSize, bold: false);
            Amount(layers, amount, cost, left, y);
            y += LinePitch;
        }

        ComposeHeading(layers, "THE LEDGER", right: true);
        Write(layers, "Cash " + CareerWords.Money(state.Ledger.Cash), right, BodyTop, TextWidth, RowSize, bold: true);
        Write(layers, "Debt " + CareerWords.Money(state.Ledger.Debt), right, BodyTop + LinePitch, TextWidth, RowSize, bold: true);
        var entries = CareerLedgerContent.Entries(state);
        _entries.ComposeCount(layers, entries.Count, EntryPitch);
        _entries.ComposeBar(layers, entries.Count, EntryPitch);
        foreach (var row in rows)
        {
            if (OriginalWidgets.Indexed(row.Key, EntryRowPrefix) is { } at && at < entries.Count)
            {
                Amount(layers, entries[at].Amount, entries[at].Cost, row.X + 4f, row.Y + 2f);
            }
        }
    }

    /// <summary>An entry draws as a page's plain list row, in the left page's type, never washed: the spread picks nothing.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers) =>
        Chrome.ComposeListRow(row, focused, picked: false, layers, plain: true);

    // An amount against the writing's right edge, red where it cost the gang.
    private static void Amount(BoardLayers layers, string amount, bool cost, float x, float y) =>
        layers.Lines.Add(new BoardLine(amount, x, y, TextWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: cost ? Alarm : Ink));
}
