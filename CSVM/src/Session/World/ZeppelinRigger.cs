using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>
/// Turns a zeppelin class and its built model into what the zeppelin runtimes consume. That is the hull's record on a
/// borrowed route, its gun and flak turrets, engines and gas bags as damage pools, and its hooks. The model follows <c>cargo_hull.py</c>'s node
/// contract, and its part counts must match the class. Each part kind is one entry of <see cref="Kinds"/>.
/// </summary>
public static class ZeppelinRigger
{
    /// <summary>The model's strafe wires: one drawn part, solid through the <c>col_wire0..n</c> hulls <see cref="HullOf"/> gives it.</summary>
    public const string WiresPart = "wires";

    /// <summary>The model's one part that never moves: the gallery, the cars and the fittings along the whole hull.</summary>
    internal const string FixedPart = "near0";

    // The original's cannon_health hp, 200 on every one of its 144 entries.
    internal const float CannonHp = 200f;

    /// <summary>The original's four groans of bending metal.</summary>
    internal static readonly string[] MetalBends = { "snd_metalbend1", "snd_metalbend2", "snd_metalbend3", "snd_metalbend4" };

    // Past these ranges a hull draws its mid and its far stand-in.
    private const float MidRange = 4000f;
    private const float FarRange = 9000f;

    // The half-angle of the cone back into its mount a ball turret cannot fire through, on a hull baked with no part kit. TUNE.
    private const float BallCone = 40f;

    private const string Origin = "fx_origin";

    // The canvas shader's sag uniforms (Burning): the dip's depth, and the section's axis and ends in the mesh's frame.
    private const string SagParam = "csky_sag", SagAxisParam = "csky_sag_axis", SagShapeParam = "csky_sag_shape";

    // The longitudinal girders round the hull and the main frames along a section, zeppelin_kit.Hull's SIDES and its sixths.
    private const int Stringers = 36, FrameBays = 6;

    // The canvas sinks toward the axis between two longitudinal girders and two main frames, and holds still on both. Each
    // flat panel's normal leans toward the sunk middle by the slope the dip gives it, so the light shows the groove.
    private const string SagUniforms = "uniform float csky_sag = 0.0;\nuniform vec4 csky_sag_axis = vec4(0.0, 0.0, 0.0, 1.0);\nuniform vec2 csky_sag_shape = vec2(1.0, 1.0);\nuniform float csky_burn_from = 0.0;\n";
    private const string SagVertex = """
            if (csky_sag > 0.0) {
                vec2 csky_off = VERTEX.xy - csky_sag_axis.xy;
                float csky_round = 0.5 + 0.5 * cos(STRINGERS * atan(csky_off.y * csky_sag_shape.x, csky_off.x));
                float csky_along = abs(sin(3.14159265 * BAYS * clamp((VERTEX.z - csky_sag_axis.z) / (csky_sag_axis.w - csky_sag_axis.z), 0.0, 1.0)));
                VERTEX.xy -= csky_off * csky_sag * csky_round * csky_along;
                float csky_face = atan(NORMAL.y, NORMAL.x);
                vec2 csky_round_dir = vec2(-sin(csky_face), cos(csky_face));
                float csky_lean = -sign(sin(STRINGERS * csky_face)) * csky_sag * csky_along * STRINGERS / 3.14159265;
                NORMAL = normalize(NORMAL + vec3(csky_round_dir * csky_lean * length(NORMAL.xy), 0.0));
            }

        """;

    // A flak turret's nodes are a gun turret's under this prefix: flak_turret<n>, flak_gun<n>, flak_firepoint<n>.
    private const string FlakPrefix = "flak_";

    // Where a section's fire comes from (Kindle): 1 from the section on its bow side, -1 from its stern side, 0 from its own back.
    private const string BurnFromParam = "csky_burn_from";

    // How late a point P of the canvas, in the hull's frame, burns: 0 on the back, 1 on the belly, ragged along the hull. A fire
    // that spreads from the section beside it runs along this one too.
    private const string BurnAt = "(mix(clamp(0.5 - P.y / 90.0, 0.0, 1.0), 0.5 + csky_burn_from * (clamp((P.z - csky_sag_axis.z) / (csky_sag_axis.w - csky_sag_axis.z), 0.0, 1.0) - 0.5), 0.65 * abs(csky_burn_from)) * 0.8 + 0.15 + 0.06 * sin(P.z * 0.09) + 0.045 * sin(P.z * 0.23 + 1.3) + 0.02 * sin(P.z * 0.71 + P.x * 0.3) + 0.012 * sin(P.z * 1.9))";

    // How long a dead gas bag's canvas takes to burn off its frame.
    private const float BurnSeconds = 5f;

    // A burnt section's girders cool from a red heat over this long. The tint's alpha is the heat, and a red of HeatRed, which no
    // other tint reaches, tells the frame's shader to glow by it.
    private const float GlowSeconds = 14f;
    private const float HeatRed = 2f;

    // A borrowed route that authors no broadside keys lends a battery the original's multiplayer zeppelins' cadence and reach.
    private const float BatteryFireDelay = 10f;
    private const float BatteryFireRange = 3000f;

    // A propeller part deeper than this holds two propellers.
    private const float TandemDepth = 5f;

    // A hangar bay's launches: one plane at a time, 10 s apart, held below the original's lowest launch gate. TUNE.
    private const float BayIndPeriod = 2f;
    private const float BayWavePeriod = 8f;
    private const float BayMinAltitude = 100f;

    // A dead engine blows up again after this long. Its wreck then drops its nose this far (rad, m), to the last metal bend. TUNE.
    private const float SecondBlast = 5f, SagSeconds = 1.6f, SagRad = 0.16f, SagDrop = 0.4f;

    // The original's zeppelin sounds, by its sound ids (docs/formats/zeppelin-classes.md). An engine's death plays
    // zep_engine_boom's sounds twice, 5 s apart. A turret's plays a nose gun's two explosions, a gas bag's one of its
    // ignitions and its fire's loop.
    private const string EngineSound = "snd_zepengine", FireSound = "snd_fire1", Boom = "air_mixed_exp_sg";
    private static readonly string[] Ignitions = { "snd_gasbagexp1", "snd_gasbagexp2", "snd_gasbagexp3", "snd_gasbagexp4" };
    private static readonly (float At, string[] OneOf)[] EngineDeath = new[] { 0f, SecondBlast }
        .SelectMany(t => new[] { (t, new[] { Boom }), (t + 0.15f, new[] { Boom }), (t + 1f, MetalBends) }).ToArray();
    private static readonly (float At, string[] OneOf)[] TurretDeath = { (0.1f, new[] { Boom }), (0.35f, new[] { Boom }) };
    private static readonly (float At, string[] OneOf)[] BagDeath = { (0f, Ignitions) };

