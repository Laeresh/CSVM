using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// Stamps the boot script's clutter templates onto every placed polygon painted with a template's
/// ground texture, once per integer repeat of that texture across each triangle. Placement is
/// computed in texture space, so clutter rotates, mirrors and stretches with the painted ground.
/// Decode: docs/org/clutter.md. Authored side: docs/formats/clutter.md and templates.md.
/// Plumbing: this module's entry in docs/architecture.md. The remake-only rules (no world grid,
/// the fixed placement seed, the seen dedup, shared collision shapes) are on their own members.
/// ⚠ Do not add a world-space grid or a global clutter origin. The original has neither, and a
/// fixed X/Z step costs C1 about four times its trees.
/// ⚠ no_clutter does not mean bare ground. Where two coplanar layers are painted over each other
/// it selects which one decorates, and flagged means the layer beneath stamps instead.
/// </summary>
public sealed class ClutterBuilder
{
    /// <summary>Node metadata key under which a clutter root (or a map-edge extension cell)
    /// holds the shared <see cref="ConcavePolygonShape3D"/>s its bodies reference by RID.
    /// The physics server holds RIDs, not Refs, without this anchor the shapes would be
    /// collected while bodies still point at them.</summary>
    public static readonly StringName SharedShapeMeta = "csvm_clutter_shapes";

    /// <summary>Meta on each collision region body: the <see cref="Rect2"/> of world x/z its
    /// placements' origins lie in, so a crater cull skips the regions it cannot reach without
    /// reading a single shape.</summary>
    public static readonly StringName CollisionCellMeta = "csvm_clutter_cell";

    /// <summary>The node the remake-added stamps stand under, hidden while Rich is off.</summary>
    internal const string AddedRootName = "clutter_added";

    /// <summary>The node the city's restamped lots stand under, hidden while the original is drawn (<see cref="Restamp"/>).</summary>
    internal const string RestampedRootName = "clutter_restamped";

    // How far into the handover band the stamp's origin is, 0 inside it and 1 past it. It is the clumps'
    // alpha and the share the card fades by.
    internal const string HandoverShare = "clamp((distance(origin, CAMERA_POSITION_WORLD) - " + CanopyClumps.HandoverParam
        + ".x) / max(" + CanopyClumps.HandoverParam + ".y - " + CanopyClumps.HandoverParam + ".x, 1.0), 0.0, 1.0)";

    // The breeze's lean at a stamp's origin, which the card and its near model share so the swap does not jump.
    internal const string LeanLines = "    vec2 breeze = vec2(0.9397, 0.3420);\n"
        + "    float gust = 0.5 + 0.5 * sin(csky_time * 0.5235988 - dot(origin.xz, breeze) * 0.05);\n"
        + "    float flutter = sin(csky_time * 2.0943951 + dot(origin.xz, vec2(0.071, 0.113)));\n"
        + "    float lean = 0.012 + gust * (0.024 + 0.020 * flutter);\n";

    // The sprite shader's distance-fog block, emitted only into the fogged variant.
    internal const string FogLines =
        "    vec3 fog_world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;\n"
        + "    float fog_amt = csky_fog_amount(fog_world, CAMERA_POSITION_WORLD);\n"
        + "    ALBEDO = mix(ALBEDO, csky_fog_color_at(CAMERA_POSITION_WORLD), csky_fog_on * fog_amt);\n";

    // How far into the near models' band the stamp's origin is: 0 inside it, where the model alone draws.
    // A spyglass disc's camera (SceneBuilder.FlatSeaEye) reads 1, past the band. It draws no model
    // (VegetationModels.Layer), so the card and the clumps draw whole there, as with no models.
    internal static readonly string ModelShare = "(" + SceneBuilder.FlatSeaEye + " ? 1.0 : clamp((distance(origin, CAMERA_POSITION_WORLD) - "
        + VegetationModels.BandParam + ".x) / max(" + VegetationModels.BandParam + ".y - " + VegetationModels.BandParam + ".x, 1.0), 0.0, 1.0))";

    // The SphericalY pose, single-sourced with every other facade population so the law cannot
    // drift. Emitted into the spherical variant alone; a CylindricalY card poses off its own
    // vertical and calls nothing from it.
    private const string FacadeInclude = "#include \"res://shaders/csky_facade.gdshaderinc\"";

    // The node the near models of the vegetation and the city stand under (ModelRoot).
    private const string ModelRootName = "vegetation_models";

    // The cutout the scissor variant applies, at Godot's own default threshold. ⚠ Emit it only when
    // the archive calls the card's alpha hard: a cut through soft ink both erases what sits under
    // the threshold and solidifies what sits above it, and the original cuts nothing at all.
    private const string ScissorLine = "    ALPHA_SCISSOR_THRESHOLD = 0.5;\n";

    // The seed of the substitute/scale stream: the constant the original seeds its own world
    // build with, borrowed as a label rather than as a claim, our PRNG, traversal and draw count
    // all differ, so the sequences cannot and do not agree. What IS reproduced is the property
    // that matters, the placement is a function of the data alone, identical on every launch,
    // pinned session or not. See the note at the draw site.
    private const int PlacementSeed = unchecked((int)0x8EA91836);

    // The along sets' stream label beside the added stream (VegetationScatter.StreamSeed).
    private const int AlongStream = 0x2C4E9A31;

    // The largest integer UV lattice one triangle may span before it is refused and counted.
    // 64 × 64 repeats of the ground texture across a single triangle; the widest measured span in
    // the shipped data is a handful, so this is a tripwire for a corrupt UV array, not a knob.
    private const long MaxLatticeCells = 4096;

    // One shared shape per decoration mesh, attached to the region body by RID with a per-placement
    // transform. Expanding per placement built C5 a 2.5M-triangle trimesh whose BVH alone cost 3.4 s.
    // Only 3D decorations are collidable; sprite cards deliberately get no collider.
    // ⚠ Never call a ShapeOwner* method on these bodies. The node does not know about RID-attached
    // shapes, so CollisionObject3D._update_shapes() would clear the body and re-add nothing.
    private const float CollisionRegion = 1024f;

    // One sprite shader pair per variant the decoration models actually ask for, process-wide so a
    // live mode switch finds the other mode's compiled (ShaderTwins). Main thread only.
    private static readonly Dictionary<int, ModeShader> SpriteShaders = new();

    private readonly GameZ _gamez;
    private readonly TextureArchive _textures;
    private readonly SceneBuilder? _scene;

    // The chapter's templates.zrd, or null when it has none (C1C/C2B ship an empty one, which is
    // a spec with no blocks, a different thing, and the reader keeps them apart). A decoration
    // with no block here is retail-data-normal and means every default: no substitution, scale 1.
    private readonly ClutterTemplateSpec? _props;

    // The armed fog volumes a stamp is tested against for its fade vector's w (FogVolumeRow).
    private readonly IReadOnlyList<FogVolumeBox> _fogVolumes;

    // The chapter whose near models the listed cards take (VegetationModels), null for none; each species read once.
    private readonly string? _modelChapter;
    private readonly Dictionary<string, VegetationModels.Model?> _models = new(StringComparer.OrdinalIgnoreCase);

    // Every kind this Build will export, INCLUDING the substitution-only kinds minted in
    // ResolveProperties, models no template scatters directly, which exist solely as the target
    // of somebody else's roll (43 of C5's 78 blocks). They carry no CellPlacements, so they are
    // deliberately absent from Template.Kinds: the lattice walk must never treat one as a source.
    private readonly List<Kind> _allKinds = new();

    // Model name → the one kind a substitution to that name resolves to. The original resolves a
    // target through the engine's global model table, i.e. to ONE model however many templates
    // mention it; first-seen wins here, which is the same statement over a deterministic walk.
    private readonly Dictionary<string, Kind> _kindsByModel = new(StringComparer.OrdinalIgnoreCase);

    // The handlers FollowGround bound on the built world's nodes, dropped on a rebind.
    private readonly List<(Node3D Node, Action Changed)> _groundSyncs = new();

    // Shared collision shapes of the last collidable Build, keyed by decoration MeshIndex.
    private Dictionary<int, ConcavePolygonShape3D>? _solidShapes;

    // What the UV-lattice walk skipped and what it asserted, for the one summary line Build
    // logs. Replaced per Build, never accumulated across two.
    private LatticeStats _stats = new();

    // The chapter's vegetation entry, null on a chapter that carries none. The lab replaces it.
    private VegetationEntry? _vegetation;

    // The chapter's brush mask, read by the Rich bake alone. Null bakes as a neutral one. The lab paints it.
    private VegetationMask? _mask;

    // Every kept card stamp in walk order, which the Rich bake replays. Null without a vegetation entry.
    private List<RichStamp>? _stamps;

    // Parallel to ExportedKinds: the kind each export draws, and which of its meshes.
    private List<(Kind Kind, int Part)> _exportedFrom = new();

    // The canopy mask over the last Rich bake, made on first read; every bake drops it.
    private CanopyMask? _canopy;

    // The hand-built city tiles (CityGround.HandBuilt), read once at the first building with a hull.
    private List<Vector3>? _handBuilt;

    // The buildings that look for a hull (CityOf) when the city is first drawn (CityModels.On). Each holds its kind,
    // its export, and how many further meshes follow it.
    private List<(Kind Kind, int Export, int Parts)>? _cityLater;

    // The built world FollowActivation bound, whose node switches the ground bakes prune by.
    private Node3D? _world;

    // The last Build's root and exports. The remake-added stamps stand under their own node, shown
    // while Rich is on. They are the exports from _addedFrom on, which a lab edit rebuilds.
    private Node3D? _root;
    private List<KindExport>? _exports;
    private Node3D? _addedRoot;
    private Node3D? _restampedRoot;
    private int _addedFrom;
    private string _worldName = "world1";

    // The added stamps' near models stand under a node of their own, which a lab edit rebuilds.
    private Node3D? _addedModels;

    /// <param name="scene">The world's SceneBuilder for the 3D decorations; null leaves only sprites.</param>
    /// <param name="props">The chapter's <c>templates.zrd</c> (docs/formats/templates.md) for <c>substitute</c>, <c>scale_range</c>
    /// and <c>far_fade_range</c>. Null builds every decoration at its authored model and size, never fading.</param>
    /// <param name="fogVolumes">The chapter's armed fog volumes (<see cref="FogVolumeRow"/>).</param>
    /// <param name="vegetation">The chapter's vegetation entry; its listed kinds get a Rich variant that <paramref name="mask"/> thins.</param>
    /// <param name="modelChapter">The chapter folder the near models and the city's hulls are read under; null draws none.</param>
    public ClutterBuilder(GameZ gamez, TextureArchive textures, SceneBuilder? scene = null,
        ClutterTemplateSpec? props = null, IReadOnlyList<FogVolumeBox>? fogVolumes = null,
        VegetationEntry? vegetation = null, VegetationMask? mask = null, string? modelChapter = null)
    {
        _gamez = gamez;
        _textures = textures;
        _scene = scene;
        _props = props;
        _fogVolumes = fogVolumes ?? Array.Empty<FogVolumeBox>();
        _vegetation = vegetation;
        _mask = mask;
        _modelChapter = modelChapter;
    }

    /// <summary>Why <see cref="UvTriangle.Build"/> refused a triangle. The two faults are
    /// independent: a fan or strip artifact of an n-gon with repeated or collinear corners has
    /// zero WORLD area and a perfectly ordinary UV area, so a UV-area guard alone lets it through
    /// and its meaningless affine map, both axes collapsed onto a line, plants a row of trees
    /// along that line. There are 1,655 of them on C1's <c>terpat02</c> alone.</summary>
    public enum UvTriangleFault
    {
        /// <summary>The triangle has world-space area but no invertible UV map.</summary>
        ZeroUvArea,

        /// <summary>The triangle's three world vertices are collinear or coincident.</summary>
        ZeroWorldArea,
    }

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
        Utils.ShadowQualitySetting.TerrainShadows ? SceneBuilder.TerrainShadowInclude + "\nvarying flat vec3 v_cloud;\n" : "";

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

    /// <summary>The vegetation entry the Rich variant was last baked from, null on a chapter with none.</summary>
    public VegetationEntry? Vegetation => _vegetation;

    /// <summary>The brush mask the Rich variant was last baked under, null for none.</summary>
    public VegetationMask? Mask => _mask;

    /// <summary>The mission's hangar floors, which every Rich layer keeps off (<see cref="HangarFootprints"/>). Set before
    /// <see cref="Build"/>, which bakes the Rich and added stamps.</summary>
    public HangarFootprints Hangars { get; init; } = HangarFootprints.None;

    /// <summary>A generated world's tracks and roads (<see cref="GeneratedWorld.Grid.Ways"/>), which the Rich stamps and the added
    /// ones stand off as they do a hangar's floor. The ground cover keeps off them by its own mask.</summary>
    public HangarFootprints Ways { get; init; } = HangarFootprints.None;

    /// <summary>Added sets stamped on every ground their weight reaches, each candidate kept by its weight at a world (x, z)
    /// instead of the brush mask. A weight of 0 grows none, and 1 keeps every candidate, twice the set's density. A
    /// generated world lines its plateau channels with them (<see cref="GeneratedWorld.BedPlants"/>). Set before <see cref="Build"/>.</summary>
    public IReadOnlyList<(VegetationSet Set, Func<float, float, float> Weight)> Along { get; init; } =
        Array.Empty<(VegetationSet, Func<float, float, float>)>();

    /// <summary>Whether any <see cref="Along"/> weight can be above 0 inside the ground box (x0, z0, x1, z1), or null to
    /// read every triangle. A false answer skips a triangle whose weight reads would all be 0.</summary>
    public Func<float, float, float, float, bool>? AlongReach { get; init; }

    /// <summary>Undrawn triangles the original's templates stamp as if a world polygon of their texture lay there, after the
    /// world's own. A generated world lines its beaches' tops with them (<see cref="GeneratedWorld.Grid.TemplateGround"/>).
    /// Set before <see cref="Build"/>.</summary>
    public IReadOnlyList<TemplateTriangle> TemplateGround { get; init; } = Array.Empty<TemplateTriangle>();

    /// <summary>Decoration models the original's templates never stand, by name, however a stamp rolled them. A generated
    /// biome drops what does not grow there (<see cref="BiomeProfile.PlantTune.DropModels"/>). Set before <see cref="Build"/>.</summary>
    public IReadOnlyCollection<string> Dropped { get; init; } = Array.Empty<string>();

    /// <summary>The world archive the clutter was stamped from.</summary>
    public GameZ Gamez => _gamez;

    /// <summary>Total decoration sprites (billboard cards) placed by the last Build, the city's restamped ones aside.</summary>
    public int InstanceCount { get; private set; }

    /// <summary>The remake-added stamps' candidates on picked textures over the last bake, and of those the
    /// brush mask keeps. Neither counts in <see cref="InstanceCount"/>.</summary>
    public int AddedCandidates { get; private set; }

    /// <inheritdoc cref="AddedCandidates"/>
    public int AddedKept { get; private set; }

    /// <summary>The stamps the last bake kept off a hangar's floor (<see cref="Hangars"/>) or a road (<see cref="Ways"/>). They are the
    /// original stamps' Rich variant and the added candidates. A stamp reaches the floor when its card's half width does.</summary>
    public int RichOffHangars { get; private set; }

    /// <inheritdoc cref="RichOffHangars"/>
    public int AddedOffHangars { get; private set; }

    /// <summary>Card kinds the last Build drew blended, and card kinds it cut to a hard silhouette,
    /// the census an isolation capture is read against. Counts KINDS, since a kind is one MultiMesh
    /// and one draw, which is the unit a draw-order question is asked in.</summary>
    public int BlendCardKinds { get; private set; }

    /// <inheritdoc cref="BlendCardKinds"/>
    public int ScissorCardKinds { get; private set; }

    /// <summary>Total 3D decorations (city-block buildings, parked cars) placed by the last
    /// Build, the city's restamped ones aside. Zero on every chapter whose templates carry only sprites.</summary>
    public int SolidCount { get; private set; }

    /// <summary>Collision triangles built for the 3D decorations by the last Build (0 when the
    /// build was not collidable). Since the shapes are shared this counts the DISTINCT
    /// triangles, ~2.3k in C5, not the 2.55M a per-placement expansion would produce.</summary>
    public int SolidCollisionTriangles { get; private set; }

    /// <summary>Per-kind counts of the last Build, e.g. "firtree1.tif ×4980".</summary>
    public string Summary { get; private set; } = "";

    /// <summary>The decoration kinds of the last Build (null until Build placed something).</summary>
    public IReadOnlyList<KindExport>? ExportedKinds { get; private set; }

    /// <summary>The last Build's stamps bound to the world nodes they were stamped from, null until
    /// <see cref="FollowActivation"/> ran or when nothing was exported.</summary>
    public ClutterActivation? Activation { get; private set; }

    /// <summary>Of <see cref="SolidCollisionTriangles"/>, those from a polygon clearing
    /// <c>SHOW_BACKFACE</c>: the reach of the remake-only rule keeping these two-sided while
    /// the world's honour the flag. The reason they do is on <c>BuildSolidCollision</c>.</summary>
    public int SolidCollisionOneSidedTriangles { get; private set; }

