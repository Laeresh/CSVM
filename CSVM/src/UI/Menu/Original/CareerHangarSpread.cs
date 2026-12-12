using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerHangarContent;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Hangar tab, the hangar deck as a spread. The planes stand down the left page, the
/// picked one washed. The right page shows the pick's armour and fit, then the shop queue's numbered tickets in
/// work order, the pick's with UP, FIRST and DROP. QUEUE REPAIR, QUEUE ALL, REFIT and STRIP ALL stand at its foot,
/// on <see cref="CareerHangarPage"/>'s keys and actions. REFIT lays a refit visit (<see cref="CareerRefitPage"/>) in the spread's place.
/// The HOLD bookmark out of the log's right edge turns a leaf to the hold's stock, a HANGAR bookmark out of the left turning back.
/// </summary>
internal sealed class CareerHangarSpread : CareerLogbookPage
{
    /// <summary>A plane's row on the left page ahead of its index; a press picks it.</summary>
    public const string PlaneRowPrefix = "LH_PLANE_";

    /// <summary>A job ticket's row ahead of its place in the queue; a press picks its plane.</summary>
    public const string TicketRowPrefix = "LH_TICKET_";

    /// <summary>The hold's bookmark, which turns to the hold's spread.</summary>
    public const string HoldKey = "LH_HOLD";

    /// <summary>The hold's HANGAR bookmark, in the HOLD bookmark's place while the hold shows, which turns back to the deck.</summary>
    public const string HangarKey = "LH_HANGAR";

    // A plane's block: its name row, then its state line under it. A block of wrapped lines takes BlockPitch.
    private const float PlanePitch = 46f;
    private const float StateDrop = 20f;
    private const float BlockPitch = 13f;

    // The bookmark: a tab plate standing out of the log's right edge, tucked under it, level with the headings.
    // The hold's HANGAR bookmark stands out of the left edge, the way its leaf turns back.
    private const float MarkX = LogX + (2f * LogHalf) - 8f;
    private const float BackMarkX = LogX + 8f - TabWidth;
    private const float MarkY = HeadingTop;

    // A line of the hold's lists, a kind's heading or one stock, and the counts' column at its end.
    private const float StockPitch = 18f;
    private const float CountWidth = 80f;

    // The pick's fit lines under its name, then its damage and work. The queue stands on the foot's plaques as the
    // prototype's does. The planes left out are lowest, the tickets over them in work order, four a window, growing up.
    private const float FitPitch = 15f;
    private const float DamageY = BodyTop + 82f;
    private const float UpperFoot = FootPlaqueHeight + FootPlaqueGap;
    private const float NotQueuedY = PageFoot - FootPlaqueHeight - UpperFoot - 8f - (2f * BlockPitch);
    private const float TicketPitch = 38f;
    private const float TicketHeight = 34f;
    private const float TicketsFoot = NotQueuedY - 6f + (TicketPitch - TicketHeight);
    private const float ShownTickets = 4f;
    private const float TicketsTop = TicketsFoot - (ShownTickets * TicketPitch);
    private const float QueueHeadDrop = 20f;

    // A ticket's number badge, the words right of it, and the picked ticket's three buttons at its name line's end.
    private const float Badge = 18f;
    private const float WordsX = 28f;
    private const float JobDrop = 18f;
    private const float ButtonHeight = 16f;
    private const float ButtonTop = 1f;
    private const float ButtonGap = 4f;

    // Each button's row key, the key of its line and its width.
    private static readonly (string Prefix, string Line, float Width)[] TicketButtons =
    {
        (CareerHangarPage.UpRowPrefix, "career_refit.up", 40f),
        (CareerHangarPage.FirstRowPrefix, "career_refit.first", 52f),
        (CareerHangarPage.DropRowPrefix, "career_refit.drop", 52f),
    };

    private static readonly float ButtonsWidth = TicketButtons.Sum(b => b.Width + ButtonGap);

    private static readonly BoardTint Card = new(250, 246, 232);
    private static readonly BoardTint BadgeBlue = new(36, 80, 122);

    private readonly CareerHangarPage _hangar;
    private readonly Scroll _tickets;

    // The hold's spread: the rounds and rockets down the left page, the guns and engines down the right.
    private readonly Scroll _ammunition;
    private readonly Scroll _parts;
    private int _pick;

    // Whether the hold's spread shows in the deck's place.
    private bool _hold;

    // The refit visit whose blueprint and work order lie on the table in place of the spread, or none.
    private CareerRefitPage? _refit;

