using System.Collections.Generic;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>The gamez models an <c>IMPACT</c> row's <c>ANIMATION</c> names, instanced at the hit point for the
/// <see cref="ProjectilePool"/> that owns them. The two water splashes run their authored scale, fade and flipbook
/// curves. Decode: docs/formats/weapon-effects/ordnance.md, "Water splash playback".</summary>
internal sealed class ImpactModels
{
    private const float ImpactModelLife = 0.4f; // s the instanced IMPACT model shows before it is freed

    // The authored water-splash playback, verbatim from splash1.flt/bsplsh.flt (identical shapes).
    // See docs/formats/weapon-effects/ordnance.md "Water splash playback" for the source events.
    private const float SplashRunTime = 2.0f;      // s, the def's sequence length
    private const float SplashBaseGrowTime = 0.2f; // s, base 1→2
    private const float SplashBaseEaseStart = 1.0f; // s (0.2 + EVENT_OFFSET 0.8), 2→1.8 over 1 s
    private const float SplashBaseMax = 2.0f, SplashBaseEnd = 1.8f;
    private const float SplashColumnScale = 100f;  // the column's authored initial Y scale
    private const float SplashFadeInTime = 0.05f;   // s
    private const float SplashFadeOutStart = 1.0f;  // s (0.05 + EVENT_OFFSET 0.95)
    private const float SplashFadeOutTime = 1.0f;   // s
    // The column's authored flipbook rate; docs/formats/weapon-effects/ordnance.md as above.
    private const float SplashFlipbookFps = 4f;
    // TUNE, source-visible for the A/B: 8x the authored literal width, judged at the controls.
    // docs/formats/weapon-effects/ordnance.md as above. Not a `const` so a run can set it to 1.
    private static readonly float SplashColumnWidthScale = 8f;
    // The column's authored flipbook frames, on TextureCycler's frame swap. SceneBuilder does not
    // register them, since splash1_splash's polygon binds a sibling material with no cycle block, so
    // EnsureSplashFlipbook does.
    private static readonly string[] SplashFlipbookTextures = { "splash01", "splash02", "splash03" };

    private readonly GameZ? _gamez;
    private readonly SceneBuilder? _scene;
    private readonly TextureArchive _textures;

    // Impact anim name → prototype. Null for a reader/control def or an unresolved name, which stays
    // on the caller's stand-in spark.
    private readonly Dictionary<string, GameZNode?> _nodes = new();
    private readonly HashSet<string> _logged = new();
    private readonly List<ImpactFx> _live = new();
    // The splash fade's translucent twin, cached per SOURCE material and installed as a surface
    // override on every instance that shares it. As with AnimRuntime's twins, the source is never
    // edited in place, and each instance fades by its own shader parameter. Null once cached means the
    // source shader has no alpha path to twin (EnsureSplashFade logs it).
    private readonly Dictionary<ShaderMaterial, ShaderMaterial?> _splashFadeTwins = new();
    // The column's materials already registered with the shared TextureCycler. The gun and HE splash
    // defs build different ones.
    private readonly HashSet<Material> _splashFlipbookRegistered = new();
    private Node3D _models = null!;  // container for the short-lived impact-effect instances

    public ImpactModels(GameZ? gamez, SceneBuilder? scene, TextureArchive textures)
    {
        _gamez = gamez;
        _scene = scene;
        _textures = textures;
    }

    /// <summary>The container of the live instances, made here for the pool to add as a child.</summary>
    public Node3D Build() => _models = new Node3D { Name = "impact_fx" };

