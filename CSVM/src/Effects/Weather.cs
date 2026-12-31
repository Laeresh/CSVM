using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Effects;

/// <summary>
/// Per-mission atmosphere from the mission's own <c>weather.json</c>, a zrdr reader. Feeds the
/// remake's distance fog, the cloud-band whiteout, and the precipitation field. Decode and reader
/// layout: docs/formats/weather.md and docs/formats/weather/atmosphere.md.
/// The zone names are per chapter, not a fixed pair, see <see cref="ResolveZone(string)"/> for
/// the fallback this requires. <see cref="CameraWeatherState"/> is the binary's per-frame camera
/// zone 1/2/3, published each frame by <c>WeatherRig.Tick</c> but consumed by nothing yet.
/// </summary>
public sealed class WeatherState
{
    /// <summary>The install's modal day <c>SUNLIGHT_DIFFUSE</c>, the fallback for a zone that
    /// authors none and the day anchor both lighting mappings scale a zone against
    /// (<c>WeatherRig.EnhancedEnergies</c>, <c>WeatherRig.FaithfulEnergies</c>). ⚠ Do not unify it
    /// with <c>WorldLightFactor</c>'s own 1/0 defaults, which are the faithful collapse's and must
    /// not move. All 53 shipped weather.json author both keys, so the fallback never fires.</summary>
    public const float DefaultDiffuse = 1.5f;

    /// <summary>The ambient half of <see cref="DefaultDiffuse"/>'s pair.</summary>
    public const float DefaultAmbient = 0.5f;

    /// <summary>The remake's own weather key: a cloud layer's bottom and top, metres, with no whiteout band.</summary>
    public const string CloudLayerKey = "CLOUD_LAYER";

    /// <summary>TUNE: metres over the <see cref="CloudLayer"/>'s floor that overlay rain is drawn and heard through, the cloud
    /// deck's depth. Rain falls from the deck, so none shows in the clear air between the heads over it.</summary>
    public const float RainIntoCloudM = 150f;

    /// <summary>The remake's own weather key: the sky's colour overhead on a biome's own dome.</summary>
    public const string ZenithKey = "SKY_ZENITH";

    /// <summary>The remake's own weather key: mist lying in a biome's valleys, four metres (<see cref="ValleyMist"/>).</summary>
    public const string ValleyMistKey = "VALLEY_MIST";

    // A no-op fog (nothing fades) for missions/zones without a FOG_RANGES: near/far so far out
    // that smoothstep is 0 across the whole world. WorldLight 1 = fullbright (no darkening).
    internal const float SunIncidence = 0.46f;
    private const float MinWorldLight = 0.15f;

    // SunIncidence/MinWorldLight are a TUNE for the world-brightness scalar the original derives
    // from its per-zone SUNLIGHT_AMBIENT/DIFFUSE; see docs/org/weather.md for the calibration.
    // The sun bearing here is the LAUNCHER's own hand-picked value, not the binary's straight-down
    // default: it only has to make the plane model read in a mission with no weather.json. A
    // mission that has one never reaches this; its zone's authored bearing wins.
    private static readonly ZoneWeather NoFog = new(new Color(0.69f, 0.69f, 0.69f), 1e8f, 1e9f, 1e8f, 1e9f, 1e9f, 1f,
        new Vector3(Mathf.DegToRad(-45f), Mathf.DegToRad(150f), 0f),
        DefaultDiffuse, DefaultAmbient, Colors.White, Colors.White);

    // The original's rain block, the same on every RAIN mission (C4/M05 among them, docs/formats/weather/atmosphere.md).
    // Overlay rain is this block with PARTICLES scaled by the record's amount, so amount 1 is the original's field.
    private static readonly PrecipData OriginalRain = new(PrecipKind.Rain, new Color(128 / 255f, 128 / 255f, 128 / 255f),
        WindDir: 0f, WindVel: 0.8f, Gravity: 3f, Particles: 100, AlphaGradient: new Vector2(0.5f, 0f));

    // TUNE: a sandstorm's grit at amount 1 under a wind factor of 1. Its streaks blow near level along +z, the way the
    // laid rain slants, sinking slowly. PARTICLES scales by the record's amount and WIND_VEL by its wind.
    private static readonly PrecipData BaseGrit = new(PrecipKind.Grit, Colors.White,
        WindDir: 0f, WindVel: 5f, Gravity: 0.3f, Particles: 100, AlphaGradient: new Vector2(0.4f, 0f));

    private readonly Dictionary<string, ZoneWeather> _zones = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _zoneNames = new(); // file order, ResolveZone's fallback order

    // Each zone as the file authors it, kept where a dust record dimmed its light (Climbed).
    private readonly Dictionary<string, ZoneWeather> _clearZones = new(StringComparer.OrdinalIgnoreCase);

    public enum PrecipKind { Rain, Snow, Grit }

    /// <summary>The volumetric clouds' look over a sky (<see cref="CloudLookOver"/>), each a preset of
    /// <c>Session/World/VolumetricClouds.cs</c>.</summary>
    public enum CloudLook
    {
        /// <summary>No cloud layer at all.</summary>
        None,

        /// <summary>Scattered cumulus under an open sky.</summary>
        Scattered,

        /// <summary>An overcast deck under the heads.</summary>
        Deck,

        /// <summary>A storm's tall dark heads.</summary>
        Storm,
    }

    /// <summary>The whiteout cloud band, metres of altitude. <see cref="CloudBottom"/>/<see
    /// cref="CloudTop"/> are where sight is clear; the fully-opaque core is <see
    /// cref="CloudThickness"/> deep and centred on the band's midpoint (see
    /// <see cref="WhiteoutAmount"/>).</summary>
    public float CloudTop { get; private set; }

    public float CloudBottom { get; private set; }

    public float CloudThickness { get; private set; }

    public bool HasCloudBand => CloudTop > CloudBottom;

    /// <summary>The altitudes scattered clouds stand between where the weather has no band: a biome's own sky
    /// (<c>BiomeSky</c>) names them under <see cref="CloudLayerKey"/>. No shipped weather.json does, so null there.</summary>
    public (float Bottom, float Top)? CloudLayer { get; private set; }

    /// <summary>The sky's colour overhead on a biome's own dome (<c>BiomeSky</c>), under <see cref="ZenithKey"/>. Null in a shipped weather.json.</summary>
    public Color? Zenith { get; private set; }

    /// <summary><see cref="Zenith"/> as the file authors it, where a weather kind's cloud greyed it. Null where none did.</summary>
    public Color? ClearZenith { get; private set; }

    /// <summary>A biome's valley mist under <see cref="ValleyMistKey"/>, metres. X is its top over the river, Y the depth
    /// it thins over below that top. Z is the sight distance inside it, W how far the top wanders. Null in a shipped weather.json.</summary>
    public Vector4? ValleyMist { get; private set; }

