using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Extraction;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Vegetation;

/// <summary>
/// A listed card species' 3D look-alike, drawn under Rich on its card's stamps near the camera. It dithers
/// over to the card beyond a band and is never solid. A model pack's file comes first, then the one shipped
/// beside the clump tile (<c>data/vegetation_models/&lt;chapter&gt;/&lt;card&gt;.glb.bin</c>). A species with
/// neither draws its card as before. The model takes the card's unlit shading, graded to the card's mean
/// colour, with the card's sun-side gain read off its normals. <see cref="ClutterInstances"/> draws it.
/// Mech3.md has the rules.
/// </summary>
public static class VegetationModels
{
    /// <summary>TUNE. The Near word's band: inside <see cref="NearM"/> the model alone draws, past <see cref="FarM"/>
    /// the card alone. Plain metres, so no View Distance moves the cost. It stays inside C1's clump handover (1000 m)
    /// and, at the default View Distance, inside the firs' and spruces' card fades. A model fades out with its card.</summary>
    public const float NearM = 400f, FarM = 600f;

    /// <summary>TUNE. The Far word's band, past Near's and still inside the clump handover. A bush's card or C4's spruce
    /// may fade first and take its model with it; the firs and palms fade past 1200 m.</summary>
    public const float FarNearM = 600f, FarFarM = 900f;

    /// <summary>TUNE. How much further than the Far band the Very Far and Extreme words draw, both edges scaled.
    /// The words push the Rich cards' fade and the clump handover out as far (<see cref="Reach"/>), so cards
    /// still stand over the band.</summary>
    public const float VeryFarScale = 1.5f, ExtremeScale = 2f;

    /// <summary>The shader parameter a Rich card and its model read <see cref="ReachSq"/> from.</summary>
    public const string ReachParam = "vegetation_reach_sq";

    /// <summary>The edge of the square cells the models are cut into, so a pane reaches a handful of them.</summary>
    public const float CellM = 256f;

    /// <summary>The visual layer every model node draws on, the sun's, which every pane camera draws and a spyglass
    /// disc's does not. No disc draws a model, and the card and C3's clumps draw whole there (ClutterBuilder's
    /// model share). ⚠ Never put a model on layer 1 as well: a layer mask draws on any shared bit.</summary>
    public const uint Layer = CullLayers.SunLayer;

    /// <summary>The shader parameter the card's Rich material and the model read the band from. It is zero on
    /// a card with no model, which then draws at every distance.</summary>
    public const string BandParam = "vegetation_model_band";

    /// <summary>The albedo gain a material made with <c>gain</c> reads, 1 by default. A model with no card to meet, as C5's
    /// city tree, takes its night level from it, not from <c>WeatherRig.VegetationLightOf</c>.
    /// Every other material's text lacks it.</summary>
    public const string GainParam = "model_gain";

    /// <summary>True on a <c>far</c> material: the model draws the card's side of the band. A uniform, not text, so the
    /// near and far model share one shader and the first Enhanced frame builds its variants once.</summary>
    public const string FarSideParam = "far_side";

    /// <summary>The canopy material's parameter for how far, in model metres, the painted surface stands over
    /// a crown's sunk origin. The crown reads the terrain and cloud shadows there.</summary>
    public const string SunLiftParam = "sun_lift";

    /// <summary>The sample points per triangle edge <see cref="SurfaceMean"/> reads, 21 a triangle.</summary>
    public const int SurfaceSamples = 6;

    /// <summary>The share of a tree's height, from its top, both of the grade's means read. The crown stands in it on
    /// every species, and the trunk and C3's sand patch at a palm card's foot fall below it.</summary>
    public const float CrownShare = 0.5f;

    /// <summary>How far one channel's gain may stray from the luminance ratio, so the grade keeps the model's hue.</summary>
    public const float MaxChroma = 0.1f;

    /// <summary>The forest's tree parameters (<see cref="GeneratedForest"/>): its tier, 0 hero, 1 middle, 2 far. Then the
    /// two switch bands in metres (hero to middle in x, y), the draw end band, and the untinted atlas rectangle.</summary>
    public const string ForestTierParam = "forest_tier", ForestBandsParam = "forest_bands", ForestEndParam = "forest_end", WoodUvParam = "wood_uv", ForestThinParam = "forest_thin", CardMarkParam = "forest_card_mark", HandoffParam = "forest_handoff";

    // The sun on a model: the view's vertex term on its normal over the term's value at a half-lit
    // normal. Both read the view drawing it. A model keeps its graded brightness and gains a lit and a
    // shaded side.
    internal const string SunLitLines = "    vec2 sun_pair = csky_vegetation_sun;\n"
        + "    ALBEDO *= csky_vegetation_vertex_light_at(v_normal, CAMERA_POSITION_WORLD) / max(sun_pair.x + 0.5 * sun_pair.y, 1e-3);\n";

    // The grade's bounds: a model whose colours are that far off the card is a bad file, not a grade.
    private const float MinGrade = 0.25f, MaxGrade = 4f;
    // A crown takes only part of the sun term: under a strong sun and weak ambient its shaded faces read near-black.
    private static readonly string CanopySunLitLines = FormattableString.Invariant(
        $"    vec2 sun_pair = csky_vegetation_sun;\n    ALBEDO *= mix(1.0, csky_vegetation_vertex_light_at(v_normal, CAMERA_POSITION_WORLD) / max(sun_pair.x + 0.5 * sun_pair.y, 1e-3), {CanopyClumps.CrownSunShare:0.###});\n")
        + CanopyClumps.SaturationLine;

