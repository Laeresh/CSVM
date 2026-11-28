using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerContractsContent;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Contracts tab, the contract board as a spread. The offers stand down the left page, the picked
/// one washed, and the focused other offer wears a string tag with what the radio reveals. The right page shows
/// the taken job, else the pick with its terms' minus and plus rows, over ACCEPT, FLY and ABANDON at its foot.
/// The rows keep <see cref="CareerContractsPage"/>'s keys, and a press goes to that page, which keeps the pick.
/// </summary>
internal sealed class CareerContractsSpread : CareerLogbookPage
{
    // An offer's block: its head row, then the sides and the terms lines under it.
    private const float OfferPitch = 50f;
    private const float SidesDrop = 20f;
    private const float DetailPitch = 14f;

    // THE JOB's lines under its head, then the points and the four terms from a fixed top, so the rows never
    // move. Room for nine lines above the points; ACCEPT's refusal stands over the foot plaques.
    private const float JobLinesTop = BodyTop + 22f;
    private const float JobPitch = 15f;
    private const float PointsY = 316f;
    private const float TermsTop = 334f;
    private const float TermPitch = 26f;
    private const float TermButton = 22f;
    private const float RefusalY = PageFoot - FootPlaqueHeight - 20f;

    // The tag's room under the board's last offer.
    private const float TagDrop = 14f;

    private readonly CareerContractsPage _board;

    /// <summary>The Contracts spread of <paramref name="router"/>'s, drawing <paramref name="board"/>'s pick.</summary>
    public CareerContractsSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome, CareerContractsPage board)
        : base(router, career, chrome, OriginalScreen.CareerContracts)
    {
        _board = board ?? throw new ArgumentNullException(nameof(board));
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
        float x = TextX(right: false), pitch = Pitch(state);
        for (int i = 0; i < offers.Count; i++)
        {
            rows.Add(CareerChrome.ListRow(CareerContractsPage.OfferRowPrefix, i, BoardHead(state, offers[i], Career.Weather), x - 4f,
                BodyTop + (i * pitch) - 2f, state.Jobs.ActiveContract == null) with
            { Width = TextWidth + 8f, Height = pitch - 3f });
        }

        var (pick, terms) = _board.Bargain;
        for (int t = 0; Picked(state, pick) is { } bargain && t < TermWords.Length; t++)
        {
            float y = TermsTop + (t * TermPitch);
            rows.Add(TermRow(CareerContractsPage.LessRowPrefix, t, "-", 0f, y, Term(terms, t) > 0));
            rows.Add(TermRow(CareerContractsPage.MoreRowPrefix, t, "+", TermButton + 6f, y, terms.Points < state.Jobs.NegotiationPointsFor(bargain)));
        }

        rows.Add(FootPlaque(CareerContractsPage.AcceptKey, "ACCEPT", 0, 3, Picked(state, pick) != null && AcceptRefusal(state) == null));
        rows.Add(FootPlaque(CareerContractsPage.FlyKey, "FLY", 1, 3, state.Jobs.CanFlyContract));
        rows.Add(FootPlaque(CareerContractsPage.AbandonKey, "ABANDON", 2, 3, state.Jobs.ActiveContract != null));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row) => Router.ScrapbookAction(row);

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
        float left = TextX(right: false), right = TextX(right: true), pitch = Pitch(state);
        ComposeHeading(layers, "CONTRACT BOARD", right: false);
        for (int i = 0; i < offers.Count; i++)
        {
            float y = BodyTop + (i * pitch) + SidesDrop;
            Write(layers, OfferSides(state, offers[i]), left, y, TextWidth, DetailSize, bold: false, Faded);
            Write(layers, BoardTerms(state, offers[i], weather), left, y + DetailPitch, TextWidth, DetailSize, bold: false, Faded);
        }

        ComposeHeading(layers, "THE JOB", right: true);
        var (pick, terms) = _board.Bargain;
        var picked = Picked(state, pick);
        var job = state.Jobs.ActiveContract ?? picked;
        if (job == null)
        {
            Write(layers, "Pick a job from the board, then ACCEPT it.", right, BodyTop, TextWidth, DetailSize, bold: false);
        }
        else
        {
            Write(layers, BoardHead(state, job, weather), right, BodyTop, TextWidth, RowSize, bold: true);
            var lines = JobLines(state, job, weather);
            for (int i = 0; i < lines.Count; i++)
            {
                Write(layers, lines[i], right, JobLinesTop + (i * JobPitch), TextWidth, DetailSize, bold: false);
            }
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
            // ponytail: a board of seven offers leaves no room under its rows, so the tag covers the last two.
            float top = Math.Min(BodyTop + (offers.Count * pitch) + TagDrop, PageFoot - TagHeight);
            ComposeTag(layers, left + TextWidth - TagWidth, top, revealed.Prepend(BoardHead(state, offers[at], weather)).ToList());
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

    // The offers' pitch, closer when a generated world's offers lengthen the board, so its rows stay on the paper.
    private static float Pitch(CareerState state) => Math.Min(OfferPitch, (PageFoot - BodyTop) / Math.Max(1, state.Voyage.Board.Offers.Count));

    // A term's minus or plus button on the right page, a small plaque.
    private static OriginalRow TermRow(string prefix, int term, string label, float dx, float y, bool enabled) =>
        CareerChrome.ListRow(prefix, term, label, TextX(right: true) + dx, y, enabled) with { Kind = OriginalRowKind.TextButton, Width = TermButton, Height = TermButton };
}
