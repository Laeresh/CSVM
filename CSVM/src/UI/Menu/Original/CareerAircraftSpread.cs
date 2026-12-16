using System;
using System.Collections.Generic;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Aircraft tab, the port's planes as a spread. BUY and SELL are paper tabs along the spread's top, as the
/// Market's are. BUY lists the shelf's airframes, SELL the found planes marked PRIZE and the gang's planes
/// (<see cref="CareerPortContent.AircraftLines"/>); BUY's heading line carries the port's <see cref="Market.PlaneMarkup"/>. The right page is the pick's sheet with BUY, SELL, or a prize's SELL and
/// KEEP. A KEEP on a full deck lays the port page's question over it. Every plaque keeps <see cref="CareerPortPage"/>'s key.
/// </summary>
internal sealed class CareerAircraftSpread : CareerLogbookPage
{
    /// <summary>The BUY and SELL paper tabs.</summary>
    public const string BuyKey = "LA_BUY";
    public const string SellKey = "LA_SELL";

    /// <summary>A table line's row on the left page ahead of its index; a press picks it.</summary>
    public const string ItemRowPrefix = "LA_ITEM_";

    // The paper tabs, as the Market's stand.
    private const float SubTabY = PageY - 20f;
    private const float SubTabWidth = 84f;
    private const float SubTabHeight = 22f;
    private const float SubTabGap = 6f;

    // The table: column heads at the body's top, then a line a row; the count or PRIZE, the name, the price.
    private const float RowPitch = 20f;
    private const float ListTop = BodyTop + 20f;
    private const float CountWidth = 44f;
    private const float NameX = CountWidth + 10f;
    private const float PriceWidth = 76f;

    // The sheet: the type line, the picture's box, the fit, the condition, then the price.
    private const float PictureTop = BodyTop + 20f;
    private const float PictureHeight = 72f;
    private const float FitTop = PictureTop + PictureHeight + 10f;
    private const float FitPitch = 15f;
    private const float ConditionTop = FitTop + (5f * FitPitch) + 6f;
    private const float PriceTop = ConditionTop + 36f;
    private const float RefusalY = PageFoot - FootPlaqueHeight - 22f;

    // The full deck's question: a plaque a gang plane under its two lines.
    private const float AskTop = BodyTop + 44f;
    private const float AskPitch = 32f;

    private static readonly BoardTint Paper = new(250, 246, 232);
    private static readonly BoardTint Shade = new(206, 192, 160);

    private readonly CareerPortPage _port;
    private readonly Scroll _table;
    private bool _sell;
    private int _pick;