    /// <summary>The valley mist's floor layer, the key's optional fifth and sixth numbers. X is its top over the river, Y
    /// its extra density at the river, a multiple of the mist's own. Zero adds none.</summary>
    public Vector2 ValleyMistFloor { get; private set; }

    /// <summary>The cloud band's midpoint: the altitude the fully-opaque core is centred on
    /// (<see cref="WhiteoutAmount"/>) and the altitude the deck's ceiling/floor regime flips at
    /// (<c>WeatherRig.Tick</c>). One spelling for both, because the flip is unobservable
    /// only for as long as it stays inside that core. Meaningless without
    /// <see cref="HasCloudBand"/>.</summary>
    public float CloudBandCentre => (CloudTop + CloudBottom) * 0.5f;

    /// <summary>The whiteout core's BOTTOM edge: camera altitude at or above this is camera state
    /// 2 (see <see cref="CameraWeatherState"/>, which guards it). Deliberately a third spelling,
    /// distinct from <see cref="CloudBandCentre"/> and <see cref="CloudBottom"/>, the original
    /// computes state-2 and the deck-regime flip as two separate thresholds.</summary>
    public float CloudCoreBottom => CloudBandCentre - (CloudThickness * 0.5f);

    /// <summary>The cloud band's own colours from CLOUD_COVER's <c>TOP_COLOR</c>/<c>BOTTOM_COLOR</c>,
    /// when the mission carries them (integer-RGB in the data, normalized by
    /// <see cref="ParseColor"/>). Null when absent (C1/IA1 has neither). Consumed by
    /// <see cref="WhiteoutColor"/>, which documents what they are and are not.</summary>
    public Color? CloudTopColor { get; private set; }

    public Color? CloudBottomColor { get; private set; }

    /// <summary>The <c>WIND</c> block: a steady base velocity (m/s) plus the three parameters of
    /// the horizontal random-walk gust laid over it (docs/formats/weather/atmosphere.md "Wind").
    /// Consumed by <c>WeatherRig</c>, which builds <see cref="CSVM.Effects.WorldWind"/> and
    /// publishes it to every puffer through <c>EffectAmbience</c>. ⚠ Wind's one decoded consumer
    /// is the puffer particle system; it does not move the cloud clutter.</summary>
    public Vector3 WindStatic { get; private set; }

    public float WindRandomMaxSpeed { get; private set; }

    public float WindRandomAccel { get; private set; }

    /// <summary>The gust's turn rate in DEGREES per second, exactly as the key spells it, the
    /// binary converts on the way into its global (multiplying by 0.017453292), and so does
    /// <see cref="CSVM.Effects.WorldWind"/>, which is where the conversion belongs.</summary>
    public float WindRandomAngVel { get; private set; }

    /// <summary>The mission's precipitation, or null when the weather.json has no TYPE block.</summary>
    public PrecipData? Precip { get; private set; }

    /// <summary>Whether <see cref="Precip"/> is the overlay's rain rather than the file's own block.</summary>
    public bool RainLaid { get; private set; }

    /// <summary>A sandstorm's blowing grit, laid by <see cref="ApplyOverlay"/> from the record's <c>grit</c> amount: a second
    /// field beside <see cref="Precip"/>, drawn inside <see cref="DustLayer"/> alone. Null without one.</summary>
    public PrecipData? Grit { get; private set; }

    /// <summary>A sandstorm's dust layer, metres: full below <c>Bottom</c> and thinning to nothing at <c>Top</c>, which is
    /// <see cref="WeatherCeiling"/>. Both are the overlaid fog band of the zone whose band reaches highest.
    /// <c>Sight</c> is how far a pilot sees inside it, the record's <c>dust_sight</c>. Null without a dust record.</summary>
    public (float Bottom, float Top, float Sight)? DustLayer { get; private set; }

    /// <summary>The band precipitation fades out through, bottom to top in metres: the <c>CLOUD_COVER</c> band. Overlay rain on
    /// a sky with none takes the lowest <see cref="RainIntoCloudM"/> of the <see cref="CloudLayer"/>. An empty band
    /// (top at or under bottom) gates nothing.</summary>
    public (float Bottom, float Top) PrecipBand =>
        LaidLayer() && CloudLayer is { } layer ? (layer.Bottom, MathF.Min(layer.Bottom + RainIntoCloudM, layer.Top)) : (CloudBottom, CloudTop);

    /// <summary>The top of overlay rain, metres: a pilot above it is out of the weather. Null when no overlay rain falls
    /// or the sky names no band to stop it.</summary>
    public float? RainCeiling => RainLaid && WeatherBand() is var (bottom, top) && top > bottom ? top : null;

    /// <summary>The top of the weather <see cref="Kind"/> lays, metres, below which AI sight is cut. Rain and a storm stop at
    /// the top of the mission's own band or of the laid cloud layer. With no band the fall reaches every height,
    /// so the ceiling is infinite. A sandstorm stops at its dust layer's top (the highest zone's <c>FogHigh</c>). Null otherwise.</summary>
    public float? WeatherCeiling => Kind switch
    {
        BiomeProfile.WeatherKind.Rain or BiomeProfile.WeatherKind.Storm when Precip != null =>
            WeatherBand() is var (bottom, top) && top > bottom ? top : float.PositiveInfinity,
        BiomeProfile.WeatherKind.Sandstorm when _zones.Count > 0 => _zones.Values.Max(z => z.FogHigh),
        _ => null,
    };

    /// <summary>The weather kind laid over this sky by <see cref="ApplyOverlay"/>, <see cref="BiomeProfile.WeatherKind.Authored"/> until one is.</summary>
    public BiomeProfile.WeatherKind Kind { get; private set; }

    /// <summary>The record <see cref="ApplyOverlay"/> laid over this sky, the identity until one is. Its fog, light and wind
    /// factors are already in the zones and the wind here; cover, rainfall, lightning and grit are read off it.</summary>
    public Overlay Overlaid { get; private set; } = Overlay.Identity;

    /// <summary>Whether the weather kind laid over this sky clears it of every cloud and cloud shadow.</summary>
    public bool Cloudless => Overlaid.Cover <= 0f;

    /// <summary>The altitudes an eye climbs out from under the kind's deck through, metres: the layer's floor and two
    /// fifths of the way up it. Below, the fog and the dome wear the deck's grey (<see cref="Overlay.Clouded"/>). Above, the
    /// sky's own colours. Null with no deck laid or no layer named.</summary>
    public (float Bottom, float Top)? DeckClimb
    {
        get
        {
            var layer = CloudLayer ?? (HasCloudBand ? (CloudBottom, CloudTop) : ((float Bottom, float Top)?)null);
            return Overlaid.Deck > 0f && layer is var (bottom, top) ? (bottom, bottom + ((top - bottom) * 0.4f)) : null;
        }
    }

