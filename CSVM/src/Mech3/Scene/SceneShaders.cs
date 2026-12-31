using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using CSVM.Effects;
using CSVM.Mech3.City;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Scene;

/// <summary>The shaders a <see cref="SceneBuilder"/>'s materials draw under, one per key and graphics mode for the whole
/// process. The families are the world's depth-biased surfaces, the sprites that face the camera, and the cards that turn
/// about one axis. A text is a pure function of its key and the graphics mode, and holds no builder alive.</summary>
internal static class SceneShaders
{
    /// <summary>The ground normal arm's sampler: linear data, never <c>source_color</c>.</summary>
    internal const string GroundNormalDeclaration =
        "uniform sampler2D ground_normal_tex : filter_linear_mipmap_anisotropic, repeat_enable;\nuniform float ground_detail = 0.0;\n" + ShaderText.FineDetailFunction;

    /// <summary><see cref="ShaderText.GroundNormalBump"/> and the fine detail on <c>albedo_tex</c>.</summary>
    internal const string GroundNormalLines = ShaderText.GroundNormalBump + "\n" + """
            if (ground_detail > 0.0) {
                ALBEDO *= csky_fine_detail(albedo_tex, UV, ground_detail, length(VERTEX));
            }
        """;

    /// <summary>A painted dome's texel under a weather kind's deck, greyed and dimmed in the framebuffer's own space
    /// as the fog colour is (<c>WeatherState.Overlay.CloudedSky</c>). The eye climbing out through the deck gets the
    /// texel back. ⚠ Only a <see cref="SceneBuilder.SurfaceTint.SkyDecked"/> text takes it, so every other dome keeps its text.</summary>
    internal const string DeckSkyLines = """
            vec3 deck_sky = csky_linear_to_srgb(ALBEDO);
            deck_sky = mix(deck_sky, vec3(dot(deck_sky, vec3(0.2126, 0.7152, 0.0722))), csky_deck_sky.x) * csky_deck_sky.y;
            ALBEDO = mix(csky_srgb_to_linear(deck_sky), ALBEDO, smoothstep(csky_deck_sky.z, csky_deck_sky.w, CAMERA_POSITION_WORLD.y));
        """;

    /// <summary>TUNE: a lightning flash's lift of the fog colour, which <c>WeatherRig.TickSkyLight</c> and <see cref="DeckFlashLines"/>
    /// both read. The share of the flash's colour the fog takes, linear, at full strength beside the eye.</summary>
    internal const float FlashFogGain = 0.3f;

    /// <summary>The linear luminance a night fog stays under through a flash, below the shaders' night cut (<c>csky_night_fog</c>).</summary>
    internal const float NightFlashFogCeiling = 0.045f;

    /// <summary>A flash this far along the ground, metres, lights the eye's surroundings half as much.</summary>
    internal const float FlashHalfM = 4000f;

    /// <summary>The share of the lift the clear air over a deck loses.</summary>
    internal const float FlashOverDeckLoss = 0.8f;

    /// <summary><see cref="ShaderText.TintLine"/>'s twin under <see cref="SceneBuilder.DebugClutterFlag"/>: the same last
    /// write to ALBEDO, from the raw vertex colour <c>EmitTriangle</c> painted the flag into.
    /// Emitted ONLY into the fullbright world shader of a builder that asked for the debug view. The
    /// default shader text stays byte-for-byte what it was.
    /// ⚠ Keep the tint mix rather than assigning <c>COLOR.rgb</c> outright; it is what lets a
    /// clutter MultiMesh still be forced blue per instance.</summary>
    internal const string ClutterFlagTintLine = "    ALBEDO = mix(COLOR.rgb, csky_tint.rgb, csky_tint.a);";

    /// <summary>Enhanced's edge clamp of <c>suv</c>: half a mip-0 texel of the bound texture, scaled to the sampled
    /// mip. A tap at level n reaches 2^n mip-0 texels; the major axis sets n. <c>uv_edge_inset</c> only picks the axes.
    /// ⚠ Measure in <c>textureSize</c>'s texels. An HD replacement reports the original's size (TextureArchive).
    /// An inset scaled from <c>uv_edge_inset</c> is then 4x too wide and clamps a far roof into stripes.</summary>
    internal const string MipInsetLines = "    vec2 csky_texels = vec2(textureSize(albedo_tex, 0));\n"
        + "    vec2 csky_dx = dFdx(suv) * csky_texels;\n"
        + "    vec2 csky_dy = dFdy(suv) * csky_texels;\n"
        + "    float csky_major = sqrt(max(dot(csky_dx, csky_dx), dot(csky_dy, csky_dy))) * exp2(max(csky_mip_bias, 0.0));\n"
        + "    vec2 csky_inset = mix(uv_edge_inset, min(0.5 * max(csky_major, 1.0) / csky_texels, vec2(0.5)), step(0.0, uv_edge_inset));\n"
        + "    suv = clamp(suv, csky_inset, 1.0 - csky_inset);";

    // Enhanced mode only: the metres past the coastline over which an opaque ramp's swash fades. The film
    // then ends softly instead of along the straight line. TUNE: short, as a longer carry fills the small sea
    // pockets the mask reads inside the cliff tiles with foam.
    internal const float CoastSwashCarry = 4f;

    /// <summary>A lightning flash on a <see cref="SceneBuilder.SurfaceTint.SkyDecked"/> dome: the lift <c>WeatherRig.TickSkyLight</c>
    /// puts on the fog colour, with its night ceiling and its fifth over the deck. The dome's fog-coloured band so stays
    /// level with the fog. It follows the sky tint, as the fog's own lift does.</summary>
    internal static readonly string DeckFlashLines = FormattableString.Invariant($$"""
            if (csky_flash.w > 0.0) {
                float deck_lum = dot(ALBEDO, vec3(0.2126, 0.7152, 0.0722));
                float deck_gain = csky_night_fog(ALBEDO) ? min({{FlashFogGain:0.0###}}, max({{NightFlashFogCeiling:0.0###}} - deck_lum, 0.0) / dot(CSKY_FLASH_RGB, vec3(0.2126, 0.7152, 0.0722))) : {{FlashFogGain:0.0###}};
                float deck_reach = distance(csky_flash.xz, CAMERA_POSITION_WORLD.xz) / {{FlashHalfM:0.0###}};
                float deck_clear = smoothstep(csky_deck_sky.z, csky_deck_sky.w, CAMERA_POSITION_WORLD.y);
                ALBEDO += CSKY_FLASH_RGB * (csky_flash.w * deck_gain * (1.0 - {{FlashOverDeckLoss:0.0###}} * deck_clear) / (1.0 + deck_reach * deck_reach));
            }
        """);

    // Enhanced mode only: how far above 1.0 a surface the original draws as a light source writes its
    // colour. The glow pass then has something to bloom: a glow flare, a street lamp or a flame.
    // TUNE, judged at the controls: above 1.0 is what triggers the bloom at all, and the value
    // decides how far it spreads. ⚠ Only the light-source arms take it; the general `lighting:
    // false` population is not emissive (docs/org/vertexLighting.md).
    private const float EmissiveScale = 1.5f;
    // What an aircraft surface reflects under the scene lights, which only enhanced mode's aircraft
    // and a shaded builder without the per-vertex sun term draw under. The original has no
    // specular term at all (docs/org/vertexLighting.md), so any highlight here is ours. A TUNE
    // picked by eye against the original's screenshots, at the controls and not by a luminance
    // distance. Sunlight reads as a sheen, not as gloss.
    private const float AircraftSpecular = 0.25f;

    // Enhanced only: the gain on the muzzle lights' emission on an aircraft. At the original's 1 a
    // one-frame flash is lost against Enhanced's sunlight; picked at the controls over a 20x capture.
    private const float AircraftMuzzleGain = 6f;

    // Where the tint stands in a world shader's key.
    private const int TintShift = 27;

