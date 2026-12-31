using System;
using System.Collections.Generic;
using CSVM.Mech3;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Effects;

/// <summary>How a gun's shot is drawn under Enhanced: the tracer and its tip, the flash, and the smoke drawn out of the
/// barrel. <c>Flight.Weapons.ProjectilePool</c> places them and wears these meshes in place of the data's sprites.
/// <see cref="BrightTracersSetting"/> picks the second, far more visible tracer.
/// ⚠ Every size, colour and strength is TUNE, judged by the user from films beside the original's look.</summary>
internal static class GunfireLook
{
    /// <summary>A flash's size in metres and its life in seconds.</summary>
    public const float FlashSize = 0.85f, FlashLife = 0.067f;

    /// <summary>A puff of smoke: its size in metres, its seconds, its speed astern and its climb in m/s.</summary>
    public const float SmokeSize = 0.6f, SmokeLife = 1.3f, SmokeAft = 2f, SmokeClimb = 0.8f;

    /// <summary>How many times its size a puff ends at.</summary>
    public const float SmokeGrow = 3.6f;

    /// <summary>How far a puff is drawn out of the barrel before it lets go, in metres.</summary>
    public const float SmokeReach = 9f;

    /// <summary>The metres past which a vertex can stand from its instance: the smoke thread behind a tracer.</summary>
    public const float CullMargin = 60f;

    /// <summary>Metres a round flies clear of its barrel before the thread of smoke behind it is at its full strength.</summary>
    public const float ThreadFadeIn = 45f;

    private const string Common = """
        #include "res://shaders/csky_atmosphere.gdshaderinc"
        VEIL_DECL
        FACADE_INCLUDE
        float hash21(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
        float noise(vec2 p) {
            vec2 i = floor(p);
            vec2 f = fract(p);
            f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash21(i), hash21(i + vec2(1, 0)), f.x), mix(hash21(i + vec2(0, 1)), hash21(i + vec2(1, 1)), f.x), f.y);
        }
        float fbm(vec2 p) { return 0.55 * noise(p) + 0.3 * noise(p * 2.1 + 7.0) + 0.15 * noise(p * 4.3 + 3.0); }
        vec3 lit(vec3 authored, float level) { return mix(vec3(1.0), authored / max(dot(authored, vec3(0.2126, 0.7152, 0.0722)), 1e-3), 0.5) * level; }
        vec3 day() { return lit(csky_sun_diffuse_rgb, csky_vegetation_sun.y) * 0.5 + lit(csky_sun_ambient_rgb, csky_vegetation_sun.x) * 0.6; }
        // Smoke takes the zone's fog. What burns does not, as the original's does not.
        vec3 fogged(vec3 smoke, vec3 at, vec3 eye) { return mix(smoke, csky_fog_color_at(eye), csky_fog_amount(at, eye)); }
        // The way a ribbon along `way` widens so that it faces the eye.
        vec3 across(vec3 way, vec3 to_eye, vec3 or_else) { vec3 c = cross(way, to_eye); return length(c) < 1e-3 ? or_else : normalize(c); }

        """;

