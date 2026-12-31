using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerContractsContent;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Contracts tab, the contract board as a spread. The offers stand down the left page, the picked
/// one washed, and the focused other offer wears a string tag with what the radio reveals. The right page shows
/// the taken job, else the raid closing in, else the pick with its terms' minus and plus rows. ACCEPT, FLY and ABANDON stand
/// at its foot.
/// The rows keep <see cref="CareerContractsPage"/>'s keys, and a press goes to that page, which keeps the pick.
/// </summary>
internal sealed class CareerContractsSpread : CareerLogbookPage
{
    // An offer's block: its head row, then the sides and the terms lines under it.
    private const float OfferPitch = 50f;
    private const float SidesDrop = 20f;
    private const float DetailPitch = 14f;

    // THE JOB's story, its lines and its sides' standing gauges stand in turn under its head (Flow). A pick's points and terms
    // follow, never above PointsY, so the rows hold still unless a long story pushes them. ACCEPT's refusal stands over the plaques.
    private const float JobLinesTop = BodyTop + 22f;
    private const float JobPitch = 15f;
    private const float StoryPitch = 13f;

    // A story glyph's width for the wrap's estimate, as a share of its type: over the widest mean career-story-fit measures.
    private const float StoryGlyph = 0.55f;
    private const float FlowGap = 4f;
    private const float PointsY = 372f;
    private const float TermsDrop = 18f;
    private const float TermPitch = 26f;
    private const float TermButton = 22f;
    private const float RefusalY = PageFoot - FootPlaqueHeight - 20f;

    // A side's block: its name and standing, the gauge under it, then a rival gang's strength and grudge.
    private const float SidePitch = 38f;
    private const float SideGaugeDrop = 16f;
    private const float SideGangDrop = 23f;

    // A head's columns: the fee right-aligned in FeeColumn sizes of its type, then five skulls' room before it after a gap.
    // A skull grows with the type over a tag's.
    private const float FeeColumn = 4.8f;
    private const float SkullGap = 8f;
    private const float TagType = 11f;

    private readonly CareerContractsPage _board;

    // The offers down the whole left page; the reveals tag hangs over them.
    private readonly Scroll _offers;

