using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CSVM.Effects;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Session.Roster;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>Builds the session's one world-effects runtime, on first demand
/// (<see cref="EnsureWorldEffects"/>), with the burst lights and the heat shimmer an effect takes
/// under Enhanced Graphics. Constructed once per session, in <c>GameSession.StartSession</c>. The
/// runtime stays here; <c>GameSession</c> only hands it on. A plane's own crash rig is
/// <see cref="CrashRigFactory"/>'s.</summary>
public sealed class WorldEffectsFactory
{
    // A stop-less sustained effect (large_30sec_fire) would emit for the whole session; the
    // world-effects runtime bounds every PlayEffectAt instance to this many seconds (past the 30 s
    // fire, so it completes), then tears its puffers down.
    private const float EffectRuntimeTtl = 32f;

    // ANIM_STATE RUNNING in the mission script's own numbering (AnimRuntime.AnimStateOf): the
    // effect name still has a live instance. This is what a burst light reads as "the fireball is
    // still burning", so the light ends when the fireball does and not on a clock of its own.
    private const int AnimStateRunning = 2;

    private readonly SessionSpec _spec;
    private readonly Node3D _worldRoot;
    private readonly Func<Vector3> _playerPosition;
    // Every human's position, the world-effects runtime's own PLAYER_RANGE
    // gates (the ordnance washes' `If PlayerRange`) answer to the nearest of these, not the
    // single _playerPosition above. Null (a caller with no seam, e.g. AiCrashDefs' test rig)
    // leaves the runtime on _playerPosition alone, same as before C21.
    private readonly Func<IReadOnlyList<Vector3>>? _playerPositions;
    // Whether any human pilot is in a first-person view, for this runtime's own
    // PLAYER_1ST_PERSON conditions (the muzzle-burst and cockpit-bullethole defs branch on it).
    // Null leaves them answering false, the pre-cockpit reading.
    private readonly Func<bool>? _firstPersonView;
    // The session's wind, handed to every Puffer this factory's emitter factories build.
    private readonly EffectAmbience _ambience;

    private AnimRuntime? _worldEffects;

    // The session's heat-shimmer quads. Enhanced builds them with the world effects, or at the
    // first fireball without those. The faithful presentation leaves this null.
    private HeatShimmer? _shimmer;

    // The session's planes blown up in the air, built and freed with the shimmer, and what builds them on a live switch.
    private AirBlasts? _airBlasts;
    private Action? _buildAirBlasts;

    public WorldEffectsFactory(SessionSpec spec, Node3D worldRoot, Func<Vector3> playerPosition,
        EffectAmbience? ambience = null, Func<IReadOnlyList<Vector3>>? playerPositions = null,
        Func<bool>? firstPersonView = null)
    {
        _spec = spec;
        _worldRoot = worldRoot;
        _playerPosition = playerPosition;
        _playerPositions = playerPositions;
        _firstPersonView = firstPersonView;
        _ambience = ambience ?? EffectAmbience.Still;
    }

    /// <summary>The session's <see cref="UI.Boards.ScreenFlash"/> sink, handed to every runtime this
    /// factory builds, the three defs carrying an <c>FBFX_COLOR_FROM_TO</c> wash play here. Set
    /// once, before the first build; null leaves the event undrawn. Signature matches
    /// <see cref="Mech3.Anim.AnimRuntime.ScreenFlash"/>: the ramp, the burst's world point, and the
    /// def's own gate-radius squared.</summary>
    public Action<Color, Color, float, Vector3, float>? ScreenFlash { get; set; }

    /// <summary>The world-effects template stage, <see cref="EffectCatalogue.WorldStageRoots"/>'
    /// roots, one <c>pool&lt;N&gt;</c> container per slot. Null until
    /// <see cref="EnsureWorldEffects"/> has built the runtime. Exposed so <c>--effects-test</c> can
    /// report the mesh half: a puffer count says nothing about whether a template's meshes are
    /// visible. Observation only; the stage stays owned here.</summary>
    public Node3D? EffectStage { get; private set; }

    /// <summary>The session's one <c>touchdown_*</c> def vector, built against the same program the
    /// world-effects runtime binds. It is the original's global, built once at level init
    /// (<c>FUN_004735b0</c>) where each plane's crash vector is built at plane setup. Null until
    /// <see cref="EnsureWorldEffects"/> has run. <c>HumanFlightAdapter</c> hands it to every
    /// controller, so all rigs index the ONE vector rather than each building its own.</summary>
    public SurfaceDefTable? TouchdownDefs { get; private set; }