    /// <summary>The Aircraft spread of <paramref name="router"/>'s, pressing through to <paramref name="port"/>.</summary>
    public CareerAircraftSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome, CareerPortPage port)
        : base(router, career, chrome, OriginalScreen.CareerAircraft)
    {
        _port = port ?? throw new ArgumentNullException(nameof(port));
        _table = new(chrome, CareerLogbookChrome.ListKey, right: false, ListTop, PageFoot);
    }

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        float x = TextX(right: false);
        rows.Add(new OriginalRow(BuyKey, Utils.Lines.Text("career_market.buy"), OriginalRowKind.TextButton, x, SubTabY, SubTabWidth, SubTabHeight, true, 0, null));
        rows.Add(new OriginalRow(SellKey, Utils.Lines.Text("career_market.sell"), OriginalRowKind.TextButton, x + SubTabWidth + SubTabGap, SubTabY, SubTabWidth, SubTabHeight, true, 0, null));
        var lines = Lines(state);
        foreach (int i in _table.Shown(lines.Count, RowPitch))
        {
            rows.Add(CareerLogbookChrome.ListRow(ItemRowPrefix, i, Cells(lines[i].Text)[1], x - 4f, _table.Y(i, RowPitch) - 2f) with
            { Width = TextWidth + 8f, Height = RowPitch - 2f });
        }

        // The question's rows are the port page's while it asks: a SELL a gang plane, then CANCEL.
        if (_port.Keeping != null)
        {
            var ask = CareerPortContent.TradeLines(Career, state, market: false, _port.Keeping, _ => { });
            float right = TextX(right: true);
            for (int i = 0; i < ask.Count - 1; i++)
            {
                var cells = Cells(ask[i].Text);
                rows.Add(new OriginalRow(CareerPortPage.TradeRowPrefix + Index(i), cells[1] + ", " + cells[2], OriginalRowKind.TextButton, right, AskTop + (i * AskPitch),
                    TextWidth, FootPlaqueHeight, ask[i].Why == null, 0, null));
            }

            rows.Add(FootPlaque(CareerPortPage.TradeRowPrefix + Index(ask.Count - 1), Utils.Lines.Text("career_market.cancel"), 1, 2, true));
            return;
        }

        if (Pick(lines) is not { } pick)
        {
            return;
        }

        var line = lines[pick];
        bool live = line.Why == null;
        if (line.KeepKey is { } keep)
        {
            rows.Add(FootPlaque(line.Key, Utils.Lines.Text("career_market.sell"), 0, 2, live));
            rows.Add(FootPlaque(keep, Utils.Lines.Text("career_market.keep"), 1, 2, true));
        }
        else
        {
            rows.Add(FootPlaque(line.Key, _sell ? Utils.Lines.Text("career_market.sell") : Utils.Lines.Text("career_market.buy"), 1, 2, live));
        }
    }

    /// <inheritdoc/>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (Career.Current is { } state)
        {
            lists.Add(_table.List(Lines(state).Count, RowPitch));
        }
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Key is BuyKey or SellKey)
        {
            Show(row.Key == SellKey, 0);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, ItemRowPrefix) is { } item)
        {
            _pick = item;
            return;
        }

        // The port page reads a trade key against its market's or sale's table, or, while it asks, the question's.
        if (_port.Keeping == null)
        {
            _port.TurnTo(_sell ? CareerPortPage.SellPage : CareerPortPage.MarketPage);
        }

        _port.Activate(row);
    }

    /// <summary>The picked table line, none while the full deck's question asks.</summary>
    public override string? PickKey()
    {
        if (_port.Keeping != null || Career.Current is not { } state)
        {
            return null;
        }

        var lines = Lines(state);
        if (Pick(lines) is not { } pick)
        {
            return null;
        }

        _table.Reveal(pick, lines.Count, RowPitch);
        return ItemRowPrefix + Index(pick);
    }

    /// <summary>BUY or SELL, then a prize's KEEP.</summary>
    public override IEnumerable<string> PickActions()
    {
        var lines = Career.Current is { } state ? Lines(state) : new();
        return Pick(lines) is not { } pick ? Array.Empty<string>()
            : lines[pick].KeepKey is { } keep ? new[] { lines[pick].Key, keep } : new[] { lines[pick].Key };
    }

    /// <summary>Back puts the full deck's question away, keeping no plane; otherwise it is the router's.</summary>
    public override bool Back() => ClickOff();

    /// <summary>A click off every row puts the question away, as its CANCEL does.</summary>
    public override bool ClickOff()
    {
        if (_port.Keeping == null)
        {
            return false;
        }

        _port.TurnTo(CareerPortPage.SellPage);
        return true;
    }

    /// <summary>The sub-tab's heading and column heads over its table; the pick's sheet, or the question, on the right.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        float left = TextX(right: false), right = TextX(right: true);
        var lines = Lines(state);
        ComposeHeading(layers, _sell ? Utils.Lines.Text("career_market.the_deck") : Utils.Lines.Text("career_market.aircraft_on_offer"), right: false);

        // The count's place on the heading line: a week's few airframes never fill BUY's table, so the two never meet.
        if (!_sell)
        {
            layers.Lines.Add(new BoardLine(Utils.Lines.Format("career_market.markup", Index(state.Market.PlaneMarkup)), left, HeadingTop + 6f, TextWidth, DetailSize, BoardInk.Row,
                Justify: BoardJustify.Right, Colour: Faded));
        }

        _table.ComposeCount(layers, lines.Count, RowPitch);
        _table.ComposeBar(layers, lines.Count, RowPitch);
        ComposeCells(layers, new[] { _sell ? string.Empty : Utils.Lines.Text("career_market.shelf"), Utils.Lines.Text("career_market.plane"), Utils.Lines.Text("career.price") }, left, BodyTop, Faded, bold: true);
        if (_port.Keeping is { } keeping)
        {
            ComposeQuestion(layers, state, keeping, right);
            return;
        }

        if (Pick(lines) is not { } pick)
        {
            return;
        }

        var line = lines[pick];
        var plane = line.Plane;
        string type = Career.AirframeLabel(plane.Build.Airframe);
        ComposeHeading(layers, _sell ? plane.Build.Name : type, right: true);
        Write(layers, line.KeepKey != null ? Utils.Lines.Format("career_market.prize_a_found_aboard", type) : _sell ? Utils.Lines.Format("career_market.on_the_deck", type) : line.Used ? Utils.Lines.Format("career_market.plane_used", type) : Utils.Lines.Format("career_market.in_its_stock_fit", type),
            right, BodyTop, TextWidth, DetailSize, bold: false, Faded);

        // No art of the planes yet: a plain box holds the picture's place.
        layers.Fills.Add(new BoardFill(right, PictureTop, TextWidth, PictureHeight, Faded.R, Faded.G, Faded.B, 0.12f));
        layers.Fills.Add(new BoardFill(right, PictureTop, TextWidth, PictureHeight, Faded.R, Faded.G, Faded.B, Border: true));
        layers.Lines.Add(new BoardLine(type.ToUpperInvariant(), right, BoardLine.InkCentredTop(PictureTop, PictureHeight, DetailSize), TextWidth, DetailSize, BoardInk.Row,
            Justify: BoardJustify.Center, Colour: Faded));

        var fit = CareerHangarContent.FitLines(plane);
        for (int i = 0; i < fit.Count; i++)
        {
            Write(layers, fit[i], right, FitTop + (i * FitPitch), TextWidth, DetailSize, bold: false);
        }

        Block(layers, new[] { CareerHangarContent.ConditionLine(state, plane) }, right, ConditionTop, TextWidth, 13f);
        Write(layers, _sell ? Utils.Lines.Format("career_market.the_port_pays", Cells(line.Text)[2]) : Utils.Lines.Format("career_market.price_of", Cells(line.Text)[2]), right, PriceTop, TextWidth, RowSize, bold: true);
        layers.Lines.Add(new BoardLine(CareerHangarContent.UpkeepLine(state.Tunes.UpkeepOf(plane)), right, PriceTop, TextWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Faded));
        if (line.Why is { } why)
        {
            Write(layers, why + ".", right, RefusalY, TextWidth, DetailSize, bold: false, Alarm);
        }
    }

    /// <summary>A sub-tab draws as a paper tab, the showing one pale. A table line is a list row with its three cells,
    /// washed while picked. Every other row is a plaque.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        if (row.Key is BuyKey or SellKey)
        {
            bool on = (row.Key == SellKey) == _sell;
            var tint = on ? Paper : Shade;
            layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, tint.R, tint.G, tint.B));
            layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 58, 47, 31, Border: true));
            layers.Lines.Add(new BoardLine(row.Label, row.X, BoardLine.InkCentredTop(row.Y, row.Height, DetailSize), row.Width, DetailSize, BoardInk.Row,
                Justify: BoardJustify.Center, Bold: true, Colour: on ? Ink : Faded));
            if (focused)
            {
                Chrome.ComposeFocus(row, layers);
            }

            return;
        }

        if (OriginalWidgets.Indexed(row.Key, ItemRowPrefix) is { } item && Career.Current is { } state && Lines(state) is var lines && item < lines.Count)
        {
            Chrome.ComposeListRow(row with { Label = string.Empty }, focused, item == Pick(lines), layers);
            ComposeCells(layers, Cells(lines[item].Text), row.X + 4f, row.Y + 2f, lines[item].Why == null ? Ink : Faded, bold: false);
            return;
        }

        Chrome.ComposePlaque(row, focused, layers);
    }

    /// <summary>Shows the BUY table, or SELL's, at its top with line <paramref name="pick"/> picked, no question asking.</summary>
    internal void Show(bool sell, int pick)
    {
        (_sell, _pick) = (sell, pick);
        _table.Reveal(0, 1, RowPitch);
        _port.TurnTo(CareerPortPage.SellPage);
    }

    private static string Index(int i) => i.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // A table line's three cells: the count or PRIZE, the name and the price.
    private static string[] Cells(string text) => text.Split('\t');

    // The count right-aligned in its column, the name after it and the price against the writing's right edge.
    private static void ComposeCells(BoardLayers layers, IReadOnlyList<string> cells, float x, float y, BoardTint ink, bool bold)
    {
        layers.Lines.Add(new BoardLine(cells[0], x, y, CountWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Bold: bold, Colour: ink));
        Write(layers, cells[1], x + NameX, y, TextWidth - NameX - PriceWidth - 6f, DetailSize, bold, ink);
        layers.Lines.Add(new BoardLine(cells[2], x + TextWidth - PriceWidth, y, PriceWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Bold: bold, Colour: ink));
    }

    // The full deck's question on a sheet over the right page: what it asks, and its refusals over CANCEL. The rows are
    // the gang planes' SELLs.
    private void ComposeQuestion(BoardLayers layers, CareerState state, int keeping, float x)
    {
        layers.Fills.Add(new BoardFill(RightPageX + 10f, PageY + 6f, PageWidth - 20f, PageHeight - 8f, Paper.R, Paper.G, Paper.B));
        layers.Fills.Add(new BoardFill(RightPageX + 10f, PageY + 6f, PageWidth - 20f, PageHeight - 8f, 58, 47, 31, Border: true));
        ComposeHeading(layers, Utils.Lines.Text("career_market.the_deck_is_full"), right: true);
        var found = state.Spoils.FoundPlanes[keeping];
        Block(layers, new[] { Utils.Lines.Format("career_market.sell_a_plane_to", found.Build.Name) }, x, BodyTop, TextWidth, 14f);
        var ask = CareerPortContent.TradeLines(Career, state, market: false, keeping, _ => { });
        if (ask.Find(a => a.Why != null).Why is { } why)
        {
            Write(layers, why + ".", x, RefusalY, TextWidth, DetailSize, bold: false, Alarm);
        }
    }

    // The showing sub-tab's table.
    private List<CareerPortContent.AircraftLine> Lines(CareerState state) => CareerPortContent.AircraftLines(Career, state, _sell);

    // The picked line, held on the table as lines go; none on an empty table.
    private int? Pick(List<CareerPortContent.AircraftLine> lines) => lines.Count == 0 ? null : Math.Min(_pick, lines.Count - 1);
}