    // A gas bag's canvas at each damage stage: its dip between the girders, a share of its radius, and its shade. TUNE.
    private static readonly (float Depth, float Dark)[] Sags = { (0f, 0f), (0.05f, 0.18f), (0.1f, 0.35f) };

    private static readonly Regex EngineNode = new(@"^[lr]eng\d+$", RegexOptions.CultureInvariant);
    private static readonly Regex EnginePart = new(@"^([lr]eng\d+)_", RegexOptions.CultureInvariant);

    // What flies off an engine as it dies, <engine>_loose<n>: its propellers and the plates torn from its cowling.
    private static readonly Regex LoosePart = new(@"^[lr]eng\d+_loose\d+$", RegexOptions.CultureInvariant);

    // A hook's crane, crane_<kind><n>, whose arm crane_<kind><n>_arm carries its mark hookpoint_<kind><n>.
    private static readonly Regex HookPart = new(@"^crane_(trapeze|side|stern)(\d*)$", RegexOptions.CultureInvariant);
    private static readonly Regex HookArm = new(@"^(crane_(?:trapeze|side|stern)\d*)_arm$", RegexOptions.CultureInvariant);
    private static readonly Regex HookPoint = new(@"^hookpoint_((?:trapeze|side|stern)\d*)$", RegexOptions.CultureInvariant);

    // One entry per part kind: its top-level node, its count in the class, and its rigging. A rigging runs before the
    // hull's names are indexed and returns the pools' registration, which runs after.
    private static readonly (string Kind, Regex Node, Func<ZeppelinClass, int> Count, Func<ZeppelinClass, Node3D, List<string>, Action<AnimRuntime>> Rig)[] Kinds =
    {
        ("gun turret", new Regex(@"^turret\d+$", RegexOptions.CultureInvariant), c => c.Turrets.Count(t => t.Kind == "gun"), (c, h, t) => Turrets(c, h, t, string.Empty)),
        ("flak turret", new Regex(@"^flak_turret\d+$", RegexOptions.CultureInvariant), c => c.Turrets.Count(t => t.Kind == "flak"), (c, h, t) => Turrets(c, h, t, FlakPrefix)),
        ("engine", EngineNode, c => c.Engines, Engines),
        ("gas bag", new Regex(@"^envelope\d+$", RegexOptions.CultureInvariant), c => c.GasBags, GasBags),
        ("hook", HookPart, c => c.Hooks.Count, (_, _, _) => _ => { }),
        ("battery", new Regex(@"^[lr]battery\d+$", RegexOptions.CultureInvariant), c => 2 * c.BatteriesPerFlank, Batteries),
        ("hangar bay", new Regex(@"^hangar\d+$", RegexOptions.CultureInvariant), c => c.Hangars, Hangars),
    };

    private static ShaderMaterial? _weave;
    private static ShaderMaterial? _disc;

    /// <summary>Every sound a class hull plays, which a session prewarms: its hull is built after the sound archive closes.</summary>
    public static IReadOnlyList<string> SoundNames { get; } = new[] { EngineSound, FireSound, Boom, ZeppelinRuntime.FallSound, ZeppelinRuntime.SplashSound }.Concat(MetalBends).Concat(Ignitions).ToArray();

    /// <summary><paramref name="cls"/>'s hull on <paramref name="borrowed"/>'s route, pose and team. It has one gas bag a
    /// section, of which a majority must survive, and the class's engines, hit points, armor grade and broadside. It flies
    /// the class's motion, or the route's where the class says so.</summary>
    public static ZeppelinDef Record(ZeppelinClass cls, ZeppelinDef borrowed)
    {
        var bags = Enumerable.Range(0, cls.GasBags).Select(i => $"envelope{i}").ToArray();
        int guns = cls.BatteriesPerFlank * cls.BatteryGuns;

        // A flank's guns in battery order, each with its battery's one deploy action, whose retract plays it backward.
        ZeppelinCannon[] Flank(string side) => Enumerable.Range(0, guns)
            .Select(i => new ZeppelinCannon($"{side}broad{i + 1}", $"deploy_{side}battery{(i / cls.BatteryGuns) + 1}", $"deploy_{side}battery{(i / cls.BatteryGuns) + 1}")).ToArray();
        var record = borrowed with
        {
            Node = cls.Name,
            Healthy = bags.Select(b => new ZeppelinHealthyZone(b, "panels")).ToArray(),
            NumHealthyRequired = (cls.GasBags / 2) + 1,
            Gasbags = bags.Select(b => new ZeppelinGasbag(b, cls.BagHp, null)).ToArray(),
            Engines = cls.Engines % 2 == 0
                ? new[] { "l", "r" }.SelectMany(side => Enumerable.Range(1, cls.Engines / 2).Select(n => $"{side}eng{n}")).ToArray()
                : throw new InvalidDataException($"class {cls.Name}: {cls.Engines} engines do not pair port and starboard"),
            EngineHp = cls.EngineHp,
            Burns = true,
            LeftCannons = Flank("l"),
            RightCannons = Flank("r"),

            // shortcut: every cannon binds the middle gas bag. Bind each to its battery's section once a use reads the binding.
            CannonHealth = Flank("l").Concat(Flank("r")).Select(c => new ZeppelinCannonHealth
            {
                Cannon = c.Node,
                GunBackNode = "gunback",
                FrameNode = "frame",
                Gasbag = bags[bags.Length / 2],
                Hp = CannonHp,
                Stages = Array.Empty<(float, string)>(),
            }).ToArray(),
            CannonFireDelay = guns > 0 ? borrowed.CannonFireDelay ?? BatteryFireDelay : borrowed.CannonFireDelay,
            CannonFireRange = guns > 0 ? borrowed.CannonFireRange ?? BatteryFireRange : borrowed.CannonFireRange,
            CannonDamageFactor = guns > 0 ? cls.BatteryDamageFactor : 1f,
            ArmorGrade = cls.ArmorGrade,
        };
        return cls.RouteMotion ? record : record with
        {
            MaxSpeed = cls.MaxSpeed,
            MaxAccel = cls.MaxAccel,
            MaxRateYawDeg = cls.MaxRateYawDeg,
            MaxRatePitchDeg = cls.MaxRatePitchDeg,
        };
    }

