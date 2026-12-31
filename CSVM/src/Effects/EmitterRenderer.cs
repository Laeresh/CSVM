using System.Collections.Generic;
using CSVM.Utils;
using Godot;

namespace CSVM.Effects;

/// <summary>The GPU half of a <see cref="Puffer"/>: live particles in, draw calls out. The seam
/// exists so the emitter's three modes are reachable by a test, which a real <see cref="MultiMesh"/>
/// is not. The atlas is built above this seam, in <c>Puffer.Create</c>, and passed to the renderer's
/// constructor, so a <c>Puffer</c> needs no <c>TextureArchive</c> below it.
/// Per frame: <see cref="Write"/> for indices <c>0 … liveCount-1</c>, packed and ascending, then one
/// <see cref="Show"/>. Slots past <c>liveCount</c> keep their last value and simply aren't
/// drawn.</summary>
public interface IEmitterRenderer
{
    /// <summary>Sizes the draw pool at <paramref name="capacity"/> particles and attaches whatever
    /// draws under <paramref name="owner"/>. Called once, from the emitter's own init.
    /// <paramref name="cullMargin"/> pads the frustum test for billboarding, which moves vertices
    /// off the pool's computed AABB.</summary>
    void Attach(Node3D owner, int capacity, float cullMargin);

    /// <summary>Re-sizes the draw pool to <paramref name="capacity"/> slots, keeping nothing: the
    /// emitter rewrites every live slot before the next <see cref="Show"/>. A continuous emitter
    /// calls this when its authored emission outgrows the pool it was sized with.</summary>
    void Grow(int capacity);

    /// <summary>The cloud band's midpoint for this frame's writes, in the owner's own Y, or null
    /// where nothing is gated. A particle draws only for cameras on its own side of it
    /// (<see cref="Mech3.Scene.ZoneGate.PointZone"/>). Called once per frame, before the writes.</summary>
    void SetBandMidpoint(float? localY);

    /// <summary>One live particle's state this frame: world <paramref name="position"/>, uniform
    /// <paramref name="size"/>, atlas column <paramref name="frame"/>, <paramref name="alpha"/>
    /// envelope, ramp <paramref name="color"/> and the share of its life lived, <paramref name="lifeFrac"/>.</summary>
    void Write(int index, Vector3 position, float size, float frame, float alpha, Color color, float lifeFrac);

    /// <summary>Publishes the frame: the first <paramref name="liveCount"/> written slots draw.</summary>
    void Show(int liveCount);
}

/// <summary>The real renderer: camera-facing quads in a <see cref="MultiMesh"/> (one draw call), each showing the
/// flipbook column its custom data names, additive or mixed.
/// ⚠ Blend belongs to the TEXTURE, not to the emitter, so this type takes one verdict per atlas
/// column rather than one per emitter. A column set that disagrees draws as two MultiMeshes, one
/// per blend, and each particle goes to the one its current column names. The verdict itself is
/// read off the texture header in <c>Puffer.Create</c>, which is what keeps this seam free of
/// <c>TextureArchive</c>. Enhanced Graphics adds one per-column ALBEDO gain so the fire flipbook
/// blooms (<see cref="IsFireSprite"/>), and one mark for the smoke sprites' sun grade
/// (<see cref="IsSmokeSprite"/>). The faithful text carries neither, and reads the world light
/// at a generated biome's night alone (<see cref="NightLit"/>).</summary>
public sealed class MultiMeshEmitterRenderer : IEmitterRenderer
{
    // The original's DX7 device mixes framebuffer bytes, and this alpha makes Godot's linear mix land
    // on that byte over the opaque background. ⚠ Do not drop it for the raw alpha: a linear-space
    // mix draws a near-black plume at about half the original's darkening. Keep it a convex mix:
    // an additive form blows a stack of light sprites out to white. ⚠ Take the abs per channel: signed,
    // a grey sprite as bright as a blue sky divides by zero and shows its outline (docs/org/puffer.md).
    // Internal so the head-locked colour quads composite the same way (Display.HeadLockedQuads).
    internal const string GammaMixComposite = """
            vec3 src_g = csky_linear_to_srgb(clamp(ALBEDO, 0.0, 1.0));
            vec3 dst_l = clamp(texture(screen_texture, SCREEN_UV).rgb, 0.0, 1.0);
            vec3 dst_g = csky_linear_to_srgb(dst_l);
            vec3 out_g = src_g * ALPHA + dst_g * (1.0 - ALPHA);
            vec3 src_l = csky_srgb_to_linear(src_g);
            vec3 luma = vec3(0.2126, 0.7152, 0.0722);
            float span = dot(abs(src_l - dst_l), luma);
            float moved = dot(abs(csky_srgb_to_linear(out_g) - dst_l), luma);
            ALBEDO = src_l;
            ALPHA = span > 1e-4 ? clamp(moved / span, 0.0, 1.0) : ALPHA;
""";

    /// <summary>Enhanced only: the volumetric slab's transmittance from the eye to the instance, which every
    /// sprite drawn over the slab multiplies its alpha by. It reads exactly 1 with no slab drawing
    /// (csky_pc_veil_at). The declaration goes before <c>vertex()</c> and <see cref="VeilSet"/> inside it.</summary>
    internal const string VeilDecl = "varying flat float v_veil;\n#include \"res://shaders/csky_volumetric_clouds.gdshaderinc\"";

