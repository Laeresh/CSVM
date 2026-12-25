using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Audio;
using CSVM.Flight.Camera;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using CSVM.Session.Roster;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The turret gunner's second pass. A gun takes an enemy emplacement at weight 1.0 with
/// 37.5 m on its distance, and never a friendly one (docs/org/targeting.md).</summary>
internal static class TurretDuelSuites
{
    private const float Dt = 1f / 60f;
    private const string PlaneNode = "player_pfighter";
    private const float EnemyGunRange = 300f; // m from the gun to the enemy emplacement
    private const float FriendRange = 60f;    // m to the friendly emplacement, nearer than either
    private const float Straddle = 10f;       // m either side of the turret term the aeroplane stands
    private static readonly Vector3 GunAt = new(6000f, 3000f, 0f);

    [Suite("turret-nest-gun",
        "the generated machine-gun nest's model on the gunner TurretDefs.AddNest gives it: the turret truck's own wep_29 every 0.3 s to 500 m, "
        + "on the turret_gun loop, in bursts of the truck's spells, and never at a target 85 degrees up. An aeroplane held 300 m off takes less "
        + "damage a second than from the flak gun, and no more than the truck's gun can deal, and the nest sends less at it than the light AA "
        + "gun; none of them fires at 800 m")]
    internal static void TurretNestGun(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.Data.Sounds, $"sound archive (soundsh)");
        ctx.RequirePlane(PlaneNode);
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var defs = TurretDefs.Load(ctx.Zrdr);
        var vehicles = VehicleDefs.Load(ctx.Zrdr);
        defs.AddNest(vehicles, weapons);
        var truck = vehicles.WeaponsOf("t_truck")[0];
        var textures = new TextureArchive(texturesPath);
        using var sounds = new SoundArchive(ctx.Sounds);
        var live = new ProjectilePool(textures, null, null);
        var post = new Node3D { Name = "nest_post", Position = GunAt };
        FlightController? plane = null;
        try
        {
            ctx.Host.AddChild(live);
            ctx.Host.AddChild(post);
            var kit = SupplyDump.Own(new[] { "mg_nest" }, "the nest suite's");
            if (kit?.Template("mg_nest") is not { } template || kit.Scene.BuildSubtree(template, applyActive: true) is not { } nest)
            {
                ctx.Check(false, $"the nest's model builds");
                return;
            }

            post.AddChild(nest);
            var site = nest.FindChildren("*", nameof(Node3D), true, false).OfType<Node3D>()
                .Single(n => n.HasMeta(AnimRuntime.NameMeta) && n.GetMeta(AnimRuntime.NameMeta).AsString() == GeneratedModels.NestSite);
            var model = new PlaneBuilder(ctx.Planes, textures).Build(PlaneNode);
            float damage = 0f;
            plane = new FlightController
            {
                PlaneModel = model,
                Collider = PlaneCollider.Build(model),
                PlayerIndex = FlightRoster.ShooterIdBase,
                IsHumanPiloted = false,
                Weapons = { Projectiles = live },
                Seat = { UseKeyboard = false, PadDevices = Array.Empty<int>(), AllowPause = false },
                HitRouter = hit =>
                {
                    damage += (hit.Weapon.HealthDamage ?? hit.Weapon.Damage ?? 0f) * hit.DamageScale;
                    return true;
                },
            };
            plane.AddChild(model);
            plane.Setup(new FlightModel(PlaneStats.LoadForAi(ctx.Zrdr, PlaneNode)), null, new CamParams(), GunAt + Vector3.Back * 5000f, GunAt);
            ctx.Host.AddChild(plane);
            plane.Team = AimAssist.PlayerTeam;
            plane.Held = true;

            // A gunner of one entry on the nest's rig, whatever node the entry names.
            TurretController Gunner(string pattern) => TurretController.BuildEmplacements(defs, weapons,
                (name, _) => name == pattern ? new[] { site } : Array.Empty<Node3D>(), live,
                new GunVoiceHome(post, sounds, SoundDefs.Load(ctx.Zrdr), () => new[] { GunAt })).Single();

            // Damage and rounds a second at a plane held `range` m off, with the longest burst and the seconds it fired unheard.
            (float Damage, float Rounds, int Burst, float Quiet) Fire(string pattern, float range, float pitchDeg, float seconds)
            {
                var gun = Gunner(pattern);
                gun.SetActivated(true);
                var at = gun.WorldPosition + (new Vector3(0f, Mathf.Sin(Mathf.DegToRad(pitchDeg)), -Mathf.Cos(Mathf.DegToRad(pitchDeg))) * range);
                plane.PlaceHeld(at, at + Vector3.Right);
                PhysicsServer3D.BodySetState(plane.Body!.GetRid(), PhysicsServer3D.BodyState.Transform, plane.Body.GlobalTransform);
                ctx.SyncPhysics();
                live.Clear();
                damage = 0f;
                int burst = 0, longest = 0, before = 0;
                float quiet = 0f;
                for (int i = 0; i < seconds / Dt; i++)
                {
                    gun.SimStep(Dt);
                    live.SimStep(Dt);
                    burst = gun.Attacking ? burst + gun.ShotsFired - before : 0;
                    longest = Math.Max(longest, burst);
                    // Firing with the loop stopped would be isolated shots and not a burst.
                    quiet += gun.Attacking && burst > 0 && gun.Voice is { Sounding: false } ? Dt : 0f;
                    before = gun.ShotsFired;
                }

                return (damage / seconds, gun.ShotsFired / seconds, longest, quiet);
            }

            var own = Gunner(GeneratedModels.NestSite);
            var round = weapons.Get(truck.WeaponId)!;
            ctx.Check(own.Weapon.Id == "wep_29" && own.Weapon.Id == truck.WeaponId && own.RefireWindow == (truck.RefireSeconds, truck.RefireSeconds)
                && own.Def.DetectionRange == truck.MaxRangeM && own.Voice?.Emitter().Name == round.LoopedSoundName,
                $"the nest fires the truck's {own.Weapon.Id} every {own.RefireWindow.Min:0.##} s to {own.Def.DetectionRange:0} m on {own.Voice?.Emitter().Name ?? "no loop"}");
            float most = (round.HealthDamage ?? 0f) / truck.RefireSeconds;
            var mg = Fire(GeneratedModels.NestSite, 300f, 30f, 60f);
            var (light, flak) = (Fire("maagun**", 300f, 30f, 60f), Fire("aagun**", 300f, 30f, 60f));
            string seen = string.Join("; ", new[] { ("nest", mg), ("light AA gun", light), ("flak", flak) }
                .Select(g => Log.Format($"{g.Item1} {g.Item2.Damage:0.000} health/s, {g.Item2.Rounds:0.00} rounds/s, bursts to {g.Item2.Burst}")));
            ctx.Note($"at 300 m over 60 s: {seen}; the truck's gun with every round landing {most:0.00}");
            ctx.Check(mg.Damage > 0f && mg.Damage < flak.Damage && mg.Damage <= most,
                $"at 300 m the nest deals {mg.Damage:0.000} a second, under the flak's {flak.Damage:0.000} and the truck gun's {most:0.00}");
            // Fired and not landed: the light AA gun lands a round or two a minute, too few to compare.
            float sent = mg.Rounds * (round.HealthDamage ?? 0f), lightSent = light.Rounds * (weapons.Get("wep_30")?.HealthDamage ?? 0f);
            ctx.Check(sent > 0f && sent < lightSent, $"it sends {sent:0.00} health a second at the aeroplane, the light AA gun {lightSent:0.00}");
            ctx.Check(mg.Burst >= 8 && mg.Burst <= 14 && light.Burst <= 5 && mg.Quiet < Dt * 2f,
                $"it fires bursts of up to {mg.Burst} rounds with the loop unbroken ({mg.Quiet:0.00} s silent), the light AA gun of {light.Burst}");
            var far = new[] { GeneratedModels.NestSite, "maagun**", "aagun**" }.Select(p => Fire(p, 800f, 30f, 10f).Rounds).ToList();
            ctx.Check(far.All(r => r == 0f), $"at 800 m none of the three fires ({string.Join(", ", far)} rounds/s)");
            float inside = Fire(GeneratedModels.NestSite, 100f, 55f, 10f).Rounds, over = Fire(GeneratedModels.NestSite, 100f, 85f, 10f).Rounds;
            ctx.Check(own.Def.PitchMinDeg == -10f && inside > 0f && over == 0f,
                $"it fires at a target 55 degrees up ({inside:0.0} rounds/s) and holds its fire at one 85 degrees up ({over:0.0})");
        }
        finally
        {
            plane?.Free();
            post.Free();
            live.Free();
            textures.Dispose();
        }
    }

    [Suite("turret-duel",
        "a turret gunner takes an enemy emplacement 300 m off over an AI aeroplane 347.5 m off and " +
        "the aeroplane at 327.5 m, the 37.5 m turret term between them; aircraft-first withdraws " +
        "the emplacement while an aircraft is in reach; the range gate reads the true distance, so an " +
        "enemy gun 20 m inside DETECTION_RANGE is still taken; a nearer friendly emplacement is never taken")]
    internal static void TurretDuel(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequirePlane(PlaneNode);
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var turretDefs = TurretDefs.Load(ctx.Zrdr);
        var planesGamez = ctx.Planes;
        var stock = StockLoadouts.Load().All.Values.First(d => d.Model == PlaneNode);
        var aiStats = PlaneStats.LoadForAi(ctx.Zrdr, PlaneNode);
        ctx.Check(aiStats.AiTargetBias == 0f, $"the AI aeroplane carries no target_bias={aiStats.AiTargetBias:0}");

        var gunDef = turretDefs.All.FirstOrDefault(d => !d.Carried && weapons.Get(d.WeaponName) is { IsGun: true });
        ctx.Check(gunDef != null, $"a standalone turret entry with a gun exists");
        if (gunDef == null)
        {
            return;
        }

        gunDef.DetectionRange = 1200f;
        var textures = new TextureArchive(texturesPath);
        bool preferenceWas = AiTargetRanking.AircraftFirst;
        ProjectilePool? live = null;
        Node3D? gunSite = null;
        Node3D? enemySite = null;
        Node3D? friendSite = null;
        FlightController? plane = null;
        try
        {
            live = new ProjectilePool(textures, null, null);
            ctx.Host.AddChild(live);
            // Each call repoints the one entry at a fresh site, so the three guns share a def and its range.
            var gun = TorpedoInterceptSuites.BuildGun(ctx, turretDefs, gunDef, weapons, live, GunAt, out gunSite);
            var enemy = TorpedoInterceptSuites.BuildGun(ctx, turretDefs, gunDef, weapons, live,
                GunAt + Vector3.Right * EnemyGunRange, out enemySite);
            var friend = TorpedoInterceptSuites.BuildGun(ctx, turretDefs, gunDef, weapons, live,
                GunAt + Vector3.Forward * FriendRange, out friendSite);
            if (gun == null || enemy == null || friend == null)
            {
                return;
            }
            enemy.SetTeam(InstantActionRuntime.EnemyTeam);
            live.RegisterWorldTurrets(new[] { gun, enemy, friend });
            ctx.Check(AimAssist.Hostile(gun.Team, enemy.Team) && !AimAssist.Hostile(gun.Team, friend.Team),
                $"teams: gun {gun.Team}, enemy emplacement {enemy.Team}, friendly {friend.Team}");

            var model = new PlaneBuilder(planesGamez, textures).Build(PlaneNode);
            plane = new FlightController
            {
                PlaneModel = model,
                Collider = PlaneCollider.Build(model),
                Damage = new PlaneDamage(aiStats.DestroyableParts),
                PlayerIndex = FlightRoster.ShooterIdBase,
                IsHumanPiloted = false,
                Weapons = { Projectiles = live },
                Seat = { UseKeyboard = false, PadDevices = Array.Empty<int>(), AllowPause = false },
            };
            plane.AddChild(model);
            plane.Weapons.Loadout = Loadout.Bind(stock, model, weapons);
            var parked = GunAt + Vector3.Back * 5000f;
            plane.Setup(new FlightModel(aiStats), null, new CamParams(), parked, parked + Vector3.Forward);
            ctx.Host.AddChild(plane);
            plane.Team = InstantActionRuntime.EnemyTeam;
            plane.Held = true;

            object? Pick(float planeRange, bool aircraftFirst)
            {
                AiTargetRanking.AircraftFirst = aircraftFirst;
                var at = planeRange > 0f ? GunAt + Vector3.Left * planeRange : parked;
                plane.PlaceHeld(at, at + Vector3.Forward);
                gun.SimStep(Dt);
                return gun.TargetSource;
            }

            float inside = EnemyGunRange + TurretController.TurretDistanceTerm + Straddle;
            float outside = EnemyGunRange + TurretController.TurretDistanceTerm - Straddle;
            var turretWins = Pick(inside, aircraftFirst: false);
            ctx.Check(ReferenceEquals(turretWins, enemy),
                $"decoded order: the gun takes the enemy emplacement {EnemyGunRange:0} m off over the aeroplane at {inside:0.0} m target={TargetPool.NameOf(turretWins)}");
            var planeWins = Pick(outside, aircraftFirst: false);
            ctx.Check(ReferenceEquals(planeWins, plane),
                $"and the aeroplane at {outside:0.0} m, inside the {TurretController.TurretDistanceTerm} m turret term target={TargetPool.NameOf(planeWins)}");
            var preferred = Pick(inside, aircraftFirst: true);
            ctx.Check(ReferenceEquals(preferred, plane),
                $"aircraft-first: the aeroplane at {inside:0.0} m withdraws the emplacement target={TargetPool.NameOf(preferred)}");
            var alone = Pick(0f, aircraftFirst: true);
            ctx.Check(ReferenceEquals(alone, enemy),
                $"with the aeroplane out of reach the gun takes the enemy emplacement, not the friendly one {FriendRange:0} m off target={TargetPool.NameOf(alone)}");

            // The range gate reads d, not d + 37.5: a gun 20 m inside the edge is still taken.
            float nearEdge = gunDef.DetectionRange - 20f;
            enemySite.Position = GunAt + Vector3.Right * nearEdge;
            var atEdge = Pick(0f, aircraftFirst: false);
            ctx.Check(ReferenceEquals(atEdge, enemy),
                $"the enemy emplacement {nearEdge:0} m off, inside DETECTION_RANGE {gunDef.DetectionRange:0} m by less than the turret term, is still taken target={TargetPool.NameOf(atEdge)}");

            enemySite.Position = GunAt + Vector3.Right * (gunDef.DetectionRange + 100f);
            var none = Pick(0f, aircraftFirst: false);
            ctx.Check(none == null,
                $"with the enemy emplacement past DETECTION_RANGE the friendly one is no target target={TargetPool.NameOf(none)}");
        }
        finally
        {
            AiTargetRanking.AircraftFirst = preferenceWas;
            plane?.Free();
            gunSite?.Free();
            enemySite?.Free();
            friendSite?.Free();
            live?.Free();
            textures.Dispose();
        }
    }

    // A Kestrel's rear gunner with an enemy aeroplane in reach. Under a person it weighs the
    // emplacement and the engine at 1.25 against the aeroplane's 1.0. Under the AI the filter
    // withdraws both.
    [Suite("human-gunner-targeting",
        "a turret carried by a human-flown plane keeps enemy emplacements and zeppelin engines in " +
        "its ranking while an enemy aeroplane is in reach, 300 m of distance behind the aeroplane; " +
        "the same gunner under an AI pilot keeps the aircraft-first filter, and under " +
        "--ai-targeting=decoded neither takes the penalty")]
    internal static void HumanGunnerTargeting(TestContext ctx)
    {
        const string HostPlane = "player_kestrel";
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequirePlane(PlaneNode);
        ctx.RequirePlane(HostPlane);
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var turretDefs = TurretDefs.Load(ctx.Zrdr);
        var planesGamez = ctx.Planes;
        var hostStats = PlaneStats.Load(ctx.Zrdr, HostPlane);
        var aiStats = PlaneStats.LoadForAi(ctx.Zrdr, PlaneNode);
        var gunDef = turretDefs.All.FirstOrDefault(d => !d.Carried && weapons.Get(d.WeaponName) is { IsGun: true });
        ctx.Check(gunDef != null, $"a standalone turret entry with a gun exists");
        if (gunDef == null)
        {
            return;
        }

        var textures = new TextureArchive(texturesPath);
        bool preferenceWas = AiTargetRanking.AircraftFirst;
        ProjectilePool? live = null;
        Node3D? enemySite = null;
        Node3D? engineNode = null;
        FlightController? host = null;
        FlightController? plane = null;
        try
        {
            live = new ProjectilePool(textures, null, null);
            ctx.Host.AddChild(live);
            var registry = new DestructibleRegistry();
            live.Structures = registry;

            FlightController Rig(string node, PlaneStats st, int shooterId, bool human, int team, Vector3 at)
            {
                var model = new PlaneBuilder(planesGamez, textures).Build(node);
                var rig = new FlightController
                {
                    PlaneModel = model,
                    Collider = PlaneCollider.Build(model),
                    Damage = new PlaneDamage(st.DestroyableParts),
                    PlayerIndex = shooterId,
                    IsHumanPiloted = human,
                    Weapons = { Projectiles = live },
                    Seat = { UseKeyboard = false, PadDevices = Array.Empty<int>(), AllowPause = false },
                };
                rig.AddChild(model);
                rig.Setup(new FlightModel(st), null, new CamParams(), at, at + Vector3.Forward);
                ctx.Host.AddChild(rig);
                rig.Held = true;
                rig.PlaceHeld(at, at + Vector3.Forward);
                rig.Team = team;
                return rig;
            }

            host = Rig(HostPlane, hostStats, 0, human: true, AimAssist.PlayerTeam, GunAt);
            host.Weapons.Turrets = TurretController.BuildCarried(turretDefs, hostStats, host.PlaneModel!, weapons, host, live);
            ctx.Check(host.Weapons.Turrets.Length == 1, $"the Kestrel's rear mount resolves turrets={host.Weapons.Turrets.Length}");
            if (host.Weapons.Turrets.Length != 1)
            {
                return;
            }
            var gunner = host.Weapons.Turrets[0];
            gunner.Def.DetectionRange = 1200f;
            var here = gunner.WorldPosition;

            var parked = GunAt + Vector3.Back * 5000f;
            plane = Rig(PlaneNode, aiStats, FlightRoster.ShooterIdBase, human: false, InstantActionRuntime.EnemyTeam, parked);

            object? Pick(float planeRange, bool aircraftFirst)
            {
                AiTargetRanking.AircraftFirst = aircraftFirst;
                var at = here + Vector3.Left * planeRange;
                plane.PlaceHeld(at, at + Vector3.Forward);
                gunner.SimStep(Dt);
                return gunner.TargetSource;
            }

            float penalty = (TurretController.HumanGunnerStructureClassWeight - 1f) * AiTargetRanking.WeightScale;
            ctx.Check(Mathf.IsEqualApprox(penalty, 300f), $"the penalty is 300 m of distance, read {penalty:0.0}");

            // The enemy emplacement first, the turret term on its distance.
            var enemy = TorpedoInterceptSuites.BuildGun(ctx, turretDefs, gunDef, weapons, live,
                here + Vector3.Right * EnemyGunRange, out enemySite);
            if (enemy == null)
            {
                return;
            }
            enemy.SetTeam(InstantActionRuntime.EnemyTeam);
            live.RegisterWorldTurrets(new[] { enemy });
            float gunCost = here.DistanceTo(enemy.WorldPosition) + TurretController.TurretDistanceTerm;

            var penalised = Pick(gunCost + penalty + Straddle, aircraftFirst: true);
            ctx.Check(ReferenceEquals(penalised, enemy),
                $"human-flown: the enemy emplacement beats an aeroplane {penalty + Straddle:0} m behind it target={TargetPool.NameOf(penalised)}");
            var nearer = Pick(gunCost + penalty - Straddle, aircraftFirst: true);
            ctx.Check(ReferenceEquals(nearer, plane),
                $"and the aeroplane wins inside the {penalty:0} m penalty target={TargetPool.NameOf(nearer)}");
            var decoded = Pick(gunCost + Straddle, aircraftFirst: false);
            ctx.Check(ReferenceEquals(decoded, enemy),
                $"decoded order: no penalty, the emplacement beats an aeroplane {Straddle:0} m behind it target={TargetPool.NameOf(decoded)}");
            host.IsHumanPiloted = false;
            var filtered = Pick(gunCost + penalty + Straddle, aircraftFirst: true);
            ctx.Check(ReferenceEquals(filtered, plane),
                $"AI-flown: the aircraft-first filter withdraws the emplacement target={TargetPool.NameOf(filtered)}");
            host.IsHumanPiloted = true;

            // A zeppelin engine on the enemy team, with the emplacement out of reach.
            enemySite.Position = here + Vector3.Right * 5000f;
            engineNode = new Node3D { Name = "leng12", Position = here + Vector3.Right * EnemyGunRange };
            ctx.Host.AddChild(engineNode);
            var engine = registry.Register(
                new AnimDefinition { Name = "leng12", AnimName = "zep_zone_leng12" }, engineNode, 200f);
            engine.Team = InstantActionRuntime.EnemyTeam;
            float engineCost = here.DistanceTo(engine.Centre);

            var engineWins = Pick(engineCost + penalty + Straddle, aircraftFirst: true);
            ctx.Check(ReferenceEquals(engineWins, engine),
                $"human-flown: the zeppelin engine reaches the player's gunner and beats an aeroplane {penalty + Straddle:0} m behind it target={TargetPool.NameOf(engineWins)}");
            var planeWins = Pick(engineCost + penalty - Straddle, aircraftFirst: true);
            ctx.Check(ReferenceEquals(planeWins, plane),
                $"and the aeroplane wins inside the penalty target={TargetPool.NameOf(planeWins)}");
        }
        finally
        {
            AiTargetRanking.AircraftFirst = preferenceWas;
            plane?.Free();
            host?.Free();
            enemySite?.Free();
            engineNode?.Free();
            live?.Free();
            textures.Dispose();
        }
    }
}
