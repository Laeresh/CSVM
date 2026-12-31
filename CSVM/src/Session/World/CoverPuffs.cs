using System.Collections.Generic;
using CSVM.Effects;
using CSVM.Mech3;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>
/// The flown weather kind's cloud cover where cloud cards draw it: Original graphics, and Enhanced with Volumetric
/// Clouds off. A cloudless kind hides the mission's deck, cloud field and placed cloud sprites. A kind with more cover
/// than the sky's own adds puff cards at the cloud layer. Each cover step fills a share of a lattice, and a kind's
/// deck fills it whole and darkens the bases. Light cloud and a chapter's authored sky hide and add nothing, and
/// the volumetric slab draws the cover itself while it stands.
/// Module entry: docs/architecture/Session.md on src/Session/World/CoverPuffs.cs.
/// </summary>
internal sealed partial class CoverPuffs : Node3D
{
    /// <summary>The puff field's node name under this node.</summary>
    public const string FieldName = "cover_puffs";

    // TUNE: the share of the lattice each cover step over the sky's own fills, where no deck closes it.
    private const float SharePerStep = 0.14f;

    // TUNE: how far a kind's deck darkens a puff's base under the fog colour, per unit of deck.
    private const float ShadePerDeck = 0.3f;

    // TUNE: a puff's crown over the fog colour, whitened by PaleShare.
    private const float CrownGain = 1.45f;
    private const float PaleShare = 0.7f;

    // TUNE: the lattice. Its window follows each view, so the field reaches CellM * Cells / 2 round any eye.
    private const float CellM = 500f;
    private const int Cells = 40;

    // TUNE: the far ring past the field, down to the horizon's haze. Its cells and cards are multiples of the
    // field's, and its cards' height is a share of their width: a bank of cloud, no tower.
    private const float FarScale = 3f;
    private const float FarFlatten = 0.5f;

    // TUNE: a card's width as a share of the layer's depth, and its limits in metres.
    private const float CardShare = 0.8f;
    private const float CardMinM = 300f;
    private const float CardMaxM = 1000f;

    // TUNE: a card's least width under a kind's deck, in cells: wide enough that neighbours close the sky.
    private const float DeckCardCells = 1.7f;

    // TUNE: how far from an eye over the layer's floor the field sorts among the blended surfaces, at least.
    private const float SortReachM = 300f;

