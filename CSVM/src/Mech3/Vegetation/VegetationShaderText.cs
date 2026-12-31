namespace CSVM.Mech3.Vegetation;

/// <summary>The shader lines a vegetation card, a canopy clump and a near model share. A stamp keeps its light, lean and
/// fade where one hands it to the next.</summary>
public static class VegetationShaderText
{
    /// <summary>How far into the handover band the stamp's origin is, 0 inside it and 1 past it. It is the clumps'
    /// alpha and the share the card fades by.</summary>
    internal const string HandoverShare = "clamp((distance(origin, CAMERA_POSITION_WORLD) - " + CanopyClumps.HandoverParam
        + ".x) / max(" + CanopyClumps.HandoverParam + ".y - " + CanopyClumps.HandoverParam + ".x, 1.0), 0.0, 1.0)";

    /// <summary>The breeze's lean at a stamp's origin, which the card and its near model share so the swap does not jump.</summary>
    internal const string LeanLines = "    vec2 breeze = vec2(0.9397, 0.3420);\n"
        + "    float gust = 0.5 + 0.5 * sin(csky_time * 0.5235988 - dot(origin.xz, breeze) * 0.05);\n"
        + "    float flutter = sin(csky_time * 2.0943951 + dot(origin.xz, vec2(0.071, 0.113)));\n"
        + "    float lean = 0.012 + gust * (0.024 + 0.020 * flutter);\n";

    /// <summary>The sprite shader's distance-fog block, emitted only into the fogged variant.</summary>
    internal const string FogLines =
        "    vec3 fog_world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;\n"
        + "    float fog_amt = csky_fog_amount(fog_world, CAMERA_POSITION_WORLD);\n"
        + "    ALBEDO = mix(ALBEDO, csky_fog_color_at(CAMERA_POSITION_WORLD), csky_fog_on * fog_amt);\n";

    /// <summary>How far into the near models' band the stamp's origin is: 0 inside it, where the model alone draws.
    /// A spyglass disc's camera (<see cref="ShaderText.FlatSeaEye"/>) reads 1, past the band. It draws no model
    /// (<see cref="VegetationModels.Layer"/>), so the card and the clumps draw whole there, as with no models.</summary>
    internal static readonly string ModelShare = "(" + ShaderText.FlatSeaEye + " ? 1.0 : clamp((distance(origin, CAMERA_POSITION_WORLD) - "
        + VegetationModels.BandParam + ".x) / max(" + VegetationModels.BandParam + ".y - " + VegetationModels.BandParam + ".x, 1.0), 0.0, 1.0))";

    /// <summary>The Rich card's declarations: the sim clock its sway reads, the terrain shadow's
    /// include and its sun-side varyings. The handover band to the canopy clumps
    /// (CanopyClumps.Handover) is zero while none stand. The near models' band (VegetationModels)
    /// is zero on a card with no model. The Rich lines are emitted into the Rich variant alone, so
    /// the Original card's text never changes.</summary>
    public static string RichDecls => "\n#include \"res://shaders/csky_time.gdshaderinc\"\n" + TerrainShadowDecl
        + "varying float v_side;\nvarying flat float v_sun;\n"
        + "uniform vec2 " + CanopyClumps.HandoverParam + ";\nuniform vec2 " + VegetationModels.BandParam + ";\n"
        + "uniform float " + VegetationModels.ReachParam + " = 1.0;";

    /// <summary>The half of a Rich card facing the sun's bearing gains, whatever its height.
    /// Red gains more than blue, so it reads as lit foliage rather than grey. The cards are near black,
    /// so a smaller gain moved only a few sRGB levels. The gain is full a sixth of the card's width off
    /// its axis. No base darkening: the ground already paints a dark blob under each original tree.
    /// Unshaded, so the cloud and terrain shadows reach it as a gain (v_cloud, from SunLine), never through AO.</summary>
    public static string RichFragmentLines =>
        "    ALBEDO *= 1.0 + max(v_sun * clamp(v_side * 3.0, -1.0, 1.0), 0.0) * vec3(1.6, 1.5, 1.2);\n"
        + (Utils.ShadowQualitySetting.TerrainShadows ? "    ALBEDO *= v_cloud;\n" : "");

