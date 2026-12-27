using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using CSVM.Display;
using CSVM.Extraction;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>Which UV axes of a surface stay inside [0,1], see
/// <see cref="SceneBuilder.UvAxesWithinUnitSquare"/>. A fitting axis never exercises the
/// sampler wrap, so clamping it is free and removes the wrap's edge-bleed hairline.</summary>
[Flags]
public enum UvClampAxes
{
    None = 0,
    U = 1,
    V = 2,
    Both = U | V,
}

/// <summary>
/// Turns GameZ node subtrees into renderable Godot node trees: recursion over the
/// node hierarchy, n-gon triangulation, and a shared material cache. Callers
/// (PlaneBuilder, WorldBuilder) supply what to skip; the LOD rule (keep only the
/// nearest level of each LOD group) is common and lives here.
/// Polygons carry a draw priority (GameZPolygon.Priority) the original engine uses to
/// layer coplanar geometry (terrain-transition patches, road/shadow decals, plane
/// logos over the fuselage, skydome behind everything); non-zero priorities become a
/// per-surface depth bias, a view-space pull toward the eye, so those layers
/// resolve without z-fighting at any viewing distance.
/// </summary>
public sealed class SceneBuilder
{
    /// <summary>Instance shader parameter behind <see cref="TintLine"/>: rgb is the colour, alpha
    /// the strength. Alpha 0 (the default) is untinted.</summary>
    public const string TintParam = "csky_tint";

    /// <summary>What the name of every cockpit control a model pack adds starts with (<see cref="AddPackControls"/>).</summary>
    public const string CockpitControlPrefix = "control_";

    // Equal-priority tie-break applied per-instance (nodes.json DFS order = draw order):
    // the airfield's apron detail over its base tile, road decals over rail decals. Spending
    // the whole flat index range on that spans 1.22-2.86 priority levels per chapter, which is
    // why a WORLD build ranks by the conflict graph instead (see ConflictRankBias); this is what
    // a build with no such graph, an aircraft, the --node= viewer, still uses.
    public const float NodeOrderBias = 5e-8f;

    // The world's cross-node tie-break: one slot per conflicting layer, not per node
    // (ConflictRank). ⚠ Do not change this step in isolation. It must exceed SurfaceRankCap x
    // SurfaceRankBias (1e-5), or within-mesh rank out-bids it, and ConflictRankCap x it + 1e-5
    // must also stay under NoClutterLayerBias. Measured in Godot: 5e-6 leaves a coplanar pair
    // swapping winner on 1,774 px under a 1 mm camera move, 1.2e-5 leaves 0
    // (analysis/bl-053-dense-rank).
    public const float ConflictRankBias = 1.2e-5f;
    // Measured worst across all eight chapters is 7. The cap keeps the whole tie-break
    // (7 x 1.2e-5 + 5 x SurfaceRankBias = 9.4e-5) below NoClutterLayerBias, so a no_clutter
    // overlay + tie-break stays inside one priority level; a chapter that ever needs more is
    // logged, not silently collapsed.
    public const int ConflictRankCap = 7;

    // Depth-bias fraction per priority level. A polygon is pulled toward the eye by priority × this
    // fraction of its view distance: same projected position, nearer depth. That replicates the
    // original's coplanar layering (terrain patches, decals, plane logos) without z-fighting.
    // TUNE: big enough to beat coplanar interpolation noise at 10 km. Small enough that the ±49
    // extremes (cockpit gauges, skydome) stay well under 1% of view distance.
    public const float DepthBiasPerLevel = 2e-4f;

    /// <summary>How near the drawing camera must stand to the eye <see cref="PhotoEyeParam"/>
    /// carries, in metres, to draw the photograph's fill. It separates the photograph's camera
    /// from every pane's, which never stands two and a half chase distances ahead of the nose.</summary>
    public const float PhotoEyeReach = 0.5f;

    /// <summary>The render priority of a blended world surface lying on the ground: a terrain
    /// transition strip, a road, a shadow decal. The ground layer draws ahead of every other
    /// transparent draw, so a clutter card standing on it composites over it.
    /// ⚠ Not the depth sort. A card kind is one chapter-wide MultiMesh sorted on the forest's
    /// centre, and a strip sorted nearer paints over the card's soft edge.</summary>
    public const int GroundLayerRenderPriority = CutoutRenderPriority - 1;

    /// <summary>The render priority of a scissored world surface. Enhanced's alpha-to-coverage puts a
    /// cutout in the transparent pass, where it writes depth and still sorts with the blends. Drawn
    /// ahead of them, it rejects a blend behind it and takes one in front over it. That is the
    /// order it had in the opaque pass.
    /// ⚠ Not the depth sort. The puff field is one MultiMesh sorted on its centre, so a zeppelin's
    /// windows sorted nearer painted over every cloud in front of them (#317).</summary>
    public const int CutoutRenderPriority = -1;

    /// <summary>The render priority of an opaque painted ramp, which Enhanced blends out over the waves. Below
    /// the ground layer, so it draws before every strip and decal laid over it, as it did opaque.</summary>
    public const int CoastRampRenderPriority = GroundLayerRenderPriority - 1;

    /// <summary>Meta key a collider carries when its surface class is water or buildings.
    /// StringName, not <c>const string</c>, as every meta key here (see <c>AnimRuntime.NameMeta</c>).</summary>
    public static readonly StringName SurfaceMeta = "csky_surface";

    /// <summary>Meta key a replaced mesh instance holds its gamez model under, read through
    /// <see cref="GameplayMesh"/>.</summary>
    public static readonly StringName GamezMeshMeta = "csvm_gamez_mesh";

    /// <summary>Meta key EVERY collider carries: an <c>int</c>, the original's numeric surface
    /// type id (<see cref="GameZMaterial.SoilId"/>). Every polygon in the body shares it, since
    /// bodies are split by soil as well as class (<see cref="CollidersForMesh"/>). A different
    /// name space from <see cref="SurfaceMeta"/>'s texture-derived class, so it is never spelled
    /// as that string.</summary>
    public static readonly StringName SurfaceIdMeta = "csky_surface_id";

    /// <summary>Meta key a collider carries when its node authors <see cref="GameZNode.CanModify"/>:
    /// a <c>bool</c>, always true where present. The crater carve is refused on any collider without
    /// it, and no shipped node sets it (docs/org/craters.md). Read by <see cref="CanModify"/>.</summary>
    public static readonly StringName CanModifyMeta = "csky_can_modify";

    /// <summary>Meta key a mission-structure node carries when the mission being built is one it
    /// authors an owner for. The value is an <c>int</c>, that owner's team
    /// (<see cref="GameZNode.MissionStructureTeam"/>). A flagged node authoring no owner for this
    /// mission carries none, since an unowned object is nobody's target either way. Read by
    /// <see cref="DestructibleRegistry.Register"/>.</summary>
    public static readonly StringName MissionStructureTeamMeta = "csky_mstruct_team";

    /// <summary>Meta key every flagged mission-structure node that is a gasbag carries: a
    /// <c>bool</c>, always true where present. A turret's candidate pass drops these; the player's
    /// own selection keeps them.</summary>
    public static readonly StringName MissionStructureGasbagMeta = "csky_mstruct_gasbag";

    public static readonly StringName OpacityParam = "csky_opacity";

    /// <summary>The original's painted cast shadows, by texture, in every chapter that has them. Each is
    /// used only as a shadow; C2's <c>eiffel2</c> is the Eiffel Tower's. The grass huts' <c>dirtpatch</c>
    /// sits straight under its hut and stays.</summary>
    public static readonly IReadOnlySet<string> ShadowDecalTextures = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "lkshad1", "lkshad2", "lkshad3", "lkshad4", "lkshad5", "lkshad6", "tethershadow",
        "bldgshadow", "bldgshadow1", "abld_shadow", "planepass05", "eiffel2", "liberty_shadow",
        "shadow_round", "shadow_square", "shadow2", "agyro_shadow", "firetruck_shadow",
        "thin_shadow", "mptrailer_shadow", "sprucegoose9", "agyro_busshadow",
    };

    /// <summary>Instance shader parameter the Danger Zone photograph arms on its own pilot's
    /// aircraft for the one frame it draws. Its xyz is the photograph's eye, and w is 1 while
    /// armed. A faithful aircraft surface then takes <c>csky_sun_fill_rgb</c> as its ambient half,
    /// but only for a camera within <see cref="PhotoEyeReach"/> of that eye.</summary>
    public static readonly StringName PhotoEyeParam = "csky_photo_eye";

    /// <summary>The albedo sampler every generated shader here declares, as a ready
    /// <see cref="StringName"/>. ⚠ Use this, never the bare string, wherever the write is on a
    /// per-frame path: the conversion mints a finalizable wrapper per call, and that count is what
    /// sets the collection pause (docs/verification.md PERF-20).</summary>
    public static readonly StringName AlbedoTexParam = "albedo_tex";

    /// <summary>A polygon carrying the <c>no_clutter</c> flag (raw bit <c>0x800</c>) in the
    /// <see cref="DebugClutterFlag"/> view: nothing is scattered on this ground.</summary>
    public static readonly Color FlaggedColor = new(1f, 0f, 0f);

    /// <summary>A polygon without it: clutter-eligible ground.</summary>
    public static readonly Color ClearColor = new(0f, 1f, 0f);

    /// <summary>What the clutter itself is painted in that view, the decorations and sprite cards
    /// scattered ONTO the ground, stamped per instance as a full-strength
    /// <see cref="TintParam"/>. Their own polygons are unflagged, so without this a city block
    /// would read as clutter-eligible ground.</summary>
    public static readonly Color ClutterColor = new(0.1f, 0.35f, 1f, 1f);

    /// <summary>Surfaces given a CLAMPed sampler because their UVs never leave the unit square
    /// (the hairline-seam fix, see <see cref="UvsWithinUnitSquare"/>). Process-wide across every
    /// builder, purely for the load log; it is also what tells a capture which build made it.</summary>
    public static int ClampedSurfaceTotal;

    /// <summary>Surfaces given the shader-side single-axis edge clamp instead, one UV axis
    /// fits the unit square while the other tiles or scrolls (see
    /// <see cref="UvAxesWithinUnitSquare"/>). Same load-log role as
    /// <see cref="ClampedSurfaceTotal"/>.</summary>
    public static int EdgeClampedSurfaceTotal;

    /// <summary>The <c>--debug-clutterflag</c> view (<c>docs/cli.md</c>): every world polygon this
    /// builder emits is painted by its decoded <c>no_clutter</c> flag instead of the lit, fogged
    /// texture. Set by the caller before building (like <see cref="Cycler"/>); the recolour happens
    /// at build time, so it cannot be toggled at runtime. Off leaves every emitted vertex colour
    /// and every generated shader exactly as they are.</summary>
    public bool DebugClutterFlag;

    /// <summary>Meshes, by gamez mesh index, whose instances stay out of every shadow map. Set by
    /// the caller before building; null lets every mesh cast.</summary>
    public Func<int, bool>? CastsNoShadow;

    /// <summary>Whether <see cref="ShadowDecalTextures"/> surfaces build into their own <c>decal</c>
    /// instance. The world's builder only: an aircraft's stereo body twins copy its <c>mesh</c> alone.</summary>
    public bool SplitsShadowDecals;

    /// <summary>Which transparency classes this builder leaves unbuilt (<c>--hide-alpha</c>,
    /// <c>docs/cli.md</c>). Set by the caller before building, like <see cref="DebugClutterFlag"/>,
    /// because a hidden class is dropped at the surface rather than switched off at runtime. Empty
    /// in every ordinary run, so nothing but an isolation capture sees it.</summary>
    public TransparencyClass HiddenAlpha;

    /// <summary>Where a material's own texture flipbook (the gamez `cycle` block) is delivered.
    /// Set by the caller before building; null leaves cycling materials static.</summary>
    public TextureCycler? Cycler;

    /// <summary>Which mission of the chapter is being built, 1-based
    /// (<see cref="GameZ.MissionSlotOf"/>). A mission-structure node authors one owner per mission,
    /// so this decides which of its slots the build reads. Set by the caller before building; the
    /// default reads the first mission's slot, which every shipped structure authors the same as
    /// all its others.</summary>
    public int MissionSlot = 1;

    // Shared shader source lives in res://shaders/*.gdshaderinc, pulled in by Godot's shader
    // preprocessor, which resolves #include in a Shader whose Code is assigned at runtime from C#.
    // ⚠ Keep these blocks in files, not C# const strings. Four independently generated shaders
    // share them, and a const string still lets each shader choose whether and where to emit the
    // instance-uniform block, which is exactly what its ordering contract forbids (see
    // csky_instance_uniforms.gdshaderinc).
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

    /// <summary>The ground normal arm's sampler: linear data, never <c>source_color</c>.</summary>
    internal const string GroundNormalDeclaration =
        "uniform sampler2D ground_normal_tex : filter_linear_mipmap_anisotropic, repeat_enable;\nuniform float ground_detail = 0.0;\n" + FineDetailFunction;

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

    /// <summary><see cref="GroundNormalBump"/> and the fine detail on <c>albedo_tex</c>.</summary>
    internal const string GroundNormalLines = GroundNormalBump + "\n" + """
            if (ground_detail > 0.0) {
                ALBEDO *= csky_fine_detail(albedo_tex, UV, ground_detail, length(VERTEX));
            }
        """;

    /// <summary>The animation runtime's <c>OBJECT_OPACITY_STATE</c> translucency, a per-instance
    /// multiplier on ALPHA, because materials are cached and this changes at runtime. Declared in
    /// the shared ordered preamble, but emitted ONLY into variants that already write ALPHA: an
    /// opaque variant has no alpha path, and adding one would move it into the transparent pass.
    /// ⚠ <see cref="AnimRuntime"/> must test for this term, not the uniform name; the declaration
    /// is everywhere, so only the term marks a shader that reads opacity.</summary>
    internal const string OpacityTerm = " * csky_opacity";

    /// <summary>The debug overlays' per-instance tint (<c>UI.Overlays.ClassOverlay</c>), the LAST
    /// write fragment() makes to ALBEDO, so a tinted object reads as its class colour at any
    /// distance. <c>mix(x, t, 0.0)</c> is exactly <c>x</c>, so the line changes no pixel while the
    /// overlay is off. ⚠ Do not move this into a <c>MaterialOverride</c>/<c>MaterialOverlay</c>.
    /// That is a different shader, carrying neither the depth bias nor the billboard spin and
    /// defaulting to <c>cull_back</c> where this world is <c>cull_front</c>.</summary>
    internal const string TintLine = "    ALBEDO = mix(ALBEDO, csky_tint.rgb, csky_tint.a);";

    /// <summary>A painted dome's texel under a weather kind's deck, greyed and dimmed in the framebuffer's own space
    /// as the fog colour is (<c>WeatherState.Overlay.CloudedSky</c>). The eye climbing out through the deck gets the
    /// texel back. ⚠ Only a <see cref="SurfaceTint.SkyDecked"/> text takes it, so every other dome keeps its text.</summary>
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

    /// <summary><see cref="TintLine"/>'s twin under <see cref="DebugClutterFlag"/>: the same last
    /// write to ALBEDO, from the raw vertex colour <see cref="EmitTriangle"/> painted the flag into.
    /// Emitted ONLY into the fullbright world shader of a builder that asked for the debug view, so
    /// the default shader text stays byte-for-byte what it was.
    /// ⚠ Keep the tint mix rather than assigning <c>COLOR.rgb</c> outright; it is what lets a
    /// clutter MultiMesh still be forced blue per instance.</summary>
    internal const string ClutterFlagTintLine = "    ALBEDO = mix(COLOR.rgb, csky_tint.rgb, csky_tint.a);";

    /// <summary>Enhanced Graphics only: the render-mode token that hands a cutout's alpha to the
    /// MSAA coverage mask, so its edge resolves through the project's 4x samples instead of
    /// stepping 1 bit per pixel. Appended to the CUTOUT arm alone, never to a blended one, whose
    /// alpha already resolves in the transparent pass and would come out dithered instead.
    /// The <c>_and_one</c> spelling hardens the resolved alpha back toward the scissor's own hard
    /// step, so the plain mode ships (<c>docs/org/textures.md</c>).</summary>
    internal const string CoverageMode = ", alpha_to_coverage";

    /// <summary>The fragment half of <see cref="CoverageMode"/>, and not optional: without it the
    /// render mode changes no pixel. With it Godot draws the cutout in the transparent pass, sorted
    /// per instance and blended (<c>docs/org/textures.md</c>). ⚠ The value is an OFFSET Godot adds
    /// to <c>ALPHA_SCISSOR_THRESHOLD</c>, not an alpha. At 0 the edge sits on the scissor's own
    /// 0.5, the faithful silhouette. At 0.5 it sits at 1.0,
    /// which halves an opaque texel's coverage wherever the texture magnifies.</summary>
    internal const string CoverageLines = "    ALPHA_ANTIALIASING_EDGE = 0.0;\n"
        + "    ALPHA_TEXTURE_COORDINATE = UV * vec2(textureSize(albedo_tex, 0));";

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

    /// <summary>Enhanced only: the declarations a blended surface takes to draw after the volumetric slab.
    /// <c>over_slab</c> is set while the material holds <see cref="OverSlabPriority"/>.</summary>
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

    /// <summary>The draw order of the stereo interior's blended surfaces, its glass and decals. They
    /// draw after the world's transparents, the flare and the whiteout, and under the flash and the
    /// fade. That is the flat cockpit pass's order. <c>Display/HeadLockedQuads.cs</c> keeps
    /// its quads on either side.</summary>
    internal const int XrInteriorBlendPriority = 110;

    /// <summary>The three global uniforms <see cref="XrPreciseInterior"/> reads, as declared.</summary>
    internal const string XrInteriorGlobals = "global uniform vec3 " + XrEyeLeftGlobal + ";\n"
        + "global uniform vec3 " + XrEyeRightGlobal + ";\n"
        + "global uniform vec3 " + XrOriginGlobal + ";";

    // Enhanced mode only: what a surface <see cref="ClassifySurface"/> calls water gets instead of
    // the matte world values, so screen-space reflection has a glossy surface to march against.
    // TUNE, judged at the controls: roughness sets how far a reflection smears, specular how much
    // of it survives at a glancing angle. Roughness is also what quiets a per-texel reflection
    // flicker, because it blurs a lost ray across its neighbours instead of dimming the water.
    // The wave ocean shades toward both where it calms (Effects/Ocean.cs).
    internal const float WaterRoughness = 0.25f;
    internal const float WaterSpecular = 0.5f;

    // Enhanced mode only: the share of a painted strip's stretch from crossing to water edge that its fade
    // spans (CoastFade). The whole stretch is the author's pick from a montage beside half of it.
    internal const float CoastFadeShare = 1.0f;

    // Enhanced mode only: the metres seaward of the waterline over which an opaque painted ramp blends out.
    // TUNE: the whole stretch from crossing to water edge at cliff1_watertrans's median scale. The inland
    // image saturates at OceanMaskRaster.InlandReach, so the fade cannot run past it.
    internal const float CoastRampMetres = 25f;

    // Enhanced mode only: the metres past the coastline over which an opaque ramp's swash fades. The film
    // then ends softly instead of along the straight line. TUNE: short, as a longer carry fills the small sea
    // pockets the mask reads inside the cliff tiles with foam.
    internal const float CoastSwashCarry = 4f;

    // Enhanced mode only: painted shallows' fade crossing, past every coordinate their UVs reach, so they
    // fade out whole wherever the ocean draws (FadeFor). The procedural sea replaces the painted one.
    internal const float ShallowsCrossing = 65536f;

    /// <summary>The global the interior adds on its albedo, the linear grey fill that raises its zone's
    /// light to the floor (<c>WeatherRig.InteriorLift</c>). Zero leaves it as lit.</summary>
    internal const string InteriorLiftParam = "csky_interior_lift";

    /// <summary>A lightning flash on a <see cref="SurfaceTint.SkyDecked"/> dome: the lift <c>WeatherRig.TickSkyLight</c>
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

    /// <summary>Multiplies every depth bias this builder emits. Each is a fraction of VIEW
    /// DISTANCE, so a subtree mounted at a scale other than 1 has all of them compressed by that
    /// factor while the renderer's depth noise floor stays put; a caller mounting one passes the
    /// inverse of its mount scale, and a priority level is worth the same DEPTH there as anywhere
    /// else (<see cref="PlaneBuilder.InteriorScale"/> is why this exists). ⚠ Baked into cached
    /// meshes and materials: set it before building, never between builds.</summary>
    internal float DepthBiasScale = 1f;

    /// <summary>Enhanced mode only: the metres a lit surface of this builder reads the sun's shadow
    /// map out along its own normal. A receiver-side
    /// normal offset for this builder's surfaces alone; the world keeps the sun's shared bias pair.
    /// Zero reads the map at the surface itself. Set before building.</summary>
    internal float ShadowLookupOffset;

    /// <summary>Blend this builder's soft-alpha surfaces in GAMMA space, the way the original's
    /// framebuffer mixed sRGB values, instead of the linear space Godot composites in: the same
    /// correction <c>csky_srgb.gdshaderinc</c> makes for the DX7 vertex MODULATE, applied to the
    /// other gamma-space operation. Without it a decal's faint surround lands near 31 % opacity
    /// where the original put 8 %, which reads as a solid block (docs/formats/hud.md).
    /// ⚠ Set before building, like <see cref="DepthBiasScale"/>: it keys the shader.</summary>
    internal bool GammaBlendAlpha;

    /// <summary>Keep this builder's cutouts on the plain scissor under Enhanced, without the
    /// <see cref="CoverageMode"/> arm. ⚠ Set for a subtree drawn into a transparent viewport (the
    /// cockpit pass). Coverage writes the resolved sample fraction into the target's alpha, so the
    /// composite shows the world through a gauge face. Set before building: it keys the shader.</summary>
    internal bool NoAlphaCoverage;

    /// <summary>Build this builder's shaded surfaces with the race ghost (<see cref="RaceGhost"/>):
    /// a stamped instance then fades by the drawing camera's distance. Set on a race session's
    /// human airframes alone, so every other build keeps its shader text. Set before building: it
    /// keys the shader.</summary>
    internal bool RaceGhostShader;

    /// <summary>Build this builder's surfaces as the stereo path's cockpit interior
    /// (<c>Flight/Hud/XrCockpit.cs</c>). Each eye places a vertex from its own offset to that eye,
    /// never through a chapter-scale translation. ⚠ Set only on the interior's builder while the
    /// stereo path is live, since the shader reads <see cref="XrInteriorGlobals"/>. Set before
    /// building: it keys the shader.</summary>
    internal bool XrPreciseInterior;

    /// <summary>With <see cref="XrPreciseInterior"/>: a part the interior draws over wherever the two
    /// overlap, at any depth. The flat cockpit pass composites the interior over the world the same
    /// way. It reads <see cref="XrInteriorStencil"/> instead of writing it, and draws in the
    /// transparent pass at <see cref="XrInteriorBlendPriority"/>, after every opaque surface wrote
    /// the mark. The pylon stores' stereo copies are built so. Set before building: it keys the
    /// shader.</summary>
    internal bool XrUnderInterior;

    /// <summary>Surfaces that receive no shadow, for a body cockpit's transplanted dials
    /// (<see cref="CockpitTransplant"/>). cockpit1's own pass holds no airframe to shadow its dials.
    /// In the main world the airframe's shadow over its dashboard must not dim them either. Set
    /// before building: it keys the shader.</summary>
    internal bool NoShadowReceive;

    /// <summary>Enhanced mode only: this builder's shaded surfaces take <see cref="InteriorLiftParam"/> on
    /// their albedo as emission, the cockpit interior's floor of ambient light. Set on the interior's
    /// builder alone. Set before building: it keys the shader.</summary>
    internal bool InteriorAmbientFloor;

    /// <summary>The lighting tune's tint that bias surfaces built while it is set take under Enhanced.
    /// It is the dome's sky tint or the cloud deck's cloud tint. <c>WorldBuilder</c> sets it around those builds.
    /// Set before building: it keys the shader, the material and the mesh.</summary>
    internal SurfaceTint Tint;

    /// <summary>Polygons this builder draws nothing for, by identity (<see cref="CockpitPlate"/>
    /// on the stereo interior's builder). Each one's surface group is still formed, so every later
    /// group keeps the rank, and so the depth bias, it builds with otherwise. Null omits nothing.
    /// ⚠ Set before building: the meshes are cached.</summary>
    internal IReadOnlySet<GameZPolygon>? OmittedPolygons;

    /// <summary>Names the sky sprites whose opaque texture paints the sky's own colour as a
    /// backdrop: the moon and the star field. Under Enhanced their materials take
    /// <see cref="ColorKeyed"/>'s copy and blend, so only the figure draws. The faithful path keeps
    /// the opaque texture, and <see cref="FollowGraphicsMode"/> swaps between the two. Null keys
    /// nothing. ⚠ Set before building, like <see cref="DepthBiasScale"/>: it decides the material.</summary>
    internal Func<string, bool>? KeyedBackdropTexture;

    /// <summary>The world's conflict ranks (<see cref="ConflictRank"/>), set by the caller before
    /// building. Null, every aircraft, every <c>--node=</c> subtree, any build with no conflict
    /// graph, leaves the cross-node tie-break on the flat node index, which is what those builds
    /// have always used and keeps them byte-identical.</summary>
    internal IReadOnlyDictionary<int, int>? ConflictRanks;

    /// <summary>The second builder a world makes its staged aeroplanes with, which follows a live mode
    /// switch with this one (<see cref="FollowGraphicsMode"/>). Null where the world stages none.</summary>
    internal SceneBuilder? StagedAeroplanes;

    /// <summary>Called with each node a build makes, before its contents. A suite's only view of a
    /// build that throws before it returns its root. Null outside that suite.</summary>
    internal Action<Node3D>? NodeMade;

    /// <summary>The chapter folder as <c>extracted/</c> spells it (<c>C3</c>), under which this
    /// builder's nodes look up model pack replacements (<see cref="HdModels.For"/>). Set before
    /// building. ⚠ A builder with neither this nor <see cref="HdAirframe"/> set draws no replacement.</summary>
    internal string? HdChapter;

    /// <summary>The city's block floor over this world's painted ground (<see cref="CityGround"/>), null for none.
    /// Set before building: a paint's surfaces then carry UV2 and take the floor arm.</summary>
    internal CityGround? Ground;

    /// <summary>The airframe, as its model node (<c>player_bhawk</c>), under which every node of
    /// the next build looks up its replacement. <see cref="PlaneBuilder"/> sets it per build.</summary>
    internal string? HdAirframe;

    /// <summary>Only <see cref="HdAirframe"/>'s own keys reach this builder's nodes, never a bare or chapter
    /// key. The cockpit interior sets it, so a world pack's generic <c>g366.glb</c> leaves every cockpit alone.</summary>
    internal bool HdAirframeKeysOnly;

    /// <summary>The meshes this builder replaces from in place of the model pack's: a plane mod's own
    /// file (<see cref="ModAirframes.MeshesFor"/>). Null reads the pack. Set before building.</summary>
    internal HdModelMeshes? OwnMeshes;

    /// <summary>A model pack's surfaces go through the substitution hook under their own material names, as a plane
    /// mod's always do. An airframe sets it, so its painter reaches them.</summary>
    internal bool PaintsPackSurfaces;

    /// <summary>Nodes that draw their gamez model whatever the model pack offers, the world's
    /// terrain and backdrop (<see cref="WorldBuilder"/>). Asked only for a node the pack has a key
    /// for. Null keeps none.</summary>
    internal Predicate<GameZNode>? KeepsOriginalMesh;

    private const string LightShaderCode = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled;
