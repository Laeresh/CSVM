using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Session.InstantAction;
using CSVM.Session.World;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>What the hull a turret stands on does to that turret's fire. A round owns its gun's own rig alone, so the
/// rest of the hull stops it. Every gun still has open air to fire through.</summary>
internal static class TurretOwnHullSuites
{
    private const float Dt = 1f / 30f;

    [Suite("turret-round-strikes-own-hull",
        "a round a zeppelin's gun fires strikes the gun's own hull: over C1/IA1's multiplayer1zep, each stern rocket gun is "
        + "given a hostile turret standing behind the upper tail fin, fires at it for 20 s because its rocket is not CANNON, and "
        + "strikes the fin and never the target; with the target in the open no rocket strikes the hull")]
    internal static void RoundStrikesOwnHull(TestContext ctx)
    {
        RequireTurrets(ctx, out var texturesPath);
        ctx.WithWorld("C1", collision: true, world =>
        {
            using var bench = new Bench(ctx, texturesPath, world);
            var hull = world.Runtime.FindNodes("multiplayer1zep").Single();
            var weapons = WeaponDefs.Load(ctx.Zrdr, null);
            var defs = TurretDefs.Load(ctx.Zrdr);
            var rings = bench.Wake(hull);
            var target = TorpedoInterceptSuites.BuildGun(ctx, defs, defs.All.First(d => !d.Carried), weapons, bench.Pool, hull.GlobalPosition, out var site);
            try
            {
                if (target == null)
                    return;
                var body = new StaticBody3D { CollisionLayer = CollisionLayers.World, CollisionMask = 0 };
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Vector3.One * 6f } });
                site.AddChild(body);
                bench.Pool.RegisterWorldTurrets(new[] { target });
                // g453 is the upper tail fin: 9.6 m thick, 36 m high and 154 m long over the stern.
                foreach (string name in new[] { "noseballgun51", "noseballgun52" })
                {
                    var ring = rings.Single(r => r.Label.EndsWith("@" + name, StringComparison.Ordinal));
                    var lines = bench.Arc(ring).ToList();
                    var behind = lines.Where(l => l.Struck == "g453" && l.Distance > 20f).ToList();
                    var open = lines.Where(l => l.Open).ToList();
                    if (behind.Count == 0 || open.Count == 0)
                    {
                        ctx.Check(false, $"{name}'s arc holds a line behind the fin ({behind.Count}) and one in the open ({open.Count})");
                        continue;
                    }

                    foreach (var line in new[] { behind.OrderBy(l => l.Distance).ElementAt(behind.Count / 2), open[open.Count / 2] })
                    {
                        site.GlobalPosition = ring.WorldPosition + (line.Dir * (line.Struck == null ? 150f : line.Distance + 60f));
                        ctx.SyncPhysics();
                        int before = ring.ShotsFired;
                        bench.Fire(ring, 20f);
                        int shots = ring.ShotsFired - before;
                        var onHull = bench.Struck.Where(b => b != null && hull.IsAncestorOf(b)).Select(b => WorldCollision.OwnerOf(b!).Name.ToString()).ToList();
                        int onTarget = bench.Struck.Count(b => b == body);
                        ctx.Check(shots > 3 && ReferenceEquals(ring.TargetSource, target) && (line.Struck == null ? onHull.Count == 0 && onTarget > 0 : onHull.Contains("g453") && onTarget == 0),
                            $"{name}, its target {(line.Struck == null ? "in the open" : $"behind its own {line.Struck}, {line.Distance:0} m off")}: {shots} rocket(s), {onTarget} on the target, {onHull.Count} on its own hull [{string.Join(",", onHull.Distinct())}]");
                    }
                }
            }
            finally
            {
                site.Free();
            }
        });
    }

    [Suite("turret-guns-engage-in-the-open",
        "no zeppelin's gun is silenced by the hull it stands on: every gun of the zeppelins C1/IA1 parks and of the Liberty class "
        + "is given a hostile plane on a line of its own arc clear of the hull, 250 m out, and fires at it within 3 s with no round "
        + "on its own hull; the shipped hulls' guns and the class's guns both hurt the plane")]
    internal static void GunsEngageInTheOpen(TestContext ctx) =>
        GunsEngage(ctx, new[] { "multiplayer1zep", "multiplayer2zep", "piratezep" }, cls => cls.Name == "liberty");

    [Suite("turret-class-guns-engage",
        "no zeppelin class's gun is silenced by the hull it stands on: turret-guns-engage-in-the-open's check over every class that carries a turret")]
    internal static void ClassGunsEngage(TestContext ctx) => GunsEngage(ctx, Array.Empty<string>(), _ => true);

    private static void GunsEngage(TestContext ctx, IReadOnlyList<string> shippedHulls, Func<ZeppelinClass, bool> takes)
    {
        RequireTurrets(ctx, out var texturesPath);
        ctx.WithPrivateWorld("C1", collision: true, world =>
        {
            using var bench = new Bench(ctx, texturesPath, world);
            var hulls = new List<(string Name, Func<Node3D?> Build)>();
            foreach (string shipped in shippedHulls)
                hulls.Add((shipped, () => world.Runtime.FindNodes(shipped).SingleOrDefault()));
            int stands = 0;
            foreach (var cls in ZeppelinCatalogue.Shipped.Classes.Values.Where(c => c.Turrets.Count > 0 && takes(c)).OrderBy(c => c.Name, StringComparer.Ordinal))
            {
                hulls.Add((cls.Name, () =>
                {
                    var stand = new Node3D { Name = "stand_" + cls.Name, Position = new Vector3(4000f * ++stands, 4000f, 0f) };
                    world.Runtime.WorldRoot!.AddChild(stand);
                    var built = Session.Career.CargoHull.Build(cls, stand, world.Runtime, null);
                    if (built != null)
                        bench.Runtime.Adopt(built);
                    return built;
                }
                ));
            }

            float shippedDamage = 0f, classDamage = 0f;
            foreach (var (name, build) in hulls)
            {
                var hull = build();
                if (hull == null)
                {
                    ctx.Check(false, $"{name}: the hull is built");
                    continue;
                }

                var rings = bench.Wake(hull);
                var quiet = new List<string>();
                var own = new List<string>();
                int shots = 0;
                foreach (var ring in rings)
                {
                    string who = ring.Site!.HasMeta("part") ? ring.Site.GetMeta("part").AsString() : AnimRuntime.NameOf(ring.Site);
                    if (bench.Arc(ring).Where(l => l.Open).Take(1).ToList() is not [var line])
                    {
                        quiet.Add($"{who}:no open air");
                        continue;
                    }

                    bench.PlacePlane(ring.WorldPosition + (line.Dir * 250f), ring.WorldPosition);
                    int before = ring.ShotsFired;
                    float taken = bench.Fire(ring, 3f);
                    if (ZeppelinCatalogue.Shipped.Classes.ContainsKey(name))
                        classDamage += taken;
                    else
                        shippedDamage += taken;
                    shots += ring.ShotsFired - before;
                    if (ring.ShotsFired == before)
                        quiet.Add($"{who}:{ring.Gate}");
                    if (bench.Struck.Any(b => b != null && hull.IsAncestorOf(b)))
                        own.Add(who);
                }
                ctx.Check(rings.Count > 0 && quiet.Count == 0 && own.Count == 0,
                    $"{name}: {rings.Count} gun(s) fire {shots} round(s) in the open; silent [{string.Join(",", quiet)}], on their own hull [{string.Join(",", own)}]");
                world.Runtime.SetTargetActive(hull, false);
            }

            ctx.Check((shippedHulls.Count == 0 || shippedDamage > 0f) && classDamage > 0f, $"the shipped hulls' rounds take {shippedDamage:0} points off the plane, the classes' {classDamage:0}");
        });
    }

    private static void RequireTurrets(TestContext ctx, out TextureSet textures)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireZrdrEntry(ctx.Zrdr, "ai.json");
        textures = ctx.ChapterTextures("C1");
        ctx.RequireData(textures, $"C1 textures");
    }

    // One line of a gun's arc. Open means that it and all lines 10 degrees about it run clear.
    private readonly record struct Line(Vector3 Dir, string? Struck, float Distance, bool Open);

    // A world's emplacements, the pool they fire into and one held plane, on a clock the suite steps.
    private sealed class Bench : IDisposable
    {
        private const float Reach = 300f;

        private readonly TestContext _ctx;
        private readonly TestWorld _world;
        private readonly TextureArchive _textures;
        private readonly GameClock? _savedClock = GameClock.Current;
        private FlightController? _plane;

        public Bench(TestContext ctx, TextureSet textures, TestWorld world)
        {
            (_ctx, _world) = (ctx, world);
            _textures = new TextureArchive(textures);
            Pool = new ProjectilePool(_textures, null, null)
            {
                DamageSink = (body, _) =>
                {
                    Struck.Add(body);
                    return true;
                },
            };
            ctx.Host.AddChild(Pool);
            Runtime = new TurretEmplacementRuntime(TurretDefs.Load(ctx.Zrdr), WeaponDefs.Load(ctx.Zrdr, null),
                (pattern, scope) => world.Runtime.FindNodes(pattern, scope), Pool);
            GameClock.Current = new GameClock { Mode = GameClock.RunMode.FixedStep };
        }

        public ProjectilePool Pool { get; }

        public TurretEmplacementRuntime Runtime { get; }

        public List<Node?> Struck { get; } = new();

        public void Dispose()
        {
            GameClock.Current = _savedClock;
            _plane?.Free();
            Runtime.Free();
            Pool.Free();
            _textures.Dispose();
        }

        // Shows the hull, solid, with its guns awake on the enemy side and never bored.
        public List<TurretController> Wake(Node3D hull)
        {
            _world.Runtime.SetTargetActive(hull, true);
            foreach (var body in hull.FindChildren("*", nameof(CollisionObject3D), true, false).OfType<CollisionObject3D>())
                PhysicsServer3D.BodySetState(body.GetRid(), PhysicsServer3D.BodyState.Transform, body.GlobalTransform);
            Runtime.SetTeamUnder(hull, InstantActionRuntime.EnemyTeam);
            Runtime.SetActivatedUnder(hull, true);
            var rings = Runtime.Emplacements.Where(t => t.Site is { } s && hull.IsAncestorOf(s)).ToList();
            foreach (var ring in rings)
                ring.Def.BoredMin = ring.Def.BoredMax = 0f;
            return rings;
        }

        // The gun's arc in 10 degree steps from its middle out, read against everything but its own rig.
        public IEnumerable<Line> Arc(TurretController ring)
        {
            var anchor = ring.YawNode ?? ring.PitchNode;
            var space = anchor.GetWorld3D().DirectSpaceState;
            var basis = (((anchor.GetParent() as Node3D)?.GlobalBasis ?? Basis.Identity) * anchor.Transform.Basis).Orthonormalized();
            var def = ring.Def;
            float Clear(float yaw, float pitch, out string? struck)
            {
                struck = null;
                var from = ring.WorldPosition;
                var query = PhysicsRayQueryParameters3D.Create(from, from + (basis * TurretController.LocalDir(yaw, pitch) * Reach), CollisionLayers.World);
                query.Exclude = ring.SiteColliderRids();
                using var hit = space.IntersectRay(query);
                if (hit.Count == 0)
                    return Reach;
                struck = WorldCollision.OwnerOf((Node)hit["collider"].Obj!).Name.ToString();
                return from.DistanceTo((Vector3)hit["position"]);
            }

            float yaw0 = def.YawRestricted ? def.YawMinDeg!.Value : -180f, yaw1 = def.YawRestricted ? def.YawMaxDeg!.Value : 170f;
            float pitch0 = def.PitchRestricted ? def.PitchMinDeg!.Value : -80f, pitch1 = def.PitchRestricted ? def.PitchMaxDeg!.Value : 80f;
            var steps = from yaw in Enumerable.Range(0, (int)((yaw1 - yaw0) / 10f) + 1).Select(i => yaw0 + (10f * i))
                        from pitch in Enumerable.Range(0, (int)((pitch1 - pitch0) / 10f) + 1).Select(i => pitch0 + (10f * i))
                        orderby Mathf.Abs(yaw - ((yaw0 + yaw1) * 0.5f)) + Mathf.Abs(pitch - ((pitch0 + pitch1) * 0.5f))
                        select (yaw, pitch);
            foreach (var (yaw, pitch) in steps)
            {
                float at = Clear(yaw, pitch, out var struck), least = at;
                for (int i = 0; i < 8 && least >= Reach; i++)
                    least = Clear(yaw + (10f * Mathf.Cos(i * Mathf.Pi / 4f)), pitch + (10f * Mathf.Sin(i * Mathf.Pi / 4f)), out _);
                yield return new Line(basis * TurretController.LocalDir(yaw, pitch), struck, at, least >= Reach);
            }
        }

        public void PlacePlane(Vector3 at, Vector3 facing)
        {
            if (_plane == null)
            {
                var stats = PlaneStats.Load(_ctx.Zrdr, _ctx.PlaneName);
                var model = new PlaneBuilder(_ctx.Planes, _textures).Build(_ctx.PlaneName);
                _plane = new FlightController
                {
                    PlaneModel = model,
                    Collider = PlaneCollider.Build(model),
                    Damage = new PlaneDamage(stats.DestroyableParts),
                    PlayerIndex = 0,
                    Weapons = { Projectiles = Pool },
                    Seat = { UseKeyboard = false, AllowPause = false },
                    IsHumanPiloted = false, // a human's warning-shot shield would eat the first cannon rounds
                };
                _plane.AddChild(model);
                _plane.Setup(new FlightModel(stats), _ctx.Camera, new CamParams(), at, facing);
                _ctx.Host.AddChild(_plane);
            }

            _plane.PlaceHeld(at, facing);

            // ⚠ The plane's body is kinematic, and the server reads a pose written to one as a move target. Static takes it at once.
            foreach (var body in _plane.FindChildren("*", nameof(CollisionObject3D), true, false).OfType<CollisionObject3D>().Where(b => b.CollisionLayer == CollisionLayers.Aircraft))
            {
                PhysicsServer3D.BodySetMode(body.GetRid(), PhysicsServer3D.BodyMode.Static);
                PhysicsServer3D.BodySetState(body.GetRid(), PhysicsServer3D.BodyState.Transform, body.GlobalTransform);
            }
        }

        // Ticks one gun alone, and returns the points its rounds took off the plane. The plane is mended every tick, so it never dies.
        public float Fire(TurretController ring, float seconds)
        {
            float hurt = 0f;
            Struck.Clear();
            for (int i = 0; i < (int)(seconds / Dt); i++)
            {
                GameClock.Current!.BeginFrame(Dt);
                float before = Points();
                ring.SimStep(Dt);
                Pool.SimStep(Dt);
                hurt += before - Points();
                _plane?.Damage!.Reset();
            }
            Pool.Clear();
            return hurt;
        }

        private float Points() => _plane?.Damage!.Parts.Values.Sum(p => p.Hp + p.Armor) ?? 0f;
    }
}
