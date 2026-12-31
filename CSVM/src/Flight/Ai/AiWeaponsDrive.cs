using System;
using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Ai;

/// <summary>What the AI weapons drive reads off its own aircraft for one tick. That is the shooter
/// id its log lines name, the sim pose and velocity, and the fire control it selects a pylon on. It
/// also carries the selected gun group and the ordnance fit. A null fire control holds both weapon
/// classes, as the host passes for a rig with no pool to fire into.</summary>
public readonly record struct AiWeaponsShooter(
    int ShooterId,
    Vector3 Position,
    Vector3 Velocity,
    Basis Attitude,
    FireControl? Fire,
    GunGroup? SelectedGun,
    Loadout? Loadout,
    bool InfiniteAmmo);

/// <summary>One AI aircraft's weapons tick, run on the sim step before the fire step reads the
/// triggers. The gunner keeps or re-acquires its standing target through
/// <see cref="GunnerAcquisition"/> and solves the selected gun group's lead off the sim pose. The
/// rocketeer then walks the pylons against that same target and names the pylon it chose. Only
/// Pursue shoots, for both classes. It owns the pylon walk's list and the per-shooter breadcrumbs,
/// and holds no node: the host supplies one <see cref="AiWeaponsShooter"/> per tick.</summary>
public sealed class AiWeaponsDrive
{
    private const int VerdictLogCap = 12;          // verdict changes logged per shooter
    private const float LineRecheckS = 3f;         // how long a line-of-fire verdict stands (FUN_004b6820)

    private readonly GunnerAcquisition _acquisition;
    private readonly Func<Vector3, object, bool> _lineBlocked;
    private readonly List<RocketPylonView> _pylonViews = new();          // the AI rocketeer's pylon walk
    private bool _gunnerLoggedFire;              // verification breadcrumb: the AI gunner's first open fire
    private bool _rocketeerLoggedFire;           // verification breadcrumb: the AI's first ordnance launch
    private string _rocketeerLastVerdict = "";   // the last rocketeer verdict KEY logged, so a repeat is silent
    private int _rocketeerVerdictsLogged;        // capped per shooter: a flight of twelve must not flood the log
    private object? _lineTarget;                 // whom the standing line-of-fire verdict is for
    private bool _lineHeld;                      // that verdict: something stands in the line
    private float _lineRecheckIn;                // s until it is taken again

    /// <summary>Builds the drive over the aircraft's own target acquisition.
    /// <paramref name="lineBlocked"/> answers whether anything but the target stands between the
    /// aircraft and a point.</summary>
    public AiWeaponsDrive(GunnerAcquisition acquisition, Func<Vector3, object, bool> lineBlocked)
    {
        ArgumentNullException.ThrowIfNull(acquisition);
        ArgumentNullException.ThrowIfNull(lineBlocked);
        _acquisition = acquisition;
        _lineBlocked = lineBlocked;
    }

    /// <summary>One tick of <paramref name="pilot"/>'s gunner, then its rocketeer if it has one.
    /// <see cref="AiGunner.WantsFire"/> and <see cref="AiRocketeer.WantsFire"/> are current when it
    /// returns.</summary>
    public void Step(AiPilot pilot, AiGunner gunner, in AiWeaponsShooter shooter, float dt)
    {
        ArgumentNullException.ThrowIfNull(pilot);
        ArgumentNullException.ThrowIfNull(gunner);
        _lineRecheckIn -= dt;
        DriveGunner(pilot, gunner, shooter);
        // The ordnance half runs off the gunner's target, never its own acquisition. The two weapon
        // classes then cannot chase different aircraft, as the original's never do.
        if (pilot.Rocketeer is { } rocketeer)
            DriveRocketeer(pilot, rocketeer, gunner, shooter, dt);
    }

    // The gunner's one standing target of any class, which AiPilot reads as its pursuit quarry.
    private static object? StandingTarget(AiGunner gunner) => gunner.Target;

    // The target a clear line is asked for: any, a person included, because the original casts for every
    // target (FUN_004b6820). The remake leaves out a race bot's targets (AiGunner.FiresInAnyMode) and a
    // TARGETABLE round in flight, and the pool sweeps the rounds at both.
    private static object? LineTestedTarget(AiGunner gunner) =>
        gunner.FiresInAnyMode || gunner.Target is ProjectilePool.Flyout ? null : gunner.Target;

