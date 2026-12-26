using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using CSVM.Effects;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Mech3;
using CSVM.Session.Objectives;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.World;

/// <summary>Loads and applies the flown mission's weather (<see cref="Build"/>) and drives the
/// per-rig skydome/whiteout/deck/zone-gate update every frame (<see cref="Tick"/>). Constructed
/// once per session, same lifetime as <see cref="Roster.LiveryResolver"/>/<see cref="Roster.SpawnPicker"/>/
/// <see cref="WorldEffectsFactory"/>. The horizon build loop stays on <c>GameSession</c>, a
/// <c>SceneBuilder</c> concern, not weather state, and <see cref="Build"/> only invokes it as a
/// callback between resolving the zone and applying fog/whiteout/precip.
/// This class is the sole owner of render visibility: <see cref="Tick"/> narrows each camera's
/// cull mask to its own <see cref="CSVM.Mech3.ZoneGate"/> state and switches this rig's own deck
/// and dome copies with <c>Node3D.Visible</c> under the same rule. Full decode:
/// docs/org/weather.md.</summary>
public sealed class WeatherRig
{
    /// <summary>The global sampler holding the volume zone's fog and the armed volumes' planes
    /// (<see cref="VolumeFogData"/>). The count global beside it is 0 when nothing is published.
    /// <c>csky_fog_volume.gdshaderinc</c> reads both. <c>Launcher</c> registers them.</summary>
    public const string VolumeFogDataParam = "csky_fog_volume_data";

    /// <inheritdoc cref="VolumeFogDataParam"/>
    public const string VolumeFogCountParam = "csky_fog_volume_count";

    /// <summary>The global the horizon dome multiplies in under Enhanced: the zone tune's sky tint, linear.
    /// The fog colour takes the same tint, so the dome and the haze stay matched.</summary>
    public const string SkyTintParam = "csky_tune_sky_tint";

    /// <summary>The global the cloud deck and every cloud sprite multiply in under Enhanced: the zone
    /// tune's cloud tint, linear.</summary>
    public const string CloudTintParam = "csky_tune_cloud_tint";

    /// <summary>The global the lit world adds as emission while SDFGI stands: the zone's flat ambient,
    /// linear, times the tune's <see cref="ZoneLighting.AmbientFloor"/>. Zero otherwise.</summary>
    public const string GiAmbientFillParam = "csky_gi_ambient_fill";

    /// <summary>The Enhanced ambient, as <see cref="ZoneLight"/> measures it, the cockpit interior is at
    /// least lit by. Linear light. Every night zone and the dimmer day zones (C1's, C1C's and C2's ZONE1,
    /// C4's in-cloud ZONE2) fall below it. The bright day zones' ambient already reaches it.</summary>
    public const float InteriorLightFloor = 0.35f;

    /// <summary>The global gain the self-lit world hands SDFGI its colour at, the tune's
    /// <see cref="ZoneLighting.SelfLitEmission"/> while SDFGI stands. Zero otherwise.</summary>
    public const string GiSelfLitParam = "csky_gi_self_lit";

    /// <summary>The global the unshaded Enhanced vegetation (the Rich cards, their near models and the canopy
    /// clumps) multiplies its albedo by: <see cref="VegetationLightOf"/> of the primary view's zone.</summary>
    public const string VegetationLightParam = "csky_vegetation_light";

    /// <summary>The shader global a lightning flash is drawn from (shaders/csky_atmosphere.gdshaderinc). Zero draws none.</summary>
    public const string FlashParam = "csky_flash";

    /// <summary>The global (ambient, diffuse) pair the unshaded vegetation splits its light by. Enhanced writes
    /// <see cref="VegetationSunOf"/> of the primary view's zone, Original the authored pair.</summary>
    public const string VegetationSunParam = "csky_vegetation_sun";

    /// <summary>The shader global a sandstorm's dust layer is drawn from (shaders/csky_atmosphere.gdshaderinc): its top,
    /// the depth it thins over and its extinction (<see cref="WeatherState.DustLayer"/>). Zero draws none.</summary>
    public const string DustParam = "csky_dust";

    /// <summary>The shader global holding the sky's own fog colour over a dust layer, linear, with 1 in alpha while one stands.</summary>
    public const string DustClearParam = "csky_dust_clear";

    /// <summary>TUNE, Enhanced only. How much brighter than the level ground's light the unshaded vegetation draws. It
    /// puts CM08's trees against the ground under them where C1's day trees stand against theirs, measured in a render
    /// (docs/org/weather.md). A white day light clamps to one at it.</summary>
    public const float VegetationLightGain = 3.6f;

    /// <summary>The D of a padding plane in <see cref="VolumeFogData"/>. With a zero normal, every
    /// point lies this deep inside it. So it neither cuts the ray nor thins the fog.</summary>
    public const float VolumeUnboundD = 1e9f;

    // ⚠ TUNE, judged at the controls, and NOT enhanced mode's pair. There a real sun lights the
    // whole world through a tonemap; here it lights only the Godot-shaded surfaces of a faithful
    // flight over a fullbright world. The in-flight aircraft is not one of them: it draws the
    // decoded per-vertex term (SunVertexLight). This is the level a zone authoring the install's
    // modal day SUNLIGHT keeps, and FaithfulEnergies caps there. No night cap either: the
    // faithful world light ignores FOG_COLOR.
    private const float FaithfulSunEnergy = 1.6f;
    private const float FaithfulAmbientEnergy = 0.9f;

    // TUNE, enhanced mode only: the sun's specular by day and at night (EnhancedSunSpecular).
    // Godot's own 0.5 made the sun's and above all the moon's glint on the water too bright.
    private const float DaySunSpecular = 0.35f;
    private const float NightSunSpecular = 0.1f;

    // The AgX curve's contrast with the Post-processing grade off, Godot's neutral.
    private const float UngradedAgxContrast = 1.0f;

    // ⚠ TUNE, enhanced mode only, and a PROXY the original never uses: it lights from SUNLIGHT and
    // darkens from FOG_COLOR independently, so nothing in the game reads one off the other. What
    // licenses it is that the two populations do not overlap: every zone under a night sky authors
    // a fog luminance of 0.00 to 0.10 and every day zone 0.69 to 0.85, with nothing between across
    // all 212 blocks. See docs/org/weather.md for the census.
    private const float NightFogLuminance = 0.25f;

    // ⚠ TUNE, and the install's OWN night pair (C1B's night zones, SUNLIGHT 0.6 / 0.15), used as a
    // ceiling rather than a replacement: a night zone gets at most the light a night zone authors,
    // so C5's day-level 1.5 / 0.5 under a black sky stops lighting the city like noon while a zone
    // already authored dimmer keeps its own values.
    private const float NightDiffuseCap = 0.6f;
    private const float NightAmbientCap = 0.15f;

    // The flat sky panorama's size, enhanced mode only. One texel would do for a colour that is
    // uniform in every direction; a few keeps the equirectangular sampler and its mip chain off
    // the degenerate case for nothing.
    private const int SkyPanoramaWidth = 8;
    private const int SkyPanoramaHeight = 4;

    // ⚠ TUNE, judged at the controls, and enhanced mode ONLY. Shadowed ground reads badly through
    // the authored haze, since a cast shadow needs contrast to be seen at all. The zones put full
    // fog close enough that half of every shadow is already grey. Pushing near and far out together
    // keeps the ramp's shape (and so the horizon's look) while giving the shadowed range clear air
    // to live in. The faithful path keeps the authored ranges exactly, per the prohibition in
    // ZoneFog.
    private const float EnhancedFogRangeScale = 2f;

    // TUNE: a lightning flash at full strength beside the eye, which is also each one's cap (Lightning.PeakCap). The
    // Enhanced ground takes this share of the flash's colour, linear, times its albedo. The Original world light and aircraft
    // ambient rise by this much, never past fullbright. The fog colour's share is SceneBuilder.FlashFogGain.
    private const float FlashGroundGain = 0.7f;
    private const float FlashWorldLightGain = 0.45f;

    // A flash stands this far over the cloud layer's floor, or over the eye where the sky names no layer.
    private const float FlashOverFloorM = 120f;
    private const float FlashOverEyeM = 1200f;

    // TUNE: a bolt's forks fade over this long after its flash begins, so the flickers light the main channel alone.
    private const float BoltForkSeconds = 0.09f;
    // The least drop a bolt is drawn over, and how far down the ground is looked for where no ground hook answers.
    private const float BoltLeastDropM = 100f;
    private const float BoltGroundRayM = 4000f;

    // The shaders' night cut (csky_night_fog), which a night fog stays under through a flash (SceneBuilder.NightFlashFogCeiling).
    private const float ShaderNightFogLuminance = 0.0508f;

    // The steps the light takes from the dust's to the sky's own as an eye climbs out, so level flight writes nothing.
    private const float DustLightSteps = 32f;

    // The original's camera state inside an armed fog volume, which wears ZONE3. Rule: docs/org/weather.md,
    // "Precedence: 3 beats 2".
    private const int InVolumeCameraState = 3;

    // The camera state below the deck and outside every volume. It is the only one a C5 camera
    // outside a strip reaches, since C5's deck band sits at 9,950 m (docs/org/weather.md).
    private const int OutsideCameraState = 1;

    // Metres the volume body's boxes stand off the volumes' bounds, so no face lies on a wall.
    private const float VolumeBodyMargin = 1f;

    // The face planes csky_fog_volume.gdshaderinc reads per volume (CSKY_FOG_VOLUME_MAX_FACES).
    private const int VolumeMaxFaces = 16;

    // The body draws first among the transparent passes, so nothing in front of a volume greys.
    // Everything translucent draws after it ungreyed: the blended ground layer, the fvol cloud
    // cards and the emitters (docs/org/weather.md, the volume approach).
    private const int VolumeBodyPriority = (int)RenderingServer.MaterialRenderPriorityMin;

    // The volume body (VolumeBody). Its far faces carry each pixel's view ray. The scene depth ends
    // the ray at the opaque surface there; over the sky it runs its whole RAY, past the map.
    private const string VolumeBodyShader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, cull_front, depth_draw_never, depth_test_disabled, shadows_disabled, fog_disabled;

        #include "res://shaders/csky_atmosphere.gdshaderinc"
        #include "res://shaders/csky_fog_volume.gdshaderinc"

        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;
        const float RAY = 32768.0;
        // C5's strip streets, its zone-3 meshes, lie at 0 to 44 m, and an outside view draws none
        // of them. So a ray into a strip ends at street level rather than in the void below.
        const float STREET_Y = 0.0;
        varying flat int v_row;

        void vertex() {
            v_row = int(UV.x + 0.5);
        }

