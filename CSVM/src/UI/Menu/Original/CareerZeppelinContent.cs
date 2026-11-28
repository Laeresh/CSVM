using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the port's zeppelin page shows, pure over the career's state. That is the modules' upgrade rows and
/// the wrecked cells' repairs, each with its refusal, action and tag, and the lines under them. The port page,
/// <see cref="CareerPortPage"/>, keys the rows and draws them as a table.
/// </summary>
internal static class CareerZeppelinContent
{
    /// <summary>The zeppelin page's rows, each with its refusal (null when live), what a press does and its tag.
    /// A module's row (<c>Module</c> set) reads its level, its name, the shipyard's days and the price, a dash at the
    /// top level. Wrecked cells add their two repairs, the yard's then the shop's (<c>InShop</c>).</summary>
    public static List<(ZeppelinModule? Module, bool InShop, string Text, string? Why, Func<bool> Act, string[] Tip)> Rows(CareerFeature career, CareerState state)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        var rows = new List<(ZeppelinModule? Module, bool InShop, string Text, string? Why, Func<bool> Act, string[] Tip)>();
        foreach (var module in Enum.GetValues<ZeppelinModule>())
        {
            int level = state.Zeppelin.Level(module);
            var (cost, days) = state.Zeppelin.UpgradeQuote(module);
            string? refusal = state.Zeppelin.UpgradeRefusal(module);
            bool top = level >= Zeppelin.MaxLevel;
            string text = string.Join('\t', level.ToString(CultureInfo.InvariantCulture), Words(module),
                top ? "-" : days.ToString(CultureInfo.InvariantCulture), top ? "-" : Money(cost));
            rows.Add((module, false, text, refusal, () => career.Upgrade(module), ModuleTip(state, module)));
        }

        if (!state.Zeppelin.GasCellsWrecked)
        {
            return rows;
        }

        var tunes = state.Tunes;
        string? yard = state.Zeppelin.GasCellsRepairRefusal();
        rows.Add((null, false, string.Join('\t', string.Empty, "Repair at yard", tunes.GasCellsRepairDays.ToString(CultureInfo.InvariantCulture),
            Money(tunes.GasCellsRepairCost)), yard, career.RepairGasCells,
            new[] { "Repair at yard", "The shipyard mends the wrecked cells.", "The yard takes no other work meanwhile." }));

