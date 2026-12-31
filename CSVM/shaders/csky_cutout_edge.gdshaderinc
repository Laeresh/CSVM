#ifndef CSKY_CUTOUT_EDGE_INC
#define CSKY_CUTOUT_EDGE_INC

// An alpha-to-coverage cutout's edge. The coverage is the one Godot's scene shader takes
// (compute_alpha_antialiasing_edge): alpha over its own change from pixel to pixel, half at `cut`,
// with the alpha raised by the mip level the texture is read at. `texel` is the UV in mip-0 texels.
//
// Godot takes it after its scissor has discarded, and a derivative is undefined beside a discarded
// pixel: on AMD the edge then draws whatever the register held (Utils.ShaderOrder). Take it here,
// before any discard, and leave ALPHA_SCISSOR_THRESHOLD and ALPHA_TEXTURE_COORDINATE unwritten.
//
// The result goes into ALPHA_ANTIALIASING_EDGE, and ALPHA must be 0.0 at the end. Godot then
// computes (0 - edge) / max(fwidth(0), 0.0001) + 0.5, which gives this coverage back out of
// constants, and it still sorts, shadows and pre-passes the surface as a coverage cutout.
float csky_cutout_edge(float alpha, float cut, vec2 texel) {
    vec2 dx = dFdx(texel);
    vec2 dy = dFdy(texel);
    float level = max(0.0, 0.5 * log2(max(dot(dx, dx), dot(dy, dy))));
    float raised = alpha * (1.0 + level * 0.25);
    float coverage = clamp((raised - cut) / max(fwidth(raised), 0.0001) + 0.5, 0.0, 1.0);
    return (0.5 - coverage) * 0.0001;
}

#endif