    /// <summary>The Contracts spread of <paramref name="router"/>'s, drawing <paramref name="board"/>'s pick.</summary>
    public CareerContractsSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome, CareerContractsPage board)
        : base(router, career, chrome, OriginalScreen.CareerContracts)
    {
        _board = board ?? throw new ArgumentNullException(nameof(board));
        _offers = new(chrome, CareerLogbookChrome.ListKey, right: false, BodyTop, PageFoot);
    }

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        var offers = state.Voyage.Board.Offers;
        var (pick, terms) = _board.Bargain;
        _offers.Follow(pick, offers.ToList().FindIndex(o => o.Id == pick), offers.Count, OfferPitch);
        float x = TextX(right: false);
        foreach (int i in _offers.Shown(offers.Count, OfferPitch))
        {
            rows.Add(CareerLogbookChrome.ListRow(CareerContractsPage.OfferRowPrefix, i, BoardHead(state, offers[i], Career.Weather).Words, x - 4f,
                _offers.Y(i, OfferPitch) - 2f, Job(state) == null) with
            { Width = TextWidth + 8f, Height = OfferPitch - 3f });
        }

        var bargain = Picked(state, pick);
        foreach (var (t, slot) in bargain == null ? Enumerable.Empty<(int, int)>() : TermsOf(state, bargain).Select((t, slot) => (t, slot)))
        {
            float y = Flow(state, bargain!, Career.Weather).Points + TermsDrop + (slot * TermPitch);
            rows.Add(TermRow(CareerContractsPage.LessRowPrefix, t, "-", 0f, y, Term(terms, t) > 0));
            rows.Add(TermRow(CareerContractsPage.MoreRowPrefix, t, "+", TermButton + 6f, y, CanSpend(state, bargain!, terms, t)));
        }

        rows.Add(FootPlaque(CareerContractsPage.AcceptKey, Lines.Text("career_contracts.accept"), 0, 3, Picked(state, pick) != null && AcceptRefusal(state) == null));
        // A raid not yet taken flies as the skip row's FIGHT THE RAIDERS, live while the career runs.
        bool raid = state.Jobs.ActiveContract == null && Job(state) != null && !state.Finished;
        rows.Add(FootPlaque(CareerContractsPage.FlyKey, Lines.Text("career.fly"), 1, 3, state.Jobs.CanFlyContract || raid));
        rows.Add(FootPlaque(CareerContractsPage.AbandonKey, Lines.Text("career_contracts.abandon"), 2, 3, state.Jobs.ActiveContract != null));
    }

    /// <inheritdoc/>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (Career.Current is { } state)
        {
            lists.Add(_offers.List(state.Voyage.Board.Offers.Count, OfferPitch));
        }
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row) => _board.Activate(row);

    /// <summary>The picked offer's row.</summary>
    public override string? PickKey()
    {
        var offers = Career.Current?.Voyage.Board.Offers.ToList() ?? new();
        int at = offers.FindIndex(o => o.Id == _board.Bargain.Pick);
        if (_board.Bargain.Pick == null || at < 0)
        {
            return null;
        }

        _offers.Reveal(at, offers.Count, OfferPitch);
        return CareerContractsPage.OfferRowPrefix + at.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The terms' pluses, the fee's first, then ACCEPT, then FLY; ABANDON is left to a deliberate press.</summary>
    public override IEnumerable<string> PickActions() =>
        Enumerable.Range(0, TermWords.Length).Select(t => CareerContractsPage.MoreRowPrefix + t.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Append(CareerContractsPage.AcceptKey).Append(CareerContractsPage.FlyKey);

    /// <summary>The pad rule, and a term's button or ACCEPT that its press greyed goes on to the first live action. The
    /// focus stays on the page: ACCEPT once the points run out, FLY once the job is taken.</summary>
    public override string? ActionAfter(OriginalRow row, IReadOnlyList<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(rows);
        bool bargain = row.Key == CareerContractsPage.AcceptKey || row.Key.StartsWith(CareerContractsPage.MoreRowPrefix, StringComparison.Ordinal)
            || row.Key.StartsWith(CareerContractsPage.LessRowPrefix, StringComparison.Ordinal);
        return base.ActionAfter(row, rows) ?? (bargain && !rows.Any(r => r.Key == row.Key && r.Enabled)
            ? PickActions().FirstOrDefault(key => rows.Any(r => r.Key == key && r.Enabled)) : null);
    }

    /// <summary>The board with each offer's two lines, and THE JOB with its lines. A pick adds its points, its terms
    /// and ACCEPT's refusal; the focused other offer wears a tag.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        var weather = Career.Weather;
        var offers = state.Voyage.Board.Offers;
        float left = TextX(right: false), right = TextX(right: true);
        ComposeHeading(layers, Lines.Text("career_contracts.contract_board"), right: false);
        _offers.ComposeCount(layers, offers.Count, OfferPitch);
        _offers.ComposeBar(layers, offers.Count, OfferPitch);
        foreach (int i in _offers.Shown(offers.Count, OfferPitch))
        {
            float y = _offers.Y(i, OfferPitch) + SidesDrop;
            Write(layers, OfferSides(state, offers[i]), left, y, TextWidth, DetailSize, bold: false, Faded);
            Write(layers, BoardTerms(state, offers[i], weather), left, y + DetailPitch, TextWidth, DetailSize, bold: false, Faded);
        }

        ComposeHeading(layers, Lines.Text("career_contracts.the_job"), right: true);
        var (pick, terms) = _board.Bargain;
        var picked = Picked(state, pick);
        var job = Job(state) ?? picked;
        var flow = job != null ? Flow(state, job, weather) : default;
        if (job != null)
        {
            ComposeHead(layers, JobHead(state, job, weather), right, BodyTop, TextWidth, RowSize, Ink);
            if (StoryLine(state, job, weather) is { } story)
            {
                layers.Lines.Add(story);
            }

            var lines = JobLines(state, job, weather);
            for (int i = 0; i < lines.Count; i++)
            {
                Write(layers, lines[i], right, flow.Lines + (i * JobPitch), TextWidth, DetailSize, bold: false);
            }

            ComposeSides(layers, state, job, flow.Sides);
        }

        if (picked != null)
        {
            Write(layers, PointsLine(state, picked, terms), right, flow.Points, TextWidth, DetailSize, bold: true);
            float textX = right + (2f * TermButton) + 14f;
            foreach (var (t, slot) in TermsOf(state, picked).Select((t, slot) => (t, slot)))
            {
                Write(layers, TermText(state, picked, terms, t), textX, flow.Points + TermsDrop + (slot * TermPitch) + 3f, right + TextWidth - textX, DetailSize, bold: false);
            }

            if (AcceptRefusal(state) is { } refusal)
            {
                Write(layers, refusal, right, RefusalY, TextWidth, DetailSize, bold: false, Alarm);
            }
        }

        // The tag says only what the row and THE JOB do not: what the radio reveals of another offer.
        if (focus >= 0 && focus < rows.Count && !Chrome.Host.DialogOpen && OriginalWidgets.Indexed(rows[focus].Key, CareerContractsPage.OfferRowPrefix) is { } at
            && at < offers.Count && offers[at] != job && Revealed(state, offers[at], weather) is { Count: > 0 } revealed)
        {
            // It hangs over the list beside the focused offer, pinned to the row's end, laid over the other offers' words.
            var row = rows[focus];
            var lines = revealed.Prepend(BoardHead(state, offers[at], weather).Words).ToList();
            float height = TagHeightFor(lines), top = TagTop(row, height);
            var tag = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
            ComposeTag(tag, left + TextWidth - TagWidth, top, lines, (row.X + row.Width - TagPinInset, top > row.Y ? row.Y + row.Height : row.Y), height);
            layers.AddPage(tag, 0f);
        }
    }

    /// <summary>An offer draws as a page's list row, washed while picked; every other row is a plaque.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        if (OriginalWidgets.Indexed(row.Key, CareerContractsPage.OfferRowPrefix) is { } offer && Career.Current is { } state)
        {
            var offers = state.Voyage.Board.Offers;
            bool picked = offer < offers.Count && Picked(state, _board.Bargain.Pick)?.Id == offers[offer].Id;
            Chrome.ComposeListRow(row with { Label = string.Empty }, focused, picked, layers);
            if (offer < offers.Count)
            {
                ComposeHead(layers, BoardHead(state, offers[offer], Career.Weather), row.X + 4f, row.Y + 2f, row.Width - 8f, RowSize, row.Enabled ? Ink : Faded);
            }

            return;
        }

        Chrome.ComposePlaque(row, focused, layers);
    }

    /// <summary>A job's head from (x, y) across <paramref name="width"/> in type of <paramref name="size"/>. The title
    /// leads, the threat's skulls stand in a column of their own, and the fee is right-aligned.</summary>
    internal static void ComposeHead(BoardLayers layers, ContractHead head, float x, float y, float width, float size, BoardTint ink)
    {
        ArgumentNullException.ThrowIfNull(layers);
        float scale = size / TagType, fee = FeeColumn * size, skulls = x + width - fee - (5f * CareerChartPage.SkullPitch * scale);
        Write(layers, head.Title, x, y, skulls - SkullGap - x, size, bold: true, ink);
        // A skull is 10 tall at scale 1, centred on the capitals' middle.
        CareerChartPage.ComposeSkulls(layers, skulls, y + size - (size * BoardLine.CapsMiddle) - (5f * scale), head.Threat, scale, ink);
        if (head.Fee.Length > 0)
        {
            layers.Lines.Add(new BoardLine(head.Fee, x + width - fee, y, fee, size, BoardInk.Row, Justify: BoardJustify.Right, Bold: true, Colour: ink));
        }
    }

    /// <summary>THE JOB's story under its head, in the box <see cref="Flow"/> lays the lines under; null with none.</summary>
    internal static BoardLine? StoryLine(CareerState state, Contract job, CareerWeather weather) =>
        Story(state, job, weather) is { } story
            ? new BoardLine(story, TextX(right: true), JobLinesTop, TextWidth, ChromeType.Size(ChromeSize.Note), BoardInk.Row, Leading: StoryPitch, Colour: Ink)
            {
                Height = Flow(state, job, weather).Lines - FlowGap - JobLinesTop,
            }
            : null;

    /// <summary>THE JOB's layout for <paramref name="job"/>, laid down the page in turn. The story is as tall as its
    /// estimated wrap (<see cref="CareerLogbookChrome.WordRows"/>), since its type is too small to shrink. Its lines follow,
    /// then the sides' gauges. A pick's points come last, never above <see cref="PointsY"/>, with its terms under them.</summary>
    internal static (float Lines, float Sides, float Points) Flow(CareerState state, Contract job, CareerWeather weather)
    {
        // The gang's ship may be named in capitals alone, and a capital is up to twice as wide as the mean glyph.
        string name = state.Zeppelin.Name, wide = Regex.Replace(name, @"\p{Lu}", "$0$0");
        float lines = JobLinesTop + (Story(state, job, weather) is { } story
            ? (WordRows(story.Replace(name, wide, StringComparison.Ordinal), TextWidth, ChromeType.Size(ChromeSize.Note), StoryGlyph) * StoryPitch) + FlowGap : 0f);
        float sides = lines + (JobLines(state, job, weather).Count * JobPitch) + FlowGap;
        int named = (job.Sponsor != null ? 1 : 0) + (job.TargetFaction != null ? 1 : 0);
        return (lines, sides, Math.Max(PointsY, sides + (named * SidePitch)));
    }


    // A term's minus or plus button on the right page, a small plaque.
    private static OriginalRow TermRow(string prefix, int term, string label, float dx, float y, bool enabled) =>
        CareerLogbookChrome.ListRow(prefix, term, label, TextX(right: true) + dx, y, enabled) with { Kind = OriginalRowKind.TextButton, Width = TermButton, Height = TermButton };

    // The job's employer and target, each with its standing against the Standing tab's gauge, and a rival gang's
    // strength and grudge under it. A taken job's longer lines push the block down, with no terms under it then.
    private void ComposeSides(BoardLayers layers, CareerState state, Contract job, float top)
    {
        float x = TextX(right: true);
        var sides = new[] { (job.Sponsor, job.Tip ? "source" : "employer"), (job.TargetFaction, "target") };
        foreach (var (faction, role) in sides)
        {
            if (faction == null)
            {
                continue;
            }

            var cells = CareerReputationContent.Cells(state, faction).Split('\t');
            int standing = state.Standing.Of(faction);
            Write(layers, cells[1] + ", " + role, x, top, TextWidth, DetailSize, bold: true);
            layers.Lines.Add(new BoardLine(cells[2] + " " + cells[0], x, top, TextWidth, DetailSize, BoardInk.Row,
                Justify: BoardJustify.Right, Colour: standing < 0 ? Alarm : Ink));
            CareerStandingSpread.Gauge(layers, standing, state.Tunes.Heat.StandingTierFloors, x, top + SideGaugeDrop);
            if (CareerStandingSpread.RivalOf(state, faction) is { } rival)
            {
                Write(layers, Lines.Format("career_contracts.rival_gang", CareerReputationContent.Gang(state, rival, Career.AirframeLabel)[1]), x, top + SideGangDrop,
                    TextWidth, ChromeType.Size(ChromeSize.Note), bold: false, Faded);
            }

            top += SidePitch;
        }
    }
}
