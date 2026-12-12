using System;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Campaign;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the flight check's plane picker shows, pure over the career's state and the sortie being readied.
/// That is its heading for the seat, and each gang plane's row with whether it can take the seat. The picker page,
/// <see cref="CareerSortieFlightCheck"/>, lays them out.
/// </summary>
internal static class CareerPlanePickContent
{
    /// <summary>The picker's heading: the captain's plane, a wingman's or a guest's spare (<see cref="CareerSortieDraft.IsSpare"/>).</summary>
    public static string Heading(CareerSortieDraft sortie, int seat) =>
        (sortie ?? throw new ArgumentNullException(nameof(sortie))).IsSpare(seat) ? Lines.Text("career_sortie.spare_plane_caps") : seat == 0 ? Lines.Text("career_sortie.captains_plane") : Lines.Format("career_sortie.wingman_s_plane", seat);

    /// <summary>A picker row's three cells: the plane's name, its airframe, and its state. The state is fit for
    /// <paramref name="seat"/>, the seat another holds it in, or why it is grounded.</summary>
    public static string Row(CareerFeature career, CareerState state, CareerSortieDraft sortie, int seat, int plane)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(sortie);
        var p = state.Planes[plane];
        int seated = sortie.Picks.FindIndex(s => s.Plane == plane);
        string where = seated == seat ? Lines.Text("career_sortie.fit_this_seat")
            : seated == 0 ? Lines.Text("career_sortie.fit_the_captains")
            : sortie.IsSpare(seated) ? Lines.Text("career_sortie.fit_a_guests")
            : seated > 0 ? Lines.Format("career_sortie.fit_wingman_s", seated)
            : Lines.Text("career_sortie.fit");
        return string.Join('\t', p.Build.Name, career.AirframeLabel(p.Build.Airframe), sortie.CanSeatPlane(plane) ? where : State(state, plane));
    }

    /// <summary>Plane <paramref name="plane"/>'s state on its own: fit, why it is grounded, or that a rebel flies it
    /// against the gang (<see cref="CareerSortieDraft.CanSeatPlane"/>).</summary>
    public static string State(CareerState state, int plane)
    {
        ArgumentNullException.ThrowIfNull(state);
        var p = state.Planes[plane];
        return !p.CanFly ? Lines.Format("career_sortie.grounded", GroundedWhy(p)) : state.Jobs.EventRebels.Any(r => r.Plane == plane) ? Lines.Text("career_sortie.flies_against_the_gang_mark") : Lines.Text("career_sortie.fit");
    }

    // Why a plane cannot fly, in the order its grounding is undone: the shop, the engine, then an
    // armoured zone shot through.
    private static string GroundedWhy(PlaneInstance p) =>
        p.InShop ? Lines.Text("career_sortie.in_the_shop")
        : p.Build.Engine == CustomPlaneDef.EngineNone ? Lines.Text("career_sortie.no_engine")
        : p.DamagedParts.HasFlag(PlaneParts.Engine) ? Lines.Text("career_sortie.engine_damaged")
        : Lines.Text("career_sortie.armour_shot_through");
}
