using System;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using Godot;

namespace CSVM.Flight.Ai;

/// <summary>The AI's forward-gun gunnery: the lead-sphere accuracy model and the fire gates,
/// decoded in docs/org/aiPilot/aiWeapons.md, with their authored values in
/// docs/formats/ai-rosters.md (<c>ai_skill_parameters</c>) and docs/formats/vehicle.md
/// (<c>gun_pitch</c>/<c>gun_yaw</c>). Per sim tick the host
/// <see cref="FlightController"/> hands it the fire geometry (<see cref="Solve"/>); the gunner
/// answers with the trigger (<see cref="WantsFire"/>) and the lead direction, perturbed inside
/// the dead-eye cone (<see cref="ShotDirection"/>, one draw per shot). The lead solve is
/// <see cref="AimAssist.TryIntercept"/>, the same constant-velocity solver the player assist and
/// the turret gunners consume.
/// ⚠ <see cref="Target"/> is a plain mutable field by design: the original's mission script
/// retargets an AI at runtime, so orders are never read-once.</summary>
public sealed class AiGunner
{
    /// <summary>How long a picked target is held before the pool is swept again, seconds. The
    /// engine's own hard constant: <c>FUN_004b0f20</c> writes <c>now + 20.0</c> to <c>+0x94c</c>
    /// every time a target is taken, and no def authors it (docs/org/aiPilot.md, "A standing
    /// target is sticky for 20 seconds").</summary>
    public const float TargetHoldSeconds = 20f;

    /// <summary>The shipped forward-gun traverse limit: <c>gun_pitch</c>/<c>gun_yaw</c> are
    /// <c>[-11, 11]</c> degrees on every AI aircraft def (docs/formats/vehicle.md).
    /// ⚠ These CLAMP the aim, they do not veto the shot: what fires is the residual left over
    /// after clamping, against <see cref="AimQualityCos"/> (docs/org/aiPilot/aiWeapons.md).</summary>
    public const float GunConeHalfAngleDeg = 11f;

    /// <summary>The gun aim-quality gate: the clamped mount aim must sit within
    /// <c>acos(0.9848)</c>, 10°, of the lead direction. The original's own literal, per weapon
    /// class, ordnance takes the tighter <see cref="AiRocketeer.AimQualityCos"/>.</summary>
    public const float AimQualityCos = 0.9848f;

    /// <summary>The squared radius, m², of the original's sphere round a turret, a structure or a gas bag.
    /// It is the same for every size (<c>0x004a59a0</c>, the float at <c>0x00608860</c>). A vehicle whose
    /// model has no <c>healthy</c> node takes it too (<c>0x004a5dc0</c>).</summary>
    public const float GroundSphereRadiusSquared = 225f;

    /// <summary>The standing target of any class (a <see cref="FlightController"/>, a
    /// <see cref="TurretController"/> or a <see cref="DestructibleRegistry.Instance"/>), mutable
    /// at any time; null with <see cref="AutoTarget"/> set lets the host re-acquire through
    /// <see cref="AiTargetRanking"/>. <see cref="AiPilot.Next"/> reads it as its pursuit quarry
    /// through <see cref="PursuitQuarry.Of"/>. ⚠ Never split this back into an aircraft field and
    /// a ground one: that split kept every pilot on its net while its gunner aimed at the zeppelin.</summary>
    public object? Target;

    /// <summary>Re-acquire through the D12 ranking when <see cref="Target"/> is null or dead.
    /// Off, a cleared target simply holds fire, an explicitly ordered gunner.</summary>
    public bool AutoTarget = true;

    /// <summary>Whether the guns fire in every mode, not only in pursuit. Remake-only: a stunt race
    /// bot's, whose one target is a structure on or beside the zone it runs on rails. Its rounds are
    /// swept against any target and take no line test.</summary>
    public bool FiresInAnyMode;

