#ifndef CSKY_ATMOSPHERE_INC
#define CSKY_ATMOSPHERE_INC

// Per-mission atmosphere: the weather.json distance fog, plus the SUNLIGHT world dimming.
// Globals rather than material parameters so one write per flight reaches every world and
// aircraft surface without touching the cached materials.
//
// The original's fog volume is a vertical CYLINDER around the camera, not a sphere: only
// horizontal (x/z) distance fogs, scaled by an altitude fade-out — full fog below csky_fog_alt.x,
// none above csky_fog_alt.y. That keeps the overcast deck and anything at sky altitude overhead
// clear instead of graying out.
//
// The altitude term fades by FRAGMENT altitude, not the camera's — settled at the controls of
// the original in C2, the only chapter whose flown FOG_ALTITUDE band (256-1024 m) is inside the
// flight envelope: climbing well above 1024 m the distant city still dissolves into haze, where a
// camera fade would have switched the fog off outright (weather.md).
// ⚠ The old corroboration here — "zone1's altitudes 970 -> 1047 = cloud-band bottom -> whiteout
// centre" — was RETIRED by B12: C1 flies zone2, whose band is 4000-5000 m, so that identity lives
// in a zone C1 never flies. It is real and unexplained, not evidence; do not re-cite it.

global uniform vec3 csky_fog_color;
global uniform vec2 csky_fog_range;      // x = near (clear), y = far (full fog), horizontal metres
global uniform vec2 csky_fog_alt;        // fragment altitude: full fog below x, fades to none at y
global uniform float csky_world_light = 1.0; // per-mission SUNLIGHT dimming (M2-polish item 6)
// The zone lighting tune's tints, linear, Enhanced text only (Session/World/WeatherRig.cs): the dome
// takes the sky tint the fog colour takes, the cloud deck and every cloud sprite the cloud tint.
global uniform vec3 csky_tune_sky_tint = vec3(1.0);
global uniform vec3 csky_tune_cloud_tint = vec3(1.0);
// Zero unless SDFGI stands, Enhanced text only (WeatherRig.ApplyEnhancedLighting). The fill is the zone's
// flat ambient, linear, which SDFGI replaces; the lit world adds it back as emission. The self-lit
// world's gain hands its own colour to SDFGI as emission.
global uniform vec3 csky_gi_ambient_fill = vec3(0.0);
global uniform float csky_gi_self_lit = 0.0;
// The zone's light on the unshaded Enhanced vegetation, linear (WeatherRig.VegetationLightOf). One under
// Original and in a white-lit day zone; a coloured day zone tints it (docs/org/weather.md).
global uniform vec3 csky_vegetation_light = vec3(1.0);
// The (ambient, diffuse) pair the unshaded vegetation splits its light and shadow by (WeatherRig.VegetationSunOf):
// Enhanced takes the tune's energies, as the lit ground does; Original the authored csky_sun_light.
global uniform vec2 csky_vegetation_sun = vec2(1.0, 0.0);

// A storm's lightning flash (Session/World/WeatherRig.cs): xyz = where it stands in the cloud, world metres; w = its
// light now, 0 between flashes and at most 1. The rig lifts the fog colour and the ground's light itself; the clouds and
// a biome's dome read this for the glow round the flash.
// ⚠ w == 0 must leave every reader exactly as it was: add the flash only behind that test.
global uniform vec4 csky_flash = vec4(0.0);
const vec3 CSKY_FLASH_RGB = vec3(0.7, 0.8, 1.0);

// A weather kind's deck over a chapter's painted dome (Launch/SkyStage.cs): x = the share of a texel greyed, y = the
// factor on its brightness, zw = the heights an eye climbs out from under the deck through. Only a dome built under
// such a kind reads it (SceneShaders.DeckSkyLines), so the identity default is never drawn through.
global uniform vec4 csky_deck_sky = vec4(0.0, 1.0, 1e8, 1e9);

