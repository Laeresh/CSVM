using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// Our own models from <c>data/plains_models</c> and the coal-town <c>data/appalachia_models</c> as destructible
/// gamez objects.
/// <see cref="Builder"/> appends each placed model's nodes at world build. A root holds a healthy group and an
/// inactive destroyed group, each solid through its hulls. After the bootstrap, <see cref="Wire"/> registers a
/// definition built in code on each root. This node throws the wreck's debris and passes blast damage to
/// neighbours on the fixed step.
/// Node contract: docs/tooling.md "Plains models"; definition: docs/formats/destructibles.md.
/// Module entry: docs/architecture/Mech3.md on src/Mech3/GeneratedModels.cs.
/// </summary>
public sealed partial class GeneratedModels : Node
{
    /// <summary>The node names the definition swaps; each carries the role word the death swap matches.</summary>
    public const string HealthyName = "pm_healthy", DestroyedName = "pm_destroyed";

    /// <summary>TUNE. Past this camera distance a model draws its far mesh, nearer its near one. The city models' near
    /// meshes hand over to their boxes between 400 and 600 m (VegetationModels.NearM, FarM); this switches in the middle.</summary>
    public const float LodMetres = 500f;

    /// <summary>The concrete elevator's painted names: <c>elevator_concrete</c> is the first, <c>elevator_concrete_2</c>
    /// on the others, each its own file with the same shape and wreck.</summary>
    public const int ElevatorNames = 4;

    /// <summary>The company house's paints: <c>company_house</c> is the first, <c>company_house_2</c> and on the others,
    /// each its own file sharing the first's wreck.</summary>
    public const int HouseNames = 3;

    // The texture stem prefix of the coal-town set, whose textures are JPEG with a normal map beside each.
    private const string AppalachiaStem = "ap_";

    // The empty node a death's burst is called at. It is never hidden, as a chapter wreck's dbase is shown.
    private const string SiteName = "pm_site";

    // A placed model's name ending in this is the derelict variant, standing from its own file.
    private const string DerelictSuffix = "_derelict";

    // The far meshes' node names, the standing model's and the wreck's.
    private const string FarName = "pm_far", WreckFarName = "pm_wreck_far";

    // A set piece's self-lit mesh, drawn at every distance.
    private const string UnlitName = "pm_unlit";

    // A gun's rig nodes: ai.zrd's MSG_TUR_AAA PARTS (traverse ring, gun, firepoint) and its default HEALTHY_NODE. The
    // last holds the rig, so the gunner dies as the standing model hides.
    private const string RigYaw = "turret", RigPitch = "gun", RigMuzzle = "firepoint", RigHealthy = "healthy";

    // TUNE. Seconds between a death and the blast it passes on, so a chain reads as a chain.
    private const float BlastDelay = 0.3f;

    private static readonly Dictionary<string, Dictionary<string, List<Part>>?> Files = new(StringComparer.Ordinal);

    // The original's standard stage pair and the mineshack's death burst (docs/formats/destructibles.md).
    private static readonly ModelEffects Building = new("sputter_black_smoke_obj", "sputter_fire_smoke_obj",
        new[] { "large_fireball", "great_balls_of_fire", "large_black_smokeball" });

    private static readonly ModelEffects Prop = Building with { Death = new[] { "small_fireball", "large_black_smokeball" } };

    // A set piece's landmark: no hit points, so it is never registered and always stands (decision 12).
    private static readonly Spec Landmark = new(0f, 0f, 0f, Building, true);