    /// <summary>Whether the pilot has broken off: no quarry is held or taken while it stands. The
    /// pilot sets it each step from its rearm run (<see cref="AiPilot.RearmOrder"/>), so a launch's
    /// <see cref="AutoTarget"/> is never touched and comes back as it was.</summary>
    public bool Disengaged;

    /// <summary>Game time the standing target's hold runs out, after which the host sweeps the
    /// pool again (<see cref="TakeTarget"/>). Settable so a suite can force the expiry rather
    /// than sim twenty seconds.</summary>
    public double TargetHoldUntil;

    /// <summary>The rank inputs the picker won <see cref="Target"/> on, re-scored each tick at
    /// the target's live position while the hold stands. Meaningful only while
    /// <see cref="TargetRankFor"/> is the standing target.</summary>
    public RankedTargetCandidate TargetRank;

    /// <summary>What <see cref="TargetRank"/> was taken for. A target written straight onto
    /// <see cref="Target"/> (a mission-script order, an airframe swap's replacement) leaves this
    /// behind, which is how the host tells an ordered target from a picked one.</summary>
    public object? TargetRankFor;

    /// <summary>The roster's assigned target (slot 6, <c>primary_target</c>), by node name,
    /// mutable, the mission-script seam. A live hostile inside the attack radius is picked outright,
    /// tried every tick. Ranking takes over while it is dead, out of reach or held by three other pilots
    /// (<see cref="GunnerAcquisition"/>). <c>"player"</c> resolves to the nearest human-piloted aircraft
    /// with a place left. Null/empty = none.</summary>
    public string? PrimaryTargetName;

    /// <summary>The roster's <c>rating_biases</c> (slot 33), mutable; null = none. Matched
    /// against candidate node names by <see cref="AiTargetRanking.ObjectiveBiasFor"/>. An
    /// <c>--ai</c>/egen spawn carries no roster block and so no biases, the documented gap
    /// until mission spawns attach roster identities.</summary>
    public System.Collections.Generic.IReadOnlyList<Mech3.AiRatingBias>? RatingBiases;

    /// <summary>Whether the ranking gives a human-piloted candidate the decoded player weight
    /// (<see cref="AiTargetRanking.PlayerWeight"/>) over the base one. The campaign, Instant Action
    /// and <c>--ai=</c> keep it; a bot seat's pilot is armed with it off, because a Dogfight ranks
    /// every pilot alike. ⚠ Gate the weight here, never on
    /// <see cref="FlightController.IsHumanPiloted"/>, which the aim assist, the flight model's force
    /// path and the <c>"player"</c> role also read.</summary>
    public bool PlayersPreferred = true;

    /// <summary>Whether this gunner opts out of <see cref="AiTargetRanking.AircraftFirst"/>, ranking
    /// turrets and structures beside aircraft as the decoded picker does. Off by default; only a career
    /// ground defence's raider sets it, so it goes for the site while the gang is near (phase 4 B19).</summary>
    public bool StructuresWithAircraft;

    /// <summary>Dead-eye aim-error cone half-angle, degrees, <c>ai_skill_parameters</c>'s
    /// <c>dead_eye_angle</c> at the pilot's rating (4.0° at 1, 1.45° at 9; the default is the
    /// worst rating, matching the 89 shipped mook blocks whose only authored skill is
    /// <c>dead_eye 1</c>).</summary>
    public float DeadEyeAngleDeg = 4f;

    /// <summary>Quick-draw shot-acceptance cone half-angle off the target's nose/tail axis,
    /// degrees, <c>quick_draw_angle</c> at the pilot's rating (50° at 1, 89° at 9). The
    /// same-named <c>quick_draw_chance</c> is not a gun term at all: it is the per-launch
    /// ordnance roll (docs/org/aiPilot/aiWeapons.md), so nothing here consumes it. The cone's
    /// aircraft-against-aircraft scope is on <see cref="QuickDrawAccepts"/>.</summary>
    public float QuickDrawAngleDeg = 50f;

