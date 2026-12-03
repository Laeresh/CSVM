using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the career's contract board shows, pure over the career's state and its weather table. That is
/// each offer's head, sides and terms, what the radio reveals and the job's detail lines. It also holds the
/// negotiation's terms with what their points buy, and why ACCEPT is refused. The board's page,
/// <see cref="CareerContractsPage"/>, lays them out and keeps the pick and its points.
/// </summary>
internal static class CareerContractsContent
{
    /// <summary>The negotiation terms in row order.</summary>
    internal static readonly string[] TermWords = { "Fee", "Salvage", "Expenses", "No questions" };

    /// <summary>An offer's head line: the job, its threat as stars and the fee.</summary>
    public static string OfferHead(Contract c, int threat, int fee) => string.Format(
        CultureInfo.InvariantCulture, "{0} {1}  {2}", CareerBriefing.Title(c.Job).ToUpperInvariant(), new string('*', threat), Money(fee));

    /// <summary>An offer's modifiers, pure in the contract's seed, so rolled where shown and never saved.</summary>
    public static ContractModifiers Modifiers(CareerState state, Contract c, CareerWeather weather) => ContractModifiers.Roll(c, weather, state.Tunes);

    /// <summary>The board's head of an offer: the fee with the weather's share, the threat with what is revealed.</summary>
    public static string BoardHead(CareerState state, Contract c, CareerWeather weather)
    {
        var m = Modifiers(state, c, weather);
        return OfferHead(c, m.Threat(c.Threat, state.Jobs.Reveals(m.Hidden), state.Tunes), m.Fee(c.Fee, state.Tunes));
    }

    /// <summary>The offer's terms line, with its weather and night when it has them, and a generated world's place. The
    /// sides line names the employer, so only a broker's kind is said.</summary>
    public static string BoardTerms(CareerState state, Contract c, CareerWeather weather)
    {
        var m = Modifiers(state, c, weather);
        string expiry = (c.Employer == EmployerKind.Broker ? "Broker, until day " : "Until day ") + c.ExpiresOn.ToString(CultureInfo.InvariantCulture);
        return expiry + (m.Weather is { } w ? "; " + w.Label : string.Empty) + (m.Night ? "; Night" : string.Empty)
            + (CareerPorts.PlaceOf(c.Generated) is { } place ? "; Over " + place : string.Empty);
    }

    /// <summary>The employer and the target by name, the employer's tier beside it where the tier changes the terms.</summary>
    public static string OfferSides(CareerState state, Contract c)
    {
        int tier = state.Standing.TierOf(c.EmployerFaction, state.Tunes);
        string employer = c.EmployerFaction == null ? string.Empty
            : FactionName(c.EmployerFaction) + (tier == Standing.Neutral ? string.Empty : " (" + CareerReputationContent.TierWords[tier] + ")");
        return c.TargetFaction == null ? employer : employer.Length == 0 ? "Against " + FactionName(c.TargetFaction) : employer + " vs " + FactionName(c.TargetFaction);
    }

    /// <summary>The hidden items the radio reveals, the ambush or double-cross first, never more than Reveals allows.</summary>
    public static List<string> Revealed(CareerState state, Contract c, CareerWeather weather)
    {
        var m = Modifiers(state, c, weather);
        int shown = state.Jobs.Reveals(m.Hidden);
        var lines = new List<string>();
        if (m.AmbushShown(shown))
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Ambush expected, +{0} threat", state.Tunes.AmbushThreatShift));
        }

        if (m.DoubleCrossShown(shown))
        {
            lines.Add("Double-cross expected");
        }

