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
    private const float EngineHp = 30f;

    // cargo_hull.py's hold: its floor is the hull's lowest part, this far under the node.
    private const float Keel = 84f;

    private const float TurretHp = 40f;
    private const int Turrets = 4;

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
        ["Black Hat"] = "blackhat", ["Black Swan"] = "blckswan", ["Medusa"] = "medusas", ["Broadway Bomber"] = "broadway",
        ["Blake Aviation"] = "blake", ["Hughes Aviation"] = "hughes", ["Sacred Trust"] = "sactrust", ["Studio Security"] = "studio",
        ["Hollywood Knight"] = "hollywd", ["British"] = "british", ["Russian"] = "cccp", ["German"] = "german",
    };

    private static SupplyDump.Kit? _kit;
    private static string? _owner;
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
    public static Node3D? Build(Node3D parent, AnimRuntime world, Faction? owner, TextureArchive? decals = null)
    {
        // One painted kit is kept: a session flies one raid, and each kit holds a 4K atlas.
        if (_kit == null || _owner != owner?.Id)
            (_kit, _owner) = (Own(owner), owner?.Id);
        if (_kit?.Template(Node) is not { } template
            || _kit.Scene.BuildSubtree(template, collisionSkip: n => WorldBuilder.NoCollisionNode(_kit.Gamez, n), applyActive: true) is not { } hull)
        {
            Log.Warn("core", $"career: no generated '{Node}' to build, its raid has no prize");
            return null;
        }

        hull.Name = Node;
        GeneratedModels.HideHullsOf(hull);

        // The owner's logo, a decal of the hangar's set, on both flanks and both faces of the upper fin.
        var logo = owner != null && Livery(owner, HangarPaintTables.Default) is { } livery && decals?.FindByDecalIndex(livery.Logo) is { } decal
            && decals.FindImage(decal) is { } picture ? Decal(picture) : null;
        foreach (var panel in hull.GetChildren().OfType<Node3D>().Where(n => n.Name.ToString().StartsWith("logo", StringComparison.Ordinal)))
        {
            panel.Visible = logo != null;
            foreach (var mesh in panel.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
                mesh.MaterialOverride = logo;
        }
        var sites = Enumerable.Range(0, Turrets).Select(i => Rig(hull, i)).OfType<Node3D>().ToList();

        // The boarding's dock is a node named hookpoint, two levels under its crane (Site.DockingRun).
        if (hull.FindChild("crane_side", recursive: false, owned: false) is Node3D crane && hull.FindChild("hookpoint_side", recursive: false, owned: false) is Node3D point)
        {
            var hook = new Node3D { Name = "hook_side" };
            crane.AddChild(hook);
            hull.RemoveChild(point);
            hook.AddChild(point);
            point.Name = "hookpoint";
            point.SetMeta(AnimRuntime.NameMeta, "hookpoint");
        }
        parent.AddChild(hull);
        world.IndexNames(hull);
        foreach (var site in sites)
        {
            world.Destructibles.Register(
                GeneratedModels.PartDefinition(site.GetMeta("part").AsString(), TurretHp, new[] { Vector3.Zero }, new[] { "healthy" }, Array.Empty<string>()), site, TurretHp);
        }
        foreach (string engine in Engines)
        {
            if (hull.FindChild(engine, recursive: false, owned: false) is not Node3D nacelle)
                continue;
            var hub = (nacelle.FindChild(engine + "_hub", recursive: false, owned: false) as Node3D)?.Position ?? Vector3.Zero;
            world.Destructibles.Register(
                GeneratedModels.PartDefinition(engine, EngineHp, new[] { hub }, new[] { "body", engine + "_prop" }, new[] { engine + "_wreck" }), nacelle, EngineHp);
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
            world.Destructibles.Register(
                GeneratedModels.PartDefinition($"envelope{i}", BagHp, fires, new[] { "body" }, new[] { $"frame{i}" }, BurnSeconds), section, BagHp);
        }

        Log.Info("core", $"career: cargo hull built of {hull.GetChildCount()} named part(s)");
        return hull;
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
        return site;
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

    private static StandardMaterial3D Decal(Image picture)
    {
        picture.GenerateMipmaps();
        return new StandardMaterial3D
        {
            AlbedoTexture = ImageTexture.CreateFromImage(picture),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
            AlphaScissorThreshold = 0.5f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,

            // The panels' v runs up and a picture's rows run down.
            Uv1Scale = new Vector3(1f, -1f, 1f),
            Uv1Offset = new Vector3(0f, 1f, 0f),
        };
    }

    // What the hull draws: false builds a part switched off for a later swap, null leaves it out.
    private static bool? Shown(string part) => part switch
    {
        "mid" or "far" or "mid_deck" => null,
        "fins_h" or "deck" or "crane_trapeze" or "crane_stern" => false,
        "logo_finh_r" or "logo_finh_l" => null,
        _ when part.StartsWith("debris", StringComparison.Ordinal) => null,
        _ when part.StartsWith("frame", StringComparison.Ordinal) || part.EndsWith("_wreck", StringComparison.Ordinal) => false,
        _ => true,
    };

    // cargo_hull.py's collisions(): hull i is envelope section i, so a hit on the canvas reaches that gas bag's pool.
    private static string? HullOf(string part) =>
        part.StartsWith("envelope", StringComparison.Ordinal) ? "collision" + part["envelope".Length..] : null;

    // An engine's propeller, wreck and hub mark hang under its nacelle, whose pool's death swaps them.
    // A section's frame hangs under its envelope the same way.
    private static string? ParentOf(string node) =>
        node.Length > 5 && node[5] == '_' && Engines.Contains(node[..5]) ? node[..5]
        : node.StartsWith("frame", StringComparison.Ordinal) ? "envelope" + node["frame".Length..] : null;

    // The hull's atlas under owner's colours. Each channel of its kind's layout mask takes one colour.
    // shortcut: tinted on the CPU as the texture loads, about 16 million texels.
    // Upgrade to a hull shader with D13's canvas weave.
    private static Image Painted(Image atlas, Faction owner)
    {
        string layout = owner.Kind switch
        {
            FactionKind.PirateGang => "pirate",
            FactionKind.Corporation => "corporation",
            FactionKind.SecurityCompany => "security",
            _ => "nation",
        };
        if (Livery(owner, HangarPaintTables.Default) is not { } livery || GeneratedModels.Picture($"{Node}_mask_{layout}") is not { } mask)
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
        for (int i = 0; i < pixels.Length; i += 3)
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

        Log.Info("core", $"career: cargo hull painted as {owner.Id}, layout {layout}, colours {string.Join(" ", livery.Colours.Select(c => $"{c.R},{c.G},{c.B}"))}, logo {livery.Logo}");
        return Image.CreateFromData(atlas.GetWidth(), atlas.GetHeight(), false, Image.Format.Rgb8, pixels);
    }

    private static SupplyDump.Kit? Own(Faction? owner)
    {
        var gamez = new GameZ();
        var builder = new GeneratedModels.Builder(gamez);
        if (builder.AddNamed(Node, Node, Shown, HullOf, ParentOf) is not { } root)
            return null;
        var textures = new TextureArchive(TextureSet.Empty);
        int loaded = GeneratedModels.AddTextures(textures, builder.Stems, (stem, image) => stem == Node && owner != null ? Painted(image, owner) : image);
        Log.Info("core", $"career: cargo hull model read, {loaded} of {builder.Stems.Count} textures");
        var node = gamez.Nodes[root];
        return new SupplyDump.Kit(gamez, new SceneBuilder(gamez, textures, fullbright: true, generateCollision: true, cullBackfaces: true), _ => node);
    }
}