    private static readonly Dictionary<(bool Lit, bool Fogged, bool Canopy, bool Gain, bool Scaled), ModeShader> Shaders = new();

    // shortcut: held until HdModels.Current changes, so a chapter's models stay in memory after it; clear per session if that matters.
    private static readonly Dictionary<(string, string, Vector3?, float), Model?> Imported = new();
    private static object? _importedFor;

    // ponytail: the map edge's model copies cast none, and no option or live switch reaches it.

    private static ModeShader? _forestShader;

    /// <summary>Gets or sets whether the models cast the sun's shadow, <c>--vegetation-shadows=on</c>. A
    /// prototype, off by default. The launcher sets it once from the spec, before the first model is built.</summary>
    public static bool CastShadows { get; set; }

    /// <summary>The cast setting a model cell takes under <see cref="CastShadows"/>.</summary>
    public static GeometryInstance3D.ShadowCastingSetting Casting =>
        CastShadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;

    /// <summary>The band both sides read under the standing <see cref="VegetationModelsSetting"/> word: near and
    /// far in metres, zero for Off.</summary>
    public static Vector2 Band => BandFor(VegetationModelsSetting.Word);

    /// <summary>How much further the Rich cards fade and the clumps take over under the standing word. It is the
    /// word's scale for Very Far and Extreme, 1 otherwise.</summary>
    public static float Reach => VegetationModelsSetting.Word switch
    {
        VegetationModelsSetting.VeryFar => VeryFarScale,
        VegetationModelsSetting.Extreme => ExtremeScale,
        _ => 1f,
    };

    /// <summary><see cref="Reach"/> as the fade's squared-distance factor, which multiplies the clutter fade scale.</summary>
    public static float ReachSq => 1f / (Reach * Reach);

    /// <summary>Whether the standing word draws models at all.</summary>
    public static bool On => Band.Y > 0f;

    /// <summary>The forest's look uniforms: bark tint, the crown tint's gain and saturation, and how much of the ground's
    /// facing term the trees take. Also the hero and middle bands' per-tree fade share and the stand-ins' saturation.
    /// Shared with <see cref="GeneratedForest"/>'s canopy surface.</summary>
    public static string ForestLookLines =>
        "uniform vec3 bark_tint = vec3(1.0);\nuniform vec4 forest_grade = vec4(1.0);\nuniform float forest_facing = 1.0;\nuniform vec4 forest_light = vec4(1.0, 1.0, 1.0, 100.0);\n"
        + "uniform vec2 forest_dither = vec2(0.25);\nuniform float forest_card_saturation = 1.0;\n"
        // The light: a gain, the sun term's share, the sun-side gain's share, and a highlight shoulder that keeps the hue.
        + "float forest_sun(float l) {\n    return mix(1.0, l, forest_light.y);\n}\n"
        + "vec3 forest_finish(vec3 c) {\n    vec3 x = c * forest_light.x;\n    float l = dot(x, vec3(0.2126, 0.7152, 0.0722));\n    float knee = forest_light.w * 0.5;\n"
        + "    return l <= knee ? x : x * (knee + (l - knee) / (1.0 + (l - knee) / knee)) / l;\n}\n"
        + "vec3 forest_graded(vec3 c) {\n    return mix(vec3(dot(c, vec3(0.2126, 0.7152, 0.0722))), c, forest_grade.w) * forest_grade.rgb;\n}\n"
        + (Utils.ShadowQualitySetting.TerrainShadows
            ? "float forest_facing_at(vec3 w, vec3 s) {\n    return mix(1.0, csky_terrain_facing_at(w, s), forest_facing);\n}\n"
                + "vec3 forest_unlit(vec3 world, vec2 sun_pair, vec3 sun_dir) {\n"
                + "    vec3 gain = csky_cloud_unlit(world, sun_pair);\n"
                + "    float shade = 1.0 - csky_terrain_baked_sun(world) * forest_facing_at(world, sun_dir);\n"
                + "    float diffuse = 0.5 * sun_pair.y;\n"
                + "    return shade <= 0.0 ? gain : max(gain - shade * csky_cloud_sun(world) * diffuse / max(sun_pair.x + diffuse, 1e-3), vec3(0.0));\n}\n"
                // A tree's cloud light, read once per vertex at its origin: one tap through the heads' slab, not csky_cloud_cover_lit's four.
                // The sun term and the unlit gain share it, where csky_terrain_sun and csky_terrain_unlit would each march again.
                + "float forest_cover(vec3 w) {\n    if (csky_pc_ground_sun.w <= 0.0) {\n        return csky_cloud_cover(w);\n    }\n    vec3 s = csky_pc_ground_sun.xyz;\n    if (s.y < 0.05) {\n        return 0.0;\n    }\n"
                + "    float t0 = max(csky_pc_heads_layer.x - w.y, 0.0) / s.y;\n    float t1 = max(csky_pc_heads_layer.y - w.y, 0.0) / s.y;\n    return csky_pc_shade(csky_pc_heads_od_pw(w + s * (0.5 * (t0 + t1)), t1 - t0, 1.0), t1 - t0);\n}\n"
                + "float forest_tree_light(vec3 w, vec2 sp, vec3 sd, out vec3 unlit) {\n    float cover = csky_cloud_shadow.w > 0.0 || csky_cloud_shadow_tint != vec3(0.0) ? forest_cover(w) : 0.0;\n"
                + "    float deck = csky_pc_deck_sun(w);\n    float diffuse = 0.5 * sp.y;\n    float share = diffuse / max(sp.x + diffuse, 1e-3);\n"
                + "    float cloud = csky_cloud_shadow.w > 0.0 ? (1.0 - csky_cloud_shadow.w * cover) * deck : deck;\n    float deckg = 1.0 - (1.0 - deck) * share;\n"
                + "    vec3 gain = csky_cloud_shadow.w > 0.0 ? vec3((1.0 - (csky_cloud_shadow.w * diffuse + csky_cloud_shadow_ambient * sp.x) / max(sp.x + diffuse, 1e-3) * cover) * deckg) : vec3(deckg);\n"
                + "    if (csky_cloud_shadow_tint != vec3(0.0)) {\n        float strength = max(csky_cloud_shadow_tint.r, max(csky_cloud_shadow_tint.g, csky_cloud_shadow_tint.b));\n        gain += (csky_cloud_shadow.w > 0.0 ? csky_cloud_shadow_tint * cover : vec3(0.0)) + vec3(0.0, 0.0, strength) * (1.0 - deck);\n    }\n"
                + "    float baked = csky_terrain_baked_sun(w);\n    float shade = 1.0 - baked * csky_terrain_facing_at(w, sd);\n    unlit = shade <= 0.0 ? gain : max(gain - shade * cloud * share, vec3(0.0));\n    return baked * cloud;\n}\n"
            : "");

