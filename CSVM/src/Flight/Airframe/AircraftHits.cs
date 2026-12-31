using System;
using CSVM.Bindings;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Airframe;

/// <summary>What a round, a ram or an owner's mirrored ledger does to one aircraft. It spends the damage and
/// plays its stages, the shake, the incoming-fire shield and the struck glass. It decides no death. A spend that exhausts the
/// aircraft is answered, and <c>FlightController</c> ends it. Decodes: docs/org/vehicleDamage.md,
/// docs/org/weaponFire.md. Module entry: docs/architecture/Flight.md on
/// src/Flight/Airframe/AircraftHits.cs.</summary>
public sealed class AircraftHits
{
    // ANIM_STATE's RUNNING, the value AnimRuntime.AnimStateOf reports while an instance is live.
    internal const int AnimRunning = 2;

    private const float DodgedShare = 0.5f;    // what a dodged rocket or blast still costs

    private readonly ICombatAircraft _aircraft;
    private readonly AircraftPresentation _presentation;
    private readonly AircraftPresence _presence;
    private readonly CrashRig _crashRig;
    private readonly SeatModes _modes;
    private readonly SeatTargeting _targeting;
    private readonly PadRumble _rumble;
    private readonly Action<string> _onZoneStruck;

    private Random? _dodgeRng;                  // the sixth sense's own draws, null until its first
    private WarningShotCue? _warningShots;       // the incoming-fire shield's shipped accumulator
    private CanopyHoleCue? _canopyHoles;         // the canopy-glass cue's decoded cadence
    private Random? _canopyRng;                  // built on the first round that lands, not at Bind
    private int _projectileHitsLogged;           // verification breadcrumb: the first few hits log
    private int _cannonHitsLogged;               // the same for the cannon cues; see LogsCannonHit

    /// <summary>Builds the intake of <paramref name="aircraft"/>. <paramref name="onZoneStruck"/> gets the name of
    /// every zone a spend struck.</summary>
    public AircraftHits(ICombatAircraft aircraft, AircraftPresentation presentation, AircraftPresence presence,
        CrashRig crashRig, SeatModes modes, SeatTargeting targeting, PadRumble rumble, Action<string> onZoneStruck)
    {
        _aircraft = aircraft;
        _presentation = presentation;
        _presence = presence;
        _crashRig = crashRig;
        _modes = modes;
        _targeting = targeting;
        _rumble = rumble;
        _onZoneStruck = onZoneStruck;
    }

    /// <summary>Per-part hit points from the vehicle def's destroyable_parts.
    /// When set, collisions below the crash threshold damage the struck
    /// part and the plane flies on; null means any hit crashes.</summary>
    public PlaneDamage? Ledger { get; set; }

    /// <summary>The gun rounds landed on it, absorbed ones too.</summary>
    public int GunHitsTaken { get; private set; }

    /// <summary>Whether every hit spends nothing. It still lands and shakes the airframe.</summary>
    public bool SpendsNothing { get; set; }

    /// <summary>Builds the incoming-fire cues from the airframe's own figures.</summary>
    public void Bind(PlaneStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        _warningShots = new WarningShotCue(stats.WarningShotMax, stats.WarningShotDissipation, stats.WarningShotInterval);
        _canopyHoles = new CanopyHoleCue();
    }

    /// <summary>A fresh airframe: every part whole, the glass pristine and the shield armed.</summary>
    public void Reset()
    {
        Ledger?.Reset();       // every part back to full HP
        _canopyHoles?.Reset(); // pristine glass, which is what reset_bulletholes does at spawn
        _warningShots?.Reset(); // and a fresh airframe's shield, which the constructor arms
    }

