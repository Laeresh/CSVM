using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// A supply dump built from our own generated models instead of a chapter's hut. Each dump draws its own layout
/// (<see cref="Layout"/>): two or three crate stacks, loose crates and up to two tents. Each is copied from a model the world built,
/// else from our own set built off the world, and wired as its own destructible. The first stack is the counted target; its neighbours die in its blast and it in theirs, so
/// the cluster falls together.
/// Module entry: docs/architecture/Session.md on src/Session/Career/SupplyDump.cs.
/// </summary>
internal static class SupplyDump
{
    /// <summary>The pen's corner reach from the dump's middle, in metres.</summary>
    internal const float PenReach = 18f;

    // Throws are seeded by a model's index; dumps take indices past any world's objects, so no two share a throw.
    private const int IndexBase = 1_000_000;

    // Each dump's parts take indices in a block this wide, more than a layout's most parts.
    private const int IndexBlock = 16;

    // Every part's middle stays this close to every stack's, inside half a stack's 20 m blast radius. So one stack's
    // death passes full damage to every part, and two stacks' blasts outweigh a tent's hit points.
    private const float ChainMetres = 9f;

    // Clear ground kept between two parts' footprint circles.
    private const float Gap = 0.6f;

    private const int Tries = 40;

    // The pen: a square this far each side of the middle, posts this far apart and this tall. Every part stands inside it.
    private const float PenHalf = 12.5f, PostStep = 2.5f, PostHeight = 1.3f;

    // The clearance a track's half width and verge want past the pen's corner reach.
    private const float TrackClear = 4f;

    // TUNE. The rings a straddling dump is searched along for one ground.
    private const float NudgeStep = 6f, NudgeReach = 72f;
    private const int NudgeBearings = 12;

    // Each battery takes an index in its own block past the dumps'.
    private const int BatteryBase = IndexBase + 500_000;

    private static readonly string[] Models = { "crate_stack", "crate", "tent_wall", "tent_bell" };

    // #464: the models built once off any world, for a world that built none of its own, one kit per model set. A
    // chapter's gamez is shared and read-only, so they stand in a gamez of their own, its builder set as the world's.
    private static readonly Dictionary<string, Kit?> OwnKits = new(StringComparer.Ordinal);

    /// <summary>Whether the world built every model a dump copies, which only a generated world with them does.</summary>
    internal static bool Buildable(GameZ gamez) => Models.All(m => GeneratedModels.TemplateOf(gamez, PartOf(gamez, m)) != null);

    /// <summary>A dump's parts drawn from <paramref name="seed"/>: each shared part, its middle (x, z) in the dump's frame
    /// in metres and its heading. The first is the counted stack at the middle. Each part is spaced by the footprint of
    /// the model <paramref name="model"/> builds it from, by default its own.</summary>
    internal static List<(string Model, float X, float Z, float Heading)> Layout(int seed, Func<string, string>? model = null)
    {
        var rng = new Random(seed);
        var parts = new List<(string Model, float X, float Z, float Heading)> { ("crate_stack", 0f, 0f, Square()) };
        float Square() => (rng.Next(4) * 90f) + ((float)rng.NextDouble() * 16f) - 8f;
        float Radius(string part) => GeneratedModels.FootingOf(model?.Invoke(part) ?? part)!.Reach;
        void Add(string model, bool squared)
        {
            for (int t = 0; t < Tries; t++)
            {
                float a = (float)rng.NextDouble() * MathF.Tau, r = ChainMetres * MathF.Sqrt((float)rng.NextDouble());
                float x = r * MathF.Cos(a), z = r * MathF.Sin(a);
                if (parts.Any(p => Near(p, x, z) < Radius(p.Model) + Radius(model) + Gap
                    || (p.Model == "crate_stack" && Near(p, x, z) > ChainMetres)))
                    continue;
                parts.Add((model, x, z, squared ? Square() : (float)rng.NextDouble() * 360f));
                return;
            }
        }

        // Stacks first, so every later part is held to each of them; a part with no room left is dropped.
        for (int k = rng.Next(1, 3); k > 0; k--)
            Add("crate_stack", true);
        for (int k = rng.Next(3); k > 0; k--)
            Add(rng.Next(2) == 0 ? "tent_wall" : "tent_bell", true);
        for (int k = rng.Next(2, 6); k > 0; k--)
            Add("crate", false);
        return parts;
    }

