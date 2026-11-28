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
        string parts = plane.DamagedParts == PlaneParts.None
            ? "guns and engine sound"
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

    /// <summary>The hangar deck's heading: the planes on it against its places.</summary>
    public static string DeckHeading(CareerState state) =>
        string.Format(CultureInfo.InvariantCulture, "HANGAR DECK, {0} OF {1}", state.Planes.Count, state.Zeppelin.HangarDeckCap);

    /// <summary>Plane <paramref name="index"/>'s condition report: its zones' armour, then its engine, its guns with a
    /// damaged one marked, and its hardpoints.</summary>
    public static List<string> FitLines(CareerState state, int index)
    {
        ArgumentNullException.ThrowIfNull(state);
        var plane = state.Planes[index];
        var build = plane.Build;
        string Zone(ArmourZone zone) => string.Format(CultureInfo.InvariantCulture, "{0}/{1}", plane.ZoneArmour(zone), plane.ZoneCapacity(zone));
        var guns = Enumerable.Range(0, build.Guns.Length).Where(s => build.Guns[s].Calibre != null)
            .Select(s => (build.Guns[s].Twin ? "twin " : string.Empty) + GunName(new GunStock(build.Guns[s].Calibre!.Value, plane.DamagedParts.HasFlag(PlaneInstance.GunPart(s)))))
            .ToList();
        return new List<string>
        {
            string.Format(CultureInfo.InvariantCulture, "Armour: nose {0}, tail {1}", Zone(ArmourZone.Nose), Zone(ArmourZone.Tail)),
            string.Format(CultureInfo.InvariantCulture, "Wings: left {0}, right {1}", Zone(ArmourZone.LeftWing), Zone(ArmourZone.RightWing)),
            build.Engine == CustomPlaneDef.EngineNone
                ? "No engine"
                : "Engine: " + EngineName(EngineStock.Of(build.Airframe, build.Engine, plane.DamagedParts.HasFlag(PlaneParts.Engine))),
            guns.Count == 0 ? "No guns" : "Guns: " + string.Join("; ", guns),
            string.Format(CultureInfo.InvariantCulture, "Hardpoints: {0} left, {1} right", build.LeftHardpoints, build.RightHardpoints),
        };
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
}
