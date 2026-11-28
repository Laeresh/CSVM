using System;
using CSVM.Flight.Weapons;

namespace CSVM.Flight.Airframe;

/// <summary>One aircraft's weapons. They are the loadout and the pool it fires into, the ordnance,
/// the smoke screens, the carried turret gunners and the fire-control machine. The session and
/// the labs set the fit and the scripted triggers before the node enters the tree. The aircraft
/// builds <see cref="Fire"/> in <c>_Ready</c> and steps it.</summary>
public sealed class AircraftWeapons
{
    /// <summary><c>weapons.gunAmmoCap</c> (config.json) default: 0 = off, full stock gun capacity.
    /// A positive value caps every firable gun group's load to that many rounds. It is a testing knob
    /// for the low-ammo cases.</summary>
    public const int GunAmmoCapDefault = 0;

    /// <summary><c>weapons.ordnanceCap</c> (config.json) default: 0 = off, full stock pylon load,
    /// the same knob as <see cref="GunAmmoCapDefault"/>, for hardpoints instead of gun groups.</summary>
    public const int OrdnanceCapDefault = 0;

    /// <summary>This plane's stock loadout bound to its model, the gun groups (with independent
    /// ammo counters) and hardpoints the firing code draws from. Null disables weapons.</summary>
    public Loadout? Loadout { get; set; }

    /// <summary>The shared world's projectile/effect pool guns and hardpoints fire into. Null
    /// disables weapons.</summary>
    public ProjectilePool? Projectiles { get; set; }

    /// <summary>The FLYOUT-model rockets mounted under the wings, one per loaded pylon, hidden as
    /// each pylon's ammo depletes. Null when nothing could be mounted (viewer, or a chapter gamez
    /// lacking the prototype roots).</summary>
    public PylonOrdnance? Ordnance { get; set; }

    /// <summary>The world's smoke screens, which a <c>SMOKE_SCREEN</c> pylon lays into instead of
    /// spawning a round. Null in a session that runs no screens: the weapon then still spends its
    /// ammo and lays nothing.</summary>
    public SmokeScreens? SmokeScreens { get; set; }

    /// <summary>This plane's carried turret gunners, built by the rig assembler from the vehicle
    /// def's <c>turrets</c> block and ticked from the sim step. Empty on the six turretless
    /// airframes.</summary>
    public TurretController[] Turrets { get; set; } = Array.Empty<TurretController>();

    /// <summary>--infinite-ammo: guns/hardpoints fire without depleting (frictionless testing).</summary>
    public bool InfiniteAmmo { get; set; }

    /// <summary>--ammo=N: overrides both <c>weapons.gunAmmoCap</c> and <c>weapons.ordnanceCap</c> at
    /// rig build, so the low-ammo start survives <c>--det</c>. Null when the flag was absent.</summary>
    public int? AmmoCapOverride { get; set; }

    /// <summary>--fire: hold the gun trigger down (scripted screenshot / soak runs), as a scripted
    /// hold profile does for flight input.</summary>
    public bool AutoFire { get; set; }

    /// <summary>--fire-rockets: hold the rocket trigger down. Unlike a human pull (one rocket per
    /// press), this auto-repeats at the launch cooldown.</summary>
    public bool AutoFireRockets { get; set; }

    /// <summary>--gun-select=N: the gun selector's initial firable group (0-based; 0 = the first
    /// group, the default). Read once, when <see cref="Fire"/> is built.</summary>
    public int InitialGunSelect { get; set; }

    /// <summary>The fire-control state machine, built in the aircraft's <c>_Ready</c> with the
    /// loadout. Null before then and on a rig with no loadout.</summary>
    public FireControl? Fire { get; internal set; }

    /// <summary>The pylon the hardpoint selector points at, or -1 before fire control is built.</summary>
    public int SelectedPylon => Fire?.SelectedPylon ?? -1;

    /// <summary>Weapon lab: point the gun selector at a firable gun group (0-based, clamped), the
    /// programmatic twin of F3 / D-pad Right, which only cycles.</summary>
    public void SelectGunGroup(int index) => Fire?.SelectGunGroup(index);

    /// <summary>Weapon lab: point the hardpoint selector at a pylon (0-based, clamped), the
    /// programmatic twin of F5. Unlike F5 this lands on an EMPTY pylon too.</summary>
    public void SelectPylon(int index) => Fire?.SelectPylon(index);

    /// <summary>Every slot back to its full load and the fire machine reset. Runs before
    /// <see cref="Fire"/> exists too, which tops up the loadout alone.
    /// ⚠ Never clears <see cref="Projectiles"/>: it is the session's one shared pool.</summary>
    internal void Restock()
    {
        if (Loadout == null)
        {
            return;
        }
        foreach (var g in Loadout.Guns)
        {
            g.Ammo = g.Capacity;
        }
        foreach (var h in Loadout.Hardpoints)
        {
            h.Ammo = h.Capacity;
        }
        Fire?.Refill();
    }
}
