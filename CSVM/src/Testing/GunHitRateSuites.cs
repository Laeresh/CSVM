using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Session.Roster;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The player's guns against a FLYING aeroplane, through the real fire path. That is the
/// trigger read, FireControl, the per-muzzle aim assist and the pool's swept ray. Each burst's
/// measured hit fraction is set against the fraction the shipped scatter cone alone allows.</summary>
internal static class GunHitRateSuites
{
    private const float StepDt = 1f / 60f;
    private const float BurstS = 3f;
    private const float AltitudeM = 800f;
    private const string ShooterPlane = "player_pfighter";
    private const string TargetPlane = "player_fury";
    private const int Samples = 4000;
    private const int Passes = 6;

    // Bursts per scenario, so a hit fraction rests on about a hundred rounds rather than two dozen.
    private const int Repeats = 4;

    // Below this share of its scatter-only expectation a burst is flagged as broken.
    private const float FloorShare = 0.5f;

    // LeadShare is the floor for a leading burst on a crossing target, as a share of its expectation.
    // AsternSlack bounds how far a leading astern burst strays from the plain one. A hundred rounds
    // carry a binomial spread near 0.05, so both bounds sit two to three spreads out.
    private const float LeadShare = 0.6f;
    private const float AsternSlack = 0.15f;

    // The pipper check's single-round passes, and its verdicts. With no scatter a boresight round on
    // the marker should all but always strike.
    private const int PipperPasses = 48;
    private const float PipperHitFloor = 0.8f;
    private const float PipperRayGapDeg = 0.5f;

    // The sphere check: the pilot's rating, rounds per burst, and how far a share may stray. Four hundred
    // rounds carry a binomial spread near 0.024.
    private const int SphereRating = 4;
    private const int SphereRounds = 400;
    private const float SphereSlack = 0.08f;

    // A full pack folder to compare the hulls under as well, e.g. the Deck's Corvette pack. Opt-in only.
    private const string PackEnv = "CSVM_GUN_HIT_HD_PACK";

    private static readonly float[] SphereRanges = { 200f, 400f };

    // Each target's sphere in level flight, off its AI model's own box (docs/org/aiPilot/aiWeapons.md).
    private static readonly (string Plane, float Radius)[] SphereTargets = { ("player_fury", 6.83f), ("player_fbrand", 11.68f) };

