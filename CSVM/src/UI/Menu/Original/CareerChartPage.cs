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
/// DAY, the skip and the event sortie. The telegram, the coming events, the stopwatches and the
/// figures lie where no pin or tag can be. The words are <see cref="CareerChartContent"/>'s and the map's.
/// </summary>
internal sealed class CareerChartPage : CareerLogbookPage
{
    /// <summary>A port's pin, indexed in <see cref="CareerPorts.All"/>'s order.</summary>
    public const string PortRowPrefix = "CM_PORT_";
    public const string TravelKey = "CM_TRAVEL";

    /// <summary>The chart's sheet, committed under a name the editor does not import. Its deckled shape is the
    /// sibling <c>.mask.png.bin</c>.</summary>
    public const string ChartArt = "res://data/career_map_chart.jpg.bin";

    /// <summary>The chart sheet's paper round its map.</summary>
    public const float ChartMargin = 10f;

    /// <summary>The moored note's column in the Gulf, below Manhattan's tag and left of the log.</summary>
    internal const float ColumnX = 755f;
    internal const float ColumnY = 392f;
    internal const float ColumnWidth = 160f;

    /// <summary>The note of coming events as a row, which opens the Timeline.</summary>
    internal const string ComingKey = "LB_COMING";

    /// <summary>A string tag's body.</summary>
    internal const float TagWidth = CareerLogbookChrome.TagWidth;
    internal const float TagHeight = CareerLogbookChrome.TagHeight;

    // How far a tag stands off its pin.
    private const float TagGapX = 15f;
    private const float TagGapY = 12f;

    // A port's tag hangs a little askew, in degrees clockwise, as the notes lie thrown on the chart.
    private const float TagTilt = -2.5f;

    // A note's frame round its body and the text's inset and pitch. The moored note holds its heading and up
    // to three lines at one height, so the plaques under it never move.
    private const float NoteMargin = 8f;
    private const float Pad = 6f;
    private const float Pitch = 14f;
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

    // The voyage TRAVEL last made, which the zeppelin glides along on the clock, with its first day and its days. Then whether
    // the event it rolled waits for the landing.
    private (Port From, Port To, int Day, int Days)? _voyage;
    private bool _eventWaits;

    /// <summary>The Chart of <paramref name="router"/>'s.</summary>
    public CareerChartPage(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerBridge, spread: false)
    {
    }

    /// <summary>The chart's one sheet on the 1067-wide table below the rail, with Hawaii in its true place. The hub's
    /// notes lie on the open Pacific west of the coast. A degree of longitude is drawn three quarters as long as one of
    /// latitude, true near 41 N. The window matches <c>CSVM/data/career_map_ground.json</c>, which
    /// <c>scripts/CropCareerMapGround.ps1</c> cut the sheet to.</summary>
    public static MapWindow Chart { get; } = new(-179, -57, 9, 55, 18f, 65f, 1030f, 518f);

    /// <summary>The chart's sheets, which the sortie sheet and the refit's table draw too.</summary>
    public static MapSheets Sheets { get; } = new((Chart, ChartArt, ChartMargin));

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
        new[] { Telegram, ComingNote, FiguresNote, (ColumnX, ColumnY, ColumnWidth, CareerChartPage.Chart.Y + CareerChartPage.Chart.Height - ColumnY), ClosedLog }
            .Concat(Watches.Select(w => (w.X + 14f, w.Y + 2f, 84f, 126f)));

    /// <summary>The day the rail shows while a voyage glides, counting up from its first day; null when none glides.</summary>
    internal int? Day => Glide is { } p && _voyage is { } voyage ? voyage.Day + (int)MathF.Round(p * voyage.Days) : null;

    // How far the zeppelin has glided on its voyage, eased, or null when none glides.
    private float? Glide => _voyage is { } voyage
        && Chrome.Motion.Progress(LogbookArrival.Voyage, 0d, LogbookMotion.VoyageTime(CareerTravel.Km(voyage.From, voyage.To))) is var p && p < 1f
        ? LogbookMotion.EaseInOut(p) : null;