    /// <summary>Builds dump <paramref name="number"/> under <paramref name="holder"/>, already in the world, each part on
    /// <paramref name="ground"/> where it answers. Its layout is drawn from the number and the holder's position, so a
    /// sortie lays it the same each time. Returns the counted stack's pool, or null where a part did not build.</summary>
    internal static DestructibleRegistry.Instance? Build(Node3D holder, AnimRuntime world, SceneBuilder scene, GameZ gamez, IGroundProbe? ground, int number)
    {
        var at0 = holder.Position;
        int seed = unchecked((number * 7919) + ((int)MathF.Round(at0.X) * 104729) + ((int)MathF.Round(at0.Z) * 1299709));
        var layout = Layout(seed, m => PartOf(gamez, m));
        var parts = new List<(GeneratedModels.Placed, Node3D)>();
        var kit = KitFor(gamez, scene, Models.Select(m => PartOf(gamez, m)).ToArray());
        for (int k = 0; k < layout.Count; k++)
        {
            var (part, x, z, heading) = layout[k];
            string model = PartOf(gamez, part);
            if (kit?.Template(model) is not { } template
                || kit.Scene.BuildSubtree(template, collisionSkip: n => WorldParts.NoCollisionNode(kit.Gamez, n), applyActive: true) is not { } copy)
            {
                Log.Warn("core", $"career: no generated '{model}' to copy, the supply dump is not built");
                return null;
            }

            var at = holder.Transform * new Vector3(x, 0f, z);
            float y = ground?.Sample(at.X, at.Z) is { } sample ? sample.Height - holder.Position.Y : 0f;
            // Siblings need their own names, and Godot would rename a clash to an anonymous one.
            copy.Name = $"pm_{model}_dump{k}";
            copy.Transform = GeneratedModels.StandAt(model, new Vector3(x, y, z), heading);
            holder.AddChild(copy);
            parts.Add((new GeneratedModels.Placed(model, copy.Name, IndexBase + (number * IndexBlock) + k), copy));
        }

        int chapter = world.IndexSpawnedCopy(holder).Count;
        var models = GeneratedModels.Wire(world, holder, parts, gamez.Generated()?.Seed ?? 0);
        holder.AddChild(Fence(holder, ground, (int)((uint)seed % 4)));
        Log.Info("core", $"career: supply dump {number} of {parts.Count} generated model(s), {models?.Models.Count ?? 0} wired{(chapter > 0 ? Log.Format($", {chapter} chapter pool(s) on them") : "")}");
        return models?.Models.FirstOrDefault(m => m.Pool.Anchor == parts[0].Item2)?.Pool;
    }

    /// <summary>Builds the biome's flak battery <paramref name="model"/> as battery <paramref name="number"/> under
    /// <paramref name="holder"/>, already in the world, wired as a destructible. The chapter AA gun's definition matches
    /// its gun site's name, so the copy's names are indexed without registering that definition's pool. The battery dies by its own pool,
    /// whose death swap hides the gunner's site. Returns the copy and its pool, or null where it did not build.</summary>
    internal static (Node3D Copy, DestructibleRegistry.Instance? Pool)? Battery(Node3D holder, AnimRuntime world, SceneBuilder scene, GameZ gamez, string model, int number)
    {
        var kit = KitFor(gamez, scene, model);
        if (kit?.Template(model) is not { } template
            || kit.Scene.BuildSubtree(template, collisionSkip: n => WorldParts.NoCollisionNode(kit.Gamez, n), applyActive: true) is not { } copy)
        {
            Log.Warn("core", $"career: no generated '{model}' to copy, the flak battery is not built");
            return null;
        }

        copy.Name = $"pm_{model}_battery";
        copy.Transform = GeneratedModels.StandAt(model, Vector3.Zero, 0f);
        holder.AddChild(copy);
        world.IndexNames(holder);
        var models = GeneratedModels.Wire(world, holder, new[] { (new GeneratedModels.Placed(model, copy.Name, BatteryBase + number), (Node3D)copy) }, gamez.Generated()?.Seed ?? 0);
        Log.Info("core", $"career: flak battery {number} of generated '{model}', {models?.Models.Count ?? 0} wired");
        return (copy, models?.Models.FirstOrDefault()?.Pool);
    }

