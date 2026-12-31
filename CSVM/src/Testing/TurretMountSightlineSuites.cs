using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>
/// A ground emplacement's sight line against its own rig and against a stranger's, for a site
/// standing on the world root and for one hanging off a grouping node, on bodies this suite builds
/// and stamps into the physics space itself, so the verdict does not depend on what a chapter
/// world's colliders happen to be doing inside one harness frame.
/// </summary>
internal static class TurretMountSightlineSuites
{
    private const float BoxSide = 4f;

    // Well clear of any chapter geometry a neighbouring suite may have left standing.
    private static readonly Vector3 SiteAt = new(0f, 6000f, 0f);
    private static readonly Vector3 GroupedSiteAt = new(0f, 6400f, 0f);

    [Suite("turret-own-mount-sightline",
        "a ground emplacement's sight line is not blocked by its own rig (BL-830): an aagun-pattern "
        + "site built under a bare world root with a 4 m trimesh box as its own collider, engulfing "
        + "the gun's node past the 1.5 m skirt, reads a target overhead as open; an identical box "
        + "standing as a separate world node on the same line reads blocked, so the exclusion is the "
        + "gun's own rig and nothing wider")]
    internal static void OwnMountIsNotCover(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireZrdrEntry(ctx.Zrdr, "ai.json");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var turretDefs = TurretDefs.Load(ctx.Zrdr);
        var aagunDef = turretDefs.All.FirstOrDefault(d => !d.Carried
            && d.NodePatterns.Any(p => p.Count == 1 && p[0] == "aagun**"));
        ctx.Check(aagunDef != null, $"ai.zrd carries the standalone aagun** entry");
        if (aagunDef == null)
        {
            return;
        }

        var textures = new TextureArchive(texturesPath);
        var root = new Node3D { Name = "sightline_root" };
        ProjectilePool? pool = null;
        StaticBody3D? stranger = null;
        TurretController[]? built = null;
        try
        {
            var site = Rig("aagun90", out var ownBody);
            root.AddChild(site);
            ctx.Host.AddChild(root);
            root.GlobalPosition = SiteAt;
            ownBody.ForceUpdateTransform();

            var live = new ProjectilePool(textures, null, null);
            pool = live;
            ctx.Host.AddChild(live);
            built = TurretController.BuildEmplacements(turretDefs, weapons,
                (pattern, scope) => scope == null && pattern == "aagun**"
                    ? new[] { site } : Array.Empty<Node3D>(),
                live);
            var emplacement = built.FirstOrDefault(t => t.Site == site);
            ctx.Check(emplacement != null, $"the aagun entry builds a gunner on the synthetic site built={built.Length}");
            if (emplacement == null)
            {
                return;
            }

            var owned = emplacement.SiteColliderRids();
            ctx.Check(owned.Count == 1 && owned.Contains(ownBody.GetRid()),
                $"a gun on the world root owns its own rig bodies={owned.Count}");

            // Overhead, past the box: the ray leaves the gun's node inside its own box, and the
            // skirt alone ends 0.5 m short of the box's top face.
            var target = site.GlobalPosition + new Vector3(0f, 250f, 120f);
            ctx.Check(!emplacement.OwnSightLineBlocked(target),
                $"the sight line through the gun's own rig reads open");

            // The able-to-fail half: the same box, 30 m out on the same line, as a stranger.
            var span = target + Vector3.Up * 0.2f - emplacement.WorldPosition;
            stranger = Box("stranger");
            root.AddChild(stranger);
            stranger.GlobalPosition = emplacement.WorldPosition + span.Normalized() * 30f;
            stranger.ForceUpdateTransform();
            ctx.Check(emplacement.OwnSightLineBlocked(target),
                $"an identical box standing on the line as a separate world node reads blocked");
            ctx.Check(!owned.Contains(stranger.GetRid()),
                $"…and it is not in the gun's own set");
        }
        finally
        {
            pool?.Free();
            ctx.Host.RemoveChild(root);
            root.Free();
            textures.Dispose();
        }
    }

