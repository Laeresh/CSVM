using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The sortie's debrief on the sortie chart, a clipboard (<see cref="CareerClipboard{TSheet}"/>) beside the briefing's map
/// and pins. Each objective's pin is stamped met or missed, a pencil cross stands where each enemy fell and a red ring
/// where an ambush came in. The top sheet is the after-action report, every line of the debrief
/// (<see cref="CareerDebriefPage"/>), with QUEUE ALL and CONTINUE under the board. An offered restart puts FLY AGAIN first. CONTINUE turns to the salvage sheet
/// while a pool waits, else to the Chart. The salvage sheet's picks and DONE go through the career; its end lands on the Chart.
/// </summary>
internal sealed class CareerSortieDebrief : CareerSortiePage
{
    /// <summary>CONTINUE and QUEUE ALL under the report, the debrief board's keys.</summary>
    public const string ContinueKey = nameof(BoardButton.Continue);

    public const string QueueAllKey = nameof(BoardButton.QueueAllRepairs);

    /// <summary>A failed sortie's FLY AGAIN, first under the report while second chances offer it (phase 6 B12).</summary>
    public const string FlyAgainKey = "CV_FLY_AGAIN";

    /// <summary>A salvage item's TAKE and SELL rows ahead of its index, and the salvage sheet's DONE.</summary>
    public const string SalvageTakePrefix = "CV_TAKE_";
    public const string SalvageSellPrefix = "CV_SELL_";
    public const string SalvageDoneKey = "CV_DONE";

    // A report line's pitch and its value column's width; a salvage item's band and its TAKE and SELL cells.
    private const float LinePitch = 17f;
    private const float ValueWidth = 90f;
    private const float ItemPitch = 36f;
    private const float TakeWidth = 64f;
    private const float SellWidth = 100f;
    private const float CellGap = 4f;

    // A kill cross's half span, the ambush ring's radius and segments, and a stamp's drop below its pin's head and tilt.
    private const float CrossHalf = 5f;
    private const float RingRadius = 9f;
    private const int RingSegments = 16;
    private const float StampDrop = 15f;
    private const float StampTilt = -8f;

    private static readonly BoardTint MetInk = new(34, 92, 46);

    // The debrief's rail: the report and the salvage, each a screen of its own, so every door into them lands here.
    private static readonly (string Word, string Line, OriginalScreen Screen)[] Flow =
    {
        ("DEBRIEF", "career_sortie.debrief", OriginalScreen.CareerDebrief),
        ("SALVAGE", "career_sortie.salvage", OriginalScreen.CareerSalvage),
    };

    private readonly CareerClipboard<DebriefSheet> _clip;
    private readonly Scroll _report;

    /// <summary>The debrief step of <paramref name="router"/>'s.</summary>
    public CareerSortieDebrief(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerDebrief)
    {
        _clip = new("LB_SALVAGE_LIST", chrome);
        _report = new(chrome, "LB_REPORT_LIST", CareerClipboard<DebriefSheet>.WritingX, CareerClipboard<DebriefSheet>.WritingWidth,
            CareerClipboard<DebriefSheet>.ListTop, CareerClipboard<DebriefSheet>.ListFoot);
    }

    /// <summary>The clipboard's sheets: the report on top, the salvage under it.</summary>
    internal enum DebriefSheet
    {
        Report,
        Salvage,
    }

    /// <summary>The flown sortie's chart, its briefing's map.</summary>
    protected override (BoardPicture Picture, EscapeRect World)? Map => Chart()?.Window(MapWindow.Width / MapWindow.Height);

    /// <summary>The report's plate and the salvage's.</summary>
    protected override IReadOnlyList<(string Word, string Line, OriginalScreen Screen)> Rail => Flow;

    /// <summary>The flown sortie's chart's name.</summary>
    protected override string? Title => Chart()?.ChartName;

    /// <summary>The clipboard comes in from the right edge.</summary>
    protected override bool DocumentSlides => true;

    // A salvage item's SELL and TAKE cells' lefts.
    private static float SellX => CareerClipboard<DebriefSheet>.WritingX + CareerClipboard<DebriefSheet>.WritingWidth - SellWidth;

