using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Timeline tab: this week from today down the left page, the next week down the right. Each day is a row
/// with its facts beside it. Facts past the next week follow at the right page's foot. Every line is
/// <see cref="CareerTimelineContent"/>'s. The right page's foot holds the bridge's WAIT A DAY and skip as plaques,
/// with the bridge's keys, words and enabled rules.
/// </summary>
internal sealed class CareerTimelineSpread : CareerLogbookPage
{
    // The day's word column, a fact's line, the room between days and the rule's ink under each day.
    private const float DayColumn = 56f;
    private const float Pitch = 17f;
    private const float DayGap = 6f;
    private const float RuleInk = 0.35f;

    /// <summary>The Timeline spread of <paramref name="router"/>'s.</summary>
    public CareerTimelineSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerTimeline)
    {
    }

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is { } state)
        {
            rows.Add(FootPlaque(CareerBridgePage.WaitKey, "WAIT A DAY", 0, 2, CareerBridgeContent.CanWait(state)));
            rows.Add(FootPlaque(CareerBridgePage.SkipKey, CareerBridgeContent.SkipLabel(state), 1, 2, !state.Finished));
        }
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row) => Router.ScrapbookAction(row);

    /// <inheritdoc/>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers) => Chrome.ComposePlaque(row, focused, layers);

    /// <summary>Each page's week heading over its days, today's word in red.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        var entries = CareerTimelineContent.Entries(state);
        var (now, next) = CareerTimelineContent.Weeks(state);
        var later = entries.Where(e => e.Day > next.Last)
            .Select(e => string.Format(CultureInfo.InvariantCulture, "Later, day {0}: {1}", e.Day, e.Text)).ToList();
        ComposeWeek(layers, state, entries, now, right: false, Array.Empty<string>(), PageFoot);
        ComposeWeek(layers, state, entries, next, right: true, later, PageFoot - FootPlaqueHeight - FootPlaqueGap);
    }

    // A page's days, each as tall as its facts, then the lines after them. A crowded page closes its pitch to end above foot.
    private static void ComposeWeek(BoardLayers layers, CareerState state, List<(int Day, string Text)> entries, CareerTimelineContent.Week week,
        bool right, IReadOnlyList<string> after, float foot)
    {
        ComposeHeading(layers, week.Heading, right);
        var days = Enumerable.Range(week.First, week.Last - week.First + 1)
            .Select(d => (Day: d, Facts: entries.Where(e => e.Day == d).Select(e => e.Text).ToList())).ToList();
        int lines = days.Sum(d => Math.Max(1, d.Facts.Count)) + after.Count;
        float pitch = Math.Min(Pitch, (foot - BodyTop - (days.Count * DayGap)) / lines);
        float x = TextX(right), y = BodyTop, factX = x + DayColumn, factWidth = TextWidth - DayColumn;
        foreach (var (day, facts) in days)
        {
            bool today = day == state.Day;
            Write(layers, "Day " + day.ToString(CultureInfo.InvariantCulture), x, y, DayColumn - 4f, RowSize, bold: true, today ? Alarm : null);
            if (today && facts.Count == 0)
            {
                Write(layers, "Moored at " + state.Voyage.Moored.Name, factX, y + 1f, factWidth, DetailSize, bold: false, Faded);
            }

            for (int i = 0; i < facts.Count; i++)
            {
                Write(layers, facts[i], factX, y + 1f + (i * pitch), factWidth, DetailSize, bold: false);
            }

            y += (Math.Max(1, facts.Count) * pitch) + DayGap;
            layers.Fills.Add(new BoardFill(x, y - (DayGap / 2f), TextWidth, 1f, Faded.R, Faded.G, Faded.B, RuleInk));
        }

        foreach (string line in after)
        {
            Write(layers, line, x, y, TextWidth, DetailSize, bold: false);
            y += pitch;
        }
    }
}