    /// <summary>The band of one <see cref="VegetationModelsSetting"/> word, zero for Off.</summary>
    public static Vector2 BandFor(string word) => word switch
    {
        VegetationModelsSetting.Near => new Vector2(NearM, FarM),
        VegetationModelsSetting.Far => new Vector2(FarNearM, FarFarM),
        VegetationModelsSetting.VeryFar => new Vector2(FarNearM, FarFarM) * VeryFarScale,
        VegetationModelsSetting.Extreme => new Vector2(FarNearM, FarFarM) * ExtremeScale,
        _ => Vector2.Zero,
    };

    /// <summary>The model of <paramref name="species"/> (the card's model name without <c>.flt</c>) on
    /// <paramref name="chapter"/>: a model pack's under the chapter key, else the shipped one, else null. A file
    /// that fails to import is warned and passed over, so a broken replacement keeps the shipped model. The
    /// grade matches <paramref name="card"/>, the card's image.</summary>
    public static Model? For(string chapter, string species, Image? card)
    {
        card?.Convert(Image.Format.Rgba8);
        return ForMean(chapter, species, card != null ? MeanLinear(card.GetData(), card.GetWidth(), card.GetHeight(), CrownShare) : null);
    }

    /// <summary>The model as <see cref="For(string, string, Image?)"/> reads it, graded to <paramref name="cardMean"/>,
    /// a mean linear colour, where no one card image is what the model must meet. <paramref name="maxChroma"/> is
    /// <see cref="Grade"/>'s.</summary>
    public static Model? ForMean(string chapter, string species, Vector3? cardMean, float maxChroma = MaxChroma)
    {
        // One import per model and grade while the same HD set is current: a forest asks for each several times.
        var memo = (chapter.ToUpperInvariant(), species, cardMean, maxChroma);
        lock (Imported)
        {
            if (!ReferenceEquals(_importedFor, HdModels.Current))
            {
                Imported.Clear();
                _importedFor = HdModels.Current;
            }
            if (Imported.TryGetValue(memo, out var known))
                return known;
        }
        var imported = ImportFor(chapter, species, cardMean, maxChroma);
        lock (Imported)
        {
            Imported[memo] = imported;
        }
        return imported;
    }

    /// <summary>A material drawing <paramref name="model"/> as a card of the given render flags and width in
    /// metres draws. A <paramref name="canopy"/> model stands on no card, so no card fade bounds it. Its
    /// instance basis scales it, and its band hands it over to the crowns of <see cref="CanopyClumps"/>. A
    /// <paramref name="far"/> model takes the card's side of the band: it draws the dither cells the near model gives up.
    /// A <paramref name="gain"/> material scales its albedo by <see cref="GainParam"/>. A <paramref name="scaled"/> one
    /// scales by its instance basis as a canopy model does, keeping the card fade.</summary>
    public static ShaderMaterial Material(Model model, bool lit, bool fogged, float cardWidth, bool canopy = false, bool far = false, bool gain = false,
        bool scaled = false)
    {
        ShaderTwins.EnsureCurrent();
        if (!Shaders.TryGetValue((lit, fogged, canopy, gain, scaled), out var shader))
        {
            Shaders[(lit, fogged, canopy, gain, scaled)] = shader = ShaderTwins.Make(
                () => CastingCode(ShaderCode(lit, fogged, canopy, gain, scaled)), "vegetation-model",
                $"vegetation-model:{(lit ? "l" : "")}{(fogged ? "f" : "")}{(canopy ? "c" : "")}{(gain ? "g" : "")}{(scaled ? "s" : "")}");
        }
        // A coverage cutout sorting with the blends paints over a truss in front of it (DrawOrder.CutoutRenderPriority).
        var material = ShaderTwins.Follow(new ShaderMaterial { RenderPriority = DrawOrder.CutoutRenderPriority }, shader);
        material.SetShaderParameter("albedo_tex", model.Albedo);
        material.SetShaderParameter("grade", model.Grade);
        material.SetShaderParameter("half_width", Math.Max(cardWidth / 2f, 0.1f));
        material.SetShaderParameter(BandParam, Band);
        if (!canopy)
            material.SetShaderParameter(ReachParam, ReachSq);
        if (far)
            material.SetShaderParameter(FarSideParam, true);
        return material;
    }