    private static float TakeX => SellX - CellGap - TakeWidth;

    // Whether the salvage sheet shows, and whether a pool waits.
    private bool Salvage => Chrome.Host.Screen == OriginalScreen.CareerSalvage;

    // A co-op guest's pool is its host's to settle, so none waits on the guest.
    private bool PoolWaits => !Guest && Career.Current is { Spoils.Salvage.Count: > 0 };

    // Whether this is a co-op guest's debrief, its host's word (G69).
    private bool Guest => Router.Debrief == null && Router.Sortie.HeardDebrief != null;

    // A co-op guest's view of its host's pool, each item's name and price; null on the host.
    private IReadOnlyList<(string Title, string Value)>? GuestPool => Guest ? Router.Sortie.HeardDebrief!.Salvage ?? Array.Empty<(string, string)>() : null;

    /// <summary>The report's lines: the objectives, the flight, the bill and the results, each under its heading. A line
    /// carries its value, an empty one for none.</summary>
    public static IReadOnlyList<(string Text, string Value, bool Head)> Report(CareerDebriefPage debrief)
    {
        ArgumentNullException.ThrowIfNull(debrief);
        return Report(debrief.Word, null);
    }

    /// <summary>The report of a host's debrief <paramref name="word"/> as co-op guest <paramref name="guest"/> reads it, its own
    /// planes first in the flight (G69); null for the host's order.</summary>
    public static IReadOnlyList<(string Text, string Value, bool Head)> Report(CareerDebriefWord word, int? guest)
    {
        ArgumentNullException.ThrowIfNull(word);
        var lines = new List<(string, string, bool)> { (Lines.Text("career_sortie.objectives"), string.Empty, true) };
        lines.AddRange(word.Objectives.Select(l => (l, string.Empty, false)));
        lines.Add((Lines.Text("career_sortie.the_flight"), string.Empty, true));
        lines.AddRange(word.FlightFor(guest).Select(l => (l, string.Empty, false)));
        lines.Add((Lines.Text("career_sortie.the_bill"), string.Empty, true));
        lines.AddRange(word.Bill.Select(r => (r.Title, r.Value, false)));
        lines.Add((Lines.Text("career_sortie.results"), string.Empty, true));
        lines.AddRange(word.Results.Select(r => (r.Title, r.Value, false)));
        return lines;
    }

    /// <summary>Whether each of <paramref name="mission"/>'s objectives was met, in order. A primary reads as the report's
    /// primary line does. A secondary, a multi-site strike's site and each primary of a waypoint patrol is met when the
    /// ending counts it, or on a won sortie.</summary>
    public static IReadOnlyList<bool> Stamps(MissionSpec mission, SortieEnding ending)
    {
        ArgumentNullException.ThrowIfNull(mission);
        ArgumentNullException.ThrowIfNull(ending);
        var met = ending.Met.ToList();
        // A won sortie met every primary, which a guest's ending, carrying no list, can only say this way.
        return mission.Objectives.Select(o => o.Primary && (ending.PrimaryMet || (o.Site < 0 && mission.Waypoints.Count == 0)) ? ending.PrimaryMet : met.Remove(o)).ToList();
    }

    /// <summary>The marks <paramref name="debrief"/>'s chart draws over <paramref name="mission"/>, the flown contract's (none for
    /// a Legends act): where each enemy fell, the ambush and each objective's stamp. A co-op host's guests draw them too (G70).</summary>
    public static CareerDebriefChart Marks(CareerDebriefPage debrief, MissionSpec? mission)
    {
        var result = debrief.Ending.Result;
        return new(debrief.Contract is { } c ? (c.Id, c.Seed) : null, result.EnemyDowns.Where(d => d.At != null).Select(d => d.At!.Value).ToList(),
            result.Ambush, mission != null ? Stamps(mission, debrief.Ending) : Array.Empty<bool>());
    }

