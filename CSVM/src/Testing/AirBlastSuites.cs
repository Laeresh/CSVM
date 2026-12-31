using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Effects;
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
        "under Enhanced every airframe's death in the air draws our fireballs and smoke in place of the data's, a damaged plane still flying keeps the data's own fire, a respawn ends ours, and a live switch to Original gives the rest of a death back to the data, which under Original draws all of it. The own plane burns ours, then blows up once where its data breaks it up, a rocket's fireball is ours where a building's is not, and so is the splash of a plane, which keeps its sound, and of a torpedo. One pressure wave stands in for the rings of a high-explosive rocket, of a torpedo and of an armour-piercing rocket, and three for a sonic burst's (#495)")]
    internal static void AirBlastsReplaceTheData(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.Data.Sounds, $"sound archive (soundsh)");
        ctx.WithWorld(ctx.Chapter, collision: false, world =>
        {
            var textures = new TextureArchive(ctx.ChapterTextures(world.Chapter));
            var clock = GameClock.Current;
            var factory = new WorldEffectsFactory(SessionSpec.Parse(Array.Empty<string>()), ctx.Host, () => Vector3.Zero, new EffectAmbience());
            var projectiles = new ProjectilePool(textures, null, null);
            // The world is shared with later suites, whose effects would go on playing in this one's runtime.
            var runtime = world.Session.Runtime;
            var (effect, effectStop, copyMoving) = (runtime.ExternalEffect, runtime.ExternalEffectStop, runtime.CopyMoving);
            try
            {
                GameClock.Current = null;
                ctx.Host.AddChild(projectiles);
                var roster = Roster(ctx, world, textures, factory, projectiles);
                var effects = factory.EnsureWorldEffects(world.Gamez, world.Session.Builder.Scene, textures, world.Session.Program, runtime, projectiles)!;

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

                var cracks = factory.EffectStage!.FindChildren("ap_cracks*", string.Empty, true, false)
                    .SelectMany(n => n.FindChildren("*", nameof(MeshInstance3D), true, false).Prepend(n)).OfType<MeshInstance3D>().ToArray();
                ctx.Check(cracks.Length > 0 && cracks.All(m => m.Layers == 0), $"none of the {cracks.Length} armour-piercing rings of the data draws while ours stand");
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

                OwnPlane(ctx, world, textures, factory, blasts);
                WeaponBlasts(ctx, world, effects, projectiles, blasts);
                using (var plane = new Doomed(roster, factory, ctx.PlaneName, lane++))
                    Splashes(ctx, world, effects, plane, blasts);
                using (var plane = new Doomed(roster, factory, ctx.PlaneName, lane))
                {
                    plane.Kill(1f);
                    ctx.Check(plane.DataFireballs == 0 && blasts.PuffCount > 0, $"the next death is ours until the switch");
                    GraphicsMode.Resolve(GraphicsMode.Default);
                    factory.FollowGraphicsMode();
                    plane.Run(3.5f);
                    ctx.Check(cracks.All(m => m.Layers != 0), $"switched to Original, the armour-piercing rings draw again");
                    ctx.Check(factory.AirBlasts == null && plane.DataFireballs > 0,
                        $"switched to Original while it falls, the data plays the pieces' {plane.DataFireballs} fireballs");
                }
            }
            finally
            {
                GraphicsMode.Resolve(GraphicsMode.Default);
                factory.FollowGraphicsMode();
                (runtime.ExternalEffect, runtime.ExternalEffectStop, runtime.CopyMoving) = (effect, effectStop, copyMoving);
                GameClock.Current = clock;
                projectiles.Free();
                textures.Dispose();
            }
        });
    }

    // ⚠ Each name of the table is matched by string, so a misspelt one would leave the original's sprites unnoticed.
    [Suite("redrawn-puffers",
        "every definition the enhanced presentation redraws is one of the chapter's with a puffer of its own, a rocket's trail runs ours in its place and its own again once the blasts are gone, and the buildings' fireball, fire and sparks stay the data's (#495)")]
    internal static void RedrawnPuffersStandIn(TestContext ctx)
    {
        ctx.WithWorld(ctx.Chapter, collision: false, world =>
        {
            var states = new Dictionary<string, List<PufferState>>(StringComparer.OrdinalIgnoreCase);
            foreach (var def in world.Session.Program.Defs)
            {
                string name = def.AnimName ?? def.Name;
                foreach (var e in def.Sequences.SelectMany(s => s.Events).Where(e => e.Kind == "PufferState" && (e.Data.Num("active_state") ?? 0f) > 0f))
                {
                    if (!states.TryGetValue(name, out var list))
                        states[name] = list = new();
                    list.Add(PufferState.FromAnimEvent(e.Data, name));
                }
            }

            // The two emitters the remake builds in code, under a name of their own.
            foreach (string name in RedrawnPuffers.Redrawn.Except(new[] { "exhaust", "glidebomb_trail" }))
            {
                ctx.Check(states.TryGetValue(name, out var own) && own.Any(s => RedrawnPuffers.For(s) != null),
                    $"{name}: {own?.Count ?? 0} puffers in {ctx.Chapter}, and ours for one at least");
            }

            foreach (string name in new[] { Fireball, "small_fireball", "large_30sec_fire", "small_yellow_sparks" })
                ctx.Check(states.TryGetValue(name, out var own) && own.All(s => RedrawnPuffers.For(s) == null), $"{name}: a building's too, so it stays");

            var ambience = new EffectAmbience();
            var textures = new TextureArchive(ctx.ChapterTextures(world.Chapter));
            var clock = GameClock.Current;
            GameClock.Current = null;
            var blasts = AirBlasts.Attach(ctx.Host, ambience, _ => { }, at => at.Y);
            var trail = Puffer.Create(states["he_rocket"][0], textures, ambience: ambience)!;
            try
            {
                ctx.Host.AddChild(trail);
                float flown = 0f;
                void Fly(int steps)
                {
                    for (int i = 0; i < steps; i++, flown += 20f)
                        trail.Emit(new Vector3(0f, 0f, -flown), Basis.Identity, Dt);
                }

                Puffer[] Ours() => blasts.GetChildren().OfType<Puffer>().Where(p => p.State.Name == "he_rocket_trail_smoke").ToArray();
                Fly(10);
                ctx.Check(Ours().Length == 1 && trail.LiveCount > 100 && Ours()[0].LiveCount == trail.LiveCount,
                    $"200 m of a rocket's flight lay {trail.LiveCount} puffs, all of them ours");
                trail.Stop();
                Fly(1);
                ctx.Check(Ours().Length == 2, $"the next rocket gets another while the first one's smoke hangs ({Ours().Length})");
                trail.Clear();
                ctx.Check(trail.LiveCount == 0, $"cleared, it counts none");
                blasts.Free();
                Fly(10);
                ctx.Check(ambience.Redraw == null && trail.LiveCount > 50, $"with the blasts gone it lays {trail.LiveCount} puffs of its own");
            }
            finally
            {
                GameClock.Current = clock;
                trail.Free();
                if (GodotObject.IsInstanceValid(blasts))
                    blasts.Free();
                textures.Dispose();
            }
        });
    }

    // The own plane's definition calls no fireball: ours comes with the break-up, after the pilot is out.
    private static void OwnPlane(TestContext ctx, TestWorld world, TextureArchive textures, WorldEffectsFactory factory, AirBlasts blasts)
    {
        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        var builder = new PlaneBuilder(ctx.Planes, textures);
        var model = builder.Build(ctx.PlaneName);
        var player = new FlightController
        {
            PlaneModel = model,
            Collider = PlaneCollider.Build(model),
            PlayerIndex = 0,
            Seat = { UseKeyboard = false, PadDevices = Array.Empty<int>(), AllowPause = false },
            Damage = PlaneDamage.For(stats),
        };
        player.AddChild(model);
        var at = new Vector3(0f, 1500f, 6000f);
        player.Setup(new FlightModel(stats), null, new CamParams(), at, at + Vector3.Forward);
        ctx.Host.AddChild(player);
        Rigs(ctx, factory).BuildFlightCrashRuntime(player, builder, ctx.PlaneName, world.Gamez, world.Session.Builder.Scene, textures, world.Session.Program, verbose: false, planesGamez: ctx.Planes);
        using var plane = new Doomed(player, factory);
        int before = blasts.BlastCount;
        plane.Kill(3f);
        ctx.Check(blasts.BlastCount == before && blasts.PuffCount > 50, $"the own plane burns ours before it breaks up ({blasts.PuffCount} puffs, {blasts.BlastCount - before} fireballs)");
        plane.Run(4f);
        ctx.Check(blasts.BlastCount == before + 1, $"and blows up once when it does ({blasts.BlastCount - before})");
        plane.Respawn();
        plane.Run(6f);
        ctx.Check(blasts.PuffCount == 0, $"flying again it trails none of ours ({blasts.PuffCount} puffs)");
    }

    private static void WeaponBlasts(TestContext ctx, TestWorld world, AnimRuntime effects, ProjectilePool projectiles, AirBlasts blasts)
    {
        var takes = effects.TakesCall!;
        AnimDefinition Def(string name) => world.Session.Program.Defs.First(d => d.AnimName == name);
        int before = blasts.BlastCount;
        projectiles.EffectSink!(Fireball, Vector3.Zero, Basis.Identity, 0f);
        ctx.Check(blasts.BlastCount == before + 1, $"a rocket's fireball on a wall is ours");
        ctx.Check(takes(Def("he_ground_effect"), Fireball, Vector3.Zero) && blasts.BlastCount == before + 2, $"and the one its blast calls");
        ctx.Check(!takes(Def("large_30sec_fire"), Fireball, Vector3.Zero) && blasts.BlastCount == before + 2, $"a building's stays the data's");
        int waves = blasts.WaveCount;
        ctx.Check(takes(Def("he_ground_effect"), "call_he_ring", Vector3.Zero) && takes(Def("he_ground_effect"), "call_he_ring1", Vector3.Zero) && blasts.WaveCount == waves + 1, $"one pressure wave stands in for the blast's two rings");
        ctx.Check(takes(Def("torpedo_ground_effect"), "call_car_ring", Vector3.Zero) && blasts.WaveCount == waves + 2, $"one for the ring of a torpedo on the ground");
        ctx.Check(takes(Def(EffectCatalogue.TorpedoWater), "call_car_ring", Vector3.Zero) && blasts.WaveCount == waves + 3, $"and one for its ring on the water");
        // ⚠ The armour-piercing call has to run on: its end puts the burst's smoke and light out. Only its mesh is hidden.
        ctx.Check(!takes(Def("ap_ground_effect"), "call_cracks", Vector3.Zero) && blasts.WaveCount == waves + 4, $"an armour-piercing rocket's ring gets a wave, and the data's call runs too");
        var sonic = Def("sonic_ground_effect");
        ctx.Check(new[] { "ring_up1", "ring_up2", "ring_up3", "ring_up4" }.All(ring => takes(sonic, ring, Vector3.Zero)) && blasts.WaveCount == waves + 4
            && takes(sonic, "ring_down1", Vector3.Zero) && blasts.WaveCount == waves + 7, $"and three waves stand in for a sonic burst's five rings");
        for (float t = 0f; t < 6f; t += Dt)
            blasts._Process(Dt);
    }

    private static void Splashes(TestContext ctx, TestWorld world, AnimRuntime effects, Doomed plane, AirBlasts blasts)
    {
        AnimDefinition Def(string name) => world.Session.Program.Defs.First(d => d.AnimName == name);
        int before = blasts.SplashCount;
        ctx.Check(effects.TakesCall!(Def("torpedo_water_effect"), "huge_splash", Vector3.Zero) && blasts.SplashCount == before + 1, $"a torpedo's splash is ours");
        ctx.Check(!effects.TakesCall!(Def("large_30sec_fire"), "huge_splash", Vector3.Zero) && blasts.SplashCount == before + 1, $"any other caller's stays the data's");
        ctx.Check(plane.Takes(Def("ai_crash_water"), AirDeath.Splash) && blasts.SplashCount == before + 2, $"a plane's in the sea is ours");

        using var archive = new SoundArchive(ctx.Sounds);
        var sounds = new WorldSounds(SoundDefs.Load(ctx.Zrdr), SoundDefs.LoadGroups(ctx.Zrdr)) { Loader = (d, warn) => archive.Find(d.WavName, d.Looped, warn) };
        ctx.Host.AddChild(sounds);
        try
        {
            new AirDeath(null!, null, false, () => blasts, sounds).Take("ai_crash_water", AirDeath.Splash, Vector3.Zero, Vector3.Zero);
            ctx.Check(sounds.OneShotsStarted == 1, $"and it starts the sound of the definition it stands in for ({sounds.OneShotsStarted})");
        }
        finally
        {
            sounds.FlushOneShots();
            sounds.Free();
        }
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
        return new FlightRoster(FlightRosterPolicy.From(spec), new LiveryResolver(spec.Aircraft, ctx.DataRoot), Rigs(ctx, factory), ctx.Host, inputs, bindings, new HumanRosterBindings());
    }

    // The planes' crash rigs, whose fireballs go to the blasts of the session's effects, as GameSession hands them on.
    private static CrashRigFactory Rigs(TestContext ctx, WorldEffectsFactory effects) =>
        new(SessionSpec.Parse(Array.Empty<string>()), ctx.Host, new EffectAmbience()) { AirBlasts = () => effects.AirBlasts };

    // One AI plane on a lane of its own, stepped by hand, and what its rig played of the data's.
    private sealed class Doomed : IDisposable
    {
        private readonly FlightController _plane;
        private readonly AnimRuntime _rig;
        private readonly WorldEffectsFactory _factory;

        public Doomed(FlightRoster roster, WorldEffectsFactory factory, string name, int lane)
            : this(Spawn(roster, name, new Vector3(lane * 3000f, 1500f, 0f)), factory)
        {
        }

        public Doomed(FlightController plane, WorldEffectsFactory factory)
        {
            _factory = factory;
            _plane = plane;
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

        public bool Takes(AnimDefinition caller, string name) => _rig.TakesCall!(caller, name, _plane.GlobalPosition);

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

        private static FlightController Spawn(FlightRoster roster, string name, Vector3 at) =>
            roster.SpawnAi(new AiSpawn(name, at, at + Vector3.Forward, AiPilot.HoldingCourse(at, at + Vector3.Forward)));
    }
}
