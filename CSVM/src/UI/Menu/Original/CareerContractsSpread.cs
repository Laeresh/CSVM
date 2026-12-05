using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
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

    // THE JOB's lines under its head, its sides' standing gauges, then the points and the four terms. Each starts
    // from a fixed top, so the rows never move. Room for eight lines above the gauges; ACCEPT's refusal stands over the plaques.
    private const float JobLinesTop = BodyTop + 22f;
    private const float JobPitch = 15f;

    // The employer's story over THE JOB's lines: its pitch, and the least room it keeps however many lines stand under it.
    private const float StoryPitch = 13f;
    private const float StoryLeast = 52f;
    private const float SidesTop = 292f;
    private const float PointsY = 372f;
    private const float TermsTop = 390f;
    private const float TermPitch = 26f;
    private const float TermButton = 22f;
    private const float RefusalY = PageFoot - FootPlaqueHeight - 20f;

    // A side's block: its name and standing, the gauge under it, then a rival gang's strength and grudge.
    private const float SidePitch = 38f;
    private const float SideGaugeDrop = 16f;
    private const float SideGangDrop = 23f;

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
            rows.Add(CareerLogbookChrome.ListRow(CareerContractsPage.OfferRowPrefix, i, BoardHead(state, offers[i], Career.Weather), x - 4f,
                _offers.Y(i, OfferPitch) - 2f, Job(state) == null) with
            { Width = TextWidth + 8f, Height = OfferPitch - 3f });
        }

        for (int t = 0; Picked(state, pick) is { } bargain && t < TermWords.Length; t++)
        {
            float y = TermsTop + (t * TermPitch);
            rows.Add(TermRow(CareerContractsPage.LessRowPrefix, t, "-", 0f, y, Term(terms, t) > 0));
            rows.Add(TermRow(CareerContractsPage.MoreRowPrefix, t, "+", TermButton + 6f, y, terms.Points < state.Jobs.NegotiationPointsFor(bargain)));
        }

        rows.Add(FootPlaque(CareerContractsPage.AcceptKey, "ACCEPT", 0, 3, Picked(state, pick) != null && AcceptRefusal(state) == null));
        // A raid not yet taken flies as the skip row's FIGHT THE RAIDERS, live while the career runs.
        bool raid = state.Jobs.ActiveContract == null && Job(state) != null && !state.Finished;
        rows.Add(FootPlaque(CareerContractsPage.FlyKey, "FLY", 1, 3, state.Jobs.CanFlyContract || raid));
        rows.Add(FootPlaque(CareerContractsPage.AbandonKey, "ABANDON", 2, 3, state.Jobs.ActiveContract != null));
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

    /// <summary>ACCEPT, then FLY; ABANDON is left to a deliberate press.</summary>
    public override IEnumerable<string> PickActions() => new[] { CareerContractsPage.AcceptKey, CareerContractsPage.FlyKey };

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
        ComposeHeading(layers, "CONTRACT BOARD", right: false);
        _offers.ComposeCount(layers, offers.Count, OfferPitch);
        _offers.ComposeBar(layers, offers.Count, OfferPitch);
        foreach (int i in _offers.Shown(offers.Count, OfferPitch))
        {
            float y = _offers.Y(i, OfferPitch) + SidesDrop;
            Write(layers, OfferSides(state, offers[i]), left, y, TextWidth, DetailSize, bold: false, Faded);
            Write(layers, BoardTerms(state, offers[i], weather), left, y + DetailPitch, TextWidth, DetailSize, bold: false, Faded);
        }

        ComposeHeading(layers, "THE JOB", right: true);
        var (pick, terms) = _board.Bargain;
        var picked = Picked(state, pick);
        var job = Job(state) ?? picked;
        if (job != null)
        {
            Write(layers, JobHead(state, job, weather), right, BodyTop, TextWidth, RowSize, bold: true);
            var lines = JobLines(state, job, weather);

            // The story takes the room the lines leave above the sides, and shrinks to fit it.
            float linesTop = JobLinesTop;
            if (Story(state, job, weather) is { } story)
            {
                linesTop = Math.Max(JobLinesTop + StoryLeast, SidesTop - 4f - (lines.Count * JobPitch));
                layers.Lines.Add(new BoardLine(story, right, JobLinesTop, TextWidth, ChromeType.Size(ChromeSize.Note), BoardInk.Row,
                    Leading: StoryPitch, Colour: Ink)
                { Height = linesTop - JobLinesTop - 4f });
            }

            for (int i = 0; i < lines.Count; i++)
            {
                Write(layers, lines[i], right, linesTop + (i * JobPitch), TextWidth, DetailSize, bold: false);
            }

            ComposeSides(layers, state, job, Math.Max(SidesTop, linesTop + (lines.Count * JobPitch) + 4f));
        }

        if (picked != null)
        {
            Write(layers, PointsLine(state, picked, terms), right, PointsY, TextWidth, DetailSize, bold: true);
            float textX = right + (2f * TermButton) + 14f;
            for (int t = 0; t < TermWords.Length; t++)
            {
                Write(layers, TermText(state, picked, terms, t), textX, TermsTop + (t * TermPitch) + 3f, right + TextWidth - textX, DetailSize, bold: false);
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
            var lines = revealed.Prepend(BoardHead(state, offers[at], weather)).ToList();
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
            bool picked = offer < state.Voyage.Board.Offers.Count && Picked(state, _board.Bargain.Pick)?.Id == state.Voyage.Board.Offers[offer].Id;
            Chrome.ComposeListRow(row, focused, picked, layers);
            return;
        }

        Chrome.ComposePlaque(row, focused, layers);
    }


    // A term's minus or plus button on the right page, a small plaque.
    private static OriginalRow TermRow(string prefix, int term, string label, float dx, float y, bool enabled) =>
        CareerLogbookChrome.ListRow(prefix, term, label, TextX(right: true) + dx, y, enabled) with { Kind = OriginalRowKind.TextButton, Width = TermButton, Height = TermButton };

    // The job's employer and target, each with its standing against the Standing tab's gauge, and a rival gang's
    // strength and grudge under it. A taken job's longer lines push the block down, with no terms under it then.
    private void ComposeSides(BoardLayers layers, CareerState state, Contract job, float top)
    {
        float x = TextX(right: true);
        var sides = new[] { (job.EmployerFaction, "employer"), (job.TargetFaction, "target") };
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
            CareerStandingSpread.Gauge(layers, standing, state.Tunes.StandingTierFloors, x, top + SideGaugeDrop);
            if (CareerStandingSpread.RivalOf(state, faction) is { } rival)
            {
                Write(layers, "Rival gang. " + CareerReputationContent.Gang(state, rival, Career.AirframeLabel)[1], x, top + SideGangDrop,
                    TextWidth, ChromeType.Size(ChromeSize.Note), bold: false, Faded);
            }

            top += SidePitch;
        }
    }
}