    // The lattice is a fixed function of the world cell, so no stream is drawn and no frame moves it. Each instance
    // stands on a slot of one window and the vertex stage takes the slot's image nearest the eye.
    private const string ShaderCode = """
        shader_type spatial;
        render_mode blend_mix, unshaded, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;
        #include "res://shaders/csky_atmosphere.gdshaderinc"
        #include "res://shaders/csky_facade.gdshaderinc"
        #include "res://shaders/csky_mip_bias.gdshaderinc"
        #include "res://shaders/csky_cloud_puffs.gdshaderinc"

        uniform float share = 0.0;
        uniform float shade = 1.0;
        uniform float crown = 1.45;
        // A puff's top as an eye under the layer sees it: the crown under an open sky, the fog's own light under a deck.
        uniform float under_top = 1.45;
        uniform float pale = 0.7;
        uniform vec2 layer = vec2(1500.0, 2500.0);
        uniform float cell = 500.0;
        uniform float span = 20000.0;
        uniform float card = 800.0;
        uniform float flatten = 1.0;
        // Where a ring past another begins, in metres from the eye; 0 for the field itself.
        uniform float inner = 0.0;
        // The top of the mission's own cloud band where its deck or cloud field draws the tops. An eye over it sees
        // those and no puff. Far over every world where the puffs are the only cloud.
        uniform float own_top = 1e9;
        // The fog's range over the layer as a multiple of the range under it: the kind shortens sight in its own air alone.
        uniform float clear_range = 1.0;
        // 1 under a biome's dome, which glows round a lightning flash; 0 under a painted dome, which lifts as its fog does.
        uniform float dome_glow = 0.0;

        varying flat float v_alpha;
        varying flat float v_haze;
        varying flat float v_above;
        varying vec3 v_ray;

        void vertex() {
            vec3 eye = CAMERA_POSITION_WORLD;
            int cells = int(span / cell + 0.5);
            vec2 slot = (vec2(float(INSTANCE_ID % cells), float(INSTANCE_ID / cells)) + 0.5) * cell;
            vec2 at = slot + floor((eye.xz - slot) / span + 0.5) * span;
            ivec2 id = ivec2(floor(at / cell));
            uint h = csky_puff_mix(uint(id.x) * 0x8da6b343u ^ uint(id.y) * 0xd8163841u);
            uint h2 = csky_puff_mix(h + 0x9e3779b9u);
            uint h3 = csky_puff_mix(h2 + 0x9e3779b9u);
            // A cell holds a puff while its own number is under the share, so more cover only ever adds puffs.
            float keep = step(float(h & 0xffffu) / 65536.0, share - 1e-5);
            vec2 jitter = vec2(float(h2 & 0xffffu), float(h2 >> 16u)) / 65535.0 - 0.5;
            vec3 origin = vec3(at.x + jitter.x * cell * 0.8, layer.x + card * flatten * (0.3 + 0.3 * float(h3 & 0xffffu) / 65535.0),
                at.y + jitter.y * cell * 0.8);
            float flat_dist = distance(origin.xz, eye.xz);
            float reach = distance(origin, eye);
            // Gone before the window's edge, where a slot jumps to its next image, and within reach of the eye.
            v_alpha = keep * (1.0 - smoothstep(0.7, 0.95, flat_dist / (0.5 * span))) * smoothstep(0.15 * card, 0.6 * card, reach);
            if (inner > 0.0) {
                v_alpha *= smoothstep(0.7 * inner, 0.95 * inner, flat_dist);
            }
            if (own_top < 1e8) {
                v_alpha *= 1.0 - smoothstep(layer.x, own_top, eye.y);
            }
            v_above = smoothstep(layer.x, layer.y, eye.y);
            vec2 range = csky_fog_range;
            if (csky_view_count > 1) {
                range = csky_view_at(eye)[2].xy;
            }
            range *= mix(1.0, clear_range, v_above);
            v_haze = clamp((flat_dist - range.x) / max(range.y - range.x, 0.001), 0.0, 1.0);
            float puff_layer;
            vec3 puff_pose;
            float size = card * csky_puff_pose(origin, puff_layer, puff_pose) * step(0.004, v_alpha);
            v_puff_layer = puff_layer;
            v_puff_pose = puff_pose;
            v_puff_card_uv = csky_puff_card_uv(VERTEX);
            mat3 face = csky_facade_spherical(origin, eye);
            // A puff past the far plane draws on a shell inside it at the size it subtends. So a short sight, the
            // original's clip, still closes the sky down to the horizon. The far plane is the farther depth end.
            vec4 end0 = INV_PROJECTION_MATRIX * vec4(0.0, 0.0, 0.0, 1.0);
            vec4 end1 = INV_PROJECTION_MATRIX * vec4(0.0, 0.0, 1.0, 1.0);
            float far = max(abs(end0.z / end0.w), abs(end1.z / end1.w));
            float pull = min(1.0, 0.85 * far / max(reach, 1.0));
            size *= pull;
            origin = eye + (origin - eye) * pull;
            v_ray = origin + (face[0] * VERTEX.x + face[1] * VERTEX.y * flatten) * size - eye;
            MODELVIEW_MATRIX = VIEW_MATRIX * mat4(vec4(face[0] * size, 0.0), vec4(face[1] * size * flatten, 0.0), vec4(face[2], 0.0), vec4(origin, 1.0));
        }

        void fragment() {
            vec4 puff = csky_puff_sample(v_puff_card_uv, v_puff_pose, v_puff_layer);
            // The fog colour is the zone's light: it greys under a deck, darkens at night and lifts in a flash.
            vec3 fog = csky_fog_color_at(CAMERA_POSITION_WORLD);
            vec3 white = mix(fog, vec3(max(max(fog.r, fog.g), fog.b)), pale);
            // The base takes the deck's shade and the crown the sun; from over the layer a puff shows its crown alone.
            float up = mix(1.0 - v_puff_card_uv.y, 1.0, v_above);
            ALBEDO = mix(puff.rgb * min(white * mix(shade, mix(under_top, crown, v_above), up), vec3(1.0)), fog, v_haze);
            // A biome's dome glows round a lightning flash, and the cloud in front of it glows the same.
            if (csky_flash.w > 0.0 && dome_glow > 0.0) {
                float toward = max(dot(normalize(v_ray), normalize(csky_flash.xyz - CAMERA_POSITION_WORLD)), 0.0);
                ALBEDO += CSKY_FLASH_RGB * (csky_flash.w * (1.0 - 0.8 * v_above) * (0.04 + 0.3 * pow(toward, 3.0)));
            }
            ALPHA = puff.a * v_alpha;
        }
        """;

