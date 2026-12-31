using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Our generated models as destructible world objects, built the way a generated world builds them
/// but on a private stage. Module entry: docs/architecture/Testing.md on src/Testing/*Suites.cs.</summary>
internal static class GeneratedModelSuites
{
    private const float Spacing = 150f;

    [Suite("generated-models",
        "every generated model, intact and derelict, stands as a destructible with its hulls solid and its wreck hidden; "
        + "damage plays its smoke then its fire stage, and death routes its burst, shows the wreck, hides the standing model, "
        + "swaps the colliders and fires each of its original sounds once at the model; a derelict wreck draws the _derelict material twins and never a swapped char; a dead "
        + "crate stack's blast kills a crate beside it; the debris comes to rest; a night build lights some houses' windows, "
        + "every one of the control tower's, its obstruction light, every street lamp's glow and light and a runway light's glow, a day build none, and a death darkens both; the fly-through barn's passage meets no "
        + "collider; the near and wreck meshes hand over to their far ones at the LOD distance; a set piece's landmark stands unregistered with its hulls solid and hidden and its bore self-lit; a viaduct bay's arch and a tunnel lining's bore meet no collider; every chapter effect a model names is a bound world effect in C2's and C3's programs, and every effect of our own has its anchor root in the gamez; a stack and a stood heap smoke again every few seconds, and a dead model's stack stops; and two stages killed alike, a model of each class on them, throw their debris and pass their blasts alike")]
    internal static void GeneratedModelsDie(TestContext ctx)
    {
        ctx.RequireData(ProjectSettings.GlobalizePath($"{GeneratedModels.Folder}/crate.glb.bin"), $"the generated model files (a repo checkout's)");
        var gamez = new GameZ();
        var builder = new GeneratedModels.Builder(gamez) { Lit = true };
        var names = GeneratedModels.Names;
        var roots = new List<int>();
        for (int i = 0; i < names.Count; i++)
            roots.Add(Place(builder, names[i], new Vector3(i * Spacing, 0f, 0f), i));
        // A second powerhouse near the stage's origin: the row's own stands past the standing smoke's range.
        roots.Add(Place(builder, "powerhouse", new Vector3(0f, 0f, 900f), names.Count + 2));
        int stack = Place(builder, "crate_stack", new Vector3(0f, 0f, 600f), names.Count);
        roots.Add(stack);
        roots.Add(Place(builder, "crate", new Vector3(8f, 0f, 600f), names.Count + 1));
        roots.Add(builder.Glow(new Vector3(-Spacing, 0.5f, 0f)) ?? -1);
        ctx.Check(roots.All(r => r >= 0), $"every model builds from its file ({roots.Count(r => r < 0)} missing)");
        Windows(ctx, gamez);

        var textures = new TextureArchive(TextureSet.Empty);
        int loaded = GeneratedModels.AddTextures(textures, builder.Stems);
        ctx.Same(builder.Stems.Count, loaded, $"model textures loaded");
        var stage = new Node3D { Name = "generated_models_stage" };
        // A library of the models' own sound ids, each a silent clip, so every one-shot a death fires is heard by name.
        var sounds = new WorldSounds(GeneratedModels.SoundNames.ToDictionary(n => n, n => new SoundDef { Name = n, WavName = n }))
        {
            Name = "generated_models_sounds",
            Loader = (_, _) => new AudioStreamWav(),
        };
        var runtime = new AnimRuntime { AutoStart = false, ManualAdvance = true, Sounds = sounds };
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(sounds);
        ctx.Host.AddChild(runtime);
        // The standing range is measured from the current camera; one left by an earlier suite in the shard can stand anywhere.
        var before = ctx.Host.GetViewport()?.GetCamera3D();
        var eye = new Camera3D { Name = "generated_models_eye" };
        stage.AddChild(eye);
        eye.MakeCurrent();
        try
        {
            var scene = new SceneBuilder(gamez, textures, generateCollision: true);
            foreach (int r in roots.Where(r => r >= 0))
            {
                if (scene.BuildSubtree(gamez.Nodes[r], collisionSkip: n => WorldParts.NoCollisionNode(gamez, n), applyActive: true) is { } built)
                    stage.AddChild(built);
            }
            ctx.Check(stage.FindChild("pm_glow", recursive: true, owned: false)?.FindChild("lights", recursive: false, owned: false) is MeshInstance3D,
                $"the runway glow draws its light point");
            runtime.Bind(stage, new AnimProgram());
            var routed = new List<string>();
            runtime.ExternalEffect = (name, _, _, _) =>
            {
                routed.Add(name);
                return true;
            };
            if (GeneratedModels.Wire(runtime, stage, builder.Placed, 7) is not { } models)
            {
                ctx.Check(false, $"the placed models wire");
                return;
            }
            int landmarks = builder.Placed.Count(p => GeneratedModels.Stands(p.Model));
            ctx.Same(builder.Placed.Count - landmarks, models.Models.Count, $"models registered as destructibles, {landmarks} landmark(s) not");
            int stacks = Standing(ctx, models, routed);
            foreach (var live in models.Models.Where(l => l.Placed.Index < names.Count))
                Die(ctx, runtime, models, live, routed);
            runtime.DamageAt(models.Models[^3].Pool.Anchor, 1000f);
            routed.Clear();
            models.Step(GeneratedEffects.StandingEvery + 1f);
            ctx.Check(!routed.Contains(GeneratedEffects.StackSmoke) && routed.Contains(GeneratedEffects.HeapSmoke),
                $"the {stacks} dead models' stacks smoke no more and the heap still does [{string.Join(",", routed.Distinct())}]");
            foreach (var placed in builder.Placed.Where(p => GeneratedModels.Stands(p.Model)))
                Landmark(ctx, (Node3D)stage.FindChild(placed.Root, recursive: true, owned: false), placed.Model);
            Openings(ctx, stage, builder);
            Derelict(ctx, gamez, builder);
            Chain(ctx, runtime, models);
            Passage(ctx, models);
            var ours = names.Select(GeneratedModels.EffectsOf).SelectMany(Named).Where(GeneratedEffects.Owns).Distinct().ToList();
            ctx.Check(ours.Count > 0 && GeneratedEffects.Names.All(n => gamez.FindByName(n) != null),
                $"each of our own effects has its anchor root in the gamez, {ours.Count} of {GeneratedEffects.Names.Count} named by a model [{string.Join(",", ours)}]");
            Twice(ctx, textures);
        }
        finally
        {
            runtime.Free();
            sounds.FlushOneShots();
            sounds.Free();
            stage.Free();
            textures.Dispose();
            if (GodotObject.IsInstanceValid(before))
                before!.MakeCurrent();
        }

        Bound(ctx);
    }

