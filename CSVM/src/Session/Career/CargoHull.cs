using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Career;

/// <summary>The career's own cargo airship (#589): the generated model <c>cargo_hull</c> flown as a zeppelin. Its record
/// names the model's own nodes, so <c>ZeppelinRuntime</c> drives it as it drives a chapter hull.</summary>
internal static class CargoHull
{
    /// <summary>The model's file and the world node its record drives.</summary>
    public const string Node = "cargo_hull";

    // A section's canvas and a nacelle take what cargozep2's gas bag takes and a chapter AA gun takes.
    private const float BagHp = 120f;
    private const float EngineHp = 70f;

    // cargo_hull.py's hold: its floor is the hull's lowest part, this far under the node.
    private const float Keel = 84f;

    // Past these ranges the hull draws its mid and its far stand-in.
    private const float MidRange = 4000f;
    private const float FarRange = 9000f;

    private const float TurretHp = 60f;
    private const string Origin = "fx_origin";

    // How late a point P of the canvas, in the hull's frame, burns: 0 on the back, 1 on the belly, ragged along the hull.
    private const string BurnAt = "(clamp(0.5 - P.y / 90.0, 0.0, 1.0) * 0.8 + 0.15 + 0.06 * sin(P.z * 0.09) + 0.045 * sin(P.z * 0.23 + 1.3) + 0.02 * sin(P.z * 0.71 + P.x * 0.3) + 0.012 * sin(P.z * 1.9))";
    private const int Turrets = 4;

    // cargo_hull.py's logo material, whose texture is the owner's decal.
    private const string LogoStem = "logo";

    // How long a dead gas bag's canvas takes to burn off its frame.
    private const float BurnSeconds = 5f;

    // cargo_hull.py's propeller(): the blades reach 7.4 m from the hub.
    private const float BladeRadius = 7.4f;

    // cargo_hull.py's SECT: the five envelope sections' ends along the hull, bow first.
    private static readonly float[] Sections = { -333f, -194f, -64f, 64f, 194f, 333f };

    private static readonly string[] Engines = { "leng1", "leng2", "leng3", "leng4", "reng1", "reng2", "reng3", "reng4" };

    // A skin-only faction's hangar paint pattern, by its livery (hangar_patterns.json's names).
    private static readonly Dictionary<string, string> Patterns = new()
    {
        ["Black Hat"] = "blackhat",
        ["Black Swan"] = "blckswan",
        ["Medusa"] = "medusas",
        ["Broadway Bomber"] = "broadway",
        ["Blake Aviation"] = "blake",
        ["Hughes Aviation"] = "hughes",
        ["Sacred Trust"] = "sactrust",
        ["Studio Security"] = "studio",
        ["Hollywood Knight"] = "hollywd",
        ["British"] = "british",
        ["Russian"] = "cccp",
        ["German"] = "german",
    };

    private static readonly string[] Cranes = { "side", "trapeze", "stern" };

    // cargo_hull.py's cross tails (TAILS).
    private static readonly string[] Tails = { "fins", "fins_flat", "fins_steep", "fins_long", "fins_swept", "fins_arc" };

    // Every tail a hull may wear: the cross tails and the H tail.
    private static readonly string[] AllTails = Tails.Append("fins_h").ToArray();

    private static SupplyDump.Kit? _kit;
    private static string? _owner;
    private static ShaderMaterial? _weave;
    private static ShaderMaterial? _disc;

    /// <summary><paramref name="borrowed"/>'s route, pose, motion and team on our hull: five gas bags of which three
    /// must survive, eight pooled engines, no broadside.</summary>
    public static ZeppelinDef Record(ZeppelinDef borrowed) => borrowed with
    {
        Node = Node,
        Healthy = Enumerable.Range(0, 5).Select(i => new ZeppelinHealthyZone($"envelope{i}", "panels")).ToArray(),
        NumHealthyRequired = 3,
        Gasbags = Enumerable.Range(0, 5).Select(i => new ZeppelinGasbag($"envelope{i}", BagHp, null)).ToArray(),
        Engines = Engines,
        EngineHp = EngineHp,
        SinkKeel = Keel,
        LeftCannons = Array.Empty<ZeppelinCannon>(),
        RightCannons = Array.Empty<ZeppelinCannon>(),
        CannonHealth = Array.Empty<ZeppelinCannonHealth>(),
    };