uniform float range_far = 0.0;    // data unk52; 0 = the data authors no fade
uniform float fade_slope = 0.0;   // data unk56 in 0..1 units
uniform float blink_period = 0.0; // data unk08 under unk04; 0 = steady
#include ""res://shaders/csky_instance_uniforms.gdshaderinc""
// ^ reads csky_light_fade (0 = skydome stars, no range fade) and csky_opacity
//   (OBJECT_OPACITY_STATE); node_bias and csky_fog_on come along unused, which is the
//   price of one shared ordered block and costs nothing per instance.
#include ""res://shaders/csky_time.gdshaderinc""
void vertex() {
    float dist = max(length((MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz), 1.0);
    // A fixed world diameter projected to pixels, clamped: far lights stay visible
    // star-sized dots, near lights stop growing. TUNE: 6 m glow, 3..30 px.
    float px = 6.0 * PROJECTION_MATRIX[1][1] * VIEWPORT_SIZE.y / (2.0 * dist);
    POINT_SIZE = clamp(px, 3.0, 30.0);
    // The original's law where the data authors a fade, and a renderer-only horizon fade where
    // it does not: an unfaded light is one screen pixel there, which the fog and the 16-bit
    // frame buffer swallow, but is a soft sprite with a floor here and would litter the horizon.
    float fade = (range_far > 0.0)
        ? clamp((range_far - dist) * fade_slope, 0.0, 1.0)
        : 1.0 - smoothstep(2400.0, 4000.0, dist);
    // Lit for the first half of each 2x period, dark for the second, off one clock shared by
    // every light, which is what the original's per-light timers do, since they all start
    // together at load and none of them is ever reseeded.
    float lit = (blink_period > 0.0)
        ? 1.0 - step(0.5, fract(csky_time / (2.0 * blink_period)))
        : 1.0;
    COLOR.a = mix(1.0, fade, csky_light_fade) * lit;
}
void fragment() {
    float r = length(POINT_COORD - vec2(0.5)) * 2.0;
    // Soft star-like glow: hot gaussian core, no hard edge.
    float glow = exp(-r * r * 5.0) * smoothstep(1.0, 0.6, r);
    ALBEDO = COLOR.rgb * 1.6; // brightness gain, TUNE
    ALPHA = glow * COLOR.a * csky_opacity;
}";

    // The source UVs are exact 0.0/1.0 at the fold, so this only absorbs float noise.
    private const float UvEpsilon = 1e-6f;

    // An unclamped axis's uv_edge_inset, the default the shader text writes: clamp(x, -1e30, 1 + 1e30) returns x.
    private const float NoEdgeClamp = -1e30f;

    // The within-mesh equal-priority tie-break, reproducing the original's draw order (drawn later
    // = on top): surface rank is the first-occurrence order of the (material, priority) group in
    // the polygon list, so a tile's roads and shoreline blends land over its base grass.
    // ⚠ Keep this and its cap strictly subordinate to one priority level and to the cross-node
    // step, or within-mesh order out-bids a real authored layer.
    private const float SurfaceRankBias = 2e-6f;
    private const int SurfaceRankCap = 5;
    // The no_clutter draw-order offset (GameZPolygon.NoClutter): where two coplanar layers are
    // painted over each other, the flagged one is measured to be the layer that draws on top. It is
    // a second layering axis, not a priority value, decode and evidence in docs/formats/gamez.md.
    // ⚠ Keep this at HALF a level, not the original's whole one. Priority 1 is a genuinely authored
    // value, so a full level would tie a flagged face with a real priority-1 overlay, and the two
    // were measured to resolve every C5 overlap identically.
    private const float NoClutterLayerBias = DepthBiasPerLevel * 0.5f;

    // Metres a shadow decal instance sorts nearer than its node's mesh, above float32 depth rounding.
    private const float DecalSortingOffset = 0.05f;
    // Overlay passes (GameZPolygon.OverlayPasses) draw on the SAME triangles as their base pass
    // and must land in front of it. ⚠ Do not order them by surface rank instead: 97 of the 307
    // overlay-bearing models are already at SurfaceRankCap, where an appended overlay group shares
    // its base's capped rank and z-fights it. A tenth of a level out-ranks the whole rank budget
    // and still sits under NoClutterLayerBias, so a stacked overlay stays below a flagged layer.
    private const float OverlayPassBias = DepthBiasPerLevel * 0.1f;
    // How far from level a blended polygon may tilt and still be ground: cos 53 degrees. C1's plains
    // strips sit at 0.84 or flatter. The sloping zeppelin cable reaches 0.58, and a card behind a
    // strand in the air must not paint over it.
    private const float GroundLayerMinUp = 0.6f;
    // The ceiling on the whole bias AFTER DepthBiasScale has multiplied it. ⚠ Clamp there and not
    // before the scale: 25x (the cockpit interior's) applied to the +-0.05 priority-level clamp
    // reaches 1.25, and a bias of 1 puts the surface exactly on the eye. A quarter of the view
    // distance leaves the authored +-49 range intact at that scale and cannot approach the near
    // plane. No unscaled surface comes near it (49 levels is 0.0098), so scale 1 is untouched.
    private const float MaxScaledBias = 0.25f;
    // Enhanced mode only: how far above 1.0 a surface the original draws as a light source (a glow
    // flare, a street lamp, a flame) writes its colour, so the glow pass has something to bloom.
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

    // ⚠ Format every scale invariantly; a comma decimal separator emits shader text that will not
    // compile. Godot discards EMISSION on an `unshaded` material and the glow pass reads the HDR
    // colour buffer, so these arms reach it by scaling the colour rather than by writing EMISSION.
    private static readonly string EmissiveLiteral =
        EmissiveScale.ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture);

    private static readonly string WaterRoughnessLiteral =
        WaterRoughness.ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture);

    private static readonly string WaterSpecularLiteral =
        WaterSpecular.ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture);

    // ⚠ Keep these process-wide, not per builder. A per-builder memo made every later builder compile
    // a text already live, on the frame path where an AI spawn builds an aircraft (PERF-22). Anything
    // an instance field varies the text by belongs in the key (`DebugClutterFlag`). Each entry holds
    // one shader per graphics mode (ShaderTwins), so a switch recompiles nothing. Main thread only.
    private static readonly Dictionary<int, ModeShader> BiasShaders = new(); // keyed by feature bits
    private static readonly Dictionary<int, ModeShader> BillboardShaders = new(); // cloud sprites, keyed by blend/scissor bits
    private static readonly Dictionary<int, ModeShader> CylindricalShaders = new(); // Y/X-axis facades, keyed by axis/blend/scissor/glow bits
    // Every builder's blended materials by instance id, so OverSlabPriority reaches a plane or an effect
    // built by another builder. An id whose material is gone is dropped on the next change.
    private static readonly HashSet<ulong> Blended = new();

    // Every builder's edge-filled copies by source texture, the mode each was made under beside it.
    private static readonly ConditionalWeakTable<ImageTexture, EdgeFill> EdgeFills = new();
    private static int _overSlabPriority;

    private readonly GameZ _gamez;
    private readonly TextureArchive _textures;
    private readonly bool _fullbright;
    // Original mode, shaded builders only: draw the original's per-vertex sun term instead of the
    // scene lights, the in-flight aircraft's light (docs/org/vertexLighting.md).
    private readonly bool _sunVertexLit;
    private readonly bool _generateCollision;
    private readonly bool _cullBackfaces;
    private readonly Func<string, bool>? _blendTexture;
    private readonly Func<string, bool>? _billboardTexture;
    private readonly Func<string, bool>? _glowTexture;
    private readonly Func<string, ImageTexture?, ImageTexture?>? _textureSubstitute;
    private readonly IReadOnlyDictionary<int, Vector2>? _scrollOverrides;
    // ⚠ Never drop a component of this key. Each one selects a different depth bias, sampler wrap
    // mode or shader variant. One source material legitimately skins surfaces that disagree on each:
    // scroll rate, ClampUv, NoClutter, Lit/Fogged, Pass, and Floor (a paint under CityGround).
    // Dropping one hands a cached material back at the wrong setting.
    // Non-scrolling surfaces all key on (0,0), so the common path's cache behaviour is unchanged.
    private readonly Dictionary<(int Material, int Priority, int Rank, bool NoClutter, bool DoubleSided, float ScrollU, float ScrollV, bool ClampUv, UvClampAxes EdgeClamp, bool Lit, bool Fogged, int Pass, bool ClutterFade, SurfaceTint Tint, bool Floor), Material> _materialCache = new();
    // Every key part is baked into the built surfaces, so a forced build is never handed back for
    // the model referenced normally. The lit force is the deck underside (`WorldBuilder.Add`), the
    // fade ClutterBuilder's 3D decoration. The floor is the placement's (CityGround.FloorKey), so
    // placements of one mesh may floor apart.
    private readonly Dictionary<(int Model, bool Force, bool ForceLit, bool ClutterFade, SurfaceTint Tint, int Floor), ArrayMesh?> _meshCache = new();
    // A model pack replacement as this builder draws it: the shared import's surfaces under this
    // builder's materials. The model index is in the key because its render flags reach the materials.
    private readonly Dictionary<(ArrayMesh Import, int Model, bool Force, bool ForceLit, bool ClutterFade), ArrayMesh> _replacementCache = new();
    // A replacement surface's material when its glTF material names no original texture, keyed by
    // the imported material itself. Every other component picks a shader variant or a bias.
    private readonly Dictionary<(Material? Source, int Rank, bool DoubleSided, bool ClampUv, UvClampAxes EdgeClamp, bool Lit, bool Fogged, bool ClutterFade), Material> _packMaterialCache = new();
    // The ground-layer twin of a blended _materialCache entry, under the same key. It is a twin, not
    // a key component, so no opaque or scissored material is ever split in two.
    private readonly Dictionary<(int Material, int Priority, int Rank, bool NoClutter, bool DoubleSided, float ScrollU, float ScrollV, bool ClampUv, UvClampAxes EdgeClamp, bool Lit, bool Fogged, int Pass, bool ClutterFade, SurfaceTint Tint, bool Floor), Material> _groundLayerCache = new();
    private readonly Dictionary<int, Vector3> _meshPivotCache = new(); // billboard meshes only: local quad center
    // A built mesh's painted shadow decal surfaces, split off it (ShadowDecalTextures).
    private readonly Dictionary<ArrayMesh, ArrayMesh> _decalMeshes = new();
    private readonly Dictionary<ArrayMesh, ArrayMesh> _edgeMeshes = new();
    private readonly List<MeshInstance3D> _edgeInstances = new();
    private readonly List<(MeshInstance3D Near, MeshInstance3D Far)> _farTwins = new();
    private readonly List<MeshInstance3D> _shadowDecals = new();
    private readonly Dictionary<int, ArrayMesh> _lightMeshCache = new();
    private readonly Dictionary<int, List<(string Name, string? Surface, int SurfaceId, List<ConcavePolygonShape3D> Shapes)>> _colliderCache = new();
    private readonly Dictionary<(float Far, float Slope, float Blink), ShaderMaterial> _lightMaterialCache = new();
    // Billboard glow material for a flare sprite quad: always alpha-blended (the soft ramp
    // must never scissor into a hard star cutout), no night dimming (it's a light source).
    private readonly Dictionary<(int Material, bool Fogged, bool ClampUv), Material> _glowMaterialCache = new();
    // Cylindrical (Y- or X-axis) billboard material. Unlike glow flares it respects the texture's
    // own alpha classification (trees and cables are hard cutouts, fire and flame are soft) and it
    // dims with the world SUNLIGHT unless the texture is itself a light source, the caller's
    // glowTexture predicate, the same delegate the spherical path uses, so one rule governs every
    // light-vs-scenery billboard in the renderer.
    private readonly Dictionary<(int Material, int Axis, bool Lit, bool Fogged, bool ClampUv), Material> _cylindricalMaterialCache = new();
    // One keyed copy per KeyedBackdropTexture texture, shared by every material that samples it.
    private readonly Dictionary<string, ImageTexture> _keyedBackdrops = new(StringComparer.OrdinalIgnoreCase);
    // Every material KeyedBackdropTexture names, with its look under both modes (FollowGraphicsMode).
    private readonly List<KeyedSwap> _keyedSwaps = new();

    // One edge-filled copy per soft-alpha world texture (EdgeFilled), and every material that draws
    // one under Enhanced with the archive's texture it draws under Original.
    private readonly Dictionary<string, ImageTexture> _edgeFilled = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(ShaderMaterial Material, ImageTexture Plain, ImageTexture Filled)> _edgeFilledSwaps = new();

    // Every placed cloud's billboard, drawn from the rendered pool under Enhanced (DrawPool).
    private readonly List<PooledSwap> _pooledSwaps = new();
    // Every textured material this builder made, paired with the texture name it resolved
    // from, the registry a live repaint needs (the viewer's livery lab re-runs the paint
    // and swaps each material's albedo in place, instead of rebuilding the whole aircraft
    // for every slider pixel). Only shader materials carrying an `albedo_tex` are listed.
    private readonly List<(ShaderMaterial Material, string TextureName)> _texturedMaterials = new();

    // An airframe's own surfaces the livery reached, with the material name and base texture Repaint paints again.
    private readonly Dictionary<ShaderMaterial, (string Name, ImageTexture? Albedo)> _ownPainted = new();

    // The file's material of each name it drew with, whatever this builder drew in its place.
    private readonly Dictionary<string, BaseMaterial3D> _fileMaterials = new(StringComparer.OrdinalIgnoreCase);
    // A built world material against the verdict its shader was generated for. The verdict is a
    // shader variant rather than a parameter, so by the time a surface is committed it is reachable
    // nowhere else. The material cache also hands one object back for every surface sharing it.
    private readonly Dictionary<Material, TransparencyClass> _materialAlpha = new();
    // The instance ids of the bias materials built under XrPreciseInterior, which carry its placement.
    private readonly HashSet<ulong> _interiorPlaced = new();
    // A fullbright builder's committed surface arrays, per built mesh in surface order. Reading a
    // surface back from Godot copies it off the GPU and waits for the render thread.
    private readonly Dictionary<ArrayMesh, List<Godot.Collections.Array>> _builtArrays = new();
    // The first gamez material skinned with each texture, by name without extension or case. Built
    // on the first replacement surface that asks.
    private Dictionary<string, int>? _materialByTexture;
    // Whether the subtree being built is solid by its collisionSkip, colliders or not (BuildSubtree).
    private bool _solid = true;
    // The 3D Scenery word's ground distances (ReadGroundRanges), -1 until read.
    private float _edgeMetres = -1f, _farMetres = -1f;

    /// <param name="fullbright">Render unshaded, like the original's world pass: texture × baked
    /// vertex colour, ignoring scene lights.</param>
    /// <param name="blendTexture">True to alpha-BLEND a texture instead of the default 1-bit
    /// alpha-SCISSOR cutout. Only consulted for textures that carry alpha.</param>
    /// <param name="billboardTexture">True to render a texture's meshes as camera-facing sprites,
    /// recentred on their own quad centre. ⚠ Never the cloudlayer deck, which must stay flat.</param>
    public SceneBuilder(GameZ gamez, TextureArchive textures, bool fullbright = false,
        bool generateCollision = false, Func<string, bool>? blendTexture = null,
        Func<string, bool>? billboardTexture = null, bool cullBackfaces = false,
        Func<string, bool>? glowTexture = null,
        Func<string, ImageTexture?, ImageTexture?>? textureSubstitute = null,
        IReadOnlyDictionary<int, Vector2>? scrollOverrides = null, bool sunVertexLit = false)
    {
        _textureSubstitute = textureSubstitute;
        _scrollOverrides = scrollOverrides;
        _gamez = gamez;
        _textures = textures;
        _fullbright = fullbright;
        _sunVertexLit = sunVertexLit && !fullbright;
        _generateCollision = generateCollision;
        _blendTexture = blendTexture;
        _billboardTexture = billboardTexture;
        _cullBackfaces = cullBackfaces;
        _glowTexture = glowTexture;
    }

    /// <summary>How the original engine spins one model toward the camera: not at all, fully
    /// (a light-source glow), or about one fixed axis (an upright tree card, a flame on a
    /// horizontal pipe). This is the gamez model's OWN classification, not a guess of ours.</summary>
    public enum BillboardKind { None, Spherical, CylindricalY, CylindricalX }

    /// <summary>What a drawn thing does with its texture's alpha, split by what draws it. A world
    /// surface and a clutter card at the same verdict still take different shaders and different
    /// depth modes. An isolation capture therefore has to name the two separately.</summary>
    [Flags]
    public enum TransparencyClass
    {
        None = 0,
        BlendSurface = 1,
        ScissorSurface = 2,
        BlendCard = 4,
        ScissorCard = 8,
    }

    /// <summary>Which lighting-tune tint a built surface takes under Enhanced (<see cref="Tint"/>). The
    /// dome takes <c>csky_tune_sky_tint</c> and the deck <c>csky_tune_cloud_tint</c>. A dome under a weather
    /// kind's deck is <see cref="SkyDecked"/>, which also takes <see cref="DeckSkyLines"/> in both graphics modes.</summary>
    public enum SurfaceTint { None, Sky, Cloud, SkyDecked }

    // The rendering-side spelling of ClassifyBillboard's two cylindrical cases: the mesh
    // spins about one fixed world axis to face the camera on the other two, so a tree card or
    // a flame stays upright instead of tipping over like a light glow. Kept as its own enum
    // because it also keys the shader/material caches below. None on a legacy extraction: there
    // is no per-axis fallback, so those meshes render static.
    private enum CylAxis { None, Y, X }

    public int MeshInstanceCount { get; private set; }

    /// <summary>Meshes this builder drew from the model pack instead of the gamez model: mesh
    /// instances, plus each <see cref="SharedMesh"/> request a replacement answered.</summary>
    public int ReplacedMeshCount { get; private set; }

    /// <summary>Mesh instances built with shadow casting off by <see cref="CastsNoShadow"/>, the
    /// ground the baked terrain shadow casts from (<c>Effects.TerrainShadow</c>).</summary>
    public List<MeshInstance3D> ShadowlessMeshes { get; } = new();

    /// <summary>The rest of the built solid mesh instances (no sky, deck or billboard), which the vegetation's
    /// ground normals read with <see cref="ShadowlessMeshes"/> (<c>Effects.TerrainShadow</c>).</summary>
    public List<MeshInstance3D> CastingMeshes { get; } = new();

    /// <summary>Gets whether the shadow decals (<see cref="ShadowDecalTextures"/>) are hidden; a decal built later takes it.</summary>
    public bool ShadowDecalsHidden { get; private set; }

    /// <summary>Whether this builder has drawn any placed cloud sprite, in either mode. A pooled swap is
    /// made only for a texture the builder's billboard predicate passes, which the world's builder sets
    /// to <c>WorldBuilder.IsCloudSpriteTexture</c>. ⚠ Read it on the world's builder only; another
    /// builder's predicate may pass other sprites.</summary>
    public bool PlacesClouds => _pooledSwaps.Count > 0;

    public int ColliderCount { get; private set; }

    /// <summary>Mesh instances this builder moved onto a <see cref="ZoneGate"/> layer, indexed by
    /// gamez <c>zone_id</c> (slots 1…<see cref="ZoneGate.MaxZoneId"/>; slot 0 is always 0,
    /// <c>zone_id</c> 0 and −1 are ungated). Zero everywhere for a build that passed
    /// <c>zoneGate: false</c>, which is the aircraft, the deck and the dome.
    /// ⚠ Keep this census. A gate that silently stopped stamping and a chapter that authors no
    /// zoned content render identically, and only this count tells them apart.</summary>
    public int[] ZoneGatedMeshes { get; } = new int[ZoneGate.MaxZoneId + 1];

    /// <summary>Models built from an authored <c>lighting: false</c> / <c>fog: false</c> flag,
    /// the one-line evidence that a chapter's self-lit and unfogged geometry was actually read
    /// (a night chapter reporting zero means the flags are not reaching the materials).</summary>
    public int UnlitModelCount { get; private set; }
    public int UnfoggedModelCount { get; private set; }

    /// <summary>Models built with a non-zero UV scroll rate, from either source (the model's own
    /// <c>texture_scroll</c> or the boot script). Logged per world build: it is the one-line
    /// evidence that a chapter animates exactly the surfaces the data says and no others.</summary>
    public int ScrollingModelCount { get; private set; }

    /// <summary>Surfaces built from a polygon's overlay passes (<c>materials[1..]</c>), and the
    /// overlay polygons declined because their mesh renders as a camera-facing sprite or a
    /// cylindrical facade, whose materials carry no depth bias to order a pass with. Logged per
    /// world build: the one-line evidence that the second pass reached the mesh, and the tripwire
    /// if the declined count ever stops being zero.</summary>
    public int OverlayPassSurfaceCount { get; private set; }

    public int OverlayPassDeclinedCount { get; private set; }

    /// <summary>World surfaces committed per transparency class, the census an isolation capture
    /// (<see cref="HiddenAlpha"/>) is read against. Counts SURFACES, not materials: one cached
    /// material skins as many surfaces as the world has groups for it.</summary>
    public int BlendSurfaceCount { get; private set; }

    /// <inheritdoc cref="BlendSurfaceCount"/>
    public int ScissorSurfaceCount { get; private set; }

    /// <summary>The blended world surfaces drawn as the ground layer (<see cref="GroundLayerRenderPriority"/>),
    /// a subset of <see cref="BlendSurfaceCount"/>, counted the same way.</summary>
    public int GroundLayerSurfaceCount { get; private set; }

    /// <summary>Polygons dropped because their material names a texture the retail data lacks and
    /// the original draws nothing for (<see cref="TextureArchive.IsAbsentAndUndrawn"/>). Expected
    /// 2 for a C3 world build (the skydome's two cloud cards) and 0 everywhere else, which is what
    /// makes this the tripwire if the rule ever starts eating a chapter that ships the texture.</summary>
    public int UndrawnPolygonCount { get; private set; }

    /// <summary>Polygons this builder left out because the caller named them in
    /// <see cref="OmittedPolygons"/>. Zero on every build that names none.</summary>
    public int OmittedPolygonCount { get; private set; }

    /// <summary>Polygons this builder built that carry the <c>no_clutter</c> flag (raw bit
    /// <c>0x800</c>), and those that do not. Counted per BUILT MODEL, not per placement: a model
    /// instanced a hundred times is one mesh build and counts once, which is the granularity the
    /// flag itself has. Logged by <c>WorldSession</c> under <see cref="DebugClutterFlag"/>, so a
    /// screenshot of the view carries the census that explains it.</summary>
    public int FlaggedPolygonCount { get; private set; }

    public int ClearPolygonCount { get; private set; }

    /// <summary>Collision faces built one-sided against two-sided, per surface class, counted per
    /// BUILT MESH the way <see cref="FlaggedPolygonCount"/> is. One-sided is the polygon clearing
    /// <c>SHOW_BACKFACE</c>, which the original's ray test culls from behind.
    /// ⚠ Keep this census. A chapter reading zero one-sided faces is indistinguishable from the
    /// old blanket two-sided flag, and only this count tells them apart.</summary>
    public SortedDictionary<string, (int OneSided, int TwoSided)> CollisionSidedness { get; } = new();

    /// <summary>Collidable back-to-back pairs: one quad authored twice over the same vertices in
    /// opposite winding (docs/formats/gotchas.md). Both halves stay solid once sidedness is
    /// honoured, each from its own front, so a pair loses nothing.</summary>
    public int CollisionBackToBackPairs { get; private set; }

    /// <summary>The textured materials built here, each with its source texture name, so a
    /// caller can re-resolve and swap them without a rebuild. See <see cref="Repaint"/>.</summary>
    public IReadOnlyList<(ShaderMaterial Material, string TextureName)> TexturedMaterials => _texturedMaterials;

    /// <summary>The shader condition that the drawing camera is a spyglass disc's, which shows the flat
    /// sea: it carries <see cref="CullLayers.FlatSeaLayer"/> and not the sun's layer. Read in
    /// both stages: the ocean's grid collapses on it and the sheet's hide steps back. The vegetation
    /// cards and clumps keep no cell for a near model on it (<c>ClutterBuilder.ModelShare</c>). ⚠ Keep the sun's
    /// bit; a pass reporting every layer (a fresh camera, a shadow pass) would read as the disc. ⚠ Keep
    /// it a property: a field runs this type's engine statics, which the unit-test host cannot build.</summary>
    internal static string FlatSeaEye => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"((CAMERA_VISIBLE_LAYERS & {CullLayers.FlatSeaLayer | CullLayers.SunLayer}u) == {CullLayers.FlatSeaLayer}u)");

    /// <summary>The generated ground's swash, after the tint: each breaker climbs the shore's slope
    /// (<c>csky_ocean_swash_climb</c>). It fades out on a face steeper than a shore, so none runs up a quay's wall or a
    /// ship's side. ⚠ Keep the footprint outside the branch: it reads screen derivatives.</summary>
    internal static string GroundSwashLines => $$"""
            float swash_fp = max(max(fwidth(v_ocean_pos.x), fwidth(v_ocean_pos.z)), 0.001);
            if (csky_ocean_on > 0.5 && !{{FlatSeaEye}}) {
                float swash_up = smoothstep(0.35, 0.6, abs((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).y));
                ALBEDO = mix(ALBEDO, csky_ocean_swash_climb(v_ocean_pos, ALBEDO, swash_fp), swash_up);
            }
        """;

    /// <summary>Gets or sets the render priority a blended surface otherwise at 0 draws at. It is 0, or past
    /// the volumetric slab while one draws (<c>Session.World.VolumetricClouds</c>). The slab reads opaque depth
    /// alone, so drawn later it paints its cloud over a blended surface in front of it. A cutout writes
    /// its depth ahead of the slab and stays.</summary>
    internal static int OverSlabPriority
    {
        get => _overSlabPriority;
        set
        {
            int was = _overSlabPriority;
            _overSlabPriority = value;
            lock (Blended)
            {
                Blended.RemoveWhere(id => GodotObject.InstanceFromId(id) is not Material);
                foreach (ulong id in Blended)
                    FollowSlab((Material)GodotObject.InstanceFromId(id)!, was);
            }
        }
    }

    /// <summary>Whether a struck collider's node accepts a crater, the original's
    /// <c>CAN_MODIFY</c> gate read off <see cref="CanModifyMeta"/>.</summary>
    public static bool CanModify(Node? collider) => collider != null && collider.HasMeta(CanModifyMeta);

    /// <summary>The mesh a plane's hulls and a shootable round's box read from <paramref name="instance"/>.
    /// It is the gamez model a replacement draws over, else the drawn mesh. ⚠ Never read a hull or hit box off <c>Mesh</c>; a pack would reshape it.</summary>
    public static Mesh? GameplayMesh(MeshInstance3D instance) =>
        instance.HasMeta(GamezMeshMeta) ? instance.GetMeta(GamezMeshMeta).As<Mesh>() : instance.Mesh;

    /// <summary>The local box a site, a zone, a range gate or an effect measures
    /// <paramref name="instance"/> by: its gamez model's under a replacement, else its own.</summary>
    public static Aabb GameplayAabb(VisualInstance3D instance) =>
        instance.HasMeta(GamezMeshMeta) && instance.GetMeta(GamezMeshMeta).As<Mesh>() is { } gamez
            ? gamez.GetAabb() : instance.GetAabb();

    /// <summary>The one billboard rule, read straight from the gamez model: is this a flat card the
    /// engine turns toward the camera? Every caller goes through this. Null when the extraction
    /// carries no <c>ModelType</c> (a legacy tree) and means "apply your own fallback", which the
    /// callers do differently because they encode different intents.
    /// ⚠ Gate on <c>ModelType=="Facade"</c>, never on <c>FacadeMode</c> alone. A Default-typed
    /// model can carry a stale <c>FacadeMode</c>, and every 3D city block in C2/C5 does.</summary>
    public static BillboardKind? ClassifyBillboard(GameZMesh mesh)
    {
        if (mesh.ModelType == null)
            return null; // legacy extraction, caller falls back
        if (mesh.ModelType != "Facade")
            return BillboardKind.None;
        return mesh.FacadeMode switch
        {
            "SphericalY" => BillboardKind.Spherical,
            "CylindricalY" => BillboardKind.CylindricalY,
            "CylindricalX" => BillboardKind.CylindricalX,
            _ => BillboardKind.None,
        };
    }

    /// <summary>Which UV axes of this surface stay inside the unit square, i.e. map the texture once
    /// on that axis and never tile it, which is what makes a CLAMPed edge safe for it. The hairline
    /// seam this fixes and the mirrored UV triangle wave behind it: docs/formats/gotchas.md.
    /// ⚠ Never clamp blanketly; 54% of this install's surfaces genuinely tile.
    /// ⚠ Keep the test per axis. A surface can tile one axis and map the other exactly once, and a
    /// both-axes test leaves the fitting axis wrapping and bleeding its opposite edge in.</summary>
    public static UvClampAxes UvAxesWithinUnitSquare(List<GameZPolygon> polys, int pass)
    {
        bool any = false, uFits = true, vFits = true;
        foreach (var poly in polys)
        {
            if (PassUvs(poly, pass) is not { } uvs)
                continue;
            foreach (var uv in uvs)
            {
                any = true;
                if (!NarrowUnitAxes(uv, ref uFits, ref vFits))
                    return UvClampAxes.None;
            }
        }
        // No UVs at all ⇒ nothing to clamp; keep the surface on the repeating path.
        return !any ? UvClampAxes.None
            : (uFits ? UvClampAxes.U : UvClampAxes.None) | (vFits ? UvClampAxes.V : UvClampAxes.None);
    }

    /// <summary>The same rule over one surface's own UV array, a model pack replacement's. Null or
    /// empty reads as no UVs. ⚠ Never decide a replacement surface from its node's gamez polygons;
    /// the two UV layouts share nothing.</summary>
    public static UvClampAxes UvAxesWithinUnitSquare(IReadOnlyList<Vector2>? uvs)
    {
        if (uvs == null || uvs.Count == 0)
            return UvClampAxes.None;
        bool uFits = true, vFits = true;
        foreach (var uv in uvs)
        {
            if (!NarrowUnitAxes(uv, ref uFits, ref vFits))
                return UvClampAxes.None;
        }
        return (uFits ? UvClampAxes.U : UvClampAxes.None) | (vFits ? UvClampAxes.V : UvClampAxes.None);
    }

    /// <summary>Builds the subtree rooted at <paramref name="node"/>; null if skipped entirely.
    /// ⚠ <paramref name="zoneGate"/> is per node: the data puts parents and children on different
    /// zones. The rest are inherited by every descendant: <paramref name="collisionSkip"/> renders a
    /// subtree but exempts it from collision, <paramref name="applyActive"/> starts each node at its
    /// own <c>flags.active</c>, and <paramref name="forceLit"/> applies <c>csky_world_light</c>
    /// whatever the authored <c>lighting</c> flag says, which is the deck's exception.</summary>
    public Node3D? BuildSubtree(GameZNode node, Predicate<GameZNode>? skip = null,
        Predicate<GameZNode>? collisionSkip = null, bool forceDoubleSided = false,
        bool forceLit = false, bool zoneGate = false, bool applyActive = false) =>
        BuildSubtree(node, skip, collisionSkip, _generateCollision, forceDoubleSided, forceLit,
            zoneGate, applyActive);

    /// <summary>Gives each profiled opaque painted-coast material its blend by world distance off the
    /// waterline (<see cref="CoastRampMetres"/>), and each <see cref="IsFadedStrip"/> one its fade along its
    /// own UV. The <paramref name="profiles"/> are the ones the ocean mask read against the chapter's base
    /// sheet, so the coast and the waves place one crossing. Any other strip keeps its alpha. Every profiled
    /// coast takes the swash (<see cref="TakesSwash"/>).</summary>
    public void FadeCoasts(IReadOnlyDictionary<string, CoastProfile> profiles)
    {
        foreach (var (material, texture) in _texturedMaterials)
        {
            if (AlphaOf(material) == TransparencyClass.None && profiles.ContainsKey(System.IO.Path.GetFileNameWithoutExtension(texture)))
                material.SetShaderParameter("coast_reach", CoastRampMetres);
            else if (IsFadedStrip(texture) && FadeFor(texture, profiles) is { } fade)
                material.SetShaderParameter("coast_fade", fade);
            if (TakesSwash(texture, profiles))
                material.SetShaderParameter("coast_swash", 1f);
        }
    }

    /// <summary>Whether <paramref name="material"/> is a placed cloud sprite's, the one test the
    /// volumetric clouds (<c>Session/World/VolumetricClouds.cs</c>) hide the sprites by.</summary>
    public bool IsPlacedCloudMaterial(Material material)
    {
        foreach (var swap in _pooledSwaps)
        {
            if (swap.Material == material)
                return true;
        }
        return false;
    }

    /// <summary>Re-resolves every textured material through the current substitution hook and
    /// writes the result back into the live material. Used by the viewer's livery lab: the
    /// substitute closure reads a mutable painter, so changing the scheme and calling this
    /// repaints the built aircraft in place.</summary>
    public void Repaint()
    {
        foreach (var (mat, texName) in _texturedMaterials)
            if (Resolve(texName) is { } tex)
                mat.SetShaderParameter("albedo_tex", tex);
        foreach (var (mat, (name, albedo)) in _ownPainted)
            if (_textureSubstitute!(name, albedo) is { } tex)
                mat.SetShaderParameter("albedo_tex", tex);
    }

    /// <summary>The transparency verdict a world material was generated for. The verdict is a
    /// shader variant rather than a parameter, so this registry is the only way back to it. A
    /// material this builder did not make reads as <see cref="TransparencyClass.None"/>.</summary>
    public TransparencyClass AlphaOf(Material? material) =>
        material != null && _materialAlpha.TryGetValue(material, out var known)
            ? known : TransparencyClass.None;

    /// <summary>Whether this builder made <paramref name="material"/> in the stereo interior's placement
    /// (<see cref="XrPreciseInterior"/>), as every bias material it builds there is. A camera-facing card
    /// is not, nor a material another builder made.</summary>
    public bool PlacesInInterior(Material? material) =>
        material != null && _interiorPlaced.Contains(material.GetInstanceId());

    /// <summary>This builder's material for a surface of our own glTF model, fogged as a pack's
    /// surface and <paramref name="lit"/> as one, with <paramref name="tex"/> as its picture. The mesh takes the original's winding
    /// (<see cref="HdModelMeshes.Reversed"/>).</summary>
    public Material OwnModelMaterial(BaseMaterial3D? source, ImageTexture? tex = null, bool lit = true) =>
        PackMaterial(source, tex, 0, doubleSided: false, clampUv: tex != null, UvClampAxes.None, lit, fogged: true, clutterFade: false);

    /// <summary>Applies the 3D Scenery word's ground distances (<see cref="BiomeProfile.GroundEdgeTune"/>) to every tile
    /// built so far. They say where its edge overlays stop and where its far version takes over.</summary>
    public void FollowGroundRanges()
    {
        float edge = _edgeMetres, far = _farMetres;
        _edgeMetres = _farMetres = -1f;
        ReadGroundRanges();
        if (_edgeMetres != edge)
        {
            _edgeInstances.RemoveAll(e => !GodotObject.IsInstanceValid(e));
            foreach (var edges in _edgeInstances)
                ApplyEdgeRange(edges);
        }
        if (_farMetres != far)
        {
            _farTwins.RemoveAll(t => !GodotObject.IsInstanceValid(t.Near) || !GodotObject.IsInstanceValid(t.Far));
            foreach (var (near, twin) in _farTwins)
                ApplyFarRange(near, twin);
        }
    }

    /// <summary>The one biased albedo fetch every mip-mapped arm emits, defined in
    /// <c>csky_mip_bias.gdshaderinc</c> beside the global it reads.
    /// ⚠ Never emit a bare <c>texture(albedo_tex, ...)</c> anywhere. The original applies the
    /// chapter's bias as one device render state. An arm sampling unbiased draws that chapter at a
    /// mip level the original never chose (docs/org/textures.md).</summary>
    internal static string SampleAlbedo(string uv) => $"csky_sample_albedo(albedo_tex, {uv})";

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

    /// <summary>The <c>light()</c> of an Enhanced arm the baked terrain shadow reaches. It is Godot's
    /// own diffuse and specular from <c>csky_terrain_shadow.gdshaderinc</c>, the directional light
    /// scaled by <paramref name="sun"/>. That is the arm's expression for the bake's share at its
    /// fragment. <paramref name="specular"/> is the arm's SPECULAR, which <c>light()</c> cannot
    /// read. The cloud lab's tint is read at the world position <paramref name="tintAt"/>; null takes none.</summary>
    internal static string TerrainShadowLight(string sun, float specular, string? tintAt) => $@"