    /// <summary>The session's heat-shimmer pool, null on the faithful presentation always.
    /// Observation only; the pool stays owned here.</summary>
    internal HeatShimmer? Shimmer => _shimmer;

    /// <summary>The session's planes blown up in the air, null on the faithful presentation always. Observation only.</summary>
    internal AirBlasts? AirBlasts => _airBlasts;

    /// <summary>The session's pool sizes, per template root and scaled by player count, read once
    /// from <c>CSVM/data/effect_pools.json</c>. ⚠ A remake rule, not a decoded one: the original
    /// copies a template per call. <see cref="AnimRuntime.PoolRecycles"/> counts wraps onto a live
    /// slot.</summary>
    internal EffectPools Pools { get; } = EffectPools.Load();

    /// <summary>The effect-template ROOT names the world-effects stage builds, the set
    /// <see cref="EffectPools"/> sizes, exposed so the committed pool config can be checked
    /// against what a bound chapter actually stages (a root renamed on one side and not the other
    /// would otherwise size nothing, silently). Forwards to
    /// <see cref="EffectCatalogue.WorldStageRoots"/>: there is no hand table left to read, so the
    /// answer needs the bound program and that chapter's gamez, exactly as the build does.</summary>
    public static IReadOnlyList<string> EffectStageRootNames(AnimProgram program, GameZ gamez) =>
        EffectCatalogue.WorldStageRoots(program, EffectTemplates.StageRootResolver(gamez));

    /// <summary>Hands the world runtime's effect calls to the world-effects runtime, and its copy
    /// moves to that runtime's followers. Public so a suite replicating the session wires the same.</summary>
    public static void RouteEffects(AnimRuntime worldRuntime, AnimRuntime effects)
    {
        worldRuntime.ExternalEffect = (name, pt, node, follow) =>
            effects.Handles(name) && effects.PlayEffectAt(name, pt, node, follow: follow);
        worldRuntime.ExternalEffectStop = name => effects.Stop(name);
        worldRuntime.CopyMoving = effects.ReleaseFollowersOf;
    }

    /// <summary>The session's one world-effects runtime, the only way to reach
    /// <see cref="BuildWorldEffectsRuntime"/>; a second entry point recreates the two-runtimes bug.
    /// Wired into <see cref="AnimRuntime.ExternalEffect"/> and (when <paramref name="projectiles"/>
    /// is given) the pool's <c>EffectSink</c>, both gated on unset. Returns null on a failed build.
    /// ⚠ Keep the world params here rather than on the factory: it is constructed before the world
    /// exists, so folding them was examined and declined.</summary>
    public AnimRuntime? EnsureWorldEffects(GameZ gamez, SceneBuilder worldScene,
        TextureArchive textures, AnimProgram worldProgram, AnimRuntime worldRuntime,
        ProjectilePool? projectiles = null)
    {
        if (_worldEffects == null)
        {
            try
            {
                _worldEffects = BuildWorldEffectsRuntime(gamez, worldScene, textures, worldProgram);
                // Built here rather than per rig: one level, one touchdown vector (see the property).
                TouchdownDefs = EffectCatalogue.TouchdownDefTable(worldProgram);
                _buildAirBlasts = () => _airBlasts = AirBlasts.Attach(_worldRoot, _ambience,
                    at => RegisterBurstLight(worldRuntime.Lights, "large_fireball", at, static () => true), SurfaceAt, EffectStage);
                WarmShimmer();
            }
            catch (Exception e)
            {
                Log.Warn("anim", $"world-effects runtime could not be built: {e.Message}");
                return null;
            }
        }
        var effects = _worldEffects;
        // A burst's authored LIGHT_STATE (he_light and its kin) submits into the world's own set,
        // so it rides the world's fade, budget and omni mirror on both presentations.
        effects.ContributeLightsTo(worldRuntime.Lights);
        effects.LightReplacedAnimNames = ReplacedLightAnimNames();
        if (worldRuntime.ExternalEffect == null)
        {
            RouteEffects(worldRuntime, effects);
            RouteGenerated(worldRuntime, effects);
        }
        if (projectiles != null && projectiles.EffectSink == null)
        {
            // A weapon's own fireball, and those its blast's definition calls, are ours where air blasts stand.
            effects.TakesCall = (caller, name, at) => EffectCatalogue.IsWeaponBlast(caller.AnimName) && _airBlasts?.Weapon(name, at, onWater: caller.AnimName == EffectCatalogue.TorpedoWater) == true;
            projectiles.EffectSink = (name, pt, orient, ttl) =>
            {
                if (_airBlasts?.Weapon(name, pt) == true)
                {
                    RegisterBurstLight(worldRuntime.Lights, name, pt, static () => true);
                    return;
                }
                if (!effects.PlayEffectAt(name, pt, null, ttl, orient))
                    return;
                // Unconditional: the whole rule, the mode gate included, lives in each helper, so
                // there is one place a burst light or a shimmer is decided rather than two that
                // can disagree. Both read the same liveness, the fireball's own ANIM_STATE.
                Func<bool> stillBurning = () => effects.AnimStateOf(name) == AnimStateRunning;
                RegisterBurstLight(worldRuntime.Lights, name, pt, stillBurning);
                RegisterHeatShimmer(name, pt, stillBurning);
            };
            projectiles.EffectStop = name => effects.Stop(name);
            // The sink's own carrier test, so an IMPACT name that is both a bound def and a gamez
            // root (ballflare.flt) plays the def rather than a static instance of its template.
            projectiles.EffectHandles = effects.Handles;
        }
        return effects;
    }

