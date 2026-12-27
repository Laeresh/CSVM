using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Chart tab, the career's hub: the strategic map on the table below the rail with the log
/// closed in its corner. A pin picks its port, whose string tag carries TRAVEL, and a pad walks from pin to pin. B or a
/// press off the ports closes the tag. The moored note heads WAIT A
/// DAY, the skip, FLY while a board contract is taken and the event sortie. The telegram, which opens CONTRACTS, the coming
/// events, the stopwatches and the figures lie where no pin or tag can be. The words are <see cref="CareerChartContent"/>'s and the map's.
/// </summary>
internal sealed class CareerChartPage : CareerLogbookPage
{
    /// <summary>A port's pin, indexed in <see cref="CareerPorts.All"/>'s order.</summary>
    public const string PortRowPrefix = "CM_PORT_";
    public const string TravelKey = "CM_TRAVEL";

    /// <summary>The chart sheet's paper round its map.</summary>
    public const float ChartMargin = 10f;

    /// <summary>The moored note's column in the Gulf, below Manhattan's tag and left of the log. It starts high enough
    /// that its most plaques, five (an act begun on a taken contract), end on the chart.</summary>
    internal const float ColumnX = 755f;
    internal const float ColumnY = 363f;
    internal const float ColumnWidth = 160f;

    /// <summary>TUNE. How far along its route a held trip's raiders strike (#501). The trip was settled at departure, so only
    /// the chart and the rail's day read it. Orchestrator default, open to the user.</summary>
    internal const float StrikeShare = 0.5f;

    /// <summary>The note of coming events as a row, which opens the Timeline.</summary>
    internal const string ComingKey = "LB_COMING";

    /// <summary>The standing-orders telegram as a row, which opens CONTRACTS.</summary>
    internal const string OrdersKey = "LB_ORDERS";

    /// <summary>CO-OP over the closed log, which opens the host's co-op page (<see cref="CareerCoopPage"/>).</summary>
    internal const string CoopKey = "LB_COOP";

    /// <summary>A string tag's body.</summary>
    internal const float TagWidth = CareerLogbookChrome.TagWidth;
    internal const float TagHeight = CareerLogbookChrome.TagHeight;

    /// <summary>A tag's skull's pitch along its line (<see cref="ComposeSkulls"/>).</summary>
    internal const float SkullPitch = 12f;

    // How far a tag stands off its pin.
    private const float TagGapX = 15f;
    private const float TagGapY = 12f;

    // The places a crowded pin's tag tries along one row, from its left corner to its right.
    private const int SlideSteps = 40;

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
    private const float PinFocus = 11f;
    private const float CursorWidth = 2.5f;
    private const int CursorSegments = 24;

    // A pin's reach when a tag is placed clear of it: the city's blocks round the pin.
    private const float PinClear = 7f;

    // The tag's marks: the gap before the crane, and the marks' drop below the line's top.
    private const float CraneGap = 6f;
    private const float MarkDrop = 1f;

    // The tag card's paper, cut back into a skull's eyes and teeth.
    private static readonly BoardTint TagPaper = new(255, 230, 170);

    // Each port's neighbours on the pad, up, down, left and right (Toward). The pins never move.
    private static readonly Lazy<int?[][]> Walks = new(() => Enumerable.Range(0, CareerPorts.All.Count)
        .Select(i => new[] { Toward(i, 0, -1), Toward(i, 0, 1), Toward(i, -1, 0), Toward(i, 1, 0) }).ToArray());

    // Each port's hit box (MapSheets.PinBox), which measures its pin against every other pin.
    private static readonly Lazy<(float X, float Y, float Width, float Height)[]> PinBoxes = new(() => CareerPorts.All.Select(PinBoxOf).ToArray());

    // The port picked on the chart, an index into CareerPorts.All, and the trip TRAVEL last made, both of
    // the career in _state.
    private CareerState? _state;
    private int? _pick;
    private Trip? _trip;

    // The voyage TRAVEL or CONTINUE TRAVEL last made, which the zeppelin glides along on the clock, with its first day and its days.
    // It glides between two shares of the route. Then whether the event it rolled waits for the landing.
    private Passage? _voyage;
    private bool _eventWaits;

