using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Chart tab, the career's hub: the strategic map on the table below the rail with the log
/// closed in its corner. A pin picks its port, whose string tag carries TRAVEL. The moored note heads WAIT A
/// DAY, the skip, the event sortie and SCUTTLE. The telegram, the coming events, the stopwatches and the
/// figures lie where no pin or tag can be. The words are <see cref="CareerChartContent"/>'s and the map's.
/// </summary>
internal sealed class CareerChartPage : CareerLogbookPage
{
    /// <summary>The moored note's column in the Gulf, below Manhattan's tag and left of the log.</summary>
    internal const float ColumnX = 755f;
    internal const float ColumnY = 392f;
    internal const float ColumnWidth = 160f;

    /// <summary>A string tag's body.</summary>
    internal const float TagWidth = 195f;
    internal const float TagHeight = 117f;

    // How far a tag stands off its pin, and its frame round its body.
    private const float TagGapX = 15f;
    private const float TagGapY = 12f;
    private const float TagMargin = 20f;

    // A note's frame round its body and the text's inset and pitch. The moored note holds its heading and up
    // to three lines at one height, so the plaques under it never move.
    private const float NoteMargin = 8f;
    private const float Pad = 6f;
    private const float Pitch = 14f;
    private const float TagPitch = 12f;
    private const float MooredHeight = (4f * Pitch) + 2f + (2f * Pad);

    private const float PlaqueHeight = 26f;
    private const float PlaquePitch = 29f;
    private const float PinFocus = 9f;

    // A pin's reach when a tag is placed clear of it: the city's blocks round the pin.
    private const float PinClear = 7f;

    // The port picked on the chart, an index into CareerPorts.All, and the trip TRAVEL last made, both of
    // the career in _state.
    private CareerState? _state;
    private int? _pick;
    private Trip? _trip;

    /// <summary>The Chart of <paramref name="router"/>'s.</summary>
    public CareerChartPage(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerBridge, spread: false)
    {
    }

    /// <summary>The standing-orders telegram's body. Every paper on the chart lies clear of the pins and of
    /// each port's tag.</summary>
    internal static (float X, float Y, float Width, float Height) Telegram { get; } = (28f, 72f, 197f, 92f);

    /// <summary>The note of coming events.</summary>
    internal static (float X, float Y, float Width, float Height) ComingNote { get; } = (28f, 172f, 190f, 100f);

    /// <summary>The figures note, south of the Californian tags. The prototype lays it over Kapuai's tag, so
    /// it moves south-east and the stopwatches take its place above that tag.</summary>
    internal static (float X, float Y, float Width, float Height) FiguresNote { get; } = (400f, 442f, 190f, 140f);

    /// <summary>The two stopwatches' cases, heat then fame, by their top left.</summary>
    internal static IReadOnlyList<(float X, float Y)> Watches { get; } = new[] { (22f, 278f), (122f, 278f) };

    /// <summary>The closed log's cover, its body's rectangle.</summary>
    internal static (float X, float Y, float Width, float Height) ClosedLog { get; } = (930f, 410f, 125f, 163f);

    /// <summary>The paper laid on the chart that a tag must keep clear of: the notes, the stopwatches, the
    /// moored column and the closed log.</summary>
    internal static IEnumerable<(float X, float Y, float Width, float Height)> Furniture =>
        new[] { Telegram, ComingNote, FiguresNote, (ColumnX, ColumnY, ColumnWidth, CareerMapPage.Chart.Y + CareerMapPage.Chart.Height - ColumnY), ClosedLog }
            .Concat(Watches.Select(w => (w.X + 14f, w.Y + 2f, 84f, 126f)));

