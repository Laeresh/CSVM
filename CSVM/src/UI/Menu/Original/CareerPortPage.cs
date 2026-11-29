using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerChrome;
using static CSVM.UI.Menu.Original.CareerPortContent;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's port, whose page plaque steps through four pages. They are the ammunition shelf, the market,
/// the sale page that also settles the prizes, and the zeppelin's modules. The page keeps which of them shows, the
/// scrolled table's top and the found plane a KEEP IT asks about. Its words are those of
/// <see cref="CareerPortContent"/>, <see cref="CareerPrizesContent"/> and <see cref="CareerZeppelinContent"/>.
/// </summary>
internal sealed class CareerPortPage : CareerScrapbookPage
{
    public const string ShelfRowPrefix = "CS_SHELF_";
    public const string TradeRowPrefix = "CS_TRADE_";
    public const string PortPageKey = "CS_PAGE";

    /// <summary>A module's upgrade row on the port's zeppelin page, indexed by <see cref="ZeppelinModule"/>.</summary>
    public const string ModuleRowPrefix = "CZ_MODULE_";
    public const string CellsYardKey = "CZ_CELLS_YARD";
    public const string CellsQueueKey = "CZ_CELLS_QUEUE";

    /// <summary>The market's and the sale's page, indices into the pages the plaque steps through.</summary>
    public const int MarketPage = 1;
    public const int SellPage = 2;

    /// <summary>The zeppelin's page, the port's last: the bridge's plaque column has no slot left on the paper.</summary>
    public const int ZeppelinPage = 3;

    // The zeppelin page's tighter pitch: nine modules and the two cell rows end above the plaques.
    private const float ZeppelinRowHeight = 20f;

    // The port's lines under the page plaque, and the refusals' red line under them.
    private const float PortFootTop = 466f;
    private const float RefusalTop = PortFootTop + (2f * LinePitch);

    // The zeppelin table's columns from the row's left: the level, the system, the days, and the
    // price against the row's right edge.
    private const float ZeppelinLevelColumn = 40f;
    private const float ZeppelinSystemColumn = 120f;
    private const float ZeppelinDaysColumn = 50f;
    private const float ZeppelinPriceColumn = 76f;

    // The port's four pages, which its page plaque steps through.
    private static readonly string[] PortPages = { "AMMUNITION", "MARKET", "SELL", "ZEPPELIN" };

    // The page showing, an index into PortPages.
    private int _portPage;

    // The first row the market's or the sale's table shows.
    private int _listTop;

    // The found plane whose KEEP IT, the deck full, has the sale page ask which gang plane to sell.
    private int? _keeping;

    /// <summary>The port of <paramref name="router"/>'s.</summary>
    public CareerPortPage(OriginalCareerScreen router, CareerFeature career, CareerChrome chrome)
        : base(router, career, chrome)
    {
    }

    /// <inheritdoc/>
    public override OriginalScreen Screen => OriginalScreen.CareerPort;

    /// <summary>The found plane a KEEP IT on a full deck asks about while it still waits, else null.</summary>
    internal int? Keeping => Career.Current is { } state ? CareerPrizesContent.Keeping(state, _keeping) : null;

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        if (_portPage == ZeppelinPage)
        {
            // The modules' upgrades and the wrecked cells' repairs, each a table row on the left page.
            var yard = ZeppelinRows(state);
            for (int i = 0; i < yard.Count; i++)
            {
                rows.Add(new OriginalRow(yard[i].Key, yard[i].Text, OriginalRowKind.ListRow, LeftX, ListTop + (i * ZeppelinRowHeight),
                    RowWidth, ZeppelinRowHeight, yard[i].Why == null, 0, null));
            }

            rows.Add(Chrome.Plaque(PortPageKey, PortPages[0], 3));
        }
        else if (_portPage > 0)
        {
            // The market's or the sale's table down the left page, the window of it that shows.
            var trade = TradeLines(state);
            foreach (int i in Shown(ref _listTop, trade.Count, ListedShelf))
            {
                rows.Add(ListRow(TradeRowPrefix, i, trade[i].Text, LeftX, ListTop + ((i - _listTop) * RowHeight), trade[i].Why == null));
            }

            rows.Add(Chrome.Plaque(PortPageKey, PortPages[(_portPage + 1) % PortPages.Length], 3));
        }
        else
        {
            // Rounds down the left page, rockets down the right, packed at the row height so four
            // calibres' sixteen lines fit.
            var shelf = ShelfLines(state);
            int rounds = shelf.Count(s => s.Rounds != null);
            for (int i = 0; i < shelf.Count; i++)
            {
                bool left = i < rounds;
                rows.Add(ListRow(ShelfRowPrefix, i, ShelfText(Career, state, shelf[i]), left ? LeftX : RightX,
                    ListTop + ((left ? i : i - rounds) * RowHeight), Price(state, shelf[i]) <= state.Ledger.Cash));
            }

            rows.Add(Chrome.Plaque(PortPageKey, PortPages[1], 3));
        }

