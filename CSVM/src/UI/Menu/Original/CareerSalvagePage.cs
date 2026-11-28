using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerChrome;
using static CSVM.UI.Menu.Original.CareerSalvageContent;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's salvage page after a flown sortie. Each item's take row stands on the left page, its sell
/// row level with it on the right, above DONE. A pick that ends the salvage, DONE and Back land on the bridge.
/// Its words are those of <see cref="CareerSalvageContent"/>.
/// </summary>
internal sealed class CareerSalvagePage : CareerScrapbookPage
{
    public const string SalvageTakePrefix = "CV_TAKE_";
    public const string SalvageSellPrefix = "CV_SELL_";
    public const string SalvageDoneKey = "CV_DONE";

    /// <summary>The salvage page of <paramref name="router"/>'s.</summary>
    public CareerSalvagePage(OriginalCareerScreen router, CareerFeature career, CareerChrome chrome)
        : base(router, career, chrome)
    {
    }

    /// <inheritdoc/>
    public override OriginalScreen Screen => OriginalScreen.CareerSalvage;

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        // Each item's take row on the left page, its sell row level with it on the right.
        var items = Listed(state).ToList();
        for (int i = 0; i < items.Count; i++)
        {
            float y = BodyTop + LinePitch + (i * RowHeight);
            rows.Add(ListRow(SalvageTakePrefix, i, Name(Career, items[i]), LeftX, y, TakeRefusal(state, items[i]) == null));
            rows.Add(ListRow(SalvageSellPrefix, i, SellText(state, items[i]), RightX, y));
        }

        rows.Add(Chrome.Plaque(SalvageDoneKey, "DONE", 4));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, SalvageTakePrefix) is { } take)
        {
            Pick(take, sell: false);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, SalvageSellPrefix) is { } sale)
        {
            Pick(sale, sell: true);
            return;
        }

        if (row.Key == SalvageDoneKey)
        {
            Back();
        }
    }

    /// <summary>DONE: the employer takes the rest, and the bridge opens.</summary>
    public override void Back()
    {
        Career.EndSalvage();
        Router.OpenBridge();
    }

    /// <inheritdoc/>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        Line(layers, "SALVAGE", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        Line(layers, PicksLine(state), LeftX, BodyTop, SmallFont, BoardInk.Detail);
        Line(layers, "SELL AT ONCE", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        Line(layers, "The employer takes the rest.", RightX, BodyTop, SmallFont, BoardInk.Detail);
        Refusals(layers, Listed(state).Select(s => TakeRefusal(state, s)), LeftX, BodyTop + LinePitch + (ListedSalvage * RowHeight) + 8f);
    }

    // A pick; the bridge once it ends the salvage.
    private void Pick(int index, bool sell)
    {
        Career.PickSalvage(index, sell);
        if (Career.Current is not { Spoils.Salvage.Count: > 0 })
        {
            Router.OpenBridge();
        }
    }
}
