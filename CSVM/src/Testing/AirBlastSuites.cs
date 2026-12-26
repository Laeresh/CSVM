using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Session.Roster;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The enhanced presentation's planes blown up in the air (<see cref="Effects.AirBlasts"/>), on planes the
/// roster spawns and the production kill. The look itself is judged at the controls.</summary>
internal static class AirBlastSuites
{
    private const float Dt = 1f / 60f;
    private const string Fireball = "large_fireball";

    // ⚠ The damaged plane is the case that fails quietly: it burns from a puffer named as the wreck's.
    [Suite("air-blasts",
        "under Enhanced every airframe's death in the air draws our fireballs and smoke in place of the data's, a damaged plane still flying keeps the data's own fire, a respawn ends ours, and a live switch to Original gives the rest of a death back to the data, which under Original draws all of it (#495)")]
    internal static void AirBlastsReplaceTheData(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.WithWorld(ctx.Chapter, collision: false, world =>
        {
            var textures = new TextureArchive(ctx.ChapterTextures(world.Chapter));
            var clock = GameClock.Current;
            var factory = new WorldEffectsFactory(SessionSpec.Parse(Array.Empty<string>()), ctx.Host, () => Vector3.Zero);
            var projectiles = new ProjectilePool(textures, null, null);
            try
            {
                GameClock.Current = null;
                ctx.Host.AddChild(projectiles);
                var roster = Roster(ctx, world, textures, factory, projectiles);
                factory.EnsureWorldEffects(world.Gamez, world.Session.Builder.Scene, textures, world.Session.Program, world.Session.Runtime);

                ctx.Check(factory.AirBlasts == null, $"Original builds no air blasts");
                using (var plane = new Doomed(roster, factory, ctx.PlaneName, 0))
                {
                    plane.Kill(4.5f);
                    ctx.Check(plane.DataFireballs > 0, $"ABLE-TO-FAIL CONTROL: Original plays the data's fireball {plane.DataFireballs} times");
                }

                GraphicsMode.Resolve(GraphicsMode.EnhancedWord);
                factory.FollowGraphicsMode();
                if (factory.AirBlasts is not { } blasts)
                {
                    ctx.Check(false, $"a live switch to Enhanced builds the air blasts");
                    return;
                }

                int lane = 1;
                foreach (string name in EffectCatalogue.AirframeDestroyAnims.Keys)
                {
                    using var plane = new Doomed(roster, factory, name, lane++);
                    int before = blasts.BlastCount;
                    plane.Damage();
                    plane.Run(1f);
                    ctx.Check(blasts.PuffCount == 0 && blasts.BlastCount == before,
                        $"{name}: damaged and flying, it draws none of ours ({blasts.PuffCount} puffs)");
                    plane.Kill(1f / 60f);
                    ctx.Check(blasts.BlastCount > before, $"{name}: the kill draws our fireball in its first step");
                    plane.Run(4.5f);
                    ctx.Check(plane.DataFireballs == 0 && blasts.BlastCount >= before + 2,
                        $"{name}: {blasts.BlastCount - before} fireballs of ours and {plane.DataFireballs} of the data's");
                    ctx.Check(plane.PeakPuffs is > 100 and < 1024, $"{name}: at most {plane.PeakPuffs} puffs of smoke, under the 1024 a death can hold");
                    plane.Respawn();
                    plane.Run(6f);
                    ctx.Check(blasts.PuffCount == 0, $"{name}: flying again it trails none of ours ({blasts.PuffCount} puffs)");
                }

                using (var plane = new Doomed(roster, factory, ctx.PlaneName, lane))
                {
                    plane.Kill(1f);
                    ctx.Check(plane.DataFireballs == 0 && blasts.PuffCount > 0, $"the next death is ours until the switch");
                    GraphicsMode.Resolve(GraphicsMode.Default);
                    factory.FollowGraphicsMode();
                    plane.Run(3.5f);
                    ctx.Check(factory.AirBlasts == null && plane.DataFireballs > 0,
                        $"switched to Original while it falls, the data plays the pieces' {plane.DataFireballs} fireballs");
                }
            }
            finally
            {
                GraphicsMode.Resolve(GraphicsMode.Default);
                factory.FollowGraphicsMode();
                GameClock.Current = clock;
                projectiles.Free();
                textures.Dispose();
            }
        });
    }

    private static FlightRoster Roster(TestContext ctx, TestWorld world, TextureArchive textures, WorldEffectsFactory factory, ProjectilePool projectiles)
    {
        var spec = SessionSpec.Parse(Array.Empty<string>());
        var inputs = new AircraftAssemblyResources
        {
            PlanesGamez = ctx.Planes,
            StatsFor = plane => PlaneStats.Load(ctx.Zrdr, plane),
            AiStatsFor = (plane, aiDef) => PlaneStats.LoadForAi(ctx.Zrdr, plane, aiDef),
            PaintRng = new RandomNumberGenerator(),
            Zrdr = ctx.Zrdr,
            StockLoadouts = StockLoadouts.Load(),
            WeaponDefs = WeaponDefs.Load(ctx.Zrdr, null),
            Textures = textures,
            Shakes = ShakeDefs.Load(ctx.Zrdr),
        };
        var bindings = new FlightWorldBindings
        {
            Projectiles = projectiles,
            Gamez = world.Gamez,
            WorldScene = world.Session.Builder.Scene,
            CrashProgram = world.Session.Program,
        };
        return new FlightRoster(FlightRosterPolicy.From(spec), new LiveryResolver(spec.Aircraft, ctx.DataRoot), factory, ctx.Host, inputs, bindings, new HumanRosterBindings());
    }

    // One AI plane on a lane of its own, stepped by hand, and what its rig played of the data's.
    private sealed class Doomed : IDisposable
    {
        private readonly FlightController _plane;
        private readonly AnimRuntime _rig;
        private readonly WorldEffectsFactory _factory;

        public Doomed(FlightRoster roster, WorldEffectsFactory factory, string name, int lane)
        {
            var at = new Vector3(lane * 3000f, 1500f, 0f);
            _factory = factory;
            _plane = roster.SpawnAi(new AiSpawn(name, at, at + Vector3.Forward, AiPilot.HoldingCourse(at, at + Vector3.Forward)));
            _plane.CrashRig.Ensure();
            _rig = _plane.CrashRig.Runtime!;
            _rig.ManualAdvance = true;
            _rig.OnInstanceStarted += (def, _) => DataFireballs += (def.AnimName ?? def.Name) == Fireball ? 1 : 0;
        }

        public int DataFireballs { get; private set; }

        public int PeakPuffs { get; private set; }

        public void Damage()
        {
            var damage = _plane.Damage!;
            _plane.TakeCollisionHit(damage.WholeArmor, 0f, _plane.GlobalPosition, 0);
            foreach (float fraction in new[] { 0.7f, 0.42f, 0.2f })
                DestroyChoreographySuites.SpendHullTo(_plane, damage, fraction);
        }

        public void Kill(float seconds)
        {
            _plane.TakeRemoteDeath(null);
            Run(seconds);
        }

        public void Respawn() => _plane.Respawn();

        public void Run(float seconds)
        {
            for (float t = 0f; t < seconds; t += Dt)
            {
                _plane.SimStep(Dt);
                _rig.Advance(Dt);
                _factory.AirBlasts?._Process(Dt);
                PeakPuffs = Math.Max(PeakPuffs, _factory.AirBlasts?.PuffCount ?? 0);
            }
        }

        public void Dispose() => _plane.Free();
    }
}
