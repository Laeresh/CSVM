using System;
using System.Collections.Generic;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The flight check's plane picker: every gang plane across the spread in one scrolled table. A fit one's
/// row seats it on the seat CHANGE PLANE named and returns to the flight check. BACK keeps the seat's
/// plane. The page keeps the seat and the table's top; its words are those of <see cref="CareerPlanePickContent"/>.
/// </summary>
internal sealed class CareerPlanePickPage : CareerScrapbookPage
{
    public const string PickRowPrefix = "CF_PLANE_";
    public const string PickBackKey = "CF_BACK";

    // The picker's window, its rows spanning the spread above the book's foot.
    private const int ListedPicks = 12;

    // The flight check seat the picker seats a plane on, and the first row the table shows.
    private int _pickSeat;
    private int _listTop;

    /// <summary>The plane picker of <paramref name="router"/>'s, over the sortie the router readies.</summary>
    public CareerPlanePickPage(OriginalCareerScreen router, CareerFeature career, CareerChrome chrome)
        : base(router, career, chrome)
    {
    }

    /// <inheritdoc/>
    public override OriginalScreen Screen => OriginalScreen.CareerPlanePick;

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state || Router.Sortie is not { } sortie)
        {
            return;
        }

        // Every gang plane across the spread, a fit one pickable; BACK keeps the seat's plane.
        foreach (int i in Shown(ref _listTop, state.Planes.Count, ListedPicks))
        {
            rows.Add(ListRow(PickRowPrefix, i, CareerPlanePickContent.Row(Career, state, sortie, _pickSeat, i), LeftX, ListTop + ((i - _listTop) * RowHeight),
                sortie.CanSeatPlane(i)) with
            { Width = PickWidth });
        }

        rows.Add(Chrome.Corner(PickBackKey, "BACK", right: true));
    }

    /// <inheritdoc/>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (Career.Current is not { } state)
        {
            return;
        }

        // No bar: the wheel and a walk off the window's end scroll it.
        int count = state.Planes.Count;
        float height = ListedPicks * RowHeight;
        var window = new ListWindow(LeftX, ListTop, PickWidth, height, LeftX + PickWidth, ListTop, 0f, 0f, ListTop, height,
            count, ListedPicks, Math.Clamp(_listTop, 0, Math.Max(0, count - ListedPicks)));
        lists.Add(new OriginalList(OriginalCareerScreen.ListKey, window, top => _listTop = top));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, PickRowPrefix) is { } pick)
        {
            if (Router.Sortie?.SeatPlane(_pickSeat, pick) == true)
            {
                Host.Open(OriginalScreen.CareerFlightCheck);
            }

            return;
        }

        if (row.Key == PickBackKey)
        {
            Back();
        }
    }

    /// <summary>Back returns to the flight check with the seat's plane kept.</summary>
    public override void Back() => Host.Open(OriginalScreen.CareerFlightCheck);

    /// <inheritdoc/>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        Line(layers, CareerPlanePickContent.Heading(_pickSeat), LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        TableRow(layers, "Plane\tAirframe\tState", LeftX + 2f, BodyTop, PickWidth - 4f, BoardInk.Detail, wide: true);
        if (Career.Current is { } state)
        {
            Counted(layers, _listTop, state.Planes.Count, ListedPicks, LeftX, ListTop + (ListedPicks * RowHeight) + 4f);
        }
    }

    /// <summary>A plane's row as the wide table's three cells, else the chrome's way.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Kind == OriginalRowKind.ListRow && row.Label.Contains('\t', StringComparison.Ordinal) && row.Key.StartsWith(PickRowPrefix, StringComparison.Ordinal))
        {
            Chrome.Mark(row, focused, layers);
            TableRow(layers, row.Label, row.X + 2f, row.Y + 2f, row.Width - 4f, row.Enabled ? BoardInk.Row : BoardInk.Detail, wide: true);
            return;
        }

        base.ComposeRow(row, focused, index, layers);
    }

    /// <summary>Opens the picker for flight check seat <paramref name="seat"/>, at the table's top.</summary>
    public void Open(int seat)
    {
        (_pickSeat, _listTop) = (seat, 0);
        Host.Open(OriginalScreen.CareerPlanePick);
    }
}