    [Suite("turret-grouped-site-sightline",
        "a ground emplacement whose site hangs off a grouping node instead of the world root still "
        + "does not count its own rig as cover, which is how a chapter parks its guns: the "
        + "aagun-pattern site is built under a group that also carries a building body, the gun's "
        + "own 4 m box reads a target overhead as clear, and the neighbouring body moved onto that "
        + "same line reads blocked although it hangs off the same group")]
    internal static void GroupedSiteExcludesItsOwnRigOnly(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireZrdrEntry(ctx.Zrdr, "ai.json");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var turretDefs = TurretDefs.Load(ctx.Zrdr);

        var textures = new TextureArchive(texturesPath);
        var root = new Node3D { Name = "grouped_sightline_root" };
        ProjectilePool? pool = null;
        try
        {
            // The topology a chapter ships: the site is a child of a grouping node, which carries
            // the rest of the installation beside it.
            var group = Named("g28707");
            var site = Rig("aagun91", out var ownBody);
            group.AddChild(site);
            var neighbour = Box("col_buildings");
            group.AddChild(neighbour);
            root.AddChild(group);
            ctx.Host.AddChild(root);
            root.GlobalPosition = GroupedSiteAt;
            // Parked well off the sight line for the clear-air check below.
            neighbour.GlobalPosition = site.GlobalPosition + new Vector3(60f, 0f, 0f);
            ownBody.ForceUpdateTransform();
            neighbour.ForceUpdateTransform();

            var live = new ProjectilePool(textures, null, null);
            pool = live;
            ctx.Host.AddChild(live);
            var built = TurretController.BuildEmplacements(turretDefs, weapons,
                (pattern, scope) => scope == null && pattern == "aagun**"
                    ? new[] { site } : Array.Empty<Node3D>(),
                live);
            var emplacement = built.FirstOrDefault(t => t.Site == site);
            ctx.Check(emplacement != null, $"the aagun entry builds a gunner on the grouped site built={built.Length}");
            if (emplacement == null)
            {
                return;
            }

            var own = emplacement.SiteColliderRids();
            ctx.Check(own.Count == 1 && own.Contains(ownBody.GetRid()),
                $"what its rounds and its sight line ignore is the site's own rig alone bodies={own.Count}");

            // Overhead, past the box: the ray leaves the gun's node inside its own rig, and the
            // skirt alone ends 0.5 m short of the box's top face.
            var target = site.GlobalPosition + new Vector3(0f, 250f, 120f);
            ctx.Check(!emplacement.OwnSightLineBlocked(target),
                $"the grouped gun's sight line through its own rig reads clear");

            // The able-to-fail half, and the real cover case: the neighbour on the line blocks,
            // although it hangs off the gun's own group.
            var span = target + (Vector3.Up * 0.2f) - emplacement.WorldPosition;
            neighbour.GlobalPosition = emplacement.WorldPosition + (span.Normalized() * 30f);
            neighbour.ForceUpdateTransform();
            ctx.Check(emplacement.OwnSightLineBlocked(target),
                $"the neighbouring body standing on that line reads blocked");
        }
        finally
        {
            pool?.Free();
            ctx.Host.RemoveChild(root);
            root.Free();
            textures.Dispose();
        }
    }

