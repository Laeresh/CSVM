using System;
using System.Collections.Generic;
using CSVM.Display;
using CSVM.Effects;
using CSVM.Extraction;
using CSVM.Flight.Camera;
using CSVM.Flight.Rigs;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.UI.Boards;
using CSVM.Utils;
using Godot;

namespace CSVM.Launch;

/// <summary>The sky over a flown or weathered world, one step of the session build kept for the
/// session. It holds the mission's weather rig and each rig's skydomes and cloud deck. It also
/// holds the ambient cloud field and the sun's lens flare.
/// <see cref="Build"/> reads the <see cref="BuildState"/> and the world builder once. The session
/// ticks <see cref="Weather"/> and <see cref="Flare"/> in its own frame order.
/// Module entry: docs/architecture/Launch.md on src/Launch/SkyStage.cs.</summary>
internal sealed class SkyStage
{
    /// <summary>The shader global a chapter's dome greys by under a weather kind's deck (shaders/csky_atmosphere.gdshaderinc).</summary>
    public const string DeckSkyParam = "csky_deck_sky";

    private const float HorizonScale = 2.5f;

    // The fraction of the camera's far plane the scaled skydome may reach. Past it the dome clips
    // and the clear colour shows through. 0.9 leaves room for the one-frame anchor lag.
    // See HorizonScaleFor.
    private const float HorizonFarFraction = 0.9f;

    // TUNE: the power of the sun's share through a sandstorm's dust the lens flare keeps, the dome's own for the disc's blue.
    private const float DustFlareFade = 2.6f;

    private static readonly string[] InstanceShaderParams =
        { "node_bias", "csky_fog_on", "csky_light_fade", SceneBuilder.OpacityParam };

    private readonly SessionSpec _spec;
    private readonly Node3D _worldRoot;
    private readonly Camera3D _camera;
    private readonly DirectionalLight3D _sun;
    private readonly Godot.Environment? _env;
    private readonly EffectAmbience _ambience;
    private readonly ViewerSet _viewers;
    private readonly IReadOnlyList<PlayerRig> _rigs;
    private readonly Func<IReadOnlyList<Node3D>> _gatedObjects;
    private readonly Node3D? _xrHead;

    // A FOG_STATE raised during the world bootstrap, before the weather rig exists. It is applied
    // once the rig has written its zone, the original's order: the zone first, the event over it.
    private AnimRuntime.FogStateChange? _fogStateBeforeWeather;

    // What the flare was built from, kept so a live graphics switch can build the other rig.
    private TextureArchive? _flareTextures;
    private InterpScripts? _flareInterp;

    /// <summary>The stage over one session's world. The rigs are the session's pane list, read at
    /// each build call. The cloud band's per-object gate moves the gated objects between layers,
    /// read fresh each frame. The stereo path's tracked head is <paramref name="xrHead"/>, null in
    /// a flat session.</summary>
    public SkyStage(SessionSpec spec, Node3D worldRoot, Camera3D camera, DirectionalLight3D sun,
        Godot.Environment? env, EffectAmbience ambience, ViewerSet viewers,
        IReadOnlyList<PlayerRig> rigs, Func<IReadOnlyList<Node3D>> gatedObjects, Node3D? xrHead = null)
    {
        _xrHead = xrHead;
        _spec = spec;
        _worldRoot = worldRoot;
        _camera = camera;
        _sun = sun;
        _env = env;
        _ambience = ambience;
        _viewers = viewers;
        _rigs = rigs;
        _gatedObjects = gatedObjects;
    }

    /// <summary>The mission's weather and its per-rig sky state, null before the first weathered
    /// build and in a mode that builds none.</summary>
    public WeatherRig? Weather { get; private set; }

    /// <summary>The sun's lens flare, null before the world stage built one.</summary>
    public LensFlareRig? Flare { get; private set; }

    /// <summary>The world flare rig, built in place of <see cref="Flare"/> under
    /// <see cref="UsesWorldFlare"/>; null otherwise.</summary>
    public WorldFlareRig? WorldFlare { get; private set; }