    [Suite("zeppelin-shaders-shared",
        "the stratoliner's canvases and girders wear one shader per text: Godot compiles each shader on its own, so a copy per canvas "
        + "costs its compile and its memory")]
    internal static void ZeppelinShadersShared(TestContext ctx)
    {
        var stand = new Node3D { Name = "zeppelin_shaders_stand" };
        var runtime = new AnimRuntime { AutoStart = false, ManualAdvance = true };
        ctx.Host.AddChild(stand);
        ctx.Host.AddChild(runtime);
        try
        {
            // Read afresh: a kept kit's meshes already wear what an earlier hull was given.
            Session.Career.CargoHull.Forget();
            var hull = Session.Career.CargoHull.Build(Session.World.ZeppelinCatalogue.Shipped.Classes["stratoliner"], stand, runtime, null);
            var meshes = hull?.FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false).OfType<MeshInstance3D>().Where(m => m.Mesh != null) ?? Enumerable.Empty<MeshInstance3D>();
            var worn = meshes.SelectMany(m => Enumerable.Range(0, m.Mesh.GetSurfaceCount()).Select(m.Mesh.SurfaceGetMaterial)).OfType<ShaderMaterial>().Select(m => m.Shader)
                .Where(s => s != null && (s.Code.Contains("csky_front", StringComparison.Ordinal) || s.Code.Contains("csky_heat", StringComparison.Ordinal))).ToList();
            int texts = worn.Select(s => s.Code).Distinct(StringComparer.Ordinal).Count();
            ctx.Check(texts > 1 && worn.Count > texts, $"the hull's {worn.Count} burnt and heated surfaces hold several texts ({texts})");
            ctx.Same(texts, worn.Distinct<Shader>(ReferenceEqualityComparer.Instance).Count(), $"shaders on those {texts} text(s)");
        }
        finally
        {
            Session.Career.CargoHull.Forget();
            runtime.Free();
            stand.Free();
        }
    }

    [Suite("model-animations",
        "the hinge_box fixture builds as a hull builds and carries its 2 s 'open' animation; played through the hull "
        + "animation seam on the sim step, the flap stands on its hinge at rest, at 45 degrees after 1 s, at 90 degrees and "
        + "finished after the animation's length, and back at rest played backward; a halted clock's frames and physics "
        + "ticks leave it where it stands, and a reversal mid-way runs back from where it stands. The second flap, which shares "
        + "'open', turns with it, and the mark hung under the moving flap stands where the file puts it and is carried with the flap")]
    internal static void ModelAnimationsPlay(TestContext ctx)
    {
        const string model = "hinge_box";
        const float dt = 1f / 60f;
        ctx.RequireData(ProjectSettings.GlobalizePath($"{GeneratedModels.Folder}/{model}.glb.bin"), $"the model-animation fixture (a repo checkout's)");
        var gamez = new GameZ();
        var builder = new GeneratedModels.Builder(gamez);
        var saved = GameClock.Current;
        var textures = new TextureArchive(TextureSet.Empty);
        Node3D? hull = null;
        try
        {
            if (builder.AddNamed(model, model, _ => true, _ => null, n => n == "flap_tip" ? "flap" : null) is not { } root
                || GeneratedModels.AddTextures(textures, builder.Stems) != builder.Stems.Count
                || new SceneBuilder(gamez, textures).BuildSubtree(gamez.Nodes[root]) is not { } built)
            {
                ctx.Check(false, $"the fixture builds");
                return;
            }
            hull = built;
            ctx.Host.AddChild(hull);
            var animations = ModelAnimations.Attach(hull, model);
            var flap = hull.FindChild("flap", recursive: true, owned: false) as Node3D;
            var flap2 = hull.FindChild("flap2", recursive: true, owned: false) as Node3D;
            var mark = flap?.FindChild("flap_tip", recursive: false, owned: false) as Node3D;
            ctx.Check(animations != null && flap != null && flap2 != null && mark != null && animations.LengthOf("open") is { } length && Mathf.IsEqualApprox(length, 2f),
                $"the fixture carries 'open' of {animations?.LengthOf("open"):0.000} s, its two flaps and the mark under the first");
            if (animations == null || flap == null || flap2 == null || mark == null)
                return;

            // The flap's free edge, 2 m from the hinge at (0, 1, 1), in the hull's frame.
            Vector3 Tip() => flap.Transform * new Vector3(0f, 0f, -2f);
            void Steps(float seconds)
            {
                for (int i = 0; i < Mathf.CeilToInt(seconds / dt); i++)
                    animations.Step(dt);
            }

            bool At(Vector3 want) => Tip().DistanceTo(want) < 0.01f && flap.Position.DistanceTo(new Vector3(0f, 1f, 1f)) < 0.001f;
            Vector3 Tip2() => flap2.Transform * new Vector3(0f, 0f, -2f);
            Vector3 Mark() => flap.Transform * mark.Position;
            float s = Mathf.Sqrt2;
            ctx.Check(At(new Vector3(0f, 1f, -1f)), $"at rest the flap lies on its hinge, its edge at {Tip()}");
            ctx.Check(Mark().DistanceTo(new Vector3(0f, 1.1f, -1f)) < 0.001f, $"at rest the mark under the flap stands where the file puts it, at {Mark()}");
            ctx.Same(1, ModelAnimations.Play(null, flap, "open"), $"the seam plays 'open' on the generated hull a part of it stands on");
            Steps(1f);
            ctx.Check(At(new Vector3(0f, 1f + s, 1f - s)) && !animations.Finished("open"), $"after 1 s the flap stands at 45 degrees, still playing, its edge at {Tip()}");
            Steps(1f);
            ctx.Check(At(new Vector3(0f, 3f, 1f)) && animations.Finished("open"), $"after 2 s the flap stands at 90 degrees and has finished, its edge at {Tip()}");
            ctx.Check(Tip2().DistanceTo(new Vector3(2.5f, 3f, 1f)) < 0.01f, $"the second flap, sharing 'open', stands at 90 degrees too, its edge at {Tip2()}");
            ctx.Check(Mark().DistanceTo(new Vector3(0f, 3f, 1.1f)) < 0.01f, $"the mark under the flap is carried with it, at {Mark()}");

            ModelAnimations.Play(null, hull, "open", backward: true);
            Steps(1f);
            var held = Tip();
            var clock = GameClock.Current = new GameClock { Mode = GameClock.RunMode.Realtime, Halted = true };
            for (int i = 0; i < 30; i++)
            {
                clock.BeginFrame(0.5);
                animations._Process(0.5);
                animations._PhysicsProcess(dt);
            }
            ctx.Check(Tip().DistanceTo(held) < 1e-5f && !animations.Finished("open"), $"a halted clock's frames and physics ticks leave the closing flap at {Tip()}");
            clock.Halted = false;
            for (int i = 0; i < 61; i++)
            {
                clock.BeginFrame(dt);
                animations._PhysicsProcess(dt);
            }
            ctx.Check(At(new Vector3(0f, 1f, -1f)) && animations.Finished("open"), $"played backward on the physics tick the flap is back at rest, its edge at {Tip()}");

            animations.Play("open");
            Steps(0.5f);
            animations.Play("open", backward: true);
            Steps(0.5f);
            ctx.Check(At(new Vector3(0f, 1f, -1f)), $"reversed after 0.5 s and run back 0.5 s, the flap is at rest, its edge at {Tip()}");
        }
        finally
        {
            GameClock.Current = saved;
            hull?.Free();
            textures.Dispose();
        }
    }

    private static int Place(GeneratedModels.Builder builder, string name, Vector3 at, int index) =>
        builder.Add(new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, name, at, 0f, 10f), index, (_, _) => 0f) ?? -1;

    // A day build adds no pane, no runway glow and no lamp glow, which a lamp's light needs (Wire). The night build lights
    // some houses, the manned tower with its red light, both street lamps, the pier's green light and the one runway glow.
    private static void Windows(TestContext ctx, GameZ night)
    {
        var day = new GameZ();
        var builder = new GeneratedModels.Builder(day);
        for (int i = 0; i < GeneratedModels.Names.Count; i++)
            Place(builder, GeneratedModels.Names[i], new Vector3(i * Spacing, 0f, 0f), i);
        int lit = night.Nodes.Count(n => n.Name == "pm_lit"), lamps = night.Nodes.Count(n => n.Name == "pm_lamp");
        var glows = night.Nodes.Where(n => n.Name == "pm_glow").ToList();
        bool dayGlow = builder.Glow(Vector3.Zero) != null;
        // A house stays dark at two places of five, the manned tower at none.
        var tower = night.Nodes.First(n => n.Name.StartsWith("pm_control_tower", StringComparison.Ordinal));
        int cab = night.Nodes[tower.Children[0]].Children.Select(c => night.Nodes[c]).Where(n => n.Name == "pm_lit").Sum(n => night.Meshes[n.MeshIndex].Polygons.Count / 2);
        int panes = GeneratedModels.WindowsOf("control_tower")?.Sum(w => w.Length) ?? 0;
        ctx.Check(cab > 0 && cab == panes, $"the control tower lights all {panes} of its windows ({cab})");
        ctx.Check(lit > 0 && lamps == 4 && glows.Count == 1 && night.Meshes[glows[0].MeshIndex].Lights.Count == 1 && !dayGlow
                && day.Nodes.All(n => !n.Name.StartsWith("pm_lit", StringComparison.Ordinal) && n.Name is not ("pm_lamp" or "pm_glow")),
            $"a day build adds no pane, no lamp glow and no runway glow, a night one lights {lit} house(s), {lamps} lamp(s) and {glows.Count} runway glow(s)");
    }

    // The lights a model's street lamp submits within 10 m of its foot, seen from there.
    private static int LampLights(GeneratedModels models, Node3D anchor)
    {
        var lights = new WorldLights();
        lights.AddSource(models.SubmitLamps);
        lights.Begin();
        lights.Commit(new[] { anchor.GlobalPosition });
        int near = lights.CommittedPositions.Count(p => p.DistanceTo(anchor.GlobalPosition) < 10f);
        lights.Dispose();
        return near;
    }

    // One model taken through both damage stages to its death.
    private static void Die(TestContext ctx, AnimRuntime runtime, GeneratedModels models, GeneratedModels.Live live, List<string> routed)
    {
        string name = live.Placed.Model;
        var anchor = live.Pool.Anchor;
        var healthy = (Node3D)anchor.FindChild(GeneratedModels.HealthyName, recursive: false, owned: false);
        var destroyed = (Node3D)anchor.FindChild(GeneratedModels.DestroyedName, recursive: false, owned: false);
        var standing = Shapes(healthy);
        var wreck = Shapes(destroyed);
        ctx.Check(healthy.IsVisibleInTree() && !destroyed.IsVisibleInTree() && standing.Count > 0 && standing.All(s => !s.Disabled)
                && wreck.All(s => s.Disabled),
            $"{name} stands: healthy shown, wreck hidden, {standing.Count} hull shape(s) solid, {wreck.Count} wreck shape(s) off");
        var hulls = Meshes(healthy).Where(m => m.GetParent().Name.ToString().Contains("collision", StringComparison.Ordinal)).ToList();
        ctx.Check(hulls.Count > 0 && hulls.All(m => !m.Visible), $"{name} draws none of its hull meshes ({hulls.Count})");
        var near = Meshes(anchor).Where(m => m.GetParent().Name == "pm_near" || m.GetParent().Name == "pm_wreck").ToList();
        var far = Meshes(anchor).Where(m => m.GetParent().Name == "pm_far" || m.GetParent().Name == "pm_wreck_far").ToList();
        // A gun site's turning traverse and gun each draw a near mesh of their own. A siteless gun's are named for
        // the rig (FlakBatteryTests).
        var rig = GeneratedModels.RigOf(name) is { Site: not null } sited ? sited : null;
        // Each moving part (a truck, a driver, a rod) draws a near mesh of its own under a node of its name. The footprint still
        // takes it, so a car stands on its wheels.
        var moving = GeneratedModels.MovingOf(name).ToList();
        ctx.Check(moving.All(m => healthy.FindChild(m, recursive: false, owned: false) is Node3D n && n.GetChildCount() == 1)
                && (moving.Count == 0 || Mathf.Abs(GeneratedModels.Footprint(name)!.Value.Position.Y) < 0.02f),
            $"{name} stands its {moving.Count} moving part(s) under {GeneratedModels.HealthyName}, its footprint from {GeneratedModels.Footprint(name)?.Position.Y:0.00} m");
        ctx.Check(near.Count == (rig == null ? 2 : 4) + moving.Count && far.Count == 2 && near.All(m => m.VisibilityRangeEnd == GeneratedModels.LodMetres)
                && far.All(m => m.VisibilityRangeBegin == GeneratedModels.LodMetres),
            $"{name} hands its near and wreck meshes ({near.Count}) over to their far ones ({far.Count}) at {GeneratedModels.LodMetres} m");
        if (rig != null)
        {
            // The gunner's site under the healthy group, its three parts at the rig's points.
            var site = healthy.FindChild(rig.Site!, recursive: false, owned: false) as Node3D;
            var turret = site?.FindChild("turret", recursive: false, owned: false) as Node3D;
            var barrel = turret?.FindChild("gun", recursive: false, owned: false) as Node3D;
            var muzzle = barrel?.FindChild("firepoint", recursive: false, owned: false) as Node3D;
            ctx.Check(muzzle != null && turret!.Position.IsEqualApprox(rig.Yaw) && (turret.Position + barrel!.Position).IsEqualApprox(rig.Pitch)
                    && (turret.Position + barrel.Position + muzzle.Position).IsEqualApprox(rig.Muzzle)
                    && new[] { turret, barrel }.All(n => n.FindChild("pm_near", recursive: false, owned: false) is Node3D { Position: var p } && p.IsZeroApprox()),
                $"{name} builds its gun site {rig.Site} > turret > gun > firepoint at the rig's points under {GeneratedModels.HealthyName}");
            ctx.Check(site != null && standing.All(site.IsAncestorOf), $"{name}'s {standing.Count} hull shape(s) hang under {rig.Site}, so its own gun's rounds and sight pass through them");
        }

        var panes = healthy.FindChild("pm_lit", recursive: false, owned: false) as Node3D;
        ctx.Check(panes == null || panes.IsVisibleInTree(), $"{name} shows its lit windows while it stands");
        var glow = healthy.FindChild("pm_lamp", recursive: false, owned: false) as Node3D;
        int lamp = LampLights(models, anchor);
        // The control tower's lamp is an obstruction light, which lights no ground.
        ctx.Check(glow == null ? lamp == 0 : glow.IsVisibleInTree() && lamp == (name == "control_tower" ? 0 : 1), $"{name} standing: {(glow == null ? "no lamp" : "its lamp glows")}, {lamp} light(s)");
        var fx = GeneratedModels.EffectsOf(name);
        float hp = live.Pool.MaxHealth;
        routed.Clear();
        runtime.DamageAt(anchor, hp * 0.5f);
        bool smoke = routed.SequenceEqual(new[] { fx.Smoke });
        runtime.DamageAt(anchor, hp * 0.25f);
        ctx.Check(smoke && routed.SequenceEqual(new[] { fx.Smoke, fx.Fire }) && live.Pool.Status == DestructibleRegistry.State.Damaged,
            $"{name} at half its {hp} hit points calls {fx.Smoke}, at a quarter {fx.Fire} [{string.Join(",", routed)}]");

        routed.Clear();
        runtime.DamageAt(anchor, hp);
        for (int i = 0; i < 30; i++)
            runtime.Advance(1f / 60f);

        // An effect of our own is called on the models' next step, at the first place the model burns.
        models.Step(0.01f);
        int at = -1;
        bool inOrder = fx.Death.All(d => (at = routed.IndexOf(d, at + 1)) >= 0);
        ctx.Check(live.Pool.Status == DestructibleRegistry.State.Destroyed && inOrder,
            $"{name} dies and routes its burst {string.Join(",", fx.Death)} in order [{string.Join(",", routed)}]");
        ctx.Check(!healthy.IsVisibleInTree() && destroyed.IsVisibleInTree() && standing.All(s => s.Disabled) && wreck.All(s => !s.Disabled)
                && (panes == null || !panes.IsVisibleInTree()),
            $"{name} dead: wreck shown, healthy hidden, hulls off, {wreck.Count} wreck shape(s) solid and its windows {(panes == null ? "unlit" : "dark")}");
        ctx.Check(glow == null || (!glow.IsVisibleInTree() && glow.GetParent() == healthy && LampLights(models, anchor) == 0),
            $"{name} dead: {(glow == null ? "no lamp" : "its lamp's glow and light are out")}");

        models.Step(0.4f);
        bool flying = live.Debris.Count == 0 || live.Debris.Any(d => !d.Node.Transform.IsEqualApprox(d.Pose));
        models.Step(5f);
        ctx.Check(flying && live.Debris.All(d => d.Node.Transform.IsEqualApprox(d.Pose)),
            $"{name}'s {live.Debris.Count} debris piece(s) fly and come to rest where the wreck lays them");

        // Its death's sounds, the last 3.5 s in, each fired once at the model.
        for (int i = 0; i < 240; i++)
            runtime.Advance(1f / 60f);
        var heard = runtime.Sounds!.OneShotSounds().Where(s => s.Host != null && anchor.IsAncestorOf(s.Host)).Select(s => s.Name).Order().ToList();
        var want = GeneratedModels.SoundsOf(name).Select(s => s.Name).Order().ToList();
        ctx.Check(want.Count > 0 && heard.SequenceEqual(want), $"{name}'s death plays [{string.Join(",", want)}] at the model, heard [{string.Join(",", heard)}]");
    }

    // Each stack smokes from the first step and again once its call has stopped emitting, as a stood heap does.
    private static int Standing(TestContext ctx, GeneratedModels models, List<string> routed)
    {
        // A stack past the standing range from the camera is not kept up, so the row's far end stays out.
        var eye = ctx.Host.GetViewport()?.GetCamera3D()?.GlobalPosition;
        var smoking = models.Models.Where(l => GeneratedModels.SmokeOf(l.Placed.Model) != null).ToList();
        int stacks = smoking.Count(l => eye is not { } e || e.DistanceTo(l.Pool.Anchor.GlobalTransform * GeneratedModels.SmokeOf(l.Placed.Model)!.Value) < GeneratedModels.StandingRange);
        ctx.Note($"{smoking.Count} model(s) with a stack, {stacks} within {GeneratedModels.StandingRange} m of the camera");
        int Calls(string effect) => routed.Count(n => n == effect);
        models.Stand(GeneratedEffects.HeapSmoke, new Vector3(0f, 0f, -300f));
        routed.Clear();
        models.Step(0.1f);
        int first = Calls(GeneratedEffects.StackSmoke), heaps = Calls(GeneratedEffects.HeapSmoke);
        models.Step(GeneratedEffects.StandingEvery - 1f);
        int held = Calls(GeneratedEffects.StackSmoke);
        models.Step(1.5f);
        ctx.Check(stacks > 0 && first == stacks && heaps == 1 && held == stacks && Calls(GeneratedEffects.StackSmoke) == 2 * stacks
                && Calls(GeneratedEffects.HeapSmoke) == 2,
            $"{stacks} stack(s) and a stood heap smoke at once ({first}, {heaps}), hold for {GeneratedEffects.StandingEvery} s ({held}) and are called again ({Calls(GeneratedEffects.StackSmoke)}, {Calls(GeneratedEffects.HeapSmoke)})");
        return stacks;
    }

    // Every effect name a set holds.
    private static IEnumerable<string> Named(GeneratedModels.ModelEffects fx) =>
        fx.Death.Append(fx.Smoke).Append(fx.Fire).Concat(fx.Landing is { } landing ? new[] { landing } : Array.Empty<string>());

    // A fuel dump, a crate in its blast and a model of each other class, killed the same way on two stages of one
    // seed. Every step's debris poses, hit points and routed effects must agree, and the dump's blast must kill the crate.
    private static void Twice(TestContext ctx, TextureArchive textures)
    {
        var runs = new List<(List<Transform3D> Poses, List<string> Events)>();
        for (int run = 0; run < 2; run++)
        {
            var gamez = new GameZ();
            var builder = new GeneratedModels.Builder(gamez);
            var classes = new[] { "company_house", "tipple", "boxcar", "locomotive", "log_deck", "radio_mast", "tool_house", "powerhouse" };
            var roots = new List<int> { Place(builder, "fuel_dump", Vector3.Zero, 0), Place(builder, "crate", new Vector3(12f, 0f, 0f), 1) };
            for (int i = 0; i < classes.Length; i++)
                roots.Add(Place(builder, classes[i], new Vector3(0f, 0f, 200f * (i + 1)), i + 2));
            var stage = new Node3D { Name = $"generated_models_twice_{run}" };
            var runtime = new AnimRuntime { AutoStart = false, ManualAdvance = true };
            ctx.Host.AddChild(stage);
            ctx.Host.AddChild(runtime);
            try
            {
                var scene = new SceneBuilder(gamez, textures, generateCollision: true);
                foreach (int r in roots.Where(r => r >= 0))
                {
                    if (scene.BuildSubtree(gamez.Nodes[r], collisionSkip: n => WorldParts.NoCollisionNode(gamez, n), applyActive: true) is { } built)
                        stage.AddChild(built);
                }
                runtime.Bind(stage, new AnimProgram());
                var poses = new List<Transform3D>();
                var events = new List<string>();
                runtime.ExternalEffect = (name, at, _, _) =>
                {
                    events.Add($"{name}@{at}");
                    return true;
                };
                if (GeneratedModels.Wire(runtime, stage, builder.Placed, 7) is not { } models || models.Models.Count != roots.Count)
                {
                    ctx.Check(false, $"the {roots.Count} models of run {run} wire");
                    return;
                }
                foreach (var live in models.Models.Where(l => l.Placed.Model != "crate"))
                    runtime.DamageAt(live.Pool.Anchor, 1000f);
                for (int i = 0; i < 60; i++)
                {
                    runtime.Advance(0.1f);
                    models.Step(0.1f);
                    foreach (var live in models.Models)
                    {
                        events.Add($"{i} {live.Placed.Model} {live.Pool.Status} {live.Pool.Health}");
                        poses.AddRange(live.Debris.Select(d => d.Node.Transform));
                    }
                }
                runs.Add((poses, events));
            }
            finally
            {
                runtime.Free();
                stage.Free();
            }
        }
        var (a, b) = (runs[0], runs[1]);
        int Calls(string effect) => a.Events.Count(e => e.StartsWith(effect + "@", StringComparison.Ordinal));
        int dust = Calls(GeneratedEffects.DebrisDust), blasts = Calls(GeneratedEffects.LargeBlast), pops = Calls(GeneratedEffects.SmallBlast);
        ctx.Check(a.Poses.SequenceEqual(b.Poses) && a.Events.SequenceEqual(b.Events) && a.Poses.Count > 0 && dust > 0
                && blasts == 5 && pops == 5 && Calls(GeneratedEffects.CollapseDust) > 0
                && a.Events.Contains($"59 crate {DestructibleRegistry.State.Destroyed} 0"),
            $"two stages of one seed agree on {a.Poses.Count} debris poses and {a.Events.Count} events over 6 s; the dump's blast kills the crate, {dust} piece(s) raise dust, the tipple and the powerhouse burn at {blasts} places, {pops} small blasts go off (2 models, 3 drums) and the mast's pieces land in dust");
    }

    // A derelict variant's wreck takes every material twin and leaves char alone; the intact variant's takes none.
    private static void Derelict(TestContext ctx, GameZ gamez, GeneratedModels.Builder builder)
    {
        foreach (var placed in builder.Placed.Where(p => p.Model.EndsWith("_derelict", StringComparison.Ordinal)))
        {
            var mine = WreckTextures(gamez, placed.Root);
            var intact = WreckTextures(gamez, builder.Placed.First(p => p.Model == GeneratedModels.BaseOf(placed.Model)).Root);
            ctx.Check(mine.Any(t => t.EndsWith("_derelict.tif", StringComparison.Ordinal)) && mine.Contains("pm_char.tif")
                    && !intact.Any(t => t.Contains("_derelict", StringComparison.Ordinal))
                    && mine.Count == intact.Count,
                $"{placed.Model}'s wreck draws [{string.Join(",", mine)}], its intact twin's [{string.Join(",", intact)}]");
        }
    }

    private static void Chain(TestContext ctx, AnimRuntime runtime, GeneratedModels models)
    {
        var stack = models.Models[^2];
        var crate = models.Models[^1];
        runtime.DamageAt(stack.Pool.Anchor, 1000f);
        bool waits = crate.Pool.Status != DestructibleRegistry.State.Destroyed;
        models.Step(0.5f);
        ctx.Check(waits && crate.Pool.Status == DestructibleRegistry.State.Destroyed,
            $"the crate stack's blast kills the crate 8 m off after its delay (crate {crate.Pool.Status}, HP {crate.Pool.Health})");
    }

    // A landmark stands for good: its hulls solid and hidden, its near and far meshes handing over, its bore self-lit.
    private static void Landmark(TestContext ctx, Node3D anchor, string name)
    {
        var healthy = (Node3D)anchor.FindChild(GeneratedModels.HealthyName, recursive: false, owned: false);
        var standing = Shapes(healthy);
        var hulls = Meshes(healthy).Where(m => m.GetParent().Name.ToString().Contains("collision", StringComparison.Ordinal)).ToList();
        var near = Meshes(anchor).Where(m => m.GetParent().Name == "pm_near").ToList();
        var far = Meshes(anchor).Where(m => m.GetParent().Name == "pm_far").ToList();
        var unlit = Meshes(anchor).Where(m => m.GetParent().Name == "pm_unlit").ToList();
        ctx.Check(healthy.IsVisibleInTree() && standing.Count > 0 && standing.All(s => !s.Disabled) && hulls.All(m => !m.Visible)
                && near.Count == 1 && far.Count == 1 && near[0].VisibilityRangeEnd == GeneratedModels.LodMetres
                && far[0].VisibilityRangeBegin == GeneratedModels.LodMetres && unlit.All(m => m.VisibilityRangeEnd == 0f),
            $"{name} stands as a landmark: {standing.Count} hull shape(s) solid and hidden, near and far at {GeneratedModels.LodMetres} m, {unlit.Count} self-lit mesh(es) at every distance");
    }

    // Rays through a viaduct bay's arch and down a tunnel lining's bore, in each model's frame. The openings meet no
    // collider; the masonry over and round them does.
    private static void Openings(TestContext ctx, Node3D stage, GeneratedModels.Builder builder)
    {
        List<Vector3> Faces(string model)
        {
            var anchor = (Node3D)stage.FindChild(builder.Placed.First(p => p.Model == model).Root, recursive: true, owned: false);
            var faces = new List<Vector3>();
            foreach (var shape in Shapes((Node3D)anchor.FindChild(GeneratedModels.HealthyName, recursive: false, owned: false)))
            {
                if (shape.Shape is ConcavePolygonShape3D concave)
                    faces.AddRange(concave.GetFaces());
            }
            return faces;
        }

        var bay = Faces("viaduct_bay");
        var arch = new[] { (-14f, -21f), (-14f, -12f), (0f, -21f), (0f, -12f), (0f, -6f), (14f, -21f), (14f, -12f) };
        int open = arch.Count(p => !Hits(bay, new Vector3(p.Item1, p.Item2, -12f), new Vector3(p.Item1, p.Item2, 12f)));
        bool deck = Hits(bay, new Vector3(0f, -1.5f, -12f), new Vector3(0f, -1.5f, 12f));
        ctx.Check(bay.Count > 0 && open == arch.Length && deck,
            $"a viaduct bay's 40 m arch meets no collider ({open} of {arch.Length} rays clear), its spandrels over the crown do ({deck})");

        var bore = Faces("tunnel_lining");
        var inside = new[] { (-14f, 2f), (-14f, 7f), (0f, 2f), (0f, 10f), (0f, 18f), (14f, 2f), (14f, 7f) };
        open = inside.Count(p => !Hits(bore, new Vector3(-5f, p.Item2, p.Item1), new Vector3(30f, p.Item2, p.Item1)));
        bool crown = Hits(bore, new Vector3(12f, 10f, 0f), new Vector3(12f, 40f, 0f));
        bool wall = Hits(bore, new Vector3(12f, 4f, 0f), new Vector3(12f, 4f, 40f));
        ctx.Check(bore.Count > 0 && open == inside.Length && crown && wall,
            $"the 40 m bore meets no collider down its length ({open} of {inside.Length} rays clear), its crown and wall do (crown {crown}, wall {wall})");
    }

    // Rays down the barn's length through its passage, in the model's own frame, against its hull faces.
    private static void Passage(TestContext ctx, GeneratedModels models)
    {
        var barn = models.Models.First(m => m.Placed.Model == "big_barn");
        var healthy = (Node3D)barn.Pool.Anchor.FindChild(GeneratedModels.HealthyName, recursive: false, owned: false);
        var faces = new List<Vector3>();
        foreach (var shape in Shapes(healthy))
        {
            if (shape.Shape is ConcavePolygonShape3D concave)
                faces.AddRange(concave.GetFaces());
        }
        int open = 0, rays = 0;
        foreach (float x in new[] { -15f, 0f, 15f })
        {
            foreach (float y in new[] { 1f, 7f, 14f })
            {
                rays++;
                open += Hits(faces, new Vector3(x, y, -40f), new Vector3(x, y, 40f)) ? 0 : 1;
            }
        }
        bool roof = Hits(faces, new Vector3(0f, 16f, -40f), new Vector3(0f, 16f, 40f));
        bool wall = Hits(faces, new Vector3(18.5f, 6f, -40f), new Vector3(18.5f, 6f, 40f));
        ctx.Check(faces.Count > 0 && open == rays && roof && wall,
            $"the fly-through barn's 34 x 15 m passage meets no collider ({open} of {rays} rays clear), its roof block and side wall do (roof {roof}, wall {wall})");
    }

    // Every effect a model names, in the program of each chapter a biome borrows, as the world-effects runtime binds it.
    private static void Bound(TestContext ctx)
    {
        var wanted = GeneratedModels.Names.Select(GeneratedModels.EffectsOf).SelectMany(Named).Where(n => !GeneratedEffects.Owns(n))
            .Distinct().ToList();
        foreach (string chapter in new[] { "C2", "C3" })
        {
            var data = ctx.Data.LoadChapter(chapter, "IA1");
            if (data.ChapterAnim == null)
            {
                ctx.Note($"{chapter}'s compiled anims are not in this data root, its effects are unchecked");
                continue;
            }
            var program = AnimProgram.Load(ctx.Zrdr, data.ChapterZrdr, data.MissionZrdr, data.ChapterAnim, data.MissionAnim);
            var missing = wanted.Where(n => !EffectCatalogue.EffectAnimNames.Contains(n) || program.ByAnimName(n).Count == 0).ToList();
            ctx.Check(missing.Count == 0, $"{chapter} binds every chapter effect a generated model names ({wanted.Count}), missing [{string.Join(",", missing)}]");
        }
    }

    private static List<string> WreckTextures(GameZ gamez, string root)
    {
        var node = gamez.Nodes.First(n => n.Name == root);
        var destroyed = gamez.Nodes[node.Children[1]];
        var wreck = gamez.Nodes[destroyed.Children[0]];
        return gamez.Meshes[wreck.MeshIndex].Polygons.Select(p => gamez.Materials[p.MaterialIndex].TextureName ?? "").Distinct().OrderBy(t => t, StringComparer.Ordinal).ToList();
    }

    private static List<CollisionShape3D> Shapes(Node node)
    {
        var found = new List<CollisionShape3D>();
        foreach (var child in node.GetChildren())
        {
            if (child is CollisionShape3D shape)
                found.Add(shape);
            found.AddRange(Shapes(child));
        }
        return found;
    }

    private static List<MeshInstance3D> Meshes(Node node)
    {
        var found = new List<MeshInstance3D>();
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mesh)
                found.Add(mesh);
            found.AddRange(Meshes(child));
        }
        return found;
    }

    // Whether the segment from a to b crosses any triangle of the face list (Moller-Trumbore, both sides).
    private static bool Hits(List<Vector3> faces, Vector3 a, Vector3 b)
    {
        var dir = b - a;
        for (int i = 0; i + 2 < faces.Count; i += 3)
        {
            var e1 = faces[i + 1] - faces[i];
            var e2 = faces[i + 2] - faces[i];
            var p = dir.Cross(e2);
            float det = e1.Dot(p);
            if (MathF.Abs(det) < 1e-9f)
                continue;
            var s = a - faces[i];
            float u = s.Dot(p) / det;
            var q = s.Cross(e1);
            float v = dir.Dot(q) / det;
            float t = e2.Dot(q) / det;
            if (u >= 0f && v >= 0f && u + v <= 1f && t >= 0f && t <= 1f)
                return true;
        }
        return false;
    }
}