    /// <summary>A loose crate to hook (D31), a copy of the dump's crate model. It has no collider, so its carrier never strikes
    /// it, and no pool, so it is no target. Null where the model did not build.</summary>
    internal static Node3D? Crate(GameZ gamez, SceneBuilder scene)
    {
        var kit = KitFor(gamez, scene, PartOf(gamez, "crate"));
        if (kit?.Template("crate") is not { } template || kit.Scene.BuildSubtree(template, collisionSkip: _ => true, applyActive: true) is not { } copy)
        {
            Log.Warn("core", $"career: no generated 'crate' to copy, the loose crate is not placed");
            return null;
        }

        copy.Name = "career_hook_crate";
        return copy;
    }

    /// <summary>Moves each supply dump of <paramref name="placed"/> whose pen would straddle two grounds of
    /// <paramref name="g"/>: gravel and prairie, a field's edge, a track. It goes to the nearest spot on one ground that
    /// still fits the placer's rules, searched in fixed rings. A dump with no such spot nearby stays. Draws nothing.</summary>
    internal static List<PlacedTarget> Settle(IReadOnlyList<PlacedTarget> placed, GeneratedWorld.Grid g, IGroundProbe ground, CareerTunes tunes) =>
        Settle(placed, (x, z) => OneGround(g, new Vector2(x, z)), ground, tunes, NudgeReach);

    /// <summary>As the generated world's <see cref="Settle(IReadOnlyList{PlacedTarget}, GeneratedWorld.Grid, IGroundProbe, CareerTunes)"/>,
    /// a dump's pen <paramref name="clear"/> at its middle, searched out to <paramref name="reach"/> metres. A
    /// <paramref name="spaced"/> search sets a ring's bearings a ring step apart, so a far ring misses no spot between them.</summary>
    internal static List<PlacedTarget> Settle(IReadOnlyList<PlacedTarget> placed, Func<float, float, bool> clear, IGroundProbe ground, CareerTunes tunes, float reach, bool spaced = false)
    {
        var settled = placed.ToList();
        for (int k = 0; k < settled.Count; k++)
        {
            var p = settled[k];
            if (p.Prefab == "supply_dump" && !clear(p.Position.X, p.Position.Z) && Nearest(settled, k, p.Position, clear, ground, tunes, reach, spaced) is { } spot)
                settled[k] = p with { Position = spot };
        }
        return settled;
    }

    /// <summary>D31: each flak gun of <paramref name="drawn"/> takes the move <see cref="Settle"/> gave the nearest dump
    /// of its site, then the nearest spot there that fits. The generator stands a site's guns 200 m round its dumps, so
    /// a dump moved far keeps them about it. A gun with no spot keeps its drawn one.</summary>
    internal static List<PlacedTarget> Follow(IReadOnlyList<PlacedTarget> drawn, IReadOnlyList<PlacedTarget> settled, IGroundProbe ground, CareerTunes tunes)
    {
        var followed = settled.ToList();
        for (int k = 0; k < drawn.Count; k++)
        {
            var gun = drawn[k];
            int dump = Enumerable.Range(0, drawn.Count).Where(j => drawn[j].Prefab == "supply_dump" && drawn[j].Site == gun.Site)
                .OrderBy(j => new Vector2(drawn[j].Position.X - gun.Position.X, drawn[j].Position.Z - gun.Position.Z).Length()).DefaultIfEmpty(-1).First();
            if (gun.Prefab != MissionGenerator.FlakPrefab || dump < 0 || settled[dump].Position == drawn[dump].Position)
                continue;
            var to = gun.Position + settled[dump].Position - drawn[dump].Position;
            if (Nearest(followed, k, to, (_, _) => true, ground, tunes, NudgeReach, spaced: true) is { } spot)
                followed[k] = gun with { Position = spot };
        }
        return followed;
    }

