using System;
using System.Collections.Generic;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using static CSVM.UI.Menu.Original.CareerChrome;
using static CSVM.UI.Menu.Original.CareerContractsContent;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The career's contract board. The offers stand down the left page, a press picking one, the focused other
/// offer wearing a pinned tag with what the radio reveals. The right page shows the taken job, else the pick
/// with its negotiation's minus and plus rows, above ACCEPT, FLY and ABANDON. The page keeps the pick and its
/// points; its words are those of <see cref="CareerContractsContent"/>.
/// </summary>
internal sealed class CareerContractsPage : CareerScrapbookPage
{
    public const string OfferRowPrefix = "CC_OFFER_";
    public const string FlyKey = "CC_FLY";
    public const string AbandonKey = "CC_ABANDON";
    public const string AcceptKey = "CC_ACCEPT";

    /// <summary>A negotiation term's minus row on the contract page, indexed Fee, Salvage, Expenses, No questions.</summary>
    public const string LessRowPrefix = "CC_LESS_";

    /// <summary>A negotiation term's plus row, indexed as <see cref="LessRowPrefix"/>.</summary>
    public const string MoreRowPrefix = "CC_MORE_";

    // The right page: the picked offer and its revealed items at the caption pitch. Under them the points
    // left and each term's minus and plus rows, above the ACCEPT plaque and ACCEPT's refusal under ABANDON.
    // Room for seven detail lines.
    private const float DetailPitch = 16f;
    private const float PointsY = 270f;
    private const float TermsTop = 288f;
    private const float TermButton = 24f;
    private const int AcceptSlot = 3;
    private const float AcceptRefusalY = 498f;

    // The board's offers: the head row, then the sides and the terms at the caption pitch.
    private const float OfferPitch = 60f;

    // The board's tag hangs under the offers from the left page's paper edge to the gutter. A long
    // reveal runs wider than a row.
    private const float TagLeft = 56f;
    private const float TagRight = 396f;

    // The picked offer, by id so a board change drops it, and the points spent on it.
    private int? _pick;
    private Negotiation _terms;

    /// <summary>The contract board of <paramref name="router"/>'s.</summary>
    public CareerContractsPage(OriginalCareerScreen router, CareerFeature career, CareerChrome chrome)
        : base(router, career, chrome)
    {
    }

    /// <inheritdoc/>
    public override OriginalScreen Screen => OriginalScreen.CareerContracts;

    /// <summary>The picked offer's id and the points spent on it. The logbook's Contracts spread draws them, its
    /// presses coming here.</summary>
    public (int? Pick, Negotiation Terms) Bargain => (_pick, _terms);

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        for (int i = 0; i < state.Voyage.Board.Offers.Count; i++)
        {
            rows.Add(ListRow(OfferRowPrefix, i, BoardHead(state, state.Voyage.Board.Offers[i], Career.Weather), LeftX, BodyTop + (i * Pitch(state)),
                state.Jobs.ActiveContract == null));
        }

        // The picked offer's four terms on the right page, each a minus and a plus row.
        for (int t = 0; Picked(state, _pick) is { } bargain && t < TermWords.Length; t++)
        {
            float y = TermsTop + (t * RowHeight);
            rows.Add(ListRow(LessRowPrefix, t, "-", RightX, y, Term(_terms, t) > 0) with { Width = TermButton });
            rows.Add(ListRow(MoreRowPrefix, t, "+", RightX + TermButton + 4f, y, _terms.Points < state.Jobs.NegotiationPointsFor(bargain)) with { Width = TermButton });
        }