void light() {{
    vec3 csky_diffuse, csky_specular;
    csky_terrain_light(LIGHT_IS_DIRECTIONAL ? {sun} : 1.0, NORMAL, LIGHT, VIEW, LIGHT_COLOR, ATTENUATION, ROUGHNESS,
        {(0.16f * specular * specular).ToString("0.0####", System.Globalization.CultureInfo.InvariantCulture)}, SPECULAR_AMOUNT, csky_diffuse, csky_specular);
    DIFFUSE_LIGHT += csky_diffuse{(tintAt == null ? "" : $" + (LIGHT_IS_DIRECTIONAL ? csky_cloud_tint({tintAt}) : vec3(0.0))")};
    SPECULAR_LIGHT += csky_specular;
}}";

    internal static bool UvsWithinUnitSquare(List<GameZPolygon> polys, int pass) =>
        UvAxesWithinUnitSquare(polys, pass) == UvClampAxes.Both;

    // Drops each axis `uv` leaves the unit square on; false once neither fits.
    internal static bool NarrowUnitAxes(Vector2 uv, ref bool uFits, ref bool vFits)
    {
        if (uv.X < -UvEpsilon || uv.X > 1f + UvEpsilon)
            uFits = false;
        if (uv.Y < -UvEpsilon || uv.Y > 1f + UvEpsilon)
            vFits = false;
        return uFits || vFits;
    }

    /// <summary>The sampler clamp and the shader edge clamp one surface takes from its unit axes. A
    /// surface inside the unit square never needs the sampler to wrap, which is what draws the
    /// hairline seams. Where only one axis fits, the sampler keeps repeating for the other and the
    /// fitting axis is clamped in the shader. A scrolling axis keeps repeating, since its UVs run
    /// past 1 and wrap back round.</summary>
    internal static (bool ClampUv, UvClampAxes EdgeClamp) ClampFor(UvClampAxes unitAxes, Vector2 scroll)
    {
        if (scroll == Vector2.Zero && unitAxes == UvClampAxes.Both)
            return (true, UvClampAxes.None);
        var edgeClamp = UvClampAxes.None;
        if (unitAxes.HasFlag(UvClampAxes.U) && scroll.X == 0)
            edgeClamp |= UvClampAxes.U;
        if (unitAxes.HasFlag(UvClampAxes.V) && scroll.Y == 0)
            edgeClamp |= UvClampAxes.V;
        return (false, edgeClamp);
    }

    /// <summary>The surface class one texture name names, <c>"water"</c>, <c>"buildings"</c>, or
    /// null for the untagged default. The collision buckets are built from this
    /// (<see cref="CollidersForMesh"/>), and <c>MapEdgeExtender</c>'s <c>--dump-tilegrid</c> census
    /// reports it for every tile candidate it rejected: what the dropped geometry IS, not how big
    /// it was, is what says whether the continuation owed it a copy.</summary>
    internal static string? ClassifySurface(string? texture)
    {
        if (string.IsNullOrEmpty(texture))
            return null;
        var t = texture.ToLowerInvariant();
        // 'bldgshadow'/'bld_shadow' are baked ground shadow decals, not building geometry.
        if (t.Contains("shadow"))
            return Starts(t, "water") || t.Contains("splash") ? "water" : null;
        if (Starts(t, "water") || Starts(t, "wtr") || Starts(t, "srf")
            || t.Contains("wakefront") || t.Contains("watersquirt"))
            return "water";
        // 'empire'/'chrysler' are the C2/C5 film-set skyscraper walls (empire1, chrysler1/2,
        // the only 3 matching textures install-wide, measured before widening the classifier).
        if (t.Contains("build") || Starts(t, "hangar") || Starts(t, "bld")
            || t.Contains("cblock") || t.Contains("warehouse") || t.Contains("roof")
            || t.Contains("filmblock") || Starts(t, "empire") || Starts(t, "chrysler"))
            return "buildings";
        return null;

        // Ordinal: the culture compare goes through ICU, which cost the world and clutter builds ~0.1 s each.
        static bool Starts(string t, string prefix) => t.StartsWith(prefix, StringComparison.Ordinal);
    }

    /// <summary>Whether a water texture is the open-sea base sheet the Enhanced wave ocean
    /// (<c>Effects.Ocean</c>) replaces. A coastline blend, surf ring or wake drawn over it is not.
    /// ⚠ Match C1's <c>water1</c> exactly: its <c>water1_trans1/2</c> coast tiles are opaque land.</summary>
    internal static bool IsOceanBaseTexture(string texName)
    {
        if (texName.StartsWith("wtr", StringComparison.OrdinalIgnoreCase))
            return true;
        int dot = texName.IndexOf('.');
        var stem = dot < 0 ? texName.AsSpan() : texName.AsSpan(0, dot);
        return stem.Equals("water1", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a water texture is the authored surf ring along a coast (C1B's
    /// <c>srf0001</c>..<c>srf0016</c> cycle, C2's <c>srf0001</c>). Its U runs from the land edge
    /// to its seaward edge.</summary>
    internal static bool IsSurfTexture(string texName) =>
        texName.StartsWith("srf", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a texture is a flat painted coast that gives way to the waves. The ocean mask
    /// splits these at their waterline (<see cref="TextureArchive.PaintedCoasts"/>,
    /// <see cref="TextureArchive.IsPaintedSeaTile"/>); <see cref="TextureArchive.IsPaintedShallows"/> joins
    /// them. Land or water as <see cref="ClassifySurface"/> calls it.</summary>
    internal static bool IsPaintedCoastTexture(string texName) =>
        TextureArchive.IsPaintedSeaTile(texName) || TextureArchive.IsPaintedShallows(texName)
        || TextureArchive.PaintedCoasts.Contains(System.IO.Path.GetFileNameWithoutExtension(texName), StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a painted alpha strip's alpha also fades. C2's <c>beach1</c> fades past its crossing,
    /// thinning the grey band its water side lays over the waves; C3's painted shallows fade whole. The
    /// author's picks from montages; the other strips and the rock overlay keep their authored alpha.</summary>
    internal static bool IsFadedStrip(string texName) =>
        System.IO.Path.GetFileNameWithoutExtension(texName).Equals("beach1", StringComparison.OrdinalIgnoreCase)
        || TextureArchive.IsPaintedShallows(texName);

    /// <summary>Whether a painted coast's land side takes the breakers' swash: every coast the mask profiled,
    /// so its waterline is coastline. The painted shallows and the sea tiles are sea, and take none.</summary>
    internal static bool TakesSwash(string texName, IReadOnlyDictionary<string, CoastProfile> profiles) =>
        !TextureArchive.IsPaintedShallows(texName) && profiles.ContainsKey(System.IO.Path.GetFileNameWithoutExtension(texName));

    /// <summary>The <c>coast_fade</c> a profile gives a painted coast: axis, water end, crossing, then
    /// <see cref="CoastFadeShare"/> of the stretch from the crossing to the water end.</summary>
    internal static Vector4 CoastFade(CoastProfile p) =>
        new(p.AlongV ? 1f : 0f, p.WaterAtOne ? 1f : 0f, p.Crossing, CoastFadeShare * (p.WaterAtOne ? 1f - p.Crossing : p.Crossing));

    /// <summary>The <c>coast_fade</c> a painted coast texture takes, or null for none. A profiled coast takes
    /// its profile's; painted shallows one crossing at <see cref="ShallowsCrossing"/>, keeping nothing.</summary>
    internal static Vector4? FadeFor(string texName, IReadOnlyDictionary<string, CoastProfile> profiles) =>
        TextureArchive.IsPaintedShallows(texName) ? new Vector4(0f, 0f, ShallowsCrossing, 1f)
        : profiles.TryGetValue(System.IO.Path.GetFileNameWithoutExtension(texName), out var p) ? CoastFade(p) : null;

    /// <summary>A copy of <paramref name="tex"/> whose alpha is the distance from its corner texel's
    /// colour. The backdrop goes to 0, a painted halo to a partial value, the figure to 1. An
    /// opaque sky sprite paints its backdrop in the sky's colour. Keying it lets the sky show up to
    /// the halo, with no quad edge.</summary>
    internal static ImageTexture ColorKeyed(ImageTexture tex)
    {
        var img = TextureUpload.ReadBack(tex);
        img.ClearMipmaps();
        img.Convert(Image.Format.Rgba8);
        var bg = img.GetPixel(0, 0);
        const float ramp = 0.25f; // channels this far from the background are fully opaque
        for (int y = 0; y < img.GetHeight(); y++)
            for (int x = 0; x < img.GetWidth(); x++)
            {
                var c = img.GetPixel(x, y);
                float d = Mathf.Max(Mathf.Abs(c.R - bg.R),
                    Mathf.Max(Mathf.Abs(c.G - bg.G), Mathf.Abs(c.B - bg.B)));
                c.A = Mathf.Clamp(d / ramp, 0f, 1f);
                img.SetPixel(x, y, c);
            }
        img.GenerateMipmaps();
        return TextureUpload.Create(img);
    }

    // The one edge-filled copy of tex every builder shares, made again when the mode its alpha depth
    // follows has moved since. Under an HD pack each is an HD readback, a bleed and a mip chain, which
    // each plane build paid again.
    internal static ImageTexture SharedEdgeFilled(ImageTexture tex)
    {
        bool enhanced = GraphicsMode.Enhanced;
        if (EdgeFills.TryGetValue(tex, out var kept) && kept.Enhanced == enhanced)
            return kept.Texture;
        var made = EdgeFilled(tex);
        EdgeFills.AddOrUpdate(tex, new EdgeFill(made, enhanced));
        return made;
    }

    /// <summary>A copy of soft-alpha <paramref name="tex"/> whose clear texels take its solid texels' mean
    /// colour, with a mip chain built from that. Their black darkens a soft edge in every smaller level.</summary>
    internal static ImageTexture EdgeFilled(ImageTexture tex)
    {
        var img = TextureUpload.ReadBack(tex);
        img.ClearMipmaps();
        img.Convert(Image.Format.Rgba8);
        CanopyClumps.Bleed(img);
        img.GenerateMipmaps();
        return TextureUpload.Create(img);
    }

    /// <summary>The built <see cref="ArrayMesh"/> for one gamez model index, from this builder's
    /// cache with its materials, for <see cref="ClutterBuilder"/>'s 3D-decoration MultiMesh. The
    /// transform, <c>node_bias</c> and collider are the caller's.
    /// The override flags share <see cref="BuildSubtree"/>'s cache; <paramref name="clutterFade"/>
    /// selects the bias shader's per-instance fade variant over the MultiMesh custom data. Given the
    /// <paramref name="node"/> carrying the model, a model pack replacement answers instead.</summary>
    internal ArrayMesh? SharedMesh(int meshIndex, bool forceDoubleSided = false, bool forceLit = false,
        bool clutterFade = false, GameZNode? node = null)
    {
        if (meshIndex < 0 || meshIndex >= _gamez.Meshes.Count)
            return null;
        if (node != null && Replacement(node, meshIndex, forceDoubleSided, forceLit, clutterFade) is { } replacement)
        {
            ReplacedMeshCount++;
            return replacement;
        }
        return GetMesh(meshIndex, forceDoubleSided, forceLit, clutterFade);
    }

    /// <summary>An untextured quad-frame mesh carrying the SAME fog-pipelined material a
    /// <c>Colored</c> polygon with no material entry gets, for <see cref="WorldBuilder"/>'s
    /// below-band-ceiling extension: that geometry is nowhere in the gamez mesh table, so it cannot
    /// go through <see cref="BuildSubtree"/> or <see cref="SharedMesh"/>. Always double-sided and
    /// built <c>lit: false</c>, because every quad sits past its chapter's authored fog far, where
    /// the mix result is <c>csky_fog_color</c> whatever <c>ALBEDO</c> is.</summary>
    internal ArrayMesh BuildFlatQuadMesh(IReadOnlyList<(Vector3 A, Vector3 B, Vector3 C, Vector3 D)> quads)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        void Vert(Vector3 p)
        {
            st.SetNormal(Vector3.Up);
            st.SetColor(Colors.White);
            st.AddVertex(p);
        }
        foreach (var (a, b, c, d) in quads)
        {
            Vert(a); Vert(b); Vert(c);
            Vert(a); Vert(c); Vert(d);
        }
        st.SetMaterial(GetMaterial(-1, priority: 0, rank: 0, noClutter: false, doubleSided: true,
            lit: false, fogged: true));
        var mesh = new ArrayMesh();
        st.Commit(mesh);
        return mesh;
    }

    /// <summary>Puts each sky sprite's look for the standing graphics mode back on its material. That
    /// is the keyed, blended copy under Enhanced and the opaque texture on the faithful path. The
    /// live mode switch calls it after <see cref="ShaderTwins.Regenerate"/>.</summary>
    internal void FollowGraphicsMode()
    {
        bool enhanced = GraphicsMode.Enhanced;
        StagedAeroplanes?.FollowGraphicsMode();
        foreach (var swap in _keyedSwaps)
        {
            ShaderTwins.Follow(swap.Material, enhanced ? swap.KeyedShader : swap.PlainShader);
            swap.Material.SetShaderParameter("albedo_tex", enhanced ? swap.KeyedTex : swap.PlainTex);
            NoteAlpha(swap.Material, enhanced || swap.PlainBlend, !enhanced && swap.PlainScissor);
        }
        foreach (var (material, plain, filled) in _edgeFilledSwaps)
            material.SetShaderParameter("albedo_tex", enhanced ? filled : plain);
        foreach (var swap in _pooledSwaps)
        {
            if (enhanced)
                DrawPool(swap);
            else
                ShaderTwins.Follow(swap.Material, swap.PlainShader);
        }
    }

    /// <summary>Hides or shows every shadow decal instance, and returns whether that
    /// changed anything. A decal's node keeps its own visibility, which the mission anims drive.</summary>
    internal bool FollowShadowDecals(bool hidden)
    {
        if (hidden == ShadowDecalsHidden)
            return false;
        ShadowDecalsHidden = hidden;
        _shadowDecals.RemoveAll(d => !GodotObject.IsInstanceValid(d));
        foreach (var decal in _shadowDecals)
            decal.Visible = !hidden;
        return true;
    }

    /// <summary>The cross-node draw-order tie-break for one gamez node. Every instance uniform
    /// named <c>node_bias</c>, placed world, clutter decorations, map-edge tiles, comes from
    /// here, so the three cannot drift apart.</summary>
    internal float NodeBiasOf(int nodeIndex)
    {
        if (ConflictRanks == null)
            return nodeIndex * NodeOrderBias * DepthBiasScale;
        // Absent = this node conflicts with nothing, which is rank 0 by construction.
        ConflictRanks.TryGetValue(nodeIndex, out int rank);
        return Math.Min(rank, ConflictRankCap) * ConflictRankBias * DepthBiasScale;
    }

    /// <summary>The depth bias this builder gives a rank-0 surface of <paramref name="priority"/>,
    /// for geometry built beside it that must hide wherever that surface hides.</summary>
    internal float PriorityBias(int priority) =>
        Mathf.Clamp(Mathf.Clamp(priority * DepthBiasPerLevel, -0.05f, 0.05f) * DepthBiasScale, -MaxScaledBias, MaxScaledBias);

    /// <summary>Whether <paramref name="material"/> is one of this builder's depth-biased world
    /// materials drawn in the opaque pass, so its surfaces may share one draw (<see cref="WorldMerge"/>).
    /// A billboard spins about its own instance's origin and a blend sorts per instance, so neither is.
    /// It must follow its key (<see cref="ShaderTwins.Follow"/>), so a switch moves the shared draw too.</summary>
    internal bool IsStaticOpaque(Material? material) =>
        material is ShaderMaterial { Shader: { } shader } shaderMaterial
        && _materialAlpha.TryGetValue(material, out var alpha) && alpha != TransparencyClass.BlendSurface
        && ShaderTwins.FamilyOf(shader) == "world" && ShaderTwins.IsTracked(shaderMaterial);

    /// <summary>The texture <paramref name="material"/> is painted over, by the name the substitution hook
    /// takes, or null for a material this builder did not texture.</summary>
    internal string? TextureOf(ShaderMaterial material) =>
        _ownPainted.TryGetValue(material, out var own) ? own.Name
            : _texturedMaterials.Find(t => ReferenceEquals(t.Material, material)).TextureName;

    /// <summary>Whether a pack or a mod named <paramref name="material"/>'s texture, not the original model.</summary>
    internal bool IsOwn(ShaderMaterial material) => _ownPainted.ContainsKey(material);

    /// <summary>The picture a pack's or a mod's file gives the material of that name, or null.</summary>
    internal ImageTexture? FileTexture(string name) =>
        _fileMaterials.TryGetValue(name, out var material) ? (OwnMeshes ?? HdModelMeshes.Current).AlbedoOf(material) : null;

    /// <summary>A copy of a <paramref name="skin"/> material for one surface, with the same alpha and
    /// interior placement. <paramref name="back"/> narrows a two-sided one to its back or its front.</summary>
    internal ShaderMaterial SurfaceCopy(ShaderMaterial skin, bool? back)
    {
        var copy = back is { } side ? ShaderTwins.FaceCopy(skin, side) : ShaderTwins.Copy(skin);
        _materialAlpha[copy] = AlphaOf(skin);
        if (_interiorPlaced.Contains(skin.GetInstanceId()))
            _interiorPlaced.Add(copy.GetInstanceId());
        return copy;
    }

    /// <summary>The arrays a surface of this fullbright builder's mesh was committed from. Any other
    /// mesh gets Godot's read-back, which copies the surface off the GPU.</summary>
    internal Godot.Collections.Array SurfaceArrays(ArrayMesh mesh, int surface) =>
        _builtArrays.TryGetValue(mesh, out var kept) && surface < kept.Count
            ? kept[surface] : mesh.SurfaceGetArrays(surface);

    /// <summary>Hangs on the built <paramref name="interior"/> each of <paramref name="airframe"/>'s own control
    /// surfaces that its pack file holds and the original interior lacks. Each stands at the file node's pose under
    /// the interior and turns about that node's origin. Returns how many were added.</summary>
    internal int AddPackSurfaces(Node3D built, GameZNode interior, GameZNode airframe)
    {
        var shared = HdModelMeshes.Current;
        if (HdModels.Current.Count == 0 || OwnMeshes != null || HdAirframe == null
            || PackKey(shared.Models, interior.Name) is not { } key || shared.StateOf(key) is not { } state)
            return 0;
        var held = new HashSet<string>(DescendantNames(interior), StringComparer.OrdinalIgnoreCase);
        var nodes = state.GetNodes();
        int added = 0;
        void Walk(GameZNode node)
        {
            foreach (int child in node.Children)
            {
                if (child < 0 || child >= _gamez.Nodes.Count || ReferenceEquals(_gamez.Nodes[child], interior))
                    continue;
                var surface = _gamez.Nodes[child];
                Walk(surface);
                if (ControlSurfaces.Classify(surface.Name) == ControlSurfaces.Kind.None
                    || surface.MeshIndex < 0 || surface.MeshIndex >= _gamez.Meshes.Count || held.Contains(surface.Name)
                    || PoseInFile(nodes, surface.Name, interior.Name) is not { } pose
                    || shared.Scoped(interior.Name, Array.Empty<string>(), surface.Name, HdChapter, HdAirframe) is not { } imported
                    || shared.SurfacesOf(imported) is not { Count: > 0 } surfaces)
                    continue;
                held.Add(surface.Name);
                var mesh = MappedReplacement(surfaces, shared, _gamez.Meshes[surface.MeshIndex], surface.MeshIndex, false, false, false);
                // ⚠ No gamez metas: AnimRuntime would take the added node for the outside surface.
                var node3d = new Node3D { Name = surface.Name, Transform = pose };
                node3d.SetMeta(ControlSurfaces.HingePivotMeta, Vector3.Zero);
                var instance = new MeshInstance3D { Mesh = mesh, Name = "mesh" };
                instance.SetInstanceShaderParameter("node_bias", NodeBiasOf(surface.Index));
                node3d.AddChild(instance);
                built.AddChild(node3d);
                MeshInstanceCount++;
                ReplacedMeshCount++;
                added++;
            }
        }

        Walk(airframe);
        return added;
    }

    /// <summary>Hangs on the built <paramref name="interior"/> each node of its pack file named
    /// <see cref="CockpitControlPrefix"/> and more, at the file node's pose. One inside another in the file hangs on
    /// that one, so it moves along. <c>Flight.Airframe.CockpitControlAnimator</c> moves them.</summary>
    internal void AddPackControls(Node3D built, GameZNode interior)
    {
        var shared = HdModelMeshes.Current;
        if (HdModels.Current.Count == 0 || OwnMeshes != null || HdAirframe == null
            || PackKey(shared.Models, interior.Name) is not { } key || shared.StateOf(key) is not { } state)
            return;
        var nodes = state.GetNodes();
        string NameAt(int i) => HdModelMeshes.WithoutRepeat(HdModelMeshes.NameOf(nodes[i]));
        bool IsControl(int i) => NameAt(i).StartsWith(CockpitControlPrefix, StringComparison.OrdinalIgnoreCase);
        var names = Enumerable.Range(0, nodes.Count).Where(IsControl).Select(NameAt).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hung = new Dictionary<string, Node3D>(StringComparer.OrdinalIgnoreCase);
        Node3D Hang(int i)
        {
            string name = NameAt(i);
            if (hung.TryGetValue(name, out var known))
                return known;
            // Entered before its parent is asked for, which ends a file whose nodes loop.
            var node3d = hung[name] = new Node3D { Name = name };
            int above = nodes[i].Parent, steps = 0;
            while (above >= 0 && above < nodes.Count && !IsControl(above) && steps++ < nodes.Count)
                above = nodes[above].Parent;
            bool inside = above >= 0 && above < nodes.Count && IsControl(above);
            var parent = inside ? Hang(above) : built;
            node3d.Transform = PoseInFile(nodes, name, inside ? NameAt(above) : interior.Name) ?? Transform3D.Identity;
            if (shared.Scoped(interior.Name, Array.Empty<string>(), name, HdChapter, HdAirframe, names.Where(n => !n.Equals(name, StringComparison.OrdinalIgnoreCase))) is { } imported
                && shared.SurfacesOf(imported) is { Count: > 0 } surfaces)
            {
                // No original stands for a control, so an empty model gives the flags: lit and fogged.
                var instance = new MeshInstance3D { Mesh = MappedReplacement(surfaces, shared, new GameZMesh(), -1, false, false, false), Name = "mesh" };
                instance.SetInstanceShaderParameter("node_bias", NodeBiasOf(interior.Index));
                node3d.AddChild(instance);
                MeshInstanceCount++;
                ReplacedMeshCount++;
            }

            parent.AddChild(node3d);
            return node3d;
        }

        for (int i = 0; i < nodes.Count; i++)
        {
            if (IsControl(i))
                Hang(i);
        }
    }

    private static CylAxis GetCylindricalAxis(GameZMesh mesh) => ClassifyBillboard(mesh) switch
    {
        BillboardKind.CylindricalY => CylAxis.Y,
        BillboardKind.CylindricalX => CylAxis.X,
        _ => CylAxis.None,
    };

    // The UVs one pass of a polygon is skinned by: pass 0 is the base UvCoords, pass N the Nth
    // OverlayPasses entry's own. They are independent mappings of the same triangles.
    private static List<Vector2>? PassUvs(GameZPolygon poly, int pass) =>
        pass == 0 ? poly.UvCoords
            : poly.OverlayPasses != null && pass - 1 < poly.OverlayPasses.Count
                ? poly.OverlayPasses[pass - 1].UvCoords
                : null;

    // A billboard's ALPHA write. A glow sprite's alpha blends in gamma space in both modes, as the
    // original's SRCALPHA, INVSRCALPHA mixed framebuffer bytes (docs/org/textures.md). A flare's
    // faint border fringe then stays faint instead of drawing a square around the light.
    private static string SpriteAlphaLine(bool glowBlend) => glowBlend
        ? $"    ALPHA = csky_srgb_to_linear(vec3(col.a)).r{OpacityTerm};"
        : $"    ALPHA = col.a{OpacityTerm};";

    // flatColorRestated: the polygon's vertex colours only restate its untextured material's own
    // colour (GameZ.VertexColorsRestateMaterialColor), so emit white and let the shader apply that
    // authored value once rather than squaring it.
    // ⚠ flagColors is per polygon, never an instance tint: the no_clutter flag varies WITHIN a mesh.
    private static void EmitPolygon(SurfaceTool st, GameZMesh mesh, GameZPolygon poly, Vector3 offset,
        List<Vector2>? uvs, bool flatColorRestated = false, bool flagColors = false, Vector2? uv2 = null, List<float>? alphas = null)
    {
        int n = poly.VertexIndices.Count;
        if (n < 3)
            return;
        if (poly.TriangleStrip)
        {
            for (int i = 0; i + 2 < n; i++)
            {
                // alternate winding so all triangles of the strip face the same way
                if ((i & 1) == 0)
                    EmitTriangle(st, mesh, poly, i, i + 1, i + 2, offset, uvs, flatColorRestated, flagColors, uv2, alphas);
                else
                    EmitTriangle(st, mesh, poly, i, i + 2, i + 1, offset, uvs, flatColorRestated, flagColors, uv2, alphas);
            }
        }
        else
        {
            for (int i = 1; i + 1 < n; i++)
                EmitTriangle(st, mesh, poly, 0, i, i + 1, offset, uvs, flatColorRestated, flagColors, uv2, alphas);
        }
    }

    private static void EmitTriangle(SurfaceTool st, GameZMesh mesh, GameZPolygon poly, int a, int b, int c,
        Vector3 offset, List<Vector2>? uvs, bool flatColorRestated = false, bool flagColors = false, Vector2? uv2 = null, List<float>? alphas = null)
    {
        Vector3 Pos(int corner) => mesh.Vertices[poly.VertexIndices[corner]] - offset;
        // flat normal fallback for polygons without normal data
        var flat = (Pos(b) - Pos(a)).Cross(Pos(c) - Pos(a));
        flat = flat.LengthSquared() > 1e-12f ? flat.Normalized() : Vector3.Up;

        foreach (var corner in stackalloc[] { a, b, c })
        {
            var normal = flat;
            if (poly.NormalIndices != null && corner < poly.NormalIndices.Count)
            {
                int ni = poly.NormalIndices[corner];
                if (ni >= 0 && ni < mesh.Normals.Count && mesh.Normals[ni].LengthSquared() > 1e-12f)
                    normal = mesh.Normals[ni].Normalized();
            }
            st.SetNormal(normal);
            var color = flagColors
                ? poly.NoClutter ? FlaggedColor : ClearColor
                : !flatColorRestated && poly.VertexColors != null && corner < poly.VertexColors.Count
                    ? poly.VertexColors[corner]
                    : Colors.White;
            // An overlay pass's own alpha (GameZPolygonPass.Alphas) replaces the corner's.
            if (alphas != null && corner < alphas.Count)
                color.A = alphas[corner];
            st.SetColor(color);
            if (uvs != null && corner < uvs.Count)
                st.SetUV(uvs[corner]);
            if (uv2 is { } second)
                st.SetUV2(second);
            st.AddVertex(Pos(corner));
        }
    }

    // Total triangulated area of one polygon, triangulated exactly as EmitPolygon does
    // (strip order for tri_strips, a fan otherwise), a strip's raw index list is not an
    // outline, so fanning it would measure the wrong shape.
    private static float PolygonArea(GameZMesh mesh, GameZPolygon poly)
    {
        int n = poly.VertexIndices.Count;
        if (n < 3)
            return 0f;
        float Tri(int a, int b, int c)
        {
            var va = mesh.Vertices[poly.VertexIndices[a]];
            return 0.5f * (mesh.Vertices[poly.VertexIndices[b]] - va)
                .Cross(mesh.Vertices[poly.VertexIndices[c]] - va).Length();
        }
        float area = 0f;
        if (poly.TriangleStrip)
        {
            for (int i = 0; i + 2 < n; i++)
                area += Tri(i, i + 1, i + 2);
        }
        else
        {
            for (int i = 1; i + 1 < n; i++)
                area += Tri(0, i, i + 1);
        }
        return area;
    }

    // Same triangulation as EmitPolygon/PolygonArea (strip order for tri_strips, a fan
    // otherwise), but positions only, a collision shape carries no material/UV/normal data.
    // ⚠ Do not filter polygons here by texture alpha. The original's weapon ray reads no texture
    // at all (docs/org/weaponRay.md), so an alpha-cutout card is solid to it too.
    // `flip` reverses each triangle, which is what a one-sided shape needs (see CollidersForMesh).
    private static void EmitCollisionFaces(GameZMesh mesh, GameZPolygon poly, Vector3 offset,
        List<Vector3> faces, bool flip = false)
    {
        int n = poly.VertexIndices.Count;
        if (n < 3)
            return;
        Vector3 Pos(int i) => mesh.Vertices[poly.VertexIndices[i]] - offset;
        void Tri(int a, int b, int c)
        {
            faces.Add(Pos(a));
            faces.Add(Pos(flip ? c : b));
            faces.Add(Pos(flip ? b : c));
        }
        if (poly.TriangleStrip)
        {
            for (int i = 0; i + 2 < n; i++)
            {
                if ((i & 1) == 0)
                    Tri(i, i + 1, i + 2);
                else
                    Tri(i, i + 2, i + 1);
            }
        }
        else
        {
            for (int i = 1; i + 1 < n; i++)
                Tri(0, i, i + 1);
        }
    }

    // One trimesh of a surface class's faces, skipped when that half is empty so a class present in
    // one sidedness alone still costs one shape.
    private static void AddShape(List<ConcavePolygonShape3D> into, List<Vector3> faces, bool backface)
    {
        if (faces.Count == 0)
            return;
        var shape = new ConcavePolygonShape3D { BackfaceCollision = backface };
        shape.SetFaces(faces.ToArray());
        into.Add(shape);
    }

    // One quad authored twice over the same corners in opposite winding: how the data gives a
    // one-sided surface a front and a back. Matched on the corner SET rather than the loop, since
    // a strip and a fan over the same corners are the same face, and separated by Newell normal.
    private static int BackToBackPairs(GameZMesh mesh)
    {
        var byCorners = new Dictionary<string, List<Vector3>>();
        foreach (var poly in mesh.Polygons)
        {
            if (poly.VertexIndices.Count < 3)
                continue;
            int[] corners = poly.VertexIndices.ToArray();
            Array.Sort(corners);
            string key = string.Join(",", corners);
            if (!byCorners.TryGetValue(key, out var normals))
                byCorners[key] = normals = new List<Vector3>();
            normals.Add(NewellNormal(mesh, poly));
        }

        int pairs = 0;
        foreach (var normals in byCorners.Values)
        {
            for (int i = 0; i < normals.Count; i++)
            {
                for (int j = i + 1; j < normals.Count; j++)
                {
                    if (normals[i].Dot(normals[j]) < 0f)
                        pairs++;
                }
            }
        }
        return pairs;
    }

    // The polygon's own facing, summed around the whole loop rather than taken off one corner: a
    // source polygon can carry a degenerate corner that a single cross product zeroes.
    private static Vector3 NewellNormal(GameZMesh mesh, GameZPolygon poly)
    {
        var normal = Vector3.Zero;
        int count = poly.VertexIndices.Count;
        for (int i = 0; i < count; i++)
        {
            var a = mesh.Vertices[poly.VertexIndices[i]];
            var b = mesh.Vertices[poly.VertexIndices[(i + 1) % count]];
            normal += new Vector3(
                (a.Y - b.Y) * (a.Z + b.Z),
                (a.Z - b.Z) * (a.X + b.X),
                (a.X - b.X) * (a.Y + b.Y));
        }
        return normal;
    }

    // Whether every polygon of a group faces within GroundLayerMinUp of straight up or down, in the
    // model's own frame. A polygon with no area says nothing either way.
    private static bool LiesFlat(GameZMesh mesh, List<GameZPolygon> polys)
    {
        foreach (var poly in polys)
        {
            var n = NewellNormal(mesh, poly);
            if (n.LengthSquared() < 1e-12f)
                continue;
            if (Mathf.Abs(n.Normalized().Y) < GroundLayerMinUp)
                return false;
        }
        return true;
    }

    private static string Sanitize(string name)
    {
        // Godot node names must not contain . : @ / " %
        Span<char> bad = stackalloc[] { '.', ':', '@', '/', '"', '%' };
        foreach (var ch in bad)
            name = name.Replace(ch, '_');
        return name.Length == 0 ? "node" : name;
    }

    // A texture-named material's texture, as OriginalMaterialFor matches it: no extension, no padding.
    private static string TextureStem(string? name) =>
        string.IsNullOrWhiteSpace(name) ? string.Empty : System.IO.Path.GetFileNameWithoutExtension(name.Trim());

    // The pose of the file's first node named `name` under its node named `root`, or null when it has none.
    private static Transform3D? PoseInFile(Godot.Collections.Array<GltfNode> nodes, string name, string root)
    {
        bool Named(GltfNode node, string wanted) =>
            HdModelMeshes.WithoutRepeat(HdModelMeshes.NameOf(node)).Equals(wanted, StringComparison.OrdinalIgnoreCase);
        if (nodes.FirstOrDefault(n => Named(n, name)) is not { } found)
            return null;
        var pose = found.Xform;
        int steps = 0;
        for (int p = found.Parent; p >= 0 && p < nodes.Count && !Named(nodes[p], root) && steps++ < nodes.Count; p = nodes[p].Parent)
            pose = nodes[p].Xform * pose;
        return pose;
    }

    private Node3D? BuildSubtree(GameZNode node, Predicate<GameZNode>? skip,
        Predicate<GameZNode>? collisionSkip, bool collidable, bool forceDoubleSided, bool forceLit,
        bool zoneGate, bool applyActive)
    {
        if (skip != null && skip(node))
            return null;
        // Of each LOD group, keep only the highest-detail level (range starts at 0).
        if (node.Kind == "Lod" && node.LodRangeMin != 0f)
            return null;
        if (collidable && collisionSkip != null && collisionSkip(node))
            collidable = false;

        LoadProgress.Tick();
        var n3d = new Node3D { Name = Sanitize(node.Name) };
        NodeMade?.Invoke(n3d);
        // Solid whether or not this build makes colliders, for CastingMeshes; inherited like collidable.
        bool wasSolid = _solid;
        _solid &= collisionSkip == null || !collisionSkip(node);
        try
        {
            FillSubtree(n3d, node, skip, collisionSkip, collidable, forceDoubleSided, forceLit, zoneGate, applyActive);
        }
        catch
        {
            // ⚠ Do not let a throw orphan the half-built node. A mesh instance nobody frees outlives
            // the renderer, and a release build crashes in its teardown freeing it.
            n3d.Free();
            throw;
        }
        finally
        {
            _solid = wasSolid;
        }
        return n3d;
    }

    private void FillSubtree(Node3D n3d, GameZNode node, Predicate<GameZNode>? skip,
        Predicate<GameZNode>? collisionSkip, bool collidable, bool forceDoubleSided, bool forceLit,
        bool zoneGate, bool applyActive)
    {
        // The ORIGINAL gamez name, for name-based resolution (AnimRuntime): Godot both
        // sanitizes ('.'→'_') and auto-renames duplicate siblings, so Name is unreliable.
        n3d.SetMeta(AnimRuntime.NameMeta, node.Name);
        // Compiled animation definitions reference their objects by exactly this flat index, which
        // binds them unambiguously where names do not: names are duplicated and carry a '.flt'
        // suffix inconsistently. See AnimRuntime.
        n3d.SetMeta(AnimRuntime.IndexMeta, node.Index);
        if (node.Appended)
        {
            n3d.SetMeta(AnimRuntime.AppendedMeta, true);
        }
        // The mission-structure flag and team travel with the built node because the destructible
        // registry meets a pool as a Node3D and has no gamez node to ask. Resolved here because
        // this is where the mission being built is known, and the ownership slot is per mission.
        if (node.IsMissionStructure)
        {
            if (_gamez.WorldObjectTeam(node, MissionSlot) is var team && team != 0)
            {
                n3d.SetMeta(MissionStructureTeamMeta, team);
            }

            if (node.IsGasbagStructure)
            {
                n3d.SetMeta(MissionStructureGasbagMeta, true);
            }
        }
        // Root transform is the node's OWN Local, not its world transform, a caller slicing a
        // nested node must overwrite it with GameZ.WorldTransformOf(node) or it lands at the
        // parent's origin.
        if (node.Local is { } local)
            n3d.Transform = local;

        // ACTIVE is live visibility, not existence: the record's bit is the node's starting state
        // and choreography moves it, so an inactive node is still built and indexed. Opt-in because
        // a library root a caller slices out (a plane, a prop) ships inactive and IS its subject.
        if (applyActive)
            n3d.Visible = node.Active;

        // The node's own zone_id layer, resolved once for both mesh instances below. 0 =
        // ungated (zone_id −1/0, or the gate switched off for this build), leave the instance on
        // the default layer, which every cull mask always keeps.
        uint zoneLayer = zoneGate ? ZoneGate.LayerFor(node.ZoneId) : 0u;
        if (node.MeshIndex >= 0 && node.MeshIndex < _gamez.Meshes.Count
            && !_gamez.IsMarkerGizmo(node.MeshIndex))
        {
            // Only the drawn mesh changes. The node, its metas, bias, layer, shadow and colliders
            // stay the original's, and the colliders keep reading the gamez model.
            var replacement = Replacement(node, node.MeshIndex, forceDoubleSided, forceLit);
            var mesh = replacement ?? GetMesh(node.MeshIndex, forceDoubleSided, forceLit, node: node);
            if (mesh != null)
            {
                var mi = new MeshInstance3D { Mesh = mesh, Name = "mesh" };
                if (zoneLayer != 0)
                {
                    // MOVED onto the zone layer, never added to it: a cull mask ORs its bits, so
                    // an instance left on the default layer 1 as well would keep drawing in a
                    // camera that dropped the zone bit.
                    mi.Layers = zoneLayer;
                    ZoneGatedMeshes[node.ZoneId]++;
                }
                mi.SetInstanceShaderParameter("node_bias", NodeBiasOf(node.Index));
                if (CastsNoShadow?.Invoke(node.MeshIndex) == true)
                {
                    mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                    ShadowlessMeshes.Add(mi);
                }
                else if (_solid)
                {
                    CastingMeshes.Add(mi);
                }
                // Billboard meshes were recentered on their quad center; put the instance
                // there so the material's billboard pivots at the center, not the node origin.
                // ⚠ Never move a replacement by it; that pivot belongs to the original's quad.
                if (replacement == null && _meshPivotCache.TryGetValue(node.MeshIndex, out var pivot))
                    mi.Position = pivot;
                n3d.AddChild(mi);
                MeshInstanceCount++;
                // Its own instance, so the gate toggles it live and WorldMerge, which takes "mesh"
                // alone, never folds it in. Our shadow maps stand for it, so it casts none itself.
                // ponytail: a model pack replacement keeps any decal it carries in its own mesh.
                if (_decalMeshes.TryGetValue(mesh, out var decalMesh))
                {
                    var decal = new MeshInstance3D
                    {
                        Mesh = decalMesh,
                        Name = "decal",
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                        Visible = !ShadowDecalsHidden,
                        // Boxed as its node's mesh; this breaks the depth tie so it blends over it.
                        SortingOffset = DecalSortingOffset,
                    };
                    if (zoneLayer != 0)
                    {
                        decal.Layers = zoneLayer;
                        ZoneGatedMeshes[node.ZoneId]++;
                    }
                    decal.SetInstanceShaderParameter("node_bias", NodeBiasOf(node.Index));
                    n3d.AddChild(decal);
                    _shadowDecals.Add(decal);
                    MeshInstanceCount++;
                }
                // A generated tile's edge overlays, on their own instance so they stop at the 3D Scenery word's distance
                // (FollowGroundRanges). Ranks and biases are the whole mesh's, so they sit over the ground as before.
                ReadGroundRanges();
                if (_edgeMeshes.TryGetValue(mesh, out var edgeMesh))
                {
                    var edges = new MeshInstance3D { Mesh = edgeMesh, Name = "edges", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                    if (zoneLayer != 0)
                        edges.Layers = zoneLayer;
                    edges.SetInstanceShaderParameter("node_bias", NodeBiasOf(node.Index));
                    n3d.AddChild(edges);
                    if (_edgeInstances.Count % 256 == 255)
                        _edgeInstances.RemoveAll(e => !GodotObject.IsInstanceValid(e));
                    _edgeInstances.Add(edges);
                    ApplyEdgeRange(edges);
                    MeshInstanceCount++;
                }
                // A generated tile with a far version draws it past the 3D Scenery word's distance. Only a word with a
                // distance at build time lays the twin, and WorldMerge leaves a twinned tile whole, so Extreme keeps its merge.
                ReadGroundRanges();
                if (node.FarMeshIndex >= 0 && _farMetres > 0f && GetMesh(node.FarMeshIndex, node: node) is { } farMesh)
                {
                    var far = new MeshInstance3D { Mesh = farMesh, Name = "far", Layers = mi.Layers, CastShadow = mi.CastShadow };
                    far.SetInstanceShaderParameter("node_bias", NodeBiasOf(node.Index));
                    n3d.AddChild(far);
                    if (_farTwins.Count % 256 == 255)
                        _farTwins.RemoveAll(t => !GodotObject.IsInstanceValid(t.Near) || !GodotObject.IsInstanceValid(t.Far));
                    _farTwins.Add((mi, far));
                    ApplyFarRange(mi, far);
                    MeshInstanceCount++;
                }
                if (replacement != null)
                {
                    ReplacedMeshCount++;
                    if (GetMesh(node.MeshIndex, forceDoubleSided, forceLit, node: node) is { } gamezMesh)
                        mi.SetMeta(GamezMeshMeta, gamezMesh);
                }
                if (collidable)
                    AttachCollision(n3d, node.MeshIndex, node.CanModify);
            }
            // Point-sprite lights (night-sky stars, nav/tower beacons): rendered by the
            // original engine as small glowing dots. Never collidable, never shadowed.
            if (_gamez.Meshes[node.MeshIndex].Lights.Count > 0)
            {
                var lights = new MeshInstance3D
                {
                    Mesh = GetLightPoints(node.MeshIndex),
                    Name = "lights",
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                if (zoneLayer != 0)
                {
                    lights.Layers = zoneLayer;
                    ZoneGatedMeshes[node.ZoneId]++;
                }
                n3d.AddChild(lights);
                MeshInstanceCount++;
            }
        }

        foreach (var childIndex in node.Children)
        {
            if (childIndex < 0 || childIndex >= _gamez.Nodes.Count)
                continue;
            var child = BuildSubtree(_gamez.Nodes[childIndex], skip, collisionSkip, collidable,
                forceDoubleSided, forceLit, zoneGate, applyActive);
            if (child != null)
                n3d.AddChild(child);
        }
    }

    // One static trimesh body PER (SURFACE CLASS, SOIL) pair actually present in the mesh, not one
    // body for the whole mesh, see CollidersForMesh. The parent node carries the world transform,
    // so each collider lines up with the rendered surface it was carved from. Shapes are cached
    // per mesh index and shared across instances (shapes are resources).
    private void AttachCollision(Node3D parent, int meshIndex, bool canModify)
    {
        bool tracked = false;
        foreach (var (name, surface, surfaceId, shapes) in CollidersForMesh(meshIndex))
        {
            // ⚠ Keep the distinct per-bucket names rather than "col" for all of them. Sibling
            // bodies sharing a requested name are renamed to an opaque "@StaticBody3D@N",
            // breaking ColliderOverlay's "col" check once a mesh splits in two.
            var body = new StaticBody3D { Name = name };
            // ⚠ A bucket's one-sided and two-sided halves share ONE body. Two bodies would collide
            // with the naming rule above, and every meta, count and OwnerOf answer below is per
            // bucket, not per shape.
            foreach (var shape in shapes)
                body.AddChild(new CollisionShape3D { Shape = shape });
            // Stamp the struck-surface class (water / buildings), so a weapon impact can pick the
            // right IMPACT variant. 'default' (terrain / anything unclassified) is the
            // common case and stamps nothing.
            if (surface != null)
                body.SetMeta(SurfaceMeta, surface);
            // Every body carries the original's numeric surface id too, a different name space
            // from the class string above (see SurfaceIdMeta).
            body.SetMeta(SurfaceIdMeta, surfaceId);
            // The node's own crater gate, stamped per body since a weapon reads the body it struck.
            if (canModify)
                body.SetMeta(CanModifyMeta, true);
            parent.AddChild(body);
            ColliderCount++;
            tracked = true;
        }
        // Collision follows the node's tree visibility from here on; nothing else writes
        // Disabled (WorldCollision).
        if (tracked)
        {
            WorldCollision.Track(parent);
        }
    }

    // This mesh's colliding geometry split into one trimesh per (surface class, soil) pair actually
    // present, each polygon's own material deciding which shape it joins. The soil split is what
    // lets a body's SurfaceIdMeta be every struck polygon's own soil, as the original reads it per
    // polygon (docs/org/weaponImpact.md). Within a class the soil with the most polygons keeps the
    // class's plain name and comes first; any other soil is suffixed. Cached per mesh.
    // ⚠ Do not merge buckets by area or count; a coastal tile's water or a shed's default wall then reads wrong.
    private List<(string Name, string? Surface, int SurfaceId, List<ConcavePolygonShape3D> Shapes)> CollidersForMesh(int meshIndex)
    {
        if (_colliderCache.TryGetValue(meshIndex, out var cached))
            return cached;
        var mesh = _gamez.Meshes[meshIndex];
        _meshPivotCache.TryGetValue(meshIndex, out var offset); // Vector3.Zero when this mesh has none
        // "" stands in for the untagged/default bucket: Dictionary<TKey> needs a non-null key.
        const string defaultTag = "";
        var buckets = new Dictionary<(string Tag, int Soil), (List<Vector3> OneSided, List<Vector3> TwoSided, int Polys)>();
        foreach (var poly in mesh.Polygons)
        {
            bool hasMaterial = poly.MaterialIndex >= 0 && poly.MaterialIndex < _gamez.Materials.Count;
            var material = hasMaterial ? _gamez.Materials[poly.MaterialIndex] : null;
            string tag = ClassifySurface(material?.TextureName) ?? defaultTag;
            var key = (tag, material?.SoilId ?? 0);
            if (!buckets.TryGetValue(key, out var faces))
                faces = (new List<Vector3>(), new List<Vector3>(), 0);
            buckets[key] = faces with { Polys = faces.Polys + 1 };
            // ⚠ The one-sided half is emitted REVERSED: the source's visible side is Godot's BACK
            // face, while a shape without BackfaceCollision is solid along Godot's own face normals
            // (docs/formats/gotchas.md). Unreversed it would be solid from behind alone.
            EmitCollisionFaces(mesh, poly, offset,
                poly.ShowBackface ? faces.TwoSided : faces.OneSided, flip: !poly.ShowBackface);
            CountSidedness(tag, poly.ShowBackface);
        }
        CollisionBackToBackPairs += BackToBackPairs(mesh);
        var result = new List<(string, string?, int, List<ConcavePolygonShape3D>)>();
        // Classes in first-seen order, as the bodies were ordered before the soil split.
        foreach (var tag in buckets.Keys.Select(k => k.Tag).Distinct().ToList())
        {
            var soils = buckets.Where(kv => kv.Key.Tag == tag)
                .OrderByDescending(kv => kv.Value.Polys)
                .ThenBy(kv => kv.Key.Soil)
                .ToList();
            string className = tag == defaultTag ? "col" : $"col_{tag}";
            bool first = true;
            foreach (var (key, faces) in soils)
            {
                // A polygon is solid from the side it is seen from and no other, the test the
                // original runs (docs/org/weaponRay.md). The winding is per polygon, and
                // `chapter-census` is the tripwire for a down-wound tile a plane falls through.
                var shapes = new List<ConcavePolygonShape3D>();
                AddShape(shapes, faces.OneSided, backface: false);
                AddShape(shapes, faces.TwoSided, backface: true);
                if (shapes.Count == 0)
                    continue;
                string name = first ? className : $"{className}_soil{key.Soil.ToString(CultureInfo.InvariantCulture)}";
                first = false;
                result.Add((name, tag == defaultTag ? null : tag, key.Soil, shapes));
            }
        }
        _colliderCache[meshIndex] = result;
        return result;
    }

    // The sidedness census, keyed by the same surface class the bodies are named for; "" is
    // CollidersForMesh's untagged bucket, so the printed line and the body names agree.
    private void CountSidedness(string tag, bool showBackface)
    {
        CollisionSidedness.TryGetValue(tag, out var seen);
        CollisionSidedness[tag] = showBackface
            ? (seen.OneSided, seen.TwoSided + 1)
            : (seen.OneSided + 1, seen.TwoSided);
    }

    // Point-sprite lights: camera-facing soft radial glows, additive so they shine over whatever is
    // behind them. The data drives reach and blink, FadeFar/FadeSlope are the original's own
    // distance fade, BlinkPeriod its beacon flash; the sprite's size is this renderer's, since the
    // original draws one screen pixel and has no size to copy. One POINTS surface per
    // (fade, blink) group per mesh. The camera-anchored skydome's stars sit past any data range,
    // so BuildHorizon exempts them through the csky_light_fade instance uniform.
    private ArrayMesh GetLightPoints(int meshIndex)
    {
        if (_lightMeshCache.TryGetValue(meshIndex, out var cached))
            return cached;

        // Group the mesh's lights by their fade/blink params → one POINTS surface +
        // shared material per group (a mesh's lights are uniform in practice).
        var groups = new Dictionary<(float Far, float Slope, float Blink), (List<Vector3> P, List<Color> C)>();
        foreach (var l in _gamez.Meshes[meshIndex].Lights)
        {
            var key = (l.FadeFar, l.FadeSlope, l.BlinkPeriod);
            if (!groups.TryGetValue(key, out var g))
                groups[key] = g = (new List<Vector3>(), new List<Color>());
            g.P.Add(l.Position);
            g.C.Add(l.Color);
        }

        var mesh = new ArrayMesh();
        foreach (var (key, g) in groups)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = g.P.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = g.C.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Points, arrays);

            if (!_lightMaterialCache.TryGetValue(key, out var mat))
            {
                mat = new ShaderMaterial { Shader = ShaderTwins.Pooled(LightShaderCode, "light") };
                mat.SetShaderParameter("range_far", key.Far);
                mat.SetShaderParameter("fade_slope", key.Slope);
                mat.SetShaderParameter("blink_period", key.Blink);
                _lightMaterialCache[key] = mat;
            }
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, mat);
        }
        _lightMeshCache[meshIndex] = mesh;
        return mesh;
    }

    // The model pack's mesh for a node in place of its gamez model, as this builder draws it, or null.
    // ⚠ Keep the pack's count first: with no pack a build pays that one check per meshed node.
    // ⚠ Never replace a sprite or facade; its shader turns the original quad about its own pivot.
    // A node the original draws nothing for keeps drawing nothing, so its colliders stay as built.
    private ArrayMesh? Replacement(GameZNode node, int meshIndex, bool forceDoubleSided, bool forceLit,
        bool clutterFade = false)
    {
        if ((OwnMeshes == null && HdModels.Current.Count == 0) || (HdChapter == null && HdAirframe == null))
            return null;
        var shared = OwnMeshes ?? HdModelMeshes.Current;
        // A failed import is null and draws the gamez model; an empty one draws nothing.
        if (Imported(node, shared) is not { } imported || shared.SurfacesOf(imported) is not { } surfaces)
            return null;
        var mesh = _gamez.Meshes[meshIndex];
        if (GetCylindricalAxis(mesh) != CylAxis.None || IsGlowSpriteMesh(mesh) || UsesBillboardTexture(mesh)
            || !mesh.Polygons.Exists(p => !DrawsNothing(p.MaterialIndex))
            || KeepsOriginalMesh?.Invoke(node) == true)
            return null;
        var key = (imported, meshIndex, forceDoubleSided, forceLit, clutterFade);
        if (!_replacementCache.TryGetValue(key, out var built))
            _replacementCache[key] = built = MappedReplacement(surfaces, shared, mesh, meshIndex, forceDoubleSided, forceLit, clutterFade);
        return built;
    }

    // The pack's import for a node: from the file of the nearest ancestor whose file names it, else
    // from the node's own key. A generic name (`g12`, `part1`) then reaches only its own root's nodes.
    // ⚠ Keep the ancestors first; a bare file of a generic name would otherwise win over the root's.
    private ArrayMesh? Imported(GameZNode node, HdModelMeshes shared)
    {
        List<string>? owned = null;
        var path = new List<string>();
        int steps = 0;
        for (var scope = _gamez.ParentOf(node); scope != null && steps++ < _gamez.Nodes.Count; scope = _gamez.ParentOf(scope))
        {
            if (PackKey(shared.Models, scope.Name) != null
                && shared.Scoped(scope.Name, path, node.Name, HdChapter, HdAirframe, owned ??= DescendantNames(node).ToList()) is { } scoped)
                return scoped;
            path.Insert(0, scope.Name);
        }
        return PackKey(shared.Models, node.Name) != null
            ? shared.For(node.Name, HdChapter, HdAirframe, owned ?? DescendantNames(node))
            : null;
    }

    // The key `models` resolves for a name under this builder's scope, or null where HdAirframeKeysOnly refuses it.
    private string? PackKey(HdModels models, string name) =>
        models.KeyFor(name, HdChapter, HdAirframe) is { } key
        && (!HdAirframeKeysOnly || key.StartsWith($"planes/{HdAirframe?.ToLowerInvariant()}/", StringComparison.Ordinal))
            ? key : null;

    // The names of the gamez nodes below `node`. A glTF subtree named after one is that node's to draw.
    private IEnumerable<string> DescendantNames(GameZNode node)
    {
        foreach (int child in node.Children)
        {
            if (child < 0 || child >= _gamez.Nodes.Count)
                continue;
            yield return _gamez.Nodes[child].Name;
            foreach (string name in DescendantNames(_gamez.Nodes[child]))
                yield return name;
        }
    }

    // The shared import's surfaces under this builder's materials, in a mesh of this builder's own.
    // ⚠ Never set a material on the shared mesh; every builder replacing from that key reads it.
    // Draw order: an original texture's priority on this model (else 0), no no_clutter layer, pass
    // 0, and the file's surface order as the rank. The node's bias applies as built.
    private ArrayMesh MappedReplacement(IReadOnlyList<HdSurface> surfaces, HdModelMeshes shared, GameZMesh mesh,
        int meshIndex, bool forceDoubleSided, bool forceLit, bool clutterFade)
    {
        // The model's own render flags, as its original surfaces take them.
        bool lit = mesh.Lighting || forceLit;
        bool fogged = mesh.Fog;
        var scroll = EffectiveScroll(mesh, meshIndex);
        var result = new ArrayMesh();
        var ownSurfaces = OriginalSurfacesByTexture(mesh, forceDoubleSided);
        var fileCounts = surfaces.GroupBy(s => TextureStem((s.Material as BaseMaterial3D)?.ResourceName), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        var taken = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int rank = 0; rank < surfaces.Count; rank++)
        {
            var surface = surfaces[rank];
            var source = surface.Material as BaseMaterial3D;
            if (source != null)
                _fileMaterials.TryAdd(TextureStem(source.ResourceName), source);

            // glTF doubleSided is the importer's disabled culling. The import's reversal puts the
            // visible side where the data's is, so a one-sided surface takes an original's cull_front.
            bool doubleSided = forceDoubleSided || !_cullBackfaces
                || source?.CullMode == BaseMaterial3D.CullModeEnum.Disabled;
            var uvs = surface.Arrays[(int)Mesh.ArrayType.TexUV];
            var unitAxes = UvAxesWithinUnitSquare(uvs.VariantType == Variant.Type.PackedVector2Array ? uvs.AsVector2Array() : null);
            // KHR_materials_unlit arrives as the unshaded mode. An export never writes it, so it is the
            // author's word for this surface; without it the model's lighting holds. forceLit wins.
            bool fileUnlit = source?.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded;
            Material material;
            bool clampUv;
            UvClampAxes edgeClamp;
            if (OriginalMaterialFor(source?.ResourceName, mesh) is var (original, priority) && original >= 0)
            {
                // The export writes the original's surfaces of a texture one for one. A file that
                // still does gives each its own material and priority, in the original's order.
                string stem = TextureStem(source?.ResourceName);
                if (ownSurfaces.TryGetValue(stem, out var own) && own.Count == fileCounts[stem])
                {
                    int next = taken.GetValueOrDefault(stem);
                    taken[stem] = next + 1;
                    (original, priority) = own[next];
                }
                if (DrawsNothing(original))
                    continue;
                (clampUv, edgeClamp) = ClampFor(unitAxes, scroll);
                material = GetMaterial(original, priority, rank, noClutter: false, doubleSided, scroll, clampUv,
                    lit && (forceLit || !fileUnlit), fogged, pass: 0, edgeClamp, clutterFade);
            }
            else
            {
                var albedo = shared.AlbedoOf(source);
                // An airframe's own surface takes its livery, the tint and the decals, by material name.
                string? own = (OwnMeshes != null || PaintsPackSurfaces) && _textureSubstitute != null && TextureStem(source?.ResourceName).Length > 0 ? source!.ResourceName : null;
                var tex = own != null ? _textureSubstitute!(own, albedo) : albedo;
                (clampUv, edgeClamp) = tex != null ? ClampFor(unitAxes, Vector2.Zero) : (false, UvClampAxes.None);
                // A non-original surface is lit by default, whatever the model's flag.
                material = PackMaterial(source, tex, rank, doubleSided, clampUv, edgeClamp, forceLit || !fileUnlit, fogged, clutterFade);
                if (own != null && material is ShaderMaterial painted)
                    _ownPainted[painted] = (own, albedo);
            }
            if (!CountSurface(material, clampUv, edgeClamp))
                continue;
            result.AddSurfaceFromArrays(surface.Primitive, surface.Arrays);
            int added = result.GetSurfaceCount() - 1;
            result.SurfaceSetName(added, surface.Name);
            result.SurfaceSetMaterial(added, material);
            // Kept for the world's merge, as BuildMesh keeps its own.
            if (_fullbright)
            {
                if (!_builtArrays.TryGetValue(result, out var kept))
                    _builtArrays[result] = kept = new List<Godot.Collections.Array>();
                kept.Add(surface.Arrays);
            }
        }
        // ⚠ Never fall back to the gamez model here: no surface left means the pack draws nothing.
        return result;
    }

    // The gamez material an original surface skinned with the texture `name` takes, or -1: the node's
    // own model first, then the whole table. Matched as the archive matches, without case or extension.
    // A sprite texture is no match, since its material is a camera-facing billboard. The priority is
    // the highest of this model's polygons wearing it, base or overlay, else 0.
    private (int Material, int Priority) OriginalMaterialFor(string? name, GameZMesh mesh)
    {
        if (string.IsNullOrWhiteSpace(name))
            return (-1, 0);
        string stem = System.IO.Path.GetFileNameWithoutExtension(name.Trim());
        bool Wears(int material) => material >= 0 && material < _gamez.Materials.Count
            && _gamez.Materials[material].TextureName is { } texName
            && string.Equals(System.IO.Path.GetFileNameWithoutExtension(texName.Trim()), stem, StringComparison.OrdinalIgnoreCase);
        int found = -1;
        int? priority = null;
        foreach (var poly in mesh.Polygons)
        {
            int worn = Wears(poly.MaterialIndex) ? poly.MaterialIndex
                : poly.OverlayPasses?.Find(p => Wears(p.MaterialIndex))?.MaterialIndex ?? -1;
            if (worn < 0)
                continue;
            found = found < 0 ? worn : found;
            priority = Math.Max(priority ?? int.MinValue, poly.Priority);
        }
        if (found < 0)
        {
            if (_materialByTexture == null)
            {
                _materialByTexture = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < _gamez.Materials.Count; i++)
                {
                    if (_gamez.Materials[i].TextureName is { } texName)
                        _materialByTexture.TryAdd(System.IO.Path.GetFileNameWithoutExtension(texName.Trim()), i);
                }
            }
            found = _materialByTexture.TryGetValue(stem, out int index) ? index : -1;
        }
        return found >= 0 && _billboardTexture != null && _gamez.Materials[found].TextureName is { } tex && _billboardTexture(tex)
            ? (-1, 0) : (found, priority ?? 0);
    }

    // Each texture's surfaces as BuildMesh groups the model, base groups then overlay passes, in
    // that order: one (material, priority) per surface. Keep the group key in step with BuildMesh's.
    private Dictionary<string, List<(int Material, int Priority)>> OriginalSurfacesByTexture(GameZMesh mesh, bool forceDoubleSided)
    {
        var groups = new HashSet<(int, int, bool, bool, int)>();
        var byTexture = new Dictionary<string, List<(int, int)>>(StringComparer.OrdinalIgnoreCase);
        void Add(int material, GameZPolygon poly, int pass)
        {
            bool doubleSided = forceDoubleSided || !_cullBackfaces || poly.ShowBackface;
            if (material < 0 || material >= _gamez.Materials.Count
                || !groups.Add((material, poly.Priority, poly.NoClutter, doubleSided, pass))
                || _gamez.Materials[material].TextureName is not { } texture)
                return;
            string stem = TextureStem(texture);
            if (!byTexture.TryGetValue(stem, out var list))
                byTexture[stem] = list = new List<(int, int)>();
            list.Add((material, poly.Priority));
        }

        int levels = 0;
        foreach (var poly in mesh.Polygons)
        {
            if (DrawsNothing(poly.MaterialIndex))
                continue;
            Add(poly.MaterialIndex, poly, 0);
            levels = Math.Max(levels, poly.OverlayPasses?.Count ?? 0);
        }
        for (int pass = 1; pass <= levels; pass++)
        {
            foreach (var poly in mesh.Polygons)
            {
                if (poly.OverlayPasses is { } overlays && overlays.Count >= pass
                    && !DrawsNothing(poly.MaterialIndex) && !DrawsNothing(overlays[pass - 1].MaterialIndex))
                    Add(overlays[pass - 1].MaterialIndex, poly, pass);
            }
        }
        return byTexture;
    }

    // A replacement surface whose glTF material names no original texture. It wears the file's base
    // colour, times its texture if any, in the bias shader's replacement variant. BLEND arrives as
    // alpha or depth-prepass transparency; MASK is the scissor, cut at the file's alphaCutoff.
    private Material PackMaterial(BaseMaterial3D? source, ImageTexture? tex, int rank, bool doubleSided,
        bool clampUv, UvClampAxes edgeClamp, bool lit, bool fogged, bool clutterFade)
    {
        rank = Math.Min(rank, SurfaceRankCap);
        var key = ((Material?)source, rank, doubleSided, clampUv, edgeClamp, lit, fogged, clutterFade);
        if (_packMaterialCache.TryGetValue(key, out var cached))
            return cached;
        var transparency = source?.Transparency ?? BaseMaterial3D.TransparencyEnum.Disabled;
        bool blend = transparency is BaseMaterial3D.TransparencyEnum.Alpha or BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass;
        bool scissor = transparency is BaseMaterial3D.TransparencyEnum.AlphaScissor or BaseMaterial3D.TransparencyEnum.AlphaHash;
        var material = BiasMaterial(priority: 0, rank, noClutter: false, doubleSided, tex, source?.AlbedoColor ?? Colors.White,
            blend, scissor, Vector2.Zero, clampUv, lit, fogged, pass: 0, edgeClamp, clutterFade, replacement: true);
        if (scissor)
            material.SetShaderParameter("alpha_cutoff", source?.AlphaScissorThreshold ?? 0.5f);
        _packMaterialCache[key] = material;
        return material;
    }

    private void ReadGroundRanges()
    {
        if (_farMetres >= 0f || _gamez.Generated?.Profile.GroundEdges is not { } tune)
            return;
        int word = Math.Max(VegetationModelsSetting.Words.ToList().IndexOf(VegetationModelsSetting.Forest.Word), 0);
        _edgeMetres = tune.EdgeMetres.Count > 0 ? tune.EdgeMetres[Math.Min(word, tune.EdgeMetres.Count - 1)] : 0f;
        _farMetres = tune.FarMetres.Count > 0 ? tune.FarMetres[Math.Min(word, tune.FarMetres.Count - 1)] : 0f;
    }

    private void ApplyFarRange(MeshInstance3D near, MeshInstance3D far)
    {
        near.VisibilityRangeEnd = _farMetres;
        far.VisibilityRangeBegin = _farMetres;
        far.Visible = _farMetres > 0f;
    }

    private void ApplyEdgeRange(MeshInstance3D edges)
    {
        edges.VisibilityRangeEnd = Math.Max(_edgeMetres, 0f);
        edges.VisibilityRangeEndMargin = Math.Max(_edgeMetres, 0f) * 0.2f;
        edges.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
    }

    private ArrayMesh? GetMesh(int meshIndex, bool forceDoubleSided = false, bool forceLit = false,
        bool clutterFade = false, GameZNode? node = null)
    {
        int floor = Ground?.FloorKey(node) ?? 0;
        if (_meshCache.TryGetValue((meshIndex, forceDoubleSided, forceLit, clutterFade, Tint, floor), out var cached))
            return cached;
        var mesh = BuildMesh(_gamez.Meshes[meshIndex], meshIndex, forceDoubleSided, forceLit, clutterFade, floor == 0 ? null : node);
        _meshCache[(meshIndex, forceDoubleSided, forceLit, clutterFade, Tint, floor)] = mesh;
        return mesh;
    }

    // `node` is the placement whose city floor the paint's UV2 carries, null for none.
    private ArrayMesh? BuildMesh(GameZMesh mesh, int meshIndex, bool forceDoubleSided, bool forceLit,
        bool clutterFade = false, GameZNode? node = null)
    {
        if (mesh.Polygons.Count == 0)
            return null;

        // Camera-FACING sprites are recentered on their quad centre: the material billboards around
        // the mesh origin, but the source quads sit offset from it by up to ~650 m, so without this
        // they would swing around the node as the camera turns.
        bool glowSprite = IsGlowSpriteMesh(mesh);
        // ⚠ Never recentre a single-axis facade. Its shader spins the quad about the model origin,
        // so an offset quad ORBITS it, which is how the lighthouse beam sweeps, the street lamps
        // hang off their poles, and a muzzle flash sits at the barrel tip, not the gun's pivot.
        var cylAxis = GetCylindricalAxis(mesh);
        var offset = Vector3.Zero;
        bool billboardMesh = UsesBillboardTexture(mesh);
        if ((billboardMesh || glowSprite) && mesh.Vertices.Count > 0)
        {
            foreach (var v in mesh.Vertices)
                offset += v;
            offset /= mesh.Vertices.Count;
            _meshPivotCache[meshIndex] = offset;
        }

        // One Godot surface per (material, priority, no_clutter, sidedness, pass): each selects a
        // different material, depth bias or cull mode. ⚠ Keep the groups in first-occurrence order,
        // which is the original's within-mesh draw order and what the group's rank tie-breaks on.
        var groups = new List<(int Material, int Priority, bool NoClutter, bool DoubleSided, int Pass, List<GameZPolygon> Polys)>();
        var groupIndex = new Dictionary<(int, int, bool, bool, int), int>();
        int overlayLevels = 0;
        foreach (var poly in mesh.Polygons)
        {
            if (DrawsNothing(poly.MaterialIndex))
            {
                UndrawnPolygonCount++;
                continue;
            }
            bool doubleSided = forceDoubleSided || !_cullBackfaces || poly.ShowBackface;
            var key = (poly.MaterialIndex, poly.Priority, poly.NoClutter, doubleSided, 0);
            if (!groupIndex.TryGetValue(key, out int gi))
            {
                groupIndex[key] = gi = groups.Count;
                groups.Add((poly.MaterialIndex, poly.Priority, poly.NoClutter, doubleSided, 0, new List<GameZPolygon>()));
            }
            if (OmittedPolygons?.Contains(poly) == true)
            {
                OmittedPolygonCount++;
                continue;
            }
            groups[gi].Polys.Add(poly);
            if (poly.NoClutter)
                FlaggedPolygonCount++;
            else
                ClearPolygonCount++;
            if (poly.OverlayPasses != null)
                overlayLevels = Math.Max(overlayLevels, poly.OverlayPasses.Count);
        }

        // A sprite or facade mesh takes a billboard material, which has no depth-bias parameter to
        // order a pass with, so declining leaves it exactly as it builds without one. Measured zero
        // across all 8 chapters and planes.zbd; counted so it stays that way.
        if (overlayLevels > 0 && (glowSprite || cylAxis != CylAxis.None))
        {
            foreach (var poly in mesh.Polygons)
                OverlayPassDeclinedCount += poly.OverlayPasses?.Count ?? 0;
            overlayLevels = 0;
        }

        // ⚠ Overlay passes must become groups AFTER every base group, so a mesh's whole base skin is
        // committed before anything drawn on top of it. Their ordering over their own base is
        // OverlayPassBias, never rank, see the constant.
        for (int pass = 1; pass <= overlayLevels; pass++)
        {
            foreach (var poly in mesh.Polygons)
            {
                if (poly.OverlayPasses == null || poly.OverlayPasses.Count < pass)
                    continue;
                // The base polygon is gone, so its overlays have nothing to sit on; an overlay
                // naming an undrawn texture goes the same way.
                if (DrawsNothing(poly.MaterialIndex)
                    || DrawsNothing(poly.OverlayPasses[pass - 1].MaterialIndex))
                {
                    UndrawnPolygonCount++;
                    continue;
                }
                bool doubleSided = forceDoubleSided || !_cullBackfaces || poly.ShowBackface;
                var key = (poly.OverlayPasses[pass - 1].MaterialIndex, poly.Priority, poly.NoClutter, doubleSided, pass);
                if (!groupIndex.TryGetValue(key, out int gi))
                {
                    groupIndex[key] = gi = groups.Count;
                    groups.Add((key.Item1, poly.Priority, poly.NoClutter, doubleSided, pass, new List<GameZPolygon>()));
                    OverlayPassSurfaceCount++;
                }
                if (OmittedPolygons?.Contains(poly) == true)
                    continue;
                groups[gi].Polys.Add(poly);
            }
        }

        // The model's UV animation: the boot script's rate where a mission set one, else the model's
        // own field. Only the bias path carries it, because every scrolling model in this install is
        // ModelType "Default", so no glow flare or cylindrical facade needs it.
        var scroll = EffectiveScroll(mesh, meshIndex);
        if (scroll != Vector2.Zero)
            ScrollingModelCount++;

        // The model's own authored render flags (docs/formats/gotchas.md). `forceLit` is deck-local
        // (`WorldBuilder.Add`): the deck is the ONE surface the original dims by the mission
        // SUNLIGHT despite authoring `lighting: false`, and `SunIncidence` is calibrated on it.
        bool lit = mesh.Lighting || forceLit;
        bool fogged = mesh.Fog;
        if (!lit)
            UnlitModelCount++;
        if (!fogged)
            UnfoggedModelCount++;

        // Every polygon was undrawn: no surface to commit, and a surface-less ArrayMesh would still
        // cost an instance. Same answer as an empty mesh.
        if (groups.Count == 0)
            return null;

        var arrayMesh = new ArrayMesh();
        ArrayMesh? decalMesh = null, edgeMesh = null;
        for (int rank = 0; rank < groups.Count; rank++)
        {
            var (materialIndex, priority, noClutter, doubleSided, pass, polys) = groups[rank];
            // A group whose every polygon was omitted holds its rank and builds nothing.
            if (polys.Count == 0)
                continue;
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            // A paint's every polygon carries UV2, zero where it keeps the paint, so the surface has one format.
            bool floor = Ground != null && pass == 0 && !clutterFade && !glowSprite && cylAxis == CylAxis.None && !billboardMesh
                && materialIndex >= 0 && materialIndex < _gamez.Materials.Count && Ground.Paints(_gamez.Materials[materialIndex].TextureName);
            foreach (var poly in polys)
                EmitPolygon(st, mesh, poly, offset, PassUvs(poly, pass),
                    _gamez.VertexColorsRestateMaterialColor(poly, materialIndex), DebugClutterFlag, floor ? Ground!.Uv2Of(node, poly) : null,
                    pass > 0 ? poly.OverlayPasses![pass - 1].Alphas : null);
            // Wrapping is what produces the hairline seams on a surface mapped once (see ClampFor).
            var (clampUv, edgeClamp) = ClampFor(UvAxesWithinUnitSquare(polys, pass), scroll);

            // The glow/cylindrical paths take only the full clamp: their quads' UVs are
            // authored inside the unit square, so the partial case cannot arise there. They also
            // carry no clutter fade: no 3D decoration in the install is a glow or a facade.
            var surfaceMaterial = glowSprite ? GetGlowMaterial(materialIndex, fogged, clampUv)
                : cylAxis != CylAxis.None ? GetCylindricalMaterial(materialIndex, cylAxis, lit, fogged, clampUv)
                : GetMaterial(materialIndex, priority, rank, noClutter, doubleSided, scroll, clampUv, lit, fogged, pass, edgeClamp, clutterFade,
                    groundLayer: _fullbright && !clutterFade && !forceLit && !doubleSided && !billboardMesh && LiesFlat(mesh, polys), floor: floor);
            if (!CountSurface(surfaceMaterial, clampUv, edgeClamp))
                continue;
            // What SurfaceTool.Commit does, with the arrays kept for the world's merge. Commit adds
            // no surface for a group that emitted no triangle, so neither does this.
            var arrays = st.CommitToArrays();
            if (arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length == 0)
                continue;
            // A clutter decoration's copy has no decal instance to carry one, so it keeps its own.
            bool decal = SplitsShadowDecals && !clutterFade && !glowSprite && cylAxis == CylAxis.None && IsShadowDecal(materialIndex);
            bool edge = !decal && _gamez.Generated?.EdgeMaterials?.Contains(materialIndex) == true;
            var target = decal ? decalMesh ??= new ArrayMesh() : edge ? edgeMesh ??= new ArrayMesh() : arrayMesh;
            target.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            target.SurfaceSetMaterial(target.GetSurfaceCount() - 1, surfaceMaterial);
            if (_fullbright)
            {
                if (!_builtArrays.TryGetValue(target, out var kept))
                    _builtArrays[target] = kept = new List<Godot.Collections.Array>();
                kept.Add(arrays);
            }
        }
        if (decalMesh != null)
        {
            // Both boxed as the whole mesh, so each blend sorts at the depth it had in one instance.
            var whole = arrayMesh.GetSurfaceCount() > 0 ? arrayMesh.GetAabb().Merge(decalMesh.GetAabb()) : decalMesh.GetAabb();
            arrayMesh.CustomAabb = whole;
            decalMesh.CustomAabb = whole;
            _decalMeshes[arrayMesh] = decalMesh;
        }
        if (edgeMesh != null)
            _edgeMeshes[arrayMesh] = edgeMesh;
        return arrayMesh;
    }

    // Counts one surface into the clamp and transparency census, and says whether it is built: false
    // for a class HiddenAlpha leaves out. Original and replacement surfaces both pass through here.
    // ⚠ Drop the surface, never hide the instance; the classes isolate from each other, not the world.
    private bool CountSurface(Material material, bool clampUv, UvClampAxes edgeClamp)
    {
        if (clampUv)
            ClampedSurfaceTotal++;
        else if (edgeClamp != UvClampAxes.None)
            EdgeClampedSurfaceTotal++;
        var alpha = _materialAlpha.TryGetValue(material, out var known) ? known : TransparencyClass.None;
        if (alpha == TransparencyClass.BlendSurface)
            BlendSurfaceCount++;
        if (alpha == TransparencyClass.BlendSurface && material.RenderPriority == GroundLayerRenderPriority)
            GroundLayerSurfaceCount++;
        else if (alpha == TransparencyClass.ScissorSurface)
            ScissorSurfaceCount++;
        return alpha == TransparencyClass.None || !HiddenAlpha.HasFlag(alpha);
    }

    // The UV scroll rate for one model: the caller's per-model override if it has one, else the
    // model's own texture_scroll field. The two are the same setting read at two different times,
    // the engine's Object3DSetScroll writes this field, so a chapter's tex_fx.gw rates are already
    // baked into the shipped gamez while the per-mission ones can only be applied at load.
    private Vector2 EffectiveScroll(GameZMesh mesh, int meshIndex) =>
        _scrollOverrides != null && _scrollOverrides.TryGetValue(meshIndex, out var rate)
            ? rate
            : mesh.TextureScroll;

    private bool IsShadowDecal(int materialIndex) =>
        materialIndex >= 0 && materialIndex < _gamez.Materials.Count
        && ShadowDecalTextures.Contains(TextureStem(_gamez.Materials[materialIndex].TextureName));

    // A polygon the original draws nothing at all for: its material names a texture the retail data
    // lacks AND this chapter's archive cannot resolve it. Dropped before grouping, so no surface,
    // no material and no fallback card is built for it. ⚠ The resolve half lives in
    // TextureArchive.IsAbsentAndUndrawn and is what keeps the seven chapters that DO ship cloud1/
    // cloud2 drawing them; a name-only test here would strip their skydomes too.
    private bool DrawsNothing(int materialIndex) =>
        materialIndex >= 0 && materialIndex < _gamez.Materials.Count
        && _gamez.Materials[materialIndex].TextureName is { } texName
        && _textures.IsAbsentAndUndrawn(texName);

    // True if any of the mesh's polygons is skinned with a billboard (cloud-sprite) texture.
    private bool UsesBillboardTexture(GameZMesh mesh)
    {
        if (_billboardTexture == null)
            return false;
        foreach (var poly in mesh.Polygons)
        {
            if (poly.MaterialIndex < 0 || poly.MaterialIndex >= _gamez.Materials.Count)
                continue;
            var tex = _gamez.Materials[poly.MaterialIndex].TextureName;
            if (tex != null && _billboardTexture(tex))
                return true;
        }
        return false;
    }

    // A glow flare SPRITE, the lamp and beacon light quads: billboards fully toward the camera,
    // never night-dimmed, since a light source is not lit scenery. That is ClassifyBillboard's
    // Spherical case minus the cloud sprites, which are routed through _billboardTexture instead.
    // ⚠ The legacy branch (one polygon plus a "flare"-ish texture name) is not the real rule. It
    // under-matches, and is kept only so the documented v0.6.1 rollback still works.
    private bool IsGlowSpriteMesh(GameZMesh mesh)
    {
        if (ClassifyBillboard(mesh) is { } kind)
            return kind == BillboardKind.Spherical && !UsesBillboardTexture(mesh);

        // Legacy fallback (no ModelType data in this extraction).
        if (_glowTexture == null || mesh.Polygons.Count != 1)
            return false;
        var poly = mesh.Polygons[0];
        if (poly.MaterialIndex < 0 || poly.MaterialIndex >= _gamez.Materials.Count)
            return false;
        var tex = _gamez.Materials[poly.MaterialIndex].TextureName;
        return tex != null && _glowTexture(tex);
    }

    // A glow flare is a light source: its shader never applied csky_world_light in the first
    // place, so the model's `lighting` flag has no term to gate here and is not part of the key.
    private Material GetGlowMaterial(int materialIndex, bool fogged, bool clampUv)
    {
        var key = (materialIndex, fogged, clampUv);
        if (_glowMaterialCache.TryGetValue(key, out var cached))
            return cached;
        var texName = _gamez.Materials[materialIndex].TextureName;
        var tex = texName != null ? Resolve(texName) : null;
        Material mat;
        if (tex != null)
        {
            var keyed = KeyedBackdrop(texName!, tex);
            var billboard = BillboardMaterial(keyed != null && GraphicsMode.Enhanced ? keyed : tex, blend: true,
                scissor: false, glow: true, lit: true, fogged: fogged, clampUv: clampUv);
            if (keyed != null)
            {
                var shader = GetBillboardShader(true, false, true, true, fogged, clampUv);
                NoteKeyed(new KeyedSwap(billboard, shader, tex, true, false, shader, keyed));
            }
            RegisterCycle(_gamez.Materials[materialIndex], billboard); // same albedo_tex, see GetCylindricalMaterial
            mat = billboard;
        }
        else
        {
            mat = GetMaterial(materialIndex, 0, 0, noClutter: false, doubleSided: true, lit: true, fogged: fogged);
        }
        _glowMaterialCache[key] = mat;
        return mat;
    }

    private Material GetCylindricalMaterial(int materialIndex, CylAxis axis, bool lit, bool fogged, bool clampUv)
    {
        var key = (materialIndex, (int)axis, lit, fogged, clampUv);
        if (_cylindricalMaterialCache.TryGetValue(key, out var cached))
            return cached;
        var texName = _gamez.Materials[materialIndex].TextureName;
        var tex = texName != null ? Resolve(texName) : null;
        Material mat;
        if (tex != null)
        {
            bool blend = _textures.LastHadAlpha && _textures.LastAlphaIsSoft;
            bool scissor = _textures.LastHadAlpha && !blend;
            var (plainTex, plainBlend, plainScissor) = (tex, blend, scissor);
            var keyed = KeyedBackdrop(texName!, tex);
            if (keyed != null && GraphicsMode.Enhanced)
                (tex, blend, scissor) = (keyed, true, false);
            bool glow = texName != null && _glowTexture != null && _glowTexture(texName);
            var billboard = CylindricalBillboardMaterial(tex, axis, blend, scissor, glow, lit, fogged, clampUv);
            if (keyed != null)
            {
                NoteKeyed(new KeyedSwap(billboard,
                    GetCylindricalShader(axis, plainBlend, plainScissor, glow, lit, fogged, clampUv), plainTex, plainBlend, plainScissor,
                    GetCylindricalShader(axis, true, false, glow, lit, fogged, clampUv), keyed));
            }
            // A billboard shader samples the same albedo_tex, so a flipbook drives it identically,
            // and the fire cycles land HERE rather than on the bias path: fire1/fire2/flame01 are
            // all Facade/CylindricalY meshes (EffectCycles).
            RegisterCycle(_gamez.Materials[materialIndex], billboard);
            mat = billboard;
        }
        else
        {
            mat = GetMaterial(materialIndex, 0, 0, noClutter: false, doubleSided: true, lit: lit, fogged: fogged);
        }
        _cylindricalMaterialCache[key] = mat;
        return mat;
    }

    // The keyed copy when KeyedBackdropTexture names this texture and it carries no alpha, else
    // null. ⚠ Call it straight after Resolve; it reads the archive's LastHadAlpha.
    private ImageTexture? KeyedBackdrop(string texName, ImageTexture tex)
    {
        if (KeyedBackdropTexture == null || _textures.LastHadAlpha || !KeyedBackdropTexture(texName))
            return null;
        if (!_keyedBackdrops.TryGetValue(texName, out var keyed))
            _keyedBackdrops[texName] = keyed = ColorKeyed(tex);
        return keyed;
    }

    private Material GetMaterial(int materialIndex, int priority, int rank, bool noClutter, bool doubleSided,
        Vector2 scroll = default, bool clampUv = false, bool lit = true, bool fogged = true, int pass = 0,
        UvClampAxes edgeClamp = UvClampAxes.None, bool clutterFade = false, bool groundLayer = false, bool floor = false)
    {
        rank = Math.Min(rank, SurfaceRankCap);
        var key = (materialIndex, priority, rank, noClutter, doubleSided, scroll.X, scroll.Y, clampUv, edgeClamp, lit, fogged, pass, clutterFade, Tint, floor);
        if (!_materialCache.TryGetValue(key, out var mat))
        {
            mat = BuildMaterial(materialIndex, priority, rank, noClutter, doubleSided, scroll, clampUv, lit, fogged, pass, edgeClamp, clutterFade, floor);
            _materialCache[key] = mat;
        }
        if (!groundLayer || AlphaOf(mat) != TransparencyClass.BlendSurface || OnBlendList(materialIndex))
            return mat;
        if (!_groundLayerCache.TryGetValue(key, out var layered))
        {
            layered = BuildMaterial(materialIndex, priority, rank, noClutter, doubleSided, scroll, clampUv, lit, fogged, pass, edgeClamp, clutterFade, floor);
            layered.RenderPriority = GroundLayerRenderPriority;
            FollowSlab(layered, 0);
            _groundLayerCache[key] = layered;
        }
        return layered;
    }

    // A texture the caller's blend list names (the world's cloud deck and sky) rather than the
    // archive's soft-alpha verdict. The deck lies flat and blends, but it hangs in the air, and a card
    // below it must not paint over it.
    private bool OnBlendList(int materialIndex) =>
        _blendTexture != null && materialIndex >= 0 && materialIndex < _gamez.Materials.Count
        && _gamez.Materials[materialIndex].TextureName is { } texName && _blendTexture(texName);

    // The archive lookup every material goes through, plus the caller's optional substitution
    // (aircraft paint). ⚠ Find() must still run even when a substitute exists: it is what sets
    // LastHadAlpha/LastAlphaIsSoft, which the blend/scissor choice reads.
    // ⚠ A substitute must keep the original's alpha class (opaque, cutout or soft); the
    // blend/scissor decision is already made from the archive's classification.
    private ImageTexture? Resolve(string texName)
    {
        var tex = _textures.Find(texName);
        // A drop-in colour is the answer the run was launched to get; a composited paint scheme
        // would paint straight over it and the aircraft would be the one thing the census misses.
        if (_textureSubstitute != null && !TextureDropIn.Covers(texName))
        {
            return _textureSubstitute(texName, tex);
        }
        return tex;
    }

    // Registers a built material against its source's flipbook. ⚠ Call this per BUILT material, not
    // per source material: the cache key lets one cycling source produce several ShaderMaterials,
    // and each needs its own frame swaps. Frames resolve now, while the TextureArchive is open.
    private void RegisterCycle(GameZMaterial src, ShaderMaterial mat)
    {
        if (Cycler == null || src.CycleTextures.Count < 2)
            return;
        var frames = new List<ImageTexture>(src.CycleTextures.Count);
        foreach (var name in src.CycleTextures)
        {
            if (Resolve(name) is not { } frame)
                return; // an incomplete flipbook would strobe a hole; leave it static instead
            frames.Add(frame);
        }
        Cycler.Add(mat, frames, src.CycleSpeed, src.CycleLooping, src.TextureName ?? "?");
    }

    private Material BuildMaterial(int materialIndex, int priority, int rank, bool noClutter, bool doubleSided,
        Vector2 scroll, bool clampUv, bool lit, bool fogged, int pass, UvClampAxes edgeClamp = UvClampAxes.None,
        bool clutterFade = false, bool floor = false)
    {
        var src = materialIndex >= 0 && materialIndex < _gamez.Materials.Count
            ? _gamez.Materials[materialIndex]
            : null;

        if (src?.TextureName is { } texName)
        {
            var tex = Resolve(texName);
            if (tex == null)
            {
                // Data gaps (pir_spinner, barngrill) draw gray like the original; a failed lookup stays magenta.
                // ⚠ Keep this on the generated shader: a StandardMaterial3D drops sidedness, fog and
                // csky_opacity, so a dormant hull's piece would still draw.
                var fallback = TextureArchive.IsKnownAbsent(texName)
                    ? new Color(0.5f, 0.5f, 0.5f)
                    : Colors.Magenta;
                return BiasMaterial(priority, rank, noClutter, doubleSided, null, fallback, blend: false,
                    scissor: false, scroll: Vector2.Zero, clampUv: false, lit: lit, fogged: fogged,
                    pass: pass, clutterFade: clutterFade);
            }

            // Soft-alpha textures (shadow decals, clouds, prop blur, waterfalls, smoke, detected
            // from the pixels) and the caller's explicit blend list alpha-blend; every other alpha
            // texture scissors to a hard cutout, which is right for fences, trees and railings.
            bool blend = _textures.LastHadAlpha
                && (_textures.LastAlphaIsSoft || (_blendTexture != null && _blendTexture(texName)));
            bool scissor = _textures.LastHadAlpha && !blend;
            var (plainTex, plainBlend, plainScissor) = (tex, blend, scissor);
            var keyed = KeyedBackdrop(texName, tex);
            // Enhanced draws a soft-alpha world surface from an edge-filled copy. The faithful path and
            // the camera-facing sprites keep the archive's texture.
            ImageTexture? filled = null;
            if (keyed == null && blend && _textures.LastAlphaIsSoft && !(_billboardTexture != null && _billboardTexture(texName))
                && !_edgeFilled.TryGetValue(texName, out filled))
            {
                _edgeFilled[texName] = filled = SharedEdgeFilled(tex);
            }
            if (keyed != null && GraphicsMode.Enhanced)
                (tex, blend, scissor) = (keyed, true, false);
            // Cloud sprites face the camera and take a billboard material: no depth bias, since a
            // free-floating sprite has nothing coplanar to fight, but the SAME cylindrical fog, so
            // they fade into the fog wall instead of punching through it as crisp white.
            if (_billboardTexture != null && _billboardTexture(texName))
            {
                var billboard = BillboardMaterial(tex, blend, scissor, glow: false, lit: lit, fogged: fogged, clampUv: clampUv);
                RegisterCycle(src, billboard); // same albedo_tex, see GetCylindricalMaterial
                if (keyed != null)
                {
                    NoteKeyed(new KeyedSwap(billboard,
                        GetBillboardShader(plainBlend, plainScissor, false, lit, fogged, clampUv), plainTex, plainBlend, plainScissor,
                        GetBillboardShader(true, false, false, lit, fogged, clampUv), keyed));
                }
                // Enhanced only: the placed clouds draw the fuller rendered pool, tinted by this
                // mask's own colour. The faithful path never reaches the pool.
                var pooled = new PooledSwap(billboard, texName,
                    GetBillboardShader(plainBlend, plainScissor, false, lit, fogged, clampUv),
                    new Lazy<ModeShader>(() => GetBillboardShader(keyed != null || plainBlend, keyed == null && plainScissor, false, lit, fogged, clampUv, pooled: true)));
                _pooledSwaps.Add(pooled);
                if (GraphicsMode.Enhanced)
                    DrawPool(pooled);
                return billboard;
            }
            bool water = ClassifySurface(texName) == "water";
            bool oceanBase = water && !blend && !scissor && IsOceanBaseTexture(texName);
            bool oceanSurf = water && IsSurfTexture(texName);
            bool paintedCoast = IsPaintedCoastTexture(texName);
            var drawn = filled != null && GraphicsMode.Enhanced ? filled : tex;
            var textured = BiasMaterial(priority, rank, noClutter, doubleSided, drawn, null, blend, scissor, scroll, clampUv, lit, fogged, pass, edgeClamp, clutterFade, water, oceanBase,
                oceanSurf: oceanSurf, paintedCoast: paintedCoast, floor: floor ? texName : null, normal: _textures.NormalOf(texName), detail: _textures.DetailOf(texName));
            // The texture alone follows the mode. The shader is the surface's own under either.
            if (filled != null)
                _edgeFilledSwaps.Add((textured, tex, filled));
            // Opaque under Original, where a priority only orders the opaque pass.
            if (paintedCoast && !water && !blend && !scissor)
                textured.RenderPriority = CoastRampRenderPriority;
            // The glTF export names its material from this, so a pack built from it maps back here.
            textured.ResourceName = texName;
            if (keyed != null)
            {
                bool scrolls = scroll != Vector2.Zero;
                NoteKeyed(new KeyedSwap(textured,
                    GetBiasShader(!_fullbright, true, plainBlend, plainScissor, doubleSided, scrolls, clampUv, lit, fogged, clutterFade, water),
                    plainTex, plainBlend, plainScissor,
                    GetBiasShader(!_fullbright, true, true, false, doubleSided, scrolls, clampUv, lit, fogged, clutterFade, water),
                    keyed));
            }
            _texturedMaterials.Add((textured, texName)); // for a live repaint, see Repaint()
            RegisterCycle(src, textured);
            return textured;
        }

        var color = src?.Color ?? Colors.White;
        return BiasMaterial(priority, rank, noClutter, doubleSided, null, color, blend: color.A < 1f, scissor: false,
            scroll: Vector2.Zero, clampUv: false, lit: lit, fogged: fogged, pass: pass, clutterFade: clutterFade);
    }

    // Keeps a sky sprite's two looks, and puts the standing mode's on its material.
    private void NoteKeyed(KeyedSwap swap) => _keyedSwaps.Add(swap);

    // Puts a placed cloud on the rendered pool. The mask's tint is read on the first Enhanced draw,
    // so a faithful session never decodes it. A missing pool or an empty mask keeps the sprite.
    private void DrawPool(PooledSwap swap)
    {
        swap.Tint ??= CloudPuffs.MaskTint(_textures.FindImage(swap.TexName, authored: true)) ?? Colors.Transparent;
        if (CloudPuffs.Far() is not { } pool || swap.Tint == Colors.Transparent)
            return;
        ShaderTwins.Follow(swap.Material, swap.PooledShader.Value);
        CloudPuffs.Apply(swap.Material, pool, swap.Tint.Value);
    }

    // Records the verdict a world material's shader was generated for. Every constructor that can
    // make a blended or scissored surface calls it. The depth_draw_never variants live on the
    // billboard shaders, so a census reaching only the bias path would call them opaque.
    private void NoteAlpha(Material mat, bool blend, bool scissor)
    {
        bool wasBlend = AlphaOf(mat) == TransparencyClass.BlendSurface;
        _materialAlpha[mat] = blend ? TransparencyClass.BlendSurface
            : scissor ? TransparencyClass.ScissorSurface : TransparencyClass.None;
        // A sky sprite's live mode switch turns a cutout into a blend, which takes the default back.
        if (scissor)
            mat.RenderPriority = CutoutRenderPriority;
        else if (mat.RenderPriority == CutoutRenderPriority)
            mat.RenderPriority = 0;
        // The cockpit pass draws in its own viewport, which holds no slab, so its panel keeps its order.
        if (NoAlphaCoverage)
            return;
        if (blend && !wasBlend)
        {
            lock (Blended)
                Blended.Add(mat.GetInstanceId());
        }
        if (blend || wasBlend)
            FollowSlab(mat, 0);
    }

    // Moves a blended material from priority `was` to the slab's, and veils it only while it draws there.
    // The ground layer, a cutout and the stereo interior hold another priority and keep it.
#pragma warning disable SA1204
    private static void FollowSlab(Material mat, int was)
    {
        if (mat is not ShaderMaterial shaded)
            return;
        if (mat.RenderPriority == was)
            mat.RenderPriority = _overSlabPriority;
        shaded.SetShaderParameter("over_slab", _overSlabPriority != 0 && mat.RenderPriority == _overSlabPriority);
    }

#pragma warning disable SA1202
    /// <summary>Has <paramref name="copy"/>, a duplicate of <paramref name="source"/> holding its priority,
    /// follow the slab as its source does. A fading effect wears such a copy.</summary>
    internal static void FollowSlabAs(Material source, Material copy)
    {
        lock (Blended)
        {
            if (Blended.Contains(source.GetInstanceId()))
                Blended.Add(copy.GetInstanceId());
        }
    }
#pragma warning restore SA1202
#pragma warning restore SA1204

    // A ShaderMaterial that pulls the geometry toward the eye (or pushes it away, negative
    // priority) by a fraction of its view distance.
    // The per-node draw-order term is added at instance level (see BuildSubtree).
    private ShaderMaterial BiasMaterial(int priority, int rank, bool noClutter, bool doubleSided, ImageTexture? tex,
        Color? color, bool blend, bool scissor, Vector2 scroll, bool clampUv, bool lit, bool fogged, int pass = 0,
        UvClampAxes edgeClamp = UvClampAxes.None, bool clutterFade = false, bool water = false, bool oceanBase = false,
        bool replacement = false, bool oceanSurf = false, bool paintedCoast = false, string? floor = null, ImageTexture? normal = null, float detail = 0f)
    {
        // Only a textured surface can scroll its UVs (a Colored material has no sampler).
        bool scrolls = tex != null && scroll != Vector2.Zero;
        if (tex == null)
            edgeClamp = UvClampAxes.None;
        // The floor samples the unclamped UV through a repeating sampler, which a seamless floor allows under a clamped
        // paint. A paint that scrolls or blends keeps its own arm.
        bool cityFloor = floor != null && Ground != null && tex != null && !blend && !scissor && !scrolls && !water && !XrPreciseInterior;
        // Only the generated ground carries a normal map (TextureArchive.NormalOf), so no chapter surface's key moves.
        bool groundNormal = normal != null && tex != null && !blend && !scissor && !scrolls && !water && !XrPreciseInterior;
        var mat = ShaderTwins.Follow(new ShaderMaterial(), GetBiasShader(shaded: !_fullbright, textured: tex != null,
            blend, scissor, doubleSided, scrolls, clampUv && tex != null, lit, fogged, clutterFade, water, oceanBase,
            replacement, oceanSurf, paintedCoast, cityFloor, groundNormal));
        if (cityFloor)
            Ground!.Bind(mat, floor!);
        // Set under either mode: the Original text declares no such uniform, and a switch to Enhanced finds it.
        if (groundNormal)
        {
            mat.SetShaderParameter("ground_normal_tex", normal!);
            mat.SetShaderParameter("ground_detail", detail);
        }
        NoteAlpha(mat, blend, scissor);
        if (XrPreciseInterior)
            _interiorPlaced.Add(mat.GetInstanceId());
        if (XrPreciseInterior && (blend || XrUnderInterior))
        {
            mat.RenderPriority = XrInteriorBlendPriority;
            FollowSlab(mat, 0);
        }
        float bias = Mathf.Clamp(priority * DepthBiasPerLevel, -0.05f, 0.05f) + rank * SurfaceRankBias;
        if (noClutter)
            bias += NoClutterLayerBias;
        // An overlay pass shares its base's priority and no_clutter flag by construction, it is
        // the same polygon, so this term is the whole of what puts it in front (OverlayPassBias).
        bias += pass * OverlayPassBias;
        bias = Mathf.Clamp(bias * DepthBiasScale, -MaxScaledBias, MaxScaledBias);
        mat.SetShaderParameter("depth_bias", bias);
        // Written under either mode. The faithful shader declares no such uniform and ignores it,
        // and a live switch to Enhanced finds it already on the material.
        if (!_fullbright && ShadowLookupOffset != 0f)
            mat.SetShaderParameter("shadow_lookup_offset", ShadowLookupOffset);
        if (tex != null)
            mat.SetShaderParameter("albedo_tex", tex);
        if (color is { } c)
            mat.SetShaderParameter("albedo_color", c);
        if (scrolls)
            mat.SetShaderParameter("scroll_rate", scroll);
        // Read by the Enhanced texts that take these as uniforms, both true by default; the faithful text ignores them.
        if (!fogged)
            mat.SetShaderParameter("world_fogged", false);
        if (!lit)
            mat.SetShaderParameter("aircraft_lit", false);
        // Half a texel keeps every bilinear tap inside the texture without cropping any
        // visible content: sampling at exactly the inset returns the pure edge texel.
        // A sampler-clamped surface carries both insets too: the Enhanced text clamps it in the shader.
        var insetAxes = clampUv ? UvClampAxes.Both : edgeClamp;
        if (tex != null && insetAxes != UvClampAxes.None)
            mat.SetShaderParameter("uv_edge_inset", new Vector2(
                insetAxes.HasFlag(UvClampAxes.U) ? 0.5f / tex.GetWidth() : NoEdgeClamp,
                insetAxes.HasFlag(UvClampAxes.V) ? 0.5f / tex.GetHeight() : NoEdgeClamp));
        return mat;
    }

    // `lit` / `fogged` are authored render flags that select Original's shader VARIANTS, not a uniform. A lit,
    // fogged surface then emits the shader text it always did, free of a mix()'s float rounding.
    // Key bits: 1-64 the flags, 128 !lit, 256 !fogged, 512/1024 unused, 2048 clutterFade. 2^27, 2^28 the tint, 2^29 the city floor, 2^30 the ground normal. Then
    // 4096 DebugClutterFlag, 8192 the interior floor, 16384 water, 32768 sun, 65536 gamma blend, 131072 NoAlphaCoverage, 262144 race ghost, 524288 base sea. Then
    // 1048576 stereo interior, 2097152 stereo ghost, 4194304 under the interior, 8388608 pack surface, 16777216 no shadow, 33554432 surf ring, 67108864 painted coast.
    // ⚠ Keep the graphics mode out of the key: each key holds one shader per mode (ShaderTwins).
    private ModeShader GetBiasShader(bool shaded, bool textured, bool blend, bool scissor, bool doubleSided,
        bool scroll, bool clampUv, bool lit, bool fogged,
        bool clutterFade = false, bool water = false, bool oceanBase = false, bool replacement = false,
        bool oceanSurf = false, bool paintedCoast = false, bool cityFloor = false, bool groundNormal = false)
    {
        // Only a lit world surface can take the water arm, and only a shaded one the sun term.
        water &= !shaded && lit;
        oceanBase &= water;
        oceanSurf &= water;
        // A painted coast is land as often as water, so its hide stands apart from the water arm.
        paintedCoast &= !shaded;
        bool sunVertexLit = shaded && _sunVertexLit;
        bool raceGhost = shaded && RaceGhostShader;
        // Only a blending surface has an alpha to correct; a scissor compares against a fixed 0.5
        // and moving its alpha would move the cutout silhouette instead of the composite.
        bool gammaBlend = blend && GammaBlendAlpha;
        bool debugClutter = DebugClutterFlag;
        bool noAlphaCoverage = NoAlphaCoverage;
        bool xrInterior = XrPreciseInterior;
        bool underInterior = xrInterior && XrUnderInterior;
        // The stereo text sets the ghost's dither at the surface's depth; a launch's path never changes.
        bool stereoGhost = raceGhost && StereoFacing.Live;
        // Only the fullbright or world-lit arms of the dome and the deck take a tune's tint.
        var tint = shaded ? SurfaceTint.None : Tint;
        bool interiorFloor = shaded && InteriorAmbientFloor;
        int key = (shaded ? 1 : 0) | (textured ? 2 : 0) | (blend ? 4 : 0) | (scissor ? 8 : 0) | (doubleSided ? 16 : 0)
            | (scroll ? 32 : 0) | (clampUv ? 64 : 0) | (lit ? 0 : 128) | (fogged ? 0 : 256)
            | (clutterFade ? 2048 : 0) | (debugClutter ? 4096 : 0) | (interiorFloor ? 8192 : 0)
            | (water ? 16384 : 0) | (sunVertexLit ? 32768 : 0) | (gammaBlend ? 65536 : 0)
            | (noAlphaCoverage ? 131072 : 0) | (raceGhost ? 262144 : 0) | (oceanBase ? 524288 : 0)
            | (xrInterior ? 1048576 : 0)
            | (stereoGhost ? 2097152 : 0) | (underInterior ? 4194304 : 0) | (replacement ? 8388608 : 0)
            | (NoShadowReceive ? 16777216 : 0) | (oceanSurf ? 33554432 : 0) | (paintedCoast ? 67108864 : 0)
            | ((int)tint << 27) | (cityFloor ? 1 << 29 : 0) | (groundNormal ? 1 << 30 : 0);
        bool noShadowReceive = NoShadowReceive;
        ShaderTwins.EnsureCurrent();
        if (!BiasShaders.TryGetValue(key, out var twins))
        {
            BiasShaders[key] = twins = ShaderTwins.Make(() => BiasShaderCode(shaded, textured, blend, scissor,
                doubleSided, scroll, clampUv, lit, fogged, clutterFade, water, sunVertexLit, gammaBlend,
                debugClutter, noAlphaCoverage, raceGhost, oceanBase, xrInterior, stereoGhost, underInterior, replacement,
                noShadowReceive, oceanSurf, paintedCoast, tint, cityFloor, interiorFloor, groundNormal),
                "world", $"world:{key:x}");
        }
        return twins;
    }

    // The generators below are static so a recipe in ShaderTwins holds no builder alive. They stay
    // beside their getters, which costs one SA1204 suppression per block.
#pragma warning disable SA1204
    // The bias shader's text under the current graphics mode. A pure function of its arguments and
    // GraphicsMode.Enhanced, so ShaderTwins can write it again under either mode.
    private static string BiasShaderCode(bool shaded, bool textured, bool blend, bool scissor, bool doubleSided,
        bool scroll, bool clampUv, bool lit, bool fogged, bool clutterFade, bool water,
        bool sunVertexLit, bool gammaBlend, bool debugClutter, bool noAlphaCoverage, bool raceGhost,
        bool oceanBase, bool xrInterior, bool stereoGhost, bool underInterior = false, bool replacement = false,
        bool noShadowReceive = false, bool oceanSurf = false, bool paintedCoast = false, SurfaceTint tint = SurfaceTint.None,
        bool cityFloor = false, bool interiorFloor = false, bool groundNormal = false)
    {
        // Enhanced only, so the Original text of a paint is the text it always was.
        bool floorArm = cityFloor && GraphicsMode.Enhanced && textured && !xrInterior;
        // Enhanced mode only: a world surface authored `lighting: true` shades under the real scene
        // lights off its decoded normals. `lighting: false` is self-lit by intent and keeps the
        // fullbright arm, so `fullbright` rather than `!shaded` selects the terms that arm owns.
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

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("shader_type spatial;");
        // Sidedness: the source's visible side is the CCW loop, which is Godot's BACK face, so
        // single-sided source polygons take cull_front (docs/formats/gotchas.md).
        sb.Append(doubleSided
            ? "render_mode skip_vertex_transform, cull_disabled"
            : "render_mode skip_vertex_transform, cull_front");
        if (fullbright || sunLit)
            sb.Append(", unshaded");
        if (coverage)
            sb.Append(CoverageMode);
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
            sb.AppendLine($"stencil_mode read, compare_not_equal, {XrInteriorStencil};");
        else if (xrInterior && !blend)
            sb.AppendLine($"stencil_mode write, compare_always, {XrInteriorStencil};");
        sb.AppendLine("uniform float depth_bias = 0.0;");
        if (xrInterior)
            sb.AppendLine(XrInteriorGlobals);
        if (shaded && !sunLit && GraphicsMode.Enhanced)
            sb.AppendLine("uniform float shadow_lookup_offset = 0.0;");
        // The shared ordered instance-uniform block; this shader always carries instance uniforms,
        // so it always takes the full preamble, see the contract in the .gdshaderinc. `csky_fog_on`
        // is a per-instance runtime fog opt-out that nothing sets to 0 today.
        sb.AppendLine(InstanceUniformsInclude);
        // Distance fog + the per-mission SUNLIGHT dimming.
        sb.AppendLine(AtmosphereInclude);
        // The stereo interior's frame is the XR origin's, not the world's, and it never draws at the slab's priority.
        bool slabVeil = blend && GraphicsMode.Enhanced && !xrInterior;
        if (slabVeil)
            sb.AppendLine(SlabVeilDecl);
        // The clutter variant only: the authored far fade off the MultiMesh custom data. A discard
        // in the fragment stage is what keeps this out of every world shader.
        // Enhanced only: a night zone darkens the clutter toward its fog over the extended reach.
        bool clutterDark = clutterFade && fogText && GraphicsMode.Enhanced;
        if (fogUniform)
            sb.AppendLine("uniform bool world_fogged = true;");
        if (clutterFade)
        {
            sb.AppendLine(ClutterFadeInclude);
            sb.AppendLine("varying flat float v_clutter_alpha;");
        }
        if (clutterDark)
            sb.AppendLine("varying flat float v_clutter_dark;");
        // The race ghost reuses the clutter fade's dither; the include guard admits it once.
        if (raceGhost)
        {
            sb.AppendLine(ClutterFadeInclude);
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
            sb.AppendLine(LightsInclude);
        if (oceanHide || coastFade || groundSwash)
            sb.AppendLine(OceanInclude);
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
            sb.AppendLine(TerrainShadowInclude);
            sb.AppendLine("varying vec3 v_terrain_pos;");
        }
        // An Enhanced aircraft takes the same light(), its share read per vertex. The shadows' cells dwarf a
        // plane, and splitscreen and the Deck would pay per fragment.
        bool planeShadow = shaded && !sunLit && GraphicsMode.Enhanced && ShadowQualitySetting.TerrainShadows;
        if (planeShadow)
        {
            sb.AppendLine(TerrainShadowInclude);
            sb.AppendLine("varying float v_plane_sun;");
            // The cockpit pass's eye (CockpitOverlay), zero for a plane drawn in the world itself.
            if (!xrInterior)
                sb.AppendLine("uniform vec3 light_origin = vec3(0.0);");
        }
        bool liftedInterior = interiorFloor && GraphicsMode.Enhanced;
        if (liftedInterior)
            sb.AppendLine($"global uniform vec3 {InteriorLiftParam};");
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
            // Anisotropic mipmap filtering: the world is viewed at grazing angles from the air,
            // where isotropic selection blurs the ground to mush, and no higher-resolution archive
            // exists to fix it with (docs/formats/README.md on the rtexture tiers).
            sb.AppendLine("uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, "
                + (samplerClamp ? "repeat_disable;" : "repeat_enable;"));
            // The chapter's own mip LOD bias, one global because the original's is one device
            // render state a chapter sets once (docs/org/textures.md).
            sb.AppendLine(MipBiasInclude);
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
            sb.AppendLine(TimeInclude);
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
        // GAMMA space, so linearising the vertex colour first reproduces that product
        // (docs/formats/gotchas.md). A linear multiply washes out every baked-dark corner.
        if (!shaded || sunLit || gammaBlend || aircraftPoint)
            sb.AppendLine(SrgbInclude);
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
        string modelAt = xrInterior ? " + " + XrOriginGlobal : "";
        // ⚠ Hide per fragment, never by collapsing vertices. A water ramp rising off the sea (C2, C5)
        // would stretch to its model origin. The colliders stay flat. The hide reads the ocean's mask
        // at the fragment's world X/Z, so a sheet shown after the bake still draws.
        string oceanVertex = oceanHide || swash || groundSwash ? "    v_ocean_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;\n" : "";
        string terrainVertex = terrainShadow ? "    v_terrain_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;\n" : "";
        // Where the model frame's origin stands in the world: the XR origin, else the cockpit pass's eye or zero.
        string originAt = xrInterior ? XrOriginGlobal : "light_origin";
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
                    + PhotoEyeReach.ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture) + "\n"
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
        // A spyglass disc draws no ocean (FlatSeaEye), so the sheet, the ring and the painted coasts stay whole there.
        if (oceanHide)
            sb.AppendLine($"    if (!{FlatSeaEye} && csky_ocean_hides_sea(v_ocean_pos)) {{ discard; }}");
        if (clutterFade)
            sb.AppendLine("    if (!csky_clutter_dither_keep(FRAGCOORD.xy, v_clutter_alpha)) { discard; }");
        if (raceGhost)
            sb.AppendLine(stereoGhost ? RaceGhost.StereoFragmentLine : RaceGhost.FragmentLine);
        // Shaded (planes) keeps raw COLOR for the real-lighting path; fullbright (world) applies
        // the gamma-space vertex modulate (see SrgbToLinearFn above).
        string vcol = sunLit ? "vec4(csky_srgb_to_linear(v_sun_lit), COLOR.a)"
            : shaded ? "COLOR" : "vec4(csky_srgb_to_linear(COLOR.rgb), COLOR.a)";
        // The surface's own albedo is kept separately from the modulated result: a point light's
        // term is light falling ON the surface, so it must be modulated by the same albedo
        // rather than added to the final colour (an unlit black texture stays black under a lamp).
        if (textured)
        {
            sb.AppendLine(scrollText ? "    vec2 suv = UV + scroll_rate * csky_time;"
                : "    vec2 suv = UV;");
            if (!samplerClamp)
                sb.AppendLine(GraphicsMode.Enhanced ? MipInsetLines : "    suv = clamp(suv, uv_edge_inset, 1.0 - uv_edge_inset);");
            sb.AppendLine($"    vec4 base_col = {SampleAlbedo("suv")};");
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
        if (tint == SurfaceTint.SkyDecked)
            sb.AppendLine(DeckSkyLines);
        // The lighting tune's sky or cloud tint, before the fog, so a distant tinted surface still fades to the fog colour.
        if (tint != SurfaceTint.None && GraphicsMode.Enhanced)
            sb.AppendLine(tint == SurfaceTint.Cloud ? "    ALBEDO *= csky_tune_cloud_tint;" : "    ALBEDO *= csky_tune_sky_tint;");
        if (tint == SurfaceTint.SkyDecked)
            sb.AppendLine(DeckFlashLines);
        // The footprint is taken in the gate's uniform flow, never under the swash's own branches. A ramp
        // still draws past the coastline, so its film fades out there (CoastSwashCarry) instead of stopping.
        if (swash)
        {
            sb.AppendLine($"    if (csky_ocean_on > 0.5 && coast_swash > 0.5 && !{FlatSeaEye}) {{");
            sb.AppendLine(coastRamp
                ? "        ALBEDO = csky_ocean_swash_on(v_ocean_pos, ALBEDO, max(max(fwidth(v_ocean_pos.x), fwidth(v_ocean_pos.z)), 0.001), "
                    + CoastSwashCarry.ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture) + ");"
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
            sb.AppendLine($"    SPECULAR = {AircraftSpecular.ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture)};");
            // NORMAL is outward here: the vertex stage pre-negated it and Godot flipped it back.
            if (GraphicsMode.Enhanced)
                sb.AppendLine("    LIGHT_VERTEX = VERTEX + NORMAL * shadow_lookup_offset;");
        }
        else if (waterLit)
        {
            // Glossy, so screen-space reflection has a surface to march against (WaterRoughness).
            sb.AppendLine($"    ROUGHNESS = {WaterRoughnessLiteral};");
            sb.AppendLine("    METALLIC = 0.0;");
            sb.AppendLine($"    SPECULAR = {WaterSpecularLiteral};");
            sb.AppendLine(giFloor);
        }
        else if (worldLit)
        {
            // Matte: the source authors no gloss for terrain or building walls, so any specular
            // sheen here is invented, and it reads as wet plastic as the sun swings past.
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
        if (GraphicsMode.Enhanced && fullbright && !water && !xrInterior && !clutterFade && tint == SurfaceTint.None)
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
            // ⚠ The lit arms fog through FOG, never ALBEDO: Godot lights whatever ALBEDO holds, so
            // a fogged albedo still varies with its normal at full fog. csky_fog_color is linear,
            // the space FOG.rgb resolves in and the one the fullbright arm's mix lands in.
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
            string gain = AircraftMuzzleGain.ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture);
            string op = planeGiFloor ? "+=" : "=";
            sb.AppendLine(fogText
                ? $"    if (aircraft_lit) {{ EMISSION {op} csky_srgb_to_linear(v_aircraft_point) * base_col.rgb * {gain} * (1.0 - csky_fog_on * fog_amt); }}"
                : $"    if (aircraft_lit) {{ EMISSION {op} csky_srgb_to_linear(v_aircraft_point) * base_col.rgb * {gain}; }}");
        }
        // The fill a dark zone lacks, on the albedo Godot's ambient multiplies. Emission, so no N.L
        // or shadow dims it, which is what an ambient term is.
        if (liftedInterior)
            sb.AppendLine($"    EMISSION += col.rgb * {InteriorLiftParam};");
        // The debug overlays' per-instance tint, a no-op at alpha 0. Under --debug-clutterflag the
        // fullbright world shows the flag colour EmitTriangle wrote into COLOR instead of the lit,
        // fogged texture, which C5's night art would otherwise swallow whole.
        sb.AppendLine(debugClutter && !shaded ? ClutterFlagTintLine : TintLine);
        if (blend || scissor)
            sb.AppendLine(gammaBlend
                ? $"    ALPHA = csky_srgb_to_linear(vec3(col.a)).r{OpacityTerm};"
                : $"    ALPHA = col.a{OpacityTerm};");
        else if (underInterior)
            sb.AppendLine("    ALPHA = 1.0;");
        // How much of a strip stays at this fragment, 1 at its crossing and 0 a fade width seaward.
        if (coastFade && blend)
        {
            sb.Append($"    if (csky_ocean_on > 0.5 && coast_fade.w > 0.0 && !{FlatSeaEye}) {{\n"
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
            sb.AppendLine($"    if (csky_ocean_on > 0.5 && coast_reach > 0.0 && !{FlatSeaEye}) {{");
            sb.AppendLine("        ALPHA = smoothstep(-coast_reach, 0.0, csky_ocean_inland_at(v_ocean_pos.xz));");
            sb.AppendLine("    }");
        }
        if (slabVeil)
            sb.AppendLine(SlabVeilLine);
        if (slabVeil && fogText)
            sb.AppendLine(SlabFogLine);
        if (scissor)
            sb.AppendLine(replacement ? "    ALPHA_SCISSOR_THRESHOLD = alpha_cutoff;" : "    ALPHA_SCISSOR_THRESHOLD = 0.5;");
        if (coverage)
            sb.AppendLine(CoverageLines);
        // A cloud shadow's share of the ambient light; AO reaches the ambient term alone.
        if (terrainShadow)
            sb.AppendLine("    AO = csky_cloud_ao(v_terrain_pos);");
        sb.AppendLine("}");
        if (terrainShadow)
            sb.AppendLine(TerrainShadowLight("csky_terrain_sun(v_terrain_pos)", waterLit ? WaterSpecular : 0f, "v_terrain_pos"));
        else if (planeShadow)
            sb.AppendLine(TerrainShadowLight("v_plane_sun", AircraftSpecular, null));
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
        + $"        vec3 csky_eye = VIEW_INDEX == 0 ? {XrEyeLeftGlobal} : {XrEyeRightGlobal};\n"
        + "        VERTEX = mat3(VIEW_MATRIX) * (csky_rel - csky_eye) + EYE_OFFSET;\n"
        + "        VERTEX = EYE_OFFSET + (VERTEX - EYE_OFFSET) * (1.0 - (depth_bias + node_bias));\n"
        + "    } else {\n"
        + $"        VERTEX = (VIEW_MATRIX * vec4(csky_rel + {XrOriginGlobal}, 1.0)).xyz;\n"
        + "    }\n";
#pragma warning restore SA1204

    // A camera-facing billboard material for the cloud sprites (cloud1/cloud2, flat 2D cards
    // in the source). Unlike the bias shader it does no depth bias (free-floating sprites have
    // nothing coplanar to fight) but carries the identical cylindrical distance-fog term, so
    // distant sprites fade into the fog wall in step with the terrain they float over. blend /
    // scissor follow the alpha classification (cloud1/cloud2 are soft-alpha ⇒ blend).
    private ShaderMaterial BillboardMaterial(ImageTexture tex, bool blend, bool scissor, bool glow, bool lit, bool fogged,
        bool clampUv, bool pooled = false)
    {
        var mat = ShaderTwins.Follow(new ShaderMaterial(), GetBillboardShader(blend, scissor, glow, lit, fogged, clampUv, pooled));
        mat.SetShaderParameter("albedo_tex", tex);
        NoteAlpha(mat, blend, scissor);
        return mat;
    }

    // Key bits taken: 1 blend, 2 scissor, 4 glow, 8 !lit, 16 !fogged, 32 clampUv, 128 the rendered
    // cloud puff pool. Next free bit is 256. The graphics mode stays out of the key, as in GetBiasShader.
    private ModeShader GetBillboardShader(bool blend, bool scissor, bool glow, bool lit, bool fogged, bool clampUv,
        bool pooled = false)
    {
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

    // The billboard shader's text under the current graphics mode (see BiasShaderCode).
#pragma warning disable SA1204
    private static string BillboardShaderCode(bool blend, bool scissor, bool glow, bool lit, bool fogged, bool clampUv,
        bool pooled)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("shader_type spatial;");
        // Fullbright like the rest of the world, double-sided, no shadows. fog_disabled turns
        // OFF Godot's built-in fog (we roll our own csky_fog_* below); blend clouds render in
        // the transparent pass writing no depth, scissor/opaque render normally.
        sb.Append("render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled");
        if (blend)
            sb.Append(", blend_mix, depth_draw_never");
        if (scissor && GraphicsMode.Enhanced)
            sb.Append(CoverageMode);
        sb.AppendLine(";");
        // A sprite whose UVs never leave the unit square never needs the sampler to wrap, and
        // wrapping it bleeds the texture's opposite edge in at the UV border, the same
        // hairline artifact UvsWithinUnitSquare exists for.
        sb.AppendLine("uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, "
            + (clampUv ? "repeat_disable;" : "repeat_enable;"));
        // The same chapter mip bias the world mesh takes. The original's is one device render
        // state, so a billboard samples at the level the terrain under it does.
        sb.AppendLine(MipBiasInclude);
        // Same global distance-fog params as the world shader. Clouds always fog, so this shader
        // never reads csky_fog_on, and an OPAQUE cloud sprite therefore declares no instance
        // uniform at all, deliberately keeping it off the instance-uniform buffer.
        sb.AppendLine(AtmosphereInclude);
        // The alpha-writing variants already carry csky_opacity, i.e. they are on that buffer
        // regardless, so they take the shared ordered preamble and agree on indices with every
        // other shader, at no additional cost.
        if (blend || scissor)
            sb.AppendLine(InstanceUniformsInclude);
        sb.AppendLine(SrgbInclude); // DX7 gamma-space vertex modulate (world/cloud pass)
        sb.AppendLine(FacadeInclude);
        if (blend && GraphicsMode.Enhanced)
            sb.AppendLine(SlabVeilDecl);
        if (pooled)
            sb.AppendLine(CloudPuffs.Include);
        // A pooled cloud sprite takes its rendered puff, turn, mirror and size off its own position.
        string pose = pooled ? "\n" + CloudPuffs.PoseLines : string.Empty;
        string sample = pooled ? "csky_puff_sample(v_puff_card_uv, v_puff_pose, v_puff_layer)" : SampleAlbedo("UV");
        sb.AppendLine($@"
void vertex() {{
    // The SphericalY facade pose, keeping the instance scale (Godot's billboard_keep_scale, by
    // hand, the bias shader can't billboard, like FogVolumeClutter). The mesh was recentered on its
    // quad centre and the instance placed there, so the quad pivots at its centre.
    MODELVIEW_MATRIX = csky_facade_modelview(VIEW_MATRIX, MODEL_MATRIX, CAMERA_POSITION_WORLD);{pose}
}}

void fragment() {{
    vec4 col = vec4(csky_srgb_to_linear(COLOR.rgb), COLOR.a) * {sample};");
        // Cylindrical distance fog, identical to the world shader: VERTEX is the view-space
        // position in fragment; INV_VIEW_MATRIX lifts it back to world for the horizontal camera
        // distance + the fragment-altitude fade. A model authored `fog: false` skips it.
        if (fogged)
            sb.AppendLine(@"    vec3 fog_world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float fog_amt = csky_fog_amount(fog_world, CAMERA_POSITION_WORLD);");
        // Glow flares are light sources: no SUNLIGHT night dimming (a lamp doesn't get
        // darker at night, it's what lights the scene), and neither is a model the artists
        // authored `lighting: false`. Clouds ride the world brightness.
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
            sb.AppendLine(TintLine);
            sb.AppendLine(SpriteAlphaLine(blend && glow));
        }
        if (blend && GraphicsMode.Enhanced)
            sb.AppendLine(SlabVeilLine);
        if (scissor)
            sb.AppendLine("    ALPHA_SCISSOR_THRESHOLD = 0.5;");
        if (scissor && GraphicsMode.Enhanced)
            sb.AppendLine(CoverageLines);
        sb.AppendLine("}");
        return sb.ToString();
    }
#pragma warning restore SA1204

    // A single-axis (Y or X) cylindrical billboard: the mesh spins about that one fixed world axis
    // to face the camera on the other two, so trees, lampposts, flames and cables stay upright
    // instead of tipping toward it like a light-source glow. Same technique as Clutter's tree
    // billboard, kept as its own generator because the two already differ in fog, dimming and
    // instancing (Clutter is a MultiMesh with no per-mesh pivot cache).
    private ShaderMaterial CylindricalBillboardMaterial(ImageTexture tex, CylAxis axis, bool blend, bool scissor,
        bool glow, bool lit, bool fogged, bool clampUv)
    {
        var mat = ShaderTwins.Follow(new ShaderMaterial(), GetCylindricalShader(axis, blend, scissor, glow, lit, fogged, clampUv));
        mat.SetShaderParameter("albedo_tex", tex);
        // The Enhanced opaque text reads these rather than taking them as key text (CylindricalShaderCode).
        mat.SetShaderParameter("cyl_glow", glow);
        mat.SetShaderParameter("cyl_lit", lit);
        mat.SetShaderParameter("cyl_fogged", fogged);
        if (clampUv)
            mat.SetShaderParameter("uv_edge_inset", new Vector2(0.5f / tex.GetWidth(), 0.5f / tex.GetHeight()));
        NoteAlpha(mat, blend, scissor);
        return mat;
    }

    // Key bits taken: 1 axis, 2 blend, 4 scissor, 8 glow, 16 !lit, 32 !fogged, 64 clampUv. Next
    // free bit is 128. The graphics mode stays out of the key, as in GetBiasShader.
    private ModeShader GetCylindricalShader(CylAxis axis, bool blend, bool scissor, bool glow, bool lit, bool fogged,
        bool clampUv)
    {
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

    // The single-axis billboard's text under the current graphics mode (see BiasShaderCode).
#pragma warning disable SA1204
    private static string CylindricalShaderCode(CylAxis axis, bool blend, bool scissor, bool glow, bool lit,
        bool fogged, bool clampUv)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("shader_type spatial;");
        sb.Append("render_mode skip_vertex_transform, unshaded, cull_disabled, shadows_disabled");
        if (blend)
            sb.Append(", blend_mix, depth_draw_never");
        if (scissor && GraphicsMode.Enhanced)
            sb.Append(CoverageMode);
        sb.AppendLine(";");
        // Enhanced reads lit, fogged and glow as uniforms and shader-clamps an opaque facade, so those keys share a text.
        // Each text costs the first TAA frame its advanced variants. A blend's glow changes its alpha line, so stays text.
        // ⚠ Keep a cutout or blend on the sampler clamp. This inset is mip-0 wide, unlike MipInsetLines.
        bool shared = GraphicsMode.Enhanced;
        bool glowUniform = shared && !blend;
        bool shaderClamp = shared && !blend && !scissor;
        // Clamp when the facade's UVs never leave the unit square, see GetBillboardShader.
        sb.AppendLine("uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, "
            + (clampUv && !shaderClamp ? "repeat_disable;" : "repeat_enable;"));
        if (shared)
            sb.AppendLine("uniform bool cyl_lit = true;\nuniform bool cyl_fogged = true;");
        if (glowUniform)
            sb.AppendLine("uniform bool cyl_glow = false;");
        if (shaderClamp)
            sb.AppendLine("uniform vec2 uv_edge_inset = vec2(-1.0e30);");
        // The chapter mip bias, as in GetBillboardShader. A facade stands in the same street as
        // the walls beside it, and must choose its level the same way.
        sb.AppendLine(MipBiasInclude);
        // csky_world_light arrives with the atmosphere include and is READ only when !glow
        // (a light source does not dim with the mission's SUNLIGHT); declaring it either way
        // costs nothing, since a global uniform is project-wide rather than per-instance.
        sb.AppendLine(AtmosphereInclude);
        // Only the alpha-writing variants carry an instance uniform at all, so only they take
        // the preamble, an opaque facade stays off the instance-uniform buffer entirely.
        if (blend || scissor)
            sb.AppendLine(InstanceUniformsInclude);
        sb.AppendLine(SrgbInclude);
        if (blend && GraphicsMode.Enhanced)
            sb.AppendLine(SlabVeilDecl);
        // Fixed axis + the plane the camera direction is measured in: Y keeps world-up fixed and
        // spins in XZ (Clutter's tree technique); X keeps local-right fixed and spins in YZ, for a
        // horizontal pipe's flame or a muzzle flash facing the camera around its barrel axis.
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
    vec4 col = vec4(csky_srgb_to_linear(COLOR.rgb), COLOR.a) * {SampleAlbedo(shaderClamp ? "suv" : "UV")};");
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
        // As in GetBillboardShader: csky_tint exists only where the preamble was taken.
        if (blend || scissor)
        {
            sb.AppendLine(TintLine);
            sb.AppendLine(SpriteAlphaLine(blend && glow));
        }
        if (blend && GraphicsMode.Enhanced)
            sb.AppendLine(SlabVeilLine);
        if (scissor)
            sb.AppendLine("    ALPHA_SCISSOR_THRESHOLD = 0.5;");
        if (scissor && GraphicsMode.Enhanced)
            sb.AppendLine(CoverageLines);
        sb.AppendLine("}");
        return sb.ToString();
    }
#pragma warning restore SA1204

    // One sky sprite's material under both modes. The plain texture keeps its own alpha verdict,
    // and the keyed copy takes the blend shader Enhanced draws it through.
    private sealed record KeyedSwap(ShaderMaterial Material, ModeShader PlainShader, ImageTexture PlainTex,
        bool PlainBlend, bool PlainScissor, ModeShader KeyedShader, ImageTexture KeyedTex);

    // One placed cloud's billboard under both modes: the faithful sprite shader and the pooled one.
    // Tint is the mask's, read once; Transparent marks a mask with nothing to tint by.
    private sealed class PooledSwap(ShaderMaterial material, string texName, ModeShader plainShader, Lazy<ModeShader> pooledShader)
    {
        public ShaderMaterial Material { get; } = material;

        public string TexName { get; } = texName;

        public ModeShader PlainShader { get; } = plainShader;

        public Lazy<ModeShader> PooledShader { get; } = pooledShader;

        public Color? Tint { get; set; }
    }

    // One shared edge-filled copy and the graphics mode it was made under (SharedEdgeFilled).
    private sealed record EdgeFill(ImageTexture Texture, bool Enhanced);
}
