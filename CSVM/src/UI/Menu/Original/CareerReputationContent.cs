using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The words of the career's Reputation page, reached from the ledger. They are heat and fame, the standing
/// with every faction met, and the rivals with their aces. Pure over the state; <see cref="CareerStandingSpread"/>
/// lays them out as its tables' rows (count, name and last cell, tab-separated).
/// </summary>
internal static class CareerReputationContent
{
    /// <summary>How many alliance records <see cref="Pacts"/> gives a gang, so every gang's block on STANDING stays short.</summary>
    public const int PactsShown = 5;

    internal static string[] TierWords => new[] { Lines.Text("career.hated"), Lines.Text("career.disliked"), Lines.Text("career.neutral"), Lines.Text("career.liked"), Lines.Text("career.trusted"), Lines.Text("career.honoured") };

    /// <summary>The factions the gang has met: a standing off 0, or named on an offer or the taken contract, or a broker in port.
    /// The best standing first.</summary>
    public static List<string> Met(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var named = state.Voyage.Board.Offers.Cast<Contract?>().Append(state.Jobs.ActiveContract)
            .SelectMany(c => new[] { c?.EmployerFaction, c?.TargetFaction });
        return state.Standing.All.Keys.Concat(named).Concat(state.Broker.At(state.Voyage.Moored).Select(b => b.Id)).OfType<string>().Distinct(StringComparer.Ordinal)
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

    /// <summary>What a faction is, as the Standing spread names it beside its standing: Nation, Corporation and so on (G88).</summary>
    public static string Kind(string faction) => Factions.Shipped.Of(faction) is { } known ? CareerWords.Words(known.Kind) : Lines.Text("career.unknown");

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
            rival.Ally is { } ally
                ? Lines.Format("career.strength_grudge_allied_with", state.Rivals.StrengthOf(rival, state.Tunes), rival.Grudge, Factions.NameOf(ally))
                : Lines.Format("career.strength_grudge", state.Rivals.StrengthOf(rival, state.Tunes), rival.Grudge),
        };
        foreach (var ace in state.Rivals.RosterOf(rival.Faction).OrderByDescending(a => a.Leader))
        {
            rows.Add(string.Join('\t', ace.Leader ? Lines.Text("career.ldr") : Lines.Text("career.lt"), ace.Name, airframe(ace.Airframe), AceState(ace, state.Week)));
        }

        return rows;
    }

    /// <summary>The newest <see cref="PactsShown"/> alliance records naming <paramref name="faction"/>, newest first:
    /// "Day 28: allied with Black Hats, Shelter". A record saved without its kind names none.</summary>
    public static List<string> Pacts(CareerState state, string faction)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Rivals.News.Where(n => n.Gang == faction || n.Ally == faction).Reverse().Take(PactsShown)
            .Select(n =>
            {
                string who = Factions.NameOf(n.Gang == faction ? n.Ally : n.Gang);
                who = n.Pact is { } kind ? string.Concat(who, ", ", CareerWords.Words(kind)) : who;
                return n.Formed ? Lines.Format("career.day_allied_with", n.Day, who)
                    : Lines.Format("career.day_broke_with", n.Day, who);
            }).ToList();
    }

    /// <summary>How many lines <see cref="Pacts"/> gives <paramref name="faction"/>, without writing them.</summary>
    public static int PactCount(CareerState state, string faction) =>
        Math.Min(PactsShown, state.Rivals.News.Count(n => n.Gang == faction || n.Ally == faction));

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
        Session.Career.AceState.Captive => Lines.Text("career.captive"),
        Session.Career.AceState.Dead => Lines.Text("career.dead"),
        Session.Career.AceState.Defected => Lines.Text("career.defected"),
        _ when week < ace.ReturnsOnWeek => Lines.Format("career.away_wk", ace.ReturnsOnWeek + 1),
        _ => Lines.Text("career.active"),
    };
}
