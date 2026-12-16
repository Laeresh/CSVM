using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the career's hangar shows, pure over the career's state. That is each plane's lines, which of its
/// queue rows are live, the mechanics' hours and the hold's stock, which its own page lists. The hangar page, <see cref="CareerHangarPage"/>,
/// lays them out and acts on them.
/// </summary>
internal static class CareerHangarContent
{
    /// <summary>Whether QUEUE ALL is live: a plane <see cref="Workshop.CanQueueRepair"/> takes.</summary>
    public static bool CanQueueAll(CareerState state) => Enumerable.Range(0, state.Planes.Count).Any(state.Workshop.CanQueueRepair);

    /// <summary>Whether plane <paramref name="index"/>'s UP and FIRST are live: in the shop, not at its head.</summary>
    public static bool CanMoveUp(CareerState state, int index) =>
        state.Workshop.Shop.Count > 0 && state.Planes[index].InShop && state.Workshop.Shop[0].Plane != state.Planes[index].Build.Name;

    /// <summary>QUEUE or DROP on plane <paramref name="index"/>: its repair into the work queue, or out of it.</summary>
    public static bool ToggleQueue(CareerFeature career, CareerState state, int index) =>
        state.Workshop.QueuedForRepair(index) ? career.UnqueueRepair(index) : career.QueueRepair(index);

    /// <summary>Plane <paramref name="index"/>'s state in two lines, its armour and parts then the queue's quote. Beside
    /// its queue row stands its place in the queue, or why a plane needing repair cannot join it.</summary>
    public static (string State, string Repair, string Shop) PlaneText(CareerState state, int index)
    {
        ArgumentNullException.ThrowIfNull(state);
        var plane = state.Planes[index];
        int armour = Enum.GetValues<ArmourZone>().Sum(plane.ZoneArmour);
        int capacity = Enum.GetValues<ArmourZone>().Sum(plane.ZoneCapacity);
        var (cost, hours) = state.Workshop.ShopQuote(index);
        bool guns = plane.Build.Guns.Any(g => !g.IsEmpty), engine = plane.Build.Engine != CustomPlaneDef.EngineNone;
        string parts = plane.DamagedParts == PlaneParts.None
            ? (guns, engine) switch
            {
                (true, true) => Lines.Text("career_refit.guns_and_engine_sound"),
                (true, false) => Lines.Text("career_refit.guns_sound_no_engine"),
                (false, true) => Lines.Text("career_refit.engine_sound_no_guns"),
                _ => Lines.Text("career_refit.no_guns_no_engine"),
            }
            : Lines.Format("career_refit.damaged_parts", plane.DamagedParts.ToString().Replace("Gun", "gun ", StringComparison.Ordinal).Replace("Engine", "engine", StringComparison.Ordinal));
        string repair = plane.NeedsRepair
            ? Lines.Format("career_refit.repair_cost_hours", Money(cost), hours)
            : Lines.Text("career_refit.nothing_to_repair_note");
        int place = state.Workshop.Shop.Select(j => j.Plane).ToList().IndexOf(plane.Build.Name);
        string shop = place >= 0
            ? Lines.Format("career_refit.shop_place", place + 1, state.Workshop.ShopHoursLeft(index), state.Workshop.Shop[place].Repair ? Money(cost) : Lines.Text("career_refit.refit"))
            : plane.NeedsRepair ? state.Workshop.QueueRepairRefusal(index) ?? string.Empty
            : string.Empty;
        return (Lines.Format("career_refit.armour_state", armour, capacity, parts), repair, shop);
    }

    /// <summary>Plane <paramref name="index"/>'s damage and its work in one line. It names each zone that lost armour and
    /// each damaged part, then the repair's hours and price (<see cref="Workshop.ShopQuote"/>) and a queued refit's hours.</summary>
    public static string DamageLine(CareerState state, int index)
    {
        ArgumentNullException.ThrowIfNull(state);
        var plane = state.Planes[index];
        var damage = Damage(plane);
        var (cost, hours) = state.Workshop.ShopQuote(index);
        int refit = state.Workshop.Shop.FirstOrDefault(j => j.Plane == plane.Build.Name).Refit;
        var work = new List<string>();
        if (plane.NeedsRepair)
        {
            work.Add(Lines.Format("career_refit.repair_hours_cost", hours, Money(cost)));
        }

        if (refit > 0)
        {
            work.Add(Lines.Format("career_refit.refit_hours", refit));
        }

        return string.Concat(DamageWords(damage), "; ", work.Count == 0 ? Lines.Text("career_refit.no_work") : work.Count == 1 ? work[0] : Lines.Format("career_refit.work_both", work[0], work[1]), ".");
    }

    /// <summary><paramref name="plane"/>'s damage and the hangar's quote to mend it (<see cref="Workshop.ShopQuote(PlaneInstance)"/>),
    /// the gang's, a found plane or one on offer.</summary>
    public static string ConditionLine(CareerState state, PlaneInstance plane)
    {
        ArgumentNullException.ThrowIfNull(state);
        var damage = Damage(plane);
        int cost = state.Workshop.ShopQuote(plane).Cost;
        return string.Concat(DamageWords(damage), "; ", cost > 0 ? Lines.Format("career_refit.repair_quote", Money(cost)) : Lines.Text("career_refit.no_repair_owed"), ".");
    }