    /// <summary>The <c>vertex()</c> line that sets <see cref="VeilDecl"/>'s varying.</summary>
    internal const string VeilSet = "v_veil = csky_pc_veil_at(CAMERA_POSITION_WORLD, MODEL_MATRIX[3].xyz);";

    /// <summary><see cref="VeilDecl"/> for what dims by the slab toward the sun rather than at its own
    /// pixel: the flare's rings and the sun wash. It adds the slab's live tune, whose z is how far its
    /// march reaches; the shader declares <c>sun_dir</c> itself.</summary>
    internal const string SunVeilDecl = VeilDecl + "\nglobal uniform vec4 csky_pc_trace_look;";

    private const string ShaderCode = """
        shader_type spatial;
        render_mode BLEND_MODE, unshaded, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;
        #include "res://shaders/csky_srgb.gdshaderinc"
        #include "res://shaders/csky_atmosphere.gdshaderinc"

        uniform sampler2D atlas : source_color, filter_linear, repeat_disable;
        uniform float frame_count = 1.0;
        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;
        SCREEN_UNIFORM

        varying flat float v_frame;
        varying flat float v_alpha;
        varying flat vec4 v_color;
        GAIN_DECL

        void vertex() {
            // Billboard the instance quad toward the camera, keeping its per-instance scale
            // (Godot's billboard_keep_scale, done by hand because this is a MultiMesh).
            MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
                INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
            MODELVIEW_MATRIX[0] *= length(MODEL_MATRIX[0].xyz);
            MODELVIEW_MATRIX[1] *= length(MODEL_MATRIX[1].xyz);
            MODELVIEW_MATRIX[2] *= length(MODEL_MATRIX[2].xyz);
            v_frame = INSTANCE_CUSTOM.x;
            v_alpha = INSTANCE_CUSTOM.y;
            v_color = COLOR;
            GAIN_SET
        }

        void fragment() {
            float col = floor(v_frame + 0.5);
            vec2 uv = vec2((UV.x + col) / frame_count, UV.y);
            vec4 t = texture(atlas, uv);
            // fade to nothing at the quad rim: some source frames leak bright pixels
            // to their border (fire_f01 edge maxes at 247), which otherwise paints
            // faint additive rectangles over dark ground on large grown quads
            vec2 rim = smoothstep(vec2(0.0), vec2(0.12), UV)
                     * smoothstep(vec2(0.0), vec2(0.12), vec2(1.0) - UV);
            // Soft particles: fade alpha over the last ~1.5 m before the scene depth, so a tilted
            // billboard doesn't hard-cut into the terrain. Disabled for the smokeball, which sits on
            // the ground and would otherwise fade every fresh puff to invisible.
            float scene_raw = texture(depth_texture, SCREEN_UV).r;
            vec4 unproj = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, scene_raw, 1.0);
            float scene_z = unproj.z / unproj.w;
            float soft = SOFT_EXPR;
            // The COLORS ramp is authored in DX7 framebuffer bytes, the same gamma-space
            // modulate every fullbright pass linearises (csky_srgb.gdshaderinc); multiplied in
            // raw it draws two shades too pale. White, the ramp-less case, is a fixed point.
            ALBEDO = t.rgb * csky_srgb_to_linear(v_color.rgb)GAIN_MUL;SHADE_BLOCK
            // The mission's own distance fog, the cylinder every world surface takes. FOG_TARGET is
            // what this blend leaves at full fog: the sky's colour where the quad replaces the
            // background, nothing where it only adds to one already fogged (org/puffer.md).
            vec3 fog_world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
            ALBEDO = mix(ALBEDO, FOG_TARGET, csky_fog_amount(fog_world, CAMERA_POSITION_WORLD));
            ALPHA = t.a * v_alpha * v_color.a * rim.x * rim.y * softVEIL_MUL;
            COMPOSITE
        }
        """;

    // Enhanced mode's smoke grade, emitted into the mix variant's fragment() at 4 spaces so it sits
    // inside the function; the amplitudes below are substituted in. The whole term hangs off the
    // per-column mark, so a mix layer drawing splashes or sparks pays one comparison and no more.
    private const string SmokeShadeTemplate = """
        if (v_shade > 0.0) {
            // The billboard's right and up ARE the camera's, since vertex() built the quad from
            // them, so the sun direction projects into the sprite's own UV with two dots. UV runs
            // down the quad, which is what the negation answers.
            vec2 sun_q = vec2(dot(csky_sun_dir, INV_VIEW_MATRIX[0].xyz),
                              -dot(csky_sun_dir, INV_VIEW_MATRIX[1].xyz));
            float across = clamp(dot(UV - vec2(0.5), sun_q) * 2.0, -1.0, 1.0);
            ALBEDO = min(ALBEDO * (1.0 + v_shade * GRADIENT * across), vec3(CEILING));
        }
        """;

    // Enhanced mode only: what a fire-flipbook column's ALBEDO is multiplied by, so its hot texels
    // clear the 1.0 glow threshold EnhancedLook.ApplyEnvironment sets. Godot discards EMISSION on
    // an `unshaded` material, so this arm reaches the HDR buffer by scaling colour, as
    // SceneBuilder's glow arms do. TUNE, owed the user's eye. The gain is uniform and the
    // flipbook's own authored brightness falloff decides which frames halo (docs/org/textures.md).
    private const float EnhancedFireGain = 2.0f;

    // Enhanced mode only, and only on the columns IsSmokeSprite names: how far the sun side of a
    // puff brightens and its far side darkens, as a fraction of the sprite's own colour. TUNE,
    // owed the user's eye. ⚠ Do not add the cloud cards' transmission rim beside it: measured on
    // these masks it moves 4 of 255 levels at a backlit pose and costs three texture taps a
    // fragment (docs/org/textures.md).
    private const float EnhancedSmokeGradient = 0.2f;