// The per-view fog table (Session/World/FogViewTable.cs). Splitscreen panes and spyglass pictures
// each sit in their own camera weather state, so each wears its own zone's fog, world light and
// vertex light.
// One mat4 per view, by column: xyz = eye, w = world light; rgb = fog colour; xy = range,
// zw = altitude. A fragment reads the view whose eye stands nearest its own camera.
// ⚠ Read the plain globals above whenever csky_view_count < 2. The table is published only while
// views disagree, and that branch is what keeps a single view's render the one it always was.
global uniform int csky_view_count;
global uniform mat4 csky_view_0;
global uniform mat4 csky_view_1;
global uniform mat4 csky_view_2;
global uniform mat4 csky_view_3;
global uniform mat4 csky_view_4;
global uniform mat4 csky_view_5;
global uniform mat4 csky_view_6;
global uniform mat4 csky_view_7;

// The same views' vertex light, one mat4 each at the same index, by column: xyz = direction
// toward the sun, w = SUNLIGHT_AMBIENT; rgb = ambient triple, w = SUNLIGHT_DIFFUSE; rgb = diffuse
// triple; rgb = the photograph's fill triple. The plain csky_sun_* globals below carry them for
// a single view.
// ⚠ Change this layout only together with FogViewTable.Publish; a mismatch reads the wrong column
// silently.
global uniform mat4 csky_view_sun_0;
global uniform mat4 csky_view_sun_1;
global uniform mat4 csky_view_sun_2;
global uniform mat4 csky_view_sun_3;
global uniform mat4 csky_view_sun_4;
global uniform mat4 csky_view_sun_5;
global uniform mat4 csky_view_sun_6;
global uniform mat4 csky_view_sun_7;

// One view of the table by index; globals cannot be arrays.
mat4 csky_view(int i) {
    if (i == 0) return csky_view_0;
    if (i == 1) return csky_view_1;
    if (i == 2) return csky_view_2;
    if (i == 3) return csky_view_3;
    if (i == 4) return csky_view_4;
    if (i == 5) return csky_view_5;
    if (i == 6) return csky_view_6;
    return csky_view_7;
}

// One view's vertex light by index, as csky_view.
mat4 csky_view_sun(int i) {
    if (i == 0) return csky_view_sun_0;
    if (i == 1) return csky_view_sun_1;
    if (i == 2) return csky_view_sun_2;
    if (i == 3) return csky_view_sun_3;
    if (i == 4) return csky_view_sun_4;
    if (i == 5) return csky_view_sun_5;
    if (i == 6) return csky_view_sun_6;
    return csky_view_sun_7;
}

// The index of the view standing nearest `camera_world`, ties to the lower index. Only reached
// with two or more views published.
int csky_view_index(vec3 camera_world) {
    int best = 0;
    vec3 d0 = csky_view_0[0].xyz - camera_world;
    float best_d = dot(d0, d0);
    for (int i = 1; i < min(csky_view_count, 8); i++) {
        vec3 d = csky_view(i)[0].xyz - camera_world;
        float dd = dot(d, d);
        if (dd < best_d) {
            best_d = dd;
            best = i;
        }
    }
    return best;
}

// The fog row of the view standing nearest `camera_world`.
mat4 csky_view_at(vec3 camera_world) {
    return csky_view(csky_view_index(camera_world));
}

// The fog colour of the view drawing from `camera_world`. Pass CAMERA_POSITION_WORLD; a user
// function cannot read it itself.
vec3 csky_fog_color_at(vec3 camera_world) {
    if (csky_view_count > 1) {
        return csky_view_at(camera_world)[1].rgb;
    }
    return csky_fog_color;
}

// The SUNLIGHT world dimming of the view drawing from `camera_world`, as csky_fog_color_at.
float csky_world_light_at(vec3 camera_world) {
    if (csky_view_count > 1) {
        return csky_view_at(camera_world)[0].w;
    }
    return csky_world_light;
}

