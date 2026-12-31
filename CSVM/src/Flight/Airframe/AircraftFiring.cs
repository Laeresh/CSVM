using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Bindings;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>Performs what one step of <see cref="FireControl"/> decides: the rounds out of their muzzles, the
/// ordnance off its pylon, the gun loop and the dry cues. It owns the firable guns in slot order and each barrel's
/// aim assist. ⚠ The assist scatters from the shared weapons stream, so the order of the rounds decides their
/// directions. Module entry: docs/architecture/Flight.md on src/Flight/Airframe/AircraftFiring.cs.</summary>
public sealed class AircraftFiring
{
    private const float RemoteGunLeaseFloorS = 0.25f; // shortest hold a fire event gives a copy's gun loop, s

    private readonly ICombatAircraft _aircraft;
    private readonly AircraftWeapons _weapons;
    private readonly AircraftPresentation _presentation;
    private readonly AircraftPresence _presence;
    private readonly SeatTargeting _targeting;
    private readonly PadRumble _rumble;
    private readonly AimCandidateSet _candidates = new(); // rebuilt once per step that fires a gun
    private readonly RandomNumberGenerator _rng = Rng.Stream(Rng.Weapons); // the assist's 1° launch scatter

    private GunGroup[] _guns = Array.Empty<GunGroup>();   // firable gun groups in Fire's slot order
    private GunAimSlot[][] _aimSlots = Array.Empty<GunAimSlot[]>(); // per gun group, one slot per muzzle
    private bool _gunLoopOn;                     // the firing loop sound is currently playing
    // Verification breadcrumbs: each logs once, or the first few times.
    private bool[] _gunLogged = Array.Empty<bool>();
    private bool _snapLogged;
    private bool _candidatesLogged;

    public AircraftFiring(ICombatAircraft aircraft, AircraftPresentation presentation, AircraftPresence presence,
        SeatTargeting targeting, PadRumble rumble)
    {
        ArgumentNullException.ThrowIfNull(aircraft);
        _aircraft = aircraft;
        _weapons = aircraft.Weapons;
        _presentation = presentation;
        _presence = presence;
        _targeting = targeting;
        _rumble = rumble;
    }

    /// <summary>Raised for every round that leaves the aircraft, its turrets' included: the weapon, the point, the
    /// direction and how far a judged round lands.</summary>
    public event Action<WeaponDef, Vector3, Vector3, float?>? WeaponFired;

    /// <summary>The rounds its own guns have fired, a carried gunner's left out.</summary>
    public int GunRoundsFired { get; private set; }

    /// <summary>The ordnance it has launched.</summary>
    public int OrdnanceLaunched { get; private set; }

    /// <summary>The selected firable gun group, the one the trigger fires. Null with no fire control, no
    /// group at the selected index, or no muzzle on it. The pipper, the bracket gate and the AI
    /// gunner all read this one answer.</summary>
    public GunGroup? SelectedGun
    {
        get
        {
            if (_weapons.Fire is not { GunSel: >= 0 } fire || fire.GunSel >= _guns.Length)
                return null;
            var g = _guns[fire.GunSel];
            return g.Muzzles.Count > 0 ? g : null;
        }
    }

    /// <summary>The direction an ordnance round leaves along (docs/org/ordnanceTypes.md, "Who aims ordnance, and
    /// who does not"). A human's comes from the aircraft's own basis axis, negated, or taken as-is for a
    /// <c>REAR</c> weapon, with the mount giving the spawn position alone. An AI's is the mount's
    /// clamped aim in world space. Null keeps the mount's own axis, which is what an AI with no
    /// rocketeer to clamp an aim has. No ordnance round of either shooter is aim-assisted.</summary>
    public static Vector3? OrdnanceLaunchDir(bool humanPiloted, Basis planeBasis, bool rear,
        Vector3? mountAimWorld) =>
        humanPiloted ? (rear ? planeBasis.Z : -planeBasis.Z) : mountAimWorld;