    /// <summary>The fogvol.zrd clutter field, null where the world has none.</summary>
    public FogVolumeClutter? CloudField { get; private set; }

    /// <summary>Whether a session draws the world flare rig rather than the screen rig. Stereo always
    /// does, since no canvas layer draws there; a flat session does in Enhanced unless
    /// <c>--screen-flare</c> asks for the screen rig. Chosen at the build and again on a live
    /// graphics switch (<see cref="FollowGraphicsMode"/>), so flat Original always draws the
    /// calibrated screen rig.</summary>
    public static bool UsesWorldFlare(bool stereo, bool enhanced, bool screenAsked) => stereo || (enhanced && !screenAsked);

    /// <summary>TUNE: the share of the sun's decoded flare and wash drawn under a sky of <paramref name="time"/>, null for a
    /// chapter. A biome's dusk and dawn suns stand low in view, and the full wash would bleach every look toward them.</summary>
    public static float GlareOf(Mech3.Generated.BiomeProfile.SkyTime? time) =>
        time is Mech3.Generated.BiomeProfile.SkyTime.Dusk or Mech3.Generated.BiomeProfile.SkyTime.Dawn ? 1f / 3f : 1f;

    /// <summary>Steps whichever flare rig stands. Under a sandstorm its glare first takes the share of the sun reaching
    /// the first eye through the dust (<see cref="WeatherRig.SunThroughDust"/>). The murk then draws no flare.</summary>
    public void TickFlares(double delta)
    {
        if (Weather?.SunThroughDust is { } through)
        {
            float glare = GlareOf(_spec.World.SkyTime) * MathF.Pow(through, DustFlareFade);
            if (Flare != null)
                Flare.Glare = glare;
            if (WorldFlare != null)
                WorldFlare.Glare = glare;
        }
        Flare?.Tick(delta);
        WorldFlare?.Tick(delta);
    }

    /// <summary>Follow a live graphics-mode switch. When the mode now asks for the other flare rig,
    /// the built one is dropped and the other is built. A stereo session never swaps.</summary>
    public void FollowGraphicsMode()
    {
        if (_spec.World.ZeppelinLab)
            ShowDefaultSky();
        if (_flareTextures == null || (WorldFlare != null) == UsesWorldFlare(_xrHead != null, GraphicsMode.Enhanced, _spec.Look.ScreenFlare))
        {
            return;
        }

        Flare?.Drop();
        WorldFlare?.Drop();
        Flare = null;
        WorldFlare = null;
        BuildFlare();
    }

    /// <summary>The world bootstrap's FOG_STATE sink: applied at once over a built rig, held until
    /// the rig has applied its zone otherwise.</summary>
    public void TakeFogState(AnimRuntime.FogStateChange fog)
    {
        if (Weather != null)
            Weather.ApplyFogState(fog);
        else
            _fogStateBeforeWeather = fog;
    }

    /// <summary>The weather step of a chapter world's build, in the modes that draw a sky. It
    /// builds the cloud field, the weather rig with one dome set per rig, then the held
    /// fog. The lens flare follows in every mode, after the domes it anchors to.</summary>
    public void Build(BuildState state, WorldBuilder builder)
    {
        // A global outlives its session: only a biome's own sky with a mist sets it again.
        RenderingServer.GlobalShaderParameterSet(BiomeSky.MistParam, Vector4.Zero);
        RenderingServer.GlobalShaderParameterSet(BiomeSky.MistFloorParam, Vector4.Zero);
        RenderingServer.GlobalShaderParameterSet(BiomeSky.MistGroundParam, BiomeSky.NoMistGround);
        if (_spec.World.ZeppelinLab)
        {
            ShowDefaultSky();
            return;
        }
        // The Environment outlives its session, and a zone apply writes its colour into a panorama alone.
        if (GraphicsMode.Enhanced && _env?.Sky?.SkyMaterial is ProceduralSkyMaterial)
            _env.Sky = new Sky { SkyMaterial = new PanoramaSkyMaterial() };
        else if (!GraphicsMode.Enhanced && _env?.Sky?.SkyMaterial is PanoramaSkyMaterial)
            ShowDefaultSky(); // a biome flown before this session painted it (WeatherRig.ApplyFaithfulLighting)
        if (_spec.Kind.Fly || _spec.Kind.Freecam || _spec.Look.SkyZoneExplicit)
        {
            BuildWeather(state, builder);
        }

        // ⚠ Build the flare after the weather. Its sun node is a child of each rig's horizon, and
        // finding it is one of the two gates. The chapter data decides whether anything is built.
        _flareTextures = state.Textures;
        _flareInterp = state.Data.Interp;
        BuildFlare();
    }