    // TUNE, enhanced only: the ceiling a graded smoke texel is clamped to. smoke101's own texels
    // already reach 1.0 (docs/org/textures.md). A lift without this would cross the glow threshold
    // EnhancedLook.ApplyEnvironment reserves for the fire flipbook.
    private const float EnhancedSmokeCeiling = 0.98f;

    // Enhanced only: the composite clamps ALBEDO to 1.0, which would cut the fire gain's glow,
    // since every puffer sprite alpha-mixes. The overshoot is carried past the clamp and added back.
    private const string EnhancedMixComposite =
        "vec3 hdr_over = max(ALBEDO - vec3(1.0), vec3(0.0));\n" + GammaMixComposite + "\n    ALBEDO += hdr_over;";

    // Enhanced, over the slab only: the march's trace in its two fixed targets and the camera it traced.
    // Then the slab's light and fog. VolumetricClouds.FollowCamera publishes them and CloudShadow names them.
    private const string SlabTraceDecl = """
        global uniform sampler2D csky_pc_trace_a : filter_linear, repeat_disable;
        global uniform sampler2D csky_pc_trace_b : filter_linear, repeat_disable;
        global uniform vec4 csky_pc_trace_eye;
        global uniform vec4 csky_pc_trace_back;
        global uniform vec2 csky_pc_trace_lens;
        global uniform vec4 csky_pc_trace_amb;
        global uniform vec4 csky_pc_trace_sun;
        global uniform vec4 csky_pc_trace_look;
        global uniform sampler2D csky_pc_march : filter_linear, repeat_disable;
        global uniform vec4 csky_pc_trace_shaft;
        """;

    // The line of GammaMixComposite that reads the background, which the slab text replaces.
    private const string ScreenBackground = "vec3 dst_l = clamp(texture(screen_texture, SCREEN_UV).rgb, 0.0, 1.0);";

    // The flat pose and sun projection read the camera's basis, which under a headset is the head's.
    // The quad would lie in the head's view plane and turn as the head looks about. The stereo text
    // swaps these exact lines for Mech3.Scene.StereoFacing's pose; the xr-sprite-facing suite pins each swap.
    private const string FlatPose = """
            MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
                INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
            MODELVIEW_MATRIX[0] *= length(MODEL_MATRIX[0].xyz);
            MODELVIEW_MATRIX[1] *= length(MODEL_MATRIX[1].xyz);
            MODELVIEW_MATRIX[2] *= length(MODEL_MATRIX[2].xyz);
        """;

    private const string FlatSunProjection = """
            vec2 sun_q = vec2(dot(csky_sun_dir, INV_VIEW_MATRIX[0].xyz),
                              -dot(csky_sun_dir, INV_VIEW_MATRIX[1].xyz));
        """;

    private const string AtmosphereLine = "#include \"res://shaders/csky_atmosphere.gdshaderinc\"";

    // ⚠ Do not composite against the screen copy alone over the slab. The copy predates the slab, so a
    // hull the cloud hides would stamp its outline into the sprite. The background is the slab's cloud as
    // the slab draws it from the trace, lit, with the unmarched rest and the fog (csky_volumetric_clouds.gdshaderinc).
    // Under it shows the share of the copy it lets through. A view the march did not trace keeps the copy (docs/org/puffer.md).
    private static readonly string SlabMixComposite = """
        vec3 slab_bg = vec3(0.0);
            float slab_t = 1.0;
            bool slab_traced = false;
            vec4 trace_eye = csky_pc_trace_eye;
            // Must match the slab quad's eye, or csky_pc_traced_view never matches.
            vec3 cam = (INV_VIEW_MATRIX * vec4(EYE_OFFSET, 1.0)).xyz;
            if (trace_eye.w > 0.0 && csky_pc_traced_view(cam, INV_VIEW_MATRIX, INV_PROJECTION_MATRIX,
                    trace_eye.xyz, csky_pc_trace_back.xyz, csky_pc_trace_lens)) {
                float edge = 1.0 / float(max(textureSize(csky_pc_trace_a, 0).x, 1));
                vec2 trace_uv = vec2(trace_eye.w < 1.0 ? clamp(SCREEN_UV.x, edge, 1.0 - edge) * trace_eye.w : SCREEN_UV.x, SCREEN_UV.y);
                vec4 trace = csky_pc_trace_back.w < 0.5 ? texture(csky_pc_trace_a, trace_uv) : texture(csky_pc_trace_b, trace_uv);
                float scene = csky_pc_slab_scene(scene_raw, SCREEN_UV, INV_PROJECTION_MATRIX, EYE_OFFSET);
                // A scene nearer than the first cloud stands in front of it, as the slab draws it.
                if (scene > trace.a) {
                    vec3 dir = csky_pc_ray_dir(SCREEN_UV, INV_PROJECTION_MATRIX, INV_VIEW_MATRIX, EYE_OFFSET);
                    vec2 span = csky_pc_slab_span(cam, dir, csky_pc_veil.x, csky_pc_veil.y);
                    vec4 look = csky_pc_trace_look;
                    vec4 m = vec4(csky_pc_cloud_light(trace.xy, cam, csky_pc_trace_amb.rgb, csky_pc_trace_amb.w, look.x,
                        csky_pc_trace_sun.rgb, csky_pc_trace_sun.w), trace.z);
                    float t0 = 0.0;
                    if (span.y >= 0.0) {
                        t0 = span.x;
                        m = csky_pc_unmarched(m, cam, dir, span, scene, csky_pc_march_end(span, scene, look.z), look.y, look.z);
                    }
                    float a = 1.0 - m.a;
                    bool behind = csky_pc_fog_behind(scene, span, dir);
                    vec4 shaft = csky_pc_trace_shaft;
                    float march_edge = 1.0 / float(max(textureSize(csky_pc_march, 0).x, 1));
                    float shaft_light = csky_pc_reduced_shafts(csky_pc_march, SCREEN_UV, clamp(SCREEN_UV.x, march_edge, 1.0 - march_edge) * 0.5,
                        span, scene, shaft.y, shaft.x, shaft.z);
                    slab_bg = csky_pc_cloud_fogged(m.rgb, a, cam + dir * t0, cam, look.y, look.z, look.w)
                        + csky_pc_shaft_colour(shaft_light, cam, dir, csky_pc_trace_sun.rgb, shaft.x)
                        + (behind ? (1.0 - a) * csky_fog_color_at(cam) : vec3(0.0));
                    slab_t = behind ? 0.0 : 1.0 - a;
                    slab_traced = true;
                }
            }

        """ + "    " + EnhancedMixComposite.Replace(ScreenBackground, """
            vec3 dst_copy = texture(screen_texture, SCREEN_UV).rgb;
                vec3 dst_l = clamp(slab_traced ? slab_bg + dst_copy * slab_t : dst_copy, 0.0, 1.0);
            """, System.StringComparison.Ordinal);