    /// <summary>A forest tree's material: <see cref="Material"/>'s lit, fogged, basis-scaled model drawn by
    /// <see cref="ForestShaderCode"/>, which picks its tier per tree.</summary>
    public static ShaderMaterial ForestMaterial(Model model, float cardWidth, int tier, Vector4 bands, Vector2 end, Vector4 woodUv, Vector3 thin)
    {
        var material = Material(model, lit: true, fogged: true, cardWidth: cardWidth, scaled: true);
        ShaderTwins.Follow(material, _forestShader ??= ShaderTwins.Make(ForestShaderCode, "forest-tree", "forest-tree"));
        material.SetShaderParameter(ReachParam, 1f);
        material.SetShaderParameter(ForestTierParam, tier);
        material.SetShaderParameter(ForestBandsParam, bands);
        material.SetShaderParameter(ForestEndParam, end);
        material.SetShaderParameter(WoodUvParam, woodUv);
        material.SetShaderParameter(ForestThinParam, thin);
        return material;
    }

    // The scaled model's text with the tier pick and the wood gate edited in. Every other material keeps ShaderCode's
    // text unchanged, so no existing variant moves. Each tree switches tier at its own distance inside a band.
    // It dithers across a quarter of the band, so a tier edge never shows as a ring.
    public static string ForestShaderCode()
    {
        string code = ShaderCode(lit: true, fogged: true, canopy: false, gain: false, scaled: true);
        string Swap(string text, string from, string to) =>
            text.Contains(from, StringComparison.Ordinal) ? text.Replace(from, to, StringComparison.Ordinal) : throw new InvalidOperationException($"forest shader: '{from}' not found");
        code = Swap(code, $"uniform bool {FarSideParam} = false;", $"uniform bool {FarSideParam} = false;\n"
            + $"uniform int {ForestTierParam} = 0;\nuniform vec4 {ForestBandsParam};\nuniform vec2 {ForestEndParam};\nuniform vec4 {WoodUvParam} = vec4(2.0);\nuniform vec3 {ForestThinParam} = vec3(1e6, 1e6, 1.0);\nuniform bool {CardMarkParam} = false;\nuniform bool {HandoffParam} = false;\nvarying flat float v_card2;\nvarying flat float v_hand;\nvarying flat float v_foot;\n"
            + ForestLookLines);
        if (Utils.ShadowQualitySetting.TerrainShadows)
        {
            code = Swap(code, " * csky_terrain_sun(MODEL_MATRIX[3].xyz) * csky_terrain_facing_at(MODEL_MATRIX[3].xyz, csky_sun_dir);\n    v_cloud = csky_terrain_unlit(MODEL_MATRIX[3].xyz, csky_vegetation_sun, csky_sun_dir);\n",
                " * forest_tree_light(MODEL_MATRIX[3].xyz, csky_vegetation_sun, csky_sun_dir, fcloud) * csky_terrain_facing_at(MODEL_MATRIX[3].xyz, csky_sun_dir);\n    v_cloud = fcloud;\n");
            code = Swap(code, "    v_sun = dot(face[0].xz", "    vec3 fcloud;\n    v_sun = dot(face[0].xz");
        }
        code = Swap(code, "VERTEX = (VIEW_MATRIX * vec4(origin + v * keep, 1.0)).xyz;",
            "bool trunk = all(greaterThanEqual(UV, wood_uv.xy)) && all(lessThanEqual(UV, wood_uv.zw)) && length(VERTEX.xz) < 0.9;\n"
            // The basis carries the crown's width in x and the trunk's girth in z; the shader's own scale is the height in y.
            + "    v.xz *= (trunk ? abs(MODEL_MATRIX[2].z) : abs(MODEL_MATRIX[0].x)) / MODEL_MATRIX[1].y;\n"
            + "    float fd = distance(origin, CAMERA_POSITION_WORLD);\n"
            + "    float fj = float(h & 1023u) / 1023.0;\n"
            + $"    vec3 fw = vec3({ForestBandsParam}.y - {ForestBandsParam}.x, {ForestBandsParam}.w - {ForestBandsParam}.z, {ForestEndParam}.y - {ForestEndParam}.x) * vec3(forest_dither.x, {HandoffParam} ? 0.25 : forest_dither.y, 0.25) + 1.0;\n"
            + $"    float fa = clamp((fd - mix({ForestBandsParam}.x, {ForestBandsParam}.y - fw.x, fj)) / fw.x, 0.0, 1.0);\n"
            + $"    float fb = clamp((fd - mix({ForestBandsParam}.z, {ForestBandsParam}.w - fw.y, fj)) / fw.y, 0.0, 1.0);\n"
            + $"    v_far = 1.0 - clamp((fd - mix({ForestEndParam}.x, {ForestEndParam}.y - fw.z, fj)) / fw.z, 0.0, 1.0);\n"
            + "    v_card = v_far * fa;\n"
            + "    v_card2 = v_far * fb;\n"
            + "    v_foot = origin.y;\n"
            + "    v_hand = fb;\n"
            + $"    keep = live * step(0.004, {ForestTierParam} == 0 ? v_far - v_card : {ForestTierParam} == 1 ? v_card - v_card2 : v_card2);\n"
            // Past the thin band a share of the trees drops, each at its own distance, and the rest widen to cover for them.
            + $"    float fkeep = mix(1.0, {ForestThinParam}.z, clamp((fd - {ForestThinParam}.x) / max({ForestThinParam}.y - {ForestThinParam}.x, 1.0), 0.0, 1.0));\n"
            + "    keep *= step(float((h * 0x2C1B3C6Du) >> 22u) / 1023.0, fkeep);\n"
            + "    v.xz *= inversesqrt(fkeep);\n"
            + "    VERTEX = (VIEW_MATRIX * vec4(origin + v * keep, 1.0)).xyz;");
        // A stand-in card fades as it turns edge-on. A crossed card seen from above, or the level card seen level, never shows as a line.
        code = Swap(code, "    ALPHA = col.a;", $"    ALPHA = col.a * ({ForestTierParam} == 2 ? smoothstep(0.25, 0.5, abs(dot(normalize(cross(dFdx(VERTEX), dFdy(VERTEX))), normalize(VERTEX)))) : 1.0);");
        code = Swap(code, $"if ({FarSideParam} ? !csky_clutter_dither_keep(FRAGCOORD.xy, v_card) : !csky_clutter_dither_keep(FRAGCOORD.xy, v_far) || csky_clutter_dither_keep(FRAGCOORD.xy, v_card)) {{",
            $"if ({ForestTierParam} == 0 ? !csky_clutter_dither_keep(FRAGCOORD.xy, v_far) || csky_clutter_dither_keep(FRAGCOORD.xy, v_card)"
            + $" : {ForestTierParam} == 1 ? !csky_clutter_dither_keep(FRAGCOORD.xy, v_card) || csky_clutter_dither_keep(FRAGCOORD.xy, v_card2)"
            // A thinned stand-in takes the dither cells the stand-in before it gives up, so a kept tree is whole across the switch.
            + $" : {HandoffParam} ? !csky_clutter_dither_keep(FRAGCOORD.xy, v_far) || csky_clutter_dither_keep(FRAGCOORD.xy, 1.0 - v_hand)"
            + " : !csky_clutter_dither_keep(FRAGCOORD.xy, v_card2)) {");
        // The wood gate: the bark quarter takes no crown tint.
        code = Swap(code, "vec4 col = vec4(csky_srgb_to_linear(COLOR.rgb), COLOR.a) * ",
            $"bool forest_wood = all(greaterThanEqual(UV, {WoodUvParam}.xy)) && all(lessThanEqual(UV, {WoodUvParam}.zw));\n    vec4 col = (forest_wood ? vec4(bark_tint * COLOR.a, 1.0) : vec4(forest_graded(csky_srgb_to_linear(COLOR.rgb)), 1.0)) * ");
        // A stand-in's baked picture is grey, the crown tinted by the instance. Its trunk takes the bark tint instead, or
        // the crown tint times dark grey reads black from 60 m. A far model's trunk is its darkest grey. A baked card
        // marks its wood in blue, as a conifer's needles are as dark as its bark (impostors.py WOOD_MARK).
        code = Swap(code, "    ALBEDO = col.rgb * grade",
            $"    if ({ForestTierParam} == 2 && !forest_wood) {{\n        vec4 fs = {ShaderText.SampleAlbedo("UV")};\n"
            + $"        float fwood = {CardMarkParam} ? smoothstep(0.01, 0.03, fs.b - max(fs.r, fs.g)) : 1.0 - smoothstep(0.06, 0.085, fs.g);\n"
            + $"        col.rgb = mix(col.rgb, bark_tint * COLOR.a * ({CardMarkParam} ? fs.rrr : fs.rgb), fwood);\n"
            // Skipped at 1, so a mix compiled as a fused multiply-add cannot move a pixel of the default look.
            + "        if (forest_card_saturation != 1.0) {\n            col.rgb = mix(vec3(dot(col.rgb, vec3(0.2126, 0.7152, 0.0722))), col.rgb, forest_card_saturation);\n        }\n    }\n    ALBEDO = col.rgb * grade");
        code = Swap(code, "ALBEDO *= csky_vegetation_vertex_light_at(v_normal, CAMERA_POSITION_WORLD) / max(sun_pair.x + 0.5 * sun_pair.y, 1e-3);",
            "ALBEDO *= forest_sun(csky_vegetation_vertex_light_at(v_normal, CAMERA_POSITION_WORLD) / max(sun_pair.x + 0.5 * sun_pair.y, 1e-3));");
        code = Swap(code, "* vec3(1.6, 1.5, 1.2);", "* vec3(1.6, 1.5, 1.2) * forest_light.z;");
        code = Swap(code, "    vec3 fog_world = (INV_VIEW_MATRIX", "    ALBEDO = forest_wood ? ALBEDO : forest_finish(ALBEDO);\n    vec3 fog_world = (INV_VIEW_MATRIX");
        // ⚠ Under valley mist a tree fogs as the ground at its foot, as the canopy surface does. Read at its own height
        // its crown stands dark in mist that whitens the ground, and its base pales into a white fringe.
        code = Swap(code, "    float fog_amt = csky_fog_amount(fog_world", "    fog_world.y = csky_mist.z > 0.0 ? v_foot : fog_world.y;\n    float fog_amt = csky_fog_amount(fog_world");
        // Terrain-facing softened: the canopy takes its own normals, so the ground's nearest-texel N.L only shades it in part.
        code = code.Replace("csky_terrain_facing_at(MODEL_MATRIX", "forest_facing_at(MODEL_MATRIX", StringComparison.Ordinal)
            .Replace("v_cloud = csky_terrain_unlit(", "v_cloud = forest_unlit(", StringComparison.Ordinal);
        return CastingCode(code);
    }