    /// <summary>One projectile hit: maps it to the data part and spends the weapon's ARMOR_DAMAGE and
    /// HEALTH_DAMAGE through the ledger. Null for a round that spends nothing: an
    /// aircraft out of play or without a ledger, or a round the shield absorbed.</summary>
    public SpentHit? TakeRound(WeaponDef weapon, Vector3 impact, string colliderPart, int shooter, float damageScale)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        if (!_aircraft.InPlay)
            return null;
        if (weapon.IsCannon)
            GunHitsTaken++;
        // An armed rig is built before the first round lands, not on the kill. The damage stages
        // this hit may cross play out of it, and its wreck is what the hull becomes.
        _crashRig.Ensure();
        RecordAttacker(shooter);
        bool human = _aircraft.IsHumanPiloted;
        // The incoming-fire cues, gated as the original gates them: a CANNON round (0x004b9e7e) on
        // the pilot's own aeroplane. ⚠ Never dispatch these from the contact path. A scrape is
        // "I hit something" rather than "I was shot", and would make both readings wrong.
        bool absorbed = weapon.IsCannon && human && OnCannonHit();
        // Runs even with no damage data, so a plane nothing tracks HP for still visibly takes fire.
        // ⚠ Ahead of the absorb return on purpose. The original's own shake kick (0x004b9d26) sits
        // ahead of the arm, so an absorbed round still rocks the airframe.
        ShakeForRound(weapon, impact, damageScale);
        // The pad's half of the same event. Two effects, not one: the original splits a gun round
        // from everything else and gives each its own damage edge (docs/org/input.md).
        if (human)
        {
            float took = (weapon.ArmorDamage ?? 0f) * damageScale;
            _rumble.Play(weapon.Caliber.HasValue
                ? PadRumble.CannonHit(took)
                : PadRumble.OrdnanceHit(took));
        }
        // The shield took it. The original zeroes the damage pair (0x004b9ea4) and returns, so
        // nothing below this line runs: no armour spend, no hit marker, no kill test.
        if (absorbed)
            return null;
        // A dodged rocket still bursts at the plane, so it shakes and rumbles whole and costs half.
        if (!weapon.IsCannon && Dodges())
        {
            damageScale *= DodgedShare;
            Log.Info("weapons", $"P{_aircraft.PlayerIndex + 1} dodges half of {weapon.Id}");
        }