    /// <summary>Where a port's tag body stands: left of the pin and below it, else right-below, left-above or
    /// right-above. The first spot on the chart that covers no other pin and no furniture wins.</summary>
    public static (float X, float Y) TagAt(Port port)
    {
        ArgumentNullException.ThrowIfNull(port);
        var chart = CareerChartPage.Chart;
        var (x, y) = CareerChartPage.Sheets.PinAt(port);
        float left = x - TagGapX - TagWidth, right = x + TagGapX, below = y + TagGapY, above = y - TagGapY - TagHeight;
        var spots = new[] { (left, below), (right, below), (left, above), (right, above) };
        return spots.FirstOrDefault(s => s.Item1 >= chart.X && s.Item1 + TagWidth <= chart.X + chart.Width
            && s.Item2 >= chart.Y && s.Item2 + TagHeight <= chart.Y + chart.Height
            && !CareerPorts.All.Where(o => o != port).Any(o => Covers(s, CareerChartPage.Sheets.PinAt(o)))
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
            var (x, y, width, height) = CareerChartPage.Sheets.PinBox(CareerPorts.All[i]);
            rows.Add(new OriginalRow(CareerChartPage.PortRowPrefix + i.ToString(CultureInfo.InvariantCulture), CareerPorts.All[i].Name,
                OriginalRowKind.ListRow, x, y, width, height, true, 0, null));
        }

        // TRAVEL stands on the picked port's tag, under its lines.
        if (_pick is { } pick)
        {
            var (tx, ty) = TagAt(CareerPorts.All[pick]);
            rows.Add(new OriginalRow(CareerChartPage.TravelKey, "TRAVEL", OriginalRowKind.TextButton, tx + 10f, ty + TagHeight - Pad - PlaqueHeight + 4f,
                100f, PlaqueHeight - 4f, CareerMapContent.CanTravel(state, pick), 0, null));
        }

        // The bridge's own rows under the moored note, its keys kept. SCUTTLE is the roster's (CareerRosterShelf).
        var plaques = new List<(string Key, string Label, bool Enabled)>
        {
            (CareerBridgePage.WaitKey, "WAIT A DAY", CareerBridgeContent.CanWait(state)),
            (CareerBridgePage.SkipKey, CareerBridgeContent.SkipLabel(state), !state.Finished),
        };
        if (CareerBridgeContent.EventSortie(state) is { } sortie)
        {
            plaques.Add((CareerBridgePage.EventSortieKey, sortie.Label, sortie.Live));
        }

        if (CareerBridgeContent.FlyAct(state) is { } act)
        {
            plaques.Add((CareerBridgePage.ActKey, act.Label, act.Live));
            plaques.Add((CareerBridgePage.GiveUpKey, "GIVE UP THE ACT", !state.Finished));
        }

        for (int i = 0; i < plaques.Count; i++)
        {
            rows.Add(new OriginalRow(plaques[i].Key, plaques[i].Label, OriginalRowKind.TextButton,
                ColumnX, ColumnY + MooredHeight + 8f + (i * PlaquePitch), ColumnWidth, PlaqueHeight, plaques[i].Enabled, 0, null));
        }

        rows.Add(new OriginalRow(OriginalLogbookScreen.ClosedLogKey, "FLIGHT LOG", OriginalRowKind.TextButton,
            ClosedLog.X, ClosedLog.Y, ClosedLog.Width, ClosedLog.Height, true, 0, null));
        rows.Add(new OriginalRow(ComingKey, "COMING EVENTS", OriginalRowKind.TextButton, ComingNote.X, ComingNote.Y, ComingNote.Width,
            Fitted(ComingNote.Height, CareerChartContent.Coming(state).Count), true, 0, null));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        Follow();
        if (OriginalWidgets.Indexed(row.Key, CareerChartPage.PortRowPrefix) is { } port && port < CareerPorts.All.Count)
        {
            (_pick, _trip) = (port, null);
            return;
        }

        switch (row.Key)
        {
            case CareerChartPage.TravelKey when _pick is { } destination:
                // A trip made drops the pick, so the moored note tells of it. The career moors at once while the zeppelin
                // glides there on the chart. The event the trip or the arrival rolled waits for the landing.
                var (from, day) = (Career.Current!.Voyage.Moored, Career.Current.Day);
                if (Career.Travel(CareerPorts.All[destination].Id) is { Refusal: null } trip)
                {
                    (_trip, _pick) = (trip, null);
                    _voyage = (from, Career.Current.Voyage.Moored, day, Career.Current.Day - day);
                    Chrome.Motion.Arrive(LogbookArrival.Voyage);
                    _eventWaits = true;
                    Settle();
                }

                break;
            case OriginalLogbookScreen.ClosedLogKey:
                Router.OpenLast();
                break;
            case ComingKey:
                Router.OpenTab(Array.FindIndex(OriginalLogbookScreen.Tabs, t => t.Screen == OriginalScreen.CareerTimeline));
                break;
            default:
                _trip = null;
                Router.Bridge.Activate(row);
                break;
        }
    }