    /// <summary>One plane generator per hangar bay of <paramref name="cls"/> on <paramref name="record"/>'s hull, on the
    /// original's generator runtime. Each launches through its bay's doors from its origin mark, at most
    /// <paramref name="maxActive"/> in the air. It stops once its bay is wrecked, and spends the reserve every bay shares.</summary>
    public static IReadOnlyList<EnemyGeneratorDef> Bays(ZeppelinClass cls, ZeppelinDef record, int maxActive) =>
        Enumerable.Range(0, cls.Hangars).Select(i => new EnemyGeneratorDef
        {
            Node = record.Node,
            Nets = new[] { record.Net },
            MaxActive = maxActive,
            WaveSize = 1,
            WavePeriod = BayWavePeriod,
            IndPeriod = BayIndPeriod,
            IsZeppelin = true,
            OpenAnim = $"open_hangar{i}",
            CloseAnim = $"open_hangar{i}",
            Origin = $"hangar{i}_origin",
            RotationDeg = new Vector3(-90f, 0f, 0f),
            MinAltitude = BayMinAltitude,
            HealthyNode = $"hangar{i}_healthy",
            SharesReserve = true,
        }).ToArray();

    /// <summary>Why a model of the top-level nodes <paramref name="model"/> does not fit <paramref name="cls"/>: the
    /// first part kind whose count differs, naming the class. Null where every count matches.</summary>
    public static string? Mismatch(ZeppelinClass cls, IEnumerable<string> model)
    {
        var names = model.ToList();
        return Kinds.Select(k => (k.Kind, Model: names.Count(k.Node.IsMatch), Class: k.Count(cls))).Where(k => k.Model != k.Class)
            .Select(k => $"class {cls.Name}: the model holds {k.Model} {k.Kind}(s), the class {k.Class}").FirstOrDefault();
    }

    /// <summary>Whether the model reader builds a part shown, or switched off for a later swap. A burnt part, a
    /// frame and debris are off.</summary>
    public static bool Shown(string part) =>
        !part.StartsWith("debris", StringComparison.Ordinal) && !part.StartsWith("frame", StringComparison.Ordinal) && !part.EndsWith("_wreck", StringComparison.Ordinal) && !LoosePart.IsMatch(part);

    /// <summary>The collision hull a part takes: hull i is gas bag i's section, so a hit on the canvas reaches that
    /// gas bag's pool. The wires take the <c>col_wire</c> run. An engine is solid as it is drawn, so its struts are.</summary>
    public static string? HullOf(string part) =>
        part.StartsWith("envelope", StringComparison.Ordinal) ? "collision" + part["envelope".Length..] : part == WiresPart ? "col_wire" : EngineNode.IsMatch(part) ? part : null;

    /// <summary>The part a node hangs under, so its pool's death swaps it or its motion carries it. An engine's propeller,
    /// wreck and hub hang under its nacelle, and a section's frame under its envelope. A crane's arm hangs under its
    /// crane, and a hook point under its crane's arm.</summary>
    public static string? ParentOf(string node) =>
        EnginePart.Match(node) is { Success: true } engine ? engine.Groups[1].Value
        : node.StartsWith("frame", StringComparison.Ordinal) ? "envelope" + node["frame".Length..]
        : HookArm.Match(node) is { Success: true } arm ? arm.Groups[1].Value
        : HookPoint.Match(node) is { Success: true } point ? $"crane_{point.Groups[1].Value}_arm" : null;

    /// <summary>Every hook of a built hull, shown or not, in order: its kind, its hook point, its kind's
    /// approach (<see cref="ZeppelinRules.Hooks"/>) and its crane. The crane's animation, of its name, swings it.</summary>
    public static IReadOnlyList<HullHook> Hooks(Node3D hull) => hull.GetChildren().OfType<Node3D>()
        .Select(crane => (Crane: crane, Name: BuiltNode.NameOf(crane), Match: HookPart.Match(BuiltNode.NameOf(crane))))
        .Where(c => c.Match.Success)
        .Select(c => c.Crane.FindChild($"hookpoint_{c.Match.Groups[1].Value}{c.Match.Groups[2].Value}", recursive: true, owned: false) is Node3D point
            ? new HullHook(c.Match.Groups[1].Value, point, ZeppelinCatalogue.Shipped.Rules.Hooks[c.Match.Groups[1].Value], c.Crane)
            : null)
        .OfType<HullHook>().ToList();

    /// <summary>The hull's drawn extent in its own frame, y up. Hidden parts are a destroyed state's or a story's pods.</summary>
    public static Aabb HullBox(Node3D host)
    {
        ArgumentNullException.ThrowIfNull(host);
        var to = host.GlobalTransform.AffineInverse();
        Aabb box = default;
        bool any = false;
        foreach (var mesh in host.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Where(m => m.Mesh != null && m.IsVisibleInTree()))
        {
            var local = to * mesh.GlobalTransform * BuiltNode.GameplayAabb(mesh);
            box = any ? box.Merge(local) : local;
            any = true;
        }

        return box;
    }

    /// <summary>Rigs <paramref name="hull"/>, built from <paramref name="cls"/>'s model, adds it under
    /// <paramref name="parent"/> and indexes its names, so the zeppelin runtime finds it. False, with a warning and
    /// nothing added, where the model's part counts do not match the class. Its turrets fire their mounts' weapons, or with
    /// <paramref name="chapterGuns"/> the chapter's AA gun.</summary>
    public static bool Rig(ZeppelinClass cls, Node3D hull, Node3D parent, AnimRuntime world, bool chapterGuns = false)
    {
        var names = hull.GetChildren().Select(n => n.Name.ToString()).ToList();
        if (Mismatch(cls, names) is { } refused)
        {
            Log.Warn("core", $"zeppelin: {refused}, the hull is not built");
            return false;
        }

        // Each kind's parts in order, port before starboard and 2 before 10; a hook's first crane carries no number.
        static string Stem(string name) => name.TrimEnd("0123456789".ToCharArray());
        static int Number(string name) => name.Length == Stem(name).Length ? 0 : int.Parse(name[Stem(name).Length..], System.Globalization.CultureInfo.InvariantCulture);
        var register = Kinds.Select(k => k.Rig(cls, hull, names.Where(n => k.Node.IsMatch(n)).OrderBy(Stem, StringComparer.Ordinal).ThenBy(Number).ToList())).ToList();
        Arm(cls, hull, chapterGuns);
        Ranged(hull);
        Woven(hull);
        Burning(hull);
        parent.AddChild(hull);
        world.IndexNames(hull);
        foreach (var pools in register)
            pools(world);
        return true;
    }

