using System;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The words every career page shares, engine-free: money, an enum as words and the stock's names.
/// It also holds a table row's tab-separated cells and the refusals a greyed row names. Each page's content class
/// builds its texts from these, and the logbook's pages draw them.
/// </summary>
internal static class CareerWords
{
    // The refusals a page names for its greyed rows.
    internal static string DeckFull => Lines.Text("career.the_hangar_deck_is");
    internal static string NoFlier => Lines.Text("career.no_other_plane_could");
    internal static string NoCash => Lines.Text("career.not_enough_cash");
    internal static string QueuedCells => Lines.Text("career.in_the_mechanics_queue");
    internal static string NoMechanic => Lines.Text("career.no_mechanic_aboard");
    internal static string QuartersFull => Lines.Text("career.the_crew_quarters_are");

    /// <summary>The AI pilot's nine stats in <see cref="Mech3.Files.AiSkillVector"/>'s order: the career's skill, the name, and what a
    /// higher rating does. Three stats have no career skill.</summary>
    internal static (PilotSkill? Skill, string Name, string Tip)[] PilotStats => new (PilotSkill?, string, string)[]
    {
        (null, Lines.Text("career_crew.dare_devil"), Lines.Text("career_crew.dare_devil_tip")),
        (PilotSkill.NaturalTouch, Lines.Text("career_crew.natural_touch"), Lines.Text("career_crew.natural_touch_tip")),
        (PilotSkill.SixthSense, Lines.Text("career_crew.sixth_sense"), Lines.Text("career_crew.sixth_sense_tip")),
        (PilotSkill.DeadEye, Lines.Text("career_crew.dead_eye"), Lines.Text("career_crew.dead_eye_tip")),
        (PilotSkill.QuickDraw, Lines.Text("career_crew.quick_draw"), Lines.Text("career_crew.quick_draw_tip")),
        (PilotSkill.SteadyHand, Lines.Text("career_crew.steady_hand"), Lines.Text("career_crew.steady_hand_tip")),
        (null, Lines.Text("career_crew.stun_recovery"), Lines.Text("career_crew.stun_recovery_tip")),
        (null, Lines.Text("career_crew.talker"), Lines.Text("career_crew.talker_tip")),
        (PilotSkill.Constitution, Lines.Text("career_crew.constitution"), Lines.Text("career_crew.constitution_tip")),
    };

    // The engine sizes' words.
    private static string[] EngineSizes => new[] { Lines.Text("career.light"), Lines.Text("career.medium"), Lines.Text("career.heavy") };

    /// <summary>An amount in dollars with thousands grouped, a minus before the sign.</summary>
    internal static string Money(int amount) =>
        string.Format(CultureInfo.InvariantCulture, amount < 0 ? "-${0:N0}" : "${0:N0}", Math.Abs((long)amount));

    /// <summary>A count of days with its word: "1 day", "3 days".</summary>
    internal static string Days(int days) => Lines.Format(days == 1 ? "career.one_day" : "career.days", days);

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
        guns.Damaged ? Lines.Format("career.gun_name_damaged", HangarEconomy.Calibre(guns.Calibre))
            : Lines.Format("career.gun_name", HangarEconomy.Calibre(guns.Calibre));

    /// <summary>An engine by its size, its tier among the three and the nitrous the upper three ids add.</summary>
    internal static string EngineName(EngineStock engine)
    {
        string size = EngineSizes.ElementAtOrDefault(engine.Size) ?? "?";
        int tier = (engine.Id % 3) + 1;
        return (engine.Id >= 3, engine.Damaged) switch
        {
            (true, true) => Lines.Format("career.engine_name_nitrous_damaged", size, tier),
            (true, false) => Lines.Format("career.engine_name_nitrous", size, tier),
            (false, true) => Lines.Format("career.engine_name_damaged", size, tier),
            _ => Lines.Format("career.engine_name", size, tier),
        };
    }

    /// <summary><see cref="EngineName"/> without the word engine, its size capitalised: "Medium 2".</summary>
    internal static string ShortEngineName(EngineStock engine)
    {
        string size = EngineSizes.ElementAtOrDefault(engine.Size) is { } word ? char.ToUpperInvariant(word[0]) + word[1..] : "?";
        int tier = (engine.Id % 3) + 1;
        return (engine.Id >= 3, engine.Damaged) switch
        {
            (true, true) => Lines.Format("career.engine_short_nitrous_damaged", size, tier),
            (true, false) => Lines.Format("career.engine_short_nitrous", size, tier),
            (false, true) => Lines.Format("career.engine_short_damaged", size, tier),
            _ => $"{size} {tier}",
        };
    }

    /// <summary>A line of rounds by its calibre and its kind's label in <paramref name="career"/>'s stock.</summary>
    internal static string RoundsName(CareerFeature career, AmmoLine line) =>
        string.Format(CultureInfo.InvariantCulture, ".{0} {1}", (line.Calibre + 3) * 10, career.AmmoLabel(line.Kind));
}
