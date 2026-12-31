using System;
using System.Collections.Generic;
using CSVM.Utils;
using Godot;

namespace CSVM.Effects;

/// <summary>The drawn bolt of one lightning flash: <see cref="Lightning.Bolt"/>'s channels as ribbons facing each view.
/// Each is a thin hot core in a soft glow, under a wide faint halo along the channel's coarser line.
/// It is unlit and additive in both graphics modes and needs no bloom. Its light is the flash's, and the forks show
/// through the first stroke alone. It fades with the fog's range, into the cloud at its top, and for an eye climbing
/// out through the deck. Under Enhanced the volumetric clouds dim it as they dim the puffers.</summary>
internal static class LightningBolt
{
    /// <summary>A bolt shows to this multiple of the fog's far range: a light carries further than the lit ground.</summary>
    public const float SightScale = 1.5f;

    /// <summary>The node's name under the world root.</summary>
    public const string NodeName = "lightning_bolt";

    // TUNE: half widths, metres. The core never draws under a pixel wide (the shader's floor).
    private const float CoreM = 1.2f;
    private const float GlowM = 8f;
    private const float HaloM = 45f;

    // The halo follows every fourth point of a channel: a ribbon that wide folds over itself along the jagged line.
    private const int HaloStride = 4;

    // VEIL_INCLUDE and VEIL_MUL take the volumetric clouds' include and dimming, both empty under Original graphics.
    private const string ShaderCode = """
        shader_type spatial;
        render_mode blend_add, unshaded, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
        #include "res://shaders/csky_atmosphere.gdshaderinc"
        VEIL_INCLUDE
        // TUNE: the colours, linear. The core is far over white, so it stays white through most of a stroke's decay.
        const vec3 CORE_RGB = vec3(7.0, 7.7, 8.4);
        // TUNE: the core's skirt, as a share of the core and its decay a pixel. Temporal anti-aliasing resamples its
        // history through negative lobes, which ring dark beside a core that ends within one pixel.
        const float SKIRT = 0.3;
        const float SKIRT_DECAY = 0.9;
        const vec3 GLOW_RGB = vec3(0.42, 0.58, 1.1);
        const vec3 HALO_RGB = vec3(0.11, 0.17, 0.38);

        uniform float light = 0.0;
        uniform float fork_light = 1.0;
        // An eye climbing through these heights loses the bolt: the deck hides it from above.
        uniform vec2 deck = vec2(1e8, 1e9);
        uniform float top_fade = 120.0;
        uniform float sight = 1.5;

        varying float v_light;
        varying float v_core;
        varying float v_halo;

        void vertex() {
            // NORMAL is the channel's direction, UV.x the side, UV.y the way along a fork, UV2 the half widths.
            vec3 world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            vec3 to = world - CAMERA_POSITION_WORLD;
            float dist = max(length(to), 1.0);
            vec3 side = cross(NORMAL, to / dist);
            float len = length(side);
            side = len > 1e-3 ? side / len : vec3(1.0, 0.0, 0.0);
            // Metres across one pixel at the vertex.
            float px = dist * 2.0 / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y);
            float fork = COLOR.g;
            float taper = 1.0 - fork * UV.y * UV.y;
            float half_m = max(UV2.x * (1.0 - 0.5 * fork * UV.y), 4.0 * px);
            v_core = max(UV2.y * taper, 0.75 * px) / half_m;
            v_halo = COLOR.b;
            vec2 range = csky_fog_range;
            if (csky_view_count > 1) {
                range = csky_view_at(CAMERA_POSITION_WORLD)[2].xy;
            }
            float fog = clamp((length(to.xz) - range.x) / max(range.y * sight - range.x, 0.001), 0.0, 1.0);
            v_light = light * COLOR.r * taper * mix(1.0, fork_light, fork) * (1.0 - fog)
                * smoothstep(0.0, top_fade, -VERTEX.y)
                * (1.0 - smoothstep(deck.x, deck.y, CAMERA_POSITION_WORLD.y))VEIL_MUL;
            POSITION = PROJECTION_MATRIX * (VIEW_MATRIX * vec4(world + side * (UV.x * half_m), 1.0));
        }

        void fragment() {
            float x = abs(UV.x);
            if (v_halo > 0.5) {
                ALBEDO = HALO_RGB * (exp(-6.0 * x * x) - exp(-6.0));
            } else {
                // Pixels past the core's edge.
                float past = (x - v_core) / max(fwidth(UV.x), 1e-5);
                float soft = 1.0 - x;
                float core = max(clamp(0.5 - past, 0.0, 1.0), SKIRT * soft * exp(-SKIRT_DECAY * max(past, 0.0)));
                ALBEDO = CORE_RGB * core + GLOW_RGB * (soft * soft * soft);
            }
            ALPHA = v_light;
        }
        """;