    // ⚠ Format every amplitude invariantly: a comma decimal separator emits shader text that will
    // not compile, on a German-locale machine only.
    private static readonly string SmokeShadeBody = SmokeShadeTemplate
        .Replace("GRADIENT", Literal(EnhancedSmokeGradient))
        .Replace("CEILING", Literal(EnhancedSmokeCeiling));

    // The original's fire flipbook, the only puffer sprites the enhanced glow pass lifts.
    // ⚠ The additive bit cannot select them: no puffer sprite in any chapter archive carries it
    // (docs/org/textures.md), so blend says nothing about which sprite is a flame. Do not widen
    // this to the white-hot or flare sprites (magnesiumtip, poleflare, exp_yel01, fireflare1);
    // their texels already reach 1.0, so every gun strike and pole lamp would halo.
    private static readonly HashSet<string> FireFlipbook = new(System.StringComparer.OrdinalIgnoreCase)
    {
        "fire_f01", "fire_f02", "fire_f03", "fire_f04", "fire_f05", "fire_f06",
    };

    // The original's smoke sprites, the only puffer columns the enhanced sun grade shades.
    // ⚠ Neither blend nor darkness can select them: no puffer sprite is additive at all
    // (docs/org/textures.md) and the fire flipbook's own tail frames are dark too. Do not widen
    // this to the flipbook, the splashes or the flares; each of those is its own light source and
    // reads wrong graded by a sun outside it.
    private static readonly HashSet<string> SmokeSprites = new(System.StringComparer.OrdinalIgnoreCase)
    {
        "smoke101", "smoke102", "smoke103",
        "thickblksmoke01", "thickblksmoke02", "thickblksmoke03",
    };

    // One compiled Shader per code variant (blend × soft × stereo × over the slab × night), shared by every renderer. A Shader per
    // emitter cost about 6 ms to compile, on every live miss and on each emitter a crash rig builds
    // ahead. ⚠ Keep the graphics mode out of the key. Each variant holds one shader per mode
    // (ShaderTwins), and a live switch moves the materials between them.
    private static readonly Dictionary<(bool Mix, bool Soft, bool Stereo, bool OverSlab, bool Night), Mech3.ModeShader> ShaderVariants = new();

    // One quad for every layer in the process: the mesh is a unit billboard and the per-instance
    // scale lives in the MultiMesh transforms, so nothing about it is per emitter. The material
    // stays per emitter, since it carries that emitter's atlas and would hold it alive past the
    // texture archive it was baked from.
    private static readonly QuadMesh UnitQuad = new() { Size = Vector2.One };

    private readonly ImageTexture _atlas;
    private readonly int _frameCount;
    // One verdict per atlas column, so a flipbook that crosses from a flagged frame to an
    // unflagged one changes blend mid-life exactly as the original does.
    private readonly bool[] _additiveFrames;
    // One ALBEDO multiplier per atlas column under Enhanced, 1.0 on every column the fire set does
    // not name. Write reads the mode per particle, so the faithful path writes 1.0 whatever this
    // holds and a live switch reaches an emitter already alive.
    private readonly float[] _columnGain;
    // One sun-grade amplitude per atlas column under Enhanced, 0 on every column the smoke set does
    // not name. Read per particle beside the gain, for the same reason.
    private readonly float[] _columnShade;
    // Which atlas columns are grey sprites and how bright the ramp ends, for NightShare. Null columns keep every particle unlit.
    private readonly IReadOnlyList<bool>? _greyFrames;
    private readonly float _rampEnd;
    private readonly bool _softParticles;

    // The mixed list and the additive one. Only the blends the column set actually uses are built,
    // so the common uniform case stays at one MultiMesh and one draw call.
    private Layer? _mix;
    private Layer? _add;

    // The same two blends for particles at or above the cloud band's midpoint, which only a camera
    // above the band draws. Built on the first such particle, so an emitter that never climbs
    // through a band keeps one MultiMesh.
    private Layer? _mixAbove;
    private Layer? _addAbove;

