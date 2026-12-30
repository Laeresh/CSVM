using System;
using System.IO;
using System.Linq;
using CSVM.Effects;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;
using FileAccess = Godot.FileAccess;

namespace CSVM.Session.World;

/// <summary>
/// A generated biome's own weather state (<see cref="BiomeProfile.SkyTune"/>) in the two forms the chapter sky's code
/// takes. One is the reader of its weather file, so <see cref="WeatherState"/> and <see cref="WeatherRig"/> run
/// unchanged. The other is a dome carrying the sun the light aims at and the flare anchors to.
/// Module entry: docs/architecture/Session.md on src/Session/World/BiomeSky.cs.
/// </summary>
public static class BiomeSky
{
    /// <summary>The smoothed ground's texel edge, metres: half a mesh quad.</summary>
    public const float MistGroundCell = 32f;

    /// <summary>The radius the ground is smoothed over, metres. Wider hides larger graded flats. Past about 100 m the floor
    /// beside a steep flank reads the flank's height, and its edge shows against the floor behind.</summary>
    public const float MistGroundRadius = 96f;

    /// <summary>The shader global the valley mist is drawn from (shaders/csky_atmosphere.gdshaderinc). Zero draws none.</summary>
    public static readonly StringName MistParam = "csky_mist";

    /// <summary>The shader global the mist's floor layer is drawn from. Zero adds none.</summary>
    public static readonly StringName MistFloorParam = "csky_mist_floor";

    /// <summary>The shader global holding the smoothed ground the valley mist reads a fragment near the ground at.</summary>
    public static readonly StringName MistGroundParam = "csky_mist_ground";

    /// <summary>The world rect of <see cref="MistGroundParam"/>: origin X and Z, then 1 over the extent.</summary>
    public static readonly StringName MistGroundRectParam = "csky_mist_ground_rect";

