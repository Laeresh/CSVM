using System;
using System.Linq;
using CSVM.Session.Career;
using CSVM.UI.Campaign;
using static CSVM.UI.Menu.Original.CareerContractsContent;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The contract board's keys and presses, which <see cref="CareerContractsSpread"/> draws. A press picks an offer, the
/// minus and plus rows spend its points, and ACCEPT, FLY and ABANDON act on the job. The page keeps the pick and its
/// points; the rules are <see cref="CareerContractsContent"/>'s.
/// </summary>
internal sealed class CareerContractsPage : CareerActionPage
{
    public const string OfferRowPrefix = "CC_OFFER_";
    public const string FlyKey = "CC_FLY";
    public const string AbandonKey = "CC_ABANDON";
    public const string AcceptKey = "CC_ACCEPT";

    /// <summary>A negotiation term's minus row, indexed Fee, Salvage, Expenses, No questions.</summary>
    public const string LessRowPrefix = "CC_LESS_";

    /// <summary>A negotiation term's plus row, indexed as <see cref="LessRowPrefix"/>.</summary>
    public const string MoreRowPrefix = "CC_MORE_";

    // The picked offer, by id so a board change drops it, and the points spent on it.
    private int? _pick;
    private Negotiation _terms;

    /// <summary>The contract board of <paramref name="router"/>'s.</summary>
    public CareerContractsPage(OriginalLogbookScreen router, CareerFeature career, IOriginalScreenHost host)
        : base(router, career, host)
    {
    }

    /// <summary>The picked offer's id and the points spent on it, which the Contracts spread draws.</summary>
    public (int? Pick, Negotiation Terms) Bargain => (_pick, _terms);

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

        if (OriginalWidgets.Indexed(row.Key, MoreRowPrefix) is { } more && Career.Current is { } bargaining && Picked(bargaining, _pick) is { } haggled
            && TermsOf(bargaining, haggled).Contains(more) && CanSpend(bargaining, haggled, _terms, more))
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
                    CareerSortieDraft.Warm(taking.Jobs.ActiveContract);
                }

                break;
            case AbandonKey:
                Career.Abandon();
                break;
            case FlyKey when Career.Current is { Jobs.ActiveContract: null }:
                // A raid standing as THE JOB flies as FIGHT THE RAIDERS does.
                Router.Bridge.FightRaiders();
                break;
            case FlyKey:
                Router.OpenSortie(CareerSortieDraft.Open(Career, Host.Data));
                break;
        }
    }

    /// <summary>Picks offer <paramref name="id"/> with <paramref name="terms"/> spent, for the contracts aid.</summary>
    public void Pick(int id, Negotiation terms) => (_pick, _terms) = (id, terms);
}