    // What Attach was handed, kept to build an above-band list late.
    private Node3D? _owner;
    private int _capacity;
    private float _cullMargin;

    // This frame's band midpoint in the owner's Y, null where nothing is gated.
    private float? _midpoint;

    /// <summary>Builds the renderer for an already-packed <paramref name="atlas"/> of
    /// <paramref name="frameCount"/> side-by-side frames. <paramref name="additiveFrames"/> flags each
    /// column whose texture carries the additive bit, and <paramref name="softParticles"/> enables the depth fade.
    /// The columns <see cref="IsFireSprite"/> and <see cref="IsSmokeSprite"/> named come in <paramref name="fireFrames"/>
    /// and <paramref name="smokeFrames"/>, the colourless sprites in <paramref name="greyFrames"/> with their
    /// <paramref name="rampEnd"/> (<see cref="NightShare"/>). Null columns leave their treatment out.</summary>
    public MultiMeshEmitterRenderer(ImageTexture atlas, int frameCount,
        IReadOnlyList<bool> additiveFrames, bool softParticles,
        IReadOnlyList<bool>? fireFrames = null, IReadOnlyList<bool>? smokeFrames = null,
        IReadOnlyList<bool>? greyFrames = null, float rampEnd = 1f)
    {
        _atlas = atlas;
        _greyFrames = greyFrames;
        _rampEnd = rampEnd;
        _frameCount = frameCount;
        _additiveFrames = new bool[Mathf.Max(1, frameCount)];
        for (int i = 0; i < _additiveFrames.Length && i < additiveFrames.Count; i++)
            _additiveFrames[i] = additiveFrames[i];
        _softParticles = softParticles;
        _columnGain = new float[_additiveFrames.Length];
        _columnShade = new float[_additiveFrames.Length];
        for (int i = 0; i < _columnGain.Length; i++)
        {
            _columnGain[i] = fireFrames != null && i < fireFrames.Count && fireFrames[i] ? EnhancedFireGain : 1f;
            _columnShade[i] = smokeFrames != null && i < smokeFrames.Count && smokeFrames[i] ? 1f : 0f;
        }
    }

    /// <summary>True when the column set spans both blends, so this emitter draws two MultiMeshes
    /// instead of one. Readable so a suite can assert the split without reading pixels.</summary>
    public bool Split => AnyAdditive && !AllAdditive;

    /// <summary>Diagnostics: how many particles the last published frame put in each blend's draw
    /// list, which is how a suite asserts the per-frame routing without reading pixels.</summary>
    public (int Mixed, int Additive) DrawnCounts =>
        ((_mix?.Drawn ?? 0) + (_mixAbove?.Drawn ?? 0), (_add?.Drawn ?? 0) + (_addAbove?.Drawn ?? 0));

    /// <summary>Diagnostics: how many particles the last published frame drew on each side of the
    /// cloud band's midpoint, and the visual layers each side's lists carry.</summary>
    public (int Below, uint BelowLayers, int Above, uint AboveLayers) BandSides =>
        ((_mix?.Drawn ?? 0) + (_add?.Drawn ?? 0), (_mix ?? _add)?.Layers ?? 0u,
         (_mixAbove?.Drawn ?? 0) + (_addAbove?.Drawn ?? 0), (_mixAbove ?? _addAbove)?.Layers ?? 0u);

    /// <summary>Whether every sprite takes the world's light under Enhanced (<see cref="Mech3.PufferState.WorldLit"/>).</summary>
    public bool WorldLit { get; init; }

    /// <summary>Gets or sets the render priority every layer draws at: 0, or past the volumetric slab while
    /// one draws (<c>Session.World.VolumetricClouds</c>). The slab reads opaque depth alone, so drawn later
    /// it would paint its cloud over a puffer in front of it. Each layer takes a change, and a mix layer its slab text, on its next publish.</summary>
    internal static int DrawPriority { get; set; }

    /// <summary>Gets or sets whether the zone in force is a generated biome's night, whose world light Original's mixed
    /// sprites then take by <see cref="NightShare"/> (<c>WeatherRig.ApplyZone</c>). ⚠ Never set it for a chapter's own
    /// night. The original draws its sprites unlit there and dims the data instead (docs/org/puffer.md).</summary>
    internal static bool NightLit { get; set; }

    private bool AnyAdditive
    {
        get
        {
            foreach (bool a in _additiveFrames)
                if (a)
                    return true;
            return false;
        }
    }

    private bool AllAdditive
    {
        get
        {
            foreach (bool a in _additiveFrames)
                if (!a)
                    return false;
            return true;
        }
    }

    /// <summary>Whether a puffer frame is a flame the enhanced glow pass lifts: the original's fire flipbook, or a
    /// flame of our own (<c>Mech3.Generated.GeneratedEffects</c>). Public because <c>Puffer.Create</c> reads the
    /// frame names and this seam deliberately never sees a <c>TextureArchive</c>.</summary>
    public static bool IsFireSprite(string frameName) => FireFlipbook.Contains(frameName) || Mech3.Generated.GeneratedEffects.IsFire(frameName);

    /// <summary>Whether a puffer frame is one of the original's smoke sprites or one of our own, the
    /// columns the enhanced sun grade shades. Public for the same reason as <see cref="IsFireSprite"/>:
    /// <c>Puffer.Create</c> reads the frame names and this seam never sees a
    /// <c>TextureArchive</c>.</summary>
    public static bool IsSmokeSprite(string frameName) => SmokeSprites.Contains(frameName) || Mech3.Generated.GeneratedEffects.IsSmoke(frameName);

