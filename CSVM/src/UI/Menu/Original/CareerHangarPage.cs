using System;
using System.Collections.Generic;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerChrome;
using static CSVM.UI.Menu.Original.CareerHangarContent;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's hangar. Each plane's block runs down the left page, REFIT beside its name and the work
/// queue's QUEUE, UP and FIRST rows under it. QUEUE ALL stands in the lower left corner, the hold on the
/// right page. Its words are those of <see cref="CareerHangarContent"/>.
/// </summary>
internal sealed class CareerHangarPage : CareerScrapbookPage
{
    public const string RefitRowPrefix = "CH_REFIT_";
    public const string QueueRowPrefix = "CH_QUEUE_";
    public const string UpRowPrefix = "CH_UP_";
    public const string FirstRowPrefix = "CH_FIRST_";
    public const string QueueAllKey = "CH_ALL";

    /// <summary>The logbook's STRIP ALL on a plane; this page draws no such row but acts on the spread's.</summary>
    public const string StripRowPrefix = "CH_STRIP_";

    /// <summary>The logbook's DROP on a plane's ticket, the repair out of the queue as QUEUE's DROP takes it; no row here.</summary>
    public const string DropRowPrefix = "CH_DROP_";

    // The REFIT column, right of each plane's name row on the left page.
    private const float RefitX = 300f;
    private const float RefitWidth = 80f;

    // Each plane's block: the name, two lines, then the queue row, UP, FIRST and the queue's word.
    // Packed so five planes fit the page.
    private const float PlanePitch = 74f;
    private const float StateLineDrop = 20f;
    private const float YardLineDrop = 36f;
    private const float QueueRowDrop = 51f;
    private const float QueueWidth = 70f;
    private const float UpWidth = 40f;
    private const float FirstWidth = 56f;

    private readonly Action<int>? _refit;

    /// <summary>The hangar of <paramref name="router"/>'s. REFIT opens a plane's hangar through
    /// <paramref name="refit"/>; null builds no REFIT.</summary>
    public CareerHangarPage(OriginalCareerScreen router, CareerFeature career, CareerChrome chrome, Action<int>? refit)
        : base(router, career, chrome)
    {
        _refit = refit;
    }

    /// <inheritdoc/>
    public override OriginalScreen Screen => OriginalScreen.CareerHangar;

    /// <summary>Whether REFIT opens a hangar, which it does with a hangar feature; the logbook's Hangar spread asks.</summary>
    internal bool CanRefit => _refit != null;

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        // REFIT opens the plane's hangar; QUEUE (DROP), UP and FIRST work the mechanic's queue.
        // Down off the last plane's lowest live row reaches QUEUE ALL in the lower left corner, else
        // BACK, since a press across a pair wraps.
        bool all = CanQueueAll(state);
        string foot = all ? QueueAllKey : PageBackKey;
        for (int i = 0; i < state.Planes.Count; i++)
        {
            float y = BodyTop + (i * PlanePitch);
            bool last = i == state.Planes.Count - 1;
            bool queued = state.Workshop.QueuedForRepair(i);
            bool queueLive = QueueLive(state, i);
            if (_refit != null)
            {
                rows.Add(ListRow(RefitRowPrefix, i, "REFIT", RefitX, y) with { Width = RefitWidth, DownTo = last && !queueLive ? foot : null });
            }

            string? queueDown = last ? foot : null;
            var queue = ListRow(QueueRowPrefix, i, queued ? "DROP" : "QUEUE", LeftX, y + QueueRowDrop, queueLive);
            rows.Add(queue with { Width = QueueWidth, DownTo = queueDown });
            bool up = CanMoveUp(state, i);
            rows.Add(ListRow(UpRowPrefix, i, "UP", LeftX + QueueWidth, y + QueueRowDrop, up) with { Width = UpWidth, DownTo = queueDown });
            rows.Add(ListRow(FirstRowPrefix, i, "FIRST", LeftX + QueueWidth + UpWidth, y + QueueRowDrop, up) with { Width = FirstWidth, DownTo = queueDown });
        }

        rows.Add(Chrome.Corner(QueueAllKey, "QUEUE ALL", right: false, all));
        rows.Add(Chrome.Corner(PageBackKey, "BACK", right: true));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, RefitRowPrefix) is { } refit)
        {
            Refit(refit);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, QueueRowPrefix) is { } queued && Career.Current is { } shop && queued < shop.Planes.Count)
        {
            _ = ToggleQueue(Career, shop, queued);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, UpRowPrefix) is { } up)
        {
            Career.MoveRepairUp(up);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, FirstRowPrefix) is { } first)
        {
            Career.MoveRepairFirst(first);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, DropRowPrefix) is { } drop)
        {
            Career.UnqueueRepair(drop);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, StripRowPrefix) is { } strip && CanRefit)
        {
            Career.StripPlane(strip);
            return;
        }

        switch (row.Key)
        {
            case QueueAllKey:
                Career.QueueAllRepairs();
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

        Line(layers, "THE HANGAR", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        for (int i = 0; i < state.Planes.Count; i++)
        {
            var (planeState, repair, shop) = PlaneText(state, i);
            float y = BodyTop + (i * PlanePitch);
            Line(layers, state.Planes[i].Build.Name, LeftX + 2f, y + 2f, BodyFont, BoardInk.Row);
            Line(layers, planeState, LeftX, y + StateLineDrop, SmallFont, BoardInk.Detail);
            Line(layers, repair, LeftX, y + YardLineDrop, SmallFont, BoardInk.Detail);
            Line(layers, shop, LeftX + QueueWidth + UpWidth + FirstWidth + 4f, y + QueueRowDrop + 2f, SmallFont, BoardInk.Detail);
        }

        Line(layers, MechanicLine(state), RightX, BodyTop, SmallFont, BoardInk.Detail);
        Line(layers, "THE HOLD", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var stock = HoldLines(Career, state);
        for (int i = 0; i < stock.Count; i++)
        {
            Line(layers, stock[i], RightX, BodyTop + LinePitch + (i * LinePitch * 0.8f), SmallFont, BoardInk.Row);
        }
    }

    /// <summary>Opens plane <paramref name="plane"/>'s hangar, as its REFIT does; nothing without a hangar feature.</summary>
    public void Refit(int plane) => _refit?.Invoke(plane);
}
