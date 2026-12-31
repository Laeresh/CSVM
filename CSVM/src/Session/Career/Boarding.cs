using System;
using System.Collections.Generic;
using CSVM.Mech3.Anim;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// Surrender, then hook on (full-board decision 10), engine-free and keyed on one hull, so the
/// zeppelin assault and the cargo raid share it. A prize strikes its colours when its engines are
/// dead, or when every plane of its escort is down and <see cref="SortieTunes.SurrenderEngineShare"/>
/// of its engines are. A surrendered prize is boarded on the original's crane docking approach
/// (<see cref="Approach"/>). It hangs under the prize's dock: a hook, where its kind's approach puts it
/// (<c>ZeppelinRules.Hooks</c>), else its cargo bay. A cargo hull built to land on its deck is boarded there instead
/// (<see cref="DeckApproach"/>). The caller passes the dock's frame.
/// </summary>
public static class Boarding
{
    /// <summary>The cargo hull's mark on its landing deck, where a boarding plane touches down.</summary>
    public const string DeckPoint = "deckpoint";

    /// <summary>The cargo hull's landing deck part.</summary>
    public const string DeckPart = "deck";

    /// <summary>Sim seconds a deck boarding glides from the approach onto the deck. A remake-only value: the original has no deck.</summary>
    public const float TouchdownSeconds = 2.5f;

    /// <summary>How far over the deck a plane leaves it, clear of the island and the deck crane. A remake-only value.</summary>
    public const float DeckLiftM = 20f;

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

    /// <summary>The landing deck's boarding: <see cref="Approach"/>'s cone hung at <see cref="DeckPoint"/>, its upper half.
    /// The plane comes down onto the deck from astern.</summary>
    public static readonly LandingApproach DeckApproach = new()
    {
        Anim = "deck_touchdown",
        Node = DeckPoint,
        Shape = ApproachShape.HalfCone,
        AngleRad = Approach.AngleRad,
        MinSpeedMps = Approach.MinSpeedMps,
        MaxSpeedMps = Approach.MaxSpeedMps,
        Apex = Approach.Apex,
        BaseCentre = Approach.BaseCentre,
        Axis = Approach.Axis,
        HalfNormal = Vector3.Up,
        Radius = Approach.Radius,
    };

    // How far over the deckpoint a touched-down plane's origin sits. A remake-only value: the original has no deck.
    private const float TouchdownM = 1.5f;

    // A prize's crates draw on every goods kind, so an appended kind turns up in the hold.
    private static readonly int LastGoods = Enum.GetValues<GoodsKind>().Length - 1;

    /// <summary>Whether a prize strikes its colours: its engines dead, or an escort of at least one plane all down
    /// with at least <see cref="SortieTunes.SurrenderEngineShare"/> of its <paramref name="engines"/> dead. A prize
    /// that flew with no escort never surrenders on the escort.</summary>
    public static bool Surrenders(bool enginesDead, int enginesDown, int engines, int escorts, int escortsDown, CareerTunes tunes) =>
        enginesDead || (escorts > 0 && escortsDown >= escorts && enginesDown >= Math.Ceiling(engines * tunes.Sortie.SurrenderEngineShare));

    /// <summary>The approach a prize is boarded on: <see cref="DeckApproach"/> on a hull built to land on its deck, which
    /// takes the crane's place, else <see cref="Approach"/>.</summary>
    public static LandingApproach For(bool deck) => deck ? DeckApproach : Approach;

    /// <summary>Where a plane touched down on the deck at <paramref name="deckPoint"/> stands, its nose along the hull's.</summary>
    public static Transform3D Touchdown(Transform3D deckPoint)
    {
        var basis = deckPoint.Basis.Orthonormalized();
        return new Transform3D(basis, deckPoint.Origin + (basis.Y * TouchdownM));
    }

    /// <summary>Whether a plane at <paramref name="plane"/> on <paramref name="attitude"/> and <paramref name="speed"/>
    /// m/s is on <paramref name="approach"/> (<see cref="Approach"/> unless given) hung at <paramref name="dock"/>. It must be
    /// inside the volume and the speed band. Its attitude, roll included, must lie within the row's angle of the dock's.</summary>
    public static bool InApproach(Transform3D dock, Vector3 plane, Basis attitude, float speed, LandingApproach? approach = null)
    {
        approach ??= Approach;
        return approach.SpeedInBand(speed)
            && LandingApproaches.AngleBetween(dock.Basis.Orthonormalized(), attitude.Orthonormalized()) <= approach.AngleRad
            && approach.Contains(dock.AffineInverse() * plane);
    }

    /// <summary>Whether a plane is on its approach but for its speed, over the band's top: a boarding refused as too fast.</summary>
    public static bool TooFast(Transform3D dock, Vector3 plane, Basis attitude, float speed, LandingApproach? approach = null)
    {
        approach ??= Approach;
        return speed > approach.MaxSpeedMps && InApproach(dock, plane, attitude, approach.MaxSpeedMps, approach);
    }

    /// <summary>Whether the plane boards the prize: it has surrendered, and the plane is on its approach.</summary>
    public static bool Boards(bool surrendered, Transform3D dock, Vector3 plane, Basis attitude, float speed, LandingApproach? approach = null) =>
        surrendered && InApproach(dock, plane, attitude, speed, approach);

    /// <summary>The crates a captured zeppelin carries: <see cref="SortieTunes.PrizeZeppelinCrates"/>
    /// of one goods kind, drawn on the <c>prize-cargo</c> stream, pure in the contract's seed.</summary>
    public static Dictionary<GoodsKind, int> ZeppelinCargo(ulong contractSeed, CareerTunes tunes)
    {
        var kind = (GoodsKind)CareerDice.For(contractSeed, "prize-cargo").Range(0, 0, LastGoods);
        return tunes.Sortie.PrizeZeppelinCrates > 0 ? new() { [kind] = tunes.Sortie.PrizeZeppelinCrates } : new();
    }

    /// <summary>The crates a boarded cargo raid's transport carries: the assault's
    /// <see cref="SortieTunes.PrizeZeppelinCrates"/> plus <see cref="CareerTunes.CargoRaidCratesPerThreat"/>
    /// a skull. Each crate's goods are drawn on the <c>raid-cargo</c> stream, pure in the contract's seed.</summary>
    public static Dictionary<GoodsKind, int> RaidCargo(ulong contractSeed, int threat, CareerTunes tunes)
    {
        var dice = CareerDice.For(contractSeed, "raid-cargo");
        var crates = new Dictionary<GoodsKind, int>();
        for (int i = 0; i < tunes.Sortie.PrizeZeppelinCrates + (tunes.CargoRaidCratesPerThreat * threat); i++)
        {
            var kind = (GoodsKind)dice.Range(i, 0, LastGoods);
            crates[kind] = crates.GetValueOrDefault(kind) + 1;
        }

        return crates;
    }
}