    /// <summary>The baked terrain shadow's include and the cloud gain's varying, for the three Rich
    /// vertex stages that read them (<see cref="SunLine"/>); empty under <c>--terrain-shadows=off</c>.</summary>
    public static string TerrainShadowDecl =>
        Utils.ShadowQualitySetting.TerrainShadows ? ShaderText.TerrainShadowInclude + "\nvarying flat vec3 v_cloud;\n" : "";

    /// <summary>How much the card's half facing the sun's bearing gains, before its side; the
    /// clumps and the models share it. Under a cliff's baked shadow the stamp's origin reads no
    /// sun, so no gain, and its colour darkens to the ambient share. Both shadows' gain is read once
    /// per stamp, at its origin, so a tree across a shadow's edge is all lit or all dark.</summary>
    public static string SunLine => SunLineAt("MODEL_MATRIX[3].xyz");

    /// <summary>The Rich card's vertex lines. The mirror reads a negative X axis off the instance
    /// basis. A card has vertices only at its base and top, so the sway is a lean about the base
    /// along a fixed breeze. It goes back through the face, so a hidden stamp's keep still
    /// collapses it. Periods of 12 s and 3 s divide ShaderTime.RolloverSecs, so the wrap shows no
    /// jump. The phase comes from the stamp's origin.</summary>
    public static string RichVertexLines =>
        "    v_alpha = csky_clutter_fade_alpha_reach(origin, CAMERA_POSITION_WORLD, INSTANCE_CUSTOM, " + VegetationModels.ReachParam + ");\n"
        + "    keep = step(0.004, v_alpha) * live;\n"
        + "    VERTEX.x *= MODEL_MATRIX[0].x < 0.0 ? -1.0 : 1.0;\n"
        + "    v_side = sign(VERTEX.x);\n"
        + SunLine
        + "    if (" + CanopyClumps.HandoverParam + ".y > 0.0) {\n"
        + "        v_alpha *= 1.0 - " + HandoverShare + ";\n"
        + "        keep *= step(0.004, v_alpha);\n"
        + "    }\n"
        + "    if (" + VegetationModels.BandParam + ".y > 0.0) {\n"
        + "        v_alpha *= " + ModelShare + ";\n"
        + "        keep *= step(0.004, v_alpha);\n"
        + "    }\n"
        + LeanLines
        + "    VERTEX += transpose(face) * vec3(breeze.x, 0.0, breeze.y) * (lean * VERTEX.y);\n";

    /// <summary><see cref="SunLine"/> reading both shadows at the world position <paramref name="at"/>.
    /// ⚠ Pass a point on the ground: one sunk under it reads the bake as shaded on lit ground.</summary>
    internal static string SunLineAt(string at) =>
        "    v_sun = dot(face[0].xz, normalize(csky_sun_dir.xz + vec2(1e-4, 0.0))) * clamp(csky_sun_light.y, 0.0, 1.0)"
        + (Utils.ShadowQualitySetting.TerrainShadows
            ? $" * csky_terrain_sun({at}) * csky_terrain_facing_at({at}, csky_sun_dir);\n"
                + $"    v_cloud = csky_terrain_unlit({at}, csky_vegetation_sun, csky_sun_dir);\n"
            : ";\n");

    /// <summary>The basis a card's vertices are turned by, the rendering half of its decoration model's own
    /// FacadeMode (docs/org/vertexLighting.md, "Facades: the same gate, a different N").
    /// A SphericalY glow takes the world-up facade look-at, which reads the eye's position and
    /// never its basis, so a roll leaves it alone. A CylindricalY card spins about its planted
    /// point's vertical alone, so a tree or a lamp post stays upright.</summary>
    internal static string FaceBasisLines(bool spherical) => spherical
        ? "    mat3 face = csky_facade_spherical(origin, CAMERA_POSITION_WORLD);"
        : "    vec2 to_cam = CAMERA_POSITION_WORLD.xz - origin.xz;\n"
            + "    float len = length(to_cam);\n"
            + "    vec2 dir = len > 1e-4 ? to_cam / len : vec2(0.0, 1.0);\n"
            + "    mat3 face = mat3(\n"
            + "        vec3(dir.y, 0.0, -dir.x),\n"
            + "        vec3(0.0, 1.0, 0.0),\n"
            + "        vec3(dir.x, 0.0, dir.y));";
}
