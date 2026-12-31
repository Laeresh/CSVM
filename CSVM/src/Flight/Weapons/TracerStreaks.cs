using System.Collections.Generic;
using System.Linq;
using CSVM.Effects;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>The tracers of the gun rounds in flight, for the <see cref="ProjectilePool"/> that owns them: a streak and a
/// tip disc per round, refilled every frame. Decode: docs/org/tracers.md.</summary>
internal sealed class TracerStreaks
{
    // ⚠ The four constants from here to TracerTipSize are measured off the original's `rabbit_blur`
    // geometry, not tuned by eye (docs/org/tracers.md). Retune only with that decode open.
    public const float TracerLength = 4.5f;   // streak length, m, the authored quad spans z -4.5..0
    public const float TracerWidth = 0.2f;    // m, both crossed quads are 0.2 m wide
    // The streak's geometry runs FORWARD from the round's simulated position: the position is the
    // streak's TAIL, and the bright head sits at the far end. (The engine attaches the model with its
    // origin at the round and its geometry along -Z, the flight direction.)
    public const float TracerTipOffset = 4.5647f; // m ahead of the round, the tip node's own transform
    public const float TracerTipSize = 0.2891f;   // m across, the tip disc, radius 0.1445 doubled
    // Distance-visibility floor: the smallest screen footprint (px) a tracer's width and length are
    // drawn at. A round many hundred metres out then still reads as a fleck, as distant fire does in
    // the original's screenshots. 0 disables the floor. The magnitude is TUNE, owed the cockpit A/B
    // via weapons.tracerMinPixels. No default screenshot or golden fires a weapon.
    public const float TracerMinPixels = 2.0f;

    // Enhanced's streak: its bright part ends at 0.93 of its length, and the thread of smoke starts 0.83 behind that.
    private const float StreakAhead = 0.93f, StreakSolid = 0.83f;

    // The tracer ammo-type axis: a streak per ammo in each chapter's texture archive, on the muzzle
    // flash's four-way axis (weapon-effects.md "Muzzle & tracer textures").
    // ⚠ Do not add a fifth entry for the generic `tracer1`. No gun prototype binds it, and ordnance
    // draws no streak at all, so the array is exactly the four the data binds.
    private static readonly string[] TracerTextures =
        { "tracer_slug", "tracer_dumdum", "tracer_armorpierce", "tracer_magnesium" };

    // The tip disc's texture axis, index-parallel to TracerTextures (docs/org/tracers.md).
    // ⚠ Keep the spelling as shipped: the AP entry is `armourpiercetip` (British) while its
    // streak is `tracer_armorpierce` (American).
    private static readonly string[] TipTextures =
        { "slugtip", "dumdumtip", "armourpiercetip", "magnesiumtip" };

    // One list per tracer texture, refilled every frame.
    private readonly BandedPool[] _streaks = new BandedPool[TracerTextures.Length];
    // The tip discs, index-parallel to the streaks above: one instance per round.
    private readonly BandedPool[] _tips = new BandedPool[TipTextures.Length];
    // The per-round working set behind the TracerMinPixels floor: one sample per bound viewer.
    // Refilled per round, so the floor allocates nothing after the first frame.
    private readonly List<ScreenSize.ViewerSample> _viewerScratch = new();

    // The frame's look and its frame of reference, read once by Begin.
    private float _length;
    private float _width;
    private float _minPixels;
    private float? _midpoint;
    private Transform3D _toWorld;
    private ViewerSet _viewers = new();

    /// <summary>The lists hang under <paramref name="pool"/>, each holding <paramref name="cap"/> rounds.</summary>
    public TracerStreaks(Node pool, TextureArchive textures, int cap)
    {
        // Tracers are velocity-aligned streaks, not billboarded, or a long streak would collapse
        // into a screen-vertical bar. One list per texture; the streak mesh is the authored
        // crossed pair (docs/org/tracers.md), so it reads solid without consulting the camera.
        for (int i = 0; i < TracerTextures.Length; i++)
            _streaks[i] = BandedPool.Build(pool, textures, TracerTextures[i], cap, additive: true, crossed: true, GunfireLook.Streak, i);
        // The tip discs, on a plain quad rather than the authored octagon. The texture is a radial disc
        // with its own alpha, so the corners only matter if the art's are opaque. Swap in a real 8-gon
        // here if they turn out to be.
        for (int i = 0; i < TipTextures.Length; i++)
            _tips[i] = BandedPool.Build(pool, textures, TipTextures[i], cap, additive: true, redrawn: GunfireLook.Tip, ammo: i);
    }

    /// <summary>The material the first list draws with now.</summary>
    public Material Worn => _streaks[0].Worn;

    /// <summary>The streaks' meshes, whose visible instances are what this frame drew.</summary>
    public IEnumerable<MultiMesh> Meshes => _streaks.SelectMany(s => s.Meshes);

    /// <summary>Starts a frame's draw. The look is config-driven and session-wide, so it is read once here.
    /// <paramref name="midpoint"/> is the cloud band's, null without a band, and <paramref name="viewers"/> are
    /// <see cref="ProjectilePool.Viewers"/>.</summary>
    public void Begin(Transform3D toWorld, float? midpoint, ViewerSet viewers)
    {
        _viewers = viewers;
        _length = Config.GetFloat("weapons.tracerLength", TracerLength);
        _width = Config.GetFloat("weapons.tracerWidth", TracerWidth);
        _minPixels = Config.GetFloat("weapons.tracerMinPixels", TracerMinPixels);
        _toWorld = toWorld;
        _midpoint = midpoint;
        for (int i = 0; i < _streaks.Length; i++)
        {
            _streaks[i].Begin();
            _tips[i].Begin();
        }
    }