    /// <summary>Instances the gamez model <paramref name="animName"/> names at the hit point, without collision and for a
    /// short life. False, and the caller's spark stands in, where there is no world scene, no such node or no mesh under
    /// it.</summary>
    public bool Spawn(string animName, Vector3 point, Basis orient)
    {
        if (_scene == null || _gamez == null)
            return false;
        if (!_nodes.TryGetValue(animName, out var node))
        {
            node = _gamez.FindByName(animName);
            _nodes[animName] = node;
        }
        if (node == null)
            return false;
        int replacedBefore = _scene.ReplacedMeshCount;
        var inst = _scene.BuildSubtree(node, skip: null, collisionSkip: _ => true);
        if (inst == null)
            return false;
        int meshes = ProjectilePool.CountMeshes(inst);
        int replaced = _scene.ReplacedMeshCount - replacedBefore;
        if (meshes == 0)
        {
            // A geometry-less host (e.g. the `gunhit` puffer root): nothing would render, drop it
            // and keep the spark. Logged once so the data fact is visible, not silently swallowed.
            if (_logged.Add(animName))
                Log.Info("weapons", $"impact effect '{animName}' is a geometry-less node, spark stands in");
            inst.QueueFree();
            return false;
        }
        _models.AddChild(inst);
        // Identity for an ANIMATION row (the splash geometry stands upright), the surface rotation
        // for a SURFACE_ANIMATION one.
        inst.GlobalTransform = new Transform3D(orient, point);
        // A splash prototype (splash1.flt / bsplsh.flt) carries a `*_base` disc and a `*_splash`
        // column child. When either resolves, the instance plays the authored 2 s scale curves
        // (AdvanceSplash). Any other model stands still for the short stand-in life.
        var baseNode = FindChildByMetaSuffix(inst, "_base");
        var splashNode = FindChildByMetaSuffix(inst, "_splash");
        bool animated = baseNode != null || splashNode != null;
        // Authored `lighting: false`/`fog: false`; SceneBuilder honours both, so no hand-rolled
        // unshaded override is needed here.
        var baseMesh = baseNode?.GetNodeOrNull<MeshInstance3D>("mesh");
        var splashMesh = splashNode?.GetNodeOrNull<MeshInstance3D>("mesh");
        // The fade targets base AND column; the flipbook only the column, per the defs.
        if (baseMesh != null)
            EnsureSplashFade(baseMesh);
        if (splashMesh != null)
        {
            EnsureSplashFade(splashMesh);
            EnsureSplashFlipbook(splashMesh);
        }
        var fx = new ImpactFx
        {
            Model = inst,
            Age = 0f,
            Life = animated ? SplashRunTime : ImpactModelLife,
            Base = baseNode,
            Splash = splashNode,
            BaseRest = baseNode?.Transform ?? Transform3D.Identity,
            SplashRest = splashNode?.Transform ?? Transform3D.Identity,
            BaseMesh = baseMesh,
            SplashMesh = splashMesh,
        };
        if (animated)
            AdvanceSplash(fx); // pose t=0 (the column at full authored scale) before the first tick
        _live.Add(fx);
        if (_logged.Add(animName))
            Log.Info("weapons", $"impact effect '{animName}' instanced: {meshes} mesh(es), {replaced} from the model pack{(animated ? $", splash curves driven (base {(baseNode != null ? "✓" : "–")}, column {(splashNode != null ? "✓" : "–")})" : "")}");
        return true;
    }

    /// <summary>Builds one model through the real spawn and drops it at once, which leaves the caches warm. False as
    /// <see cref="Spawn"/>.</summary>
    public bool Prewarm(string animName)
    {
        if (!Spawn(animName, Vector3.Zero, Basis.Identity))
            return false;
        var fx = _live[^1];
        _live.RemoveAt(_live.Count - 1);
        fx.Model.Free();
        return true;
    }

    /// <summary>One sim step of every live instance, freed once its life is over.</summary>
    public void Step(float dt)
    {
        for (int i = _live.Count - 1; i >= 0; i--)
        {
            var f = _live[i];
            f.Age += dt;
            if (f.Age >= f.Life)
            {
                f.Model.QueueFree();
                _live.RemoveAt(i);
            }
            else
            {
                AdvanceSplash(f);
                _live[i] = f;
            }
        }
    }

    /// <summary>Frees every live instance.</summary>
    public void Clear()
    {
        foreach (var f in _live)
            f.Model.QueueFree();
        _live.Clear();
    }

    // Poses one live splash instance at its age along the authored curves of the Splash* constants.
    // They are the base disc's xz ramp and the column's collapsing Y scale. Same scale
    // application as PoseChannel.PoseScale (rest basis orthonormalized, then scaled). A model
    // with neither child (not a splash) has nothing to drive and its Life stayed the short
    // static one.
    private static void AdvanceSplash(ImpactFx f)
    {
        float t = f.Age;
        if (f.Base != null)
        {
            float s = t < SplashBaseGrowTime
                ? Mathf.Lerp(1f, SplashBaseMax, t / SplashBaseGrowTime)
                : t < SplashBaseEaseStart
                    ? SplashBaseMax
                    : Mathf.Lerp(SplashBaseMax, SplashBaseEnd,
                        Mathf.Min((t - SplashBaseEaseStart) / (SplashRunTime - SplashBaseEaseStart), 1f));
            f.Base.Transform = new Transform3D(
                f.BaseRest.Basis.Orthonormalized().Scaled(new Vector3(s, 1f, s)), f.BaseRest.Origin);
        }
        if (f.Splash != null)
        {
            // OBJECT_MOTION SCALE (1,100,1) + (0,-100,0)·u over the 2 s run: the column pops to
            // its full authored height and collapses to nothing.
            float y = Mathf.Max(SplashColumnScale * (1f - t / SplashRunTime), 0.001f);
            f.Splash.Transform = new Transform3D(
                f.SplashRest.Basis.Orthonormalized().Scaled(
                    new Vector3(SplashColumnWidthScale, y, SplashColumnWidthScale)), f.SplashRest.Origin);
        }
        // Applied to base and column through separate per-instance shader params, so concurrent
        // splashes fade independently even when sharing one twinned material (EnsureSplashFade).
        float alpha = SplashOpacity(t);
        f.BaseMesh?.SetInstanceShaderParameter(SceneBuilder.OpacityParam, alpha);
        f.SplashMesh?.SetInstanceShaderParameter(SceneBuilder.OpacityParam, alpha);
    }