    /// <summary>Once the deck is in the tree at its original position, the weather rig learns its
    /// centre to re-anchor it under each player every frame. Every rig past the first takes its own
    /// copy.</summary>
    public void AttachDeck(BuildState state)
    {
        if (state.CloudDeck == null)
            return;
        Weather?.SetDeckCenter(OrbitCamera.MergedAabb(state.CloudDeck).GetCenter());
        if (state.DeckUndimmedMeshes != null)
            Weather?.SetDeckUndimmedMeshes(state.DeckUndimmedMeshes);
        AssignCloudDecks(state.CloudDeck);
    }

    // Where one rig's spyglass picture stands while it renders, null while it is idle or the
    // rig has no aircraft. The picture's own viewport is not a Node3D, so its camera's local
    // transform is its world one.
    private static Vector3? SpyglassEye(PlayerRig rig)
    {
        if (rig.Controller is not { } controller || !GodotObject.IsInstanceValid(controller)
            || controller.PilotHud.TargetHud?.Picture is not { } picture
            || !GodotObject.IsInstanceValid(picture) || !picture.Live)
        {
            return null;
        }
        return picture.Eye.Origin;
    }

    private static void CopyInstanceShaderParams(Node source, Node copy)
    {
        if (source is GeometryInstance3D from && copy is GeometryInstance3D to)
            foreach (var name in InstanceShaderParams)
            {
                var value = from.GetInstanceShaderParameter(name);
                if (value.VariantType != Variant.Type.Nil)
                    to.SetInstanceShaderParameter(name, value);
            }
        int n = Math.Min(source.GetChildCount(), copy.GetChildCount());
        for (int i = 0; i < n; i++)
            CopyInstanceShaderParams(source.GetChild(i), copy.GetChild(i));
    }

