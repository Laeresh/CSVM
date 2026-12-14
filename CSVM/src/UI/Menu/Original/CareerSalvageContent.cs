using System;
using CSVM.Session.Career;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the career's salvage page shows, pure over the career's state. That is an item's
/// name, its points and why it cannot be taken, its sale price, and the points left. The salvage page,
/// <see cref="CareerSortieDebrief"/>, lays the pool out as a scrolled list and acts on it.
/// </summary>
internal static class CareerSalvageContent
{
    /// <summary>Why item <paramref name="item"/> cannot be taken into the hold, or null: an airframe with the deck full.</summary>
    public static string? TakeRefusal(CareerState state, SalvageItem item) => item.Kind == SalvageKind.Airframe && state.HangarFull ? DeckFull : null;

    /// <summary>An item's sell row: its sale price.</summary>
    public static string SellText(CareerState state, SalvageItem item) => Money(state.Spoils.SalvageSalePrice(item));

    /// <summary>The points left, under the sheet's heading.</summary>
    public static string PointsLine(CareerState state) => Lines.Format("career_sortie.salvage_points_left", state.Spoils.SalvagePoints);

    /// <summary>An item's points, under its name, with the refusal to take it when it has one.</summary>
    public static string CostLine(CareerState state, SalvageItem item)
    {
        string cost = Lines.Format("career_sortie.salvage_points", item.Points(state.Tunes));
        return TakeRefusal(state, item) is { } refusal ? cost + ". " + refusal : cost;
    }

    /// <summary>A salvage item in the port's words for its part.</summary>
    public static string Name(CareerFeature career, SalvageItem item)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(item);
        return item.Kind switch
        {
            SalvageKind.Gun => GunName(new GunStock(item.Gun.Calibre ?? 0)) is var gun && item.Gun.Twin ? Lines.Format("career_sortie.gun_twin_item", gun) : gun,
            SalvageKind.Engine => EngineName(EngineStock.Of(item.Airframe, item.Engine)),
            SalvageKind.Rockets => Lines.Format("career.count_of", item.Rockets, career.RocketLabel(item.Rocket)),
            // One package, as the market sells them; a count would push the name into the TAKE column.
            SalvageKind.Rounds => RoundsName(career, item.Line),
            _ => Lines.Format("career.airframe", career.AirframeLabel(item.Airframe)),
        };
    }
}
