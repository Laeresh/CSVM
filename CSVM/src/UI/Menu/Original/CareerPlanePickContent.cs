using System;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Campaign;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the flight check's plane picker shows, pure over the career's state and the sortie being readied.
/// That is its heading for the seat, and each gang plane's row with whether it can take the seat. The picker page,
/// <see cref="CareerSortieFlightCheck"/>, lays them out.
/// </summary>
internal static class CareerPlanePickContent
{
    /// <summary>The picker's heading: the captain's plane or a wingman's.</summary>
    public static string Heading(int seat) =>
        seat == 0 ? "CAPTAIN'S PLANE" : string.Format(CultureInfo.InvariantCulture, "WINGMAN {0}'S PLANE", seat);

    /// <summary>A picker row's three cells: the plane's name, its airframe, and its state. The state is fit for
    /// <paramref name="seat"/>, the seat another holds it in, or why it is grounded.</summary>
    public static string Row(CareerFeature career, CareerState state, CareerSortieDraft sortie, int seat, int plane)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(sortie);
        var p = state.Planes[plane];
        int seated = sortie.Picks.FindIndex(s => s.Plane == plane);
        string where = seated == seat ? "fit, this seat"
            : seated == 0 ? "fit, the captain's"
            : seated > 0 ? string.Format(CultureInfo.InvariantCulture, "fit, wingman {0}'s", seated)
            : "fit";
        return string.Join('\t', p.Build.Name, career.AirframeLabel(p.Build.Airframe), sortie.CanSeatPlane(plane) ? where : State(state, plane));
    }

    /// <summary>Plane <paramref name="plane"/>'s state on its own: fit, why it is grounded, or that a rebel flies it
    /// against the gang (<see cref="CareerSortieDraft.CanSeatPlane"/>).</summary>
    public static string State(CareerState state, int plane)
    {
        ArgumentNullException.ThrowIfNull(state);
        var p = state.Planes[plane];
        return !p.CanFly ? "grounded: " + GroundedWhy(p) : state.Jobs.EventRebels.Any(r => r.Plane == plane) ? "flies against the gang" : "fit";
    }

    // Why a plane cannot fly, in the order its grounding is undone: the shop, the engine, then an
    // armoured zone shot through.
    private static string GroundedWhy(PlaneInstance p) =>
        p.InShop ? "in the shop"
        : p.Build.Engine == CustomPlaneDef.EngineNone ? "no engine"
        : p.DamagedParts.HasFlag(PlaneParts.Engine) ? "engine damaged"
        : "armour shot through";
}