    /// <summary>Draws one round's streak and tip: a crossed pair (docs/org/tracers.md), not billboarded or
    /// camera-aligned.</summary>
    public void Add(Vector3 at, Vector3 velocity, int ammo, Color tint)
    {
        var flight = Axes(velocity);
        var (xAxis, yAxis, zAxis) = (flight.X, flight.Y, flight.Z);
        // ⚠ This knowingly contradicts the decode. The authored LOD stops drawing past 600 m, while
        // this floor keeps inflating the round. See docs/org/tracers.md.
        float floorSize = Floor(at);
        float width = Mathf.Max(_width, floorSize);
        float len = Mathf.Max(_length, floorSize);
        // The mesh's local +Y is its front; the round's position is the streak's TAIL, hence
        // the +half-length origin offset below.
        var basis = new Basis(xAxis * width, yAxis * len, zAxis * width);
        // The round's own position decides the side, so its streak and tip never split.
        int zone = ZoneGate.PointZone((_toWorld * at).Y, _midpoint);
        _streaks[ammo].Add(new Transform3D(basis, at + yAxis * (len * 0.5f)), tint, zone);
        // The tip disc: perpendicular to flight (its quad spans the two width axes, its normal
        // is the flight direction), TracerTipOffset ahead of the round.
        _tips[ammo].Add(
            new Transform3D(new Basis(xAxis * TracerTipSize, zAxis * TracerTipSize, yAxis), at + yAxis * TracerTipOffset),
            tint, zone);
    }

    /// <summary>Draws one round under Enhanced (<see cref="GunfireLook"/>), Y along its flight. Its head stands where the data has it, and
    /// its streak reaches back from there, at most to <paramref name="barrel"/>.
    /// ⚠ To the barrel as it is drawn now, never by the round's age. This draws between two steps and the age counts whole
    /// ones, so by the age the streak ran back through the wing.</summary>
    public void AddRedrawn(Vector3 at, Vector3 velocity, Vector3 barrel, int ammo, Color tint)
    {
        var flight = Axes(velocity);
        float floor = Floor(at);
        int zone = ZoneGate.PointZone((_toWorld * at).Y, _midpoint);
        var look = GunfireLook.Tracer;
        float flown = Mathf.Max((at - barrel).Dot(flight.Y) + TracerTipOffset, 0.1f);
        float len = Mathf.Min(look.Long, flown / StreakAhead), width = look.WidthAt(floor), tip = look.TipAt(floor);
        // The middle of the streak, so that its bright part ends at the head.
        var middle = at + (flight.Y * (TracerTipOffset - (len * (StreakAhead - 0.5f))));
        var streak = tint;
        streak.A = Mathf.Clamp((flown - (len * StreakSolid)) / GunfireLook.ThreadFadeIn, 0f, 1f);
        _streaks[ammo].Add(new Transform3D(new Basis(flight.X * width, flight.Y * len, flight.Z * width), middle), streak, zone);
        _tips[ammo].Add(new Transform3D(Basis.FromScale(Vector3.One * tip), at + (flight.Y * TracerTipOffset)), tint, zone);
    }

    /// <summary>Ends the frame's draw.</summary>
    public void End()
    {
        for (int i = 0; i < _streaks.Length; i++)
        {
            _streaks[i].End(_midpoint != null);
            _tips[i].End(_midpoint != null);
        }
    }

    /// <summary>The tracer streaks drawn this frame each side of the cloud band's midpoint, summed
    /// over the ammo textures, and the visual layers each side carries.</summary>
    public (int Below, uint BelowLayers, int Above, uint AboveLayers) Sides()
    {
        int below = 0, above = 0;
        uint belowLayers = 0u, aboveLayers = 0u;
        foreach (var pool in _streaks)
        {
            var sides = pool.Sides;
            below += sides.Below;
            above += sides.Above;
            belowLayers |= sides.BelowLayers;
            aboveLayers |= sides.AboveLayers;
        }
        return (below, belowLayers, above, aboveLayers);
    }

    // Y along the flight, and the two width axes. Any pair ⟂ to the flight direction will do, since the crossed mesh reads
    // the same from every angle. The original consults no camera here either.
    private static Basis Axes(Vector3 velocity)
    {
        var yAxis = velocity.Normalized();
        var zAxis = yAxis.Cross(Mathf.Abs(yAxis.Dot(Vector3.Up)) > 0.99f ? Vector3.Right : Vector3.Up).Normalized();
        return new Basis(yAxis.Cross(zAxis).Normalized(), yAxis, zAxis);
    }

    // The floor for one round across every bound viewer: the SMALLEST size that gives any one of them its
    // pixels, the nearest viewer's. One world-space mesh is drawn in every pane, so no
    // single size can satisfy them all. The minimum never INFLATES a round for a pane whose camera is
    // closer than the one it was sized against, the splitscreen failure this avoids. Each viewer is
    // measured with its own pane height and FOV. 0 with none bound (the weapon lab, the headless dumps).
    private float Floor(Vector3 worldPos)
    {
        _viewerScratch.Clear();
        // Indexed: a foreach over the interface allocates its enumerator, once per drawn round.
        for (int i = 0; i < _viewers.Cameras.Count; i++)
        {
            if (_viewers.Cameras[i] is not { } cam || !GodotObject.IsInstanceValid(cam))
                continue;
            float height = cam.GetViewport()?.GetVisibleRect().Size.Y ?? 0f;
            _viewerScratch.Add(new ScreenSize.ViewerSample((cam.GlobalPosition - worldPos).Length(), cam.Fov, height));
        }
        return ScreenSize.NearestFloor(_minPixels, _viewerScratch);
    }
}
