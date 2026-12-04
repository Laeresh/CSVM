using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Mech3;
using Godot;

namespace CSVM.Testing;

/// <summary>Our generated models as destructible world objects, built the way a generated world builds them
/// but on a private stage. Module entry: docs/architecture/Testing.md on src/Testing/*Suites.cs.</summary>
internal static class GeneratedModelSuites
{
    private const float Spacing = 150f;

    [Suite("generated-models",
        "every generated model, intact and derelict, stands as a destructible with its hulls solid and its wreck hidden; "
        + "damage plays its smoke then its fire stage, and death routes its burst, shows the wreck, hides the standing model "
        + "and swaps the colliders; a derelict wreck draws the _derelict material twins and never a swapped char; a dead "
        + "crate stack's blast kills a crate beside it; the debris comes to rest; the fly-through barn's passage meets no "
        + "collider; the near and wreck meshes hand over to their far ones at the LOD distance; a set piece's landmark stands unregistered with its hulls solid and hidden and its bore self-lit; a viaduct bay's arch and a tunnel lining's bore meet no collider; and every effect a model names is a bound world effect in C2's and C3's programs")]
    internal static void GeneratedModelsDie(TestContext ctx)
    {
        ctx.RequireData(ProjectSettings.GlobalizePath($"{GeneratedModels.Folder}/crate.glb.bin"), $"the generated model files (a repo checkout's)");
        var gamez = new GameZ();
        var builder = new GeneratedModels.Builder(gamez);
        var names = GeneratedModels.Names;
        var roots = new List<int>();
        for (int i = 0; i < names.Count; i++)
            roots.Add(Place(builder, names[i], new Vector3(i * Spacing, 0f, 0f), i));
        int stack = Place(builder, "crate_stack", new Vector3(0f, 0f, 600f), names.Count);
        roots.Add(stack);
        roots.Add(Place(builder, "crate", new Vector3(8f, 0f, 600f), names.Count + 1));
        ctx.Check(roots.All(r => r >= 0), $"every model builds from its file ({roots.Count(r => r < 0)} missing)");

        var textures = new TextureArchive(TextureSet.Empty);
        int loaded = GeneratedModels.AddTextures(textures, builder.Stems);
        ctx.Same(builder.Stems.Count, loaded, $"model textures loaded");
        var stage = new Node3D { Name = "generated_models_stage" };
        var runtime = new AnimRuntime { AutoStart = false, ManualAdvance = true };
        ctx.Host.AddChild(stage);
        ctx.Host.AddChild(runtime);
        try
        {
            var scene = new SceneBuilder(gamez, textures, generateCollision: true);
            foreach (int r in roots.Where(r => r >= 0))
            {
                if (scene.BuildSubtree(gamez.Nodes[r], collisionSkip: n => WorldBuilder.NoCollisionNode(gamez, n), applyActive: true) is { } built)
                    stage.AddChild(built);
            }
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
            foreach (var live in models.Models.Where(l => l.Placed.Index < names.Count))
                Die(ctx, runtime, models, live, routed);
            foreach (var placed in builder.Placed.Where(p => GeneratedModels.Stands(p.Model)))
                Landmark(ctx, (Node3D)stage.FindChild(placed.Root, recursive: true, owned: false), placed.Model);
            Openings(ctx, stage, builder);
            Derelict(ctx, gamez, builder);
            Chain(ctx, runtime, models);
            Passage(ctx, models);
        }
        finally
        {
            runtime.Free();
            stage.Free();
            textures.Dispose();
        }

        Bound(ctx);
    }

    private static int Place(GeneratedModels.Builder builder, string name, Vector3 at, int index) =>
        builder.Add(new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, name, at, 0f, 10f), index, (_, _) => 0f) ?? -1;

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
        ctx.Check(near.Count == 2 && far.Count == 2 && near.All(m => m.VisibilityRangeEnd == GeneratedModels.LodMetres)
                && far.All(m => m.VisibilityRangeBegin == GeneratedModels.LodMetres),
            $"{name} hands its near and wreck meshes ({near.Count}) over to their far ones ({far.Count}) at {GeneratedModels.LodMetres} m");

        var fx = GeneratedModels.EffectsOf(name);
        float hp = live.Pool.MaxHealth;
        routed.Clear();
        runtime.DamageAt(anchor, hp * 0.5f);
        bool smoke = routed.Contains(fx.Smoke) && !routed.Contains(fx.Fire);
        runtime.DamageAt(anchor, hp * 0.25f);
        ctx.Check(smoke && routed.Contains(fx.Fire) && live.Pool.Status == DestructibleRegistry.State.Damaged,
            $"{name} at half its {hp} hit points calls {fx.Smoke}, at a quarter {fx.Fire} [{string.Join(",", routed)}]");

        routed.Clear();
        runtime.DamageAt(anchor, hp);
        for (int i = 0; i < 30; i++)
            runtime.Advance(1f / 60f);
        int at = -1;
        bool inOrder = fx.Death.All(d => (at = routed.IndexOf(d, at + 1)) >= 0);
        ctx.Check(live.Pool.Status == DestructibleRegistry.State.Destroyed && inOrder,
            $"{name} dies and routes its burst {string.Join(",", fx.Death)} in order [{string.Join(",", routed)}]");
        ctx.Check(!healthy.IsVisibleInTree() && destroyed.IsVisibleInTree() && standing.All(s => s.Disabled) && wreck.All(s => !s.Disabled),
            $"{name} dead: wreck shown, healthy hidden, hulls off and {wreck.Count} wreck shape(s) solid");

        models.Step(0.4f);
        bool flying = live.Debris.Count == 0 || live.Debris.Any(d => !d.Node.Transform.IsEqualApprox(d.Pose));
        models.Step(5f);
        ctx.Check(flying && live.Debris.All(d => d.Node.Transform.IsEqualApprox(d.Pose)),
            $"{name}'s {live.Debris.Count} debris piece(s) fly and come to rest where the wreck lays them");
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
        var wanted = GeneratedModels.Names.Select(GeneratedModels.EffectsOf).SelectMany(fx => fx.Death.Append(fx.Smoke).Append(fx.Fire))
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
            ctx.Check(missing.Count == 0, $"{chapter} binds every generated model's effect ({wanted.Count}), missing [{string.Join(",", missing)}]");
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
