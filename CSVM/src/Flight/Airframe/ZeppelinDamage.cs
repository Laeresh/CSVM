using System;
using System.Collections.Generic;
using CSVM.Flight.Weapons;
using CSVM.Mech3;

namespace CSVM.Flight.Airframe;

/// <summary>Pure zeppelin kill arithmetic: the survivor threshold over the <c>healthy</c> list, the
/// recount behind <see cref="ZeppelinMotion.AliveEngines"/>, the armor-grade gasbag gate and the cannon
/// damage stages. Decode: docs/formats/mission-entities.md. The per-zone
/// hit points live in the world's <c>DestructibleRegistry</c> pools; this class only counts.
/// ⚠ POLARITY: <c>num_healthy_required</c> is how many critical zones must SURVIVE, the
/// zeppelin dies when <c>survivors &lt; required</c>. The design document's destroy-count
/// reading is the inverse and yields an immortal zeppelin.</summary>
public sealed class ZeppelinDamage
{
    public ZeppelinDamage(ZeppelinDef def)
    {
        Def = def;
        var healthy = new List<string>(def.Healthy.Count);
        foreach (var zone in def.Healthy)
        {
            healthy.Add(zone.Node);
        }
        HealthyNodes = healthy;
        Required = def.NumHealthyRequired;
    }

    /// <summary>Weapon id to penetration tier, 0 to 3. Null until the zeppelin rules are loaded; an id
    /// it lacks falls back to <see cref="PenetrationTier"/>'s flag rule.</summary>
    public static IReadOnlyDictionary<string, int>? PenetrationTiers { get; set; }

    public ZeppelinDef Def { get; }

    /// <summary>The critical-zone node names, one entry per authored <c>healthy</c> row,
    /// duplicates preserved (counted per entry, the engine's own walk).</summary>
    public IReadOnlyList<string> HealthyNodes { get; }

    /// <summary>How many entries of <see cref="HealthyNodes"/> must remain alive.</summary>
    public int Required { get; }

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

    /// <summary>Which of a <c>cannon_health</c> record's descending damage stages have been
    /// crossed at the given health fraction and not yet fired: returns the stage anims to play,
    /// updating <paramref name="firedCount"/>. Every crossed stage fires, each exactly once,
    /// the record's stage list has <c>injure_anims</c>' shape (docs/org/vehicleDamage.md), whose
    /// driver starts every entry whose threshold is crossed.</summary>
    public static List<string> CrossedStages(
        IReadOnlyList<(float Fraction, string Anim)> stages, float healthFraction, ref int firedCount)
    {
        var fire = new List<string>();
        for (int i = firedCount; i < stages.Count; i++)
        {
            if (healthFraction <= stages[i].Fraction)
            {
                fire.Add(stages[i].Anim);
                firedCount = i + 1;
            }
        }
        return fire;
    }

    /// <summary>A self-sealing gas bag's hp after one step (career gas cells level 3). A bag at zero
    /// has burst and stays burst. A damaged one regains <paramref name="ratePerSecond"/> once
    /// <paramref name="quietSeconds"/> since its last hit reach <paramref name="delaySeconds"/>, up to
    /// <paramref name="max"/> and no further.</summary>
    public static float Sealed(float health, float max, float quietSeconds, float delaySeconds, float ratePerSecond, float dt) =>
        health <= 0f || health >= max || quietSeconds < delaySeconds ? health : Math.Min(max, health + (ratePerSecond * dt));

    /// <summary>Healthy entries still alive under the given zone-aliveness view.</summary>
    public int Survivors(Func<string, bool> zoneAlive)
    {
        int alive = 0;
        foreach (var node in HealthyNodes)
        {
            if (zoneAlive(node))
            {
                alive++;
            }
        }
        return alive;
    }

    /// <summary>The decoded kill rule: dead when <c>survivors &lt; required</c>. Never a
    /// destroyed-count threshold, see the class summary's polarity warning.</summary>
    public bool IsDead(Func<string, bool> zoneAlive) => Survivors(zoneAlive) < Required;

    /// <summary>Engines still alive, the value the aggregator writes onto
    /// <see cref="ZeppelinMotion.AliveEngines"/> (the decoded sqrt curve's numerator).</summary>
    public int AliveEngines(Func<string, bool> engineAlive)
    {
        int alive = 0;
        foreach (var engine in Def.Engines)
        {
            if (engineAlive(engine))
            {
                alive++;
            }
        }
        return alive;
    }
}