    /// <summary><paramref name="faction"/>'s three hull colours (body, dark trim, light trim) and its logo's decal:
    /// its own paint where it has one, else its livery's hangar pattern. Null where neither resolves.</summary>
    public static (PaintColour[] Colours, int Logo)? Livery(Faction faction, HangarPaintTables tables)
    {
        // A pattern's nose decal is the shared roundel, so the tail's is the faction's own where there is one.
        static int Logo(IReadOnlyList<int> decals) => decals.Count > 1 && decals[1] >= 0 ? decals[1] : decals.Count > 0 ? decals[0] : -1;
        if (faction.Paint is { Colors.Count: >= 3 } paint)
            return (paint.Colors.Take(3).Select(c => new PaintColour((byte)c[0], (byte)c[1], (byte)c[2])).ToArray(), Logo(paint.Decals));
        return faction.Livery != null && Patterns.TryGetValue(faction.Livery, out string? name)
            && tables.Patterns.FirstOrDefault(p => p.Name == name) is { Colours.Count: >= 3, Shades.Count: >= 3 } entry
            ? (Enumerable.Range(0, 3).Select(i => tables.Resolve(entry.Colours[i], entry.Shades[i])).ToArray(), Logo(entry.Decals))
            : null;
    }

    /// <summary>Builds the hull under <paramref name="parent"/> and indexes its names, so the zeppelin runtime finds it.
    /// It shows the cross tail and the side crane, in <paramref name="owner"/>'s colours. Null where the model's file is missing.</summary>
    public static Node3D? Build(Node3D parent, AnimRuntime world, Faction? owner, TextureArchive? decals = null, ulong seed = 0)
    {
        // One painted kit is kept: a session flies one hull, and each kit holds a 4K atlas.
        var livery = owner == null ? null : Livery(owner, HangarPaintTables.Default);
        var logo = livery != null && decals?.FindByDecalIndex(livery.Value.Logo) is { } decal ? decals.FindImage(decal) : null;
        // Its colours too: the paint editor can repaint a faction between two sorties.
        string? wears = livery == null ? owner?.Id : $"{owner!.Id} {string.Join(' ', livery.Value.Colours)} {livery.Value.Logo}";
        if (_kit == null || _owner != wears)
            (_kit, _owner) = (Own(owner, logo), wears);
        if (_kit?.Template(Node) is not { } template
            || _kit.Scene.BuildSubtree(template, collisionSkip: n => WorldBuilder.NoCollisionNode(_kit.Gamez, n), applyActive: true) is not { } hull)
        {
            Log.Warn("core", $"career: no generated '{Node}' to build, its raid has no prize");
            return null;
        }

        hull.Name = Node;
        GeneratedModels.HideHullsOf(hull);

        Node3D? Part(string name) => hull.FindChild(name, recursive: false, owned: false) as Node3D;
        void Show(string name, bool on)
        {
            if (Part(name) is { } part)
                AnimRuntime.SetSubtreeActive(part, on);
        }

        // The seed's fittings: one crane, and the deck with the H tail that leaves its approach clear.
        var (fitting, decked, tail) = Fittings(seed);
        foreach (string other in AllTails)
            Show(other, other == tail);
        foreach (string part in new[] { "deck", "mid_deck" })
            Show(part, decked);

        // The owner's logo on both flanks and both faces of the tail the hull wears.
        foreach (string panel in new[] { "logo_r", "logo_l", "logo_fin_r", "logo_fin_l", "logo_finh_r", "logo_finh_l" })
            Show(panel, logo != null && (!panel.Contains("fin", StringComparison.Ordinal) || panel.Contains("finh", StringComparison.Ordinal) == decked));

        // A flank's logo lies on the middle gas bag's canvas, so it hangs under that canvas and burns with it.
        foreach (string panel in new[] { "logo_r", "logo_l" })
        {
            if (Part(panel) is { } flank && Part("envelope2")?.FindChild("body", recursive: false, owned: false) is Node3D canvas)
                AnimRuntime.Reparent(flank, canvas);
        }
        var sites = Enumerable.Range(0, Turrets).Select(i => Rig(hull, i)).OfType<Node3D>().ToList();

        // The boarding's dock is a node named hookpoint, two levels under its crane (Site.DockingRun).
        foreach (string other in Cranes)
            Show("crane_" + other, other == fitting);
        if (Part("crane_" + fitting) is { } crane && Part("hookpoint_" + fitting) is { } point)
        {
            var hook = new Node3D { Name = "hook_" + fitting };
            crane.AddChild(hook);
            hull.RemoveChild(point);
            hook.AddChild(point);
            point.Name = "hookpoint";
            point.SetMeta(AnimRuntime.NameMeta, "hookpoint");
        }
        // Each pooled part's effects hang on a meshless node, moved below to the part's first effect point.
        // A looping effect burns at its node, whatever offset its call names.
        foreach (string part in Engines.Concat(Enumerable.Range(0, Sections.Length - 1).Select(i => $"envelope{i}")))
        {
            var origin = new Node3D { Name = Origin };
            origin.SetMeta(AnimRuntime.NameMeta, Origin);
            Part(part)?.AddChild(origin);
        }

        Ranged(hull);
        Woven(hull);
        Burning(hull);
        parent.AddChild(hull);
        world.IndexNames(hull);
        foreach (var site in sites)
        {
            string part = site.GetMeta("part").AsString();
            world.Destructibles.Register(
                GeneratedModels.PartDefinition(part, TurretHp, new[] { Vector3.Zero }, new[] { "healthy" }, new[] { part + "_wreck" }), site, TurretHp);
        }
        foreach (string engine in Engines)
        {
            if (hull.FindChild(engine, recursive: false, owned: false) is not Node3D nacelle)
                continue;
            var hub = (nacelle.FindChild(engine + "_hub", recursive: false, owned: false) as Node3D)?.Position ?? Vector3.Zero;
            // Shots and fires go to the middle of the nacelle's solid body. Its drawn box takes in the pylon, and the hub is its tip.
            var mid = hub;
            if (nacelle.FindChild("pm_collision_col_" + engine, recursive: true, owned: false)?.GetChildren().OfType<MeshInstance3D>().FirstOrDefault() is { Mesh: not null } solid)
            {
                var within = Transform3D.Identity;
                for (Node3D at = solid; at != nacelle; at = at.GetParent<Node3D>())
                    within = at.Transform * within;
                mid = (within * solid.Mesh.GetAabb()).GetCenter();
            }
            if (nacelle.FindChild(Origin, recursive: false, owned: false) is Node3D seat)
                seat.Position = mid;
            world.Destructibles.Register(
                GeneratedModels.PartDefinition(engine, EngineHp, new[] { Vector3.Zero }, new[] { "body", engine + "_prop" }, new[] { engine + "_wreck" }, origin: Origin), nacelle, EngineHp).CentreOn(mid);
            if (nacelle.FindChild(engine + "_prop", recursive: false, owned: false) is Node3D prop)
                Spin(prop, hub);
        }

        // A dead gas bag burns its section's canvas off the frame: fire along its back and both flanks.
        for (int i = 0; i < Sections.Length - 1; i++)
        {
            if (hull.FindChild($"envelope{i}", recursive: false, owned: false) is not Node3D section)
                continue;
            float z = (Sections[i] + Sections[i + 1]) * 0.5f, reach = (Sections[i + 1] - Sections[i]) * 0.3f;
            var fires = new[] { new Vector3(0f, 34f, z), new Vector3(40f, 4f, z - reach), new Vector3(-40f, 4f, z + reach) };
            if (section.FindChild(Origin, recursive: false, owned: false) is Node3D seat)
                seat.Position = fires[0];
            world.Destructibles.Register(
                GeneratedModels.PartDefinition($"envelope{i}", BagHp, fires.Select(f => f - fires[0]).ToArray(), new[] { "body" }, new[] { $"frame{i}" }, BurnSeconds, Origin), section, BagHp);
        }

        Log.Info("core", $"career: cargo hull built of {hull.GetChildCount()} named part(s), crane {fitting}, tail {tail}{(decked ? ", decked" : string.Empty)}, seed {seed}");
        return hull;
    }