// The same SUNLIGHT uncollapsed, for the one surface the collapse cannot describe: a camera-facing
// card, whose authored normals turn with the view instead of holding the world's mean N.L
// (docs/org/vertexLighting.md). csky_sun_dir points FROM a surface TOWARD the light, the sense
// max(N.L, 0) wants; the pair is the zone's authored SUNLIGHT_AMBIENT and SUNLIGHT_DIFFUSE.
global uniform vec3 csky_sun_dir = vec3(0.0, 1.0, 0.0);
global uniform vec2 csky_sun_light = vec2(1.0, 0.0);
// The same pair with its colours (WeatherRig.SunVertexLight) for the faithful aircraft, and the
// Danger Zone photograph's ambient half (WeatherRig.PhotographFill).
global uniform vec3 csky_sun_ambient_rgb;
global uniform vec3 csky_sun_diffuse_rgb;
global uniform vec3 csky_sun_fill_rgb;

// The SUNLIGHT_AMBIENT and SUNLIGHT_DIFFUSE pair of the view drawing from `camera_world`, as
// csky_world_light_at: what csky_sun_vertex_light_at scales a normal's term by.
vec2 csky_sun_light_at(vec3 camera_world) {
    if (csky_view_count > 1) {
        mat4 sun = csky_view_sun(csky_view_index(camera_world));
        return vec2(sun[0].w, sun[1].w);
    }
    return csky_sun_light;
}

// The original's per-vertex directional term on one world-space normal, under the light of the
// view drawing from `camera_world`. The caller multiplies it onto the AUTHORED vertex colour and
// clamps the PRODUCT, which is where the original clamps and the collapse does not.
// ⚠ Colourless on purpose, not a simplification of the light: every chapter authoring a lit cloud
// card writes white for both SUNLIGHT colours, so the triples the binary multiplies are identity.
float csky_sun_vertex_light_at(vec3 world_normal, vec3 camera_world) {
    vec3 sun_dir = csky_sun_dir;
    if (csky_view_count > 1) {
        sun_dir = csky_view_sun(csky_view_index(camera_world))[0].xyz;
    }
    vec2 sun_light = csky_sun_light_at(camera_world);
    return sun_light.x + sun_light.y * max(dot(normalize(world_normal), sun_dir), 0.0);
}

// csky_sun_vertex_light_at under csky_vegetation_sun's pair.
float csky_vegetation_vertex_light_at(vec3 world_normal, vec3 camera_world) {
    vec3 sun_dir = csky_sun_dir;
    if (csky_view_count > 1) {
        sun_dir = csky_view_sun(csky_view_index(camera_world))[0].xyz;
    }
    return csky_vegetation_sun.x + csky_vegetation_sun.y * max(dot(normalize(world_normal), sun_dir), 0.0);
}

// The coloured vertex light of the view drawing from `camera_world`: the direction toward the sun
// and the ambient, diffuse and photograph-fill triples. A model drawn in a frame of its own (the
// cockpit pass) adds that frame's world origin to CAMERA_POSITION_WORLD.
void csky_sun_rgb_at(vec3 camera_world, out vec3 sun_dir, out vec3 ambient_rgb, out vec3 diffuse_rgb,
        out vec3 fill_rgb) {
    if (csky_view_count > 1) {
        mat4 sun = csky_view_sun(csky_view_index(camera_world));
        sun_dir = sun[0].xyz;
        ambient_rgb = sun[1].rgb;
        diffuse_rgb = sun[2].rgb;
        fill_rgb = sun[3].rgb;
        return;
    }
    sun_dir = csky_sun_dir;
    ambient_rgb = csky_sun_ambient_rgb;
    diffuse_rgb = csky_sun_diffuse_rgb;
    fill_rgb = csky_sun_fill_rgb;
}

// Whether a view's linear fog colour puts it under a night sky: the shader twin of
// WeatherRig.IsNightZone, its 0.25 sRGB luminance cut taken to linear. The install's night fogs sit
// under 0.01 and its day fogs over 0.4 (docs/org/weather.md), so the two keys cannot disagree.
bool csky_night_fog(vec3 fog_linear) {
    return dot(fog_linear, vec3(0.2126, 0.7152, 0.0722)) < 0.0508;
}