    /// <summary>The queue as numbered job tickets in work order, from <see cref="Workshop.WorkOrders"/>.</summary>
    public static List<Ticket> Tickets(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var names = state.Planes.Select(p => p.Build.Name).ToList();
        return state.Workshop.WorkOrders().Select((order, n) => new Ticket(
            n + 1,
            names.IndexOf(order.Job.Plane),
            order.Job.Plane,
            JobWord(order.Job),
            order.DoneDay is { } day ? Lines.Format("career_refit.h_done_day", order.HoursLeft, day) : Lines.Format("career.hours", order.HoursLeft)))
            .ToList();
    }

    /// <summary>The planes whose repair is not queued, each with its quote and why it cannot join; null when none.</summary>
    public static string? NotQueued(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var idle = Enumerable.Range(0, state.Planes.Count).Where(i => state.Planes[i].NeedsRepair && !state.Workshop.QueuedForRepair(i)).Select(i =>
        {
            var (cost, hours) = state.Workshop.ShopQuote(i);
            string quote = Lines.Format("career_refit.plane_repair_quote", state.Planes[i].Build.Name, hours, Money(cost));
            return state.Workshop.QueueRepairRefusal(i) is { } refusal ? string.Concat(quote, " (", refusal.ToLowerInvariant(), ")") : quote;
        }).ToList();
        return idle.Count == 0 ? null : Lines.Format("career_refit.not_queued", string.Join("; ", idle));
    }

    /// <summary>The queue's hours a day moored here, short, for the tickets' heading.</summary>
    public static string RateLine(CareerState state) =>
        Lines.Format("career_refit.h_a_day_moored", state.Workshop.ShopHoursPerDay);

    /// <summary>A plane's weekly <paramref name="upkeep"/>.</summary>
    public static string UpkeepLine(int upkeep) => Lines.Format("career_refit.upkeep_a_week", Money(upkeep));

    /// <summary>The hangar deck's heading: the planes on it against its places.</summary>
    public static string DeckHeading(CareerState state) =>
        Lines.Format("career_refit.hangar_deck_of", state.Planes.Count, state.Zeppelin.HangarDeckCap);

    /// <summary>Plane <paramref name="index"/>'s condition report: its zones' armour, then its engine, its guns with a
    /// damaged one marked, and its hardpoints.</summary>
    public static List<string> FitLines(CareerState state, int index) => FitLines((state ?? throw new ArgumentNullException(nameof(state))).Planes[index]);

    /// <summary><paramref name="plane"/>'s condition report, as <see cref="FitLines(CareerState, int)"/> gives a gang plane's.</summary>
    public static List<string> FitLines(PlaneInstance plane)
    {
        ArgumentNullException.ThrowIfNull(plane);
        var build = plane.Build;
        var guns = Enumerable.Range(0, build.Guns.Length).Select(s => GunWords(plane, s)).OfType<string>().ToList();
        return new List<string>
        {
            Lines.Format("career_refit.armour_nose_tail", ZoneWords(plane, ArmourZone.Nose), ZoneWords(plane, ArmourZone.Tail)),
            Lines.Format("career_refit.wings_left_right", ZoneWords(plane, ArmourZone.LeftWing), ZoneWords(plane, ArmourZone.RightWing)),
            EngineWords(plane),
            guns.Count == 0 ? Lines.Text("career_refit.no_guns") : Lines.Format("career_refit.guns", string.Join("; ", guns)),
            Lines.Format("career_refit.hardpoints_left_right", build.LeftHardpoints, build.RightHardpoints),
        };
    }

    /// <summary>A zone's armour against its capacity, as the condition report writes it: "3/5".</summary>
    public static string ZoneWords(PlaneInstance plane, ArmourZone zone) =>
        string.Format(CultureInfo.InvariantCulture, "{0}/{1}", plane.ZoneArmour(zone), plane.ZoneCapacity(zone));

    /// <summary>The engine as the condition report names it, or "No engine".</summary>
    public static string EngineWords(PlaneInstance plane)
    {
        ArgumentNullException.ThrowIfNull(plane);
        var build = plane.Build;
        return build.Engine == CustomPlaneDef.EngineNone
            ? Lines.Text("career_refit.no_engine")
            : Lines.Format("career_refit.engine_line", EngineName(EngineStock.Of(build.Airframe, build.Engine, plane.DamagedParts.HasFlag(PlaneParts.Engine))));
    }

    /// <summary>Gun slot <paramref name="slot"/>'s gun as the condition report names it, or null for an empty slot.</summary>
    public static string? GunWords(PlaneInstance plane, int slot)
    {
        ArgumentNullException.ThrowIfNull(plane);
        var gun = plane.Build.Guns[slot];
        return gun.Calibre is { } calibre
            ? GunName(new GunStock(calibre, plane.DamagedParts.HasFlag(PlaneInstance.GunPart(slot)))) is var name && gun.Twin ? Lines.Format("career_refit.twin_gun_item", name) : name
            : null;
    }

