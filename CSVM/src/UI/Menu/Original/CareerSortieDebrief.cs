using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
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
    private static readonly (string Label, OriginalScreen Screen)[] Flow =
    {
        ("DEBRIEF", OriginalScreen.CareerDebrief),
        ("SALVAGE", OriginalScreen.CareerSalvage),
    };

    private readonly CareerClipboard<DebriefSheet> _clip;
    private readonly Scroll _report = new("LB_REPORT_LIST", CareerClipboard<DebriefSheet>.WritingX, CareerClipboard<DebriefSheet>.WritingWidth,
        CareerClipboard<DebriefSheet>.ListTop, CareerClipboard<DebriefSheet>.ListFoot);

    /// <summary>The debrief step of <paramref name="router"/>'s.</summary>
    public CareerSortieDebrief(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerDebrief)
    {
        _clip = new("LB_SALVAGE_LIST", chrome.Motion);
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
    protected override IReadOnlyList<(string Label, OriginalScreen Screen)> Rail => Flow;

    /// <summary>The flown sortie's chart's name.</summary>
    protected override string? Title => Chart()?.ChartName;

    /// <summary>The clipboard comes in from the right edge.</summary>
    protected override bool DocumentSlides => true;

    // A salvage item's SELL and TAKE cells' lefts.
    private static float SellX => CareerClipboard<DebriefSheet>.WritingX + CareerClipboard<DebriefSheet>.WritingWidth - SellWidth;

    private static float TakeX => SellX - CellGap - TakeWidth;

    // Whether the salvage sheet shows, and whether a pool waits.
    private bool Salvage => Chrome.Host.Screen == OriginalScreen.CareerSalvage;

    private bool PoolWaits => Career.Current is { Spoils.Salvage.Count: > 0 };

    /// <summary>The report's lines: the objectives, the flight, the bill and the results, each under its heading. A line
    /// carries its value, an empty one for none.</summary>
    public static IReadOnlyList<(string Text, string Value, bool Head)> Report(CareerDebriefPage debrief)
    {
        ArgumentNullException.ThrowIfNull(debrief);
        var lines = new List<(string, string, bool)> { ("OBJECTIVES", string.Empty, true) };
        lines.AddRange(debrief.ObjectiveLines.Select(l => (l, string.Empty, false)));
        lines.Add(("THE FLIGHT", string.Empty, true));
        lines.AddRange(debrief.FlightLines.Select(l => (l, string.Empty, false)));
        lines.Add(("THE BILL", string.Empty, true));
        lines.AddRange(debrief.BillRows.Select(r => (r.Title, r.Value, false)));
        lines.Add(("RESULTS", string.Empty, true));
        lines.AddRange(debrief.Results.Rows.Select(r => (r.Title, r.Value, false)));
        return lines;
    }

    /// <summary>Whether each of <paramref name="mission"/>'s objectives was met, in order. A primary reads as the report's
    /// primary line does; a secondary is met when the ending counts it.</summary>
    public static IReadOnlyList<bool> Stamps(MissionSpec mission, SortieEnding ending)
    {
        ArgumentNullException.ThrowIfNull(mission);
        ArgumentNullException.ThrowIfNull(ending);
        var met = ending.Met.ToList();
        return mission.Objectives.Select(o => o.Primary ? ending.PrimaryMet : met.Remove(o)).ToList();
    }

    /// <inheritdoc/>
    public override bool Shows(OriginalScreen screen) => screen is OriginalScreen.CareerDebrief or OriginalScreen.CareerSalvage;

    /// <summary>The report's lines for the shell's wheel and thumb drag.</summary>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (!Salvage && Router.Debrief is { } debrief)
        {
            lists.Add(_report.List(Report(debrief).Count, LinePitch));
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
        if (Salvage || direction == 0 || Router.Debrief is not { } debrief || focus < 0 || focus >= rows.Count
            || rows[focus].Key is not (FlyAgainKey or QueueAllKey or ContinueKey))
        {
            return false;
        }

        var list = _report.List(Report(debrief).Count, LinePitch);
        int top = list.Window.TopAfterWheel(Math.Sign(direction));
        if (top == list.Window.Top)
        {
            return false;
        }

        list.ScrollTo(top);
        return true;
    }

    /// <summary>The report plate while a debrief stands, the salvage plate while a pool waits.</summary>
    protected override bool StepLive(int step) => step == 0 ? Router.Debrief != null : PoolWaits;

    /// <summary>QUEUE ALL and CONTINUE, the report's lines being text that takes no cursor; or each item's TAKE and SELL,
    /// then DONE.</summary>
    protected override void DocumentRows(List<OriginalRow> rows)
    {
        if (Salvage)
        {
            SalvageRows(rows);
            return;
        }

        if (Router.Debrief == null)
        {
            return;
        }

        // QUEUE ALL is live while a plane can join the mechanic's queue, never once the career is over, as the board's.
        bool queue = Career.Current is { Finished: false } state && CareerHangarContent.CanQueueAll(state);
        // ⚠ FLY AGAIN stands on a finished career too: the collectors' fall is offered the restart (decision 21).
        int count = Router.FlyAgain ? 3 : 2, slot = 0;
        if (Router.FlyAgain)
        {
            rows.Add(CareerClipboard<DebriefSheet>.Plaque(FlyAgainKey, "FLY AGAIN", slot++, count, true));
        }

        rows.Add(CareerClipboard<DebriefSheet>.Plaque(QueueAllKey, "QUEUE ALL", slot++, count, queue));
        rows.Add(CareerClipboard<DebriefSheet>.Plaque(ContinueKey, PoolWaits ? "SALVAGE" : "TO THE CHART", slot, count, true));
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
        else if (Router.Debrief is { } debrief)
        {
            ComposeReport(debrief, writing);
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

        if (Chart()?.Mission is not { } mission || Router.Debrief is not { } debrief)
        {
            return;
        }

        var result = debrief.Ending.Result;
        foreach (var down in result.EnemyDowns)
        {
            if (down.At is { } fell && window.TryProject(fell.X, fell.Z, out var at))
            {
                CareerSortieBriefing.Pencil(layers, at.X - CrossHalf, at.Y - CrossHalf, at.X + CrossHalf, at.Y + CrossHalf);
                CareerSortieBriefing.Pencil(layers, at.X - CrossHalf, at.Y + CrossHalf, at.X + CrossHalf, at.Y - CrossHalf);
            }
        }

        if (result.Ambush is { } ambush && window.TryProject(ambush.X, ambush.Z, out var came))
        {
            for (int s = 0; s < RingSegments; s++)
            {
                double a0 = Math.Tau * s / RingSegments, a1 = Math.Tau * (s + 1) / RingSegments;
                layers.Strokes.Add(new BoardStroke(came.X + (RingRadius * (float)Math.Cos(a0)), came.Y + (RingRadius * (float)Math.Sin(a0)),
                    came.X + (RingRadius * (float)Math.Cos(a1)), came.Y + (RingRadius * (float)Math.Sin(a1)), Alarm.R, Alarm.G, Alarm.B));
            }

            Write(layers, "AMBUSH", came.X + RingRadius + 3f, came.Y - 6f, 80f, DetailSize, bold: true, Alarm);
        }

        var stamps = Stamps(mission, debrief.Ending);
        var pins = CareerSortieBriefing.ComposePins(window, layers, mission, Chrome.Motion);
        for (int i = 0; i < pins.Count; i++)
        {
            Stamp(layers, pins[i].X, pins[i].Y + StampDrop, stamps[pins[i].Objective], card => Chrome.Motion.Stamp(card, i));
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

        card.Lines.Add(new BoardLine(met ? "MET" : "MISSED", left, BoardLine.InkCentredTop(top, height, size), width, size, BoardInk.Row,
            Justify: BoardJustify.Center, Bold: true, Colour: ink));
        layers.AddPage(card, 0f);
    }

    // A salvage item's band top.
    private static float ItemY(int item) => CareerClipboard<DebriefSheet>.ListTop + (item * ItemPitch);

    // The draft the flown contract was briefed on, which the router's sortie host keeps; null for another contract's. A
    // Legends debrief takes the story mission's draft.
    private CareerSortieDraft? Chart() => Router.Debrief switch
    {
        { Contract: null } when Router.Draft is { Story: not null } legends => legends,
        { Contract: { } c } when Router.Draft is { Contract: { } flown } draft && flown.Id == c.Id && flown.Seed == c.Seed => draft,
        _ => null,
    };

    // The report: its heading with the outcome, each line that shows with its value against the right, and the bar.
    private void ComposeReport(CareerDebriefPage debrief, BoardLayers layers)
    {
        var report = Report(debrief);
        CareerClipboard<DebriefSheet>.Heading(layers, "AFTER-ACTION REPORT", debrief.Results.Outcome);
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

    // Each listed item's TAKE and SELL cells, then DONE.
    private void SalvageRows(List<OriginalRow> rows)
    {
        if (Career.Current is { } state)
        {
            var items = CareerSalvageContent.Listed(state).ToList();
            for (int i = 0; i < items.Count; i++)
            {
                string at = i.ToString(CultureInfo.InvariantCulture);
                rows.Add(new OriginalRow(CareerSortieDebrief.SalvageTakePrefix + at, "TAKE", OriginalRowKind.ListRow, TakeX, ItemY(i), TakeWidth, ItemPitch - 6f,
                    CareerSalvageContent.TakeRefusal(state, items[i]) == null, 0, null));
                rows.Add(new OriginalRow(CareerSortieDebrief.SalvageSellPrefix + at, CareerSalvageContent.SellText(state, items[i]), OriginalRowKind.ListRow, SellX, ItemY(i),
                    SellWidth, ItemPitch - 6f, true, 0, null));
            }
        }

        rows.Add(CareerClipboard<DebriefSheet>.Plaque(CareerSortieDebrief.SalvageDoneKey, "DONE", 0, 1, true));
    }

    // The salvage sheet: its heading with the picks left, each item's name over why it cannot be taken, its two cells.
    // The employer's share stands at the foot.
    private void ComposeSalvage(BoardLayers layers, IReadOnlyList<OriginalRow> rows)
    {
        if (Career.Current is not { } state)
        {
            return;
        }

        CareerClipboard<DebriefSheet>.Heading(layers, "SALVAGE", CareerSalvageContent.PicksLine(state));
        float x = CareerClipboard<DebriefSheet>.WritingX;
        var items = CareerSalvageContent.Listed(state).ToList();
        for (int i = 0; i < items.Count; i++)
        {
            float y = ItemY(i);
            string? refusal = CareerSalvageContent.TakeRefusal(state, items[i]);
            Write(layers, CareerSalvageContent.Name(Career, items[i]), x, y + 2f, TakeX - x - 4f, RowSize, bold: true);
            if (refusal != null)
            {
                Write(layers, refusal, x, y + 18f, TakeX - x - 4f, DetailSize, bold: false, Alarm);
            }
        }

        foreach (var row in rows.Where(r => r.Kind == OriginalRowKind.ListRow))
        {
            bool sell = row.Key.StartsWith(CareerSortieDebrief.SalvageSellPrefix, StringComparison.Ordinal);
            Write(layers, sell ? "SELL " + row.Label : row.Label, row.X + 4f, row.Y + 7f, row.Width - 8f, RowSize, bold: true, row.Enabled ? Ink : Faded);
        }

        Write(layers, "The employer takes the rest.", x, CareerClipboard<DebriefSheet>.ListFoot + 6f, CareerClipboard<DebriefSheet>.WritingWidth, DetailSize, bold: false, Faded);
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

    // DONE: the employer takes the rest, and the debrief's way on lands on the Chart.
    private void Done()
    {
        Career.EndSalvage();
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