    // The zeppelin lab's sky: Godot's own, under the launcher's default daylight. No chapter weather dims a hull there.
    private void ShowDefaultSky()
    {
        if (_env != null)
            _env.Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial() };
    }

    // The rig UsesWorldFlare picks for the mode that stands now.
    private void BuildFlare()
    {
        // A biome's night dome has a moon and no sun node, which the rigs would log as a gate disagreement.
        if (_spec.World.SkyTime == Mech3.Generated.BiomeProfile.SkyTime.Night)
            return;
        if (UsesWorldFlare(_xrHead != null, GraphicsMode.Enhanced, _spec.Look.ScreenFlare))
        {
            WorldFlare = new WorldFlareRig(_spec.Look, _xrHead) { Glare = GlareOf(_spec.World.SkyTime), Weather = Weather?.Mission };
            WorldFlare.Build(_rigs, _flareTextures!, _flareInterp, _spec.World.Chapter, _worldRoot);
        }
        else
        {
            Flare = new LensFlareRig(_spec.Look) { Glare = GlareOf(_spec.World.SkyTime), Weather = Weather?.Mission };
            Flare.Build(_rigs, _flareTextures!, _flareInterp, _spec.World.Chapter);
        }
    }

    private void BuildWeather(BuildState state, WorldBuilder builder)
    {
        long weatherMark = StartupProfile.Mark();
        // The ambient cloud field: fogvol.zrd clutter scattered through the fvol* boxes this
        // gamez authors. World-anchored, so it is built once beside the world rather than per
        // rig, and needs no per-frame driving unlike the dome/deck/whiteout below.
        var fogVolumes = FogVolumeSpec.VolumesOf(state.Gamez);
        var fogVolumeSpec = FogVolumeSpec.Load(state.ChapterZrdr);
        var cloudField = FogVolumeClutter.Create(state.Gamez, state.Textures,
            fogVolumeSpec, fogVolumes, _spec.Look.CloudJitter);
        CloudField = cloudField;
        if (cloudField != null)
        {
            _worldRoot.AddChild(cloudField);
            // The jitter is named on every launch, not only when a flag moved it. The shipped
            // offset is a remake-only rule over the decoded lattice, so a run's record has to say
            // which field it drew.
            string jitterVia = _spec.Look.CloudJitter > 0f
                ? $", remake jitter {_spec.Look.CloudJitter:0.#} m" : ", decoded lattice, no jitter";
            Log.Info("world", $"fogvol clouds: {cloudField.InstanceCount} sprites ({cloudField.BaseCount} base + {cloudField.ExtensionCount} map-edge extension) over {fogVolumes.Count} volume(s), {cloudField.Summary}{jitterVia}");
        }
        // ⚠ Read the fvol zone from the data, never assume it. A chapter authoring -1 keeps the
        // default layer and renders below its deck, as authored. One MultiMesh spans every volume.
        int fvolZone = WorldBuilder.FogVolumeZoneIdOf(state.Gamez);
        if (cloudField != null && ZoneGate.LayerFor(fvolZone) is var fvolLayer and not 0)
        {
            SplitScreen.SetVisualLayer(cloudField, fvolLayer);
        }

        // The sun goes in with the weather: its bearing is the zone's own SUNLIGHT_ORIENTATION,
        // applied by the same zone-apply that writes the fog. The ambience is the wind seam and
        // the viewer set carries each pane's camera pose for the puffer distance fade.
        var weather = new WeatherRig(_spec.World, _spec.Look, _worldRoot, _sun, _ambience, _viewers, _env);
        Weather = weather;
        // A lightning bolt ends on a generated world's ground, or on its sea at height 0.
        if (state.Gamez?.Generated() is { } generated)
            weather.GroundAt = (x, z) => MathF.Max(generated.HeightAt(x, z), 0f);
        // The deck's own zone_id, the one gated population that cannot ride a visual layer (it
        // is a per-rig camera-anchored copy, see WeatherRig.SetDeckZoneId).
        weather.SetDeckZoneId(builder.CloudDeckZoneId);
        // ⚠ Read the deck's altitude off the built data; do not hardcode it or pin the deck to
        // the CLOUD_COVER band centre.
        weather.SetDeckAltitude(builder.CloudDeckAltitude);
        // The same census and parsed fogvol.zrd the cloud field was built from, handed to a
        // second consumer rather than re-loaded. Tick resolves each camera's weather state from
        // it, and its in-volume whiteout where fog_zone is armed.
        weather.SetFogVolumes(fogVolumes, fogVolumeSpec);
        // The flown objects the band's per-object gate moves between layers (ObjectZoneGate).
        // A plane or a zeppelin on the far side of the overcast stops drawing.
        weather.SetGatedObjects(_gatedObjects);
        // Each pane's spyglass picture draws the world from its own eye, so it takes a fog-table
        // entry of its own wearing that pane's fog.
        weather.SetSpyglassEyes(SpyglassEye);
        // The horizon's zone children go in with the mission's weather. The zone the fog and the
        // dome share is picked from both, since three chapters ship an empty zone2. A career sortie
        // reads its rolled weather from another mission folder of the same world.
        if (_spec.World.Sky is { } sky)
        {
            // A biome's own state stands in for the chapter's weather.json and horizon, and for a career sortie's roll.
            var own = BiomeSky.Weather(_spec.World.GeneratedBiome!, sky);
            Log.Info("world", $"sky state: {own.Archive}, the biome's own weather and dome in place of {_spec.World.Chapter}'s");
            weather.Build(own, _rigs, Array.Empty<HorizonZone>(), zone => BuildBiomeDomes(weather.Mission!, zone));
            state.Water?.MirrorLowSun(weather.Mission?.Zenith);
            var mist = weather.Mission is { } read && !_spec.Look.NoFog ? BiomeSky.Mist(read, state.Gamez?.Generated()?.Lines?.River) : Vector4.Zero;
            if (mist.Z > 0f)
            {
                RenderingServer.GlobalShaderParameterSet(BiomeSky.MistParam, mist);
                var floor = BiomeSky.MistFloor(weather.Mission!, state.Gamez?.Generated()?.Lines?.River);
                RenderingServer.GlobalShaderParameterSet(BiomeSky.MistFloorParam, floor);
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                var (ground, rect) = BiomeSky.MistGround(state.Gamez!.Generated()!);
                RenderingServer.GlobalShaderParameterSet(BiomeSky.MistGroundParam, ground);
                RenderingServer.GlobalShaderParameterSet(BiomeSky.MistGroundRectParam, rect);
                Log.Info("world", $"sky state: the mist's smoothed ground, {ground.GetWidth()} texels a side over {BiomeSky.MistGroundRadius:0} m, in {System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds:0} ms");
                Log.Info("world", $"sky state: valley mist to {mist.X:0} m, thinning over {mist.Y:0} m, sight {3f / mist.Z:0} m, its top wandering {mist.W:0} m, a floor layer to {floor.X:0} m {floor.Z:0.#} times as dense at the river");
            }
        }
        else
        {
            var weatherZrdr = state.WeatherMission is { } rolled ? state.Data.LoadMissionZrdr(_spec.World.Chapter, rolled) : state.MissionZrdr;
            weather.Build(weatherZrdr, _rigs, builder.HorizonZones(),
                activeZone => BuildDomes(builder, activeZone), state.WeatherMission);
        }
        if (_fogStateBeforeWeather is { } heldFog)
        {
            _fogStateBeforeWeather = null;
            weather.ApplyFogState(heldFog);
        }
        StartupProfile.Record("weather", weatherMark);
    }

    // One dome per horizon zone the gate can tell apart, not just the flown one. Below the cloud
    // deck the camera is in state 1 and zone1 is the sky. Tick anchors the per-rig container, so
    // each dome keeps its own scale and gate.
    private void BuildDomes(WorldBuilder builder, string activeZone)
    {
        var zones = builder.HorizonZones();
        var domeZones = WorldBuilder.DomeZonesToBuild(zones, activeZone);
        // Under a kind's deck the painted sky greys and dims as the flown zone's fog does, so far ground still fades into it.
        // Shortcut: one dim for every dome, so a zone with darker fog than the flown one's shows an edge under a storm.
        // Upgrade to a value per dome when a chapter shows one.
        bool decked = false;
        if (Weather?.Mission is { Overlaid: { FogGrey: > 0f } or { FogDim: < 1f } } sky)
        {
            decked = true;
            var zone = sky.Zone(activeZone);
            var climb = sky.DeckClimb ?? (1e8f, 1e9f);
            RenderingServer.GlobalShaderParameterSet(DeckSkyParam, new Vector4(sky.Overlaid.FogGrey, sky.Overlaid.SkyDim(zone.ClearFog ?? zone.FogColor), climb.Bottom, climb.Top));
        }
        foreach (var rig in _rigs)
        {
            var anchor = new Node3D { Name = "horizon" };
            foreach (string zoneName in domeZones)
            {
                var dome = builder.BuildHorizon(zoneName, decked);
                if (dome == null)
                    continue;
                dome.Name = $"dome_{zoneName}";
                // ⚠ Scale per dome, never once for the container. A chapter's two zone domes
                // differ in size, and a second dome must not move the flown one's scale.
                dome.Scale = Vector3.One * HorizonScaleFor(dome);
                anchor.AddChild(dome);
                int zoneId = -1;
                foreach (var z in zones)
                    if (z.Name.Equals(zoneName, StringComparison.OrdinalIgnoreCase))
                        zoneId = z.ZoneId;
                rig.HorizonDomes.Add(new HorizonDome(dome, zoneId));
            }
            if (anchor.GetChildCount() == 0)
            {
                anchor.QueueFree();
                break;
            }
            if (rig.VisualLayer != 0)
                SplitScreen.SetVisualLayer(anchor, rig.VisualLayer);
            _worldRoot.AddChild(anchor);
            rig.Horizon = anchor;
        }

        // The evidence that the swap exists at all, since a broken gate and a one-dome
        // chapter render identically at the state they share (docs/verification.md).
        if (_rigs.Count > 0)
        {
            var built = _rigs[0].HorizonDomes;
            var parts = new List<string>();
            foreach (var d in built)
                parts.Add($"{d.Node.Name} (zone_id {d.ZoneId})");
            Log.Info("world", $"horizon: {built.Count} dome(s) per rig, {string.Join(", ", parts)}{(built.Count > 1 ? "; shown by camera weather state" : "")}");
        }
    }

    // A biome's own sky: one dome per rig at the far plane's fraction, anchored as a chapter's domes are.
    private void BuildBiomeDomes(WeatherState sky, string zone)
    {
        foreach (var rig in _rigs)
        {
            var dome = BiomeSky.Dome(sky, zone);
            dome.Scale = Vector3.One * (_camera.Far * HorizonFarFraction);
            var anchor = new Node3D { Name = "horizon" };
            anchor.AddChild(dome);
            rig.HorizonDomes.Add(new HorizonDome(dome, -1));
            if (rig.VisualLayer != 0)
                SplitScreen.SetVisualLayer(anchor, rig.VisualLayer);
            _worldRoot.AddChild(anchor);
            rig.Horizon = anchor;
        }
    }

    // The anchor scale for one built skydome. It is HorizonScale, reduced where the dome's far
    // wall would pass the far plane and let the clear colour through.
    // ⚠ HorizonScale is a MAXIMUM, not a constant, and the fit is measured from the built dome's
    // own AABB, never a per-chapter table. Scaling only Y is refuted; the domes keep one uniform
    // fitted scale.
    private float HorizonScaleFor(Node3D dome)
    {
        if (WorldBuilder.DetachedWorldAabb(dome) is not { } aabb)
            return HorizonScale;
        var min = aabb.Position;
        var max = aabb.End;
        float radius = Mathf.Max(
            Mathf.Max(Mathf.Abs(min.X), Mathf.Abs(max.X)),
            Mathf.Max(
                Mathf.Max(Mathf.Abs(min.Y), Mathf.Abs(max.Y)),
                Mathf.Max(Mathf.Abs(min.Z), Mathf.Abs(max.Z))));
        if (radius <= 0f)
            return HorizonScale;
        float fitted = Mathf.Min(HorizonScale, _camera.Far * HorizonFarFraction / radius);
        if (fitted < HorizonScale)
            Log.Info("world", $"horizon: dome radius {radius:0} m x {HorizonScale:0.##} would reach past the {_camera.Far:0} m far plane, scaled {fitted:0.##}x instead");
        return fitted;
    }

    // Gives every rig a cloudlayer deck to anchor under its own camera. Rig 0 takes the world's
    // deck, the rest get copies on their player's visual layer. ⚠ Re-apply the instance uniforms
    // from the source; they are RenderingServer state and no copy carries them.
    private void AssignCloudDecks(Node3D deck)
    {
        _rigs[0].Deck = deck;
        if (_rigs[0].VisualLayer != 0)
            SplitScreen.SetVisualLayer(deck, _rigs[0].VisualLayer);
        var parent = deck.GetParent();
        for (int i = 1; i < _rigs.Count; i++)
        {
            var copy = SceneCopy.Of(deck);
            copy.Name = $"cloud_deck{i + 1}";
            CopyInstanceShaderParams(deck, copy);
            SplitScreen.SetVisualLayer(copy, _rigs[i].VisualLayer);
            parent.AddChild(copy);
            _rigs[i].Deck = copy;
        }
    }
}
