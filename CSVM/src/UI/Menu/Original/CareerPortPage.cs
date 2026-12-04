using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerPortContent;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The port's keys and presses, which four spreads draw. Market and Aircraft show the shelf's and the trade's rows,
/// Zeppelin the zeppelin's and Crew the brig's. The page keeps whether the trade is the market's or the sale's and the
/// found plane a KEEP asks about. The rules are <see cref="CareerPortContent"/>'s, <see cref="CareerPrizesContent"/>'s
/// and <see cref="CareerZeppelinContent"/>'s.
/// </summary>
internal sealed class CareerPortPage : CareerActionPage
{
    public const string ShelfRowPrefix = "CS_SHELF_";
    public const string TradeRowPrefix = "CS_TRADE_";

    /// <summary>A module's upgrade row, indexed by <see cref="ZeppelinModule"/>.</summary>
    public const string ModuleRowPrefix = "CZ_MODULE_";
    public const string CellsYardKey = "CZ_CELLS_YARD";
    public const string CellsQueueKey = "CZ_CELLS_QUEUE";

    /// <summary>The market's and the sale's trade, which <see cref="TurnTo"/> picks.</summary>
    public const int MarketPage = 1;
    public const int SellPage = 2;

    // The trade showing: MarketPage, else the sale's.
    private int _portPage;

    // The found plane whose KEEP, the deck full, asks which gang plane to sell.
    private int? _keeping;

    /// <summary>The port of <paramref name="router"/>'s.</summary>
    public CareerPortPage(OriginalLogbookScreen router, CareerFeature career, IOriginalScreenHost host)
        : base(router, career, host)
    {
    }

    /// <summary>The found plane a KEEP on a full deck asks about while it still waits, else null.</summary>
    internal int? Keeping => Career.Current is { } state ? CareerPrizesContent.Keeping(state, _keeping) : null;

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
            var lines = CareerPortContent.TradeLines(Career, trading, _portPage == MarketPage, Keeping, found => _keeping = found);
            if (deal < lines.Count)
            {
                lines[deal].Act();
            }

            return;
        }

        if (row.Key.StartsWith("CZ_", StringComparison.Ordinal) && Career.Current is { } moored)
        {
            ZeppelinRows(moored).Find(z => z.Key == row.Key).Act?.Invoke();
        }
    }

    /// <summary>Turns the trade to <paramref name="page"/>'s, no prize asking.</summary>
    public void TurnTo(int page) => (_portPage, _keeping) = (page, null);

    // The zeppelin's rows keyed: a module's by its index, the cells' yard and shop repairs by their keys.
    private List<(string Key, Func<bool> Act)> ZeppelinRows(CareerState state) =>
        CareerZeppelinContent.Rows(Career, state).Select(r => (
            r.Module is { } module ? ModuleRowPrefix + ((int)module).ToString(CultureInfo.InvariantCulture) : r.InShop ? CellsQueueKey : CellsYardKey,
            r.Act)).ToList();
}