    /// <summary>The Chart of <paramref name="router"/>'s.</summary>
    public CareerChartPage(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerBridge, spread: false)
    {
    }

    /// <summary>The chart's one sheet on the 1067-wide table below the rail, with Hawaii in its true place. The hub's
    /// notes lie on the open Pacific west of the coast. A degree of longitude is drawn three quarters as long as one of
    /// latitude, true near 41 N. The window matches <c>CSVM/data/career_map_ground.json</c>, which
    /// <c>scripts/PaintCareerChart.py</c> paints the sheet in.</summary>
    public static MapWindow Chart { get; } = new(-179, -57, 9, 55, 18f, 65f, 1030f, 518f);

    /// <summary>The chart's sheets, which the sortie sheet and the refit's table draw too.</summary>
    public static MapSheets Sheets { get; } = new((Chart, Campaign.CareerSortieDraft.ChartArt, ChartMargin));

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

    /// <summary>The CO-OP plaque, over the closed log and clear of the moored column.</summary>
    internal static (float X, float Y, float Width, float Height) CoopPlaque { get; } = (ClosedLog.X, ClosedLog.Y - PlaquePitch, ClosedLog.Width, PlaqueHeight);

    /// <summary>The paper laid on the chart that a tag must keep clear of: the notes, the stopwatches, the
    /// moored column, the closed log and CO-OP.</summary>
    internal static IEnumerable<(float X, float Y, float Width, float Height)> Furniture =>
        new[] { Telegram, ComingNote, FiguresNote, (ColumnX, ColumnY, ColumnWidth, CareerChartPage.Chart.Y + CareerChartPage.Chart.Height - ColumnY), ClosedLog, CoopPlaque }
            .Concat(Watches.Select(w => (w.X + 14f, w.Y + 2f, 84f, 126f)));

    /// <summary>The day the rail shows while a voyage glides, counting up from its first day; null when none glides.</summary>
    internal int? Day => Glide is { } p && _voyage is { } voyage ? voyage.Day + (int)MathF.Round(p * voyage.Days) : null;

    // How far along its route the zeppelin has glided, eased between the voyage's shares, or null when none glides.
    private float? Glide => _voyage is { } voyage
        && Chrome.Motion.Progress(LogbookArrival.Voyage, 0d, LogbookMotion.VoyageTime(CareerTravel.Km(voyage.From, voyage.To)) * (voyage.End - voyage.Start)) is var p && p < 1f
        ? voyage.Start + ((voyage.End - voyage.Start) * LogbookMotion.EaseInOut(p)) : null;