    /// <summary>The defs whose authored lights the burst light stands in for: every burst-light def
    /// under Enhanced Graphics. An HE detonation is then one light, not a faint wide ramp beside a
    /// bright short one. Null on the faithful path, which draws every authored light.</summary>
    internal static HashSet<string>? ReplacedLightAnimNames() => GraphicsMode.Enhanced
        ? new HashSet<string>(EffectCatalogue.BurstLightShapes.Keys, StringComparer.OrdinalIgnoreCase)
        : null;

    /// <summary>The effect sink's burst-light rule, the one place it is decided. Under Enhanced
    /// Graphics a played effect with a <see cref="EffectCatalogue.BurstLightShape"/> registers a
    /// short-lived light of that shape with the world's <see cref="WorldLights"/>, gone when
    /// <paramref name="stillBurning"/> goes false. The faithful presentation and a view with no
    /// lights register nothing. A def that authors its own light still takes one: under Enhanced
    /// its authored light is not drawn (<see cref="AnimRuntime.LightReplacedAnimNames"/>).</summary>
    internal static void RegisterBurstLight(WorldLights? lights, string animName, Vector3 at,
        Func<bool> stillBurning)
    {
        if (lights == null || !GraphicsMode.Enhanced || EffectCatalogue.BurstLightShape(animName) is not { } shape)
            return;
        lights.AddBurst(at, shape, stillBurning);
    }

    /// <summary>The effect sink's heat-shimmer rule, the one place it is decided: under Enhanced
    /// Graphics a played fireball effect (<see cref="EffectCatalogue.IsBurstLight"/>, the same set,
    /// since a fireball that lights what stands around it is one that heats the air over it) takes
    /// a refracting quad from this session's <see cref="HeatShimmer"/> pool.
    /// <paramref name="stillBurning"/> is the fireball's liveness, the same closure the burst light
    /// reads. The faithful presentation builds neither the pool nor its node.</summary>
    internal void RegisterHeatShimmer(string animName, Vector3 at, Func<bool> stillBurning)
    {
        if (!GraphicsMode.Enhanced || !EffectCatalogue.IsBurstLight(animName))
            return;
        _shimmer ??= HeatShimmer.Attach(_worldRoot);
        _shimmer.Spawn(at, stillBurning);
    }

    /// <summary>A live graphics-mode switch. The world-effects runtime takes the replaced-light set of
    /// the mode now standing. The faithful mode frees the heat shimmer pool and the air blasts, which it never builds.
    /// Enhanced builds and warms a fresh one, as a fresh session does.</summary>
    internal void FollowGraphicsMode()
    {
        if (_worldEffects != null)
            _worldEffects.LightReplacedAnimNames = ReplacedLightAnimNames();
        if (!GraphicsMode.Enhanced && _shimmer != null)
        {
            _shimmer.GetParent()?.RemoveChild(_shimmer);
            _shimmer.QueueFree();
            _shimmer = null;
            if (_airBlasts != null)
            {
                _airBlasts.GetParent()?.RemoveChild(_airBlasts);
                _airBlasts.QueueFree();
                _airBlasts = null;
            }
        }
        else if (_worldEffects != null)
        {
            WarmShimmer();
        }
    }