    private static float SplashOpacity(float t) =>
        t < SplashFadeInTime ? Mathf.Lerp(0f, 1f, t / SplashFadeInTime)
        : t < SplashFadeOutStart ? 1f
        : Mathf.Lerp(1f, 0f, Mathf.Min((t - SplashFadeOutStart) / SplashFadeOutTime, 1f));

    // The built subtree's nodes carry their gamez cs_name as NameMeta (Godot renames duplicate
    // siblings), resolve the splash children by that, never by Godot node name.
    private static Node3D? FindChildByMetaSuffix(Node node, string suffix)
    {
        if (node is Node3D n3d && node.HasMeta(BuiltNode.NameMeta)
            && node.GetMeta(BuiltNode.NameMeta).AsString().EndsWith(suffix, System.StringComparison.OrdinalIgnoreCase))
            return n3d;
        for (int i = 0, count = node.GetChildCount(); i < count; i++)
        {
            if (FindChildByMetaSuffix(node.GetChild(i), suffix) is { } found)
                return found;
        }
        return null;
    }

    // Installs this instance's own translucent twin as each surface's override, so a model pack's
    // multi-surface splash fades whole. Its own per-instance uniform then drives the fade without editing
    // the shared cached material. Cached per source material (ShaderTwins.FadeCopy).
    // A source with no alpha path is counted, not swallowed: the splash plays its scale curves
    // without a fade rather than throwing.
    private void EnsureSplashFade(MeshInstance3D mi)
    {
        if (mi.Mesh is not { } mesh)
            return;
        for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
        {
            if (mesh.SurfaceGetMaterial(surface) is not ShaderMaterial { Shader: not null } sm)
                continue;
            if (!_splashFadeTwins.TryGetValue(sm, out var twin))
            {
                twin = ShaderTwins.FadeCopy(sm);
                _splashFadeTwins[sm] = twin;
                if (twin == null)
                    Log.Info("weapons", $"splash fade: source shader has no alpha path, fade skipped, curves unaffected");
            }
            if (twin != null)
                mi.SetSurfaceOverrideMaterial(surface, twin);
        }
    }

    // Registers the column's built material with the shared TextureCycler the first time it is
    // seen (see SplashFlipbookTextures above).
    // ⚠ Register the RENDERED material, the fade twin from EnsureSplashFade, not the mesh's source:
    // the cycler swaps albedo_tex on exactly the material it is handed.
    private void EnsureSplashFlipbook(MeshInstance3D mi)
    {
        if (_scene?.Cycler is not { } cycler)
            return;
        if (mi.Mesh is not { } mesh || mesh.GetSurfaceCount() == 0)
            return;
        var rendered = mi.GetSurfaceOverrideMaterial(0) ?? mesh.SurfaceGetMaterial(0);
        if (rendered is not ShaderMaterial mat || !_splashFlipbookRegistered.Add(mat))
            return;
        var frames = new List<ImageTexture>(SplashFlipbookTextures.Length);
        foreach (var name in SplashFlipbookTextures)
        {
            if (_textures.Find(name) is not { } frame)
                return; // an incomplete flipbook would strobe a hole; leave it static (TextureCycler's own rule)
            frames.Add(frame);
        }
        cycler.Add(mat, frames, SplashFlipbookFps, looping: true, "splash01");
    }

    // One live instance. A splash model's `*_base`/`*_splash` children are driven along the authored
    // scale curves for the def's 2 s run. A model with neither child just shows briefly.
    private struct ImpactFx
    {
        public Node3D Model;
        public float Age;
        public float Life;
        public Node3D? Base;        // the `*_base` disc child (null: not a splash model)
        public Node3D? Splash;      // the `*_splash` column child
        public Transform3D BaseRest;
        public Transform3D SplashRest;
        // The children's own mesh instances, resolved once at spawn so the fade
        // drives SetInstanceShaderParameter directly each tick instead of re-walking the tree.
        // Null exactly when the corresponding Base/Splash is null, or its fade twin failed.
        public MeshInstance3D? BaseMesh;
        public MeshInstance3D? SplashMesh;
    }
}
