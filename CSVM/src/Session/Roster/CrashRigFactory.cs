using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Effects;
using CSVM.Flight.Airframe;
using CSVM.Flight.Rigs;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Roster;

/// <summary>Builds the crash runtime of every plane a session flies, one per controller, once the
/// controller is in the tree (<see cref="BuildFlightCrashRuntime"/>). <c>GameSession</c> makes one
/// per session, since all rigs share the planes gamez's material cache and the pool sizes. The
/// build itself is <see cref="CrashRigBuild"/>; <see cref="CrashRigQueue"/> spreads it over
/// frames.</summary>
public sealed class CrashRigFactory
{
    // Meshless nodes named for the crash def's local anchors ('player' plus healthy/destroyed/pieces).
    // A played crash def then resolves in front of the camera, not on one of the world's 'healthy' nodes.
    // ⚠ The four airframe parts are here because the lab stands in for the plane. The damage shims
    // (EffectCatalogue.PlaneDamageEffectAnims) are authored against `nose`, `tail`, `leftwing` and
    // `rightwing`. Every real plane model carries those, and no world gamez does.
    private static readonly string[] CrashAnchorNodes =
    {
        "healthy", "destroyed", "dontmove", "markers", "piece1", "piece2", "piece3", "piece4",
        "shadow", "cockpit1", "nose", "tail", "leftwing", "rightwing",
    };

    // The builder for the planes-gamez half of a crash rig's template stage. Kept for the session
    // rather than per rig so all rigs share one material cache, the way every rig already shares
    // the world scene builder. Unpainted: the chute is not livery-bearing.
    private SceneBuilder? _planesScene;

    public CrashRigFactory(SessionSpec spec, Node3D worldRoot, EffectAmbience? ambience = null, EffectPools? pools = null)
    {
        Spec = spec;
        WorldRoot = worldRoot;
        Ambience = ambience ?? EffectAmbience.Still;
        Pools = pools ?? EffectPools.Load();
    }

    internal SessionSpec Spec { get; }

    internal Node3D WorldRoot { get; }

    /// <summary>The session's wind, handed to every <see cref="Puffer"/> a rig builds.</summary>
    internal EffectAmbience Ambience { get; }

    /// <summary>The authored pool sizes, whose crash section sizes a rig's template stage.</summary>
    internal EffectPools Pools { get; }

    /// <summary>The planes blown up in the air a wreck's fireballs go to, null on the faithful presentation. Asked at each call,
    /// since a live graphics switch builds and frees them (<see cref="World.WorldEffectsFactory.AirBlasts"/>).</summary>
    internal Func<AirBlasts?> AirBlasts { get; init; } = static () => null;

    /// <summary>What the per-player crash rig stages, for a scope it has not built yet. It is the call
    /// <see cref="BuildFlightCrashRuntime"/> makes, exposed so the <c>effects-census</c> suite can ask it
    /// on a replica rig. The wreck and part names vary by airframe, so the answer is per plane.</summary>
    public static IReadOnlyList<string> CrashStageRootNames(AnimProgram program, GameZ gamez,
        Node3D rigScope, SurfaceDefTable? crashDefs = null, string? destroyAnim = null,
        GameZ? planesGamez = null, bool ownShip = false) =>
        EffectCatalogue.CrashStageRoots(program, EffectTemplates.StageRootResolver(gamez, rigScope, planesGamez),
            crashDefs ?? EffectCatalogue.CrashDefTable(program), destroyAnim, ownShip);

    /// <summary>Stages the crash rig's pooled effect-template copies under <paramref name="crashRoot"/>,
    /// one <c>poolN</c> container per depth level. Returns (copies staged, of which in slot 0).
    /// ⚠ Every copy is hidden. The flake/gunhit family's meshes have no authored deactivation, so an
    /// unhidden copy draws stacked at the plane's centre for the whole session. The stage's reveal ritual
    /// lights only the call's own copy. Shared by the production rig and the <c>crash-rig-anchors</c>
    /// suite.</summary>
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
        int built = EffectTemplates.BuildEffectStage(gamez, worldScene, pool,
            rootNames.Where(r => pools.CrashSlotsFor(r) > at), planesGamez, planesScene);
        foreach (var child in pool.GetChildren())
        {
            if (child is Node3D copy)
                copy.Visible = false;
        }

        return built;
    }

    /// <summary>The crash rig's sealed template stage: pooled, relocating called templates, staged
    /// hidden, and place-exempt for <see cref="EffectCatalogue.AirframeScopedAnchors"/>.
    /// ⚠ On some airframes those names are authored against the aircraft's own model root (the
    /// Devastator's <c>player_pfighter</c>). A placing call must resolve one without relocating it.
    /// Shared by the production rig and the <c>crash-rig-anchors</c> suite.</summary>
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
        set.SetMeta(BuiltNode.NameMeta, "player");
        foreach (var name in CrashAnchorNodes)
        {
            var node = new Node3D { Name = name };
            node.SetMeta(BuiltNode.NameMeta, name);
            set.AddChild(node);
        }
        return set;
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

    /// <summary>The same build as <see cref="BuildFlightCrashRuntime"/>, opened rather than run. The
    /// returned handle carries it out in ordered steps, so a caller holding a frame budget can spread
    /// it. One without a budget calls <see cref="CrashRigBuild.Finish"/>.
    /// ⚠ The crash stream is drawn from HERE, at the request, not at the step that makes the runtime. A
    /// deferred rig has to take its seed in the order its aircraft were introduced. Otherwise a kill
    /// landing between two pending rigs would reorder the stream.</summary>
    public CrashRigBuild BeginFlightCrashRuntime(FlightController controller, PlaneBuilder planeBuilder,
        string planeName, GameZ gamez, SceneBuilder worldScene, TextureArchive textures,
        AnimProgram crashProgram, bool verbose, WorldSounds? worldSounds = null,
        GameZ? planesGamez = null) =>
        new CrashRigBuild(this, controller, planeBuilder, planeName, gamez, worldScene, textures,
            crashProgram, verbose, worldSounds, planesGamez);

    // Built once per session (see the field). The cullBackfaces and sun terms match PlaneBuilder's own
    // builder, since these subtrees are authored as aircraft geometry and fly in the same world.
    internal SceneBuilder PlanesScene(GameZ planesGamez, TextureArchive textures) =>
        _planesScene ??= new SceneBuilder(planesGamez, textures, cullBackfaces: true, sunVertexLit: true);
}