// How much fog covers a fragment. `fog_world` is the fragment in WORLD space (under
// skip_vertex_transform, VERTEX is view-space — lift it with INV_VIEW_MATRIX first).
//
// `camera_world` is passed in rather than read from CAMERA_POSITION_WORLD because Godot's
// stage built-ins are not reachable inside a user-defined shader function; call it as
// csky_fog_amount(fog_world, CAMERA_POSITION_WORLD) from fragment().
//
// This expression was duplicated verbatim in four shaders before 2026-07-23.
//
// The RANGE term is a LINEAR ramp, D3D's own `(d - start) / (end - start)` clamped, because that
// is what the data declares: every gamez's `world1` node carries `fog_state == 1` = LINEAR,
// present and identical in all eight chapters. 0 in that field would be OFF; the rest of the struct being zeroed is what
// makes a written 1 significant, not what makes it doubtful. It replaced a `smoothstep`, which
// was ours and rested on nothing (2026-08-08).
// ⚠ The ALTITUDE term keeps its smoothstep deliberately. `fog_state` is D3D's distance-fog mode
// and says nothing about a vertical fade; the cylinder's altitude fade is a remake-only model,
// and exactly one flown band in the install (C2 ZONE1, 256-1024 m) is inside the flight envelope,
// so no render in seven of eight chapters can tell one altitude curve from another. Changing it
// would be a guess dressed as a symmetry.
global uniform vec4 csky_pc_fog;

// A generated biome's valley mist (Session/World/BiomeSky.cs Mist): x = its top, world metres; y = the depth below
// the top over which it thins to nothing; z = extinction per metre; w = how far the top wanders up and down.
// ⚠ z == 0, every chapter's value, must leave csky_fog_amount exactly as it was: the mist is added only behind that test.
global uniform vec4 csky_mist;

// An integer hash: a float one rounds a shared cell corner differently from either side, a straight step in the top.
float csky_mist_hash(vec2 p) {
    uvec2 u = uvec2(ivec2(p) + 1048576);
    uint h = (u.x * 0x9E3779B1u) ^ (u.y * 0x85EBCA77u);
    h ^= h >> 16u;
    h *= 0x7FEB352Du;
    h ^= h >> 15u;
    return float(h & 65535u) / 65535.0;
}

