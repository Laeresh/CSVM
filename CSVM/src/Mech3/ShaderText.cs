using System.Globalization;
using CSVM.Mech3.Scene;
using CSVM.Utils;

namespace CSVM.Mech3;

/// <summary>The pieces of shader source that several generators write into their texts. They are the includes, the
/// shared lines and terms, and the names of the globals. The scene, the clutter, the sea, the track, the cockpit and the
/// headset's quads all draw on it.</summary>
internal static class ShaderText
{
    // Shared shader source lives in res://shaders/*.gdshaderinc. Godot's shader preprocessor resolves
    // an #include in a Shader whose Code is assigned at runtime from C#.
    // ⚠ Keep these blocks in files, not C# const strings. Independently generated shaders share them.
    // A const string still lets each choose whether and where to emit the instance-uniform block,
    // which its ordering contract forbids (see csky_instance_uniforms.gdshaderinc).
    internal const string InstanceUniformsInclude =
        "#include \"res://shaders/csky_instance_uniforms.gdshaderinc\"";
    internal const string SrgbInclude =
        "#include \"res://shaders/csky_srgb.gdshaderinc\"";
    internal const string AtmosphereInclude =
        "#include \"res://shaders/csky_atmosphere.gdshaderinc\"";
    internal const string ClutterFadeInclude =
        "#include \"res://shaders/csky_clutter_fade.gdshaderinc\"";
    internal const string LightsInclude =
        "#include \"res://shaders/csky_lights.gdshaderinc\"";
    internal const string TimeInclude =
        "#include \"res://shaders/csky_time.gdshaderinc\"";
    internal const string MipBiasInclude =
        "#include \"res://shaders/csky_mip_bias.gdshaderinc\"";
    internal const string FacadeInclude =
        "#include \"res://shaders/csky_facade.gdshaderinc\"";
    internal const string OceanInclude =
        "#include \"res://shaders/csky_ocean.gdshaderinc\"";
    internal const string TerrainShadowInclude =
        "#include \"res://shaders/csky_terrain_shadow.gdshaderinc\"";

    /// <summary>TUNE. The generated ground's normal map relief, a factor on the slopes the map stores.</summary>
    internal const string GroundNormalStrength = "2.5";

    /// <summary>The fine detail layer: a picture's own brightness at <see cref="FineDetailRepeats"/> times its frequency, as a
    /// factor about its mean. A profile's strength scales its contrast near the camera, and it fades out from DetailNear to DetailFar metres.
    /// The mean is the picture's last mip level, and the quotient is guarded.</summary>
    internal const string FineDetailFunction = $$"""
        float csky_fine_detail(sampler2D tex, vec2 uv, float strength, float dist) {
            vec3 fine = texture(tex, uv * {{FineDetailRepeats}}).rgb;
            vec3 mean = textureLod(tex, vec2(0.5), 14.0).rgb;
            float ratio = clamp(dot(fine, vec3(0.3, 0.59, 0.11)) / max(dot(mean, vec3(0.3, 0.59, 0.11)), 1e-3), 0.5, 1.6);
            return max(1.0 + (ratio - 1.0) * strength * (1.0 - smoothstep({{FineDetailNear}}, {{FineDetailFar}}, dist)), 0.0);
        }
        """;

    // TUNE. The detail's frequency over its picture's own, and the metres over which it fades out.
    internal const string FineDetailRepeats = "16.0", FineDetailNear = "25.0", FineDetailFar = "110.0";

