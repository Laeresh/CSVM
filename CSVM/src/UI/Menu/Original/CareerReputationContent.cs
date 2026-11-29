using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The words of the career's Reputation page, reached from the ledger. They are heat and fame, the standing
/// with every faction met, and the rivals with their aces. Pure over the state; <see cref="CareerStandingSpread"/>
/// lays them out as its tables' rows (count, name and last cell, tab-separated).
/// </summary>
internal static class CareerReputationContent
{
    internal static readonly string[] TierWords = { "hated", "disliked", "neutral", "liked", "trusted" };

    // What each heat threshold sets loose, lowest first.
    private static readonly (int Line, string What)[] HeatSteps =
    {
        (Heat.FeeLine, "the law's fee at lawful ports"),
        (Heat.HuntersLine, "bounty hunters"),
        (Heat.ClosedLine, "lawful ports closed, a region hunted"),
        (Heat.HuntLine, "the hunt"),
    };

    /// <summary>Heat and fame, the next threshold's meaning, and the hunted region while there is one.</summary>
    public static List<string> HeatLines(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var lines = new List<string>
        {
            string.Format(CultureInfo.InvariantCulture, "Heat {0} of {1}, fame {2}", state.Notoriety.Heat, Heat.Max, state.Notoriety.Fame),
            Array.Find(HeatSteps, h => state.Notoriety.Heat < h.Line) is { What: not null } next
                ? string.Format(CultureInfo.InvariantCulture, "At {0}: {1}", next.Line, next.What)
                : "The hunt is on",
        };
        if (state.Notoriety.HuntedRegion is { } region)
        {
            lines.Add("Hunted region: " + CareerWords.Words(region));
        }

        return lines;
    }

    /// <summary>The factions the gang has met: a standing off 0, or named on an offer or the taken contract.
    /// The best standing first.</summary>
    public static List<string> Met(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var named = state.Voyage.Board.Offers.Cast<Contract?>().Append(state.Jobs.ActiveContract)
            .SelectMany(c => new[] { c?.EmployerFaction, c?.TargetFaction });
        return state.Standing.All.Keys.Concat(named).OfType<string>().Distinct(StringComparer.Ordinal)
            .OrderByDescending(state.Standing.Of).ThenBy(Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>A standing row: the standing, the faction's name and its tier.</summary>
    public static string Cells(CareerState state, string faction)
    {
        ArgumentNullException.ThrowIfNull(state);
        int standing = state.Standing.Of(faction);
        return string.Join('\t', standing.ToString("+0;-0;0", CultureInfo.InvariantCulture), Name(faction),
            TierWords[Standing.Tier(standing, state.Tunes)]);
    }

    /// <summary>A standing row's tag: the faction, its kind and ports, and what its tier gives, which the
    /// row does not say. A tier's factor of 1 is left out.</summary>
    public static string[] Tip(CareerState state, string faction)
    {
        ArgumentNullException.ThrowIfNull(state);
        var t = state.Tunes;
        int standing = state.Standing.Of(faction), tier = Standing.Tier(standing, t);
        var ports = CareerPorts.All.Where(p => p.Nation == faction).ToList();
        bool closes = ports.Any(p => !p.Lawless);
        string kind = Factions.Shipped.Of(faction) is { } known ? CareerWords.Words(known.Kind) : "Unknown";
        var lines = new List<string> { Name(faction), kind + (ports.Count > 0 ? ": " + string.Join(", ", ports.Select(p => p.Name)) : string.Empty) };
        int before = lines.Count;
        if (t.StandingFeeFactors[tier] != 1.0)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Its offers pay x{0:0.##}", t.StandingFeeFactors[tier]));
        }

        if (t.StandingNegotiationPoints[tier] is var points and not 0)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "{0:+0;-0} negotiation point{1}", points, Math.Abs(points) == 1 ? string.Empty : "s"));
        }

        if (ports.Count > 0 && t.StandingPriceFactors[tier] != 1.0)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Prices x{0:0.##} at its ports", t.StandingPriceFactors[tier]));
        }

        if (ports.Count > 0 && t.StandingStockFactors[tier] != 1.0)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Stock x{0:0.##} at its ports", t.StandingStockFactors[tier]));
        }

        if (tier == Standing.Trusted)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Richer offers, {0:0} % with support", t.SupportFlightChance * 100));
        }

        if (closes && standing < t.MooringRefusedBelow)
        {
            lines.Add("Its ports refuse a mooring");
        }

        if (lines.Count == before)
        {
            lines.Add("Its terms and prices as offered");
        }

        // The next step either way that the tier's own lines do not already say.
        if (closes && standing >= t.MooringRefusedBelow && tier < Standing.Neutral)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Below {0} its ports refuse a mooring", t.MooringRefusedBelow));
        }
        else if (tier == Standing.Trusted - 1)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "From {0}: support flights", t.StandingTierFloors[^1]));
        }

        return lines.ToArray();
    }

    /// <summary>The rivals' table rows. Each gang has a line of its name and home region, then one of its strength
    /// and grudge. Its aces follow, the leader first, as cells: the rank, the name, the airframe and the state.</summary>
    public static List<string> RivalRows(CareerState state, Func<int, string> airframe)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(airframe);
        return state.Rivals.All.SelectMany(r => Gang(state, r, airframe)).ToList();
    }

    /// <summary>One rival's lines of <see cref="RivalRows"/>: its name and home, its strength and grudge, then its aces' cells.</summary>
    public static List<string> Gang(CareerState state, Rival rival, Func<int, string> airframe)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(rival);
        ArgumentNullException.ThrowIfNull(airframe);
        var rows = new List<string>
        {
            Name(rival.Faction).ToUpperInvariant() + ", " + CareerWords.Words(rival.Home),
            string.Format(CultureInfo.InvariantCulture, "Strength {0}, grudge {1}", rival.Strength, rival.Grudge),
        };
        foreach (var ace in state.Rivals.Aces.Where(a => a.Gang == rival.Faction).OrderByDescending(a => a.Leader))
        {
            rows.Add(string.Join('\t', ace.Leader ? "Ldr" : "Lt", ace.Name, airframe(ace.Airframe), AceState(ace, state.Week)));
        }

        return rows;
    }

    /// <summary>The factions the logbook's Standing spread gauges. Those met come first in <see cref="Met"/>'s order,
    /// so a met faction's index is its place there. The rival gangs not met yet follow.</summary>
    public static List<string> Gauged(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Met(state).Concat(state.Rivals.All.Select(r => r.Faction)).Distinct(StringComparer.Ordinal).ToList();
    }

    // An ace's state. An away ace's week is counted from 1, as the status tag counts it.
    private static string AceState(RosterAce ace, int week) => ace.State switch
    {
        Session.Career.AceState.Captive => "captive",
        Session.Career.AceState.Dead => "dead",
        Session.Career.AceState.Defected => "defected",
        _ when week < ace.ReturnsOnWeek => string.Format(CultureInfo.InvariantCulture, "away wk {0}", ace.ReturnsOnWeek + 1),
        _ => "active",
    };

    private static string Name(string faction) => Factions.Shipped.Of(faction)?.Name ?? faction;
}
