using System.Collections.Generic;
using CSVM.Session.Campaign;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// Surrender, then hook on (phase 4 decision 10), engine-free and keyed on one hull, so the
/// zeppelin assault and the cargo raid share it. A prize strikes its colours when its engines are
/// dead or every plane of its escort is down. A surrendered prize is boarded by a plane flying
/// level (<see cref="LadderSwitch.IsLevel"/>) through the cone placed under its boarding point.
/// That point is a cargo hull's side crane hook, else the hull's origin; the caller passes it.
/// </summary>
public static class Boarding
{
    /// <summary>Whether a prize strikes its colours: its engines dead, or an escort of at least one
    /// plane all down. A prize that flew with no escort never surrenders on the escort.</summary>
    public static bool Surrenders(bool enginesDead, int escorts, int escortsDown) =>
        enginesDead || (escorts > 0 && escortsDown >= escorts);

    /// <summary>Whether <paramref name="plane"/> is inside the boarding cone under the boarding point
    /// <paramref name="hull"/>: apex at the point, axis straight down for
    /// <see cref="CareerTunes.BoardingConeLength"/>, widening to <see cref="CareerTunes.BoardingConeRadius"/>.</summary>
    public static bool InCone(Vector3 hull, Vector3 plane, CareerTunes tunes)
    {
        float below = hull.Y - plane.Y;
        if (below < 0f || below > tunes.BoardingConeLength)
        {
            return false;
        }

        float radius = tunes.BoardingConeRadius * below / tunes.BoardingConeLength;
        float dx = plane.X - hull.X;
        float dz = plane.Z - hull.Z;
        return (dx * dx) + (dz * dz) <= radius * radius;
    }

    /// <summary>Whether a plane at <paramref name="plane"/> on <paramref name="attitude"/> boards the
    /// prize: it has surrendered, and the plane is level and inside its cone.</summary>
    public static bool Boards(bool surrendered, Vector3 hull, Vector3 plane, Basis attitude, CareerTunes tunes) =>
        surrendered && LadderSwitch.IsLevel(attitude) && InCone(hull, plane, tunes);

    /// <summary>The crates a captured zeppelin carries: <see cref="CareerTunes.PrizeZeppelinCrates"/>
    /// of one goods kind, drawn on the <c>prize-cargo</c> stream, pure in the contract's seed.</summary>
    public static Dictionary<GoodsKind, int> ZeppelinCargo(ulong contractSeed, CareerTunes tunes)
    {
        var kind = (GoodsKind)CareerDice.For(contractSeed, "prize-cargo").Range(0, 0, (int)GoodsKind.Valuables);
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
            var kind = (GoodsKind)dice.Range(i, 0, (int)GoodsKind.Valuables);
            crates[kind] = crates.GetValueOrDefault(kind) + 1;
        }

        return crates;
    }
}