    // ⚠ Format every scale invariantly; a comma decimal separator emits shader text that will not
    // compile. Godot discards EMISSION on an `unshaded` material, and the glow pass reads the HDR
    // colour buffer. So these arms reach it by scaling the colour, not by writing EMISSION.
    private static readonly string EmissiveLiteral =
        EmissiveScale.ToString("0.0##", CultureInfo.InvariantCulture);

    private static readonly string WaterRoughnessLiteral =
        ShaderText.WaterRoughness.ToString("0.0##", CultureInfo.InvariantCulture);

    private static readonly string WaterSpecularLiteral =
        ShaderText.WaterSpecular.ToString("0.0##", CultureInfo.InvariantCulture);

    // ⚠ Keep these process-wide, not per builder. A per-builder memo made every later builder compile
    // a text already live, on the frame path where an AI spawn builds an aircraft (PERF-22). Anything
    // a builder's own field varies the text by belongs in the key (`WorldArms.DebugClutter`). Each entry holds
    // one shader per graphics mode (ShaderTwins), so a switch recompiles nothing. Main thread only.
    private static readonly Dictionary<int, ModeShader> BiasShaders = new(); // keyed by WorldArms and the tint
    private static readonly Dictionary<int, ModeShader> BillboardShaders = new(); // cloud sprites, keyed by blend/scissor bits
    private static readonly Dictionary<int, ModeShader> CylindricalShaders = new(); // Y/X-axis facades, keyed by axis/blend/scissor/glow bits

    /// <summary>What a world or aircraft surface's shader varies by, beside the graphics mode and the tint. Each is a bit
    /// of the cache's key. ⚠ Bits 27 and 28 are the tint's; 512, 1024 and the sign bit are free.</summary>
    [Flags]
    internal enum WorldArms
    {
        None = 0,
        Shaded = 1,
        Textured = 1 << 1,
        Blend = 1 << 2,
        Scissor = 1 << 3,
        DoubleSided = 1 << 4,
        Scroll = 1 << 5,
        ClampUv = 1 << 6,

        /// <summary>The authored <c>lighting</c> flag is off. It and <see cref="Unfogged"/> select Original's shader VARIANTS,
        /// not a uniform. A lit, fogged surface then keeps its own text, free of a <c>mix()</c>'s float rounding.</summary>
        Unlit = 1 << 7,

        /// <summary>The authored fog flag is off.</summary>
        Unfogged = 1 << 8,
        ClutterFade = 1 << 11,
        DebugClutter = 1 << 12,
        InteriorFloor = 1 << 13,
        Water = 1 << 14,
        SunVertexLit = 1 << 15,
        GammaBlend = 1 << 16,
        NoAlphaCoverage = 1 << 17,
        RaceGhost = 1 << 18,
        OceanBase = 1 << 19,
        XrInterior = 1 << 20,
        StereoGhost = 1 << 21,
        UnderInterior = 1 << 22,
        PackSurface = 1 << 23,
        NoShadowReceive = 1 << 24,
        OceanSurf = 1 << 25,
        PaintedCoast = 1 << 26,
        CityFloor = 1 << 29,
        GroundNormal = 1 << 30,
    }

    /// <summary>The rendering-side spelling of <c>ClassifyBillboard</c>'s two cylindrical cases. The mesh spins about one
    /// fixed world axis to face the camera on the other two. A tree card or a flame then stays upright, where a light
    /// glow tips over. None on a legacy extraction: there is no per-axis fallback, so those meshes render static.</summary>
    internal enum CylAxis { None, Y, X }

    /// <summary>The generated ground's swash, after the tint: each breaker climbs the shore's slope
    /// (<c>csky_ocean_swash_climb</c>). It fades out on a face steeper than a shore, so none runs up a quay's wall or a
    /// ship's side. ⚠ Keep the footprint outside the branch: it reads screen derivatives.</summary>
    internal static string GroundSwashLines => $$"""
            float swash_fp = max(max(fwidth(v_ocean_pos.x), fwidth(v_ocean_pos.z)), 0.001);
            if (csky_ocean_on > 0.5 && !{{ShaderText.FlatSeaEye}}) {
                float swash_up = smoothstep(0.35, 0.6, abs((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).y));
                ALBEDO = mix(ALBEDO, csky_ocean_swash_climb(v_ocean_pos, ALBEDO, swash_fp), swash_up);
            }
        """;

    /// <summary>The shader of a world or aircraft surface: the depth-biased one every polygon that is no billboard
    /// draws under. ⚠ Keep the graphics mode out of the key, which holds one shader per mode (<see cref="ShaderTwins"/>).</summary>
    internal static ModeShader World(WorldArms arms, SceneBuilder.SurfaceTint tint)
    {
        int key = (int)arms | ((int)tint << TintShift);
        ShaderTwins.EnsureCurrent();
        if (!BiasShaders.TryGetValue(key, out var twins))
        {
            bool Has(WorldArms arm) => (arms & arm) != 0;
            BiasShaders[key] = twins = ShaderTwins.Make(
                () => BiasShaderCode(Has(WorldArms.Shaded), Has(WorldArms.Textured), Has(WorldArms.Blend), Has(WorldArms.Scissor),
                    Has(WorldArms.DoubleSided), Has(WorldArms.Scroll), Has(WorldArms.ClampUv), lit: !Has(WorldArms.Unlit),
                    fogged: !Has(WorldArms.Unfogged), Has(WorldArms.ClutterFade), Has(WorldArms.Water), Has(WorldArms.SunVertexLit),
                    Has(WorldArms.GammaBlend), Has(WorldArms.DebugClutter), Has(WorldArms.NoAlphaCoverage), Has(WorldArms.RaceGhost),
                    Has(WorldArms.OceanBase), Has(WorldArms.XrInterior), Has(WorldArms.StereoGhost), Has(WorldArms.UnderInterior),
                    Has(WorldArms.PackSurface), Has(WorldArms.NoShadowReceive), Has(WorldArms.OceanSurf), Has(WorldArms.PaintedCoast),
                    tint, Has(WorldArms.CityFloor), Has(WorldArms.InteriorFloor), Has(WorldArms.GroundNormal)),
                "world",
                $"world:{key:x}");
        }

        return twins;
    }

    /// <summary>The shader of a sprite that faces the camera on every axis. <paramref name="pooled"/> is the rendered
    /// cloud puff pool's.</summary>
    internal static ModeShader Billboard(bool blend, bool scissor, bool glow, bool lit, bool fogged, bool clampUv,
        bool pooled = false)
    {
        // Key bits taken: 1 blend, 2 scissor, 4 glow, 8 !lit, 16 !fogged, 32 clampUv, 128 pooled. Next free
        // bit is 256. The graphics mode stays out of the key, as in World.
        // A glow variant already ignores csky_world_light, so `lit` cannot split its key.
        lit |= glow;
        int key = (blend ? 1 : 0) | (scissor ? 2 : 0) | (glow ? 4 : 0) | (lit ? 0 : 8) | (fogged ? 0 : 16)
            | (clampUv ? 32 : 0) | (pooled ? 128 : 0);
        ShaderTwins.EnsureCurrent();
        if (!BillboardShaders.TryGetValue(key, out var twins))
        {
            string family = pooled ? "billboard-pooled" : "billboard";
            BillboardShaders[key] = twins = ShaderTwins.Make(
                () => BillboardShaderCode(blend, scissor, glow, lit, fogged, clampUv, pooled), family, $"{family}:{key:x}");
        }
        return twins;
    }