    // Quad 0 is the streak, the length of the instance's Y with its front ahead. Quad 1 is the thread of smoke behind it.
    // COLOR.rgb is the tracer's brightness and COLOR.a how far its thread has come in.
    private const string StreakCode = "shader_type spatial;\nrender_mode unshaded, blend_premul_alpha, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled, skip_vertex_transform;\n" + Common + """
        uniform vec3 tint;
        uniform float heat;
        uniform float halo;
        uniform float white;
        uniform float fade;
        uniform float solid;
        uniform float thread;

        void vertex() {
            VEIL_SET
            float len = length(MODEL_MATRIX[1].xyz);
            float wide = length(MODEL_MATRIX[0].xyz);
            vec3 way = MODEL_MATRIX[1].xyz / len;
            vec3 p = MODEL_MATRIX[3].xyz + way * len * VERTEX.y;
            vec3 side = MODEL_MATRIX[0].xyz / wide;
            if (UV.x > 1.5) {
                p = MODEL_MATRIX[3].xyz - way * (len * 0.4 + thread * COLOR.a * (0.5 - VERTEX.y));
                wide *= 1.0 + 2.0 * (0.5 - VERTEX.y);
            }
            p += across(way, CAMERA_POSITION_WORLD - p, side) * VERTEX.x * wide;
            VERTEX = (VIEW_MATRIX * vec4(p, 1.0)).xyz;
        }

        void fragment() {
            float t = clamp(UV.y, 0.0, 1.0);
            if (UV.x > 1.5) {
                float x = (UV.x - 2.5) * 2.0;
                ALPHA = thread > 0.0 ? exp(-x * x * 5.0) * t * t * 0.32 * COLOR.a * (1.0 - smoothstep(0.8, 1.0, abs(x))) : 0.0;
                ALBEDO = fogged(day() * 0.9, (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, CAMERA_POSITION_WORLD) * ALPHA;
            } else {
                float x = UV.x * 2.0 - 1.0;
                float along = pow(t, fade) * (1.0 - smoothstep(0.95, 1.0, t));
                // A core thinner than a pixel and a half breaks up into dots, so it never gets thinner.
                float px = max(fwidth(x), 1e-4);
                float core = exp(-x * x * min(40.0, 1.2 / (px * px)));
                float glow = exp(-x * x * 6.0) * (1.0 - smoothstep(0.8, 1.0, abs(x)));
                ALBEDO = (mix(tint, vec3(1.0, 0.97, 0.88), white) * core * heat + tint * glow * halo) * along * COLOR.rgb;
                ALPHA = solid * along * max(core, glow * 0.7);
            }
            ALBEDO *= v_veil;
            ALPHA *= v_veil;
        }
        """;

    // A ball of light that faces the eye, so a round flying straight away still shows.
    private const string TipCode = "shader_type spatial;\nrender_mode unshaded, blend_premul_alpha, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled, skip_vertex_transform;\n" + Common + """
        uniform vec3 tint;
        uniform float heat;
        uniform float solid;

        void vertex() {
            VEIL_SET
            mat3 face = csky_facade_spherical(MODEL_MATRIX[3].xyz, CAMERA_POSITION_WORLD);
            VERTEX = (VIEW_MATRIX * vec4(MODEL_MATRIX[3].xyz + (face[0] * VERTEX.x + face[1] * VERTEX.y) * length(MODEL_MATRIX[0].xyz), 1.0)).xyz;
        }

        void fragment() {
            float r = length(UV * 2.0 - 1.0);
            float light = (exp(-r * r * 30.0) + 0.22 * exp(-r * r * 5.0)) * (1.0 - smoothstep(0.7, 1.0, r));
            ALBEDO = mix(tint, vec3(1.0), exp(-r * r * 22.0)) * heat * light * COLOR.rgb * v_veil;
            ALPHA = solid * min(light * 1.6, 1.0) * v_veil;
        }
        """;

    // Quad 0 is a jet of flame along the instance's -Z, quad 1 a burst round the muzzle that faces the eye.
    // COLOR.r is the shot's own number, COLOR.a its strength.
    private const string FlashCode = "shader_type spatial;\nrender_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled, skip_vertex_transform;\n" + Common + """
        const float HEAT = 2.8;
        const float JET_LONG = 2.9;
        const float JET_WIDE = 0.75;
        const float BURST = 1.2;
        const float RAGGED = 1.1;
        const float PETALS = 4.0;
        const float SPIKE = 0.4;
        uniform vec3 tint;

        void vertex() {
            VEIL_SET
            float size = length(MODEL_MATRIX[0].xyz);
            vec3 p = MODEL_MATRIX[3].xyz;
            if (UV.x > 1.5) {
                mat3 face = csky_facade_spherical(p, CAMERA_POSITION_WORLD);
                // A little nearer to the eye, clear of the barrel it stands round.
                p += (face[0] * VERTEX.x + face[1] * VERTEX.y) * size * BURST + face[2] * 0.25;
            } else {
                vec3 way = -normalize(MODEL_MATRIX[2].xyz);
                p += way * size * JET_LONG * (0.7 + 0.6 * COLOR.r) * (VERTEX.y + 0.5);
                p += across(way, CAMERA_POSITION_WORLD - p, MODEL_MATRIX[0].xyz / size) * VERTEX.x * size * JET_WIDE;
            }
            VERTEX = (VIEW_MATRIX * vec4(p, 1.0)).xyz;
        }

        vec3 fire(float h) {
            vec3 low = mix(tint * vec3(0.9, 0.28, 0.08), tint * vec3(1.0, 0.62, 0.2), smoothstep(0.0, 0.45, h));
            return mix(low, vec3(1.0, 0.95, 0.8), smoothstep(0.4, 0.95, h));
        }

        void fragment() {
            float seed = COLOR.r * 37.0;
            float h;
            if (UV.x > 1.5) {
                vec2 q = (UV - vec2(2.0, 0.0)) * 2.0 - 1.0;
                float r = length(q);
                float a = atan(q.y, q.x) + seed;
                float petal = noise(vec2(floor(a * PETALS / 6.2832 + 0.5) * 3.1, seed));
                float reach = 0.3 + SPIKE * pow(abs(cos(a * PETALS * 0.5)), 5.0) * (0.45 + 0.55 * petal);
                h = (1.0 - smoothstep(reach * 0.15, reach, r + (fbm(q * 5.0 + seed) - 0.5) * 0.3 * RAGGED)) + exp(-r * r * 30.0);
            } else {
                float t = clamp(UV.y, 0.0, 1.0);
                float x = abs(UV.x * 2.0 - 1.0);
                float n = fbm(vec2(UV.x * 3.0 + seed, t * 3.5 - seed));
                float wide = mix(0.35, 0.95, smoothstep(0.0, 0.45, t)) * (1.0 - pow(t, 2.2));
                h = (1.0 - smoothstep(wide * 0.1, max(wide, 0.02), x + (n - 0.5) * RAGGED * (0.3 + t))) * (1.0 - t * 0.75) * (1.0 - smoothstep(0.6, 0.97, t));
            }
            h = clamp(h, 0.0, 1.0);
            ALBEDO = fire(h) * HEAT;
            ALPHA = smoothstep(0.02, 0.5, h) * COLOR.a * v_veil;
        }
        """;