    /// <summary>The Hangar spread of <paramref name="router"/>'s, pressing through to <paramref name="hangar"/>.</summary>
    public CareerHangarSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome, CareerHangarPage hangar)
        : base(router, career, chrome, OriginalScreen.CareerHangar)
    {
        _hangar = hangar ?? throw new ArgumentNullException(nameof(hangar));
        _tickets = new(chrome, CareerLogbookChrome.ListKey, right: true, TicketsTop, TicketsFoot);
        _ammunition = new(chrome, "LH_HOLD_AMMUNITION", right: false, BodyTop, PageFoot);
        _parts = new(chrome, "LH_HOLD_PARTS", right: true, BodyTop, PageFoot);
    }

    /// <summary>The log lies open but while a refit's blueprint lies on the table.</summary>
    public override bool Spread => _refit == null;

    /// <summary>The refit visit on the table, or null.</summary>
    internal CareerRefitPage? Refit => _refit;

    /// <summary>Whether typed characters feed the refit's name box.</summary>
    internal bool CapturingText => _refit?.CapturingText ?? false;

    /// <summary>Whether the hold's spread shows in the deck's place.</summary>
    internal bool ShowsHold => _hold;

    /// <summary>Back on a refit drops its lifted sheet, or puts the career back and takes the blueprint up, asking first when
    /// it changed (<see cref="AskLeave"/>). On the hold it turns back to the deck.</summary>
    public override bool Back()
    {
        if (_hold)
        {
            TurnHold(false);
            return true;
        }

        if (_refit == null)
        {
            return false;
        }

        if ((_refit.Showing != CareerRefitPage.RefitSheet.WorkOrder || !AskLeave(null)) && _refit.Back())
        {
            CloseRefit(_refit.Plane);
        }

        return true;
    }

    /// <summary>The picked plane's row on the deck; none on the hold or a refit, which keep their own ways back.</summary>
    public override string? PickKey() =>
        _refit == null && !_hold && Career.Current is { } state && Pick(state) is { } pick ? PlaneRowPrefix + pick.ToString(CultureInfo.InvariantCulture) : null;

    /// <summary>QUEUE REPAIR, then REFIT (orchestrator default, open to the user).</summary>
    public override IEnumerable<string> PickActions()
    {
        string of = (Career.Current is { } state ? Pick(state) ?? 0 : 0).ToString(CultureInfo.InvariantCulture);
        return new[] { CareerHangarPage.QueueRowPrefix + of, CareerHangarPage.RefitRowPrefix + of };
    }

    /// <summary>A click on no row closes the refit's open paint list.</summary>
    public override bool ClickOff() => _refit?.ClickOff() ?? false;

    /// <inheritdoc/>
    public override void ComposeTable(BoardLayers table)
    {
        if (_refit != null)
        {
            CareerRefitBlueprint.ComposeTable(Career, table, Chrome.Motion.Bob);
        }
    }

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (_refit != null)
        {
            _refit.BuildRows(rows);
            return;
        }

        if (Career.Current is not { } state)
        {
            return;
        }

        if (_hold)
        {
            rows.Add(new OriginalRow(HangarKey, Lines.Text("career_refit.hangar"), OriginalRowKind.TextButton, BackMarkX, MarkY, TabWidth, TabHeight, true, 0, null));
            return;
        }

        rows.Add(new OriginalRow(HoldKey, Lines.Text("career_refit.hold"), OriginalRowKind.TextButton, MarkX, MarkY, TabWidth, TabHeight, true, 0, null));

        float x = TextX(right: false), pitch = Pitch(state);
        for (int i = 0; i < state.Planes.Count; i++)
        {
            rows.Add(CareerLogbookChrome.ListRow(PlaneRowPrefix, i, state.Planes[i].Build.Name, x - 4f, BodyTop + (i * pitch) - 2f) with
            { Width = TextWidth + 8f, Height = pitch - 3f });
        }

        if (Pick(state) is not { } pick)
        {
            return;
        }

        var tickets = Tickets(state);
        _tickets.Follow(pick, tickets.FindIndex(t => t.Plane == pick), tickets.Count, TicketPitch);
        string of = pick.ToString(CultureInfo.InvariantCulture);
        float right = TextX(right: true);
        foreach (int n in _tickets.Shown(tickets.Count, TicketPitch))
        {
            float y = TicketY(n, tickets.Count);
            bool picked = tickets[n].Plane == pick;
            rows.Add(CareerLogbookChrome.ListRow(TicketRowPrefix, n, tickets[n].Name, right + WordsX - 4f, y, tickets[n].Plane >= 0) with
            { Width = TextWidth - WordsX + 4f - (picked ? ButtonsWidth + ButtonGap : 0f), Height = TicketHeight });
            float bx = right + TextWidth - ButtonsWidth;
            foreach (var (prefix, line, width) in picked ? TicketButtons : Array.Empty<(string, string, float)>())
            {
                bool live = prefix == CareerHangarPage.DropRowPrefix ? state.Workshop.QueuedForRepair(pick) : CanMoveUp(state, pick);
                rows.Add(new OriginalRow(prefix + of, Lines.Text(line), OriginalRowKind.TextButton, bx, y + ButtonTop, width, ButtonHeight, live, 0, null));
                bx += width + ButtonGap;
            }
        }

        // The queue's two over the refit's two. Stripping is the refit's take-off in one press, so it needs the hangar REFIT does.
        rows.Add(FootPlaque(CareerHangarPage.QueueRowPrefix + of, Lines.Text("career_refit.queue_repair"), 0, 2, state.Workshop.CanQueueRepair(pick)) with { Y = PageFoot - FootPlaqueHeight - UpperFoot });
        rows.Add(FootPlaque(CareerHangarPage.QueueAllKey, Lines.Text("career.queue_all"), 1, 2, CanQueueAll(state)) with { Y = PageFoot - FootPlaqueHeight - UpperFoot });
        if (_hangar.CanRefit)
        {
            rows.Add(FootPlaque(CareerHangarPage.RefitRowPrefix + of, Lines.Text("career_refit.refit_caps"), 0, 2, true));
        }

        rows.Add(FootPlaque(CareerHangarPage.StripRowPrefix + of, Lines.Text("career_refit.strip_all"), 1, 2, _hangar.CanRefit && state.Workshop.CanStrip(pick)));
    }

    /// <inheritdoc/>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (_refit != null)
        {
            _refit.Lists(lists);
        }
        else if (Career.Current is { } state && _hold)
        {
            var (ammunition, parts) = Stock(Career, state);
            lists.Add(_ammunition.List(ammunition.Count, StockPitch));
            lists.Add(_parts.List(parts.Count, StockPitch));
        }
        else if (Career.Current is { } deck)
        {
            lists.Add(_tickets.List(deck.Workshop.Shop.Count, TicketPitch));
        }
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_refit != null)
        {
            if ((row.Key != CareerRefitPage.ScrapKey || !AskLeave(null)) && _refit.Activate(row))
            {
                CloseRefit(_refit.Plane);
            }

            return;
        }

        if (row.Key is HoldKey or HangarKey)
        {
            TurnHold(row.Key == HoldKey);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, PlaneRowPrefix) is { } plane)
        {
            _pick = plane;
            return;
        }

        // REFIT opens the plane's visit on this page; the original hangar screen stays Instant Action's.
        if (OriginalWidgets.Indexed(row.Key, CareerHangarPage.RefitRowPrefix) is { } refit)
        {
            ShowBlueprint(refit);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, TicketRowPrefix) is { } ticket && Career.Current is { } state)
        {
            _pick = Tickets(state).ElementAtOrDefault(ticket) is { Plane: >= 0 } owner ? owner.Plane : _pick;
            return;
        }

        _hangar.Activate(row);
    }

    /// <summary>The deck with each plane's state line, and the pick's fit over the queue's tickets and the planes left out
    /// of it. On the hold, its stock by kind instead.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        if (_refit != null)
        {
            _refit.Compose(rows, focus, layers);
            return;
        }

        if (_hold)
        {
            var (ammunition, parts) = Stock(Career, state);
            ComposeStock(layers, Lines.Text("career_refit.the_hold"), ammunition, _ammunition, right: false);
            ComposeStock(layers, Lines.Text("career.parts"), parts, _parts, right: true);
            return;
        }

        float left = TextX(right: false), right = TextX(right: true), pitch = Pitch(state);
        ComposeHeading(layers, DeckHeading(state), right: false);
        for (int i = 0; i < state.Planes.Count; i++)
        {
            Write(layers, PlaneText(state, i).State, left, BodyTop + (i * pitch) + StateDrop, TextWidth, DetailSize, bold: false, Faded);
        }

        if (Pick(state) is not { } pick)
        {
            return;
        }

        ComposeHeading(layers, state.Planes[pick].Build.Name, right: true);
        var fit = FitLines(state, pick);
        for (int i = 0; i < fit.Count; i++)
        {
            Write(layers, fit[i], right, BodyTop + (i * FitPitch), TextWidth, DetailSize, bold: false);
        }

        Block(layers, new[] { DamageLine(state, pick) }, right, DamageY, TextWidth, BlockPitch);

        // The heading stands over the first ticket showing, or over the idle shop's one line.
        var tickets = Tickets(state);
        float head = (tickets.Count == 0 ? TicketsFoot - TicketPitch : TicketY(_tickets.Top, tickets.Count)) - QueueHeadDrop;
        Write(layers, Lines.Text("career_refit.shop_queue"), right, head, TextWidth, DetailSize, bold: true);
        layers.Lines.Add(new BoardLine(RateLine(state), right, head, TextWidth, DetailSize, BoardInk.Row, Justify: BoardJustify.Right, Colour: Faded));
        _tickets.ComposeBar(layers, tickets.Count, TicketPitch);
        foreach (int n in _tickets.Shown(tickets.Count, TicketPitch))
        {
            ComposeTicket(layers, tickets[n], right, TicketY(n, tickets.Count), tickets[n].Plane == pick);
        }

        if (NotQueued(state) is { } idle)
        {
            Block(layers, new[] { idle }, right, NotQueuedY, TextWidth, BlockPitch);
        }
    }

    /// <summary>A plane draws as a page's list row, washed while picked. A ticket's name draws as one on its card. Every
    /// other row is a plaque.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        if (_refit != null)
        {
            // The refit draws its rows over its clipboard (CareerRefitPage.Compose).
            return;
        }

        if (row.Key is HoldKey or HangarKey)
        {
            Chrome.ComposeTab(row, false, focused, layers);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, PlaneRowPrefix) is { } plane && Career.Current is { } state)
        {
            Chrome.ComposeListRow(row, focused, plane == Pick(state), layers);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, TicketRowPrefix) is not null)
        {
            Chrome.ComposeListRow(row, focused, picked: false, layers);
            return;
        }

        Chrome.ComposePlaque(row, focused, layers);
    }

    /// <summary>Opens a refit visit to plane <paramref name="plane"/>: its blueprint and work order on the table
    /// (<see cref="CareerRefitPage"/>), the cursor on the work order's first slot. BOOK THE WORK, SCRAP IT or Back take it up.</summary>
    internal void ShowBlueprint(int plane)
    {
        if (Career.Current is not { Planes.Count: > 0 } state)
        {
            return;
        }

        _refit = new CareerRefitPage(Career, Chrome, Math.Clamp(plane, 0, state.Planes.Count - 1));
        Chrome.Host.FocusKey(CareerRefitPage.SlotKey(CareerRefitBlueprint.EngineSlot));
    }

    /// <summary>Asks before a refit whose career changed leaves the table: book the work, scrap it, or stay. SCRAP IT, Back
    /// on the work order and leaving the Hangar tab ask it. True when it asked; <paramref name="then"/> runs once a
    /// booked or scrapped visit is off the table.</summary>
    internal bool AskLeave(Action? then)
    {
        if (_refit is not { Changed: true } refit)
        {
            return false;
        }

        void Leave(bool book)
        {
            if (book)
            {
                refit.Book();
            }
            else
            {
                refit.Scrap();
            }

            CloseRefit(refit.Plane);
            then?.Invoke();
        }

        string plane = Career.Current?.Planes.ElementAtOrDefault(refit.Plane)?.Build.Name ?? Lines.Text("career_refit.the_plane");
        Chrome.Host.RaiseDialog(
            Lines.Format("career_refit.the_work_order_on", plane),
            DialogIcon.Query,
            new OriginalDialogAnswer(OriginalShell.DialogYesKey, CampaignBoards.DialogLeftKey, Lines.Text("career_refit.book_it"), () => Leave(book: true)),
            new OriginalDialogAnswer(OriginalShell.DialogOkKey, CampaignBoards.DialogCenterKey, Lines.Text("career_refit.scrap_it"), () => Leave(book: false)),
            new OriginalDialogAnswer(OriginalShell.DialogNoKey, CampaignBoards.DialogRightKey, Lines.Text("career_refit.stay"), null));
        return true;
    }

    /// <summary>Takes a refit off the table, as leaving the Hangar tab does, putting the career back as the visit found it.
    /// The tab opens on the deck again.</summary>
    internal void LeaveRefit()
    {
        _refit?.Scrap();
        _refit = null;
        _hold = false;
    }

    /// <summary>Turns a leaf to the hold's spread, or back from it to the deck; nothing when it already shows.</summary>
    internal void TurnHold(bool hold)
    {
        if (hold == _hold)
        {
            return;
        }

        Router.TurnLeaf(backward: !hold);
        _hold = hold;

        // One bookmark stands at a time, so the cursor on one goes to the other.
        if (Chrome.Host.FocusedKey is HoldKey or HangarKey)
        {
            Chrome.Host.FocusKey(hold ? HangarKey : HoldKey);
        }
    }

    // The hold's stock as the two pages list it: each kind with any stock, its heading (no count) over its lines. A blank
    // line stands between kinds.
    private static (List<(string Text, int? Count)> Ammunition, List<(string Text, int? Count)> Parts) Stock(CareerFeature career, CareerState state)
    {
        var kinds = HoldStock(career, state);
        List<(string Text, int? Count)> Lines(IEnumerable<(string Heading, List<(string Name, int Count)> Stock)> some) =>
            some.Where(k => k.Stock.Count > 0)
                .SelectMany((k, i) => k.Stock.Select(s => (s.Name, (int?)s.Count)).Prepend((k.Heading, null)).Prepend((string.Empty, null)).Skip(i == 0 ? 1 : 0))
                .ToList();
        return (Lines(kinds.Take(2)), Lines(kinds.Skip(2)));
    }

    // One page of the hold under its heading: each kind's heading in bold, each stock's name with its count at the line's end.
    private static void ComposeStock(BoardLayers layers, string heading, List<(string Text, int? Count)> lines, Scroll list, bool right)
    {
        float x = TextX(right);
        ComposeHeading(layers, heading, right);
        list.ComposeBar(layers, lines.Count, StockPitch);
        foreach (int n in list.Shown(lines.Count, StockPitch))
        {
            var (text, count) = lines[n];
            float y = list.Y(n, StockPitch);
            Write(layers, text, x, y, TextWidth - (count == null ? 0f : CountWidth), count == null ? DetailSize : RowSize, bold: count == null);
            if (count is { } c)
            {
                layers.Lines.Add(new BoardLine(c.ToString("N0", CultureInfo.InvariantCulture), x, y, TextWidth, RowSize, BoardInk.Row,
                    Justify: BoardJustify.Right, Colour: Ink));
            }
        }
    }


    // A ticket's card in plain fills: its shadow, the paper, a dark frame while its plane is picked, and the numbered
    // badge. Its job and hours go under the name, which its row writes.
    private static void ComposeTicket(BoardLayers layers, Ticket ticket, float x, float y, bool picked)
    {
        layers.Fills.Add(new BoardFill(x + 2f, y + 2f, TextWidth, TicketHeight, 0, 0, 0, 0.25f));
        layers.Fills.Add(new BoardFill(x, y, TextWidth, TicketHeight, Card.R, Card.G, Card.B));
        if (picked)
        {
            layers.Fills.Add(new BoardFill(x, y, TextWidth, TicketHeight, 58, 47, 31, Border: true));
        }

        float badgeY = y + ((TicketHeight - Badge) / 2f);
        layers.Fills.Add(new BoardFill(x + 5f, badgeY, Badge, Badge, BadgeBlue.R, BadgeBlue.G, BadgeBlue.B));
        layers.Lines.Add(new BoardLine(ticket.Number.ToString(CultureInfo.InvariantCulture), x + 5f, BoardLine.InkCentredTop(badgeY, Badge, DetailSize), Badge,
            DetailSize, BoardInk.Row, Justify: BoardJustify.Center, Bold: true, Colour: new BoardTint(255, 255, 255)));
        Write(layers, ticket.Job + ", " + ticket.Hours, x + WordsX, y + JobDrop, TextWidth - WordsX - 4f, DetailSize, bold: false, Faded);
    }

    // The planes' pitch, closer on a full deck, so every block stays above the page's foot.
    private static float Pitch(CareerState state) =>
        Math.Min(PlanePitch, (PageFoot - BodyTop) / Math.Max(1, state.Planes.Count));

    // Takes the finished visit off the table, the spread back with its plane picked and the cursor on its REFIT.
    private void CloseRefit(int plane)
    {
        _refit = null;
        _pick = plane;
        Chrome.Host.FocusKey(CareerHangarPage.RefitRowPrefix + plane.ToString(CultureInfo.InvariantCulture));
    }

    // Ticket n's top. A short queue sits down on the planes left out, so the tickets grow upward as jobs join.
    private float TicketY(int n, int count) => _tickets.Y(n, TicketPitch) + ((ShownTickets - Math.Min(count, ShownTickets)) * TicketPitch);

    // The plane the page shows, the first until another is picked, held on the deck as planes leave it; none on an empty deck.
    private int? Pick(CareerState state) => state.Planes.Count == 0 ? null : Math.Min(_pick, state.Planes.Count - 1);
}