    /// <summary>Shows a class hull's gas bag <paramref name="bag"/> losing gas as its hit points fall, where its section has a
    /// canvas (<c>body</c>). Past 60 % and 30 % of its hit points lost its canvas dips between the girders and darkens; a sealed bag
    /// fills again. Driven by the hit points alone, so every peer shows the same. <paramref name="shown"/> keeps each bag's stage
    /// and its own canvas materials.</summary>
    public static void Sag(DestructibleRegistry.Instance bag, Dictionary<DestructibleRegistry.Instance, (int Stage, List<ShaderMaterial> Canvas)> shown)
    {
        int stage = bag.Health <= bag.MaxHealth * 0.3f ? 2 : bag.Health <= bag.MaxHealth * 0.6f ? 1 : 0;
        bool seen = shown.TryGetValue(bag, out var was);
        if (seen && was.Stage == stage)
            return;
        if (bag.DamageNode.FindChild("body", recursive: false, owned: false) is not Node3D body || bag.DamageNode.GetParent() is not Node3D hull)
        {
            shown[bag] = (stage, new List<ShaderMaterial>());
            return;
        }

        var meshes = body.FindChildren("*", nameof(MeshInstance3D), true, false).Append(body).OfType<MeshInstance3D>().Where(m => m.Mesh != null).ToList();
        var canvas = seen ? was.Canvas : OwnCanvas(bag.DamageNode, body, hull, meshes);
        var (depth, dark) = Sags[stage];
        foreach (var material in canvas)
            material.SetShaderParameter(SagParam, depth);
        foreach (var mesh in meshes)
            mesh.SetInstanceShaderParameter(ZeppelinWreck.TintName, new Color(0f, 0f, 0f, dark));
        shown[bag] = (stage, canvas);
    }

    /// <summary>Makes the fire that will take <paramref name="bag"/> run in from the section beside it. That is its bow side for
    /// <paramref name="from"/> 1 and its stern side for -1. <paramref name="shown"/> is <see cref="Sag"/>'s.</summary>
    public static void Kindle(DestructibleRegistry.Instance bag, Dictionary<DestructibleRegistry.Instance, (int Stage, List<ShaderMaterial> Canvas)> shown, float from)
    {
        Sag(bag, shown);
        foreach (var material in shown[bag].Canvas)
            material.SetShaderParameter(BurnFromParam, from);
    }

    /// <summary>Glows a burnt gas bag's bare girders, which cool over <see cref="GlowSeconds"/>. Call it every step for each
    /// bag; <paramref name="hot"/> keeps each burnt bag's seconds and its frame's meshes.</summary>
    public static void Cool(DestructibleRegistry.Instance bag, Dictionary<DestructibleRegistry.Instance, (float Seconds, List<MeshInstance3D> Frame)> hot, float dt)
    {
        if (bag.Status != DestructibleRegistry.State.Destroyed)
        {
            hot.Remove(bag);
            return;
        }

        if (!hot.TryGetValue(bag, out var was))
        {
            string name = bag.DamageNode.Name.ToString();
            var frame = name.StartsWith("envelope", StringComparison.Ordinal) ? Part(bag.DamageNode, "frame" + name["envelope".Length..]) : null;
            was = (0f, frame == null ? new List<MeshInstance3D>() : frame.FindChildren("*", nameof(MeshInstance3D), true, false).Append(frame).OfType<MeshInstance3D>().ToList());
        }

        if (was.Seconds > GlowSeconds)
            return;
        hot[bag] = (was.Seconds + dt, was.Frame);
        float left = 1f - Mathf.Clamp(was.Seconds / GlowSeconds, 0f, 1f);
        foreach (var mesh in was.Frame)
            mesh.SetInstanceShaderParameter(ZeppelinWreck.TintName, new Color(HeatRed, 0.5f, 0.1f, left * left));
    }

    /// <summary>Each section of <paramref name="hull"/> from bow to stern, with where it starts and ends along the hull. The
    /// ends are where two sections' frames meet.</summary>
    internal static List<(Node3D Section, float From, float To)> Sections(Node3D hull)
    {
        var frames = hull.GetChildren().OfType<Node3D>().Where(n => n.Name.ToString().StartsWith("envelope", StringComparison.Ordinal))
            .Select(n => (Section: n, Frame: n.FindChild("frame" + n.Name.ToString()["envelope".Length..], recursive: false, owned: false) as Node3D))
            .Where(f => f.Frame != null).Select(f => (f.Section, Box: Box(f.Frame!, hull))).OrderBy(f => f.Box.Position.Z).ToList();

        // A frame's girders stand 0.7 m either side of its main frames; a bow or stern section lacks its thinnest frames.
        var joints = frames.Zip(frames.Skip(1), (a, b) => (a.Box.End.Z + b.Box.Position.Z) / 2f).ToList();
        float length = joints.Count > 1 ? joints[1] - joints[0] : frames.Count > 0 ? frames.Max(f => f.Box.Size.Z) - 1.4f : 0f;
        return frames.Select((f, at) =>
        {
            float from = at > 0 ? joints[at - 1] : joints.Count > 0 ? joints[0] - length : f.Box.Position.Z + 0.7f;
            return (f.Section, from, at < joints.Count ? joints[at] : from + length);
        }).ToList();
    }

    /// <summary>What flies off a dead engine: each piece, its middle and its way out from the nacelle's axis in the hull's frame.
    /// A propeller is a piece far wider than it is deep, and its middle is its hub.</summary>
    internal static List<(Node3D Piece, Vector3 At, Vector3 Off, bool Propeller)> Loose(Node3D nacelle, Node3D hull)
    {
        if (nacelle.FindChild(nacelle.Name + "_hub", recursive: false, owned: false) is not Node3D mark)
            return new();
        var hub = Within(mark, hull).Origin;
        return nacelle.GetChildren().OfType<Node3D>().Where(n => LoosePart.IsMatch(BuiltNode.NameOf(n))).Select(piece =>
        {
            var box = Box(piece, hull);
            var at = box.GetCenter();
            if (box.Size.Z < 0.5f * MathF.Max(box.Size.X, box.Size.Y))
                return (piece, new Vector3(hub.X, hub.Y, at.Z), new Vector3(0f, 0f, at.Z > hub.Z - TandemDepth ? 1f : -1f), true);
            return (piece, at, new Vector3(at.X - hub.X, at.Y - hub.Y, 0f).Normalized(), false);
        }).ToList();
    }

    /// <summary>The box of <paramref name="part"/>'s meshes in <paramref name="hull"/>'s frame, hidden ones too. It must hold one.</summary>
    internal static Aabb Box(Node3D part, Node3D hull) => part.FindChildren("*", nameof(MeshInstance3D), true, false).Append(part).OfType<MeshInstance3D>().Where(m => m.Mesh != null)
        .Select(m => Within(m, hull) * m.Mesh.GetAabb()).Aggregate((a, b) => a.Merge(b));