    /// <summary>Distinct collision shapes built by the last Build (one per decoration mesh).</summary>
    public int SolidCollisionShapes { get; private set; }

    /// <summary>Shape attachments made by the last Build, one per collidable 3D decoration, restamped ones included.</summary>
    public int SolidCollisionInstances { get; private set; }

    /// <summary>The node the near models stand under, beside the clutter root and never inside it. A crater or a
    /// census walking the clutter then reads each stamp once. Null with neither a vegetation entry nor a building's
    /// hull; the caller parents it.</summary>
    public Node3D? ModelRoot { get; private set; }


    /// <summary>A stamp's fade-vector w: one more than the index of the first fog volume holding
    /// <paramref name="point"/>, 0 outside them all. It is the row csky_fog_volume.gdshaderinc reads
    /// that volume's planes from.</summary>
    public static float FogVolumeRow(IReadOnlyList<FogVolumeBox> volumes, Vector3 point)
    {
        for (int i = 0; i < volumes.Count; i++)
        {
            if (volumes[i].Contains(point))
                return i + 1;
        }
        return 0f;
    }

    /// <summary>The chapter's registered clutter template names, read from the boot scripts'
    /// <c>AddClutterTemplates</c> lines. Empty when the scripts or the chapter's script are missing.
    /// ⚠ Return every registered name, unfiltered. Which district dresses a given patch is the
    /// per-polygon <c>no_clutter</c> gate's decision, never a curated exclusion list here.</summary>
    public static List<string> TemplateNames(InterpScripts? interp, string chapter)
    {
        var names = new List<string>();
        foreach (var line in interp?.Lines($"support\\{chapter.ToLowerInvariant()}\\adjust.gw") ?? [])
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[0] == "AddClutterTemplates")
                for (int i = 1; i < parts.Length; i++)
                    names.Add(parts[i]);
        }
        return names;
    }

    /// <summary><c>--clutter-templates=</c>'s replacement for <see cref="TemplateNames"/>: the
    /// caller's names, filtered to those this gamez carries a template root for. Building one
    /// district alone is what makes it an A/B instrument. It logs what resolved and what did not,
    /// because a name no chapter carries is normal and would otherwise read as an empty district.
    /// ⚠ It does not bypass the <c>no_clutter</c> gate, which is per polygon, not per
    /// template.</summary>
    public static List<string> OverrideTemplateNames(GameZ gamez, IReadOnlyList<string> requested)
    {
        var resolved = new List<string>();
        var absent = new List<string>();
        foreach (var name in requested)
            (FindTemplateRoot(gamez, name) != null ? resolved : absent).Add(name);
        Log.Info("world", $"clutter: --clutter-templates={string.Join(",", requested)} replaces the chapter's registered set (the per-polygon no_clutter gate still applies), in gamez: {(resolved.Count > 0 ? string.Join(",", resolved) : "(none)")}; not carried by this chapter: {(absent.Count > 0 ? string.Join(",", absent) : "(none)")} (normal in the original's data, not an error)");
        return resolved;
    }

    /// <summary>Finds a template root by name. Null when the gamez ships none, which is normal:
    /// C2B registers three templates it does not carry. Static and shared with
    /// <c>CSVM.Effects.FogVolumeClutter</c>, so the two lookups cannot diverge.
    /// ⚠ Match only parentless nodes. The world carries unrelated leaf nodes under the same
    /// names, and a root hangs off nothing because the boot script loads it by name.</summary>
    public static GameZNode? FindTemplateRoot(GameZ gamez, string name)
    {
        var isChild = new bool[gamez.Nodes.Count];
        foreach (var n in gamez.Nodes)
            foreach (var c in n.Children)
                if (c >= 0 && c < isChild.Length)
                    isChild[c] = true;
        foreach (var n in gamez.Nodes)
            if (!isChild[n.Index] && n.Kind == "Object3d"
                && string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase))
                return n;
        return null;
    }

    /// <summary>The first node at or under <paramref name="node"/> carrying a non-empty mesh,
    /// a template root's ground quad, or a decoration node's card/building. Public and static
    /// because it is the other half of resolving a template (with
    /// <see cref="FindTemplateRoot(GameZ, string)"/>), and the UV a decoration is stored at is
    /// only checkable against a worked example if both halves can be reached.</summary>
    public static GameZNode? FirstWithMesh(GameZ gamez, GameZNode node, bool includeSelf = true) =>
        FirstWithMesh(gamez, node, includeSelf, out _);

    /// <summary>The same search, also handing back the transform from <paramref name="node"/>'s
    /// own frame down to the node that carries the mesh, identity when that is the node itself.
    /// ⚠ A decoration model is a node chain, so take its position from here rather than from the
    /// chain's top node alone. C5's <c>w_lightglow</c> mesh sits 4.75 m up its own
    /// <c>w_lightglow.flt</c>, which is the height of the lamp head it belongs on.</summary>
    public static GameZNode? FirstWithMesh(GameZ gamez, GameZNode node, bool includeSelf,
        out Transform3D toMesh)
    {
        toMesh = Transform3D.Identity;
        if (includeSelf && node.MeshIndex >= 0 && node.MeshIndex < gamez.Meshes.Count
            && gamez.Meshes[node.MeshIndex].Polygons.Count > 0)
            return node;
        foreach (var c in node.Children)
        {
            if (c < 0 || c >= gamez.Nodes.Count)
                continue;
            var child = gamez.Nodes[c];
            if (FirstWithMesh(gamez, child, true, out var below) is { } found)
            {
                toMesh = (child.Local ?? Transform3D.Identity) * below;
                return found;
            }
        }
        return null;
    }

    /// <summary>Every mesh-bearing node under <paramref name="deco"/> other than
    /// <paramref name="drawn"/>, each with its transform into <paramref name="drawn"/>'s own frame.
    /// A decoration model is a node chain whose meshes sit on several nodes. The original draws
    /// the whole chain, so these are the rest of the building.
    /// ⚠ LOD alternates are excluded here exactly as <see cref="SceneBuilder"/> excludes them
    /// (nearest level only), or a block would draw its far silhouette inside itself.</summary>
    public static List<(int MeshIndex, Transform3D Local, int NodeIndex)> ExtraMeshes(
        GameZ gamez, GameZNode deco, GameZNode drawn)
    {
        var found = new List<(GameZNode Node, Transform3D Xf)>();
        // The decoration node's own local placed the stamp already, so the frame here is the one
        // below it. That is the frame the drawn mesh's own MeshLift was measured in.
        if (drawn.Index == deco.Index)
            Walk(deco, Transform3D.Identity);
        else
            foreach (var c in deco.Children)
                if (c >= 0 && c < gamez.Nodes.Count)
                    Walk(gamez.Nodes[c], Transform3D.Identity);
        var parts = new List<(int, Transform3D, int)>();
        int at = found.FindIndex(f => f.Node.Index == drawn.Index);
        if (at < 0)
            return parts;
        var toLocal = found[at].Xf.AffineInverse();
        foreach (var (node, xf) in found)
            if (node.Index != drawn.Index)
                parts.Add((node.MeshIndex, toLocal * xf, node.Index));
        return parts;

        void Walk(GameZNode node, Transform3D xf)
        {
            if (WorldBuilder.SkipWorldNode(node) || (node.Kind == "Lod" && node.LodRangeMin != 0f))
                return;
            var here = node.Local is { } local ? xf * local : xf;
            if (node.MeshIndex >= 0 && node.MeshIndex < gamez.Meshes.Count
                && gamez.Meshes[node.MeshIndex].Polygons.Count > 0)
                found.Add((node, here));
            foreach (var c in node.Children)
                if (c >= 0 && c < gamez.Nodes.Count)
                    Walk(gamez.Nodes[c], here);
        }
    }

    /// <summary>The template's ground quad as the original's decoration projection uses it: the
    /// polygon's plane, and the affine map from a local position on it to the polygon's own
    /// interpolated texture UV.
    /// ⚠ Do not reduce this to a scalar tiling period, and do not key anything off corner order.
    /// Two signed axes are the least that describes the four non-square and UV-mirrored templates,
    /// and the winding differs between templates while the parameterisation does not.</summary>
    public static GroundQuad? GroundInfo(GameZ gamez, GameZNode ground)
    {
        var mesh = gamez.Meshes[ground.MeshIndex];
        var tex = FirstTexture(gamez, mesh);
        if (tex == null || mesh.Vertices.Count == 0)
            return null;
        Vector3 min = mesh.Vertices[0], max = mesh.Vertices[0];
        foreach (var v in mesh.Vertices)
        {
            min = min.Min(v);
            max = max.Max(v);
        }
        float extX = max.X - min.X, extZ = max.Z - min.Z;
        if (Mathf.Max(extX, extZ) < 1f)
            return null;

        foreach (var poly in mesh.Polygons)
        {
            if (poly.UvCoords == null || poly.UvCoords.Count < 3 || poly.VertexIndices.Count < 3)
                continue;
            Vector3 a = mesh.Vertices[poly.VertexIndices[0]],
                    b = mesh.Vertices[poly.VertexIndices[1]],
                    c = mesh.Vertices[poly.VertexIndices[2]];

            // Double throughout, rounded once in TryUv. Rounding an intermediate separately moves a
            // tree by an ulp: invisible in an instance count, enough to move the c1-flight golden.
            double[] e1 = { b.X - (double)a.X, b.Y - (double)a.Y, b.Z - (double)a.Z };
            double[] e2 = { c.X - (double)a.X, c.Y - (double)a.Y, c.Z - (double)a.Z };
            double[] n = Cross(e1, e2);
            double d = (n[0] * n[0]) + (n[1] * n[1]) + (n[2] * n[2]);
            if (d < 1e-9)
                continue;   // a degenerate first triangle carries no plane and no UV map
            // The reciprocal basis of {e1, e2, n}. A gradient built from it is perpendicular to n,
            // which is the projection along the quad normal, and it carries the mirroring sign.
            double[] f1 = Cross(e2, n), f2 = Cross(n, e1);
            for (int k = 0; k < 3; k++)
            {
                f1[k] /= d;
                f2[k] /= d;
            }
            double len = Math.Sqrt(d);
            Vector2 uvA = poly.UvCoords[0], uvB = poly.UvCoords[1], uvC = poly.UvCoords[2];
            double du1 = uvB.X - (double)uvA.X, du2 = uvC.X - (double)uvA.X;
            double dv1 = uvB.Y - (double)uvA.Y, dv2 = uvC.Y - (double)uvA.Y;
            var quad = new GroundQuad
            {
                Texture = tex,
                ExtentX = extX,
                ExtentZ = extZ,
                NormalX = n[0] / len,
                NormalY = n[1] / len,
                NormalZ = n[2] / len,
                AnchorX = a.X,
                AnchorY = a.Y,
                AnchorZ = a.Z,
                AnchorU = uvA.X,
                AnchorV = uvA.Y,
                GradUX = (f1[0] * du1) + (f2[0] * du2),
                GradUY = (f1[1] * du1) + (f2[1] * du2),
                GradUZ = (f1[2] * du1) + (f2[2] * du2),
                GradVX = (f1[0] * dv1) + (f2[0] * dv2),
                GradVY = (f1[1] * dv1) + (f2[1] * dv2),
                GradVZ = (f1[2] * dv1) + (f2[2] * dv2),
            };
            // The polygon's own fan, for the containment half of the projection test.
            for (int i = 1; i + 1 < poly.VertexIndices.Count; i++)
            {
                quad.Faces.Add(mesh.Vertices[poly.VertexIndices[0]]);
                quad.Faces.Add(mesh.Vertices[poly.VertexIndices[i]]);
                quad.Faces.Add(mesh.Vertices[poly.VertexIndices[i + 1]]);
            }
            return quad;
        }
        return null;
    }

    /// <summary>Builds the clutter for the given template names; null when nothing was
    /// placed (no templates, or none of their ground textures appear in the world).</summary>
    /// <param name="collision">Attach static colliders to the 3D decorations. Sprites are never
    /// collidable whatever this says. Off for static viewing, on in flight.</param>
    public Node3D? Build(IReadOnlyList<string> templateNames, bool collision = false,
        string worldName = "world1")
    {
        var templates = new Dictionary<string, Template>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in templateNames)
            if (ParseTemplate(name) is { } t)
                templates[t.GroundTexture] = t;
        if (templates.Count == 0)
            return null;

        ResolveProperties(templates);
        _worldName = worldName;
        _handBuilt = null;
        _cityLater = null;
        _stats = new LatticeStats();
        _stamps = _vegetation != null ? new List<RichStamp>() : null;
        PlaceOnWorld(templates, worldName);
        _stats.Report();
        LoadProgress.Tick();
        BakeRich();
        LoadProgress.Tick();

        var root = new Node3D { Name = "clutter" };
        _restampedRoot = null;
        if (_allKinds.Exists(k => k.Restamped))
        {
            _restampedRoot = new Node3D { Name = RestampedRootName, Visible = CityModels.On };
            root.AddChild(_restampedRoot);
        }
        // A chapter with no vegetation entry gains one only when a building takes a hull (CityOf).
        ModelRoot = _modelChapter != null && _vegetation != null ? new Node3D { Name = ModelRootName } : null;
        var parts = new List<string>();
        var exported = new List<KindExport>();
        var exportedMesh = new List<int>();   // parallel: each export's decoration MeshIndex
        var exportedFrom = new List<(Kind Kind, int Part)>();   // parallel: 0 its own mesh, 1+ ExtraParts
        var solidKinds = new List<Kind>();
        int replacedBefore = _scene?.ReplacedMeshCount ?? 0;
        InstanceCount = SolidCount = SolidCollisionTriangles = 0;
        BlendCardKinds = ScissorCardKinds = 0;
        SolidCollisionShapes = SolidCollisionInstances = SolidCollisionOneSidedTriangles = 0;
        _solidShapes = null;
        // _allKinds, not templates.Values, a substitution-only kind has instances to export and
        // no template to be found under.
        foreach (var kind in _allKinds)
        {
            if (kind.Instances.Count == 0)
                continue;
            LoadProgress.Tick();
            int replaced = _scene?.ReplacedMeshCount ?? 0;
            var mmi = kind.Solid ? BuildSolidInstance(kind) : BuildKindInstance(kind);
            if (mmi == null)
                continue;
            var mesh = (ArrayMesh)mmi.Multimesh!.Mesh;
            var material = mmi.MaterialOverride;
            var rich = RichVariantOf(kind);
            var near = NearOf(kind, rich, ModelRoot);
            // A model pack's file for the building wins over its hull.
            bool hulled = kind.Solid && _scene?.ReplacedMeshCount == replaced;
            var city = hulled && CityModels.On ? CityOf(kind) : null;
            int at = exported.Count;
            var under = kind.Restamped ? _restampedRoot! : root;
            var drawn = ClutterInstances.Draw(under, mmi, kind.Instances, kind.Fades, rich, near, city);
            exported.Add(new KindExport
            {
                Rich = rich,
                Near = near,
                City = city,
                Model = kind.Model,
                Texture = kind.Label,
                Mesh = mesh,
                Material = material,
                Solid = kind.Solid,
                NodeBias = NodeBiasOf(kind),
                Width = kind.Width,
                Height = kind.Height,
                CullMargin = CullMarginOf(kind),
                Placements = kind.Instances,
                Fades = kind.Fades,
                Owners = kind.Owners,
                Instances = drawn,
                Squeezed = kind.Squeezed,
                Restamped = kind.Restamped,
            });
            exportedMesh.Add(kind.MeshIndex);
            exportedFrom.Add((kind, 0));
            if (kind.Solid)
            {
                SolidCount += kind.Restamped ? 0 : kind.Instances.Count;
                solidKinds.Add(kind);
                // The rest of the decoration's own chain, one MultiMesh each over the same stamps.
                // Exported too, so MapEdgeExtender's copies past the map edge are whole buildings.
                for (int part = 0; part < kind.ExtraParts.Count; part++)
                {
                    var (meshIndex, local, nodeIndex) = kind.ExtraParts[part];
                    var placements = Composed(kind.Instances, local);
                    if (BuildSolidPart(kind, meshIndex, nodeIndex, placements) is not { } partMmi)
                        continue;
                    var partMesh = (ArrayMesh)partMmi.Multimesh!.Mesh;
                    var partMaterial = partMmi.MaterialOverride;
                    var partCity = city != null ? new ClutterInstances.City(null, null, null) : null;
                    var partDrawn = ClutterInstances.Draw(under, partMmi, placements, kind.Fades, city: partCity);
                    exported.Add(new KindExport
                    {
                        City = partCity,
                        Texture = kind.Label,
                        Mesh = partMesh,
                        Material = partMaterial,
                        Solid = true,
                        NodeBias = NodeBiasOf(kind),
                        Width = kind.Width,
                        Height = kind.Height,
                        CullMargin = CullMarginOf(kind),
                        Placements = placements,
                        Fades = kind.Fades,
                        Owners = kind.Owners,
                        Instances = partDrawn,
                        Squeezed = kind.Squeezed,
                        Restamped = kind.Restamped,
                    });
                    exportedMesh.Add(meshIndex);
                    exportedFrom.Add((kind, part + 1));
                }
                if (hulled && !CityModels.On && _modelChapter != null)
                    (_cityLater ??= new()).Add((kind, at, exported.Count - at - 1));
            }
            else
            {
                InstanceCount += kind.Restamped ? 0 : kind.Instances.Count;
            }
            if (!kind.Restamped)
                parts.Add($"{kind.Label} ×{kind.Instances.Count}");
        }
        if (collision && solidKinds.Count > 0)
        {
            var slots = BuildSolidCollision(root, solidKinds);
            // Each solid export gets its shared shape, which MapEdgeExtender attaches to its copies
            // past the map edge. It also gets its attachment slots, so a hidden stamp stops being solid.
            for (int i = 0; i < exported.Count; i++)
            {
                if (!exported[i].Solid)
                    continue;
                if (_solidShapes != null && _solidShapes.TryGetValue(exportedMesh[i], out var s))
                    exported[i].CollisionShape = s;
                if (slots.TryGetValue(exportedFrom[i].Kind, out var kindSlots))
                    exported[i].Colliders = kindSlots[exportedFrom[i].Part];
            }
        }
        if (_scene != null && _scene.ReplacedMeshCount > replacedBefore)
        {
            Log.Info("world", $"HD models: {_scene.ReplacedMeshCount - replacedBefore} clutter decoration mesh(es) drawn from the model pack");
        }
        Summary = string.Join(", ", parts);
        _root = root;
        _exports = exported;
        _exportedFrom = exportedFrom;
        _addedFrom = exported.Count;
        _addedRoot = null;
        BuildAdded();
        ExportedKinds = exported.Count > 0 ? exported : null;
        var modelled = exported.Where(k => k.Near != null).ToList();
        if (modelled.Count > 0)
            Log.Info("world", $"vegetation models: {modelled.Sum(k => k.Instances?.ModelCellCount ?? 0)} node(s) over {modelled.Count} kind(s), {string.Join(", ", modelled.Select(k => $"{k.Model}{(k.Added ? " added" : "")} {k.Instances?.ModelCellCount ?? 0}"))}");
        LogCity();
        if (InstanceCount == 0 && SolidCount == 0)
        {
            // Nothing placed: the roots never reach the tree, so they are freed here, not left orphaned.
            root.Free();
            ModelRoot?.Free();
            ModelRoot = null;
            return null;
        }
        return root;
    }

    /// <summary>Bakes the Rich variant again from <paramref name="entry"/> and draws every kind under
    /// it, the lab's live edit. A kind it lists gains or keeps a variant, one it drops loses it. The
    /// map edge's copies follow through <see cref="MapEdgeExtender.FollowVegetation"/>, which the
    /// session calls. A build on a chapter with no vegetation entry recorded no stamps and ignores it.</summary>
    public void ApplyVegetation(VegetationEntry entry) => Rebake(entry, _mask);

    /// <summary>Bakes the Rich variant again under <paramref name="mask"/>, the lab's brush stroke, as
    /// <see cref="ApplyVegetation"/> does for an entry.</summary>
    public void ApplyVegetationMask(VegetationMask mask)
    {
        if (_vegetation != null)
            Rebake(_vegetation, mask);
    }

    /// <summary>Where forest mass is drawn over the last Rich bake, made on first read and again after a lab
    /// edit re-bakes. A chapter that picks a texture as canopy bakes from those triangles under the brush mask,
    /// any other from its listed kinds' Rich stamps. Null with no vegetation entry or no world area.
    /// ⚠ Read it only while <see cref="VegetationQualitySetting.RichOn"/>, so Original bakes none.</summary>
    public CanopyMask? Canopy(string worldName = "world1")
    {
        if (_canopy != null || _vegetation is not { } entry || _gamez.FindByName(worldName) is not { HasArea: true } w)
            return _canopy;
        bool painted = entry.Picks.Any(p => CanopyMask.IsCanopy(entry, p.Texture));
        if (painted)
        {
            var triangles = VegetationGround.Painted(_gamez, t => CanopyMask.IsCanopy(entry, t), worldName, SwitchedOff());
            var brushed = VegetationGround.BrushedCanopy(_gamez, entry, _mask, worldName, SwitchedOff());
            _canopy = CanopyMask.FromPainted(triangles, w.AreaLeft, w.AreaTop, w.AreaRight, w.AreaBottom, _mask, brushed);
        }
        else
        {
            // The Rich placements, never the Original: the cards drawn are jittered and thinned by the brush.
            // An added set counts only when it is forest (VegetationSet.Mass), and no stamp the activation hides.
            var stamps = (ExportedKinds ?? new List<KindExport>())
                .SelectMany((k, e) => k.Rich != null && k.Mass
                    ? k.Rich.Placements.Where((_, i) => Activation?.IsHidden(e, i) != true).Select(p => (p, k.Width, k.Height))
                    : Enumerable.Empty<(Transform3D, float, float)>());
            _canopy = CanopyMask.FromStamps(stamps, w.AreaLeft, w.AreaTop, w.AreaRight, w.AreaBottom);
        }
        Log.Info("world", $"canopy mask: source={(painted ? "painted" : "stamps")} cells={_canopy.Width}x{_canopy.Height} covered={_canopy.Density.Count(d => d > 0f)}");
        return _canopy;
    }

    /// <summary>Hides each stamp of the last Build while its stamping world node is not visible.
    /// It shows again when that node is (<see cref="ClutterActivation"/>).
    /// <paramref name="world"/> is the built world the stamping nodes live under.</summary>
    public void FollowActivation(Node3D world)
    {
        _world = world;
        Activation = ClutterActivation.Bind(world, ExportedKinds, _addedFrom);
    }

    /// <summary>Drops the canopy mask, so the next <see cref="Canopy"/> bakes it under the node switches standing now.</summary>
    public void ForgetCanopy() => _canopy = null;

    /// <summary>The world nodes switched off now, read off the first built node per gamez index as the
    /// activation binds, for a ground bake to prune. Null before <see cref="FollowActivation"/>.
    /// ⚠ Read the node's own switch, never the record's ACTIVE bit: a script switches islands on later.</summary>
    public Func<GameZNode, bool>? SwitchedOff()
    {
        if (_world == null)
            return null;
        var off = new HashSet<int>();
        foreach (var (index, node) in BuiltByIndex(_world))
        {
            if (!node.Visible)
                off.Add(index);
        }
        return n => off.Contains(n.Index);
    }

    /// <summary>Calls <paramref name="changed"/> when a world node holding a polygon <paramref name="picked"/>
    /// accepts is switched on or off, itself or through an ancestor. A call replaces the last one's binding.</summary>
    public void FollowGround(Func<string, bool> picked, Action changed)
    {
        foreach (var (node, sync) in _groundSyncs)
            node.VisibilityChanged -= sync;
        _groundSyncs.Clear();
        if (_world == null)
            return;
        var holders = VegetationGround.Holders(_gamez, picked);
        foreach (var (index, node) in BuiltByIndex(_world))
        {
            if (!holders.Contains(index))
                continue;
            node.VisibilityChanged += changed;
            _groundSyncs.Add((node, changed));
        }
    }

    /// <summary>Draws every exported kind again under the graphics mode and the clutter fade scale
    /// standing now (<see cref="ClutterInstances.Recut"/>). A live mode switch calls it, and so does a
    /// live View Distance change, which moves the cells' visibility ranges. A live Vegetation Quality
    /// change calls it too (<see cref="VegetationQualitySetting.RichOn"/>).</summary>
    public void Recut()
    {
        var cityClock = _cityLater != null && CityModels.On ? System.Diagnostics.Stopwatch.StartNew() : null;
        ReadCity();
        foreach (var kind in ExportedKinds ?? System.Array.Empty<KindExport>())
        {
            // The word's band on the card and its model, zero for Off so the card draws at every distance.
            (kind.Rich?.Material as ShaderMaterial)?.SetShaderParameter(VegetationModels.ReachParam, VegetationModels.ReachSq);
            (kind.Near?.Material as ShaderMaterial)?.SetShaderParameter(VegetationModels.ReachParam, VegetationModels.ReachSq);
            // A building's box and near model hand over across the same band.
            (kind.City?.BoxMaterial as ShaderMaterial)?.SetShaderParameter(VegetationModels.BandParam, VegetationModels.Band);
            (kind.City?.Near?.Material as ShaderMaterial)?.SetShaderParameter(VegetationModels.BandParam, VegetationModels.Band);
            if (kind.Near != null)
            {
                (kind.Rich?.Material as ShaderMaterial)?.SetShaderParameter(VegetationModels.BandParam, VegetationModels.Band);
                (kind.Near.Material as ShaderMaterial)?.SetShaderParameter(VegetationModels.BandParam, VegetationModels.Band);
            }
            kind.Instances?.Recut();
        }
        // The added stamps have no Original to draw, so Original and Faithful draw none of them.
        if (_addedRoot != null)
            _addedRoot.Visible = VegetationQualitySetting.RichOn;
        if (_restampedRoot != null)
            _restampedRoot.Visible = CityModels.On;
        Activation?.FollowCity();
        if (cityClock != null)
        {
            LogCity();
            Log.Info("world", $"city models: read and drawn on the first draw of the city, {cityClock.Elapsed.TotalMilliseconds:0} ms");
        }
    }

    // SunLine reading both shadows at the world position `at`.
    // ⚠ Pass a point on the ground: one sunk under it reads the bake as shaded on lit ground.
    internal static string SunLineAt(string at) =>
        "    v_sun = dot(face[0].xz, normalize(csky_sun_dir.xz + vec2(1e-4, 0.0))) * clamp(csky_sun_light.y, 0.0, 1.0)"
        + (Utils.ShadowQualitySetting.TerrainShadows
            ? $" * csky_terrain_sun({at}) * csky_terrain_facing_at({at}, csky_sun_dir);\n"
                + $"    v_cloud = csky_terrain_unlit({at}, csky_vegetation_sun, csky_sun_dir);\n"
            : ";\n");

    // The basis a card's vertices are turned by, the rendering half of its decoration model's own
    // FacadeMode (docs/org/vertexLighting.md, "Facades: the same gate, a different N").
    // A SphericalY glow takes the world-up facade look-at, which reads the eye's position and
    // never its basis, so a roll leaves it alone. A CylindricalY card spins about its planted
    // point's vertical alone, so a tree or a lamp post stays upright.
    internal static string FaceBasisLines(bool spherical) => spherical
        ? "    mat3 face = csky_facade_spherical(origin, CAMERA_POSITION_WORLD);"
        : "    vec2 to_cam = CAMERA_POSITION_WORLD.xz - origin.xz;\n"
            + "    float len = length(to_cam);\n"
            + "    vec2 dir = len > 1e-4 ? to_cam / len : vec2(0.0, 1.0);\n"
            + "    mat3 face = mat3(\n"
            + "        vec3(dir.y, 0.0, -dir.x),\n"
            + "        vec3(0.0, 1.0, 0.0),\n"
            + "        vec3(dir.x, 0.0, dir.y));";

    // The first built node per gamez index in tree order, the claimant ClutterActivation binds.
    internal static Dictionary<int, Node3D> BuiltByIndex(Node world)
    {
        var built = new Dictionary<int, Node3D>();
        void Collect(Node node)
        {
            if (node is Node3D n3d && n3d.HasMeta(BuiltNode.IndexMeta))
                built.TryAdd(n3d.GetMeta(BuiltNode.IndexMeta).AsInt32(), n3d);
            for (int i = 0, count = node.GetChildCount(); i < count; i++)
                Collect(node.GetChild(i));
        }
        Collect(world);
        return built;
    }

    // The kind's Rich variant, null for a kind the entry does not list. Its material is made on first
    // use, so a session that never lists the kind compiles no Rich card shader for it.
    private static ClutterInstances.Stamps? RichVariantOf(Kind kind)
    {
        if (kind.RichInstances == null)
            return null;
        kind.RichMaterial ??= kind.MakeRichMaterial?.Invoke();
        return new ClutterInstances.Stamps(kind.RichInstances, kind.RichColors, kind.RichMaterial);
    }


    // Any billboard kind is a placeable card: C1's CylindricalY trees and bushes, and C5's
    // SphericalY poleflare glows beside their CylindricalY lightpole posts.
    private static bool IsSpriteCard(GameZMesh mesh)
    {
        if (SceneBuilder.ClassifyBillboard(mesh) is { } kind)
            return kind != SceneBuilder.BillboardKind.None;

        // Legacy v0.6.1 extraction (no ModelType): keep the original shape heuristic, or a
        // rollback tree would place no clutter at all.
        if (mesh.Polygons.Count != 1 || mesh.Vertices.Count != 4)
            return false;
        Vector3 min = mesh.Vertices[0], max = mesh.Vertices[0];
        foreach (var v in mesh.Vertices)
        {
            min = min.Min(v);
            max = max.Max(v);
        }
        return max.Z - min.Z <= 0.1f * Mathf.Max(max.X - min.X, max.Y - min.Y);
    }

    // The original stamper's steps 4, 6 and 7 (docs/org/clutter.md): the UV bounding box floored to
    // an integer lattice, containment tested in UV space, the world position recovered through the
    // triangle's own affine map. Steps 9, 10 and 11 follow below; step 5 is not applied.
    // ⚠ Never introduce a world grid here. Stamping per integer texture repeat is what makes the
    // clutter rotate and stretch with the painted ground, and a fixed grid loses C1 most of its trees.
    private static void PlaceOnTriangle(Template template, Vector3 a, Vector3 b, Vector3 c,
        Vector2 uva, Vector2 uvb, Vector2 uvc, int owner, HashSet<(int, int, int)> seen,
        LatticeStats stats, Random rng, Random fadeRng, IReadOnlyList<FogVolumeBox> fogVolumes,
        List<RichStamp>? stamps, IReadOnlyCollection<string> dropped)
    {
        if (Lattice(a, b, c, uva, uvb, uvc, stats) is not { } tri)
            return;

        for (int uInt = tri.MinU; uInt <= tri.MaxU; uInt++)
            for (int vInt = tri.MinV; vInt <= tri.MaxV; vInt++)
                for (int k = 0; k < template.Kinds.Count; k++)
                {
                    var kind = template.Kinds[k];
                    foreach (var cell in kind.CellPlacements)
                    {
                        // The decoration's quad UV in [0, 1), shifted to this repeat of the texture.
                        // Double for the same reason the quad map is: one extra rounding moves a golden.
                        double cu = uInt + (double)cell.OnQuad.Origin.X;
                        double cv = vInt + (double)cell.OnQuad.Origin.Z;
                        if (!tri.Contains(cu, cv))
                            continue;
                        var p = tri.World(cu, cv);
                        // ⚠ Do not remove this quarter-metre dedup. It is remake-only and the strict
                        // edge test already takes C1B/C2/C3/C5 to zero rejections, but C1 still reads
                        // 36 and C4 139 from a source nobody has diagnosed.
                        var key = (kind.MeshIndex, Mathf.RoundToInt(p.X * 4f), Mathf.RoundToInt(p.Z * 4f));
                        if (!seen.Add(key))
                        {
                            stats.DedupRejected++;
                            continue;
                        }
                        // The mechanical check for trees in the sea: a wrong UV containment test
                        // still yields a finite point, and only the source triangle can refuse it.
                        stats.Placed++;
                        if (!InSourceTriangle(a, b, c, p))
                            stats.OutsideSource++;

                        // ⚠ Roll here, after the point is known to be kept, and in the engine's
                        // order of substitute then scale. That is what keeps the draw sequence a
                        // function of the seed and the authored data alone.
                        var target = Roll(kind, rng, stats);
                        if (target == null)
                            continue;   // an unresolvable target: it keeps its share, places nothing

                        // ⚠ Draw the scale from the SOURCE kind, never the substituted target. The
                        // stamper holds the decoration's own kind block and the roll rewrites only
                        // the model pointer.
                        float scale = kind.ScaleRange.X
                            + ((kind.ScaleRange.Y - kind.ScaleRange.X) * (float)rng.NextDouble());
                        if (scale > target.MaxScale)
                            target.MaxScale = scale;

                        // Step 11: one draw for both distances, from the SOURCE kind's block.
                        // ⚠ Off its own stream, not `rng`: ours is not the original's anyway,
                        // and leaving the substitute/scale draws alone keeps a fade A/B fade-only.
                        var fade = ClutterKindProps.FadeThresholds(
                            kind.FarFadeMin, kind.FarFadeMax, (float)fadeRng.NextDouble());
                        // After every draw, so a dropped model moves no other stamp.
                        if (dropped.Contains(target.Model))
                            continue;
                        // w: a card's fog-volume row, a building's seed (CityModels). No solid shader reads w.
                        float w = target.Solid ? CityModels.Seed(p) : FogVolumeRow(fogVolumes, p);
                        target.Fades.Add(new Color(fade.X, fade.Y, fade.Z, w));

                        // A sprite drops its basis and authored Y, since the shader re-faces it and
                        // its mesh carries the card's extent; a 3D decoration keeps both.
                        // ⚠ The scale compounds onto that basis and never replaces it.
                        var basis = (target.Solid ? cell.OnQuad.Basis : Basis.Identity)
                            .Scaled(new Vector3(scale, scale, scale));
                        // ⚠ Both branches carry the mesh lift. It is where the decoration's own
                        // chain puts the drawn mesh, so dropping it buries C5's lamp glow in the road.
                        var lift = basis * cell.MeshLift;
                        if (!target.Solid)
                            stamps?.Add(new RichStamp(target, target.Instances.Count, tri, cu, cv, scale, lift));
                        target.Instances.Add(target.Solid
                            ? new Transform3D(basis, new Vector3(p.X, p.Y + cell.OnQuad.Origin.Y, p.Z) + lift)
                            : new Transform3D(basis, p + lift));
                        target.Owners.Add(owner);
                    }
                }
    }

    // The triangle's lattice, or null where a guard refuses it, counted in `stats`. The original's stamp and
    // the remake's added one both pass these.
    private static UvTriangle? Lattice(Vector3 a, Vector3 b, Vector3 c, Vector2 uva, Vector2 uvb, Vector2 uvc,
        LatticeStats stats)
    {
        // ⚠ Guard world area and UV area independently. Neither implies the other, and a strip
        // artifact with healthy UVs and no world area plants a row of trees along a line.
        var tri = UvTriangle.Build(a, b, c, uva, uvb, uvc, out var fault);
        if (tri == null)
        {
            if (fault == UvTriangleFault.ZeroWorldArea)
                stats.ZeroWorldArea++;
            else
                stats.ZeroUvArea++;
            return null;
        }

        // A remake-only footprint floor; it fires on 14 triangles in C5 and nowhere else.
        // ⚠ Do not add a slope cull beside it. The original's is authored per kind and defaults to
        // no cull, and no chapter authors it; a hard-coded one measures as inert install-wide.
        float area2 = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
        float xzArea = 0.5f * Mathf.Abs(area2);
        if (xzArea < 0.5f)
            return null;

        // A tripwire for a corrupt UV array, not a knob. Every shipped span is modest, so this
        // should never fire, and the count in the summary line is a finding if it does.
        if (tri.CellCount > MaxLatticeCells)
        {
            stats.OverLargeLattice++;
            if (tri.CellCount > stats.WorstLatticeCells)
                stats.WorstLatticeCells = tri.CellCount;
            return null;
        }
        return tri;
    }

    // Step 9: one uniform draw walked against the kind's cumulative substitution
    // table. The engine subtracts each normalised share from the draw and takes the first entry
    // that sends it negative, which is the same selection as this comparison against the running
    // sum. A kind with no table always stamps itself, and a draw that falls past the last entry
    // (float error only, since the shares sum to 1) does too, the engine's own fallback, which
    // leaves the model pointer at the entry's own node.
    private static Kind? Roll(Kind kind, Random rng, LatticeStats stats)
    {
        if (kind.Substitutes.Count == 0)
            return kind;
        float r = (float)rng.NextDouble();
        foreach (var (cumulative, target) in kind.Substitutes)
        {
            if (r >= cumulative)
                continue;
            if (target == null)
                stats.SubstituteNothing++;
            else if (!ReferenceEquals(target, kind))
                stats.Substituted++;
            return target;
        }
        return kind;
    }

    // Barycentric containment in the triangle's OWN plane (not an XZ projection, a hillside
    // triangle's XZ shadow is a different shape). The slack absorbs the single rounding the
    // affine map ends on; a genuinely misplaced instance misses by metres, not by 1e-3.
    private static bool InSourceTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 p)
    {
        const float slack = 1e-3f;
        var n = (b - a).Cross(c - a);
        float d = n.LengthSquared();
        if (d < 1e-9f)
            return false;
        float w0 = (b - a).Cross(p - a).Dot(n) / d;
        float w1 = (c - b).Cross(p - b).Dot(n) / d;
        float w2 = (a - c).Cross(p - c).Dot(n) / d;
        return w0 >= -slack && w1 >= -slack && w2 >= -slack;
    }

    // The mesh's triangles in its own local space, fan or strip as the polygon says, and how many of
    // them came from a polygon that clears SHOW_BACKFACE. ⚠ Unlike SceneBuilder.EmitCollisionFaces
    // this does not alternate a strip's winding, so the triangles it returns are not consistently
    // wound and cannot be given a sidedness (see BuildSolidCollision).
    private static int AppendTriangles(GameZMesh mesh, List<Vector3> into)
    {
        int oneSided = 0;
        foreach (var poly in mesh.Polygons)
        {
            int n = poly.VertexIndices.Count;
            if (!poly.ShowBackface && n >= 3)
                oneSided += n - 2;
            if (poly.TriangleStrip)
            {
                for (int i = 0; i + 2 < n; i++)
                {
                    into.Add(mesh.Vertices[poly.VertexIndices[i]]);
                    into.Add(mesh.Vertices[poly.VertexIndices[i + 1]]);
                    into.Add(mesh.Vertices[poly.VertexIndices[i + 2]]);
                }
            }
            else
            {
                for (int i = 1; i + 1 < n; i++)
                {
                    into.Add(mesh.Vertices[poly.VertexIndices[0]]);
                    into.Add(mesh.Vertices[poly.VertexIndices[i]]);
                    into.Add(mesh.Vertices[poly.VertexIndices[i + 1]]);
                }
            }
        }

        return oneSided;
    }

    private static double[] Cross(double[] p, double[] q) => new[]
    {
        (p[1] * q[2]) - (p[2] * q[1]),
        (p[2] * q[0]) - (p[0] * q[2]),
        (p[0] * q[1]) - (p[1] * q[0]),
    };

    private static string? FirstTexture(GameZ gamez, GameZMesh mesh)
    {
        foreach (var poly in mesh.Polygons)
            if (poly.MaterialIndex >= 0 && poly.MaterialIndex < gamez.Materials.Count
                && gamez.Materials[poly.MaterialIndex].TextureName is { } tex)
                return tex;
        return null;
    }

    // Distinct example names for a one-line skip summary (many decorations share a name,
    // repeats would read like a bug); the caller keeps the true count beside it.
    private static string SkipExamples(List<string> names)
    {
        var distinct = new List<string>();
        foreach (var n in names)
            if (!distinct.Contains(n))
                distinct.Add(n);
        return distinct.Count > 5
            ? string.Join(", ", distinct.GetRange(0, 5)) + ", …"
            : string.Join(", ", distinct);
    }

    private static string Sanitize(string name)
    {
        Span<char> bad = stackalloc[] { '.', ':', '@', '/', '"', '%' };
        foreach (var ch in bad)
            name = name.Replace(ch, '_');
        return name.Length == 0 ? "clutter_kind" : name;
    }

    // The per-kind properties a stamp draws from: the two the placement applies (scale, fade).
    private static void AdoptBlock(Kind kind, ClutterKindProps block)
    {
        kind.ScaleRange = block.ScaleRange;
        kind.FarFadeMin = block.FarFadeMin;
        kind.FarFadeMax = block.FarFadeMax;
    }

    // Every placement of one kind as one MultiMesh, each instance carrying its fade thresholds as
    // custom data. ⚠ UseCustomData must be set before InstanceCount, or the buffer has no slot.
    private static MultiMesh InstancedMesh(Kind kind, Mesh mesh)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = mesh,
            InstanceCount = kind.Instances.Count,
        };
        for (int i = 0; i < kind.Instances.Count; i++)
        {
            mm.SetInstanceTransform(i, kind.Instances[i]);
            mm.SetInstanceCustomData(i, kind.Fades[i]);
        }
        ClutterCull.Index(mm, kind.Instances);
        return mm;
    }

    // A kind's stamps in one of its further meshes' frames. That frame is the drawn mesh's own
    // for every decoration this install ships. The composition is here so a data change cannot
    // silently drop a part's offset.
    private static List<Transform3D> Composed(List<Transform3D> instances, Transform3D local)
    {
        var composed = new List<Transform3D>(instances.Count);
        foreach (var xf in instances)
            composed.Add(xf * local);
        return composed;
    }

    // A billboard card, turned toward the camera by FaceBasisLines because the source decorations
    // are one-sided quads that would vanish edge-on. Fullbright, SceneBuilder's cylindrical fog, and
    // the archive's own blend-or-scissor verdict. `lit` and `fogged` are the decoration model's own
    // authored flags, emitted as variants so a lit, fogged kind gets the base form.
    // ⚠ A blended card takes depth_prepass_alpha, never depth_draw_never: a kind is one MultiMesh,
    // one draw in buffer order, so a card writing no depth is painted over by every later card.
    private static string ShaderCode(bool lit, bool fogged, bool clampUv, bool spherical, bool blend, bool rich = false, bool veg = false)
    {
        // A listed vegetation card takes the zone's light under Enhanced at either Vegetation Quality.
        string vegLight = (rich || veg) && GraphicsMode.Enhanced ? "    ALBEDO *= csky_vegetation_light;\n" + VegetationBeams.Lines("col.rgb") : "";
        // Enhanced only: a blended card draws after the fog volume's body, so it greys itself.
        bool volumeFog = blend && fogged && GraphicsMode.Enhanced;
        string volumeDecls = volumeFog ? "#include \"res://shaders/csky_fog_volume.gdshaderinc\"\nvarying flat float v_fog_row;" : "";
        string volumeVertex = volumeFog ? "\n    v_fog_row = INSTANCE_CUSTOM.w;" : "";
        string volumeFragment = volumeFog
            ? "    ALBEDO = mix(ALBEDO, csky_fog_volume_color(), csky_fog_volume_over(int(v_fog_row + 0.5), "
                + "CAMERA_POSITION_WORLD, fog_world - CAMERA_POSITION_WORLD, 1.0));\n"
            : "";
        return $$"""
        shader_type spatial;
        render_mode skip_vertex_transform, unshaded, cull_disabled, shadows_disabled{{(blend ? ", blend_mix, depth_prepass_alpha" : "")}}{{(blend || !GraphicsMode.Enhanced ? "" : SceneBuilder.CoverageMode)}};

        uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, {{(clampUv ? "repeat_disable" : "repeat_enable")}};

        // Single-sourced with SceneBuilder so the fog, the gamma-space modulate and the chapter's
        // mip LOD bias cannot drift. The original's bias is one device render state, so a stamped
        // card picks its level exactly as the ground it is planted on does.
        #include "res://shaders/csky_atmosphere.gdshaderinc"
        #include "res://shaders/csky_srgb.gdshaderinc"
        #include "res://shaders/csky_clutter_fade.gdshaderinc"
        #include "res://shaders/csky_mip_bias.gdshaderinc"
        {{(spherical ? FacadeInclude : "")}}{{(rich || veg ? VegetationBeams.Include : "")}}

        // ⚠ Never declare an instance uniform below this include. Godot indexes them by declaration
        // order and merges the mapping across one GeometryInstance3D's materials, so two shaders
        // that disagree read each other's slots.
        #include "res://shaders/csky_instance_uniforms.gdshaderinc"

        varying flat float v_alpha;
        {{volumeDecls}}{{(rich ? RichDecls : "")}}

        void vertex() {
            vec3 origin = MODEL_MATRIX[3].xyz;
            // The authored far fade: past it the card collapses to its planted point and costs no
            // fragments; inside the ramp the fragment stage dithers it out.
            v_alpha = csky_clutter_fade_alpha(origin, CAMERA_POSITION_WORLD, INSTANCE_CUSTOM);{{volumeVertex}}
            // The face below replaces the instance basis. A hidden or cratered stamp has a zero
            // basis, so it is read off here, or the card keeps drawing.
            float live = step(1e-12, dot(MODEL_MATRIX[1].xyz, MODEL_MATRIX[1].xyz));
            float keep = step(0.004, v_alpha) * live;
        {{FaceBasisLines(spherical)}}
        {{(rich ? RichVertexLines : "")}}    VERTEX = (VIEW_MATRIX * vec4(origin + face * VERTEX * keep, 1.0)).xyz;
        }

        void fragment() {
            vec4 col = vec4(csky_srgb_to_linear(COLOR.rgb), COLOR.a) * {{SceneBuilder.SampleAlbedo("UV")}};
            ALBEDO = col.rgb{{(lit ? " * csky_world_light_at(CAMERA_POSITION_WORLD)" : "")}};
        {{(rich ? RichFragmentLines : "")}}{{vegLight}}{{(fogged ? FogLines : "")}}{{volumeFragment}}{{SceneBuilder.TintLine}}
            ALPHA = col.a;
        {{(blend ? "" : ScissorLine)}}{{(blend || !GraphicsMode.Enhanced ? "" : SceneBuilder.CoverageLines + "\n")}}    // Last: a discard leaves the reads above without a mip level (Utils.ShaderOrder).
            if (!csky_clutter_dither_keep(FRAGCOORD.xy, v_alpha)) {
                discard;
            }
        }
        """;
    }

    // A template subtree: root → ground node (first descendant with a mesh; its texture
    // + quad size define what gets decorated and the tiling period) → decoration nodes
    // (a local translation each, sprite mesh on the child below).
    private Template? ParseTemplate(string name)
    {
        var root = FindTemplateRoot(name);
        if (root == null)
        {
            Log.Info("world", $"clutter template not in gamez template={name}");
            return null;
        }
        var ground = FirstWithMesh(_gamez, root);
        if (ground == null || GroundInfo(_gamez, ground) is not { } quad)
        {
            Log.Info("world", $"clutter template has no textured ground quad template={name}");
            return null;
        }
        var template = new Template { GroundTexture = quad.Texture };

        var kinds = new Dictionary<int, Kind>();
        // Genuinely unusable decorations only: no mesh below the node, or no resolvable texture.
        // Collected and logged as one summary line.
        List<string>? skipped = null;
        // The engine's "does not project to polygon" path. No retail decoration takes it.
        // ⚠ A miss must skip and say so, never quietly land at UV (0,0).
        List<string>? offQuad = null;
        foreach (var childIndex in ground.Children)
        {
            var deco = _gamez.Nodes[childIndex];
            var decoMesh = FirstWithMesh(_gamez, deco, includeSelf: false, out var toMesh);
            if (decoMesh == null)
            {
                (skipped ??= new List<string>()).Add(deco.Name);
                continue;
            }
            // ⚠ The stored XZ is the ground quad's interpolated texture UV wrapped into [0, 1), not
            // metres. Basis and Y stay as authored; the solid path needs both.
            var local = deco.Local ?? Transform3D.Identity;
            if (!quad.TryUv(local.Origin, out var uv))
            {
                (offQuad ??= new List<string>()).Add(deco.Name);
                continue;
            }
            // ⚠ The UV is projected from the chain's TOP node, which is where the original casts
            // its ray; the lift below moves the drawn mesh, never the point it is stamped at.
            var cell = (
                OnQuad: new Transform3D(local.Basis, new Vector3(
                    GroundQuad.Wrap(uv.X), local.Origin.Y, GroundQuad.Wrap(uv.Y))),
                MeshLift: toMesh.Origin);

            if (!kinds.TryGetValue(decoMesh.MeshIndex, out var kind))
            {
                if (MakeKind(decoMesh, deco.Name, deco) is not { } made)
                {
                    (skipped ??= new List<string>()).Add(deco.Name);
                    continue;
                }
                kind = made;
                kind.Lift = cell.MeshLift;
                kinds[decoMesh.MeshIndex] = kind;
                template.Kinds.Add(kind);
            }
            kind.CellPlacements.Add(cell);
        }
        if (skipped != null)
            Log.Info("world", $"clutter template skipped decorations template={name} skipped={skipped.Count} examples='{SkipExamples(skipped)}'");
        if (offQuad != null)
            Log.Info("world", $"clutter decorations do not project onto the ground quad template={name} skipped={offQuad.Count} examples='{SkipExamples(offQuad)}'");
        return template.Kinds.Count > 0 ? template : null;
    }

    /// <inheritdoc cref="FindTemplateRoot(GameZ, string)"/>
    private GameZNode? FindTemplateRoot(string name) => FindTemplateRoot(_gamez, name);

    // One decoration kind from the node carrying its mesh. Shared by the template walk and by the
    // substitution-target minting below, so a model reached either way is classified, labelled and
    // rendered identically, a `firtree2` stamped because `firtree1` rolled it must be the same
    // kind of thing as a `firtree2` the template placed itself. Null when the mesh is neither a
    // sprite card nor a solid decoration (no texture, or no SceneBuilder for the solid path).
    private Kind? MakeKind(GameZNode meshNode, string model, GameZNode deco)
    {
        if (SpriteInfo(meshNode.MeshIndex) is { } s)
        {
            return new Kind
            {
                MeshIndex = meshNode.MeshIndex,
                NodeIndex = meshNode.Index,
                Model = model,
                Label = s.Texture,
                Width = s.Width,
                Height = s.Height,
                Billboard = SceneBuilder.ClassifyBillboard(_gamez.Meshes[meshNode.MeshIndex])
                    ?? SceneBuilder.BillboardKind.CylindricalY,
                Lit = _gamez.Meshes[meshNode.MeshIndex].Lighting,
                Fogged = _gamez.Meshes[meshNode.MeshIndex].Fog,
            };
        }
        if (IsSolidDecoration(meshNode.MeshIndex))
        {
            var solid = new Kind
            {
                MeshIndex = meshNode.MeshIndex,
                NodeIndex = meshNode.Index,
                Model = model,
                Label = model,
                Solid = true,
            };
            solid.ExtraParts.AddRange(ExtraMeshes(_gamez, deco, meshNode));
            return solid;
        }
        return null;
    }

    // The kind's near model under `parent`, null for a card with no Rich variant or no model. Its card's Rich
    // material then hands over to it across the band VegetationModels sets.
    private ClutterInstances.Near? NearOf(Kind kind, ClutterInstances.Stamps? rich, Node3D? parent)
    {
        // ponytail: a kind first listed by a lab edit takes no model until the next load.
        if (_modelChapter == null || parent == null || rich?.Material is not ShaderMaterial card)
            return null;
        string species = Extraction.HdModels.NodeKey(kind.Model);
        if (!_models.TryGetValue(species, out var model))
            _models[species] = model = VegetationModels.For(_modelChapter, species, _textures.FindImage(kind.Label));
        if (model == null)
            return null;
        card.SetShaderParameter(VegetationModels.BandParam, VegetationModels.Band);
        if (kind.ModelMaterial == null)
        {
            // The card's handover band as it stands, so a model made after the clumps hands over with its card.
            var material = VegetationModels.Material(model, kind.Lit, kind.Fogged, kind.Width);
            material.SetShaderParameter(CanopyClumps.HandoverParam, card.GetShaderParameter(CanopyClumps.HandoverParam));
            kind.ModelMaterial = material;
        }
        return new ClutterInstances.Near(parent, model.Mesh, kind.ModelMaterial);
    }

    // The building's look-alike under the city, null for a model with no hull. Each stamp's near variant reads its seed.
    private ClutterInstances.City? CityOf(Kind kind)
    {
        if (_modelChapter == null || CityModels.For(_modelChapter, Extraction.HdModels.NodeKey(kind.Model), name => _textures.FindImage(name)) is not { } hull)
            return null;
        ModelRoot ??= new Node3D { Name = ModelRootName };
        var near = hull.Near.Count == 0 ? null : new ClutterInstances.Near(ModelRoot, hull.Near[0], hull.NearMaterial)
        {
            Variants = hull.Near,
            VariantOf = kind.Fades.Select(f => CityModels.VariantOf(f.A, hull.Near.Count)).ToArray(),
        };
        _handBuilt ??= CityGround.HandBuilt(_gamez, _worldName);
        bool[]? hidden = null;
        for (int i = 0; _handBuilt.Count > 0 && i < kind.Instances.Count; i++)
        {
            if (CityGround.OnHandBuilt(_handBuilt, kind.Instances[i].Origin))
                (hidden ??= new bool[kind.Instances.Count])[i] = true;
        }
        return new ClutterInstances.City(hull.Box, hull.BoxMaterial, near) { Hidden = hidden };
    }

    // The hulls a session started under Original put off (CityOf), read once the city is drawn. Each kind takes the
    // look-alike a build under the city gives it, its further meshes the empty one; the Recut after draws them.
    private void ReadCity()
    {
        if (_cityLater == null || !CityModels.On || _exports == null)
            return;
        var later = _cityLater;
        _cityLater = null;
        foreach (var (kind, at, parts) in later)
        {
            if (CityOf(kind) is not { } city)
                continue;
            _exports[at].City = city;
            _exports[at].Instances?.SetCity(city);
            for (int p = at + 1; p <= at + parts; p++)
            {
                _exports[p].City = new ClutterInstances.City(null, null, null);
                _exports[p].Instances?.SetCity(_exports[p].City!);
            }
        }
        // A chapter with no vegetation entry made its model root in CityOf; it stands beside the clutter root as a build's does.
        if (ModelRoot is { } models && models.GetParent() == null)
            _root?.GetParent()?.AddChild(models);
    }

    // The city models' census line, once they are read.
    private void LogCity()
    {
        if (_cityLater != null)
        {
            Log.Info("world", $"city models: {_cityLater.Count} solid kind(s) look for a hull when the city is first drawn");
            return;
        }
        var hulls = _exports!.Where(k => k.City?.Box != null).ToList();
        if (hulls.Count > 0)
        {
            // Solid decorations with no hull (a building not dressed yet, a det half) draw their original mesh in the city.
            var undressed = _exports!.Where((k, i) => k.Solid && k.City == null && _exportedFrom[i].Part == 0).ToList();
            Log.Info("world", $"city models: {hulls.Count} kind(s) with a hull ({(CityModels.On ? "drawn" : "not drawn")}), {hulls.Sum(k => k.Instances?.CellCount ?? 0)} far node(s), {hulls.Sum(k => k.Instances?.ModelCellCount ?? 0)} near node(s), {_exports!.Count(k => k.City is { Box: null })} further mesh(es) it hides, {hulls.Sum(k => k.City!.Hidden?.Count(h => h) ?? 0)} stamp(s) on hand-built tiles it leaves out, {undressed.Sum(k => k.Placements.Count)} solid stamp(s) in {undressed.Count} kind(s) still draw their original; models {string.Join(", ", hulls.Select(k => Extraction.HdModels.NodeKey(k.Model)).Distinct())}");
        }
    }

    // The lab's edits: the Rich variant baked again and handed to each kind's drawn instances, then recut.
    private void Rebake(VegetationEntry entry, VegetationMask? mask)
    {
        if (_stamps == null || ExportedKinds == null)
            return;
        _vegetation = entry;
        _mask = mask;
        BakeRich();
        for (int k = 0; k < _addedFrom; k++)
        {
            var (kind, part) = _exportedFrom[k];
            var export = ExportedKinds[k];
            export.Rich = part == 0 ? RichVariantOf(kind) : null;
            export.Instances?.SetRich(export.Rich);
        }
        // A pick, a set edit or a stroke can change how many added stamps there are, so they are built again.
        BuildAdded();
        Activation?.RebindAdded();
        Recut();
    }

    // The remake-added stamps on each picked texture as kinds of their own, built after the original's.
    // Each listed card of a set draws as one such kind, two where both a forest set and another name it.
    // They stand under one node that Recut shows while Rich is on. A lab edit drops and rebuilds them.
    private void BuildAdded()
    {
        foreach (var old in new[] { _addedRoot, _addedModels })
        {
            old?.GetParent()?.RemoveChild(old);
            old?.QueueFree();
        }
        _addedRoot = _addedModels = null;
        if (_exports == null || _root == null)
            return;
        _exports.RemoveRange(_addedFrom, _exports.Count - _addedFrom);
        _exportedFrom.RemoveRange(_addedFrom, _exportedFrom.Count - _addedFrom);
        AddedCandidates = AddedKept = 0;
        if (_vegetation is not { } entry || PlaceAdded(entry) is not { Count: > 0 } added)
            return;

        _addedRoot = new Node3D { Name = AddedRootName, Visible = VegetationQualitySetting.RichOn };
        _root.AddChild(_addedRoot);
        if (ModelRoot != null)
        {
            _addedModels = new Node3D { Name = "added" };
            ModelRoot.AddChild(_addedModels);
        }
        // The census counts the original's kinds; an added kind shares its card's verdict anyway.
        int blend = BlendCardKinds, scissor = ScissorCardKinds;
        foreach (var (kind, mass) in added)
        {
            LoadProgress.Tick();
            if (BuildKindInstance(kind) is not { } mmi)
                continue;
            var rich = RichVariantOf(kind);
            var near = NearOf(kind, rich, _addedModels);
            _exports.Add(new KindExport
            {
                Rich = rich,
                Near = near,
                Model = kind.Model,
                Texture = kind.Label,
                Mesh = (ArrayMesh)mmi.Multimesh!.Mesh,
                Material = mmi.MaterialOverride,
                NodeBias = NodeBiasOf(kind),
                Width = kind.Width,
                Height = kind.Height,
                CullMargin = CullMarginOf(kind),
                Placements = kind.Instances,
                Fades = kind.Fades,
                Owners = kind.Owners,
                Instances = ClutterInstances.Draw(_addedRoot, mmi, kind.Instances, kind.Fades, rich, near),
                Added = true,
                Mass = mass,
            });
            _exportedFrom.Add((kind, 0));
        }
        BlendCardKinds = blend;
        ScissorCardKinds = scissor;
    }

    // Walks the world for every picked texture's candidates and bakes each on a stream of its own, so no
    // added stamp moves an original one. A candidate takes VegetationScatter.DrawsPerStamp draws whatever
    // the mask holds, and one the mask drops or an overlay covers keeps its index with a zero basis.
    // Returns the added kinds with each one's forest flag, in first-stamped order.
    private List<(Kind Kind, bool Mass)> PlaceAdded(VegetationEntry entry)
    {
        var added = new List<(Kind Kind, bool Mass)>();
        var byMember = new Dictionary<(Kind, bool), Kind>();
        var rich = new Dictionary<Kind, (List<Transform3D> Xf, List<Color> Colors)>();
        var bySet = new Dictionary<string, Picked?>(StringComparer.OrdinalIgnoreCase);
        int richSeed = VegetationVariation.Seed(PlacementSeed, entry.Seed);
        var rng = new Random(VegetationScatter.StreamSeed(richSeed));
        var seen = new HashSet<(int, int, int)>();
        var stats = new LatticeStats();
        int deduped = 0, overDense = 0, minted = 0, overlaid = 0;
        AddedOffHangars = 0;
        // A rail, road or decal laid over picked ground shows there instead, so no added stamp stands on it.
        // Transitions are exempt: the forest-edge blends sit over C1's fields, where the hedgerow stamps stand.
        var overlays = VegetationGround.OverlaysOn(_gamez,
            tex => VegetationScatter.Stamped(entry, tex) != null || VegetationGround.IsTransition(tex), _worldName);
        // The along sets draw on a stream of their own, so the texture sets keep every draw they had without them.
        var alongRng = new Random(VegetationScatter.StreamSeed(richSeed) ^ AlongStream);
        var along = Along.Select(a => (Picked: ResolveSet(a.Set, false), a.Weight)).Where(a => a.Picked != null).ToList();

        ForEachTriangle(_worldName, Resolve, stats, (picked, a, b, c, uva, uvb, uvc, owner) =>
        {
            // Brushed ground grows nothing at neutral, so a triangle no stroke thickened takes no candidate.
            if (picked.Brushed && _mask?.ThickenedIn(Math.Min(a.X, Math.Min(b.X, c.X)), Math.Min(a.Z, Math.Min(b.Z, c.Z)),
                Math.Max(a.X, Math.Max(b.X, c.X)), Math.Max(a.Z, Math.Max(b.Z, c.Z))) != true)
                return;
            if (Lattice(a, b, c, uva, uvb, uvc, stats) is not { } tri)
                return;
            Stamp(picked, tri, owner, null);
        });

        // The along sets grow on every ground their weight reaches, bare patches too, so a channel's line runs on through them.
        var alongStats = new LatticeStats();
        if (along.Count > 0)
        {
            ForEachTriangle(_worldName, _ => along, alongStats, (sets, a, b, c, uva, uvb, uvc, owner) =>
            {
                bool weighs = AlongReach?.Invoke(Math.Min(a.X, Math.Min(b.X, c.X)), Math.Min(a.Z, Math.Min(b.Z, c.Z)),
                    Math.Max(a.X, Math.Max(b.X, c.X)), Math.Max(a.Z, Math.Max(b.Z, c.Z))) != false
                    && sets.Exists(s => Weighs(s.Weight, a, b, c));
                if (!weighs || Lattice(a, b, c, uva, uvb, uvc, alongStats) is not { } tri)
                    return;
                foreach (var (set, weight) in sets)
                {
                    if (Weighs(weight, a, b, c))
                        Stamp(set!, tri, owner, weight);
                }
            });
        }
        foreach (var (kind, (xf, colors)) in rich)
        {
            kind.RichInstances = xf.ToArray();
            kind.RichColors = colors.ToArray();
        }
        if (bySet.Count > 0)
            Log.Info("world", $"clutter added stamps: sets={string.Join(",", bySet.Where(s => s.Value != null).Select(s => s.Key))} candidates={AddedCandidates} kept={AddedKept} overlaid={overlaid} off_hangars={AddedOffHangars} dedup_rejected={deduped} over_dense={overDense} skipped_no_clutter_flag={stats.NoClutterFlagged} kinds={string.Join(", ", added.Select(k => $"{k.Kind.Label}{(k.Mass ? " (forest)" : "")} x{k.Kind.Instances.Count}"))}");
        return added;

        // Whether an along weight reaches a triangle, read over its bounds 3 x 3. A field sampled at a third of the
        // triangle's side or finer shows there.
        static bool Weighs(Func<float, float, float> weight, Vector3 a, Vector3 b, Vector3 c)
        {
            float x0 = Math.Min(a.X, Math.Min(b.X, c.X)), x1 = Math.Max(a.X, Math.Max(b.X, c.X));
            float z0 = Math.Min(a.Z, Math.Min(b.Z, c.Z)), z1 = Math.Max(a.Z, Math.Max(b.Z, c.Z));
            for (int k = 0; k < 9; k++)
            {
                if (weight(Mathf.Lerp(x0, x1, (k % 3) / 2f), Mathf.Lerp(z0, z1, (k / 3) / 2f)) > 0f)
                    return true;
            }
            return false;
        }

        // One triangle's candidates of `picked`, kept by `weight` at each where it is given, else by the brush mask.
        void Stamp(Picked picked, UvTriangle tri, int owner, Func<float, float, float>? weight)
        {
            double perRepeat = VegetationScatter.PerRepeat(picked.Set.Density, tri);
            if (perRepeat > VegetationScatter.MaxPerRepeat)
            {
                overDense++;
                return;
            }
            foreach (var cand in VegetationScatter.OnTriangle(tri, picked.Cell, perRepeat, picked.Keys, seen, ref deduped))
            {
                var member = picked.Members[cand.Member];
                // An along candidate is kept or dropped first, by its weight at its point. The weight never changes after the bake,
                // so a dropped one takes no draws and no zero-scaled index. Its band holds more dropped candidates than kept ones.
                var point = tri.World(cand.U, cand.V);
                if (weight != null && !VegetationScatter.Keeps(cand, 2f * weight(point.X, point.Z), alongRng.NextDouble()))
                {
                    AddedCandidates++;
                    continue;
                }
                var draws = picked.Brushed ? VegetationScatter.BrushStream(richSeed, point) : weight != null ? alongRng : rng;
                var v = VegetationVariation.Draw(tri, cand.U, cand.V, entry.Find(member.Model)!, draws);
                float fadeDraw = (float)draws.NextDouble();
                var foot = tri.World(v.U, v.V);
                var origin = foot + member.Lift;
                float density = _mask?.At(origin.X, origin.Z) ?? 1f;
                // Rebuilt on every stroke, so brushed ground keeps no zero-scaled index where nothing was painted.
                if (picked.Brushed && density <= 1f)
                    continue;
                // The Original stands unvaried and is never drawn; Rich carries the variation and the drops.
                var at = point + member.Lift;
                // Brushed ground is every unpicked texture, and an along set's every texture, so the overlay bins hold them.
                // The painter or the weight steers instead.
                bool covered = !picked.Brushed && weight == null && overlays.Covers(foot);
                bool onHangar = Hangars.Covers(foot, member.Width / 2f) || Ways.Covers(foot, member.Width / 2f);
                bool kept = !onHangar && (weight != null || (picked.Brushed ? VegetationScatter.BrushKeeps(cand, density, v.Keep)
                    : !covered && VegetationScatter.Keeps(cand, density, v.Keep)));
                overlaid += covered ? 1 : 0;
                AddedOffHangars += onHangar ? 1 : 0;
                if (weight != null && !kept)
                {
                    AddedCandidates++;
                    continue;
                }
                if (!byMember.TryGetValue((member, picked.Set.Mass), out var kind))
                {
                    byMember[(member, picked.Set.Mass)] = kind = member.AddedTwin();
                    rich[kind] = (new List<Transform3D>(), new List<Color>());
                    added.Add((kind, picked.Set.Mass));
                }
                var fade = ClutterKindProps.FadeThresholds(member.FarFadeMin, member.FarFadeMax, fadeDraw);
                kind.Instances.Add(new Transform3D(Basis.Identity, at));
                kind.Fades.Add(new Color(fade.X, fade.Y, fade.Z, FogVolumeRow(_fogVolumes, at)));
                kind.Owners.Add(owner);
                var basis = Basis.Identity.Scaled(new Vector3(v.Mirror ? -1f : 1f, 1f, 1f));
                rich[kind].Xf.Add(new Transform3D(kept ? basis : basis.Scaled(Vector3.Zero), origin));
                rich[kind].Colors.Add(v.Tint);
                AddedCandidates++;
                AddedKept += kept ? 1 : 0;
            }
        }

        // The set a texture stamps, or the brush's on unpicked ground, with its members resolved to card kinds, once per set.
        Picked? Resolve(string texture)
        {
            bool brushed = false;
            if (VegetationScatter.Stamped(entry, texture) is not { } set)
            {
                if (VegetationScatter.Brushed(entry, texture) is not { } brush)
                    return null;
                (set, brushed) = (brush, true);
            }
            return ResolveSet(set, brushed);
        }

        Picked? ResolveSet(VegetationSet set, bool brushed)
        {
            string key = brushed ? $"{set.Name} (brush)" : set.Name;
            if (bySet.TryGetValue(key, out var known))
                return known;
            var members = set.Models.Select(m => entry.Find(m) == null ? null : _kindsByModel.GetValueOrDefault(m) ?? ResolveModel(m, ref minted))
                .Select(k => k is { Solid: false } ? k : null).ToArray();
            Picked? picked = null;
            if (members.All(k => k != null))
                picked = new Picked(set, members!, members.Select(k => k!.MeshIndex).ToArray(), new VegetationScatter.Scatter(VegetationScatter.ScatterSeed(richSeed, set.Name)), brushed);
            else
                Log.Warn("world", $"clutter added stamps: set '{set.Name}' names a model this chapter draws no card for, so it stamps nothing");
            bySet[key] = picked;
            return picked;
        }
    }

    // Replays the kept card stamps in walk order on the Rich stream, drawing for each stamp whose
    // landing kind is listed. Index-aligned with each kind's Instances, and never touching them, so
    // the Original stamp stays bit for bit. Each listed stamp takes the same draw count, the last the
    // keep draw. A stamp the mask or its kind's keep drops keeps its index with a zero basis, as a
    // cratered one does.
    private void BakeRich()
    {
        _canopy = null;
        if (_vegetation is not { } entry || _stamps == null)
            return;
        foreach (var kind in _allKinds)
        {
            // ⚠ Never list a solid decoration: its collider is placed from the Original stamp.
            kind.Veg = kind.Solid ? null : entry.Find(kind.Model);
            kind.RichInstances = kind.Veg != null ? new Transform3D[kind.Instances.Count] : null;
            kind.RichColors = kind.Veg != null ? new Color[kind.Instances.Count] : null;
        }
        var rng = new Random(VegetationVariation.Seed(PlacementSeed, entry.Seed));
        int baked = 0, mirrored = 0, clamped = 0, dropped = 0, thinned = 0;
        RichOffHangars = 0;
        foreach (var s in _stamps)
        {
            if (s.Target.Veg is not { } veg)
                continue;
            var v = VegetationVariation.Draw(s.Tri, s.U, s.V, veg, rng);
            var basis = Basis.Identity.Scaled(new Vector3(v.Mirror ? -s.Scale : s.Scale, s.Scale, s.Scale));
            var origin = s.Tri.World(v.U, v.V) + s.Lift;
            // One draw decides both the mask and the kind's keep, so neither moves a stream.
            float density = _mask?.At(origin.X, origin.Z) ?? 1f;
            bool onHangar = Hangars.Covers(origin, s.Scale * s.Target.Width / 2f) || Ways.Covers(origin, s.Scale * s.Target.Width / 2f);
            bool kept = VegetationVariation.Kept(v, veg, density) && !onHangar;
            bool maskKept = VegetationMask.Keeps(density, v.Keep, added: false);
            RichOffHangars += onHangar ? 1 : 0;
            s.Target.RichInstances![s.Index] = new Transform3D(kept ? basis : basis.Scaled(Vector3.Zero), origin);
            s.Target.RichColors![s.Index] = v.Tint;
            baked++;
            mirrored += v.Mirror ? 1 : 0;
            clamped += v.Clamped ? 1 : 0;
            dropped += maskKept ? 0 : 1;
            thinned += maskKept && !kept && !onHangar ? 1 : 0;
        }
        Log.Info("world", $"clutter rich variation: listed_kinds={_allKinds.FindAll(k => k.Veg != null).Count} stamps={baked} mirrored={mirrored} jitter_clamped={clamped} mask_dropped={dropped} keep_dropped={thinned} off_hangars={RichOffHangars} seed={entry.Seed}");
    }

    // The templates.zrd per-kind properties attached to the parsed kinds, and every `substitute`
    // target resolved to the kind its stamps will land in. Runs ONCE, after every template is
    // parsed and before a single lattice cell is walked, for two reasons: a target may be another
    // template's decoration (so all templates must exist first), and a target may be no template's
    // decoration at all (so a kind has to be minted, which cannot happen mid-walk, where
    // PlaceOnTriangle is iterating Template.Kinds by index).
    private void ResolveProperties(Dictionary<string, Template> templates)
    {
        _allKinds.Clear();
        _kindsByModel.Clear();
        foreach (var template in templates.Values)
            foreach (var kind in template.Kinds)
            {
                _allKinds.Add(kind);
                // ⚠ First-seen wins, matching the engine's one model per name. C5 carries the same
                // building as four meshes, so otherwise the target depends on who rolled it.
                if (kind.Model.Length > 0)
                    _kindsByModel.TryAdd(kind.Model, kind);
            }
        if (_props == null)
            return;

        // Two passes: every kind gets its own block's scale first, because minting a target below
        // appends to _allKinds and a target minted for one source may be another source's target.
        foreach (var kind in _allKinds)
            if (_props.Find(kind.Model) is { } block)
                AdoptBlock(kind, block);

        int minted = 0, missing = 0;
        // ⚠ Indexed, and bounded to the sources present now. Minting appends, and a minted kind
        // takes its block's scale but never its own substitutes: a stamp is rolled once.
        for (int i = 0, sources = _allKinds.Count; i < sources; i++)
        {
            var kind = _allKinds[i];
            if (_props.Find(kind.Model) is not { Substitutes.Count: > 0 } block)
                continue;
            var table = new List<(float Cumulative, Kind? Target)>(block.Substitutes.Count);
            float acc = 0f;
            foreach (var sub in block.Substitutes)
            {
                acc += sub.Fraction;
                // ⚠ An entry naming the kind's own model stays in this kind. Routing it through
                // first-seen instead would shuffle instances between C5's mesh duplicates and move
                // goldens for a distinction the original cannot express.
                var target = string.Equals(sub.Model, kind.Model, StringComparison.OrdinalIgnoreCase)
                    ? kind
                    : ResolveModel(sub.Model, ref minted);
                if (target == null)
                    missing++;
                table.Add((acc, target));
            }
            kind.Substitutes = table;
        }

        if (minted > 0 || missing > 0)
            Log.Info("world", $"clutter substitute targets: minted={minted} unresolvable={missing}");
    }

    // A substitution target as a kind: an existing one, or minted from the gamez node of that name.
    // Null is the engine's own unresolvable-target path, which keeps its share and places nothing.
    // No placed retail decoration reaches it, so the branch is fidelity rather than a live case.
    private Kind? ResolveModel(string model, ref int minted)
    {
        if (_kindsByModel.TryGetValue(model, out var known))
            return known;

        // The engine's lookup reaches any model in the gamez, not only those under a template.
        // C5's cb00b and C3's palmtree2/3 are authored as substitution targets only.
        foreach (var node in _gamez.Nodes)
        {
            if (!string.Equals(node.Name, model, StringComparison.OrdinalIgnoreCase))
                continue;
            if (FirstWithMesh(_gamez, node, true, out var toMesh) is not { } meshNode)
                continue;
            if (MakeKind(meshNode, model, node) is not { } kind)
                continue;
            kind.Lift = toMesh.Origin;
            if (_props?.Find(model) is { } block)
                AdoptBlock(kind, block);
            _kindsByModel[model] = kind;
            _allKinds.Add(kind);
            minted++;
            return kind;
        }
        return null;
    }

    // A 3D decoration: anything with real geometry that is NOT a billboard card. C2's
    // filmblock/resblock buildings and parklot Studebakers, C5's cblock city blocks (2-27
    // polygons, up to 108 m tall). Requires a SceneBuilder to render through, without one
    // these fall back to the skip list.
    private bool IsSolidDecoration(int meshIndex)
    {
        if (_scene == null || meshIndex < 0 || meshIndex >= _gamez.Meshes.Count)
            return false;
        var mesh = _gamez.Meshes[meshIndex];
        if (mesh.Polygons.Count == 0 || mesh.Vertices.Count == 0)
            return false;
        // Not a card by the shared rule (nulls, a legacy extraction, fall through to the
        // shape heuristic in IsSpriteCard, which SpriteInfo already applied and rejected).
        return !IsSpriteCard(mesh);
    }

    // Only genuine sprite cards billboard, decided by the gamez model through the shared
    // SceneBuilder.ClassifyBillboard rather than a local shape guess. A Default model is not
    // skipped here; it takes the solid path in IsSolidDecoration.
    private (string Texture, float Width, float Height)? SpriteInfo(int meshIndex)
    {
        var mesh = _gamez.Meshes[meshIndex];
        var tex = FirstTexture(_gamez, mesh);
        if (tex == null || mesh.Vertices.Count == 0 || !IsSpriteCard(mesh))
            return null;
        Vector3 min = mesh.Vertices[0], max = mesh.Vertices[0];
        foreach (var v in mesh.Vertices)
        {
            min = min.Min(v);
            max = max.Max(v);
        }
        return (tex, max.X - min.X, max.Y - min.Y);
    }

    // Walk the placed world (the same set WorldBuilder renders: world children +
    // partition-referenced subtrees, nearest LOD only) and stamp each template onto
    // every polygon textured with its ground texture.
    private void PlaceOnWorld(Dictionary<string, Template> templates, string worldName)
    {
        var seen = new HashSet<(int Kind, int X, int Z)>(); // dedup across decal-layered coplanar polys

        // ⚠ Seed this stream fixed, never from Rng.Master. A chapter's forest is the same forest on
        // every launch in the original, and the master rerolls the species mix on an unpinned run.
        // This is not the original's stream and cannot be, so do not try to match it.
        var rng = new Random(PlacementSeed);
        var fadeRng = new Random(PlacementSeed);   // the fade's own stream, see PlaceOnTriangle

        var city = _scene?.Ground;
        var squeezed = new List<(Template Template, Vector3 A, Vector3 B, Vector3 C, int Owner)>();
        var square = new List<(Template Template, Vector3 A, Vector3 B, Vector3 C)>();
        ForEachTriangle(worldName, tex => templates.GetValueOrDefault(tex), _stats,
            (template, a, b, c, uva, uvb, uvc, owner) =>
            {
                bool paints = city?.Paints(template.GroundTexture) == true;
                bool band = paints && Lattice(a, b, c, uva, uvb, uvc, new LatticeStats()) is { } tri && CityGround.Squeezed(tri);
                var before = band ? _allKinds.ConvertAll(k => k.Instances.Count) : null;
                PlaceOnTriangle(template, a, b, c, uva, uvb, uvc, owner, seen, _stats, rng, fadeRng, _fogVolumes, _stamps, Dropped);
                if (before != null)
                {
                    squeezed.Add((template, a, b, c, owner));
                    for (int k = 0; k < before.Count; k++)
                    {
                        for (int i = before[k]; i < _allKinds[k].Instances.Count; i++)
                            (_allKinds[k].Squeezed ??= new HashSet<int>()).Add(i);
                    }
                }
                else if (paints)
                {
                    square.Add((template, a, b, c));
                }
            });
        if (squeezed.Count > 0)
            Restamp(squeezed, square, city!.TileM);
        foreach (var t in TemplateGround)
        {
            if (templates.GetValueOrDefault(t.Texture) is { } template)
                PlaceOnTriangle(template, t.A, t.B, t.C, t.UvA, t.UvB, t.UvC, t.Owner, seen, _stats, rng, fadeRng, _fogVolumes, _stamps, Dropped);
        }
    }

    // The squeezed triangles' lots again, in the square frame the floor and the paint over them use. They are kinds and
    // streams of their own, so no original stamp moves. One under a clear square polygon takes none: that one
    // stamps the same lots already.
    private void Restamp(List<(Template Template, Vector3 A, Vector3 B, Vector3 C, int Owner)> squeezed,
        List<(Template Template, Vector3 A, Vector3 B, Vector3 C)> square, float tileM)
    {
        var before = _allKinds.ConvertAll(k => k.Instances.Count);
        var seen = new HashSet<(int, int, int)>();
        var stats = new LatticeStats();
        var (rng, fadeRng) = (new Random(PlacementSeed), new Random(PlacementSeed));
        int covered = 0;
        Vector2 Uv(Vector3 p) => new Vector2(p.X, p.Z) / tileM;
        foreach (var (template, a, b, c, owner) in squeezed)
        {
            var centre = (a + b + c) / 3f;
            if (square.Exists(s => s.Template == template && VegetationGround.HeightIn(s.A, s.B, s.C, centre) is { } y
                && MathF.Abs(y - centre.Y) <= CityGround.CoplanarM))
            {
                covered++;
                continue;
            }
            PlaceOnTriangle(template, a, b, c, Uv(a), Uv(b), Uv(c), owner, seen, stats, rng, fadeRng, _fogVolumes, null, Dropped);
        }
        for (int k = 0; k < before.Count; k++)
        {
            if (_allKinds[k].Instances.Count > before[k])
                _allKinds.Add(_allKinds[k].SplitRestamped(before[k]));
        }
        Log.Info("world", $"city restamp: {squeezed.Count} squeezed triangle(s), {covered} under a clear square one; {_allKinds.Sum(k => k.Squeezed?.Count ?? 0)} stamp(s) the city hides, {_allKinds.Where(k => k.Restamped).Sum(k => k.Instances.Count)} it stands instead");
    }

    // Every triangle of the placed world whose polygon's texture `select` answers, past the engine's two
    // polygon gates. Each comes in world space with its UVs and its owner, the gamez node whose mesh it
    // is, which every stamp carries (ClutterActivation).
    private void ForEachTriangle<T>(string worldName, Func<string, T?> select, LatticeStats stats,
        Action<T, Vector3, Vector3, Vector3, Vector2, Vector2, Vector2, int> place)
        where T : class
    {
        GameZNode? world = null;
        foreach (var n in _gamez.Nodes)
            if (n.Kind == "World" && string.Equals(n.Name, worldName, StringComparison.OrdinalIgnoreCase))
            {
                world = n;
                break;
            }
        if (world == null)
            return;

        void Walk(int nodeIndex, Transform3D xf)
        {
            if (nodeIndex < 0 || nodeIndex >= _gamez.Nodes.Count)
                return;
            var node = _gamez.Nodes[nodeIndex];
            if (WorldBuilder.SkipWorldNode(node) || (node.Kind == "Lod" && node.LodRangeMin != 0f))
                return;
            if (node.Local is { } local)
                xf *= local;
            if (node.MeshIndex >= 0 && node.MeshIndex < _gamez.Meshes.Count)
                OnMesh(_gamez.Meshes[node.MeshIndex], xf, nodeIndex);
            foreach (var c in node.Children)
                Walk(c, xf);
        }
        foreach (var c in world.Children)
            Walk(c, Transform3D.Identity);
        if (world.PartitionNodes != null)
            foreach (var idx in world.PartitionNodes)
                Walk(idx, Transform3D.Identity);

        void OnMesh(GameZMesh mesh, Transform3D xf, int owner)
        {
            // Each walk visits the whole world, for most of a second on a generated one, so the window is checked per mesh.
            LoadProgress.Tick();
            foreach (var poly in mesh.Polygons)
            {
                if (poly.MaterialIndex < 0 || poly.MaterialIndex >= _gamez.Materials.Count)
                    continue;
                var tex = _gamez.Materials[poly.MaterialIndex].TextureName;
                if (tex == null || select(tex) is not { } picked)
                    continue;
                // The engine's gate: it picks which coplanar layer decorates, not whether ground is bare.
                // ⚠ Never pair it with a map-wide cblock4/5/6 suppression. The gate alone empties C5's
                // downtown, the suppression alone doubles the city; they are one coupled change.
                if (poly.NoClutter)
                {
                    stats.NoClutterFlagged++;
                    continue;
                }
                // Always layer 0: no polygon in the install names a registered template above it.
                // A null UV array has no lattice, which the engine skips and so does this.
                int n = poly.VertexIndices.Count;
                var uvs = poly.UvCoords;
                if (uvs == null || uvs.Count < n)
                {
                    stats.NoUvArray++;
                    continue;
                }
                // Same enumeration as SceneBuilder.EmitPolygon, so surface heights match what renders.
                // ⚠ Index UVs by corner position, never by vertex id. C1 model 953 lists one vertex at
                // two corners with two UVs, and the id route stamps it in the wrong texture frame.
                if (poly.TriangleStrip)
                {
                    for (int i = 0; i + 2 < n; i++)
                        place(picked,
                            xf * mesh.Vertices[poly.VertexIndices[i]],
                            xf * mesh.Vertices[poly.VertexIndices[i + 1]],
                            xf * mesh.Vertices[poly.VertexIndices[i + 2]],
                            uvs[i], uvs[i + 1], uvs[i + 2], owner);
                }
                else
                {
                    for (int i = 1; i + 1 < n; i++)
                        place(picked,
                            xf * mesh.Vertices[poly.VertexIndices[0]],
                            xf * mesh.Vertices[poly.VertexIndices[i]],
                            xf * mesh.Vertices[poly.VertexIndices[i + 1]],
                            uvs[0], uvs[i], uvs[i + 1], owner);
                }
            }
        }
    }

    // ---------------------------------------------------------------- rendering

    // Key bits: 1 lit, 2 fogged, 4 clampUv, 8 spherical, 16 blend, 32 rich, 64 veg. Next free bit is 128.
    // ⚠ Keep the graphics mode out of the key: the cutout variant's coverage lines follow it
    // through ShaderTwins, one process-lifetime pair per key.
    private ModeShader SpriteShader(bool lit, bool fogged, bool clampUv, bool spherical, bool blend, bool rich = false, bool veg = false)
    {
        int key = (lit ? 1 : 0) | (fogged ? 2 : 0) | (clampUv ? 4 : 0) | (spherical ? 8 : 0) | (blend ? 16 : 0)
            | (rich ? 32 : 0) | (veg ? 64 : 0);
        ShaderTwins.EnsureCurrent();
        if (!SpriteShaders.TryGetValue(key, out var twins))
        {
            SpriteShaders[key] = twins = ShaderTwins.Make(() => ShaderCode(lit, fogged, clampUv, spherical, blend, rich, veg),
                "clutter-sprite", $"clutter-sprite:{key:x}");
        }
        return twins;
    }

    // All instances of one kind as a single MultiMesh draw call. Null when an isolation run
    // (--hide-alpha) asked for this kind's transparency class to be left out.
    private MultiMeshInstance3D? BuildKindInstance(Kind kind)
    {
        var tex = _textures.Find(kind.Label);
        // ⚠ Read the verdict straight off the Find above and nowhere else; it is what sets the
        // archive's Last* fields. A card whose alpha the archive calls soft blends, exactly as the
        // same texture does on a world surface, so foliage and glow are not cut here alone.
        bool blend = tex != null && _textures.LastHadAlpha && _textures.LastAlphaIsSoft;
        var alpha = blend ? SceneBuilder.TransparencyClass.BlendCard : SceneBuilder.TransparencyClass.ScissorCard;
        if (blend)
            BlendCardKinds++;
        else
            ScissorCardKinds++;
        if (_scene != null && _scene.HiddenAlpha.HasFlag(alpha))
            return null;
        // Clamp when the card's UVs never leave the unit square, the same data-driven rule as
        // SceneBuilder's world surfaces; wrapping bleeds the texture's opposite edge in at the
        // UV border (the hairline-seam / tracer-tail artifact).
        bool clampUv = SceneBuilder.UvsWithinUnitSquare(_gamez.Meshes[kind.MeshIndex].Polygons, pass: 0);
        bool spherical = kind.Billboard == SceneBuilder.BillboardKind.Spherical;
        bool veg = !kind.Solid && _vegetation?.Find(kind.Model) != null;
        var mat = ShaderTwins.Follow(new ShaderMaterial(), SpriteShader(kind.Lit, kind.Fogged, clampUv, spherical, blend, veg: veg));
        if (tex != null)
            mat.SetShaderParameter("albedo_tex", tex);
        kind.MakeRichMaterial = () =>
        {
            var rich = ShaderTwins.Follow(new ShaderMaterial(), SpriteShader(kind.Lit, kind.Fogged, clampUv, spherical, blend, rich: true));
            if (tex != null)
                rich.SetShaderParameter("albedo_tex", tex);
            rich.SetShaderParameter(VegetationModels.ReachParam, VegetationModels.ReachSq);
            return rich;
        };

        var mm = InstancedMesh(kind, BuildSpriteMesh(kind.MeshIndex));

        return new MultiMeshInstance3D
        {
            Multimesh = mm,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = CullMarginOf(kind),
            Name = Sanitize(kind.Label),
        };
    }

    // The billboard shader swings verts outside the MultiMesh's static AABB, so the card's own
    // width is the margin, ⚠ GROWN BY THE LARGEST SCALE any of its instances actually got.
    // C2's spruce reaches 3.0×, and a margin left at 1× would pop a third of
    // that card off the screen edge. Measured from the placements rather than from the kind's own
    // scale_range, because a kind reached by substitution is scaled by its sources' ranges.
    private float CullMarginOf(Kind kind) => kind.Width * kind.MaxScale;

    // The world's cross-node draw-order tie-break, taken through SceneBuilder so a decoration and
    // the world node it was stamped from land on the same rank. Every instance of a kind shares one
    // value, because a MultiMesh has a single instance-uniform set.
    private float NodeBiasOf(Kind kind)
        => _scene?.NodeBiasOf(kind.NodeIndex) ?? (kind.NodeIndex * SceneBuilder.NodeOrderBias);

    private MultiMeshInstance3D? BuildSolidInstance(Kind kind)
    {
        // The clutter-fade variant of the world materials: the same surfaces, plus the per-instance
        // distance fade the sprite shader carries, so a city block fades like the card beside it.
        var mesh = _scene?.SharedMesh(kind.MeshIndex, clutterFade: true, node: _gamez.Nodes[kind.NodeIndex]);
        if (mesh == null)
            return null;
        var mm = InstancedMesh(kind, mesh);

        var mmi = new MultiMeshInstance3D
        {
            Multimesh = mm,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Name = Sanitize(kind.Label),
        };
        ClutterInstances.SetNodeBias(mmi, NodeBiasOf(kind));
        return mmi;
    }

    // One further mesh of a decoration's chain, drawn over the kind's own stamps already moved
    // into that mesh's frame. Same materials, same fades and the same draw-order bias as the
    // mesh it belongs with, because it is one building, not a second decoration.
    private MultiMeshInstance3D? BuildSolidPart(Kind kind, int meshIndex, int nodeIndex, List<Transform3D> placements)
    {
        var mesh = _scene?.SharedMesh(meshIndex, clutterFade: true, node: _gamez.Nodes[nodeIndex]);
        if (mesh == null)
            return null;
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = mesh,
            InstanceCount = placements.Count,
        };
        for (int i = 0; i < placements.Count; i++)
        {
            mm.SetInstanceTransform(i, placements[i]);
            mm.SetInstanceCustomData(i, kind.Fades[i]);
        }
        ClutterCull.Index(mm, placements);
        var mmi = new MultiMeshInstance3D
        {
            Multimesh = mm,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Name = Sanitize(kind.Label + "_" + meshIndex),
        };
        ClutterInstances.SetNodeBias(mmi, NodeBiasOf(kind));
        return mmi;
    }

    // Returns each kind's attachment slots, its own mesh first and then each of ExtraParts in order.
    private Dictionary<Kind, List<(Rid, int)?[]>> BuildSolidCollision(Node3D root, List<Kind> kinds)
    {
        // One shape per distinct decoration mesh, keyed by MeshIndex, a decoration's further
        // meshes included. That over-counts C5's mesh duplicates, but at about 40 triangles a
        // shape it is not worth a geometry hash.
        var shapes = _solidShapes = new Dictionary<int, ConcavePolygonShape3D>();
        var tris = new List<Vector3>();
        foreach (var kind in kinds)
        {
            Shape(kind.MeshIndex);
            foreach (var (meshIndex, _, _) in kind.ExtraParts)
                Shape(meshIndex);
        }

        SolidCollisionShapes = shapes.Count;
        var slots = new Dictionary<Kind, List<(Rid, int)?[]>>();
        if (shapes.Count == 0)
            return slots;

        // The shapes are referenced by the physics server through their RIDs only, which does
        // not keep the Godot Ref alive. Anchor them on the clutter root so their lifetime is
        // the scene tree's, without this the GC can free a shape out from under live bodies.
        var anchor = new Godot.Collections.Array();
        foreach (var s in shapes.Values)
            anchor.Add(s);
        root.SetMeta(SharedShapeMeta, anchor);

        var regions = new Dictionary<(int, int), StaticBody3D>();
        var shapeCounts = new Dictionary<StaticBody3D, int>();
        foreach (var kind in kinds)
        {
            var parts = slots[kind] = new List<(Rid, int)?[]> { Attach(kind.MeshIndex, kind.Instances) };
            foreach (var (meshIndex, local, _) in kind.ExtraParts)
                parts.Add(Attach(meshIndex, Composed(kind.Instances, local)));
        }
        return slots;

        void Shape(int meshIndex)
        {
            if (shapes.ContainsKey(meshIndex))
                return;
            tris.Clear();
            int oneSided = AppendTriangles(_gamez.Meshes[meshIndex], tris);
            if (tris.Count == 0)
                return;
            // ⚠ Two-sided where SceneBuilder's world colliders are one-sided, and not for want of
            // the flag. This triangulation does not alternate a strip's winding, so the triangles
            // have no agreed front. Whether the original holds these at all is undecoded.
            var shape = new ConcavePolygonShape3D { Data = tris.ToArray(), BackfaceCollision = true };
            shapes[meshIndex] = shape;
            SolidCollisionTriangles += tris.Count / 3;
            SolidCollisionOneSidedTriangles += oneSided;
        }

        // Returns, per placement, the body and shape slot it was attached at.
        (Rid, int)?[] Attach(int meshIndex, List<Transform3D> placements)
        {
            var attached = new (Rid, int)?[placements.Count];
            if (!shapes.TryGetValue(meshIndex, out var shape))
                return attached;
            var shapeRid = shape.GetRid();
            for (int i = 0; i < placements.Count; i++)
            {
                var xf = placements[i];
                var key = (Mathf.FloorToInt(xf.Origin.X / CollisionRegion),
                           Mathf.FloorToInt(xf.Origin.Z / CollisionRegion));
                if (!regions.TryGetValue(key, out var body))
                {
                    // Named to locate the cell in a crash log.
                    regions[key] = body = new StaticBody3D { Name = $"clutter_bld_{key.Item1}_{key.Item2}" };
                    body.SetMeta(CollisionCellMeta, new Rect2(
                        key.Item1 * CollisionRegion, key.Item2 * CollisionRegion, CollisionRegion, CollisionRegion));
                    root.AddChild(body);
                }
                int slot = shapeCounts.GetValueOrDefault(body);
                shapeCounts[body] = slot + 1;
                PhysicsServer3D.BodyAddShape(body.GetRid(), shapeRid, xf);
                attached[i] = (body.GetRid(), slot);
                SolidCollisionInstances++;
            }
            return attached;
        }
    }

    // The sprite's own source geometry (verts + UVs, fan-triangulated) in local space:
    // x spans ± half the width around the planted point, y up from 0, the billboard
    // shader spins it about that local origin.
    private ArrayMesh BuildSpriteMesh(int meshIndex)
    {
        var mesh = _gamez.Meshes[meshIndex];
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var poly in mesh.Polygons)
        {
            int n = poly.VertexIndices.Count;
            for (int i = 1; i + 1 < n; i++)
                foreach (var corner in stackalloc[] { 0, i, i + 1 })
                {
                    st.SetNormal(Vector3.Back);
                    st.SetColor(poly.VertexColors != null && corner < poly.VertexColors.Count
                        ? poly.VertexColors[corner]
                        : Colors.White);
                    if (poly.UvCoords != null && corner < poly.UvCoords.Count)
                        st.SetUV(poly.UvCoords[corner]);
                    st.AddVertex(mesh.Vertices[poly.VertexIndices[corner]]);
                }
        }
        var arrayMesh = new ArrayMesh();
        st.Commit(arrayMesh);
        return arrayMesh;
    }

    /// <summary>A world triangle the templates stamp though no polygon draws it (<see cref="TemplateGround"/>). It carries the
    /// texture a template keys on, its corners and UVs, and the node whose stamps hide with it.</summary>
    public readonly record struct TemplateTriangle(string Texture, Vector3 A, Vector3 B, Vector3 C, Vector2 UvA, Vector2 UvB, Vector2 UvC, int Owner);

    /// <summary>One decoration kind of the last Build, exported so <see cref="MapEdgeExtender"/>
    /// can mirror it past the map edge and continue the forest, or in C5 the city.
    /// <c>Placements</c> carries full transforms because a building's authored basis is part of
    /// its placement. <c>Material</c> is null for a solid kind, whose mesh already carries
    /// SceneBuilder's per-surface materials. <c>CollisionShape</c> is the kind's shared shape in
    /// its own local space, which is what lets the extender attach it for one BodyAddShape
    /// call.</summary>
    public sealed class KindExport
    {
        public string Texture = "";
        public string Model = "";   // the decoration model name the vegetation sidecar keys on
        public ArrayMesh Mesh = null!;
        public Material? Material;
        public bool Solid;
        public float NodeBias;      // solid kinds: the `node_bias` instance uniform value
        public float Width, Height;
        public float CullMargin;    // Width grown by the largest scale_range draw these got
        public Shape3D? CollisionShape;
        public IReadOnlyList<Transform3D> Placements = null!;
        public IReadOnlyList<Color> Fades = null!;   // parallel: each placement's fade custom data

        // Parallel to Placements: the gamez node each placement was stamped from, which is what
        // ClutterActivation hides it with.
        public IReadOnlyList<int> Owners = null!;

        // The map's own drawn instances of these placements, indexed as Placements is.
        public ClutterInstances? Instances;

        // The Rich variant of Placements, null for a kind the vegetation entry does not list. The
        // map edge's copies take it while VegetationQualitySetting.RichOn.
        public ClutterInstances.Stamps? Rich;

        // The near model drawn over the Rich stamps, null for a card with none. The map edge copies it too.
        public ClutterInstances.Near? Near;

        // A building's look-alike under the city, null without a hull; a further mesh's has no box and hides.
        public ClutterInstances.City? City;

        // Stamps the remake added on a picked texture, drawn under Rich alone. Their Placements
        // are the unvaried points, which nothing draws.
        public bool Added;

        // Whether the kept Rich stamps count as forest for the canopy mask, the clumps and the handover.
        // Every original kind does; an added one does when its set says so (VegetationSet.Mass).
        public bool Mass = true;

        // The placements on squeezed ground (CityGround.Squeezed), which stand only while the original is drawn, null for
        // none. A Restamped kind holds the lots that take their place, and stands only while the city is.
        public IReadOnlySet<int>? Squeezed;
        public bool Restamped;

        // Parallel to Placements, solid kinds in a collidable build only: the region body and
        // shape slot each placement's shared shape was attached at.
        public (Rid Body, int Shape)?[]? Colliders;

        // Whether some placements stand in one look only, and whether placement i stands in the look drawn now.
        public bool FollowsCity => Restamped || Squeezed != null;

        public bool Stands(int i) => Restamped ? CityModels.On : Squeezed?.Contains(i) != true || !CityModels.On;
    }

    /// <summary>One world triangle as the original's stamper sees it: the integer UV lattice its
    /// texture coordinates span, a containment test in UV space, and the affine map back to a
    /// world position.
    /// ⚠ Keep everything double and round exactly once, in <see cref="World"/>. A float
    /// intermediate moves a tree by an ulp, which is enough to move a forest golden.
    /// ⚠ Never reuse one triangle's map for the next. Neighbouring triangles of one polygon carry
    /// different UV frames, so that is a wrong answer rather than an optimisation.</summary>
    public sealed class UvTriangle
    {
        // Below this the world triangle is a sliver with no usable plane. 1e-4 m² is a square
        // 1 cm on a side; the artifacts this catches are exactly zero-area, not merely small.
        private const double MinWorldArea2 = 1e-8;

        // Likewise in UV space, where the quantity is the map's determinant.
        private const double MinUvArea2 = 1e-12;

        private readonly double _u0, _v0, _u1, _v1, _u2, _v2;
        private readonly double _p0X, _p0Y, _p0Z;
        private readonly double _aX, _aY, _aZ;   // world displacement per +1 U
        private readonly double _bX, _bY, _bZ;   // world displacement per +1 V
        private readonly double _sign;           // the UV winding, for the edge test

        private UvTriangle(Vector3 a, Vector2 uva, Vector2 uvb, Vector2 uvc,
            double[] axisU, double[] axisV, double det)
        {
            _u0 = uva.X;
            _v0 = uva.Y;
            _u1 = uvb.X;
            _v1 = uvb.Y;
            _u2 = uvc.X;
            _v2 = uvc.Y;
            _p0X = a.X;
            _p0Y = a.Y;
            _p0Z = a.Z;
            _aX = axisU[0];
            _aY = axisU[1];
            _aZ = axisU[2];
            _bX = axisV[0];
            _bY = axisV[1];
            _bZ = axisV[2];
            _sign = det > 0 ? 1.0 : -1.0;
            LowU = Math.Min(_u0, Math.Min(_u1, _u2));
            HighU = Math.Max(_u0, Math.Max(_u1, _u2));
            LowV = Math.Min(_v0, Math.Min(_v1, _v2));
            HighV = Math.Max(_v0, Math.Max(_v1, _v2));
            MinU = (int)Math.Floor(LowU);
            MaxU = (int)Math.Floor(HighU);
            MinV = (int)Math.Floor(LowV);
            MaxV = (int)Math.Floor(HighV);
        }

        /// <summary>The UV bounding box, unrounded.</summary>
        public double LowU { get; }

        /// <inheritdoc cref="LowU"/>
        public double HighU { get; }

        /// <inheritdoc cref="LowU"/>
        public double LowV { get; }

        /// <inheritdoc cref="LowU"/>
        public double HighV { get; }

        /// <summary>The UV bounding box floored to integers (step 4), inclusive on both ends.</summary>
        public int MinU { get; }

        /// <inheritdoc cref="MinU"/>
        public int MaxU { get; }

        /// <inheritdoc cref="MinU"/>
        public int MinV { get; }

        /// <inheritdoc cref="MinU"/>
        public int MaxV { get; }

        /// <summary>Integer lattice cells the walk would visit. <c>long</c> because a corrupt UV
        /// array could overflow an <c>int</c> before the caller's bound ever saw it.</summary>
        public long CellCount => ((long)MaxU - MinU + 1) * ((long)MaxV - MinV + 1);

        /// <summary>World displacement per +1 of U. Public for the test that pins
        /// the worked example; the walk uses <see cref="World"/>.</summary>
        public Vector3 AxisU => new((float)_aX, (float)_aY, (float)_aZ);

        /// <summary>World displacement per +1 of V.</summary>
        public Vector3 AxisV => new((float)_bX, (float)_bY, (float)_bZ);

        /// <summary>The ground one texture repeat covers on this triangle's plane, in m².</summary>
        public double RepeatArea
        {
            get
            {
                double x = (_aY * _bZ) - (_aZ * _bY), y = (_aZ * _bX) - (_aX * _bZ), z = (_aX * _bY) - (_aY * _bX);
                return Math.Sqrt((x * x) + (y * y) + (z * z));
            }
        }

        /// <summary>Null when the triangle is degenerate in either space, with
        /// <paramref name="fault"/> saying which, the caller counts both, because they are
        /// different defects in the source mesh and netting them hides one.</summary>
        public static UvTriangle? Build(Vector3 a, Vector3 b, Vector3 c,
            Vector2 uva, Vector2 uvb, Vector2 uvc, out UvTriangleFault fault)
        {
            double[] e1 = { b.X - (double)a.X, b.Y - (double)a.Y, b.Z - (double)a.Z };
            double[] e2 = { c.X - (double)a.X, c.Y - (double)a.Y, c.Z - (double)a.Z };
            double[] n = Cross(e1, e2);
            if ((n[0] * n[0]) + (n[1] * n[1]) + (n[2] * n[2]) < MinWorldArea2)
            {
                fault = UvTriangleFault.ZeroWorldArea;
                return null;
            }

            double du1 = uvb.X - (double)uva.X, dv1 = uvb.Y - (double)uva.Y;
            double du2 = uvc.X - (double)uva.X, dv2 = uvc.Y - (double)uva.Y;
            double det = (du1 * dv2) - (du2 * dv1);
            if (Math.Abs(det) < MinUvArea2)
            {
                fault = UvTriangleFault.ZeroUvArea;
                return null;
            }

            // Solve A·du1 + B·dv1 = e1 and A·du2 + B·dv2 = e2 for the two world axes. This is
            // the same map step 7 builds, written as a 2×2 inverse rather than a ray-cast.
            var axisU = new double[3];
            var axisV = new double[3];
            for (int k = 0; k < 3; k++)
            {
                axisU[k] = ((e1[k] * dv2) - (e2[k] * dv1)) / det;
                axisV[k] = ((e2[k] * du1) - (e1[k] * du2)) / det;
            }

            fault = UvTriangleFault.ZeroUvArea;   // unused on the success path
            return new UvTriangle(a, uva, uvb, uvc, axisU, axisV, det);
        }

        /// <summary>Step 6: the three edge cross-products in UV space, on the side the triangle's
        /// own winding calls inside.
        /// ⚠ Keep this strict on the edge, matching the original. A candidate on the diagonal two
        /// triangles share must be claimed by neither; an inclusive test double-stamps it.
        /// ⚠ Keep it in double. A float32 boundary evaluation produces off-by-one instances in
        /// C5.</summary>
        public bool Contains(double u, double v)
        {
            double w0 = (((_u1 - _u0) * (v - _v0)) - ((_v1 - _v0) * (u - _u0))) * _sign;
            double w1 = (((_u2 - _u1) * (v - _v1)) - ((_v2 - _v1) * (u - _u1))) * _sign;
            double w2 = (((_u0 - _u2) * (v - _v2)) - ((_v0 - _v2) * (u - _u2))) * _sign;
            return w0 > 0 && w1 > 0 && w2 > 0;
        }

        /// <summary>Step 7: the world position at a texture coordinate. The single rounding of
        /// the whole walk happens here.</summary>
        public Vector3 World(double u, double v)
        {
            double du = u - _u0, dv = v - _v0;
            return new Vector3(
                (float)(_p0X + (_aX * du) + (_bX * dv)),
                (float)(_p0Y + (_aY * du) + (_bY * dv)),
                (float)(_p0Z + (_aZ * du) + (_bZ * dv)));
        }
    }

    /// <summary>A template's ground quad, reduced to what placement needs: which terrain
    /// texture it decorates, its per-axis local extent, and the affine map from a local
    /// position on its plane to the polygon's own interpolated texture UV, which is the
    /// coordinate every decoration is stored in.</summary>
    public sealed class GroundQuad
    {
        // The quad polygon's triangles, in the template's local space (containment only).
        public readonly List<Vector3> Faces = new();

        public string Texture = "";
        // The quad's own local X/Z extents. ⚠ Descriptive only: NOTHING in placement reads them,
        // and nothing should, the lattice spacing comes from the WORLD polygon's UVs, not from
        // the template's size.
        public float ExtentX, ExtentZ;

        // The plane and the UV map, in DOUBLE, see the note in GroundInfo for why the single
        // rounding at the end of TryUv is load-bearing rather than pedantry.
        public double NormalX, NormalY, NormalZ;         // unit plane normal
        public double AnchorX, AnchorY, AnchorZ;         // a point on the plane…
        public double AnchorU, AnchorV;                  // …and the UV there
        public double GradUX, GradUY, GradUZ;            // d(u) per metre of local displacement
        public double GradVX, GradVY, GradVZ;            // d(v) likewise

        // The original's fmod wrap, both branches. A negative coordinate maps to 1 − frac, and
        // an exact 1.0 (a frac that rounded away) collapses back to 0. No retail decoration
        // takes the negative branch, all 32 resolving quads span exactly 0..1, so the wrap
        // folds nothing, but the original takes it, so this does.
        public static float Wrap(float value)
        {
            float f = value % 1f;
            if (f < 0f)
            {
                f += 1f;
                if (f >= 1f)
                    f = 0f;
            }
            return f;
        }

        /// <summary>The quad's interpolated texture UV under <paramref name="local"/>, projected
        /// along the quad normal. False when the decoration does not project onto the polygon,
        /// the original logs and skips that case, and so does the caller.</summary>
        public bool TryUv(Vector3 local, out Vector2 uv)
        {
            // The original ray-casts the decoration ±5 along the quad normal, so a decoration
            // further off the plane than that reaches nothing to project onto.
            const double rayReach = 5.0;

            double ox = local.X - AnchorX, oy = local.Y - AnchorY, oz = local.Z - AnchorZ;
            double dist = (NormalX * ox) + (NormalY * oy) + (NormalZ * oz);
            double fx = ox - (NormalX * dist), fy = oy - (NormalY * dist), fz = oz - (NormalZ * dist);
            uv = new Vector2(
                (float)(AnchorU + (GradUX * fx) + (GradUY * fy) + (GradUZ * fz)),
                (float)(AnchorV + (GradVX * fx) + (GradVY * fy) + (GradVZ * fz)));
            var foot = new Vector3(
                (float)(AnchorX + fx), (float)(AnchorY + fy), (float)(AnchorZ + fz));
            return Math.Abs(dist) <= rayReach && Contains(foot);
        }

        private bool Contains(Vector3 p)
        {
            // Barycentric slack: an authored decoration sitting exactly on the quad's edge
            // belongs to the quad.
            const float edgeSlack = 1e-4f;

            for (int i = 0; i + 2 < Faces.Count; i += 3)
            {
                Vector3 a = Faces[i], b = Faces[i + 1], c = Faces[i + 2];
                var n = (b - a).Cross(c - a);
                float d = n.LengthSquared();
                if (d < 1e-9f)
                    continue;
                // Barycentric weights via the triangle's own normal, so the test works on a
                // tilted quad as well as a flat one.
                float w0 = (b - a).Cross(p - a).Dot(n) / d;
                float w1 = (c - b).Cross(p - b).Dot(n) / d;
                float w2 = (a - c).Cross(p - c).Dot(n) / d;
                if (w0 >= -edgeSlack && w1 >= -edgeSlack && w2 >= -edgeSlack)
                    return true;
            }
            return false;
        }
    }

    // One decoration kind: every template instance of the same decoration mesh (all 13
    // firtree1 placements share mesh + texture), plus where it sits in each grid cell.
    private sealed class Kind
    {
        // Where each decoration of this kind sits on the template's ground quad, as the quad's
        // own TEXTURE UV: OnQuad.Origin.X is u and Origin.Z is v, both in [0, 1), not metres, and
        // not relative to a corner (the winding differs between templates). Origin Y and the basis
        // are the decoration node's own, used by the solid path only. MeshLift is the offset from
        // that node down to the mesh it draws, and every stamp carries it, sprite or solid.
        public readonly List<(Transform3D OnQuad, Vector3 MeshLift)> CellPlacements = new();
        public readonly List<Transform3D> Instances = new(); // world placements

        // Parallel to Instances: the gamez node each stamp was stamped from.
        public readonly List<int> Owners = new();

        // Parallel to Instances: each stamp's (near², far², 1/(far² − near²), 0) as the MultiMesh
        // custom data the fade shader reads; zero for a stamp that never fades.
        public readonly List<Color> Fades = new();

        // The decoration's FURTHER mesh-bearing nodes besides MeshIndex, each with its transform
        // into MeshIndex's own frame. A 3D decoration is a node chain and the original draws all
        // of it. C5's cb15a hangs two street walls and a roof cap off `o2` and `g8`, and loses
        // them when only the `Default` mesh is drawn. Empty for a card and for a single-mesh
        // decoration (docs/formats/clutter.md).
        public readonly List<(int MeshIndex, Transform3D Local, int NodeIndex)> ExtraParts = new();

        public int MeshIndex;
        public int NodeIndex;                    // a representative decoration node (draw order)
        public string Model = "";                // the decoration node's own name, e.g. firtree1.flt
        public string Label = "";                // texture (sprites) or node name (solids)
        public bool Solid;                       // a 3D decoration, not a billboard card
        public float Width, Height;              // sprite quad extents (sprites only)

        // The decoration model's own FacadeMode, which picks the sprite shader's face basis.
        // ⚠ Never guess it from the card's shape. A legacy extraction carries no ModelType, and
        // CylindricalY is what the whole install's clutter is apart from C5's lamp glows.
        public SceneBuilder.BillboardKind Billboard = SceneBuilder.BillboardKind.CylindricalY;

        // templates.zrd's `scale_range` for THIS kind's model, (1,1) when it authors none or no
        // spec was supplied. ⚠ It is the SOURCE kind's range that scales a substituted stamp,
        // see the roll in PlaceOnTriangle.
        public Vector2 ScaleRange = Vector2.One;

        // templates.zrd's `far_fade_range` bounds for THIS kind's model, (0,0) when it authors none.
        // ⚠ The SOURCE kind's, like the scale: a substituted stamp fades by the block it was
        // authored under, not the one it became.
        public Vector2 FarFadeMin, FarFadeMax;

        // `substitute` as a CUMULATIVE table: the running sum of the engine's own normalised
        // shares, paired with the kind each share lands in. A null target is a model the gamez
        // does not carry, it keeps its share and places nothing, as the original does. Empty
        // when the kind authors no substitution, which is every stamp landing in its own kind.
        public IReadOnlyList<(float Cumulative, Kind? Target)> Substitutes =
            Array.Empty<(float, Kind?)>();

        // The largest scale any instance of this kind actually received, so the billboard's cull
        // margin can grow with it. ⚠ Measured rather than derived from ScaleRange: a kind reached
        // by substitution is scaled by its SOURCES' ranges, not by its own.
        public float MaxScale = 1f;
        // The decoration model's own render flags (sprites only, a solid decoration draws
        // through SceneBuilder's materials, which read them themselves).
        public bool Lit = true;
        public bool Fogged = true;

        // The vegetation entry's values for this model, null when the entry does not list it. The
        // Rich arrays are parallel to Instances and null with it.
        public VegetationKind? Veg;
        public Transform3D[]? RichInstances;
        public Color[]? RichColors;

        // The Rich card material, made on first use (a card kind only).
        public Func<Material>? MakeRichMaterial;
        public Material? RichMaterial;

        // The near model's material, made with the kind's first model.
        public Material? ModelMaterial;

        // The offset from the model's node down to its drawn mesh, which a stamp the remake adds carries.
        public Vector3 Lift;

        // KindExport's two of the same names.
        public HashSet<int>? Squeezed;
        public bool Restamped;

        // An empty kind drawing this card, for the stamps the remake adds and SplitRestamped. It takes this model's own
        // fade, since a set places its member directly, and no substitution or scale.
        public Kind AddedTwin() => new()
        {
            MeshIndex = MeshIndex,
            NodeIndex = NodeIndex,
            Model = Model,
            Label = Label,
            Width = Width,
            Height = Height,
            Billboard = Billboard,
            Lit = Lit,
            Fogged = Fogged,
            FarFadeMin = FarFadeMin,
            FarFadeMax = FarFadeMax,
            Lift = Lift,
        };

        // Moves the stamps from index `from` on into a Restamped kind of their own.
        public Kind SplitRestamped(int from)
        {
            var split = AddedTwin();
            split.Solid = Solid;
            split.MaxScale = MaxScale;
            split.Restamped = true;
            split.ExtraParts.AddRange(ExtraParts);
            Move(Instances, split.Instances);
            Move(Owners, split.Owners);
            Move(Fades, split.Fades);
            return split;

            void Move<T>(List<T> source, List<T> into)
            {
                into.AddRange(source.GetRange(from, source.Count - from));
                source.RemoveRange(from, source.Count - from);
            }
        }
    }

    // A picked texture's set with its members as card kinds, their dedup keys and its scatter, for one bake.
    private sealed record Picked(VegetationSet Set, Kind[] Members, int[] Keys, VegetationScatter.Scatter Cell, bool Brushed = false);

    // One kept card stamp as the Rich bake replays it: its kind and index, its triangle and texture
    // coordinate. The scale and mesh lift are the ones its Original transform took.
    private sealed record RichStamp(Kind Target, int Index, UvTriangle Tri, double U, double V, float Scale, Vector3 Lift);

    // A template carries no metric size at all: the lattice spacing comes from the WORLD
    // POLYGON's UVs, so the only thing a template needs to know about its quad is which texture
    // it decorates.
    private sealed class Template
    {
        public readonly List<Kind> Kinds = new();

        public string GroundTexture = "";
    }

    // What one Build's lattice walk refused, and what it asserted about what it kept. Reported
    // as one line rather than per triangle: the counts are in the thousands, and an absent
    // category must be distinguishable from a truncated one.
    private sealed class LatticeStats
    {
        public int ZeroWorldArea;      // fan/strip artifacts of n-gons with repeated corners
        public int ZeroUvArea;         // no invertible affine map to recover a position through
        public int NoUvArray;          // the engine's null-UV gate
        public int NoClutterFlagged;   // the engine's 0x800 gate, the OTHER layer decorates here
        public int OverLargeLattice;   // refused by MaxLatticeCells
        public long WorstLatticeCells; // the largest lattice seen among those refused
        public int Placed;             // instances the lattice produced (after the seen dedup)
        public int OutsideSource;      // …of which any that missed their own source triangle
        public int Substituted;        // …of which any whose model the substitute roll changed
        public int SubstituteNothing;  // rolls that landed on a model the gamez does not carry
        public int DedupRejected;      // the quarter-metre `seen` set actually catching something.
                                       // C1B/C2/C3/C5 read 0, C1 reads 36 and C4 reads 139 from
                                       // an undiagnosed source, so a nonzero count in those two
                                       // is expected, not a regression signal.

        public void Report()
        {
            string worst = OverLargeLattice > 0 ? $" worst_lattice_cells={WorstLatticeCells}" : "";
            Log.Info("world", $"clutter uv lattice: placed={Placed} substituted={Substituted} substitute_nothing={SubstituteNothing} outside_source={OutsideSource} dedup_rejected={DedupRejected} skipped_no_clutter_flag={NoClutterFlagged} skipped_zero_world_area={ZeroWorldArea} skipped_zero_uv_area={ZeroUvArea} skipped_no_uv_array={NoUvArray} skipped_over_large_lattice={OverLargeLattice}{worst}");
            if (OutsideSource > 0)
                Log.Warn("world", $"clutter instances landed OUTSIDE their source triangle count={OutsideSource} of {Placed}, the UV containment test disagrees with the affine map");
        }
    }
}