    /// <summary>The shader of a card that faces the camera about one axis alone.</summary>
    internal static ModeShader Cylindrical(CylAxis axis, bool blend, bool scissor, bool glow, bool lit, bool fogged,
        bool clampUv)
    {
        // Key bits taken: 1 axis, 2 blend, 4 scissor, 8 glow, 16 !lit, 32 !fogged, 64 clampUv. Next
        // free bit is 128. The graphics mode stays out of the key, as in World.
        lit |= glow; // a glow variant already ignores csky_world_light, same key
        int key = (axis == CylAxis.X ? 1 : 0) | (blend ? 2 : 0) | (scissor ? 4 : 0) | (glow ? 8 : 0)
            | (lit ? 0 : 16) | (fogged ? 0 : 32) | (clampUv ? 64 : 0);
        ShaderTwins.EnsureCurrent();
        if (!CylindricalShaders.TryGetValue(key, out var twins))
        {
            CylindricalShaders[key] = twins = ShaderTwins.Make(
                () => CylindricalShaderCode(axis, blend, scissor, glow, lit, fogged, clampUv), "cylindrical", $"cylindrical:{key:x}");
        }
        return twins;
    }

    /// <summary>A textured world surface's shader text under the current graphics mode, an aircraft's when
    /// <paramref name="shaded"/>. For the suites.</summary>
    internal static string WorldShaderCode(bool shaded, bool blend, bool scissor, bool scroll, bool clampUv, bool lit,
        bool fogged) => BiasShaderCode(shaded, textured: true, blend, scissor, doubleSided: false, scroll, clampUv, lit,
        fogged, clutterFade: false, water: false, sunVertexLit: shaded, gammaBlend: false, debugClutter: false,
        noAlphaCoverage: false, raceGhost: false, oceanBase: false, xrInterior: false, stereoGhost: false);

    /// <summary>A plain aircraft surface's shader text under the current graphics mode: textured,
    /// opaque, lit, fogged and sun-vertex-lit. For the suites.</summary>
    internal static string AircraftShaderCode() => WorldShaderCode(shaded: true, blend: false, scissor: false,
        scroll: false, clampUv: false, lit: true, fogged: true);

