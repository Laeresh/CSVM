using CSVM.Effects;
using CSVM.Mech3;
using CSVM.Mech3.City;
using CSVM.Mech3.Vegetation;
using CSVM.Session.World;
using CSVM.Utils;
using Godot;

namespace CSVM.Launch;

/// <summary>The global shader parameters of the process, registered by the launcher before any material
/// is built. ⚠ Call each method once per process: a second registration of a name is an error, so a
/// rebuild sets the values instead.
/// Module entry: docs/architecture/Launch.md on src/Launch/ShaderGlobals.cs.</summary>
internal static class ShaderGlobals
{
    /// <summary>The parameters whose defaults hold whatever the launch asks for.</summary>
    public static void Register()
    {
        // The distance-fog params SceneBuilder's shaders reference. The defaults are a
        // no-op until --fly's weather.json overrides them.
        RenderingServer.GlobalShaderParameterAdd("csky_fog_color",
            RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(0.69f, 0.69f, 0.69f));
        RenderingServer.GlobalShaderParameterAdd("csky_fog_range",
            RenderingServer.GlobalShaderParameterType.Vec2, new Vector2(1e8f, 1e9f));
        RenderingServer.GlobalShaderParameterAdd("csky_fog_alt",
            RenderingServer.GlobalShaderParameterType.Vec2, new Vector2(1e8f, 1e9f));
        // The volumetric clouds' altitude-split fog (Session/World/VolumetricClouds.cs); a zero layer leaves it off.
        RenderingServer.GlobalShaderParameterAdd(CloudShadow.FogParam,
            RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        // A generated biome's valley mist (Session/World/BiomeSky.cs); zero draws none.
        RenderingServer.GlobalShaderParameterAdd(BiomeSky.MistParam,
            RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(BiomeSky.MistFloorParam,
            RenderingServer.GlobalShaderParameterType.Vec4, Vector4.Zero);
        RenderingServer.GlobalShaderParameterAdd(BiomeSky.MistGroundParam,
            RenderingServer.GlobalShaderParameterType.Sampler2D, BiomeSky.NoMistGround);
        RenderingServer.GlobalShaderParameterAdd(BiomeSky.MistGroundRectParam,
            RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0f, 0f, 1f, 1f));
        // A chapter's dome under a weather kind's deck (SkyStage.BuildDomes); the default greys and dims nothing.
        RenderingServer.GlobalShaderParameterAdd(SkyStage.DeckSkyParam,
            RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0f, 1f, 1e8f, 1e9f));
        // The fullbright world's per-mission brightness from the weather's SUNLIGHT. The default
        // is fullbright (no darkening), for static views and missions without weather. A flight
        // sets it from WeatherState.WorldLight.
        RenderingServer.GlobalShaderParameterAdd("csky_world_light",
            RenderingServer.GlobalShaderParameterType.Float, 1.0f);
        // The per-view table beside them, empty, so every shader reads the four above until a
        // splitscreen pane's zone differs from the first one's.
        FogViewTable.RegisterGlobals();
        // The fog volumes' planes and zone fog, for the Enhanced view of a volume from outside.
        WeatherRig.RegisterGlobals();
        // The same SUNLIGHT uncollapsed, for the cloud cards and the enhanced billboard grades
        // (docs/org/vertexLighting.md). The defaults, ambient 1 and diffuse 0, draw a card as
        // authored in a view without mission weather.
        RenderingServer.GlobalShaderParameterAdd("csky_sun_dir",
            RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(0f, 1f, 0f));
        RenderingServer.GlobalShaderParameterAdd("csky_sun_light",
            RenderingServer.GlobalShaderParameterType.Vec2, new Vector2(1f, 0f));
        // The same pair with its colours (WeatherRig.SunVertexLight), which the faithful aircraft
        // reads. SetupLighting replaces these registration defaults with the day pair.
        RenderingServer.GlobalShaderParameterAdd("csky_sun_ambient_rgb",
            RenderingServer.GlobalShaderParameterType.Vec3, Vector3.One);
        RenderingServer.GlobalShaderParameterAdd("csky_sun_diffuse_rgb",
            RenderingServer.GlobalShaderParameterType.Vec3, Vector3.Zero);
        // The Danger Zone photograph's ambient half for its own pilot (WeatherRig.PhotographFill);
        // ambient 1 fills to 1, so the default agrees with the ambient default above.
        RenderingServer.GlobalShaderParameterAdd("csky_sun_fill_rgb",
            RenderingServer.GlobalShaderParameterType.Vec3, Vector3.One);
        // The Enhanced cockpit interior's fill below its floor (WeatherRig.InteriorLift), none until a zone apply writes it.
        RenderingServer.GlobalShaderParameterAdd(ShaderText.InteriorLiftParam,
            RenderingServer.GlobalShaderParameterType.Vec3, Vector3.Zero);
        // The world sampler's mip LOD bias. 0 is the original's own device default, so a chapter
        // authoring no MipBias renders exactly as it did (docs/org/textures.md).
        RenderingServer.GlobalShaderParameterAdd("csky_mip_bias",
            RenderingServer.GlobalShaderParameterType.Float, 0.0f);
    }

    /// <summary>The parameters that follow the graphics mode, and those the world's effects bring. Call it
    /// once the mode is resolved.</summary>
    public static void RegisterGraded()
    {
        // The clutter fade's squared distance scale, 0 when the fade is off. Enhanced mode pushes
        // the fade out with the fog and further by the View Distance (ClutterFadeScaleSq).
        float clutterFadeScaleSq = EnhancedLook.ClutterFadeScaleSq();
        RenderingServer.GlobalShaderParameterAdd(EffectsLevel.ShaderParam,
            RenderingServer.GlobalShaderParameterType.Float, clutterFadeScaleSq);
        EffectsLevel.RegisteredScaleSq = clutterFadeScaleSq;
        string clutterFarFade = EffectsLevel.ClutterFarFadeEnabled() ? "true" : "false";
        Log.Info("world", $"clutter fade: {EffectsLevel.FadeKey}={clutterFarFade} {EffectsLevel.Key}={Config.GetString(EffectsLevel.Key, EffectsLevel.Default)} scale_sq={clutterFadeScaleSq}");
        // The animated world's LIGHT_STATE point lights. Defaults to an empty set, so a session
        // with no lit animations renders exactly as it did before they existed.
        WorldLights.RegisterGlobals();
        VegetationBeams.RegisterGlobals();
        // Registered before the --dump-* branches, which build materials of their own.
        // Registering after them left every dump run emitting a missing-global error.
        ShaderTime.RegisterGlobal();
        Ocean.RegisterGlobal();
        TerrainShadow.RegisterGlobals();
        CloudShadow.RegisterGlobals();
        CityGround.RegisterGlobal();
    }
}