        if (Ledger is not { } ledger)
            return null;
        string dataPart = StruckPart(colliderPart, impact);
        // The steady-hand roll reads the pools the hit arrives at, so they are taken before the
        // spend moves them (docs/org/aiControlLaw.md, "The roll itself").
        float armorBefore = ledger.WholeArmor, healthBefore = ledger.WholeHealth;
        // Apply's answer is the struck zone, not the geometric guess: it may redirect a dead-zone
        // hit to a survivor (docs/org/vehicleDamage.md).
        var state = Spend(dataPart,
            (weapon.HealthDamage ?? 0f) * damageScale, (weapon.ArmorDamage ?? 0f) * damageScale);
        string struckPart = state?.Def.Name ?? dataPart;
        if (_projectileHitsLogged < 6)
        {
            _projectileHitsLogged++;
            string zone = state != null
                ? Log.Format($"armor={state.Armor:0.0}/{state.Def.MaxArmor:0} hp={state.Hp:0.0}/{state.Def.MaxHp:0} ")
                : string.Empty;
            Log.Info("weapons", $"shot hit P{_aircraft.PlayerIndex + 1} ({colliderPart}→{struckPart}): {weapon.Id} {zone}hull={ledger.WholeHealth:0.0}/{ledger.WholeHealthMax:0}");
        }
        // The decoded kill rule: whole-vehicle health current at or below zero, never a part
        // flag. The zone-less overflow can reach it, so it is tested on every hit.
        if (ledger.IsDestroyed)
            Log.Info("weapons", $"vehicle health exhausted ({struckPart} last), shot down by {weapon.Id}");
        return new SpentHit(struckPart, state, armorBefore, healthBefore, ledger.IsDestroyed);
    }

    /// <summary>The struck half of a ram: the striker's decoded pair spent through this aircraft's own ledger.
    /// Answers whether that exhausted it. A remote airframe takes nothing here, because its owner's own sweep
    /// resolves its half.</summary>
    public bool TakeRam(float armorDamage, float healthDamage, Vector3 impact, int striker)
    {
        if (!_aircraft.InPlay || Ledger is not { } ledger || _aircraft.RemoteOwned)
            return false;
        _crashRig.Ensure();
        string dataPart = StruckPart("center", impact);
        var state = Spend(dataPart, healthDamage, armorDamage);
        string struckPart = state?.Def.Name ?? dataPart;
        Log.Info("flight",
            $"rammed P{_aircraft.PlayerIndex + 1} by P{striker + 1} ({struckPart}): a={armorDamage:0.0} h={healthDamage:0.0} hull={ledger.WholeHealth:0.0}/{ledger.WholeHealthMax:0}");
        if (!ledger.IsDestroyed)
            return false;
        Log.Info("flight", $"vehicle health exhausted ({struckPart} last), rammed by P{striker + 1}");
        return true;
    }

    /// <summary>One spend through the ledger, the core every hit shares. A struck zone plays its stage and
    /// blinks its dial. The hull's stages run always, even for a zone-less spend.
    /// Answers the zone Apply settled on, which may be a redirect (docs/org/vehicleDamage.md).</summary>
    public PlaneDamage.PartState? Spend(string zone, float healthDamage, float armorDamage)
    {
        if (SpendsNothing)
            return null;
        var state = Ledger!.Apply(zone, healthDamage, armorDamage);
        if (state != null)
        {
            _presentation.Visuals?.OnPartDamage(state.Def.Name, state.HealthFraction);
            _onZoneStruck(state.Def.Name); // damage dial: hit zone blinks 5 s
        }

        _presentation.Visuals?.OnHullDamage(Ledger.SummaryHealthFraction);
        return state;
    }

    /// <summary>Plays the stages of a remote copy's ledger once its owner's numbers stand in it.
    /// <paramref name="wasFull"/> says whether the ledger was full before them. One full again
    /// is a restore, which takes the stages off. With <paramref name="zonesMirrored"/> false, the zones' stages stand where they are.
    /// Answers whether this was a restore.</summary>
    public bool ShowRemote(bool wasFull, bool zonesMirrored)
    {
        if (Ledger is not { } damage || !_aircraft.InPlay)
            return false;
        // A stage crossed while the rig is still pending is marked done with nothing played.
        _crashRig.Ensure();
        if (damage.IsFull)
        {
            if (wasFull)
                return false;
            _presentation.Visuals?.Reset();
            return true;
        }

        if (zonesMirrored)
        {
            foreach (var zone in damage.Zones)
                _presentation.Visuals?.OnPartDamage(zone.Def.Name, zone.HealthFraction);
        }

        _presentation.Visuals?.OnHullDamage(damage.SummaryHealthFraction);
        return false;
    }

    /// <summary>The incoming-fire block's tick (FUN_004b1340), which the original runs for the PLAYER's own
    /// aeroplane alone (0x0048985f). The shield charges on an interval that closed with a hit and drains on a quiet
    /// one. The same closed interval may open one of the five canopy hole defs, which draws the hole and sounds the
    /// glass.</summary>
    public void TickIncomingFire(float dt)
    {
        int hits = _warningShots?.Tick(dt) ?? 0;
        if (hits == 0 || _canopyHoles == null || _canopyRng == null || Ledger == null)
            return;
        if (_canopyHoles.TryOpenHole(Ledger.SummaryHealthFraction, _canopyRng) is not { } hole)
            return;
        string? variant = _presentation.Audio?.OnWindowHit();
        int drew = OpenCanopyHole(hole);
        // The breadcrumb the cue otherwise leaves only in the speakers and on the glass. It names
        // which pilot, which hole of the five and which of the three glass samples drew. It also
        // gives how many anim instances the def left running.
        Log.Info("weapons", $"canopy hole P{_aircraft.PlayerIndex + 1} bullet{hole} closed={_canopyHoles.ClosedCount} snd={variant ?? "none"} drew={drew}");
    }

    /// <summary>Runs one of the five <c>cockpit_bulletholes</c> defs through the crash rig and answers how many
    /// instances it started.</summary>
    public int OpenCanopyHole(int hole)
    {
        if (_presence.Model is not { } model || _crashRig.Runtime is not { } rig)
            return 0;
        // applyReset: false, the same rule every rig play follows. A RESET_STATE here would put the
        // already-open holes back behind the glass, which is reset_bulletholes' job at spawn.
        return rig.Play($"bullet{hole}", model, applyReset: false).Count;
    }

    /// <summary>Opens the first <paramref name="count"/> glass holes through the cue's own ledger. Answers the anim
    /// instances started, 0 for an AI, which draws no canopy.</summary>
    public int PresetCanopyHoles(int count)
    {
        if (!_aircraft.IsHumanPiloted || _canopyHoles == null)
            return 0;
        int drew = 0;
        for (int hole = 1; hole <= count && hole <= CanopyHoleCue.HoleCount; hole++)
            if (_canopyHoles.ForceOpen(hole))
                drew += OpenCanopyHole(hole);
        Log.Info("weapons", $"canopy holes preset P{_aircraft.PlayerIndex + 1} open={count} closed={_canopyHoles.ClosedCount} drew={drew}");
        return drew;
    }

    /// <summary>The AI half of a shake: one of the three <c>*_aishake</c> defs on the aircraft's own node. A
    /// person at the controls gets the camera block instead.
    /// ⚠ Refuse while ANY of the three runs, not just this one. The original keeps one handle per vehicle for
    /// all three (<c>FUN_00473430</c>'s <c>+0x6ec</c>), so a rocking aircraft ignores every request.</summary>
    public void PlayAiShake(string anim)
    {
        if (_presence.Model is not { } model || _crashRig.Runtime is not { } rig)
            return;
        foreach (var running in EffectCatalogue.AiShakeAnims)
        {
            if (rig.AnimStateOf(running) == AnimRunning)
                return;
        }
        rig.Play(anim, model, applyReset: false);
    }

    // The attacker queue (FUN_004b9770): whoever just shot this pilot goes to the END of the
    // queue `Next Enemy/Objective` walks backwards. The gate is a shooter on a DIFFERENT,
    // non-zero team, so a friendly-fire round records nothing.
    private void RecordAttacker(int shooter)
    {
        int team = _aircraft.Team;
        if (_targeting.Selection is { } selection && _aircraft.Weapons.Projectiles?.RigOfShooter(shooter) is { } attacker
            && attacker.Team != team && attacker.Team != AimAssist.NeutralTeam && team != AimAssist.NeutralTeam)
        {
            selection.RecordAttacker(attacker);
        }
    }

    // The data part an impact maps to, in the sim pose. ⚠ Not GlobalTransform: the render half may
    // hold an interpolated frame.
    private string StruckPart(string colliderPart, Vector3 impact)
    {
        var pose = new Transform3D(_aircraft.Attitude, _aircraft.WorldPosition);
        return PlaneDamage.MapStruckPart(colliderPart, pose.AffineInverse() * impact);
    }

    // The shake one round taken kicks (FUN_004b9bc0, docs/org/shakes.md "What a round taken
    // kicks"). A person gets a camera block sized by the round, anyone else an aishake def. The
    // camera half reads the flags in the original's order: CANNON, HIGH_EXPLOSIVE, SHAKES_CAMERA.
    // A splash share's burst distance is the falloff inverted.
    private void ShakeForRound(WeaponDef weapon, Vector3 impact, float damageScale)
    {
        if (!_aircraft.IsHumanPiloted)
        {
            float distanceSq = damageScale < 1f
                ? (1f - damageScale) * (weapon.ImpactProximitySqM ?? 0f)
                : (impact - _aircraft.WorldPosition).LengthSquared();
            PlayAiShake(EffectCatalogue.AiShakeForHit(weapon.HighExplosive, distanceSq));
            return;
        }
        if (weapon.IsCannon)
            _presentation.Shake?.BulletHit((weapon.Caliber ?? 0) * _aircraft.Bonus.HitShake, weapon.HighExplosive);
        else if (weapon.ShakesCamera && !weapon.HighExplosive)
            _presentation.Shake?.ExplosionAt(damageScale * _aircraft.Bonus.HitShake);
        else
            _presentation.Shake?.MissileHit((weapon.ArmorDamage ?? 0f) * damageScale * _aircraft.Bonus.HitShake,
                (weapon.HealthDamage ?? 0f) * damageScale * _aircraft.Bonus.HitShake, weapon.HighExplosive);
    }

    // Whether this pilot's sixth sense dodges the hit now landing. ⚠ A draw stream of its own, made at the first hit a rated
    // pilot takes, so no other draw moves.
    private bool Dodges() =>
        _aircraft.Bonus.Dodge > 0f && (_dodgeRng ??= Rng.NewSystemRandom(Rng.Dodge)).NextDouble() < _aircraft.Bonus.Dodge;

    // One gun round landed on this pilot. It always counts toward the block's interval, and the
    // shield decides which of the two cues answers it. While the shield is armed the round is
    // absorbed and the pass cue rings. Otherwise the ricochet does, and the damage goes on to be
    // spent. The draw stream is built here rather than at Bind so a pilot nobody shoots at
    // consumes none of it. Answers whether the round was absorbed.
    private bool OnCannonHit()
    {
        _canopyRng ??= Rng.NewSystemRandom(Rng.Weapons);
        _warningShots?.RegisterHit();
        // ⚠ A Dogfight pane carries no shield, which is the original's own networked-session rule:
        // one that ate the other pilot's gunfire would decide the fight. Co-op keeps it on every
        // human pane, the AI's warning shots being what it exists for. docs/org/weaponFire.md.
        bool shielded = _modes.Match == null && _warningShots is { Absorbs: true };
        if (shielded || Dodges())
        {
            string? pass = _presentation.Audio?.OnWarningShot();
            // The breadcrumb the cue otherwise leaves only in the speakers: which pilot, how full
            // the shield is, and which of the three pass samples drew.
            if (LogsCannonHit())
                Log.Info("weapons", $"{(shielded ? "warning shot" : "dodged round")} P{_aircraft.PlayerIndex + 1} intensity={_warningShots?.Intensity ?? 0f:0.00} snd={pass ?? "none"}");
            return true;
        }
        if (_presentation.Audio?.OnBulletHit() is { } variant && LogsCannonHit())
            Log.Info("weapons", $"bullet hit P{_aircraft.PlayerIndex + 1} snd={variant}");
        return false;
    }

    // The first few cannon hits always log. Past that a hit logs only under weapons debug, because a
    // sustained volley would flood the file. The cue suite turns debug on to count every one.
    private bool LogsCannonHit()
    {
        if (_cannonHitsLogged >= 6)
            return Log.ConsoleShows("weapons", Log.Level.Debug);
        _cannonHitsLogged++;
        return true;
    }
}