    /// <summary>The ground normal arm's fragment lines, after ALBEDO. The map stores x along +u and y along +v
    /// (<c>ground_textures.py</c>). The frame is read off screen derivatives, so a mirrored repeat turns its frame with
    /// its UVs. ⚠ Keep them outside any branch: they read screen derivatives.</summary>
    internal const string GroundNormalBump = $$"""
            vec3 gn_dp1 = dFdx(VERTEX);
            vec3 gn_dp2 = dFdy(VERTEX);
            vec2 gn_duv1 = dFdx(UV);
            vec2 gn_duv2 = dFdy(UV);
            vec3 gn_n = normalize(NORMAL);
            vec3 gn_p2 = cross(gn_dp2, gn_n);
            vec3 gn_p1 = cross(gn_n, gn_dp1);
            vec3 gn_t = gn_p2 * gn_duv1.x + gn_p1 * gn_duv2.x;
            vec3 gn_b = gn_p2 * gn_duv1.y + gn_p1 * gn_duv2.y;
            float gn_s = sign(dot(cross(gn_dp1, gn_dp2), gn_n)) * inversesqrt(max(max(dot(gn_t, gn_t), dot(gn_b, gn_b)), 1e-20));
            vec3 gn_m = texture(ground_normal_tex, UV, csky_mip_bias).rgb * 2.0 - 1.0;
            NORMAL = normalize(gn_n * gn_m.z + (gn_t * gn_m.x + gn_b * gn_m.y) * (gn_s * {{GroundNormalStrength}}));
        """;

    /// <summary>The animation runtime's <c>OBJECT_OPACITY_STATE</c> translucency, a per-instance
    /// multiplier on ALPHA, because materials are cached and this changes at runtime. Declared in the
    /// shared ordered preamble, but emitted ONLY into variants that already write ALPHA. An opaque
    /// variant has no alpha path, and adding one would move it into the transparent pass.
    /// ⚠ <c>AnimRuntime</c> must test for this term, not the uniform name; the declaration
    /// is everywhere, so only the term marks a shader that reads opacity.</summary>
    internal const string OpacityTerm = " * csky_opacity";

    /// <summary>The debug overlays' per-instance tint (<c>UI.Overlays.ClassOverlay</c>). It is the LAST
    /// write fragment() makes to ALBEDO, so a tinted object reads as its class colour at any
    /// distance. While the overlay is off, <c>mix(x, t, 0.0)</c> is exactly <c>x</c> and the line
    /// changes no pixel. ⚠ Do not move this into a <c>MaterialOverride</c>/<c>MaterialOverlay</c>.
    /// That is a different shader, carrying neither the depth bias nor the billboard spin and
    /// defaulting to <c>cull_back</c> where this world is <c>cull_front</c>.</summary>
    internal const string TintLine = "    ALBEDO = mix(ALBEDO, csky_tint.rgb, csky_tint.a);";

    /// <summary>Enhanced only: the declarations a blended surface takes to draw after the volumetric slab.
    /// <c>over_slab</c> is set while the material holds <see cref="DrawOrder.OverSlabPriority"/>.</summary>
    internal const string SlabVeilDecl = "uniform bool over_slab = false;\n"
        + "#include \"res://shaders/csky_volumetric_clouds.gdshaderinc\"";

    /// <summary>The fragment half of <see cref="SlabVeilDecl"/>, after ALPHA is written. The surface dims by
    /// the cloud between this fragment and the eye, so a cloud in front still hides it.</summary>
    internal const string SlabVeilLine = "    if (over_slab) { ALPHA *= csky_pc_veil_at(CAMERA_POSITION_WORLD, "
        + "(INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz); }";

    /// <summary>A fogged surface's line after <see cref="SlabVeilLine"/>. The slab draws the scene past the
    /// fog as sky, so a surface over it fades out with the fog.</summary>
    internal const string SlabFogLine = "    if (over_slab) { ALPHA *= 1.0 - csky_fog_on * fog_amt; }";

    /// <summary>The global uniform holding the left eye of the frame being drawn. It is the eye's
    /// offset from the XR origin in world axes, written by <c>Launch/XrEyeFeed.cs</c>.</summary>
    internal const string XrEyeLeftGlobal = "csky_xr_eye_left";

    /// <summary>The right eye's twin of <see cref="XrEyeLeftGlobal"/>.</summary>
    internal const string XrEyeRightGlobal = "csky_xr_eye_right";

    /// <summary>The XR origin's world position, for the terms that need the interior's true place in
    /// the world: the point lights and the sun's shadow pass.</summary>
    internal const string XrOriginGlobal = "csky_xr_origin";

    /// <summary>The stencil value the stereo interior's opaque and cutout surfaces write. A
    /// full-view layer drawn over the world reads it to leave the interior clear, wherever its
    /// depth (<c>Display/HeadLockedQuads.cs</c>). Nothing else in the game writes the stencil.</summary>
    internal const int XrInteriorStencil = 1;

