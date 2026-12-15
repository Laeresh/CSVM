using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Bindings;
using CSVM.Display;
using CSVM.Flight.Weapons;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Market tab, the prototype's market (PLAN-career-logbook C39). One table holds the shelf's and the hold's
/// ammunition, parts and cargo (<see cref="CareerMarketContent.Items"/>), filtered by paper tabs along the left page's top.
/// The picked line stands on the right page with its text, its figures and BUY, BUY ALL, SELL and SELL ALL. A press on a
/// line picks it, and from a key or a pad goes on to BUY. A double-click on a line's Shelf cell buys one, on its Hold cell
/// sells one. Shift with a click there or on BUY or SELL moves ten.
/// </summary>
internal sealed class CareerMarketSpread : CareerLogbookPage
{
    /// <summary>A filter tab ahead of its <see cref="MarketFilter"/>.</summary>
    public const string FilterPrefix = "LM_FILTER_";

    /// <summary>A table line's row on the left page ahead of its index; a press picks it.</summary>
    public const string ItemRowPrefix = "LM_ITEM_";

    /// <summary>The right page's four buttons.</summary>
    public const string BuyKey = "LM_BUY";
    public const string BuyAllKey = "LM_BUY_ALL";
    public const string SellKey = "LM_SELL";
    public const string SellAllKey = "LM_SELL_ALL";

    /// <summary>The flavour text's scrolled list.</summary>
    public const string ProseKey = "LM_PROSE";

    // The paper tabs stand up from the left page's top edge over the leather.
    private const float SubTabY = PageY - 20f;
    private const float SubTabHeight = 22f;
    private const float SubTabGap = 6f;

    // The table: its column heads at the body's top, then a line a row. Hold and Shelf stand right-aligned either side of
    // the name, the price against the writing's right edge.
    private const float RowPitch = 20f;
    private const float ListTop = BodyTop + 20f;
    private const float CountWidth = 34f;
    private const float NameX = CountWidth + 8f;
    private const float PriceWidth = 64f;
    private const float ShelfWidth = 34f;
    private const float ShelfX = TextWidth - PriceWidth - 8f - ShelfWidth;

    // The right page from the top: the text, its figures as bars and the facts. At the foot stand the port's lines, the
    // refusal and the two rows of buttons.
    private const float ProsePitch = 14f;
    private const int ProseLines = 5;
    private const float ProseFoot = BodyTop + (ProseLines * ProsePitch);
    private const float StatPitch = 28f;
    private const float StatBarDrop = 19f;
    private const float StatBar = 5f;
    private const float FactPitch = 16f;
    private const float ButtonGap = 8f;
    private const float SellRowY = PageFoot - FootPlaqueHeight;
    private const float BuyRowY = SellRowY - FootPlaqueHeight - ButtonGap;
    private const float RefusalY = BuyRowY - 18f;
    private const float PortTop = RefusalY - 34f;

    // ⚠ An estimate of the note type's mean glyph width, which the text is wrapped by. The renderer wraps no further, so a
    // line the estimate makes too long runs past the box. Kept above the tags' estimate for that reason.
    private const float Glyph = 0.52f;

    private static readonly BoardTint Paper = new(250, 246, 232);
    private static readonly BoardTint Shade = new(206, 192, 160);

    private readonly Scroll _table;
    private readonly Scroll _prose;
    private readonly Lazy<Func<string, WeaponDef?>> _weapons;
    private MarketFilter _filter;
    private int _pick;
    private string? _pickKey;

    // ⚠ The table as BuildRows last built it. Lists, Compose and every ComposeRow read it; building it per row held a frame
    // at 22 builds. Only BuildRows rebuilds it, so the shell's every ask for rows sees the state as it stands.
    private List<MarketItem>? _built;
    private CareerState? _builtFor;