    /// <summary>Builds the fire control over <paramref name="loadout"/>, with one firing slot per firable gun
    /// group and the testing caps on every load. Answers the number of gun groups.</summary>
    public int Arm(Loadout loadout)
    {
        ArgumentNullException.ThrowIfNull(loadout);
        _guns = loadout.FirableGuns.ToArray();
        // --ammo=N wins over weapons.gunAmmoCap so the knob survives --det, which drops config.json.
        int gunCap = _weapons.AmmoCapOverride ?? Config.GetInt("weapons.gunAmmoCap", AircraftWeapons.GunAmmoCapDefault);
        if (gunCap > 0)
        {
            foreach (var g in _guns)
            {
                g.Capacity = Mathf.Min(g.Capacity, gunCap);
                g.Ammo = g.Capacity;
            }
        }
        // weapons.ordnanceCap / --ammo=N: the pylon equivalent of the gun cap above, same pattern.
        int ordnanceCap = _weapons.AmmoCapOverride ?? Config.GetInt("weapons.ordnanceCap", AircraftWeapons.OrdnanceCapDefault);
        if (ordnanceCap > 0)
        {
            foreach (var h in loadout.Hardpoints)
            {
                h.Capacity = Mathf.Min(h.Capacity, ordnanceCap);
                h.Ammo = h.Capacity;
            }
        }
        // The state machine sees the loadout through its node-free slot views; --gun-select
        // (0-based group index, clamped) seeds its cursor.
        _weapons.Fire = new FireControl(_guns, loadout.Hardpoints,
            _weapons.AutoFireRockets, _weapons.InfiniteAmmo, _weapons.InitialGunSelect, loadout.PylonStepOrder)
        {
            RateFactor = _aircraft.Bonus.FireRate,
        };
        _gunLogged = new bool[_guns.Length];

        // One aim-assist slot per muzzle, seeded to "no assist": both directions are local forward.
        // The original's slots start unused, and its forget pass alone reaches the same state.
        double now = GameClock.Current?.Time ?? 0.0;
        _aimSlots = new GunAimSlot[_guns.Length][];
        for (int gi = 0; gi < _guns.Length; gi++)
        {
            var slots = new GunAimSlot[_guns[gi].MuzzleCount];
            for (int mi = 0; mi < slots.Length; mi++)
            {
                slots[mi] = new GunAimSlot
                {
                    Active = true,
                    Smoothed = AimAssist.LocalForward,
                    Target = AimAssist.LocalForward,
                    LastUpdate = now,
                };
            }
            _aimSlots[gi] = slots;
        }
        return _guns.Length;
    }

    /// <summary>The assist's forget and catch-up pass (docs/org/aim-assist.md "Per frame"), for a person's guns.
    /// ⚠ Run it on the state before the shot: a round out this frame restamps the slot's last update.</summary>
    public void StepAim(FlightModel model, float dt)
    {
        if (!_aircraft.IsHumanPiloted)
            return;
        double now = GameClock.Current?.Time ?? 0.0;
        foreach (var slots in _aimSlots)
            AimAssist.Tick(slots, now, dt, model.Stats.StickyBulletForgetInterval, model.Stats.StickyBulletCatchupRate);
    }

    /// <summary>Performs one step's decisions against the engine. Rounds leave their live muzzle nodes with the
    /// aircraft's velocity.</summary>
    public void Perform(FireOutcome outcome, in FiringContext context)
    {
        var inheritVel = _aircraft.WorldVelocity;
        // Built ONCE for this tick's rounds, not per barrel: the same four lists feed every muzzle.
        if (outcome.GunShots.Count > 0 && _weapons.Projectiles is { } pool)
            GatherCandidates(pool, context);
        var planeBasis = _aircraft.Node.GlobalTransform.Basis.Orthonormalized();
        FireGuns(outcome, context, planeBasis, inheritVel);
        if (outcome.RocketPylon >= 0)
            Launch(_weapons.Loadout!.Hardpoints[outcome.RocketPylon], context.MountAim, planeBasis, inheritVel);
        PlayCues(outcome);
    }

    /// <summary>Reports one round fired by something the aircraft carries, a turret's gun, whose spawn happens
    /// elsewhere.</summary>
    public void Report(WeaponDef weapon, Vector3 origin, Vector3 direction) =>
        WeaponFired?.Invoke(weapon, origin, direction, null);