    /// <summary>The zones this mission's weather.json actually defines, lowercased and in file
    /// order ("zone1", "zone2", or "zone1", "zone3" in C5). The <c>SW_*</c> software-renderer
    /// twins are excluded. Empty only if the file carries no <c>ZONE*</c> block at all.</summary>
    public IReadOnlyList<string> ZoneNames => _zoneNames;

    /// <summary>Loads the flown mission's weather.json (a mission reader scope). Null if
    /// the file is absent (some folders are multiplayer-only, etc.).</summary>
    public static WeatherState? Load(ZrdrSet missionZrdr)
    {
        List<object?> root;
        try
        {
            root = missionZrdr.LoadFile("weather.json");
        }
        catch (IOException)
        {
            return null;
        }
        if (root.Count == 0 || root[0] is not List<object?> inner)
            return null;
        var dict = ZrdrDict.FromAlternating(inner);

        var w = new WeatherState();
        if (dict.List("CLOUD_COVER") is { } cc)
        {
            w.CloudTop = ScalarAfter(cc, "TOP");
            w.CloudBottom = ScalarAfter(cc, "BOTTOM");
            w.CloudThickness = ScalarAfter(cc, "THICKNESS");
            w.CloudTopColor = ParseColor(ListAfter(cc, "TOP_COLOR"));
            w.CloudBottomColor = ParseColor(ListAfter(cc, "BOTTOM_COLOR"));
        }
        if (dict.List(CloudLayerKey) is { Count: >= 2 } layer && layer[0] is float layerBottom && layer[1] is float layerTop)
            w.CloudLayer = (layerBottom, layerTop);
        w.Zenith = ParseColor(dict.List(ZenithKey));
        if (dict.List(ValleyMistKey) is { Count: >= 4 } mist && mist[0] is float top && mist[1] is float thin && mist[2] is float sight && mist[3] is float wander)
        {
            w.ValleyMist = new Vector4(top, thin, sight, wander);
            if (mist is { Count: >= 6 } && mist[4] is float floorTop && mist[5] is float floorGain)
                w.ValleyMistFloor = new Vector2(floorTop, floorGain);
        }

        if (dict.List("WIND") is { } wind)
        {
            w.WindStatic = Vec3After(wind, "STATIC_VELOCITY");
            w.WindRandomMaxSpeed = ScalarAfter(wind, "RANDOM_MAX_SPEED");
            w.WindRandomAccel = ScalarAfter(wind, "RANDOM_ACCEL");
            w.WindRandomAngVel = ScalarAfter(wind, "RANDOM_ANG_VEL");
        }
        foreach (var zone in ZoneKeys(inner))
            if (dict.Dict(zone) is { } z)
            {
                w._zoneNames.Add(zone.ToLowerInvariant());
                var color = ParseColor(z.List("FOG_COLOR")) ?? NoFog.FogColor;
                (float near, float far) = z.List("FOG_RANGES") is { Count: >= 2 } fr
                    && fr[0] is float n && fr[1] is float f
                        ? (n, f)
                        : (NoFog.FogNear, NoFog.FogFar);
                (float low, float high) = z.List("FOG_ALTITUDE") is { Count: >= 2 } fa
                    && fa[0] is float l && fa[1] is float h
                        ? (l, h)
                        : (NoFog.FogNear, NoFog.FogFar);
                float clip = z.List("CLIP_RANGES") is { Count: >= 2 } cr && cr[1] is float c ? c : NoFog.ClipFar;
                w._zones[zone] = new ZoneWeather(color, near, far, low, high, clip,
                    WorldLightFactor(z), SunOrientationOf(z),
                    SunlightScalar(z, "SUNLIGHT_DIFFUSE", DefaultDiffuse),
                    SunlightScalar(z, "SUNLIGHT_AMBIENT", DefaultAmbient),
                    ParseColor(z.List("SUNLIGHT_COLOR_DIFFUSE")) ?? Colors.White,
                    ParseColor(z.List("SUNLIGHT_COLOR_AMBIENT")) ?? Colors.White,
                    SunlightScalar(z, "SUNLIGHT_BICOLORED", 0f) != 0f);
                var zf = w._zones[zone];
                // The fields, not the record: a composite ToString() would escape Log's invariant
                // formatting. Sun bearing logged in DEGREES, as the file authors it.
                Log.Info("world", $"weather zone zone={zone} fog_color={zf.FogColor.ToHtml(false)} fog_near={zf.FogNear:0.###} fog_far={zf.FogFar:0.###} fog_low={zf.FogLow:0.###} fog_high={zf.FogHigh:0.###} clip_far={zf.ClipFar:0.###} world_light={zf.WorldLight:0.###} sun_pitch={Mathf.RadToDeg(zf.SunOrientation.X):0.###} sun_yaw={Mathf.RadToDeg(zf.SunOrientation.Y):0.###} sun_roll={Mathf.RadToDeg(zf.SunOrientation.Z):0.###}");
            }
        w.ParsePrecip(inner);
        return w;
    }

    /// <summary>Swaps a zone whose horizon subtree is empty for the one zone that has geometry,
    /// the geometry half of <see cref="ResolveZone(string, IReadOnlyList{HorizonZone})"/>, public
    /// on its own so a mission with no weather.json still gets the correction. Fires only when the
    /// request is one of the horizon's zones, builds nothing, and exactly one sibling builds
    /// something; every other shape keeps the request. ⚠ Never take the horizon's first zone as a
    /// C5 fallback instead, see docs/formats/weather.md on the two orders disagreeing.</summary>
    public static string PreferPopulatedHorizonZone(string zone, IReadOnlyList<HorizonZone> horizonZones)
    {
        bool requestedIsAZone = false;
        foreach (var z in horizonZones)
            if (z.Name.Equals(zone, StringComparison.OrdinalIgnoreCase))
            {
                if (z.BuildsGeometry)
                    return zone;
                requestedIsAZone = true;
            }
        if (!requestedIsAZone)
            return zone;
        string? only = null;
        foreach (var z in horizonZones)
        {
            if (!z.BuildsGeometry)
                continue;
            if (only != null)
                return zone;   // more than one candidate, not decidable from the geometry
            only = z.Name;
        }
        return only ?? zone;
    }

    /// <summary>The zone to actually render: the request itself when this mission defines it,
    /// otherwise the file's first zone, keeping the request unchanged only when the file defines
    /// none (<see cref="NoFog"/>). This is what makes the <c>zone2</c> default safe on C5, which
    /// ships zone1+zone3 and lands on <c>zone1</c>, confirmed by playtest.
    /// ⚠ Do not "fix" the fallback into picking <c>zone3</c> for C5. See docs/formats/weather.md
    /// for the per-chapter A/B this default is settled by.</summary>
    public string ResolveZone(string requested) =>
        _zones.ContainsKey(requested) || _zoneNames.Count == 0 ? requested : _zoneNames[0];