    // A ribbon from the barrel (UV.y 0) back along the instance's Z to where the shot left it (UV.y 1), torn out on the
    // way. COLOR.r is the shot's own number, COLOR.a runs from 1 to 0 over its life.
    private const string SmokeCode = "shader_type spatial;\nrender_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled, skip_vertex_transform;\n" + Common + """
        varying float v_len;

        void vertex() {
            VEIL_SET
            float size = length(MODEL_MATRIX[0].xyz);
            float reach = length(MODEL_MATRIX[2].xyz);
            vec3 way = MODEL_MATRIX[2].xyz / reach;
            v_len = reach + size * 0.5;
            vec3 p = MODEL_MATRIX[3].xyz - way * (reach - v_len * UV.y);
            p += across(way, CAMERA_POSITION_WORLD - p, MODEL_MATRIX[0].xyz / size) * VERTEX.x * size * mix(0.3, 1.0, sqrt(UV.y));
            VERTEX = (VIEW_MATRIX * vec4(p, 1.0)).xyz;
        }

        void fragment() {
            float t = clamp(UV.y, 0.0, 1.0);
            float x = abs(UV.x * 2.0 - 1.0);
            float n = fbm(vec2(UV.x * 3.2, (1.0 - t) * v_len) + COLOR.r * 53.0);
            float body = (1.0 - smoothstep(0.1, 0.95, x + (1.0 - n) * 0.45)) * smoothstep(0.0, 0.03, t) * (1.0 - smoothstep(0.65, 1.0, t + (1.0 - n) * 0.2));
            ALBEDO = fogged(day() * mix(0.75, 1.05, n), (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, CAMERA_POSITION_WORLD);
            ALPHA = clamp(body * n * 1.8, 0.0, 1.0) * 0.45 * COLOR.a * v_veil;
        }
        """;

    // The colours by ammunition: slug, dum-dum, armour-piercing, magnesium. The plain tracer keeps the original's own, a
    // golden slug with a white tip. The bright one is stronger still, or it would burn out to white.
    private static readonly Vector3[] PlainTints = { new(1f, 0.66f, 0.16f), new(0.78f, 0.36f, 1f), new(1f, 0.25f, 0.16f), new(0.8f, 0.97f, 1f) };
    private static readonly Vector3[] BrightTints = { new(1f, 0.55f, 0.08f), new(0.72f, 0.2f, 1f), new(1f, 0.1f, 0.05f), new(0.6f, 0.95f, 1f) };
    private static readonly Vector3[] FlashTints = { new(1f, 0.857f, 0.584f), new(0.909f, 0.675f, 1f), new(1f, 0.61f, 0.545f), new(0.935f, 0.9805f, 1f) };