    /// <summary>Whether a pen round <paramref name="at"/> stands on one ground of <paramref name="g"/>, with no track
    /// near. One ground means one ground kind, field kind, gravel and scour.</summary>
    internal static bool OneGround(GeneratedWorld.Grid g, Vector2 at)
    {
        if (GeneratedSettlements.TrackNear(g, at, PenReach + TrackClear))
            return false;
        var low = new Vector2(g.Centre.X - g.HalfExtent, g.Centre.Y - g.HalfExtent);
        (int, int, bool, bool) Key(Vector2 p)
        {
            int qx = (int)MathF.Floor((p.X - low.X) / GeneratedWorld.MeshMetres), qz = (int)MathF.Floor((p.Y - low.Y) / GeneratedWorld.MeshMetres);
            var field = g.FieldUnder(p.X, p.Y);
            return ((int)g.GroundAt(qx, qz), (int)field, g.GravelAt(qx, qz), g.ScouredAt(p.X, p.Y));
        }
        var key = Key(at);
        for (int i = 0; i < 16; i++)
        {
            var d = new Vector2(MathF.Sin(MathF.Tau * i / 16), MathF.Cos(MathF.Tau * i / 16));
            if (Key(at + (d * PenReach)) != key || Key(at + (d * PenReach * 0.5f)) != key)
                return false;
        }
        return true;
    }

