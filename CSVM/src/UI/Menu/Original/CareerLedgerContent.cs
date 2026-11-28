using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the career's ledger shows, pure over the career's state: the latest entries, newest first, and
/// this week's money in and out. The ledger page, <see cref="CareerLedgerPage"/>, lays them out.
/// </summary>
internal static class CareerLedgerContent
{
    // The entries the left page lists.
    private const int ListedEntries = 14;

    /// <summary>The latest entries, newest first: the day, the category and the cash, or the debt it moved.</summary>
    public static List<string> Recent(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Ledger.Entries.Reverse().Take(ListedEntries).Select(e => string.Format(CultureInfo.InvariantCulture, "day {0}  {1}  {2}",
            e.Day, Words(e.Category), e.Cash != 0 ? Money(e.Cash) : "debt " + Money(e.Debt))).ToList();
    }

    /// <summary>This week's two lines: the cash in, then the cash out.</summary>
    public static (string In, string Out) Week(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        int weekStart = state.Week * CareerTunes.DaysPerWeek;
        var week = state.Ledger.Entries.Where(e => e.Day >= weekStart).ToList();
        return ("In " + Money(week.Where(e => e.Cash > 0).Sum(e => e.Cash)), "Out " + Money(-week.Where(e => e.Cash < 0).Sum(e => e.Cash)));
    }
}