float csky_mist_noise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(csky_mist_hash(i), csky_mist_hash(i + vec2(1.0, 0.0)), f.x),
        mix(csky_mist_hash(i + vec2(0.0, 1.0)), csky_mist_hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

// The mist's density summed from height y upward, in metres at full density: full below top - depth, thinning linearly
// to none at top.
float csky_mist_above(float y, float top, float depth) {
    depth = max(depth, 0.001);
    float t = clamp(top - y, 0.0, depth);
    return max(top - depth - y, 0.0) + t * t / (2.0 * depth);
}

// A ramp's mean density over the heights from lo to hi.
float csky_mist_mean(float lo, float hi, float top, float depth) {
    return hi - lo > 0.01
        ? (csky_mist_above(lo, top, depth) - csky_mist_above(hi, top, depth)) / (hi - lo)
        : clamp((top - lo) / max(depth, 0.001), 0.0, 1.0);
}

// The floor layer: x = its world top, y = the depth over which it thickens below that, z = its extra density at full
// depth, a multiple of the mist's own. It lies on the valley floor, so the ground there whitens while the sight across
// the valley at flying height keeps the mist's own distance. z == 0 adds nothing.
global uniform vec4 csky_mist_floor;

// The generated world's ground height, smoothed over a few hundred metres (Session/World/BiomeSky.cs MistGround), over the
// rect (origin X/Z, then 1 / extent). Read only under a valley mist.
global uniform sampler2D csky_mist_ground : filter_linear, repeat_disable;
global uniform vec4 csky_mist_ground_rect;

// How much valley mist covers a sight line `dist` long crossing the heights lo to hi, given the main layer's mean
// density over it: the floor layer's mean added, times the length.
float csky_mist_cover(float mean, float lo, float hi, float dist) {
    if (csky_mist_floor.z > 0.0) {
        mean += csky_mist_floor.z * csky_mist_mean(lo, hi, csky_mist_floor.x, csky_mist_floor.y);
    }
    return 1.0 - exp(-csky_mist.z * dist * mean);
}

// The same under one level top at `top`.
float csky_mist_along(vec3 fog_world, vec3 camera_world, float top) {
    float lo = min(fog_world.y, camera_world.y);
    float hi = max(fog_world.y, camera_world.y);
    return csky_mist_cover(csky_mist_mean(lo, hi, top, csky_mist.y), lo, hi, distance(fog_world, camera_world));
}

float csky_mist_ground_at(vec2 xz) {
    return texture(csky_mist_ground, (xz - csky_mist_ground_rect.xy) * csky_mist_ground_rect.zw).r;
}

// The top over `at`, read by a segment `seg` metres long. The wander is for the flanks: over the floor its noise cells
// would show, since a metre of top there is a large share. An octave fades to its mean once a segment spans its cells,
// where one sample per segment would slide through them and swim as the eye moves.
float csky_mist_top(vec2 at, float seg) {
    float flank = smoothstep(csky_mist.x - csky_mist.y - 10.0, csky_mist.x - csky_mist.y + 20.0, csky_mist_ground_at(at));
    if (flank <= 0.0) {
        return csky_mist.x;
    }
    float coarse = mix(csky_mist_noise(at / 340.0), 0.5, smoothstep(340.0, 680.0, seg));
    float fine = mix(csky_mist_noise(at / 95.0 + 17.0), 0.5, smoothstep(95.0, 190.0, seg));
    return csky_mist.x + flank * csky_mist.w * ((coarse + 0.5 * fine) / 0.75 - 1.0);
}

// The height the mist reads a fragment at. A grazing line's mist changes steeply with its end's height, so the ground's
// facets, graded flats, river bed and water, each read at its own height, would take a share of its own. Near the
// ground it reads the smoothed ground instead, handing over to the true height between 4 and 16 m above it.
float csky_mist_height(vec3 fog_world) {
    float g = csky_mist_ground_at(fog_world.xz);
    float above = fog_world.y - g;
    return g + max(above, 0.0) * smoothstep(4.0, 16.0, above);
}

// How much valley mist covers a fragment. The top wanders by two octaves of noise, so it meets a flank on no level line.
// The sight line, from the eye down or up to the read height, is summed in segments, each under the top over its own
// middle, so every stretch reads the mist it crosses. ⚠ One top for the whole line, picked by the eye's height, draws a
// level line at the eye's horizon: a near level line is kilometres long, so a few metres of top there decide clear or white.
float csky_mist_amount(vec3 fog_world, vec3 camera_world) {
    if (csky_mist.z <= 0.0) {
        return 0.0;
    }
    float end_y = csky_mist_height(fog_world);
    float dist = distance(fog_world, camera_world);
    const int SEGMENTS = 8;
    float mean = 0.0;
    for (int i = 0; i < SEGMENTS; i++) {
        float t0 = float(i) / float(SEGMENTS), t1 = float(i + 1) / float(SEGMENTS);
        float h0 = mix(camera_world.y, end_y, t0), h1 = mix(camera_world.y, end_y, t1);
        float top = csky_mist_top(mix(camera_world.xz, fog_world.xz, 0.5 * (t0 + t1)), dist / float(SEGMENTS));
        mean += csky_mist_mean(min(h0, h1), max(h0, h1), top, csky_mist.y);
    }
    float lo = min(end_y, camera_world.y);
    float hi = max(end_y, camera_world.y);
    return csky_mist_cover(mean / float(SEGMENTS), lo, hi, dist);
}

// A sandstorm's dust layer (Session/World/WeatherRig.cs WriteDust): x = its top, world metres; y = the depth below the
// top over which it thins to nothing; z = extinction per metre. It veils a sight line by the dust the line crosses, so
// an eye over it sees a floor with a soft top and an eye inside it a short view.
// ⚠ z == 0, every sky's value but a sandstorm's, must leave csky_haze_amount exactly as it was.
global uniform vec4 csky_dust;
// The sky's own fog colour over the dust, linear; a = 1 under a dust layer and 0 with none.
global uniform vec4 csky_dust_clear;

// `haze` with the dust along the sight line laid over it.
float csky_dusted(float haze, vec3 fog_world, vec3 camera_world) {
    if (csky_dust.z <= 0.0) {
        return haze;
    }
    float lo = min(fog_world.y, camera_world.y);
    float hi = max(fog_world.y, camera_world.y);
    float mean = csky_mist_mean(lo, hi, csky_dust.x, csky_dust.y);
    return 1.0 - (1.0 - haze) * exp(-csky_dust.z * distance(fog_world, camera_world) * mean);
}

// TUNE: the sine of the angle over the horizon the dust layer's far edge feathers up into the sky across, about 5 degrees.
const float CSKY_DUST_FEATHER = 0.08;

// The share of the light from `world` reaching `camera_world` through the dust: the dust along the line, and for a far
// point low over the horizon the layer's far edge, which feathers up into the sky in place of a ruled line. 1 with none.
float csky_dust_through(vec3 world, vec3 camera_world) {
    if (csky_dust.z <= 0.0) {
        return 1.0;
    }
    vec3 to = world - camera_world;
    float dist = max(length(to), 1.0);
    float feather = mix(1.0, smoothstep(0.0, CSKY_DUST_FEATHER, to.y / dist), smoothstep(5000.0, 15000.0, dist));
    return (1.0 - csky_dusted(0.0, world, camera_world)) * feather;
}

// How far the eye at `camera_world` has climbed out through the dust layer's thinning top: 0 inside, 1 over it or with none.
float csky_dust_climbed(vec3 camera_world) {
    return csky_dust.z > 0.0 ? smoothstep(csky_dust.x - csky_dust.y, csky_dust.x, camera_world.y) : 1.0;
}

// The fog colour the sky and the clouds wear from `camera_world`: the view's own, and over a dust layer the sky's own
// as the eye climbs out, while the ground under the dust keeps csky_fog_color_at.
vec3 csky_sky_fog_color_at(vec3 camera_world) {
    vec3 fog = csky_fog_color_at(camera_world);
    if (csky_dust_clear.a > 0.0) {
        fog = mix(fog, csky_dust_clear.rgb, csky_dust_climbed(camera_world));
    }
    return fog;
}

// The weather's own fog, csky_fog_amount without the valley mist.
float csky_haze_amount(vec3 fog_world, vec3 camera_world) {
    vec2 fog_range = csky_fog_range;
    vec2 fog_alt = csky_fog_alt;
    if (csky_view_count > 1) {
        vec4 view = csky_view_at(camera_world)[2];
        fog_range = view.xy;
        fog_alt = view.zw;
    }
    float d = distance(fog_world.xz, camera_world.xz);
    // The volumetric clouds split the ray at the layer: the share below it crosses the held lower
    // zone's fog, the share above it the upper zone's range (csky_pc_fog: layer, upper near/far).
    float above = 0.0;
    if (csky_pc_fog.x > 0.0 && csky_view_count <= 1) {
        float lo = min(fog_world.y, camera_world.y);
        float hi = max(fog_world.y, camera_world.y);
        above = clamp((hi - csky_pc_fog.x) / max(hi - lo, 0.001), 0.0, 1.0);
    }
    // max() only guards the divisor: no shipped FOG_RANGES has near == far (and the no-fog range
    // is 1e8/1e9), but a divide-by-zero here would NaN the whole world, not one surface.
    float span = max(fog_range.y - fog_range.x, 0.001);
    float ramp = clamp((d * (1.0 - above) - fog_range.x) / span, 0.0, 1.0);
    float below_fog = ramp * (1.0 - smoothstep(fog_alt.x, fog_alt.y, min(fog_world.y, csky_pc_fog.x > 0.0 ? csky_pc_fog.x - 1.0 : fog_world.y)));
    if (above <= 0.0) {
        return csky_dusted(below_fog, fog_world, camera_world);
    }
    float upper = clamp((d * above - csky_pc_fog.y) / max(csky_pc_fog.z - csky_pc_fog.y, 0.001), 0.0, 1.0);
    return csky_dusted(1.0 - (1.0 - below_fog) * (1.0 - upper), fog_world, camera_world);
}

float csky_fog_amount(vec3 fog_world, vec3 camera_world) {
    float haze = csky_haze_amount(fog_world, camera_world);
    if (csky_mist.z > 0.0) {
        return 1.0 - (1.0 - haze) * (1.0 - csky_mist_amount(fog_world, camera_world));
    }
    return haze;
}

#endif