        void fragment() {
            float raw = texture(depth_texture, SCREEN_UV).r;
            vec4 scene = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw, 1.0);
            float scene_m = raw > 0.0 ? length(scene.xyz / scene.w) : RAY;
            vec3 eye = CAMERA_POSITION_WORLD;
            vec3 ray = normalize((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz - eye) * RAY;
            float street = ray.y < 0.0 ? (STREET_Y - eye.y) / ray.y : 1.0;
            float over = csky_fog_volume_over(v_row, eye, ray, clamp(min(scene_m / RAY, street), 0.0, 1.0));
            if (over <= 0.0) {
                discard;
            }
            ALBEDO = csky_fog_volume_color();
            ALPHA = over;
        }
        """;

    // TUNE, judged at the controls, enhanced mode only. A view takes the volume zone's fog and dome over
    // this last stretch to an armed volume's wall. Rule: docs/org/weather.md, the volume approach.
    private const float VolumeApproachMetres = 100f;

    // ⚠ TUNE, and the FALLBACK only, a mission that authors CLOUD_COVER colours overrides it
    // (WeatherState.WhiteoutColor). It holds because the three reachable-band chapters that author
    // nothing measure right at this value: the original's C1 in-cloud interior reads 248 against
    // our 243, and C1C and C2B share C1's colourless CLOUD_COVER block. Do not "unify" it with the
    // zone FOG_COLOR: C1's fog is 0.69 = 176, which would darken a passing A/B by 70 units.
    private static readonly Color WhiteoutFallbackColor = new(0.95f, 0.95f, 0.96f);

    // A lightning flash's colour, linear: the shaders' CSKY_FLASH_RGB.
    private static readonly Vector3 FlashColour = new(0.7f, 0.8f, 1f);

    // Whether a zone tune's shadow or tonemap values sit on the session sun and Environment. Static,
    // since the launcher keeps both across sessions, so the next rig knows to put the defaults back.
    private static bool _sunTuned;
    private static bool _tonemapTuned;

    // One flicker per rig, keyed like `_lastLoggedVolumeWhiteout`, the original keeps its drift
    // state in a single global, but that assumes one camera, and splitscreen panes on opposite
    // sides of the band must not share a drift phase.
    private readonly Dictionary<int, BandFlicker> _bandFlicker = new();

    private readonly SessionSpec _spec;
    private readonly Node3D _worldRoot;
    // The seam every puffer in the session reads its wind through. Owned by GameSession (which
    // has to hand it to the emitter factories long before this rig exists), written here because
    // this is the class that holds the mission's weather and already ticks once per frame.
    private readonly EffectAmbience _ambience;
    // The session's viewer set, whose poses Tick publishes onto the ambience each frame for
    // the puffer distance fade. Constructor-injected beside _ambience because it is the same
    // shape of thing: a session-owned seam this class only WRITES THROUGH. An unbound set (no
    // GameSession, i.e. the suites' own rigs) publishes no camera, which is the no-fade path.
    private readonly ViewerSet _viewers;
    // The world's one DirectionalLight3D, whose bearing is the zone's authored
    // SUNLIGHT_ORIENTATION. A constructor argument rather than a SetX() like SetDeckZoneId /
    // SetFogVolumes, because ApplyZone cannot do its job without it, the others are optional
    // refinements to a rig that already works, this is not.
    private readonly DirectionalLight3D _sun;
    // The session's one Environment, written by both lighting arms: the ambient source, colour
    // and energy in enhanced mode, the ambient energy alone in the faithful path. Optional because
    // the suites build rigs without one, and a null simply leaves the ambient unwritten.
    private readonly Godot.Environment? _env;
    // One rig's deck tiles and which variant they currently carry, keyed by the deck node's
    // instance id, per rig, because each rig flies its own copy of the deck (AssignCloudDecks)
    // through its own altitude regime.
    private readonly Dictionary<ulong, DeckLighting> _deckLighting = new();
    // The deck Y last applied to each rig's OWN deck copy (keyed by instance id, same key
    // SetDeckDimmed uses), so Tick can log a change rather than every frame, the probe evidence
    // that the deck sits at its authored altitude rather than the band centre.
    private readonly Dictionary<ulong, float> _lastLoggedDeckY = new();
    // Per rig, the last in-volume whiteout density logged, so a probe's log says the curtain
    // engaged and how hard, without a line every frame. Only the crossings of the 0/non-0 boundary
    // and moves of 0.05 or more are said out loud.
    private readonly Dictionary<int, float> _lastLoggedVolumeWhiteout = new();
    // Extra (sun, env) pairs that mirror the session sun and Environment in enhanced mode, the
    // cockpit overlay's own clones, registered once each is built, so a zone crossing mid-flight
    // reaches the interior pass too rather than leaving it lit for the mission's first zone.
    private readonly List<(DirectionalLight3D Sun, Godot.Environment? Env)> _extraLighting = new();
    // The gate's other half: the authored world wears its zone_id from the build, a flown object
    // earns one per frame from its own altitude. Owned here because this class already holds the
    // mission's band and is the session's one owner of render visibility.
    private readonly ObjectZoneGate _objectGate = new();
    private readonly List<Node3D> _noObjects = new();
    // Each rig's own fog, keyed by PlayerRig.Index, with the edge trigger that moves it: a pane's
    // camera crosses the zone boundary on its own. Cleared by LoadWeather, since a new mission is a
    // new zone table, and filled lazily from _baseFog by the first Tick that sees a rig.
    private readonly Dictionary<int, ViewFog> _views = new();
    // What a view starts from: the zone Build applied and any FOG_STATE written over it since.
    // Also what FogGlobals reports before any rig has ticked.
    private readonly ViewFog _baseFog = new(new FogStateTrigger(stateDriven: false, buildZone: string.Empty));
    // This frame's eyes for the fog table, refilled per Tick so the frame allocates nothing.
    private readonly List<FogViewTable.View> _tableViews = new();

    // The lighting lab's live tunes by zone, which win over the file's.
    private readonly Dictionary<string, ZoneLighting> _labLighting = new(StringComparer.OrdinalIgnoreCase);
    // Each zone's resolved tune, cleared whenever the file, a lab edit or the off switch moves one.
    private readonly Dictionary<string, ZoneLighting> _tuned = new(StringComparer.OrdinalIgnoreCase);

    // The lightning's lit flashes: where each stands and its bolt, null for one past the bolt's sight through the fog.
    private readonly List<(Lightning.Flash Flash, Vector3 At, MeshInstance3D? Bolt)> _struck = new();

    private WeatherState? _weather;
    // The mission whose weather.json Build read when it is not the spec's, a career sortie's roll.
    // The tune keys on it; the night flag stays the spec mission's, so a world keeps its day or night.
    private string? _weatherMission;
    // The lighting tune, loaded with the first world unless a suite hands one in.
    private LightingTable? _lighting;
    private bool _lightingOff;
    // The zone the lighting lab holds the world in, null while the camera states drive it.
    private string? _forcedZone;
    private string _activeZone;
    private Precipitation? _precip, _grit;
    private Vector3 _deckCenter;
    // The deck tiles' own authored altitude (WorldBuilder.CloudDeckAltitude), where the deck floor
    // sits, world-fixed, in both regimes.
    private float _deckAltitude;
    // The deck tiles' undimmed meshes by dimmed-mesh RID (WorldBuilder.CloudDeckUndimmedMeshes).
    private IReadOnlyDictionary<Rid, ArrayMesh> _deckUndimmedMeshes = new Dictionary<Rid, ArrayMesh>();
    private bool _loggedDeckLighting;
    // The chapter's fog-volume census + whether its fogvol.zrd arms fog_zone, the two inputs
    // CameraWeatherState's state-3 test needs. Set separately from Build for the same reason as
    // _deckCenter: this is chapter/world data (GameSession's fogVolumes census), not mission
    // weather, built once beside the world rather than per rig. Empty/false by default, which
    // simply never resolves to state 3 (most chapters).
    private IReadOnlyList<FogVolumeBox> _fogVolumes = Array.Empty<FogVolumeBox>();
    // The same chapter data read as the in-volume WHITEOUT, the two decompiled ramps, the union
    // and the authored fog_color (FogVolumeWhiteout). Disarmed everywhere but C5, where it costs
    // nothing: Density short-circuits on the flag before touching a volume.
    private FogVolumeWhiteout _fogWhiteout = FogVolumeWhiteout.Disarmed;
    // The texture behind VolumeFogDataParam, held so the global keeps a live reference.
    private ImageTexture? _volumeFogTexture;
    // The armed volumes' body (VolumeBody), built with the first publish.
    private MeshInstance3D? _volumeBody;
    // The first rig in the list Tick is handed. Its zone drives everything there is one of per
    // session (the scene sun, its bearing, the ambient) and the plain fog and vertex-light globals.
    private int _primary;
    // Where each rig's spyglass picture stands while it renders, null otherwise. Never set leaves
    // the table at the pane cameras alone, which is what a suite's bare rig gets.
    private Func<PlayerRig, Vector3?>? _spyglassEye;
    // The zone gate for the one subtree SceneBuilder does NOT stamp with a zone layer because it is
    // a per-rig camera-anchored copy: the deck tiles' own gamez zone_id
    // (WorldBuilder.CloudDeckZoneId). -1 = ungated, which is what a chapter with no deck and a
    // legacy extraction both give, and it simply keeps the node visible at every state. The domes
    // are the other such subtree and carry their zone ids per dome, on the rig
    // (PlayerRig.HorizonDomes), there is one per built horizon zone, not one per rig.
    private int _deckZoneId = -1;

    // The mission's global wind, the WIND block's static vector plus its random-walk gust
    // (Effects.WorldWind). Still air until LoadWeather reads a weather.json, and still air for a
    // mission that has none.
    private WorldWind _wind = WorldWind.Still();

    // The storm's lightning, null while the flown weather kind names no strike rate, and the middle of its flashes' light.
    private Lightning? _lightning;
    private Vector3 _flashAt;
    // The GI fill as the last zone apply wrote it, which a flash adds to, and whether the last frame drew a flash.
    private Vector3 _giFill;
    private bool _flashLit;

    // Whether Build has written its zone yet, and the FOG_STATE received before it did. The
    // world's animations start inside the world build, ahead of this rig.
    private bool _zoneWritten;
    private AnimRuntime.FogStateChange? _pendingFogState;
    // The zone ApplyZone last lit the session with, so a live graphics-mode switch can light
    // it again under the other arm.
    private WeatherState.ZoneWeather? _appliedZone;
    private IReadOnlyList<HorizonDome> _domes = Array.Empty<HorizonDome>();

    // The session's drawn aircraft and zeppelins, read fresh each frame. A wave spawns and an
    // airframe is shot down long after this rig is built, so a held list goes stale.
    private Func<IReadOnlyList<Node3D>>? _gatedObjects;

    public WeatherRig(SessionSpec spec, Node3D worldRoot, DirectionalLight3D sun,
        EffectAmbience? ambience = null, ViewerSet? viewers = null, Godot.Environment? env = null,
        LightingTable? lighting = null)
    {
        _spec = spec;
        _lighting = lighting;
        _worldRoot = worldRoot;
        _sun = sun;
        _env = env;
        _activeZone = spec.Look.SkyZone;
        _ambience = ambience ?? new EffectAmbience();
        _viewers = viewers ?? new ViewerSet();
    }

    /// <summary>Raised as each lightning flash begins, with its start on <see cref="Lightning"/>'s clock, its strength and
    /// how far off it stands. Thunder is scheduled from it.</summary>
    public event Action<Lightning.Flash>? Flashed;

    // Which of the four fog globals one write touches: a zone writes all four, a FOG_STATE only
    // the fields it carries.
    [Flags]
    private enum FogField
    {
        Color = 1,
        Range = 2,
        Altitude = 4,
        WorldLight = 8,
        All = Color | Range | Altitude | WorldLight,
    }

    /// <summary>The faithful path's scene light with no mission weather to read: the sun's
    /// <c>LightEnergy</c> and the Environment's <c>AmbientLightEnergy</c> the launcher builds
    /// with. It is what <see cref="FaithfulEnergies"/> resolves for a zone authoring the install's
    /// modal day SUNLIGHT, so a mission carrying no weather.json lights like a day one.</summary>
    public static (float Sun, float Ambient) DefaultEnergies => (FaithfulSunEnergy, FaithfulAmbientEnergy);

    /// <summary>The install's modal day <c>SUNLIGHT</c> pair scaled by white, the shape
    /// <see cref="SunlightRgb"/> carries, for a session with no mission weather to read.</summary>
    public static (Vector3 Diffuse, Vector3 Ambient) DefaultSunlightRgb =>
        (Vector3.One * WeatherState.DefaultDiffuse, Vector3.One * WeatherState.DefaultAmbient);

    /// <summary>Gets or sets whether every zone lights as day, so a night look is the lighting tune's
    /// alone. No energy cap, the pushed fog, day glint, cloud shadows. Set while the volumetric clouds stand.
    /// A biome's own sky ignores it (<see cref="IsNightZone"/>).</summary>
    public static bool NightOff { get; set; }

    /// <summary>The storm's lightning, stepped once a frame by <see cref="Tick"/>. Null while the flown weather kind names no strike rate.</summary>
    public Lightning? Lightning => _lightning;

    /// <summary>The drawn bolts of the flashes now lit (<see cref="LightningBolt"/>), oldest first. A flash past the bolt's
    /// sight through the fog has none.</summary>
    public IEnumerable<MeshInstance3D> Bolts => _struck.Select(s => s.Bolt).OfType<MeshInstance3D>();

    /// <summary>Gets or sets the height of the ground or the sea under a world x and z, where a bolt ends. Unset, the
    /// world's colliders are asked.</summary>
    public Func<float, float, float>? GroundAt { get; set; }

    /// <summary>The fog colour (linear) the last <see cref="Tick"/> wrote over the primary zone's own, null while that stands.
    /// A lightning flash lifts it, and an eye climbing out of a deck gets the sky's own.</summary>
    public Vector3? LitFogColor { get; private set; }

    /// <summary>The share of the sun reaching the first eye through a sandstorm's dust, as the last <see cref="Tick"/>
    /// found it; null with no dust layer. The lens flare's glare takes it.</summary>
    public float? SunThroughDust { get; private set; }

    /// <summary>The zone the last zone apply lit the session with, null until one has.</summary>
    public WeatherState.ZoneWeather? AppliedZone => _appliedZone;

    /// <summary>The fog this rig last wrote into the three <c>csky_fog_*</c> globals and
    /// <c>csky_world_light</c> (colour in linear, range and altitude in metres): the first rig's
    /// own. A mirror, because the renderer refuses to read a global back outside the editor; it is
    /// what a suite asserts a fog change by.</summary>
    public FogWritten FogGlobals => FogOf(_primary);

    /// <summary>The sun orientation the light wears under every zone of the mission, for the terrain
    /// shadow bake. The sun's own rotation when the mission has no weather.</summary>
    public IEnumerable<Vector3> SunOrientations =>
        _weather is { } weather ? weather.ZoneNames.Select(zone => LightOrientation(weather.Zone(zone))) : new[] { _sun.Rotation };

    /// <summary>The mission's parsed weather, null where the mission carries none.</summary>
    public WeatherState? Mission => _weather;

    /// <summary>Gets the fvol volumes <see cref="SetFogVolumes"/> handed in, empty until then.</summary>
    public IReadOnlyList<FogVolumeBox> FogVolumes => _fogVolumes;

    /// <summary>Gets how dark object shadows fall, the sun's shadow-map opacity, 1 fully shaded and 0 none.
    /// The zone apply sets it from <see cref="ZoneLighting.ShadowStrength"/>, and the terrain bake's
    /// share from <see cref="ZoneLighting.TerrainShadowStrength"/>.</summary>
    public float ShadowStrength
    {
        get => _sun.ShadowOpacity;
        private set => _sun.ShadowOpacity = value;
    }

    /// <summary>Gets the volumetric clouds' light shaft intensity, the zone tune's
    /// <see cref="ZoneLighting.GodRays"/> as the last zone apply resolved it.</summary>
    public float GodRays { get; private set; } = 1f;

    /// <summary>Gets or sets whether every rig's deck copy is held hidden whatever the zone gate says.
    /// <see cref="VolumetricClouds"/> sets it while it draws in the deck's place.</summary>
    public bool HideDeck { get; set; }

    /// <summary>Gets or sets whether every rig's camera weather state is held, so crossing the band
    /// switches no zone. The whiteout stays clear, and both band zones draw (<see cref="ZoneGate.HeldCullMask"/>).
    /// Set by <see cref="VolumetricClouds"/> beside <see cref="HideDeck"/>; the first tick after it drops re-reads the state.</summary>
    public bool HoldZone { get; set; }

    /// <summary>The unit world direction toward the scene sun, the vector <see cref="WriteSunDirection"/> publishes.</summary>
    public Vector3 SunDirection => (_sun.IsInsideTree() ? _sun.GlobalBasis : _sun.Basis).Z.Normalized();

    /// <summary>Whether the zone the last zone apply lit the session with is a night zone
    /// (<see cref="IsNightZone"/>), false until one has.</summary>
    public bool NightApplied => _appliedZone is { } fog && IsNightZone(fog);

    /// <summary>Whether the applied zone's own sky is a night's, which the volumetric clouds' hold does not change.</summary>
    public bool NightSkyApplied => _appliedZone is { } fog && IsNightSky(fog);

    /// <summary>The cockpit interior's lift (<see cref="InteriorLift"/>) the last Enhanced zone apply
    /// wrote, zero until one has.</summary>
    public Vector3 InteriorLiftWritten { get; private set; }

    /// <summary>The sun orientation the last zone apply wrote, the sun's own until one has.</summary>
    public Vector3 SunOrientation => _appliedZone is { } fog ? LightOrientation(fog) : _sun.Rotation;

    /// <summary>The applied zone's <c>SUNLIGHT_DIFFUSE</c>/<c>SUNLIGHT_AMBIENT</c>, each scaled
    /// by its own authored colour. The authored pair rather than the energies derived from it,
    /// for the reader that needs the light itself: the ground shadow's darkness is the light the
    /// aircraft blocks (<c>Flight/Airframe/GroundShadowLaw</c>).</summary>
    public (Vector3 Diffuse, Vector3 Ambient) SunlightRgb { get; private set; } = DefaultSunlightRgb;

    /// <summary>The <see cref="SkyTintParam"/> this rig last wrote, a mirror the suites read, since the
    /// renderer reads no global back.</summary>
    public Vector3 SkyTint { get; private set; } = Vector3.One;

    /// <summary>The <see cref="CloudTintParam"/> this rig last wrote, a mirror like <see cref="SkyTint"/>.</summary>
    public Vector3 CloudTint { get; private set; } = Vector3.One;

    /// <summary>The <see cref="VegetationLightParam"/> this rig last wrote, a mirror like <see cref="SkyTint"/>.</summary>
    public Vector3 VegetationLight { get; private set; } = Vector3.One;

    /// <summary>The mission's weather zones, the lighting lab's choices; empty with no weather.json.</summary>
    public IReadOnlyList<string> ZoneNames => _weather?.ZoneNames ?? (IReadOnlyList<string>)Array.Empty<string>();

    /// <summary>The zone the session's light wears now, null before the first zone apply.</summary>
    public string? LiveZone => _appliedZone is { } fog ? ZoneNameOf(fog) : null;

    /// <summary>The zone <see cref="ForceZone"/> holds the world in, null while the cameras drive it.</summary>
    public string? ForcedZone => _forcedZone;

    /// <summary>The tune of the zone the session's light wears now. It is the defaults before the first
    /// zone apply, under Original, or with the lab's off switch on.</summary>
    public ZoneLighting ActiveTune => _appliedZone is { } fog ? Tuning(fog) : ZoneLighting.Default;

    /// <summary>The lighting tune as the file holds it, loaded with the world.</summary>
    public LightingTable Lighting => _lighting ?? LightingTable.None;

    /// <summary>Gets or sets whether every zone lights untuned, the lab's before/after switch. Setting it
    /// lights the zone again.</summary>
    public bool LightingOff
    {
        get => _lightingOff;
        set
        {
            _lightingOff = value;
            _tuned.Clear();
            ReapplyZone();
        }
    }

    /// <summary>Whether the mission lights as a moonlit mission: the file's night flag, or the lab's switch since.</summary>
    public bool Moonlit { get; private set; }

    /// <summary>Whether the sky is a generated biome's own, whose time decides night in place of <see cref="Moonlit"/>.</summary>
    public bool TimedSky => _spec.World.SkyTime != null;

    /// <summary>Puts the process-wide state a session's zone applies leave behind back to its defaults.
    /// That is <see cref="NightOff"/>, the emitters' night, the terrain shadow's strength, GI's energy and sky light. It also zeroes
    /// the cockpit interior's lift and sets the vegetation's light to one. The session's exit calls it.</summary>
    public static void ResetProcessState()
    {
        NightOff = false;
        Effects.MultiMeshEmitterRenderer.NightLit = false;
        RenderingServer.GlobalShaderParameterSet(SceneBuilder.InteriorLiftParam, Vector3.Zero);
        RenderingServer.GlobalShaderParameterSet(VegetationLightParam, Vector3.One);
        RenderingServer.GlobalShaderParameterSet(VegetationSunParam, new Vector2(1f, 0f));
        RenderingServer.GlobalShaderParameterSet(FlashParam, Vector4.Zero);
        RenderingServer.GlobalShaderParameterSet(DustParam, Vector4.Zero);
        RenderingServer.GlobalShaderParameterSet(DustClearParam, Vector4.Zero);
        Effects.TerrainShadow.Strength = 1f;
        Effects.GlobalIllumination.Reset();
    }

    /// <summary>The deck's regime for one camera: the tiles' own world-fixed altitude in every
    /// regime, wearing the dimmed underside below <paramref name="bandCentre"/> and the undimmed
    /// top at or above it. Pure, so two cameras either side get independently correct answers.
    /// ⚠ Do not carry the deck above the camera as a ceiling, and do not gate the ambient cloud
    /// populations on altitude here. Both were tried and superseded (docs/org/weather.md).</summary>
    public static (float DeckY, bool DeckDimmed) DeckRegime(float cameraY, float bandCentre, float authoredY)
        => (authoredY, cameraY < bandCentre);

    /// <summary>The trailing zone number of a <c>zone1</c>/<c>zone2</c>/<c>zone3</c> name, or null
    /// for anything else, the <c>--sky-zone</c> STATE OVERRIDE. An explicit
    /// <c>--sky-zone=zoneN</c> forces the <see cref="CSVM.Mech3.ZoneGate"/> to state N as well as
    /// pinning the fog: the flag exists so an inspection pose reproduces, and a pose whose fog
    /// said <c>zone2</c> while its CONTENT was culled for state 1 would not be that. Public and
    /// static because it is the rule, not a helper.</summary>
    public static int? ZoneNumberOf(string zoneName)
    {
        if (zoneName.Length == 0)
            return null;
        int n = zoneName[^1] - '0';
        return n >= 1 && n <= ZoneGate.MaxZoneId ? n : null;
    }

    /// <summary>The enhanced-mode Godot energies for one zone's authored SUNLIGHT: the sun's
    /// <c>LightEnergy</c> and the Environment's <c>AmbientLightEnergy</c>. Pure, so the mapping is
    /// pinnable without a live scene, and so a viewport holding its own copy of the sun can
    /// resolve the same numbers.</summary>
    public static (float Sun, float Ambient) EnhancedEnergies(WeatherState.ZoneWeather fog)
        => EnhancedEnergies(fog, ZoneLighting.Default);

    /// <summary>The enhanced energies under a zone tune: its multipliers in place of the default
    /// conversion factors, over the night-capped authored pair. Pure.</summary>
    public static (float Sun, float Ambient) EnhancedEnergies(WeatherState.ZoneWeather fog, ZoneLighting tune)
        => EnhancedEnergies(fog, tune, IsNightZone(fog));

    /// <summary>One zone's light for the interior floor: the Rec. 709 luminance of the colour ambient
    /// alone, in linear light. The panel sits under the airframe facing aft, so the sun barely reaches
    /// it. The colour arrives in sRGB, as Godot is handed it, and is linearised before its energy
    /// scales it. Pure.</summary>
    public static float ZoneLight(Color ambient, float ambientEnergy)
    {
        var light = ambient.SrgbToLinear() * ambientEnergy;
        return (0.2126f * light.R) + (0.7152f * light.G) + (0.0722f * light.B);
    }

    /// <summary>The linear grey ambient the interior adds on its albedo (<c>SceneBuilder.InteriorLiftParam</c>)
    /// so its zone's ambient reaches <see cref="InteriorLightFloor"/>: max(floor - <see cref="ZoneLight"/>, 0).
    /// Zero where the ambient already does. Pure.</summary>
    public static Vector3 InteriorLift(Color ambient, float ambientEnergy)
    {
        float lift = MathF.Max(InteriorLightFloor - ZoneLight(ambient, ambientEnergy), 0f);
        return new Vector3(lift, lift, lift);
    }

    /// <summary>The enhanced sun's <c>LightSpecular</c> for one zone: the strength of its direct
    /// highlight on glossy surfaces, the water's glint above all. Lower at night, where the moon's
    /// glint otherwise stands out against a dark sea. Reflections of the scenery are the water
    /// material's own and do not read it.</summary>
    public static float EnhancedSunSpecular(WeatherState.ZoneWeather fog) =>
        IsNightZone(fog) ? NightSunSpecular : DaySunSpecular;

    /// <summary>The faithful path's Godot energies for one zone's authored SUNLIGHT. Each scalar
    /// scales its own day-level energy and is capped there, so a dim zone darkens what the scene
    /// lights shade while a bright one keeps the day level. The in-flight aircraft does not read
    /// them; it draws <see cref="SunVertexLight"/>. Pure, so the mapping is pinnable without a
    /// live scene.</summary>
    public static (float Sun, float Ambient) FaithfulEnergies(WeatherState.ZoneWeather fog)
        => (FaithfulSunEnergy * MathF.Min(fog.SunDiffuse / WeatherState.DefaultDiffuse, 1f),
            FaithfulAmbientEnergy * MathF.Min(fog.SunAmbient / WeatherState.DefaultAmbient, 1f));

    /// <summary>The original's per-vertex sun term for one zone as its two colour triples, the
    /// ambient half and the half that <c>max(N·L, 0)</c> scales: the drawn diffuse is the authored
    /// vertex colour times <c>Ambient + Diffuse × max(N·L, 0)</c>, clamped at white. With
    /// <c>SUNLIGHT_BICOLORED</c> clear both halves carry the diffuse colour and the authored
    /// ambient colour is never read; set, each half carries its own (docs/org/vertexLighting.md).
    /// Pure, so the rule is pinnable without a live scene.</summary>
    public static (Vector3 Ambient, Vector3 Diffuse) SunVertexLight(WeatherState.ZoneWeather fog)
        => (Scaled(fog.SunAmbient, fog.SunBicolored ? fog.SunColorAmbient : fog.SunColorDiffuse),
            Scaled(fog.SunDiffuse, fog.SunColorDiffuse));

    /// <summary>The ambient scalar the Danger Zone photograph lights its pilot's aircraft with, off
    /// the zone's <c>SUNLIGHT_AMBIENT</c>: <c>ambient × 1.5 + 0.1</c> rounded to a byte, clamped to
    /// 0..255 and read back as a 1/255 fraction, which caps it at 1 (docs/formats/campaign-screens.md,
    /// "The fill light"). Double arithmetic, as the original's 53-bit x87 evaluates it. Pure.</summary>
    public static float PhotographFillAmbient(float ambient)
    {
        double level = ((((double)ambient * 1.5) + 0.1f) * 255.0) + 0.5;
        int stored = level >= 255.0 ? 255 : level <= 0.0 ? 0 : (int)level;
        return stored * 0.003921569f;
    }

    /// <summary>The photograph's ambient half as a colour triple: <see cref="PhotographFillAmbient"/>
    /// in place of the zone's ambient scalar, on the colour <see cref="SunVertexLight"/> gives that
    /// half. The diffuse half is the zone's own. Pure.</summary>
    public static Vector3 PhotographFill(WeatherState.ZoneWeather fog)
        => Scaled(PhotographFillAmbient(fog.SunAmbient), fog.SunBicolored ? fog.SunColorAmbient : fog.SunColorDiffuse);

    /// <summary>Whether a zone is under a night sky: its authored <c>FOG_COLOR</c> is dark, or under
    /// Enhanced its world is a moonlit mission (<see cref="LightingTable.Night"/>). It is what caps
    /// the enhanced energies and aims the light at the moon. Public so the rule can be pinned and a
    /// log line can say which side of it a zone fell on. A biome's own sky decides by its time alone, so its night
    /// holds with the volumetric clouds on. <see cref="NightOff"/> lights only a chapter's night as day.</summary>
    public static bool IsNightZone(WeatherState.ZoneWeather fog) => fog.Night ?? (!NightOff && IsNightSky(fog));

    /// <summary>The light's Euler rotation whose +Z is <paramref name="dir"/>, the inverse of the
    /// authored euler-to-direction mapping (docs/org/weather.md).</summary>
    public static Vector3 OrientationToward(Vector3 dir)
        => new(-Mathf.Asin(Mathf.Clamp(dir.Y, -1f, 1f)), Mathf.Atan2(dir.X, dir.Z), 0f);

    /// <summary>The rotation aiming the light from <paramref name="dome"/>'s centre at its <c>sun</c>
    /// billboard, or at its <c>moon</c> under a <paramref name="night"/> sky. Null where the dome draws
    /// neither. The lens flare anchors to the same node.</summary>
    public static Vector3? SkyAnchorOrientation(Node3D dome, bool night)
    {
        if (SkyCard(dome, WorldBuilder.SunCardMeta) is { } sun)
            return OrientationToward(sun.Normalized());
        if (night && SkyCard(dome, WorldBuilder.MoonCardMeta) is { } moon)
            return OrientationToward(moon.Normalized());
        return null;
    }

    /// <summary>The fog range as written. Enhanced mode pushes the authored pair out by
    /// <c>EnhancedFogRangeScale</c>, so shadowed ground is not already grey. The pushed far reaches at
    /// least <paramref name="farFloor"/> metres (<see cref="ZoneLighting.FogFar"/>). Pure and identity in
    /// original mode. A night <paramref name="zone"/> keeps its authored range in both modes: a pushed
    /// range leaves lit walls standing far out over ground already gone dark. A view with no zone
    /// takes the push.</summary>
    public static Vector2 FogRangeFor(Vector2 authored, WeatherState.ZoneWeather? zone, float farFloor = 0f)
    {
        if (!GraphicsMode.Enhanced || (zone is { } night && IsNightZone(night)))
            return authored;
        var pushed = authored * EnhancedFogRangeScale;
        return new Vector2(pushed.X, Mathf.Max(pushed.Y, farFloor));
    }

    /// <summary>One zone's own authored fog range, as <see cref="FogRangeFor(Vector2, WeatherState.ZoneWeather?, float)"/>
    /// writes it with no floor.</summary>
    public static Vector2 FogRangeFor(WeatherState.ZoneWeather zone)
        => FogRangeFor(new Vector2(zone.FogNear, zone.FogFar), zone);

    /// <summary>The Enhanced fog push as a plain scalar, identity in original mode. The fog itself
    /// skips it in a night zone. The clutter reach (<c>EnhancedLook.ClutterFadeScaleSq</c>) still
    /// takes it in every zone.</summary>
    public static float EnhancedFogScale() => GraphicsMode.Enhanced ? EnhancedFogRangeScale : 1f;

    /// <summary>One view's fog a fraction <paramref name="t"/> of the way to another's: the colour,
    /// altitude and world light linearly, the range in reciprocal metres. A linear range would hold
    /// the nearer fog off until the last metres of the approach. Pure.</summary>
    public static FogWritten BlendFog(FogWritten from, FogWritten to, float t)
    {
        // The 1 m floor only guards the division against a range authored at 0 m.
        static float Reciprocal(float a, float b, float t) =>
            1f / Mathf.Lerp(1f / MathF.Max(a, 1f), 1f / MathF.Max(b, 1f), t);
        return new FogWritten(
            from.ColorLinear.Lerp(to.ColorLinear, t),
            new Vector2(Reciprocal(from.Range.X, to.Range.X, t), Reciprocal(from.Range.Y, to.Range.Y, t)),
            from.Altitude.Lerp(to.Altitude, t),
            Mathf.Lerp(from.WorldLight, to.WorldLight, t));
    }

    /// <summary>Registers <see cref="VolumeFogDataParam"/> and <see cref="VolumeFogCountParam"/>,
    /// once per process before any material reads them. The defaults, no texture and count 0, draw
    /// nothing.</summary>
    public static void RegisterGlobals()
    {
        RenderingServer.GlobalShaderParameterAdd(DustParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(DustClearParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(VolumeFogDataParam,
            RenderingServer.GlobalShaderParameterType.Sampler2D, default);
        RenderingServer.GlobalShaderParameterAdd(VolumeFogCountParam,
            RenderingServer.GlobalShaderParameterType.Int, 0);
        RenderingServer.GlobalShaderParameterAdd(SkyTintParam, RenderingServer.GlobalShaderParameterType.Vec3, Vector3.One);
        RenderingServer.GlobalShaderParameterAdd(CloudTintParam, RenderingServer.GlobalShaderParameterType.Vec3, Vector3.One);
        RenderingServer.GlobalShaderParameterAdd(GiAmbientFillParam, RenderingServer.GlobalShaderParameterType.Vec3, Vector3.Zero);
        RenderingServer.GlobalShaderParameterAdd(GiSelfLitParam, RenderingServer.GlobalShaderParameterType.Float, 0f);
        RenderingServer.GlobalShaderParameterAdd(VegetationLightParam, RenderingServer.GlobalShaderParameterType.Vec3, Vector3.One);
        RenderingServer.GlobalShaderParameterAdd(VegetationSunParam, RenderingServer.GlobalShaderParameterType.Vec2, new Vector2(1f, 0f));
        RenderingServer.GlobalShaderParameterAdd(FlashParam, RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
    }

    /// <summary>What the unshaded Enhanced vegetation multiplies in under one zone. It is the linear light a level surface
    /// takes from the scene sun and ambient at the world light's mean incidence. It is scaled by
    /// <see cref="VegetationLightGain"/> and the tune's <see cref="ZoneLighting.VegetationLight"/>, and clamped to one per channel.
    /// A white day light clamps to one, so a dim zone darkens it with no step at the night key. A day light authored in
    /// colour keeps that cast. A night zone keeps its capped light under <see cref="NightOff"/>, whose day energies would
    /// clamp it to one over cloud-shadowed ground.</summary>
    public static Vector3 VegetationLightOf(WeatherState.ZoneWeather fog, ZoneLighting tune)
    {
        (float sunEnergy, float ambientEnergy) = EnhancedEnergies(fog, tune, IsNightSky(fog));
        var sun = (fog.SunColorDiffuse * new Color(tune.SunR, tune.SunG, tune.SunB)).SrgbToLinear();
        var ambient = (fog.SunColorAmbient * new Color(tune.AmbientR, tune.AmbientG, tune.AmbientB)).SrgbToLinear();
        float level = sunEnergy * WeatherState.SunIncidence;
        float Channel(float a, float s) => Math.Clamp(VegetationLightGain * tune.VegetationLight * ((a * ambientEnergy) + (s * level)), 0f, 1f);
        return new Vector3(Channel(ambient.R, sun.R), Channel(ambient.G, sun.G), Channel(ambient.B, sun.B));
    }

    /// <summary>The Enhanced vegetation's (ambient, diffuse) pair: the tune's energies and tints as <see cref="ZoneLight"/>
    /// luminances, the split the lit ground takes. The authored pair ignored the tune, so shaded trees kept their glow.
    /// Under SDFGI the ambient is the fill (<see cref="ZoneLighting.AmbientFloor"/>). Only the ratio shows. Pure.</summary>
    public static Vector2 VegetationSunOf(WeatherState.ZoneWeather fog, ZoneLighting tune, bool giLive)
    {
        (float sunEnergy, float ambientEnergy) = EnhancedEnergies(fog, tune, IsNightSky(fog));
        float ambient = ZoneLight(fog.SunColorAmbient * new Color(tune.AmbientR, tune.AmbientG, tune.AmbientB), ambientEnergy);
        float sun = ZoneLight(fog.SunColorDiffuse * new Color(tune.SunR, tune.SunG, tune.SunB), sunEnergy);
        return new Vector2(ambient * (giLive ? tune.AmbientFloor : 1f), sun);
    }

    /// <summary>A tint as the shaders multiply it in: linear, and exactly white for an untinted
    /// <paramref name="r"/>, <paramref name="g"/>, <paramref name="b"/>, so an untuned frame is unchanged.</summary>
    public static Vector3 LinearTint(float r, float g, float b)
    {
        if (r == 1f && g == 1f && b == 1f)
            return Vector3.One;
        var linear = new Color(r, g, b).SrgbToLinear();
        return new Vector3(linear.R, linear.G, linear.B);
    }

    /// <summary>The RGBA float texels of <see cref="VolumeFogDataParam"/>, <paramref name="width"/>
    /// to a row. Row 0 is the volume zone's linear fog colour, then its range and altitude. Row
    /// v + 1 is volume v's outward face planes as (normal, D), padded with (0, 0, 0,
    /// <see cref="VolumeUnboundD"/>). Pure.</summary>
    public static float[] VolumeFogData(FogWritten zone, IReadOnlyList<FogVolumeBox> volumes, out int width)
    {
        // Row 0's two texels set the floor.
        width = 2;
        foreach (var volume in volumes)
            width = Math.Max(width, volume.Faces.Count);
        var data = new float[width * (volumes.Count + 1) * 4];
        for (int at = (width * 4) + 3; at < data.Length; at += 4)
            data[at] = VolumeUnboundD;
        data[0] = zone.ColorLinear.X;
        data[1] = zone.ColorLinear.Y;
        data[2] = zone.ColorLinear.Z;
        data[4] = zone.Range.X;
        data[5] = zone.Range.Y;
        data[6] = zone.Altitude.X;
        data[7] = zone.Altitude.Y;
        for (int v = 0; v < volumes.Count; v++)
        {
            for (int i = 0; i < volumes[v].Faces.Count; i++)
            {
                var face = volumes[v].Faces[i];
                int at = (((v + 1) * width) + i) * 4;
                data[at] = face.Normal.X;
                data[at + 1] = face.Normal.Y;
                data[at + 2] = face.Normal.Z;
                data[at + 3] = face.D;
            }
        }
        return data;
    }

    /// <summary>Paints one Environment's sky a single flat colour, the stand-in for the mission's horizon
    /// dome under Enhanced, and for a biome's transparent dome under Original. Godot draws a reflection off a <c>Sky</c> resource only, so the
    /// colour goes in as a panorama. A background colour alone leaves the specular with no radiance
    /// at all. Public because <c>Launcher</c> builds the Environment.
    /// ⚠ Float format and an explicit linear value: an 8-bit texture's sRGB decode is the
    /// renderer's choice, and a wrong one shifts every reflection.</summary>
    public static void WriteSkyColor(Godot.Environment env, Color skyColor)
    {
        if (env.Sky?.SkyMaterial is not PanoramaSkyMaterial panorama)
            return;
        var image = Image.CreateEmpty(SkyPanoramaWidth, SkyPanoramaHeight, false, Image.Format.Rgbaf);
        image.Fill(skyColor.SrgbToLinear());
        panorama.Panorama = TextureUpload.Create(image);
    }

    /// <summary>The Post-processing grade on one Environment, the one writer of it: under Enhanced with
    /// <see cref="PostProcessingSetting.Enabled"/>, <paramref name="tune"/>'s grade over the AgX tonemap.
    /// Otherwise the bare AgX contrast under Enhanced, and a fresh Environment's values under Original.
    /// The zone apply writes the tuned grade; <c>EnhancedLook.ApplyGrade</c> calls it for a live toggle.</summary>
    public static void WriteGrade(Godot.Environment env, bool enhanced, ZoneLighting tune)
    {
        var fresh = new Godot.Environment();
        bool grade = enhanced && PostProcessingSetting.Enabled;
        env.TonemapAgxContrast = grade ? tune.GradeAgxContrast : enhanced ? UngradedAgxContrast : fresh.TonemapAgxContrast;
        env.AdjustmentEnabled = grade;
        env.AdjustmentContrast = grade ? tune.GradeContrast : fresh.AdjustmentContrast;
        env.AdjustmentSaturation = grade ? tune.GradeSaturation : fresh.AdjustmentSaturation;
    }

    /// <summary>Publishes <paramref name="sun"/>'s bearing as the <c>csky_sun_dir</c> global, the
    /// unit world direction TOWARD the sun (a Godot light shines down its local -Z, so that is its
    /// +Z). Called at lighting setup and on every zone apply, so a shader reading it never grades
    /// against a bearing the light no longer has. Public because <c>Launcher</c> builds the
    /// light.</summary>
    public static void WriteSunDirection(DirectionalLight3D sun)
    {
        var basis = sun.IsInsideTree() ? sun.GlobalBasis : sun.Basis;
        RenderingServer.GlobalShaderParameterSet("csky_sun_dir", basis.Z.Normalized());
    }

    /// <summary>Registers a second (sun, env) pair, a cockpit overlay's cloned copies, so every
    /// future zone change reaches it too, not only the zone live when it was built. Both lighting
    /// arms mirror the LEVELS and COLOURS they resolve. <paramref name="env"/> may be null (a suite
    /// rig with no Environment). Excluded: the shadow max distance, a clone's camera having its own
    /// far plane, and the bearing, which <c>CockpitOverlay.Sync</c> takes off the world sun every
    /// frame in the pass's own basis.</summary>
    public void RegisterExtraLighting(DirectionalLight3D sun, Godot.Environment? env)
        => _extraLighting.Add((sun, env));

    /// <summary>Drops a pair <see cref="RegisterExtraLighting"/> took, before its pass is freed, so
    /// a later zone change writes no freed light.</summary>
    public void UnregisterExtraLighting(DirectionalLight3D sun)
        => _extraLighting.RemoveAll(e => ReferenceEquals(e.Sun, sun));

    /// <summary>The tune <paramref name="zone"/> lights with under Enhanced, the lab's edit before the file's.
    /// The file's takes the <c>clouds</c> and <c>gi</c> layers the two options' words stand on for.</summary>
    public ZoneLighting LightingFor(string zone)
    {
        if (_labLighting.TryGetValue(zone, out var edit))
            return edit;
        if (!_tuned.TryGetValue(zone, out var tune))
        {
            var layers = LightingTable.ActiveLayers(VolumetricCloudsSetting.Enabled, GlobalIlluminationSetting.Enabled);
            _tuned[zone] = tune = Lighting.For(_spec.World.SkyChapter, _weatherMission ?? _spec.World.SkyMission, zone, layers);
        }
        return tune;
    }

    /// <summary>The file read again after a lab Save. The lab's live tunes still win over it.</summary>
    public void ReloadLighting(LightingTable table)
    {
        _lighting = table;
        _tuned.Clear();
    }

    /// <summary>The lighting lab's live tune for one zone, or null to fall back to the file's. The zone
    /// is lit again at once, the cockpit and spyglass suns with it.</summary>
    public void SetLighting(string zone, ZoneLighting? tune)
    {
        if (tune == null)
            _labLighting.Remove(zone);
        else
            _labLighting[zone] = tune.Clamped();
        _tuned.Clear();
        ReapplyZone();
    }

    /// <summary>The lab's night switch: every zone marked moonlit or cleared, and lit again at once, its
    /// bearing, energies, fog range and cloud shadows with it.</summary>
    public void SetMoonlit(bool moonlit)
    {
        if (_weather == null || moonlit == Moonlit)
            return;
        Moonlit = moonlit;
        _weather.SetMoonlit(moonlit);
        // The views hold copies of the zone records, and ZoneNameOf matches them by value.
        if (_appliedZone is { } applied)
            _appliedZone = applied with { Moonlit = moonlit };
        foreach (var view in _views.Values.Append(_baseFog))
        {
            if (view.Zone is { } zone)
            {
                view.Zone = zone with { Moonlit = moonlit };
                view.Sun = ZoneSun(view.Zone.Value);
            }
        }
        _tuned.Clear();
        ReapplyZone();
        Log.Info("world", $"weather: {_spec.World.Chapter}/{_spec.World.Mission} {(moonlit ? "lit as a moonlit mission" : "lit as authored, not moonlit")} by the lighting lab");
    }

    /// <summary>Holds every view in <paramref name="zone"/>'s weather and light whatever its camera
    /// state, or with null hands the views back to their camera-state edges. The lighting lab's zone
    /// pick; ⚠ Tick skips the edges while a zone is held, so no camera edge writes over it.</summary>
    public void ForceZone(string? zone)
    {
        if (_weather == null)
            return;
        _forcedZone = zone == null ? null : _weather.ResolveZone(zone);
        WeatherState.ZoneWeather? lit;
        if (_forcedZone != null)
        {
            var fog = _weather.Zone(_forcedZone);
            ViewOf(_primary);
            foreach (var view in _views.Values)
            {
                view.Zone = fog;
                view.Over = null;
                view.Fog = ZoneFog(fog);
                view.Sun = ZoneSun(fog);
            }
            lit = fog;
        }
        else
        {
            // Fresh views start on the build's zone with untriggered edges, so each view's next Tick takes its camera's.
            _views.Clear();
            lit = _baseFog.Zone;
        }
        if (lit is { } applied)
            ApplyZone(applied);
        WriteGlobals(FogOf(_primary), FogField.All);
        Log.Info("world", $"weather: zone {(_forcedZone != null ? $"held at '{_forcedZone}' by the lighting lab" : "handed back to the camera states")}");
    }

    /// <summary>A live graphics-mode switch: write the current zone again, since both the fog range
    /// and which lighting arm drives the sun and ambient depend on the mode. A rig with no zone
    /// written yet has nothing to redo.</summary>
    public void ReapplyZone()
    {
        // An option's live toggle ends here, and its word moves which layers the file's tune takes.
        _tuned.Clear();
        if (_appliedZone is { } fog)
            ApplyZone(fog);
        WriteDust();
        Resolve(_baseFog);
        foreach (var view in _views.Values)
            Resolve(view);
        PublishVolumeFog();
        var primary = PrimaryView();
        if (primary.Zone != null)
            WriteGlobals(FogOf(_primary), FogField.All);
        else if (primary.Over is { } over)
            WriteGlobals(FogOf(_primary), FieldsOf(over));
    }

    /// <summary>Loads the mission's weather.json and resolves the rendered zone. Then it builds the
    /// per-rig domes via <paramref name="buildDomes"/> (needs the resolved zone) and applies
    /// fog + whiteout + precipitation, in that order. ⚠ Do not reorder: each step depends on the
    /// zone the previous one resolved. <paramref name="weatherMission"/> names the folder of
    /// <paramref name="missionZrdr"/> when it is not the spec's mission.</summary>
    public void Build(ZrdrSet missionZrdr, IReadOnlyList<PlayerRig> rigs,
        IReadOnlyList<HorizonZone> horizonZones, Action<string> buildDomes, string? weatherMission = null)
    {
        _weatherMission = weatherMission;
        LoadWeather(missionZrdr, horizonZones);
        buildDomes(_activeZone);
        if (rigs.Count > 0)
            _domes = rigs[0].HorizonDomes;
        SetupWeather(rigs);
        _zoneWritten = true;
        if (_pendingFogState is { } pending)
        {
            _pendingFogState = null;
            ApplyFogState(pending);
        }
    }

    /// <summary>An animation's <c>FOG_STATE</c>: writes only the fields the event carries onto every
    /// view's fog. Each view's next camera-state edge writes its zone back over them, the original's
    /// own last-writer order (both go through one fog record, decoded in docs/org/weather.md).
    /// Before <see cref="Build"/> the event is held and applied after the zone. <c>--no-fog</c>
    /// keeps the range out of reach, as it does for the zone. The flown weather kind's factors apply to it
    /// (<see cref="WeatherState.Overlay.Over"/>).</summary>
    public void ApplyFogState(AnimRuntime.FogStateChange fog)
    {
        if (!_zoneWritten)
        {
            _pendingFogState = fog;
            return;
        }
        // A weather kind lays on the event's fog what it laid on the zone's, or the event would wipe it mid-flight.
        if (_weather != null)
            fog = _weather.Overlaid.Over(fog);
        // The event is the world's, so every view takes it; each view's own next edge writes its
        // zone back over it.
        _baseFog.Over = fog;
        _baseFog.Fog = WithFogState(_baseFog.Fog, fog, _baseFog.Zone);
        foreach (var view in _views.Values)
        {
            view.Over = fog;
            view.Fog = WithFogState(view.Fog, fog, view.Zone);
        }
        WriteGlobals(FogOf(_primary), FieldsOf(fog));
        Log.Info("world", $"weather: FOG_STATE '{fog.Name}' over zone '{_activeZone}': {(fog.Color is { } c ? Log.Format($"fog {c.R:0.00} gray, ") : "")}{(fog.Range is { } r ? Log.Format($"range {r.X:0}–{r.Y:0} m, ") : "")}{(fog.Altitude is { } a ? Log.Format($"altitude {a.X:0}–{a.Y:0} m") : "")}{(_spec.Look.NoFog ? " (--no-fog: range untouched)" : "")}");
    }

    /// <summary>The deck geometry's original AABB centre, so <see cref="Tick"/> can re-anchor it
    /// under each player every frame. Set separately from <see cref="Build"/> because the cloud
    /// deck is world geometry (<c>GameSession</c>'s <c>cloudDeck</c>), not weather state, and is
    /// built whenever a chapter world loads, not only when this rig itself gets built.</summary>
    public void SetDeckCenter(Vector3 center) => _deckCenter = center;

    /// <summary>The deck tiles' undimmed twin meshes
    /// (<c>WorldBuilder.CloudDeckUndimmedMeshes</c>), which is what lets <see cref="Tick"/> take
    /// the deck's SUNLIGHT dimming off above the cloud band (<c>DeckDimmed</c>). Set from
    /// the same place as <see cref="SetDeckCenter"/>, for the same reason, the deck is world
    /// geometry built with the chapter, not weather state. An empty map (a chapter with no deck,
    /// or a world built before this existed) simply leaves the deck as built.</summary>
    public void SetDeckUndimmedMeshes(IReadOnlyDictionary<Rid, ArrayMesh> undimmed)
    {
        _deckUndimmedMeshes = undimmed;
        _deckLighting.Clear();
        _loggedDeckLighting = false;
    }

    /// <summary>The chapter's fog-volume census and parsed <c>fogvol.zrd</c>. Set separately from
    /// <see cref="Build"/> for the same reason as <see cref="SetDeckCenter"/>: this is
    /// chapter/world data, not mission weather. Feeds <see cref="Tick"/>'s per-camera
    /// <see cref="WeatherState.CameraWeatherState"/> call and the in-volume
    /// <see cref="FogVolumeWhiteout"/>. Never called keeps every camera at state 1/2 and every
    /// frame's volume whiteout at 0.</summary>
    public void SetFogVolumes(IReadOnlyList<FogVolumeBox> volumes, FogVolumeSpec? spec)
    {
        _fogVolumes = volumes;
        _fogWhiteout = FogVolumeWhiteout.From(spec, volumes);
    }

    /// <summary>The cloud deck's own gamez <c>zone_id</c> (<c>WorldBuilder.CloudDeckZoneId</c>),
    /// the one piece of the zone gate that cannot ride a visual layer, because the deck is a
    /// per-rig camera-anchored copy. Set from the same place as <see cref="SetDeckCenter"/>, for
    /// the same reason: the deck is world geometry built with the chapter, not mission weather.
    /// Never called leaves the deck at −1, i.e. drawn at every state.</summary>
    public void SetDeckZoneId(int zoneId) => _deckZoneId = zoneId;

    /// <summary>The drawn objects the per-object zone gate moves between layers each frame: the
    /// session's aircraft and zeppelins, with whatever effect meshes hang under them. A delegate
    /// rather than a list because the roster changes all flight long. Never called leaves the gate
    /// idle, which is what a suite building a bare rig gets.</summary>
    public void SetGatedObjects(Func<IReadOnlyList<Node3D>> objects) => _gatedObjects = objects;

    /// <summary>Where a rig's spyglass picture stands this frame, or null while it is idle. The
    /// picture renders the shared world from away from its pane's camera, so it needs a fog-table
    /// entry of its own carrying its pane's fog. A delegate because the picture belongs to the
    /// HUD, built after this rig.</summary>
    public void SetSpyglassEyes(Func<PlayerRig, Vector3?> eye) => _spyglassEye = eye;

    /// <summary>The fog one rig's view wears (<see cref="FogGlobals"/>'s shape), by
    /// <see cref="PlayerRig.Index"/>: its own camera state's zone and any <c>FOG_STATE</c> since.
    /// Under Enhanced it blends toward a fog volume's zone as the camera nears the volume
    /// (<see cref="BlendFog"/>). A rig no Tick has seen yet reports the build's.</summary>
    public FogWritten FogOf(int rigIndex) => _views.TryGetValue(rigIndex, out var view) ? view.Approach ?? view.Fog : _baseFog.Fog;

    /// <summary>The vertex light one rig's view wears, by <see cref="PlayerRig.Index"/>: its own
    /// camera state's zone, as <see cref="FogOf"/>. The faithful aircraft and the lit cloud cards
    /// read it; the scene sun stays the first rig's.</summary>
    public SunWritten SunOf(int rigIndex) => _views.TryGetValue(rigIndex, out var view) ? view.Sun : _baseFog.Sun;

    /// <summary>The deck tiles' own authored altitude (<c>WorldBuilder.CloudDeckAltitude</c>),
    /// read off the built data. Set from the same place as <see cref="SetDeckCenter"/>, for the
    /// same reason: the deck is world geometry built with the chapter, not mission weather.
    /// <see cref="Tick"/> places the deck HERE rather than at
    /// <see cref="WeatherState.CloudBandCentre"/>, the two differ by 87 m in C1. Never called
    /// leaves the deck at 0, unread where <c>rig.Deck</c> is null.</summary>
    public void SetDeckAltitude(float altitude) => _deckAltitude = altitude;

    /// <summary>Everything decided per camera, once per rig: re-centers the skydome, fades the
    /// cloud-band whiteout, places the cloud deck in its regime, and applies the
    /// <see cref="CSVM.Mech3.ZoneGate"/> cull mask for that camera's weather state, plus
    /// <c>Node3D.Visible</c> on this rig's own deck and dome copies. Every camera in the session
    /// comes through here, including the freecam/probe camera, so a scripted shot obeys the same
    /// rules the player does.</summary>
    public void Tick(IReadOnlyList<PlayerRig> rigs)
    {
        // The flicker's rate input: null only outside a running session (GameClock.Current unset),
        // which freezes the flicker rather than pacing it off a wall clock, nothing calls Tick
        // there anyway.
        float frameDt = GameClock.Current?.FrameDt ?? 0f;

        // Stepped once per frame, ahead of the rig loop and everything that reads it, the
        // original has one wind for the world, and stepping it per rig would double a
        // splitscreen session's gust rate.
        _wind.Step(frameDt);
        _ambience.SetWind(_wind.Velocity);

        // shortcut: one field serves every pane, so a splitscreen's grit lies for player 1's eye; a field per
        // pane when splitscreen flies a sandstorm.
        if (rigs.Count > 0)
            _grit?.Follow(rigs[0].SkyAnchor, frameDt);

        // Every pane's camera pose, from the session's viewer set rather than rigs[0]: the
        // puffer distance fade is a per-pane draw rule, so a trail near player 2 must draw in
        // player 2's pane regardless of what player 1 points at.
        _ambience.SetViewers(_viewers);

        // Each drawn object's own zone, resolved once for the whole session rather than per rig.
        // The verdict is the object's altitude against the band, which no camera takes part in.
        // Opened by --no-fog, since a band that hides nothing must not keep hiding aeroplanes.
        _objectGate.Tick(_gatedObjects?.Invoke() ?? _noObjects, _weather, _fogWhiteout.Armed,
            _fogVolumes, _spec.Look.NoZoneCull || _spec.Look.NoFog);
        // The particles' and rounds' half of the same gate, opened by the same flags. Each point
        // is judged against the band's midpoint alone, never the fog volumes (ZoneGate.PointZone).
        _ambience.SetBandMidpoint(!_spec.Look.NoZoneCull && !_spec.Look.NoFog && _weather is { HasCloudBand: true } banded
            ? banded.CloudBandCentre
            : null);

        foreach (var rig in rigs)
        {
            // The camera, or under a headset the tracked head, which is where the eyes are.
            var camPos = rig.SkyAnchor;

            // The binary's per-frame camera weather state (1/2/3), published on the rig; the fog
            // edge trigger below the loop consumes it. Logged only on a change, at debug
            // verbosity, since a flight spends whole minutes in one state.
            if (_weather != null && !HoldZone)
            {
                int state = _weather.CameraWeatherState(camPos, _fogWhiteout.Armed, _fogVolumes);
                if (state != rig.CameraWeatherState)
                {
                    Log.Debug("world",
                        $"camera weather state: player {rig.Index} {rig.CameraWeatherState} -> {state}");
                    rig.CameraWeatherState = state;
                }
            }

            // Keeps the skydome a zero-parallax backdrop, like the original, so the moon stays
            // at its authored elevation instead of sliding into the horizon band as the plane
            // climbs. One-frame lag against the flight camera is invisible at range.
            if (rig.Horizon != null)
                rig.Horizon.Position = camPos;

            // One overlay, two sources: the CLOUD_COVER band's altitude whiteout, and, where
            // the chapter arms fog_zone, the fvol volumes' own curtain. See docs/org/weather.md
            // "Precedence: 3 beats 2".
            if (rig.Whiteout != null && _weather != null)
            {
                // The colour is re-read per frame, not set once at build: where the authored pair
                // differs it lerps across the band with the camera (CLOUD_COVER, weather.md).
                var c = _weather.WhiteoutColor(camPos.Y) ?? WhiteoutFallbackColor;
                // --no-fog covers the whiteout too: flying into the cloud band would otherwise
                // still white the pane out, which reads as "fog is not actually off". It covers
                // the volume curtain for the same reason.
                float band = _spec.Look.NoFog || HoldZone ? 0f : _weather.WhiteoutAmount(camPos.Y);
                // The decompiled in-cloud flicker, applied only while the band opacity sits
                // strictly inside (0,1), the binary's own guard. See docs/org/weather.md.
                if (band > 0f && band < 1f)
                    band = ApplyBandFlicker(rig.Index, band, frameDt);
                float volume = _spec.Look.NoFog || HoldZone ? 0f : _fogWhiteout.Density(camPos);
                if (volume > 0f)
                {
                    // Union of band and volume (a + b - a·b, the binary's own combiner), the
                    // curtain composited over the band as the nearer air. The two never coexist
                    // in shipped data (docs/org/weather.md), so this union is unmeasured today.
                    var volumeColor = _fogWhiteout.Color ?? _weather.CloudTopColor ?? WhiteoutFallbackColor;
                    float bandShare = band * (1f - volume);
                    float union = volume + bandShare;
                    c = volumeColor.Lerp(c, bandShare / union);
                    c.A = union;
                }
                else
                {
                    // The band alone, by construction, which is what keeps the seven disarmed
                    // chapters (and C5 away from its strips) on the plain band path.
                    c.A = band;
                }
                LogVolumeWhiteout(rig.Index, volume);
                // The cloud tint, so a darkened deck is not entered through a bright curtain; untuned and Original multiply by one.
                var tune = ActiveTune;
                rig.Whiteout.Color = new Color(c.R * tune.CloudR, c.G * tune.CloudG, c.B * tune.CloudB, c.A);
            }

            // The deck sits at its own authored altitude, X/Z-following the camera only, never
            // pinned to the band centre (docs/org/weather.md "The band-centre deck pin,
            // SUPERSEDED"), and docs/formats/fogvol.md has the fvol slab clearance.
            if (rig.Deck != null && _weather is { HasCloudBand: true } weather)
            {
                (float deckY, bool deckDimmed) = DeckRegime(camPos.Y, weather.CloudBandCentre, _deckAltitude);
                rig.Deck.Position = new Vector3(
                    camPos.X - _deckCenter.X,
                    deckY - _deckCenter.Y,
                    camPos.Z - _deckCenter.Z);
                // Logged only on a change, so the probe's log names the exact Y this rig's deck
                // copy renders at, the authored 960/1050, at every altitude. A SECOND line here
                // means the deck moved, and something is wrong.
                ulong deckId = rig.Deck.GetInstanceId();
                if (!_lastLoggedDeckY.TryGetValue(deckId, out float lastY) || !Mathf.IsEqualApprox(lastY, deckY))
                {
                    _lastLoggedDeckY[deckId] = deckY;
                    string regime = deckDimmed ? "below band, dimmed underside" : "at/above band, undimmed top";
                    Log.Debug("world",
                        $"deck: player {rig.Index} camera y={camPos.Y:0.0} -> deck y={deckY:0.0} ({regime})");
                }
                // Below the band centre the camera sees the overcast's dimmed underside, above it
                // the undimmed top, masked by the same opaque whiteout core the crossing sits in
                // (docs/org/weather.md "The cloud deck's two regimes").
                SetDeckDimmed(rig.Deck, deckDimmed);
            }

            // The original's zone_id visibility gate, applied per camera because splitscreen
            // panes can sit in different states at once. Cull mask for shared world content,
            // Visible for the deck/dome's own per-rig copies (docs/org/weather.md).
            int gate = _forcedZone != null ? ZoneNumberOf(_forcedZone) ?? rig.CameraWeatherState
                : _spec.Look.SkyZoneExplicit ? ZoneNumberOf(_spec.Look.SkyZone) ?? rig.CameraWeatherState
                : rig.CameraWeatherState;
            rig.Camera.CullMask = _spec.Look.NoZoneCull ? ZoneGate.OpenCullMask(rig.Camera.CullMask)
                : HoldZone ? ZoneGate.HeldCullMask(rig.Camera.CullMask, gate)
                : ZoneGate.CullMask(rig.Camera.CullMask, gate);
            if (rig.Deck != null)
                rig.Deck.Visible = !HideDeck && (_spec.Look.NoZoneCull || ZoneGate.Draws(_deckZoneId, gate));
            // One dome per horizon zone, showing only at its own state; a chapter with a single
            // built dome keeps it at every state rather than render no sky at all
            // (docs/org/weather.md).
            bool gateDomes = !_spec.Look.NoZoneCull && rig.HorizonDomes.Count > 1;
            // Held under the volumetric clouds, the sky is the upper band zone's dome. The slab stands in
            // for the overcast, and its rifts open onto that sky. The cull mask draws both band zones.
            int domeGate = HoldZone && gateDomes ? ZoneGate.HeldDomeZone(rig.HorizonDomes.Select(d => d.ZoneId), gate) : gate;
            foreach (var dome in rig.HorizonDomes)
                dome.Node.Visible = !gateDomes || ZoneGate.Draws(dome.ZoneId, domeGate);
        }

        if (rigs.Count > 0)
        {
            bool primaryMoved = rigs[0].Index != _primary;
            _primary = rigs[0].Index;
            if (_weather != null && _forcedZone == null)
            {
                foreach (var rig in rigs)
                {
                    ApplyZoneEdge(rig, _weather);
                    ApplyVolumeApproach(rig, _weather);
                }
            }
            if (primaryMoved && PrimaryView().Zone is { } zone)
            {
                // The light follows the fog onto the new first rig's zone, the pairing ApplyZone needs.
                if (zone != _appliedZone)
                    ApplyZone(zone);
                WriteGlobals(FogOf(_primary), FogField.All);
            }
        }
        TickDustLight(rigs);
        PublishViews(rigs);
        TickSkyLight(rigs, frameDt);
    }

    // The resolved energies said out loud beside the world light, so a zone log says which
    // lighting the flight got and which authored pair produced it. Both modes print, since the
    // faithful arm moves per zone too.
    private static string LightSuffix(WeatherState.ZoneWeather fog, ZoneLighting tune)
    {
        if (!GraphicsMode.Enhanced)
        {
            (float sun, float ambient) = FaithfulEnergies(fog);
            return Log.Format($"; scene sun energy {sun:0.00} (diffuse {fog.SunDiffuse:0.##}), ")
                   + Log.Format($"ambient energy {ambient:0.00} (ambient {fog.SunAmbient:0.##})");
        }

        (float sunEnergy, float ambientEnergy) = EnhancedEnergies(fog, tune);
        return Log.Format($"; enhanced sun energy {sunEnergy:0.00} (diffuse {fog.SunDiffuse:0.##}), ")
               + Log.Format($"ambient energy {ambientEnergy:0.00} (ambient {fog.SunAmbient:0.##}), ")
               + Log.Format($"shadows to {FogRangeFor(fog).X * tune.ShadowDistance * ShadowDistanceSetting.EnhancedScale():0} m")
               + (IsNightZone(fog) ? "; night zone, energies capped" : string.Empty)
               + Log.Format($"; vegetation light {VegetationLightOf(fog, tune)}")
               + (tune != ZoneLighting.Default ? $"; lighting tune {tune.Describe()}" : string.Empty);
    }

    // Where the dome draws a sky card, from its own origin (WorldBuilder.MarkSkyCards); null for none,
    // or one standing at the origin.
    private static Vector3? SkyCard(Node3D dome, StringName meta)
    {
        if (!dome.HasMeta(meta))
            return null;
        var at = dome.GetMeta(meta).AsVector3();
        return at.LengthSquared() < 1f ? null : at;
    }

    // "zone2 0 meshes, zone1 3 meshes", the evidence the pick was made on, not just its result.
    private static List<string> HorizonZoneCounts(IReadOnlyList<HorizonZone> horizonZones)
    {
        var counts = new List<string>();
        foreach (var z in horizonZones)
            counts.Add($"{z.Name} {z.MeshedNodes} meshes");
        return counts;
    }

    // The energy/colour half of ApplyEnhancedLighting, shared by the session sun/env and every
    // registered clone, so the two can never drift onto different formulas.
    private static void ApplyEnhancedSunAndEnv(DirectionalLight3D sun, Godot.Environment? env,
        float sunEnergy, float sunSpecular, Color sunColor, float ambientEnergy, Color ambientColor, Color skyColor)
    {
        sun.LightEnergy = sunEnergy;
        sun.LightSpecular = sunSpecular;
        sun.LightColor = sunColor;
        if (env == null)
            return;
        // The zone's own FOG_COLOR, which is the colour its horizon dome fades into and measures
        // within a few units of that dome as drawn (docs/org/weather.md). Glossy water reflects
        // this rather than a placeholder gradient, so a night zone mirrors its own sky.
        WriteSkyColor(env, skyColor);
        env.ReflectedLightSource = Godot.Environment.ReflectionSource.Bg;
        WriteColorAmbient(env, ambientColor, ambientEnergy);
    }

    // One Environment's ambient as a colour and an energy, the write both lighting arms share.
    // ⚠ The source is written on every apply and never left on AmbientSource.Sky: Godot then takes
    // the fill off the sky cubemap scaled by the background energy, which is a daylight procedural
    // gradient at night as well as by day, and ignores both values passed here.
    private static void WriteColorAmbient(Godot.Environment? env, Color ambientColor, float ambientEnergy)
    {
        if (env == null)
            return;
        env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
        env.AmbientLightColor = ambientColor;
        env.AmbientLightEnergy = ambientEnergy;
    }

    // The two GI emission globals, zero unless SDFGI stands, so every other path draws as it did.
    // ⚠ SDFGI replaces the Environment's ambient inside its cascades rather than adding to it, so the
    // floor reaches the screen only through this fill.
    private static Vector3 WriteGiGlobals(ZoneLighting tune, Color ambientColor, float ambientEnergy)
    {
        bool live = Effects.GlobalIllumination.SkyLightLive;
        var linear = ambientColor.SrgbToLinear();
        var fill = new Vector3(linear.R, linear.G, linear.B) * (live ? ambientEnergy * tune.AmbientFloor : 0f);
        RenderingServer.GlobalShaderParameterSet(GiAmbientFillParam, fill);
        RenderingServer.GlobalShaderParameterSet(GiSelfLitParam, live ? tune.SelfLitEmission : 0f);
        return fill;
    }

    // The night test without NightOff: what the zone authors, whatever the volumetric clouds hold. A biome's
    // own sky is night by its time alone (WeatherState.SetNight).
    private static bool IsNightSky(WeatherState.ZoneWeather fog)
        => fog.Night ?? ((fog.Moonlit && GraphicsMode.Enhanced)
           || ((0.2126f * fog.FogColor.R) + (0.7152f * fog.FogColor.G) + (0.0722f * fog.FogColor.B) < NightFogLuminance));

    private static (float Sun, float Ambient) EnhancedEnergies(WeatherState.ZoneWeather fog, ZoneLighting tune, bool night)
    {
        float diffuse = night ? MathF.Min(fog.SunDiffuse, NightDiffuseCap) : fog.SunDiffuse;
        float ambient = night ? MathF.Min(fog.SunAmbient, NightAmbientCap) : fog.SunAmbient;
        return (diffuse * tune.SunEnergy, ambient * tune.AmbientEnergy);
    }

    // One authored SUNLIGHT scalar against its own colour, the triple the original's light class
    // holds and the ground shadow's colour reads.
    private static Vector3 Scaled(float intensity, Color colour) =>
        new(colour.R * intensity, colour.G * intensity, colour.B * intensity);

    // A tune's sky tint over a FOG_COLOR, alpha kept.
    private static Color SkyTinted(Color fogColor, ZoneLighting tune) =>
        fogColor * new Color(tune.SkyR, tune.SkyG, tune.SkyB);

    // The primary view's fog into the plain globals, the fields named. Every view's fog also
    // reaches the shaders through FogViewTable whenever the views disagree.
    // ⚠ GlobalShaderParameterSet, never Add: Add runs once per process in Launcher._Ready, so a
    // second Add on an in-process relaunch of a foggy mission crashes.
    private static void WriteGlobals(FogWritten fog, FogField fields)
    {
        if ((fields & FogField.Color) != 0)
            RenderingServer.GlobalShaderParameterSet("csky_fog_color", fog.ColorLinear);
        if ((fields & FogField.Range) != 0)
            RenderingServer.GlobalShaderParameterSet("csky_fog_range", fog.Range);
        if ((fields & FogField.Altitude) != 0)
            RenderingServer.GlobalShaderParameterSet("csky_fog_alt", fog.Altitude);
        if ((fields & FogField.WorldLight) != 0)
            RenderingServer.GlobalShaderParameterSet("csky_world_light", fog.WorldLight);
    }

    // One rig's camera zone, re-applied only at its state edge, never per frame, since the deck rim
    // annulus reads the same fog. The fog and vertex light are the rig's own. The scene sun and
    // ambient are one set for the world, moved by the first rig's edge alone (docs/org/weather.md).
    private void ApplyZoneEdge(PlayerRig rig, WeatherState weather)
    {
        var view = ViewOf(rig.Index);
        if (view.Trigger.Next(rig.CameraWeatherState, weather) is not { } change)
            return;
        bool primary = rig.Index == _primary;
        if (change.FellBack && primary)
            // Once per state, not per crossing: a mission with no authored ZONE<n> keeps the
            // file's first zone rather than rendering fullbright/no-fog. The one line
            // explaining a state change that moves nothing on screen.
            Log.Info("world", $"weather: {_spec.World.Chapter}/{_spec.World.Mission} authors no 'zone{change.State}' (zones: {string.Join("/", weather.ZoneNames)}), camera state {change.State} keeps fog zone '{change.Zone}'");
        if (!change.Applied)
            return;
        var fog = weather.Zone(change.Zone);
        view.Zone = fog;
        view.DustClimbed = 0f;
        view.Over = null;
        view.Fog = ZoneFog(fog);
        view.Sun = ZoneSun(fog);
        if (!primary)
        {
            Log.Info("world", $"weather: player {rig.Index + 1} camera state {change.State} -> fog zone '{change.Zone}', fog {fog.FogNear:0}-{fog.FogFar:0} m, altitude {fog.FogLow:0}-{fog.FogHigh:0} m, world light {fog.WorldLight:0.00}, vertex light {fog.SunAmbient:0.##}/{fog.SunDiffuse:0.##} at {Mathf.RadToDeg(LightOrientation(fog).X):0.#}° pitch; the scene sun stays player {_primary + 1}'s");
            return;
        }
        ApplyZone(fog);
        WriteGlobals(FogOf(rig.Index), FogField.All);
        Log.Info("world", $"weather: camera state {change.State} -> fog zone '{change.Zone}', fog {fog.FogNear:0}-{fog.FogFar:0} m, altitude {fog.FogLow:0}-{fog.FogHigh:0} m, world light {fog.WorldLight:0.00}, sun {Mathf.RadToDeg(_sun.Rotation.X):0.#}°/{Mathf.RadToDeg(_sun.Rotation.Y):0.#}°{AimedSuffix(fog)} (dome built for '{_activeZone}'){LightSuffix(fog, Tuning(fog))}");
    }

    // Enhanced only: outside an armed fog volume a view's fog runs toward the volume zone's own. The
    // ramp spans VolumeApproachMetres from the nearest volume. Flying in is then no step from
    // a lit street to the grey bank. The original switches at the wall, as ApplyZoneEdge does.
    private void ApplyVolumeApproach(PlayerRig rig, WeatherState weather)
    {
        var view = ViewOf(rig.Index);
        FogWritten? approach = null;
        float t = 0f;
        var insideZone = weather.ZoneForState(InVolumeCameraState);
        var inside = weather.Zone(insideZone);
        if (GraphicsMode.Enhanced && _fogWhiteout.Armed && !_spec.Look.SkyZoneExplicit
            && rig.CameraWeatherState != InVolumeCameraState
            && !insideZone.Equals(view.Trigger.Zone, StringComparison.OrdinalIgnoreCase))
        {
            foreach (var volume in _fogVolumes)
                t = MathF.Max(t, FogVolumeWhiteout.VolumeDensity(volume, rig.SkyAnchor, VolumeApproachMetres, 0f));
            if (t > 0f)
                approach = BlendFog(view.Fog, ZoneFog(inside), t);
        }
        ShowVolumeDome(rig, view, t);
        if (approach == view.Approach)
            return;
        view.Approach = approach;
        if (rig.Index == _primary)
            WriteGlobals(FogOf(rig.Index), FogField.All);
    }

    // The volumes seen from outside (csky_fog_volume.gdshaderinc): the volume zone's fog and every
    // armed volume's planes. Published when the chapter arms them and no sky zone is forced; count 0
    // leaves it off. Also builds the volumes' body, shown under Enhanced alone.
    private void PublishVolumeFog()
    {
        bool on = _weather != null && _fogWhiteout.Armed && !_spec.Look.SkyZoneExplicit && _fogVolumes.Count > 0;
        RenderingServer.GlobalShaderParameterSet(VolumeFogCountParam, on ? _fogVolumes.Count : 0);
        if (!on)
            return;
        var fog = ZoneFog(_weather!.Zone(_weather.ZoneForState(InVolumeCameraState)));
        float[] data = VolumeFogData(fog, _fogVolumes, out int width);
        if (width > VolumeMaxFaces)
            Log.Error("world", $"fog volume body: a volume carries {width} face planes, the shader reads {VolumeMaxFaces}");
        _volumeFogTexture = TextureUpload.Create(width, _fogVolumes.Count + 1, Image.Format.Rgbaf,
            MemoryMarshal.AsBytes(data.AsSpan()).ToArray());
        RenderingServer.GlobalShaderParameterSet(VolumeFogDataParam, _volumeFogTexture);
        if (_volumeBody == null)
        {
            _volumeBody = VolumeBody();
            _worldRoot.AddChild(_volumeBody);
        }
        _volumeBody.Visible = GraphicsMode.Enhanced;
    }

    // One box per volume around its bounds, carrying its texture row in UV.x. The shader fogs each
    // pixel over the view ray's stretch inside the volume's own shape, up to the scene depth. So the
    // blocks, the undrawn street and the ground and sky behind grey together. On the outside state's
    // zone layer, so a camera inside a volume, which wears the zone's own fog, never draws it. A
    // spyglass picture takes its pane's layers, so an eye across a wall from its pane disagrees.
    private MeshInstance3D VolumeBody()
    {
        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        (Vector3 N, Vector3 U, Vector3 V)[] faces =
        {
            (Vector3.Right, Vector3.Up, Vector3.Back), (Vector3.Left, Vector3.Back, Vector3.Up),
            (Vector3.Up, Vector3.Back, Vector3.Right), (Vector3.Down, Vector3.Right, Vector3.Back),
            (Vector3.Back, Vector3.Right, Vector3.Up), (Vector3.Forward, Vector3.Up, Vector3.Right),
        };
        for (int v = 0; v < _fogVolumes.Count; v++)
        {
            var box = _fogVolumes[v].Box.Grow(VolumeBodyMargin);
            var centre = box.GetCenter();
            var half = box.Size / 2f;
            foreach (var (n, u, w) in faces)
            {
                // Clockwise seen from outside, Godot's front face, so cull_front keeps the far side.
                Vector3 Corner(float a, float b) => centre + (n * half) + (u * half * a) + (w * half * b);
                foreach (var (a, b) in new[] { (-1f, -1f), (1f, 1f), (1f, -1f), (-1f, -1f), (-1f, 1f), (1f, 1f) })
                {
                    vertices.Add(Corner(a, b));
                    uvs.Add(new Vector2(v + 1, 0f));
                }
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        ShaderCensus.Note(VolumeBodyShader);
        mesh.SurfaceSetMaterial(0, new ShaderMaterial
        {
            Shader = new Shader { Code = VolumeBodyShader },
            RenderPriority = VolumeBodyPriority,
        });
        return new MeshInstance3D
        {
            Name = "FogVolumeBody",
            Mesh = mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Layers = ZoneGate.LayerFor(OutsideCameraState),
        };
    }

    // The approach's other half. The volume zone's grey dome shows only from inside, so a greying
    // city would stand over the black night dome until the wall. While a view approaches, its rig also
    // shows that dome, veiled in the outside fog colour by the weight still to go. It reads black far
    // out and its own grey at the wall, and hides the night dome's stars and moon on the way.
    private void ShowVolumeDome(PlayerRig rig, ViewFog view, float t)
    {
        if (t > 0f)
        {
            foreach (var dome in rig.HorizonDomes)
            {
                if (ZoneGate.Draws(dome.ZoneId, InVolumeCameraState))
                    dome.Node.Visible = true;
            }
        }
        if (t == view.VeilWeight)
            return;
        view.VeilWeight = t;
        var outside = view.Fog.ColorLinear;
        var veil = new Color(outside.X, outside.Y, outside.Z, t > 0f ? 1f - t : 0f);
        foreach (var dome in rig.HorizonDomes)
        {
            if (dome.ZoneId == InVolumeCameraState)
                Veil(dome.Node);
        }

        void Veil(Node node)
        {
            if (node is GeometryInstance3D geometry)
                geometry.SetInstanceShaderParameter(SceneBuilder.TintParam, veil);
            foreach (var child in node.GetChildren())
                Veil(child);
        }
    }

    // A sandstorm's dust layer into its two globals. One is the layer, for every fogged surface and the dome. The other is
    // the sky's own fog colour, for the sky over it. Zero with no dust layer and under --no-fog.
    private void WriteDust()
    {
        var (dust, clear) = (Vector4.Zero, Vector4.Zero);
        if (_weather?.DustLayer is var (bottom, top, sight) && !_spec.Look.NoFog)
        {
            // 3 over the sight distance, as the valley mist's: 95 % of the light is gone where a pilot loses sight.
            dust = new Vector4(top, MathF.Max(top - bottom, 1f), 3f / sight, 0f);
            var zone = _weather.Zone(_activeZone);
            var own = SkyTinted(zone.ClearFog ?? zone.FogColor, Tuning(zone)).SrgbToLinear();
            clear = new Vector4(own.R, own.G, own.B, 1f);
        }
        RenderingServer.GlobalShaderParameterSet(DustParam, dust);
        RenderingServer.GlobalShaderParameterSet(DustClearParam, clear);
    }

    // A sandstorm dims and warms the light inside its dust layer alone. Each view's zone runs to the sky's own light as
    // its eye climbs out through the layer's thinning top (WeatherState.Climbed). A sky with no dust layer writes nothing.
    // shortcut: one scene sun per session, so the first eye's height lights every pane.
    // Upgrade with a light per pane.
    private void TickDustLight(IReadOnlyList<PlayerRig> rigs)
    {
        if (_weather?.DustLayer is not var (bottom, top, _) || _forcedZone != null || rigs.Count == 0)
            return;
        SunThroughDust = _weather.SunThroughDust(rigs[0].SkyAnchor.Y, -_weather.Zone(_activeZone).SunOrientation.X);
        foreach (var rig in rigs)
        {
            var view = ViewOf(rig.Index);
            float climbed = MathF.Round(Mathf.SmoothStep(bottom, top, rig.SkyAnchor.Y) * DustLightSteps) / DustLightSteps;
            if (climbed == view.DustClimbed)
                continue;
            view.DustClimbed = climbed;
            var zone = _weather.Climbed(view.Trigger.Zone, climbed);
            view.Zone = zone;
            view.Sun = ZoneSun(zone);
            if (rig.Index != _primary)
                continue;
            ApplyZone(zone);
            WriteGlobals(FogOf(_primary), FogField.WorldLight);
        }
    }

    // The light that moves frame by frame over the primary view's zone. The fog colour lifts to the sky's own as the eye
    // climbs out through a weather kind's deck (WeatherState.DeckClimb). A lightning flash lifts the fog colour, the
    // ground's light and, through csky_flash, the clouds and a biome's dome. A sky with neither writes nothing.
    // shortcut: the plain globals only, so panes in disagreeing zones (FogViewTable) take neither.
    // Upgrade when a chapter overlay needs them.
    private void TickSkyLight(IReadOnlyList<PlayerRig> rigs, float frameDt)
    {
        if (_weather == null || rigs.Count == 0 || _appliedZone is not { } applied)
            return;
        var eye = rigs[0].SkyAnchor;
        if (_lightning?.Step(frameDt, ReduceFlashingSetting.Active) is { } flash)
        {
            float height = _weather.DeckClimb is var (floor, _) ? floor + FlashOverFloorM : eye.Y + FlashOverEyeM;
            var at = new Vector3(eye.X + (MathF.Sin(flash.Bearing) * flash.Distance), height, eye.Z + (MathF.Cos(flash.Bearing) * flash.Distance));
            Log.Debug("world", $"lightning: flash at {flash.Time:0.00} s, strength {flash.Strength:0.00}, {flash.Distance:0} m off at {Mathf.RadToDeg(flash.Bearing):0} deg, {flash.Duration:0.00} s long");
            _struck.Add((flash, at, HangBolt(flash, at)));
            Flashed?.Invoke(flash);
        }

        float glow = _lightning?.Intensity ?? 0f, near = 0f, sum = 0f;
        var middle = Vector3.Zero;
        for (int i = _struck.Count - 1; i >= 0; i--)
        {
            var (shown, at, bolt) = _struck[i];
            if (_lightning?.LightOf(shown) is not { } shine)
            {
                bolt?.Free();
                _struck.RemoveAt(i);
                continue;
            }
            if (bolt != null)
                LightningBolt.Light(bolt, shine, MathF.Exp(-(_lightning.Time - shown.Time) / BoltForkSeconds));
            float reach = shown.Distance / SceneBuilder.FlashHalfM;
            near = MathF.Max(near, shine / (1f + (reach * reach)));
            middle += at * shine;
            sum += shine;
        }
        // One glow for flashes that overlap, at the middle of their light, so it slides from one to the next.
        if (sum > 0f)
            _flashAt = middle / sum;
        var view = PrimaryView();
        float climbed = view is { Zone.ClearFog: not null, Over: null or { Color: null } } && _weather.DeckClimb is var (bottom, top)
            ? Mathf.SmoothStep(bottom, top, eye.Y) : 0f;
        bool lit = glow > 0f || climbed > 0f;
        if (!lit && LitFogColor == null)
            return;

        var fog = FogOf(_primary);
        var colour = fog.ColorLinear;
        if (climbed > 0f && view.Zone is { ClearFog: { } clearFog } zone)
        {
            var clear = SkyTinted(clearFog, Tuning(zone)).SrgbToLinear();
            colour = colour.Lerp(new Vector3(clear.R, clear.G, clear.B), climbed);
        }
        var light = FlashColour * near;
        var luminance = new Vector3(0.2126f, 0.7152f, 0.0722f);
        float unlit = colour.Dot(luminance);
        // A night zone's fog stays under the shaders' night cut through a flash, or its night shading would flicker off.
        // Its gain is the one that takes a full flash to the ceiling, so the fog still rises and falls with the light.
        float room = MathF.Max(SceneBuilder.NightFlashFogCeiling - unlit, 0f) / FlashColour.Dot(luminance);
        // The clear air over the deck takes a fifth of the lift the air under it does.
        colour += light * ((unlit < ShaderNightFogLuminance ? MathF.Min(SceneBuilder.FlashFogGain, room) : SceneBuilder.FlashFogGain) * (1f - (SceneBuilder.FlashOverDeckLoss * climbed)));
        // The frame after the last lit one writes the zone's own values back, once.
        LitFogColor = lit ? colour : null;
        WriteGlobals(fog with
        {
            ColorLinear = colour,
            WorldLight = GraphicsMode.Enhanced ? fog.WorldLight : MathF.Min(fog.WorldLight + (light.Y * FlashWorldLightGain), MathF.Max(fog.WorldLight, 1f)),
        }, FogField.Color | FogField.WorldLight);
        // The flash's own globals move only through a flash and on the frame that puts them back.
        if (glow == 0f && !_flashLit)
            return;
        _flashLit = glow > 0f;
        RenderingServer.GlobalShaderParameterSet(FlashParam, new Vector4(_flashAt.X, _flashAt.Y, _flashAt.Z, glow));
        if (GraphicsMode.Enhanced)
        {
            // The lit world adds the fill as emission times its albedo, and the unshaded vegetation multiplies its light in.
            RenderingServer.GlobalShaderParameterSet(GiAmbientFillParam, _giFill + (light * FlashGroundGain));
            RenderingServer.GlobalShaderParameterSet(VegetationLightParam, VegetationLight + (light * FlashGroundGain));
            return;
        }
        // The faithful aircraft and lit cloud cards take the ambient half of the vertex light.
        var sun = ZoneSun(applied);
        RenderingServer.GlobalShaderParameterSet("csky_sun_light", sun.Light + new Vector2(light.Y * FlashWorldLightGain, 0f));
        RenderingServer.GlobalShaderParameterSet("csky_sun_ambient_rgb", sun.AmbientRgb + (light * FlashWorldLightGain));
    }

    // Hangs the flash's bolt from where it stands in the cloud (`at`) down to the surface under it. A flash past
    // the bolt's sight through the primary view's fog draws none, a null, and stays sheet lightning in the cloud.
    private MeshInstance3D? HangBolt(Lightning.Flash flash, Vector3 at)
    {
        float sight = FogOf(_primary).Range.Y * LightningBolt.SightScale;
        if (flash.Distance >= sight)
        {
            Log.Debug("world", $"lightning: no bolt, the flash stands past the {sight:0} m a bolt shows through this fog");
            return null;
        }
        // shortcut: height 0 with neither a ground hook nor a collider under the flash, as over a chapter in --freecam.
        // Upgrade when such a view matters; the terrain's depth already cuts a bolt that runs under it.
        float ground = 0f;
        if (GroundAt is { } hook)
        {
            ground = hook(at.X, at.Z);
        }
        else if (_worldRoot.IsInsideTree())
        {
            var ray = PhysicsRayQueryParameters3D.Create(at, at + (Vector3.Down * BoltGroundRayM), CollisionLayers.World);
            using var hit = _worldRoot.GetWorld3D().DirectSpaceState.IntersectRay(ray);
            if (hit.Count > 0)
                ground = ((Vector3)hit["position"]).Y;
        }
        if (at.Y - ground < BoltLeastDropM)
            return null;
        var channels = Lightning.Bolt(flash, at.Y - ground);
        var bolt = LightningBolt.Build(channels, at, _weather!.DeckClimb);
        _worldRoot.AddChild(bolt, forceReadableName: true);
        Log.Debug("world", $"lightning: bolt from {at.Y:0} m down to {ground:0} m, {channels.Count - 1} forks");
        return bolt;
    }

    // Hands the shaders' table every view drawing the world this frame, with its rig's fog and
    // vertex light. A view is a pane camera or a live spyglass picture.
    private void PublishViews(IReadOnlyList<PlayerRig> rigs)
    {
        _tableViews.Clear();
        foreach (var rig in rigs)
        {
            var fog = FogOf(rig.Index);
            var sun = SunOf(rig.Index);
            var camera = rig.Camera;
            _tableViews.Add(new FogViewTable.View(camera.IsInsideTree() ? camera.GlobalPosition : camera.Position, fog, sun));
            if (_spyglassEye?.Invoke(rig) is { } eye)
                _tableViews.Add(new FogViewTable.View(eye, fog, sun));
        }
        FogViewTable.Publish(_tableViews);
    }

    // Says out loud that one rig's in-volume whiteout engaged, and how hard, the
    // evidence a probe reads, since a curtain that never fires and one that fires at 0.02 look
    // the same in a night frame. Only the 0 ↔ non-0 crossings and moves of 0.05 or
    // more are logged, so a pass through a street strip costs a handful of lines rather than one
    // per frame. Silent for every disarmed chapter, which never reaches a non-zero density.
    private void LogVolumeWhiteout(int rigIndex, float density)
    {
        if (!_fogWhiteout.Armed)
        {
            return;
        }
        bool known = _lastLoggedVolumeWhiteout.TryGetValue(rigIndex, out float last);
        if (known && (density > 0f) == (last > 0f) && Mathf.Abs(density - last) < 0.05f)
        {
            return;
        }
        if (!known && density <= 0f)
        {
            return;   // the resting state; the census line at build already says the rig is armed
        }
        _lastLoggedVolumeWhiteout[rigIndex] = density;
        Log.Debug("world", $"fvol whiteout: player {rigIndex} density {density:0.000}");
    }

    // This rig's flicker off the band's raw `WhiteoutAmount`, seeded from the
    // same Rng.Clouds stream every `--det` run re-derives identically,
    // created lazily so the first call for a rig is that rig's own frame 0 (the identity
    // guarantee lives in BandFlicker.Apply, not here).
    private float ApplyBandFlicker(int rigIndex, float op, float frameDt)
    {
        if (!_bandFlicker.TryGetValue(rigIndex, out var flicker))
        {
            // A per-instance System.Random off Rng.Clouds, not the shared Godot RNG stream: the
            // drift re-randomizes repeatedly over the instance's lifetime, and keeping it off a
            // native Godot object is what lets BandFlickerTests exercise it outside the engine.
            _bandFlicker[rigIndex] = flicker = new BandFlicker(Rng.NewSystemRandom(Rng.Clouds));
        }
        return flicker.Apply(op, frameDt);
    }

    // Puts one rig's deck copy into its regime's lit variant: the dimmed mesh each tile was
    // built with, or its undimmed twin. A per-instance mesh assignment, never a shared-material
    // change, so two splitscreen panes on opposite sides of the band can hold different variants
    // at once. The two meshes differ only in which shader the surface picked
    // (`SceneBuilder.BuildMesh`'s `lit`), so the swap moves no pixel but the brightness it exists
    // to change. Written only on a change.
    private void SetDeckDimmed(Node3D deck, bool dimmed)
    {
        ulong id = deck.GetInstanceId();
        if (!_deckLighting.TryGetValue(id, out var lighting))
        {
            _deckLighting[id] = lighting = CollectDeckTiles(deck);
        }
        if (lighting.Dimmed == dimmed)
        {
            return;
        }
        lighting.Dimmed = dimmed;
        foreach (var tile in lighting.Tiles)
        {
            tile.Instance.Mesh = dimmed ? tile.Dimmed : tile.Undimmed;
        }
    }

    // Resolves one deck copy's tiles to swap, once: every MeshInstance3D
    // under it whose mesh has a recorded undimmed twin. Deferred to the first
    // Tick rather than done at build because the splitscreen copies are made
    // after the world is built, and a copy's instances are its own nodes (they share the
    // resources, which is exactly what makes the RID lookup find them).
    private DeckLighting CollectDeckTiles(Node3D deck)
    {
        // As built: WorldBuilder gives every deck tile `forceLit: true`, the below-band variant, so
        // a deck that never ticks keeps the dimmed underside.
        var lighting = new DeckLighting { Dimmed = true };
        int instances = 0;
        Collect(deck);
        if (!_loggedDeckLighting)
        {
            _loggedDeckLighting = true;
            // Said out loud once per session: "0 of 144" is what a broken lookup looks like, and
            // it would otherwise be indistinguishable from a deck that is simply never above the
            // band.
            Log.Info("world", $"deck lighting: {lighting.Tiles.Count} of {instances} deck tile(s) carry an undimmed twin, the sheet keeps SUNLIGHT below the cloud band, drops it above");
        }
        if (lighting.Tiles.Count != instances)
        {
            Log.Warn("world", $"deck lighting: {instances - lighting.Tiles.Count} deck tile(s) have no undimmed twin and will stay dimmed above the cloud band");
        }
        return lighting;

        void Collect(Node node)
        {
            // The rim extension under this node is not a deck tile and carries no undimmed twin;
            // skip it by its meta tag so the "N of M" census below counts tiles only.
            if (node is MeshInstance3D mi && !mi.HasMeta(WorldBuilder.DeckExtensionMeta))
            {
                instances++;
                if (mi.Mesh is { } mesh && _deckUndimmedMeshes.TryGetValue(mesh.GetRid(), out var undimmed))
                {
                    lighting.Tiles.Add((mi, mesh, undimmed));
                }
            }
            foreach (var child in node.GetChildren())
            {
                Collect(child);
            }
        }
    }

    // Resolves _activeZone, the zone the fog and skydome both build from, the mission's own
    // zone names first, then, for the default request only, the chapter's horizon geometry
    // (a bare-marker dome yields to a zone that has one). An explicit --sky-zone= is honoured
    // literally, empty dome and all, see docs/cli.md. Called before the domes because C5's
    // zone1+zone3 chapter needs the fallback before the zone2 default renders neither.
    private void LoadWeather(ZrdrSet missionZrdr, IReadOnlyList<HorizonZone> horizonZones)
    {
        _weather = WeatherState.Load(missionZrdr);
        _lighting ??= LightingTable.Load(_spec.World.SkyFile(Mech3.BiomeProfile.LightingFile) ?? LightingTable.DefaultPath);
        _tuned.Clear();
        if (_weatherMission != null)
            Log.Info("world", $"weather: {_spec.World.Chapter}/{_spec.World.Mission} flies {_weatherMission}'s weather.json{(_weather == null ? " (absent)" : "")}, the career contract's roll; the Enhanced tune reads {_spec.World.Chapter}/{_weatherMission}, the night flag {_spec.World.Chapter}/{_spec.World.Mission}");
        Moonlit = _weather != null && _lighting.Night(_spec.World.SkyChapter, _spec.World.SkyMission);
        if (Moonlit)
        {
            _weather!.SetMoonlit(true);
            Log.Info("world", $"weather: {_spec.World.Chapter}/{_spec.World.Mission} is a moonlit mission (night in lighting.json), lit as night under Enhanced");
        }
        if (_spec.World.SkyTime is { } time)
            _weather?.SetNight(time == Mech3.BiomeProfile.SkyTime.Night);
        // The one place a weather kind enters: every reader below and the rig's later zone applies see the overlaid
        // zones and wind. After the night mark, which the overlay never moves.
        if (_weather != null)
        {
            var kind = _spec.World.Weather;
            var dust = _spec.World.GeneratedBiome is { } biome && Mech3.BiomeProfile.Named(biome)?.Sky.DustColour is [var r, var g, var b]
                ? new Color(r / 255f, g / 255f, b / 255f) : (Color?)null;
            _weather.ApplyOverlay(kind, WeatherState.Overlay.Of(kind), dust);
        }
        // Its own stream, opened only under a kind with lightning, so no other sky draws from it.
        _lightning = _weather is { Overlaid.Lightning: > 0f } stormy
            ? new Lightning(stormy.Overlaid.Lightning, Rng.NewSystemRandom(Rng.Lightning)) : null;
        // The bolts' shader compiles at its first draw, so a dark one hangs from the first frame on, behind the load screen.
        if (_lightning != null)
        {
            var dark = LightningBolt.Build([new([Vector3.Zero, Vector3.Down], 0f)], Vector3.Zero, _weather!.DeckClimb);
            dark.Name = "dark_bolt";
            dark.CustomAabb = new Aabb(Vector3.One * -1e5f, Vector3.One * 2e5f);
            _worldRoot.AddChild(dark);
        }
        LitFogColor = null;
        SunThroughDust = null;
        _flashLit = false;
        RenderingServer.GlobalShaderParameterSet(FlashParam, Vector4.Zero);
        // No zone apply follows a world with no weather, so a previous session's tune is put back here.
        if (_weather == null && GraphicsMode.Enhanced)
            ApplySunTune(ZoneLighting.Default);
        // The mission's WIND block, read per mission rather than baked, see docs/org/weather.md
        // for the authored values every weather.zrd shares. A mission with no weather.json gets
        // still air, not someone else's breeze.
        _wind = _weather == null
            ? WorldWind.Still()
            : new WorldWind(_weather.WindStatic, _weather.WindRandomMaxSpeed,
                _weather.WindRandomAccel, _weather.WindRandomAngVel,
                Rng.NewSystemRandom(Rng.Wind));
        if (_weather != null)
            // Said out loud once per session: a puffer that drifts sideways for no visible reason
            // is otherwise indistinguishable from a broken spawn, and this is the one line that
            // names the force doing it.
            Log.Info("world", $"wind: static ({_weather.WindStatic.X:0.##}, {_weather.WindStatic.Y:0.##}, {_weather.WindStatic.Z:0.##}) m/s, gust <= {_weather.WindRandomMaxSpeed:0.##} m/s (step {_weather.WindRandomAccel:0.##} m/s per frame, turning {_weather.WindRandomAngVel:0.##} deg/s), carries every puffer with FRICTION by its WIND_FACTOR");
        string byFile = _weather?.ResolveZone(_spec.Look.SkyZone) ?? _spec.Look.SkyZone;
        _activeZone = _spec.Look.SkyZoneExplicit
            ? byFile
            : _weather?.ResolveZone(_spec.Look.SkyZone, horizonZones)
              ?? WeatherState.PreferPopulatedHorizonZone(byFile, horizonZones);
        if (!_activeZone.Equals(byFile, StringComparison.OrdinalIgnoreCase))
            // The horizon correction. Printed with the counts it was decided on, because this is
            // the one line that says which sky and which fog the flight actually got.
            Log.Info("world", $"weather: {_spec.World.Chapter} builds no horizon geometry under '{byFile}' ({string.Join(", ", HorizonZoneCounts(horizonZones))}), rendering '{_activeZone}' sky and fog");
        // Each view's fog zone follows its own camera's weather state from here, starting at the
        // zone Build just resolved (ViewOf). An explicit --sky-zone disarms the machine entirely,
        // so an inspection pose renders one named zone reproducibly.
        _views.Clear();
        if (_weather == null)
        {
            Log.Warn("world", $"no weather.json for {_spec.World.Chapter}/{_spec.World.Mission}, flying without fog / whiteout");
            return;
        }
        if (!byFile.Equals(_spec.Look.SkyZone, StringComparison.OrdinalIgnoreCase))
            // Not a fault: a chapter that numbers its zones differently resolves here every
            // flight. C5 (zone1/zone3) does so on all 8 missions, and zone1 is the confirmed
            // correct choice there, so this must not read as a missing-data warning.
            Log.Info("world", $"weather: {_spec.World.Chapter}/{_spec.World.Mission} has no '{_spec.Look.SkyZone}' (zones: {string.Join("/", _weather.ZoneNames)}), rendering '{_activeZone}'");
    }

    // Applies the loaded weather: sets the distance-fog global shader parameters for
    // the rendered sky zone (all world + aircraft surfaces pick them up), and builds the
    // full-screen cloud-band whiteout overlay (its opacity is driven each frame from the camera
    // altitude in Tick). No-op if the mission has no weather.json, the fog
    // globals keep their registered no-op range. Call LoadWeather first.
    private void SetupWeather(IReadOnlyList<PlayerRig> rigs)
    {
        PublishVolumeFog();
        WriteDust();
        if (_weather == null)
            return;
        var fog = _weather.Zone(_activeZone);
        ApplyZone(fog);
        _baseFog.Zone = fog;
        _baseFog.Over = null;
        _baseFog.Fog = ZoneFog(fog);
        _baseFog.Sun = ZoneSun(fog);
        WriteGlobals(FogOf(_primary), FogField.All);
        var fogRange = _baseFog.Fog.Range;
        Log.Info("world", $"weather [{_activeZone}]{(_spec.Look.NoFog ? " --no-fog: fog + whiteout OFF, world light unchanged;" : ":")} fog {fog.FogColor.R:0.00} gray {fogRange.X:0}–{fogRange.Y:0} m (authored {fog.FogNear:0}–{fog.FogFar:0}), altitude {fog.FogLow:0}–{fog.FogHigh:0} m; world light {fog.WorldLight:0.00}; sun {Mathf.RadToDeg(_sun.Rotation.X):0.#}° pitch / {Mathf.RadToDeg(_sun.Rotation.Y):0.#}° yaw{AimedSuffix(fog)}; cloud band {_weather.CloudBottom:0}–{_weather.CloudTop:0} m (±{_weather.CloudThickness:0}){LightSuffix(fog, Tuning(fog))}");
        Log.Info("world", $"sky cards: {SkyCardNote(fog)}");
        if (_fogWhiteout.Armed)
        {
            // Said out loud once per session, because "the curtain never fired" and "the chapter
            // never armed it" are the same picture otherwise. Only C5 prints it.
            var wc = _fogWhiteout.Color ?? _weather.CloudTopColor ?? WhiteoutFallbackColor;
            Log.Info("world", $"fvol whiteout: armed, {_fogVolumes.Count} volume(s), approach {_fogWhiteout.FadeDist:0.#} m, interior decay {_fogWhiteout.InteriorFadeDist:0.#} m, colour {wc.ToHtml(false)}{(_fogWhiteout.Color == null ? " (CLOUD_COVER TOP_COLOR default)" : " (authored)")}");
        }
        SetupWhiteoutAndPrecip(rigs);
    }

    // A tune's sky tint over a zone's fog colour. A night zone under dust keeps the hue WeatherState.Dusted gave it.
    // The night tune's tint is the sky's own, and it turns the dust's brown grey.
    private Color FogTinted(WeatherState.ZoneWeather fog, ZoneLighting tune) =>
        _weather is { Overlaid.Dust: true } && fog.ClearFog != null && IsNightZone(fog) ? fog.FogColor : SkyTinted(fog.FogColor, tune);

    // The fog one zone writes for a view, before any FOG_STATE: colour, range, altitude and the
    // SUNLIGHT world dimming. Pure but for the mode and --no-fog, which a live switch re-reads
    // through Resolve.
    private FogWritten ZoneFog(WeatherState.ZoneWeather fog)
    {
        // FOG_COLOR is a DX7-era sRGB framebuffer value; the shader mixes ALBEDO in linear
        // space, so convert here. See docs/org/weather.md for the 176-gray measurement.
        var tune = Tuning(fog);
        var fogLinear = FogTinted(fog, tune).SrgbToLinear();
        // ⚠ Do not scale the authored fog ranges in the FAITHFUL path: VIEWING_RANGE ships
        // FOG_SCALE 1.0 at HIGH in every chapter and no screenshot residual licenses re-opening it
        // (docs/org/weather.md). FogRangeFor is identity there; only enhanced mode pushes them out.
        var fogRange = _spec.Look.NoFog
            ? new Vector2(1e8f, 1e9f)   // out of reach; --no-fog writes the range, not the unused csky_fog_on toggle
            : FogRangeFor(new Vector2(fog.FogNear, fog.FogFar), fog, tune.FogFar);
        // FOG_ALTITUDE: the fog cylinder's vertical extent, full fog below FogLow, fading to
        // none at FogHigh (FRAGMENT altitude, settled in C2 at the controls of the original,
        // see csky_atmosphere.gdshaderinc and docs/org/weather.md).
        var altitude = new Vector2(fog.FogLow, fog.FogHigh);
        // World brightness from the zone's SUNLIGHT, a scalar on the fullbright world/deck/dome,
        // in gamma space like the DX7 baked-lighting chain (docs/org/weather.md). Enhanced mode
        // lights through a real sun instead, so the scalar is 1 there and nothing dims twice.
        float worldLight = GraphicsMode.Enhanced
            ? 1f
            : new Color(fog.WorldLight, fog.WorldLight, fog.WorldLight).SrgbToLinear().R;
        return new FogWritten(new Vector3(fogLinear.R, fogLinear.G, fogLinear.B), fogRange, altitude, worldLight);
    }

    // One FOG_STATE over a view's fog: only the fields the event carries, the record's dirty bits.
    private FogWritten WithFogState(FogWritten fog, AnimRuntime.FogStateChange over, WeatherState.ZoneWeather? zone)
    {
        if (over.Color is { } color)
        {
            var linear = color.SrgbToLinear();
            fog = fog with { ColorLinear = new Vector3(linear.R, linear.G, linear.B) };
        }
        if (over.Range is { } range && !_spec.Look.NoFog)
            // Through the same push the zone's range takes. Otherwise a FOG_STATE edge in enhanced
            // mode would snap the haze back to the authored distance mid-flight.
            fog = fog with { Range = FogRangeFor(range, zone, zone is { } tuned ? Tuning(tuned).FogFar : 0f) };
        if (over.Altitude is { } altitude)
            fog = fog with { Altitude = altitude };
        return fog;
    }

    // The fields one FOG_STATE writes, as WithFogState decides them.
    private FogField FieldsOf(AnimRuntime.FogStateChange over)
        => (over.Color != null ? FogField.Color : 0)
           | (over.Range != null && !_spec.Look.NoFog ? FogField.Range : 0)
           | (over.Altitude != null ? FogField.Altitude : 0);

    // A view's fog again from its zone and the FOG_STATE over it, after a live graphics switch.
    // A view with no zone (no weather.json) keeps what it has under the event.
    private void Resolve(ViewFog view)
    {
        if (view.Zone is { } zone)
            view.Fog = ZoneFog(zone);
        if (view.Over is { } over)
            view.Fog = WithFogState(view.Fog, over, view.Zone);
    }

    // The view the session's light and the plain fog globals follow.
    private ViewFog PrimaryView() => _views.TryGetValue(_primary, out var view) ? view : _baseFog;

    // One rig's view, made from the build's on first sight.
    private ViewFog ViewOf(int rigIndex)
    {
        if (!_views.TryGetValue(rigIndex, out var view))
        {
            view = new ViewFog(new FogStateTrigger(stateDriven: !_spec.Look.SkyZoneExplicit, buildZone: _activeZone))
            {
                Zone = _baseFog.Zone,
                Over = _baseFog.Over,
                Fog = _baseFog.Fog,
                Sun = _baseFog.Sun,
            };
            _views[rigIndex] = view;
        }
        return view;
    }

    // The vertex light one zone gives a view (docs/org/vertexLighting.md). The bearing and the
    // uncollapsed pair serve the lit cloud cards. The coloured triples and the photograph's fill
    // serve the faithful aircraft.
    private SunWritten ZoneSun(WeatherState.ZoneWeather fog)
    {
        (Vector3 ambientRgb, Vector3 diffuseRgb) = SunVertexLight(fog);
        return new SunWritten(SunDirectionFor(LightOrientation(fog)), new Vector2(fog.SunAmbient, fog.SunDiffuse),
            ambientRgb, diffuseRgb, PhotographFill(fog));
    }

    // The direction toward the sun one zone's bearing gives, composed by the session light itself
    // and handed back to the bearing it wore.
    // ⚠ Do not compose it here instead: a view's row must carry the bits the plain global would.
    private Vector3 SunDirectionFor(Vector3 orientation)
    {
        var worn = _sun.Rotation;
        _sun.Rotation = orientation;
        var basis = _sun.IsInsideTree() ? _sun.GlobalBasis : _sun.Basis;
        _sun.Rotation = worn;
        return basis.Z.Normalized();
    }

    // The bearing the light wears under one zone. Original keeps the authored SUNLIGHT_ORIENTATION,
    // which shaded aircraft alone there. Enhanced casts shadow maps and the terrain bake from it. A
    // shadow pointing away from the sky's sun or moon reads wrong, so Enhanced aims at the zone's dome.
    private Vector3 LightOrientation(WeatherState.ZoneWeather fog)
    {
        var aimed = AimedOrientation(fog);
        if (!GraphicsMode.Enhanced || Tuning(fog) is not { TurnsSun: true } tune)
            return aimed;
        return aimed + new Vector3(-Mathf.DegToRad(tune.SunPitch), Mathf.DegToRad(tune.SunYaw), 0f);
    }

    // The bearing before a tune's offset: Original's authored one, or Enhanced's dome-aimed one.
    private Vector3 AimedOrientation(WeatherState.ZoneWeather fog)
    {
        if (!GraphicsMode.Enhanced || _weather == null || _domes.Count == 0)
            return fog.SunOrientation;
        int state = ZoneNumberOf(ZoneNameOf(fog)) ?? 0;
        Node3D? dome = _domes.Count == 1 ? _domes[0].Node : null;
        foreach (var d in _domes)
        {
            if (d.ZoneId == state)
                dome = d.Node;
            else if (dome == null && d.ZoneId <= 0)
                dome = d.Node;
        }
        // While the volumetric clouds hold the zone, a day sky's moon card is the bright spot the shafts must fall from.
        bool moon = IsNightZone(fog) || HoldZone;
        if (dome != null && SkyAnchorOrientation(dome, moon) is { } aimed)
            return aimed;
        if (HoldZone)
        {
            foreach (var d in _domes)
            {
                if (SkyAnchorOrientation(d.Node, moon) is { } any)
                    return any;
            }
        }
        return fog.SunOrientation;
    }

    private string AimedSuffix(WeatherState.ZoneWeather fog)
        => LightOrientation(fog) != fog.SunOrientation ? " (aimed at the dome's sun or moon)" : string.Empty;

    // The evidence the bearing was picked on: the sky cards the first dome draws and where they stand.
    private string SkyCardNote(WeatherState.ZoneWeather fog)
    {
        if (_domes.Count == 0)
            return "no dome";
        var dome = _domes[0].Node;
        return $"{dome.Name}: {Card("sun", WorldBuilder.SunCardMeta)}, {Card("moon", WorldBuilder.MoonCardMeta)}, {(IsNightZone(fog) ? "night" : "day")} zone";

        string Card(string name, StringName meta)
        {
            if (SkyCard(dome, meta) is not { } at)
                return $"no {name}";
            var o = OrientationToward(at.Normalized());
            return Log.Format($"{name} at {Mathf.RadToDeg(o.X):0.#}/{Mathf.RadToDeg(o.Y):0.#}");
        }
    }

    // The half of a zone apply there is one of per session: the scene sun, its bearing, the
    // plain vertex-light globals, the ambient. Called with the primary view's zone only.
    // ⚠ Pair every call with that view's fog write, so the light and the primary fog never drift
    // onto different zones. SetupWeather, ApplyZoneEdge, ReapplyZone and a moved first rig do.
    private void ApplyZone(WeatherState.ZoneWeather fog)
    {
        _appliedZone = fog;
        // Original wears the zone's authored SUNLIGHT_ORIENTATION, no tune, no clamp; Enhanced the
        // dome's sun or moon where the chapter draws one (LightOrientation).
        // ⚠ One scene light for the whole session: a light selects objects, not cameras.
        var orientation = LightOrientation(fog);
        _sun.Rotation = orientation;
        Effects.TerrainShadow.Live?.Publish(orientation);
        Effects.CloudShadow.Live?.FollowZone(IsNightZone(fog));
        // ⚠ Not IsNightZone: a chapter's own night draws its smoke unlit, as the original does.
        Effects.MultiMeshEmitterRenderer.NightLit = fog.Night == true;
        // The plain globals, in both modes. Each view's own copy rides FogViewTable whenever the
        // views disagree. The direction points toward the light.
        WriteSunDirection(_sun);
        var sun = ZoneSun(fog);
        RenderingServer.GlobalShaderParameterSet("csky_sun_light", sun.Light);
        RenderingServer.GlobalShaderParameterSet("csky_sun_ambient_rgb", sun.AmbientRgb);
        RenderingServer.GlobalShaderParameterSet("csky_sun_diffuse_rgb", sun.DiffuseRgb);
        RenderingServer.GlobalShaderParameterSet("csky_sun_fill_rgb", sun.FillRgb);
        // The authored pair itself, published for the ground shadow, which derives its darkness
        // from the light rather than from either mode's energies.
        SunlightRgb = (Scaled(fog.SunDiffuse, fog.SunColorDiffuse),
            Scaled(fog.SunAmbient, fog.SunColorAmbient));
        // Both modes, so a switch to Original puts the untuned 1 back; an untouched strength writes nothing.
        var tune = Tuning(fog);
        if (ShadowStrength != tune.ShadowStrength)
            ShadowStrength = tune.ShadowStrength;
        if (Effects.TerrainShadow.Strength != tune.TerrainShadowStrength)
            Effects.TerrainShadow.Strength = tune.TerrainShadowStrength;
        GodRays = tune.GodRays;
        if (GraphicsMode.Enhanced)
            ApplyEnhancedLighting(fog);
        else
            ApplyFaithfulLighting(fog);
    }

    // Enhanced mode only: the authored SUNLIGHT drives a real sun and the Environment ambient
    // rather than the fullbright dimming scalar. ZoneFog holds that scalar at 1.0 here, so the
    // billboards and clutter that still read it are not dimmed a second time.
    private void ApplyEnhancedLighting(WeatherState.ZoneWeather fog)
    {
        // Shadows end where this zone's haze BEGINS, off the AUTHORED near, so a shadow fades out
        // before the ramp rather than mixing with it (docs/architecture.md). The session sun only:
        // a registered clone owns its own camera-relative distance (RegisterExtraLighting).
        var tune = Tuning(fog);
        if (fog.FogFar > 0f)
        {
            SunShadow.WriteDistance(_sun, FogRangeFor(fog).X * tune.ShadowDistance);
            _sun.DirectionalShadowFadeStart = tune.FadeStart;
        }
        (float sunEnergy, float ambientEnergy) = EnhancedEnergies(fog, tune);
        Effects.GlobalIllumination.Energy = tune.SdfgiEnergy;
        foreach (var gi in _extraLighting.Select(e => e.Env).Prepend(_env))
        {
            if (gi is { SdfgiEnabled: true })
                gi.SdfgiEnergy = tune.SdfgiEnergy;
        }
        float sunSpecular = EnhancedSunSpecular(fog);
        var sunColor = fog.SunColorDiffuse * new Color(tune.SunR, tune.SunG, tune.SunB);
        var ambientColor = fog.SunColorAmbient * new Color(tune.AmbientR, tune.AmbientG, tune.AmbientB);
        var skyColor = FogTinted(fog, tune);
        // The dome takes the sky tint the fog colour does, or a far fogged surface stands out against it.
        SkyTint = LinearTint(tune.SkyR, tune.SkyG, tune.SkyB);
        CloudTint = LinearTint(tune.CloudR, tune.CloudG, tune.CloudB);
        RenderingServer.GlobalShaderParameterSet(SkyTintParam, SkyTint);
        RenderingServer.GlobalShaderParameterSet(CloudTintParam, CloudTint);
        _giFill = WriteGiGlobals(tune, ambientColor, ambientEnergy);
        InteriorLiftWritten = InteriorLift(ambientColor, ambientEnergy);
        RenderingServer.GlobalShaderParameterSet(SceneBuilder.InteriorLiftParam, InteriorLiftWritten);
        VegetationLight = VegetationLightOf(fog, tune);
        RenderingServer.GlobalShaderParameterSet(VegetationLightParam, VegetationLight);
        RenderingServer.GlobalShaderParameterSet(VegetationSunParam, VegetationSunOf(fog, tune, Effects.GlobalIllumination.SkyLightLive));
        ApplyEnhancedSunAndEnv(_sun, _env, sunEnergy, sunSpecular, sunColor, ambientEnergy, ambientColor, skyColor);
        foreach (var (sun, env) in _extraLighting)
            ApplyEnhancedSunAndEnv(sun, env, sunEnergy, sunSpecular, sunColor, ambientEnergy, ambientColor, skyColor);
        ApplySunTune(tune);
    }

    // The tune's shadow and tonemap values, which an untuned zone leaves to EnhancedLook. Written while
    // a tune holds them and once more to put the defaults back. A shadow write re-runs the Shadow
    // Quality apply, whose revision makes the cockpit pass copy the sun again (SunShadow).
    private void ApplySunTune(ZoneLighting tune)
    {
        var d = ZoneLighting.Default;
        bool shadow = tune.ShadowSoftness != d.ShadowSoftness || tune.ShadowBias != d.ShadowBias
            || tune.NormalBias != d.NormalBias || tune.Split1 != d.Split1 || tune.Split2 != d.Split2
            || tune.Split3 != d.Split3 || tune.FadeStart != d.FadeStart;
        if (shadow || _sunTuned)
        {
            _sun.ShadowBias = tune.ShadowBias;
            _sun.ShadowNormalBias = tune.NormalBias;
            SunShadow.WriteSplits(_sun, tune.Split1, tune.Split2, tune.Split3);
            _sun.DirectionalShadowFadeStart = tune.FadeStart;
            ShadowQualitySetting.Softness = tune.ShadowSoftness;
            ShadowQualitySetting.ApplyTo(_sun, ShadowQualitySetting.Sun, true, ShadowQualitySetting.HardShadows);
        }
        _sunTuned = shadow;

        bool tonemap = tune.TunesEnvironment;
        if (tonemap || _tonemapTuned)
        {
            WriteTonemap(_env, tune);
            foreach (var (_, env) in _extraLighting)
                WriteTonemap(env, tune);
        }
        _tonemapTuned = tonemap;

        static void WriteTonemap(Godot.Environment? env, ZoneLighting tune)
        {
            if (env == null)
                return;
            env.TonemapExposure = tune.Exposure;
            env.TonemapAgxWhite = tune.White;
            WriteGrade(env, true, tune);
        }
    }

    // The tune one zone lights with: none under Original, which never reads the file, or with the
    // lab's off switch on.
    private ZoneLighting Tuning(WeatherState.ZoneWeather fog) =>
        !GraphicsMode.Enhanced || _lightingOff || _weather == null ? ZoneLighting.Default : LightingFor(ZoneNameOf(fog));

    // The name of the zone a record is; ponytail: a zone authored like an earlier one reads as that one.
    private string ZoneNameOf(WeatherState.ZoneWeather fog) =>
        _weather?.ZoneNames.FirstOrDefault(z => _weather.Zone(z).Equals(fog)) ?? _activeZone;

    // The faithful path's half of the zone apply: the authored SUNLIGHT pair drives the scene sun
    // and ambient, which reach only the Godot-shaded surfaces. The in-flight aircraft takes the
    // csky_sun_* globals instead, and the fullbright world takes csky_world_light.
    private void ApplyFaithfulLighting(WeatherState.ZoneWeather fog)
    {
        (float sunEnergy, float ambientEnergy) = FaithfulEnergies(fog);
        _giFill = WriteGiGlobals(ZoneLighting.Default, Colors.Black, 0f);
        VegetationLight = Vector3.One;
        RenderingServer.GlobalShaderParameterSet(VegetationLightParam, VegetationLight);
        RenderingServer.GlobalShaderParameterSet(VegetationSunParam, new Vector2(fog.SunAmbient, fog.SunDiffuse));
        _sun.LightEnergy = sunEnergy;
        WriteColorAmbient(_env, fog.SunColorAmbient, ambientEnergy);
        // A biome's own dome is transparent, and only a biome's zones carry a Night mark. The screen copy the mixed sprites
        // blend over shows the Environment's sky in its place. Godot's daylight gradient there cuts every puff at the horizon.
        if (_env != null && fog.Night != null)
        {
            if (_env.Sky?.SkyMaterial is not PanoramaSkyMaterial)
                _env.Sky = new Sky { SkyMaterial = new PanoramaSkyMaterial() };
            WriteSkyColor(_env, fog.FogColor);
        }
        foreach (var (sun, env) in _extraLighting)
        {
            sun.LightEnergy = sunEnergy;
            WriteColorAmbient(env, fog.SunColorAmbient, ambientEnergy);
        }
    }

    // The per-rig whiteout overlays and the mission's precipitation field, the half of
    // SetupWeather that builds NODES rather than writing global shader parameters,
    // split out so the zone-apply half (ApplyZone) can be re-run on a camera-state
    // change without rebuilding either.
    private void SetupWhiteoutAndPrecip(IReadOnlyList<PlayerRig> rigs)
    {
        if (_weather == null)
            return;
        // ⚠ Built for a reachable CLOUD_COVER band OR an armed fog_zone, so the volume curtain
        // always has a surface to paint on. No shipped chapter needs both; the OR exists so they
        // cannot drift apart.
        if (_weather.HasCloudBand || _fogWhiteout.Armed)
        {
            // One overlay per rig: in splitscreen it must dim only the pane whose player is
            // inside the cloud. The ambient cloud field is not here, see Effects/FogVolumeClutter.
            foreach (var rig in rigs)
            {
                // A pane-filling overlay so the whiteout swallows everything outside (terrain,
                // plane, clouds) uniformly, like the original. Its layer keeps it behind the HUD
                // and behind the cockpit pass, which is what leaves the interior clear.
                var canvas = new CanvasLayer { Layer = Display.HudLayers.Whiteout, Name = "whiteout" };
                rig.Whiteout = new ColorRect
                {
                    Color = new Color(
                        _weather.WhiteoutColor(_weather.CloudBottom) ?? WhiteoutFallbackColor, 0f),
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                rig.Whiteout.SetAnchorsPreset(Control.LayoutPreset.FullRect);
                canvas.AddChild(rig.Whiteout);
                rig.HudParent.AddChild(canvas);
                rig.WorldOverlays.Add(canvas);
            }
        }

        // Rain/snow: a weather.json's TYPE block or the overlay's rain, shown below PrecipBand
        // only. Self-animating off csky_time, see this module's own docs/architecture.md entry.
        var (precipBottom, precipTop) = _weather.PrecipBand;
        // A weather kind's rain takes the zone's light; a mission's own keeps its unlit COLOR.
        float rainLight = !_weather.RainLaid ? 0f : _weather.Overlaid.RainLightUnder(IsNightZone(_weather.Zone(_activeZone)));
        _precip = Precipitation.Create(_weather.Precip, precipBottom, precipTop, rainLight);
        if (_precip != null)
            _worldRoot.AddChild(_precip);
        // A sandstorm's grit: a second field, lit by the fog colour, thinning out through the dust layer's top.
        if (_weather.DustLayer is var (dustBottom, dustTop, _) && Precipitation.Create(_weather.Grit, dustBottom, dustTop, 1f) is { } grit)
            _worldRoot.AddChild(_grit = grit);
    }

    /// <summary>One view's fog as the shaders read it (<see cref="FogGlobals"/>,
    /// <see cref="FogOf"/>): colour in linear, range and altitude in metres, and the SUNLIGHT world
    /// dimming.</summary>
    public readonly record struct FogWritten(Vector3 ColorLinear, Vector2 Range, Vector2 Altitude, float WorldLight);

    /// <summary>One view's vertex light as the shaders read it (<see cref="SunOf"/>). It holds the
    /// unit direction toward the sun and the authored <c>SUNLIGHT_AMBIENT</c>/<c>SUNLIGHT_DIFFUSE</c>
    /// pair. Beside them sit the triples of <see cref="SunVertexLight"/> and
    /// <see cref="PhotographFill"/>.</summary>
    public readonly record struct SunWritten(Vector3 Direction, Vector2 Light, Vector3 AmbientRgb, Vector3 DiffuseRgb, Vector3 FillRgb);

    /// <summary>What one camera-state change asks the fog chain to do: which state it is, the zone
    /// that state resolved to, whether the globals need re-writing at all
    /// (<see cref="Applied"/>, false when two states share a zone through the file fallback), and
    /// whether that resolution WAS a fallback, reported once per state
    /// (<see cref="FellBack"/>).</summary>
    public readonly record struct FogZoneChange(int State, string Zone, bool Applied, bool FellBack);

    /// <summary>The edge trigger between <c>PlayerRig.CameraWeatherState</c> and the fog globals:
    /// answers which zone's fog is now live, and <c>null</c> every other frame.
    /// ⚠ Edge-triggered, not per-frame-recomputed, the deck rim annulus reads these same
    /// globals, and a per-frame rewrite would shimmer at the boundary. <see cref="Applications"/>
    /// lets a test assert the count, since a repeated write is invisible otherwise.
    /// Stays silent when <paramref name="stateDriven"/> is false (an explicit <c>--sky-zone</c>)
    /// or when the resolved zone is already live (a mission with no <c>ZONE2</c> falls back).</summary>
    public sealed class FogStateTrigger
    {
        private readonly bool _stateDriven;
        private readonly HashSet<int> _fallbacksReported = new();
        private string _zone;
        private int _state;

        /// <param name="stateDriven">False pins the fog to <paramref name="buildZone"/> for the
        /// whole flight (an explicit <c>--sky-zone</c>).</param>
        /// <param name="buildZone">The zone <c>WeatherRig.Build</c> already applied, the trigger
        /// starts live on it, so a chapter whose state-1 zone is that same zone never writes a
        /// global.</param>
        public FogStateTrigger(bool stateDriven, string buildZone)
        {
            _stateDriven = stateDriven;
            _zone = buildZone;
        }

        /// <summary>How many times this trigger has asked for the globals to be re-written.</summary>
        public int Applications { get; private set; }

        /// <summary>The zone whose fog is live.</summary>
        public string Zone => _zone;

        /// <summary>The camera's state this frame; null unless it CHANGED since the last call
        /// (and always null when the trigger is not state-driven).</summary>
        public FogZoneChange? Next(int state, WeatherState weather)
        {
            if (!_stateDriven || state == _state)
                return null;
            _state = state;
            var zone = weather.ZoneForState(state);
            bool fellBack = !zone.Equals(
                "zone" + state.ToString(System.Globalization.CultureInfo.InvariantCulture),
                StringComparison.OrdinalIgnoreCase);
            bool applied = !zone.Equals(_zone, StringComparison.OrdinalIgnoreCase);
            if (applied)
            {
                _zone = zone;
                Applications++;
            }
            return new FogZoneChange(state, zone, applied, fellBack && _fallbacksReported.Add(state));
        }
    }

    /// <summary>The decompiled in-cloud flicker: remaps the band's raw opacity through
    /// <see cref="LogCurve"/>/<see cref="AtanCurve"/> blended by a parameter that drifts in
    /// [0,1], re-randomizing its speed and sign-flipping at each bound.
    /// ⚠ Frame 0 is not <c>t = 0</c>. Neither curve is the identity at an interior opacity, so a
    /// fresh instance instead ramps the blended remap's amplitude in from 0 over
    /// <see cref="RampFrames"/> calls, keeping <see cref="Apply"/>'s first call bit-for-bit
    /// identity, what the golden shots and <c>FlatColorTests</c>/<c>DeckRegimeTests</c> pins
    /// were measured against.</summary>
    public sealed class BandFlicker
    {
        // ⚠ TUNE, judged at the controls against the original's in-cloud shimmer. The decompile's
        // rate multiplier is read from a per-mission weather-struct field (≈ +0x934) that no
        // reader decodes. Picked so the drift speed's midpoint (0.2..1.0, mean 0.6) traverses
        // the full [0,1] range in a few seconds. That is 5.5 * 0.6 * 0.1 = 0.33/s: ~3 s at the
        // mean, 1.8-9.2 s across the randomized range.
        public const float DefaultRate = 5.5f;

        // ⚠ TUNE, how many `Apply` calls (sim frames) the amplitude ramps in over: 30 = 0.5 s
        // at the fixed 60 Hz `--det` step. Long enough that the ramp itself is not the shimmer;
        // short enough that a flight spends effectively none of its time in it.
        public const int RampFrames = 30;

        private readonly Random _rng;
        private float _t;
        private float _driftSpeed;
        private long _framesSeen;

        public BandFlicker(Random rng)
        {
            _rng = rng;
            _driftSpeed = RandomDriftSpeed(rng);
        }

        /// <summary>The blend parameter's current value, exposed for the determinism test, not
        /// consumed by <see cref="WeatherRig"/>.</summary>
        public float T => _t;

        /// <summary>The log-shaped curve: <c>ln(op*5+1)/ln(6)</c>, the binary computes both terms
        /// as <c>log2</c>, but the base cancels in the ratio, so natural log reproduces it
        /// exactly.</summary>
        public static float LogCurve(float op) => MathF.Log((op * 5f) + 1f) / MathF.Log(6f);

        /// <summary>The atan-shaped curve: <c>(atan((op-0.5)*10)+0.5)/(atan(5)+0.5)</c>, the
        /// binary's remap of the raw opacity parameter.</summary>
        public static float AtanCurve(float op) =>
            (MathF.Atan((op - 0.5f) * 10f) + 0.5f) / (MathF.Atan(5f) + 0.5f);

        /// <summary>The two curves blended by <paramref name="t"/> and clamped to [0,1], the
        /// binary's <c>fVar3 = (logCurve - atanCurve) * t + atanCurve</c> followed by its own
        /// clamp. Both curves agree at <c>op=1</c> (both equal 1) and the clamp forces <c>op=0</c>
        /// to 0 regardless of <paramref name="t"/> (<c>AtanCurve(0)</c> is negative), which is why
        /// the remap never moves the band's hard edges, only its interior.</summary>
        public static float Remap(float op, float t) =>
            Mathf.Clamp(AtanCurve(op) + (t * (LogCurve(op) - AtanCurve(op))), 0f, 1f);

        /// <summary>Advances the drift by one frame and returns the flickered opacity, identity on
        /// the very first call (see the class summary), and identity again whenever
        /// <paramref name="op"/> sits exactly at 0 or 1 (the binary's guard: the whole remap block,
        /// including the drift update, is skipped there, so a band pinned at a hard edge never
        /// drifts).</summary>
        public float Apply(float op, float frameDt, float rate = DefaultRate)
        {
            if (op <= 0f || op >= 1f)
                return op;

            float ramp = Mathf.Clamp(_framesSeen / (float)RampFrames, 0f, 1f);
            _framesSeen++;

            _t += rate * frameDt * _driftSpeed * 0.1f;
            if (_t > 1f || _t < 0f)
            {
                float mag = RandomDriftSpeed(_rng);
                if (_t <= 1f)
                {
                    _t = 0f;
                    _driftSpeed = mag;
                }
                else
                {
                    _t = 1f;
                    _driftSpeed = -mag;
                }
            }

            float remapped = Remap(op, _t);
            return op + (ramp * (remapped - op));
        }

        private static float RandomDriftSpeed(Random rng) => 0.2f + ((float)rng.NextDouble() * 0.8f);
    }

    // ONE rig's deck copy, resolved for the lit-variant swap: its tiles with both
    // meshes each, and which variant they are carrying now (null until the first
    // Tick decides). Per deck copy, not per session, see
    // SetDeckDimmed.
    private sealed class DeckLighting
    {
        public List<(MeshInstance3D Instance, Mesh Dimmed, Mesh Undimmed)> Tiles { get; } = new();

        public bool? Dimmed { get; set; }
    }

    // One view's fog: the zone its own camera-state edge last applied, null with no weather.json.
    // Beside it, the FOG_STATE written over it since, the record both resolve to, and the zone's
    // vertex light, which no FOG_STATE touches.
    private sealed class ViewFog
    {
        private FogWritten _fog;

        public ViewFog(FogStateTrigger trigger) => Trigger = trigger;

        public FogStateTrigger Trigger { get; }

        public WeatherState.ZoneWeather? Zone { get; set; }

        public AnimRuntime.FogStateChange? Over { get; set; }

        // Every write clears Approach, so the next frame blends from the new fog and writes it again.
        public FogWritten Fog
        {
            get => _fog;
            set
            {
                _fog = value;
                Approach = null;
            }
        }

        // What the view wears instead of Fog while its camera approaches an armed fog volume
        // (ApplyVolumeApproach).
        public FogWritten? Approach { get; set; }

        // The approach weight this view's zone-3 dome was last veiled at (ShowVolumeDome).
        public float VeilWeight { get; set; }

        // How far out of a dust layer this view's zone was last lit for (TickDustLight), 0 inside it.
        public float DustClimbed { get; set; }

        public SunWritten Sun { get; set; }
    }
}
