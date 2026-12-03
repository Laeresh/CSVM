using System;
using System.Collections.Generic;
using CSVM.Mech3;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// Surrender, then hook on (full-board decision 10), engine-free and keyed on one hull, so the
/// zeppelin assault and the cargo raid share it. A prize strikes its colours when its engines are
/// dead, or when every plane of its escort is down and <see cref="CareerTunes.SurrenderEngineShare"/>
/// of its engines are. A surrendered prize is boarded on the original's crane docking approach
/// (<see cref="Approach"/>). It hangs under the prize's dock: a cargo hull's side crane hook, else its
/// cargo bay. The caller passes the dock's frame.
/// </summary>
public static class Boarding
{
    /// <summary>C4's <c>landings.zrd</c> row that starts C4/M03's docking film: <c>anim[cg_initiate_hookup]
    /// node[cg_manual_hook] angle[60] speed[50, 220]</c>, its <c>half_cone</c> triangle in <c>cg_manual_hook</c>'s
    /// frame. It is a cone's lower half along the hull's axis, apex 32 m ahead of the hook and 32 m mouth 64 m astern.
    /// The plane catches the hull up from behind, nose with the hull's. career-cargo-raid pins it against C4.</summary>
    public static readonly LandingApproach Approach = new()
    {
        Anim = "cg_initiate_hookup",
        Node = "cg_manual_hook",
        Shape = ApproachShape.HalfCone,
        AngleRad = Mathf.DegToRad(60f),
        // The row's band in mph, as landings.zrd authors it.
        MinSpeedMps = 50f * 0.44704f,
        MaxSpeedMps = 220f * 0.44704f,
        Apex = new Vector3(0f, 0f, -32f),
        BaseCentre = new Vector3(0f, 0f, 64f),
        Axis = Vector3.Back,
        HalfNormal = Vector3.Down,
        Radius = 32f,
    };

    /// <summary>Where <see cref="Approach"/>'s node stands in the side crane's <c>hookpoint</c> frame. Both hang on
    /// <c>zcrane_hook</c>: <c>cg_manual_hook</c> 1.5 m under it, the hook point 4.2 m.</summary>
    public static readonly Vector3 HookToApproach = new(0f, 2.7f, 0f);

    // A prize's crates draw on every goods kind, so an appended kind turns up in the hold.
    private static readonly int LastGoods = Enum.GetValues<GoodsKind>().Length - 1;

    /// <summary>Whether a prize strikes its colours: its engines dead, or an escort of at least one plane all down
    /// with at least <see cref="CareerTunes.SurrenderEngineShare"/> of its <paramref name="engines"/> dead. A prize
    /// that flew with no escort never surrenders on the escort.</summary>
    public static bool Surrenders(bool enginesDead, int enginesDown, int engines, int escorts, int escortsDown, CareerTunes tunes) =>
        enginesDead || (escorts > 0 && escortsDown >= escorts && enginesDown >= Math.Ceiling(engines * tunes.SurrenderEngineShare));

    /// <summary>Whether a plane at <paramref name="plane"/> on <paramref name="attitude"/> and <paramref name="speed"/>
    /// m/s is on <see cref="Approach"/> hung at <paramref name="dock"/>. It must be inside the volume and the speed band.
    /// Its attitude, roll included, must lie within the row's angle of the dock's.</summary>
    public static bool InApproach(Transform3D dock, Vector3 plane, Basis attitude, float speed) =>
        Approach.SpeedInBand(speed)
        && LandingApproaches.AngleBetween(dock.Basis.Orthonormalized(), attitude.Orthonormalized()) <= Approach.AngleRad
        && Approach.Contains(dock.AffineInverse() * plane);

    /// <summary>Whether a plane is on <see cref="Approach"/> but for its speed, over the band's top: a boarding refused as too fast.</summary>
    public static bool TooFast(Transform3D dock, Vector3 plane, Basis attitude, float speed) =>
        speed > Approach.MaxSpeedMps && InApproach(dock, plane, attitude, Approach.MaxSpeedMps);

    /// <summary>Whether the plane boards the prize: it has surrendered, and the plane is on its approach.</summary>
    public static bool Boards(bool surrendered, Transform3D dock, Vector3 plane, Basis attitude, float speed) =>
        surrendered && InApproach(dock, plane, attitude, speed);

    /// <summary>The crates a captured zeppelin carries: <see cref="CareerTunes.PrizeZeppelinCrates"/>
    /// of one goods kind, drawn on the <c>prize-cargo</c> stream, pure in the contract's seed.</summary>
    public static Dictionary<GoodsKind, int> ZeppelinCargo(ulong contractSeed, CareerTunes tunes)
    {
        var kind = (GoodsKind)CareerDice.For(contractSeed, "prize-cargo").Range(0, 0, LastGoods);
        return tunes.PrizeZeppelinCrates > 0 ? new() { [kind] = tunes.PrizeZeppelinCrates } : new();
    }

    /// <summary>The crates a boarded cargo raid's transport carries: the assault's
    /// <see cref="CareerTunes.PrizeZeppelinCrates"/> plus <see cref="CareerTunes.CargoRaidCratesPerThreat"/>
    /// a skull. Each crate's goods are drawn on the <c>raid-cargo</c> stream, pure in the contract's seed.</summary>
    public static Dictionary<GoodsKind, int> RaidCargo(ulong contractSeed, int threat, CareerTunes tunes)
    {
        var dice = CareerDice.For(contractSeed, "raid-cargo");
        var crates = new Dictionary<GoodsKind, int>();
        for (int i = 0; i < tunes.PrizeZeppelinCrates + (tunes.CargoRaidCratesPerThreat * threat); i++)
        {
            var kind = (GoodsKind)dice.Range(i, 0, LastGoods);
            crates[kind] = crates.GetValueOrDefault(kind) + 1;
        }

        return crates;
    }
}
