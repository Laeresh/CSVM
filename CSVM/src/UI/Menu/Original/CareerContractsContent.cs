using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.Utils;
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
    internal static string[] TermWords => new[] { Lines.Text("career_contracts.fee"), Lines.Text("career_contracts.salvage"), Lines.Text("career_contracts.expenses"), Lines.Text("career_contracts.no_questions") };

    /// <summary>An offer's head line: the job, its threat, drawn as skulls (<see cref="CareerContractsSpread.ComposeHead"/>), and the fee, or what a tip's haul is worth.</summary>
    public static ContractHead OfferHead(Contract c, int threat, int fee) =>
        new((UniqueContracts.NameOf(c) is { } name ? Lines.Format("career_contracts.unique", name) : CareerBriefing.Title(c.Job)).ToUpperInvariant(), threat, Money(c.Tip ? c.HaulValue : fee));

    /// <summary>An offer's modifiers, pure in the contract's seed, so rolled where shown and never saved.</summary>
    public static ContractModifiers Modifiers(CareerState state, Contract c, CareerWeather weather) => ContractModifiers.Roll(state.Jobs.AsFlown(c), weather, state.Tunes);

    /// <summary>The board's head of an offer: the fee with the weather's share, the threat with what is revealed.</summary>
    public static ContractHead BoardHead(CareerState state, Contract c, CareerWeather weather)
    {
        var m = Modifiers(state, c, weather);
        return OfferHead(c, m.Threat(c.Threat, state.Jobs.Reveals(m.Hidden), state.Tunes), m.Fee(c.Fee, state.Tunes));
    }

    /// <summary>The offer's terms line, with a tip's treasure, its weather and night when it has them, and a generated world's place. The
    /// sides line names the employer, so only a broker's kind is said.</summary>
    public static string BoardTerms(CareerState state, Contract c, CareerWeather weather)
    {
        string expiry = c.Marked ? Lines.Format("career_contracts.marked_until_day", c.ExpiresOn)
            : c.ChainSteps > 0 ? Lines.Format("career_contracts.step_until_day", c.ChainStep, c.ChainSteps, c.ExpiresOn)
            : c.Order ? Lines.Format("career_contracts.order_until_day", c.ExpiresOn)
            : c is { Employer: EmployerKind.Broker, Tip: false } ? Lines.Format("career_contracts.broker_until_day", c.ExpiresOn) : Lines.Format("career_contracts.until_day", c.ExpiresOn);
        // The story names the place, so a treasure takes its room on the line.
        return expiry + Sky(state, c, weather) + (c.Treasure is { } treasure ? "; " + treasure.Name : CareerPorts.PlaceOf(c.Generated) is { } place ? Lines.Format("career_contracts.over_place_clause", place) : string.Empty);
    }

    /// <summary>THE JOB the right page shows over any pick: the contract taken, else the raid closing in, which the skip row
    /// flies. Null with neither.</summary>
    public static Contract? Job(CareerState state) => state.Jobs.ActiveContract ?? state.Jobs.DefenceContract;

    /// <summary>THE JOB's head: a raid's (<see cref="RaidHead"/>), else the board's.</summary>
    public static ContractHead JobHead(CareerState state, Contract job, CareerWeather weather) =>
        job.Job == JobType.Defence ? RaidHead(state, job) : BoardHead(state, job, weather);

    /// <summary>A raid's head: an ambush met on the way, else a base defence, and its threat. It pays no fee.</summary>
    public static ContractHead RaidHead(CareerState state, Contract raid) => new(
        state.Jobs.PendingDefenceKind is DefenceKind.Crossing or DefenceKind.Overland ? Lines.Text("career.ambush") : CareerBriefing.Title(raid.Job).ToUpperInvariant(),
        raid.Threat, string.Empty);

    /// <summary>Whether the page offers the No questions term on <paramref name="c"/>: only where the job can draw heat
    /// (<see cref="Heat.CanDraw"/>), since the term cuts nothing else.</summary>
    public static bool AsksNoQuestions(CareerState state, Contract c) => Heat.CanDraw(c, state.Tunes, Factions.Shipped, state.Marque.Hunts(c.TargetFaction));

    /// <summary>The terms the page offers on <paramref name="c"/>, as indices of <see cref="TermWords"/>. Nobody pays a tip's fee or its costs.</summary>
    public static IReadOnlyList<int> TermsOf(CareerState state, Contract c) =>
        Enumerable.Range(0, TermWords.Length).Where(t => t switch { 0 or 2 => !c.Tip, 3 => AsksNoQuestions(state, c), _ => true }).ToList();

    /// <summary>A raid's terms, as an offer's: who flies it, the ground it is fought over with its weather, and the pay.</summary>
    public static List<string> RaidLines(CareerState state, Contract raid, CareerWeather weather)
    {
        var port = state.Jobs.PendingDefence ?? state.Voyage.Moored;
        var kind = state.Jobs.PendingDefenceKind;
        string ground = kind switch
        {
            DefenceKind.Crossing => Lines.Text("career_contracts.over_the_open_sea"),
            DefenceKind.Overland => CareerPorts.PlaceOf(raid.Generated) is { } place ? Lines.Format("career_contracts.over_place", place) : Lines.Text("career_contracts.over_open_country"),
            _ => Lines.Format("career_contracts.round_the_zeppelin_at", port.Name),
        };
        return new List<string>
        {
            CareerSorties.DefenceFaction(kind, port, state.Notoriety.HeatRegion, raid.Seed) is { } party ? Lines.Format("career_contracts.raiders_of", Factions.NameOf(party)) : Lines.Text("career_contracts.raiders_under_no_flag"),
            ground + Sky(state, raid, weather),
            Lines.Text("career_contracts.no_fee"),
        };
    }

    /// <summary>The employer and the target by name, the employer's tier beside it where the tier changes the terms.</summary>
    public static string OfferSides(CareerState state, Contract c)
    {
        if (c.Downed is { } downed)
        {
            return state.Hands.Member(downed) is { } pilot ? Lines.Format("career_contracts.our_pilot", pilot.Name) : Lines.Text("career_contracts.our_pilot_down");
        }

        if (c.Tip)
        {
            string source = CareerProse.Shipped.SourceOf(c);
            return c.TargetFaction == null ? Lines.Format("career_contracts.tip", source) : Lines.Format("career_contracts.tip_against", source, Factions.NameOf(c.TargetFaction));
        }

        int tier = state.Standing.TierOf(c.EmployerFaction, state.Tunes);
        string employer = c.EmployerFaction == null ? string.Empty
            : Factions.NameOf(c.EmployerFaction) + (tier == Standing.Neutral ? string.Empty : " (" + CareerReputationContent.TierWords[tier] + ")");
        return c.TargetFaction == null ? employer : employer.Length == 0 ? Lines.Format("career_contracts.against", Factions.NameOf(c.TargetFaction)) : Lines.Format("career_contracts.sides", employer, Factions.NameOf(c.TargetFaction));
    }

    /// <summary>A warned target, then the hidden items the radio reveals, the ambush or double-cross first, never more than Reveals allows.</summary>
    public static List<string> Revealed(CareerState state, Contract c, CareerWeather weather) =>
        RevealedThreats(state, c, weather).Concat(RevealedBonuses(state, c, weather).Select(b => Lines.Format("career_contracts.bonus", b))).ToList();

    /// <summary>A tip's warned target, which needs no radio, then the ambush or double-cross the radio reveals.</summary>
    public static List<string> RevealedThreats(CareerState state, Contract c, CareerWeather weather)
    {
        var m = Modifiers(state, c, weather);
        int shown = state.Jobs.Reveals(m.Hidden);
        var lines = new List<string>();
        if (state.Jobs.AsFlown(c).Warned)
        {
            lines.Add(Lines.Text("career_contracts.target_warned"));
        }

        if (m.AmbushShown(shown))
        {
            lines.Add(Lines.Format("career_contracts.ambush_expected_threat", state.Tunes.Contracts.AmbushThreatShift));
        }

        if (m.DoubleCrossShown(shown))
        {
            lines.Add(Lines.Text("career_contracts.double_cross_expected"));
        }

        return lines;
    }

    /// <summary>The bonuses the radio reveals, each with its pay.</summary>
    public static List<string> RevealedBonuses(CareerState state, Contract c, CareerWeather weather)
    {
        var m = Modifiers(state, c, weather);
        return m.BonusesShown(state.Jobs.Reveals(m.Hidden)).Select(b => CareerBriefing.Bonus(b) + ", " + Money(b.Pay)).ToList();
    }

    /// <summary>The employer's story of <paramref name="c"/> with the fee the board shows, null with none in the pool.</summary>
    public static string? Story(CareerState state, Contract c, CareerWeather weather) =>
        CareerProse.Shipped.Story(state, c, Modifiers(state, c, weather).Fee(c.Fee, state.Tunes));

    /// <summary>THE JOB's lines under its head and story: the standing terms and what is revealed. A taken contract has left
    /// the board, so it adds its terms line, the terms its points bought and why it cannot fly yet. A raid's terms are
    /// <see cref="RaidLines"/>. A pick's terms stand on the left page.</summary>
    public static List<string> JobLines(CareerState state, Contract job, CareerWeather weather)
    {
        var lines = new List<string>();
        if (job.Job == JobType.Defence)
        {
            lines.AddRange(RaidLines(state, job, weather));
        }
        else if (state.Jobs.ActiveContract == job)
        {
            lines.Add(BoardTerms(state, job, weather));
        }

        lines.AddRange(StandingTerms(state, job));
        lines.AddRange(Revealed(state, job, weather));
        if (state.Jobs.ActiveContract != null && job.Terms.Points > 0)
        {
            lines.Add(Lines.Format("career_contracts.negotiated", string.Join(", ", TermWords.Select((w, t) => (Word: w, Points: Term(job.Terms, t)))
                .Where(p => p.Points > 0).Select(p => p.Word + " " + p.Points.ToString(CultureInfo.InvariantCulture)))));
        }

        if (state.Jobs.ActiveContract != null && !state.AnyPlaneCanFly)
        {
            lines.Add(Lines.Text("career_contracts.no_plane_is_fit"));
        }
        else if (state.Jobs.ActiveContract != null && !state.Jobs.CaptainMayFly)
        {
            lines.Add(Lines.Format("career_contracts.the_captain_is_hurt", CareerWords.Days(state.Hands.CaptainDaysToFit)));
        }

        return lines;
    }

    /// <summary>The offer the page negotiates: <paramref name="pick"/>, while no <see cref="Job"/> stands and it is still on the board.</summary>
    public static Contract? Picked(CareerState state, int? pick) =>
        Job(state) == null && pick is { } id ? state.Voyage.Board.Offers.FirstOrDefault(o => o.Id == id) : null;

    /// <summary>Why ACCEPT is refused, as CareerState.Accept refuses: the career over, a waiting prize, raiders or an event.</summary>
    public static string? AcceptRefusal(CareerState state) =>
        state.Finished ? CareerFeature.Over
        : state.Spoils.FoundPlanes.Count > 0 ? Lines.Format("career_contracts.a_found_plane_waits", Lines.Text("career.aircraft"))
        : state.Spoils.PrizePending ? Lines.Format("career_contracts.a_captured_zeppelin_waits", Lines.Text("career.zeppelin"))
        : state.Jobs.PendingDefence != null ? Lines.Text("career.raiders_are_closing_in")
        : state.Jobs.PendingEvent != null ? Lines.Text("career.an_event_waits_on")
        : null;

    /// <summary>The points left of an offer's negotiation, as the page's line reads them.</summary>
    public static string PointsLine(CareerState state, Contract picked, Negotiation terms) =>
        Lines.Format("career_contracts.of_negotiation_points_left", state.Jobs.NegotiationPointsFor(picked) - terms.Points, state.Jobs.NegotiationPointsFor(picked));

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

    /// <summary>Whether a point is left for a term and would buy something: the costs and the heat end at all of them.</summary>
    public static bool CanSpend(CareerState state, Contract c, Negotiation terms, int term) =>
        terms.Points < state.Jobs.NegotiationPointsFor(c) && term switch
        {
            2 => terms.ExpensesShare(state.Tunes) < 1,
            3 => terms.HeatShare(state.Tunes) > 0,
            _ => true,
        };

    /// <summary>What a term's points buy: the fee's rise, the salvage points in all, the share of the costs paid, the heat
    /// spared. The costs are estimated from the latest sorties.</summary>
    public static string TermText(CareerState state, Contract c, Negotiation terms, int term) => string.Format(
        CultureInfo.InvariantCulture,
        "{0} {1}: {2}",
        TermWords[term],
        Term(terms, term),
        term switch
        {
            0 => "+" + Money(terms.FeeOf(c.Fee, state.Tunes) - c.Fee),
            1 => Lines.Format("career_contracts.salvage_points", state.Tunes.SalvagePoints(c.Threat, terms.Salvage)),
            2 => state.Jobs.SortieCosts is { Count: > 0 } costs
                ? Lines.Format("career_contracts.of_the_costs_about", terms.ExpensesShare(state.Tunes) * 100, Money((int)Math.Round(costs.Average() * terms.ExpensesShare(state.Tunes))))
                : Lines.Format("career_contracts.of_the_costs_paid", terms.ExpensesShare(state.Tunes) * 100),
            _ => Lines.Format("career_contracts.less_heat", (1 - terms.HeatShare(state.Tunes)) * 100),
        });

    /// <summary>The one weather the board names for a contract: the kind laid over its sky, else its world's weather variant, null
    /// for neither. Light cloud and the authored sky name nothing of their own.</summary>
    public static string? WeatherLabel(ContractModifiers m) =>
        m.Overlay switch
        {
            Mech3.Generated.BiomeProfile.WeatherKind.Clear => Lines.Text("career_contracts.weather_clear"),
            Mech3.Generated.BiomeProfile.WeatherKind.Medium => Lines.Text("career_contracts.weather_medium"),
            Mech3.Generated.BiomeProfile.WeatherKind.Heavy => Lines.Text("career_contracts.weather_heavy"),
            Mech3.Generated.BiomeProfile.WeatherKind.Rain => Lines.Text("career_contracts.weather_rain"),
            Mech3.Generated.BiomeProfile.WeatherKind.Storm => Lines.Text("career_contracts.weather_storm"),
            Mech3.Generated.BiomeProfile.WeatherKind.Sandstorm => Lines.Text("career_contracts.weather_sandstorm"),
            _ => m.Weather?.Label,
        };

    /// <summary>The <see cref="WeatherLabel"/> where it is a known threat, one naming rain, a storm or a sandstorm; else null.</summary>
    public static string? WeatherThreat(ContractModifiers m) =>
        WeatherLabel(m) is { } label && new[] { "career_contracts.weather_rain", "career_contracts.weather_storm", "career_contracts.weather_sandstorm" }
            .Any(b => label.Contains(Lines.Text(b), StringComparison.Ordinal)) ? label : null;

    // What the employer's tier did to the offer, the fee shown and the points counted already: the most skulls it hires for. Then a trusted one's support.
    private static IEnumerable<string> StandingTerms(CareerState state, Contract c)
    {
        var t = state.Tunes;
        int tier = state.Standing.TierOf(c.Sponsor, t);
        var terms = new List<string>();
        bool commission = !c.Tip && c.ChainSteps == 0 && !c.Order;
        if (t.Contracts.StandingFeeFactors[tier] != 1.0 && commission)
        {
            terms.Add(Lines.Format("career_contracts.fee_x", t.Contracts.StandingFeeFactors[tier]));
        }

        if (t.Contracts.StandingNegotiationPoints[tier] is var points and not 0)
        {
            terms.Add(Math.Abs(points) == 1 ? Lines.Format("career_contracts.one_point", points) : Lines.Format("career_contracts.points", points));
        }

        if (commission && tier > Standing.Neutral && t.Contracts.CommissionThreats is { } bands)
        {
            terms.Add(Lines.Format("career_contracts.up_to_skulls", bands[tier].Max));
        }

        if (terms.Count > 0)
        {
            yield return Lines.Format("career_contracts.standing_terms", string.Join(", ", terms));
        }

        if (state.Marque.Breaks(c))
        {
            yield return state.Service.Patron != null ? Lines.Text("career_contracts.ends_the_service") : Lines.Text("career_contracts.ends_the_letter");
        }
        else if (c.EmployerFaction != null && c.EmployerFaction == state.Service.Patron && !c.Tip)
        {
            yield return Lines.Format("career_contracts.service_flown", state.Service.Flown, state.Tunes.Heat.ServiceSorties);
        }
        else if (state.Marque.Hunts(c.TargetFaction))
        {
            yield return c.Tip ? Lines.Format("career_contracts.letter_bounty_court", Money(state.Marque.PlaneBounty), state.Marque.CourtShare(c) * 100)
                : Lines.Format("career_contracts.letter_bounty", Money(state.Marque.PlaneBounty));
        }

        if (c.Support)
        {
            yield return Lines.Text("career_contracts.a_support_flight_joins");
        }
    }

    // A contract's weather and night, or its rolled dawn or dusk, as a terms line's tail.
    private static string Sky(CareerState state, Contract c, CareerWeather weather)
    {
        var m = Modifiers(state, c, weather);
        return (WeatherLabel(m) is { } w ? "; " + w : string.Empty) + (m.Night || m.Time is Mech3.Generated.BiomeProfile.SkyTime.Night ? Lines.Text("career_contracts.night_clause")
            : m.Time is Mech3.Generated.BiomeProfile.SkyTime.Dawn ? Lines.Text("career_contracts.dawn_clause")
            : m.Time is Mech3.Generated.BiomeProfile.SkyTime.Dusk ? Lines.Text("career_contracts.dusk_clause")
            : string.Empty);
    }

    /// <summary>A job's head: its title, its threat in skulls and its fee, empty for a raid's.</summary>
    internal readonly record struct ContractHead(string Title, int Threat, string Fee)
    {
        /// <summary>The head's words without its threat, which only the skulls show.</summary>
        public string Words => Fee.Length == 0 ? Title : Title + "  " + Fee;
    }
}
