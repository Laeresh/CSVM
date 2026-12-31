#ifndef CSKY_BEAMS_INC
#define CSKY_BEAMS_INC

// The lit headlights as the unshaded Enhanced vegetation reads them, since a SpotLight3D lights shaded
// materials alone (Mech3/Vegetation/VegetationBeams.cs, which packs the table from the live lights). One row per
// beam: lamp xyz and its range; direction xyz and the cone's cosine; the linear colour times the energy.
// csky_beam_count = 0, no beam lit, skips it all.
global uniform sampler2D csky_beam_data;
global uniform int csky_beam_count;

// TUNE: the N.L foliage takes a beam at, on every face and at every distance. Appalachia's look grades the lit colour after it. A half-lit normal's, as the sun's
// share of csky_vegetation_light is taken, so neither a card's back nor a model beside its card shows darker.
const float CSKY_BEAM_FACING = 0.5;

// The beams' light on foliage at a world position, a factor on its linear colour. The range window and the cone's
// rim are Godot's own for a spot (scene_forward_lights_inc.glsl), with the attenuation at 0 and the cone's at 1.
// shortcut: no shadow, so a tree past a crest or a wall is lit where the ground under it is not; pass the light's shadow map when that shows.
vec3 csky_beam_light(vec3 world) {
    vec3 sum = vec3(0.0);
    for (int i = 0; i < csky_beam_count; i++) {
        vec4 lamp = texelFetch(csky_beam_data, ivec2(0, i), 0);
        vec3 ray = world - lamp.xyz;
        float dist = max(length(ray), 0.001);
        if (dist >= lamp.w) {
            continue;
        }
        vec4 aim = texelFetch(csky_beam_data, ivec2(1, i), 0);
        float rim = (1.0 - max(dot(ray / dist, aim.xyz), aim.w)) / (1.0 - aim.w);
        float reach = dist / lamp.w;
        reach *= reach;
        float window = max(1.0 - reach * reach, 0.0);
        sum += texelFetch(csky_beam_data, ivec2(2, i), 0).rgb * (window * window * (1.0 - rim) * CSKY_BEAM_FACING);
    }
    return sum;
}

#endif