    /// <summary>Draws one mixed particle of no size under <paramref name="parent"/>, soft and hard. The sprites' shaders
    /// then compile behind the load screen, not at the first explosion. Call it once the clouds stand (<see cref="DrawPriority"/>).</summary>
    public static void DrawUnseen(Node3D parent)
    {
        var atlas = TextureUpload.Create(1, 1, Image.Format.Rgba8, new byte[4]);
        foreach (bool soft in new[] { false, true })
        {
            var unseen = new MultiMeshEmitterRenderer(atlas, 1, new[] { false }, soft);
            // Godot's largest cull margin, so it draws wherever the flight starts.
            unseen.Attach(parent, 1, 16384f);
            unseen._mix!.Write(Vector3.Zero, 0f, 0f, 0f, Colors.White, 1f, 0f);
            unseen._mix.Publish(1u);
        }
    }

    public void Attach(Node3D owner, int capacity, float cullMargin)
    {
        // Runtime shader/material build, not load-time, a new Puffer's first draw. Usually
        // absorbed into EmitterDirector's EffectPoolMiss scope; fires alone only when nothing else
        // is already open.
        using var _ = PerfSample.Scope(PerfSite.MaterialCreate);
        _owner = owner;
        _capacity = capacity;
        _cullMargin = cullMargin;
        if (!AllAdditive)
            _mix = Layer.Build(this, owner, capacity, cullMargin, additive: false);
        if (AnyAdditive)
            _add = Layer.Build(this, owner, capacity, cullMargin, additive: true);
    }

    public void Grow(int capacity)
    {
        _capacity = Mathf.Max(_capacity, capacity);
        _mix?.Grow(capacity);
        _add?.Grow(capacity);
        _mixAbove?.Grow(capacity);
        _addAbove?.Grow(capacity);
    }

    // ⚠ An emitter whose layers another system moved (an airframe's zone gate, the cockpit's own-view
    // hide) rides that system. Splitting it by height would undo the other's verdict.
    public void SetBandMidpoint(float? localY) =>
        _midpoint = (_mix ?? _add) is { OwnsLayers: false } ? null : localY;

    public void Write(int index, Vector3 position, float size, float frame, float alpha, Color color, float lifeFrac = 0f)
    {
        // The shader picks its column with the same rounding, so a particle lands in the list that
        // draws the frame it is actually showing.
        int col = Mathf.Clamp(Mathf.FloorToInt(frame + 0.5f), 0, _additiveFrames.Length - 1);
        bool additive = _additiveFrames[col];
        var layer = Mech3.Scene.ZoneGate.PointZone(position.Y, _midpoint) == 2
            ? AboveList(additive)
            : additive ? _add : _mix;
        bool enhanced = GraphicsMode.Enhanced;
        layer?.Write(position, size, frame, alpha, color, enhanced ? (WorldLit ? -1f : _columnGain[col]) : 1f,
            enhanced ? _columnShade[col]
            : NightLit && _greyFrames != null ? NightShare(_greyFrames[col], color, _rampEnd) : 0f);
    }

    public void Show(int liveCount)
    {
        uint below = Mech3.Scene.ZoneGate.PointLayers(_midpoint == null ? -1 : 1);
        uint above = Mech3.Scene.ZoneGate.PointLayers(2);
        _mix?.Publish(below);
        _add?.Publish(below);
        _mixAbove?.Publish(above);
        _addAbove?.Publish(above);
    }

    /// <summary>The <c>vertex()</c> line that sets <see cref="SunVeilDecl"/>'s varying: the slab's
    /// transmittance from <paramref name="eye"/> along <c>sun_dir</c>, one value per quad.</summary>
    internal static string SunVeilSet(string eye) => $"v_veil = csky_pc_veil_at({eye}, {eye} + sun_dir * csky_pc_trace_look.z);";

    /// <summary>How much of the night's world light a particle takes, 0 to 1, read off its sprite and its ramp's colour
    /// now. A coloured sprite is its own light, unless its ramp has gone dark. A grey one is smoke, dust or spray, unless
    /// it glows. It glows under a flame-coloured ramp, and under one that dies down: a colour stronger than all the
    /// brightness the ramp ends at (<paramref name="rampEnd"/>). The measured gaps are in docs/org/puffer.md.</summary>
    internal static float NightShare(bool grey, Color ramp, float rampEnd)
    {
        float most = Mathf.Max(ramp.R, Mathf.Max(ramp.G, ramp.B)), least = Mathf.Min(ramp.R, Mathf.Min(ramp.G, ramp.B));
        if (!grey)
            return 1f - Mathf.Clamp((most - 0.1f) / 0.4f, 0f, 1f);
        float flame = (Mathf.Max(ramp.R, ramp.G) + ramp.R - ramp.B - 1.05f) / 0.27f;
        float dying = (((most - least) / Mathf.Max(rampEnd, 0.08f)) - 0.75f) / 0.25f;
        return 1f - Mathf.Clamp(Mathf.Max(flame, dying), 0f, 1f);
    }