    /// <summary>Where a port's tag body stands: left of the pin and below it, else right-below, left-above or
    /// right-above. The first spot on the chart that covers no other pin and no furniture wins.</summary>
    public static (float X, float Y) TagAt(Port port)
    {
        ArgumentNullException.ThrowIfNull(port);
        var chart = CareerMapPage.Chart;
        var (x, y) = CareerMapPage.ChartSheets.PinAt(port);
        float left = x - TagGapX - TagWidth, right = x + TagGapX, below = y + TagGapY, above = y - TagGapY - TagHeight;
        var spots = new[] { (left, below), (right, below), (left, above), (right, above) };
        return spots.FirstOrDefault(s => s.Item1 >= chart.X && s.Item1 + TagWidth <= chart.X + chart.Width
            && s.Item2 >= chart.Y && s.Item2 + TagHeight <= chart.Y + chart.Height
            && !CareerPorts.All.Where(o => o != port).Any(o => Covers(s, CareerMapPage.ChartSheets.PinAt(o)))
            && !Furniture.Any(f => Overlaps((s.Item1, s.Item2, TagWidth, TagHeight), f)), spots[0]);
    }

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Follow() is not { } state)
        {
            return;
        }

        for (int i = 0; i < CareerPorts.All.Count; i++)
        {
            var (x, y, width, height) = CareerMapPage.ChartSheets.PinBox(CareerPorts.All[i]);
            rows.Add(new OriginalRow(CareerMapPage.PortRowPrefix + i.ToString(CultureInfo.InvariantCulture), CareerPorts.All[i].Name,
                OriginalRowKind.ListRow, x, y, width, height, true, 0, null));
        }

        // TRAVEL stands on the picked port's tag, under its lines.
        if (_pick is { } pick)
        {
            var (tx, ty) = TagAt(CareerPorts.All[pick]);
            rows.Add(new OriginalRow(CareerMapPage.TravelKey, "TRAVEL", OriginalRowKind.TextButton, tx + 10f, ty + TagHeight - Pad - PlaqueHeight + 4f,
                100f, PlaqueHeight - 4f, CareerMapContent.CanTravel(state, pick), 0, null));
        }

        // The bridge's own rows under the moored note, its keys kept. SCUTTLE stays on the hub until the
        // Ledger spread takes it (C28).
        var plaques = new List<(string Key, string Label, bool Enabled)>
        {
            (CareerBridgePage.WaitKey, "WAIT A DAY", CareerBridgeContent.CanWait(state)),
            (CareerBridgePage.SkipKey, CareerBridgeContent.SkipLabel(state), !state.Finished),
        };
        if (CareerBridgeContent.EventSortie(state) is { } sortie)
        {
            plaques.Add((CareerBridgePage.EventSortieKey, sortie.Label, sortie.Live));
        }

        plaques.Add((CareerBridgePage.ScuttleKey, "SCUTTLE", true));
        for (int i = 0; i < plaques.Count; i++)
        {
            rows.Add(new OriginalRow(plaques[i].Key, plaques[i].Label, OriginalRowKind.TextButton,
                ColumnX, ColumnY + MooredHeight + 8f + (i * PlaquePitch), ColumnWidth, PlaqueHeight, plaques[i].Enabled, 0, null));
        }

        rows.Add(new OriginalRow(OriginalLogbookScreen.ClosedLogKey, "FLIGHT LOG", OriginalRowKind.TextButton,
            ClosedLog.X, ClosedLog.Y, ClosedLog.Width, ClosedLog.Height, true, 0, null));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        Follow();
        if (OriginalWidgets.Indexed(row.Key, CareerMapPage.PortRowPrefix) is { } port && port < CareerPorts.All.Count)
        {
            (_pick, _trip) = (port, null);
            return;
        }

        switch (row.Key)
        {
            case CareerMapPage.TravelKey when _pick is { } destination:
                // A trip made drops the pick, so the moored note tells of it, then raises the event the trip or
                // the arrival rolled. The chart plays no run; the zeppelin is moored on arrival.
                if (Career.Travel(CareerPorts.All[destination].Id) is { Refusal: null } trip)
                {
                    (_trip, _pick) = (trip, null);
                    Router.AskEvent();
                }

                break;
            case OriginalLogbookScreen.ClosedLogKey:
                Router.OpenLast();
                break;
            default:
                _trip = null;
                Router.BridgeAction(row);
                break;
        }
    }

    /// <summary>The map on the table, under the paper: the sheet, the nations, a city per port with the picked
    /// one ringed, and the zeppelin moored.</summary>
    public override void ComposeTable(BoardLayers table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (Follow() is { } state)
        {
            CareerMapPage.ChartSheets.Compose(table, Career.Nations, state.Voyage.Moored, _pick is { } pick ? CareerPorts.All[pick] : null);
        }
    }

    /// <summary>The paper over the map: the telegram, the notes, the stopwatches, the moored note and the
    /// picked port's tag.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Follow() is not { } state)
        {
            return;
        }

        float caption = ChromeType.Size(ChromeSize.Caption), note = ChromeType.Size(ChromeSize.Note);
        Paper(layers, "telegram", 213f, 108f, Telegram, "STANDING ORDERS", caption, CareerChartContent.Orders(state), fit: false);
        Paper(layers, "note", 206f, 166f, ComingNote, "COMING EVENTS", caption, CareerChartContent.Coming(state), fit: true);
        var figures = CareerChartContent.Figures(state);
        Paper(layers, "note", 206f, 166f, FiguresNote, figures[0], note, figures.Skip(1).ToList(), fit: true);
        CareerLogbookChrome.ComposeStopwatch(layers, "Heat", state.Notoriety.Heat, Watches[0].X, Watches[0].Y);
        CareerLogbookChrome.ComposeStopwatch(layers, "Fame", state.Notoriety.Fame, Watches[1].X, Watches[1].Y);

        var picked = _pick is { } pick ? CareerPorts.All[pick] : null;
        var moored = CareerMapContent.StatusLines(state, picked, _trip, null);
        Paper(layers, "note", 206f, 166f, (ColumnX, ColumnY, ColumnWidth, MooredHeight), moored[0], note, moored.Skip(1).ToList(), fit: false);
        if (picked != null)
        {
            var (tx, ty) = TagAt(picked);
            layers.Pictures.Add(CareerLogbookChrome.Picture("string_tag", tx - TagMargin, ty - TagMargin, 235f, 157f));
            var lines = CareerMapContent.PortTag(state, picked);
            Write(layers, lines[0], tx + 20f, ty + Pad, TagWidth - 26f, ChromeType.Size(ChromeSize.Body), bold: true);
            Block(layers, lines.Skip(1), tx + 10f, ty + Pad + 19f, TagWidth - 16f, TagPitch);
        }
    }
    /// <summary>A pin draws its focus ring round the pin; the closed log, its cover; every other row, a plaque.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        if (OriginalWidgets.Indexed(row.Key, CareerMapPage.PortRowPrefix) is { } port)
        {
            if (focused)
            {
                var (x, y) = CareerMapPage.ChartSheets.PinAt(CareerPorts.All[port]);
                layers.Fills.Add(Chrome.Host.FocusMark(row) with { X = x - PinFocus, Y = y - PinFocus, Width = 2f * PinFocus, Height = 2f * PinFocus });
            }

            return;
        }

        if (row.Key == OriginalLogbookScreen.ClosedLogKey)
        {
            Chrome.ComposeClosedLog(row, Career.Current?.Name ?? string.Empty, focused, layers);
            return;
        }

        Chrome.ComposePlaque(row, focused, layers);
    }

    private static bool Covers((float X, float Y) spot, (float X, float Y) pin) =>
        Overlaps((spot.X, spot.Y, TagWidth, TagHeight), (pin.X - PinClear, pin.Y - PinClear, 2f * PinClear, 2f * PinClear));

    private static bool Overlaps((float X, float Y, float Width, float Height) a, (float X, float Y, float Width, float Height) b) =>
        a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

    // A paper slot stretched round a body rectangle, a bold heading and the lines under it in one wrapped
    // block. A fitted paper ends under its lines, never past the rectangle.
    private static void Paper(BoardLayers layers, string slot, float frameWidth, float frameHeight,
        (float X, float Y, float Width, float Height) body, string heading, float headingSize, IReadOnlyList<string> lines, bool fit)
    {
        float height = fit ? Math.Min(body.Height, (2f * Pad) + Pitch + 2f + (lines.Count * Pitch)) : body.Height;
        layers.Pictures.Add(CareerLogbookChrome.Picture(slot, body.X - NoteMargin, body.Y - NoteMargin, frameWidth, frameHeight,
            drawnWidth: body.Width + (2f * NoteMargin), drawnHeight: height + (2f * NoteMargin)));
        Write(layers, heading, body.X + Pad, body.Y + Pad, body.Width - (2f * Pad), headingSize, bold: true);
        Block(layers, lines, body.X + Pad, body.Y + Pad + Pitch + 2f, body.Width - (2f * Pad), Pitch);
    }

    // Lines in the paper's ink as one block at one pitch, each wrapped to the width.
    private static void Block(BoardLayers layers, IEnumerable<string> lines, float x, float y, float width, float pitch) =>
        layers.Lines.Add(new BoardLine(string.Join("\n", lines), x, y, width, ChromeType.Size(ChromeSize.Note), BoardInk.Row,
            Leading: pitch, Colour: CareerLogbookChrome.Ink));

    // One line in the paper's ink, kept to its width: a longer one scrolls.
    private static void Write(BoardLayers layers, string text, float x, float y, float width, float size, bool bold) =>
        layers.Lines.Add(new BoardLine(text, x, y, width, size, BoardInk.Row, Bold: bold, Colour: CareerLogbookChrome.Ink) { Marquee = true });
    // The open career. Another gang's opening drops the pick and the trip told of.
    private CareerState? Follow()
    {
        if (!ReferenceEquals(Career.Current, _state))
        {
            (_state, _pick, _trip) = (Career.Current, null, null);
        }

        return _state;
    }
}