        lines.AddRange(m.BonusesShown(shown).Select(b => "Bonus: " + CareerBriefing.Bonus(b) + ", " + Money(b.Pay)));
        return lines;
    }

    /// <summary>The employer's story of <paramref name="c"/> with the fee the board shows, null with none in the pool.</summary>
    public static string? Story(CareerState state, Contract c, CareerWeather weather) =>
        CareerProse.Shipped.Story(state, c, Modifiers(state, c, weather).Fee(c.Fee, state.Tunes));

    /// <summary>THE JOB's lines under its head and story: the standing terms and what is revealed. A taken contract has left
    /// the board, so it adds its terms line, the terms its points bought and why it cannot fly yet. A pick's terms stand on the left page.</summary>
    public static List<string> JobLines(CareerState state, Contract job, CareerWeather weather)
    {
        var lines = new List<string>();
        if (state.Jobs.ActiveContract == job)
        {
            lines.Add(BoardTerms(state, job, weather));
        }

        lines.AddRange(StandingTerms(state, job));
        lines.AddRange(Revealed(state, job, weather));
        if (state.Jobs.ActiveContract != null && job.Terms.Points > 0)
        {
            lines.Add("Negotiated: " + string.Join(", ", TermWords.Select((w, t) => (Word: w, Points: Term(job.Terms, t)))
                .Where(p => p.Points > 0).Select(p => p.Word + " " + p.Points.ToString(CultureInfo.InvariantCulture))));
        }

        if (state.Jobs.ActiveContract != null && !state.AnyPlaneCanFly)
        {
            lines.Add("No plane is fit to fly.");
        }
        else if (state.Jobs.ActiveContract != null && state.Hands.CaptainDaysToFit > 0)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "The captain is hurt, fit in {0} day(s).", state.Hands.CaptainDaysToFit));
        }

        return lines;
    }

    /// <summary>The offer the page negotiates: <paramref name="pick"/>, while none is taken and it is still on the board.</summary>
    public static Contract? Picked(CareerState state, int? pick) =>
        state.Jobs.ActiveContract == null && pick is { } id ? state.Voyage.Board.Offers.FirstOrDefault(o => o.Id == id) : null;

    /// <summary>Why ACCEPT is refused, as CareerState.Accept refuses: the career over, a waiting prize, raiders or an event.</summary>
    public static string? AcceptRefusal(CareerState state) =>
        state.Finished ? CareerFeature.Over
        : state.Spoils.PrizePending ? "A captured prize waits"
        : state.Jobs.PendingDefence != null ? "Raiders are closing in!"
        : state.Jobs.PendingEvent != null ? "An event waits on the bridge."
        : null;

    /// <summary>The points left of an offer's negotiation, as the page's line reads them.</summary>
    public static string PointsLine(CareerState state, Contract picked, Negotiation terms) =>
        string.Format(CultureInfo.InvariantCulture, "{0} of {1} negotiation points left",
            state.Jobs.NegotiationPointsFor(picked) - terms.Points, state.Jobs.NegotiationPointsFor(picked));

    /// <summary>The points spent on a term, indexed as <see cref="TermWords"/>.</summary>
    public static int Term(Negotiation terms, int term) => term switch
    {
        0 => terms.Fee,
        1 => terms.Salvage,
        2 => terms.Expenses,
        _ => terms.NoQuestions,
    };

    /// <summary>The terms with <paramref name="by"/> points more spent on a term.</summary>
    public static Negotiation Spend(Negotiation terms, int term, int by) => term switch
    {
        0 => terms with { Fee = terms.Fee + by },
        1 => terms with { Salvage = terms.Salvage + by },
        2 => terms with { Expenses = terms.Expenses + by },
        _ => terms with { NoQuestions = terms.NoQuestions + by },
    };

    /// <summary>What a term's points buy: the fee's rise, the extra picks, the share of the costs paid, the heat spared.</summary>
    public static string TermText(CareerState state, Contract c, Negotiation terms, int term) => string.Format(
        CultureInfo.InvariantCulture,
        "{0} {1}: {2}",
        TermWords[term],
        Term(terms, term),
        term switch
        {
            0 => "+" + Money(terms.FeeOf(c.Fee, state.Tunes) - c.Fee),
            1 => string.Format(CultureInfo.InvariantCulture, "+{0} pick(s)", terms.ExtraPicks(state.Tunes)),
            2 => string.Format(CultureInfo.InvariantCulture, "{0:0} % of the costs paid", terms.ExpensesShare(state.Tunes) * 100),
            _ => string.Format(CultureInfo.InvariantCulture, "{0:0} % less heat", (1 - terms.HeatShare(state.Tunes)) * 100),
        });

    // What the employer's tier did to the offer, the fee shown and the points counted already, and a trusted one's support.
    private static IEnumerable<string> StandingTerms(CareerState state, Contract c)
    {
        var t = state.Tunes;
        int tier = state.Standing.TierOf(c.EmployerFaction, t);
        var terms = new List<string>();
        if (t.StandingFeeFactors[tier] != 1.0)
        {
            terms.Add(string.Format(CultureInfo.InvariantCulture, "fee x{0:0.##}", t.StandingFeeFactors[tier]));
        }

        if (t.StandingNegotiationPoints[tier] is var points and not 0)
        {
            terms.Add(string.Format(CultureInfo.InvariantCulture, "{0:+0;-0} point{1}", points, Math.Abs(points) == 1 ? string.Empty : "s"));
        }

        if (tier == Standing.Trusted)
        {
            terms.Add("richer work");
        }

        if (terms.Count > 0)
        {
            yield return "Standing terms: " + string.Join(", ", terms);
        }

        if (c.Support)
        {
            yield return "A support flight joins the sortie";
        }
    }

    private static string FactionName(string id) => Factions.Shipped.Of(id)?.Name ?? id;
}
