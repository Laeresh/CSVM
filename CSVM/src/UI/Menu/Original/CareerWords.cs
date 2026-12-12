using System;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The words every career page shares, engine-free: money, an enum as words and the stock's names.
/// It also holds a table row's tab-separated cells and the refusals a greyed row names. Each page's content class
/// builds its texts from these, and the logbook's pages draw them.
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

    /// <summary>The AI pilot's nine stats in <see cref="Mech3.AiSkillVector"/>'s order: the name, and what a higher rating does.</summary>
    internal static readonly (string Name, string Tip)[] PilotStats =
    {
        ("Dare devil", "Flies through danger zones more often"),
        ("Natural touch", "Flies harder maneuvers"),
        ("Sixth sense", "Less often stunned when a target evades"),
        ("Dead eye", "Aims closer to the target"),
        ("Quick draw", "Shoots from wider angles and fires rockets more often"),
        ("Steady hand", "Breaks off less often when hit"),
        ("Stun recovery", "Recovers sooner after being stunned"),
        ("Talker", "Speaks more often on the radio"),
        ("Constitution", "Bails out more often when shot down"),
    };

    // The engine sizes' words.
    private static readonly string[] EngineSizes = { "light", "medium", "heavy" };

    /// <summary>An amount in dollars with thousands grouped, a minus before the sign.</summary>
    internal static string Money(int amount) =>
        string.Format(CultureInfo.InvariantCulture, amount < 0 ? "-${0:N0}" : "${0:N0}", Math.Abs((long)amount));

    /// <summary>A count of days with its word: "1 day", "3 days".</summary>
    internal static string Days(int days) => string.Format(CultureInfo.InvariantCulture, days == 1 ? "{0} day" : "{0} days", days);

    /// <summary>An enum value as words: DebtPayment reads "Debt payment".</summary>
    internal static string Words(Enum category) => string.Concat((category ?? throw new ArgumentNullException(nameof(category))).ToString()
        .Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    /// <summary>A pilot's traits as words, comma-separated: RivalAce reads "Rival ace". Empty for none.</summary>
    internal static string TraitWords(PilotTraits traits) =>
        string.Join(", ", Enum.GetValues<PilotTraits>().Where(t => t != PilotTraits.None && traits.HasFlag(t)).Select(t => Words(t)));

    /// <summary>A buy's refusal when cash does not cover price.</summary>
    internal static string? Short(CareerState state, int price) => state.Ledger.CanAfford(price) ? null : NoCash;

    /// <summary>A market or sale row's cells: the count (none for a plane), the name and the price.</summary>
    internal static string Cells(int? count, string name, int price) =>
        string.Join('\t', count?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, name, Money(price));

    /// <summary>A table line's cells as <see cref="Cells"/>, its count <paramref name="units"/> rounds or rockets as packages of
    /// <paramref name="per"/> (<see cref="Packages"/>).</summary>
    internal static string PackageCells(int units, int per, string name, int price) => string.Join('\t', Packages(units, per), name, Money(price));

    /// <summary><paramref name="units"/> rounds or rockets as packages of <paramref name="per"/>: whole ones bare, a part-package
    /// to one decimal, never rounded up to a whole one ("1.4", "0.1", "3").</summary>
    internal static string Packages(int units, int per)
    {
        if (per <= 0 || units % per == 0)
        {
            return (per <= 0 ? units : units / per).ToString(CultureInfo.InvariantCulture);
        }

        double tenths = Math.Max(1, Math.Floor(10.0 * units / per));
        return (tenths / 10).ToString("0.0", CultureInfo.InvariantCulture);
    }

    /// <summary>A gun stock by its calibre, marked when damaged.</summary>
    internal static string GunName(GunStock guns) =>
        string.Format(CultureInfo.InvariantCulture, ".{0} gun{1}", HangarEconomy.Calibre(guns.Calibre), guns.Damaged ? ", damaged" : string.Empty);

    /// <summary>An engine by its size, its tier among the three and the nitrous the upper three ids add.</summary>
    internal static string EngineName(EngineStock engine) => string.Format(
        CultureInfo.InvariantCulture, "{0} engine {1}{2}{3}", EngineSizes.ElementAtOrDefault(engine.Size) ?? "?", (engine.Id % 3) + 1,
        engine.Id >= 3 ? " nitrous" : string.Empty, engine.Damaged ? ", damaged" : string.Empty);

    /// <summary>A line of rounds by its calibre and its kind's label in <paramref name="career"/>'s stock.</summary>
    internal static string RoundsName(CareerFeature career, AmmoLine line) =>
        string.Format(CultureInfo.InvariantCulture, ".{0} {1}", (line.Calibre + 3) * 10, career.AmmoLabel(line.Kind));
}