    /// <summary>The zone a given camera weather state wears: state N asks for <c>zoneN</c>
    /// through <see cref="ResolveZone(string)"/>'s file fallback, keeping this safe on data that
    /// does not author the requested zone. Deliberately NOT routed through
    /// <see cref="ResolveZone(string, IReadOnlyList{HorizonZone})"/>: the horizon correction owns
    /// the dome's zone once per flight, while the fog zone changes every camera crossing of the
    /// cloud core. Reconciling the two is open.</summary>
    public string ZoneForState(int cameraState) =>
        ResolveZone("zone" + cameraState.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>The zone to render when the chapter's own <c>horizon</c> subtree gets a say:
    /// <see cref="ResolveZone(string)"/> first, then <see cref="PreferPopulatedHorizonZone"/>,
    /// with the correction taken only if this mission also defines fog for it, so the sky and the
    /// fog stay the same zone (docs/formats/weather.md). This is what fixes C1B, C2 and C3, whose
    /// <c>horizon/zone2</c> is a bare marker even though the mission does define <c>ZONE2</c>
    /// fog.</summary>
    public string ResolveZone(string requested, IReadOnlyList<HorizonZone> horizonZones)
    {
        var zone = ResolveZone(requested);
        var preferred = PreferPopulatedHorizonZone(zone, horizonZones);
        return preferred.Equals(zone, StringComparison.OrdinalIgnoreCase) || _zones.ContainsKey(preferred)
            ? preferred
            : zone;
    }


    /// <summary>Marks every zone of this mission <see cref="ZoneWeather.Moonlit"/> or clears the mark, for a
    /// world the lighting table flags as night (<c>Session/World/LightingTable</c>). The authored values stay
    /// as read; only <c>WeatherRig.IsNightZone</c> reads the mark, and only under Enhanced.</summary>
    public void SetMoonlit(bool moonlit)
    {
        foreach (var zone in new List<string>(_zones.Keys))
            _zones[zone] = _zones[zone] with { Moonlit = moonlit };
    }

    /// <summary>Marks every zone night or day by the time of a generated biome's own sky.
    /// <c>WeatherRig.IsNightZone</c> reads the mark in place of the fog colour, so a dark day sky stays day.</summary>
    public void SetNight(bool night)
    {
        foreach (var zone in new List<string>(_zones.Keys))
            _zones[zone] = _zones[zone] with { Night = night };
    }

    /// <summary>Lays <paramref name="overlay"/>, <paramref name="kind"/>'s record, over every zone and the wind: the fog
    /// range and altitude band, the sun, the ambient and the wind multiply. A zone under a dust record takes
    /// <paramref name="dust"/> as its fog colour, darkened to its own luminance at night. The fog and zenith colours grey and dim by <see cref="Overlay.Clouded"/>.
    /// ⚠ Darken a fog colour through that alone: dark fog reads as night, and its floor keeps a day zone day.</summary>
    public void ApplyOverlay(BiomeProfile.WeatherKind kind, Overlay overlay, Color? dust)
    {
        ArgumentNullException.ThrowIfNull(overlay);
        Kind = kind;
        Overlaid = overlay;
        if (overlay.IsIdentity)
            return;
        // A file that authors its own precipitation keeps it: one field only.
        if (overlay.Rain > 0f && Precip == null)
        {
            Precip = OriginalRain with { Particles = (int)MathF.Round(OriginalRain.Particles * overlay.Rain) };
            RainLaid = true;
        }
        if (overlay.Grit > 0f)
            Grit = BaseGrit with { Color = dust ?? BaseGrit.Color, Particles = (int)MathF.Round(BaseGrit.Particles * overlay.Grit), WindVel = BaseGrit.WindVel * overlay.Wind };
        if (Zenith is { } zenith && overlay.Clouded(zenith) is var greyed && greyed != zenith)
            (Zenith, ClearZenith) = (greyed, zenith);
        foreach (var name in new List<string>(_zones.Keys))
        {
            var z = _zones[name];
            float sun = z.SunDiffuse * overlay.Sun, ambient = z.SunAmbient * overlay.Ambient;
            // The original's world light follows the same pair, so the faithful path dims by the same share.
            float before = z.SunAmbient + (z.SunDiffuse * SunIncidence);
            float light = before > 0f ? z.WorldLight * (ambient + (sun * SunIncidence)) / before : z.WorldLight;
            var fog = overlay.Dust && dust is { } d ? Dusted(z, d) : overlay.Clouded(z.FogColor);
            if (overlay.Dust)
                _clearZones[name] = z;
            _zones[name] = z with
            {
                FogColor = fog,
                ClearFog = fog == z.FogColor ? null : z.FogColor,
                FogNear = z.FogNear * overlay.FogRange,
                FogFar = z.FogFar * overlay.FogRange,
                FogLow = z.FogLow * overlay.FogAltitude,
                FogHigh = z.FogHigh * overlay.FogAltitude,
                WorldLight = Mathf.Clamp(light, MinWorldLight, 1f),
                SunDiffuse = sun,
                SunAmbient = ambient,
                SunColorDiffuse = z.SunColorDiffuse * overlay.Tint,
            };
        }
        // Kept, as the light and the wind's sound read it every frame.
        if (overlay.Dust && kind == BiomeProfile.WeatherKind.Sandstorm && WeatherCeiling is { } top)
            DustLayer = (_zones.Values.First(z => z.FogHigh == top).FogLow, top, overlay.DustSight);
        WindStatic *= overlay.Wind;
        WindRandomMaxSpeed *= overlay.Wind;
        Log.Info("world", $"weather: {BiomeProfile.NameOf(kind)} over the sky, fog range x{overlay.FogRange:0.###}, fog band x{overlay.FogAltitude:0.###}, sun x{overlay.Sun:0.###}, ambient x{overlay.Ambient:0.###}, wind x{overlay.Wind:0.###}, cover {overlay.Cover:0.###}, deck {overlay.Deck:0.###}, rain {overlay.Rain:0.###}, lightning {overlay.Lightning:0.###}, grit {overlay.Grit:0.###}{(overlay.Dust && dust is { } c ? $", dust {c.ToHtml(false)}" : string.Empty)}");
    }

    /// <summary><paramref name="zone"/>'s record for an eye a share <paramref name="climbed"/> of the way out through the top
    /// of the dust layer. The sun, the ambient and the world light run from the dust's dimmed, tinted ones at 0 to the
    /// sky's own at 1. The fog stays the dust's. Without a dust record it is the zone itself.</summary>
    public ZoneWeather Climbed(string zone, float climbed)
    {
        var dusty = Zone(zone);
        if (climbed <= 0f || !_clearZones.TryGetValue(zone, out var own))
            return dusty;
        // From the sky's own, so an eye over the layer gets it to the bit.
        float inside = 1f - MathF.Min(climbed, 1f);
        return dusty with
        {
            SunDiffuse = Mathf.Lerp(own.SunDiffuse, dusty.SunDiffuse, inside),
            SunAmbient = Mathf.Lerp(own.SunAmbient, dusty.SunAmbient, inside),
            SunColorDiffuse = own.SunColorDiffuse.Lerp(dusty.SunColorDiffuse, inside),
            WorldLight = Mathf.Lerp(own.WorldLight, dusty.WorldLight, inside),
        };
    }

    /// <summary>The share of the sun's light reaching an eye at <paramref name="height"/> metres through the dust layer,
    /// for a sun <paramref name="elevation"/> radians up. The dust is summed upward from the eye as the shaders sum it
    /// (<c>csky_mist_above</c>), along the slant. It is 1 over the layer and with none.</summary>
    public float SunThroughDust(float height, float elevation)
    {
        if (DustLayer is not var (bottom, top, sight))
            return 1f;
        float depth = MathF.Max(top - bottom, 1f), thin = Math.Clamp(top - height, 0f, depth);
        float above = MathF.Max(top - depth - height, 0f) + (thin * thin / (2f * depth));
        return MathF.Exp(-3f / sight * above / MathF.Max(MathF.Sin(elevation), 0.05f));
    }

    /// <summary>The volumetric clouds' look over this sky, whose own mission draws a cloud <paramref name="deck"/> or none.
    /// A kind laid over the sky picks it. With none laid, the mission's own precipitation is the storm.</summary>
    public CloudLook CloudLookOver(bool deck)
    {
        if (Cloudless)
            return CloudLook.None;
        bool storm = Kind is BiomeProfile.WeatherKind.Authored or BiomeProfile.WeatherKind.Light ? Precip != null : Kind == BiomeProfile.WeatherKind.Storm;
        return storm ? CloudLook.Storm : deck || Overlaid.Deck > 0f ? CloudLook.Deck : CloudLook.Scattered;
    }

    /// <summary>One zone's weather ("zone1"/"zone2"/"zone3"), fog, world light and sun bearing;
    /// <see cref="NoFog"/> if the zone is absent. Callers should pass a <see cref="ResolveZone"/>
    /// result rather than a raw request.</summary>
    public ZoneWeather Zone(string zone) => _zones.TryGetValue(zone, out var z) ? z : NoFog;

    /// <summary>Whiteout opacity 0..1 at a given altitude: a symmetric trapezoid across the
    /// cloud band (user-observed in-game). Clear sight (0) at BOTTOM and TOP, ramping
    /// linearly to a fully-opaque core (1, the plane is no longer visible) that is THICKNESS
    /// deep and centred on the band's midpoint. THICKNESS is the depth of that opaque core, not
    /// an edge transition, so C1/IA1 (970–1124, ±30) is clear at 970/1124 and total in
    /// 1032–1062, with linear ramps between.</summary>
    public float WhiteoutAmount(float altitude)
    {
        if (!HasCloudBand || altitude <= CloudBottom || altitude >= CloudTop)
            return 0f;
        float mid = CloudBandCentre;
        float coreHalf = CloudThickness * 0.5f;       // half-depth of the opaque core, centred on mid
        float dist = MathF.Abs(altitude - mid);
        if (dist <= coreHalf)
            return 1f;
        float ramp = (CloudTop - CloudBottom) * 0.5f - coreHalf; // core edge → band edge
        return ramp > 1e-3f ? Mathf.Clamp(1f - (dist - coreHalf) / ramp, 0f, 1f) : 1f;
    }

    /// <summary>The colour the whiteout paints at a given altitude, or null when the mission
    /// authors no <c>CLOUD_COVER</c> colour: <see cref="CloudBottomColor"/> lerping to
    /// <see cref="CloudTopColor"/> by altitude across the band, decoded from <c>FUN_0042ee40</c>
    /// (docs/formats/weather/atmosphere.md). Not a deck-mesh face tint or a skydome grade; see
    /// that page for why.</summary>
    public Color? WhiteoutColor(float altitude)
    {
        if (CloudTopColor is not { } top)
            return CloudBottomColor;
        if (CloudBottomColor is not { } bottom)
            return top;
        if (!HasCloudBand)
            return top;
        return bottom.Lerp(top, Mathf.Clamp((altitude - CloudBottom) / (CloudTop - CloudBottom), 0f, 1f));
    }

    /// <summary>The camera's per-frame weather state (the binary's camera state 1/2/3): 1 by
    /// default; 2 at or above <see cref="CloudCoreBottom"/>; 3 when <paramref name="fogZoneArmed"/>
    /// and the camera sits inside any of <paramref name="volumes"/>'s authored shape. State 3
    /// takes precedence, matching the binary's assignment order, though this never arbitrates in
    /// shipped data. Exposed but consumed by nothing yet; <c>WeatherRig.Tick</c> publishes it per
    /// camera each frame.</summary>
    public int CameraWeatherState(
        Vector3 cameraPosition, bool fogZoneArmed, IReadOnlyList<FogVolumeBox> volumes)
    {
        int state = HasCloudBand && cameraPosition.Y >= CloudCoreBottom ? 2 : 1;
        if (fogZoneArmed)
            foreach (var volume in volumes)
                if (volume.Contains(cameraPosition))
                    return 3;
        return state;
    }

    /// <summary>The zone a drawn object earns from its own world-space vertical span, the original's
    /// per-object half of the zone gate (<c>FUN_00489f60</c>). It is 1 wholly below the band's
    /// midpoint, 2 wholly above it, -1 when it straddles the midpoint or the mission authors no
    /// band. A -1 object is ungated, drawn at every camera state. The threshold is the MIDPOINT,
    /// not the opaque core's edge the camera's own state flips at.
    /// Decode: docs/formats/weather/atmosphere.md.</summary>
    public int ObjectZone(float minY, float maxY)
    {
        if (!HasCloudBand)
            return -1;
        float centre = CloudBandCentre;
        if (maxY < centre)
            return 1;
        return centre < minY ? 2 : -1;
    }

    /// <summary>The same verdict for an object whose world extent is <paramref name="span"/>, with
    /// the original's own first arm ahead of the band. An object standing in an armed <c>fvol</c>
    /// volume is zone 3 whatever its altitude, which keeps it drawn for a camera in that volume.
    /// Precedence and inputs match <see cref="CameraWeatherState"/>.</summary>
    public int ObjectZone(Aabb span, bool fogZoneArmed, IReadOnlyList<FogVolumeBox> volumes)
    {
        if (fogZoneArmed)
        {
            var centre = span.GetCenter();
            foreach (var volume in volumes)
                if (volume.Contains(centre))
                    return 3;
        }

        return ObjectZone(span.Position.Y, span.Position.Y + span.Size.Y);
    }

    // A zone's fog colour under a sandstorm's dust. A day zone takes the dust colour. A night zone takes its hue at no
    // more than the night fog's own luminance, in sRGB and in linear. Both night tests then read it as they did.
    private static Color Dusted(ZoneWeather zone, Color dust)
    {
        if (zone.Night != true)
            return dust;
        static float Linear(Color c) => Overlay.Luminance(c.SrgbToLinear());
        float scale = MathF.Min(1f, Overlay.Luminance(zone.FogColor) / MathF.Max(Overlay.Luminance(dust), 1e-4f));
        var dark = new Color(dust.R * scale, dust.G * scale, dust.B * scale, zone.FogColor.A);
        // sRGB to linear is convex, so a hue darkened to equal sRGB luminance can still read brighter in linear.
        while (Linear(dark) > Linear(zone.FogColor))
            dark = new Color(dark.R * 0.97f, dark.G * 0.97f, dark.B * 0.97f, dark.A);
        return dark;
    }

    private static float WorldLightFactor(ZrdrDict zone)
    {
        float diffuse = zone.List("SUNLIGHT_DIFFUSE") is { Count: >= 1 } sd && sd[0] is float dv ? dv : 1f;
        float ambient = zone.List("SUNLIGHT_AMBIENT") is { Count: >= 1 } sa && sa[0] is float av ? av : 0f;
        return Mathf.Clamp(ambient + diffuse * SunIncidence, MinWorldLight, 1f);
    }

    // One SUNLIGHT_* scalar carried through uncollapsed, for the lighting that drives a real sun
    // from it rather than the fullbright brightness scalar WorldLightFactor folds it into.
    private static float SunlightScalar(ZrdrDict zone, string key, float fallback)
        => zone.List(key) is { Count: >= 1 } list && list[0] is float v ? v : fallback;

    // The zone's `SUNLIGHT_ORIENTATION` as Godot euler RADIANS, ready to assign
    // straight to a DirectionalLight3D's `Rotation`, see
    // ZoneWeather.SunOrientation for why no axis conversion is needed. The data is
    // degrees; the binary multiplies by the same 0.017453292. Absent (or short) → the binary's
    // own default, pitch −π/2: straight down.
    private static Vector3 SunOrientationOf(ZrdrDict zone)
    {
        if (zone.List("SUNLIGHT_ORIENTATION") is not { Count: >= 2 } so
            || so[0] is not float pitch || so[1] is not float yaw)
            return new Vector3(-Mathf.Pi * 0.5f, 0f, 0f);
        // ROLL is optional in shape but present install-wide (always 0). A directional light is
        // rotationally symmetric about its own beam, so roll cannot change the shading, it is
        // carried anyway rather than dropped, so the record holds what the file holds.
        float roll = so.Count >= 3 && so[2] is float r ? r : 0f;
        return new Vector3(Mathf.DegToRad(pitch), Mathf.DegToRad(yaw), Mathf.DegToRad(roll));
    }

    // The file's own per-zone block names, in FILE ORDER (docs/formats/weather.md). ResolveZone
    // falls back along this order, so it must come from this raw walk, not ZrdrDict, which is a
    // Dictionary and does not preserve it. "ZONE" + digits only: the SW_ZONE* software-renderer
    // twins must never enter the selectable set.
    private static List<string> ZoneKeys(List<object?> inner)
    {
        var keys = new List<string>();
        for (int i = 0; i + 1 < inner.Count; i++)
            if (inner[i] is string s && inner[i + 1] is List<object?>
                && s.StartsWith("ZONE", StringComparison.OrdinalIgnoreCase)
                && s.Length > 4 && char.IsDigit(s[4])
                && !keys.Exists(k => k.Equals(s, StringComparison.OrdinalIgnoreCase)))
                keys.Add(s);
        return keys;
    }

    // key → the immediately following scalar in a flat alternating list
    // (CLOUD_COVER: "TOP", 1124, "BOTTOM", 970, …).
    private static float ScalarAfter(List<object?> list, string key)
    {
        for (int i = 0; i + 1 < list.Count; i++)
            if (list[i] is string s && s.Equals(key, StringComparison.OrdinalIgnoreCase)
                && list[i + 1] is float f)
                return f;
        return 0f;
    }

    // key → the immediately following string (precipitation: "TYPE", "SNOW", …). Null if absent.
    private static string? StringAfter(List<object?> list, string key)
    {
        for (int i = 0; i + 1 < list.Count; i++)
            if (list[i] is string s && s.Equals(key, StringComparison.OrdinalIgnoreCase)
                && list[i + 1] is string v)
                return v;
        return null;
    }

    // key → the immediately following 2-vector (precipitation: "ALPHA_GRADIENT", [0.5, 0.0]).
    private static Vector2 Vec2After(List<object?> list, string key)
    {
        for (int i = 0; i + 1 < list.Count; i++)
            if (list[i] is string s && s.Equals(key, StringComparison.OrdinalIgnoreCase)
                && list[i + 1] is List<object?> v && v.Count >= 2
                && v[0] is float x && v[1] is float y)
                return new Vector2(x, y);
        return Vector2.Zero;
    }

    // key → the immediately following 3-vector (WIND: "STATIC_VELOCITY", [0, 2, 0], …).
    private static Vector3 Vec3After(List<object?> list, string key)
    {
        for (int i = 0; i + 1 < list.Count; i++)
            if (list[i] is string s && s.Equals(key, StringComparison.OrdinalIgnoreCase)
                && list[i + 1] is List<object?> v && v.Count >= 3
                && v[0] is float x && v[1] is float y && v[2] is float z)
                return new Vector3(x, y, z);
        return Vector3.Zero;
    }

    // key → the immediately following list value in a flat alternating block
    // (CLOUD_COVER: "TOP_COLOR", [192, 192, 192], …). Null if the key is absent.
    private static List<object?>? ListAfter(List<object?> list, string key)
    {
        for (int i = 0; i + 1 < list.Count; i++)
            if (list[i] is string s && s.Equals(key, StringComparison.OrdinalIgnoreCase)
                && list[i + 1] is List<object?> v)
                return v;
        return null;
    }

    // A weather.json colour triple, normalized to 0..1. Two encodings coexist: normalized
    // floats (C1 FOG_COLOR 0.69) and integer RGB (C4 FOG_COLOR [192,192,192]; every
    // TOP_COLOR/BOTTOM_COLOR). Any component strictly > 1 means the whole triple is 0–255 and
    // is divided by 255, verified unambiguous across all weather.json (the only 1.0-bearing
    // colour is a float sky-fog [0.80,0.84,1.0], whose max is exactly 1, so it stays a float).
    // These are DX7 sRGB framebuffer values; GameSession converts them to linear for the shader.
    private static Color? ParseColor(List<object?>? list)
    {
        if (list is not { Count: >= 3 } || list[0] is not float r || list[1] is not float g || list[2] is not float b)
            return null;
        float scale = r > 1f || g > 1f || b > 1f ? 1f / 255f : 1f;
        return new Color(r * scale, g * scale, b * scale);
    }

    // Whether overlay rain falls from the cloud layer, the sky naming no band of its own.
    private bool LaidLayer() => !HasCloudBand && RainLaid && CloudLayer != null;

    // The band the weather stands in: PrecipBand, but a laid cloud layer whole, heads included.
    private (float Bottom, float Top) WeatherBand() => LaidLayer() ? CloudLayer!.Value : (CloudBottom, CloudTop);

    // The precipitation block (TYPE SNOW|RAIN, COLOR, WIND_DIR, WIND_VEL, GRAVITY, [PARTICLES],
    // ALPHA_GRADIENT) sits at the END of the root dict, after SHADOW_ANGLES, as bare-scalar
    // top-level siblings, so it's walked raw from `inner` (like CLOUD_COVER/WIND), not via the
    // dict (which drops a key's value when it's a bare scalar rather than a list). The keys are
    // unique at inner's top level (FOG_COLOR/SUNLIGHT_* live inside the nested zone sub-lists,
    // which the flat walkers never descend into), so each first-match is the right one.
    private void ParsePrecip(List<object?> inner)
    {
        string? type = StringAfter(inner, "TYPE");
        PrecipKind kind;
        if (string.Equals(type, "RAIN", StringComparison.OrdinalIgnoreCase)) kind = PrecipKind.Rain;
        else if (string.Equals(type, "SNOW", StringComparison.OrdinalIgnoreCase)) kind = PrecipKind.Snow;
        else return; // no TYPE (most missions) or an unknown type → no precipitation
        Precip = new PrecipData(
            kind,
            ParseColor(ListAfter(inner, "COLOR")) ?? new Color(0.5f, 0.5f, 0.5f),
            WindDir: ScalarAfter(inner, "WIND_DIR"),
            WindVel: ScalarAfter(inner, "WIND_VEL"),
            Gravity: ScalarAfter(inner, "GRAVITY"),
            Particles: (int)ScalarAfter(inner, "PARTICLES"), // absent (SNOW) → 0
            AlphaGradient: Vec2After(inner, "ALPHA_GRADIENT"));
    }

    /// <summary>One zone's fog, world light, uncollapsed SUNLIGHT pair, colours and sun bearing, which the
    /// original's zone-apply writes together (docs/formats/weather.md). <see cref="SunOrientation"/> is
    /// a <see cref="DirectionalLight3D"/> <c>Rotation</c> in radians. ⚠ It is the shading direction,
    /// not the <c>sun</c> billboard's position. Docs: docs/org/vertexLighting.md on <see cref="SunBicolored"/>.
    /// Not authored: <see cref="Moonlit"/> (<see cref="SetMoonlit"/>), <see cref="Night"/> (<see cref="SetNight"/>)
    /// and <see cref="ClearFog"/>, the authored fog colour where a weather kind's cloud greyed <see cref="FogColor"/>.</summary>
    public readonly record struct ZoneWeather(Color FogColor, float FogNear, float FogFar, float FogLow, float FogHigh, float ClipFar, float WorldLight, Vector3 SunOrientation, float SunDiffuse, float SunAmbient, Color SunColorDiffuse, Color SunColorAmbient, bool SunBicolored = false, bool Moonlit = false, bool? Night = null, Color? ClearFog = null);

    /// <summary>The mission's precipitation, from the bare-scalar block at the end of
    /// weather.json. Only some missions carry one; C1/C5 IA1 have none. Consumed by
    /// <see cref="Effects.Precipitation"/>. <see cref="WindDir"/>/<see cref="WindVel"/> are the
    /// precipitation's own drift, separate from the cloud <c>WIND</c> block above;
    /// <see cref="Gravity"/> is a fall-rate multiplier in the data's own units. Field-by-field
    /// detail: docs/formats/weather/atmosphere.md.</summary>
    public readonly record struct PrecipData(
        PrecipKind Kind, Color Color, float WindDir, float WindVel,
        float Gravity, int Particles, Vector2 AlphaGradient);

    /// <summary>One weather kind's record in <c>data/weather_kinds.json</c>: factors on whatever sky it is laid over. So
    /// one record works at every time of day and on every biome. A key left out keeps the sky as it is, which makes light cloud the
    /// empty record. Every value is a TUNE. Read by <see cref="ApplyOverlay"/> and the cloud, rain and dust draws.</summary>
    public sealed record Overlay
    {
        /// <summary>The committed table, read through Godot so it reaches the pck in an exported build.</summary>
        public const string DefaultPath = "res://data/weather_kinds.json";

        /// <summary>The lowest luminance (sRGB) <see cref="Clouded"/> dims a brighter colour to. The night tests cut at
        /// 0.25 (<c>WeatherRig.IsNightZone</c>) and at a linear 0.0508 (<c>csky_night_fog</c>), which a grey of 0.25 gives.</summary>
        public const float DayFloor = 0.35f;

        /// <summary>TUNE: a night's <see cref="RainLight"/>. A day streak stands darker than the fog; under a near-black
        /// sky that streak is lost, so night rain stands a little lighter than it.</summary>
        public const float NightRainLight = 2.2f;

        // The night tests' cut, WeatherRig's NightFogLuminance. A colour from here up to the floor is greyed and not dimmed.
        private const float NightLuminance = 0.25f;

        private static readonly JsonSerializerOptions Json = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        };

        private static IReadOnlyDictionary<BiomeProfile.WeatherKind, Overlay>? _table;

        /// <summary>The record that changes nothing: light cloud on a biome, as authored on a chapter.</summary>
        public static Overlay Identity { get; } = new();

        /// <summary>The scattered clouds' cover in steps over the sky's own: 0 is cloudless and 1 the sky's own.
        /// Each unit past 1 adds <see cref="CloudShadowPattern.CoverStep"/> of coverage (<see cref="CloudShadowPattern.Tune.Covered"/>).</summary>
        public float Cover { get; init; } = 1f;

        /// <summary>A closed overcast deck under the scattered clouds, as a multiple of a deck chapter's density: 0 draws none.
        /// A denser deck is darker from below, and any deck shades the ground whole.</summary>
        public float Deck { get; init; }

        /// <summary>A factor on each zone's fog near and far.</summary>
        public float FogRange { get; init; } = 1f;

        /// <summary>A factor on each zone's fog altitude band. Its top is the ceiling a pilot climbs out of the dust through.</summary>
        public float FogAltitude { get; init; } = 1f;

        /// <summary>A factor on each zone's sun strength.</summary>
        public float Sun { get; init; } = 1f;

        /// <summary>A factor on each zone's ambient light.</summary>
        public float Ambient { get; init; } = 1f;

        /// <summary>A factor on the steady wind and its gusts' top speed.</summary>
        public float Wind { get; init; } = 1f;

        /// <summary>Rainfall, 0 for none, 1 for the original's rain field.</summary>
        public float Rain { get; init; }

        /// <summary>Lightning strikes a minute, 0 for none.</summary>
        public float Lightning { get; init; }

        /// <summary>The share of the fog and zenith colours greyed under the kind's cloud, 0 to 1 (<see cref="Clouded"/>).</summary>
        public float FogGrey { get; init; }

        /// <summary>A factor on the fog and zenith colours' brightness under the kind's cloud, at most 1 (<see cref="Clouded"/>).</summary>
        public float FogDim { get; init; } = 1f;

        /// <summary>The overlay rain's streak colour as a multiple of the fog colour, so the fall takes the zone's light.
        /// 0 keeps the original's unlit grey. A mission's own rain never reads it.</summary>
        public float RainLight { get; init; }

        /// <summary>Blowing grit, 0 for none, 1 for a sandstorm's.</summary>
        public float Grit { get; init; }

        /// <summary>How far a pilot sees inside the kind's dust layer, metres: 95 % of the light is gone at it. 0 lays no
        /// dust. The layer stands in the zone's overlaid fog band (<see cref="DustLayer"/>).</summary>
        public float DustSight { get; init; }

        /// <summary>Whether the kind lays dust: a zone's fog takes the biome's dust colour (<see cref="BiomeProfile.SkyTune.DustColour"/>).</summary>
        public bool Dust => DustSight > 0f;

        /// <summary>A factor on the sun's colour, three channels.</summary>
        public IReadOnlyList<float> SunTint { get; init; } = new[] { 1f, 1f, 1f };

        /// <summary><see cref="SunTint"/> as a colour.</summary>
        public Color Tint => new(SunTint[0], SunTint[1], SunTint[2]);

        /// <summary>Whether laying this record changes nothing.</summary>
        public bool IsIdentity => Cover == 1f && Deck == 0f && FogRange == 1f && FogAltitude == 1f && Sun == 1f && Ambient == 1f && Wind == 1f
            && Rain == 0f && Lightning == 0f && Grit == 0f && !Dust && SunTint.All(c => c == 1f)
            && FogGrey == 0f && FogDim == 1f && RainLight == 0f;

        /// <summary>The luminance of an sRGB colour as the night tests weigh it.</summary>
        public static float Luminance(Color srgb) => (0.2126f * srgb.R) + (0.7152f * srgb.G) + (0.0722f * srgb.B);

        /// <summary>The committed table's record of <paramref name="kind"/>, read once; <see cref="Identity"/> for as authored.</summary>
        public static Overlay Of(BiomeProfile.WeatherKind kind)
        {
            if (kind == BiomeProfile.WeatherKind.Authored)
                return Identity;
            _table ??= Parse(Godot.FileAccess.GetFileAsString(DefaultPath));
            return _table[kind];
        }

        /// <summary>The table in <paramref name="json"/>: one record per kind but as authored, keyed by its name. A kind left
        /// out, an unknown key, a light cloud record that changes anything, or a tint not of three throws <see cref="JsonException"/>.</summary>
        public static IReadOnlyDictionary<BiomeProfile.WeatherKind, Overlay> Parse(string json)
        {
            var doc = JsonSerializer.Deserialize<Dictionary<string, Overlay>>(json, Json) ?? throw new JsonException("no weather kinds");
            var table = new Dictionary<BiomeProfile.WeatherKind, Overlay>();
            foreach (var (name, record) in doc)
            {
                if (BiomeProfile.KindNamed(name) is not { } kind || kind == BiomeProfile.WeatherKind.Authored || record.SunTint.Count != 3
                    || record.FogGrey is < 0f or > 1f || record.FogDim is <= 0f or > 1f || record.DustSight < 0f)
                {
                    throw new JsonException($"weather kinds: '{name}' is not a kind of weather with a sun tint of three, a fog grey from 0 to 1, a fog dim over 0 up to 1 and no negative dust sight");
                }
                table[kind] = record;
            }
            if (Enum.GetValues<BiomeProfile.WeatherKind>().Any(k => k != BiomeProfile.WeatherKind.Authored && !table.ContainsKey(k))
                || !table[BiomeProfile.WeatherKind.Light].IsIdentity)
            {
                throw new JsonException("weather kinds: every kind but authored has a record, and light cloud's changes nothing");
            }
            return table;
        }

        /// <summary><paramref name="fog"/>, a mission's <c>FOG_STATE</c>, under this kind: the factors
        /// <see cref="ApplyOverlay"/> lays on a zone, on the fields the event carries. Its colour goes through
        /// <see cref="Clouded"/>, so a written day fog stays day and a night one night. No dust is laid, since no chapter flies a sandstorm.</summary>
        public AnimRuntime.FogStateChange Over(AnimRuntime.FogStateChange fog) => IsIdentity ? fog : fog with
        {
            Color = fog.Color is { } c ? Clouded(c) : null,
            Range = fog.Range * FogRange,
            Altitude = fog.Altitude * FogAltitude,
        };

        /// <summary><see cref="RainLight"/> by day, and <see cref="NightRainLight"/> under a night sky. 0 stays 0.</summary>
        public float RainLightUnder(bool night) => night && RainLight > 0f ? NightRainLight : RainLight;

        /// <summary><paramref name="colour"/> (sRGB) under this kind's cloud: greyed by <see cref="FogGrey"/> toward its own
        /// luminance, then dimmed by <see cref="FogDim"/>. A day colour is dimmed no lower than <see cref="DayFloor"/>,
        /// so a day fog stays day. No colour gets brighter, so a night fog stays night. Alpha is kept.</summary>
        public Color Clouded(Color colour)
        {
            if (FogGrey == 0f && FogDim == 1f)
                return colour;
            return CloudedSky(colour, colour);
        }

        /// <summary>A painted sky's <paramref name="texel"/> (sRGB) under this kind's cloud, in a zone whose fog colour is
        /// <paramref name="fog"/>. It is greyed by <see cref="FogGrey"/> and dimmed by <see cref="SkyDim"/> of that fog. So sky
        /// painted in the fog's colour stays in it, and no texel gets brighter. The dome's shader twin is
        /// <c>SceneShaders.DeckSkyLines</c>.</summary>
        public Color CloudedSky(Color texel, Color fog)
        {
            float lum = Luminance(texel), dim = SkyDim(fog);
            var grey = texel.Lerp(new Color(lum, lum, lum), FogGrey);
            return new Color(grey.R * dim, grey.G * dim, grey.B * dim, texel.A);
        }

        /// <summary>The factor <see cref="Clouded"/> puts on the brightness of <paramref name="fog"/> (sRGB), at most 1.</summary>
        public float SkyDim(Color fog)
        {
            float lum = Luminance(fog);
            return lum >= NightLuminance ? MathF.Max(FogDim, MathF.Min(DayFloor / lum, 1f)) : FogDim;
        }
    }
}