    // An evading pilot shoots too, through its maneuvers and between them (FUN_0041d9f0 calls the
    // trigger routine after either). The gates alone make a maneuver's fire rare.
    private static bool Shoots(AiPilot pilot) =>
        pilot.Machine is not { Mode: not (AiMode.Pursue or AiMode.Evade or AiMode.EvasiveManeuver) };

    // Whether the rounds at a line-tested target are decided as they are fired, or left to meet its hull.
    private static bool IsJudged(object target) => target switch
    {
        IFlownAircraft plane => !plane.IsHumanPiloted && plane.SphereHalfBox != Vector3.Zero,
        TurretController gun => gun.Site != null,
        _ => target is DestructibleRegistry.Instance or SurfaceVehicle,
    };

    // The original's zeppelin match (0x004b692d): a gun is silent at a gas bag whose armor refuses its rounds.
    // A bag off any hull carries no grade and reads as an original hull's.
    private static bool WastedOnGasbag(object? target, WeaponDef gun) =>
        target is DestructibleRegistry.Instance { Gasbag: true } bag
        && !GasbagGate.MayDamageGasbag(gun, bag.HullArmor ?? ArmorGrade.Heavy);

    // One AI-gunner tick: the acquisition keeps or re-acquires the standing target. The gunner then
    // gets the SELECTED gun group's weapon and muzzle midpoint, the sim pose (never the render
    // pose) and the target's state. AiGunner.WantsFire is then current when the fire step reads it.
    private void DriveGunner(AiPilot pilot, AiGunner gunner, in AiWeaponsShooter shooter)
    {
        gunner.HoldFire();
        if (shooter.Fire == null)
            return;
        if (!_acquisition.Step(gunner, out var targetPos, out var targetVel, out var targetFwd))
            return;
        // ⚠ Only an engagement or an evade shoots. Lay off holds fire deliberately (the rubber-band assist) even
        // though the target stays acquired in every mode. A race bot's gunner is the one exception.
        if (!Shoots(pilot) && !gunner.FiresInAnyMode)
            return;
        if (shooter.SelectedGun is not { } group || WastedOnGasbag(gunner.Target, group.Weapon))
            return;
        // The gates are read from the muzzles' middle, where the player's reticle also starts (FUN_00426570).
        // Each round is led again from its own barrel (AiGunner.ShotDirection).
        var muzzlePos = group.MuzzleMidpoint();
        // The engagement window is a property of the weapon slot, not of the pilot. A group whose AI
        // def authored one flies that one; a stock fit authors none and keeps the gunner's own.
        if (group.MinRangeM > 0f && group.MaxRangeM > 0f)
        {
            gunner.MinRangeM = group.MinRangeM;
            gunner.MaxRangeM = group.MaxRangeM;
        }
        gunner.Solve(muzzlePos, shooter.Velocity, shooter.Attitude,
            targetPos, targetVel, targetFwd,
            group.Weapon.Velocity ?? ProjectilePool.DefaultVelocity);
        if (gunner.WantsFire && LineTestedTarget(gunner) is { } quarry)
        {
            // ⚠ Never skip the line for a judged round: it tests nothing on its way, and computer pilots
            // would shoot through hills. A round at a person is swept, but the original casts for it too.
            if (LineHeld(gunner.InterceptPoint, quarry))
            {
                gunner.HoldFire();
                return;
            }

            if (IsJudged(quarry))
                gunner.JudgeOnSphere(shooter.Position, quarry);
        }

        if (gunner.WantsFire && !_gunnerLoggedFire)
        {
            _gunnerLoggedFire = true; // verification breadcrumb: the gates first opened
            Log.Info("flight",
                $"ai gunner: shooter {shooter.ShooterId} opens fire on {TargetPool.TargetLabel(StandingTarget(gunner))} at {shooter.Position.DistanceTo(targetPos):0} m ({group.Weapon.Id})");
        }
    }

