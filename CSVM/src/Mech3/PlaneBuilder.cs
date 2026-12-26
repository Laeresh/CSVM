using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// Builds a renderable Godot node tree for one aircraft out of a planes.zbd GameZ model.
/// Exterior view only: picks the nearest LOD, skips cockpit/damage/destroyed variants.
///
/// Propellers have several representations under <c>dontmove</c> (see <see cref="PropParts"/>).
/// The default (exterior) build keeps the still <c>staticpropN</c> disc and drops the blur
/// layers. The <c>spinningProps</c> build (free flight) keeps BOTH, for
/// <c>Flight.Airframe.PropAnimator</c> to spin and the spinprops/stopprops pair to switch between.
/// The <c>nitropropN</c> boost disc is built hidden in a flight build, for the nitro_boost def.
/// </summary>
public sealed class PlaneBuilder
{
    /// <summary>The uniform scale the <c>cockpit1</c> interior is mounted at. TUNE, not decoded:
    /// the subtree is authored in its own units with the pilot's eye at its own origin, so the
    /// FRAMING is scale-invariant and this chooses only how the interior composites against world
    /// geometry. ⚠ The interior and the airframe are not a similarity apart, do not try to derive
    /// this from the model. First-person decode: docs/org/cameraViews.md.</summary>
    public const float InteriorScale = 0.04f;

    /// <summary>The fixed head-pitch offset <c>FUN_0042d980</c> applies about the same axis as
    /// elevation, in both first-person views: −4.70° = −0.08203 rad (bit pattern
    /// <c>0xbda7ff58</c>). Not head-look, a constant tilt baked into the view build. The camera
    /// reads it with <see cref="CockpitCameraOffset"/>. The interior mount never carries it
    /// (<see cref="InteriorMount"/>). Decode: docs/org/cameraViews.md.</summary>
    public const float HeadPitchOffsetRad = -0.08203f;

    // TUNE, Enhanced only: metres the airframe reads the sun's shadow map out along its normal
    // (docs/verification.md SHOT-43). Without it a skin lit by a low sun shows shadow acne, which
    // the soft filter's rotated disc turns into a per-pixel dot grid. ⚠ Do not raise the sun's
    // shared bias pair instead; that detaches every contact shadow. ⚠ Do not raise this back
    // toward 0.5 either. A biplane's wing gap is about a metre and the offset spends it. The upper
    // wing's shadow on the lower one then breaks into holes that move with the roll (#326).
    internal const float AirframeShadowLookupOffset = 0.2f;

    // The flare mesh is a SphericalY facade, posed through the facade look-at like every other
    // population of that class (docs/org/cloudCards.md), keeping the node's scale.
    // ⚠ Never Godot's billboard mode: it is the camera basis, so a bank rolls the flare with the eye.
    // The fragment is StandardMaterial3D's unshaded additive path: texture times tint times COLOR.
    // The sampler never repeats, since the texture maps once and wrapping bleeds its opposite edge in.
    private const string FlareShaderCode = """
        shader_type spatial;
        render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;

        uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_disable;
        uniform vec4 tint : source_color = vec4(1.0);

        #include "res://shaders/csky_facade.gdshaderinc"

        void vertex() {
            MODELVIEW_MATRIX = csky_facade_modelview(VIEW_MATRIX, MODEL_MATRIX, CAMERA_POSITION_WORLD);
        }

        void fragment() {
            vec4 tex = texture(albedo_tex, UV) * COLOR;
            ALBEDO = tint.rgb * tex.rgb;
            ALPHA = tint.a * tex.a;
        }
        """;