    [Suite("turret-cannon-sightline",
        "a CANNON gun's own sight test runs against any target: a gun and the hostile turret it shoots at each stand inside a "
        + "4 m box of their own and the gun fires, a third box standing on the line stops it, its verdict holds 3 s flat after "
        + "that box is gone, and the same gun with a rocket that is not CANNON fires into the box. "
        + "A hull's gun with a hull part behind the box takes the farther part it can see, whether or not its rounds pierce the "
        + "hull's gas bags")]
    internal static void CannonSightLine(TestContext ctx)
    {
        const float dt = 1f / 60f;
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireZrdrEntry(ctx.Zrdr, "ai.json");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var textures = new TextureArchive(texturesPath);
        var savedClock = Utils.GameClock.Current;
        var struck = new List<Node?>();
        Node3D? gunSite = null, targetSite = null, clearSite = null, rocketSite = null;
        var pool = new ProjectilePool(textures, null, null)
        {
            DamageSink = (body, _) =>
            {
                struck.Add(body);
                return true;
            },
        };
        var wall = Box("cannon_wall");
        try
        {
            ctx.Host.AddChild(pool);
            ctx.Host.AddChild(wall);
            Utils.GameClock.Current = new Utils.GameClock { Mode = Utils.GameClock.RunMode.FixedStep };
            TurretController? Gun(string weapon, Vector3 at, out Node3D site)
            {
                var defs = TurretDefs.Load(ctx.Zrdr);
                var gun = TorpedoInterceptSuites.BuildGun(ctx, defs, defs.All.First(d => !d.Carried && weapons.Get(d.WeaponName)?.Id == weapon), weapons, pool, at, out site);
                site.AddChild(Box("own"));
                return gun;
            }

            var gun = Gun("wep_23", GroupedSiteAt + new Vector3(400f, 0f, 0f), out gunSite);
            var target = Gun("wep_23", GroupedSiteAt + new Vector3(400f, 0f, -300f), out targetSite);
            if (gun == null || target == null)
                return;
            target.SetTeam(Session.InstantAction.InstantActionRuntime.EnemyTeam);
            pool.RegisterWorldTurrets(new[] { target });
            void Stand(Vector3 at)
            {
                wall.Position = at;
                ctx.SyncPhysics();
            }

            // Steps one gun until the condition holds, and returns the seconds it took, or the limit.
            float Step(TurretController one, float limit, Func<bool> until)
            {
                float t = 0f;
                while (t < limit && !until())
                {
                    Utils.GameClock.Current!.BeginFrame(dt);
                    one.SimStep(dt);
                    pool.SimStep(dt);
                    t += dt;
                }
                return t;
            }

            var aside = GroupedSiteAt + new Vector3(500f, 0f, -150f);
            var between = GroupedSiteAt + new Vector3(400f, 0f, -150f);
            Stand(aside);
            Step(gun, 6f, () => false);
            ctx.Check(gun.ShotsFired > 3 && ReferenceEquals(gun.TargetSource, target) && struck.Count > 0 && struck.All(b => b != null && targetSite.IsAncestorOf(b)),
                $"both guns' own boxes stand on the line and neither blocks it: {gun.ShotsFired} shot(s), {struck.Count} strike(s), all on the target");

            Stand(between);
            float toBlock = Step(gun, 4f, () => gun.Gate == TurretGate.Blocked);
            ctx.Check(gun.Gate == TurretGate.Blocked && toBlock <= TurretController.CannonSightRecheckS + 1f,
                $"a stranger's box on the line stops the gun once its verdict runs out ({toBlock:0.00} s, {gun.Gate})");
            Stand(aside);
            int before = gun.ShotsFired;
            float held = Step(gun, 6f, () => gun.ShotsFired > before);
            ctx.Check(Mathf.Abs(held - TurretController.CannonSightRecheckS) < 0.1f,
                $"with the box gone the verdict still holds {TurretController.CannonSightRecheckS:0} s flat ({held:0.00} s to the next shot)");

            // Two guns of a hull, the nearer one behind the box. A gun that kept to the nearer would hold its fire for good, and so
            // would one whose rounds pierce that hull's gas bags.
            var clear = Gun("wep_23", GroupedSiteAt + new Vector3(520f, 0f, -290f), out clearSite);
            if (clear == null)
                return;
            clear.SetTeam(Session.InstantAction.InstantActionRuntime.EnemyTeam);
            pool.Structures = new DestructibleRegistry();
            pool.RegisterWorldTurrets(new[] { clear });
            Stand(between);
            foreach (var grade in new[] { ArmorGrade.Heavy, ArmorGrade.None })
            {
                foreach (var part in new[] { gun, target, clear })
                    part.HullArmor = grade;
                before = gun.ShotsFired;
                Step(gun, 8f, () => gun.ShotsFired > before + 1);
                ctx.Check(GasbagGate.MayDamageGasbag(gun.Weapon, grade) == (grade == ArmorGrade.None) && gun.ShotsFired > before + 1 && ReferenceEquals(gun.TargetSource, clear),
                    $"a hull's gun with the box before the nearer of two parts of a hull of armor {grade} fires at the farther ({gun.ShotsFired - before} shot(s), {gun.Gate}, on the {(ReferenceEquals(gun.TargetSource, clear) ? "farther" : "nearer")})");
            }

            // The second gun takes the first one's place, whose box would stand on its line.
            gunSite.Free();
            gunSite = null;
            var rocket = Gun("wep_06", GroupedSiteAt + new Vector3(400f, 0f, 0f), out rocketSite);
            if (rocket == null)
                return;
            ctx.SyncPhysics();
            pool.Clear();
            struck.Clear();
            Step(rocket, 8f, () => false);
            ctx.Check(gun.Weapon.IsCannon && !rocket.Weapon.IsCannon && rocket.ShotsFired > 0 && struck.Count > 0 && struck.All(b => b == wall),
                $"a gun whose round is not CANNON ({rocket.Weapon.Id}) takes no such test: {rocket.ShotsFired} shot(s), {struck.Count} strike(s), all on the box between");
        }
        finally
        {
            Utils.GameClock.Current = savedClock;
            gunSite?.Free();
            targetSite?.Free();
            clearSite?.Free();
            rocketSite?.Free();
            wall.Free();
            pool.Free();
            textures.Dispose();
        }
    }

