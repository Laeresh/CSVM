using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CSVM.Effects;
using CSVM.Flight.Airframe;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>Builds the impact/destruction effect stages and the per-player crash runtime:
/// the world-effects runtime
/// (one per session, lazily built on first demand) and <see cref="BuildFlightCrashRuntime"/>
/// (one per player, built once its controller joins the tree). Constructed once per session
/// (<c>_worldEffectsFactory</c> in <c>GameSession.StartSession</c>, same lifetime as
/// <see cref="Roster.LiveryResolver"/>/<see cref="Roster.SpawnPicker"/>); holds the lazily-built world-effects
/// runtime itself, <c>GameSession</c> keeps its own reference only for teardown
/// (<c>ReturnToMenu</c> nulls both).</summary>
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

    // ⚠ Remake-only rule, not decoded: the original copies templates per call and has no such number.
    // Sizes live in `CSVM/data/effect_pools.json` (EffectPools), not here: per root, scaled by
    // player count. AnimRuntime.PoolRecycles counts wraps onto a live slot.

    // Meshless nodes named for the crash def's local anchors ('player' plus healthy/destroyed/
    // pieces), so a played crash def resolves locally in front of the camera instead of one of
    // the world's generic 'healthy' nodes.
    // ⚠ The four airframe parts are here because the lab stands in for the plane: the damage
    // shims (EffectCatalogue.PlaneDamageEffectAnims) are authored against `nose`/`tail`/
    // `leftwing`/`rightwing`, which every real plane model carries but no world gamez does.
    private static readonly string[] CrashAnchorNodes =
    {
        "healthy", "destroyed", "dontmove", "markers", "piece1", "piece2", "piece3", "piece4",
        "shadow", "cockpit1", "nose", "tail", "leftwing", "rightwing",
    };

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

    // The authored per-root pool sizes (see the EffectPoolSlots remark above). Read once per
    // session, like the rest of this factory's inputs.
    private readonly EffectPools _pools = EffectPools.Load();

    private AnimRuntime? _worldEffects;

    // The session's heat-shimmer quads. Enhanced builds them with the world effects, or at the
    // first fireball without those. The faithful presentation leaves this null.
    private HeatShimmer? _shimmer;

    // The session's planes blown up in the air, built and freed with the shimmer, and what builds them on a live switch.
    private AirBlasts? _airBlasts;
    private Action? _buildAirBlasts;

    // The builder for the planes-gamez half of a crash rig's template stage. Kept for the session
    // rather than per rig so all rigs share one material cache, the way every rig already shares
    // the world scene builder. Unpainted: the chute is not livery-bearing.
    private SceneBuilder? _planesScene;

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
    /// <see cref="Mech3.AnimRuntime.ScreenFlash"/>: the ramp, the burst's world point, and the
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

    /// <summary>The effect-template ROOT names the world-effects stage builds, the set
    /// <see cref="EffectPools"/> sizes, exposed so the committed pool config can be checked
    /// against what a bound chapter actually stages (a root renamed on one side and not the other
    /// would otherwise size nothing, silently). Forwards to
    /// <see cref="EffectCatalogue.WorldStageRoots"/>: there is no hand table left to read, so the
    /// answer needs the bound program and that chapter's gamez, exactly as the build does.</summary>
    public static IReadOnlyList<string> EffectStageRootNames(AnimProgram program, GameZ gamez) =>
        EffectCatalogue.WorldStageRoots(program, StageRootResolver(gamez));

    /// <summary>Builds the named template roots from the world gamez as children of
    /// <paramref name="parent"/>, each reset to sit at the stage origin; a CALL_ANIMATION
    /// relocates them onto the call site. Returns how many built. Roots always come from
    /// <see cref="EffectCatalogue.WorldStageRoots"/>/<see cref="EffectCatalogue.CrashStageRoots"/>,
    /// never a hand list. <paramref name="altGamez"/>/<paramref name="altScene"/> are a second
    /// source, asked only for a root the first has none of (the crash rig's planes gamez).</summary>
    public static int BuildEffectStage(GameZ gamez, SceneBuilder scene, Node3D parent,
        IEnumerable<string> roots, GameZ? altGamez = null, SceneBuilder? altScene = null)
    {
        int n = 0;
        foreach (var rootName in roots)
        {
            var node = gamez.FindByName(rootName);
            var builder = scene;
            if (node == null && altGamez != null && altScene != null)
            {
                node = altGamez.FindByName(rootName);
                builder = altScene;
            }
            // Effect templates are pure presentation with no collider: several carry
            // intersect_surface, and a collidable copy relocated onto an impact point would
            // leave an invisible plate floating at the blast site.
            if (node is { } found && builder.BuildSubtree(found, collisionSkip: _ => true) is { } built)
            {
                built.Transform = Transform3D.Identity; // sit at the stage; reposition moves it on call
                parent.AddChild(built);
                n++;
            }
        }
        return n;
    }

    /// <summary>The anchor lookup <see cref="EffectCatalogue.StageRootsFor"/> binds (one resolver,
    /// two scopes): a parentless gamez node is a template root the bind must build; a name already
    /// under one, or one the bind's own <paramref name="scope"/> carries, needs no template;
    /// anything else resolves nowhere. ⚠ Gamez roots are tested first, so a template the scope
    /// already staged still reads as a root it needs, and <paramref name="altGamez"/>'s roots
    /// LAST, so a second source can only rescue a name that resolved nowhere.</summary>
    public static Func<string, AnchorPlacement> StageRootResolver(GameZ gamez, Node3D? scope = null,
        GameZ? altGamez = null)
    {
        var roots = RootNames(gamez, out var known);
        var altRoots = altGamez != null ? RootNames(altGamez, out _) : null;
        var inScope = scope != null ? NamesUnder(scope) : null;
        return name =>
        {
            if (roots.Contains(name))
                return AnchorPlacement.Stage;
            if (inScope != null && inScope.Contains(name))
                return AnchorPlacement.InScope;
            if (known.Contains(name))
                return AnchorPlacement.InScope;
            return altRoots != null && altRoots.Contains(name)
                ? AnchorPlacement.Stage : AnchorPlacement.Missing;
        };
    }

    /// <summary>What the per-player crash rig stages, for a scope it has not built yet, the same
    /// call <see cref="BuildFlightCrashRuntime"/> makes, exposed so the <c>effects-census</c> suite
    /// can ask it on a replica rig (the wreck and part names vary by airframe, so the answer is
    /// per-plane).</summary>
    public static IReadOnlyList<string> CrashStageRootNames(AnimProgram program, GameZ gamez,
        Node3D rigScope, SurfaceDefTable? crashDefs = null, string? destroyAnim = null,
        GameZ? planesGamez = null, bool ownShip = false) =>
        EffectCatalogue.CrashStageRoots(program, StageRootResolver(gamez, rigScope, planesGamez),
            crashDefs ?? EffectCatalogue.CrashDefTable(program), destroyAnim, ownShip);

    /// <summary>Stages the crash rig's pooled effect-template copies under
    /// <paramref name="crashRoot"/>, one <c>poolN</c> container per depth level, every copy hidden.
    /// ⚠ The flake/gunhit family's meshes have no authored deactivation, so an unhidden copy draws
    /// stacked at the plane's centre for the whole session; the stage's reveal ritual lights only
    /// the call's own copy. Shared by the production rig and the <c>crash-rig-anchors</c> suite.
    /// Returns (copies staged, of which in slot 0).</summary>
    public static (int Roots, int Slot0) StageCrashTemplates(GameZ gamez, SceneBuilder worldScene,
        Node3D crashRoot, IReadOnlyList<string> rootNames, Utils.EffectPools pools,
        GameZ? planesGamez = null, SceneBuilder? planesScene = null)
    {
        int depth = pools.CrashDepthFor(rootNames);
        int effectRoots = 0, slot0Roots = 0;
        for (int slot = 0; slot < depth; slot++)
        {
            int built = StageCrashSlot(gamez, worldScene, crashRoot, rootNames, pools, slot,
                planesGamez, planesScene);
            if (slot == 0)
                slot0Roots = built;
            effectRoots += built;
        }

        return (effectRoots, slot0Roots);
    }

    /// <summary>One pool slot of the stage above, appended in ascending slot order, the unit a
    /// frame-budgeted caller stages at a time. Returns the copies this slot took.</summary>
    public static int StageCrashSlot(GameZ gamez, SceneBuilder worldScene, Node3D crashRoot,
        IReadOnlyList<string> rootNames, Utils.EffectPools pools, int slot,
        GameZ? planesGamez = null, SceneBuilder? planesScene = null)
    {
        var pool = new Node3D { Name = $"pool{slot}" };
        pool.SetMeta(AnimRuntime.PoolSlotMeta, slot);
        crashRoot.AddChild(pool);
        int at = slot;
        int built = BuildEffectStage(gamez, worldScene, pool,
            rootNames.Where(r => pools.CrashSlotsFor(r) > at), planesGamez, planesScene);
        foreach (var child in pool.GetChildren())
        {
            if (child is Node3D copy)
                copy.Visible = false;
        }

        return built;
    }

    /// <summary>The crash rig's sealed template stage, pooled, relocating called templates,
    /// staged hidden, and place-exempt for the airframe-scoped anchor names
    /// (<see cref="EffectCatalogue.AirframeScopedAnchors"/>).
    /// ⚠ Those names are authored against the aircraft's own model root on some airframes (the
    /// Devastator's <c>player_pfighter</c>), and a placing call must resolve without relocating
    /// it. Shared by the production rig and the <c>crash-rig-anchors</c> suite.</summary>
    public static TemplateStage<Node3D> NewCrashTemplateStage(bool debugMotions = false) =>
        AnimRuntime.NewTemplateStage(pooled: true, shown: true, placesCalled: true,
            debugMotions: debugMotions,
            placeExempt: EffectCatalogue.AirframeScopedAnchors
                .Concat(EffectCatalogue.CrashScaffoldAnchors));

    /// <summary>Builds the meshless <see cref="CrashAnchorNodes"/> under a 'player' root, the crash
    /// def's local anchor set (see the field remark).</summary>
    public static Node3D BuildCrashAnchorSet()
    {
        var set = new Node3D { Name = "player" };
        set.SetMeta(AnimRuntime.NameMeta, "player");
        foreach (var name in CrashAnchorNodes)
        {
            var node = new Node3D { Name = name };
            node.SetMeta(AnimRuntime.NameMeta, name);
            set.AddChild(node);
        }
        return set;
    }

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
                    at => RegisterBurstLight(worldRuntime.Lights, "large_fireball", at, static () => true), SurfaceAt);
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
            effects.TakesCall = (caller, name, at) => EffectCatalogue.IsWeaponBlast(caller.AnimName) && _airBlasts?.Weapon(name, at) == true;
            projectiles.EffectSink = (name, pt, orient, ringOrient, ttl) =>
            {
                if (_airBlasts?.Weapon(name, pt) == true)
                {
                    RegisterBurstLight(worldRuntime.Lights, name, pt, static () => true);
                    return;
                }
                if (!effects.PlayEffectAt(name, pt, null, ttl, orient, callOrient: ringOrient))
                    return;
                // Unconditional: the whole rule, the mode gate included, lives in each helper, so
                // there is one place a burst light or a shimmer is decided rather than two that
                // can disagree. Both read the same liveness, the fireball's own ANIM_STATE.
                Func<bool> stillBurning = () => effects.AnimStateOf(name) == AnimStateRunning;
                RegisterBurstLight(worldRuntime.Lights, name, pt, stillBurning);
                RegisterHeatShimmer(name, pt, stillBurning);
            };
            projectiles.EffectStop = name => effects.Stop(name);
            // The one callee a burst may re-base, and only when the pool hands a basis in, which is
            // the enhanced presentation alone (ProjectilePool.UpperRingOrient).
            effects.OrientedCallAnimNames = new HashSet<string>(
                EffectCatalogue.ImpactUpperRingAnimNames, StringComparer.OrdinalIgnoreCase);
            // The sink's own carrier test, so an IMPACT name that is both a bound def and a gamez
            // root (ballflare.flt) plays the def rather than a static instance of its template.
            projectiles.EffectHandles = effects.Handles;
        }
        return effects;
    }

    /// <summary>Builds the per-plane crash runtime: <c>player_crash_*</c> for the own ship,
    /// <c>ai_crash_*</c> for every other plane (<see cref="EffectCatalogue.CrashDefTableFor"/>). Builds
    /// the effect-template roots and the plane's wreck under a <c>player</c> crash root. Then binds
    /// a non-auto-start <see cref="AnimRuntime"/> to the controller, scoped so every anchor is unique.
    /// ⚠ <c>spinprops</c>/<c>stopprops</c> never resolve on any airframe, so callers pass the plane
    /// model as fallback anchor; <paramref name="planesGamez"/> is the second stage source.</summary>
    public void BuildFlightCrashRuntime(FlightController controller, PlaneBuilder planeBuilder,
        string planeName, GameZ gamez, SceneBuilder worldScene, TextureArchive textures,
        AnimProgram crashProgram, bool verbose, WorldSounds? worldSounds = null,
        GameZ? planesGamez = null) =>
        BeginFlightCrashRuntime(controller, planeBuilder, planeName, gamez, worldScene, textures,
            crashProgram, verbose, worldSounds, planesGamez).Finish();

    /// <summary>The same build as <see cref="BuildFlightCrashRuntime"/>, opened rather than run: the
    /// returned handle carries it out in ordered steps, so a caller holding a frame budget can
    /// spread it and one without a budget calls <see cref="CrashRigBuild.Finish"/>.
    /// ⚠ The crash stream is drawn from HERE, at the request, not at the step that makes the
    /// runtime: a deferred rig has to take its seed in the order its aircraft were introduced, or a
    /// kill landing between two pending rigs would reorder the stream.</summary>
    public CrashRigBuild BeginFlightCrashRuntime(FlightController controller, PlaneBuilder planeBuilder,
        string planeName, GameZ gamez, SceneBuilder worldScene, TextureArchive textures,
        AnimProgram crashProgram, bool verbose, WorldSounds? worldSounds = null,
        GameZ? planesGamez = null) =>
        new CrashRigBuild(this, controller, planeBuilder, planeName, gamez, worldScene, textures,
            crashProgram, verbose, worldSounds, planesGamez);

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

    // Every template root either rig kind stages, for the pool-config drift check alone. Derived
    // the same way the live one is, so a root this rig does not stage still counts as known.
    private static List<string> BothRigKindsStageRoots(AnimProgram program, GameZ gamez,
        FlightController controller, string planeName, GameZ? altGamez)
    {
        var both = new List<string>();
        foreach (bool ownShip in new[] { true, false })
        {
            var defs = EffectCatalogue.CrashDefTableFor(program, ownShip, planeName);
            var destroy = EffectCatalogue.DestroyAnimFor(ownShip, planeName);
            if (destroy != null && program.ByAnimName(destroy).Count == 0)
                destroy = null;
            foreach (var r in CrashStageRootNames(program, gamez, controller, defs, destroy, altGamez,
                         ownShip: ownShip))
                if (!both.Contains(r))
                    both.Add(r);
        }
        return both;
    }

    // The crash runtime also carries the damage-stage menu, so a part crossing an injure_anims
    // threshold plays its authored def. This is phase 2 of a setup split across two files:
    // HumanFlightAdapter.BuildDamageVisuals is phase 1 and runs for every rig, while this half
    // exists only where a crash runtime does.
    // ⚠ The runtime comes in rather than off the controller: a deferred rig is still armed while
    // this runs, and the property that answers for it forces the build it is part of.
    private static void WireDamageStages(FlightController controller, AnimRuntime rigRuntime,
        AnimProgram crashProgram)
    {
        if (controller.Presentation.Visuals is not { } visuals)
            return;
        var planeModel = controller.PlaneModel;
        // This closure also arbitrates node ownership against other per-frame systems:
        // add a future contested case here by name, not as a generic scan.
        visuals.DamageEffectSink = anim =>
        {
            // applyReset:false as the crash trigger does, a reset would re-pose nodes
            // the damage state owns, not just the effect's.
            int started = rigRuntime.Play(anim, planeModel, applyReset: false).Count;
            // ⚠ started is instances, not emitters, PufferState events dispatch on the
            // runtime's next tick, so sample the puffer count later, not off this delta.
            // Keep it at Debug: it runs inside the contact tick (docs/verification.md PERF-35).
            Log.Debug("anim", $"damage stage anim={anim} started={started} rig_puffers_total={rigRuntime.PuffersBuilt}");
            // player_fuelleak's ELSE branch deactivates wing_flare2 for the rest of
            // the leak (the def never re-activates it), hand that lamp to the leak so
            // WingLightBlinker's 1.5 s cycle stops re-asserting the blink over it.
            if (anim.Equals("player_fuelleak", StringComparison.OrdinalIgnoreCase))
                controller.Presentation.WingLights?.Suspend("wing_flare2");
        };
        // ⚠ The stop must cover the CALL closure, not the played roots alone, or a
        // called-onto instance never gets its NODE_ACTIVE exit. Derived from the program
        // so no hand list can rot.
        var stageClosure = new List<string>();
        foreach (var d in crashProgram.Subset(EffectCatalogue.DamageStageAnims).Defs)
        {
            var n = d.AnimName ?? d.Name;
            if (!string.IsNullOrEmpty(n) && !stageClosure.Contains(n))
                stageClosure.Add(n);
        }
        visuals.DamageEffectStop = () =>
        {
            foreach (var n in stageClosure)
                rigRuntime.Stop(n);
        };
        // The retraction a repair makes stops one stage's own closure, leaving the rest
        // live. Same derivation as above, per stage, since the whole-menu stop cannot
        // express it.
        visuals.DamageEffectStopOne = stage =>
        {
            foreach (var d in crashProgram.Subset(stage).Defs)
                if ((d.AnimName ?? d.Name) is { Length: > 0 } n)
                    rigRuntime.Stop(n);
        };
    }

    // A gamez's parentless node names (the template roots), with every node name it carries at all
    // as the out param, the two halves StageRootResolver decides on.
    private static HashSet<string> RootNames(GameZ gamez, out HashSet<string> known)
    {
        var parented = new HashSet<int>();
        foreach (var n in gamez.Nodes)
            foreach (var c in n.Children)
                parented.Add(c);
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in gamez.Nodes)
        {
            known.Add(n.Name);
            if (!parented.Contains(n.Index))
                roots.Add(n.Name);
        }
        return roots;
    }

    // Every name a bind's own scope answers, the Godot node name and the gamez
    // AnimRuntime.NameMeta both, since name resolution reads the meta.
    private static HashSet<string> NamesUnder(Node root)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<Node>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            names.Add(node.Name.ToString());
            if (node.HasMeta(AnimRuntime.NameMeta))
                names.Add(node.GetMeta(AnimRuntime.NameMeta).AsString());
            foreach (var child in node.GetChildren())
                queue.Enqueue(child);
        }
        return names;
    }

    // ⚠ The cockpit interior's root is left out. The cockpit pass moves it into a world of its own
    // after this snapshot. Re-homed to the airframe by a respawn, it draws at the aircraft's
    // origin. Its descendants keep their entries.
    private static void CollectRestStates(Node3D node, List<(Node3D, Node3D?, Transform3D, bool)> into,
        Node3D? interior = null)
    {
        if (!ReferenceEquals(node, interior))
            into.Add((node, node.GetParent() as Node3D, node.Transform, node.Visible));
        foreach (var child in node.GetChildren())
            if (child is Node3D c)
            {
                CollectRestStates(c, into, interior);
            }
    }

    // The child of every OBJECT_ADD_CHILD a bound def authors. That is the eject's `cpilot`, stood
    // up on the seat's `pilot_pos` and taken down only once its SI script completes.
    private static HashSet<string> AdoptedChildNames(AnimProgram bound)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var def in bound.Defs)
            foreach (var seq in def.Sequences)
                foreach (var ev in seq.Events)
                    if (ev.Kind == "ObjectAddChild" && ev.Data.Str("child") is { } child)
                        names.Add(child);
        return names;
    }

    // Every staged copy under the rig carrying one of those names. A copy's own subtree is not
    // searched further, since its joints are collected with it.
    private static List<Node3D> AdoptedTemplates(Node3D root, HashSet<string> names)
    {
        var found = new List<Node3D>();
        if (names.Count == 0)
            return found;
        var queue = new Queue<Node>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            foreach (var child in queue.Dequeue().GetChildren())
            {
                string name = child.HasMeta(AnimRuntime.NameMeta)
                    ? child.GetMeta(AnimRuntime.NameMeta).AsString()
                    : child.Name.ToString();
                if (child is Node3D n3d && names.Contains(name))
                    found.Add(n3d);
                else
                    queue.Enqueue(child);
            }
        }
        return found;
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

    // Built once per session (see the field): cullBackfaces and the sun term match PlaneBuilder's
    // own builder, since these subtrees are authored as aircraft geometry and fly in the same world.
    private SceneBuilder PlanesScene(GameZ planesGamez, TextureArchive textures) =>
        _planesScene ??= new SceneBuilder(planesGamez, textures, cullBackfaces: true, sunVertexLit: true);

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
        var roots = EffectCatalogue.WorldStageRoots(worldProgram, StageRootResolver(gamez));
        int players = Math.Max(1, _spec.Aircraft.Players);
        // Our own effects size their pools in code: effect_pools.json warns on a root a chapter does not stage.
        int Slots(string r) => GeneratedEffects.Owns(r) ? GeneratedEffects.SlotsOf(r) : _pools.SlotsFor(r, players);
        int depth = roots.Select(Slots).DefaultIfEmpty(1).Max();
        int staged = 0;
        for (int slot = 0; slot < depth; slot++)
        {
            var pool = new Node3D { Name = $"pool{slot}" };
            pool.SetMeta(AnimRuntime.PoolSlotMeta, slot);
            stage.AddChild(pool);
            int at = slot;
            staged += BuildEffectStage(gamez, worldScene, pool,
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
        foreach (var unknown in _pools.UnknownRoots(roots))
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

    /// <summary>One per-plane crash rig, mid-build. The four steps are the build's own natural
    /// joints: template stage, wreck subtree, runtime bind and emitter pre-warm. Each ends on a
    /// state only a later step here reads, so a caller may run them on four frames or on one.
    /// ⚠ A rig is unreachable until <see cref="Finish"/> has returned: nothing here half-binds the
    /// controller, and <c>CrashRig.Bind</c> stays one call in the third step. A holder that lets an
    /// aircraft be shot at while its rig is open owes it a forcing call on the damage path.</summary>
    public sealed class CrashRigBuild
    {
        // Emitters per pre-warm step. A rig names about two hundred, which is 55 to 112 ms if they
        // land together, so the phase repeats like StageSlots rather than building them all at once.
        // A def is never split, so a step builds this many or the rest of the def it was inside.
        private const int PrewarmBudget = 12;

        private readonly WorldEffectsFactory _factory;
        private readonly FlightController _controller;
        private readonly PlaneBuilder _planeBuilder;
        private readonly string _planeName;
        private readonly GameZ _gamez;
        private readonly SceneBuilder _worldScene;
        private readonly TextureArchive _textures;
        private readonly AnimProgram _crashProgram;
        private readonly bool _verbose;
        private readonly WorldSounds? _worldSounds;
        private readonly GameZ? _planesGamez;
        private readonly int _crashSeed;
        private readonly List<(Node3D, Node3D?, Transform3D, bool)> _restStates = new();

        private Phase _phase;
        private int _slot;
        private int _depth;
        private Node3D? _crashRoot;
        private SurfaceDefTable? _crashDefs;
        private string? _destroyAnim;
        private IReadOnlyList<string>? _rootNames;
        private List<string>? _bothKindsRoots;
        private int _effectRoots;
        private int _slot0Roots;
        private GameZ? _altGamez;
        private SceneBuilder? _altScene;
        private AnimRuntime? _crashRuntime;
        private int _warmAt;
        private int _warmSteps;
        private double _warmMs;
        private EmitterPrewarm _warmed;

        internal CrashRigBuild(WorldEffectsFactory factory, FlightController controller,
            PlaneBuilder planeBuilder, string planeName, GameZ gamez, SceneBuilder worldScene,
            TextureArchive textures, AnimProgram crashProgram, bool verbose,
            WorldSounds? worldSounds, GameZ? planesGamez)
        {
            _factory = factory;
            _controller = controller;
            _planeBuilder = planeBuilder;
            _planeName = planeName;
            _gamez = gamez;
            _worldScene = worldScene;
            _textures = textures;
            _crashProgram = crashProgram;
            _verbose = verbose;
            _worldSounds = worldSounds;
            _planesGamez = planesGamez;
            _crashSeed = Rng.NewIntSeed(Rng.Crash);
        }

        // The build's own joints. Staging repeats, one authored pool slot a step, because that is
        // the only phase whose size is data-driven: an airframe with a dozen slots would otherwise
        // put the whole stage on one frame.
        private enum Phase
        {
            Prepare,
            StageSlots,
            Wreck,
            Bind,
            Prewarm,
            Complete,
        }

        /// <summary>Whether the rig is bound and pre-warmed, i.e. nothing is left to step.</summary>
        public bool Done => _phase == Phase.Complete;

        // The original's vehicle named `player`: a person's aeroplane on the machine that flies it.
        // Everyone else's, another person's included, dies by its airframe's own defs and is heard
        // from them (docs/org/vehicleDamage.md "A remote player's aircraft").
        private bool OwnShip => _controller.IsHumanPiloted && !_controller.RemoteOwned;

        /// <summary>Carries out the next step and answers <see cref="Done"/>. Idempotent once
        /// complete, so a forcing caller racing a pump cannot build the rig twice.</summary>
        public bool Step()
        {
            // Every phase advances BEFORE its work runs: a step that re-entered this build would
            // otherwise repeat itself rather than carry on from the next one.
            switch (_phase)
            {
                case Phase.Prepare:
                    _phase = Phase.StageSlots;
                    Prepare();
                    break;
                case Phase.StageSlots:
                    if (_slot >= _depth)
                    {
                        _phase = Phase.Wreck;
                        break;
                    }
                    int slot = _slot++;
                    if (_slot >= _depth)
                        _phase = Phase.Wreck;
                    StageOneSlot(slot);
                    break;
                case Phase.Wreck:
                    _phase = Phase.Bind;
                    BuildWreck();
                    break;
                case Phase.Bind:
                    _phase = Phase.Prewarm;
                    BindRuntime();
                    break;
                case Phase.Prewarm:
                    if (PrewarmSome())
                    {
                        _phase = Phase.Complete;
                        ReportPrewarm();
                    }

                    break;
                default:
                    break;
            }
            return Done;
        }

        /// <summary>Runs every remaining step in place. The whole build for a caller with no frame
        /// budget, and the forcing call for a holder whose aircraft needs its rig now.</summary>
        public void Finish()
        {
            while (!Done)
            {
                Step();
            }
        }

        private void Prepare()
        {
            // The crash root: the def's `player` anim-root anchor, in the plane model's frame so the
            // wreck (built relative to the plane root) lands at the plane. Effect templates position
            // by AT_NODE global, so this transform doesn't affect them.
            var crashRoot = new Node3D { Name = "player" };
            crashRoot.SetMeta(AnimRuntime.NameMeta, "player");
            if (_controller.PlaneModel != null)
                crashRoot.Transform = _controller.PlaneModel.Transform;
            _crashRoot = crashRoot;

            // The family this plane's crash indexes: player_crash_* for an own ship, ai_crash_* for
            // every other plane, the original's own vehicle split (EffectCatalogue.CrashDefTableFor).
            // Built before the stage derivation, because the root closure is over THIS family's defs.
            _crashDefs = EffectCatalogue.CrashDefTableFor(_crashProgram, OwnShip, _planeName);

            // The other slot on the death path (org/vehicleDamage.md): the self-named destroy def,
            // played when health reaches zero while the *_crash_* family waits for ground contact.
            _destroyAnim = EffectCatalogue.DestroyAnimFor(OwnShip, _planeName);
            if (_destroyAnim != null && _crashProgram.ByAnimName(_destroyAnim).Count == 0)
            {
                Log.Warn("anim", $"crash rig '{_planeName}': no destroy def '{_destroyAnim}' in this chapter's program, a kill will leave no wreck");
                _destroyAnim = null;
            }

            // Effect-template roots, one instance per player; an unresolved anchor throws, naming
            // the def instead of silently playing nothing.
            // ⚠ Parent the crash root first: `player` is the defs' own anchor, and an unparented scope reports the whole rig unanchorable.
            _controller.AddChild(crashRoot);
            // The second source, asked only for a root this chapter's gamez has none of: the destroy
            // def's `chuteman` lives in planes.zbd. Same reference on the empty stage, where the
            // session gamez IS the plane source, so the alt arm never fires there.
            var altGamez = _planesGamez != null && !ReferenceEquals(_planesGamez, _gamez) ? _planesGamez : null;
            var altScene = altGamez != null ? _factory.PlanesScene(altGamez, _textures) : null;
            // ⚠ Before the derivation, not after: the canopy-hole overlay poses AT_NODE `camera1`,
            // a name a rig runtime can only resolve inside its own bind scope, and the bind indexes
            // this subtree once. A proxy added later would leave the overlay at the world origin.
            _controller.EnsureViewCameraProxy();
            _rootNames = CrashStageRootNames(_crashProgram, _gamez, _controller, _crashDefs,
                _destroyAnim, altGamez, OwnShip);
            // ⚠ Both kinds' roots, resolved HERE and not at the check below: once the templates are
            // staged, a staged root answers InScope instead of Stage and drops out of the derivation.
            _bothKindsRoots = BothRigKindsStageRoots(_crashProgram, _gamez, _controller, _planeName,
                altGamez);
            // Staged in pool slots: a single shared copy would be relocated onto every new tear,
            // discarding the previous panel's burst mid-flight. Sizes come from effect_pools.json's
            // crash section; AnimRuntime.AssignCallerSlot pins each call anchor to its own slot.
            _altGamez = altGamez;
            _altScene = altScene;
            _depth = _factory._pools.CrashDepthFor(_rootNames);
        }

        private void StageOneSlot(int slot)
        {
            int built = StageCrashSlot(_gamez, _worldScene, _crashRoot!, _rootNames!,
                _factory._pools, slot, _altGamez, _altScene);
            if (slot == 0)
                _slot0Roots = built;
            _effectRoots += built;
        }

        private void BuildWreck()
        {
            // The plane's destroyed wreck (pieceN meshes), built hidden; the crash def shows + flings it.
            // ⚠ Keep the whole rig one name scope: a crash def spans this subtree and the plane model's
            // (`healthy`), and only the bind's rig-wide fallback tier resolves both off one context node.
            var destroyed = _planeBuilder.BuildDestroyed(_planeName);
            // A plane mod without the stock wreck or panel nodes takes both from its own mesh, cut by
            // the collider's zones. Before the bind, which indexes the rig's names once.
            if (ModAirframes.MeshesFor(_planeName) != null && _controller.PlaneModel is { } model
                && _controller.Collider is { } collider)
            {
                var cut = AutoWreck.Cut(model, collider.Parts);
                destroyed ??= cut.Build();
                int anchors = cut.AddAnchors(_controller.Damage?.Zones.Select(z => z.Def) ?? Enumerable.Empty<DestroyablePart>());
                Log.Info("anim", $"crash rig '{_planeName}': zones cut from the mesh {string.Join(", ", AutoWreck.Zones.Zip(cut.TriangleCounts, (z, n) => $"{z} {n}"))} triangle(s), {anchors} effect anchor(s) added");
            }

            if (destroyed != null)
            {
                destroyed.Visible = false;
                _crashRoot!.AddChild(destroyed);
                // Every wreck node's rest state, so respawn can re-home the flung pieces. A
                // RESET_STATE re-poses only what it names, and the pieces have no reset event.
                CollectRestStates(destroyed, _restStates);
            }
        }

        private void BindRuntime()
        {
            // Scoped crash runtime: no ambient start, puffers via the session textures, non-portable
            // crash-def node ptrs resolved by name.
            // ⚠ The emitter factory parents at the world root, not the crash root, see its own doc.
            IEmitterFactory emitters = new PufferEmitterFactory(_textures, _factory._worldRoot, _factory._ambience);
            var death = new AirDeath(emitters, _destroyAnim, OwnShip, () => _factory._airBlasts, OwnShip ? null : _worldSounds);
            var crashRuntime = AnimRuntime.ForCrashRig(
                NewCrashTemplateStage(_factory._spec.Labs.DebugAnim),
                _crashSeed,
                death,
                _factory._spec.Labs.DebugAnim);
            _crashRuntime = crashRuntime;
            // The own crash calls its splash 10 m over a wreck that lies at any attitude, so as far beside it.
            crashRuntime.TakesCall = (caller, name, at) => death.Take(caller.AnimName, name,
                caller.AnimName == EffectCatalogue.CrashDefPrefix + "water" && name == AirDeath.Splash ? _controller.GlobalPosition : at, crashRuntime.WreckVelocity?.Invoke() ?? Vector3.Zero);
            // ⚠ Deliberately asymmetric, do not "fix" into one branch. Every other plane's boom is its
            // def's own authored Sound events, played positionally. Own-ship crash audio has one owner
            // in FlightAudio.OnCrash, and letting that rig play here would double it.
            crashRuntime.SoundHandledElsewhere = OwnShip;
            crashRuntime.Sounds = OwnShip ? null : _worldSounds;
            // Surface-hugging sub-effects (water-splash rings/spray, dirt-burst dust) level to world
            // axes instead of inheriting impact attitude. Set once; these defs only ever play from a
            // crash sequence, so no per-crash toggle is needed.
            crashRuntime.LevelPlacedTemplateNames =
                new HashSet<string>(EffectCatalogue.CrashSurfaceLevelAnimNames, StringComparer.OrdinalIgnoreCase);
            // The parachute levels for a different reason: its template is authored at identity in the
            // planes gamez, and only OUR staging hangs the copy under the crash root, so the placing
            // call would freeze the tumbling wreck's attitude into a man under a canopy.
            crashRuntime.LevelPlacedTemplateNames.UnionWith(EffectCatalogue.BailoutAnimNames);
            // A stage anchor this airframe lacks is a SOFT failure: the call lands on the airframe root
            // and still draws, so nothing else reports it (docs/org/vehicleDamage.md's anchor census).
            crashRuntime.AnchorWarnAnimNames =
                new HashSet<string>(EffectCatalogue.DamageStageAnims, StringComparer.OrdinalIgnoreCase);
            crashRuntime.AnchorWarnLabel = _planeName;
            // This rig's own pilot answers PLAYER_1ST_PERSON, never a session-wide view: with
            // splitscreen each pane's canopy takes its own branch. Unwired the condition reads
            // false, which would run every canopy hole's exterior arm inside the cockpit.
            crashRuntime.FirstPersonView = () => _controller.FirstPersonView;
            // Wreck pieces with `do_intersections: true` stay in the world; handing the mask over arms
            // their collider sweep. Only Fly-mode goldens exercise it, and none captures a completed
            // landing, analysis/object-motion-goldens/FINDINGS.md.
            if (_factory._spec.BuildsCollision)
            {
                crashRuntime.ContactMask = CollisionLayers.World;
                // Ground-def pieces author no `water` branch of their own; bound anyway so a piece's
                // BOUNCE reads a real struck surface rather than a guess.
                crashRuntime.SurfaceIsWater = body => ProjectilePool.SurfaceIsWater(body as Node);
            }
            // The def's own propeller pair. Its anchors are airframe names, so the stage closure above
            // needs no template for it.
            var propAnims = _controller.PropellerAnims;
            // Bind only the closure of names that play ON this aircraft (CrashRigAnimNames), never the
            // full ~800-def world program, its ~150 generic-named defs would mis-anchor onto this
            // plane's parts and run their reset states on it.
            var bound = _crashProgram.Subset(EffectCatalogue.CrashRigAnimNames(_crashDefs!, _destroyAnim,
                OwnShip, propAnims));
            crashRuntime.Bind(_controller, bound);
            _controller.AddChild(crashRuntime);
            _controller.CrashRig.DestroyDef = _destroyAnim;
            // Which of the two families owns the landing, asked of the data rather than of who is
            // flying: a def that takes the hull over also authors its own bounce sequences.
            _controller.CrashRig.DestroyDefFliesWreck = EffectCatalogue.FliesOwnHull(_crashProgram, _destroyAnim);
            // The built state of every node the death defs play on, captured after the bind and
            // before any crash. That is the airframe, the wreck and the templates a def adopts.
            // ⚠ A snapshot taken at respawn would record the death's end pose.
            if (_controller.PlaneModel != null)
                CollectRestStates(_controller.PlaneModel, _restStates, _controller.Dressing.Interior);
            foreach (var adopted in AdoptedTemplates(_crashRoot!, AdoptedChildNames(bound)))
                CollectRestStates(adopted, _restStates);
            // One call for the whole rig, so it cannot be half-bound. The anchor is the context node
            // both families play against: the ai_crash_* NAME `kestrel` resolves nowhere in a rig, so
            // Play falls back to it, the node the original's own caller supplies (org/vehicleDamage.md).
            _controller.CrashRig.Bind(crashRuntime, _crashDefs, _crashRoot, _restStates);
            // Phase 2 of the damage-visuals setup: the sink and the stops, which need a live rig
            // runtime and so cannot be wired where the object is built.
            WireDamageStages(_controller, crashRuntime, _crashProgram);
        }

        // Builds the next slice of the rig's emitters and answers whether the last def is behind it.
        // Every emitter the rig's defs name is built off the frame that plays it. A crash or a
        // damage stage then finds its puffers and materials already made.
        private bool PrewarmSome()
        {
            var crashRuntime = _crashRuntime!;
            var warmMark = StartupProfile.Mark();
            int at = _controller.PlaneModel is { } model
                ? crashRuntime.PrewarmSlice(_warmAt, PrewarmBudget, out var slice, model, _crashRoot!)
                : crashRuntime.PrewarmSlice(_warmAt, PrewarmBudget, out slice, _crashRoot!);
            StartupProfile.Record("emitters", warmMark);
            _warmMs += Stopwatch.GetElapsedTime(warmMark).TotalMilliseconds;
            _warmSteps++;
            _warmed = new EmitterPrewarm(
                _warmed.Built + slice.Built,
                _warmed.Unhosted + slice.Unhosted,
                _warmed.SelfHosted + slice.SelfHosted);
            bool done = at == _warmAt;
            _warmAt = at;
            return done;
        }

        private void ReportPrewarm()
        {
            var warmed = _warmed;
            Log.Info("anim", $"crash rig '{_planeName}': pre-warmed {warmed.Built} emitter(s) in {_warmMs:0} ms over {_warmSteps} step(s) ({warmed.SelfHosted} call-site hosted, {warmed.Unhosted} unhosted here)");
            if (_slot0Roots != _rootNames!.Count)
                Log.Warn("anim", $"crash rig '{_planeName}': staged {_slot0Roots} of {_rootNames.Count} template root(s) the bound defs anchor on, the rest built nothing from this chapter's gamez, so their defs play nothing");
            // ⚠ Both kinds' roots, never this rig's alone: one crash section sizes two families that
            // stage different roots, so a per-rig test warns on every correct entry the other owns.
            // What survives is the real drift, a key naming a root neither kind stages.
            foreach (var unknown in _factory._pools.UnknownCrashRoots(_bothKindsRoots!))
            {
                Log.Warn("anim", $"effect pools: crash root '{unknown}' is staged by no rig kind, it sizes nothing");
            }
            if (_verbose)
                Log.Info("anim", $"data-crash: {_effectRoots} effect template cop(ies) over {_factory._pools.CrashDepthFor(_rootNames)} pool slot(s) + {_restStates.Count} rest-state node(s), crash runtime bound (scoped, no auto-start)");
        }
    }
}
