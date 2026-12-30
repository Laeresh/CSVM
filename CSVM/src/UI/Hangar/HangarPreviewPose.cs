using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Paint;

namespace CSVM.UI.Hangar;

/// <summary>The part of the plane the hangar's live picture swings its camera to after an edit.</summary>
public enum HangarPreviewFocus
{
    /// <summary>No swing: the edit moves nothing the camera has to find.</summary>
    None,

    /// <summary>The left wing from below and in front, where its rockets hang.</summary>
    LeftWing,

    /// <summary>The right wing from below and in front.</summary>
    RightWing,

    /// <summary>The nose decal's side of the fuselage.</summary>
    Nose,

    /// <summary>The tail decal's side of the fin.</summary>
    Tail,

    /// <summary>The wing decal, from above.</summary>
    Wing,
}

/// <summary>
/// What the hangar's live plane picture shows, engine-free: the airframe, the two wings' hardpoint
/// counts and the paint. Guns, engine and armour are left out, since the flown model shows none of
/// them. Value equality lets the stage rebuild, rehang or repaint only on the field that moved, and
/// <see cref="FocusFor"/> names where the camera looks after an edit. A slot's own picture is
/// compared by reference, as the hangar sets one picture's pixels whole.
/// </summary>
public sealed record HangarPreviewPose(
    int Airframe, int LeftHardpoints, int RightHardpoints, int Pattern,
    PaintColour Colour1, PaintColour Colour2, PaintColour Colour3,
    int NoseDecal, int TailDecal, int WingDecal, string? Mod = null,
    byte[]? NoseOwn = null, byte[]? TailOwn = null, byte[]? WingOwn = null, string? Job = null)
{
    /// <summary>The planes.zbd node the stage builds: the mod's own root, else the stock airframe's.</summary>
    public string Node => Mod ?? StockAirframes.Node(Airframe);

    /// <summary>The pose of <paramref name="build"/> drawn on <paramref name="airframe"/>, or on the
    /// plane mod <paramref name="mod"/> over that parent. The airframe list's focused row can differ
    /// from the build's own.</summary>
    public static HangarPreviewPose Of(CustomPlaneDef build, int airframe, string? mod = null) => new(
        airframe, build.LeftHardpoints, build.RightHardpoints, build.PaintPattern,
        build.Colour1, build.Colour2, build.Colour3, build.NoseDecal, build.TailDecal, build.WingDecal, mod,
        build.CustomDecals[0], build.CustomDecals[1], build.CustomDecals[2], build.PaintJob);

    /// <summary>The livery the flown plane would wear, <see cref="CustomPlaneBuild.PaintOn"/>'s.</summary>
    public PaintScheme? Paint() => PaintJobs.Current.Wear(
        CustomPlaneBuild.PaintFor(
            CustomPlaneBuild.PatternName(Pattern), Colour1, Colour2, Colour3, NoseDecal, TailDecal, WingDecal,
            new[] { NoseOwn, TailOwn, WingOwn }),
        Job, Node);

    /// <summary>Whether <paramref name="other"/> wears the same paint, whatever its airframe and stores.</summary>
    public bool SamePaint(HangarPreviewPose other) =>
        this with { Airframe = other.Airframe, Mod = other.Mod, LeftHardpoints = other.LeftHardpoints, RightHardpoints = other.RightHardpoints } == other;

    /// <summary>Where the camera looks after <paramref name="before"/> became <paramref name="after"/>:
    /// the model's side of the pylon a hardpoint count opened or shut, else the area whose decal
    /// moved. A pattern or colour edit, an airframe change and the first pose ask for none.</summary>
    public static HangarPreviewFocus FocusFor(HangarPreviewPose? before, HangarPreviewPose after)
    {
        if (before == null || before.Node != after.Node)
        {
            return HangarPreviewFocus.None;
        }

        var had = CustomPlaneBuild.OpenPylons(before.LeftHardpoints, before.RightHardpoints);
        var has = CustomPlaneBuild.OpenPylons(after.LeftHardpoints, after.RightHardpoints);
        int pylon = has.Except(had).Concat(had.Except(has)).LastOrDefault();
        return pylon != 0 ? (Loadout.LeftWingPylons.Contains(pylon) ? HangarPreviewFocus.LeftWing : HangarPreviewFocus.RightWing)
            : before.NoseDecal != after.NoseDecal || before.NoseOwn != after.NoseOwn ? HangarPreviewFocus.Nose
            : before.TailDecal != after.TailDecal || before.TailOwn != after.TailOwn ? HangarPreviewFocus.Tail
            : before.WingDecal != after.WingDecal || before.WingOwn != after.WingOwn ? HangarPreviewFocus.Wing
            : HangarPreviewFocus.None;
    }
}