    private static readonly TracerShape Plain = new(15f, 0.55f, 1.1f, 3f, 3.5f, float.MaxValue, float.MaxValue);
    private static readonly TracerShape Bright = new(28f, 0.9f, 1.8f, 4.5f, 8f, 1.6f, 3.6f);

    private static readonly Dictionary<string, Shader> Shaders = new();

    /// <summary>Which look stands: 0 the data's own under Original, 1 ours, 2 ours with the bright tracers.</summary>
    public static int Standing => !GraphicsMode.Enhanced ? 0 : BrightTracersSetting.Drawn ? 2 : 1;

    /// <summary>The standing tracer's shape.</summary>
    public static TracerShape Tracer => BrightTracersSetting.Drawn ? Bright : Plain;

    /// <summary>The tracer's streak for the <paramref name="ammo"/>th kind of ammunition.</summary>
    public static Mesh Streak(int ammo) => BrightTracersSetting.Drawn
        ? Quads(2, StreakCode, ("tint", BrightTints[ammo]), ("heat", 2.2f), ("halo", 1.5f), ("white", 0.2f), ("fade", 0.7f), ("solid", 0.85f), ("thread", 0f))
        : Quads(2, StreakCode, ("tint", PlainTints[ammo]), ("heat", 2.4f), ("halo", 1f), ("white", 0.1f), ("fade", 1.2f), ("solid", 0.75f), ("thread", 45f));

    /// <summary>The light at the head of that streak.</summary>
    public static Mesh Tip(int ammo) => BrightTracersSetting.Drawn
        ? Quads(1, TipCode, ("tint", BrightTints[ammo]), ("heat", 2.6f), ("solid", 0.85f))
        : Quads(1, TipCode, ("tint", PlainTints[ammo]), ("heat", 2.6f), ("solid", 0.5f));

    /// <summary>The muzzle flash of the <paramref name="ammo"/>th kind of ammunition.</summary>
    public static Mesh Flash(int ammo) => Quads(2, FlashCode, ("tint", FlashTints[ammo]));

    /// <summary>The smoke of a shot.</summary>
    public static Mesh Smoke() => Quads(1, SmokeCode);

    // Unit quads in one mesh, told apart by UV.x: the qth runs from 2q to 2q + 1.
    private static ArrayMesh Quads(int count, string code, params (string Name, Variant Value)[] set)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int q = 0; q < count; q++)
        {
            foreach (var (x, y) in new[] { (0f, 0f), (1f, 0f), (1f, 1f), (0f, 0f), (1f, 1f), (0f, 1f) })
            {
                st.SetUV(new Vector2(x + (2f * q), y));
                st.AddVertex(new Vector3(x - 0.5f, y - 0.5f, 0f));
            }
        }

        if (!Shaders.TryGetValue(code, out var shader))
        {
            string text = code.Replace("FACADE_INCLUDE", StereoFacing.Include, StringComparison.Ordinal)
                .Replace("VEIL_DECL", MultiMeshEmitterRenderer.VeilDecl, StringComparison.Ordinal)
                .Replace("VEIL_SET", MultiMeshEmitterRenderer.VeilSet, StringComparison.Ordinal);
            ShaderCensus.Note(text);
            Shaders[code] = shader = new Shader { Code = text };
        }

        var material = new ShaderMaterial { Shader = shader };
        foreach (var (name, value) in set)
            material.SetShaderParameter(name, value);
        st.SetMaterial(material);
        return st.Commit();
    }

    /// <summary>A tracer's length and width and its tip's width, in metres. The floors are the least width of each on the
    /// screen, as so many times the original's own floor. The last two are the most metres a floor may blow each up to.</summary>
    internal readonly record struct TracerShape(float Long, float Wide, float Tip, float WideFloor, float TipFloor, float WideMost, float TipMost)
    {
        /// <summary>The streak's width where the original's floor is <paramref name="floor"/> metres.</summary>
        public float WidthAt(float floor) => Sized(Wide, floor, WideFloor, WideMost);

        /// <summary>The tip's width there.</summary>
        public float TipAt(float floor) => Sized(Tip, floor, TipFloor, TipMost);

        // Past the most, a far tracer shrinks with distance as the plane it flies at does, down to the original's own
        // floor. A stream of rounds blown up without end hid that plane.
        private static float Sized(float own, float floor, float times, float most) =>
            MathF.Max(own, MathF.Max(MathF.Min(floor * times, most), floor));
    }
}