        rows.Add(Chrome.Corner(PageBackKey, "BACK", right: true));
    }

    /// <inheritdoc/>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (_portPage is > 0 and < ZeppelinPage && Career.Current is { } state)
        {
            // No bar: the wheel and a walk off the window's end scroll it.
            lists.Add(new OriginalList(CareerScrapbookPage.ListKey, TableWindow(LeftX, ListTop, TradeLines(state).Count, ListedShelf, _listTop), top => _listTop = top));
        }
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, ShelfRowPrefix) is { } item && Career.Current is { } withShelf)
        {
            var lines = ShelfLines(withShelf);
            if (item < lines.Count)
            {
                _ = Buy(Career, lines[item]);
            }

            return;
        }

        if (OriginalWidgets.Indexed(row.Key, TradeRowPrefix) is { } deal && Career.Current is { } trading)
        {
            var lines = TradeLines(trading);
            if (deal < lines.Count)
            {
                lines[deal].Act();
            }

            return;
        }

        if (row.Key.StartsWith("CZ_", StringComparison.Ordinal) && Career.Current is { } moored)
        {
            ZeppelinRows(moored).Find(z => z.Key == row.Key).Act?.Invoke();
            return;
        }

        switch (row.Key)
        {
            case PortPageKey:
                (_portPage, _listTop, _keeping) = ((_portPage + 1) % PortPages.Length, 0, null);
                break;
            case PageBackKey:
                Router.OpenBridge();
                break;
        }
    }

    /// <inheritdoc/>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        ComposePort(state, rows, focus, layers);
        if (_portPage is > 0 and < ZeppelinPage)
        {
            Counted(layers, _listTop, TradeLines(state).Count, ListedShelf, LeftX, ListTop + (ListedShelf * RowHeight) + 4f);
        }
    }

    /// <summary>A zeppelin row as a table of its four cells, else the chrome's way.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Kind == OriginalRowKind.ListRow && row.Key.StartsWith("CZ_", StringComparison.Ordinal))
        {
            Chrome.Mark(row, focused, layers);
            ZeppelinCells(layers, row.Label, row.X + 2f, row.Y + 1f, row.Enabled ? BoardInk.Row : BoardInk.Detail);
            return;
        }

        base.ComposeRow(row, focused, index, layers);
    }

    /// <summary>Opens the port on its first page, no prize asking.</summary>
    public void Open()
    {
        (_portPage, _listTop, _keeping) = (0, 0, null);
        Host.Open(OriginalScreen.CareerPort);
    }

    /// <summary>Turns the showing port to <paramref name="page"/>, at its table's top with no prize asking.</summary>
    public void TurnTo(int page) => (_portPage, _listTop, _keeping) = (page, 0, null);

    // A zeppelin table row from its four tab-separated cells: the level, the system, the days and the
    // price. The numbers stand right-aligned in their columns.
    private static void ZeppelinCells(BoardLayers layers, string label, float x, float y, BoardInk ink, bool bold = false)
    {
        var cells = label.Split('\t');
        float size = bold ? SmallFont : BodyFont;
        layers.Lines.Add(new BoardLine(cells[0], x, y, ZeppelinLevelColumn, size, ink, Justify: BoardJustify.Right, Bold: bold));
        layers.Lines.Add(new BoardLine(cells[1], x + ZeppelinLevelColumn + 10f, y, ZeppelinSystemColumn, size, ink, Bold: bold) { Marquee = true });
        float days = ZeppelinLevelColumn + 10f + ZeppelinSystemColumn;
        layers.Lines.Add(new BoardLine(cells[2], x + days, y, ZeppelinDaysColumn, size, ink, Justify: BoardJustify.Right, Bold: bold));
        float price = RowWidth - 4f - ZeppelinPriceColumn;
        layers.Lines.Add(new BoardLine(cells[3], x + price, y, ZeppelinPriceColumn, size, ink, Justify: BoardJustify.Right, Bold: bold));
    }

    // The zeppelin page's rows keyed: a module's by its index, the cells' yard and shop repairs by their keys.
    private List<(string Key, string Text, string? Why, Func<bool> Act, string[] Tip)> ZeppelinRows(CareerState state) =>
        CareerZeppelinContent.Rows(Career, state).Select(r => (
            r.Module is { } module ? ModuleRowPrefix + ((int)module).ToString(CultureInfo.InvariantCulture) : r.InShop ? CellsQueueKey : CellsYardKey,
            r.Text, r.Why, r.Act, r.Tip)).ToList();

    // The market's or the sale's table rows, the sale's led by the prizes.
    private List<(string Text, string? Why, Func<bool> Act)> TradeLines(CareerState state) =>
        CareerPortContent.TradeLines(Career, state, _portPage == MarketPage, CareerPrizesContent.Keeping(state, _keeping), Ask);

    // The sale page's prize rows with their tags.
    private List<(string Text, string? Why, Func<bool> Act, string[] Tag)> PrizeLines(CareerState state) =>
        CareerPrizesContent.Lines(Career, state, CareerPrizesContent.Keeping(state, _keeping), Ask);

    // A KEEP IT's asking: a found plane starts it at the table's top, null ends it.
    private void Ask(int? found)
    {
        _keeping = found;
        if (found != null)
        {
            _listTop = 0;
        }
    }

    private void ComposePort(CareerState state, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        // Every page names the port under the page plaque, and the broker while one is there.
        Line(layers, PortLine(state), RightX, PortFootTop, SmallFont, BoardInk.Detail);
        if (BrokerLine(state) is { } broker)
        {
            Line(layers, broker, RightX, PortFootTop + LinePitch, SmallFont, BoardInk.Detail);
        }

        if (_portPage == ZeppelinPage)
        {
            ComposeZeppelin(state, rows, focus, layers);
            return;
        }

        Refusals(layers, _portPage > 0 ? TradeLines(state).Select(t => t.Why) : ShelfLines(state).Select(s => Short(state, Price(state, s))), RightX, RefusalTop);

        if (_portPage > 0)
        {
            Line(layers, _portPage == MarketPage ? "THE MARKET" : "SELL", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
            Line(layers, _portPage == MarketPage ? "Bare airframes, guns by the barrel, engines." : SalePays(state),
                LeftX, BodyTop, SmallFont, BoardInk.Detail);
            if (_portPage == SellPage)
            {
                ComposePrizes(state, rows, focus, layers);
            }

            return;
        }

        Line(layers, "THE PORT", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        Line(layers, "Gun rounds, by the hundred.", LeftX, BodyTop, SmallFont, BoardInk.Detail);
        Line(layers, "ROCKETS", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        if (!ShelfLines(state).Any(s => s.Rocket != null))
        {
            Line(layers, "None in stock until payday.", RightX, BodyTop, SmallFont, BoardInk.Detail);
        }
    }

    // The zeppelin page's heading, the table's column heads and rules, and its lines under the rows.
    // The focused row's tag says what it does.
    private void ComposeZeppelin(CareerState state, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        var yard = ZeppelinRows(state);
        Line(layers, "THE ZEPPELIN", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        ZeppelinCells(layers, "Level\tSystem\tDays\tPrice", LeftX + 2f, BodyTop + 6f, BoardInk.Detail, bold: true);
        layers.Fills.Add(new BoardFill(LeftX, ListTop - 2f, RowWidth, 1f, 84, 58, 38, 0.8f));
        for (int i = 1; i <= yard.Count; i++)
        {
            layers.Fills.Add(new BoardFill(LeftX, ListTop + (i * ZeppelinRowHeight) - 1f, RowWidth, 1f, 84, 58, 38, 0.25f));
        }

        // The yard's work and the port's lines already say why every row is greyed, so only the rest is named.
        Refusals(layers, yard.Select(z => z.Why).Where(w => w is NoCash or QueuedCells or NoMechanic), RightX, RefusalTop);

        // The pointer's row takes the tag before the focus, since a greyed row never holds the focus.
        int tip = Host.HoveredRow is >= 0 and var over && over < rows.Count && rows[over].Key.StartsWith("CZ_", StringComparison.Ordinal) ? over : focus;
        if (tip >= 0 && tip < rows.Count && !Host.DialogOpen && yard.FindIndex(z => z.Key == rows[tip].Key) is >= 0 and var at)
        {
            var row = rows[tip];
            OriginalTooltip.Compose(layers, row.X + row.Width, row.Y + (row.Height / 2f), yard[at].Tip, SmallFont,
                (RightX, BodyTop, LeftX + PickWidth - RightX, PlaqueTop + (ZeppelinPage * PlaquePitch) - 8f - BodyTop));
        }

        var lines = CareerZeppelinContent.Lines(state);
        float top = ListTop + (yard.Count * ZeppelinRowHeight) + 12f;
        for (int i = 0; i < lines.Count; i++)
        {
            Line(layers, lines[i], LeftX, top + (i * LinePitch), SmallFont, BoardInk.Row);
        }
    }

    // The sale page's right page: the hold's and the brig's counts, then the focused prize row's tag
    // under them, above the page plaque.
    private void ComposePrizes(CareerState state, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        Line(layers, "PRIZES", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var lines = CareerPrizesContent.Counts(state, CareerPrizesContent.Keeping(state, _keeping));

        // Under the sale page's own line, which the broker's words run across the gutter.
        for (int i = 0; i < lines.Count; i++)
        {
            Line(layers, lines[i], RightX, ListTop + (i * CaptionPitch), SmallFont, BoardInk.Row);
        }

        var prizes = PrizeLines(state);
        if (focus >= 0 && focus < rows.Count && !Host.DialogOpen && OriginalWidgets.Indexed(rows[focus].Key, TradeRowPrefix) is { } at && at < prizes.Count)
        {
            var row = rows[focus];
            float top = ListTop + (lines.Count * CaptionPitch) + 8f;
            OriginalTooltip.Compose(layers, row.X + row.Width, row.Y + (row.Height / 2f), prizes[at].Tag, SmallFont,
                (LeftX, top, PickWidth, PlaqueTop + (ZeppelinPage * PlaquePitch) - top));
        }
    }
}
