using System;
using System.Threading.Tasks;
using CSVM.Mech3;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Effects;

/// <summary>One draw list of the enhanced presentation's smoke: billboards that play the flipbook
/// <c>data/air_blast/bake.py</c> simulates, lit from six sides by the zone's sun and sky. Its owner moves the puffs and
/// puts them here each frame, farthest first (<see cref="AirBlasts"/>, <see cref="BakedSmokeRenderer"/>).</summary>
internal sealed partial class BakedSmoke : MultiMeshInstance3D
{
    /// <summary>The seconds baked, as in the shader, and how many takes of them there are.</summary>
    public const float Seconds = 3.6f;

    /// <inheritdoc cref="Seconds"/>
    public const int Takes = 3;

    /// <summary>The smoke of burning fuel, linear.</summary>
    public static readonly Color Soot = new(0.073f, 0.064f, 0.059f);

    internal const string ShaderCode = """
        shader_type spatial;
        render_mode blend_premul_alpha, unshaded, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;
        #include "res://shaders/csky_atmosphere.gdshaderinc"
        FACADE_INCLUDE

        uniform sampler2D tex_a : filter_linear_mipmap, repeat_disable;
        uniform sampler2D tex_b : filter_linear_mipmap, repeat_disable;
        uniform sampler2D tex_motion : filter_linear, repeat_disable;
        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;
        // Per puff: age in bake seconds, width in metres, roll, and its take from 1, negative where mirrored.
        varying flat vec4 v_puff;
        // Its fire (negative: how far its colour is a light of its own), its alpha and how near the eye is to it.
        varying flat vec3 v_gain;
        varying flat vec3 v_tint;
        varying flat vec3 v_sun;
        VEIL_DECL

        const vec2 GRID = vec2(8.0, 8.0);
        const float TAKES = 3.0;
        const float LAST = 63.0;
        // bake.py's: the seconds baked, the exponent frames are spaced by, and what a full motion texel means.
        const float LIFE = 3.6;
        const float EARLY = 1.6;
        const float REACH = 0.0135;
        const vec3 SOOT = vec3(0.073, 0.064, 0.059);
        const float SUN_GAIN = 2.2;
        const float SKY_GAIN = 1.25;

        // The zone's authored light at half its colour, at the level its ground is lit with. The level is tuned per
        // zone and the authored one is not: the night city's is a day's. The tuned colours are for grass and rock.
        vec3 lit(vec3 authored, float level) {
            return mix(vec3(1.0), authored / max(dot(authored, vec3(0.2126, 0.7152, 0.0722)), 1e-3), 0.5) * level;
        }

        void vertex() {
            v_puff = INSTANCE_CUSTOM;
            float width = v_puff.y;
            vec3 centre = MODEL_MATRIX[3].xyz;
            // Upright in the world, never in the camera, so the smoke does not roll with a banking view.
            mat3 face = csky_facade_spherical(centre, CAMERA_POSITION_WORLD);
            vec3 right = face[0] * cos(v_puff.z) + face[1] * sin(v_puff.z);
            vec3 up = cross(face[2], right);
            v_sun = vec3(dot(csky_sun_dir, right) * sign(v_puff.w), dot(csky_sun_dir, up), dot(csky_sun_dir, face[2]));
            // A small puff thins from further off than a wide one: a rocket's trail starts beside the pilot who fired it.
            v_gain = vec3(COLOR.rg, smoothstep(width * 0.3, max(width, min(width * 6.0, 16.0)), length(CAMERA_POSITION_WORLD - centre)));
            // Three bytes in one float, each a root, which keeps the steps between dark tints small (Put).
            v_tint = vec3(floor(COLOR.a / 65536.0), floor(mod(COLOR.a, 65536.0) / 256.0), mod(COLOR.a, 256.0)) / 255.0;
            v_tint *= v_tint;
            // The cloud band's gate, puff by puff: a trail can fall through the band (ZoneGate.PointLayers).
            uint layers = COLOR.b < 0.5 ? 1u : COLOR.b < 1.5 ? BELOW_BAND : ABOVE_BAND;
            VERTEX = (CAMERA_VISIBLE_LAYERS & layers) == 0u ? vec3(0.0) : (right * VERTEX.x + up * VERTEX.y) * width;
            VEIL_SET
        }

        vec2 tile(float frame, vec2 q) {
            q = clamp(q, vec2(0.004), vec2(0.996));
            return (vec2(mod(frame, GRID.x), floor(frame / GRID.x) + (abs(v_puff.w) - 1.0) * GRID.y) + q) / vec2(GRID.x, GRID.y * TAKES);
        }

        void fragment() {
            float age = v_puff.x;
            float at = pow(clamp(age / LIFE, 0.0, 1.0), 1.0 / EARLY) * LAST;
            float i0 = floor(at);
            float i1 = min(i0 + 1.0, LAST);
            float k = at - i0;
            vec2 q = vec2(v_puff.w > 0.0 ? UV.x : 1.0 - UV.x, UV.y);
            vec2 dx = dFdx(q) / vec2(GRID.x, GRID.y * TAKES);
            vec2 dy = dFdy(q) / vec2(GRID.x, GRID.y * TAKES);
            // Each frame is pulled along its own motion toward the moment between the two.
            vec2 m0 = (texture(tex_motion, tile(i0, q)).rg - vec2(0.50196)) * 2.0 * REACH;
            vec2 m1 = (texture(tex_motion, tile(i1, q)).rg - vec2(0.50196)) * 2.0 * REACH;
            vec2 u0 = tile(i0, q - m0 * k);
            vec2 u1 = tile(i1, q + m1 * (1.0 - k));
            vec4 a = mix(textureGrad(tex_a, u0, dx, dy), textureGrad(tex_a, u1, dx, dy), k);
            vec4 b = mix(textureGrad(tex_b, u0, dx, dy), textureGrad(tex_b, u1, dx, dy), k);

            vec3 w = v_sun * v_sun;
            float sun = w.x * (v_sun.x > 0.0 ? a.r : b.r) + w.y * (v_sun.y > 0.0 ? a.g : b.g) + w.z * (v_sun.z > 0.0 ? b.b : a.b);
            float sky = a.g * 0.45 + (a.r + b.r + b.b) * 0.15 + b.g * 0.1;
            vec3 smoke = v_tint * (lit(csky_sun_diffuse_rgb, csky_vegetation_sun.y) * sun * SUN_GAIN
                + lit(csky_sun_ambient_rgb, csky_vegetation_sun.x) * sky * SKY_GAIN + vec3(max(-v_gain.r, 0.0)));
            // The gas still hot inside glows through its creases: the blurred heat fills them.
            float glow = max(v_gain.r, 0.0);
            float wide = textureLod(tex_b, mix(u0, u1, step(0.5, k)), 4.0).a;
            float young = 1.0 - smoothstep(0.3, 0.62, age);
            float burning = 1.0 - smoothstep(0.6, 1.4, age);
            float heat = mix(b.a * b.a, wide * wide, mix(0.4 + 0.25 * burning, 0.85, young));
            // What is not burning yet does not show while the flame is all there is.
            a.a *= mix(1.0, smoothstep(0.02, 0.22, heat), young * glow);
            vec3 fire = glow * vec3(pow(heat, 1.05) * 3.9, pow(heat, 1.75) * 2.3, pow(heat, 3.0) * 0.6) * smoothstep(0.0, 0.5, a.a) * (1.0 + 0.5 * young + 0.7 * burning);
            // Soot is darkest where it is thin. Pale or coloured smoke is not.
            float pale = smoothstep(0.08, 0.25, max(v_tint.r, max(v_tint.g, v_tint.b)));
            smoke *= mix(0.2 + 0.8 * a.a * a.a, 1.0, pale) * (1.0 - 0.85 * glow * smoothstep(0.02, 0.35, heat));
            smoke += SOOT * glow * vec3(1.0, 0.30, 0.06) * sqrt(heat) * 0.35;

            vec4 scene = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth_texture, SCREEN_UV).r, 1.0);
            float soft = clamp((VERTEX.z - scene.z / scene.w) / (v_puff.y * 0.1) + 0.35, 0.0, 1.0);
            vec2 rim = smoothstep(vec2(0.0), vec2(0.08), UV) * smoothstep(vec2(0.0), vec2(0.08), vec2(1.0) - UV);
            float fade = v_gain.g * v_gain.b * rim.x * rim.y * soft * v_veil * (1.0 - smoothstep(0.8, 1.0, age / LIFE));
            float fog = csky_fog_amount((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, CAMERA_POSITION_WORLD);
            smoke = mix(smoke, csky_fog_color_at(CAMERA_POSITION_WORLD), fog);
            ALBEDO = (smoke * a.a + fire * (1.0 - fog)) * fade;
            ALPHA = a.a * fade;
        }
        """;

