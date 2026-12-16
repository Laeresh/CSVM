using System;
using CSVM.Flight.Hangar;
using CSVM.Mech3;

namespace CSVM.UI.Menu;

/// <summary>What a hangar screen hands the paint editor: the plane being built, as its model node, and the paint it wears.</summary>
/// <param name="Job">The paint job worn, or null.</param>
/// <param name="Pattern">The hangar's 0 to 13 index.</param>
/// <param name="Colours">Red, green and blue of the three slots.</param>
/// <param name="Done">Gets the paint job the editor was left on where it covers the plane, else null.</param>
public sealed record PaintVisit(string Plane, string? Job, int Pattern, byte[][] Colours, int[] Decals, Action<string?> Done)
{
    /// <summary>The visit for <paramref name="build"/> as it is painted now.</summary>
    public static PaintVisit Of(CustomPlaneDef build, Action<string?> done)
    {
        ArgumentNullException.ThrowIfNull(build);
        string node = build.FlownNode(ModPlanes.Current);
        return new PaintVisit(
            node, PaintJobs.Current.Covering(build.PaintJob, node), build.PaintPattern,
            Array.ConvertAll(new[] { build.Colour1, build.Colour2, build.Colour3 }, c => new[] { c.R, c.G, c.B }),
            new[] { build.NoseDecal, build.TailDecal, build.WingDecal }, done);
    }

    /// <summary>Whether the editor can take <paramref name="build"/>: it paints the stock planes.</summary>
    public static bool Takes(CustomPlaneDef build)
    {
        ArgumentNullException.ThrowIfNull(build);
        return StockAirframes.IdOf(build.FlownNode(ModPlanes.Current)) != null;
    }
}
