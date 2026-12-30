using System.Collections.Generic;
using CSVM.Mech3.Files;

namespace CSVM.Flight.Weapons;

/// <summary>Which weapons hurt a zeppelin's gas bags: a weapon's penetration tier against the hull's armor grade.
/// Decode: docs/formats/weapons.md.</summary>
public static class GasbagGate
{
    /// <summary>Weapon id to penetration tier, 0 to 3. Null until the zeppelin rules are loaded; an id
    /// it lacks falls back to <see cref="PenetrationTier"/>'s flag rule.</summary>
    public static IReadOnlyDictionary<string, int>? PenetrationTiers { get; set; }

    /// <summary>The weapon's penetration tier from <see cref="PenetrationTiers"/>, else 3 for a
    /// <c>DAMAGES_ZEPPELIN</c> weapon and 0 for any other.</summary>
    public static int PenetrationTier(WeaponDef weapon) =>
        PenetrationTiers != null && PenetrationTiers.TryGetValue(weapon.Id, out int tier) ? tier : weapon.DamagesZeppelin ? 3 : 0;

    /// <summary>The routing gate: a weapon may damage a gasbag zone when its penetration tier is at
    /// least the hull's armor grade. Heavy is exactly the original's <c>DAMAGES_ZEPPELIN</c> flag
    /// whatever the tier table says, so the original's hulls cannot change. This install's flagged
    /// weapons are the torpedo <c>wep_14</c> and the zeppelin cannonball <c>wep_28</c>. It gates the critical gasbag zones
    /// only, engines, turrets and cannons are ordinary destructibles any weapon hurts
    /// (docs/formats/weapons.md).</summary>
    public static bool MayDamageGasbag(WeaponDef weapon, ArmorGrade grade) =>
        grade == ArmorGrade.Heavy ? weapon.DamagesZeppelin : PenetrationTier(weapon) >= (int)grade;
}