    // Hit points, blast and effects per model, the one place each names its effects. Hit points follow the
    // comparable chapter destructible's HEALTH (docs/formats/destructibles.md, "Generated models").
    private static readonly Dictionary<string, Spec> Specs = new(StringComparer.Ordinal)
    {
        ["crate"] = new(5f, 15f, 6f, Prop),
        ["crate_stack"] = new(10f, 20f, 12f, Prop),
        // The career's flak battery has a chapter AA gun's 30 hit points. Its rig repeats plains.py's FLAK_* pivots.
        ["flak_battery"] = new(30f, 0f, 0f, Prop, Gun: new Rig(new Vector3(0f, 1.3f, 0f), new Vector3(0f, 2.2f, 0f), new Vector3(0f, 2.2f, -4f))),
        ["tent_wall"] = new(15f, 0f, 0f, Prop),
        ["tent_bell"] = new(15f, 0f, 0f, Prop),
        ["windmill"] = new(12f, 0f, 0f, Building),
        ["grain_bin"] = new(20f, 15f, 10f, Building),
        ["house"] = new(60f, 0f, 0f, Building),
        ["town_house_a"] = new(60f, 0f, 0f, Building),
        ["town_house_b"] = new(60f, 0f, 0f, Building),
        ["store_a"] = new(60f, 0f, 0f, Building),
        ["store_b"] = new(60f, 0f, 0f, Building),
        ["store_c"] = new(60f, 0f, 0f, Building),
        ["barn"] = new(60f, 0f, 0f, Building),
        ["big_barn"] = new(60f, 0f, 0f, Building),
        ["elevator_timber"] = new(60f, 0f, 0f, Building),
        ["elevator_concrete"] = new(120f, 0f, 0f, Building),
        ["company_house"] = new(60f, 0f, 0f, Building, true),
        ["company_store"] = new(60f, 0f, 0f, Building, true),
        ["church"] = new(60f, 0f, 0f, Building, true),
        ["depot"] = new(60f, 0f, 0f, Building, true),
        ["water_tower"] = new(60f, 0f, 0f, Building, true),
        ["tipple"] = new(120f, 0f, 0f, Building, true),
        ["headframe"] = new(100f, 0f, 0f, Building, true),
        ["powerhouse"] = new(80f, 0f, 0f, Building, true, new Vector3(14.5f, 42f, 0f)),
        ["hopper_loaded"] = new(20f, 0f, 0f, Prop, true),
        ["hopper_empty"] = new(20f, 0f, 0f, Prop, true),
        ["boxcar"] = new(20f, 0f, 0f, Prop, true),
        ["caboose"] = new(20f, 0f, 0f, Prop, true),
        ["locomotive"] = new(40f, 20f, 15f, Building, true),
        // The set pieces' works, all TUNE; the landmarks they serve stand.
        ["hydro_powerhouse"] = new(150f, 0f, 0f, Building, true),
        ["transformer_yard"] = new(60f, 25f, 15f, Building, true),
        ["pylon"] = new(40f, 0f, 0f, Building, true),
        ["signal_box"] = new(40f, 0f, 0f, Building, true),
        ["tool_house"] = new(20f, 0f, 0f, Prop, true),
        ["vent_house"] = new(60f, 0f, 0f, Building, true, new Vector3(-3.2f, 16f, -5.4f)),
        ["tie_stack"] = new(15f, 0f, 0f, Prop, true),
        // The farms, lumber camps and hideouts (farms.py), all TUNE.
        ["farmhouse"] = new(60f, 0f, 0f, Building, true),
        ["bank_barn"] = new(80f, 0f, 0f, Building, true),
        ["springhouse"] = new(20f, 0f, 0f, Prop, true),
        ["corn_crib"] = new(15f, 0f, 0f, Prop, true),
        ["silo"] = new(30f, 0f, 0f, Building, true),
        ["chicken_house"] = new(15f, 0f, 0f, Prop, true),
        ["wagon_shed"] = new(20f, 0f, 0f, Prop, true),
        ["pump_trough"] = new(5f, 0f, 0f, Prop, true),
        ["fence_split"] = new(5f, 0f, 0f, Prop, true),
        ["fence_wire"] = new(5f, 0f, 0f, Prop, true),
        ["sawmill"] = new(60f, 0f, 0f, Building, true, new Vector3(19.6f, 15.7f, -0.4f)),
        ["log_deck"] = new(15f, 0f, 0f, Prop, true),
        ["lumber_stacks"] = new(15f, 0f, 0f, Prop, true),
        ["bunkhouse"] = new(40f, 0f, 0f, Building, true),
        ["cookhouse"] = new(40f, 0f, 0f, Building, true),
        ["camp_stable"] = new(20f, 0f, 0f, Building, true),
        ["log_loader"] = new(20f, 0f, 0f, Prop, true),
        ["log_car"] = new(20f, 0f, 0f, Prop, true),
        ["tipple_ruin"] = new(60f, 0f, 0f, Building, true),
        ["mine_portal"] = new(30f, 0f, 0f, Prop, true),
        ["still"] = new(15f, 12f, 10f, Prop, true),
        ["plane_shelter"] = new(40f, 0f, 0f, Building, true),
        ["fuel_dump"] = new(20f, 25f, 20f, Building, true),
        ["lookout"] = new(15f, 0f, 0f, Prop, true),
        ["radio_mast"] = new(20f, 0f, 0f, Prop, true),
        ["viaduct_bay"] = Landmark,
        ["viaduct_pier_4"] = Landmark,
        ["viaduct_pier_8"] = Landmark,
        ["viaduct_pier_12"] = Landmark,
        ["viaduct_pier_16"] = Landmark,
        ["viaduct_pier_20"] = Landmark,
        ["viaduct_pier_24"] = Landmark,
        ["viaduct_pier_28"] = Landmark,
        ["viaduct_pier_32"] = Landmark,
        ["viaduct_starling"] = Landmark,
        ["viaduct_abutment"] = Landmark,
        ["tunnel_portal"] = Landmark,
        ["tunnel_portal_small"] = Landmark,
        ["tunnel_lining"] = Landmark,
        ["tunnel_lining_small"] = Landmark,
        ["tunnel_lining_mouth"] = Landmark,
        ["tunnel_lining_mouth_small"] = Landmark,
        ["dam_block_10"] = Landmark,
        ["dam_block_20"] = Landmark,
        ["dam_block_30"] = Landmark,
        ["dam_block_40"] = Landmark,
        ["dam_block_50"] = Landmark,
        ["dam_spillway_30"] = Landmark,
        ["dam_spillway_40"] = Landmark,
        ["dam_spillway_50"] = Landmark,
        ["dam_abutment"] = Landmark,
        ["dam_intake"] = Landmark,
    };

    private readonly AnimRuntime _runtime;
    private readonly int _seed;
    private readonly List<Live> _live = new();
    private readonly Dictionary<DestructibleRegistry.Instance, Live> _byPool = new();
    private readonly List<(float Due, Live Source)> _blasts = new();
    private readonly List<Throw> _throws = new();
    private float _clock;

    private GeneratedModels(AnimRuntime runtime, int seed)
    {
        Name = "generated_models";
        _runtime = runtime;
        _seed = seed;
    }

    /// <summary>Where the model files and their textures are read from. The test assembly binds a folder off
    /// <c>res://</c>, which reads no model, since the glTF loader needs the engine.</summary>
    public static string Folder { get; internal set; } = "res://data/plains_models/models";

    /// <summary>Where the coal-town set's files and textures are read from, bound as <see cref="Folder"/> is.</summary>
    public static string AppalachiaFolder { get; internal set; } = "res://data/appalachia_models/models";

    /// <summary>Every model a world can place, intact and derelict, in a stable order.</summary>
    public static IReadOnlyList<string> Names { get; } = Specs.Keys
        .Concat(new[] { "barn", "grain_bin", "house", "windmill" }.Select(n => n + DerelictSuffix))
        .Concat(Enumerable.Range(2, ElevatorNames - 1).Select(k => $"elevator_concrete_{k}"))
        .Concat(Enumerable.Range(2, HouseNames - 1).Select(k => $"company_house_{k}"))
        .Append("farmhouse_2").ToArray();