    /// <summary>The gain putting the model's mean linear colour on the card's. It is the luminance ratio, each
    /// channel at most <paramref name="maxChroma"/> off it, all held to 0.25-4. The model keeps its own hue and
    /// meets the card in brightness. One where either mean is unknown. The card draws unlit, so its texture's
    /// mean is the colour the model must meet. An unbounded <paramref name="maxChroma"/> meets it per channel.</summary>
    public static Vector3 Grade(Vector3? card, Vector3? model, float maxChroma = MaxChroma)
    {
        if (card is not { } c || model is not { } m)
            return Vector3.One;
        float s = Math.Clamp(Luma(c) / Math.Max(Luma(m), 1e-6f), MinGrade, MaxGrade);
        float Channel(float a, float b) => b > 1e-6f ? Math.Clamp(s * Math.Clamp(a / b / s, 1f - maxChroma, 1f + maxChroma), MinGrade, MaxGrade) : s;
        return new Vector3(Channel(c.X, m.X), Channel(c.Y, m.Y), Channel(c.Z, m.Z));
    }

    /// <summary>The mean linear colour of an RGBA8 image's solid texels (alpha at least half) in the top
    /// <paramref name="crownShare"/> of the rows they span, null with none. Row 0 is the card's top.</summary>
    public static Vector3? MeanLinear(byte[] rgba, int width, int height, float crownShare = 1f)
    {
        int top = -1, bottom = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (rgba[(((y * width) + x) * 4) + 3] < 128)
                    continue;
                top = top < 0 ? y : top;
                bottom = y;
                break;
            }
        }
        if (top < 0)
            return null;
        int last = top + (int)MathF.Ceiling((bottom - top + 1) * crownShare) - 1;
        var sum = Vector3.Zero;
        long n = 0;
        for (int i = top * width * 4; i < (last + 1) * width * 4; i += 4)
        {
            if (rgba[i + 3] < 128)
                continue;
            sum += new Vector3(Linear(rgba[i]), Linear(rgba[i + 1]), Linear(rgba[i + 2]));
            n++;
        }

        return n == 0 ? null : sum / n;
    }

    /// <summary>The mean linear colour of a mesh's solid surface: each triangle's texels on a fixed grid of
    /// <see cref="SurfaceSamples"/> points, weighted by its world area. A texture's unused texels count nothing,
    /// so an atlas region the mesh barely uses moves it little. Only triangles centred in the top
    /// <paramref name="crownShare"/> of the mesh's height count. Null with no solid sample.</summary>
    public static Vector3? SurfaceMean(byte[] rgba, int width, int height, Vector3[] positions, Vector2[] uvs, int[] indices,
        float crownShare = 1f)
    {
        const int n = SurfaceSamples;
        if (uvs.Length < positions.Length || rgba.Length < width * height * 4 || positions.Length == 0)
            return null;
        float minY = positions.Min(p => p.Y), maxY = positions.Max(p => p.Y);
        float floor = maxY - ((maxY - minY) * crownShare) - 1e-4f;
        var sum = Vector3.Zero;
        double weight = 0;
        for (int t = 0; t + 2 < indices.Length; t += 3)
        {
            Vector3 a = positions[indices[t]], b = positions[indices[t + 1]], c = positions[indices[t + 2]];
            if ((a.Y + b.Y + c.Y) / 3f < floor)
                continue;
            Vector2 ua = uvs[indices[t]], ub = uvs[indices[t + 1]], uc = uvs[indices[t + 2]];
            float share = 0.5f * (b - a).Cross(c - a).Length() / (n * (n + 1) / 2);
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; i + j < n; j++)
                {
                    var uv = ua + ((i + (1f / 3f)) / n * (ub - ua)) + ((j + (1f / 3f)) / n * (uc - ua));
                    int x = Math.Clamp((int)(Wrap(uv.X) * width), 0, width - 1), y = Math.Clamp((int)(Wrap(uv.Y) * height), 0, height - 1);
                    int at = ((y * width) + x) * 4;
                    if (rgba[at + 3] < 128)
                        continue;
                    sum += share * new Vector3(Linear(rgba[at]), Linear(rgba[at + 1]), Linear(rgba[at + 2]));
                    weight += share;
                }
            }
        }

        return weight > 0 ? sum / (float)weight : null;
    }

    // A shadow pass draws from the light, so a casting model's vertex stage fades by the pane's own
    // eye. The fragment stage has no such built-in, and its colour draws in no shadow pass.
    private static string CastingCode(string code)
    {
        int fragment = code.IndexOf("void fragment()", StringComparison.Ordinal);
        return CastShadows
            ? code[..fragment].Replace("CAMERA_POSITION_WORLD", "MAIN_CAM_INV_VIEW_MATRIX[3].xyz", StringComparison.Ordinal) + code[fragment..]
            : code;
    }

    // Rec. 709 luminance of a linear colour.
    private static float Luma(Vector3 v) => (0.2126f * v.X) + (0.7152f * v.Y) + (0.0722f * v.Z);

    private static float Wrap(float v) => v - MathF.Floor(v);

    private static float Linear(byte v)
    {
        double c = v / 255.0;
        return (float)(c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4));
    }

    private static Model? ImportFor(string chapter, string species, Vector3? cardMean, float maxChroma)
    {
        string key = $"{chapter.ToUpperInvariant()}/{species}";
        string shipped = $"{CanopyClumps.ShippedRoot}/{key}.glb.bin";
        var sources = new[]
        {
            HdModels.Current.Vegetation(key),
            FileAccess.FileExists(shipped) ? (new HdModel(FileAccess.GetFileAsBytes(shipped), true, null), shipped) : null,
        };
        foreach (var source in sources)
        {
            if (source is { } s && Import(s.Model, s.Source, cardMean, maxChroma) is { } model)
                return model;
        }

        return null;
    }

    // The first mesh of the file and its first surface's base-colour texture, mipmapped. A model is one mesh of
    // one material, as the pipeline writes it.
    private static Model? Import(HdModel file, string source, Vector3? cardMean, float maxChroma)
    {
        var state = new GltfState();
        if (new GltfDocument().AppendFromBuffer(file.Bytes, file.GltfPath ?? string.Empty, state) != Error.Ok
            || state.GetMeshes() is not { Count: > 0 } meshes || meshes[0].Mesh is not { } importer
            || importer.GetSurfaceCount() == 0 || importer.GetSurfaceMaterial(0) is not BaseMaterial3D { AlbedoTexture: { } albedo })
        {
            Log.Warn("world", $"vegetation model {source} skipped: not one textured glTF mesh");
            return null;
        }
        // ⚠ Never read the albedo back from the server: the read waits on the render thread.
        var image = EmbeddedAlbedo(state) ?? albedo.GetImage();
        // A clear texel's black would bleed into the foliage's mips and darken the model as it recedes.
        image.ClearMipmaps();
        image.Convert(Image.Format.Rgba8);
        CanopyClumps.Bleed(image);
        image.GenerateMipmaps();
        var mesh = importer.GetMesh();
        // ⚠ The drawn mesh's arrays, not the importer's: their sums round apart and the grade moves the goldens.
        var arrays = mesh.SurfaceGetArrays(0);
        int[] indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var grade = Grade(cardMean,
            SurfaceMean(image.GetData(), image.GetWidth(), image.GetHeight(), arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(),
                arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array(), indices, CrownShare), maxChroma);
        Log.Info("world", $"vegetation model {source}: {indices.Length / 3} triangles, grade {grade.X:0.###} {grade.Y:0.###} {grade.Z:0.###}");
        return new Model(mesh, TextureUpload.CreateColor(image), grade, source);
    }

    // The first material's base-colour image, decoded from the file's own buffer. Null when it lives in
    // a separate file or is not PNG or JPEG.
    private static Image? EmbeddedAlbedo(GltfState state)
    {
        var json = state.Json;
        if (json.TryGetValue("materials", out var mats) && mats.AsGodotArray() is { Count: > 0 } materials
            && materials[0].AsGodotDictionary().TryGetValue("pbrMetallicRoughness", out var pbr)
            && pbr.AsGodotDictionary().TryGetValue("baseColorTexture", out var bct)
            && json.TryGetValue("textures", out var texs) && json.TryGetValue("images", out var imgs))
        {
            int texture = bct.AsGodotDictionary()["index"].AsInt32();
            var textureEntry = texs.AsGodotArray()[texture].AsGodotDictionary();
            if (!textureEntry.TryGetValue("source", out var src))
                return null;
            var entry = imgs.AsGodotArray()[src.AsInt32()].AsGodotDictionary();
            if (!entry.TryGetValue("bufferView", out var view))
                return null;
            byte[] bytes = state.BufferViews[view.AsInt32()].LoadBufferViewData(state);
            string mime = entry.TryGetValue("mimeType", out var m) ? m.AsString() : "";
            var image = new Image();
            var err = mime == "image/jpeg" ? image.LoadJpgFromBuffer(bytes) : image.LoadPngFromBuffer(bytes);
            return err == Error.Ok ? image : null;
        }
        return null;
    }

    // The card's look on a mesh, under the card's own far fade and clump handover (neither on a canopy model). Over
    // the band the model keeps the dither cells the card or the crowns give up, so a stamp never draws both or neither. It turns by
    // a hash of its stamp's origin, mirrors as its card does, leans in the card's breeze and gains on its sun half.
    // ⚠ Never light a card's model with the scene's lights: the card takes the headlights alone (VegetationBeams), and a lit model shows at the band.
    // Every model takes the sun term on its normals about its mean (SunLitLines), so the graded brightness holds.
    // ⚠ Never give it an instance uniform: each model cell would take 16 slots of Godot's global buffer.
    private static string ShaderCode(bool lit, bool fogged, bool canopy, bool gain, bool scaled) => $$"""
        shader_type spatial;
        render_mode skip_vertex_transform, unshaded, cull_disabled, shadows_disabled{{CutoutCoverage.Mode}};

        uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
        uniform vec3 grade = vec3(1.0);
        uniform vec2 {{BandParam}};
        varying vec3 v_normal;
        {{(canopy ? $"uniform float {SunLiftParam} = 0.0;" : $"uniform vec2 {CanopyClumps.HandoverParam};\nuniform float {ReachParam} = 1.0;")}}

        #include "res://shaders/csky_atmosphere.gdshaderinc"
        #include "res://shaders/csky_srgb.gdshaderinc"
        #include "res://shaders/csky_clutter_fade.gdshaderinc"
        #include "res://shaders/csky_mip_bias.gdshaderinc"{{VegetationBeams.Include}}
        {{CutoutCoverage.Include}}
        #include "res://shaders/csky_time.gdshaderinc"
        {{VegetationShaderText.TerrainShadowDecl}}
        const float csky_fog_on = 1.0;
        uniform float half_width = 1.0;{{(gain ? $"\n        uniform float {GainParam} = 1.0;" : "")}}
        uniform bool {{FarSideParam}} = false;

        varying flat float v_far;
        varying flat float v_card;
        varying float v_side;
        varying flat float v_sun;

        void vertex() {
            vec3 origin = MODEL_MATRIX[3].xyz;
            v_far = {{(canopy ? "1.0" : $"csky_clutter_fade_alpha_reach(origin, CAMERA_POSITION_WORLD, INSTANCE_CUSTOM, {ReachParam})")}};
        {{(canopy ? "" : $"    if ({CanopyClumps.HandoverParam}.y > 0.0) {{\n        v_far *= 1.0 - {VegetationShaderText.HandoverShare};\n    }}")}}
            v_card = v_far * {{VegetationShaderText.ModelShare}};
            float live = step(1e-12, dot(MODEL_MATRIX[1].xyz, MODEL_MATRIX[1].xyz));
            float keep = live * step(0.004, {{FarSideParam}} ? v_card : v_far - v_card);
            uint h = (floatBitsToUint(origin.x) * 0x9E3779B1u) ^ (floatBitsToUint(origin.z) * 0x85EBCA77u);
            h ^= h >> 16u;
            h *= 0x7FEB352Du;
            h ^= h >> 15u;
            float yaw = float(h >> 8u) * (6.2831853 / 16777216.0);
            mat3 turn = mat3(vec3(cos(yaw), 0.0, -sin(yaw)), vec3(0.0, 1.0, 0.0), vec3(sin(yaw), 0.0, cos(yaw)));
            vec3 flip = vec3(MODEL_MATRIX[0].x < 0.0 ? -1.0 : 1.0, 1.0, 1.0);
            vec3 v = turn * (VERTEX * flip){{(canopy || scaled ? " * MODEL_MATRIX[1].y" : "")}};
            v_normal = turn * (NORMAL * flip);
        {{VegetationShaderText.FaceBasisLines(false)}}
            v_side = dot(v.xz, face[0].xz) / half_width;
        {{(canopy ? VegetationShaderText.SunLineAt($"(origin + vec3(0.0, {SunLiftParam} * MODEL_MATRIX[1].y, 0.0))") : VegetationShaderText.SunLine)}}{{VegetationShaderText.LeanLines}}    v += vec3(breeze.x, 0.0, breeze.y) * (lean * v.y);
            VERTEX = (VIEW_MATRIX * vec4(origin + v * keep, 1.0)).xyz;
        }

        void fragment() {
            vec4 col = vec4(csky_srgb_to_linear(COLOR.rgb), COLOR.a) * {{ShaderText.SampleAlbedo("UV")}};
            ALBEDO = col.rgb * grade{{(gain ? " * " + GainParam : " * csky_vegetation_light")}}{{(lit ? " * csky_world_light_at(CAMERA_POSITION_WORLD)" : "")}};
        {{(canopy ? CanopySunLitLines : SunLitLines)}}{{(canopy ? VegetationShaderText.RichFragmentLines.Replace("ALBEDO *= v_cloud;", FormattableString.Invariant($"ALBEDO *= mix(vec3({CanopyClumps.CrownShadeFloor:0.###}), vec3(1.0), v_cloud);"), StringComparison.Ordinal) : VegetationShaderText.RichFragmentLines)}}{{VegetationBeams.Lines(canopy ? CanopyClumps.Saturated("col.rgb * grade", CanopyClumps.CrownSaturation.ToString("0.###", CultureInfo.InvariantCulture)) : "col.rgb * grade")}}{{(fogged ? VegetationShaderText.FogLines : "")}}
            ALPHA = col.a;
        {{CutoutCoverage.Cut(covered: true)}}
            // Last: a discard leaves the reads above without a mip level (Utils.ShaderOrder).
            if ({{FarSideParam}} ? !csky_clutter_dither_keep(FRAGCOORD.xy, v_card) : !csky_clutter_dither_keep(FRAGCOORD.xy, v_far) || csky_clutter_dither_keep(FRAGCOORD.xy, v_card)) {
                discard;
            }
        {{CutoutCoverage.Discard}}
        }
        """;

    /// <summary>One species' model: its mesh, its texture, its grade and where it was read from.</summary>
    public sealed record Model(ArrayMesh Mesh, Texture2D Albedo, Vector3 Grade, string Source);
}