    /// <summary>The three global uniforms <see cref="SceneBuilder.XrPreciseInterior"/> reads, as declared.</summary>
    internal const string XrInteriorGlobals = "global uniform vec3 " + XrEyeLeftGlobal + ";\n"
        + "global uniform vec3 " + XrEyeRightGlobal + ";\n"
        + "global uniform vec3 " + XrOriginGlobal + ";";

    // Enhanced mode only: what a surface SurfaceClass.Of calls water gets instead of
    // the matte world values. Screen-space reflection then has a glossy surface to march against.
    // TUNE, judged at the controls: roughness sets how far a reflection smears, specular how much
    // of it survives at a glancing angle. Roughness is also what quiets a per-texel reflection
    // flicker, because it blurs a lost ray across its neighbours instead of dimming the water.
    // The wave ocean shades toward both where it calms (Effects/Ocean.cs).
    internal const float WaterRoughness = 0.25f;
    internal const float WaterSpecular = 0.5f;

    /// <summary>The global the interior adds on its albedo, the linear grey fill that raises its zone's
    /// light to the floor (<c>WeatherRig.InteriorLift</c>). Zero leaves it as lit.</summary>
    internal const string InteriorLiftParam = "csky_interior_lift";

    /// <summary>The shader condition that the drawing camera is a spyglass disc's, which shows the flat
    /// sea: it carries <see cref="CullLayers.FlatSeaLayer"/> and not the sun's layer. Read in
    /// both stages: the ocean's grid collapses on it and the sheet's hide steps back. The vegetation
    /// cards and clumps keep no cell for a near model on it (<c>VegetationShaderText.ModelShare</c>). ⚠ Keep the sun's
    /// bit; a pass reporting every layer (a fresh camera, a shadow pass) would read as the disc. ⚠ Keep
    /// engine statics out of this type: the unit tests read it, and their host cannot build one.</summary>
    internal static string FlatSeaEye => string.Create(CultureInfo.InvariantCulture,
        $"((CAMERA_VISIBLE_LAYERS & {CullLayers.FlatSeaLayer | CullLayers.SunLayer}u) == {CullLayers.FlatSeaLayer}u)");

    /// <summary>The one biased albedo fetch every mip-mapped arm emits, defined in
    /// <c>csky_mip_bias.gdshaderinc</c> beside the global it reads.
    /// ⚠ Never emit a bare <c>texture(albedo_tex, ...)</c> anywhere. The original applies the
    /// chapter's bias as one device render state. An arm sampling unbiased draws that chapter at a
    /// mip level the original never chose (docs/org/textures.md).</summary>
    internal static string SampleAlbedo(string uv) => $"csky_sample_albedo(albedo_tex, {uv})";

    /// <summary>The <c>light()</c> of an Enhanced arm the baked terrain shadow reaches. It is Godot's
    /// own diffuse and specular from <c>csky_terrain_shadow.gdshaderinc</c>, the directional light
    /// scaled by <paramref name="sun"/>. That is the arm's expression for the bake's share at its
    /// fragment. <paramref name="specular"/> is the arm's SPECULAR, which <c>light()</c> cannot
    /// read. The cloud lab's tint is read at the world position <paramref name="tintAt"/>; null takes none.</summary>
    internal static string TerrainShadowLight(string sun, float specular, string? tintAt) => $@"
void light() {{
    vec3 csky_diffuse, csky_specular;
    csky_terrain_light(LIGHT_IS_DIRECTIONAL ? {sun} : 1.0, NORMAL, LIGHT, VIEW, LIGHT_COLOR, ATTENUATION, ROUGHNESS,
        {(0.16f * specular * specular).ToString("0.0####", CultureInfo.InvariantCulture)}, SPECULAR_AMOUNT, csky_diffuse, csky_specular);
    DIFFUSE_LIGHT += csky_diffuse{(tintAt == null ? "" : $" + (LIGHT_IS_DIRECTIONAL ? csky_cloud_tint({tintAt}) : vec3(0.0))")};
    SPECULAR_LIGHT += csky_specular;
}}";
}
