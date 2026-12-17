using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Session.Career;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the career's ledger shows, pure over the career's state: its entries, newest first, and this week's money in
/// and out, whole and by kind. The logbook's
/// <see cref="CareerLedgerSpread"/> lay them out.
/// </summary>
internal static class CareerLedgerContent
{
    /// <summary>Every day's entries summed by category, newest first: the day and category, the cash or the debt they moved,
    /// and whether they cost the gang. A day's categories keep their latest entry's order.</summary>
    public static List<(string Head, string Amount, bool Cost)> Entries(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Ledger.Entries.Reverse().GroupBy(e => (e.Day, e.Category))
            .Select(g => (Lines.Format("career.ledger_day", g.Key.Day, Words(g.Key.Category)),
                Amount(g.Sum(e => e.Cash), g.Sum(e => e.Debt)), Cost(g.Sum(e => e.Cash), g.Sum(e => e.Debt)))).ToList();
    }

    /// <summary>This week's two lines: the cash in, then the cash out.</summary>
    public static (string In, string Out) Week(CareerState state)
    {
        var week = ThisWeek(state);
        return (Lines.Format("career.in", Money(week.Where(e => e.Cash > 0).Sum(e => e.Cash))), Lines.Format("career.out", Money(-week.Where(e => e.Cash < 0).Sum(e => e.Cash))));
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
    private static string Amount(int cash, int debt) => cash != 0 || debt == 0 ? Money(cash) : Lines.Format("career.debt_note", Money(debt));

    // Cash paid out, or debt added with none paid.
    private static bool Cost(int cash, int debt) => cash < 0 || (cash == 0 && debt > 0);
}