    private const string Folder = "res://data/air_blast";

    // Floats per instance in the engine's buffer: a 3x4 transform, the colour, then the custom data.
    private const int Stride = 20;

    // Read once per process: the pictures are the same for every session.
    private static (Texture2D A, Texture2D B, Texture2D Motion)? _pictures;
    private static Shader? _shader;
    private static QuadMesh? _quad;

    private readonly ShaderMaterial _material;
    private float[] _buffer = Array.Empty<float>();

    public BakedSmoke(int capacity)
    {
        _material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code() } };
        var (a, b, motion) = _pictures ??= ReadPictures();
        _material.SetShaderParameter("tex_a", a);
        _material.SetShaderParameter("tex_b", b);
        _material.SetShaderParameter("tex_motion", motion);
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            UseColors = true,
            Mesh = _quad ??= new QuadMesh(),
        };
        Resize(capacity);
        // Never culled: a trail is hundreds of metres long, and puffs off the screen cost next to nothing.
        CustomAabb = new Aabb(Vector3.One * -16384f, Vector3.One * 32768f);
        Layers = ZoneGate.PointLayers(-1) | ZoneGate.PointLayers(1) | ZoneGate.PointLayers(2);
        MaterialOverride = _material;
        CastShadow = ShadowCastingSetting.Off;
        // It sorts from its node, which Show stands on the farthest puff.
        SortingUseAabbCenter = false;
        TopLevel = true;
    }

    /// <summary>The smoke shader's text. One text serves the flat view and a headset, since its pose never reads the camera's basis.</summary>
    public static string Code() => ShaderCode
        .Replace("FACADE_INCLUDE", StereoFacing.Include, StringComparison.Ordinal)
        .Replace("VEIL_DECL", MultiMeshEmitterRenderer.VeilDecl, StringComparison.Ordinal)
        .Replace("VEIL_SET", MultiMeshEmitterRenderer.VeilSet, StringComparison.Ordinal)
        .Replace("BELOW_BAND", $"{ZoneGate.PointLayers(1)}u", StringComparison.Ordinal)
        .Replace("ABOVE_BAND", $"{ZoneGate.PointLayers(2)}u", StringComparison.Ordinal);

    /// <summary>Makes room for <paramref name="capacity"/> puffs. What was put before is gone.</summary>
    public void Resize(int capacity)
    {
        Multimesh.VisibleInstanceCount = 0;
        Multimesh.InstanceCount = capacity;
        _buffer = new float[capacity * Stride];
    }

    /// <summary>Puts one puff <paramref name="age"/> seconds into the bake at <paramref name="at"/>, in metres from the point
    /// <see cref="Show"/> is given. The <paramref name="take"/> counts from 1 and is negative where mirrored. A negative
    /// <paramref name="fire"/> is how far the <paramref name="tint"/>, which is linear, is a light of its own.
    /// The <paramref name="zone"/> is the cloud band's side, below 1 for none.</summary>
    public void Put(int index, Vector3 at, float age, float width, float roll, int take, float fire, float alpha, int zone, Color tint)
    {
        static float Byte(float linear) => MathF.Round(MathF.Sqrt(Math.Clamp(linear, 0f, 1f)) * 255f);

        int i = index * Stride;
        var b = _buffer;
        b[i] = b[i + 5] = b[i + 10] = 1f;
        b[i + 3] = at.X;
        b[i + 7] = at.Y;
        b[i + 11] = at.Z;
        b[i + 12] = fire;
        b[i + 13] = alpha;
        b[i + 14] = Math.Max(0, zone);
        b[i + 15] = (((Byte(tint.R) * 256f) + Byte(tint.G)) * 256f) + Byte(tint.B);
        b[i + 16] = age;
        b[i + 17] = width;
        b[i + 18] = roll;
        b[i + 19] = take;
    }

    /// <summary>Draws the first <paramref name="count"/> puffs put, about <paramref name="origin"/>.</summary>
    public void Show(int count, Vector3 origin)
    {
        if (_material.RenderPriority != MultiMeshEmitterRenderer.DrawPriority)
            _material.RenderPriority = MultiMeshEmitterRenderer.DrawPriority;
        if (Multimesh.VisibleInstanceCount != count)
            Multimesh.VisibleInstanceCount = count;
        if (count == 0)
            return;
        GlobalTransform = new Transform3D(Basis.Identity, origin);
        Multimesh.Buffer = _buffer;
    }

    private static (Texture2D A, Texture2D B, Texture2D Motion) ReadPictures()
    {
        static Image Read(string name, bool mips)
        {
            var image = new Image();
            if (image.LoadWebpFromBuffer(FileAccess.GetFileAsBytes($"{Folder}/{name}.webp.bin")) != Error.Ok)
                throw new InvalidOperationException($"no readable {Folder}/{name}.webp.bin");
            if (mips)
                image.GenerateMipmaps();
            return image;
        }

        var a = Task.Run(() => Read("smoke_a", mips: true));
        var b = Task.Run(() => Read("smoke_b", mips: true));
        return (TextureUpload.CreateColor(a.Result), TextureUpload.CreateColor(b.Result), TextureUpload.Create(Read("smoke_mv", mips: false)));
    }
}