    /// <summary>Traverse yaw half-limit, degrees (<c>gun_yaw</c>).</summary>
    public float GunYawLimitDeg = GunConeHalfAngleDeg;

    /// <summary>Traverse pitch half-limit, degrees (<c>gun_pitch</c>).</summary>
    public float GunPitchLimitDeg = GunConeHalfAngleDeg;

    /// <summary>The engagement window, metres: the separation the gun is willing to shoot
    /// across. Authored per weapon slot in the vehicle def's <c>weapons</c> tuple, and 1 to 900 m
    /// on every AI gun the game ships (docs/org/aiPilot/aiWeapons.md). A gun group bound from an AI
    /// def carries its own window and replaces these. The floor is authored, not a sentinel.</summary>
    public float MinRangeM = 1f;

    /// <summary>The engagement window's far end, metres (see <see cref="MinRangeM"/>).</summary>
    public float MaxRangeM = 900f;

    private readonly RandomNumberGenerator _rng;
    private Basis _frame;                 // the airframe's attitude at the last solution
    private Vector3 _leadPoint;           // where that solution's round meets the target, in the shooter's moving frame
    private object? _judgedOn;            // whose sphere this solution's rounds are judged on; null = swept
    private Vector3 _judgedFrom;          // the shooter's position, where that judgement measures from

    public AiGunner(RandomNumberGenerator rng)
    {
        _rng = rng;
    }

    /// <summary>The standing target when it is an aeroplane, or null: the shape the combat voice
    /// and the airframe swap read.</summary>
    public FlightController? AircraftTarget => Target as FlightController;

    /// <summary>True when this tick's geometry passed every fire gate, the AI's trigger.</summary>
    public bool WantsFire { get; private set; }

    /// <summary>The world-space intercept point of the last solution, where the target will be as the
    /// round arrives. A judged round lands here, and its line of fire is cast to here.
    /// ⚠ Never lead a round with it. It carries the shooter's velocity, and so does the round.</summary>
    public Vector3 InterceptPoint { get; private set; }

    /// <summary>The quick-draw gate at an explicit cone, so <see cref="AiRocketeer"/> runs this
    /// implementation rather than a second copy: the original applies the quick draw once at the
    /// top of the fire decision, ahead of the weapon walk, so it governs both weapon classes.
    /// The instance overload below is the gun's own call, at this gunner's cone.</summary>
    public static bool QuickDrawAccepts(Vector3 ownPos, Vector3 targetPos, Vector3 targetForward,
        float angleDeg)
    {
        var away = ownPos - targetPos;
        if (away.LengthSquared() < 1e-6f || targetForward.LengthSquared() < 1e-6f)
            return true;
        // |cos| covers both cones at once, the fore and aft cones are mirror images and the
        // shipped angles never exceed 89°.
        float cos = Mathf.Abs(away.Normalized().Dot(targetForward.Normalized()));
        return cos >= Mathf.Cos(Mathf.DegToRad(angleDeg));
    }

    /// <summary>The squared radius of the original's sphere round a target aircraft or surface hull, m²
    /// (<c>FUN_004d8bd0</c>). It is half the diagonal of <paramref name="halfBox"/>'s world-axis box,
    /// so it grows as the target banks. ⚠ Keep the integer square root. It reads up to 6 % long, and
    /// the original's share of hits comes from that figure.</summary>
    public static float SphereRadiusSquared(Vector3 halfBox, Basis attitude)
    {
        var world = (attitude.X.Abs() * halfBox.X) + (attitude.Y.Abs() * halfBox.Y) + (attitude.Z.Abs() * halfBox.Z);
        float radius = BitConverter.Int32BitsToSingle((BitConverter.SingleToInt32Bits(world.LengthSquared()) >> 1) + 0x1fc00000);
        return radius * radius;
    }

    /// <summary>Clears the trigger, no target, no fire step this tick.</summary>
    public void HoldFire() => WantsFire = false;

