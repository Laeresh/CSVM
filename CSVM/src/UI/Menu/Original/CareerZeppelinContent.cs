using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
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
        rows.Add((null, false, string.Join('\t', string.Empty, Utils.Lines.Text("career_zeppelin.repair_at_yard"), tunes.Travel.GasCellsRepairDays.ToString(CultureInfo.InvariantCulture),
            Money(tunes.GasCellsRepairCost)), yard, career.RepairGasCells,
            new[] { Utils.Lines.Text("career_zeppelin.repair_at_yard") }));

        // QueueGasCells names no refusal, so the row reads its three here.
        string? queue = state.Workshop.Shop.Any(j => j.Plane == Workshop.GasCellsJob) ? QueuedCells
            : state.Zeppelin.Work is { Repair: true } ? Utils.Lines.Text("career_zeppelin.the_shipyard_is_mending")
            : !state.Hands.MechanicAboard ? NoMechanic
            : null;
        int shopCost = (int)Math.Round(tunes.GasCellsRepairCost * tunes.InHouseRepairShare, MidpointRounding.AwayFromZero);
        rows.Add((null, true, string.Join('\t', string.Empty, Utils.Lines.Text("career_zeppelin.repair_in_shop"),
            Utils.Lines.Format("career.hours", tunes.GasCellsShopHours), Money(shopCost)), queue, career.QueueGasCells,
            new[] { Utils.Lines.Text("career_zeppelin.repair_in_shop") }));
        return rows;
    }

    /// <summary>The hull's row under the modules: its class's name and size class.</summary>
    public static string HullRow(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        string name = state.Zeppelin.Class;
        return string.Join('\t', string.Empty, Utils.Lines.Format("career_zeppelin.hull_row", Title(name), Session.World.ZeppelinCatalogue.Shipped.Classes[name].SizeClass), string.Empty);
    }

    /// <summary>The shipyard's classes of the week (<see cref="Zeppelin.ClassesOnOffer"/>), then the strafe wires, each with its refusal
    /// and what a press does. A row's cells are its name (a class's with its size class), then its price, or the wires' Owned.</summary>
    public static List<(string Text, string? Why, Func<bool> Act)> ClassRows(CareerFeature career, CareerState state)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        var classes = Session.World.ZeppelinCatalogue.Shipped.Classes;
        string owned = Utils.Lines.Text("career_zeppelin.owned");
        return state.Zeppelin.ClassesOnOffer.Select(name => (
            string.Join('\t', string.Empty, Utils.Lines.Format("career_zeppelin.class_row", Title(name), classes[name].SizeClass),
                Money(state.Zeppelin.ClassPrice(name))),
            state.Zeppelin.ClassRefusal(name),
            (Func<bool>)(() => career.BuyZeppelinClass(name))))
            .Append((string.Join('\t', string.Empty, Utils.Lines.Text("career_zeppelin.wires_row"), state.Zeppelin.Wires ? owned : Money(state.Tunes.Travel.ZeppelinWiresPrice)),
                state.Zeppelin.WiresRefusal(), () => career.BuyZeppelinWires())).ToList();
    }

    /// <summary>The livery's row under the hull's: the name of the faction whose livery the hull wears. Where the class has
    /// more than one paint job for it, the worn one's name follows.</summary>
    public static string LiveryRow(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        string name = CargoHull.Wearing(state.Zeppelin.Livery).Name;
        return string.Join('\t', string.Empty, PaintOf(state) is { } paint
            ? Utils.Lines.Format("career_zeppelin.livery_paint_row", name, paint) : Utils.Lines.Format("career_zeppelin.livery_row", name), string.Empty);
    }

    /// <summary>The liveries in <see cref="Zeppelin.Liveries"/>' order, each with what a press does. A row's cells are the
    /// faction's name, then Worn for the hull's own, with its paint job where the class has more than one. A press on the worn
    /// row steps to the next paint job.</summary>
    public static List<(string Text, Func<bool> Act)> LiveryRows(CareerFeature career, CareerState state)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        var jobs = state.Zeppelin.PaintJobs;
        string worn = PaintOf(state) is { } paint ? Utils.Lines.Format("career_zeppelin.worn_paint", paint) : Utils.Lines.Text("career_zeppelin.worn");
        string? next = jobs.Count > 1 ? jobs[(jobs.ToList().IndexOf(Worn(state)!) + 1) % jobs.Count] : null;
        return Zeppelin.Liveries.Select(f => (
            string.Join('\t', string.Empty, f.Name, f.Id == state.Zeppelin.Livery ? worn : string.Empty),
            (Func<bool>)(() => f.Id == state.Zeppelin.Livery && next != null ? career.PickZeppelinPaint(next) : career.PickZeppelinLivery(f.Id)))).ToList();
    }

    /// <summary>The logo's row at the hull row's end; the page draws the worn one's tile in it.</summary>
    public static string LogoRow() => string.Join('\t', string.Empty, Utils.Lines.Text("career_zeppelin.logo_row"), string.Empty);

    /// <summary>The row over the logos that gives the hull its livery's own, Worn while it wears that.</summary>
    public static string OwnLogoRow(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return string.Join('\t', string.Empty, Utils.Lines.Text("career_zeppelin.logo_own"),
            state.Zeppelin is { LogoDecal: null, LogoPicture: null } ? Utils.Lines.Text("career_zeppelin.worn") : string.Empty);
    }

    /// <summary>The logo the hull wears: a stock decal, or the own picture over it. Null where its livery has none.</summary>
    public static (int Decal, byte[]? Own)? LogoWorn(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var ship = state.Zeppelin;
        int decal = ship.LogoDecal ?? CargoHull.Livery(CargoHull.Wearing(ship.Livery), HangarPaintTables.Default)?.Logo ?? -1;
        return ship.LogoPicture == null && decal is < 0 or >= HangarPaintTables.DecalCount ? null : (decal, ship.LogoPicture);
    }

    /// <summary>The hull's logo as an item of the decals' list (<see cref="UI.Hangar.DecalFolder.ItemOf"/>), -1 for its livery's own.</summary>
    public static int LogoItem(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return UI.Hangar.DecalFolder.Current.ItemOf(state.Zeppelin.LogoDecal ?? -1, state.Zeppelin.LogoPicture);
    }

    /// <summary>The lines under the rows: the cells' state, the yard's work, the hangar deck's and quarters' caps
    /// against the counts, the upkeep and the rations.</summary>
    public static List<string> Lines(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var zeppelin = state.Zeppelin;
        var lines = new List<string> { zeppelin.GasCellsWrecked ? Utils.Lines.Text("career_zeppelin.gas_cells_wrecked_travel") : Utils.Lines.Text("career_zeppelin.gas_cells_sound") };
        if (zeppelin.Work is { } work)
        {
            lines.Add(work.Repair
                ? Utils.Lines.Format("career_zeppelin.yard_gas_cells_mended", CareerWords.Days(work.DaysLeft))
                : Utils.Lines.Format("career_zeppelin.yard_to_level_in", Words(work.Module), zeppelin.Level(work.Module) + 1, CareerWords.Days(work.DaysLeft)));
        }

        lines.Add(Utils.Lines.Format("career_zeppelin.planes_and_crew", state.Planes.Count, state.Zeppelin.HangarDeckCap, state.Hands.Crew.Count, state.Zeppelin.CrewQuartersCap));
        lines.Add(Utils.Lines.Format("career_zeppelin.weekly_upkeep", Money(state.Zeppelin.WeeklyUpkeep), Money(state.PlaneUpkeep)));
        lines.Add(Utils.Lines.Format("career_zeppelin.rations_aboard", state.Hands.RationsAboard, state.Hands.Crew.Count));
        return lines;
    }

    // A class's name as the shipyard writes it, its file's name capitalised.
    // A class file's name joins its words with underscores (san_jacinto).
    internal static string Title(string name) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.Replace('_', ' '));

    // The paint job the gang's hull wears, as the hull's build picks it, or null where its kind has one.
    private static string? Worn(CareerState state) =>
        state.Zeppelin.PaintJobs.Count == 0 ? null
        : CargoHull.PaintJob(Session.World.ZeppelinCatalogue.Shipped.Classes[state.Zeppelin.Class], CargoHull.Wearing(state.Zeppelin.Livery), string.Empty, state.Zeppelin.Paint, seeded: false).Name;

    // The worn paint job's label as the row writes it, or its name where the class gives none.
    private static string? PaintOf(CareerState state) => Worn(state) is { } name
        ? Session.World.ZeppelinCatalogue.Shipped.Classes[state.Zeppelin.Class].PaintJobs.GetValueOrDefault(CargoHull.KindOf(CargoHull.Wearing(state.Zeppelin.Livery)))
            ?.FirstOrDefault(j => j.Name == name)?.Label ?? Title(name)
        : null;

    // A zeppelin module's tag: its name, what it does with what it needs, and what the next level
    // changes in numbers. The row beside it already shows the level, days, price and refusal.
    private static string[] ModuleTip(CareerState state, ZeppelinModule module)
    {
        var t = state.Tunes;
        int now = state.Zeppelin.Level(module), next = now + 1;

        // The tunes' rows are written for the base class, so these three read the gang's class's.
        var levels = Enumerable.Range(1, Zeppelin.MaxLevel).ToList();
        var deck = levels.Select(state.Zeppelin.HangarDeckCapAt).ToArray();
        var hold = levels.Select(state.Zeppelin.CargoHoldCapAt).ToArray();
        var days = levels.Select(state.Zeppelin.EngineDaysFactorAt).ToArray();
        string Factor(IReadOnlyList<double> row) =>
            Utils.Lines.Format("career_zeppelin.factor_change", CareerTunes.AtLevel(row, now), CareerTunes.AtLevel(row, next));
        string Count(IReadOnlyList<int> row, string one, string many)
        {
            int a = CareerTunes.AtLevel(row, now), b = CareerTunes.AtLevel(row, next);
            return Utils.Lines.Format(b - a == 1 ? one : many, b - a, a, b);
        }

        string Reveal(int n) => n >= CareerTunes.RevealAll ? Utils.Lines.Text("career_zeppelin.reveals_every_hidden_item")
            : n == 1 ? Utils.Lines.Text("career_zeppelin.reveals_1_hidden_item") : Utils.Lines.Format("career_zeppelin.reveals_hidden_items", n);
        var (about, change) = module switch
        {
            ZeppelinModule.HangarDeck => (Array.Empty<string>(), new[] { Count(deck, "career_zeppelin.next_plane", "career_zeppelin.next_planes") }),
            ZeppelinModule.MachineShop => (new[] { Utils.Lines.Text("career_zeppelin.lathes_and_benches_for"), Utils.Lines.Text("career_zeppelin.no_mechanic_aboard_no") },
                new[] { Utils.Lines.Format("career_zeppelin.mechanics_hours", Factor(t.MachineShopFactors)) }),
            ZeppelinModule.CrewQuarters => (new[] { Utils.Lines.Text("career_zeppelin.bunks_for_the_crew"), Utils.Lines.Text("career_zeppelin.better_berths_sweeter_paydays") },
                new[] { Count(t.Travel.CrewQuartersCaps, "career_zeppelin.next_bunk", "career_zeppelin.next_bunks"), Utils.Lines.Format("career_zeppelin.morale_a_payday", t.MoralePerQuartersLevel) }),
            ZeppelinModule.GunDeck => (new[] { Utils.Lines.Text("career_zeppelin.the_turrets_that_greet"), Utils.Lines.Text("career_zeppelin.a_sharp_gunner_keeps") },
                new[] { Utils.Lines.Format("career_zeppelin.turret_fire", Factor(t.Travel.GunDeckFactors)) }),
            ZeppelinModule.GasCells => (new[] { Utils.Lines.Text("career_zeppelin.what_keeps_her_aloft"), Utils.Lines.Text("career_zeppelin.shot_up_cells_and") },
                new[]
                {
                    CareerTunes.AtLevel(t.Travel.GasCellsSealRates, next) > CareerTunes.AtLevel(t.Travel.GasCellsSealRates, now)
                        ? Utils.Lines.Format("career_zeppelin.gas_bags_self_seal", CareerTunes.AtLevel(t.Travel.GasCellsSealRates, next))
                        : Utils.Lines.Format("career_zeppelin.gas_bags_hp", Factor(t.Travel.GasCellsHullFactors)),
                }),
            ZeppelinModule.Engines => (new[] { Utils.Lines.Text("career_zeppelin.faster_passage_thirstier_engines"), Utils.Lines.Text("career_zeppelin.a_good_navigator_shaves") },
                new[] { Utils.Lines.Format("career_zeppelin.trip_days", Factor(days)), Utils.Lines.Format("career_zeppelin.fuel_a_day", Factor(t.Travel.EngineFuelFactors)) }),
            ZeppelinModule.RadioRoom => (new[]
            {
                Utils.Lines.Text("career_zeppelin.listening_in_pays_a"),
                Utils.Lines.Text("career_zeppelin.at_every_bargain"),
                Utils.Lines.Format("career_zeppelin.hidden_cargo_needs_an", t.RadioOperatorFullSkill),
            }, new[] { Count(t.Travel.RadioRoomNegotiationPoints, "career_zeppelin.next_point", "career_zeppelin.next_points"), Reveal(CareerTunes.AtLevel(t.RadioRoomReveals, next)) }),
            ZeppelinModule.CargoHold => (new[] { Utils.Lines.Text("career_zeppelin.room_for_the_plunder"), Utils.Lines.Text("career_zeppelin.goes_to_the_first") },
                new[] { Count(hold, "career_zeppelin.next_crate", "career_zeppelin.next_crates") }),
            _ => (new[] { Utils.Lines.Text("career_zeppelin.cells_for_prisoners_worth"), Utils.Lines.Text("career_zeppelin.the_rest_are_set") }, new[] { Count(t.Travel.BrigCaps, "career_zeppelin.next_captive", "career_zeppelin.next_captives") }),
        };
        var lines = new List<string> { Words(module) };
        lines.AddRange(about);
        if (now < Zeppelin.MaxLevel)
        {
            lines.Add(Utils.Lines.Text("career_zeppelin.next_level"));
            lines.AddRange(change);
            lines.Add(Utils.Lines.Format("career_zeppelin.upkeep_a_week", Money(t.Travel.UpkeepPerModuleLevel)));
        }

        return lines.ToArray();
    }
}