    /// <summary>Where a port's tag body stands: left of the pin and below it, else right-below, left-above or
    /// right-above. A crowded pin's tag slides along those rows. The first spot on the chart that covers no other pin and no furniture wins.</summary>
    public static (float X, float Y) TagAt(Port port)
    {
        ArgumentNullException.ThrowIfNull(port);
        var chart = CareerChartPage.Chart;
        var (x, y) = CareerChartPage.Sheets.PinAt(port);
        float left = x - TagGapX - TagWidth, right = x + TagGapX, below = y + TagGapY, above = y - TagGapY - TagHeight;
        // A crowded pin with no clear corner slides its tag along the row below, then above, so it still covers no other pin.
        var spots = new[] { (left, below), (right, below), (left, above), (right, above) }
            .Concat(new[] { below, above }.SelectMany(top => Enumerable.Range(0, SlideSteps).Select(i => (left + (i * (right - left) / (SlideSteps - 1)), top))))
            .ToArray();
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

        // A pad walks from port to port (Toward); a press toward no port leaves the map by the spatial walk.
        static string? Key(int? port) => port is { } p ? CareerChartPage.PortRowPrefix + p.ToString(CultureInfo.InvariantCulture) : null;
        for (int i = 0; i < CareerPorts.All.Count; i++)
        {
            var (x, y, width, height) = PinBoxes.Value[i];
            var walk = Walks.Value[i];
            rows.Add(new OriginalRow(Key(i)!, CareerPorts.All[i].Name, OriginalRowKind.ListRow, x, y, width, height, true, 0, null)
            {
                UpTo = Key(walk[0]),
                DownTo = Key(walk[1]),
                LeftTo = Key(walk[2]),
                RightTo = Key(walk[3]),
            });
        }

        // TRAVEL stands on the picked port's tag, under its lines.
        if (_pick is { } pick)
        {
            var (tx, ty) = TagAt(CareerPorts.All[pick]);
            rows.Add(new OriginalRow(CareerChartPage.TravelKey, Lines.Text("career_chart.travel"), OriginalRowKind.TextButton, tx + 10f, ty + TagHeight - Pad - PlaqueHeight + 4f,
                100f, PlaqueHeight - 4f, CareerMapContent.CanTravel(state, pick), 0, null));
        }

        // The bridge's own rows under the moored note, its keys kept. SCUTTLE is the roster's (CareerRosterShelf).
        var plaques = new List<(string Key, string Label, bool Enabled)>
        {
            (CareerBridgePage.WaitKey, Lines.Text("career.wait_a_day"), CareerBridgeContent.CanWait(state)),
            (CareerBridgePage.SkipKey, CareerBridgeContent.SkipLabel(state), !state.Finished),
        };
        // A taken defence or event sortie has its own row above, so FLY stands for a board contract only.
        if (state.Jobs.ActiveContract is { Job: not JobType.Defence, Event: null })
        {
            plaques.Add((CareerBridgePage.FlyKey, Lines.Text("career.fly"), state.Jobs.CanFlyContract));
        }

        if (CareerBridgeContent.EventSortie(state) is { } sortie)
        {
            plaques.Add((CareerBridgePage.EventSortieKey, sortie.Label, sortie.Live));
        }

        if (CareerBridgeContent.FlyAct(state) is { } act)
        {
            plaques.Add((CareerBridgePage.ActKey, act.Label, act.Live));
            plaques.Add((CareerBridgePage.GiveUpKey, Lines.Text("career_chart.give_up_the_act_caps"), !state.Finished));
        }

        for (int i = 0; i < plaques.Count; i++)
        {
            rows.Add(new OriginalRow(plaques[i].Key, plaques[i].Label, OriginalRowKind.TextButton,
                ColumnX, ColumnY + MooredHeight + 8f + (i * PlaquePitch), ColumnWidth, PlaqueHeight, plaques[i].Enabled, 0, null));
        }

        rows.Add(new OriginalRow(OriginalLogbookScreen.ClosedLogKey, Lines.Text("career.flight_log"), OriginalRowKind.TextButton,
            ClosedLog.X, ClosedLog.Y, ClosedLog.Width, ClosedLog.Height, true, 0, null));

        // The guest page is a guest's way back, so a followed career's Chart has none.
        if (Router.Door is { IsCoopGuest: false })
        {
            rows.Add(new OriginalRow(CoopKey, Lines.Text("career.co_op"), OriginalRowKind.TextButton, CoopPlaque.X, CoopPlaque.Y, CoopPlaque.Width, CoopPlaque.Height, true, 0, null));
        }

        rows.Add(new OriginalRow(ComingKey, Lines.Text("career_chart.coming_events"), OriginalRowKind.TextButton, ComingNote.X, ComingNote.Y, ComingNote.Width,
            Fitted(ComingNote.Height, CareerChartContent.Coming(state).Count), true, 0, null));
        rows.Add(new OriginalRow(OrdersKey, Lines.Text("career_chart.standing_orders"), OriginalRowKind.TextButton, Telegram.X, Telegram.Y, Telegram.Width, Telegram.Height, true, 0, null));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        Follow();
        if (OriginalWidgets.Indexed(row.Key, CareerChartPage.PortRowPrefix) is { } port && port < CareerPorts.All.Count)
        {
            // The pin opens with TRAVEL under the cursor where it can go, so A picks and A again travels.
            (_pick, _trip) = (port, null);
            if (CareerMapContent.CanTravel(_state!, port))
            {
                Chrome.Host.FocusKey(CareerChartPage.TravelKey);
            }

            return;
        }

        // A press anywhere but a port or TRAVEL closes the pin.
        if (row.Key != CareerChartPage.TravelKey)
        {
            _pick = null;
        }

        switch (row.Key)
        {
            case CareerChartPage.TravelKey when _pick is { } destination:
                // A trip made drops the pick, so the moored note tells of it. The career moors at once while the zeppelin
                // glides there on the chart, or to where raiders hold it. The event the trip or the arrival rolled waits for the landing.
                var (from, day) = (Career.Current!.Voyage.Moored, Career.Current.Day);
                if (Career.Travel(CareerPorts.All[destination].Id) is { Refusal: null } trip)
                {
                    (_trip, _pick) = (trip, null);
                    _voyage = Passage.Out(from, day, Career.Current);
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
            case OrdersKey:
                Router.OpenTab(Array.FindIndex(OriginalLogbookScreen.Tabs, t => t.Screen == OriginalScreen.CareerContracts));
                break;
            case CoopKey:
                Router.OpenCoop();
                break;
            default:
                var held = Career.Current?.Voyage.Held;
                _trip = null;
                Router.Bridge.Activate(row);

                // CONTINUE TRAVEL glides the held zeppelin on from the strike, and the moored note then tells of the whole trip.
                if (held is { } h && Career.Current is { Voyage.Held: null } state)
                {
                    _trip = h.Trip;
                    _voyage = Passage.On(h, state);
                    Chrome.Motion.Arrive(LogbookArrival.Voyage);
                }

                break;
        }
    }

    /// <summary>B or Esc closes an open pin, the cursor back on its port.</summary>
    public override bool Back() => Unpick();

    /// <summary>A click on no row closes an open pin.</summary>
    public override bool ClickOff() => Unpick();

    /// <summary>The map on the table, under the paper: the sheet, the nations, a city per port with the picked
    /// one ringed, and the zeppelin moored.</summary>
    public override void ComposeTable(BoardLayers table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (Follow() is not { } state)
        {
            return;
        }

        if (!ComposeLeg(table, state))
        {
            CareerChartPage.Sheets.Compose(table, state.Voyage.Moored, _pick is { } pick ? CareerPorts.All[pick] : null,
                Chrome.Motion.Bob, Chrome.Motion.Pulse, Chrome.Motion.March);
        }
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
            // The port cursor is a red ring round the pin: the focus box's grey is lost on the nations' tints.
            if (focused)
            {
                var (x, y) = CareerChartPage.Sheets.PinAt(CareerPorts.All[port]);
                var red = CareerLogbookChrome.Alarm;
                for (int s = 0; s < CursorSegments; s++)
                {
                    double a0 = Math.Tau * s / CursorSegments, a1 = Math.Tau * (s + 1) / CursorSegments;
                    layers.Strokes.Add(new BoardStroke(x + (PinFocus * (float)Math.Cos(a0)), y + (PinFocus * (float)Math.Sin(a0)),
                        x + (PinFocus * (float)Math.Cos(a1)), y + (PinFocus * (float)Math.Sin(a1)), red.R, red.G, red.B)
                    { Smooth = true, Width = CursorWidth });
                }
            }

            return;
        }

        if (row.Key == CareerChartPage.TravelKey)
        {
            return;
        }

        // The notes are drawn with the paper; their rows add only the focus mark.
        if (row.Key is ComingKey or OrdersKey)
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
        var watches = new[] { (Lines.Text("career.heat"), state.Notoriety.Heat, -4f), (Lines.Text("career.fame"), state.Notoriety.Fame, 3f) };
        for (int i = 0; i < watches.Length; i++)
        {
            // Each lies tilted about its face's pivot, the case's (56, 86).
            var card = CareerLogbookChrome.Card(watches[i].Item3, at[i].X + 56f, at[i].Y + 86f);
            CareerLogbookChrome.ComposeStopwatch(card, watches[i].Item1, watches[i].Item2, at[i].X, at[i].Y, sweep);
            lay?.Invoke(i, card);
            layers.AddPage(card, 0f);
        }
    }