    /// <summary>Takes a target the picker chose, with the rank it won on, and stamps the
    /// <see cref="TargetHoldSeconds"/> hold from <paramref name="now"/>. The decoded take does
    /// exactly this: the sweep's winner replaces the standing target and <c>FUN_004b0f20</c>
    /// re-stamps the hold, so a re-take of the same object starts the hold over.</summary>
    public void TakeTarget(object? target, in RankedTargetCandidate rank, double now)
    {
        Target = target;
        TargetRank = rank;
        TargetRankFor = target;
        TargetHoldUntil = now + TargetHoldSeconds;
    }

    /// <summary>Turns onto the human whose round started an evade, held like a picked target
    /// (<c>0x004b9f92</c>). The next step's re-score then judges it as any other, so a human three
    /// pilots already hold sheds one of the four.</summary>
    public void TurnOn(FlightController human, double now) => TakeTarget(human, new RankedTargetCandidate
    {
        IsPlayer = true,
        IsAircraft = true,
        ClassBias = human.Stats?.AiTargetBias ?? 0f,
        ObjectiveBias = AiTargetRanking.ObjectiveBiasFor(AiTargetRanking.PlayerRole, RatingBiases),
    }, now);

    /// <summary>Orders <paramref name="target"/> with no rank snapshot, as a bot's objective does.
    /// The acquisition's hold then keeps it while it lives, however many others hold it, unless it is
    /// also the assigned target. A rule that picks for itself asks <see cref="GunnerAcquisition.IsFull"/> first.</summary>
    public void OrderTarget(object target)
    {
        Target = target;
        TargetRankFor = null;
    }

    /// <summary>Whether <paramref name="target"/> is this gunner's assigned
    /// <see cref="PrimaryTargetName"/>, by the same name match the picker's primary arm uses: the
    /// node name, or any human aircraft for the <c>"player"</c> role. The original's test is the
    /// standing target's object against the one at <c>+0x2fc</c>, and it is what lifts both ends of
    /// the pursuit dwell (docs/org/aiPilot.md).</summary>
    public bool IsPrimaryTarget(object? target) =>
        target != null && PrimaryTargetName is { Length: > 0 } wanted
        && (string.Equals(TargetPool.NameOf(target), wanted, System.StringComparison.OrdinalIgnoreCase)
            || (target is FlightController { IsHumanPiloted: true }
                && wanted.Equals(AiTargetRanking.PlayerRole, System.StringComparison.OrdinalIgnoreCase)));

    /// <summary>One tick's fire decision, in the original's gate order. All world-space;
    /// <paramref name="ownBasis"/> is the firing airframe's attitude (the traverse clamp is
    /// measured against ITS nose, not the muzzle axis), <paramref name="targetForward"/> the
    /// target's nose axis (the quick-draw cones project fore and aft from the target).</summary>
    public void Solve(Vector3 muzzlePos, Vector3 ownVelocity, Basis ownBasis,
        Vector3 targetPos, Vector3 targetVelocity, Vector3 targetForward,
        float roundSpeed)
    {
        WantsFire = false;
        _judgedOn = null;
        if (!QuickDrawAccepts(muzzlePos, targetPos, targetForward))
            return; // too oblique an attack for this pilot's quick draw
        // The engine gates on the separation ITSELF against the slot's authored window, both
        // ends squared at parse time, not on whether the round reaches the intercept.
        float sep2 = muzzlePos.DistanceSquaredTo(targetPos);
        if (sep2 < MinRangeM * MinRangeM || sep2 > MaxRangeM * MaxRangeM)
            return;
        if (!AimAssist.TryIntercept(muzzlePos, roundSpeed, targetPos,
                targetVelocity - ownVelocity, out var aim, out float t))
            return; // a target outrunning the round is simply not shot at
        InterceptPoint = targetPos + targetVelocity * t; // where the target will be at impact
        _leadPoint = targetPos + ((targetVelocity - ownVelocity) * t);
        // Clamp the aim into the airframe's traverse limits, then gate on what the clamp had to
        // give away. A lead past the limits still fires while the residual stays inside the
        // gate, which is why the employable cone is the limit PLUS 10°, not the limit.
        _frame = ownBasis.Orthonormalized();
        var (lead, mount) = Traverse(aim);
        if (mount.Dot(lead) < AimQualityCos)
            return; // the mount cannot be brought close enough: keep maneuvering
        WantsFire = true;
    }