    /// <summary>The Market spread of <paramref name="router"/>'s.</summary>
    public CareerMarketSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerPort)
    {
        _weapons = new Lazy<Func<string, WeaponDef?>>(() => Weapons(chrome));
        _table = new(chrome, ListKey, right: false, ListTop, PageFoot);
        _prose = new(chrome, ProseKey, right: true, BodyTop, ProseFoot);
    }

    /// <summary>The filter showing.</summary>
    public MarketFilter Filter => _filter;

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        float x = TextX(right: false), tab = (TextWidth - ((CareerMarketContent.FilterWords.Count - 1) * SubTabGap)) / CareerMarketContent.FilterWords.Count;
        for (int f = 0; f < CareerMarketContent.FilterWords.Count; f++)
        {
            rows.Add(new OriginalRow(FilterPrefix + f.ToString(CultureInfo.InvariantCulture), CareerMarketContent.FilterWords[f], OriginalRowKind.TextButton,
                x + (f * (tab + SubTabGap)), SubTabY, tab, SubTabHeight, true, 0, null));
        }

        _built = null;
        var items = Items(state);
        foreach (int i in _table.Shown(items.Count, RowPitch))
        {
            rows.Add(ListRow(ItemRowPrefix, i, items[i].Name, x - 4f, _table.Y(i, RowPitch) - 2f) with { Width = TextWidth + 8f, Height = RowPitch - 2f });
        }

        if (Pick(items) is not { } pick)
        {
            return;
        }

        var item = items[pick];
        float right = TextX(right: true), half = (TextWidth - ButtonGap) / 2f;
        bool buys = CareerMarketContent.BuyCount(state, item, 1) > 0, sells = item.Held > 0;
        rows.Add(Button(BuyKey, Lines.Text("career_market.buy"), right, BuyRowY, half, buys));
        rows.Add(Button(BuyAllKey, Lines.Text("career_market.buy_all"), right + half + ButtonGap, BuyRowY, half, buys));
        rows.Add(Button(SellKey, Lines.Text("career_market.sell"), right, SellRowY, half, sells));
        rows.Add(Button(SellAllKey, Lines.Text("career_market.sell_all"), right + half + ButtonGap, SellRowY, half, sells));
    }

    /// <inheritdoc/>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (Career.Current is not { } state)
        {
            return;
        }

        var items = Items(state);
        lists.Add(_table.List(items.Count, RowPitch));
        if (Pick(items) is { } pick && ProseOf(items[pick]) is { Count: > ProseLines } prose)
        {
            lists.Add(_prose.List(prose.Count, ProsePitch));
        }
    }

    /// <inheritdoc/>
    public override bool StepFilter(int direction)
    {
        int n = CareerMarketContent.FilterWords.Count;
        Show((MarketFilter)((((int)_filter + direction) % n + n) % n), 0);
        return true;
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (Career.Current is not { } state)
        {
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, FilterPrefix) is { } filter)
        {
            Show((MarketFilter)filter, 0);
            return;
        }

        var press = Chrome.Host.Press;
        var items = Items(state);
        if (OriginalWidgets.Indexed(row.Key, ItemRowPrefix) is { } index && index < items.Count)
        {
            PickItem(items, index);
            var item = items[index];
            var cell = Cell(row);
            if (press.Pointer && (press.Double || press.Shift) && cell != 0)
            {
                int count = press.Shift ? CareerMarketContent.Ten : 1;
                Trade(state, item, buy: cell > 0, count);
            }

            return;
        }

        if (Pick(items) is not { } pick)
        {
            return;
        }

        int ten = press.Shift ? CareerMarketContent.Ten : 1;
        switch (row.Key)
        {
            case BuyKey:
                Trade(state, items[pick], buy: true, ten);
                break;
            case BuyAllKey:
            case SellAllKey:
                Trade(state, items[pick], buy: row.Key == BuyAllKey, int.MaxValue);
                break;
            case SellKey:
                Trade(state, items[pick], buy: false, ten);
                break;
        }

        // A button greys once nothing more trades, so a key or a pad goes back to the line.
        if (!press.Pointer && (row.Key is BuyAllKey or SellAllKey || !Live(state, row.Key == BuyKey)))
        {
            FocusPick();
        }
    }

    /// <summary>The picked line's row.</summary>
    public override string? PickKey()
    {
        var items = Career.Current is { } state ? Items(state) : new();
        if (Pick(items) is not { } pick)
        {
            return null;
        }

        _table.Reveal(pick, items.Count, RowPitch);
        return ItemRowPrefix + pick.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>BUY, then SELL.</summary>
    public override IEnumerable<string> PickActions() => new[] { BuyKey, SellKey };

    /// <summary>The filter commands' controls either side of the tabs. THE MARKET's table under its column heads; the pick's name, text, figures, facts and the
    /// port's lines on the right.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        float left = TextX(right: false), right = TextX(right: true);
        var items = Items(state);
        float filterTop = BoardLine.InkCentredTop(SubTabY, SubTabHeight, DetailSize);
        ComposeHint(layers, Chrome.Host.Hint(InputAction.MenuPreviousFilter), left - SubTabGap, filterTop, DetailSize, leftEnd: true);
        ComposeHint(layers, Chrome.Host.Hint(InputAction.MenuNextFilter), left + TextWidth + SubTabGap, filterTop, DetailSize, leftEnd: false);
        ComposeHeading(layers, Lines.Text("career_market.the_market"), right: false);
        _table.ComposeCount(layers, items.Count, RowPitch);
        _table.ComposeBar(layers, items.Count, RowPitch);
        ComposeCells(layers, new[] { Lines.Text("career_market.hold"), Lines.Text("career_market.item"), Lines.Text("career_market.shelf"), Lines.Text("career.price") }, left, BodyTop, Faded, bold: true);
        if (items.Count == 0)
        {
            Write(layers, Lines.Text("career_market.nothing_to_trade_here"), left, ListTop, TextWidth, DetailSize, bold: false, Faded);
        }

        Write(layers, CareerPortContent.PortLine(state), right, PortTop, TextWidth, DetailSize, bold: false, Faded);
        if (CareerPortContent.BrokerLine(state) is { } broker)
        {
            Write(layers, broker, right, PortTop + 15f, TextWidth, DetailSize, bold: false, Faded);
        }

        if (Pick(items) is not { } pick)
        {
            return;
        }

        var item = items[pick];
        ComposeHeading(layers, item.Name, right: true);
        var prose = ProseOf(item);
        if (prose.Count > 0)
        {
            var shown = _prose.Shown(prose.Count, ProsePitch).Select(i => prose[i]);
            layers.Lines.Add(new BoardLine(string.Join("\n", shown), right, BodyTop, TextWidth, ChromeType.Size(ChromeSize.Note), BoardInk.Row,
                Leading: ProsePitch, Italic: true, Colour: Ink));
            _prose.ComposeBar(layers, prose.Count, ProsePitch);
        }

        float y = (prose.Count > 0 ? Math.Min(prose.Count, ProseLines) * ProsePitch : 0f) + BodyTop + 8f;
        foreach (var (label, figure, share) in CareerMarketContent.Stats(item, _weapons.Value))
        {
            Write(layers, label, right, y, TextWidth - 80f, DetailSize, bold: false);
            layers.Lines.Add(new BoardLine(figure, right + TextWidth - 80f, y, 80f, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Ink));
            layers.Fills.Add(new BoardFill(right, y + StatBarDrop, TextWidth, StatBar, Faded.R, Faded.G, Faded.B, 0.25f));
            layers.Fills.Add(new BoardFill(right, y + StatBarDrop, TextWidth * share, StatBar, Ink.R, Ink.G, Ink.B, 0.8f));
            y += StatPitch;
        }

        foreach (string fact in CareerMarketContent.BrokerFacts(Career, state, item) ?? Facts(state, item))
        {
            Write(layers, fact, right, y + 4f, TextWidth, DetailSize, bold: false);
            y += FactPitch;
        }

        if (CareerMarketContent.BuyRefusal(state, item) is { } why)
        {
            Write(layers, why + ".", right, RefusalY, TextWidth, DetailSize, bold: false, Alarm);
        }
    }

    /// <summary>A filter tab draws as a paper tab, the showing one pale. A table line is a list row with its four cells,
    /// washed while picked. A button is a plaque.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        if (OriginalWidgets.Indexed(row.Key, FilterPrefix) is { } filter)
        {
            bool on = filter == (int)_filter;
            var tint = on ? Paper : Shade;
            layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, tint.R, tint.G, tint.B));
            layers.Fills.Add(new BoardFill(row.X, row.Y, row.Width, row.Height, 58, 47, 31, Border: true));
            layers.Lines.Add(new BoardLine(row.Label, row.X, BoardLine.InkCentredTop(row.Y, row.Height, DetailSize), row.Width, DetailSize, BoardInk.Row,
                Justify: BoardJustify.Center, Bold: true, Colour: on ? Ink : Faded)
            { Height = DetailSize * 1.2f });
            if (focused)
            {
                Chrome.ComposeFocus(row, layers);
            }

            return;
        }

        if (OriginalWidgets.Indexed(row.Key, ItemRowPrefix) is { } item && Career.Current is { } state && Items(state) is var items && item < items.Count)
        {
            Chrome.ComposeListRow(row with { Label = string.Empty }, focused, item == Pick(items), layers);
            ComposeCells(layers, CareerMarketContent.Cells(state, items[item]), row.X + 4f, row.Y + 2f, Ink, bold: false);
            return;
        }

        Chrome.ComposePlaque(row, focused, layers);
    }

    /// <summary>Where a line's Hold cell and its Shelf cell stand across a row that starts at <paramref name="rowX"/>.</summary>
    internal static (float HoldEnd, float ShelfStart, float ShelfEnd) CellBounds(float rowX) =>
        (rowX + 4f + CountWidth + 4f, rowX + 4f + ShelfX - 4f, rowX + 4f + ShelfX + ShelfWidth + 4f);

    /// <summary>Shows <paramref name="filter"/>'s table at its top with line <paramref name="pick"/> picked.</summary>
    internal void Show(MarketFilter filter, int pick)
    {
        (_filter, _pick, _pickKey, _built) = (filter, pick, null, null);
        _table.Reveal(0, 1, RowPitch);
        _prose.Reveal(0, 1, ProsePitch);
    }

    /// <summary>The picked line's text as the right page wraps it.</summary>
    internal List<string> ProseOf(MarketItem item) =>
        Wrap(CareerMarketContent.Prose(Career, item, Chrome.Host.MenuStrings, CareerMarketTexts.Shipped), TextWidth / (Glyph * ChromeType.Size(ChromeSize.Note)));

    // The words wrapped at whole words to lines of at most `perLine` characters.
    private static List<string> Wrap(string text, float perLine)
    {
        var lines = new List<string>();
        var line = new System.Text.StringBuilder();
        foreach (string word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > perLine)
            {
                lines.Add(line.ToString());
                line.Clear();
            }

            line.Append(line.Length > 0 ? " " : string.Empty).Append(word);
        }

        if (line.Length > 0)
        {
            lines.Add(line.ToString());
        }

        return lines;
    }

    // The hold's, the shelf's and the price's lines and the planes the item fits, in the counts a package holds.
    private static IEnumerable<string> Facts(CareerState state, MarketItem item)
    {
        string Of(int n) => item.Rounds != null ? Lines.Format("career_market.rounds", n)
            : item.Rocket != null ? Lines.Format("career_market.rockets", n)
            : string.Empty;
        yield return Lines.Format("career_market.in_the_hold", item.Held > 0 ? CareerWords.Packages(item.Held, item.Per) + Of(item.Held) : Lines.Text("career_market.none"));
        yield return Lines.Format("career_market.on_the_shelf", item.ShelfPackages > 0 ? item.ShelfPackages.ToString(CultureInfo.InvariantCulture) + Of(item.Shelf) : Lines.Text("career_market.none"));
        if (item.Crate != null)
        {
            yield return Lines.Format("career_market.cargo_hold_of_crates", state.Spoils.CrateCount, state.Zeppelin.CargoHoldCap);
            if (state.Tunes.CrateRations.FirstOrDefault(c => c.Goods == item.Crate).Rations is > 0 and var rations)
            {
                yield return Lines.Format("career_market.rations_a_crate", rations);
            }
        }

        if (CareerMarketContent.BuyPrice(state, item) is { } price && item.ShelfPackages > 0)
        {
            yield return Lines.Format("career_market.price_per", CareerWords.Money(price), Per(item));
        }

        yield return Lines.Format("career_market.the_port_pays_per", CareerWords.Money(CareerMarketContent.SalePrice(state, item)), item.Held > 0 && item.Held < item.Per ? Of(item.Held) : Per(item));
        if (CareerMarketContent.Fits(state, item) is { } fits)
        {
            yield return Lines.Format("career_market.fits", fits.Count > 0 ? string.Join(", ", fits) : Lines.Text("career_market.none_of_the_gangs"));
        }
    }

    // " for 2,800 rounds", " for a rack of 3"; nothing for a part or a crate.
    private static string Per(MarketItem item) =>
        item.Rounds != null ? Lines.Format("career_market.for_rounds", item.Per)
        : item.Rocket != null ? Lines.Format("career_market.for_a_rack_of", item.Per)
        : item.Crate != null ? Lines.Text("career_market.a_crate") : string.Empty;

    // The four cells: held right-aligned, the name after it, the shelf right-aligned before the price at the right edge.
    private static void ComposeCells(BoardLayers layers, IReadOnlyList<string> cells, float x, float y, BoardTint ink, bool bold)
    {
        layers.Lines.Add(new BoardLine(cells[0], x, y, CountWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Bold: bold, Colour: ink));
        Write(layers, cells[1], x + NameX, y, ShelfX - NameX - 6f, DetailSize, bold, ink);
        layers.Lines.Add(new BoardLine(cells[2], x + ShelfX, y, ShelfWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Bold: bold, Colour: ink));
        layers.Lines.Add(new BoardLine(cells[3], x + TextWidth - PriceWidth, y, PriceWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Bold: bold, Colour: ink));
    }

    private static OriginalRow Button(string key, string label, float x, float y, float width, bool enabled) =>
        new(key, label, OriginalRowKind.TextButton, x, y, width, FootPlaqueHeight, enabled, 0, null);

    // The shipped weapons off the launch's game data; none where it holds no weapons file.
    private static Func<string, WeaponDef?> Weapons(CareerLogbookChrome chrome)
    {
        try
        {
            if (chrome.Host.Data?.Zrdr is { } zrdr)
            {
                var defs = WeaponDefs.Load(zrdr);
                return defs.Get;
            }
        }
        catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException or InvalidOperationException
            or System.Text.Json.JsonException or KeyNotFoundException)
        {
            Utils.Log.Warn("ui", $"career market: no weapon figures ({e.Message})");
        }

        return _ => null;
    }

    // The cell a pointer press on `row` landed in: -1 the Hold cell, 1 the Shelf cell, 0 elsewhere or with no pointer.
    private int Cell(OriginalRow row)
    {
        if (Chrome.Host.Pointer is not { } at)
        {
            return 0;
        }

        var (holdEnd, shelfStart, shelfEnd) = CellBounds(row.X);
        return at.X < holdEnd ? -1 : at.X >= shelfStart && at.X < shelfEnd ? 1 : 0;
    }

    // A buy or a sale of `count` (int.MaxValue for all) of `item`; the table rebuilds and the pick stays on the item.
    private void Trade(CareerState state, MarketItem item, bool buy, int count)
    {
        _ = buy ? CareerMarketContent.Buy(Career, state, item, count) : CareerMarketContent.Sell(Career, item, count);
        _built = null;
    }

    // Whether the picked line can still be bought (or sold), as its buttons are drawn.
    private bool Live(CareerState state, bool buy)
    {
        var items = Items(state);
        return Pick(items) is { } pick && (buy ? CareerMarketContent.BuyCount(state, items[pick], 1) > 0 : items[pick].Held > 0);
    }

    // The picked line's row, scrolled into view, takes the focus.
    private void FocusPick()
    {
        if (PickKey() is { } pick)
        {
            Chrome.Host.FocusKey(pick);
        }
    }

    private void PickItem(List<MarketItem> items, int index)
    {
        if (index != _pick)
        {
            _prose.Reveal(0, 1, ProsePitch);
        }

        (_pick, _pickKey) = (index, items[index].Key);
    }

    // The showing filter's table, built when none is kept for this career.
    private List<MarketItem> Items(CareerState state)
    {
        if (_built == null || !ReferenceEquals(_builtFor, state))
        {
            (_built, _builtFor) = (CareerMarketContent.Items(Career, state, _filter), state);
            // A sale that empties a line drops it; the pick follows its item while it stands.
            int kept = _pickKey == null ? -1 : _built.FindIndex(i => i.Key == _pickKey);
            _pick = kept >= 0 ? kept : _pick;
        }

        return _built;
    }

    // The picked line, held on the table as lines go; none on an empty table.
    private int? Pick(List<MarketItem> items) => items.Count == 0 ? null : Math.Min(_pick, items.Count - 1);
}