    /// <summary>The fittings <paramref name="seed"/> gives a hull: one of the three cranes, the landing deck on one
    /// hull in four, and its tail. A decked hull wears the H tail, any other one of the six cross tails.
    /// The hash is its own, so no other roll moves.</summary>
    internal static (string Crane, bool Deck, string Tail) Fittings(ulong seed)
    {
        ulong dice = (seed + 0x9E3779B97F4A7C15UL) * 0xBF58476D1CE4E5B9UL;
        dice ^= dice >> 31;
        bool deck = (dice >> 8) % 4 == 0;
        return (Cranes[(int)(dice % (ulong)Cranes.Length)], deck, deck ? "fins_h" : Tails[(int)((dice >> 16) % (ulong)Tails.Length)]);
    }

    // Turret i as a gun site the chapter's AA gunner binds (GeneratedModels.GunSite's shape): aagun > healthy >
    // turret > gun > firepoint. A ventral turret's site hangs upside down, so its gunner elevates downward.
    private static Node3D? Rig(Node3D hull, int i)
    {
        Node3D? Part(string name) => hull.FindChild(name, recursive: false, owned: false) as Node3D;
        if (Part($"turret{i}") is not { } cupola || Part($"gun{i}") is not { } guns
            || Part($"turret{i}_at") is not { } yaw || Part($"gun{i}_at") is not { } pitch || Part($"firepoint{i}") is not { } muzzle)
            return null;

        var roll = yaw.Position.Y < 0f ? new Basis(Vector3.Back, Mathf.Pi) : Basis.Identity;
        Node3D Under(Node3D parent, string name, Vector3 at)
        {
            var node = new Node3D { Name = name, Position = roll.Inverse() * at };
            node.SetMeta(AnimRuntime.NameMeta, name);
            parent.AddChild(node);
            return node;
        }

        // The meshes are drawn in the hull's frame, so each is set back by its moving node's rest pose.
        void Draw(Node3D mesh, Node3D under, Vector3 pivot)
        {
            hull.RemoveChild(mesh);
            under.AddChild(mesh);
            mesh.Transform = new Transform3D(roll, pivot).AffineInverse();
        }

        var site = new Node3D { Name = "aagun", Transform = new Transform3D(roll, yaw.Position) };
        site.SetMeta("part", $"turret{i}");
        site.SetMeta(AnimRuntime.NameMeta, "aagun");
        hull.AddChild(site, forceReadableName: true);
        var turret = Under(Under(site, "healthy", Vector3.Zero), "turret", Vector3.Zero);
        var gun = Under(turret, "gun", pitch.Position - yaw.Position);
        Under(gun, "firepoint", muzzle.Position - pitch.Position);
        Draw(cupola, turret, yaw.Position);
        Draw(guns, gun, pitch.Position);

        // The burnt cupola a dead turret leaves, under the site so its pool's death shows it.
        if (Part($"turret{i}_wreck") is { } wreck)
        {
            hull.RemoveChild(wreck);
            site.AddChild(wreck);
            wreck.Transform = site.Transform.AffineInverse();
        }

        return site;
    }

