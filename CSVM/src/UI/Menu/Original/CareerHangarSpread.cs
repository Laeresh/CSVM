using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerHangarContent;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Hangar tab, the hangar deck as a spread. The planes stand down the left page over QUEUE ALL, the
/// picked one washed. The right page reports on the pick: its armour and fit, its repair and place in the queue, and
/// the hold. QUEUE, UP, FIRST, REFIT and STRIP ALL stand at its foot. Those rows keep <see cref="CareerHangarPage"/>'s
/// keys, and a press goes to that page. STRIP ALL takes every gun and the engine off into the hold at once.
/// </summary>
internal sealed class CareerHangarSpread : CareerLogbookPage
{
    /// <summary>A plane's row on the left page ahead of its index; a press picks it.</summary>
    public const string PlaneRowPrefix = "LH_PLANE_";

    // A plane's block: its name row, then its state line under it.
    private const float PlanePitch = 46f;
    private const float StateDrop = 20f;

    // The report's fit lines under the pick's name, then after a gap its work lines, then the hold.
    private const float ReportTop = BodyTop + 24f;
    private const float ReportPitch = 15f;
    private const float WorkTop = ReportTop + (6f * ReportPitch);
    private const float HoldTop = WorkTop + (4f * ReportPitch);
    private const float HoldPitch = 13f;

    private readonly CareerHangarPage _hangar;
    private int _pick;

    /// <summary>The Hangar spread of <paramref name="router"/>'s, pressing through to <paramref name="hangar"/>.</summary>
    public CareerHangarSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome, CareerHangarPage hangar)
        : base(router, career, chrome, OriginalScreen.CareerHangar)
    {
        _hangar = hangar ?? throw new ArgumentNullException(nameof(hangar));
    }

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        float x = TextX(right: false), pitch = Pitch(state);
        for (int i = 0; i < state.Planes.Count; i++)
        {
            rows.Add(CareerChrome.ListRow(PlaneRowPrefix, i, state.Planes[i].Build.Name, x - 4f, BodyTop + (i * pitch) - 2f) with
            { Width = TextWidth + 8f, Height = pitch - 3f });
        }

        rows.Add(FootPlaque(CareerHangarPage.QueueAllKey, "QUEUE ALL", 0, 2, CanQueueAll(state), right: false));
        if (Pick(state) is not { } pick)
        {
            return;
        }

        string at = pick.ToString(CultureInfo.InvariantCulture);
        int count = _hangar.CanRefit ? 5 : 4;
        bool up = CanMoveUp(state, pick);
        rows.Add(FootPlaque(CareerHangarPage.QueueRowPrefix + at, state.Workshop.QueuedForRepair(pick) ? "DROP" : "QUEUE", 0, count, QueueLive(state, pick)));
        rows.Add(FootPlaque(CareerHangarPage.UpRowPrefix + at, "UP", 1, count, up));
        rows.Add(FootPlaque(CareerHangarPage.FirstRowPrefix + at, "FIRST", 2, count, up));
        if (_hangar.CanRefit)
        {
            rows.Add(FootPlaque(CareerHangarPage.RefitRowPrefix + at, "REFIT", 3, count, true));
        }

        // Stripping is the refit's take-off in one press, so it needs the hangar REFIT does.
        rows.Add(FootPlaque(CareerHangarPage.StripRowPrefix + at, "STRIP ALL", count - 1, count, _hangar.CanRefit && state.Workshop.CanStrip(pick)));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, PlaneRowPrefix) is { } plane)
        {
            _pick = plane;
            return;
        }

        Router.ScrapbookAction(row);
    }

    /// <summary>The deck with each plane's state line, and the pick's report: its fit, its work and the hold.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        float left = TextX(right: false), right = TextX(right: true), pitch = Pitch(state);
        ComposeHeading(layers, DeckHeading(state), right: false);
        for (int i = 0; i < state.Planes.Count; i++)
        {
            Write(layers, PlaneText(state, i).State, left, BodyTop + (i * pitch) + StateDrop, TextWidth, DetailSize, bold: false, Faded);
        }

        ComposeHeading(layers, "CONDITION REPORT", right: true);
        if (Pick(state) is not { } pick)
        {
            return;
        }

        Write(layers, state.Planes[pick].Build.Name, right, BodyTop, TextWidth, RowSize, bold: true);
        var fit = FitLines(state, pick);
        for (int i = 0; i < fit.Count; i++)
        {
            Write(layers, fit[i], right, ReportTop + (i * ReportPitch), TextWidth, DetailSize, bold: false);
        }

        // Out of the queue, the shop line is why the plane cannot join it.
        var (_, repair, shop) = PlaneText(state, pick);
        var work = new[] { (repair, Ink), (shop, state.Planes[pick].InShop ? Ink : Alarm), (MechanicLine(state), Ink) }.Where(l => l.Item1.Length > 0).ToList();
        for (int i = 0; i < work.Count; i++)
        {
            Write(layers, work[i].Item1, right, WorkTop + (i * ReportPitch), TextWidth, DetailSize, bold: false, work[i].Item2);
        }

        Write(layers, "THE HOLD", right, HoldTop, TextWidth, DetailSize, bold: true);
        Block(layers, new[] { string.Join(", ", HoldLines(Career, state)) }, right, HoldTop + 18f, TextWidth, HoldPitch);
    }

    /// <summary>A plane draws as a page's list row, washed while picked; every other row is a plaque.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        if (OriginalWidgets.Indexed(row.Key, PlaneRowPrefix) is { } plane && Career.Current is { } state)
        {
            Chrome.ComposeListRow(row, focused, plane == Pick(state), layers);
            return;
        }

        Chrome.ComposePlaque(row, focused, layers);
    }

    // The planes' pitch, closer on a full deck, so every block stays above QUEUE ALL.
    private static float Pitch(CareerState state) =>
        Math.Min(PlanePitch, (PageFoot - FootPlaqueHeight - FootPlaqueGap - BodyTop) / Math.Max(1, state.Planes.Count));

    // The plane the report shows, the first until another is picked, held on the deck as planes leave it; none on an empty deck.
    private int? Pick(CareerState state) => state.Planes.Count == 0 ? null : Math.Min(_pick, state.Planes.Count - 1);
}