    /// <summary>The day the rail shows while raiders hold a trip (#501): the strike's, without the days still to fly. A fight
    /// since adds its days. Null with no trip held.</summary>
    internal static int? HeldDay(CareerState? state) => state?.Voyage.Held is { } held
        ? state.Day - held.Trip.Days + (int)MathF.Round(StrikeShare * held.Trip.Days) : null;

    /// <summary>The port a pad press from port <paramref name="from"/> walks to: the nearest by its pin, the distance across
    /// the press counting double. A pin further across than twice its way along takes none. Null where no port lies that way.</summary>
    internal static int? Toward(int from, int moveX, int moveY)
    {
        var (x, y) = CareerChartPage.Sheets.PinAt(CareerPorts.All[from]);
        int? best = null;
        float rank = float.MaxValue;
        for (int i = 0; i < CareerPorts.All.Count; i++)
        {
            var (px, py) = CareerChartPage.Sheets.PinAt(CareerPorts.All[i]);
            float along = ((px - x) * moveX) + ((py - y) * moveY), across = Math.Abs(((px - x) * moveY) - ((py - y) * moveX));
            if (i != from && along > 0f && across <= 2f * along && along + (2f * across) < rank)
            {
                (best, rank) = (i, along + (2f * across));
            }
        }

        return best;
    }