    // Straight after a biome's dome, which draws at the lowest priority.
    private const int BackdropPriority = (int)RenderingServer.MaterialRenderPriorityMin + 1;

    private static Shader? _shader;

    private readonly WeatherRig _weather;
    private readonly FogVolumeClutter? _field;
    private readonly List<(MeshInstance3D Node, Aabb World)> _placed;
    private readonly bool _cloudless;
    private readonly float _bottom;
    private readonly float _top;
    private readonly List<ShaderMaterial> _materials = new();
    private bool _over;

    private CoverPuffs(Node3D worldRoot, WeatherRig weather, FogVolumeClutter? field, SceneBuilder? scene, bool hasDeck)
    {
        Name = "CoverPuffs";
        _weather = weather;
        _field = field;
        _placed = VolumetricClouds.PlacedClouds(worldRoot, scene);
        var mission = weather.Mission;
        _cloudless = mission is { Cloudless: true };
        var kind = mission?.Overlaid ?? WeatherState.Overlay.Identity;
        float share = Share(kind);
        var (bottom, top, _) = VolumetricClouds.FittedLayer(VolumetricClouds.LayerOf(mission, weather.FogVolumes), mission, hasDeck, _placed);
        if (share > 0f && bottom is { } floor && top is { } roof && CloudPuffs.Far() is { } pool)
        {
            (_bottom, _top) = (floor, roof);
            float clearRange = 1f / Mathf.Max(kind.FogRange, 0.01f);
            // A chapter's deck and cloud field are its cloud tops, drawn over its band alone (the zone gate).
            float ownTop = mission is { HasCloudBand: true } && (hasDeck || field != null) ? mission.CloudTop : 1e9f;
            Field = BuildField(floor, roof, share, Shade(kind), clearRange, ownTop, pool, 1f, 1f, 0f);
            Field.AddChild(BuildField(floor, roof, share, Shade(kind), clearRange, ownTop, pool, FarScale, FarFlatten, 0.5f * CellM * Cells));
            foreach (var material in _materials)
                material.SetShaderParameter("dome_glow", mission?.CloudLayer != null ? 1f : 0f);
            AddChild(Field);
        }
        SetProcess(Field != null);
        if (_cloudless)
            Log.Info("world", $"cover puffs: a cloudless kind, the deck{(HidesField ? ", the cloud field" : string.Empty)} and {_placed.Count} placed cloud(s) hidden");
        else if (Field == null)
            Log.Info("world", $"cover puffs: share {share:0.##}, none added{(bottom == null ? " with no cloud layer" : string.Empty)}");
        else
            Log.Info("world", $"cover puffs: share {share:0.##} of {Cells * Cells} cells at {bottom:0}-{top:0} m, base shade {Shade(kind):0.##}");
    }

    /// <summary>Gets the added puff field with its far ring as its child, null where the kind adds none or the world
    /// has no cloud layer.</summary>
    public MultiMeshInstance3D? Field { get; }

    // A field with no cloud band is a bank of ground fog (C5), which a cloudless sky keeps.
    private bool HidesField => _field != null && _weather.Mission is { HasCloudBand: true };

    /// <summary>The share of the puff lattice <paramref name="kind"/> fills: none up to the sky's own cover, more per
    /// cover step, and all of it under a deck.</summary>
    public static float Share(WeatherState.Overlay kind) =>
        kind.Deck > 0f ? 1f : Mathf.Clamp((kind.Cover - 1f) * SharePerStep, 0f, 1f);

    /// <summary>The factor on the fog colour a puff's base takes under <paramref name="kind"/>: 1 with no deck, darker by the deck.</summary>
    public static float Shade(WeatherState.Overlay kind) => 1f / (1f + (ShadePerDeck * kind.Deck));

    /// <summary>The cover over <paramref name="worldRoot"/>'s world under <paramref name="weather"/>'s kind. It hides the deck
    /// and holds the zone through the rig, and hides the cloud <paramref name="field"/> and the sprites <paramref name="scene"/> placed. Its puffs
    /// stand in the layer the volumetric clouds would take, <paramref name="hasDeck"/> as theirs.</summary>
    public static CoverPuffs Create(Node3D worldRoot, WeatherRig weather, FogVolumeClutter? field, SceneBuilder? scene, bool hasDeck) =>
        new(worldRoot, weather, field, scene, hasDeck);