/// <summary>Draws a <see cref="Puffer"/> as <see cref="BakedSmoke"/>, for a state that names a bake second
/// (<see cref="PufferState.BakedFrom"/>). A particle's sprite number, which it draws at birth and keeps, picks its take,
/// its mirroring and its roll.</summary>
internal sealed class BakedSmokeRenderer(float from) : IEmitterRenderer
{
    // 16. A state names one sprite a look, so every take, mirroring and roll comes up.
    private const int Rolls = GeneratedEffects.BakedLooks / (BakedSmoke.Takes * 2);

    // TUNE. How bright a coloured ramp shines by itself. A rocket's trail is born in its burning motor's colour.
    private const float OwnLight = 0.75f;

    private BakedSmoke _smoke = null!;
    private Vector3 _origin;
    private float? _midpoint;

    public void Attach(Node3D owner, int capacity, float cullMargin)
    {
        _smoke = new BakedSmoke(capacity);
        owner.AddChild(_smoke);
    }

    public void Grow(int capacity) => _smoke.Resize(capacity);

    public void SetBandMidpoint(float? localY) => _midpoint = localY;

    public void Write(int index, Vector3 position, float size, float frame, float alpha, Color color, float lifeFrac)
    {
        if (index == 0)
            _origin = position;
        int look = (int)frame;
        int take = (look % BakedSmoke.Takes) + 1;
        int turn = look / BakedSmoke.Takes;
        float most = Math.Max(color.R, Math.Max(color.G, color.B)), least = Math.Min(color.R, Math.Min(color.G, color.B));
        _smoke.Put(index, position - _origin, from + ((BakedSmoke.Seconds - from) * lifeFrac), size, turn / 2 * (Mathf.Tau / Rolls),
            turn % 2 == 0 ? take : -take, -OwnLight * Math.Clamp(((most - least) * 2.2f) - 0.35f, 0f, 1f), alpha * color.A,
            ZoneGate.PointZone(position.Y, _midpoint), color.SrgbToLinear());
    }

    public void Show(int liveCount) => _smoke.Show(liveCount, _origin);
}