    /// <summary>The map on the table, under the paper: the sheet, the nations, a city per port with the picked
    /// one ringed, and the zeppelin moored.</summary>
    public override void ComposeTable(BoardLayers table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (Follow() is not { } state)
        {
            return;
        }

        // On a voyage the zeppelin glides nose first from its last port to the new one, which stands ringed at the route's end.
        if (Glide is { } p && _voyage is { } voyage)
        {
            var (from, to) = (CareerChartPage.Sheets.Lifted(voyage.From), CareerChartPage.Sheets.Lifted(voyage.To));
            CareerChartPage.Sheets.Compose(table, Career.Nations, state.Voyage.Moored, voyage.To, 0f, null, Chrome.Motion.March,
                (from.X + ((to.X - from.X) * p), from.Y + ((to.Y - from.Y) * p)), MapSheets.Course(from, to));
            return;
        }

        CareerChartPage.Sheets.Compose(table, Career.Nations, state.Voyage.Moored, _pick is { } pick ? CareerPorts.All[pick] : null,
            Chrome.Motion.Bob, Chrome.Motion.Pulse, Chrome.Motion.March);
    }

    /// <summary>The paper over the map: the telegram, the notes, the stopwatches, the moored note and the
    /// picked port's tag.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Follow() is { } state)
        {
            ComposePaper(state, _pick is { } pick ? CareerPorts.All[pick] : null, rows, focus, layers);
        }
    }

    /// <summary>A pin draws its focus ring round the pin; the closed log, its cover; every other row, a plaque.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        if (OriginalWidgets.Indexed(row.Key, CareerChartPage.PortRowPrefix) is { } port)
        {
            if (focused)
            {
                var (x, y) = CareerChartPage.Sheets.PinAt(CareerPorts.All[port]);
                layers.Fills.Add(Chrome.Host.FocusMark(row) with { X = x - PinFocus, Y = y - PinFocus, Width = 2f * PinFocus, Height = 2f * PinFocus });
            }

            return;
        }

        if (row.Key == CareerChartPage.TravelKey)
        {
            return;
        }

        // The note is drawn with the paper; its row adds only the focus mark.
        if (row.Key == ComingKey)
        {
            if (focused)
            {
                Chrome.ComposeFocus(row, layers);
            }

            return;
        }

        // While the log flies back to its corner the router draws it over the paper, and its row waits.
        if (row.Key == OriginalLogbookScreen.ClosedLogKey)
        {
            if (Chrome.Motion.Flying(LogbookArrival.Close) == null)
            {
                Chrome.ComposeClosedLog(row, Career.Current?.Name ?? string.Empty, focused, layers);
            }

            return;
        }

        Chrome.ComposePlaque(row, focused, layers);
    }

    /// <summary>The hub's heat and fame stopwatches with the career's values, by their cases' top left in
    /// <paramref name="at"/>, heat first. Each is a card at a fixed tilt of its own. The sortie sheet takes the same pair.
    /// <paramref name="lay"/> moves each card by its index as it drops, and the hands stand <paramref name="sweep"/> of the way up.</summary>
    internal static void ComposeWatches(BoardLayers layers, CareerState state, IReadOnlyList<(float X, float Y)> at, Action<int, BoardLayers>? lay = null,
        float sweep = 1f)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(at);
        ArgumentNullException.ThrowIfNull(layers);
        var watches = new[] { ("Heat", state.Notoriety.Heat, -4f), ("Fame", state.Notoriety.Fame, 3f) };
        for (int i = 0; i < watches.Length; i++)
        {
            // Each lies tilted about its face's pivot, the case's (56, 86).
            var card = CareerLogbookChrome.Card(watches[i].Item3, at[i].X + 56f, at[i].Y + 86f);
            CareerLogbookChrome.ComposeStopwatch(card, watches[i].Item1, watches[i].Item2, at[i].X, at[i].Y, sweep);
            lay?.Invoke(i, card);
            layers.AddPage(card, 0f);
        }
    }

    /// <summary>The chart under an open spread, dimmed by the log's veil and covered by its pages. It draws the map with
    /// no port picked, the paper and the closed log, which is away while it flies to the centre. It lists no row, so none
    /// of it takes a press or the cursor.</summary>
    internal void ComposeUnder(BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Follow() is not { } state)
        {
            return;
        }

        CareerChartPage.Sheets.Compose(layers, Career.Nations, state.Voyage.Moored, null, Chrome.Motion.Bob);
        ComposePaper(state, null, Array.Empty<OriginalRow>(), -1, layers);
        if (Chrome.Motion.Flying(LogbookArrival.Open) != null)
        {
            return;
        }

        var closed = new OriginalRow(OriginalLogbookScreen.ClosedLogKey, "FLIGHT LOG", OriginalRowKind.TextButton,
            ClosedLog.X, ClosedLog.Y, ClosedLog.Width, ClosedLog.Height, false, 0, null);
        // Laid as a page, as on the Chart, so the cities' strokes on the sheet stay under its cover.
        var cover = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        Chrome.ComposeClosedLog(closed, state.Name, focused: false, cover);
        layers.AddPage(cover, 0f);
    }

    /// <summary>Lands a gliding voyage at once, a press's answer while it glides; false when none glides.</summary>
    internal bool Skip()
    {
        if (Glide == null)
        {
            return false;
        }

        Chrome.Motion.Arrive(LogbookArrival.None);
        Settle();
        return true;
    }

    /// <summary>Raises the event a landed voyage rolled, while the Chart shows. Leaving it first leaves the event for the
    /// Chart's next arrival, which raises it.</summary>
    internal void Settle()
    {
        if (_eventWaits && Glide == null)
        {
            _eventWaits = false;
            if (Router.Tab == 0)
            {
                Router.AskEvent();
            }
        }
    }

    private static bool Covers((float X, float Y) spot, (float X, float Y) pin) =>
        Overlaps((spot.X, spot.Y, TagWidth, TagHeight), (pin.X - PinClear, pin.Y - PinClear, 2f * PinClear, 2f * PinClear));

    private static bool Overlaps((float X, float Y, float Width, float Height) a, (float X, float Y, float Width, float Height) b) =>
        a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;

    // A paper slot stretched round a body rectangle, a bold heading and the lines under it in one wrapped
    // block. A fitted paper ends under its lines, never past the rectangle. It is the hub's note `drop` to land.
    private static void Paper(LogbookMotion motion, BoardLayers layers, int drop, float degrees, string slot, float frameWidth, float frameHeight,
        (float X, float Y, float Width, float Height) body, string heading, float headingSize, IReadOnlyList<string> lines, bool fit)
    {
        float height = fit ? Fitted(body.Height, lines.Count) : body.Height;
        var card = CareerLogbookChrome.Card(degrees, body.X + (body.Width / 2f), body.Y + (height / 2f));
        card.Pictures.Add(CareerLogbookChrome.Picture(slot, body.X - NoteMargin, body.Y - NoteMargin, frameWidth, frameHeight,
            drawnWidth: body.Width + (2f * NoteMargin), drawnHeight: height + (2f * NoteMargin)));
        CareerLogbookChrome.Write(card, heading, body.X + Pad, body.Y + Pad, body.Width - (2f * Pad), headingSize, bold: true);
        CareerLogbookChrome.Block(card, lines, body.X + Pad, body.Y + Pad + Pitch + 2f, body.Width - (2f * Pad), Pitch);
        DropNote(motion, card, drop);
        layers.AddPage(card, 0f);
    }

    // The hub's note `index` dropping onto the chart, in its turn after those before it.
    private static void DropNote(LogbookMotion motion, BoardLayers card, int index) =>
        motion.Drop(card, LogbookArrival.Hub, index * LogbookMotion.NoteStagger, LogbookMotion.NoteTime);

    // A fitted paper's body height for its heading and lines, never past the most.
    private static float Fitted(float most, int lines) => Math.Min(most, (2f * Pad) + Pitch + 2f + (lines * Pitch));

    // The paper over the map, and the picked port's tag carrying TRAVEL when one is picked.
    private void ComposePaper(CareerState state, Port? picked, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        float caption = ChromeType.Size(ChromeSize.Caption), note = ChromeType.Size(ChromeSize.Note);
        var motion = Chrome.Motion;
        Paper(motion, layers, 0, -2f, "telegram", 213f, 108f, Telegram, "STANDING ORDERS", caption,
            CareerChartContent.Orders(state, seq => Campaign.LegendsBriefing.NameOf(Chrome.Host.MenuStrings, seq)), fit: false);
        Paper(motion, layers, 1, 1.5f, "note", 206f, 166f, ComingNote, "COMING EVENTS", caption, CareerChartContent.Coming(state), fit: true);
        var figures = CareerChartContent.Figures(state);
        Paper(motion, layers, 2, -1f, "note", 206f, 166f, FiguresNote, figures[0], note, figures.Skip(1).ToList(), fit: true);
        ComposeWatches(layers, state, Watches, (i, card) => DropNote(motion, card, 3 + i), motion.Hands);

        // The moored note names the new port, so it waits for the gliding zeppelin to land there.
        if (Glide == null)
        {
            var moored = CareerMapContent.StatusLines(state, _trip);
            Paper(motion, layers, 5, 1.2f, "note", 206f, 166f, (ColumnX, ColumnY, ColumnWidth, MooredHeight), moored[0], note, moored.Skip(1).ToList(), fit: false);
        }

        if (picked != null)
        {
            // TRAVEL stands on the tag, so it turns with the tag's card.
            var (tx, ty) = TagAt(picked);
            var tag = CareerLogbookChrome.Card(TagTilt, tx + (TagWidth / 2f), ty + (TagHeight / 2f));
            CareerLogbookChrome.ComposeTag(tag, tx, ty, CareerMapContent.PortTag(state, picked), CareerChartPage.Sheets.PinAt(picked), TagHeight);
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Key == CareerChartPage.TravelKey)
                {
                    Chrome.ComposePlaque(rows[i], i == focus && !Chrome.Host.DialogOpen, tag);
                }
            }

            layers.AddPage(tag, 0f);
        }
    }

    // The open career. Another gang's opening drops the pick and the trip told of.
    private CareerState? Follow()
    {
        if (!ReferenceEquals(Career.Current, _state))
        {
            (_state, _pick, _trip, _voyage, _eventWaits) = (Career.Current, null, null, null, false);
        }

        return _state;
    }
}