    [Suite("turret-cannon-line-end",
        "a CANNON gun's own sight line ends where its target will be in the world, whatever its platform does: the gunner of a "
        + "climbing Kestrel fires at a gun that stands on the ground, and a gun under way sideways fires past a box that stands "
        + "as far off its target as the platform moves during the round's flight. Both lines would end in the obstacle if "
        + "they left the platform's own speed out. A gun with a rocket that is not CANNON strikes the same still target from that "
        + "platform, so its round leaves without the platform's speed, and it fires at a target too fast for the CANNON gun to lead")]
    internal static void CannonLineEnd(TestContext ctx)
    {
        const float dt = 1f / 60f;
        const float way = 25f;
        const string carrier = "player_kestrel";
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireZrdrEntry(ctx.Zrdr, "ai.json");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var stats = PlaneStats.Load(ctx.Zrdr, carrier);
        var textures = new TextureArchive(texturesPath);
        var savedClock = Utils.GameClock.Current;
        var struck = new List<Node?>();
        var stage = new Node3D { Name = "line_end_stage" };
        var pool = new ProjectilePool(textures, null, null)
        {
            DamageSink = (body, _) =>
            {
                struck.Add(body);
                return true;
            },
        };
        try
        {
            ctx.Host.AddChild(pool);
            ctx.Host.AddChild(stage);
            Utils.GameClock.Current = new Utils.GameClock { Mode = Utils.GameClock.RunMode.FixedStep };
            TurretController? Gun(string weapon, Vector3 at, out Node3D site)
            {
                var defs = TurretDefs.Load(ctx.Zrdr);
                var gun = TorpedoInterceptSuites.BuildGun(ctx, defs, defs.All.First(d => !d.Carried && weapons.Get(d.WeaponName)?.Id == weapon), weapons, pool, at, out site);
                site.Reparent(stage);
                return gun;
            }

            // Eight seconds, the last four counted. A gun reads its platform's speed from its second tick on, and the verdict of its
            // first tick stands for three seconds.
            int Fire(TurretController gun, Vector3 velocity)
            {
                int before = 0;
                pool.Clear();
                for (int i = 0; i < 480; i++)
                {
                    if (i == 240)
                    {
                        before = gun.ShotsFired;
                        struck.Clear();
                    }
                    if (gun.Site != null)
                        gun.Site.Position += velocity * dt;
                    Utils.GameClock.Current!.BeginFrame(dt);
                    gun.SimStep(dt);
                    pool.SimStep(dt);
                }
                return gun.ShotsFired - before;
            }

            // The target stands with its node on the ground and its model over it, as a shipped ground gun does.
            var at = GroupedSiteAt + new Vector3(3000f, 0f, 0f);
            var ground = Box("ground", new Vector3(2000f, BoxSide, 2000f));
            ground.Position = at + (Vector3.Down * (BoxSide / 2f));
            stage.AddChild(ground);
            var target = Gun("wep_23", at, out var targetSite);
            if (target == null)
                return;
            target.SetTeam(Session.InstantAction.InstantActionRuntime.EnemyTeam);
            var own = Box("own");
            own.Position = Vector3.Up * (BoxSide / 2f);
            own.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = Vector3.One * BoxSide } });
            targetSite.AddChild(own);
            pool.RegisterWorldTurrets(new[] { target });
            ctx.Check(target.WorldPosition.IsEqualApprox(at) && target.Centre.IsEqualApprox(own.GlobalPosition),
                $"the ground gun is a target at the middle of its model, {target.Centre.Y - at.Y:0.0} m over its node");

            // Placed and never stepped, the aeroplane keeps the speed and the climb it was set up with.
            var from = at + new Vector3(0f, 120f, 250f);
            var model = new PlaneBuilder(ctx.Planes, textures).Build(carrier);
            var host = new FlightController
            {
                PlaneModel = model,
                Collider = PlaneCollider.Build(model),
                PlayerIndex = 1,
                Team = AimAssist.PlayerTeam,
                Weapons = { Projectiles = pool },
                Seat = { UseKeyboard = false, AllowPause = false },
                IsHumanPiloted = false,
            };
            host.AddChild(model);
            host.Setup(new FlightModel(stats), null, new CamParams(), from, from + new Vector3(0f, 1f, -1f));
            stage.AddChild(host);
            ctx.SyncPhysics();
            var gunner = TurretController.BuildCarried(TurretDefs.Load(ctx.Zrdr), stats.TurretMounts, stats.DefName, model, weapons, host, pool).Single();
            gunner.Def.InaccuracyDeg = 0f;
            gunner.Def.YawMinDeg = gunner.Def.YawMaxDeg = gunner.Def.PitchMinDeg = gunner.Def.PitchMaxDeg = null;
            int shots = Fire(gunner, Vector3.Zero);
            ctx.Check(gunner.Weapon.IsCannon && gunner.PlatformVelocity.Y > 20f && shots > 1 && struck.Count > 0 && struck.All(b => b == own),
                $"a gunner climbing at {gunner.PlatformVelocity.Y:0} m/s fires {shots} {gunner.Weapon.Id} round(s) at the ground gun, {struck.Count} strike(s), on [{string.Join(",", struck.Select(b => b?.Name).Distinct())}] ({gunner.Gate})");

            // Clear of the ground, the same target with the box on the side the platform comes from.
            pool.UnregisterAircraft(host.Body!);
            stage.RemoveChild(host);
            host.Free();
            targetSite.Position += Vector3.Up * 400f;
            var start = targetSite.Position + new Vector3(-way * 4f, BoxSide / 2f, 300f);
            var under = Gun("wep_23", start, out _);
            if (under == null)
                return;
            var wall = Box("line_end_wall");
            wall.Position = own.GlobalPosition + (Vector3.Left * way * 300f / under.Weapon.Velocity!.Value);
            stage.AddChild(wall);
            ctx.SyncPhysics();
            shots = Fire(under, Vector3.Right * way);
            ctx.Check(own.GlobalPosition.X - wall.Position.X > BoxSide && shots > 1 && struck.Count > 0 && struck.All(b => b == own),
                $"a gun under way at {under.PlatformVelocity.X:0} m/s fires {shots} round(s) past the box {own.GlobalPosition.X - wall.Position.X:0.0} m beside its target, {struck.Count} strike(s), on [{string.Join(",", struck.Select(b => b?.Name).Distinct())}] ({under.Gate})");

            // With the platform's speed the rocket would pass wide of the target by more than the box is long.
            stage.RemoveChild(wall);
            wall.Free();
            var rocket = Gun("wep_06", start, out _);
            if (rocket == null)
                return;
            ctx.SyncPhysics();
            shots = Fire(rocket, Vector3.Right * way);
            ctx.Check(!rocket.Weapon.IsCannon && way * 300f / rocket.Weapon.Velocity!.Value > BoxSide && shots > 0 && struck.Count > 0 && struck.All(b => b == own),
                $"a {rocket.Weapon.Id} gun under way at {rocket.PlatformVelocity.X:0} m/s fires {shots} round(s) at the still target, {struck.Count} strike(s), on [{string.Join(",", struck.Select(b => b?.Name).Distinct())}] ({rocket.Gate})");

            // Two ticks give the target a speed no round here can catch, and it keeps it while it stands. The rocket flies as slowly
            // as the ring gun's round, so the same target outruns both.
            const float outrun = 440f;
            target.SimStep(dt);
            targetSite.Position += Vector3.Forward * outrun * dt;
            target.SimStep(dt);
            targetSite.Position += Vector3.Back * outrun * dt;
            ctx.SyncPhysics();
            rocket.Weapon.Velocity = under.Weapon.Velocity;
            int held = Fire(under, Vector3.Zero);
            ctx.Check(target.PlatformVelocity.Length() > under.Weapon.Velocity!.Value && held == 0 && under.Gate == TurretGate.NoSolution,
                $"at a target that flees at {target.PlatformVelocity.Length():0} m/s the {under.Weapon.Id} gun holds its fire ({held} shot(s), {under.Gate})");
            shots = Fire(rocket, Vector3.Zero);
            ctx.Check(shots > 0 && struck.Count > 0 && struck.All(b => b == own),
                $"and the {rocket.Weapon.Id} gun fires where the target is ({shots} shot(s), {struck.Count} strike(s), {rocket.Gate})");
        }
        finally
        {
            Utils.GameClock.Current = savedClock;
            pool.Free();
            stage.Free();
            textures.Dispose();
        }
    }

    // The rig an aagun entry's PARTS resolve against: turret, gun, firepoint, plus the one
    // collider body a world gun's `col` takes, engulfing the gun's node past the skirt.
    private static Node3D Rig(string siteName, out StaticBody3D ownBody)
    {
        var site = Named(siteName);
        var turret = Named("turret");
        var gun = Named("gun");
        var firepoint = Named("firepoint");
        firepoint.Position = new Vector3(0f, 0f, -2f);
        gun.AddChild(firepoint);
        turret.AddChild(gun);
        site.AddChild(turret);
        ownBody = Box("col");
        ownBody.Position = new Vector3(0f, BoxSide / 2f, 0f);
        site.AddChild(ownBody);
        return site;
    }

    // A rig node the PARTS lookup can find: the builder reads the world's name meta, not Node.Name.
    private static Node3D Named(string name)
    {
        var node = new Node3D { Name = name };
        node.SetMeta(BuiltNode.NameMeta, name);
        return node;
    }

    // One trimesh box body on the world layer, two-sided so a ray leaving it from inside registers
    // the way a world mesh's own faces do.
    private static StaticBody3D Box(string name, Vector3? size = null)
    {
        var body = new StaticBody3D { Name = name, CollisionLayer = CollisionLayers.World, CollisionMask = 0 };
        var shape = new BoxMesh { Size = size ?? new Vector3(BoxSide, BoxSide, BoxSide) }.CreateTrimeshShape();
        shape.BackfaceCollision = true;
        body.AddChild(new CollisionShape3D { Shape = shape });
        return body;
    }
}
