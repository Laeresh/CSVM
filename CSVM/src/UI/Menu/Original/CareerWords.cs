using System;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The words every career page shares, engine-free: money, an enum as words and the status tag's text.
/// It also holds a table row's tab-separated cells and the refusals a greyed row names. Each page's content class
/// builds its texts from these, and <see cref="CareerChrome"/> draws them on the scrapbook.
/// </summary>
internal static class CareerWords
{
    // The refusals a page names for its greyed rows.
    internal const string DeckFull = "The hangar deck is full";
    internal const string NoFlier = "No other plane could fly";
    internal const string NoCash = "Not enough cash";
    internal const string QueuedCells = "In the mechanic's queue";
    internal const string NoMechanic = "No mechanic aboard";
    internal const string QuartersFull = "The crew quarters are full";

    /// <summary>An amount in dollars with thousands grouped, a minus before the sign.</summary>
    internal static string Money(int amount) =>
        string.Format(CultureInfo.InvariantCulture, amount < 0 ? "-${0:N0}" : "${0:N0}", Math.Abs((long)amount));

    /// <summary>An enum value as words: DebtPayment reads "Debt payment".</summary>
    internal static string Words(Enum category) => string.Concat((category ?? throw new ArgumentNullException(nameof(category))).ToString()
        .Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    /// <summary>A buy's refusal when cash does not cover price.</summary>
    internal static string? Short(CareerState state, int price) => state.Ledger.CanAfford(price) ? null : NoCash;

    /// <summary>A market or sale row's cells: the count (none for a plane), the name and the price.</summary>
    internal static string Cells(int? count, string name, int price) =>
        string.Join('\t', count?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, name, Money(price));

    /// <summary>The status tag's text: the day and week, then the cash, or on a finished career that it is over.</summary>
    internal static string Status(CareerState state, int day) =>
        string.Format(CultureInfo.InvariantCulture, "Day {0}, week {1}    {2}", day, (day / CareerTunes.DaysPerWeek) + 1,
            state.Finished ? CareerFeature.Over : "Cash " + Money(state.Ledger.Cash));
}
