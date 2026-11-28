using System;
using System.Collections.Generic;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's ledger: the latest entries down the left page, this week's money in and out on the right,
/// and the REPUTATION plaque. Its words are those of <see cref="CareerLedgerContent"/>.
/// </summary>
internal sealed class CareerLedgerPage : CareerScrapbookPage
{
    public const string ReputationKey = "CL_REPUTATION";

    private readonly CareerReputationPage _reputation;

    /// <summary>The ledger of <paramref name="router"/>'s, whose REPUTATION opens <paramref name="reputation"/>.</summary>
    public CareerLedgerPage(OriginalCareerScreen router, CareerFeature career, CareerChrome chrome, CareerReputationPage reputation)
        : base(router, career, chrome)
    {
        _reputation = reputation ?? throw new ArgumentNullException(nameof(reputation));
    }

    /// <inheritdoc/>
    public override OriginalScreen Screen => OriginalScreen.CareerLedger;

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current == null)
        {
            return;
        }

        rows.Add(Chrome.Plaque(ReputationKey, "REPUTATION", 0));
        rows.Add(Chrome.Corner(PageBackKey, "BACK", right: true));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        switch (row.Key)
        {
            case ReputationKey:
                _reputation.Open();
                break;
            case PageBackKey:
                Router.OpenBridge();
                break;
        }
    }

    /// <inheritdoc/>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        Line(layers, "THE LEDGER", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var recent = CareerLedgerContent.Recent(state);
        for (int i = 0; i < recent.Count; i++)
        {
            Line(layers, recent[i], LeftX, BodyTop + (i * LinePitch * 0.8f), SmallFont, BoardInk.Row);
        }

        Line(layers, "THIS WEEK", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var (moneyIn, moneyOut) = CareerLedgerContent.Week(state);
        Line(layers, moneyIn, RightX, BodyTop, BodyFont, BoardInk.Row);
        Line(layers, moneyOut, RightX, BodyTop + LinePitch, BodyFont, BoardInk.Row);
    }
}
