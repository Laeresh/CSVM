using CSVM.Utils;
using Godot;

namespace CSVM.Effects;

/// <summary>
/// Godot's real-time global illumination over the Enhanced world, behind the Global Illumination option
/// (<see cref="GlobalIlluminationSetting"/>): SDFGI plus SSIL. SDFGI is the engine's cascaded signed-distance-field GI over the static world the
/// session builds, with no bake. Sunlit ground bounces into building shadow and the sky light is
/// occluded under eaves and in streets. SSIL is the screen-space indirect light that fills what the
/// cascades are too coarse for. Both are plain Environment switches, so this only sets them with
/// cascades sized for a 16 km chapter; the faithful path never reads it.
/// </summary>
internal static class GlobalIllumination
{
    // Eight cascades at a 1.5 m finest cell reach about 24 km, the span of a chapter from altitude.
    private const int Cascades = 8;
    private const float MinCellSizeM = 1.5f;
    private const float BounceFeedback = 0.5f;
    private const float SsilRadiusM = 20f;
    private const float SsilIntensity = 1.0f;

    /// <summary>Gets or sets SDFGI's energy, the zone tune's <see cref="ZoneLighting.SdfgiEnergy"/> as the
    /// last zone apply resolved it, so an Environment switched on later takes it too.</summary>
    public static float Energy { get; set; } = ZoneLighting.Default.SdfgiEnergy;

    /// <summary>Gets a value indicating whether SDFGI's own sky light stands on the live Environment.
    /// SDFGI then replaces the Environment's flat ambient, so the zone apply writes the tune's
    /// <see cref="ZoneLighting.AmbientFloor"/> fill and self-lit glow as emission globals (<c>WeatherRig</c>).</summary>
    public static bool SkyLightLive { get; private set; }

    /// <summary>Puts <see cref="Energy"/> and <see cref="SkyLightLive"/> back to a fresh process's values.</summary>
    public static void Reset()
    {
        Energy = ZoneLighting.Default.SdfgiEnergy;
        SkyLightLive = false;
    }

    /// <summary>Writes GI onto <paramref name="env"/>: on under Enhanced while the option stands on, a
    /// fresh Environment's values otherwise. The faithful path and the option off read what they
    /// always did.</summary>
    public static void Apply(Godot.Environment env, bool enhanced)
    {
        var fresh = new Godot.Environment();
        bool on = enhanced && GlobalIlluminationSetting.Enabled;
        SkyLightLive = on;
        env.SdfgiEnabled = on;
        env.SdfgiCascades = on ? Cascades : fresh.SdfgiCascades;
        env.SdfgiMinCellSize = on ? MinCellSizeM : fresh.SdfgiMinCellSize;
        // Flat worlds: half the vertical resolution buys horizontal reach.
        env.SdfgiYScale = on ? Godot.Environment.SdfgiyScale.Scale50Percent : fresh.SdfgiYScale;
        // ⚠ Keep occlusion off. In an exported build it paints straight-edged dark squares on the sea once
        // the cascades scroll (#384). The editor build draws none, so only an export shows them.
        env.SdfgiUseOcclusion = false;
        env.SdfgiReadSkyLight = on || fresh.SdfgiReadSkyLight;
        env.SdfgiBounceFeedback = on ? BounceFeedback : fresh.SdfgiBounceFeedback;
        env.SdfgiEnergy = on ? Energy : fresh.SdfgiEnergy;
        env.SsilEnabled = on;
        env.SsilRadius = on ? SsilRadiusM : fresh.SsilRadius;
        env.SsilIntensity = on ? SsilIntensity : fresh.SsilIntensity;
        if (on)
            Log.Info("world", $"global illumination: sdfgi {Cascades} cascades at {MinCellSizeM} m, ssil on");
    }
}