    /// <summary><paramref name="models"/> built once off any world, in a gamez of their own, for <paramref name="what"/>'s
    /// log line. Null where a file is missing.</summary>
    internal static Kit? Own(IReadOnlyList<string> models, string what)
    {
        var gamez = new GameZ();
        var builder = new GeneratedModels.Builder(gamez);
        var roots = new Dictionary<string, GameZNode>(StringComparer.Ordinal);
        foreach (string model in models)
        {
            if (builder.Add(new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, model, Vector3.Zero, 0f, 0f), IndexBase - 1, (_, _) => 0f) is not { } root)
                return null;
            roots[model] = gamez.Nodes[root];
        }
        var textures = new TextureArchive(TextureSet.Empty);
        int loaded = GeneratedModels.AddTextures(textures, builder.Stems);
        Log.Info("core", $"career: {what} {models.Count} model(s) built off the world, {loaded} of {builder.Stems.Count} textures");
        return new Kit(gamez, new SceneBuilder(gamez, textures, fullbright: true, generateCollision: true, cullBackfaces: true), roots.GetValueOrDefault);
    }

    /// <summary>Where <paramref name="models"/> are copied from on <paramref name="gamez"/>: the world's own where it built every
    /// one, else our own set built once off the world (#464). Null where the files are missing.</summary>
    internal static Kit? KitFor(GameZ gamez, SceneBuilder scene, params string[] models)
    {
        if (models.All(m => GeneratedModels.TemplateOf(gamez, m) != null))
            return new Kit(gamez, scene, m => GeneratedModels.TemplateOf(gamez, m));
        string key = string.Join(",", models);
        return OwnKits.TryGetValue(key, out var kit) ? kit : OwnKits[key] = Own(models, string.Join(", ", models));
    }

    // The first spot in fixed rings round `from`, its middle first, that suits target k. It is clear, apart from every
    // other target and fits the placer's rules.
    private static Vector3? Nearest(List<PlacedTarget> settled, int k, Vector3 from, Func<float, float, bool> clear, IGroundProbe ground, CareerTunes tunes, float reach, bool spaced)
    {
        float footprint = GroundPlacer.Footprint(settled[k].Prefab, tunes);
        bool Apart(float x, float z) => settled.Where((o, j) => j != k).All(o =>
            new Vector2(o.Position.X - x, o.Position.Z - z).Length() >= footprint + GroundPlacer.Footprint(o.Prefab, tunes));
        for (float shift = 0f; shift <= reach; shift += NudgeStep)
        {
            int bearings = shift == 0f ? 1 : spaced ? Math.Max(NudgeBearings, (int)MathF.Ceiling(MathF.Tau * shift / NudgeStep)) : NudgeBearings;
            for (int i = 0; i < bearings; i++)
            {
                float x = from.X + (shift * MathF.Sin(MathF.Tau * i / bearings)), z = from.Z + (shift * MathF.Cos(MathF.Tau * i / bearings));
                if (clear(x, z) && Apart(x, z) && GroundPlacer.Fits(x, z, footprint, ground, tunes) is { } spot)
                    return spot;
            }
        }
        return null;
    }

    // The model a dump's shared part is built from on gamez: the generated biome's own (BiomeProfile.Sortie), else the part.
    private static string PartOf(GameZ gamez, string part) => gamez.Generated()?.Profile.Sortie.DumpPart(part) ?? part;

    // A post-and-rail pen round the dump, a square open on one side. Scenery only: no collision, no pool, so it takes no
    // part in the chain or the count. Its posts stand on the ground probe.
    private static MeshInstance3D Fence(Node3D holder, IGroundProbe? ground, int open)
    {
        float Y(float x, float z) =>
            ground?.Sample((holder.Transform * new Vector3(x, 0f, z)).X, (holder.Transform * new Vector3(x, 0f, z)).Z) is { } s ? s.Height - holder.Position.Y : 0f;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var corners = new[] { new Vector2(-PenHalf, -PenHalf), new Vector2(PenHalf, -PenHalf), new Vector2(PenHalf, PenHalf), new Vector2(-PenHalf, PenHalf) };
        int spans = (int)(2f * PenHalf / PostStep);
        for (int side = 0; side < 4; side++)
        {
            for (int i = 0; i < spans; i++)
            {
                var a = corners[side].Lerp(corners[(side + 1) % 4], (float)i / spans);
                var b = corners[side].Lerp(corners[(side + 1) % 4], (float)(i + 1) / spans);
                var pa = new Vector3(a.X, Y(a.X, a.Y), a.Y);
                var pb = new Vector3(b.X, Y(b.X, b.Y), b.Y);
                // The opening: two spans in the middle of one side, with no post between them.
                bool gap = side == open && (i == (spans / 2) - 1 || i == spans / 2);
                if (!(side == open && i == spans / 2))
                    GeneratedFences.Box(st, pa + new Vector3(0f, PostHeight / 2f, 0f), new Vector3(0.07f, 0f, 0f), new Vector3(0f, PostHeight / 2f, 0f), new Vector3(0f, 0f, 0.07f));
                if (!gap)
                    GeneratedFences.Rails(st, pa, pb);
            }
        }
        var material = new StandardMaterial3D
        {
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            Uv1Scale = new Vector3(0.5f, 0.5f, 1f),
        };
        if (PackedPictures.ReadPng($"{GeneratedModels.Folder}/wood_derelict.png.bin") is { } wood)
            material.AlbedoTexture = TextureUpload.Create(wood);
        else
            material.AlbedoColor = new Color(0.44f, 0.41f, 0.37f);
        st.SetMaterial(material);
        return new MeshInstance3D { Name = "dump_fence", Mesh = st.Commit() };
    }

    private static float Near((string Model, float X, float Z, float Heading) p, float x, float z) => MathF.Sqrt(((p.X - x) * (p.X - x)) + ((p.Z - z) * (p.Z - z)));

    /// <summary>Where our own models are copied from: a gamez, the builder drawing it and each model's root in it.</summary>
    internal sealed record Kit(GameZ Gamez, SceneBuilder Scene, Func<string, GameZNode?> Template);
}