    // An effect of our own (GeneratedEffects) runs its authored length, not the bound a chapter effect ends at.
    // Its blast takes the burst light and the heat shimmer a weapon's fireball takes, each by the catalogue's sets.
    // A chapter effect goes through the route unchanged.
    private void RouteGenerated(AnimRuntime worldRuntime, AnimRuntime effects)
    {
        var chapter = worldRuntime.ExternalEffect!;
        worldRuntime.ExternalEffect = (name, pt, node, follow) =>
        {
            if (!GeneratedEffects.Owns(name))
                return chapter(name, pt, node, follow);
            if (!effects.Handles(name) || !effects.PlayEffectAt(name, pt, node, GeneratedEffects.SecondsOf(name), follow: follow))
                return false;
            // Each ends by its own envelope, well inside the blast's length.
            RegisterBurstLight(worldRuntime.Lights, name, pt, static () => true);
            RegisterHeatShimmer(name, pt, static () => true);
            return true;
        };
    }

    // The world-scoped generalization of the per-player crash runtime: stages effect templates
    // under a dedicated subtree, keeps a live `IEmitterFactory`, and binds
    // EffectCatalogue.EffectAnimNames so AnimRuntime.PlayEffectAt can stage any of them at a hit
    // or death point. Puffers parent at world level so the stage does not suppress them.
    // ⚠ Private, EnsureWorldEffects is the only way in. A second entry point recreates the
    // two-runtimes bug.
    private AnimRuntime BuildWorldEffectsRuntime(GameZ gamez, SceneBuilder worldScene,
        TextureArchive textures, AnimProgram worldProgram)
    {
        var stage = new Node3D { Name = "world_effects" };
        _worldRoot.AddChild(stage);
        EffectStage = stage;
        // A generated world's models may name effects of our own, whose definitions join the program here.
        worldProgram = GeneratedEffects.Extend(worldProgram, gamez);
        // Each root is staged in as many copies as effect_pools.json sizes it for this session.
        // ⚠ An unresolved anchor throws here; EnsureWorldEffects turns that into its "runtime
        // could not be built" warning rather than a def playing nothing silently.
        var roots = EffectCatalogue.WorldStageRoots(worldProgram, EffectTemplates.StageRootResolver(gamez));
        int players = Math.Max(1, _spec.Aircraft.Players);
        // Our own effects size their pools in code: effect_pools.json warns on a root a chapter does not stage.
        int Slots(string r) => GeneratedEffects.Owns(r) ? GeneratedEffects.SlotsOf(r) : Pools.SlotsFor(r, players);
        int depth = roots.Select(Slots).DefaultIfEmpty(1).Max();
        int staged = 0;
        for (int slot = 0; slot < depth; slot++)
        {
            var pool = new Node3D { Name = $"pool{slot}" };
            pool.SetMeta(AnimRuntime.PoolSlotMeta, slot);
            stage.AddChild(pool);
            int at = slot;
            staged += EffectTemplates.BuildEffectStage(gamez, worldScene, pool,
                roots.Where(r => Slots(r) > at));
            foreach (var child in pool.GetChildren())
                if (child is Node3D root)
                    root.Visible = false;
        }
        // This runtime only renders the puffers; the impact/death sound already plays elsewhere.
        // ⚠ Do not write stage options onto the returned runtime, that only works when the
        // option happens to be read after Bind, and is a sealing leak.
        var effects = AnimRuntime.ForEffects(
            AnimRuntime.NewTemplateStage(pooled: true, shown: true, placesCalled: true,
                debugMotions: _spec.Labs.DebugAnim),
            Rng.IntSeedFor(Rng.Effects),
            new PufferEmitterFactory(textures, _worldRoot, _ambience),
            _spec.Labs.DebugAnim, EffectRuntimeTtl, _playerPosition);
        effects.PlayerPositions = _playerPositions;
        effects.FirstPersonView = _firstPersonView;
        effects.ScreenFlash = ScreenFlash;
        // Bind name resolution to the template stage, so the effect names resolve to these
        // templates and not to the world's or the crash roots' same-named nodes, but parent the
        // runtime node itself under the visible world root, a plain logic node that self-ticks.
        var bound = EffectCatalogue.WorldEffectAnimNames(worldProgram);
        effects.Bind(stage, worldProgram.Subset(bound));
        // Every emitter the bound defs name is built here, off the frame that plays it, so a first
        // burst finds its puffers and materials already made. No call-site anchors: this runtime's
        // callers place pooled copies, so the staged-copy term already covers the INPUT_NODE hosts.
        var warmMark = StartupProfile.Mark();
        var warmed = effects.PrewarmEmitters();
        StartupProfile.Record("emitters", warmMark);
        double warmMs = Stopwatch.GetElapsedTime(warmMark).TotalMilliseconds;
        Log.Info("anim", $"world effects: pre-warmed {warmed.Built} emitter(s) in {warmMs:0} ms ({warmed.SelfHosted} call-site hosted, {warmed.Unhosted} unhosted here)");
        BakeWorldAtlases(worldProgram, textures);
        _worldRoot.AddChild(effects);
        int wanted = 0;
        foreach (var r in roots)
            wanted += Slots(r);
        // Name the sizes, not just the total: "143 staged" cannot say whether a root the tester
        // just re-sized actually got its copies. Grouped by size so the line stays one line.
        var bySize = new SortedDictionary<int, List<string>>();
        foreach (var r in roots)
            bySize.TryAdd(Slots(r), new List<string>());
        foreach (var r in roots)
            bySize[Slots(r)].Add(r);
        var sizes = new List<string>();
        foreach (var (size, names) in bySize)
        {
            sizes.Add(names.Count > 4
                ? $"{size}× {names.Count} root(s)"
                : $"{size}× {string.Join("/", names)}");
        }
        Log.Info("anim", $"world-effects runtime: {staged}/{wanted} effect template(s) staged over {depth} pool slot(s) for {players} player(s) [{string.Join(", ", sizes)}], {bound.Count} effect name(s) bound");
        foreach (var unknown in Pools.UnknownRoots(roots))
            Log.Warn("anim", $"effect pools: '{unknown}' is not an effect stage root, it sizes nothing");
        return effects;
    }