    public override void _EnterTree() => Follow();

    // Under the layer the field is the world's backdrop, drawn before every other blended surface. From over its
    // floor it sorts as a surface SortReachM off or farther: over the blended ground and sea, under the eye's own plane.
    // Shortcut: one camera's height decides for every view, and a far blended surface over the layer draws under it.
    // Upgrade to a field per view when a pane shows it.
    public override void _Process(double delta)
    {
        if (Field is not { Visible: true } field || GetViewport()?.GetCamera3D() is not { } camera)
            return;
        var eye = camera.GlobalPosition;
        bool over = eye.Y > _bottom;
        if (over)
            field.GlobalPosition = new Vector3(eye.X, eye.Y - Mathf.Max(eye.Y - (0.5f * (_bottom + _top)), SortReachM), eye.Z);
        if (over == _over)
            return;
        _over = over;
        Log.Debug("world", $"cover puffs: the eye at {eye.Y:0} m is {(over ? "over" : "under")} the layer's floor at {_bottom:0} m");
        foreach (var material in _materials)
            material.RenderPriority = over ? 0 : BackdropPriority;
    }

    /// <summary>Applies the cover under the standing graphics mode and Volumetric Clouds word. Call it after the
    /// volumetric clouds follow either, since their restore shows every original again.</summary>
    public void Follow()
    {
        if (Field != null)
            Field.Visible = !(GraphicsMode.Enhanced && VolumetricCloudsSetting.Enabled);
        if (!_cloudless)
            return;
        // No cloud stands in the band, so crossing it switches no zone and whites nothing out, as under the slab.
        _weather.HideDeck = _weather.HoldZone = true;
        if (HidesField)
            _field!.Visible = false;
        foreach (var (node, _) in _placed)
        {
            if (IsInstanceValid(node))
                node.Visible = false;
        }
    }

    private MultiMeshInstance3D BuildField(float bottom, float top, float share, float shade, float clearRange, float ownTop,
        Texture2DArray pool, float scale, float flatten, float inner)
    {
        var slots = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new QuadMesh { Size = Vector2.One },
            InstanceCount = Cells * Cells,
        };
        // The vertex stage reads each card's slot off its index, so the node is free to stand where it sorts right.
        for (int i = 0; i < Cells * Cells; i++)
            slots.SetInstanceTransform(i, Transform3D.Identity);
        if (_shader == null)
        {
            ShaderCensus.Note(ShaderCode);
            _shader = new Shader { Code = ShaderCode };
        }
        var material = new ShaderMaterial { Shader = _shader, RenderPriority = BackdropPriority };
        _materials.Add(material);
        CloudPuffs.Apply(material, pool, Colors.White);
        material.SetShaderParameter("share", share);
        material.SetShaderParameter("shade", shade);
        material.SetShaderParameter("crown", CrownGain);
        material.SetShaderParameter("under_top", shade < 1f ? 1f : CrownGain);
        material.SetShaderParameter("pale", PaleShare);
        material.SetShaderParameter("layer", new Vector2(bottom, top));
        material.SetShaderParameter("cell", CellM * scale);
        material.SetShaderParameter("span", CellM * scale * Cells);
        float card = Mathf.Clamp((top - bottom) * CardShare, CardMinM, CardMaxM);
        material.SetShaderParameter("card", (share >= 1f ? Mathf.Max(card, DeckCardCells * CellM) : card) * scale);
        material.SetShaderParameter("flatten", flatten);
        material.SetShaderParameter("inner", inner);
        material.SetShaderParameter("own_top", ownTop);
        material.SetShaderParameter("clear_range", clearRange);
        return new MultiMeshInstance3D
        {
            Name = inner > 0f ? FieldName + "_far" : FieldName,
            Multimesh = slots,
            MaterialOverride = material,
            // The vertex stage stands every card round the eye, wherever its slot is.
            CustomAabb = new Aabb(new Vector3(-1e6f, -1e6f, -1e6f), new Vector3(2e6f, 2e6f, 2e6f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
            IgnoreOcclusionCulling = true,
        };
    }
}