    /// <summary>Has this solution's rounds judged as they are fired, on the sphere round
    /// <paramref name="target"/> (<c>FUN_004b6820</c>, docs/org/aiPilot/aiWeapons.md). Call it after
    /// <see cref="Solve"/>, and ⚠ never for an aircraft a person flies: a round at a person must meet the
    /// hull they see.</summary>
    public void JudgeOnSphere(Vector3 shooterPos, object target)
    {
        _judgedOn = target;
        _judgedFrom = shooterPos;
    }

    /// <summary>The quick-draw gate alone: true when the shooter sits inside the cone of
    /// <see cref="QuickDrawAngleDeg"/> about the target's nose axis or its tail axis. A
    /// degenerate zero separation passes (the geometry is meaningless there and the range gate
    /// owns that case). ⚠ The original applies this only aircraft-against-aircraft, a condition
    /// <see cref="Target"/>'s type satisfies rather than tests, where
    /// <see cref="AiRocketeer.Solve"/> takes the target's class as an argument instead.</summary>
    public bool QuickDrawAccepts(Vector3 ownPos, Vector3 targetPos, Vector3 targetForward) =>
        QuickDrawAccepts(ownPos, targetPos, targetForward, QuickDrawAngleDeg);

    /// <summary>One round's launch direction in the shooter's moving frame, before the round takes on
    /// the shooter's velocity. The lead from THIS muzzle, clamped into the traverse and scattered inside
    /// the dead-eye cone, one rng draw pair per shot (<c>FUN_004b6530</c>). Wing guns therefore converge.
    /// A judged round is measured against its own unclamped lead, so what the clamp gave away counts
    /// against it. A round the pool sweeps hands out a null <paramref name="judged"/>.</summary>
    public Vector3 ShotDirection(Vector3 muzzlePos, out JudgedRound? judged)
    {
        judged = null;
        var (lead, mount) = Traverse(_leadPoint - muzzlePos);
        var dir = AimAssist.Scatter(_frame * mount, Mathf.DegToRad(DeadEyeAngleDeg), _rng);
        if (_judgedOn is { } target)
        {
            float d2 = _judgedFrom.DistanceSquaredTo(InterceptPoint);
            float r2 = target switch
            {
                FlightController plane => SphereRadiusSquared(plane.SphereHalfBox, plane.Attitude),
                SurfaceVehicle hull when hull.SphereHalfBox != Vector3.Zero => SphereRadiusSquared(hull.SphereHalfBox, hull.Body.GlobalBasis),
                _ => GroundSphereRadiusSquared,
            };
            bool misses = dir.Dot(_frame * lead) < Mathf.Sqrt(d2 / (r2 + d2));
            judged = new JudgedRound(misses ? float.PositiveInfinity : Mathf.Sqrt(d2), InterceptPoint, target);
        }

        return dir;
    }

    // A world direction and what the traverse clamp makes of it, both in the airframe's frame (FUN_004b7670).
    private (Vector3 Lead, Vector3 Mount) Traverse(Vector3 direction)
    {
        var lead = (_frame.Transposed() * direction).Normalized();
        var (yawDeg, pitchDeg) = TurretController.AnglesOfLocal(lead);
        return (lead, TurretController.LocalDir(
            Mathf.Clamp(yawDeg, -GunYawLimitDeg, GunYawLimitDeg),
            Mathf.Clamp(pitchDeg, -GunPitchLimitDeg, GunPitchLimitDeg)));
    }
}