    // One canvas's text with the burn in it, off the text the canvas wears. Null when that takes no fade.
    internal static string? BurningCode(string code)
    {
        string front = $$"""
                vec3 csky_burn_at = (inverse(MODEL_MATRIX) * INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
                float csky_front = {{BurnAt.Replace("P", "csky_burn_at", StringComparison.Ordinal)}} - (1.0 - 1.0{{ShaderText.OpacityTerm}}) * 1.15;
                if (csky_front < 0.0) {
                    discard;
                }
                float csky_lit = 1.0 - step(0.999, csky_opacity);
                float csky_glow = smoothstep(0.05, 0.0, csky_front) * csky_lit;
                ALBEDO = mix(ALBEDO * mix(1.0, smoothstep(0.0, 0.14, csky_front), csky_lit), vec3(1.0, 0.45, 0.08), csky_glow);
                EMISSION += vec3(3.0, 1.1, 0.15) * csky_glow;

            """;
        // The logo's shader fades by itself and keeps its own alpha; the canvas gains the fade and stays solid.
        bool sheer = code.Contains(ShaderText.OpacityTerm, StringComparison.Ordinal);
        string alpha = $"    ALPHA = col.a{ShaderText.OpacityTerm};\n";
        if ((sheer ? code : ShaderTwins.FadeCode(code)) is not { } fading || !fading.Contains(alpha, StringComparison.Ordinal))
            return null;
        string own = sheer ? "    ALPHA = col.a;\n" : string.Empty;
        // ⚠ The front discards, so a covered cutout takes it behind its edge (Utils.ShaderOrder).
        fading = fading.Contains(CutoutCoverage.Discard, StringComparison.Ordinal)
            ? fading.Replace(alpha, own, StringComparison.Ordinal).Replace(CutoutCoverage.Discard, front + CutoutCoverage.Discard, StringComparison.Ordinal)
            : fading.Replace(alpha, own + front, StringComparison.Ordinal);
        return Regex.Replace(fading, @"void vertex\(\) \{\r?\n",
            m => SagUniforms + m.Value + SagVertex.Replace("STRINGERS", $"{Stringers}.0", StringComparison.Ordinal).Replace("BAYS", $"{FrameBays}.0", StringComparison.Ordinal), RegexOptions.None, TimeSpan.FromSeconds(1));
    }

    // A bag's own copies of its canvas materials, so the dip shows on it alone: the built hulls of one class share their meshes.
    // Each copy holds the section's axis and ends in its mesh's frame. The ends are where the sections' frames meet.
    private static List<ShaderMaterial> OwnCanvas(Node3D section, Node3D body, Node3D hull, List<MeshInstance3D> meshes)
    {
        var own = new List<ShaderMaterial>();
        if (Sections(hull).Where(s => s.Section == section).Select(s => ((float From, float To)?)(s.From, s.To)).FirstOrDefault() is not (var z0, var z1))
            return own;
        var canvas = Box(body, hull);
        var axis = canvas.GetCenter();
        foreach (var mesh in meshes)
        {
            var local = Within(mesh, hull).AffineInverse();
            Vector3 front = local * new Vector3(axis.X, axis.Y, z0), back = local * new Vector3(axis.X, axis.Y, z1);
            for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(surface) is not ShaderMaterial { Shader.Code: var code } shared || !code.Contains(SagParam, StringComparison.Ordinal))
                    continue;
                var copy = (ShaderMaterial)shared.Duplicate();
                copy.SetShaderParameter(SagAxisParam, new Vector4(front.X, front.Y, front.Z, back.Z));
                copy.SetShaderParameter(SagShapeParam, new Vector2(canvas.Size.X / canvas.Size.Y, 1f));
                mesh.SetSurfaceOverrideMaterial(surface, copy);
                own.Add(copy);
            }