    /// <summary>The models placed as several files about one point: each part and its (x, z) offset in metres. The parts
    /// share one frame, so each stands, burns and falls alone. The same offsets are in <c>appalachia.py</c>'s
    /// MINE and <c>farms.py</c>'s FARMSTEAD, CAMP and HIDEOUT. The hideout adds the Plains' tents and crates.</summary>
    public static IReadOnlyDictionary<string, (string Model, Vector2 Offset)[]> Complexes { get; } =
        new Dictionary<string, (string Model, Vector2 Offset)[]>(StringComparer.Ordinal)
        {
            ["mine"] = new[] { ("tipple", Vector2.Zero), ("headframe", new Vector2(-8f, -84f)), ("powerhouse", new Vector2(26f, -112f)) },
            ["farmstead"] = new[]
            {
                ("farmhouse", Vector2.Zero), ("bank_barn", new Vector2(-4f, -46f)), ("springhouse", new Vector2(15f, 7f)),
                ("pump_trough", new Vector2(9f, -11f)), ("silo", new Vector2(17f, -42f)), ("corn_crib", new Vector2(24f, -22f)),
                ("wagon_shed", new Vector2(-28f, -22f)), ("chicken_house", new Vector2(-22f, 4f)),
                ("fence_split", new Vector2(-14f, 22f)), ("fence_wire", new Vector2(14f, 22f)),
            },
            ["lumber_camp"] = new[]
            {
                ("sawmill", Vector2.Zero), ("log_deck", new Vector2(-34f, 2f)), ("log_loader", new Vector2(-34f, -14f)),
                ("log_car", new Vector2(-30f, -26f)), ("lumber_stacks", new Vector2(8f, 30f)), ("bunkhouse", new Vector2(-14f, 50f)),
                ("cookhouse", new Vector2(10f, 52f)), ("camp_stable", new Vector2(34f, 46f)),
            },
            ["hideout"] = new[]
            {
                ("tipple_ruin", Vector2.Zero), ("mine_portal", new Vector2(-6f, -42f)), ("still", new Vector2(-32f, 18f)),
                ("plane_shelter", new Vector2(46f, 38f)), ("fuel_dump", new Vector2(72f, 16f)), ("lookout", new Vector2(-26f, -16f)),
                ("radio_mast", new Vector2(16f, -24f)), ("tent_wall", new Vector2(-6f, 26f)), ("tent_bell", new Vector2(8f, 30f)),
                ("crate_stack", new Vector2(24f, 24f)), ("crate", new Vector2(28f, 20f)),
            },
        };

    /// <summary>Each model wired here, in registration order.</summary>
    public IReadOnlyList<Live> Models => _live;

    /// <summary>The effects a model calls: the two damage stages and the death burst, in call order.</summary>
    public static ModelEffects EffectsOf(string model) => Specs[BaseOf(model)].Effects;

    /// <summary>The folder <paramref name="model"/>'s file is read from.</summary>
    public static string FolderOf(string model) =>
        Specs.TryGetValue(BaseOf(model), out var spec) && spec.Appalachia ? AppalachiaFolder : Folder;

    /// <summary>The hit points a model is registered with.</summary>
    public static float HealthOf(string model) => Specs[BaseOf(model)].Health;

    /// <summary>Whether <paramref name="model"/> is a set piece's landmark, which has no hit points and is never
    /// registered as a destructible.</summary>
    public static bool Stands(string model) => Specs[BaseOf(model)].Health <= 0f;

    /// <summary>The point in <paramref name="model"/>'s frame a standing smoke effect rises from (the powerhouse stack's
    /// mouth, its file's <c>smoke0</c> node), or null.</summary>
    public static Vector3? SmokeOf(string model) => Specs[BaseOf(model)].Smoke;

    /// <summary>The intact model a placed name stands for: <c>barn_derelict</c> is a <c>barn</c>, and a numbered
    /// variant such as <c>elevator_concrete_2</c> is its <c>elevator_concrete</c>.</summary>
    public static string BaseOf(string model)
    {
        string m = model.EndsWith(DerelictSuffix, StringComparison.Ordinal) ? model[..^DerelictSuffix.Length] : model;
        int cut = m.LastIndexOf('_');
        return cut > 0 && int.TryParse(m.AsSpan(cut + 1), out _) && Specs.ContainsKey(m[..cut]) ? m[..cut] : m;
    }