    // The ambient world runtime builds no emitter ahead. A range-started def's first puffer of a
    // frame list would bake its atlas on that frame, about 50 ms, so the atlases are baked here.
    private void BakeWorldAtlases(AnimProgram worldProgram, TextureArchive textures)
    {
        var mark = StartupProfile.Mark();
        int baked = 0;
        foreach (var def in worldProgram.Defs)
        {
            foreach (var seq in def.Sequences)
            {
                foreach (var ev in seq.Events)
                {
                    if (ev.Kind == "PufferState" && (ev.Data.Num("active_state") ?? 0f) >= 1f
                        && ev.Data.Objects("textures").Any()
                        && Puffer.BakeAtlasFor(PufferState.FromAnimEvent(ev.Data), textures))
                        baked++;
                }
            }
        }
        StartupProfile.Record("emitters", mark);
        Log.Info("anim", $"world effects: baked {baked} puffer atlas(es) ahead in {Stopwatch.GetElapsedTime(mark).TotalMilliseconds:0} ms");
    }

    // The height of the ground or the water a wreck lies on. A splash's call stands at the wreck, some metres over or under it.
    private float SurfaceAt(Vector3 at)
    {
        using var ray = PhysicsRayQueryParameters3D.Create(at + (Vector3.Up * 25f), at + (Vector3.Down * 40f), CollisionLayers.World);
        using var hit = _worldRoot.GetWorld3D().DirectSpaceState.IntersectRay(ray);
        return hit.Count > 0 ? ((Vector3)hit["position"]).Y : at.Y;
    }

    // Under Enhanced the pool is built and drawn once with the session. Its first draw compiles a
    // screen-reading shader, which on the first fireball's frame cost 50 ms or more.
    private void WarmShimmer()
    {
        if (!GraphicsMode.Enhanced || _shimmer != null)
            return;
        _shimmer = HeatShimmer.Attach(_worldRoot);
        _shimmer.Warm();
        _buildAirBlasts?.Invoke();
    }
}