    /// <summary>A gun round of the copy's owner, which keeps the copy's positional gun loop sounding for a
    /// lease. A weapon with no loop keys nothing.</summary>
    public void HearRemote(WeaponDef weapon)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        if (!weapon.IsGun || weapon.LoopedSoundName == null)
            return;
        // Two round intervals bridge a late event. The floor covers rounds that arrive in
        // batches at this machine's network poll.
        float lease = weapon.FireRate > 0f ? Mathf.Max(RemoteGunLeaseFloorS, 2f / weapon.FireRate) : RemoteGunLeaseFloorS;
        _gunLoopOn = true;
        _presentation.WeaponAudio?.RenewGunLoop(weapon.LoopedSoundName, lease);
    }

    /// <summary>Ends the gun loop if it sounds.</summary>
    public void StopGunLoop()
    {
        if (!_gunLoopOn)
            return;
        _gunLoopOn = false;
        _presentation.Audio?.StopGunLoop();
        _presentation.WeaponAudio?.StopGunLoop();
    }

    // The four lists a person's guns may snap onto.
    private void GatherCandidates(ProjectilePool pool, in FiringContext context)
    {
        _candidates.Clear();
        // A racer's rounds reach no aircraft, so its assist must not bend them toward one.
        if (!_aircraft.Racing)
            pool.CollectAircraft(_candidates);
        context.SurfaceVehicles?.CollectVehicles(_candidates);
        pool.CollectTurrets(_candidates);
        pool.CollectFusedOrdnance(_candidates);
        if (context.Structures != null)
            _candidates.AddStructures(context.Structures);
        if (_candidatesLogged)
            return;
        _candidatesLogged = true;
        // The nearest structure's range comes with the count on purpose. A registry whose anchors
        // carry no world transform reports its full count and sits at the world origin, untargetable.
        float nearest = float.MaxValue;
        foreach (var s in _candidates.Structures)
            nearest = Mathf.Min(nearest, s.Position.DistanceTo(context.Model.Position));
        string nearestPart = _candidates.Structures.Count > 0
            ? Log.Format($", nearest structure {nearest:0} m")
            : string.Empty;
        Log.Info("weapons", $"gun aim assist: candidates vehicles={_candidates.Vehicles.Count} turrets={_candidates.Turrets.Count} structures={_candidates.Structures.Count} ordnance={_candidates.Ordnance.Count}{nearestPart}");
    }

    private void FireGuns(FireOutcome outcome, in FiringContext context, Basis planeBasis, Vector3 inheritVel)
    {
        double now = GameClock.Current?.Time ?? 0.0;
        foreach ((int gi, int mi) in outcome.GunShots)
        {
            var g = _guns[gi];
            var muzzle = g.Muzzles[mi];
            var aimDir = GunDirection(g.Weapon, gi, mi, muzzle, context, planeBasis, inheritVel, now, out var judged);
            _weapons.Projectiles!.Spawn(g.Weapon, muzzle.GlobalTransform, inheritVel, _aircraft.PlayerIndex, muzzle, aimDir, _aircraft.Team, judged: judged);
            GunRoundsFired++;
            // The assisted direction, not the barrel's. Every other machine spawns the round this
            // machine decided on rather than re-running a scan against its own world.
            WeaponFired?.Invoke(g.Weapon, muzzle.GlobalPosition, aimDir, judged?.LandsAtM);
            // One of three effects by calibre, each restarted per round. The original's loop is
            // infinite and its own timer stops it 0.3 s after the last shot.
            if (_aircraft.IsHumanPiloted)
            {
                // The firing buzz is the player's alone. The original's AI twin of it sits inside
                // the player branch (0x004b6e13), so it never plays.
                _presentation.Shake?.FireBullet(g.Weapon.Caliber ?? 0f);
                _rumble.Play(PadRumble.GunFire(g.Weapon.Caliber ?? 0f));
            }
            if (!_gunLogged[gi])
            {
                _gunLogged[gi] = true;
                string muzzles = string.Join(", ", g.Muzzles.Select(m => $"{BuiltNode.NameOf(m)} {PlaneFramed(m.GlobalPosition)}"));
                Log.Info("weapons", $"gun group {gi + 1} ({g.Mount}, {g.Weapon.Caliber ?? 0}-cal {g.Weapon.Id}) firing on {_aircraft.NodeName} from {muzzles}");
            }
        }
    }

    // One gun round's launch direction: the per-muzzle aim assist through
    // AimAssist.FireDirection, which restamps this barrel's slot so the forget timer
    // runs from the last SHOT. ⚠ Gated on a person flying, not on pane 1: every CSVM
    // pane is a human pilot, so every pane is assisted. An AI plane's round leaves along the
    // gunner's lead instead; a gunner-less AI and a barrel with no slot fall back to the muzzle
    // axis.
    private Vector3 GunDirection(WeaponDef weapon, int gi, int mi, Node3D muzzle, in FiringContext context,
        Basis planeBasis, Vector3 inheritVel, double now, out JudgedRound? judged)
    {
        judged = null;
        var muzzleXf = muzzle.GlobalTransform;
        if (!_aircraft.IsHumanPiloted)
        {
            return context.Gunner is { WantsFire: true } gunner
                ? gunner.ShotDirection(muzzleXf.Origin, out judged)
                : -muzzleXf.Basis.Z.Normalized();
        }
        var slots = gi >= 0 && gi < _aimSlots.Length ? _aimSlots[gi] : null;
        if (slots == null || mi < 0 || mi >= slots.Length)
            return -muzzleXf.Basis.Z.Normalized();
        float range = weapon.Range ?? 0f;
        var stats = context.Model.Stats;
        var scan = new AimScan
        {
            MuzzlePosition = muzzleXf.Origin,
            ShooterVelocity = inheritVel,
            // Alignment is measured against the PLANE's nose, not this muzzle's axis. The engine
            // scores every candidate against the airframe's own forward row.
            Forward = -planeBasis.Z,
            Team = _aircraft.Team,
            Speed = weapon.Velocity ?? ProjectilePool.DefaultVelocity,
            RangeSquared = range * range,
            ConeCos = AimAssist.WeaponConeCos(weapon),
            DistFactor = stats.StickyBulletDistFactor,
            Self = _aircraft,
        };
        var dir = AimAssist.FireDirection(ref slots[mi], scan, _candidates, planeBasis, now,
            stats.StickyBulletInaccuracy, _rng, out var found, _targeting.AimAssistLevel);
        if (found.Found && !_snapLogged)
        {
            _snapLogged = true;
            Log.Info("weapons", $"gun aim assist: P{_aircraft.PlayerIndex + 1} snapped onto {found.Kind} (score {found.Score:0.000}, {found.TimeOfFlight * (weapon.Velocity ?? ProjectilePool.DefaultVelocity):0} m out)");
        }
        return dir;
    }

    private void Launch(Hardpoint hp, Vector3? mountAim, Basis planeBasis, Vector3 inheritVel)
    {
        bool human = _aircraft.IsHumanPiloted;
        var aim = OrdnanceLaunchDir(human, planeBasis, hp.Weapon.Rear, mountAim);
        // A SMOKE_SCREEN weapon spawns no round: the original's launch branch builds a world
        // object carrying the weapon's TIME instead. It skips the spawn that would have
        // played the FIRE row's sound and animation. Ammo and the fire clock are already spent.
        if (hp.Weapon.SmokeScreenTime is { } screenTime)
        {
            _weapons.SmokeScreens?.Lay(_aircraft, screenTime);
        }
        else
        {
            _weapons.Projectiles!.Spawn(hp.Weapon, hp.Pylon.GlobalTransform, inheritVel, _aircraft.PlayerIndex, hp.Pylon,
                aim, _aircraft.Team, _aircraft.HeldTarget);
        }
        // Sent for a smoke launch too, so every other machine lays the screen behind its copy.
        // A missing aim vector takes the spawn's own fallback, so another machine's round
        // leaves down the direction this one gave it.
        WeaponFired?.Invoke(hp.Weapon, hp.Pylon.GlobalPosition,
            aim ?? -hp.Pylon.GlobalTransform.Basis.Z.Normalized(), null);
        // After the spawn branch, so a SMOKE_SCREEN launch rumbles too. The cue hangs on the
        // pylon firing, where the original hangs it, not on a round appearing.
        if (human)
            _rumble.Play(PadRumble.Launch(hp.Weapon.Torpedo, hp.Weapon.Rear));
        if (OrdnanceLaunched++ < 12)
        {
            Log.Info("weapons", $"rocket: {_aircraft.NodeName} launched {hp.Weapon.Id} ({hp.Weapon.Name}) from pylon{hp.Index} {PlaneFramed(hp.Pylon.GlobalPosition)}, {(_weapons.InfiniteAmmo ? "∞" : hp.Ammo.ToString(CultureInfo.InvariantCulture))} left on that pylon");
        }
    }

    // Exactly one of the two voices is built per rig, so both lines run and the null one no-ops. A pilot
    // hears their own guns flat, and every other aircraft's come from where it is.
    private void PlayCues(FireOutcome outcome)
    {
        // Started every wanted frame. The voice rebuilds only when the name changes, which is how a
        // mid-burst group switch swaps the loop.
        if (outcome.GunLoopWanted)
        {
            _gunLoopOn = true;
            _presentation.Audio?.StartGunLoop(outcome.GunLoopSound);
            _presentation.WeaponAudio?.StartGunLoop(outcome.GunLoopSound);
        }
        else
        {
            StopGunLoop();
        }
        if (outcome.GunDryCue)
            PlayEmptyClip();
        if (outcome.RocketDryCue)
        {
            PlayEmptyClip();
            Log.Info("weapons", $"rocket: {_aircraft.NodeName} dry pull, all pylons empty, empty-clip cue");
        }
    }

    private void PlayEmptyClip()
    {
        _presentation.Audio?.PlayEmptyClip();
        _presentation.WeaponAudio?.PlayEmptyClip();
    }

    // A launch point in the airframe's own frame, the one rig.json and --dump-markers use.
    private string PlaneFramed(Vector3 world)
    {
        var p = _presence.Model?.ToLocal(world) ?? _aircraft.Node.ToLocal(world);
        return Log.Format($"({p.X:0.00},{p.Y:0.00},{p.Z:0.00})");
    }
}