        // QueueGasCells names no refusal, so the row reads its three here.
        string? queue = state.Workshop.Shop.Any(j => j.Plane == Workshop.GasCellsJob) ? QueuedCells
            : state.Zeppelin.Work is { Repair: true } ? "The shipyard is mending them"
            : !state.Hands.MechanicAboard ? NoMechanic
            : null;
        int shopCost = (int)Math.Round(tunes.GasCellsRepairCost * tunes.InHouseRepairShare, MidpointRounding.AwayFromZero);
        rows.Add((null, true, string.Join('\t', string.Empty, "Repair in shop",
            string.Format(CultureInfo.InvariantCulture, "{0} h", tunes.GasCellsShopHours), Money(shopCost)), queue, career.QueueGasCells,
            new[] { "Repair in shop", "A mechanic mends the wrecked cells in", "the work queue, at in-house prices.", "It needs a mechanic aboard." }));
        return rows;
    }

    /// <summary>The lines under the rows: the cells' state, the yard's work, the hangar deck's and quarters' caps
    /// against the counts, and the weekly upkeep.</summary>
    public static List<string> Lines(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var zeppelin = state.Zeppelin;
        var lines = new List<string> { zeppelin.GasCellsWrecked ? "Gas cells wrecked, travel at half speed" : "Gas cells sound" };
        if (zeppelin.Work is { } work)
        {
            lines.Add(work.Repair
                ? string.Format(CultureInfo.InvariantCulture, "Yard: gas cells mended in {0} day(s)", work.DaysLeft)
                : string.Format(CultureInfo.InvariantCulture, "Yard: {0} to level {1} in {2} day(s)", Words(work.Module), zeppelin.Level(work.Module) + 1, work.DaysLeft));
        }

        lines.Add(string.Format(CultureInfo.InvariantCulture, "Planes {0} of {1} on the hangar deck", state.Planes.Count, state.Zeppelin.HangarDeckCap));
        lines.Add(string.Format(CultureInfo.InvariantCulture, "Crew {0} of {1} in the quarters", state.Hands.Crew.Count, state.Zeppelin.CrewQuartersCap));
        lines.Add("Weekly upkeep " + Money(state.Zeppelin.WeeklyUpkeep));
        return lines;
    }

    // A zeppelin module's tag: its name, what it does with what it needs, and what the next level
    // changes in numbers. The row beside it already shows the level, days, price and refusal.
    private static string[] ModuleTip(CareerState state, ZeppelinModule module)
    {
        var t = state.Tunes;
        int now = state.Zeppelin.Level(module), next = now + 1;
        string Factor(IReadOnlyList<double> row) =>
            string.Format(CultureInfo.InvariantCulture, "x{0:0.##} to x{1:0.##}", CareerTunes.AtLevel(row, now), CareerTunes.AtLevel(row, next));
        string Count(IReadOnlyList<int> row, string what)
        {
            int a = CareerTunes.AtLevel(row, now), b = CareerTunes.AtLevel(row, next);
            return string.Format(CultureInfo.InvariantCulture, "+{0} {1}{2} ({3} to {4})", b - a, what, b - a == 1 ? string.Empty : "s", a, b);
        }

        string Reveal(int n) => n >= CareerTunes.RevealAll ? "every hidden item" : string.Format(CultureInfo.InvariantCulture, "{0} hidden item{1}", n, n == 1 ? string.Empty : "s");
        var (about, change) = module switch
        {
            ZeppelinModule.HangarDeck => (new[] { "Berths the gang's planes. A full deck", "refuses a bought or salvaged airframe." },
                Count(t.HangarDeckCaps, "plane")),
            ZeppelinModule.MachineShop => (new[] { "Multiplies the mechanics' work hours", "a day. It needs a mechanic aboard." },
                "Mechanics' hours " + Factor(t.MachineShopFactors)),
            ZeppelinModule.CrewQuarters => (new[] { "Crew bunks, the captain's included.", "Each level past 1 lifts payday morale." },
                Count(t.CrewQuartersCaps, "bunk") + string.Format(CultureInfo.InvariantCulture, "|+{0} morale a payday", t.MoralePerQuartersLevel)),
            ZeppelinModule.GunDeck => (new[] { "The broadside in a base defence.", "A gunner aims it; skill cuts scatter." },
                "Broadside fire " + Factor(t.GunDeckFactors)),
            ZeppelinModule.GasCells => (new[] { "Gas bag strength in a base defence.", "Wrecked cells halve the travel speed." },
                CareerTunes.AtLevel(t.GasCellsSealRates, next) > CareerTunes.AtLevel(t.GasCellsSealRates, now)
                    ? string.Format(CultureInfo.InvariantCulture, "Gas bags self-seal {0:0} hp a second", CareerTunes.AtLevel(t.GasCellsSealRates, next))
                    : "Gas bags' hp " + Factor(t.GasCellsHullFactors)),
            ZeppelinModule.Engines => (new[] { "Shorter trips, more fuel burnt a day.", "A navigator aboard cuts the days more." },
                "Trip days " + Factor(t.EngineDaysFactors) + "|Fuel a day " + Factor(t.EngineFuelFactors)),
            ZeppelinModule.RadioRoom => (new[]
            {
                "Negotiation points on every contract.",
                string.Format(CultureInfo.InvariantCulture, "Hidden items need a skill {0}+ operator.", t.RadioOperatorFullSkill),
            }, Count(t.RadioRoomNegotiationPoints, "negotiation point") + "|Reveals "
                + Reveal(CareerTunes.AtLevel(t.RadioRoomReveals, next))),
            ZeppelinModule.CargoHold => (new[] { "Holds captured crates; crates past it", "sell at once, for less." },
                Count(t.CargoHoldCaps, "crate")),
            _ => (new[] { "Holds captives for ransom; the rest", "are released." }, Count(t.BrigCaps, "captive")),
        };
        var lines = new List<string> { Words(module) };
        lines.AddRange(about);
        if (now < Zeppelin.MaxLevel)
        {
            lines.Add("Next level:");
            lines.AddRange(change.Split('|'));
            lines.Add(string.Format(CultureInfo.InvariantCulture, "+{0} upkeep a week", Money(t.UpkeepPerModuleLevel)));
        }

        return lines.ToArray();
    }
}