    /// <summary><see cref="EngineWords"/> short enough for one line of the blueprint's parts list: "Engine: Medium 2".</summary>
    public static string ShortEngineWords(PlaneInstance plane)
    {
        ArgumentNullException.ThrowIfNull(plane);
        var build = plane.Build;
        return build.Engine == CustomPlaneDef.EngineNone
            ? Lines.Text("career_refit.no_engine")
            : Lines.Format("career_refit.engine_line", ShortEngineName(EngineStock.Of(build.Airframe, build.Engine, plane.DamagedParts.HasFlag(PlaneParts.Engine))));
    }

    /// <summary><see cref="GunWords"/> short enough for one line of the blueprint's parts list: "Twin .50", or "No gun".</summary>
    public static string ShortGunWords(PlaneInstance plane, int slot)
    {
        ArgumentNullException.ThrowIfNull(plane);
        var gun = plane.Build.Guns[slot];
        return gun.Calibre is { } calibre
            ? (gun.Twin, plane.DamagedParts.HasFlag(PlaneInstance.GunPart(slot))) switch
            {
                (true, true) => Lines.Format("career_refit.twin_calibre_damaged", HangarEconomy.Calibre(calibre)),
                (true, false) => Lines.Format("career_refit.twin_calibre", HangarEconomy.Calibre(calibre)),
                (false, true) => Lines.Format("career_refit.single_calibre_damaged", HangarEconomy.Calibre(calibre)),
                _ => Lines.Format("career_refit.single_calibre", HangarEconomy.Calibre(calibre)),
            }
            : Lines.Text("career_refit.no_gun");
    }

    /// <summary>The hold's stock by kind, each kind's heading over its names and counts. The four kinds always come in
    /// order: the rounds, the rockets, the guns and the engines.</summary>
    public static List<(string Heading, List<(string Name, int Count)> Stock)> HoldStock(CareerFeature career, CareerState state)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        var hold = state.Hold;
        return new List<(string Heading, List<(string Name, int Count)> Stock)>
        {
            (Lines.Text("career_refit.rounds"), hold.Rounds.Select(p => (RoundsName(career, p.Key), p.Value)).ToList()),
            (Lines.Text("career_refit.rockets"), hold.Rockets.Select(p => (career.RocketLabel(p.Key), p.Value)).ToList()),
            (Lines.Text("career_refit.guns_caps"), hold.Guns.Select(p => (GunName(p.Key), p.Value)).ToList()),
            (Lines.Text("career_refit.engines"), hold.Engines.Select(p => (EngineName(p.Key), p.Value)).ToList()),
        };
    }

    /// <summary>The treasures aboard by name and worth, the dearest first: those to sell, or the <paramref name="kept"/> ones
    /// the captain refused a buyer, which are the collection. One an event asks for now is still to sell.</summary>
    public static List<(string Name, int Value)> Treasures(CareerState state, bool kept)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Spoils.Treasures.Where((t, i) => kept == (t.AskedOn != null && state.Jobs.PendingEvent?.Treasure != i))
            .OrderByDescending(t => t.Value).Select(t => (char.ToUpperInvariant(t.Name[0]) + t.Name[1..], t.Value)).ToList();
    }

    private static string DamageWords(List<string> damage) => damage.Count == 0 ? Lines.Text("career_refit.nothing_damaged") : Lines.Format("career_refit.damaged", string.Join(", ", damage));

    // Each zone that lost armour and each damaged part, by name.
    private static List<string> Damage(PlaneInstance plane) =>
        Enum.GetValues<ArmourZone>().Where(z => plane.ZoneDamage(z) > 0).Select(z => Lines.Format("career_refit.zone_armour", Words(z).ToLowerInvariant()))
            .Concat(Enumerable.Range(0, CustomPlaneDef.GunSlots).Where(s => plane.DamagedParts.HasFlag(PlaneInstance.GunPart(s)))
                .Select(s => Lines.Format("career_refit.gun_part", (s + 1).ToString(CultureInfo.InvariantCulture))))
            .Concat(plane.DamagedParts.HasFlag(PlaneParts.Engine) ? new[] { Lines.Text("career_refit.engine_part") } : Array.Empty<string>())
            .ToList();

    // A plane has one work order, its repair's fixes then its refit's hours (Workshop.AddRefit), so one ticket says both.
    private static string JobWord(ShopJob job) =>
        job.Plane == Workshop.GasCellsJob || (job.Repair && job.Refit == 0) ? Lines.Text("career_refit.repair") : job.Repair ? Lines.Text("career_refit.repair_and_refit") : Lines.Text("career_refit.refit");

    /// <summary>One job ticket: its number, the plane it works (-1 for the gas cells), its name and job, and its hours
    /// with the done day.</summary>
    internal readonly record struct Ticket(int Number, int Plane, string Name, string Job, string Hours);
}
