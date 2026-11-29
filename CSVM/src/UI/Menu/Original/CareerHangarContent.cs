using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the career's hangar shows, pure over the career's state. That is each plane's lines, which of its
/// queue rows are live, the mechanics' hours and the hold's stock. The hangar page, <see cref="CareerHangarPage"/>,
/// lays them out and acts on them.
/// </summary>
internal static class CareerHangarContent
{
    // The hold's lines the right page lists under the mechanics' line.
    private const int ListedStock = 13;

    /// <summary>Whether QUEUE ALL is live: a plane <see cref="Workshop.CanQueueRepair"/> takes.</summary>
    public static bool CanQueueAll(CareerState state) => Enumerable.Range(0, state.Planes.Count).Any(state.Workshop.CanQueueRepair);

    /// <summary>Whether plane <paramref name="index"/>'s QUEUE row is live: queued (it reads DROP) or able to join.</summary>
    public static bool QueueLive(CareerState state, int index) => state.Workshop.QueuedForRepair(index) || state.Workshop.CanQueueRepair(index);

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
                (true, true) => "guns and engine sound",
                (true, false) => "guns sound, no engine",
                (false, true) => "engine sound, no guns",
                _ => "no guns, no engine",
            }
            : "damaged: " + plane.DamagedParts.ToString().Replace("Gun", "gun ", StringComparison.Ordinal).Replace("Engine", "engine", StringComparison.Ordinal);
        string repair = plane.NeedsRepair
            ? string.Format(CultureInfo.InvariantCulture, "repair {0}, {1} h", Money(cost), hours)
            : "nothing to repair";
        int place = state.Workshop.Shop.Select(j => j.Plane).ToList().IndexOf(plane.Build.Name);
        string shop = place >= 0
            ? string.Format(CultureInfo.InvariantCulture, "no. {0}, {1} h, {2}", place + 1, state.Workshop.ShopHoursLeft(index), state.Workshop.Shop[place].Repair ? Money(cost) : "refit")
            : plane.NeedsRepair ? state.Workshop.QueueRepairRefusal(index) ?? string.Empty
            : string.Empty;
        return (string.Format(CultureInfo.InvariantCulture, "armour {0}/{1}, {2}", armour, capacity, parts), repair, shop);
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
            work.Add(string.Format(CultureInfo.InvariantCulture, "repair {0} h, {1}", hours, Money(cost)));
        }

        if (refit > 0)
        {
            work.Add(string.Format(CultureInfo.InvariantCulture, "refit {0} h", refit));
        }

        return (damage.Count == 0 ? "Nothing damaged" : "Damaged: " + string.Join(", ", damage)) + "; "
            + (work.Count == 0 ? "no work" : string.Join(" and ", work)) + ".";
    }

    /// <summary><paramref name="plane"/>'s damage and the hangar's quote to mend it (<see cref="Workshop.ShopQuote(PlaneInstance)"/>),
    /// the gang's, a found plane or one on offer.</summary>
    public static string ConditionLine(CareerState state, PlaneInstance plane)
    {
        ArgumentNullException.ThrowIfNull(state);
        var damage = Damage(plane);
        int cost = state.Workshop.ShopQuote(plane).Cost;
        return (damage.Count == 0 ? "Nothing damaged" : "Damaged: " + string.Join(", ", damage)) + "; "
            + (cost > 0 ? "repair quote " + Money(cost) : "no repair owed") + ".";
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
            string.Format(CultureInfo.InvariantCulture, "{0} h{1}", order.HoursLeft, order.DoneDay is { } day ? FormattableString.Invariant($", done day {day}") : string.Empty)))
            .ToList();
    }

    /// <summary>The planes whose repair is not queued, each with its quote and why it cannot join; null when none.</summary>
    public static string? NotQueued(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var idle = Enumerable.Range(0, state.Planes.Count).Where(i => state.Planes[i].NeedsRepair && !state.Workshop.QueuedForRepair(i)).Select(i =>
        {
            var (cost, hours) = state.Workshop.ShopQuote(i);
            string why = state.Workshop.QueueRepairRefusal(i) is { } refusal ? " (" + refusal.ToLowerInvariant() + ")" : string.Empty;
            return string.Format(CultureInfo.InvariantCulture, "{0}, repair {1} h, {2}{3}", state.Planes[i].Build.Name, hours, Money(cost), why);
        }).ToList();
        return idle.Count == 0 ? null : "Not queued: " + string.Join("; ", idle) + ".";
    }

    /// <summary>The queue's hours a day moored here, short, for the tickets' heading.</summary>
    public static string RateLine(CareerState state) =>
        string.Format(CultureInfo.InvariantCulture, "{0} h a day moored here", state.Workshop.ShopHoursPerDay);

    /// <summary>The hangar deck's heading: the planes on it against its places.</summary>
    public static string DeckHeading(CareerState state) =>
        string.Format(CultureInfo.InvariantCulture, "HANGAR DECK, {0} OF {1}", state.Planes.Count, state.Zeppelin.HangarDeckCap);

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
            string.Format(CultureInfo.InvariantCulture, "Armour: nose {0}, tail {1}", ZoneWords(plane, ArmourZone.Nose), ZoneWords(plane, ArmourZone.Tail)),
            string.Format(CultureInfo.InvariantCulture, "Wings: left {0}, right {1}", ZoneWords(plane, ArmourZone.LeftWing), ZoneWords(plane, ArmourZone.RightWing)),
            EngineWords(plane),
            guns.Count == 0 ? "No guns" : "Guns: " + string.Join("; ", guns),
            string.Format(CultureInfo.InvariantCulture, "Hardpoints: {0} left, {1} right", build.LeftHardpoints, build.RightHardpoints),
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
            ? "No engine"
            : "Engine: " + EngineName(EngineStock.Of(build.Airframe, build.Engine, plane.DamagedParts.HasFlag(PlaneParts.Engine)));
    }

    /// <summary>Gun slot <paramref name="slot"/>'s gun as the condition report names it, or null for an empty slot.</summary>
    public static string? GunWords(PlaneInstance plane, int slot)
    {
        ArgumentNullException.ThrowIfNull(plane);
        var gun = plane.Build.Guns[slot];
        return gun.Calibre is { } calibre
            ? (gun.Twin ? "twin " : string.Empty) + GunName(new GunStock(calibre, plane.DamagedParts.HasFlag(PlaneInstance.GunPart(slot))))
            : null;
    }

    /// <summary><see cref="EngineWords"/> short enough for one line of the blueprint's parts list: "Engine: Medium 2".</summary>
    public static string ShortEngineWords(PlaneInstance plane)
    {
        string words = EngineWords(plane).Replace(" engine", string.Empty, StringComparison.Ordinal);
        return words.StartsWith("Engine: ", StringComparison.Ordinal) ? "Engine: " + char.ToUpperInvariant(words[8]) + words[9..] : words;
    }

    /// <summary><see cref="GunWords"/> short enough for one line of the blueprint's parts list: "Twin .50", or "No gun".</summary>
    public static string ShortGunWords(PlaneInstance plane, int slot)
    {
        ArgumentNullException.ThrowIfNull(plane);
        var gun = plane.Build.Guns[slot];
        return gun.Calibre is { } calibre
            ? string.Format(CultureInfo.InvariantCulture, "{0} .{1}{2}", gun.Twin ? "Twin" : "Single", HangarEconomy.Calibre(calibre),
                plane.DamagedParts.HasFlag(PlaneInstance.GunPart(slot)) ? ", damaged" : string.Empty)
            : "No gun";
    }

    /// <summary>The queue's hours a day moored here, the mechanics' or with none the yard's.</summary>
    public static string MechanicLine(CareerState state) => string.Format(
        CultureInfo.InvariantCulture,
        state.Hands.MechanicAboard ? "The mechanics work {0} h a day here." : "No mechanic: the yard works {0} h a day.",
        state.Workshop.ShopHoursPerDay);

    /// <summary>The hold's contents, one line a stock, or "Empty".</summary>
    public static List<string> HoldLines(CareerFeature career, CareerState state)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        return state.Hold.Rounds
            .Select(p => string.Format(CultureInfo.InvariantCulture, "{0} x {1}", p.Value, RoundsName(career, p.Key)))
            .Concat(state.Hold.Rockets.Select(p => string.Format(CultureInfo.InvariantCulture, "{0} x {1}", p.Value, career.RocketLabel(p.Key))))
            .Concat(state.Hold.Guns.Select(p => string.Format(CultureInfo.InvariantCulture, "{0} x {1}", p.Value, GunName(p.Key))))
            .Concat(state.Hold.Engines.Select(p => string.Format(CultureInfo.InvariantCulture, "{0} x {1}", p.Value, EngineName(p.Key))))
            .DefaultIfEmpty("Empty")
            .Take(ListedStock)
            .ToList();
    }

    // Each zone that lost armour and each damaged part, by name.
    private static List<string> Damage(PlaneInstance plane) =>
        Enum.GetValues<ArmourZone>().Where(z => plane.ZoneDamage(z) > 0).Select(z => Words(z).ToLowerInvariant() + " armour")
            .Concat(Enumerable.Range(0, CustomPlaneDef.GunSlots).Where(s => plane.DamagedParts.HasFlag(PlaneInstance.GunPart(s)))
                .Select(s => "gun " + (s + 1).ToString(CultureInfo.InvariantCulture)))
            .Concat(plane.DamagedParts.HasFlag(PlaneParts.Engine) ? new[] { "engine" } : Array.Empty<string>())
            .ToList();

    // A plane has one work order, its repair's fixes then its refit's hours (Workshop.AddRefit), so one ticket says both.
    private static string JobWord(ShopJob job) =>
        job.Plane == Workshop.GasCellsJob || (job.Repair && job.Refit == 0) ? "repair" : job.Repair ? "repair and refit" : "refit";

    /// <summary>One job ticket: its number, the plane it works (-1 for the gas cells), its name and job, and its hours
    /// with the done day.</summary>
    internal readonly record struct Ticket(int Number, int Plane, string Name, string Job, string Hours);
}
