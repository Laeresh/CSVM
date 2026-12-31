using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Net;

namespace CSVM.Flight.Hangar;

/// <summary>
/// The bridge between a saved custom plane and the build the wire carries. Each field that shapes
/// its flight, hits or looks crosses as the saved value, so every machine reads the same tables. The loadout picks stay behind: the seat's fit carries them.
/// </summary>
public static class CustomPlaneWire
{
    /// <summary>The build <paramref name="def"/> sends, or null for no plane. A build on a plane mod
    /// names its row in the session's <paramref name="mods"/>; a mod the session lacks sends its
    /// parent's build.</summary>
    public static NetPlaneBuild? Build(CustomPlaneDef? def, NetModSet? mods = null)
    {
        if (def == null)
        {
            return null;
        }

        var build = new NetPlaneBuild
        {
            Name = def.Name ?? string.Empty,
            Airframe = Byte(def.Airframe),
            Engine = Byte(def.Engine),
            LeftHardpoints = Byte(def.LeftHardpoints),
            RightHardpoints = Byte(def.RightHardpoints),
            PaintPattern = Byte(def.PaintPattern),
            ModRow = def.ModAirframe is { } mod && mods?.RowOf(mod) is >= 0 and var row ? Byte(row) : (byte)0,
        };
        build.Armour[0] = Byte(def.ArmourNose);
        build.Armour[1] = Byte(def.ArmourTail);
        build.Armour[2] = Byte(def.ArmourLeftWing);
        build.Armour[3] = Byte(def.ArmourRightWing);
        for (int slot = 0; slot < CustomPlaneDef.GunSlots; slot++)
        {
            build.Guns[slot] = def.Guns[slot].Calibre is { } calibre ? Byte(calibre) : NetPlaneBuild.EmptyGun;
            build.Twins |= (byte)(def.Guns[slot].Twin ? 1 << slot : 0);
        }

        for (int slot = 0; slot < NetPlaneBuild.PaintSlots; slot++)
        {
            build.Colours[slot] = Byte(def.PaintColours[slot]);
            build.Shades[slot] = Byte(def.PaintShades[slot]);
        }

        build.Decals[0] = Decal(def.NoseDecal);
        build.Decals[1] = Decal(def.TailDecal);
        build.Decals[2] = Decal(def.WingDecal);
        def.CustomDecals.CopyTo(build.CustomDecals, 0);

        // A job's id means nothing on another machine, so the build names its look.
        string node = def.FlownNode(ModPlanes.Current);
        build.PaintJob = def.PaintHash ?? (PaintJobs.Current.Covering(def.PaintJob, node) is { } job
            ? ReceivedPaint.Current.Own(PaintJobs.Current.Jobs[job], node) : null);
        return build;
    }

    /// <summary>The plane <paramref name="build"/> names, held to the decoded ranges, or null for a
    /// stock seat. Its mod row reads against the session's <paramref name="mods"/>.</summary>
    public static CustomPlaneDef? Def(NetPlaneBuild? build, NetModSet? mods = null)
    {
        if (build == null)
        {
            return null;
        }

        var def = new CustomPlaneDef
        {
            Name = build.Name,
            Airframe = build.Airframe,
            Engine = build.Engine,
            ArmourNose = build.Armour[0],
            ArmourTail = build.Armour[1],
            ArmourLeftWing = build.Armour[2],
            ArmourRightWing = build.Armour[3],
            LeftHardpoints = build.LeftHardpoints,
            RightHardpoints = build.RightHardpoints,
            PaintPattern = build.PaintPattern,
            PaintHash = build.PaintJob,
            NoseDecal = build.Decals[0],
            TailDecal = build.Decals[1],
            WingDecal = build.Decals[2],
        };

        // The mod's parent is the set's, so the pair cannot name two different airframes.
        if (build.ModRow >= NetModSet.StockRows && mods?.NodeOf(build.ModRow) is { Length: > 0 } mod)
        {
            def.ModAirframe = mod;
            def.Airframe = mods.StockOf(build.ModRow);
        }

        for (int slot = 0; slot < CustomPlaneDef.GunSlots; slot++)
        {
            byte gun = build.Guns[slot];
            def.Guns[slot] = new GunChoice(gun == NetPlaneBuild.EmptyGun ? null : gun, (build.Twins & (1 << slot)) != 0);
        }

        for (int slot = 0; slot < NetPlaneBuild.PaintSlots; slot++)
        {
            def.PaintColours[slot] = build.Colours[slot];
            def.PaintShades[slot] = build.Shades[slot];
            def.CustomDecals[slot] = build.CustomDecals[slot];
        }

        return def.Clamp();
    }

    /// <summary>Whether <paramref name="build"/> weighs over its airframe's capacity, priced by the
    /// hangar's own <see cref="HangarEconomy.Price(CustomPlaneDef, ModPlane)"/>. A stock seat never is.
    /// The mod priced is the installed copy under the hash the session's <paramref name="mods"/> names.
    /// A peer joins only holding every session mod under its hash, so every end prices one capacity.</summary>
    public static bool Overweight(NetPlaneBuild? build, NetModSet? mods)
    {
        if (Def(build, mods) is not { } def)
        {
            return false;
        }

        var mod = def.ModAirframe is { } id && ModPlanes.Current.Find(id) is { } held
            && mods!.Mods.Any(m => m.Id == id && string.Equals(m.Hash, held.Hash, System.StringComparison.OrdinalIgnoreCase))
            ? held : null;
        return HangarEconomy.Price(def, mod).Verdict == PurchaseVerdict.Overweight;
    }

    private static byte Byte(int value) => (byte)System.Math.Clamp(value, 0, byte.MaxValue);

    private static sbyte Decal(int decal) =>
        decal is >= 0 and <= CustomPlaneDef.MaxDecal ? (sbyte)decal : NetPlaneBuild.KeepDecal;
}
