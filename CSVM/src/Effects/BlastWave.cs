using Godot;

namespace CSVM.Effects;

/// <summary>The pressure wave of a high-explosive rocket or a torpedo under the enhanced presentation, where the original
/// spreads flat rings. It is a ball that rushes out and thins. Its skin bends the picture behind it, carries mist and
/// raises dust, or spray from the water, where it runs over something. One of <see cref="AirBlasts"/>' pool, which starts and steps it.
/// The shader works the ball out for each pixel, so it has no edges, and an eye inside it sees it too.</summary>
internal sealed partial class BlastWave : MeshInstance3D
{
    // The mesh stands a tenth wider than the ball, whose own edge the shader draws.
    private const string Code = """
        shader_type spatial;
        render_mode blend_mix, unshaded, cull_front, depth_draw_never, depth_test_disabled, shadows_disabled, fog_disabled;
        #include "res://shaders/csky_atmosphere.gdshaderinc"
        #include "res://shaders/csky_volumetric_clouds.gdshaderinc"

        uniform sampler2D screen_tex : hint_screen_texture, repeat_disable, filter_linear;
        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;
        instance uniform float strength = 0.0;
        instance uniform float on_water = 0.0;
        // A colour of its own and how strongly it glows in it.
        instance uniform vec4 glow = vec4(1.0, 1.0, 1.0, 0.0);
        varying vec3 at;
        varying flat float v_veil;
        varying float v_clear;

        float hash31(vec3 p) {
            p = fract(p * 0.1031);
            p += dot(p, p.zyx + 31.32);
            return fract((p.x + p.y) * p.z);
        }

        float noise(vec3 p) {
            vec3 i = floor(p);
            vec3 f = fract(p);
            f = f * f * (3.0 - 2.0 * f);
            return mix(mix(mix(hash31(i), hash31(i + vec3(1, 0, 0)), f.x), mix(hash31(i + vec3(0, 1, 0)), hash31(i + vec3(1, 1, 0)), f.x), f.y),
                mix(mix(hash31(i + vec3(0, 0, 1)), hash31(i + vec3(1, 0, 1)), f.x), mix(hash31(i + vec3(0, 1, 1)), hash31(i + vec3(1, 1, 1)), f.x), f.y), f.z);
        }

        float clumps(vec3 p) {
            return smoothstep(0.25, 0.8, 0.65 * noise(p) + 0.35 * noise(p * 2.7));
        }

        // The mist of the skin where the eye passes through it at n. It gathers at the front, which lies along the rim.
        float mist_at(vec3 n, float front, vec3 seed) {
            return front * (0.3 + 0.55 * clumps(n * 5.0 + seed)) + 0.05 + 0.12 * clumps(n * 3.5 - seed) * clumps(n * 9.0 + seed);
        }

        // What it wears of the zone's light where it faces n, at the level the ground is lit with, as BakedSmoke has it.
        vec3 lit(vec3 authored, float level) {
            return mix(vec3(1.0), authored / max(dot(authored, vec3(0.2126, 0.7152, 0.0722)), 1e-3), 0.5) * level;
        }

        vec3 light_at(vec3 n) {
            return lit(csky_sun_diffuse_rgb, csky_vegetation_sun.y) * (0.45 + 0.3 * dot(n, csky_sun_dir)) + lit(csky_sun_ambient_rgb, csky_vegetation_sun.x) * 0.6;
        }

        void vertex() {
            at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            v_veil = csky_pc_veil_at(CAMERA_POSITION_WORLD, MODEL_MATRIX[3].xyz);
            // The picture the skin bends holds no volumetric clouds, so before a cloud it must not bend, or it cuts a hole.
            v_clear = csky_pc_veil_at(CAMERA_POSITION_WORLD, CAMERA_POSITION_WORLD + normalize(at - CAMERA_POSITION_WORLD) * 12000.0);
        }

        void fragment() {
            vec3 centre = MODEL_MATRIX[3].xyz;
            float radius = length(MODEL_MATRIX[0].xyz) * 0.5 / 1.1;
            vec4 scene = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, max(texture(depth_texture, SCREEN_UV).r, 1e-7), 1.0);
            vec3 hit = (INV_VIEW_MATRIX * vec4(scene.xyz / scene.w, 1.0)).xyz - centre;
            vec3 eye = CAMERA_POSITION_WORLD - centre;
            vec3 ray = normalize(at - CAMERA_POSITION_WORLD);
            float most = distance(hit, eye);

            // Where the eye passes the middle, 1 on the rim, and the two places it passes through the skin.
            vec3 past = eye - ray * dot(eye, ray);
            float q = length(past) / radius;
            float edge = 1.0 - smoothstep(0.98, 1.0, q);
            float half_way = radius * sqrt(max(1.0 - q * q, 0.0));
            float mid = -dot(eye, ray);
            vec2 through = vec2(mid - half_way, mid + half_way);
            vec2 seen = smoothstep(vec2(0.0), vec2(radius * 0.08), most - through) * step(vec2(0.0), through) * edge;

            float front = pow(min(q, 1.0), 16.0);
            vec3 near = (eye + ray * through.x) / radius;
            vec3 far = (eye + ray * through.y) / radius;
            vec2 mist = seen * vec2(mist_at(near, front, centre), mist_at(far, front, centre)) * min(strength * 1.5, 1.0);
            float skin = 1.0 - (1.0 - mist.x) * (1.0 - mist.y);

            // The dust of what it runs over rises sharply at its front and settles behind it.
            float reached = length(hit) / radius;
            float dust = smoothstep(0.7, 0.98, reached) * (1.0 - smoothstep(0.98, 1.02, reached)) * (0.35 + 0.65 * clumps((hit + centre) * 0.3)) * min(strength * 1.6, 0.9);

            // The skin bends what lies behind it outward, most of all at the front.
            float bent = pow(min(q, 1.0), 5.0) * max(seen.x, seen.y) * min(strength * 2.0, 1.0) * v_clear;
            vec2 way = normalize((VIEW_MATRIX * vec4(past, 0.0)).xy + 1e-5) * vec2(VIEWPORT_SIZE.y / VIEWPORT_SIZE.x, -1.0);
            float bend = 0.07 * bent * radius / max(length(eye), radius) * PROJECTION_MATRIX[1][1];
            vec3 behind = texture(screen_tex, clamp(SCREEN_UV - way * bend, vec2(0.0), vec2(1.0))).rgb;

            float haze = csky_fog_amount(centre, CAMERA_POSITION_WORLD);
            vec3 fog = csky_fog_color_at(CAMERA_POSITION_WORLD);
            vec3 white = mix((light_at(near) * mist.x + light_at(far) * mist.y) / max(mist.x + mist.y, 1e-4), fog, haze);
            white = mix(white, white * glow.rgb, min(glow.a * 3.0, 1.0)) + glow.rgb * glow.a * (0.3 + 0.7 * front);
            vec3 earth = mix(mix(behind, mix(vec3(0.92, 0.84, 0.7), vec3(1.0), on_water) * light_at(vec3(0.0, 1.0, 0.0)), 0.7), fog, haze);
            // From the back to the front: the bent picture, the dust, the mist.
            vec3 lit = mix(behind * bent, earth, dust);
            float cover = 1.0 - (1.0 - bent) * (1.0 - dust);
            ALPHA = 1.0 - (1.0 - cover) * (1.0 - skin);
            ALBEDO = mix(lit, white, skin) / max(ALPHA, 1e-4);
            ALPHA *= v_veil;
        }
        """;