    // Far off the hull draws its stand-ins: mid past MidRange, far past FarRange. They show no damage.
    private static void Ranged(Node3D hull)
    {
        // Godot ranges a mesh from its own box's middle. Every mesh takes the hull's box, so the whole hull switches at once.
        static Transform3D Within(Node3D node, Node3D hull) => node == hull ? Transform3D.Identity : Within(node.GetParent<Node3D>(), hull) * node.Transform;
        var meshes = hull.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Where(m => m.Mesh != null).ToList();
        var whole = meshes.Select(m => Within(m, hull) * m.Mesh.GetAabb()).Aggregate((a, b) => a.Merge(b));
        foreach (var mesh in meshes)
        {
            mesh.CustomAabb = Within(mesh, hull).AffineInverse() * whole;
            string top = hull.GetPathTo(mesh).GetName(0);
            (mesh.VisibilityRangeBegin, mesh.VisibilityRangeEnd) = top == "far" ? (FarRange, 0f) : top is "mid" or "mid_deck" ? (MidRange, FarRange)
                : Tailed(top) ? (0f, 0f) : (0f, MidRange);
        }
    }

    /// <summary>Whether a part of the hull is a tail or a fin's logo. The stand-ins carry no tail, since a hull rolls its
    /// own, so the rolled tail and its logos draw at every distance.</summary>
    private static bool Tailed(string part) => AllTails.Contains(part) || part.StartsWith("logo_fin", StringComparison.Ordinal);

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
        foreach (string part in AllTails.Concat(new[] { "envelope0", "envelope1", "envelope2", "envelope3", "envelope4" }))
        {
            var canvas = hull.FindChild(part, recursive: false, owned: false);
            if (canvas?.FindChild("body", recursive: false, owned: false) is { } body)
                canvas = body;
            foreach (var mesh in canvas?.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Append(canvas as MeshInstance3D).OfType<MeshInstance3D>() ?? Enumerable.Empty<MeshInstance3D>())
                mesh.MaterialOverlay = _weave;
        }
    }

    // A dying section's canvas burns from its back down to its belly behind a glowing edge, in place of an even fade.
    // The fade's opacity drives the front. The shader keeps SceneBuilder.OpacityTerm, which marks it as fading by itself.
    // shortcut: the shader keeps the graphics mode it was built in. Remake it on a mode switch if the canvas then looks wrong.
    private static void Burning(Node3D hull)
    {
        string front = $$"""
                vec3 csky_burn_at = (inverse(MODEL_MATRIX) * INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
                float csky_front = {{BurnAt.Replace("P", "csky_burn_at", StringComparison.Ordinal)}} - (1.0 - 1.0{{SceneBuilder.OpacityTerm}}) * 1.15;
                if (csky_front < 0.0) {
                    discard;
                }
                float csky_lit = 1.0 - step(0.999, csky_opacity);
                float csky_glow = smoothstep(0.05, 0.0, csky_front) * csky_lit;
                ALBEDO = mix(ALBEDO * mix(1.0, smoothstep(0.0, 0.14, csky_front), csky_lit), vec3(1.0, 0.45, 0.08), csky_glow);
                EMISSION += vec3(3.0, 1.1, 0.15) * csky_glow;

            """;
        for (int i = 0; i < Sections.Length - 1; i++)
        {
            var body = hull.FindChild($"envelope{i}", recursive: false, owned: false)?.FindChild("body", recursive: false, owned: false);
            foreach (var mesh in body?.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Where(m => m.Mesh != null) ?? Enumerable.Empty<MeshInstance3D>())
            {
                for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
                {
                    if (mesh.Mesh.SurfaceGetMaterial(surface) is not ShaderMaterial { Shader: { } shader } canvas
                        || shader.Code.Contains("csky_front", StringComparison.Ordinal))
                        continue;

                    // The logo's shader fades by itself and keeps its own alpha; the canvas gains the fade and stays solid.
                    bool sheer = shader.Code.Contains(SceneBuilder.OpacityTerm, StringComparison.Ordinal);
                    string alpha = $"    ALPHA = col.a{SceneBuilder.OpacityTerm};\n";
                    if ((sheer ? shader.Code : ShaderTwins.FadeCode(shader.Code)) is not { } fading || !fading.Contains(alpha, StringComparison.Ordinal))
                        continue;
                    var burning = (ShaderMaterial)canvas.Duplicate();
                    burning.Shader = new Shader { Code = fading.Replace(alpha, (sheer ? "    ALPHA = col.a;\n" : string.Empty) + front, StringComparison.Ordinal) };
                    mesh.Mesh.SurfaceSetMaterial(surface, burning);
                }
            }
        }
    }

    // A running engine shows a blur disc on its hub in place of its blades, as a plane's propeller does. The disc
    // hangs under the propeller's node, so the engine's death hides it with the blades.
    private static void Spin(Node3D prop, Vector3 hub)
    {
        foreach (var blades in prop.GetChildren().OfType<MeshInstance3D>())
            blades.Visible = false;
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
        prop.AddChild(new MeshInstance3D
        {
            Name = "blur",
            Mesh = new QuadMesh { Size = new Vector2(BladeRadius * 2f, BladeRadius * 2f) },
            MaterialOverride = _disc,
            Position = hub,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    // What the hull draws: false builds a part switched off for a later swap, null leaves it out.
    private static bool? Shown(string part) => part switch
    {
        "fins_h" or "deck" or "mid_deck" or "crane_trapeze" or "crane_stern" => false,
        _ when part.StartsWith("fins_", StringComparison.Ordinal) => false,
        _ when part.StartsWith("debris", StringComparison.Ordinal) => false,
        _ when part.StartsWith("frame", StringComparison.Ordinal) || part.EndsWith("_wreck", StringComparison.Ordinal) => false,
        _ => true,
    };

    // cargo_hull.py's collisions(): hull i is envelope section i, so a hit on the canvas reaches that gas bag's pool.
    // The deck's island has a hull of its own beside the deck's.
    private static string? HullOf(string part) =>
        part.StartsWith("envelope", StringComparison.Ordinal) ? "collision" + part["envelope".Length..] : part == "deck" ? "col_deck_island" : null;

    // An engine's propeller, wreck and hub mark hang under its nacelle, whose pool's death swaps them.
    // A section's frame hangs under its envelope the same way.
    private static string? ParentOf(string node) =>
        node.Length > 5 && node[5] == '_' && Engines.Contains(node[..5]) ? node[..5]
        : node.StartsWith("frame", StringComparison.Ordinal) ? "envelope" + node["frame".Length..] : null;

    // The hull's atlas under owner's colours. Each channel of its kind's layout mask takes one colour.
    // It is tinted on the CPU as the texture loads, a row to a thread.
    private static Image Painted(Image atlas, Faction owner, string? plate = null)
    {
        string layout = owner.Kind switch
        {
            FactionKind.PirateGang => "pirate",
            FactionKind.Corporation => "corporation",
            FactionKind.SecurityCompany => "security",
            _ => "nation",
        };
        if (Livery(owner, HangarPaintTables.Default) is not { } livery || GeneratedModels.Picture(plate ?? $"{Node}_mask_{layout}") is not { } mask)
        {
            Log.Warn("core", $"career: no livery for {owner.Id}'s cargo hull, it flies unpainted");
            return atlas;
        }

        atlas.Convert(Image.Format.Rgb8);
        mask.Convert(Image.Format.Rgb8);
        if (mask.GetSize() != atlas.GetSize())
            mask.Resize(atlas.GetWidth(), atlas.GetHeight());
        byte[] pixels = atlas.GetData(), weights = mask.GetData();
        var colours = livery.Colours.Select(c => new[] { c.R, c.G, c.B }).ToArray();
        int row = atlas.GetWidth() * 3;
        System.Threading.Tasks.Parallel.For(0, atlas.GetHeight(), y =>
        {
            for (int i = y * row; i < (y + 1) * row; i += 3)
            {
                for (int c = 0; c < 3; c++)
                {
                    // Each mask channel pulls the texel from white toward its colour; the canvas photo multiplies through.
                    int value = pixels[i + c];
                    for (int k = 0; k < 3; k++)
                        value = value * (255 + ((colours[k][c] - 255) * weights[i + k] / 255)) / 255;
                    pixels[i + c] = (byte)value;
                }
            }
        });

        Log.Info("core", $"career: cargo hull painted as {owner.Id}, layout {layout}, colours {string.Join(" ", livery.Colours.Select(c => $"{c.R},{c.G},{c.B}"))}, logo {livery.Logo}");
        return Image.CreateFromData(atlas.GetWidth(), atlas.GetHeight(), false, Image.Format.Rgb8, pixels);
    }

    private static SupplyDump.Kit? Own(Faction? owner, Image? logo)
    {
        var gamez = new GameZ();
        var builder = new GeneratedModels.Builder(gamez);
        if (builder.AddNamed(Node, Node, Shown, HullOf, ParentOf) is not { } root)
            return null;
        var textures = new TextureArchive(TextureSet.Empty);
        int loaded = GeneratedModels.AddTextures(textures, builder.Stems.Where(s => s != LogoStem), (stem, image) => owner == null ? image : stem == Node ? Painted(image, owner) : stem == Node + "_fit" ? Painted(image, owner, Node + "_fit_mask") : image);
        if (logo != null)
        {
            // The panels' v runs up and a picture's rows run down. A decal is 64 pixels, so it is drawn up smoothly.
            logo.FlipY();
            logo.Resize(256, 256, Image.Interpolation.Cubic);
            GeneratedModels.AddPicture(textures, LogoStem, logo);
        }

        Log.Info("core", $"career: cargo hull model read, {loaded} of {builder.Stems.Count} textures");
        var node = gamez.Nodes[root];
        return new SupplyDump.Kit(gamez, new SceneBuilder(gamez, textures, fullbright: true, generateCollision: true, cullBackfaces: true), _ => node);
    }
}