    // The original's own cache: one cast per target every three seconds, and a new target takes a
    // fresh one. A verdict that says blocked holds fire until the next cast.
    private bool LineHeld(Vector3 intercept, object target)
    {
        if (!ReferenceEquals(_lineTarget, target) || _lineRecheckIn <= 0f)
        {
            _lineTarget = target;
            _lineRecheckIn = LineRecheckS;
            _lineHeld = _lineBlocked(intercept, target);
        }

        return _lineHeld;
    }

    // One AI-rocketeer tick. The lockout ages unconditionally: it is a vehicle timer, not one that
    // stops when the AI loses its target. The pylons are then walked against the GUNNER's target and
    // the decision names the pylon it chose. A DAMAGES_ZEPPELIN round then cannot be launched by a
    // cursor that disagrees with the gates that cleared it.
    private void DriveRocketeer(AiPilot pilot, AiRocketeer rocketeer, AiGunner gunner,
        in AiWeaponsShooter shooter, float dt)
    {
        rocketeer.Tick(dt);
        if (shooter.Fire is not { } fire || shooter.Loadout is not { Hardpoints.Count: > 0 } fit)
            return;
        if (!TargetPool.TryTargetGeometry(StandingTarget(gunner), out var targetPos, out var targetVel,
                out var targetFwd, out bool targetLive) || !targetLive)
            return;
        // ⚠ The same deliberate hold the guns take. The original also shoots in avoid crash and
        // stunned, so revisiting this is one change for both classes, not two.
        if (!Shoots(pilot))
            return;
        _pylonViews.Clear();
        for (int i = 0; i < fit.Hardpoints.Count; i++)
        {
            var hp = fit.Hardpoints[i];
            _pylonViews.Add(new RocketPylonView
            {
                Index = i,   // the list position FireControl selects by, not the 1-based pylon number
                DamagesZeppelin = hp.Weapon.DamagesZeppelin,
                Armed = hp.Armed(shooter.InfiniteAmmo),
                MountPos = hp.Pylon.GlobalPosition,
                RoundSpeed = hp.Weapon.Velocity ?? ProjectilePool.DefaultVelocity,
                RoundAccel = hp.Weapon.Acceleration ?? 0f,
                RoundRangeM = hp.Weapon.Range ?? 0f,
                MinRangeM = hp.MinRangeM,
                MaxRangeM = hp.MaxRangeM,
                RefireSeconds = hp.RefireSeconds,
            });
        }
        rocketeer.Solve(shooter.Position, shooter.Velocity, shooter.Attitude,
            targetPos, targetVel, targetFwd,
            targetIsGasbag: gunner.Target is DestructibleRegistry.Instance { Gasbag: true },
            _pylonViews);
        if (rocketeer.SelectedPylon >= 0)
            fire.SelectPylon(rocketeer.SelectedPylon);
        // Each CHANGE of verdict, a few per shooter. When a gasbag's gate reads open and nothing
        // launches, the log has to say which gate held it.
        if (_rocketeerVerdictsLogged < VerdictLogCap && rocketeer.LastVerdictKey.Length > 0
            && rocketeer.LastVerdictKey != _rocketeerLastVerdict)
        {
            _rocketeerLastVerdict = rocketeer.LastVerdictKey;
            _rocketeerVerdictsLogged++;
            Log.Info("flight",
                $"ai rocketeer: shooter {shooter.ShooterId} on {TargetPool.TargetLabel(StandingTarget(gunner))} at {shooter.Position.DistanceTo(targetPos):0} m: {rocketeer.LastVerdict}");
        }
        if (rocketeer.WantsFire && !_rocketeerLoggedFire)
        {
            _rocketeerLoggedFire = true; // verification breadcrumb: the ordnance gates first opened
            // pylon{Index}, never the list position the selection runs on. The fire step's launch line
            // names the hardpoint's OWN number. Two numbers for one pylon in adjacent lines read as the
            // wrong pylon firing.
            var hp = fit.Hardpoints[rocketeer.SelectedPylon];
            Log.Info("flight",
                $"ai rocketeer: shooter {shooter.ShooterId} launches at {TargetPool.TargetLabel(StandingTarget(gunner))} at {shooter.Position.DistanceTo(targetPos):0} m ({hp.Weapon.Id}, pylon{hp.Index})");
        }
    }
}
