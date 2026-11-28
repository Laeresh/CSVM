using System;
using System.Collections.Generic;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerChrome;
using static CSVM.UI.Menu.Original.CareerReputationContent;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's Reputation page, reached from the ledger. Heat and fame head the standing table down the
/// left page, and the rivals' table runs down the right. Each scrolls a row at a time. The page keeps both
/// tables' tops; its words are those of <see cref="CareerReputationContent"/>.
/// </summary>
internal sealed class CareerReputationPage : CareerScrapbookPage
{
    /// <summary>A faction's row on the Reputation page, indexed in <see cref="CareerReputationContent.Met"/>'s order.</summary>
    public const string StandingRowPrefix = "CN_STANDING_";

    /// <summary>A rivals' table row on the Reputation page, indexed in <see cref="CareerReputationContent.RivalRows"/>'s order.</summary>
    public const string RivalRowPrefix = "CN_RIVAL_";

    /// <summary>The rivals' list key; the standing table scrolls under <see cref="OriginalCareerScreen.ListKey"/>.</summary>
    public const string RivalListKey = "CN_RIVALS";

    // The heat lines, then the standing table down the left page and the rivals' table down the right.
    // Each window ends clear of its count line above the paper's foot.
    private const float StandingTop = BodyTop + 82f;
    private const int ListedStanding = 13;
    private const int ListedRivals = 17;

    // The rivals' table's ace columns, at the caption size so the four cells fit the row. The rank, the
    // name and the airframe stand from the row's left, the state against its right edge.
    private const float AceRankColumn = 26f;
    private const float AceNameColumn = 140f;
    private const float AceStateColumn = 58f;

    // The first row the standing table and the rivals' table show.
    private int _listTop;
    private int _rivalTop;

    /// <summary>The Reputation page of <paramref name="router"/>'s.</summary>
    public CareerReputationPage(OriginalCareerScreen router, CareerFeature career, CareerChrome chrome)
        : base(router, career, chrome)
    {
    }

    /// <inheritdoc/>
    public override OriginalScreen Screen => OriginalScreen.CareerReputation;

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        // Every standing and rival line is a row, so keys walk them and a walk off a window's end scrolls it.
        var met = Met(state);
        foreach (int i in Shown(ref _listTop, met.Count, ListedStanding))
        {
            rows.Add(ListRow(StandingRowPrefix, i, Cells(state, met[i]), LeftX, StandingTop + ((i - _listTop) * RowHeight)));
        }

        var rivals = RivalRows(state, Career.AirframeLabel);
        foreach (int i in Shown(ref _rivalTop, rivals.Count, ListedRivals))
        {
            rows.Add(ListRow(RivalRowPrefix, i, rivals[i], RightX, BodyTop + ((i - _rivalTop) * RowHeight)));
        }

        rows.Add(Chrome.Corner(PageBackKey, "BACK", right: true));
    }

    /// <inheritdoc/>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (Career.Current is not { } known)
        {
            return;
        }

        // The standing table and the rivals' table each scroll a row at a time, as the market does.
        int met = Met(known).Count, rivals = RivalRows(known, Career.AirframeLabel).Count;
        lists.Add(new OriginalList(OriginalCareerScreen.ListKey, TableWindow(LeftX, StandingTop, met, ListedStanding, _listTop), top => _listTop = top));
        lists.Add(new OriginalList(RivalListKey, TableWindow(RightX, BodyTop, rivals, ListedRivals, _rivalTop), top => _rivalTop = top));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Key == PageBackKey)
        {
            Back();
        }
    }

    /// <summary>Back returns to the ledger.</summary>
    public override void Back() => Host.Open(OriginalScreen.CareerLedger);

    /// <summary>The heat lines over the standing table, the rivals' table on the right page, each table's count
    /// line under it. The focused faction's tag on the right page says what its tier gives.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        Line(layers, "REPUTATION", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var heat = HeatLines(state);
        Line(layers, heat[0], LeftX, BodyTop, BodyFont, BoardInk.Row);
        for (int i = 1; i < heat.Count; i++)
        {
            Line(layers, heat[i], LeftX, BodyTop + 6f + (i * CaptionPitch), SmallFont, BoardInk.Detail);
        }

        var met = Met(state);
        Line(layers, "STANDING", LeftX, StandingTop - 22f, BodyFont, BoardInk.Heading, bold: true);
        if (met.Count == 0)
        {
            Line(layers, "No faction has dealt with the gang yet.", LeftX, StandingTop, SmallFont, BoardInk.Detail);
        }

        Counted(layers, _listTop, met.Count, ListedStanding, LeftX, StandingTop + (ListedStanding * RowHeight) + 4f);
        Line(layers, "RIVALS", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        int rivals = RivalRows(state, Career.AirframeLabel).Count;
        Counted(layers, _rivalTop, rivals, ListedRivals, RightX, BodyTop + (ListedRivals * RowHeight) + 4f);

        if (focus >= 0 && focus < rows.Count && !Host.DialogOpen && OriginalWidgets.Indexed(rows[focus].Key, StandingRowPrefix) is { } at && at < met.Count)
        {
            var row = rows[focus];
            OriginalTooltip.Compose(layers, row.X + row.Width, row.Y + (row.Height / 2f), Tip(state, met[at]), SmallFont,
                (RightX, BodyTop, LeftX + PickWidth - RightX, CrewFoot - BodyTop));
        }
    }

    /// <summary>A rivals' ace row as its four cells, else the chrome's way.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Kind == OriginalRowKind.ListRow && row.Label.Contains('\t', StringComparison.Ordinal) && row.Key.StartsWith(RivalRowPrefix, StringComparison.Ordinal))
        {
            Chrome.Mark(row, focused, layers);
            AceCells(layers, row.Label, row.X + 2f, row.Y + 4f, row.Width - 4f, row.Enabled ? BoardInk.Row : BoardInk.Detail);
            return;
        }

        base.ComposeRow(row, focused, index, layers);
    }

    /// <summary>Opens the page with both tables at their tops.</summary>
    public void Open()
    {
        (_listTop, _rivalTop) = (0, 0);
        Host.Open(OriginalScreen.CareerReputation);
    }

    // A rivals' table ace row from its four tab-separated cells, each kept on one line in its column.
    private static void AceCells(BoardLayers layers, string label, float x, float y, float width, BoardInk ink)
    {
        var cells = label.Split('\t');
        float airframe = AceRankColumn + AceNameColumn;
        layers.Lines.Add(new BoardLine(cells[0], x, y, AceRankColumn - 4f, SmallFont, ink) { Marquee = true });
        layers.Lines.Add(new BoardLine(cells[1], x + AceRankColumn, y, AceNameColumn - 6f, SmallFont, ink) { Marquee = true });
        layers.Lines.Add(new BoardLine(cells[2], x + airframe, y, width - airframe - AceStateColumn - 6f, SmallFont, ink) { Marquee = true });
        layers.Lines.Add(new BoardLine(cells[3], x + width - AceStateColumn, y, AceStateColumn, SmallFont, ink, Justify: BoardJustify.Right) { Marquee = true });
    }
}