    /// <summary>A row of <paramref name="names"/> standing side by side from <paramref name="at"/> along +x, each
    /// clear of the last by its footprint plus <paramref name="gap"/> metres, on <paramref name="ground"/>. A complex's
    /// name stands its parts at their offsets (<see cref="Complexes"/>). A set piece's name stands its assembly from
    /// <see cref="SetPieceKit.Assembly"/>, run along +x. <c>model@dx:dz</c> stands off the row, at the last entry's
    /// point plus (dx, dz).</summary>
    public static List<GeneratedWorld.PlacedObject> Row(IEnumerable<string> names, Vector2 at, float gap,
        Func<float, float, float> ground)
    {
        var row = new List<GeneratedWorld.PlacedObject>();
        float x = at.X;
        var last = at;
        foreach (string entry in names)
        {
            string name = entry.Split('@')[0];
            if (entry.Contains('@', StringComparison.Ordinal))
            {
                var d = entry[(name.Length + 1)..].Split(':');
                if (d.Length == 2 && float.TryParse(d[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float dx)
                    && float.TryParse(d[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float dz) && Specs.ContainsKey(BaseOf(name)))
                    row.Add(new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, name, new Vector3(last.X + dx, ground(last.X + dx, last.Y + dz), last.Y + dz), 0f, 8f));
                continue;
            }
            float start = x;
            if (SetPieceKit.Assembly(name, s => ground(start + s, at.Y)) is { } set)
            {
                foreach (var p in set.Pieces.Where(p => Specs.ContainsKey(BaseOf(p.Model))))
                {
                    float px = x + p.Along, pz = at.Y + p.Across;
                    row.Add(float.IsNaN(p.Y)
                        ? new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, p.Model, new Vector3(px, ground(px, pz), pz), p.Heading, 8f)
                        : new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, p.Model, new Vector3(px, set.Datum + p.Y, pz), p.Heading, 8f, Origin: true));
                }
                last = new Vector2(x, at.Y);
                x += set.Length + gap;
                continue;
            }
            var parts = (Complexes.TryGetValue(name, out var complex) ? complex : new[] { (Model: name, Offset: Vector2.Zero) })
                .Where(p => Specs.ContainsKey(BaseOf(p.Model)) && Footprint(p.Model) is not null)
                .Select(p => (p.Model, p.Offset, Box: Footprint(p.Model)!.Value)).ToList();
            if (parts.Count == 0)
                continue;
            x -= parts.Min(p => p.Offset.X + p.Box.Position.X);
            last = new Vector2(x, at.Y);
            foreach (var (model, offset, box) in parts)
            {
                float px = x + offset.X, pz = at.Y + offset.Y;
                float reach = Math.Max(Math.Max(-box.Position.X, box.End.X), Math.Max(-box.Position.Z, box.End.Z));
                row.Add(new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, model, new Vector3(px, ground(px, pz), pz), 0f, reach));
            }
            x += parts.Max(p => p.Offset.X + p.Box.End.X) + gap;
        }
        return row;
    }
    /// <summary>Registers a destructible on each placed root under <paramref name="root"/> and hides its hull meshes.
    /// Adds the node that steps them, or returns null when none is placed. Debris throws are drawn from
    /// <paramref name="seed"/> and each model's index, never the clock.</summary>
    public static GeneratedModels? Wire(AnimRuntime runtime, Node3D root, IReadOnlyList<Placed> placed, int seed)
    {
        // The name query also claims the root, which keeps the whole model out of the world merge.
        var anchored = placed.Select(p => (p, runtime.FindNodes(p.Root, root).FirstOrDefault())).ToList();
        foreach (var (p, _) in anchored.Where(a => a.Item2 == null))
            Log.Warn("world", $"generated model '{p.Root}' was not built, it stays scenery");
        return Wire(runtime, root, anchored.Where(a => a.Item2 != null).Select(a => (a.p, a.Item2!)).ToList(), seed, placed.Count);
    }

    /// <summary>Registers a destructible on each given root, built and indexed under <paramref name="root"/> after the
    /// bootstrap, as <see cref="Wire(AnimRuntime, Node3D, IReadOnlyList{Placed}, int)"/> does. One call's models pass
    /// their blasts among themselves only.</summary>
    public static GeneratedModels? Wire(AnimRuntime runtime, Node3D root, IReadOnlyList<(Placed Placed, Node3D Anchor)> placed, int seed) =>
        Wire(runtime, root, placed, seed, placed.Count);

    /// <summary>The template a placed model is copied from: the first root of <paramref name="model"/> a generated
    /// world built, or null where none stands.</summary>
    public static GameZNode? TemplateOf(GameZ gamez, string model) =>
        gamez.Generated?.Models.FirstOrDefault(p => p.Model == model) is { } p ? gamez.FindByName(p.Root) : null;

    /// <summary>The local transform standing <paramref name="model"/>'s footprint centre at <paramref name="at"/>
    /// facing <paramref name="heading"/> degrees, as a world build stands it on level ground.</summary>
    public static Transform3D StandAt(string model, Vector3 at, float heading) =>
        GeneratedWorld.Stand(Footprint(model) ?? new Aabb(), new GeneratedWorld.PlacedObject(SeamTiles.TileObject.ModelKind, model, at, heading, 0f), (_, _) => at.Y);

    /// <summary>Puts every texture <paramref name="stems"/> names into <paramref name="archive"/> under its gamez
    /// name; a missing file warns and draws the archive's fallback. A coal-town stem's baked atlas is JPEG and takes
    /// its <c>_n</c> normal map, which only the Enhanced world-lit arm draws.</summary>
    public static int AddTextures(TextureArchive archive, IEnumerable<string> stems)
    {
        int added = 0;
        foreach (string stem in stems)
        {
            bool ap = stem.StartsWith(AppalachiaStem, StringComparison.Ordinal);
            string path = ap ? $"{AppalachiaFolder}/{stem}.jpg.bin" : $"{Folder}/{stem}.png.bin";
            if ((ap ? ReadJpg(path) : GeneratedWorld.ReadPng(path)) is not { } image)
            {
                Log.Warn("world", $"generated models: no readable {path}");
                continue;
            }
            archive.AddGenerated(TextureOf(stem), TextureOf(stem), image, ap ? ReadJpg($"{AppalachiaFolder}/{stem}_n.jpg.bin") : null);
            added++;
        }
        return added;
    }

    /// <summary>Advances the debris throws and passes on every blast due by now. The fixed step calls it.</summary>
    public void Step(float dt)
    {
        _clock += dt;
        for (int i = _throws.Count - 1; i >= 0; i--)
        {
            var t = _throws[i];
            float s = Math.Clamp((_clock - t.Start) / t.Seconds, 0f, 1f);
            if (!IsInstanceValid(t.Node))
            {
                _throws.RemoveAt(i);
                continue;
            }
            var at = t.From.Lerp(t.Rest.Origin, s) + (Vector3.Up * t.Apex * 4f * s * (1f - s));
            t.Node.Transform = new Transform3D(t.Rest.Basis * new Basis(t.Axis, t.Turn * (1f - s)), at);
            if (s >= 1f)
                _throws.RemoveAt(i);
        }

        // A blast can kill a neighbour, whose own blast joins the list, so it is walked by index.
        for (int i = 0; i < _blasts.Count; i++)
        {
            if (_blasts[i].Due > _clock)
                continue;
            var source = _blasts[i].Source;
            _blasts.RemoveAt(i--);
            Blast(source);
        }
    }

    /// <summary>Steps with the world runtime off the session clock: per frame on a fixed or held clock.</summary>
    public override void _Process(double delta)
    {
        if (GameClock.Current is not { } clock || clock.AuthoredAnimationHeld
            || (clock.Mode == GameClock.RunMode.Realtime && !clock.Halted && !clock.SimHeld))
            return;
        for (int i = 0; i < clock.Steps; i++)
            Step(clock.Dt);
    }

    /// <summary>Steps with the world runtime on a realtime session's physics tick.</summary>
    public override void _PhysicsProcess(double delta)
    {
        if (GameClock.Current is { Mode: GameClock.RunMode.Realtime } clock && clock.PhysicsDt(delta) is > 0f and var dt)
            Step(dt);
    }

    /// <summary>Removes this node's sink from the runtime it registered on.</summary>
    public override void _ExitTree() => _runtime.DestructibleDamaged -= OnDamaged;

    /// <summary>A model's gun rig, or null for a model with no gun.</summary>
    internal static Rig? RigOf(string model) => Specs[BaseOf(model)].Gun;

    private static GeneratedModels? Wire(AnimRuntime runtime, Node3D root, IReadOnlyList<(Placed Placed, Node3D Anchor)> anchored, int seed, int asked)
    {
        if (anchored.Count == 0)
            return null;
        var models = new GeneratedModels(runtime, seed);
        var defs = new Dictionary<string, AnimDefinition>(StringComparer.Ordinal);
        foreach (var (p, anchor) in anchored)
        {
            HideHulls(anchor);
            Lod(anchor);
            var spec = Specs[BaseOf(p.Model)];
            if (spec.Health <= 0f)
                continue;
            if (!defs.TryGetValue(p.Model, out var def))
                defs[p.Model] = def = DefinitionFor(p.Model, spec, Footprint(p.Model)?.Size.Y ?? 4f);
            var pool = runtime.Destructibles.Register(def, anchor, spec.Health);
            var debris = new List<(Node3D Node, Transform3D Pose)>();
            if (anchor.FindChild(DestroyedName, recursive: false, owned: false) is Node3D destroyed)
            {
                foreach (var child in destroyed.GetChildren())
                {
                    if (child is Node3D piece && piece.Name.ToString().StartsWith("pm_debris", StringComparison.Ordinal))
                        debris.Add((piece, piece.Transform));
                }
            }

            var live = new Live(p, pool, spec, debris);
            models._live.Add(live);
            models._byPool[pool] = live;
        }

        runtime.DestructibleDamaged += models.OnDamaged;
        root.AddChild(models);
        Log.Info("world", $"generated models: {models._live.Count} of {asked} destructible, {defs.Count} definition(s) built in code");
        return models;
    }

    // A JPEG file as an image, or null where it is missing or unreadable.
    private static Image? ReadJpg(string path)
    {
        if (!FileAccess.FileExists(path))
            return null;
        var image = new Image();
        return image.LoadJpgFromBuffer(FileAccess.GetFileAsBytes(path)) == Error.Ok ? image : null;
    }

    // The gamez texture name of a model texture stem, prefixed so no chapter texture answers it.
    private static string TextureOf(string stem) => "pm_" + stem;

    // The standing model's box in its own frame, from its near mesh.
    private static Aabb? Footprint(string model)
    {
        if (Read(model) is not { } file || !file.TryGetValue("near0", out var near))
            return null;
        Aabb? box = null;
        foreach (var part in near)
        {
            foreach (var p in part.Points)
                box = box is { } b ? b.Expand(p) : new Aabb(p, Vector3.Zero);
        }
        return box;
    }

    // A model file's mesh nodes by name, read once. Each part is one surface with its material and triangles.
    // Triangles are wound outward the gamez way: (b - a) x (c - a) points along the vertex normals.
    private static Dictionary<string, List<Part>>? Read(string model)
    {
        if (Files.TryGetValue(model, out var cached))
            return cached;
        string folder = FolderOf(model), path = $"{folder}/{model}.glb.bin";
        Dictionary<string, List<Part>>? parts = null;
        if (!folder.StartsWith("res://", StringComparison.Ordinal))
            return Files[model] = null;
        var state = new GltfState();
        if (FileAccess.FileExists(path) && new GltfDocument().AppendFromBuffer(FileAccess.GetFileAsBytes(path), string.Empty, state) == Error.Ok)
        {
            parts = new Dictionary<string, List<Part>>(StringComparer.Ordinal);
            var meshes = state.GetMeshes();
            foreach (var node in state.GetNodes())
            {
                if (node.Mesh < 0 || node.Mesh >= meshes.Count || meshes[node.Mesh].Mesh is not { } importer)
                    continue;
                var list = new List<Part>();
                for (int s = 0; s < importer.GetSurfaceCount(); s++)
                    list.Add(PartOf(importer.GetSurfaceArrays(s), importer.GetSurfaceMaterial(s)?.ResourceName ?? string.Empty));
                parts[node.OriginalName] = list;
            }
        }
        else
        {
            Log.Warn("world", $"generated models: {path} is missing or not a glTF binary");
        }
        Files[model] = parts;
        return parts;
    }

    private static Part PartOf(Godot.Collections.Array arrays, string material)
    {
        var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var uvs = arrays[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.Nil
            ? new Vector2[points.Length] : arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        var index = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil
            ? Enumerable.Range(0, points.Length).ToArray() : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        for (int i = 0; i + 2 < index.Length; i += 3)
        {
            var (a, b, c) = (points[index[i]], points[index[i + 1]], points[index[i + 2]]);
            var n = normals.Length == points.Length ? normals[index[i]] + normals[index[i + 1]] + normals[index[i + 2]] : Vector3.Zero;
            if ((b - a).Cross(c - a).Dot(n) < 0f)
                (index[i + 1], index[i + 2]) = (index[i + 2], index[i + 1]);
        }
        string stem = material.Split('.')[0];
        return new Part(stem, material.EndsWith(".cutout", StringComparison.Ordinal), points,
            normals.Length == points.Length ? normals : new Vector3[points.Length], uvs, index);
    }

    // Each hull node draws its mesh while the world builds it, for its colliders; the mesh itself is hidden. Its
    // colliders follow the hull node's own visibility, not the mesh's (WorldCollision).
    private static void HideHulls(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mesh && node.Name.ToString().Contains("collision", StringComparison.Ordinal))
            {
                mesh.Visible = false;
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            HideHulls(child);
        }
    }

    // Each near mesh hides past LodMetres and each far one nearer, by Godot's visibility range on the drawn meshes.
    private static void Lod(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mesh)
            {
                string name = node.Name.ToString();
                if (name is FarName or WreckFarName)
                    mesh.VisibilityRangeBegin = LodMetres;
                else if (name is "pm_near" or "pm_wreck" or RigYaw or RigPitch || name.StartsWith("pm_debris", StringComparison.Ordinal))
                    mesh.VisibilityRangeEnd = LodMetres;
            }
            Lod(child);
        }
    }

    // The code-built definition. The reset state and the death swap name the two role groups. The damage stages call
    // the stage pair at 0.6 and 0.3 of the hit points, lowest first. The death calls its burst 0.1 s apart.
    private static AnimDefinition DefinitionFor(string model, Spec spec, float height)
    {
        var fx = spec.Effects;
        var mid = new Dictionary<string, object?> { ["x"] = 0f, ["y"] = height * 0.4f, ["z"] = 0f };
        var damage = new List<object?>
        {
            Event("If", new() { ["condition"] = new Dictionary<string, object?> { ["AnimHealth"] = spec.Health * 0.3f } }),
            Call(fx.Fire, HealthyName, mid),
            Event("Elseif", new() { ["condition"] = new Dictionary<string, object?> { ["AnimHealth"] = spec.Health * 0.6f } }),
            Call(fx.Smoke, HealthyName, mid),
            Event("Else", new()),
            Event("Endif", new()),
        };
        var death = new List<object?> { Active(HealthyName, false), Active(DestroyedName, true) };
        for (int i = 0; i < fx.Death.Count; i++)
            death.Add(Call(fx.Death[i], SiteName, mid, i == 0 ? 0f : 0.1f));
        var def = new Dictionary<string, object?>
        {
            ["name"] = "pm_" + model,
            ["anim_name"] = "pm_" + model,
            ["activation"] = "WeaponHit",
            ["health"] = spec.Health,
            ["local_nodes_only"] = true,
            ["reset_state"] = new Dictionary<string, object?> { ["events"] = new List<object?> { Active(HealthyName, true), Active(DestroyedName, false) } },
            // The extraction's layout: the damage record first in `sequences`, the array's last in `unknown_seq`.
            ["sequences"] = new List<object?>
            {
                new Dictionary<string, object?> { ["name"] = "DAMAGE_SEQUENCE", ["seq_state"] = "Initial", ["events"] = damage },
            },
            ["unknown_seq"] = new Dictionary<string, object?> { ["name"] = "destroy_" + model, ["seq_state"] = "Initial", ["events"] = death },
        };
        return AnimDefinition.Parse(new AnimData(def), "generated:" + model);
    }

    private static Dictionary<string, object?> Active(string node, bool state) =>
        Event("ObjectActiveState", new() { ["node"] = node, ["state"] = state });

    private static Dictionary<string, object?> Call(string name, string node, Dictionary<string, object?> at, float after = 0f) =>
        Event("CallAnimation", new()
        {
            ["name"] = name,
            ["parameters"] = new Dictionary<string, object?> { ["AtNode"] = new Dictionary<string, object?> { ["node"] = node, ["position"] = at } },
        }, after);

    private static Dictionary<string, object?> Event(string kind, Dictionary<string, object?> payload, float after = 0f) => new()
    {
        ["start"] = after > 0f ? new Dictionary<string, object?> { ["offset"] = "Event", ["time"] = after } : null,
        ["data"] = new Dictionary<string, object?> { [kind] = payload },
    };

    // A uniform draw in [0, 1) from the world seed, the model's index and a draw number, so a throw never reads the clock.
    private static float Unit(int seed, int index, int draw)
    {
        uint h = ((uint)seed * 0x9E3779B1u) ^ ((uint)index * 0x85EBCA77u) ^ ((uint)draw * 0xC2B2AE3Du);
        h ^= h >> 16;
        h *= 0x7FEB352Du;
        h ^= h >> 15;
        h *= 0x846CA68Bu;
        h ^= h >> 16;
        return (h >> 8) / 16777216f;
    }

    private void OnDamaged(DestructibleRegistry.Instance pool)
    {
        if (pool.Status != DestructibleRegistry.State.Destroyed || !_byPool.TryGetValue(pool, out var live) || live.Died)
            return;
        live.Died = true;
        float height = Footprint(live.Placed.Model)?.Size.Y ?? 4f;
        var from = new Vector3(0f, height * 0.6f, 0f);
        for (int i = 0; i < live.Debris.Count; i++)
        {
            var (node, rest) = live.Debris[i];
            int draw = i * 8;
            var axis = new Vector3(Unit(_seed, live.Placed.Index, draw) - 0.5f, Unit(_seed, live.Placed.Index, draw + 1) - 0.5f,
                Unit(_seed, live.Placed.Index, draw + 2) - 0.5f);
            _throws.Add(new Throw(node, rest, from, _clock, 1.2f + (1.2f * Unit(_seed, live.Placed.Index, draw + 3)),
                (height * 0.5f) + 4f + (6f * Unit(_seed, live.Placed.Index, draw + 4)),
                axis.LengthSquared() > 1e-6f ? axis.Normalized() : Vector3.Up, Mathf.Tau * (1f + (2f * Unit(_seed, live.Placed.Index, draw + 5)))));
            node.Transform = new Transform3D(rest.Basis, from);
        }
        if (live.Spec.BlastRadius > 0f && live.Spec.BlastDamage > 0f)
            _blasts.Add((_clock + BlastDelay, live));
    }

    // Full damage inside half the radius, falling to none at its edge, on every other standing model.
    private void Blast(Live source)
    {
        var at = source.Pool.Centre;
        foreach (var other in _live)
        {
            if (ReferenceEquals(other, source) || other.Pool.Status == DestructibleRegistry.State.Destroyed)
                continue;
            float d = other.Pool.Centre.DistanceTo(at), r = source.Spec.BlastRadius;
            if (d >= r)
                continue;
            float share = d <= r / 2f ? 1f : (r - d) / (r / 2f);
            _runtime.DamageAt(other.Pool.DamageNode, source.Spec.BlastDamage * share, source.Pool.LastShooter);
        }
    }

    /// <summary>A model's effect names, the one place each is written. Smoke plays at 0.6 of its hit points, fire
    /// at 0.3, and the death burst at zero.</summary>
    public sealed record ModelEffects(string Smoke, string Fire, IReadOnlyList<string> Death);

    /// <summary>One model a world placed: its name, the root node it was built as and its index among the world's
    /// objects, which seeds its throws.</summary>
    public sealed record Placed(string Model, string Root, int Index);

    /// <summary>One wired model: what was placed, its pool and its debris pieces at rest.</summary>
    public sealed class Live
    {
        internal Live(Placed placed, DestructibleRegistry.Instance pool, Spec spec, List<(Node3D Node, Transform3D Pose)> debris) =>
            (Placed, Pool, Spec, Debris) = (placed, pool, spec, debris);

        public Placed Placed { get; }

        public DestructibleRegistry.Instance Pool { get; }

        /// <summary>Each debris piece and the pose it comes to rest in.</summary>
        public IReadOnlyList<(Node3D Node, Transform3D Pose)> Debris { get; }

        internal Spec Spec { get; }

        internal bool Died { get; set; }
    }

    /// <summary>Appends placed models to one gamez. Materials and meshes are shared between placements.</summary>
    public sealed class Builder
    {
        private readonly GameZ _gamez;
        private readonly Dictionary<string, int> _materials = new(StringComparer.Ordinal);
        private readonly Dictionary<(string File, string Node, bool Twins), (int Mesh, Vector3 Centre)> _meshes = new();

        public Builder(GameZ gamez) => _gamez = gamez;

        /// <summary>Every model placed so far.</summary>
        public List<Placed> Placed { get; } = new();

        /// <summary>The texture stems the placed models draw, for <see cref="AddTextures"/>.</summary>
        public SortedSet<string> Stems { get; } = new(StringComparer.Ordinal);

        /// <summary>Appends <paramref name="o"/>'s model as a root node standing on <paramref name="ground"/> and
        /// returns its index, or null for a model with no file. <paramref name="index"/> names and seeds it.</summary>
        public int? Add(GeneratedWorld.PlacedObject o, int index, Func<float, float, float> ground)
        {
            string intact = BaseOf(o.Name);
            bool derelict = o.Name.EndsWith(DerelictSuffix, StringComparison.Ordinal);
            if (!Specs.ContainsKey(intact) || Read(o.Name) is not { } stand || Read(intact) is not { } wreck
                || Footprint(o.Name) is not { } box)
                return null;
            int healthy = Group(HealthyName, true,
                Node("pm_near", o.Name, stand, "near0", false, false),
                Node("pm_collision", o.Name, stand, "collision", false, true),
                Node(FarName, o.Name, stand, "far", false, false),
                Node(UnlitName, o.Name, stand, "unlit", false, false),
                Specs[intact].Gun is { } rig ? Gun(o.Name, stand, rig) : null);
            var destroyedChildren = new List<int?>
            {
                Node("pm_wreck", intact, wreck, "wreck_near0", derelict, false),
                Node("pm_wreck_collision", intact, wreck, "wreck_collision", derelict, true),
            };
            for (int i = 0; wreck.ContainsKey($"debris{i}"); i++)
                destroyedChildren.Add(Node($"pm_debris{i}", intact, wreck, $"debris{i}", derelict, false, recentre: true));
            destroyedChildren.Add(Node(WreckFarName, intact, wreck, "wreck_far", derelict, false));
            int destroyed = Group(DestroyedName, false, destroyedChildren.ToArray());
            int site = Group(SiteName, true);
            string name = $"pm_{o.Name}_{index}";
            var local = o.Origin ? new Transform3D(new Basis(Vector3.Up, -Mathf.DegToRad(o.Heading)), o.Position) : GeneratedWorld.Stand(box, o, ground);
            var root = new GameZNode { Kind = "Object3d", Name = name, Index = _gamez.Nodes.Count, Local = local };
            root.Children.AddRange(new[] { healthy, destroyed, site });
            _gamez.Nodes.Add(root);
            Placed.Add(new Placed(o.Name, name, index));
            return root.Index;
        }

        private int Group(string name, bool active, params int?[] children)
        {
            var node = new GameZNode { Kind = "Object3d", Name = name, Active = active, Index = _gamez.Nodes.Count, Local = Transform3D.Identity };
            node.Children.AddRange(children.Where(c => c != null).Select(c => c!.Value));
            _gamez.Nodes.Add(node);
            return node.Index;
        }

        // The healthy node holding a gun's traverse ring on its pivot, the gun on its trunnion and the muzzle, each
        // posed by the turret gunner. Null where the file has no ring or gun.
        private int? Gun(string file, Dictionary<string, List<Part>> parts, Rig rig)
        {
            if (Node(RigYaw, file, parts, RigYaw, false, false, at: rig.Yaw) is not { } yaw
                || Node(RigPitch, file, parts, RigPitch, false, false, at: rig.Pitch) is not { } pitch)
                return null;
            int muzzle = Group(RigMuzzle, true);
            _gamez.Nodes[muzzle].Local = new Transform3D(Basis.Identity, rig.Muzzle - rig.Pitch);
            _gamez.Nodes[pitch].Local = new Transform3D(Basis.Identity, rig.Pitch - rig.Yaw);
            _gamez.Nodes[pitch].Children.Add(muzzle);
            _gamez.Nodes[yaw].Children.Add(pitch);
            return Group(RigHealthy, true, yaw);
        }

        // One node drawing the parts of every file node whose name starts with prefix: a hull node merges its hulls.
        // A recentred node stands at its parts' middle, so a thrown piece turns about itself; one given `at` stands there.
        private int? Node(string name, string file, Dictionary<string, List<Part>> parts, string prefix, bool twins,
            bool solid, bool recentre = false, Vector3? at = null)
        {
            var key = (file, prefix, twins);
            if (!_meshes.TryGetValue(key, out var built))
            {
                var picked = parts.Where(kv => kv.Key == prefix || (kv.Key.StartsWith(prefix, StringComparison.Ordinal)
                    && kv.Key.Length > prefix.Length && char.IsDigit(kv.Key[prefix.Length])))
                    .SelectMany(kv => kv.Value).ToList();
                if (picked.Count == 0)
                    return null;
                var centre = at ?? (recentre ? picked.SelectMany(p => p.Points).Aggregate(Vector3.Zero, (s, p) => s + p) / picked.Sum(p => p.Points.Length) : Vector3.Zero);
                var mesh = MeshOf(picked, twins, centre);
                // A tunnel's bore is out of the sun: it draws self-lit at its baked shade (setpieces.py).
                mesh.Lighting = prefix != "unlit";
                _gamez.Meshes.Add(mesh);
                _meshes[key] = built = (_gamez.Meshes.Count - 1, centre);
            }
            var node = new GameZNode
            {
                Kind = "Object3d",
                Name = name,
                MeshIndex = built.Mesh,
                IntersectSurface = solid,
                Index = _gamez.Nodes.Count,
                Local = new Transform3D(Basis.Identity, built.Centre),
            };
            _gamez.Nodes.Add(node);
            return node.Index;
        }

        // A wreck of the derelict variant keeps its parent's paint: each material with a `_derelict` twin takes it,
        // `char` never does (docs/tooling.md "Plains models"). A hull takes the first drawn material, for its surface.
        private GameZMesh MeshOf(List<Part> parts, bool twins, Vector3 centre)
        {
            var mesh = new GameZMesh();
            string? fallback = null;
            foreach (var part in parts)
            {
                string stem = part.Material;
                if (stem == "collision")
                    stem = fallback ??= "wood";
                else if (twins && stem != "char" && FileAccess.FileExists($"{Folder}/{stem}{DerelictSuffix}.png.bin"))
                    stem += DerelictSuffix;
                int material = MaterialOf(stem);
                int first = mesh.Vertices.Count;
                foreach (var p in part.Points)
                    mesh.Vertices.Add(p - centre);
                mesh.Normals.AddRange(part.Normals);
                for (int i = 0; i + 2 < part.Triangles.Length; i += 3)
                {
                    var poly = new GameZPolygon { MaterialIndex = material, ShowBackface = part.Cutout, UvCoords = new List<Vector2>(3), NormalIndices = new List<int>(3) };
                    for (int k = 0; k < 3; k++)
                    {
                        int v = part.Triangles[i + k];
                        poly.VertexIndices.Add(first + v);
                        poly.NormalIndices.Add(first + v);
                        poly.UvCoords.Add(part.Uvs[v]);
                    }
                    mesh.Polygons.Add(poly);
                }
            }
            return mesh;
        }

        private int MaterialOf(string stem)
        {
            if (_materials.TryGetValue(stem, out int index))
                return index;
            _gamez.Materials.Add(new GameZMaterial { TextureName = TextureOf(stem) + ".tif" });
            Stems.Add(stem);
            return _materials[stem] = _gamez.Materials.Count - 1;
        }
    }

    /// <summary>A model's hit points, its death's blast radius and damage, its effects, its set, its smoke point
    /// (<see cref="SmokeOf"/>) and its gun's rig.</summary>
    internal sealed record Spec(float Health, float BlastRadius, float BlastDamage, ModelEffects Effects, bool Appalachia = false, Vector3? Smoke = null,
        Rig? Gun = null);

    /// <summary>A gun's pivots in the model's frame: the traverse ring's, the trunnion's and the muzzle's. The file's
    /// <c>turret</c> and <c>gun</c> meshes hang on the first two.</summary>
    internal sealed record Rig(Vector3 Yaw, Vector3 Pitch, Vector3 Muzzle);

    // One surface of a file node: its material stem, whether it is cut out, and its triangles.
    private sealed record Part(string Material, bool Cutout, Vector3[] Points, Vector3[] Normals, Vector2[] Uvs, int[] Triangles);

    private sealed record Throw(Node3D Node, Transform3D Rest, Vector3 From, float Start, float Seconds, float Apex, Vector3 Axis, float Turn);
}