    /// <summary>A tag's marks from (x, y), the top left of their line: a skull per threat point, then a crane at a shipyard.
    /// They are strokes in the paper's ink, which a card's turn draws smoothed.</summary>
    internal static void ComposeMarks(BoardLayers layers, float x, float y, int skulls, bool crane)
    {
        ComposeSkulls(layers, x, y, skulls, 1f, CareerLogbookChrome.Ink);
        if (crane)
        {
            Crane(layers, x + (skulls * SkullPitch) + CraneGap, y);
        }
    }

    /// <summary><paramref name="count"/> skulls in a row from (x, y), their top left, each <paramref name="scale"/> times a
    /// tag's skull (9 wide, 10 tall) in <paramref name="ink"/>. A threat reads so on the tag, CONTRACTS and the briefing.</summary>
    internal static void ComposeSkulls(BoardLayers layers, float x, float y, int count, float scale, BoardTint ink)
    {
        ArgumentNullException.ThrowIfNull(layers);
        for (int i = 0; i < count; i++)
        {
            Skull(layers, x + (i * SkullPitch * scale), y, scale, ink);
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

        if (!ComposeLeg(layers, state))
        {
            CareerChartPage.Sheets.Compose(layers, state.Voyage.Moored, null, Chrome.Motion.Bob);
        }

        ComposePaper(state, null, Array.Empty<OriginalRow>(), -1, layers);
        if (Chrome.Motion.Flying(LogbookArrival.Open) != null)
        {
            return;
        }

        var closed = new OriginalRow(OriginalLogbookScreen.ClosedLogKey, Lines.Text("career.flight_log"), OriginalRowKind.TextButton,
            ClosedLog.X, ClosedLog.Y, ClosedLog.Width, ClosedLog.Height, false, 0, null);
        // Laid as a page, as on the Chart, so the cities' strokes on the sheet stay under its cover.
        var cover = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        Chrome.ComposeClosedLog(closed, state.Name, focused: false, cover);
        layers.AddPage(cover, 0f);
    }

    /// <summary>On a co-op guest whose Chart shows, glides the host's voyage from the followed career <paramref name="before"/>
    /// to the one now followed. It glides as the host's own Chart does, to the same port and day. The moored note tells of the
    /// trip. Only a save that carries a trip of <paramref name="before"/> glides. The host answers the event the trip rolled,
    /// so none waits here.</summary>
    internal void FollowVoyage(CareerState before)
    {
        ArgumentNullException.ThrowIfNull(before);

        // Taken before Follow drops them, so a later save that moves nothing keeps a glide that runs.
        var gliding = Glide != null ? (_voyage, _trip) : (null, null);
        if (Follow() is not { } after)
        {
            return;
        }

        if (Travelled(before, after) is { } trip)
        {
            (_voyage, _trip) = (Passage.Out(before.Voyage.Moored, before.Day, after), trip);
        }
        else if (Continued(before, after) is { } held)
        {
            (_voyage, _trip) = (Passage.On(held, after), held.Trip);
        }
        else
        {
            (_voyage, _trip) = gliding;
            return;
        }

        Chrome.Motion.Arrive(LogbookArrival.Voyage);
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

    private static (float X, float Y, float Width, float Height) PinBoxOf(Port port) => Sheets.PinBox(port);

    // The trip TRAVEL made from `before` to `after`, or null when `after` is no such step of the same career. Another save
    // of the gang, opened at another port, must land moored. The fuel paid on the departure day proves the trip.
    private static Trip? Travelled(CareerState before, CareerState after)
    {
        var (was, now) = (before.Voyage, after.Voyage);
        if (after.Seed != before.Seed || after.Name != before.Name || was.Held != null || now.Moored == was.Moored || after.Day <= before.Day)
        {
            return null;
        }

        int FuelEntries(CareerState c) => c.Ledger.Entries.Count(e => e.Category == LedgerCategory.Fuel && e.Day == before.Day);
        if (FuelEntries(after) <= FuelEntries(before))
        {
            return null;
        }

        var fuel = after.Ledger.Entries.Last(e => e.Category == LedgerCategory.Fuel && e.Day == before.Day);
        return now.Held is { } held && held.From == was.Moored ? held.Trip : new Trip(after.Day - before.Day, -fuel.Cash, null);
    }

    // The held trip CONTINUE TRAVEL landed between `before` and `after`, or null when `after` is no such step.
    private static (Port From, Trip Trip)? Continued(CareerState before, CareerState after) =>
        after.Seed == before.Seed && after.Name == before.Name && before.Voyage.Held is { } held && after.Voyage.Held == null
            && after.Voyage.Moored == before.Voyage.Moored && after.Day >= before.Day && after.Jobs.PendingDefence == null
            ? held : null;

    // A skull 9 wide and 10 tall from (x, y), times `s`: a round cranium over a narrower jaw, in rows of ink. The eyes, the
    // nose and the gaps between the teeth are cut back in the card's paper.
    private static void Skull(BoardLayers layers, float x, float y, float s, BoardTint ink)
    {
        const float Radius = 4.2f, Jaw = 7.5f, JawHalf = 2.6f;
        float cx = x + (4.5f * s);
        for (float row = 0.5f; row < 10f; row += 1f)
        {
            float dy = row - Radius, half = s * (row < Jaw ? MathF.Sqrt(MathF.Max(0f, (Radius * Radius) - (dy * dy))) : JawHalf);
            Mark(layers, cx - half, y + (row * s), cx + half, y + (row * s), 1.1f * s, ink);
        }

        Mark(layers, cx - (2.8f * s), y + (4.6f * s), cx - (0.8f * s), y + (4.6f * s), 2f * s, TagPaper);
        Mark(layers, cx + (0.8f * s), y + (4.6f * s), cx + (2.8f * s), y + (4.6f * s), 2f * s, TagPaper);
        Mark(layers, cx, y + (6.2f * s), cx, y + (7.2f * s), 0.9f * s, TagPaper);
        Mark(layers, cx - s, y + (8.2f * s), cx - s, y + (10f * s), 0.6f * s, TagPaper);
        Mark(layers, cx + s, y + (8.2f * s), cx + s, y + (10f * s), 0.6f * s, TagPaper);
    }

    // A dockside crane 12 wide and 10 tall from (x, y). Its foot, mast and jib carry a counterweight, a tie and a hook.
    private static void Crane(BoardLayers layers, float x, float y)
    {
        var ink = CareerLogbookChrome.Ink;
        Mark(layers, x + 1f, y + 10f, x + 6f, y + 10f, 1.4f, ink);
        Mark(layers, x + 3.5f, y + 10f, x + 3.5f, y + 0.5f, 1.4f, ink);
        Mark(layers, x, y + 2f, x + 12f, y + 2f, 1.2f, ink);
        Mark(layers, x + 0.8f, y + 2f, x + 0.8f, y + 4.2f, 1.6f, ink);
        Mark(layers, x + 3.5f, y + 0.5f, x + 12f, y + 2f, 0.6f, ink);
        Mark(layers, x + 10.5f, y + 2f, x + 10.5f, y + 7.6f, 0.6f, ink);
        Mark(layers, x + 10.5f, y + 7.6f, x + 9f, y + 7.6f, 1f, ink);
        Mark(layers, x + 9f, y + 7.6f, x + 9f, y + 6.6f, 1f, ink);
    }

    private static void Mark(BoardLayers layers, float x1, float y1, float x2, float y2, float width, BoardTint tint) =>
        layers.Strokes.Add(new BoardStroke(x1, y1, x2, y2, tint.R, tint.G, tint.B) { Width = width });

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
        Paper(motion, layers, 0, -2f, "telegram", 213f, 108f, Telegram, Lines.Text("career_chart.standing_orders"), caption,
            CareerChartContent.Orders(state, seq => Campaign.LegendsBriefing.NameOf(Chrome.Host.MenuStrings, seq)), fit: false);
        Paper(motion, layers, 1, 1.5f, "note", 206f, 166f, ComingNote, Lines.Text("career_chart.coming_events"), caption, CareerChartContent.Coming(state), fit: true);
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
            var lines = CareerMapContent.PortTag(state, picked);
            CareerLogbookChrome.ComposeTag(tag, tx, ty, lines, CareerChartPage.Sheets.PinAt(picked), TagHeight);
            var (mx, my) = CareerLogbookChrome.TagLine(tx, ty, lines.IndexOf(CareerMapContent.MarksLine) - 1);
            var (skulls, crane) = CareerMapContent.Marks(state, picked);
            ComposeMarks(tag, mx, my + MarkDrop, skulls, crane);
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

    // The map with the zeppelin on a route, false with it moored. On a voyage it glides nose first from its last port to the new
    // one, which stands ringed at the route's end. A held trip's zeppelin waits where its raiders struck.
    private bool ComposeLeg(BoardLayers layers, CareerState state)
    {
        (Port From, Port To, float Share)? leg = Glide is { } p && _voyage is { } voyage ? (voyage.From, voyage.To, p)
            : state.Voyage.Held is { } held ? (held.From, state.Voyage.Moored, StrikeShare)
            : null;
        if (leg is not { } at)
        {
            return false;
        }

        var (from, to) = (CareerChartPage.Sheets.Lifted(at.From), CareerChartPage.Sheets.Lifted(at.To));
        CareerChartPage.Sheets.Compose(layers, state.Voyage.Moored, at.To, 0f, null, Chrome.Motion.March,
            (from.X + ((to.X - from.X) * at.Share), from.Y + ((to.Y - from.Y) * at.Share)), MapSheets.Course(from, to));
        return true;
    }

    // Closes the open pin, the cursor on its port; false with none open.
    private bool Unpick()
    {
        if (Follow() == null || _pick is not { } pick)
        {
            return false;
        }

        _pick = null;
        Chrome.Host.FocusKey(CareerChartPage.PortRowPrefix + pick.ToString(CultureInfo.InvariantCulture));
        return true;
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

    // A voyage the zeppelin glides along: its ports, its first day and days, between two shares of the route.
    private readonly record struct Passage(Port From, Port To, int Day, int Days, float Start, float End)
    {
        // TRAVEL from `from` on `day` into `after`: to the strike while raiders hold the trip, else the whole way.
        public static Passage Out(Port from, int day, CareerState after) =>
            new(from, after.Voyage.Moored, day, after.Day - day, 0f, after.Voyage.Held != null ? StrikeShare : 1f);

        // CONTINUE TRAVEL of the `held` trip into `after`, on from the strike.
        public static Passage On((Port From, Trip Trip) held, CareerState after) =>
            new(held.From, after.Voyage.Moored, after.Day - held.Trip.Days, held.Trip.Days, StrikeShare, 1f);
    }
}