    // Non-prop subtrees that make no sense in an exterior view: cockpit interiors are
    // separate (differently-scaled) models; damage/destroyed are alternate states.
    // player_damage_off holds the intact duplicates (pdpNi) of the panels that
    // player_damage_on already provides as pdpN_h, the original engine shows exactly
    // one of the two groups (its vehicle-damage detail toggle); we model "damage on".
    // `cockpit2` is defensive: no shipped tree carries one.
    private static readonly HashSet<string> SkipNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "cockpit1", "cockpit2", "destroyed", "shadow", "player_damage_off",
    };

    private readonly GameZ _gamez;
    private readonly TextureArchive _textures;
    private readonly SceneBuilder _scene;
    private readonly SceneBuilder? _interiorScene;
    private readonly bool _spinningProps;
    private readonly bool _withDamagePanels;
    private readonly bool _withCockpitInterior;
    private readonly bool _withDockingHook;
    // InteriorScale times the caller's interiorScaleFactor: the stereo path's per-plane factor,
    // 1 everywhere else. The mount and the interior's depth bias both take it.
    private readonly float _interiorScale;
    private readonly List<Node3D> _wingFlares = new();
    private readonly List<Node3D> _damagePanels = new();
    private readonly List<Node3D> _cockpitDamagePanels = new();
    // The stereo interior's sight glass textures split into their glass and reticle layers, by name.
    private readonly Dictionary<string, GunsightReticle.Layers?> _gunsight = new();
    // A stereo body cockpit's airframe twins, and the builder that drew them through the stereo shader.
    private readonly List<BodyTwin> _stereoBody = new();
    // A flat body cockpit's twin material copies, by the airframe material each copies.
    private readonly Dictionary<ShaderMaterial, ShaderMaterial> _flatCopies = new();
    private SceneBuilder? _stereoBodyScene;
    // The surfaces that wear a paint of their own, over every tree this builder drew.
    private SurfaceCopies? _copies;
    private List<BodyTwin>? _flatBody;
    private PaintScheme? _scheme;
    private PatternLibrary _patterns;
    private PlanePainter? _painter;
    private string? _skinPrefix;
    private string? _node;
    private AirframeLivery? _livery;
    private ShaderMaterial? _flareMaterial;

    /// <param name="spinningProps">Spins the blur layers instead of the static disc; implies damage panels.</param>
    /// <param name="damagePanels">Builds exterior pdpN panels hidden, for the --damage lab.</param>
    /// <param name="scheme">Paint livery (<see cref="PlanePainter"/>); null keeps shipped skins, per builder so two players can differ.</param><param name="painter">A painter already built for this airframe and this <paramref name="scheme"/>, so a second aeroplane of the pair wears the skins the first composed instead of composing them again (PERF-22). ⚠ Its scheme and skin prefix must be this build's, nothing here checks them.</param>
    /// <param name="patterns"><see cref="PatternLibrary"/>'s region masks; empty paints nothing.</param>
    /// <param name="cockpitInterior">Builds <see cref="CockpitInterior"/>; a human rig only, so an AI plane never pays for a cockpit nobody sits in.</param>
    /// <param name="dockingHook">Builds the airframe's <c>*_hook</c> group, parked at its archive-authored inactive bit; a human rig only.</param>
    public PlaneBuilder(GameZ gamez, TextureArchive textures, bool spinningProps = false,
        bool damagePanels = false, PaintScheme? scheme = null, PatternLibrary? patterns = null,
        bool cockpitInterior = false, bool dockingHook = false, PlanePainter? painter = null,
        bool raceGhost = false, bool xrInterior = false, float interiorScaleFactor = 1f)
    {
        _gamez = gamez;
        _interiorScale = InteriorScale * interiorScaleFactor;
        _textures = textures;
        _scheme = scheme;
        _painter = scheme != null ? painter : null;
        _patterns = patterns ?? PatternLibrary.Empty;
        _scene = AirframeScene(raceGhost, stereo: false);
        // ⚠ A builder of its own, never a field toggled on the airframe's: DepthBiasScale is baked
        // into cached meshes and materials, so one builder switching it mid-build would hand a
        // later caller a mesh biased for the wrong scale.
        if (cockpitInterior)
        {
            _interiorScene = new SceneBuilder(gamez, textures, blendTexture: IsInteriorBlendTexture,
                cullBackfaces: true,
                textureSubstitute: (name, tex) => InteriorTexture(name, _painter?.Substitute(name, tex) ?? tex, xrInterior),
                sunVertexLit: true)
            {
                DepthBiasScale = 1f / _interiorScale,
                // The panel is a wall of soft-alpha decals over dark instruments, which is where
                // the linear-space composite departs visibly from the original's (see the field).
                GammaBlendAlpha = true,
                NoAlphaCoverage = true,
                InteriorAmbientFloor = true,
                // The stereo path's interior, which XrCockpit lifts to the XR origin's frame.
                XrPreciseInterior = xrInterior,
            };
        }
        _spinningProps = spinningProps;
        _withDamagePanels = spinningProps || damagePanels;
        _withCockpitInterior = cockpitInterior;
        _withDockingHook = dockingHook;
    }

    /// <summary>Whether the plane's surfaces are divided from the start, for one whose paint job may arrive
    /// once everything hangs on its meshes (<see cref="Repaint"/>).</summary>
    public bool ReserveCopies { get; init; }

    /// <summary>The seated eye's offset from the authored eye, in metres in the aircraft's frame. The
    /// stereo interior's gunsight is fitted to it (<see cref="GunsightReticle.FitStock"/>).</summary>
    public Vector3 SeatOffset { get; init; }

    /// <summary>The paint applied to this build, once <see cref="Build"/> has resolved the
    /// aircraft's skin prefix, null when built unpainted.</summary>
    public PlanePainter? Painter => _painter;

    public int MeshInstanceCount => _scene.MeshInstanceCount + (_interiorScene?.MeshInstanceCount ?? 0);

    /// <summary>The airframe's meshes a model pack or a mod's file drew, the interior's not counted.</summary>
    public int ReplacedMeshCount => _scene.ReplacedMeshCount;

    /// <summary>The interior's polygons the build left out: the head plate's under the stereo path
    /// (<see cref="CockpitPlate"/>), none on every other build.</summary>
    public int InteriorOmittedPolygons => _interiorScene?.OmittedPolygonCount ?? 0;

    /// <summary>The head plate's triangles the stereo interior cut from model pack replacements
    /// (<see cref="CockpitPlate.Kept"/>), which carry no polygons to omit; none on every other build.</summary>
    public int ReplacedPlateTriangles { get; private set; }

    /// <summary>The gunsight marks the stereo interior carries (<see cref="GunsightReticle"/>): one, on
    /// the first sight glass, or none without a glass and on every other build.</summary>
    public int GunsightReticles { get; private set; }

    /// <summary>The wingtip flare nodes, built hidden (reset state) and re-skinned with an
    /// additive amber tint. A <c>Flight.Airframe.WingLightBlinker</c> flashes them in flight;
    /// the static viewer leaves them off. Populated by <see cref="Build"/>.</summary>
    public IReadOnlyList<Node3D> WingFlares => _wingFlares;

    /// <summary>Flight and damage-lab builds: the exterior damage-state
    /// panels, the torn-skin pdpN nodes, built HIDDEN (their reset state), plus their
    /// healthy pdpN_h twins, built visible. A <c>Flight.Airframe.DamageVisuals</c> flips
    /// them as part HP crosses the vehicle def's injure_anims thresholds.</summary>
    public IReadOnlyList<Node3D> DamagePanels => _damagePanels;

    /// <summary>Cockpit-interior builds only: the two torn-skin cockpit panels,
    /// <c>pcdp4</c>/<c>pcdp6</c>, built HIDDEN like their exterior
    /// counterparts. They carry no healthy twin (no <c>pcdp4_h</c>/<c>pcdp6_h</c> ships anywhere
    /// in <c>planes.zbd</c>), <c>Flight.Airframe.DamageVisuals</c> flips them off the SAME
    /// <c>pdpanel4</c>/<c>pdpanel6</c> injure entries that flip <c>pdp4</c>/<c>pdp6</c>, not a
    /// separate cockpit rule. Empty unless the builder was asked for a cockpit interior.</summary>
    public IReadOnlyList<Node3D> CockpitDamagePanels => _cockpitDamagePanels;

    /// <summary>The aircraft's skin-texture prefix, known once <see cref="Build"/> has run.
    /// Null when the model carries no decal-placeholder material to read it from.</summary>
    public string? SkinPrefix => _skinPrefix;

    /// <summary>The plane-local offset of this aircraft's authored <c>cockpit_camera</c> marker
    /// (docs/formats/markers.md), read as <see cref="MarkerRig.FindNamedMarker"/> reads it. A plane
    /// rig's <c>cockpit_camera</c> position replaces the marker's. Zero before <see cref="Build"/>
    /// runs, and the original's own fallback for a plane with no such node
    /// (docs/org/cameraViews.md, "Where the first-person camera sits").</summary>
    public Vector3 CockpitCameraOffset { get; private set; }

    /// <summary>The built <c>cockpit1</c> interior inside the model <see cref="Build"/> returned,
    /// hidden and mounted at <see cref="CockpitCameraOffset"/>; null unless the builder was asked
    /// for one. <c>Flight.Hud.CockpitVisibility</c> is what shows it, per view mode.</summary>
    public Node3D? CockpitInterior { get; private set; }

    /// <summary>Whether the model pack's interior carries the airframe's own control surfaces
    /// (<see cref="SceneBuilder.AddPackSurfaces"/>). Its wings are then the real ones at their true
    /// place, so lights and stores keep their true poses beside them.</summary>
    public bool InteriorHoldsAirframe { get; private set; }

    /// <summary>The <c>cockpit</c> section of the rig <see cref="Build"/> applied, or null: no rig,
    /// no section, or a rig that failed its checks and was flown without.</summary>
    public RigCockpit? Cockpit { get; private set; }

    /// <summary>A body cockpit's transplanted instruments (<see cref="CockpitTransplant"/>), hidden, on
    /// the airframe in the plane frame; null on every other build. It holds no <c>gauges</c> node when the
    /// rig's table names none. Under the stereo path it also holds <see cref="StereoBody"/>'s twins and the
    /// glass's collimated reticle, and is what the stereo interior lifts.</summary>
    public Node3D? CockpitPanel { get; private set; }

    /// <summary>A stereo body cockpit's airframe: each drawn body mesh paired with a twin built through
    /// the stereo interior's shader, under <see cref="CockpitPanel"/>. The hide
    /// list's nodes, and meshes whose shader cannot be lifted (a flare), have none. Empty elsewhere.</summary>
    public IReadOnlyList<BodyTwin> StereoBody => _stereoBody;

    /// <summary>Where the eye sits in <see cref="CockpitInterior"/>'s own units: the
    /// <c>cockpit_camera</c> marker's numbers, on both paths (docs/org/cameraViews.md, "Where the
    /// eye sits in the interior"). Zero before <see cref="Build"/> runs.</summary>
    public Vector3 InteriorEye { get; private set; }

    /// <summary>The interior's own textured materials paired with the texture each resolved from,
    /// the same registry <see cref="Repaint"/> uses. <c>Flight.Hud.CockpitGauges</c> reads it to
    /// tell an indicator's light from its hilite bar by NAME rather than by guessing at the
    /// surface order, then overrides each driven surface with a copy of its own.</summary>
    public IReadOnlyList<(ShaderMaterial Material, string TextureName)> InteriorMaterials =>
        _interiorScene?.TexturedMaterials ?? Array.Empty<(ShaderMaterial, string)>();

    /// <summary>A <c>cockpit1</c> node whose visibility is a STATE something else drives, so a
    /// pristine cockpit must show none of it: the <c>bulNx</c> hole quads the
    /// <c>cockpit_bulletholes</c> defs light, and the two warning lamps, which
    /// <c>Flight.Hud.CockpitGauges</c> lights. Parking them still holds: a build with no rig
    /// driving it must render pristine, and the labs are such builds. ⚠ Everything else on the
    /// panel is always-drawn geometry that changes COLOUR, not visibility.</summary>
    public static bool IsInteriorDrivenState(string name)
    {
        if (name.EndsWith("_on", StringComparison.OrdinalIgnoreCase))
            return true;
        // ⚠ The QUADS, not the meshless bulletN groups above them: a parked group hides its own
        // leaves for good, and reset_bulletholes switches exactly these off and nothing else.
        if (!name.StartsWith("bul", StringComparison.OrdinalIgnoreCase))
            return false;
        int i = "bul".Length, digits = 0;
        while (i < name.Length && char.IsDigit(name[i]))
        {
            i++;
            digits++;
        }
        if (digits == 0 || i == name.Length)
            return false;
        for (; i < name.Length; i++)
            if (!char.IsLetter(name[i]))
                return false;
        return true;
    }

    /// <summary>The airframe's skyhook group node (<c>bal_hook</c>, <c>blood_hook</c>, …), the
    /// subtree a zeppelin hookup cutscene extends through that airframe's own
    /// <c>&lt;x&gt;_hook_extend</c> definition.</summary>
    public static bool IsDockingHook(string name) =>
        name.EndsWith("_hook", StringComparison.OrdinalIgnoreCase);

    /// <summary>The interior's mount, flat and stereo alike: untilted, at <paramref name="metresPerUnit"/>,
    /// with the interior's point at the marker's numbers standing on the marker. The original draws
    /// <c>cockpit1</c> unscaled under the plane root with the first-person camera. Its eye in the
    /// interior is therefore the marker read in interior units. Engine-free, so it unit-tests.
    /// Decode: docs/org/cameraViews.md, "Where the eye sits in the interior".</summary>
    public static Transform3D InteriorMount(Vector3 marker, float metresPerUnit = InteriorScale) =>
        new(Basis.Identity.Scaled(Vector3.One * metresPerUnit), marker - (marker * metresPerUnit));

    /// <summary>A transform in <c>cockpit1</c>'s own frame carried through <see cref="InteriorMount"/>
    /// into the plane frame: where the cockpit view shows that pose. <see cref="InteriorFromPlane"/> is
    /// its inverse.</summary>
    public static Transform3D InteriorToPlane(Transform3D interior, Vector3 marker, float metresPerUnit = InteriorScale) =>
        InteriorMount(marker, metresPerUnit) * interior;

    /// <summary>A plane-frame transform read in <c>cockpit1</c>'s own frame through
    /// <see cref="InteriorMount"/>, the inverse of <see cref="InteriorToPlane"/>.</summary>
    public static Transform3D InteriorFromPlane(Transform3D plane, Vector3 marker, float metresPerUnit = InteriorScale) =>
        InteriorMount(marker, metresPerUnit).AffineInverse() * plane;

    /// <summary>A flat body cockpit's airframe twins for the cockpit pass, each hidden under <paramref name="panel"/>
    /// (<see cref="BodyTwins.Flat"/>), outside the <paramref name="hide"/> subtrees. <see cref="Repaint"/> reaches
    /// their material copies. Call it before stores hang, which then get none.</summary>
    public List<BodyTwin> FlatBody(Node3D built, Node3D panel, IEnumerable<string> hide) =>
        _flatBody = BodyTwins.Flat(built, panel, hide, _flatCopies);

    /// <summary>Builds the subtree rooted at the named node (e.g. "player_bhawk"), with the model
    /// pack's <c>rig.json</c> for that node applied (<see cref="PlaneRigPatch"/>). Throws
    /// <see cref="System.IO.InvalidDataException"/> for a rig that fails its checks, unless
    /// <see cref="PlaneRigPatch.PlayerNotice"/> is set: then it reports there and builds without the rig.</summary>
    public Node3D Build(string rootName)
    {
        var root = _gamez.FindByName(rootName)
            ?? throw new ArgumentException($"node '{rootName}' not found in GameZ data");
        EnsurePainter(root);
        // Every node under the root resolves its model pack replacement under this airframe, a plane
        // mod's from its own file.
        _scene.HdAirframe = rootName;
        _scene.OwnMeshes = ModAirframes.MeshesFor(rootName);
        int replacedBefore = _scene.ReplacedMeshCount;
        var built = _scene.BuildSubtree(root, Skip)!;
        CopiesOf(root).Wear(built, _scene, placed: true, _painter);
        if (_scene.ReplacedMeshCount > replacedBefore)
        {
            Log.Info("world", $"HD models: {_scene.ReplacedMeshCount - replacedBefore} mesh instance(s) of {rootName} drawn from {(_scene.OwnMeshes != null ? "its mod's plane.glb" : "the model pack")}");
        }

        FlareChoice? flares = null;
        Cockpit = null;
        try
        {
            // ⚠ Patch before anything reads a marker or classifies a part. The camera read, the
            // interior mount, the flare walk and every caller's animators and loadout bind follow it.
            if (PlaneRigPatch.Load(HdModels.Current, rootName) is { } rig)
            {
                flares = PlaneRigPatch.Apply(rig, built, _gamez, root);
                Cockpit = rig.Cockpit;
                CockpitCameraOffset = PlaneRigPatch.MarkerPosition(rig, "cockpit_camera")
                    ?? MarkerRig.FindNamedMarker(_gamez, rootName, "cockpit_camera");
            }
            else
            {
                CockpitCameraOffset = MarkerRig.FindNamedMarker(_gamez, rootName, "cockpit_camera");
            }
        }
        catch (System.IO.InvalidDataException e) when (PlaneRigPatch.PlayerNotice is { } notice)
        {
            // A player's launch flies the original airframe; Apply edits nothing before its last check.
            Log.Error("world", $"{e.Message}; {rootName} is built without its rig");
            notice($"The model pack's rig for {rootName} has an error, so that aircraft flies without it. The log names the file and the entry.");
            flares = null;
            CockpitCameraOffset = MarkerRig.FindNamedMarker(_gamez, rootName, "cockpit_camera");
        }
        catch
        {
            built.Free();
            throw;
        }

        // ⚠ Before the flare/panel walk, not after: that walk is what hides and collects the two
        // cockpit damage panels (pcdp4/pcdp6), which live inside the interior.
        MountCockpitInterior(built, root);
        CollectWingFlares(built, flares);
        return built;
    }

    /// <summary>Builds the plane's 'destroyed' wreck-piece subtree (skipped by
    /// <see cref="Build"/>) for the crash breakup: a group of
    /// pieceN meshes. The returned root's transform is the accumulated plane-root →
    /// destroyed chain, so `planePose × root.Transform × piece.Transform` is each
    /// piece's crash-time world pose. Null when the plane has no such subtree.</summary>
    public Node3D? BuildDestroyed(string rootName)
    {
        var root = _gamez.FindByName(rootName);
        if (root == null)
            return null;
        EnsurePainter(root); // wreck pieces wear the same skins, so the same livery
        // depth-first for the 'destroyed' group, accumulating local transforms
        (GameZNode Node, Transform3D Acc)? found = null;
        void Search(GameZNode n, Transform3D acc)
        {
            if (found != null)
                return;
            acc *= n.Local ?? Transform3D.Identity;
            if (n.Name.Equals("destroyed", StringComparison.OrdinalIgnoreCase))
            {
                found = (n, acc);
                return;
            }
            foreach (int c in n.Children)
                Search(_gamez.Nodes[c], acc);
        }
        // accumulate below the root only (the built plane model itself carries the
        // root node's transform)
        foreach (int c in root.Children)
            Search(_gamez.Nodes[c], Transform3D.Identity);
        if (found == null)
            return null;
        _scene.HdAirframe = rootName;
        _scene.OwnMeshes = ModAirframes.MeshesFor(rootName);
        int replacedBefore = _scene.ReplacedMeshCount;
        var built = _scene.BuildSubtree(found.Value.Node, _ => false);
        if (built != null)
        {
            built.Transform = found.Value.Acc;
            CopiesOf(root).Wear(built, _scene, placed: true, _painter);
        }

        if (_scene.ReplacedMeshCount > replacedBefore)
        {
            Log.Info("world", $"HD models: {_scene.ReplacedMeshCount - replacedBefore} wreck piece mesh(es) of {rootName} drawn from the model pack");
        }
        return built;
    }

    /// <summary>Re-liveries the already-built aircraft in place: a fresh painter, then every
    /// textured material re-resolved through it. The viewer's livery lab drives this from its
    /// sliders, repainting ~8 small skins is a few ms, where rebuilding the model for each
    /// slider pixel would not be interactive. Null paints nothing (back to the shipped skins).
    /// No-op before <see cref="Build"/>, which is what discovers the skin prefix.</summary>
    public void Repaint(PaintScheme? scheme)
    {
        _scheme = scheme;
        _painter = scheme != null && _skinPrefix != null
            ? new PlanePainter(_textures, _patterns, scheme, _skinPrefix, _livery, _node == null ? null : PaintModel.Under(scheme, _gamez, _textures, _node))
            : null;
        _scene.Repaint();
        _interiorScene?.Repaint();
        _stereoBodyScene?.Repaint();
        _copies?.Repaint(_painter);
        foreach (var (original, copy) in _flatCopies)
        {
            copy.SetShaderParameter("albedo_tex", original.GetShaderParameter("albedo_tex"));
        }

        foreach (var (original, twin) in _flatBody ?? new List<BodyTwin>())
        {
            if (GodotObject.IsInstanceValid(twin) && GodotObject.IsInstanceValid(original) && twin.Mesh != original.Mesh)
                BodyTwins.Dress(twin, original, _flatCopies);
        }
    }

    /// <summary>Takes an area of a skin, or of a surface's copy, from <see cref="PaintScheme.SurfacePaint"/> again, for a paint
    /// that changes as it is painted. A copy may have come or gone since. ⚠ Cheap only with
    /// <see cref="PaintScheme.DividesSurfaces"/>, and the exterior alone follows.</summary>
    public void Follow(string skin, string? surface, PaintArea area)
    {
        if (_painter?.Follow(skin, surface, area) == true)
        {
            _copies?.Repaint(_painter);
        }
    }

    /// <summary>The triangles of the plane <see cref="Build"/> made last, for <see cref="PaintedPlane"/>. Call it before
    /// anything turns a propeller or a rudder. They do not depend on the paint, so once per build will do.
    /// ⚠ Main thread. It reads textures back from the renderer.</summary>
    public IReadOnlyList<DrawnTriangle> DrawnTriangles() => _copies?.Drawn() ?? new List<DrawnTriangle>();

    /// <summary>Draws the plane without some of the last <see cref="DrawnTriangles"/>, flagged by their number, or whole again for
    /// null. Paint follows on what is left. ⚠ For the paint editor's still plane alone: it changes the meshes.</summary>
    public void Hide(bool[]? triangles) => _copies?.Hide(triangles, _painter);

    // The nodes no undamaged exterior draws, whatever a build asks for: PlaneSurfaces divides the rest.
    internal static bool LeavesOutside(string name) =>
        SkipNames.Contains(name) || IsDamagePanel(name, out _) || IsDockingHook(name) || PropParts.IsDynamic(PropParts.Classify(name));

    /// <summary>The triangles of the undamaged outside where a pack or a mod draws any of it, else null. It builds without a
    /// rig, a cockpit or paint, for <see cref="PaintModel"/>, on a builder used for nothing else.</summary>
    internal IReadOnlyList<DrawnTriangle>? Bare(GameZNode root)
    {
        _scene.HdAirframe = root.Name;
        _scene.OwnMeshes = ModAirframes.MeshesFor(root.Name);
        if (_scene.BuildSubtree(root, Skip) is not { } built)
            return null;
        CopiesOf(root).Wear(built, _scene, placed: true, null);
        var drawn = _scene.ReplacedMeshCount > 0 ? DrawnTriangles() : null;
        built.Free();
        return drawn;
    }

    /// <summary>The file's own picture for a texture <see cref="Bare"/> met, or null.</summary>
    internal ImageTexture? OwnTexture(string texture) => _scene.FileTexture(texture);

    // ⚠ Blur disc textures must alpha-blend, never scissor: their alpha peaks around 26%,
    // which a scissor cutout erases outright.
    private static bool IsPropBlurTexture(string tex) =>
        tex.Contains("blur", StringComparison.OrdinalIgnoreCase);

    // ⚠ compasstxt and horizonindicator must alpha-blend in the interior, never scissor. The
    // compass window fades the drum's ends under two quads sampling that atlas' black alpha ramp,
    // and the artificial horizon's glass carries a golden haze inside its upper rim on a ramp that
    // crosses the cutout threshold, so a scissor turns each into an opaque bar (docs/formats/hud.md).
    private static bool IsInteriorBlendTexture(string tex) =>
        IsPropBlurTexture(tex)
        || tex.StartsWith("compasstxt", StringComparison.OrdinalIgnoreCase)
        || tex.StartsWith("horizonindicator", StringComparison.OrdinalIgnoreCase);

    // ⚠ pdpN_h (the healthy twin, see IsHealthyPanel) must always render: skipping all of
    // player_damage_on amputates real airframe sections, not just the torn-skin state.
    private static bool IsDamagePanel(string name, out bool cockpit)
    {
        cockpit = name.StartsWith("pcdp", StringComparison.OrdinalIgnoreCase);
        int start = cockpit ? 4
            : name.StartsWith("pdp", StringComparison.OrdinalIgnoreCase) ? 3 : -1;
        if (start < 0 || start == name.Length)
            return false;
        for (int i = start; i < name.Length; i++)
            if (!char.IsDigit(name[i]))
                return false;
        return true;
    }

    // pdpN_h, the healthy twin of an exterior damage panel.
    private static bool IsHealthyPanel(string name) =>
        name.EndsWith("_h", StringComparison.OrdinalIgnoreCase)
        && IsDamagePanel(name[..^2], out bool cockpit) && !cockpit;


    // The painter can only be built once the aircraft's root is known, its skin prefix is
    // read off the model's own material names. Built on the first Build/BuildDestroyed call
    // and reused, so both share one painted-texture cache.
    private void EnsurePainter(GameZNode root)
    {
        _node = root.Name;
        _skinPrefix ??= PlanePainter.PrefixFor(_gamez, root);
        _livery ??= AirframeLivery.For(root.Name);
        if (_scheme == null || _painter != null)
            return;
        if (_skinPrefix == null)
        {
            Log.Info("world", $"[paint] {root.Name}: no <prefix>_noselogo/_taillogo/_winglogo material, building unpainted");
            return;
        }
        _painter = new PlanePainter(_textures, _patterns, _scheme, _skinPrefix, _livery, PaintModel.Under(_scheme, _gamez, _textures, root.Name));
        Log.Info("world", $"[paint] {root.Name} ({_skinPrefix}): {_scheme}{(_painter.PatternMissesAircraft ? $", pattern '{_scheme.FolderName}' ships no {_skinPrefix} skins, decals only" : "")}");
    }

    private SurfaceCopies CopiesOf(GameZNode root) => _copies ??= new SurfaceCopies(_gamez, root, () => PaintModel.SurfacesOf(_gamez, _textures, root)) { Reserved = ReserveCopies };

    // The airframe's builder, and a stereo body cockpit's second one, whose twins the stereo interior lifts.
    private SceneBuilder AirframeScene(bool raceGhost, bool stereo) =>
        new(_gamez, _textures, blendTexture: IsPropBlurTexture, cullBackfaces: true,
            textureSubstitute: (name, tex) => _painter?.Substitute(name, tex) ?? tex, sunVertexLit: true)
        {
            // The interior keeps zero: its own pass measured no self-shadow noise at its scale.
            ShadowLookupOffset = AirframeShadowLookupOffset,
            // The race ghost keys the airframe alone; the interior is the owner's view and never fades.
            RaceGhostShader = raceGhost,
            XrPreciseInterior = stereo,
            PaintsPackSurfaces = true,
        };

    // Hides and re-skins the wingtip flares (WingLights.cs), and in the same walk collects
    // the flight build's damage panels: torn pdpN hidden, healthy pdpN_h as built. A rig's
    // flare choice adds its nodes to the name match and darkens the originals it replaced.
    private void CollectWingFlares(Node node, FlareChoice? rig)
    {
        if (node is Node3D n3d)
        {
            if (rig != null && rig.Displaced.Contains(n3d))
            {
                n3d.Visible = false;
            }
            else if (WingLights.IsFlare(n3d.Name) || (rig != null && rig.Flares.Contains(n3d)))
            {
                n3d.Visible = false;
                foreach (var child in n3d.GetChildren())
                    if (child is MeshInstance3D mi && mi.Name.ToString() == "mesh")
                        mi.MaterialOverride = FlareMaterial();
                _wingFlares.Add(n3d);
            }
            else if (PropParts.Classify(n3d.Name) == PropParts.Kind.Nitro)
            {
                n3d.Visible = false; // the nitro disc waits for the nitro_boost def to activate it
            }
            else if (IsDamagePanel(n3d.Name, out bool cockpit))
            {
                n3d.Visible = false; // torn skin waits for DamageVisuals to flip it on
                // pcdpN is kept off DamagePanels, that list is the exterior set the pairing walk
                // measures mesh-AABB centers over, and collected on its own list instead (B12);
                // DamageVisuals flips both off the same pdpanelN injure entries.
                (cockpit ? _cockpitDamagePanels : _damagePanels).Add(n3d);
            }
            else if (IsHealthyPanel(n3d.Name))
            {
                _damagePanels.Add(n3d);
            }
            else if (IsDockingHook(AnimRuntime.NameOf(n3d)))
            {
                // Retracted until the hookup cutscene calls <x>_hook_extend, whose own first
                // sequence is what activates the group. The archive ships the bit that way.
                n3d.Visible = ActiveInGameZ(n3d);
            }
        }
        foreach (var child in node.GetChildren())
            CollectWingFlares(child, rig);
    }

    // Builds the interior on its own pass, since the depth bias must know the mount scale. Both paths
    // take the original's eye (InteriorMount), the marker's numbers on the marker, untilted.
    // ⚠ Never tilt the mount or put cockpit1's origin on the eye. Seen from there, the sight sits up
    // to 15.7° high and 10° aside of the guns. Head-look is never applied to the mount.
    private void MountCockpitInterior(Node3D built, GameZNode root)
    {
        if (!_withCockpitInterior || _interiorScene == null)
        {
            return;
        }

        static void CastNoShadow(Node node)
        {
            if (node is GeometryInstance3D geometry)
            {
                geometry.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            foreach (var child in node.GetChildren())
            {
                CastNoShadow(child);
            }
        }

        foreach (int c in root.Children)
        {
            var node = _gamez.Nodes[c];
            if (!node.Name.Equals("cockpit1", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            bool xr = _interiorScene.XrPreciseInterior;
            bool body = Cockpit is { FromBody: true };
            // A tracked head can lean past the plate behind the eye, so the stereo interior drops it.
            // The flat eye never sees its front, and a body cockpit never draws cockpit1's shell.
            _interiorScene.OmittedPolygons = xr && !body ? CockpitPlate.Find(_gamez, node) : null;
            // The airframe's own keys alone, so cockpit1.glb and the airframe's node files reach the
            // interior and a bare file does not. Its replacements are this builder's own, which bakes the interior's bias.
            // ⚠ A mod's copied donor interior draws gamez meshes alone. Its generic names would take same-named file nodes.
            bool copied = _scene.OwnMeshes != null && !ModAirframes.HasOwnInterior(root.Name);
            _interiorScene.HdAirframe = copied ? null : _scene.HdAirframe;
            _interiorScene.HdAirframeKeysOnly = true;
            _interiorScene.OwnMeshes = _scene.OwnMeshes;
            // Only the transplanted parts of a body cockpit ever draw, under the airframe's shadow.
            _interiorScene.NoShadowReceive = body;
            if (body)
            {
                // A body cockpit is real scale: its dials take the unfactored bias, never the VR factor's.
                _interiorScene.DepthBiasScale = 1f / InteriorScale;
            }
            int replacedBefore = _interiorScene.ReplacedMeshCount;
            // Exempt only THIS node from the skip list: `cockpit1` is on it unconditionally now
            // that the airframe pass never builds the interior, and it is the root here.
            if (_interiorScene.BuildSubtree(node, n => !ReferenceEquals(n, node) && Skip(n))
                is not { } n3d)
            {
                return;
            }
            // A body cockpit shows the airframe's own surfaces, and a copied interior is another aircraft's.
            InteriorHoldsAirframe = !body && !copied && _interiorScene.AddPackSurfaces(n3d, node, root) > 0;
            if (!body)
            {
                _interiorScene.AddPackControls(n3d, node);
            }
            if (_interiorScene.ReplacedMeshCount > replacedBefore)
            {
                Log.Info("world", $"HD models: {_interiorScene.ReplacedMeshCount - replacedBefore} cockpit interior mesh instance(s) of {root.Name} drawn from the model pack");
            }
            InteriorEye = CockpitCameraOffset;
            n3d.Transform = InteriorMount(CockpitCameraOffset, _interiorScale);
            n3d.Visible = false; // shown only while a first-person view is on the screen
            ParkInteriorStates(n3d);
            CockpitInstruments.Mount(n3d, AirframeRegistry.Shared.StockNodeOf(root.Name), _interiorScene);
            // The dials stand proud of the panel, so their sun shadow lands on it. Set before the
            // transplant, which moves these nodes with their setting.
            if (CockpitTransplant.FindNamed(n3d, "gauges") is { } gauges)
            {
                CastNoShadow(gauges);
            }
            if (xr && !body)
            {
                // A pack's mesh holds no gamez polygons for OmittedPolygons to drop, so it is cut by shape.
                ReplacedPlateTriangles += CockpitPlate.CutReplaced(n3d, InteriorMaterials);
            }

            // After the plate is cut: a split mesh carries the same meta as a model pack's.
            CopiesOf(root).Wear(n3d, _interiorScene, placed: false, _painter);
            built.AddChild(n3d);
            CockpitInterior = n3d;
            if (body)
            {
                // The unfactored mount on both paths, so one rig puts each dial at one place on the body.
                CockpitPanel = CockpitTransplant.Build(n3d, Cockpit!, InteriorMount(CockpitCameraOffset),
                    CockpitTransplant.GlassFrame(GunsightReticle.Find(_gamez, node)), InteriorMaterials, out var glassCarried);
                built.AddChild(CockpitPanel);
                if (xr)
                {
                    LiftBody(built, root, node, glassCarried);
                }
            }
            else if (Cockpit is { FromBody: false, Gauges.Count: > 0 })
            {
                CockpitTransplant.PoseInside(n3d, Cockpit,
                    CockpitTransplant.GlassFrame(GunsightReticle.Find(_gamez, node)), InteriorMaterials);
            }

            if (xr && !body)
            {
                // Read where the build left the glass: moved by the table, on a moved assembly, or a pack's own.
                var original = GunsightReticle.Find(_gamez, node);
                GunsightReticle.FitStock(n3d, InteriorMaterials, original, InteriorEye, SeatOffset / _interiorScale, _interiorScale);
                AddGunsightReticle(n3d, GunsightReticle.Drawn(n3d, InteriorMaterials), InteriorEye);
            }

            return;
        }
    }

    // The stereo interior's sight glass wears its texture without the reticle, which an overlay
    // draws collimated in its place (AddGunsightReticle). Every other texture and build is as given.
    private ImageTexture? InteriorTexture(string name, ImageTexture? tex, bool xrInterior)
    {
        if (!xrInterior || tex == null || !GunsightReticle.IsGlass(name))
        {
            return tex;
        }

        if (!_gunsight.TryGetValue(name, out var layers))
        {
            _gunsight[name] = layers = GunsightReticle.SplitTexture(tex);
        }

        return layers?.Glass ?? tex;
    }

    // The gunsight's mark, under parent, on the first sight glass the build split a texture for. A second
    // glass draws without one. The glass and eye are in parent's frame.
    private void AddGunsightReticle(Node3D parent, IEnumerable<GunsightReticle.Glass> glasses, Vector3 eye)
    {
        foreach (var glass in glasses)
        {
            if (_gunsight.GetValueOrDefault(glass.TextureName) is { } layers
                && GunsightReticle.Overlay(glass, layers, eye) is { } overlay)
            {
                parent.AddChild(overlay);
                GunsightReticles++;
                return;
            }
        }
    }

    // Under the stereo path a body cockpit's panel is what the stereo interior lifts. It takes a twin of
    // every drawn body mesh, built through the stereo shader and placed each frame by Flight.Hud.XrCockpit.
    // The moved glass takes the gunsight's mark at the rig's place and size, aimed from cockpit_camera.
    private void LiftBody(Node3D built, GameZNode root, GameZNode interior, Transform3D? glassCarried)
    {
        if (glassCarried is { } carried)
        {
            AddGunsightReticle(CockpitPanel!, GunsightReticle.Find(_gamez, interior)
                .Select(g => g with { Corners = g.Corners.Select(c => carried * c).ToList() }), CockpitCameraOffset);
        }

        _stereoBodyScene = AirframeScene(raceGhost: false, stereo: true);
        _stereoBodyScene.HdAirframe = _scene.HdAirframe;
        _stereoBodyScene.OwnMeshes = _scene.OwnMeshes;
        if (_stereoBodyScene.BuildSubtree(root, Skip) is not { } copy)
        {
            return;
        }

        _stereoBody.AddRange(BodyTwins.Stereo(built, copy, _stereoBodyScene, Cockpit!.Hide, CockpitPanel!));
        copy.Free();
        CopiesOf(root).WearTwins(_stereoBody, _stereoBodyScene, _painter);
        Log.Info("world", $"cockpit: {_stereoBody.Count} airframe mesh(es) twinned for the stereo interior");
    }

    // ⚠ The interior's off-states ship ACTIVE. A node the build script left NodeSetActive(false)
    // is off outright, but the state overlays are authored visible and hidden engine-side until
    // something drives them, so a pristine cockpit renders every windshield bullet hole and both
    // warning lamps unless they are parked here. See IsInteriorDrivenState.
    private void ParkInteriorStates(Node3D node)
    {
        if (IsInteriorDrivenState(AnimRuntime.NameOf(node)) || !ActiveInGameZ(node))
        {
            node.Visible = false;
        }
        foreach (var child in node.GetChildren())
        {
            if (child is Node3D n3d)
            {
                ParkInteriorStates(n3d);
            }
        }
    }

    // This built node's own gamez `flags.active`; true when the node carries no index to look up.
    private bool ActiveInGameZ(Node3D node)
    {
        if (!node.HasMeta(AnimRuntime.IndexMeta))
            return true;
        int index = (int)node.GetMeta(AnimRuntime.IndexMeta);
        return index < 0 || index >= _gamez.Nodes.Count || _gamez.Nodes[index].Active;
    }

    // Shared additive glow material for every flare quad (colour/texture: WingLights.cs).
    private ShaderMaterial FlareMaterial()
    {
        if (_flareMaterial == null)
        {
            _flareMaterial = new ShaderMaterial { Shader = ShaderTwins.Pooled(FlareShaderCode, "plane-flare") };
            if (_textures.Find(WingLights.FlareTexture) is { } tex)
                _flareMaterial.SetShaderParameter("albedo_tex", tex);
            _flareMaterial.SetShaderParameter("tint", WingLights.FlareColor);
        }
        return _flareMaterial;
    }

    private bool Skip(GameZNode node)
    {
        // ⚠ `cockpit1` is skipped here even when the caller asked for an interior: that subtree is
        // built by its own pass, on its own builder (MountCockpitInterior).
        if (SkipNames.Contains(node.Name))
            return true;
        // Cockpit damage panels (pcdpN) come with the interior and nothing else; exterior pdpN skip
        // only in the plain static viewer, flight and damage-lab builds construct them hidden for
        // DamageVisuals (10c). Both stay hidden until something flips them.
        if (IsDamagePanel(node.Name, out bool cockpit)
            && (cockpit ? !_withCockpitInterior : !_withDamagePanels))
            return true;
        // Skyhook arms: built only where a docking cutscene can call the airframe's own
        // <x>_hook_extend, since that definition ACTIVATES the group rather than creating it.
        if (!_withDockingHook && IsDockingHook(node.Name))
            return true;
        var kind = PropParts.Classify(node.Name);
        // Exterior shows only the static disc.
        if (!_spinningProps)
            return PropParts.IsDynamic(kind);
        // nitropropN is built hidden (CollectWingFlares): the nitro_boost def activates and fades
        // it in over the spinning discs, and nitro_decay parks it again. ⚠ staticpropN is kept
        // (see the class remarks); staticrotorN is not, that def naming propeller nodes only.
        return kind == PropParts.Kind.Static
            && !node.Name.StartsWith("staticprop", StringComparison.OrdinalIgnoreCase);
    }
}