            // The weave burns off with the canvas under it.
            if (mesh.MaterialOverlay is ShaderMaterial weave)
            {
                var copy = (ShaderMaterial)weave.Duplicate();
                copy.SetShaderParameter(SagAxisParam, new Vector4(front.X, front.Y, front.Z, back.Z));
                mesh.MaterialOverlay = copy;
                own.Add(copy);
            }
        }

        return own;
    }

    private static Node3D? Part(Node3D hull, string name) => hull.FindChild(name, recursive: false, owned: false) as Node3D;

    private static Transform3D Within(Node3D node, Node3D hull) => node == hull ? Transform3D.Identity : Within(node.GetParent<Node3D>(), hull) * node.Transform;

    // A meshless node each pooled part's effects hang on, moved at registration to the part's first effect point.
    // A looping effect burns at its node, whatever offset its call names.
    private static void AddOrigin(Node3D part)
    {
        var origin = new Node3D { Name = Origin };
        origin.SetMeta(BuiltNode.NameMeta, Origin);
        part.AddChild(origin);
    }

    // A gun or flak turret i fires the weapon of the class's i-th turret of its kind, two barrels' worth on a double turret.
    // The site carries both for the gunner's build (TurretController.WeaponMeta); without them it fires the chapter's AA gun.
    // An engine turret's site names the nacelle it stands on: the first half of them stand on the port side's first engines.
    private static void Arm(ZeppelinClass cls, Node3D hull, bool chapterGuns)
    {
        foreach (var site in hull.GetChildren().OfType<Node3D>().Where(n => n.HasMeta("part")))
        {
            string part = site.GetMeta("part").AsString();
            var (mount, listed) = cls.Turrets.Select((t, n) => (t, n)).Where(m => m.t.Kind == (part.StartsWith(FlakPrefix, StringComparison.Ordinal) ? "flak" : "gun"))
                .ElementAt(int.Parse(part[(part.LastIndexOf("turret", StringComparison.Ordinal) + "turret".Length)..], System.Globalization.CultureInfo.InvariantCulture));
            site.SetMeta(TurretController.ArcMeta, Arc(mount, site.Position.X, GeneratedModels.ClearOf(cls.Name, part)));
            if (chapterGuns)
                continue;
            site.SetMeta(TurretController.WeaponMeta, mount.Weapon);
            site.SetMeta(TurretController.BarrelsMeta, mount.Barrels);
            if (mount.Place == "engine")
            {
                int seat = cls.Turrets.Take(listed).Count(t => t.Place == "engine"), side = (cls.Turrets.Count(t => t.Place == "engine") + 1) / 2;
                site.SetMeta(ZeppelinRuntime.EngineMeta, $"{(seat < side ? "l" : "r")}eng{(seat % side) + 1}");
            }
        }
    }

    // The arcs the original's zeppelin turrets take at the same places (docs/formats/turrets.md), in the site's frame.
    // MSG_TUR_LEFT and RIGHT stand on a flank, MSG_TUR_NOSE at either end, MSG_TUR_TOP on the spine. A gondola's site hangs
    // upside down, which turns the top's elevations into MSG_TUR_BELLY's. An engine's top turret stops short of its own
    // nacelle below and its propeller astern. A ball turret's site stands along its socket's axis, out of its mount, and
    // its sight line keeps it off the hull. A placed part's clear elevation (GeneratedModels.ClearOf) bounds every arc
    // from below, and a hull with no placed parts gives a ball BallCone.
    private static Vector4 Arc(ZeppelinTurret mount, float x, float? clear)
    {
        var arc = mount switch
        {
            // A side turret stands on the envelope, so its fire stays outside the plane square to its axis.
            { Ball: true, Place: "side" } => new(0f, 90f, 0f, 0f),
            { Ball: true } => new(BallCone - 90f, 90f, 0f, 0f),
            { Place: "engine" } => x > 0f ? new(-10f, 55f, -130f, 10f) : new(-10f, 55f, -10f, 130f),
            { Place: "outrigger" or "pod" or "boom" } => x > 0f ? new(-30f, 55f, -170f, 10f) : new(-30f, 55f, -10f, 170f),
            { Place: "side" } => x > 0f ? new(-30f, 55f, -180f, 0f) : new(-30f, 55f, 0f, 180f),
            { Place: "nose" or "tail" } => new(-22.5f, 85f, -90f, 90f),
            _ => new Vector4(-30f, 60f, 0f, 0f),
        };
        return clear is { } low ? arc with { X = mount is { Ball: true, Place: not "side" } ? low : Mathf.Max(arc.X, low) } : arc;
    }

    private static Action<AnimRuntime> Turrets(ZeppelinClass cls, Node3D hull, List<string> turrets, string prefix)
    {
        var sites = turrets.Select(t => GunSite(hull, prefix, t[(prefix + "turret").Length..])).OfType<Node3D>().ToList();
        return world =>
        {
            foreach (var site in sites)
            {
                string part = site.GetMeta("part").AsString();
                world.Destructibles.Register(
                    GeneratedModels.PartDefinition(part, cls.TurretHp, new[] { Vector3.Zero }, new[] { "healthy" }, new[] { part + "_wreck" }, sounds: TurretDeath), site, cls.TurretHp);
            }
        };
    }

    // Turret i as a gun site the chapter's AA gunner binds (GeneratedModels.GunSite's shape): aagun > healthy >
    // turret > gun > firepoint. A site's up runs from its traverse pivot to its trunnions: a ventral turret's hangs
    // upside down and a ball's stands out of its socket. A site faces where its barrels point at rest.
    private static Node3D? GunSite(Node3D hull, string prefix, string i)
    {
        if (Part(hull, $"{prefix}turret{i}") is not { } cupola || Part(hull, $"{prefix}gun{i}") is not { } guns || Part(hull, $"{prefix}turret{i}_at") is not { } yaw
            || Part(hull, $"{prefix}gun{i}_at") is not { } pitch || Part(hull, $"{prefix}firepoint{i}") is not { } muzzle)
            return null;

        var up = (pitch.Position - yaw.Position).Normalized();
        var aim = muzzle.Position - pitch.Position;
        var back = -(aim - (up * aim.Dot(up))).Normalized();
        var facing = new Basis(up.Cross(back), up, back);
        Node3D Under(Node3D parent, string name, Vector3 at)
        {
            var node = new Node3D { Name = name, Position = facing.Inverse() * at };
            node.SetMeta(BuiltNode.NameMeta, name);
            parent.AddChild(node);
            return node;
        }

        // The meshes are drawn in the hull's frame, so each is set back by its moving node's rest pose.
        void Draw(Node3D mesh, Node3D under, Vector3 pivot)
        {
            hull.RemoveChild(mesh);
            under.AddChild(mesh);
            mesh.Transform = new Transform3D(facing, pivot).AffineInverse();
        }

        var site = new Node3D { Name = "aagun", Transform = new Transform3D(facing, yaw.Position) };
        site.SetMeta("part", $"{prefix}turret{i}");
        site.SetMeta(BuiltNode.NameMeta, "aagun");
        hull.AddChild(site, forceReadableName: true);
        var turret = Under(Under(site, "healthy", Vector3.Zero), "turret", Vector3.Zero);
        var gun = Under(turret, "gun", pitch.Position - yaw.Position);
        Under(gun, "firepoint", muzzle.Position - pitch.Position);
        Draw(cupola, turret, yaw.Position);
        Draw(guns, gun, pitch.Position);

        // The burnt cupola a dead turret leaves, under the site so its pool's death shows it.
        if (Part(hull, $"{prefix}turret{i}_wreck") is { } wreck)
        {
            hull.RemoveChild(wreck);
            site.AddChild(wreck);
            wreck.Transform = site.Transform.AffineInverse();
        }

        return site;
    }

    private static Action<AnimRuntime> Engines(ZeppelinClass cls, Node3D hull, List<string> engines)
    {
        foreach (string engine in engines)
            AddOrigin(Part(hull, engine)!);
        return world =>
        {
            foreach (string engine in engines)
            {
                var nacelle = Part(hull, engine)!;
                var hub = (nacelle.FindChild(engine + "_hub", recursive: false, owned: false) as Node3D)?.Position ?? Vector3.Zero;

                // Shots go to the middle of the nacelle's solid body, and its fires burn there, level with the plates the blast tears off. Its drawn box takes in the pylon, and the hub is its tip.
                var mid = hub;
                if (nacelle.FindChild("pm_collision_col_" + engine, recursive: true, owned: false)?.GetChildren().OfType<MeshInstance3D>().FirstOrDefault() is { Mesh: not null } solid)
                    mid = (Within(solid, nacelle) * solid.Mesh.GetAabb()).GetCenter();
                if (nacelle.FindChild(Origin, recursive: false, owned: false) is Node3D seat)
                    seat.Position = Loose(nacelle, hull).Where(l => !l.Propeller).Select(l => (Within(nacelle, hull).AffineInverse() * l.At).Z).ToList() is { Count: > 0 } torn ? mid with { Z = torn.Average() } : mid;
                world.Destructibles.Register(
                    GeneratedModels.PartDefinition(engine, cls.EngineHp, new[] { Vector3.Zero }, new[] { "body", engine + "_prop" }, new[] { engine + "_pod_wreck", engine + "_wreck" }, origin: Origin, sounds: EngineDeath,
                        again: SecondBlast, sag: nacelle.FindChild(engine + "_pod_wreck", recursive: false, owned: false) is Node3D wreck ? (wreck.Transform, Sagged(mid) * wreck.Transform, SagSeconds) : null),
                    nacelle, cls.EngineHp).CentreOn(mid);
                if (nacelle.FindChild(engine + "_prop", recursive: false, owned: false) is not Node3D prop)
                    continue;
                Spin(prop, hub);

                // The engine drones on its propeller, so the death that hides the propeller silences it.
                if (world.Sounds is { } sounds && sounds.Create(EngineSound) is { } drone)
                {
                    sounds.Attach(drone, prop, hub);
                    sounds.SetActive(drone, true);
                }
            }
        };
    }

    // A torn nacelle's sag, nose down about its middle, where its struts and the walkway to a turret beside it hold it.
    private static Transform3D Sagged(Vector3 mid)
    {
        var turn = new Basis(Vector3.Right, -SagRad);
        return new Transform3D(turn, mid - (turn * mid) + (Vector3.Down * SagDrop));
    }

    // Each gun of a battery is a cannon pool on the gun's node, where the record's cannon_health finds it. A dead gun
    // vanishes from its port.
    private static Action<AnimRuntime> Batteries(ZeppelinClass cls, Node3D hull, List<string> batteries)
    {
        var guns = batteries.SelectMany(b => Enumerable.Range(1, cls.BatteryGuns).Select(k => $"{b[0]}broad{((int.Parse(b["lbattery".Length..], System.Globalization.CultureInfo.InvariantCulture) - 1) * cls.BatteryGuns) + k}"))
            .Select(g => Part(hull, g)).OfType<Node3D>().ToList();
        return world =>
        {
            foreach (var gun in guns)
            {
                string name = gun.Name.ToString();
                world.Destructibles.Register(GeneratedModels.PartDefinition(name, CannonHp, new[] { Vector3.Zero }, new[] { "skin" }, Array.Empty<string>()), gun, CannonHp);
            }
        };
    }

    // A hangar bay is a pool at the class's engine hit points. Its casing and hull go under <bay>_healthy, whose death
    // shows the burnt casing and names the bay to its generator (Bays). The doors stay where their action finds them.
    private static Action<AnimRuntime> Hangars(ZeppelinClass cls, Node3D hull, List<string> bays)
    {
        foreach (string bay in bays)
        {
            var part = Part(hull, bay)!;
            var healthy = new Node3D { Name = bay + "_healthy" };
            healthy.SetMeta(BuiltNode.NameMeta, bay + "_healthy");
            foreach (var child in part.GetChildren())
            {
                part.RemoveChild(child);
                healthy.AddChild(child);
            }

            part.AddChild(healthy);
            if (Part(hull, bay + "_wreck") is { } wreck)
            {
                hull.RemoveChild(wreck);
                part.AddChild(wreck);
                wreck.Transform = part.Transform.AffineInverse() * wreck.Transform;
            }
        }

        return world =>
        {
            foreach (string bay in bays)
            {
                world.Destructibles.Register(GeneratedModels.PartDefinition(bay, cls.EngineHp, new[] { Vector3.Zero }, new[] { bay + "_healthy" }, new[] { bay + "_wreck" }, smokes: false), Part(hull, bay)!, cls.EngineHp);
            }
        };
    }

    // A dead gas bag burns its section's canvas off the frame: fire along its back and both flanks.
    // The fires sit on the section's frame at the cargo hull's proportions.
    private static Action<AnimRuntime> GasBags(ZeppelinClass cls, Node3D hull, List<string> bags)
    {
        // A logo painted on the canvas burns off with the section it stands on.
        var logos = hull.GetChildren().OfType<Node3D>().Where(p => p.Visible && p.Name.ToString() is "logo_l" or "logo_r").ToLookup(p =>
        {
            float along = Box(p, hull).GetCenter().Z;
            return bags.MinBy(b => Mathf.Abs(Box(Part(hull, b)!, hull).GetCenter().Z - along))!;
        });
        foreach (string bag in bags)
        {
            var section = Part(hull, bag)!;
            AddOrigin(section);
            var body = Part(section, "body");
            foreach (var logo in body == null ? Enumerable.Empty<Node3D>() : logos[bag])
            {
                var within = Within(body!, hull).AffineInverse() * logo.Transform;
                hull.RemoveChild(logo);
                body!.AddChild(logo);
                logo.Transform = within;
            }
        }

        return world =>
        {
            foreach (string bag in bags)
            {
                var section = Part(hull, bag)!;
                string frame = "frame" + bag["envelope".Length..];
                var drawn = (section.FindChild(frame, recursive: false, owned: false) as Node3D ?? section).FindChildren("*", nameof(MeshInstance3D), true, false)
                    .Append(section.FindChild(frame, recursive: false, owned: false)).OfType<MeshInstance3D>().Where(m => m.Mesh != null)
                    .Select(m => Within(m, hull) * m.Mesh.GetAabb()).Aggregate((a, b) => a.Merge(b));
                var c = drawn.GetCenter();
                float reach = drawn.Size.Z * 0.3f, top = drawn.End.Y, beam = drawn.Size.X * 0.5f;
                var fires = new[] { new Vector3(c.X, top * 0.7f, c.Z), new Vector3(c.X + (beam * 0.78f), top * 0.08f, c.Z - reach), new Vector3(c.X - (beam * 0.78f), top * 0.08f, c.Z + reach) };
                if (section.FindChild(Origin, recursive: false, owned: false) is Node3D seat)
                    seat.Position = fires[0];
                world.Destructibles.Register(
                    GeneratedModels.PartDefinition(bag, cls.BagHp, fires.Select(f => f - fires[0]).ToArray(), new[] { "body" }, new[] { frame }, BurnSeconds, Origin, BagDeath, FireSound, smokes: false), section, cls.BagHp);
            }
        };
    }

    // Far off the hull draws its stand-ins: mid past MidRange, far past FarRange. They show no damage. They hold no tail, so the
    // fins stay drawn.
    private static void Ranged(Node3D hull)
    {
        // Godot ranges a mesh from its own box's middle. Every mesh takes the hull's box, so the whole hull switches at once.
        // A turret keeps its own box, since the hull's would swing with it as it turns.
        var meshes = hull.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Where(m => m.Mesh != null).ToList();
        var whole = meshes.Select(m => Within(m, hull) * m.Mesh.GetAabb()).Aggregate((a, b) => a.Merge(b));
        foreach (var mesh in meshes)
        {
            string top = hull.GetPathTo(mesh).GetName(0);
            if (!top.StartsWith("aagun", StringComparison.Ordinal))
                mesh.CustomAabb = Within(mesh, hull).AffineInverse() * whole;
            (mesh.VisibilityRangeBegin, mesh.VisibilityRangeEnd) = top == "far" ? (FarRange, 0f) : top is "mid" or "mid_deck" ? (MidRange, FarRange) : (top.StartsWith("fins", StringComparison.Ordinal) || top.StartsWith("logo_fin", StringComparison.Ordinal)) ? (0f, 0f) : (0f, MidRange);
        }
    }

    // A woven canvas drawn over the envelope and the tails near the camera, where the atlas alone is about 6 texels a metre.
    private static void Woven(Node3D hull)
    {
        _weave ??= new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mul, unshaded, depth_draw_never, shadows_disabled;
                    instance uniform float csky_opacity = 1.0;
                    uniform vec4 csky_sag_axis = vec4(0.0, 0.0, 0.0, 1.0);
                    uniform float csky_burn_from = 0.0;
                    varying vec3 at;
                    void vertex() {
                        at = VERTEX;
                    }
                    void fragment() {
                        if (BURN - (1.0 - csky_opacity) * 1.15 < 0.0) {
                            discard;
                        }
                        float threads = sin(at.z * 26.0) * sin((at.x + at.y) * 26.0);
                        float near = smoothstep(140.0, 15.0, -VERTEX.z);
                        ALBEDO = vec3(1.0 - 0.14 * near * (0.5 + 0.5 * threads));
                    }
                    """.Replace("BURN", BurnAt.Replace("P", "at", StringComparison.Ordinal), StringComparison.Ordinal),
            },
        };
        foreach (var part in hull.GetChildren().Where(p => p.Name.ToString() is var name && (name.StartsWith("fins", StringComparison.Ordinal) || name.StartsWith("envelope", StringComparison.Ordinal))))
        {
            var canvas = part.FindChild("body", recursive: false, owned: false) ?? part;
            foreach (var mesh in canvas.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Append(canvas as MeshInstance3D).OfType<MeshInstance3D>())
                mesh.MaterialOverlay = _weave;
        }
    }

    // A dying section's canvas burns from its back down to its belly behind a glowing edge, in place of an even fade.
    // The fade's opacity drives the front. The shader keeps ShaderText.OpacityTerm, which marks it as fading by itself.
    // shortcut: the shader keeps the graphics mode it was built in. Remake it on a mode switch if the canvas then looks wrong.
    private static void Burning(Node3D hull)
    {
        foreach (var section in hull.GetChildren().Where(p => p.Name.ToString().StartsWith("envelope", StringComparison.Ordinal)))
        {
            Heated(section.FindChild("frame" + section.Name.ToString()["envelope".Length..], recursive: false, owned: false));
            var body = section.FindChild("body", recursive: false, owned: false);
            foreach (var mesh in body?.FindChildren("*", nameof(MeshInstance3D), true, false).Append(body).OfType<MeshInstance3D>().Where(m => m.Mesh != null) ?? Enumerable.Empty<MeshInstance3D>())
            {
                for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
                {
                    if (mesh.Mesh.SurfaceGetMaterial(surface) is not ShaderMaterial { Shader: { } shader } canvas
                        || shader.Code.Contains("csky_front", StringComparison.Ordinal))
                        continue;

                    if (BurningCode(shader.Code) is not { } code)
                        continue;
                    var burning = (ShaderMaterial)canvas.Duplicate();
                    burning.Shader = ShaderTwins.Pooled(code, "zeppelin-canvas");
                    mesh.Mesh.SurfaceSetMaterial(surface, burning);
                }
            }
        }
    }

    // A burnt section's girders glow by the heat Cool tints them with.
    private static void Heated(Node? frame)
    {
        foreach (var mesh in frame?.FindChildren("*", nameof(MeshInstance3D), true, false).Append(frame).OfType<MeshInstance3D>().Where(m => m.Mesh != null) ?? Enumerable.Empty<MeshInstance3D>())
        {
            for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(surface) is not ShaderMaterial { Shader.Code: var code } iron || !code.Contains(ShaderText.TintLine, StringComparison.Ordinal) || code.Contains("csky_heat", StringComparison.Ordinal))
                    continue;
                var glowing = (ShaderMaterial)iron.Duplicate();
                glowing.Shader = ShaderTwins.Pooled(
                    code.Replace(ShaderText.TintLine, "    float csky_heat = csky_tint.r > 1.5 ? csky_tint.a : 0.0;\n    if (csky_heat == 0.0) {\n    " + ShaderText.TintLine + "\n    }\n    ALBEDO = mix(ALBEDO, vec3(1.0, 0.4, 0.08), csky_heat);\n    EMISSION += vec3(1.1, 0.24, 0.03) * csky_heat;", StringComparison.Ordinal),
                    "zeppelin-frame");
                mesh.Mesh.SurfaceSetMaterial(surface, glowing);
            }
        }
    }

    // A running engine shows a blur disc on its hub in place of its blades, as a plane's propeller does. The disc
    // hangs under the propeller's node, so the engine's death hides it with the blades. One blade points straight up, so
    // the blades' box gives their reach. A tandem engine's part holds a second propeller ahead of the nacelle, which its
    // depth tells, and takes a second disc there.
    private static void Spin(Node3D prop, Vector3 hub)
    {
        float reach = 0f, bow = hub.Z, stern = hub.Z;
        foreach (var blades in prop.GetChildren().OfType<MeshInstance3D>())
        {
            var box = blades.Transform * blades.GetAabb();
            reach = Mathf.Max(reach, box.End.Y - hub.Y);
            (bow, stern) = (Mathf.Min(bow, box.Position.Z), Mathf.Max(stern, box.End.Z));
            blades.Visible = false;
        }

        _disc ??= new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, cull_disabled, unshaded, depth_draw_never, shadows_disabled;
                    void fragment() {
                        vec2 p = UV * 2.0 - 1.0;
                        float r = length(p);
                        float streak = 0.5 + 0.5 * sin(atan(p.y, p.x) * 3.0 + TIME * 37.0);
                        ALBEDO = vec3(0.06);
                        ALPHA = smoothstep(1.0, 0.93, r) * smoothstep(0.1, 0.17, r) * (0.16 + 0.1 * streak);
                    }
                    """,
            },
        };
        void Disc(string name, Vector3 at) => prop.AddChild(new MeshInstance3D
        {
            Name = name,
            Mesh = new QuadMesh { Size = new Vector2(reach * 2f, reach * 2f) },
            MaterialOverride = _disc,
            Position = at,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        Disc("blur", hub);
        if (stern - bow > TandemDepth)
            Disc("blur_front", hub with { Z = bow + (stern - hub.Z) });
    }
}