    private static readonly StringName Strength = "strength", OnWater = "on_water", Glow = "glow";
    private static Shader? _shader;

    private float _reach, _seconds, _age;

    /// <summary>A wave at rest.</summary>
    public BlastWave()
    {
        Name = "blast_wave";
        TopLevel = true;
        Mesh = new SphereMesh { RadialSegments = 32, Rings = 16 };
        MaterialOverride = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
        CastShadow = ShadowCastingSetting.Off;
        // Behind the fire and the smoke inside it. ⚠ Its picture of what lies behind holds neither, so over them it wipes them out.
        SortingOffset = -30f;
        Visible = false;
    }

    /// <summary>Starts it round <paramref name="at"/> after <paramref name="wait"/> seconds, to grow to a radius of
    /// <paramref name="reach"/> in <paramref name="seconds"/>. A <paramref name="glow"/> gives it a colour, its alpha how
    /// strongly it shines in it.</summary>
    public void Start(Vector3 at, float reach, float seconds, bool onWater, Color? glow = null, float wait = 0f)
    {
        GlobalPosition = at;
        SetInstanceShaderParameter(OnWater, onWater ? 1f : 0f);
        SetInstanceShaderParameter(Glow, glow ?? new Color(1f, 1f, 1f, 0f));
        // After the volumetric clouds while they stand, as every sprite is, or they paint over it.
        MaterialOverride.RenderPriority = MultiMeshEmitterRenderer.DrawPriority;
        (_reach, _seconds, _age) = (reach, seconds, -wait);
        Step(0f);
    }

    /// <summary>Spreads it, fast at first and slower as it thins.</summary>
    public void Step(float dt)
    {
        if (_age >= _seconds)
            return;
        _age += dt;
        float t = Mathf.Clamp(_age / _seconds, 0f, 1f);
        Visible = _age >= 0f && t < 1f;
        Scale = Vector3.One * (2.2f * _reach * Mathf.Max(0.05f, Mathf.Pow(t, 0.55f)));
        SetInstanceShaderParameter(Strength, Mathf.Pow(1f - t, 1.4f));
    }
}
