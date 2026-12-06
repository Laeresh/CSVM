using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using static System.FormattableString;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The words of the career's Reputation page, reached from the ledger. They are heat and fame, the standing
/// with every faction met, and the rivals with their aces. Pure over the state; <see cref="CareerStandingSpread"/>
/// lays them out as its tables' rows (count, name and last cell, tab-separated).
/// </summary>
internal static class CareerReputationContent
{
    internal static readonly string[] TierWords = { "hated", "disliked", "neutral", "liked", "trusted" };

    /// <summary>The factions the gang has met: a standing off 0, or named on an offer or the taken contract.
    /// The best standing first.</summary>
    public static List<string> Met(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var named = state.Voyage.Board.Offers.Cast<Contract?>().Append(state.Jobs.ActiveContract)
            .SelectMany(c => new[] { c?.EmployerFaction, c?.TargetFaction });
        return state.Standing.All.Keys.Concat(named).OfType<string>().Distinct(StringComparer.Ordinal)
            .OrderByDescending(state.Standing.Of).ThenBy(Factions.NameOf, StringComparer.Ordinal).ToList();
    }

    /// <summary>A standing row: the standing, the faction's name and its tier.</summary>
    public static string Cells(CareerState state, string faction)
    {
        ArgumentNullException.ThrowIfNull(state);
        int standing = state.Standing.Of(faction);
        return string.Join('\t', standing.ToString("+0;-0;0", CultureInfo.InvariantCulture), Factions.NameOf(faction),
            TierWords[Standing.Tier(standing, state.Tunes)]);
    }

    /// <summary>The lines under a standing's gauge (F71), alike for every tier. They give the faction's kind and ports and
    /// its tier's figures. Then come the next tier up and down, each with its floor and what changes.</summary>
    public static string[] Facts(CareerState state, string faction)
    {
        ArgumentNullException.ThrowIfNull(state);
        var t = state.Tunes;
        int standing = state.Standing.Of(faction), tier = Standing.Tier(standing, t);
        var ports = CareerPorts.All.Where(p => p.Nation == faction).ToList();
        bool closes = ports.Any(p => !p.Lawless), refused = closes && standing < t.MooringRefusedBelow;
        string kind = Factions.Shipped.Of(faction) is { } known ? CareerWords.Words(known.Kind) : "Unknown";
        var lines = new List<string> { kind + (ports.Count > 0 ? ": " + string.Join(", ", ports.Select(p => p.Name)) : string.Empty) };
        var gives = Gives(t, tier, ports.Count > 0);
        lines.Add(char.ToUpperInvariant(TierWords[tier][0]) + TierWords[tier][1..] + ": " + gives[0] + ", " + gives[1]);
        if (ports.Count > 0)
        {
            lines.Add("Its ports: " + gives[2] + ", " + gives[3] + (refused ? ", no mooring" : string.Empty));
        }

        if (tier == Standing.Trusted)
        {
            lines.Add(Invariant($"Support flights on {t.SupportFlightChance * 100:0} % of its offers"));
        }

        if (tier < Standing.Trusted)
        {
            lines.Add(Step(Invariant($"At {t.StandingTierFloors[tier]:+0;-0;0} "), tier + 1));
        }

        if (tier > 0)
        {
            lines.Add(Step(Invariant($"Below {t.StandingTierFloors[tier - 1]:+0;-0;0} "), tier - 1));
        }

        // The mooring floor sits inside the disliked tier, so neither step says it.
        if (closes && !refused && tier < Standing.Neutral)
        {
            lines.Add(Invariant($"Below {t.MooringRefusedBelow} its ports refuse a mooring"));
        }

        return lines.ToArray();

        // A step to tier `to`: its word and what differs from this tier's figures.
        string Step(string at, int to)
        {
            var changes = Gives(t, to, ports.Count > 0).Except(gives).ToList();
            if (tier == Standing.Trusted)
            {
                changes.Add("no support flights");
            }

            return at + TierWords[to] + ": " + string.Join(", ", changes.DefaultIfEmpty("the same"));
        }
    }

    /// <summary>One rival's lines: its name and home region, then its strength, grudge and ally. Its aces follow, the leader
    /// first, as cells: the rank, the name, the airframe and the state.</summary>
    public static List<string> Gang(CareerState state, Rival rival, Func<int, string> airframe)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(rival);
        ArgumentNullException.ThrowIfNull(airframe);
        var rows = new List<string>
        {
            Factions.NameOf(rival.Faction).ToUpperInvariant() + ", " + CareerWords.Words(rival.Home),
            string.Format(CultureInfo.InvariantCulture, "Strength {0}, grudge {1}", state.Rivals.StrengthOf(rival, state.Tunes), rival.Grudge)
                + (rival.Ally is { } ally ? ", allied with " + Factions.NameOf(ally) : string.Empty),
        };
        foreach (var ace in state.Rivals.RosterOf(rival.Faction).OrderByDescending(a => a.Leader))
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

    // What a tier gives, as phrases: the offers' pay, the negotiation points, with ports the prices and stock, and the
    // trusted tier's support flights.
    private static List<string> Gives(CareerTunes t, int tier, bool ports)
    {
        var gives = new List<string>
        {
            Invariant($"offers pay x{t.StandingFeeFactors[tier]:0.##}"),
            Invariant($"negotiation {t.StandingNegotiationPoints[tier]:+0;-0;+0}"),
        };
        if (ports)
        {
            gives.Add(Invariant($"prices x{t.StandingPriceFactors[tier]:0.##}"));
            gives.Add(Invariant($"stock x{t.StandingStockFactors[tier]:0.##}"));
        }

        if (tier == Standing.Trusted)
        {
            gives.Add("support flights");
        }

        return gives;
    }
}
