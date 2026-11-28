using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the career's ledger shows, pure over the career's state: its entries, newest first, and this week's money in
/// and out, whole and by kind. The ledger page, <see cref="CareerLedgerPage"/>, and the logbook's
/// <see cref="CareerLedgerSpread"/> lay them out.
/// </summary>
internal static class CareerLedgerContent
{
    // The entries the left page lists.
    private const int ListedEntries = 14;

    /// <summary>The latest entries, newest first: the day, the category and the cash, or the debt it moved.</summary>
    public static List<string> Recent(CareerState state) =>
        Entries(state).Take(ListedEntries).Select(e => e.Head + "  " + e.Amount).ToList();

    /// <summary>Every entry, newest first: its day and category, the cash or the debt it moved, and whether it cost the gang.</summary>
    public static List<(string Head, string Amount, bool Cost)> Entries(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Ledger.Entries.Reverse().Select(e => (string.Format(CultureInfo.InvariantCulture, "day {0}  {1}", e.Day, Words(e.Category)),
            Amount(e.Cash, e.Debt), Cost(e.Cash, e.Debt))).ToList();
    }

    /// <summary>This week's two lines: the cash in, then the cash out.</summary>
    public static (string In, string Out) Week(CareerState state)
    {
        var week = ThisWeek(state);
        return ("In " + Money(week.Where(e => e.Cash > 0).Sum(e => e.Cash)), "Out " + Money(-week.Where(e => e.Cash < 0).Sum(e => e.Cash)));
    }

    /// <summary>This week's entries totalled by category: money in first, then money out, then debt moved with no cash.
    /// Each keeps its first entry's order, and a category whose entries cancel out is left off.</summary>
    public static List<(string Kind, string Amount, bool Cost)> WeekByKind(CareerState state) =>
        ThisWeek(state).GroupBy(e => e.Category)
            .Select(g => (Kind: g.Key, Cash: g.Sum(e => e.Cash), Debt: g.Sum(e => e.Debt)))
            .Where(t => t.Cash != 0 || t.Debt != 0)
            .OrderBy(t => t.Cash > 0 ? 0 : t.Cash < 0 ? 1 : 2)
            .Select(t => (Words(t.Kind), Amount(t.Cash, t.Debt), Cost(t.Cash, t.Debt))).ToList();

    private static List<LedgerEntry> ThisWeek(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        int weekStart = state.Week * CareerTunes.DaysPerWeek;
        return state.Ledger.Entries.Where(e => e.Day >= weekStart).ToList();
    }

    // A bill charged with no cash left writes a $0 line before its arrears, which read "debt $0" otherwise.
    private static string Amount(int cash, int debt) => cash != 0 || debt == 0 ? Money(cash) : "debt " + Money(debt);

    // Cash paid out, or debt added with none paid.
    private static bool Cost(int cash, int debt) => cash < 0 || (cash == 0 && debt > 0);
}