    // The dome's shader. The horizon wears the fog's colour, so the far ground meets it unseen, under the state's blue
    // overhead. By day the sun is a glow and a disc; by night sun_dir is the moon's, a wide disc with a halo, under stars.
    // Unlit and unfogged, as a chapter's dome is.
    private static readonly string DomeShader = $@"shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
{ShaderText.AtmosphereInclude}
uniform vec3 zenith : source_color;
uniform vec3 sun_colour : source_color;
uniform vec3 sun_dir;
uniform bool night;
// Under a weather kind's deck (WeatherState.DeckClimb) the zenith is the deck's grey and the sun, moon and stars are veiled
// by this share. An eye climbing out through the band gets the sky's own zenith and lights back.
uniform bool decked = false;
uniform vec3 zenith_clear : source_color;
uniform vec2 deck_climb = vec2(1e8, 1e9);
uniform float overcast = 0.0;
varying vec3 v_dir;

float sky_hash(vec2 p) {{
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}}

// Value noise that closes round the compass after <period> cells.
float sky_noise(vec2 p, float period) {{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float x0 = mod(i.x, period), x1 = mod(i.x + 1.0, period);
    return mix(mix(sky_hash(vec2(x0, i.y)), sky_hash(vec2(x1, i.y)), f.x), mix(sky_hash(vec2(x0, i.y + 1.0)), sky_hash(vec2(x1, i.y + 1.0)), f.x), f.y);
}}

// Stars fixed to directions on a cube's faces, at most one to a cell, kept off the cell's edges. Each is drawn at least
// a pixel wide (px, radians) with its light kept, so none flickers as it crosses pixels while the view turns.
float sky_stars(vec3 d, float px) {{
    vec3 a = abs(d);
    vec3 n = a.x >= a.y && a.x >= a.z ? vec3(sign(d.x), 0.0, 0.0) : a.y >= a.z ? vec3(0.0, sign(d.y), 0.0) : vec3(0.0, 0.0, sign(d.z));
    vec3 t = n.x != 0.0 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
    vec3 b = cross(n, t);
    vec2 g = (vec2(dot(d, t), dot(d, b)) / dot(d, n) * 0.5 + 0.5) * 100.0;
    vec2 cell = floor(g) + dot(n, vec3(1.0, 2.0, 4.0)) * vec2(131.0, 37.0);
    if (sky_hash(cell) > 0.1) {{
        return 0.0;
    }}
    vec2 at = (floor(g) + 0.25 + 0.5 * vec2(sky_hash(cell + 0.37), sky_hash(cell + 0.71))) / 50.0 - 1.0;
    float off = length(cross(d, normalize(n + t * at.x + b * at.y)));
    float r = max(px, 0.0015);
    return 1.5 * pow(sky_hash(cell + 0.53), 6.0) * (0.0015 * 0.0015) / (r * r) * exp(-(off * off) / (r * r));
}}

void vertex() {{
    v_dir = VERTEX;
    // Drawn at the far plane (depth 0, reversed), so every cloud and far ridge stands in front of the sky.
    POSITION = PROJECTION_MATRIX * MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
    POSITION.z = 0.0;
}}

void fragment() {{
    vec3 d = normalize(v_dir);
    float up = clamp(d.y, 0.0, 1.0);
    vec3 haze = csky_sky_fog_color_at(CAMERA_POSITION_WORLD);
    vec3 overhead = zenith;
    float shown = 1.0;
    float clear = 0.0;
    if (decked) {{
        clear = smoothstep(deck_climb.x, deck_climb.y, CAMERA_POSITION_WORLD.y);
        overhead = mix(zenith, zenith_clear, clear);
        shown = 1.0 - overcast * (1.0 - clear);
    }}
    vec3 col = mix(haze, overhead, 1.0 - pow(1.0 - up, 4.0));
    vec3 air = col;
    float toward = max(dot(d, sun_dir), 0.0);
    // Taken before any branch: a pixel's width in radians, which the stars are drawn no narrower than.
    float px = length(fwidth(d));
    float disc = smoothstep(0.99986, 0.99993, toward);
    float stars = 0.0;
    if (night) {{
        // The moon is a mottled disc 7.5 degrees across, as wide as the original's moon card, in a halo. Stars thin out
        // into the haze and the halo.
        vec3 across = normalize(cross(sun_dir, abs(sun_dir.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
        // The noise's cells stay near zero: the hash loses its low bits on large cells, which shows as steps on a disc this wide.
        vec2 m = vec2(dot(d, across), dot(d, cross(sun_dir, across))) * 55.0;
        float mare = 0.5 + 0.5 * smoothstep(0.2, 0.8, 0.7 * sky_noise(m * 0.4 + vec2(2.3, 1.7), 1000.0) + 0.3 * sky_noise(m * 0.9 + vec2(5.1, 3.4), 1000.0));
        col += sun_colour * (0.05 * pow(toward, 30.0) + 0.12 * pow(toward, 120.0) + 1.4 * mare * smoothstep(0.99768, 0.99792, toward)) * shown;
        stars = sky_stars(d, px) * smoothstep(0.03, 0.3, d.y) * (1.0 - smoothstep(0.985, 0.9965, toward)) * shown;
    }} else {{
        // The glow is widest low in the haze. The disc is about a degree across.
        col += sun_colour * (0.16 * pow(toward, 8.0) * (1.0 - 0.7 * up) + 0.4 * pow(toward, 300.0) + 8.0 * disc) * shown;
    }}
    col += stars;
    // A lightning flash lights the sky toward where it stands, faintly all round, and little of the clear sky over its deck.
    if (csky_flash.w > 0.0) {{
        vec3 to = normalize(csky_flash.xyz - CAMERA_POSITION_WORLD);
        col += CSKY_FLASH_RGB * (csky_flash.w * (1.0 - 0.8 * clear) * (0.04 + 0.3 * pow(max(dot(d, to), 0.0), 3.0)));
    }}
    // A sandstorm's dust veils the sky by the dust along the ray, as it veils the ground. The sky's lights dim through it
    // and redden, green and blue going out before red. From inside the layer the sun is a dim orange disc.
    // Seen from over the layer the dust floor's far edge feathers up into the sky (csky_dust_through).
    if (csky_dust.z > 0.0) {{
        float through = csky_dust_through(CAMERA_POSITION_WORLD + d * 20000.0, CAMERA_POSITION_WORLD);
        col = mix(csky_fog_color_at(CAMERA_POSITION_WORLD), air, through) + (col - air) * pow(vec3(through), vec3(1.0, 1.7, 2.6));
    }}
    // From inside the valley mist the sky whitens by the mist along the ray, as the ground does. The top stays level here:
    // its wander read 20 km out changes from one pixel to the next.
    if (csky_mist.z > 0.0) {{
        col = mix(col, csky_fog_color_at(CAMERA_POSITION_WORLD), csky_mist_along(CAMERA_POSITION_WORLD + d * 20000.0, CAMERA_POSITION_WORLD, csky_mist.x));
    }}
    ALBEDO = col;
}}
";

    private static ImageTexture? _noMistGround;

    /// <summary>The <see cref="MistGroundParam"/> texture with no mist: one texel, never read.</summary>
    public static ImageTexture NoMistGround => _noMistGround ??= TextureUpload.Create(1, 1, Image.Format.Rf, new byte[4]);

    /// <summary>The <see cref="MistParam"/> value of <paramref name="weather"/>'s valley mist over a world whose river is
    /// <paramref name="river"/>. The top stands its authored height over the river's median water level, which follows
    /// each seed's valleys. Zero where the weather names no mist or the world has no river.</summary>
    public static Vector4 Mist(WeatherState weather, GeneratedLines.Line? river)
    {
        if (weather.ValleyMist is not { } mist || river is not { Points.Count: > 0 } || mist.Z <= 0f)
            return Vector4.Zero;
        // About 3 over the sight distance: 95 % of the light is gone where a pilot loses sight of the ground.
        return new Vector4(MedianWater(river) + mist.X, Mathf.Max(mist.Y, 1f), 3f / mist.Z, mist.W);
    }

    /// <summary>The <see cref="MistFloorParam"/> value: the floor layer's top over the river's median water level, thickening
    /// from that top down to the river. Zero where <see cref="Mist"/> is zero or the weather names no floor layer.</summary>
    public static Vector4 MistFloor(WeatherState weather, GeneratedLines.Line? river)
    {
        var floor = weather.ValleyMistFloor;
        if (Mist(weather, river) == Vector4.Zero || floor.Y <= 0f)
            return Vector4.Zero;
        float depth = Mathf.Max(floor.X, 1f);
        return new Vector4(MedianWater(river!) + depth, depth, floor.Y, 0f);
    }

    /// <summary>The ground <paramref name="height"/> gives over the square of <paramref name="halfExtent"/> round
    /// <paramref name="centre"/>, sampled at <paramref name="cell"/> texel centres and box-blurred twice over
    /// <paramref name="radius"/>, row-major along +X then +Z. The blur clamps at the square's edge.</summary>
    public static float[] SmoothGround(Func<float, float, float> height, Vector2 centre, float halfExtent, float cell, float radius, out int side)
    {
        ArgumentNullException.ThrowIfNull(height);
        int n = side = Math.Max(1, (int)MathF.Ceiling(2f * halfExtent / cell));
        var h = new float[n * n];
        float x0 = centre.X - halfExtent + (cell / 2f), z0 = centre.Y - halfExtent + (cell / 2f);
        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
                h[(j * n) + i] = height(x0 + (i * cell), z0 + (j * cell));
        }
        int r = Math.Max(0, (int)MathF.Round(radius / cell));
        var tmp = new float[n * n];
        for (int pass = 0; pass < 2; pass++)
        {
            Blur(h, tmp, n, r, 1, n);
            Blur(tmp, h, n, r, n, 1);
        }
        return h;
    }

    /// <summary>The <see cref="MistGroundParam"/> texture and its <see cref="MistGroundRectParam"/> rect over
    /// <paramref name="grid"/>, its <see cref="GeneratedWorld.Grid.HeightAt"/> smoothed by <see cref="SmoothGround"/>.</summary>
    public static (ImageTexture Texture, Vector4 Rect) MistGround(GeneratedWorld.Grid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var h = SmoothGround(grid.HeightAt, grid.Centre, grid.HalfExtent, MistGroundCell, MistGroundRadius, out int n);
        var bytes = new byte[h.Length * 4];
        Buffer.BlockCopy(h, 0, bytes, 0, bytes.Length);
        float extent = n * MistGroundCell;
        var origin = grid.Centre - new Vector2(grid.HalfExtent, grid.HalfExtent);
        return (TextureUpload.Create(n, n, Image.Format.Rf, bytes), new Vector4(origin.X, origin.Y, 1f / extent, 1f / extent));
    }

    /// <summary>The weather file of <paramref name="biome"/>'s <paramref name="state"/> as a mission scope holding it
    /// alone, so <see cref="WeatherState"/> loads it as a chapter's. A missing or unparsable file throws.</summary>
    public static ZrdrSet Weather(string biome, string state)
    {
        string path = WeatherFile(biome, state);
        string text = path.StartsWith("res://", StringComparison.Ordinal) ? FileAccess.GetFileAsString(path) : File.ReadAllText(path);
        return text.Length > 0 ? new ZrdrSet(path, new[] { Zrdr.Parse("weather.zrd", text) })
            : throw new FileNotFoundException("generated world: the sky state has no weather file", path);
    }

    /// <summary>The path of a state's weather file, unzbd's <c>weather.zrd.json</c> form beside the biome's profile.</summary>
    public static string WeatherFile(string biome, string state) =>
        BiomeProfile.SkyFile(biome, $"{state.ToLowerInvariant()}_weather.zrd.json");

    /// <summary>The unit direction from the eye to a zone's sun, the one its light rotation faces.</summary>
    public static Vector3 SunDirection(WeatherState.ZoneWeather zone)
    {
        float yaw = zone.SunOrientation.Y, elevation = -zone.SunOrientation.X;
        return new Vector3(Mathf.Sin(yaw) * Mathf.Cos(elevation), Mathf.Sin(elevation), Mathf.Cos(yaw) * Mathf.Cos(elevation));
    }

    /// <summary>The dome of <paramref name="weather"/>'s <paramref name="zone"/>, a unit sphere the caller scales and
    /// anchors to the eye. Its <c>sun</c> child and <see cref="WorldBuilder.SunCardMeta"/> stand where a chapter dome's
    /// sun card does. A night zone (<see cref="WeatherState.ZoneWeather.Night"/>) has a moon there, marked by
    /// <see cref="WorldBuilder.MoonCardMeta"/>. It has no <c>sun</c> child, so no flare draws.
    /// A weather naming no zenith wears its fog colour overhead.</summary>
    public static Node3D Dome(WeatherState weather, string zone)
    {
        ShaderCensus.Note(DomeShader);
        // Drawn first among the transparents. Sorted by its centre, the camera, it would paint over every puff before the sky.
        var material = new ShaderMaterial { Shader = new Shader { Code = DomeShader }, RenderPriority = (int)RenderingServer.MaterialRenderPriorityMin };
        var z = weather.Zone(zone);
        var sun = SunDirection(z);
        material.SetShaderParameter("zenith", weather.Zenith ?? z.FogColor);
        // The sky's own sun over a dust layer, whose tint is the light's inside it: the dome reddens its disc itself.
        material.SetShaderParameter("sun_colour", weather.Climbed(zone, 1f).SunColorDiffuse);
        material.SetShaderParameter("sun_dir", sun);
        bool night = z.Night == true;
        material.SetShaderParameter("night", night);
        // A weather kind's deck greys the zenith and veils the sky's lights from below (WeatherState.Overlay.Clouded).
        if (weather.Overlaid.FogGrey > 0f)
        {
            material.SetShaderParameter("decked", true);
            material.SetShaderParameter("zenith_clear", weather.Zenith is { } grey ? weather.ClearZenith ?? grey : z.ClearFog ?? z.FogColor);
            material.SetShaderParameter("overcast", weather.Overlaid.FogGrey);
            if (weather.DeckClimb is var (bottom, top))
                material.SetShaderParameter("deck_climb", new Vector2(bottom, top));
        }
        var dome = new MeshInstance3D
        {
            Name = $"dome_{zone}",
            Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 48, Rings = 24 },
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
        };
        // The card reader takes a point under a metre from the centre for no card.
        dome.SetMeta(night ? WorldBuilder.MoonCardMeta : WorldBuilder.SunCardMeta, sun * 100f);
        if (!night)
            dome.AddChild(new Node3D { Name = "sun", Position = sun });
        return dome;
    }

    private static float MedianWater(GeneratedLines.Line river)
    {
        var levels = river.Points.Select(p => p.Water).Order().ToList();
        return levels[levels.Count / 2];
    }

    // One box pass of radius r over n lines of n samples, `step` apart along a line and `stride` apart across them.
    private static void Blur(float[] src, float[] dst, int n, int r, int step, int stride)
    {
        System.Threading.Tasks.Parallel.For(0, n, line =>
        {
            int start = line * stride;
            float Sample(int k) => src[start + (Math.Clamp(k, 0, n - 1) * step)];
            float sum = 0f;
            for (int k = -r; k <= r; k++)
                sum += Sample(k);
            for (int k = 0; k < n; k++)
            {
                dst[start + (k * step)] = sum / ((2 * r) + 1);
                sum += Sample(k + r + 1) - Sample(k - r);
            }
        });
    }
}