        rows.Add(Chrome.Plaque(AcceptKey, "ACCEPT", AcceptSlot, Picked(state, _pick) != null && AcceptRefusal(state) == null));
        rows.Add(Chrome.Plaque(FlyKey, "FLY", AcceptSlot + 1, state.Jobs.CanFlyContract));
        rows.Add(Chrome.Plaque(AbandonKey, "ABANDON", AcceptSlot + 2, state.Jobs.ActiveContract != null));
        rows.Add(Chrome.Corner(PageBackKey, "BACK", right: true));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, OfferRowPrefix) is { } offer && Career.Current is { } withBoard)
        {
            // Picking another offer starts its negotiation afresh; ACCEPT takes it.
            if (offer < withBoard.Voyage.Board.Offers.Count && withBoard.Voyage.Board.Offers[offer].Id != _pick)
            {
                (_pick, _terms) = (withBoard.Voyage.Board.Offers[offer].Id, Negotiation.None);
            }

            return;
        }

        if (OriginalWidgets.Indexed(row.Key, LessRowPrefix) is { } less && less < TermWords.Length && Term(_terms, less) > 0)
        {
            _terms = Spend(_terms, less, -1);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, MoreRowPrefix) is { } more && more < TermWords.Length && Career.Current is { } bargaining
            && Picked(bargaining, _pick) is { } haggled && _terms.Points < bargaining.Jobs.NegotiationPointsFor(haggled))
        {
            _terms = Spend(_terms, more, 1);
            return;
        }

        switch (row.Key)
        {
            case AcceptKey when Career.Current is { } taking && Picked(taking, _pick) is { } picked:
                if (Career.Accept(picked.Id, _terms))
                {
                    (_pick, _terms) = (null, Negotiation.None);
                }

                break;
            case AbandonKey:
                Career.Abandon();
                break;
            case FlyKey:
                Router.OpenSortie(CareerSortieDraft.Open(Career, Host.Data));
                break;
            case PageBackKey:
                Router.OpenBridge();
                break;
        }
    }

    /// <summary>The offers down the left page, the focused one wearing a tag with what the radio reveals. The
    /// right page shows the taken job, else the picked offer with its negotiation rows' lines.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        var weather = Career.Weather;
        Line(layers, "CONTRACT BOARD", LeftX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        for (int i = 0; i < state.Voyage.Board.Offers.Count; i++)
        {
            float y = BodyTop + (i * Pitch(state)) + LinePitch;
            Line(layers, OfferSides(state, state.Voyage.Board.Offers[i]), LeftX, y, SmallFont, BoardInk.Detail);
            Line(layers, BoardTerms(state, state.Voyage.Board.Offers[i], weather), LeftX, y + DetailPitch, SmallFont, BoardInk.Detail);
        }

        Line(layers, "THE JOB", RightX, HeadingY, HeadingFont, BoardInk.Heading, bold: true);
        var job = state.Jobs.ActiveContract ?? Picked(state, _pick);
        if (job == null)
        {
            Line(layers, "Pick a job from the board, then ACCEPT it.", RightX, BodyTop, SmallFont, BoardInk.Row);
        }
        else
        {
            Line(layers, BoardHead(state, job, weather), RightX, BodyTop, BodyFont, BoardInk.Row);
            var lines = JobLines(state, job, weather);
            for (int i = 0; i < lines.Count; i++)
            {
                Line(layers, lines[i], RightX, BodyTop + 20f + (i * DetailPitch), SmallFont, BoardInk.Detail);
            }
        }

        if (Picked(state, _pick) is { } picked)
        {
            Line(layers, PointsLine(state, picked, _terms), RightX, PointsY, SmallFont, BoardInk.Row);
            for (int t = 0; t < TermWords.Length; t++)
            {
                Line(layers, TermText(state, picked, _terms, t), RightX + (2f * TermButton) + 12f, TermsTop + (t * RowHeight) + 3f, SmallFont, BoardInk.Row);
            }

            if (AcceptRefusal(state) is { } refusal)
            {
                Line(layers, refusal, RightX, AcceptRefusalY, SmallFont, BoardInk.Detail);
            }
        }

        if (focus >= 0 && focus < rows.Count && !Host.DialogOpen && OriginalWidgets.Indexed(rows[focus].Key, OfferRowPrefix) is { } at
            && at < state.Voyage.Board.Offers.Count && state.Voyage.Board.Offers[at] != job && Revealed(state, state.Voyage.Board.Offers[at], weather) is { Count: > 0 } revealed)
        {
            // The tag shows only what the row and THE JOB do not: what the radio reveals of another
            // offer. It hangs on a pin under the board's last row, its thread tied to the row's end.
            var tag = new List<string> { BoardHead(state, state.Voyage.Board.Offers[at], weather) };
            tag.AddRange(revealed);
            var row = rows[focus];
            float top = BodyTop + (state.Voyage.Board.Offers.Count * Pitch(state));
            OriginalTooltip.Compose(layers, row.X + row.Width, row.Y + (row.Height / 2f), tag, SmallFont,
                (TagLeft, top, TagRight - TagLeft, CrewFoot - top), pinned: true);
        }
    }

    /// <summary>Picks offer <paramref name="id"/> with <paramref name="terms"/> spent, for the contracts aid.</summary>
    public void Pick(int id, Negotiation terms) => (_pick, _terms) = (id, terms);

    // The offers' pitch, closer when a generated world's offers lengthen the board, so its rows stay on the paper.
    private static float Pitch(CareerState state) => Math.Min(OfferPitch, (CrewFoot - BodyTop) / Math.Max(1, state.Voyage.Board.Offers.Count));
}