    // One variant's text under a graphics mode, a pure function of its six arguments. The stereo
    // text is the flat one with its pose and sun projection swapped, so the flat text never moves.
    internal static string VariantCode(bool mix, bool soft, bool enhanced, bool stereo, bool overSlab = false, bool night = false)
    {
        string code = FlatCode(mix, soft, enhanced, overSlab, night);
        if (!stereo)
            return code;
        bool shaded = enhanced && mix;
        string pose = Mech3.Scene.StereoFacing.PoseLines("    ")
            + (shaded ? "\n    v_sun_q = vec2(dot(csky_sun_dir, face[0]), -dot(csky_sun_dir, face[1]));" : "");
        code = code
            .Replace(AtmosphereLine, AtmosphereLine + "\n" + Mech3.Scene.StereoFacing.Include)
            .Replace(FlatPose, pose);
        return shaded
            ? code.Replace("varying flat float v_shade;", "varying flat float v_shade;\nvarying flat vec2 v_sun_q;")
                .Replace(FlatSunProjection, "    vec2 sun_q = v_sun_q;")
            : code;
    }

    private static string Literal(float value)
        => value.ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture);

    private static Mech3.ModeShader ShaderFor(bool mix, bool soft)
    {
        Mech3.ShaderTwins.EnsureCurrent();
        bool stereo = Mech3.Scene.StereoFacing.Live;
        // Only the mix text changes over the slab, so an additive layer keeps one key.
        bool overSlab = mix && DrawPriority != 0;
        bool night = mix && NightLit;
        if (!ShaderVariants.TryGetValue((mix, soft, stereo, overSlab, night), out var twins))
        {
            ShaderVariants[(mix, soft, stereo, overSlab, night)] = twins = Mech3.ShaderTwins.Make(
                () => VariantCode(mix, soft, GraphicsMode.Enhanced, stereo, overSlab, night), "emitter",
                $"emitter:{(mix ? "mix" : "add")}{(soft ? "-soft" : "")}{(stereo ? "-stereo" : "")}{(overSlab ? "-slab" : "")}{(night ? "-night" : "")}");
        }
        return twins;
    }

    // One variant's flat text under a graphics mode, a pure function of its five arguments.
    private static string FlatCode(bool mix, bool soft, bool enhanced, bool overSlab, bool night)
    {
        // The sun grade is the mix variant's alone, since the smoke sprites all alpha-mix. An
        // additive quad only brightens what is behind it: darkening its far side would subtract
        // nothing, and lighting its near side would double the glow.
        bool shaded = enhanced && mix;
        // The faithful text and every text drawn with no slab standing stay byte for byte.
        bool traced = shaded && overSlab;
        // Original at a biome's night. The light multiplies ahead of the fog, as the ground takes it.
        bool lit = night && mix && !enhanced;
        // A mixed quad stands in for the background, so full fog leaves the sky's fog colour,
        // the world's own answer. An additive one only brightens a background that already
        // carries that colour, so full fog leaves nothing to add.
        var code = ShaderCode
            .Replace("BLEND_MODE", mix ? "blend_mix" : "blend_add")
            .Replace("SCREEN_UNIFORM", mix
                ? "uniform sampler2D screen_texture : hint_screen_texture, filter_nearest;" : "")
            .Replace("COMPOSITE", !mix ? "" : traced ? SlabMixComposite : enhanced ? EnhancedMixComposite : GammaMixComposite)
            .Replace("FOG_TARGET", mix ? "csky_fog_color_at(CAMERA_POSITION_WORLD)" : "vec3(0.0)")
            .Replace("SOFT_EXPR", soft ? "clamp((VERTEX.z - scene_z) / 1.5, 0.0, 1.0)" : "1.0")
            // ⚠ Off a biome's night the faithful text carries no factor at all, not a factor of one.
            // A chapter must compile the same text with and without this feature. GAIN_MUL sits before
            // the fog mix, so a fogged fireball dims instead of blooming through the wall.
            .Replace("GAIN_DECL", enhanced
                ? "varying flat float v_gain;" + (shaded ? "\nvarying flat float v_shade;" : "") + "\n" + VeilDecl
                    + (traced ? "\n" + SlabTraceDecl : "")
                : lit ? "varying flat float v_lit;" : "")
            .Replace("GAIN_SET", enhanced
                ? "v_gain = INSTANCE_CUSTOM.z < 0.0 ? csky_world_light_at(CAMERA_POSITION_WORLD) : INSTANCE_CUSTOM.z;" + (shaded ? "\n    v_shade = INSTANCE_CUSTOM.w;" : "") + "\n    " + VeilSet
                : lit ? "v_lit = mix(1.0, csky_world_light_at(CAMERA_POSITION_WORLD), INSTANCE_CUSTOM.w);" : "")
            .Replace("GAIN_MUL", enhanced ? " * v_gain" : lit ? " * v_lit" : "")
            .Replace("VEIL_MUL", enhanced ? " * v_veil" : "")
            // The hole is empty AND at end of line on every other variant, so their text stays
            // byte for byte. The sun direction it reads is csky_atmosphere's, in every variant.
            .Replace("SHADE_BLOCK", shaded ? "\n" + SmokeShadeBody : "");
        return code;
    }

    // The above-band list of one blend, built on first use. Null before Attach, like the others.
    private Layer? AboveList(bool additive)
    {
        if (_owner == null)
            return null;
        if (additive)
            return _addAbove ??= Layer.Build(this, _owner, _capacity, _cullMargin, additive: true);
        return _mixAbove ??= Layer.Build(this, _owner, _capacity, _cullMargin, additive: false);
    }

    // One blend's draw list. The write cursor counts up across a frame's writes and is published
    // and reset by Show, so neither half has to know the emitter's own packed indices.
    private sealed class Layer
    {
        // Floats per instance in the engine's buffer: a 3x4 transform, the colour, then the custom data.
        private const int Stride = 20;

        private MultiMeshInstance3D _mmi = null!;
        private MultiMesh _mm = null!;
        private ShaderMaterial _material = null!;
        private int _written;

        // The priority and the night the material last took, kept so a frame asks the engine nothing.
        private int _priority;
        private bool _night;

        // Whether this list mixes, and whether its particles fade softly into the scene: the key its text answers to.
        private bool _mixes;
        private bool _soft;

        // The frame's instances, handed to the engine in one call by Publish. Three engine calls per
        // particle cost a busy dogfight's opening seconds about 2.4 ms a frame.
        private float[] _buffer = [];

        // The buffer's size and the count last published, kept here so a frame asks the engine
        // for neither.
        private int _capacity;
        private int _shown;

        // The mask this list last wrote, starting at the engine's default layer 1.
        private uint _ownLayers = 1u;

        public int Drawn { get; private set; }

        public uint Layers => _mmi?.Layers ?? 0u;

        // Whether the node still carries the mask this list last wrote. Once another system writes
        // one, the list never writes again.
        public bool OwnsLayers => _mmi == null || _mmi.Layers == _ownLayers;

        public static Layer Build(MultiMeshEmitterRenderer owner, Node3D parent, int capacity,
            float cullMargin, bool additive)
        {
            var mat = Mech3.ShaderTwins.Follow(new ShaderMaterial(), ShaderFor(!additive, owner._softParticles));
            mat.SetShaderParameter("atlas", owner._atlas);
            mat.SetShaderParameter("frame_count", (float)owner._frameCount);
            mat.RenderPriority = DrawPriority;
            var layer = new Layer { _material = mat, _priority = DrawPriority, _night = NightLit, _mixes = !additive, _soft = owner._softParticles };
            layer._mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                UseColors = true,
                Mesh = UnitQuad,
                InstanceCount = capacity,
                VisibleInstanceCount = 0,
            };
            layer._capacity = capacity;
            layer._buffer = new float[capacity * Stride];
            layer.KeepCpuCopy();
            layer._mmi = new MultiMeshInstance3D
            {
                Multimesh = layer._mm,
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                // billboarding moves verts off the MultiMesh's computed AABB, pad culling; the
                // margin covers the largest tuned size any spawn path could produce
                ExtraCullMargin = cullMargin,
                // ⚠ Do not switch this to node-origin sorting; a trail emitter's node sits at the
                // world origin. Godot's default, pinned because the between-emitter half of the
                // original's depth sort rides on it (docs/org/textures.md)
                SortingUseAabbCenter = true,
            };
            parent.AddChild(layer._mmi);
            return layer;
        }

        public void Grow(int capacity)
        {
            // Setting InstanceCount reallocates the buffer and clears every slot; the emitter's next
            // frame writes all its live ones back before Show, so nothing drawn is lost for longer.
            if (_mm != null && capacity > _capacity)
            {
                _mm.VisibleInstanceCount = 0;
                _shown = 0;
                _mm.InstanceCount = capacity;
                _capacity = capacity;
                System.Array.Resize(ref _buffer, capacity * Stride);
                KeepCpuCopy();
            }
        }

        public void Write(Vector3 position, float size, float frame, float alpha, Color color,
            float gain, float mark)
        {
            if (_mm == null || _written >= _capacity)
                return;
            int at = _written++ * Stride;
            var b = _buffer;
            // A uniform scale and an origin, row by row: the transform the per-instance write took.
            b[at] = size;
            b[at + 1] = 0f;
            b[at + 2] = 0f;
            b[at + 3] = position.X;
            b[at + 4] = 0f;
            b[at + 5] = size;
            b[at + 6] = 0f;
            b[at + 7] = position.Y;
            b[at + 8] = 0f;
            b[at + 9] = 0f;
            b[at + 10] = size;
            b[at + 11] = position.Z;
            b[at + 12] = color.R;
            b[at + 13] = color.G;
            b[at + 14] = color.B;
            b[at + 15] = color.A;
            b[at + 16] = frame;
            b[at + 17] = alpha;
            b[at + 18] = gain;
            b[at + 19] = mark;
        }

        public void Publish(uint layers)
        {
            if (_priority != DrawPriority || _night != NightLit)
            {
                (_priority, _night) = (DrawPriority, NightLit);
                _material.RenderPriority = _priority;
                // The mix text answers whether a slab stands and whether it is a biome's night (ShaderFor).
                if (_mixes)
                    Mech3.ShaderTwins.Follow(_material, ShaderFor(true, _soft));
            }
            // Written only on a change, like the count below, and never over another system's mask.
            if (_mmi != null && _ownLayers != layers && OwnsLayers)
            {
                _mmi.Layers = layers;
                _ownLayers = layers;
            }
            // The buffer must cover the whole capacity; the slots past the cursor are not drawn.
            if (_mm != null && _written > 0)
                _mm.Buffer = _buffer;
            // Written only on a change: every idle emitter publishes 0 every frame, and each write
            // is an engine call.
            if (_mm != null && _written != _shown)
            {
                _mm.VisibleInstanceCount = _written;
                _shown = _written;
            }
            Drawn = _written;
            _written = 0;
        }

        // ⚠ Keep this after every allocation. One per-instance write gives the renderer a CPU copy,
        // which keeps the bounds (the between-emitter sort key) over the visible instances alone.
        private void KeepCpuCopy() => _mm.SetInstanceCustomData(0, default);
    }
}