    [Suite("gun-hit-rate",
        "the player_pfighter's stock gun groups, fired through the human trigger, FireControl and the " +
        "aim assist at a straight-flying AI player_fury dead astern at 150/300/500 m and 25 degrees off " +
        "at 300 m; every astern burst lands at least half the hit fraction the shipped scatter cone allows " +
        "with the Strong level off or on, the original's lagging line trails the crossing target, and the " +
        "leading option lands near its expectation there; the snap and boresight controls are reported, and " +
        "the hit hulls are compared against the drawn meshes")]
    internal static void GunHitRate(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");

        var planesGamez = ctx.Planes;
        var textures = new TextureArchive(texturesPath);
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        ProjectilePool? pool = null;
        FlightRoster? roster = null;
        FlightController? shooter = null;
        FlightController? target = null;
        PlaneStats? shooterStats = null;
        float shippedCatchup = 0f;
        try
        {
            pool = new ProjectilePool(textures, null, null);
            ctx.Host.AddChild(pool);
            var spec = SessionSpec.Parse(Array.Empty<string>());
            roster = new FlightRoster(FlightRosterPolicy.From(spec),
                new LiveryResolver(spec.Aircraft, ctx.DataRoot),
                null, ctx.Host,
                SuiteConstants.AircraftResources(ctx, planesGamez, textures),
                new FlightWorldBindings { Projectiles = pool, Gamez = planesGamez },
                new HumanRosterBindings());
            var tpos = new Vector3(0f, AltitudeM, 0f);
            target = roster.SpawnAi(new AiSpawn(TargetPlane, tpos, tpos + Vector3.Forward,
                AiPilot.HoldingCourse(tpos, tpos + Vector3.Forward), Team: AimAssist.PlayerTeam + 1));
            float targetSpeed = target.WorldVelocity.Length();

            var stats = PlaneStats.Load(ctx.Zrdr, ShooterPlane);
            var model = new PlaneBuilder(planesGamez, textures).Build(ShooterPlane);
            var stock = StockLoadouts.Load().For(stats.DefName);
            ctx.Check(stock != null, $"{ShooterPlane} has a stock loadout ({stats.DefName})");
            if (stock == null || target.Body == null)
                return;
            shooter = new FlightController
            {
                PlaneModel = model,
                Collider = PlaneCollider.Build(model),
                PlayerIndex = 0,
                IsHumanPiloted = true,
                Weapons = { Projectiles = pool, InfiniteAmmo = true, Loadout = Loadout.Bind(stock, model, weapons) },
                Seat = { UseKeyboard = false, PadDevices = Array.Empty<int>(), AllowPause = false },
                Team = AimAssist.PlayerTeam,
                // The target's own guns are not under test here.
                HitRouter = _ => true,
            };
            shooter.AddChild(model);
            shooter.Weapons.Loadout.ApplyGunRefire(stats.GunRefireSeconds);
            var spos = tpos + new Vector3(0f, 0f, 300f);
            shooter.Setup(new FlightModel(stats), null, new CamParams(), spos, spos + Vector3.Forward,
                spawnThrottle: 1f, spawnSpeed: targetSpeed);
            ctx.Host.AddChild(shooter);

            var groups = shooter.Weapons.Loadout!.FirableGuns.ToList();
            ctx.Note($"{ShooterPlane} gun groups: {string.Join("; ", groups.Select(g => $"{g.Mount} {g.Weapon.Id} vel={g.Weapon.Velocity ?? 0f:0} range={g.Weapon.Range ?? 0f:0} refire={g.RefireSeconds:0.###}s (FIRE_RATE {g.Weapon.FireRate:0.#}/s) spread={g.Weapon.CannonSpread ?? 0f:0.#}deg muzzles={g.MuzzleCount}"))}");
            ctx.Note($"assist: inaccuracy={Mathf.RadToDeg(stats.StickyBulletInaccuracy):0.##}deg catchup={stats.StickyBulletCatchupRate:0.##}/s forget={stats.StickyBulletForgetInterval:0.##}s; target {TargetPlane} at {targetSpeed:0} m/s");

            int fired = 0, hits = 0;
            bool liveDamage = false;
            double aimErrSum = 0, originErrSum = 0;
            int aimErrN = 0;
            FlightController tgt = target, sh = shooter;
            target.HitRouter = h =>
            {
                if (h.Shooter == sh.PlayerIndex)
                    hits++;
                // Swallowed unless live: a struck AI breaks away, which is not the straight target asked for.
                return !liveDamage;
            };
            shooter.WeaponFired += (w, at, dir, landsAt) =>
            {
                fired++;
                var vs = sh.WorldVelocity;
                if (AimAssist.TryIntercept(at, w.Velocity ?? ProjectilePool.DefaultVelocity, tgt.WorldPosition,
                        tgt.WorldVelocity - vs, out var ideal, out _))
                {
                    aimErrSum += Mathf.RadToDeg(ideal.AngleTo(dir));
                    if (AimAssist.TryIntercept(sh.WorldPosition, w.Velocity ?? ProjectilePool.DefaultVelocity, tgt.WorldPosition,
                            tgt.WorldVelocity - vs, out var centre, out _))
                        originErrSum += Mathf.RadToDeg(centre.AngleTo(dir));
                    aimErrN++;
                }
            };

            var space = pool.GetWorld3D().DirectSpaceState;
            var targetRid = target.Body.GetRid();
            // ⚠ Set no body mode here. The rounds strike only while AircraftBody makes itself static on a fixed-step clock.
            void Pin() => PhysicsServer3D.BodySetState(targetRid, PhysicsServer3D.BodyState.Transform,
                tgt.Body!.GlobalTransform);

            var scenarios = new (string Name, float Range, float OffDeg, bool Assist, bool Snap, bool Lead)[]
            {
                ("astern-150", 150f, 0f, true, false, false),
                ("astern-300", 300f, 0f, true, false, false),
                ("astern-500", 500f, 0f, true, false, false),
                ("deflect25-300", 300f, 25f, true, false, false),
                ("astern-150-lead", 150f, 0f, true, false, true),
                ("astern-300-lead", 300f, 0f, true, false, true),
                ("astern-500-lead", 500f, 0f, true, false, true),
                ("deflect25-300-lead", 300f, 25f, true, false, true),
                ("astern-300-snap", 300f, 0f, true, true, false),
                ("deflect25-300-snap", 300f, 25f, true, true, false),
                ("astern-300-noassist", 300f, 0f, false, false, false),
                ("deflect25-300-noassist", 300f, 25f, false, false, false),
                ("astern-300-live", 300f, 0f, true, false, false),
            };
            var faithful = new Dictionary<(int, float), float>();
            var rng = new RandomNumberGenerator { Seed = 1234 };
            shippedCatchup = stats.StickyBulletCatchupRate;
            shooterStats = stats;
            for (int gi = 0; gi < groups.Count; gi++)
            {
                var group = groups[gi];
                float speed = group.Weapon.Velocity ?? ProjectilePool.DefaultVelocity;
                float range = group.Weapon.Range ?? 0f;
                foreach (var sc in scenarios)
                {
                    fired = hits = 0;
                    aimErrSum = originErrSum = 0;
                    aimErrN = 0;
                    float moved = 0f, endRange = 0f, expected = 0f, turned = 0f;
                    bool probeHit = false;
                    float off = Mathf.DegToRad(sc.OffDeg);
                    var s = tpos + sc.Range * new Vector3(Mathf.Sin(off), 0f, Mathf.Cos(off));
                    shooter.Weapons.SelectGunGroup(gi);
                    shooter.IsHumanPiloted = sc.Assist;
                    shooter.Targeting.AimAssistLevel = sc.Lead ? AimAssistLevel.Strong : AimAssistLevel.Original;
                    // The snap control takes the catch-up lag out: one tick reaches the scan's answer.
                    stats.StickyBulletCatchupRate = sc.Snap ? 1f / StepDt : shippedCatchup;
                    float drift = 0f;
                    liveDamage = sc.Name.EndsWith("-live", StringComparison.Ordinal);
                    // Short passes re-placed on the scenario geometry. The rig cannot steer, and one 3 s
                    // burst drifts off a crossing target a pilot would keep tracking.
                    for (int pass = 0; pass < Passes * Repeats; pass++)
                    {
                        pool.Clear();
                        target.RespawnAt(tpos, tpos + Vector3.Forward);
                        var vt = target.WorldVelocity;
                        var nose = (tpos - s).Normalized();
                        for (int it = 0; it < 3; it++)
                        {
                            if (AimAssist.TryIntercept(s, speed, tpos, vt - nose * targetSpeed, out var lead, out _))
                                nose = lead;
                        }
                        shooter.RespawnAt(s, s + nose * 100f);
                        var placedNose = shooter.NoseDirection;
                        Pin();
                        if (pass == 0)
                        {
                            using var probe = space.IntersectRay(PhysicsRayQueryParameters3D.Create(
                                s, tpos + (tpos - s).Normalized() * 20f, CollisionLayers.Aircraft, shooter.Body!.ExcludeSelf));
                            probeHit = probe.Count > 0 && ReferenceEquals(probe["collider"].Obj, target.Body);
                            expected = Expected(space, shooter, target, group, speed, range,
                                stats.StickyBulletInaccuracy, sc.Assist, rng);
                        }

                        int burst = Mathf.RoundToInt(BurstS / Passes / StepDt);
                        int tail = Mathf.CeilToInt((sc.Range * 1.5f / speed + 0.2f) / StepDt);
                        for (int i = 0; i < burst + tail && target.InPlay && shooter.InPlay; i++)
                        {
                            shooter.Weapons.AutoFire = i < burst;
                            if (i == burst)
                                drift = Mathf.Max(drift, Mathf.RadToDeg(placedNose.AngleTo(shooter.NoseDirection)));
                            float before = Combined(target);
                            Pin();
                            pool.SimStep(StepDt);
                            shooter.SimStep(StepDt);
                            target.SimStep(StepDt);
                            moved += Mathf.Max(0f, before - Combined(target));
                        }
                        shooter.Weapons.AutoFire = false;
                        endRange += shooter.WorldPosition.DistanceTo(target.WorldPosition) / (Passes * Repeats);
                        turned = Mathf.Max(turned, Mathf.RadToDeg(target.NoseDirection.AngleTo(Vector3.Forward)));
                    }
                    float measured = fired > 0 ? (float)hits / fired : 0f;
                    float aimErr = aimErrN > 0 ? (float)(aimErrSum / aimErrN) : float.NaN;
                    ctx.Note($"{group.Weapon.Id} {sc.Name}: fired={fired} hits={hits} measured={measured:0.000} expected={expected:0.000} ledger damage={moved:0.#} carried armor damage={hits * (group.Weapon.ArmorDamage ?? 0f):0.#} range {sc.Range:0}->{endRange:0} m mean aim error {aimErr:0.00}deg (vs the rig-origin solve {(aimErrN > 0 ? originErrSum / aimErrN : 0):0.00}deg) target turned {turned:0.0}deg shooter nose drift {drift:0.0}deg probe={probeHit}");
                    ctx.Check(probeHit, $"{group.Weapon.Id} {sc.Name}: the pinned target body answers a ray");
                    ctx.Check(fired > 0, $"{group.Weapon.Id} {sc.Name}: the trigger fired rounds ({fired})");
                    bool plain = sc.Assist && !sc.Snap && !sc.Lead && !liveDamage;
                    CheckScenario(ctx, $"{group.Weapon.Id} {sc.Name}", sc.OffDeg > 0f, plain, sc.Lead,
                        measured, expected, faithful, (gi, sc.Range));
                }
            }
            // The lead marker against the pipper, boresight, assist off. The nose puts the pipper's
            // world ray through the marker, and a round fired so must hit the crossing target.
            var pipGroup = groups[0];
            float pipSpeed = pipGroup.Weapon.Velocity ?? ProjectilePool.DefaultVelocity;
            var pipFrom = tpos + 300f * new Vector3(Mathf.Sin(Mathf.DegToRad(25f)), 0f, Mathf.Cos(Mathf.DegToRad(25f)));
            shooter.Weapons.SelectGunGroup(0);
            shooter.IsHumanPiloted = false;
            shooter.Targeting.AimAssistLevel = AimAssistLevel.Original;
            stats.StickyBulletCatchupRate = shippedCatchup;
            liveDamage = false;
            float PipperShots(bool worldPoint)
            {
                fired = hits = 0;
                for (int pass = 0; pass < PipperPasses; pass++)
                {
                    pool.Clear();
                    target.RespawnAt(tpos, tpos + Vector3.Forward);
                    var nose = (tpos - pipFrom).Normalized();
                    for (int it = 0; it < 3; it++)
                    {
                        shooter.RespawnAt(pipFrom, pipFrom + nose * 100f);
                        var vs = shooter.WorldVelocity;
                        var mid = pipGroup.MuzzleMidpoint();
                        if (shooter.LeadPointFor(target.WorldPosition, target.WorldVelocity) is not { } marker
                            || !AimAssist.TryIntercept(mid, pipSpeed, target.WorldPosition, target.WorldVelocity - vs, out _, out float t))
                        {
                            break;
                        }

                        var u = ((worldPoint ? marker : marker - vs * t) - mid).Normalized();
                        float b = u.Dot(vs);
                        float along = b + Mathf.Sqrt(Mathf.Max(0f, (b * b) - vs.LengthSquared() + (pipSpeed * pipSpeed)));
                        nose = ((u * along) - vs).Normalized();
                    }

                    shooter.RespawnAt(pipFrom, pipFrom + nose * 100f);
                    for (int i = 0; i < Mathf.CeilToInt(1f / StepDt); i++)
                    {
                        shooter.Weapons.AutoFire = i == 0;
                        Pin();
                        pool.SimStep(StepDt);
                        shooter.SimStep(StepDt);
                        target.SimStep(StepDt);
                    }
                }

                shooter.Weapons.AutoFire = false;
                return fired > 0 ? (float)hits / fired : 0f;
            }

            float onWorld = PipperShots(worldPoint: true);
            int worldFired = fired;
            float onRelative = PipperShots(worldPoint: false);
            ctx.Note($"{pipGroup.Weapon.Id} pipper on the lead marker, boresight at 25 degrees off and 300 m: world point {onWorld:0.000} of {worldFired} rounds, shooter-frame point {onRelative:0.000} of {fired}");
            ctx.Check(worldFired > 0 && onWorld >= PipperHitFloor,
                $"the pipper laid on the marker's world point hits the crossing target ({onWorld:0.000}, at least {PipperHitFloor:0.0})");
            // A plane flies along its nose, so the shooter-frame point sits on the same muzzle ray a few
            // metres nearer. Only the chase camera's offset tells the two apart, which is the parallax.
            target.RespawnAt(tpos, tpos + Vector3.Forward);
            shooter.RespawnAt(pipFrom, tpos);
            float rayGap = float.NaN;
            var gapMid = pipGroup.MuzzleMidpoint();
            var gapVs = shooter.WorldVelocity;
            if (shooter.LeadPointFor(target.WorldPosition, target.WorldVelocity) is { } gapMarker
                && AimAssist.TryIntercept(gapMid, pipSpeed, target.WorldPosition, target.WorldVelocity - gapVs, out _, out float gapT))
            {
                rayGap = Mathf.RadToDeg((gapMarker - gapMid).AngleTo(gapMarker - (gapVs * gapT) - gapMid));
            }

            ctx.Note($"the shooter-frame point stands {rayGap:0.000} deg off the marker's muzzle ray, which is why it also hits ({onRelative:0.000})");
            ctx.Check(rayGap < PipperRayGapDeg,
                $"…and the same intercept in the shooter's frame lies on the marker's muzzle ray, so the two differ only by the camera's parallax ({rayGap:0.000} deg)");
            shooter.IsHumanPiloted = true;
            shooter.Targeting.AimAssistLevel = AimAssistLevel.Original;

            CompareHulls(ctx, planesGamez, textures, TargetPlane);
            CompareHulls(ctx, planesGamez, textures, ShooterPlane);
            CompareHulls(ctx, planesGamez, textures, "player_autogyro");
        }
        finally
        {
            if (shooterStats != null)
                shooterStats.StickyBulletCatchupRate = shippedCatchup;
            shooter?.Free();
            roster?.ClearMembership();
            target?.Free();
            pool?.Free();
            textures.Dispose();
        }
    }

    [Suite("ai-gun-sphere",
        "a computer pilot at dead-eye rating 4, its stock guns held dead astern of a Fury and a Firebrand at " +
        "200 and 400 m: against a computer pilot the share of rounds that land is the original's sphere " +
        "round the target, whatever its hull and larger on a turned target, and against a person, flown here or on another machine, " +
        "the same rounds land on the hull alone; a lead past the traverse limit spends its residual against either, a " +
        "wall in the line holds fire at either, and the guns fire again within three seconds of the wall being moved away; " +
        "a round judged before the wall stood passes it and lands, another " +
        "machine's copy bursts on its own path, and a target lost while the round flies takes nothing; an " +
        "emplacement and a structure two metres wide are hit on a 15 m sphere, through the damage gate and " +
        "past their own bodies, a gas bag whose armor refuses the gun is not fired at, a surface hull is hit on its " +
        "model's own sphere, larger when it is turned, or on 15 m where that has no box, a wall in the line holds " +
        "fire at a structure and a hull, and a race bot's rounds are swept against them and " +
        "take no line test")]
    internal static void AiGunSphere(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");

        var textures = new TextureArchive(texturesPath);
        float deadEyeDeg = AiSkills.Load(ctx.Zrdr).DeadEyeAngleDeg(SphereRating);
        var pool = new ProjectilePool(textures, null, null);
        var rigs = new List<FlightController>();
        var wall = new StaticBody3D { Name = "sphere_wall", CollisionLayer = CollisionLayers.World, CollisionMask = 0, Position = new Vector3(0f, -AltitudeM, 0f) };
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(60f, 60f, 1f) } });
        FlightRoster? roster = null;
        Node3D? site = null;
        var anim = new AnimRuntime();
        try
        {
            ctx.Host.AddChild(pool);
            ctx.Host.AddChild(wall);
            var spec = SessionSpec.Parse(Array.Empty<string>());
            roster = new FlightRoster(FlightRosterPolicy.From(spec), new LiveryResolver(spec.Aircraft, ctx.DataRoot),
                null, ctx.Host, SuiteConstants.AircraftResources(ctx, ctx.Planes, textures),
                new FlightWorldBindings { Projectiles = pool, Gamez = ctx.Planes }, new HumanRosterBindings());
            FlightController Held(string plane, Vector3 at, int team)
            {
                var rig = roster.SpawnAi(new AiSpawn(plane, at, at + Vector3.Forward,
                    AiPilot.HoldingCourse(at, at + Vector3.Forward), Team: team, AttackRating: SphereRating));
                rigs.Add(rig);
                rig.Held = true;
                rig.PlaceHeld(at, at + Vector3.Forward);
                return rig;
            }

            var shooter = Held(ShooterPlane, new Vector3(0f, AltitudeM, 0f), AimAssist.PlayerTeam);
            shooter.Weapons.InfiniteAmmo = true;
            shooter.Pilot!.Machine = null;
            var gunner = shooter.Pilot.Gunner!;
            gunner.AutoTarget = false;
            gunner.DeadEyeAngleDeg = deadEyeDeg;
            int fired = 0, hits = 0;
            WeaponDef? gun = null;
            shooter.WeaponFired += (w, _, _, _) =>
            {
                gun = w;
                fired++;
            };
            float Burst(object aim)
            {
                pool.Clear();
                fired = hits = 0;
                gunner.Target = aim;
                for (int i = 0; fired < SphereRounds && i < 3600; i++)
                {
                    shooter.SimStep(StepDt);
                    pool.SimStep(StepDt);
                }

                gunner.Target = null;
                for (int i = 0; i < 60; i++)
                    pool.SimStep(StepDt);
                return fired > 0 ? (float)hits / fired : 0f;
            }

            foreach (var (plane, radius) in SphereTargets)
            {
                var target = Held(plane, new Vector3(0f, AltitudeM, -200f), AimAssist.PlayerTeam + 1);
                target.HitRouter = hit =>
                {
                    hits += hit.Shooter == shooter.PlayerIndex ? 1 : 0;
                    return true;
                };
                var rid = target.Body!.GetRid();
                void Stand(Vector3 at, Vector3? nose = null)
                {
                    target.PlaceHeld(at, at + (nose ?? Vector3.Forward));
                    PhysicsServer3D.BodySetState(rid, PhysicsServer3D.BodyState.Transform, target.Body.GlobalTransform);
                }

                float Share(float range, Vector3? nose = null)
                {
                    Stand(new Vector3(0f, AltitudeM, -range), nose);
                    return Burst(target);
                }

                foreach (float range in SphereRanges)
                {
                    float sphere = Mathf.Min(1f, Mathf.RadToDeg(Mathf.Atan(radius / range)) / deadEyeDeg);
                    float judged = Share(range);
                    int rounds = fired;
                    target.IsHumanPiloted = true;
                    float person = Share(range);
                    target.RemotePoses = new Net.RemotePoseBuffer();
                    float remote = Share(range);
                    target.RemotePoses = null;
                    target.IsHumanPiloted = false;
                    ctx.Note($"{plane} at {range:0} m, rating {SphereRating} ({deadEyeDeg:0.00} deg): sphere {sphere:0.000}, computer pilot hit {judged:0.000} of {rounds}, a person {person:0.000}, a person flown elsewhere {remote:0.000}");
                    ctx.Check(rounds >= SphereRounds && Mathf.Abs(judged - sphere) <= SphereSlack,
                        $"{plane} at {range:0} m: a computer pilot is hit by the sphere's share {sphere:0.000} of the rounds ({judged:0.000} of {rounds})");
                    ctx.Check(person > 0f && person < sphere - (2f * SphereSlack) && remote > 0f && remote < sphere - (2f * SphereSlack),
                        $"{plane} at {range:0} m: a person is hit on the hull alone, flown here ({person:0.000}) or elsewhere ({remote:0.000})");
                }

                if (plane == SphereTargets[0].Plane)
                {
                    // Turned 45 degrees, the Fury's box grows in world axes from a radius of 6.83 m to 9.3 m.
                    float quickDraw = gunner.QuickDrawAngleDeg;
                    gunner.QuickDrawAngleDeg = 90f;
                    float turned = Share(200f, new Vector3(1f, 0f, -1f));
                    gunner.QuickDrawAngleDeg = quickDraw;
                    ctx.Check(fired >= SphereRounds && turned > 0.84f,
                        $"a Fury turned 45 degrees is hit on its larger sphere, over 0.84 where level flight gives 0.68 ({turned:0.000} of {fired})");

                    // 16.5 degrees off the nose clamps to 11. The 5.5 left over is past the dead-eye cone and
                    // the sphere together, so the burst still fires and no round of it may land.
                    var ahead = new Vector3(0f, AltitudeM, 0f);
                    shooter.PlaceHeld(ahead, ahead + Vector3.Forward.Rotated(Vector3.Up, Mathf.DegToRad(16.5f)));
                    float residual = Share(200f);
                    ctx.Check(fired >= SphereRounds && residual == 0f,
                        $"a lead 5.5 degrees past the traverse limit is fired on and never lands ({residual:0.000} of {fired})");
                    target.IsHumanPiloted = true;
                    float person = Share(200f);
                    target.IsHumanPiloted = false;
                    ctx.Check(fired >= SphereRounds && person == 0f,
                        $"at a person the same burst leaves at the limit too and passes the hull ({person:0.000} of {fired})");
                    shooter.PlaceHeld(ahead, ahead + Vector3.Forward);

                    wall.Position = new Vector3(0f, AltitudeM, -100f);
                    ctx.SyncPhysics();
                    for (int i = 0; i < 200; i++)
                        shooter.SimStep(StepDt); // the last burst's clear verdict stands three seconds
                    Share(200f);
                    ctx.Check(fired == 0, $"a wall in the line holds the burst at a computer pilot ({fired} round(s))");
                    target.IsHumanPiloted = true;
                    Share(200f);
                    int here = fired;
                    target.RemotePoses = new Net.RemotePoseBuffer();
                    Share(200f);
                    ctx.Check(here == 0 && fired == 0, $"and at a person, flown here ({here} round(s)) or elsewhere ({fired})");
                    target.RemotePoses = null;

                    var muzzle = new Transform3D(Basis.Identity, ahead);
                    int Lands(JudgedRound? judged, Vector3 inherit = default)
                    {
                        hits = 0;
                        pool.Spawn(gun!, muzzle, inherit, shooter.PlayerIndex, null, Vector3.Forward, shooter.Team, judged: judged);
                        for (int i = 0; i < 60; i++)
                            pool.SimStep(StepDt);
                        return hits;
                    }

                    ctx.Check(Lands(new JudgedRound(200f, target.WorldPosition, target)) == 1
                              && Lands(new JudgedRound(float.PositiveInfinity, target.WorldPosition, target)) == 0 && Lands(null) == 0,
                        $"behind the wall a judged hit lands once, and a judged miss and a swept round never");

                    // The shooter slides across its own line, so the round's path is not the line it was aimed along.
                    var slide = Vector3.Right * 100f;
                    var burst = Vector3.Inf;
                    pool.EffectSink = (_, at, _, _, _) => burst = at;
                    int spent = Lands(JudgedRound.Replayed(200f), slide);
                    pool.EffectSink = null;
                    var path = (Vector3.Forward * (gun!.Velocity ?? ProjectilePool.DefaultVelocity)) + slide;
                    float off = burst.DistanceTo(ahead + (path.Normalized() * 200f));
                    ctx.Check(spent == 0 && off < 0.5f,
                        $"another machine's copy bursts on its own path and spends nothing here ({off:0.00} m off it)");
                    wall.Position = new Vector3(0f, -AltitudeM, 0f);
                    ctx.SyncPhysics();
                    fired = 0;
                    gunner.Target = target;
                    int wait = 0;
                    for (; fired == 0 && wait < 240; wait++)
                        shooter.SimStep(StepDt);
                    ctx.Check(fired > 0 && wait * StepDt <= 3.1f, $"and the gun fires at the person again {wait * StepDt:0.0} s after the wall is gone");
                    target.IsHumanPiloted = false;
                }

                Stand(new Vector3(5000f, AltitudeM, 0f));
            }

            // One pool on one site, aimed at as the emplacement standing there and as the structure itself.
            var defs = TurretDefs.Load(ctx.Zrdr);
            var post = TorpedoInterceptSuites.BuildGun(ctx, defs, defs.All.First(d => !d.Carried), WeaponDefs.Load(ctx.Zrdr, null),
                pool, new Vector3(0f, AltitudeM, -400f), out site);
            var body = new StaticBody3D { CollisionLayer = CollisionLayers.World, CollisionMask = 0 };
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Vector3.One * 2f } });
            site.AddChild(body);
            var structure = anim.Destructibles.Register(new AnimDefinition { Name = "sphere_structure" }, site, 100_000f);
            pool.DamageSink = anim.DamageAt;
            pool.ShooterDamageSink = (struck, damage, who) =>
            {
                float before = structure.Health;
                bool taken = anim.DamageAt(struck, damage, who);
                hits += structure.Health < before && structure.LastShooter == shooter.PlayerIndex ? 1 : 0;
                return taken;
            };
            ctx.SyncPhysics();
            float ground = Mathf.RadToDeg(Mathf.Atan(15f / 400f)) / deadEyeDeg;
            foreach (var (what, aim) in new (string What, object? Aim)[] { ("emplacement", post), ("structure", structure) })
            {
                float judged = Burst(aim!);
                ctx.Check(fired >= SphereRounds && Mathf.Abs(judged - ground) < SphereSlack,
                    $"a two metre {what} at 400 m takes {judged:0.000} of {fired} rounds, the 15 m sphere's own share {ground:0.000}");
            }

            // The same pool as a gas bag. No shipped gun carries the flag an original hull's armor asks for.
            structure.Gasbag = true;
            structure.HullArmor = ArmorGrade.Heavy;
            Burst(structure);
            int armored = fired;
            structure.HullArmor = null;
            Burst(structure);
            int unnamed = fired;
            structure.HullArmor = ArmorGrade.None;
            Burst(structure);
            (structure.Gasbag, structure.HullArmor) = (false, null);
            ctx.Check(armored == 0 && unnamed == 0 && fired >= SphereRounds,
                $"no round leaves at a gas bag the gun cannot damage ({armored} at heavy armor, {unnamed} at a bag off any hull), and {fired} do at an unarmored one");

            // The same body and pool as a surface hull, by the patrol boat's own `healthy` box, straight and
            // turned 45 degrees, and with no box.
            SurfaceVehicle Hull(Vector3 box) => new("sphere_hull", "patrolboat", structure.Team, 0, inert: false, site, anim, structure,
                Array.Empty<string>(), Array.Empty<(float, string)>(), AltitudeM, 0f)
            { SphereHalfBox = box };
            var boatBox = new Vector3(2.394f, 2.741f, 8.497f);
            foreach (var (box, turnedDeg, radius) in new[] { (boatBox, 0f, 9.34f), (boatBox, 45f, 11.88f), (Vector3.Zero, 0f, 15f) })
            {
                site.RotationDegrees = new Vector3(0f, turnedDeg, 0f);
                float share = Mathf.RadToDeg(Mathf.Atan(radius / 400f)) / deadEyeDeg;
                float judged = Burst(Hull(box));
                ctx.Check(fired >= SphereRounds && Mathf.Abs(judged - share) < SphereSlack,
                    $"a surface hull with a {box.Length():0.0} m half box, turned {turnedDeg:0} degrees, takes {judged:0.000} of {fired} rounds at 400 m, its {radius:0.00} m sphere's share {share:0.000}");
            }

            site.RotationDegrees = Vector3.Zero;

            pool.WorldDamageGate = (_, _, _) => false;
            float refused = Burst(structure);
            pool.WorldDamageGate = null;
            ctx.Check(fired >= SphereRounds && refused == 0f, $"and none of {fired} spend anything where the damage gate refuses them ({refused:0.000})");
            gunner.FiresInAnyMode = true;
            float swept = Burst(structure);
            gunner.FiresInAnyMode = false;
            ctx.Check(fired >= SphereRounds && swept < ground * 0.5f, $"a race bot's rounds at it are swept against the body ({swept:0.000} of {fired})");
            wall.Position = new Vector3(0f, AltitudeM, -100f);
            ctx.SyncPhysics();
            for (int i = 0; i < 200; i++)
                shooter.SimStep(StepDt); // the last clear verdict stands three seconds
            Burst(structure);
            ctx.Check(fired == 0, $"a wall in the line holds the burst at a structure ({fired} round(s))");
            Burst(Hull(boatBox));
            ctx.Check(fired == 0, $"and at a surface hull ({fired} round(s))");
            gunner.FiresInAnyMode = true;
            Burst(structure);
            gunner.FiresInAnyMode = false;
            ctx.Check(fired >= SphereRounds, $"a race bot takes no line test and fires on ({fired} rounds)");

            // The target dies while the round flies: by a crash, as a wreck that still stands, or with its
            // node freed.
            var live = new List<(Vector3 Pos, Vector3 Velocity)>();
            int LandsAfter(object target, Vector3 at, Action fate)
            {
                pool.Clear();
                hits = 0;
                pool.Spawn(gun!, new Transform3D(Basis.Identity, new Vector3(0f, AltitudeM, 0f)), Vector3.Zero, shooter.PlayerIndex,
                    null, Vector3.Forward, shooter.Team, judged: new JudgedRound(200f, at, target));
                pool.SimStep(StepDt);
                fate();
                for (int i = 0; i < 60; i++)
                    pool.SimStep(StepDt);
                live.Clear();
                pool.CollectLiveRounds(live);
                return hits + live.Count;
            }

            var (freed, downed) = (rigs[1], rigs[2]);
            int alive = LandsAfter(downed, downed.WorldPosition, () => { });
            int crashed = LandsAfter(downed, downed.WorldPosition, () => downed.DebugForceCrash());
            roster.ClearMembership();
            rigs.Remove(freed);
            int gone = LandsAfter(freed, freed.WorldPosition, freed.Free);
            ctx.Check(alive == 1 && crashed == 0 && gone == 0,
                $"a judged round reaches a living target ({alive}) and spends nothing on one that crashed ({crashed}) or was freed ({gone}) while it flew");
            int standing = LandsAfter(structure, structure.Centre, () => { });
            int wrecked = LandsAfter(structure, structure.Centre, () => structure.Status = DestructibleRegistry.State.Destroyed);
            structure.Status = DestructibleRegistry.State.Healthy;
            int razed = LandsAfter(structure, structure.Centre, site.Free);
            ctx.Check(standing == 1 && wrecked == 0 && razed == 0,
                $"nor on a structure destroyed meanwhile, its node standing or freed ({standing} healthy, {wrecked} a wreck, {razed} freed)");
        }
        finally
        {
            roster?.ClearMembership();
            foreach (var rig in rigs)
                rig.Free();
            if (GodotObject.IsInstanceValid(site))
                site.Free();
            anim.Free();
            wall.Free();
            pool.Free();
            textures.Dispose();
        }
    }

    // Monte Carlo over the shipped scatter, every muzzle aimed exactly at the intercept on the target's
    // origin. Each round is cast in the target's frame (relative velocity) against the pinned hulls.
    private static float Expected(PhysicsDirectSpaceState3D space, FlightController shooter,
        FlightController target, GunGroup group, float speed, float range, float inaccuracy, bool assist,
        RandomNumberGenerator rng)
    {
        var vs = shooter.WorldVelocity;
        var vt = target.WorldVelocity;
        int hit = 0, cast = 0;
        var forward = -shooter.GlobalTransform.Basis.Z.Normalized();
        for (int n = 0; n < Samples; n++)
        {
            var muzzle = group.Muzzles[n % group.MuzzleCount];
            var from = muzzle.GlobalPosition;
            Vector3 dir;
            if (assist)
            {
                if (!AimAssist.TryIntercept(from, speed, target.WorldPosition, vt - vs, out var ideal, out _))
                    continue;
                dir = AimAssist.Scatter(ideal, inaccuracy, rng);
            }
            else
            {
                dir = -muzzle.GlobalTransform.Basis.Z.Normalized();
                if (dir.Dot(forward) < 0.5f)
                    dir = forward;
            }
            var rel = (dir * speed + vs - vt).Normalized();
            cast++;
            using var res = space.IntersectRay(PhysicsRayQueryParameters3D.Create(
                from, from + rel * range, CollisionLayers.Aircraft, shooter.Body!.ExcludeSelf));
            if (res.Count > 0 && ReferenceEquals(res["collider"].Obj, target.Body))
                hit++;
        }
        return cast > 0 ? (float)hit / cast : 0f;
    }

    // The verdicts on the plain and the leading bursts; the controls are reported only. Astern, both
    // land at least half the scatter-only fraction and the option barely moves it. Crossing, the
    // faithful line trails the target, and the Strong level reaches near the expectation.
    private static void CheckScenario(TestContext ctx, string name, bool crossing, bool plain, bool lead,
        float measured, float expected, Dictionary<(int, float), float> faithful, (int, float) key)
    {
        if (plain && !crossing)
            faithful[key] = measured;
        if (!plain && !lead)
            return;
        if (!crossing)
        {
            ctx.Check(measured >= expected * FloorShare,
                $"{name}: hit fraction {measured:0.000} is at least {FloorShare:0.0} of the scatter-only {expected:0.000}");
            if (lead && faithful.TryGetValue(key, out float before))
            {
                ctx.Check(Mathf.Abs(measured - before) <= AsternSlack,
                    $"{name}: the Strong level leaves astern fire where it was, {measured:0.000} against {before:0.000} (slack {AsternSlack:0.00})");
            }

            return;
        }

        if (lead)
        {
            ctx.Check(measured >= expected * LeadShare,
                $"{name}: the Strong level lands {measured:0.000}, at least {LeadShare:0.0} of the scatter-only {expected:0.000}");
        }
        else
        {
            ctx.Check(measured <= expected * FloorShare,
                $"{name}: the original's lagging line trails a crossing target, {measured:0.000} under {FloorShare:0.0} of {expected:0.000}");
        }
    }

    private static float Combined(FlightController rig) =>
        rig.Damage is { } d ? d.WholeHealth + d.WholeArmor : 0f;

    // The hit hulls' box against the drawn meshes' box, in the rig frame. Measured for the original
    // model, and under a pack only when PackEnv names one.
    // ⚠ Never read <dataRoot>/HDModels: that is the player's modding folder, and a test that follows
    // it measures whatever was last copied there.
    private static void CompareHulls(TestContext ctx, GameZ gamez, TextureArchive textures, string plane)
    {
        var packs = new List<(string Label, string Folder)> { ("original", "csvm-no-such-pack") };
        if (System.Environment.GetEnvironmentVariable(PackEnv) is { Length: > 0 } extra && System.IO.Directory.Exists(extra))
            packs.Add((extra, extra));
        foreach (var (label, folder) in packs)
        {
            var saved = HdModels.Current;
            using var pack = HdModels.Open(ctx.DataRoot, folder);
            HdModels.Current = pack;
            Node3D? model = null;
            try
            {
                model = new PlaneBuilder(gamez, textures).Build(plane);
                var collider = PlaneCollider.Build(model);
                if (collider == null)
                {
                    ctx.Check(false, $"{plane} ({label}): hulls derive");
                    continue;
                }
                var hullBox = collider.Parts
                    .Select(p => new Aabb(p.Local.Origin + p.Hull.Bounds.Position, p.Hull.Bounds.Size))
                    .Aggregate((a, b) => a.Merge(b));
                int replaced = 0;
                var drawn = new Aabb();
                var gameplay = new Aabb();
                bool any = false;
                Walk(model, model.Transform, (mi, xf) =>
                {
                    if (mi.HasMeta(BuiltNode.GamezMeshMeta))
                        replaced++;
                    var d = xf * mi.GetAabb();
                    var g = xf * BuiltNode.GameplayAabb(mi);
                    drawn = any ? drawn.Merge(d) : d;
                    gameplay = any ? gameplay.Merge(g) : g;
                    any = true;
                });
                var delta = drawn.Size - hullBox.Size;
                ctx.Note($"{plane} ({label}): hulls {hullBox.Size.X:0.00}x{hullBox.Size.Y:0.00}x{hullBox.Size.Z:0.00} m at {hullBox.GetCenter()}, drawn {drawn.Size.X:0.00}x{drawn.Size.Y:0.00}x{drawn.Size.Z:0.00} m at {drawn.GetCenter()}, gamez {gameplay.Size.X:0.00}x{gameplay.Size.Y:0.00}x{gameplay.Size.Z:0.00} m, drawn-minus-hull {delta.X:0.00}/{delta.Y:0.00}/{delta.Z:0.00} m, {replaced} mesh(es) from the pack");
            }
            finally
            {
                HdModels.Current = saved;
                model?.Free();
            }
        }
    }

    private static void Walk(Node node, Transform3D xf, Action<MeshInstance3D, Transform3D> visit)
    {
        if (node is Node3D n3d)
        {
            if (!n3d.Visible)
                return;
            var kind = PropParts.Classify(n3d.Name);
            if (kind is PropParts.Kind.PropMain or PropParts.Kind.PropGhost)
                return;
            if (n3d is MeshInstance3D mi && mi.Mesh != null)
            {
                visit(mi, xf);
                return;
            }
        }
        foreach (var child in node.GetChildren())
        {
            if (child is Node3D c)
                Walk(c, xf * c.Transform, visit);
            else
                Walk(child, xf, visit);
        }
    }
}