    /// <summary><paramref name="draft"/> when the contract <paramref name="flown"/> was briefed on it, matched by id and seed.
    /// With no contract flown, a Legends draft. Else null.</summary>
    public static CareerSortieDraft? ChartOf(CareerSortieDraft? draft, (int Id, ulong Seed)? flown) => flown is { } c
        ? draft is { Contract: { } d } && d.Id == c.Id && d.Seed == c.Seed ? draft : null
        : draft is { Story: not null } ? draft : null;

    /// <inheritdoc/>
    public override bool Shows(OriginalScreen screen) => screen is OriginalScreen.CareerDebrief or OriginalScreen.CareerSalvage;

    /// <summary>The report's lines, or the salvage's items, for the shell's wheel, walk and thumb drag.</summary>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (Salvage && (GuestPool?.Count ?? Career.Current?.Spoils.Salvage.Count) is { } items)
        {
            lists.Add(_clip.List.List(items, ItemPitch));
        }
        else if (!Salvage && Router.Sortie.Report is { } report)
        {
            lists.Add(_report.List(report.Lines.Count, LinePitch));
        }
    }

    /// <summary>Back on the report is CONTINUE; on the salvage it is DONE.</summary>
    public override bool Back()
    {
        if (Salvage)
        {
            Done();
        }
        else
        {
            Continue();
        }

        return true;
    }

    /// <summary>Up or down on QUEUE ALL or CONTINUE scrolls the report a line while it can. At its end the
    /// press walks on. The report's lines take no cursor, so this is the pad's and the keyboard's scroll.</summary>
    public override bool StepVertical(IReadOnlyList<OriginalRow> rows, int focus, int direction)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Salvage || direction == 0 || Router.Sortie.Report is not { } report || focus < 0 || focus >= rows.Count
            || rows[focus].Key is not (FlyAgainKey or QueueAllKey or ContinueKey))
        {
            return false;
        }

        var list = _report.List(report.Lines.Count, LinePitch);
        int top = list.Window.TopAfterWheel(Math.Sign(direction));
        if (top == list.Window.Top)
        {
            return false;
        }

        list.ScrollTo(top);
        return true;
    }

    /// <summary>The report plate while a debrief stands, the salvage plate while a pool waits or a guest's host has one.</summary>
    protected override bool StepLive(int step) => step == 0 ? Router.Debrief != null || Guest : PoolWaits || GuestPool is { Count: > 0 };

    /// <summary>QUEUE ALL and CONTINUE, the report's lines being text that takes no cursor; or each item's TAKE and SELL,
    /// then DONE.</summary>
    protected override void DocumentRows(List<OriginalRow> rows)
    {
        if (Salvage)
        {
            SalvageRows(rows);
            return;
        }

        if (Router.Debrief == null && !Guest)
        {
            return;
        }

        // QUEUE ALL is live while a plane can join the mechanic's queue, never once the career is over, as the board's. A
        // co-op guest acts on nothing, so its CONTINUE alone is live and goes back to its CO-OP page.
        bool queue = !Guest && Career.Current is { Finished: false } state && CareerHangarContent.CanQueueAll(state);
        // ⚠ FLY AGAIN stands on a finished career too: the collectors' fall is offered the restart (decision 21).
        int count = Router.FlyAgain ? 3 : 2, slot = 0;
        if (Router.FlyAgain)
        {
            rows.Add(CareerClipboard<DebriefSheet>.Plaque(FlyAgainKey, Lines.Text("career_sortie.fly_again"), slot++, count, true));
        }

        rows.Add(CareerClipboard<DebriefSheet>.Plaque(QueueAllKey, Lines.Text("career.queue_all"), slot++, count, queue));
        rows.Add(CareerClipboard<DebriefSheet>.Plaque(ContinueKey, PoolWaits ? Lines.Text("career_sortie.salvage") : Lines.Text("career_sortie.to_the_chart"), slot, count, true));
    }

    /// <summary>CONTINUE and QUEUE ALL as the debrief board's, FLY AGAIN leaving for the restart; TAKE, SELL and DONE on
    /// the salvage sheet.</summary>
    protected override MenuExit? ActivateDocument(OriginalRow row)
    {
        if (row.Key == FlyAgainKey && Router.FlyAgain && !Salvage)
        {
            return new CareerFlyAgainExit();
        }

        if (row.Key == ContinueKey && !Salvage)
        {
            Continue();
        }
        else if (row.Key == QueueAllKey && row.Enabled && !Salvage)
        {
            Career.QueueAllRepairs();
        }
        else if (row.Key == CareerSortieDebrief.SalvageDoneKey && Salvage)
        {
            Done();
        }
        else if (OriginalWidgets.Indexed(row.Key, CareerSortieDebrief.SalvageTakePrefix) is { } take && Salvage)
        {
            Pick(take, sell: false);
        }
        else if (OriginalWidgets.Indexed(row.Key, CareerSortieDebrief.SalvageSellPrefix) is { } sale && Salvage)
        {
            Pick(sale, sell: true);
        }

        return null;
    }

    /// <summary>The clipboard and its showing sheet's writing; the focus mark round the focused line, cell or plaque.</summary>
    protected override void ComposeDocument(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        // The salvage is the clipboard's lifted sheet, a screen of its own, so the router's arrival flips it.
        _clip.Show(Salvage ? DebriefSheet.Salvage : DebriefSheet.Report);
        var writing = _clip.Compose(layers);
        if (Salvage)
        {
            ComposeSalvage(writing, rows);
        }
        else if (Router.Sortie.Report is { } report)
        {
            ComposeReport(report.Outcome, report.Lines, writing);
        }

        for (int i = Rail.Count; i < rows.Count; i++)
        {
            bool focused = i == focus && !Chrome.Host.DialogOpen;
            if (rows[i].Kind == OriginalRowKind.TextButton)
            {
                Chrome.ComposePlaque(rows[i], focused, writing);
            }
            else if (focused)
            {
                Chrome.ComposeFocus(rows[i], writing);
            }
        }

        _clip.Lay(layers, writing);
    }

    /// <summary>Every row is drawn with the clipboard's writing (<see cref="ComposeDocument"/>).</summary>
    protected override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
    }

    /// <summary>A pencil cross where each enemy fell and a red ring where an ambush came in. Then the briefing's pins, each
    /// objective's stamped met or missed.</summary>
    protected override void ComposeMap(EscapeMap window, BoardLayers layers)
    {
        // A Legends mission's chart is its briefing's, which the career cannot stamp: the story's objectives are the original's.
        if (Chart()?.Story is { } story)
        {
            CareerSortieBriefing.ComposeStory(window, layers, story);
            return;
        }

        // A co-op guest draws its host's marks (G70).
        if (Chart()?.Mission is not { } mission
            || (Router.Debrief is { } debrief ? Marks(debrief, mission) : Router.Sortie.HeardDebrief?.Chart) is not { } marks)
        {
            return;
        }

        foreach (var fell in marks.Downs)
        {
            if (window.TryProject(fell.X, fell.Z, out var at))
            {
                CareerSortieBriefing.Pencil(layers, at.X - CrossHalf, at.Y - CrossHalf, at.X + CrossHalf, at.Y + CrossHalf);
                CareerSortieBriefing.Pencil(layers, at.X - CrossHalf, at.Y + CrossHalf, at.X + CrossHalf, at.Y - CrossHalf);
            }
        }

        if (marks.Ambush is { } ambush && window.TryProject(ambush.X, ambush.Z, out var came))
        {
            for (int s = 0; s < RingSegments; s++)
            {
                double a0 = Math.Tau * s / RingSegments, a1 = Math.Tau * (s + 1) / RingSegments;
                layers.Strokes.Add(new BoardStroke(came.X + (RingRadius * (float)Math.Cos(a0)), came.Y + (RingRadius * (float)Math.Sin(a0)),
                    came.X + (RingRadius * (float)Math.Cos(a1)), came.Y + (RingRadius * (float)Math.Sin(a1)), Alarm.R, Alarm.G, Alarm.B));
            }

            Write(layers, Lines.Text("career.ambush"), came.X + RingRadius + 3f, came.Y - 6f, 80f, DetailSize, bold: true, Alarm);
        }

        var pins = CareerSortieBriefing.ComposePins(window, layers, mission, Chrome.Motion);
        for (int i = 0; i < pins.Count && pins[i].Objective < marks.Stamps.Count; i++)
        {
            Stamp(layers, pins[i].X, pins[i].Y + StampDrop, marks.Stamps[pins[i].Objective], card => Chrome.Motion.Stamp(card, i));
        }
    }

    // A rubber stamp, MET or MISSED in a box, tilted, its middle at (x, y). It lands as `land` has it.
    private static void Stamp(BoardLayers layers, float x, float y, bool met, Action<BoardLayers> land)
    {
        var ink = met ? MetInk : Alarm;
        float size = ChromeType.Size(ChromeSize.Readout), width = met ? 34f : 50f, height = 14f, left = x - (width / 2f), top = y - (height / 2f);
        var card = Card(StampTilt, x, y);
        land(card);
        card.Fills.Add(new BoardFill(left, top, width, height, 236, 229, 200, 0.8f));
        foreach (var (x1, y1, x2, y2) in new[] { (left, top, left + width, top), (left + width, top, left + width, top + height), (left + width, top + height, left, top + height), (left, top + height, left, top) })
        {
            card.Strokes.Add(new BoardStroke(x1, y1, x2, y2, ink.R, ink.G, ink.B) { Width = 1.5f });
        }

        card.Lines.Add(new BoardLine(met ? Lines.Text("career_sortie.met") : Lines.Text("career_sortie.missed"), left, BoardLine.InkCentredTop(top, height, size), width, size, BoardInk.Row,
            Justify: BoardJustify.Center, Bold: true, Colour: ink));
        layers.AddPage(card, 0f);
    }

    // The draft the flown contract was briefed on, which the router's sortie host keeps; null for another contract's. A
    // Legends debrief takes the story mission's draft. A co-op guest's is the one it was briefed on, under its host's marks.
    private CareerSortieDraft? Chart() =>
        Router.Debrief is { } debrief ? ChartOf(Router.Draft, debrief.Contract is { } c ? (c.Id, c.Seed) : null)
        : Router.Sortie.HeardDebrief?.Chart is { } heard ? ChartOf(Router.Sortie.Briefed, heard.Contract)
        : null;

    // The report: its heading with the outcome, each line that shows with its value against the right, and the bar.
    private void ComposeReport(string outcome, IReadOnlyList<(string Text, string Value, bool Head)> report, BoardLayers layers)
    {
        CareerClipboard<DebriefSheet>.Heading(layers, Lines.Text("career_sortie.after_action_report"), outcome);
        float x = CareerClipboard<DebriefSheet>.WritingX, width = CareerClipboard<DebriefSheet>.WritingWidth;
        foreach (int n in _report.Shown(report.Count, LinePitch))
        {
            var (text, value, head) = report[n];
            float y = _report.Y(n, LinePitch);
            Write(layers, text, x, y, value.Length > 0 ? width - ValueWidth : width, head ? RowSize : DetailSize, bold: head);
            if (value.Length > 0)
            {
                layers.Lines.Add(new BoardLine(value, x, y, width, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Ink));
            }
        }

        _report.ComposeBar(layers, report.Count, LinePitch);
    }

    // Each showing item's TAKE and SELL cells, then DONE. A co-op guest's pool takes no pick, so its one row is CO-OP.
    private void SalvageRows(List<OriginalRow> rows)
    {
        if (Guest)
        {
            rows.Add(CareerClipboard<DebriefSheet>.Plaque(CareerSortieDebrief.SalvageDoneKey, Lines.Text("career_sortie.to_the_chart"), 0, 1, true));
            return;
        }

        if (Career.Current is { } state)
        {
            var items = state.Spoils.Salvage;
            foreach (int i in _clip.List.Shown(items.Count, ItemPitch))
            {
                string at = i.ToString(CultureInfo.InvariantCulture);
                float y = _clip.List.Y(i, ItemPitch);
                rows.Add(new OriginalRow(CareerSortieDebrief.SalvageTakePrefix + at, Lines.Text("career_sortie.take"), OriginalRowKind.ListRow, TakeX, y, TakeWidth, ItemPitch - 6f,
                    state.Spoils.CanAfford(items[i]) && CareerSalvageContent.TakeRefusal(state, items[i]) == null, 0, null));
                rows.Add(new OriginalRow(CareerSortieDebrief.SalvageSellPrefix + at, CareerSalvageContent.SellText(state, items[i]), OriginalRowKind.ListRow, SellX, y,
                    SellWidth, ItemPitch - 6f, state.Spoils.CanAfford(items[i]), 0, null));
            }
        }

        rows.Add(CareerClipboard<DebriefSheet>.Plaque(CareerSortieDebrief.SalvageDoneKey, Lines.Text("career_sortie.done"), 0, 1, true));
    }

    // The salvage sheet: its heading with the points left, each item's name over its points, its two cells.
    private void ComposeSalvage(BoardLayers layers, IReadOnlyList<OriginalRow> rows)
    {
        if (GuestPool is { } pool)
        {
            ComposeGuestPool(layers, pool);
            return;
        }

        if (Career.Current is not { } state)
        {
            return;
        }

        CareerClipboard<DebriefSheet>.Heading(layers, Lines.Text("career_sortie.salvage"), CareerSalvageContent.PointsLine(state));
        float x = CareerClipboard<DebriefSheet>.WritingX;
        var items = state.Spoils.Salvage;
        _clip.List.ComposeBar(layers, items.Count, ItemPitch);
        foreach (int i in _clip.List.Shown(items.Count, ItemPitch))
        {
            float y = _clip.List.Y(i, ItemPitch);
            Write(layers, CareerSalvageContent.Name(Career, items[i]), x, y + 2f, TakeX - x - 4f, RowSize, bold: true);
            bool open = state.Spoils.CanAfford(items[i]) && CareerSalvageContent.TakeRefusal(state, items[i]) == null;
            Write(layers, CareerSalvageContent.CostLine(state, items[i]), x, y + 18f, TakeX - x - 4f, DetailSize, bold: false, open ? Ink : Alarm);
        }

        foreach (var row in rows.Where(r => r.Kind == OriginalRowKind.ListRow))
        {
            bool sell = row.Key.StartsWith(CareerSortieDebrief.SalvageSellPrefix, StringComparison.Ordinal);
            Write(layers, sell ? Lines.Format("career.sell", row.Label) : row.Label, row.X + 4f, row.Y + 7f, row.Width - 8f, RowSize, bold: true, row.Enabled ? Ink : Faded);
        }
    }

    // A co-op guest's sheet: its host's pool, each item's name beside its sale price, read-only.
    private void ComposeGuestPool(BoardLayers layers, IReadOnlyList<(string Title, string Value)> pool)
    {
        CareerClipboard<DebriefSheet>.Heading(layers, Lines.Text("career_sortie.salvage"), string.Empty);
        float x = CareerClipboard<DebriefSheet>.WritingX, width = CareerClipboard<DebriefSheet>.WritingWidth;
        _clip.List.ComposeBar(layers, pool.Count, ItemPitch);
        foreach (int i in _clip.List.Shown(pool.Count, ItemPitch))
        {
            float y = _clip.List.Y(i, ItemPitch);
            Write(layers, pool[i].Title, x, y + 2f, width - ValueWidth, RowSize, bold: true);
            layers.Lines.Add(new BoardLine(pool[i].Value, x, y + 2f, width, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Ink));
        }
    }

    // CONTINUE: the salvage sheet while a pool waits, else the debrief's way on to the Chart.
    private void Continue()
    {
        if (PoolWaits)
        {
            Go(1);
        }
        else
        {
            Router.LeaveDebrief();
        }
    }

    // DONE: the employer takes the rest, and the debrief's way on lands on the Chart. A co-op guest's pool is its host's to end.
    private void Done()
    {
        if (!Guest)
        {
            Career.EndSalvage();
        }

        Router.LeaveDebrief();
    }

    // A pick; the Chart once it ends the salvage.
    private void Pick(int index, bool sell)
    {
        Career.PickSalvage(index, sell);
        if (!PoolWaits)
        {
            Router.LeaveDebrief();
        }
    }
}
