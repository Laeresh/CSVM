using System;
using System.Globalization;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the career's salvage page shows, pure over the career's state. That is an item's
/// name, why one cannot be taken, its sale price, and the picks left. The salvage page,
/// <see cref="CareerSortieDebrief"/>, lays the pool out as a scrolled list and acts on it.
/// </summary>
internal static class CareerSalvageContent
{
    /// <summary>Why item <paramref name="item"/> cannot be taken into the hold, or null: an airframe with the deck full.</summary>
    public static string? TakeRefusal(CareerState state, SalvageItem item) => item.Kind == SalvageKind.Airframe && state.HangarFull ? DeckFull : null;

    /// <summary>An item's sell row: its sale price.</summary>
    public static string SellText(CareerState state, SalvageItem item) => Money(state.Spoils.SalvageSalePrice(item));

    /// <summary>The picks left, under the take column's heading.</summary>
    public static string PicksLine(CareerState state) =>
        string.Format(CultureInfo.InvariantCulture, "Take into the hold: {0} pick(s) left.", state.Spoils.SalvagePicks);

    /// <summary>A salvage item in the port's words for its part.</summary>
    public static string Name(CareerFeature career, SalvageItem item)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(item);
        return item.Kind switch
        {
            SalvageKind.Gun => GunName(new GunStock(item.Gun.Calibre ?? 0)) + (item.Gun.Twin ? ", twin" : string.Empty),
            SalvageKind.Engine => EngineName(EngineStock.Of(item.Airframe, item.Engine)),
            SalvageKind.Rockets => string.Format(CultureInfo.InvariantCulture, "{0} x {1}", item.Rockets, career.RocketLabel(item.Rocket)),
            // One package, as the market sells them; a count would push the name into the TAKE column.
            SalvageKind.Rounds => RoundsName(career, item.Line),
            _ => career.AirframeLabel(item.Airframe) + " airframe",
        };
    }
}