    // The bias shader's text under the current graphics mode. A pure function of its arguments and
    // GraphicsMode.Enhanced, so ShaderTwins can write it again under either mode.
    private static string BiasShaderCode(bool shaded, bool textured, bool blend, bool scissor, bool doubleSided,
        bool scroll, bool clampUv, bool lit, bool fogged, bool clutterFade, bool water,
        bool sunVertexLit, bool gammaBlend, bool debugClutter, bool noAlphaCoverage, bool raceGhost,
        bool oceanBase, bool xrInterior, bool stereoGhost, bool underInterior = false, bool replacement = false,
        bool noShadowReceive = false, bool oceanSurf = false, bool paintedCoast = false, SceneBuilder.SurfaceTint tint = SceneBuilder.SurfaceTint.None,
        bool cityFloor = false, bool interiorFloor = false, bool groundNormal = false)
    {
        // Enhanced only, so the Original text of a paint is the text it always was.
        bool floorArm = cityFloor && GraphicsMode.Enhanced && textured && !xrInterior;
        // Enhanced mode only: a world surface authored `lighting: true` shades under the real scene
        // lights off its decoded normals. A `lighting: false` one is self-lit by intent and keeps the
        // fullbright arm. So `fullbright`, not `!shaded`, selects the terms that arm owns.
        bool worldLit = GraphicsMode.Enhanced && !shaded && lit;
        bool fullbright = !shaded && !worldLit;
        // ⚠ The water arm exists only inside the lit world arm, so original mode's shader text
        // cannot move.
        bool waterLit = worldLit && water;
        // The generated ground's relief needs a real light, so only the lit world arm takes it.
        bool normalArm = groundNormal && worldLit && !waterLit && textured && !xrInterior;
        // The sea-level base sheet, the surf ring over it and C1's painted sea tiles step aside while the
        // wave ocean draws in their place. A sea tile hides only where the ocean draws, or its rock overlay's
        // gaps would open onto nothing.
        bool oceanHide = waterLit && (oceanBase || oceanSurf || paintedCoast);
        // The other painted coasts give way by their own painting, never by the mask's triangle-edged cut. A
        // strip fades along its UV; an opaque ramp by world distance off the waterline, so neighbours agree.
        // ⚠ Keep them off waterLit: their sand and rock are matte.
        bool coastFade = GraphicsMode.Enhanced && !shaded && paintedCoast && !water && textured && !scissor;
        bool coastRamp = coastFade && !blend;
        // Each breaker's swash runs up the land side of every coast that fades, opaque in the coast's own
        // pass. The coast_swash uniform leaves out the painted shallows, which are sea.
        bool swash = coastFade;
        // A generated shore slopes up from the sea, so its ground takes the swash that climbs (csky_ocean_swash_climb).
        // Only ground at the shore's height draws it.
        bool groundSwash = normalArm;
        // The original's own aircraft light: unshaded, the per-vertex sun term times the authored
        // colour, clamped, then the texel (docs/org/vertexLighting.md). No Godot light reaches it.
        bool sunLit = sunVertexLit && !GraphicsMode.Enhanced;
        // The coverage arm samples albedo_tex for its edge derivative, so an untextured cutout keeps the scissor.
        // ⚠ Never on an aircraft: coverage draws in the transparent pass, which writes no motion vectors,
        // so TAA smears a turning plane's decals (docs/org/textures.md).
        bool coverage = scissor && textured && GraphicsMode.Enhanced && !noAlphaCoverage && !shaded;
        // Enhanced reads scroll, fog and an aircraft's lit flag as uniforms, so those keys share a text. Each text
        // costs the first TAA frame its advanced variants. A zero scroll_rate leaves UV exact.
        // ⚠ Keep fog as text on the world-lit arm. Its FOG write takes the surface out of the froxel fog.
        bool scrollText = scroll || (GraphicsMode.Enhanced && textured);
        bool fogUniform = GraphicsMode.Enhanced && !worldLit;
        bool fogText = fogged || fogUniform;

        var sb = new StringBuilder();
        sb.AppendLine("shader_type spatial;");
        // Sidedness: the source's visible side is the CCW loop, which is Godot's BACK face, so
        // single-sided source polygons take cull_front (docs/formats/gotchas.md).
        sb.Append(doubleSided
            ? "render_mode skip_vertex_transform, cull_disabled"
            : "render_mode skip_vertex_transform, cull_front");
        if (fullbright || sunLit)
            sb.Append(", unshaded");
        if (coverage)
            sb.Append(CutoutCoverage.Mode);
        if (noShadowReceive)
            sb.Append(", shadows_disabled");
        // A part under the interior draws in the transparent pass and still sorts its own faces.
        if (underInterior)
            sb.Append(", depth_draw_always");
        // A ramp's land side, alpha 1, still writes the depth and normals the screen-space passes read.
        if (coastRamp)
            sb.Append(", depth_prepass_alpha");
        sb.AppendLine(";");
        // The stereo interior marks what it covers, so the whiteout leaves even its far wings
        // clear. A blended surface does not: the world behind the glass whitens.
        if (underInterior)
            sb.AppendLine($"stencil_mode read, compare_not_equal, {ShaderText.XrInteriorStencil};");
        else if (xrInterior && !blend)
            sb.AppendLine($"stencil_mode write, compare_always, {ShaderText.XrInteriorStencil};");
        sb.AppendLine("uniform float depth_bias = 0.0;");
        if (xrInterior)
            sb.AppendLine(ShaderText.XrInteriorGlobals);
        if (shaded && !sunLit && GraphicsMode.Enhanced)
            sb.AppendLine("uniform float shadow_lookup_offset = 0.0;");
        // The shared ordered instance-uniform block. This shader always carries instance uniforms, so
        // it always takes the full preamble (see the contract in the .gdshaderinc). Its `csky_fog_on` is
        // a per-instance runtime fog opt-out that nothing sets to 0.
        sb.AppendLine(ShaderText.InstanceUniformsInclude);
        // Distance fog + the per-mission SUNLIGHT dimming.
        sb.AppendLine(ShaderText.AtmosphereInclude);
        // The stereo interior's frame is the XR origin's, not the world's, and it never draws at the slab's priority.
        bool slabVeil = blend && GraphicsMode.Enhanced && !xrInterior;
        if (slabVeil)
            sb.AppendLine(ShaderText.SlabVeilDecl);
        // The clutter variant only: the authored far fade off the MultiMesh custom data. A discard
        // in the fragment stage is what keeps this out of every world shader.
        // Enhanced only: a night zone darkens the clutter toward its fog over the extended reach.
        bool clutterDark = clutterFade && fogText && GraphicsMode.Enhanced;
        if (fogUniform)
            sb.AppendLine("uniform bool world_fogged = true;");
        if (clutterFade)
        {
            sb.AppendLine(ShaderText.ClutterFadeInclude);
            sb.AppendLine("varying flat float v_clutter_alpha;");
        }
        if (clutterDark)
            sb.AppendLine("varying flat float v_clutter_dark;");
        // The race ghost reuses the clutter fade's dither; the include guard admits it once.
        if (raceGhost)
        {
            sb.AppendLine(ShaderText.ClutterFadeInclude);
            sb.AppendLine(RaceGhost.Include);
            sb.AppendLine(RaceGhost.Varying);
        }
        // The point-light term reaches only the two original-mode arms that evaluate the original's
        // vertex light, and only on a model authored `lighting: true`.
        bool pointLit = lit && (fullbright || sunLit);
        // The Enhanced aircraft take the muzzle lights the original's way, from their own set, as emission. Only
        // `lit` reaches this arm, so aircraft_lit carries it.
        bool aircraftPoint = shaded && sunVertexLit && GraphicsMode.Enhanced;
        if (aircraftPoint)
            sb.AppendLine("uniform bool aircraft_lit = true;");
        if (pointLit || aircraftPoint)
            sb.AppendLine(ShaderText.LightsInclude);
        if (oceanHide || coastFade || groundSwash)
            sb.AppendLine(ShaderText.OceanInclude);
        if (oceanHide || swash || groundSwash)
            sb.AppendLine("varying vec3 v_ocean_pos;");
        if (swash)
            sb.AppendLine("uniform float coast_swash = 0.0;");
        // A strip's fade: axis (1 for V), water end (1 for coordinate 1), crossing and width. A ramp's: metres
        // seaward. Width 0 keeps either whole.
        if (coastRamp)
            sb.AppendLine("uniform float coast_reach = 0.0;");
        else if (coastFade)
            sb.AppendLine("uniform vec4 coast_fade = vec4(0.0);");
        // The baked terrain shadow darkens the sun on every world-lit arm through a light() of its
        // own. The stereo interior's model frame is the XR origin's, not the world's, so it stays out.
        bool terrainShadow = worldLit && !xrInterior && ShadowQualitySetting.TerrainShadows;
        if (terrainShadow)
        {
            sb.AppendLine(ShaderText.TerrainShadowInclude);
            sb.AppendLine("varying vec3 v_terrain_pos;");
        }
        // An Enhanced aircraft takes the same light(), its share read per vertex. The shadows' cells dwarf a
        // plane, and splitscreen and the Deck would pay per fragment.
        bool planeShadow = shaded && !sunLit && GraphicsMode.Enhanced && ShadowQualitySetting.TerrainShadows;
        if (planeShadow)
        {
            sb.AppendLine(ShaderText.TerrainShadowInclude);
            sb.AppendLine("varying float v_plane_sun;");
            // The cockpit pass's eye (CockpitOverlay), zero for a plane drawn in the world itself.
            if (!xrInterior)
                sb.AppendLine("uniform vec3 light_origin = vec3(0.0);");
        }
        bool liftedInterior = interiorFloor && GraphicsMode.Enhanced;
        if (liftedInterior)
            sb.AppendLine($"global uniform vec3 {ShaderText.InteriorLiftParam};");
        if (aircraftPoint)
        {
            sb.AppendLine("varying vec3 v_aircraft_point;");
            if (!planeShadow && !xrInterior)
                sb.AppendLine("uniform vec3 light_origin = vec3(0.0);");
        }
        // Enhanced shader-clamps a surface inside the unit square, sharing a tiling surface's text. The inset
        // follows the mip (MipInsetLines), so a far mip's taps never reach the opposite edge's alpha.
        bool samplerClamp = clampUv && !GraphicsMode.Enhanced;
        if (textured)
        {
            // Anisotropic mipmap filtering: the world is viewed at grazing angles from the air, where
            // isotropic selection blurs the ground to mush. No higher-resolution archive exists to fix
            // it with (docs/formats/README.md on the rtexture tiers).
            sb.AppendLine("uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, "
                + (samplerClamp ? "repeat_disable;" : "repeat_enable;"));
            // The chapter's own mip LOD bias, one global because the original's is one device
            // render state a chapter sets once (docs/org/textures.md).
            sb.AppendLine(coverage ? ShaderText.MipBiasInclude + "\n" + CutoutCoverage.Include : ShaderText.MipBiasInclude);
        }
        if (floorArm)
            sb.AppendLine(CityGround.Declarations);
        if (normalArm)
            sb.AppendLine(GroundNormalDeclaration);
        // UV animation (the model's texture_scroll / the boot script's Object3DSetScroll). Emitted
        // only for surfaces that actually scroll, so every other shader's text is unchanged.
        // ⚠ The phase must come from csky_time, not Godot's TIME, or the scroll ignores the clock.
        if (scrollText)
        {
            sb.AppendLine(ShaderText.TimeInclude);
            sb.AppendLine("uniform vec2 scroll_rate = vec2(0.0);");
        }
        // The edge clamp (UvAxesWithinUnitSquare): a fitting axis clamps half a texel in, Enhanced's at the sampled mip. A uniform, so a
        // clamped surface shares its text; the default (NoEdgeClamp) changes nothing.
        if (textured && !samplerClamp)
            sb.AppendLine("uniform vec2 uv_edge_inset = vec2(-1.0e30);");
        // A replacement's textured surface also takes its glTF baseColorFactor here, the texture's multiplier.
        if (!textured || replacement)
            sb.AppendLine("uniform vec4 albedo_color : source_color = vec4(1.0);");
        if (scissor && replacement)
            sb.AppendLine("uniform float alpha_cutoff = 0.5;");
        // Both world arms: the original's DX7 pipeline multiplied texture × baked vertex colour in
        // GAMMA space. Linearising the vertex colour first reproduces that product
        // (docs/formats/gotchas.md). A linear multiply washes out every baked-dark corner.
        if (!shaded || sunLit || gammaBlend || aircraftPoint)
            sb.AppendLine(ShaderText.SrgbInclude);
        if (sunLit)
        {
            sb.AppendLine("varying vec3 v_sun_lit;");
            // Where this frame's origin sits in the world, for a model drawn in a frame of its own
            // (the cockpit pass, CockpitOverlay). Zero for anything drawn in the world itself.
            if (lit && !xrInterior)
                sb.AppendLine("uniform vec3 light_origin = vec3(0.0);");
        }
        if (fullbright && lit)
            sb.AppendLine("varying vec3 v_point_gain;");
        // ⚠ Keep NORMAL pre-negated on every lit path. Every visible fragment is back-facing under
        // cull_front and Godot negates NORMAL there, so without this every upward-facing surface
        // shades as though lit from underneath (docs/formats/gotchas.md).
        string normalSign = shaded || worldLit ? "-" : "";
        // Past its far fade an instance collapses to its origin and costs no fragments; inside the
        // ramp the fragment stage dithers it out.
        string clutterVertex = clutterFade
            ? "    v_clutter_alpha = csky_clutter_fade_alpha(MODEL_MATRIX[3].xyz, CAMERA_POSITION_WORLD, INSTANCE_CUSTOM);\n"
              + "    VERTEX *= step(0.004, v_clutter_alpha);\n"
              + (clutterDark ? "    v_clutter_dark = csky_clutter_dark_lit(MODEL_MATRIX[3].xyz, CAMERA_POSITION_WORLD, INSTANCE_CUSTOM);\n" : "")
            : "";
        string ghostVertex = raceGhost ? RaceGhost.VertexLine + "\n" : "";
        // The stereo interior's model frame is the XR origin's, in the main world. Its camera is
        // already a world position, so only the model term takes the origin back.
        string sunAt = xrInterior ? "CAMERA_POSITION_WORLD" : "CAMERA_POSITION_WORLD + light_origin";
        string modelAt = xrInterior ? " + " + ShaderText.XrOriginGlobal : "";
        // ⚠ Hide per fragment, never by collapsing vertices. A water ramp rising off the sea (C2, C5)
        // would stretch to its model origin. The colliders stay flat. The hide reads the ocean's mask
        // at the fragment's world X/Z, so a sheet shown after the bake still draws.
        string oceanVertex = oceanHide || swash || groundSwash ? "    v_ocean_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;\n" : "";
        string terrainVertex = terrainShadow ? "    v_terrain_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;\n" : "";
        // Where the model frame's origin stands in the world: the XR origin, else the cockpit pass's eye or zero.
        string originAt = xrInterior ? ShaderText.XrOriginGlobal : "light_origin";
        string planeVertex = !planeShadow ? ""
            : $"    vec3 csky_plane_at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz + {originAt};\n"
              + "    v_plane_sun = csky_terrain_baked_sun(csky_plane_at) * csky_cloud_sun_aloft(csky_plane_at);\n";
        // Per vertex in world space: the drawing view's sun and the point lights, summed into one
        // factor on the authored colour, clamped at white. At an armed eye (PhotoEyeParam) the
        // ambient half is the photograph's fill; `lighting: false` keeps the authored colour.
        string sunVertex = !sunLit ? ""
            : lit ? "    vec3 sun_dir;\n    vec3 sun_ambient_rgb;\n    vec3 sun_diffuse_rgb;\n    vec3 sun_fill_rgb;\n"
                    + $"    csky_sun_rgb_at({sunAt}, sun_dir, sun_ambient_rgb, sun_diffuse_rgb, sun_fill_rgb);\n"
                    + "    vec3 sun_ambient = csky_photo_eye.w > 0.5 && distance(CAMERA_POSITION_WORLD, csky_photo_eye.xyz) < "
                    + SceneBuilder.PhotoEyeReach.ToString("0.0##", CultureInfo.InvariantCulture) + "\n"
                    + "        ? sun_fill_rgb : sun_ambient_rgb;\n"
                    + "    v_sun_lit = clamp(COLOR.rgb * (sun_ambient + sun_diffuse_rgb\n"
                    + "        * max(dot(normalize(MODEL_NORMAL_MATRIX * NORMAL), sun_dir), 0.0)\n"
                    + $"        + csky_point_light((MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz + {originAt})), 0.0, 1.0);\n"
            : "    v_sun_lit = COLOR.rgb;\n";
        // The fullbright world keeps its collapsed sun, csky_world_light. It takes the point lights
        // as the linear gain they make on the clamped product, per vertex as the original evaluates
        // them. Zero where no light reaches, so an unlit frame is untouched.
        string pointVertex = !(fullbright && lit) ? ""
            : "    v_point_gain = vec3(0.0);\n"
              + "    if (csky_light_count > 0) {\n"
              + $"        vec3 point = csky_point_light((MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz{modelAt});\n"
              + "        float world_light = csky_world_light_at(CAMERA_POSITION_WORLD);\n"
              + "        v_point_gain = csky_srgb_to_linear(clamp(COLOR.rgb * (world_light + point), 0.0, 1.0))\n"
              + "            - csky_srgb_to_linear(COLOR.rgb * world_light);\n"
              + "    }\n";
        // The original's point factor on the authored colour, clamped, with no sun beside it: Godot lights the rest.
        string aircraftPointVertex = !aircraftPoint ? ""
            : "    v_aircraft_point = vec3(0.0);\n"
              + "    if (csky_aircraft_light_count > 0) {\n"
              + $"        v_aircraft_point = clamp(COLOR.rgb * csky_aircraft_point_light((MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz + {originAt}), 0.0, 1.0);\n"
              + "    }\n";
        if (xrInterior)
        {
            sb.AppendLine($@"
void vertex() {{
{clutterVertex}{ghostVertex}{oceanVertex}{planeVertex}{sunVertex}{pointVertex}{aircraftPointVertex}{XrInteriorVertex(normalSign)}}}

void fragment() {{");
        }
        else
        {
            sb.AppendLine($@"
void vertex() {{
{clutterVertex}{ghostVertex}{oceanVertex}{terrainVertex}{planeVertex}{sunVertex}{pointVertex}{aircraftPointVertex}{(floorArm ? CityGround.VertexLine : "")}    VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    NORMAL = {normalSign}normalize(MODELVIEW_NORMAL_MATRIX * NORMAL);
    // Scale toward the eye (the view-space origin): identical projected position,
    // depth nudged nearer by bias × distance, a scale-invariant polygon offset.
    VERTEX *= 1.0 - (depth_bias + node_bias);
}}

void fragment() {{");
        }
        // Shaded (planes) keeps raw COLOR for the real-lighting path; fullbright (world) applies
        // the gamma-space vertex modulate (see SrgbToLinearFn above).
        string vcol = sunLit ? "vec4(csky_srgb_to_linear(v_sun_lit), COLOR.a)"
            : shaded ? "COLOR" : "vec4(csky_srgb_to_linear(COLOR.rgb), COLOR.a)";
        // The surface's own albedo is kept separately from the modulated result. A point light's term
        // is light falling ON the surface, so the same albedo must modulate it. Added to the final
        // colour instead, it would lighten an unlit black texture under a lamp.
        if (textured)
        {
            sb.AppendLine(scrollText ? "    vec2 suv = UV + scroll_rate * csky_time;"
                : "    vec2 suv = UV;");
            if (!samplerClamp)
                sb.AppendLine(GraphicsMode.Enhanced ? MipInsetLines : "    suv = clamp(suv, uv_edge_inset, 1.0 - uv_edge_inset);");
            sb.AppendLine($"    vec4 base_col = {ShaderText.SampleAlbedo("suv")};");
        }
        else
        {
            sb.AppendLine("    vec4 base_col = albedo_color;");
        }
        if (floorArm)
            sb.AppendLine(CityGround.FragmentLines);
        if (textured && replacement)
            sb.AppendLine("    base_col *= albedo_color;");
        sb.AppendLine($"    vec4 col = {vcol} * base_col;");
        sb.AppendLine("    ALBEDO = col.rgb;");
        if (normalArm)
            sb.AppendLine(GroundNormalLines);
        // Under the tint, as the fog colour is greyed under its own: the two orders differ on a coloured tint.
        if (tint == SceneBuilder.SurfaceTint.SkyDecked)
            sb.AppendLine(DeckSkyLines);
        // The lighting tune's sky or cloud tint, before the fog, so a distant tinted surface still fades to the fog colour.
        if (tint != SceneBuilder.SurfaceTint.None && GraphicsMode.Enhanced)
            sb.AppendLine(tint == SceneBuilder.SurfaceTint.Cloud ? "    ALBEDO *= csky_tune_cloud_tint;" : "    ALBEDO *= csky_tune_sky_tint;");
        if (tint == SceneBuilder.SurfaceTint.SkyDecked)
            sb.AppendLine(DeckFlashLines);
        // The footprint is taken in the gate's uniform flow, never under the swash's own branches. A ramp
        // still draws past the coastline, so its film fades out there (CoastSwashCarry) instead of stopping.
        if (swash)
        {
            sb.AppendLine($"    if (csky_ocean_on > 0.5 && coast_swash > 0.5 && !{ShaderText.FlatSeaEye}) {{");
            sb.AppendLine(coastRamp
                ? "        ALBEDO = csky_ocean_swash_on(v_ocean_pos, ALBEDO, max(max(fwidth(v_ocean_pos.x), fwidth(v_ocean_pos.z)), 0.001), "
                    + CoastSwashCarry.ToString("0.0##", CultureInfo.InvariantCulture) + ");"
                : "        ALBEDO = csky_ocean_swash(v_ocean_pos, ALBEDO, max(max(fwidth(v_ocean_pos.x), fwidth(v_ocean_pos.z)), 0.001));");
            sb.AppendLine("    }");
        }
        if (groundSwash)
            sb.AppendLine(GroundSwashLines);
        // Per-mission SUNLIGHT dimming (world/deck/clutter), skipped for a model authored
        // `lighting: false`. Neither lit arm applies it: a real sun carries that energy there, and
        // a scalar on ALBEDO would dim the surface a second time.
        if (fullbright && lit)
            sb.AppendLine("    ALBEDO *= csky_world_light_at(CAMERA_POSITION_WORLD);");
        // SDFGI's floor: the flat ambient it replaced, shaded by a cloud shadow as the AO below shades it.
        string giFloor = terrainShadow
            ? "    EMISSION = ALBEDO * csky_gi_ambient_fill * csky_cloud_ao(v_terrain_pos);"
            : "    EMISSION = ALBEDO * csky_gi_ambient_fill;";
        if (shaded && !sunLit)
        {
            sb.AppendLine("    ROUGHNESS = 0.85;");
            sb.AppendLine("    METALLIC = 0.0;");
            sb.AppendLine($"    SPECULAR = {AircraftSpecular.ToString("0.0##", CultureInfo.InvariantCulture)};");
            // NORMAL is outward here: the vertex stage pre-negated it and Godot flipped it back.
            if (GraphicsMode.Enhanced)
                sb.AppendLine("    LIGHT_VERTEX = VERTEX + NORMAL * shadow_lookup_offset;");
        }
        else if (waterLit)
        {
            // Glossy, so screen-space reflection has a surface to march against (ShaderText.WaterRoughness).
            sb.AppendLine($"    ROUGHNESS = {WaterRoughnessLiteral};");
            sb.AppendLine("    METALLIC = 0.0;");
            sb.AppendLine($"    SPECULAR = {WaterSpecularLiteral};");
            sb.AppendLine(giFloor);
        }
        else if (worldLit)
        {
            // Matte: the source authors no gloss for terrain or building walls. Any specular sheen here
            // is invented, and it reads as wet plastic as the sun swings past.
            sb.AppendLine("    ROUGHNESS = 1.0;");
            sb.AppendLine("    METALLIC = 0.0;");
            sb.AppendLine("    SPECULAR = 0.0;");
            sb.AppendLine(giFloor);
        }
        // Distance fog: VERTEX is view space under skip_vertex_transform, and INV_VIEW_MATRIX lifts it back to world.
        // The valley mist thins over metres of height, so it undoes the depth bias, or a layered ground surface reads too little mist.
        if (fogText)
            sb.AppendLine(xrInterior
                ? "    vec3 fog_world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;"
                : "    vec3 fog_world = (INV_VIEW_MATRIX * vec4(VERTEX / (csky_mist.z > 0.0 ? 1.0 - (depth_bias + node_bias) : 1.0), 1.0)).xyz;");
        // Point lights go in before the fog mix, on the same texel as the vertex colour they scale.
        if (fullbright && lit)
            sb.AppendLine("    ALBEDO += base_col.rgb * v_point_gain;");
        // A self-lit surface hands SDFGI its own colour as light, so it lights the models inside it. The
        // screen never shows an unshaded EMISSION. The dome, deck, clutter and water would light the world.
        if (GraphicsMode.Enhanced && fullbright && !water && !xrInterior && !clutterFade && tint == SceneBuilder.SurfaceTint.None)
            sb.AppendLine("    EMISSION = ALBEDO * csky_gi_self_lit;");
        // A model authored `fog: false` is exempt from distance fog entirely; the instance-level
        // csky_fog_on stays the per-instance opt-out beside it (see the uniform block).
        // An unfogged surface under the uniform holds fog_amt at 0, so the slab and muzzle-light terms keep it exact.
        if (fogText)
        {
            sb.AppendLine(fogUniform
                ? "    float fog_amt = world_fogged ? csky_fog_amount(fog_world, CAMERA_POSITION_WORLD) : 0.0;"
                : "    float fog_amt = csky_fog_amount(fog_world, CAMERA_POSITION_WORLD);");
            if (clutterDark)
                sb.AppendLine($"    if ({(fogUniform ? "world_fogged && " : "")}csky_night_fog(csky_fog_color_at(CAMERA_POSITION_WORLD))) {{ fog_amt = max(fog_amt, v_clutter_dark); }}");
            // ⚠ The lit arms fog through FOG, never ALBEDO. Godot lights whatever ALBEDO holds, so a
            // fogged albedo still varies with its normal at full fog. The csky_fog_color global is linear, the
            // space FOG.rgb resolves in and the one the fullbright arm's mix lands in.
            sb.AppendLine(worldLit
                ? "    FOG = vec4(csky_fog_color_at(CAMERA_POSITION_WORLD), csky_fog_on * fog_amt);"
                : $"    {(fogUniform ? "if (world_fogged) " : "")}ALBEDO = mix(ALBEDO, csky_fog_color_at(CAMERA_POSITION_WORLD), csky_fog_on * fog_amt);");
        }
        // SDFGI's floor, as the world arms take it. SDFGI replaces the ambient and a plane aloft reads
        // almost none, so it draws black at night. The interior's pass keeps GI off.
        bool planeGiFloor = shaded && !sunLit && GraphicsMode.Enhanced && !interiorFloor;
        if (planeGiFloor)
            sb.AppendLine("    EMISSION = ALBEDO * csky_gi_ambient_fill;");
        // Light falling on the texel, as the sun-lit arm's point term is; emission so no N.L shades it, faded with the fog.
        if (aircraftPoint)
        {
            string gain = AircraftMuzzleGain.ToString("0.0##", CultureInfo.InvariantCulture);
            string op = planeGiFloor ? "+=" : "=";
            sb.AppendLine(fogText
                ? $"    if (aircraft_lit) {{ EMISSION {op} csky_srgb_to_linear(v_aircraft_point) * base_col.rgb * {gain} * (1.0 - csky_fog_on * fog_amt); }}"
                : $"    if (aircraft_lit) {{ EMISSION {op} csky_srgb_to_linear(v_aircraft_point) * base_col.rgb * {gain}; }}");
        }
        // The fill a dark zone lacks, on the albedo Godot's ambient multiplies. Emission, so no N.L
        // or shadow dims it, which is what an ambient term is.
        if (liftedInterior)
            sb.AppendLine($"    EMISSION += col.rgb * {ShaderText.InteriorLiftParam};");
        // The debug overlays' per-instance tint, a no-op at alpha 0. Under --debug-clutterflag the
        // fullbright world shows the flag colour EmitTriangle wrote into COLOR, not the lit, fogged
        // texture. C5's night art would otherwise swallow the colour whole.
        sb.AppendLine(debugClutter && !shaded ? ClutterFlagTintLine : ShaderText.TintLine);
        if (blend || scissor)
            sb.AppendLine(gammaBlend
                ? $"    ALPHA = csky_srgb_to_linear(vec3(col.a)).r{ShaderText.OpacityTerm};"
                : $"    ALPHA = col.a{ShaderText.OpacityTerm};");
        else if (underInterior)
            sb.AppendLine("    ALPHA = 1.0;");
        // How much of a strip stays at this fragment, 1 at its crossing and 0 a fade width seaward.
        if (coastFade && blend)
        {
            sb.Append($"    if (csky_ocean_on > 0.5 && coast_fade.w > 0.0 && !{ShaderText.FlatSeaEye}) {{\n"
                + "        float coast_t = coast_fade.x > 0.5 ? UV.y : UV.x;\n"
                + "        float coast_sea = coast_fade.y > 0.5 ? coast_t - coast_fade.z : coast_fade.z - coast_t;\n"
                + "        float coast_keep = 1.0 - clamp(coast_sea / coast_fade.w, 0.0, 1.0);\n");
            sb.AppendLine("        ALPHA *= coast_keep;");
            sb.AppendLine("    }");
        }
        // A ramp: 1 on the land side, falling smoothly to 0 coast_reach seaward. The inland image is linear in a
        // straight coast's distance, so its bilinear read is exact there and its texels never show.
        if (coastRamp)
        {
            sb.AppendLine($"    if (csky_ocean_on > 0.5 && coast_reach > 0.0 && !{ShaderText.FlatSeaEye}) {{");
            sb.AppendLine("        ALPHA = smoothstep(-coast_reach, 0.0, csky_ocean_inland_at(v_ocean_pos.xz));");
            sb.AppendLine("    }");
        }
        if (slabVeil)
            sb.AppendLine(ShaderText.SlabVeilLine);
        if (slabVeil && fogText)
            sb.AppendLine(ShaderText.SlabFogLine);
        if (scissor)
            sb.AppendLine(CutoutCoverage.Cut(coverage, replacement ? "alpha_cutoff" : "0.5"));
        // A cloud shadow's share of the ambient light; AO reaches the ambient term alone.
        if (terrainShadow)
            sb.AppendLine("    AO = csky_cloud_ao(v_terrain_pos);");
        // ⚠ Discard last (Utils.ShaderOrder). A spyglass disc draws no ocean (ShaderText.FlatSeaEye): the sheet, ring and coasts stay whole there.
        if (oceanHide)
            sb.AppendLine($"    if (!{ShaderText.FlatSeaEye} && csky_ocean_hides_sea(v_ocean_pos)) {{ discard; }}");
        if (clutterFade)
            sb.AppendLine("    if (!csky_clutter_dither_keep(FRAGCOORD.xy, v_clutter_alpha)) { discard; }");
        if (raceGhost)
            sb.AppendLine(stereoGhost ? RaceGhost.StereoFragmentLine : RaceGhost.FragmentLine);
        if (coverage)
            sb.AppendLine(CutoutCoverage.Discard);
        sb.AppendLine("}");
        if (terrainShadow)
            sb.AppendLine(ShaderText.TerrainShadowLight("csky_terrain_sun(v_terrain_pos)", waterLit ? ShaderText.WaterSpecular : 0f, "v_terrain_pos"));
        else if (planeShadow)
            sb.AppendLine(ShaderText.TerrainShadowLight("v_plane_sun", AircraftSpecular, null));
        return sb.ToString();
    }

    // The stereo interior's placement, the tail of its vertex stage. MODEL_MATRIX holds the vertex's
    // offset from the XR origin, small, and each eye takes it from its own offset to that eye. The
    // combined view's rotation and EYE_OFFSET bring it into the frame PROJECTION_MATRIX expects,
    // whose world-scale rounding cancels in that projection. The bias pulls toward the drawing eye,
    // so depth moves and the projected position does not. The sun's orthographic shadow pass takes
    // the interior where it stands in the world instead, unbiased.
    private static string XrInteriorVertex(string normalSign) =>
        "    vec3 csky_rel = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;\n"
        + $"    NORMAL = {normalSign}normalize(MODELVIEW_NORMAL_MATRIX * NORMAL);\n"
        + "    if (PROJECTION_MATRIX[3][3] < 0.5) {\n"
        + $"        vec3 csky_eye = VIEW_INDEX == 0 ? {ShaderText.XrEyeLeftGlobal} : {ShaderText.XrEyeRightGlobal};\n"
        + "        VERTEX = mat3(VIEW_MATRIX) * (csky_rel - csky_eye) + EYE_OFFSET;\n"
        + "        VERTEX = EYE_OFFSET + (VERTEX - EYE_OFFSET) * (1.0 - (depth_bias + node_bias));\n"
        + "    } else {\n"
        + $"        VERTEX = (VIEW_MATRIX * vec4(csky_rel + {ShaderText.XrOriginGlobal}, 1.0)).xyz;\n"
        + "    }\n";

    // The billboard shader's text under the current graphics mode (see BiasShaderCode).
    private static string BillboardShaderCode(bool blend, bool scissor, bool glow, bool lit, bool fogged, bool clampUv,
        bool pooled)
    {
        var sb = new StringBuilder();
        sb.AppendLine("shader_type spatial;");
        // Fullbright like the rest of the world, double-sided, no shadows. fog_disabled turns OFF
        // Godot's built-in fog, since our own csky_fog_* is below. Blend clouds render in the
        // transparent pass and write no depth; scissor/opaque render normally.
        sb.Append("render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled");
        if (blend)
            sb.Append(", blend_mix, depth_draw_never");
        if (scissor && GraphicsMode.Enhanced)
            sb.Append(CutoutCoverage.Mode);
        sb.AppendLine(";");
        // A sprite whose UVs never leave the unit square never needs the sampler to wrap. Wrapping it
        // bleeds the texture's opposite edge in at the UV border, the same hairline artifact
        // UvsWithinUnitSquare exists for.
        sb.AppendLine("uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, "
            + (clampUv ? "repeat_disable;" : "repeat_enable;"));
        // The same chapter mip bias the world mesh takes. The original's is one device render
        // state, so a billboard samples at the level the terrain under it does.
        sb.AppendLine(ShaderText.MipBiasInclude);
        if (scissor && GraphicsMode.Enhanced)
            sb.AppendLine(CutoutCoverage.Include);
        // Same global distance-fog params as the world shader. Clouds always fog, so this shader never
        // reads csky_fog_on. An OPAQUE cloud sprite therefore declares no instance uniform at all,
        // which deliberately keeps it off the instance-uniform buffer.
        sb.AppendLine(ShaderText.AtmosphereInclude);
        // The alpha-writing variants already carry csky_opacity, so they are on that buffer
        // regardless. They take the shared ordered preamble and agree on indices with every other
        // shader, at no additional cost.
        if (blend || scissor)
            sb.AppendLine(ShaderText.InstanceUniformsInclude);
        sb.AppendLine(ShaderText.SrgbInclude); // DX7 gamma-space vertex modulate (world/cloud pass)
        sb.AppendLine(ShaderText.FacadeInclude);
        if (blend && GraphicsMode.Enhanced)
            sb.AppendLine(ShaderText.SlabVeilDecl);
        if (pooled)
            sb.AppendLine(CloudPuffs.Include);
        // A pooled cloud sprite takes its rendered puff, turn, mirror and size off its own position.
        string pose = pooled ? "\n" + CloudPuffs.PoseLines : string.Empty;
        string sample = pooled ? "csky_puff_sample(v_puff_card_uv, v_puff_pose, v_puff_layer)" : ShaderText.SampleAlbedo("UV");
        sb.AppendLine($@"
void vertex() {{
    // The SphericalY facade pose, keeping the instance scale (Godot's billboard_keep_scale, by
    // hand, the bias shader can't billboard, like FogVolumeClutter). The mesh was recentered on its
    // quad centre and the instance placed there, so the quad pivots at its centre.
    MODELVIEW_MATRIX = csky_facade_modelview(VIEW_MATRIX, MODEL_MATRIX, CAMERA_POSITION_WORLD);{pose}
}}

void fragment() {{
    vec4 col = vec4(csky_srgb_to_linear(COLOR.rgb), COLOR.a) * {sample};");
        // Cylindrical distance fog, identical to the world shader. VERTEX is the view-space position in
        // fragment. INV_VIEW_MATRIX lifts it back to world for the horizontal camera distance and the
        // fragment-altitude fade. A model authored `fog: false` skips it.
        if (fogged)
            sb.AppendLine(@"    vec3 fog_world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float fog_amt = csky_fog_amount(fog_world, CAMERA_POSITION_WORLD);");
        // Glow flares are light sources and take no SUNLIGHT night dimming: a lamp doesn't get darker
        // at night, it's what lights the scene. Neither does a model the artists authored
        // `lighting: false`. Clouds ride the world brightness.
        string lightTerm = glow || !lit ? "col.rgb" : "col.rgb * csky_world_light_at(CAMERA_POSITION_WORLD)";
        if (glow && GraphicsMode.Enhanced)
            lightTerm = $"col.rgb * {EmissiveLiteral}";
        // Every non-glow billboard is a placed cloud sprite, which takes the lighting tune's cloud tint.
        else if (GraphicsMode.Enhanced)
            lightTerm += " * csky_tune_cloud_tint";
        sb.AppendLine(fogged
            ? $"    ALBEDO = mix({lightTerm}, csky_fog_color_at(CAMERA_POSITION_WORLD), fog_amt);"
            : $"    ALBEDO = {lightTerm};");
        // Only the variants that took the preamble above have csky_tint declared at all.
        if (blend || scissor)
        {
            sb.AppendLine(ShaderText.TintLine);
            sb.AppendLine(SpriteAlphaLine(blend && glow));
        }
        if (blend && GraphicsMode.Enhanced)
            sb.AppendLine(ShaderText.SlabVeilLine);
        if (scissor)
            sb.AppendLine(CutoutCoverage.Cut(GraphicsMode.Enhanced) + (GraphicsMode.Enhanced ? "\n" + CutoutCoverage.Discard : ""));
        sb.AppendLine("}");
        return sb.ToString();
    }

    // The single-axis billboard's text under the current graphics mode (see BiasShaderCode).
    private static string CylindricalShaderCode(CylAxis axis, bool blend, bool scissor, bool glow, bool lit,
        bool fogged, bool clampUv)
    {
        var sb = new StringBuilder();
        sb.AppendLine("shader_type spatial;");
        sb.Append("render_mode skip_vertex_transform, unshaded, cull_disabled, shadows_disabled");
        if (blend)
            sb.Append(", blend_mix, depth_draw_never");
        if (scissor && GraphicsMode.Enhanced)
            sb.Append(CutoutCoverage.Mode);
        sb.AppendLine(";");
        // Enhanced reads lit, fogged and glow as uniforms and shader-clamps an opaque facade, so those keys share a text.
        // Each text costs the first TAA frame its advanced variants. A blend's glow changes its alpha line, so stays text.
        // ⚠ Keep a cutout or blend on the sampler clamp. This inset is mip-0 wide, unlike MipInsetLines.
        bool shared = GraphicsMode.Enhanced;
        bool glowUniform = shared && !blend;
        bool shaderClamp = shared && !blend && !scissor;
        // Clamp when the facade's UVs never leave the unit square, see Billboard.
        sb.AppendLine("uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, "
            + (clampUv && !shaderClamp ? "repeat_disable;" : "repeat_enable;"));
        if (shared)
            sb.AppendLine("uniform bool cyl_lit = true;\nuniform bool cyl_fogged = true;");
        if (glowUniform)
            sb.AppendLine("uniform bool cyl_glow = false;");
        if (shaderClamp)
            sb.AppendLine("uniform vec2 uv_edge_inset = vec2(-1.0e30);");
        // The chapter mip bias, as in Billboard. A facade stands in the same street as
        // the walls beside it, and must choose its level the same way.
        sb.AppendLine(ShaderText.MipBiasInclude);
        if (scissor && GraphicsMode.Enhanced)
            sb.AppendLine(CutoutCoverage.Include);
        // csky_world_light arrives with the atmosphere include and is READ only when !glow, since a
        // light source does not dim with the mission's SUNLIGHT. Declaring it either way costs
        // nothing: a global uniform is project-wide, not per-instance.
        sb.AppendLine(ShaderText.AtmosphereInclude);
        // Only the alpha-writing variants carry an instance uniform at all, so only they take
        // the preamble, an opaque facade stays off the instance-uniform buffer entirely.
        if (blend || scissor)
            sb.AppendLine(ShaderText.InstanceUniformsInclude);
        sb.AppendLine(ShaderText.SrgbInclude);
        if (blend && GraphicsMode.Enhanced)
            sb.AppendLine(ShaderText.SlabVeilDecl);
        // Fixed axis + the plane the camera direction is measured in. Y keeps world-up fixed and spins
        // in XZ (Clutter's tree technique). X keeps local-right fixed and spins in YZ, for a horizontal
        // pipe's flame or a muzzle flash facing the camera around its barrel axis.
        string toCam = axis == CylAxis.X
            ? "CAMERA_POSITION_WORLD.yz - origin.yz" : "CAMERA_POSITION_WORLD.xz - origin.xz";
        string spinRows = axis == CylAxis.X
            ? "vec3(1.0, 0.0, 0.0), vec3(0.0, dir.y, -dir.x), vec3(0.0, dir.x, dir.y)"
            : "vec3(dir.y, 0.0, -dir.x), vec3(0.0, 1.0, 0.0), vec3(dir.x, 0.0, dir.y)";
        sb.AppendLine($@"
void vertex() {{
    vec3 origin = MODEL_MATRIX[3].xyz;
    vec2 to_cam = {toCam};
    float len = length(to_cam);
    vec2 dir = len > 1e-4 ? to_cam / len : vec2(0.0, 1.0);
    mat3 spin = mat3({spinRows});
    VERTEX = (VIEW_MATRIX * vec4(origin + spin * VERTEX, 1.0)).xyz;
}}

void fragment() {{{(shaderClamp ? "\n    vec2 suv = clamp(UV, uv_edge_inset, 1.0 - uv_edge_inset);" : "")}
    vec4 col = vec4(csky_srgb_to_linear(COLOR.rgb), COLOR.a) * {ShaderText.SampleAlbedo(shaderClamp ? "suv" : "UV")};");
        if (fogged || shared)
            sb.AppendLine(@"    vec3 fog_world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float fog_amt = csky_fog_amount(fog_world, CAMERA_POSITION_WORLD);");
        const string worldLit = "col.rgb * csky_world_light_at(CAMERA_POSITION_WORLD)";
        string cylLight = glow || !lit ? "col.rgb" : worldLit;
        if (shared)
        {
            string unglowed = $"(cyl_lit ? {worldLit} : col.rgb)";
            cylLight = glowUniform ? $"(cyl_glow ? col.rgb * {EmissiveLiteral} : {unglowed})"
                : glow ? $"col.rgb * {EmissiveLiteral}" : unglowed;
        }
        string fogMix = $"mix({cylLight}, csky_fog_color_at(CAMERA_POSITION_WORLD), fog_amt)";
        sb.AppendLine(shared ? $"    ALBEDO = cyl_fogged ? {fogMix} : {cylLight};"
            : fogged ? $"    ALBEDO = {fogMix};" : $"    ALBEDO = {cylLight};");
        // As in Billboard: csky_tint exists only where the preamble was taken.
        if (blend || scissor)
        {
            sb.AppendLine(ShaderText.TintLine);
            sb.AppendLine(SpriteAlphaLine(blend && glow));
        }
        if (blend && GraphicsMode.Enhanced)
            sb.AppendLine(ShaderText.SlabVeilLine);
        if (scissor)
            sb.AppendLine(CutoutCoverage.Cut(GraphicsMode.Enhanced) + (GraphicsMode.Enhanced ? "\n" + CutoutCoverage.Discard : ""));
        sb.AppendLine("}");
        return sb.ToString();
    }

    // A billboard's ALPHA write. A glow sprite's alpha blends in gamma space in both modes, as the
    // original's SRCALPHA, INVSRCALPHA mixed framebuffer bytes (docs/org/textures.md). A flare's
    // faint border fringe then stays faint instead of drawing a square around the light.
    private static string SpriteAlphaLine(bool glowBlend) => glowBlend
        ? $"    ALPHA = csky_srgb_to_linear(vec3(col.a)).r{ShaderText.OpacityTerm};"
        : $"    ALPHA = col.a{ShaderText.OpacityTerm};";
}