    // Written every frame a flash lasts (Light).
    private static readonly StringName LightParam = "light";
    private static readonly StringName ForkLightParam = "fork_light";

    private static readonly Shader?[] Shaders = new Shader?[2];

    /// <summary>Builds the bolt of <paramref name="channels"/> hanging from <paramref name="top"/>, dark until
    /// <see cref="Light"/> lights it. An eye climbing through the heights of <paramref name="deck"/> loses sight of it;
    /// null where no deck stands. The caller adds it to the world.</summary>
    public static MeshInstance3D Build(IReadOnlyList<Lightning.Channel> channels, Vector3 top, (float Bottom, float Top)? deck)
    {
        var vertices = new List<Vector3>();
        var along = new List<Vector3>();
        var uv = new List<Vector2>();
        var widths = new List<Vector2>();
        var marks = new List<Color>();
        var indices = new List<int>();
        for (int c = 0; c < channels.Count; c++)
        {
            var (points, light) = channels[c];
            // The first channel is the main one; the rest are forks, which taper and die with the first stroke.
            float fork = c == 0 ? 0f : 1f;
            Strip(points, 1, new Vector2(GlowM, CoreM), new Color(light, fork, 0f));
            Strip(points, HaloStride, new Vector2(HaloM, 0f), new Color(light, fork, 1f));
        }

        void Strip(Vector3[] points, int stride, Vector2 halfWidths, Color mark)
        {
            int first = vertices.Count, last = (points.Length - 1) / stride;
            for (int k = 0; k <= last; k++)
            {
                var p = points[k * stride];
                // The direction through a point is the mean of the pieces meeting there, so the ribbon bends without a gap.
                var through = ((p - points[Math.Max(k - 1, 0) * stride]).Normalized() + (points[Math.Min(k + 1, last) * stride] - p).Normalized()).Normalized();
                for (int side = -1; side <= 1; side += 2)
                {
                    vertices.Add(p);
                    along.Add(through);
                    uv.Add(new Vector2(side, k / (float)last));
                    widths.Add(halfWidths);
                    marks.Add(mark);
                }
                if (k > 0)
                {
                    int a = first + (2 * (k - 1));
                    indices.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
                }
            }
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = along.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = widths.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = marks.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

        bool veiled = GraphicsMode.Enhanced;
        if (Shaders[veiled ? 1 : 0] is not { } shader)
        {
            string code = CodeFor(veiled);
            ShaderCensus.Note(code);
            shader = Shaders[veiled ? 1 : 0] = new Shader { Code = code };
        }
        // Among the puffers: over the volumetric slab while it stands, depth-sorted with the world's transparents otherwise.
        var material = new ShaderMaterial { Shader = shader, RenderPriority = MultiMeshEmitterRenderer.DrawPriority };
        material.SetShaderParameter("sight", SightScale);
        if (deck is var (bottom, climbed))
            material.SetShaderParameter("deck", new Vector2(bottom, climbed));
        return new MeshInstance3D
        {
            Name = NodeName,
            Mesh = mesh,
            MaterialOverride = material,
            Position = top,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // The shader widens every ribbon past the mesh's own bounds.
            ExtraCullMargin = 2f * HaloM,
        };
    }

    /// <summary>Lights <paramref name="bolt"/> by the flash's light now, its forks by <paramref name="forks"/> of it.</summary>
    public static void Light(MeshInstance3D bolt, float light, float forks)
    {
        var material = (ShaderMaterial)bolt.MaterialOverride;
        material.SetShaderParameter(LightParam, light);
        material.SetShaderParameter(ForkLightParam, forks);
    }

    // The shader text, under `veiled` with the volumetric clouds' dimming to each vertex.
    private static string CodeFor(bool veiled) => ShaderCode
        .Replace("VEIL_INCLUDE", veiled ? "#include \"res://shaders/csky_volumetric_clouds.gdshaderinc\"" : string.Empty)
        .Replace("VEIL_MUL", veiled ? "\n        * csky_pc_veil_at(CAMERA_POSITION_WORLD, world)" : string.Empty);
}
