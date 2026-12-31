using System;
using CSVM.Effects;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Session.World;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The Enhanced cloud shadows' globals over no world. They hold what the one owner writes
/// under each graphics mode, word, cloud verdict and zone, and the off state once it leaves.
/// ⚠ The graphics mode and the word are put back in a finally, so the rest of the run reads its own.</summary>
internal static class CloudShadowSuites
{
    [Suite("cloud-shadow-globals",
        "The cloud shadows' one owner writes a darkness only under Enhanced with the word on, in a "
        + "cloudy mission's day zone: Original, the word off (the --det fallback), a night zone and a "
        + "clear sky each write the off state, the drift offset moves with the shader clock, and the "
        + "node leaving the tree writes the off state back")]
    internal static void CloudShadowGlobals(TestContext ctx)
    {
        bool wasEnhanced = GraphicsMode.Enhanced;
        var wasWord = CloudShadowSetting.Lookup.Current;
        var off = CloudShadow.OffValue;
        var host = new Node();
        ctx.Host.AddChild(host);
        try
        {
            CloudShadowSetting.Lookup.ResolveFrom(null, null, new SettingContext(Det: false, Enhanced: true, Panes: 1));
            GraphicsMode.Set(true);
            var drift = new Vector2(3f, -1f);
            var cloudy = CloudShadow.Create(drift, CloudShadowPattern.DriftSource.Fixed, cloudy: true, night: false);
            host.AddChild(cloudy);
            var on = CloudShadow.Published;
            ctx.Check(CloudShadow.Live == cloudy && on.W == CloudShadowPattern.Darkness
                && Mathf.IsEqualApprox(on.Z, 1f / CloudShadowPattern.PatternSize),
                $"Enhanced, the word on, a cloudy day: the darkness {on.W} at one over {CloudShadowPattern.PatternSize} m");
            var expected = CloudShadowPattern.Offset(drift, ShaderTime.Unwrapped, CloudShadowPattern.PatternSize, 0, 0);
            ctx.Check(Mathf.IsEqualApprox(on.X, expected.X) && Mathf.IsEqualApprox(on.Y, expected.Y),
                $"at the drift's offset for the shader clock ({on.X:0.##},{on.Y:0.##}) against ({expected.X:0.##},{expected.Y:0.##})");

            cloudy.FollowZone(night: true);
            ctx.Check(CloudShadow.Published == off, $"a night zone writes the off state ({CloudShadow.Published})");
            cloudy.FollowZone(night: false);
            ctx.Check(CloudShadow.Published.W > 0f, $"and the day zone after it draws again");

            GraphicsMode.Set(false);
            cloudy.FollowZone(night: false);
            ctx.Check(CloudShadow.Published == off, $"Original writes the off state whatever the word ({CloudShadow.Published})");
            GraphicsMode.Set(true);

            CloudShadowSetting.Lookup.ResolveFrom(null, null, new SettingContext(Det: true, Enhanced: true, Panes: 1));
            cloudy.FollowZone(night: false);
            ctx.Check(!CloudShadowSetting.Enabled && CloudShadow.Published == off,
                $"--det with no flag resolves the word off ({CloudShadowSetting.Lookup.Describe()}) and writes the off state");
            CloudShadowSetting.Lookup.ResolveFrom(CloudShadowSetting.On, null, new SettingContext(Det: true, Enhanced: true, Panes: 1));
            cloudy.FollowZone(night: false);
            ctx.Check(CloudShadow.Published.W > 0f, $"while --cloud-shadows=on draws them under --det");

            host.RemoveChild(cloudy);
            ctx.Check(CloudShadow.Live == null && CloudShadow.Published == off, $"leaving the tree writes the off state back");
            cloudy.Free();

            var clear = CloudShadow.Create(drift, CloudShadowPattern.DriftSource.Fixed, cloudy: false, night: false);
            host.AddChild(clear);
            ctx.Check(CloudShadow.Published == off, $"a mission with no cloud writes the off state ({CloudShadow.Published})");
        }
        finally
        {
            host.Free();
            GraphicsMode.Set(wasEnhanced);
            CloudShadowSetting.Lookup.Take(wasWord.Word == null ? CloudShadowSetting.FallbackFor(det: false) : wasWord);
        }
    }

    [Suite("weather-sandstorm",
        "a sandstorm over the plains day sky, over no world: the rig builds one grit field and light cloud builds none. An eye "
        + "inside the dust layer is lit by the record's dimmed sun, an eye over the layer's top by the sky's own, and one between "
        + "by a light between. The sun reaches the eye through the dust in a share that is whole over the top. The fog colour written stays the dust's. "
        + "At night the fog colour written under Enhanced, whose night tune tints the sky, is the one Original writes")]
    internal static void WeatherSandstorm(TestContext ctx)
    {
        var savedClock = GameClock.Current;
        var camera = new Camera3D { Name = "sandstorm-eye" };
        var hud = new Node { Name = "sandstorm-hud" };
        var sun = new DirectionalLight3D { Name = "sandstorm-sun" };
        bool wasEnhanced = GraphicsMode.Enhanced;
        var owned = new System.Collections.Generic.List<Node> { camera, hud, sun };
        foreach (var node in owned)
        {
            ctx.Host.AddChild(node);
        }
        try
        {
            var clock = GameClock.Current = new GameClock { Mode = GameClock.RunMode.FixedStep };
            var rigs = new System.Collections.Generic.List<Flight.Rigs.PlayerRig> { new() { Index = 0, Camera = camera, HudParent = hud } };
            (WeatherRig Rig, Node3D Root) Fly(string? kind, string sky = "day")
            {
                Rng.Rewind();
                var root = new Node3D { Name = "sandstorm-root" };
                ctx.Host.AddChild(root);
                owned.Add(root);
                var args = new System.Collections.Generic.List<string> { "--stage=generated:plains,1" };
                if (kind != null)
                    args.Add($"--weather={kind}");
                if (sky != "day")
                    args.Add($"--sky={sky}");
                var rigSpec = Spec.SessionSpec.Parse(args.ToArray());
                var rig = new WeatherRig(rigSpec.World, rigSpec.Look, root, sun);
                rig.Build(BiomeSky.Weather("plains", sky), rigs, Array.Empty<HorizonZone>(), _ => { });
                return (rig, root);
            }

            WeatherRig At(WeatherRig rig, float height)
            {
                camera.Position = new Vector3(0f, height, 0f);
                clock.BeginFrame(GameClock.FixedDt);
                rig.Tick(rigs);
                return rig;
            }

            static Precipitation[] Fields(Node3D root) => System.Linq.Enumerable.ToArray(System.Linq.Enumerable.OfType<Precipitation>(root.GetChildren()));

            var (calm, calmRoot) = Fly(null);
            At(calm, 300f);
            ctx.Check(Fields(calmRoot).Length == 0 && calm.Mission!.Grit == null && calm.SunThroughDust == null,
                $"light cloud: {Fields(calmRoot).Length} precipitation fields, no grit and no dust between the eye and the sun");
            var own = calm.AppliedZone!.Value;

            var (storm, stormRoot) = Fly("sandstorm");
            var layer = storm.Mission!.DustLayer!.Value;
            var fields = Fields(stormRoot);
            ctx.Check(fields.Length == 1 && fields[0].Name == "grit" && storm.Mission.Grit is { Kind: WeatherState.PrecipKind.Grit },
                $"a sandstorm: {fields.Length} field named '{(fields.Length > 0 ? fields[0].Name : "none")}', in the dust layer {layer.Bottom:0}-{layer.Top:0} m at {layer.Sight:0} m sight");
            ctx.Check(layer.Top == storm.Mission.WeatherCeiling, $"the layer's top {layer.Top:0} m is the weather's ceiling {storm.Mission.WeatherCeiling:0} m");

            var dusty = storm.Mission.Zone("zone1");
            var dust = storm.FogGlobals.ColorLinear;
            var inside = At(storm, layer.Bottom - 50f).AppliedZone!.Value;
            float deep = storm.SunThroughDust ?? -1f;
            ctx.Check(inside.SunDiffuse == dusty.SunDiffuse && inside.SunDiffuse < own.SunDiffuse && deep > 0f && deep < 0.5f,
                $"inside the layer the sun is the record's {inside.SunDiffuse:0.###} against the sky's own {own.SunDiffuse:0.###}, and {deep:0.###} of it reaches the eye");
            var between = At(storm, (layer.Bottom + layer.Top) / 2f).AppliedZone!.Value;
            ctx.Check(between.SunDiffuse > inside.SunDiffuse && between.SunDiffuse < own.SunDiffuse && storm.SunThroughDust > deep,
                $"half way up the thinning top the sun is {between.SunDiffuse:0.###} and {storm.SunThroughDust:0.###} of it reaches the eye");
            var over = At(storm, layer.Top + 100f).AppliedZone!.Value;
            ctx.Check(over.SunDiffuse == own.SunDiffuse && over.SunAmbient == own.SunAmbient && over.SunColorDiffuse == own.SunColorDiffuse && storm.SunThroughDust == 1f,
                $"over the top the sun is the sky's own {over.SunDiffuse:0.###}, whole");
            ctx.Check(storm.FogGlobals.ColorLinear == dust && At(storm, layer.Bottom - 50f).AppliedZone == dusty,
                $"the fog colour written stays the dust's {dust}, and an eye back inside is lit by the dimmed sun again");

            // Enhanced first, so the Original flight after it writes the faithful light back.
            GraphicsMode.Set(true);
            var tuned = At(Fly("sandstorm", "night").Rig, 300f);
            var (tint, tunedDust) = (tuned.ActiveTune, tuned.FogGlobals.ColorLinear);
            GraphicsMode.Set(false);
            var faithfulDust = At(Fly("sandstorm", "night").Rig, 300f).FogGlobals.ColorLinear;
            ctx.Check(tunedDust == faithfulDust && (tint.SkyR != 1f || tint.SkyB != 1f),
                $"at night Enhanced writes the dust {tunedDust} under a sky tint of {tint.SkyR:0.##}/{tint.SkyG:0.##}/{tint.SkyB:0.##}, Original {faithfulDust}");
        }
        finally
        {
            GraphicsMode.Set(wasEnhanced);
            GameClock.Current = savedClock;
            RenderingServer.GlobalShaderParameterSet(WeatherRig.DustParam, Vector4.Zero);
            RenderingServer.GlobalShaderParameterSet(WeatherRig.DustClearParam, Vector4.Zero);
            FogViewTable.Clear();
            foreach (var node in owned)
            {
                node.QueueFree();
            }
        }
    }

    [Suite("weather-cloud-layer",
        "the committed weather kinds over the plains day sky, over no world: clear leaves the volumetric clouds no layer and "
        + "picks no look, no kind and light keep the sky's own layer under the scattered look, medium keeps both on more "
        + "cover, and heavy keeps the layer under the deck look. Where cloud cards draw the cover, over the islands day sky: no kind, "
        + "clear and light add no puff field and clear alone hides the deck, medium adds a field on a share of its lattice, heavy, "
        + "rain and storm fill it with darker bases, and the field draws under Original and under Enhanced with Volumetric Clouds "
        + "off and hides while the slab stands. The sun's flare is hidden from an eye under the deck of heavy, rain and storm alone. "
        + "The storm kind's look keeps more of the ambient light for an eye in its layer's shadow than its occlusion leaves, and the march's default keeps none. "
        + "Its darkest cloud takes more of that light at night than by day")]
    internal static void WeatherCloudLayer(TestContext ctx)
    {
        var volumes = Array.Empty<FogVolumeBox>();
        var own = WeatherState.Load(BiomeSky.Weather("plains", "day"))!;
        var layer = VolumetricClouds.LayerOf(own, volumes);
        ctx.Check(own.CloudLayer is { } named && layer == (named.Bottom, named.Top) && own.CloudLookOver(false) == WeatherState.CloudLook.Scattered,
            $"no kind: the sky's own layer {layer.Bottom:0}-{layer.Top:0} m under the {own.CloudLookOver(false)} look");
        foreach (var (kind, look, layered) in new[]
        {
            (BiomeProfile.WeatherKind.Clear, WeatherState.CloudLook.None, false), (BiomeProfile.WeatherKind.Light, WeatherState.CloudLook.Scattered, true),
            (BiomeProfile.WeatherKind.Medium, WeatherState.CloudLook.Scattered, true), (BiomeProfile.WeatherKind.Heavy, WeatherState.CloudLook.Deck, true),
        })
        {
            var sky = WeatherState.Load(BiomeSky.Weather("plains", "day"))!;
            sky.ApplyOverlay(kind, WeatherState.Overlay.Of(kind), null);
            var got = VolumetricClouds.LayerOf(sky, volumes);
            ctx.Check(got == (layered ? layer : default) && sky.CloudLookOver(false) == look,
                $"{BiomeProfile.NameOf(kind)}: layer {(got.Bottom is { } b ? $"{b:0}-{got.Top:0} m" : "none")}, look {sky.CloudLookOver(false)}, cover {sky.Overlaid.Cover}, deck {sky.Overlaid.Deck}");
        }
        var medium = WeatherState.Overlay.Of(BiomeProfile.WeatherKind.Medium);
        var tune = CloudShadowPattern.Tune.Default;
        ctx.Check(tune.Covered(medium.Cover).Coverage > tune.Coverage && tune.Covered(1f) == tune,
            $"medium's cover {medium.Cover} lifts a tune's coverage {tune.Coverage} to {tune.Covered(medium.Cover).Coverage:0.###}, and light's leaves it");
        // Without the floor the storm look's occlusion draws an eye under its cloud's shadow a black frame by day.
        float murk = VolumetricClouds.StormKindValue("amb_murk"), occluded = 1f - VolumetricClouds.StormKindValue("amb_occ");
        ctx.Check(VolumetricClouds.UniformDefaults["amb_murk"] == 0f && murk > occluded && murk <= 1f,
            $"storm: an eye in its layer's shadow keeps {murk} of the ambient light where the sun's depth leaves {occluded:0.##}, and every other look takes the march's default {VolumetricClouds.UniformDefaults["amb_murk"]}");
        // The darkest cloud's ambient light, which the night's world light then dims.
        float Dark(bool night) => VolumetricClouds.StormKindValue("amb_gain", night) * VolumetricClouds.StormKindValue("amb_floor", night);
        ctx.Check(Dark(true) > 4f * Dark(false), $"storm: its darkest cloud takes {Dark(true):0.00} of the ambient light at night and {Dark(false):0.00} by day");
        CoverPuffsFollowTheKind(ctx);
    }

    [Suite("weather-dome-background",
        "a biome's zone apply under Original paints the Environment's sky its fog colour, the colour its transparent dome wears at the horizon, "
        + "so a mixed sprite blends over the same sky above the horizon as below it")]
    internal static void WeatherDomeBackground(TestContext ctx)
    {
        bool enhanced = GraphicsMode.Enhanced;
        var sun = new DirectionalLight3D { Name = "dome-sun" };
        var root = new Node3D { Name = "dome-root" };
        ctx.Host.AddChild(sun);
        ctx.Host.AddChild(root);
        try
        {
            GraphicsMode.Set(false);
            foreach (string kind in new[] { "clear", "storm" })
            {
                var env = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial() } };
                var rigSpec = Spec.SessionSpec.Parse(new[] { "--stage=generated:islands,1", "--sky=night", $"--weather={kind}" });
                var rig = new WeatherRig(rigSpec.World, rigSpec.Look, root, sun, env: env);
                rig.Build(BiomeSky.Weather("islands", "night"), Array.Empty<Flight.Rigs.PlayerRig>(), Array.Empty<HorizonZone>(), _ => { });
                var fog = rig.AppliedZone!.Value.FogColor.SrgbToLinear();
                var painted = (env.Sky.SkyMaterial as PanoramaSkyMaterial)?.Panorama?.GetImage()?.GetPixel(0, 0);
                ctx.Check(painted is { } sky && Mathf.Abs(sky.R - fog.R) + Mathf.Abs(sky.G - fog.G) + Mathf.Abs(sky.B - fog.B) < 1e-4f,
                    $"{kind} night: the background is {painted?.ToString() ?? "not painted"} for a fog of {fog}");
                ctx.Check(rig.NightSkyApplied, $"{kind} night: the rig names the applied sky a night's");
            }
        }
        finally
        {
            GraphicsMode.Set(enhanced);
            WeatherRig.ResetProcessState();
            root.Free();
            sun.Free();
        }
    }

    [Suite("weather-lightning",
        "a storm over the islands sky, over no world: the rig holds a lightning off its own stream, and a rain sky and an unnamed one "
        + "hold none and draw nothing from that stream or the wind's. Two minutes of frames raise Flashed once per flash with the flash "
        + "the lightning holds, and a rewound stream repeats their times. A flash lifts the written fog colour and the frame after it "
        + "puts the zone's own back. At night the lifted fog stays under the shaders' night cut. An eye over the deck gets the sky's own fog colour. "
        + "A flash within the bolt's sight through the fog hangs one bolt under the world root, from its place in the cloud down to the surface, "
        + "for the flash's length; no bolt stands between flashes, past that sight, or under a sky with no lightning. Two bolts of a strike "
        + "stand at once, and with Reduce Flashing on none do")]
    internal static void WeatherLightning(TestContext ctx)
    {
        const int Frames = 7200;
        var savedClock = GameClock.Current;
        var camera = new Camera3D { Name = "lightning-eye", Position = new Vector3(0f, 300f, 0f) };
        var hud = new Node { Name = "lightning-hud" };
        var sun = new DirectionalLight3D { Name = "lightning-sun" };
        var root = new Node3D { Name = "lightning-root" };
        var owned = new Node[] { camera, hud, sun, root };
        var context = new SettingContext(true, GraphicsMode.Enhanced, 1);
        foreach (var node in owned)
        {
            ctx.Host.AddChild(node);
        }
        try
        {
            ReduceFlashingSetting.Lookup.ResolveFrom(null, null, context);
            var clock = GameClock.Current = new GameClock { Mode = GameClock.RunMode.FixedStep };
            var rigs = new System.Collections.Generic.List<Flight.Rigs.PlayerRig> { new() { Index = 0, Camera = camera, HudParent = hud } };
            WeatherRig Fly(string sky, string? kind)
            {
                Rng.Rewind();
                var args = new System.Collections.Generic.List<string> { "--stage=generated:islands,1", $"--sky={sky}" };
                if (kind != null)
                    args.Add($"--weather={kind}");
                var rigSpec = Spec.SessionSpec.Parse(args.ToArray());
                var rig = new WeatherRig(rigSpec.World, rigSpec.Look, root, sun);
                rig.Build(BiomeSky.Weather("islands", sky), rigs, Array.Empty<HorizonZone>(), _ => { });
                return rig;
            }

            static float Luminance(Vector3 linear) => linear.Dot(new Vector3(0.2126f, 0.7152f, 0.0722f));

            // A flown minute: every flash raised, and the brightest fog colour written.
            (System.Collections.Generic.List<Lightning.Flash> Flashes, float Peak, bool Restored, int Together) Run(WeatherRig rig)
            {
                var flashes = new System.Collections.Generic.List<Lightning.Flash>();
                bool held = true, hung = true;
                int bolts = 0, together = 0;
                float sight = rig.FogGlobals.Range.Y * LightningBolt.SightScale;
                float cloud = rig.Mission!.DeckClimb!.Value.Bottom;
                rig.Flashed += flash =>
                {
                    held &= rig.Lightning?.Last == flash;
                    flashes.Add(flash);
                    if (flash.Distance >= sight || System.Linq.Enumerable.LastOrDefault(rig.Bolts) is not { } bolt)
                        return;
                    // No ground hook and no collider stand here, so the bolt runs down to height 0.
                    var box = bolt.Mesh.GetAabb();
                    bolts++;
                    hung &= bolt.GetParent() == root && bolt.Name.ToString().StartsWith(LightningBolt.NodeName, StringComparison.Ordinal) && bolt.Position.Y > cloud
                        && MathF.Abs(box.End.Y) < 0.01f && MathF.Abs(bolt.Position.Y + box.Position.Y) < 0.01f;
                };
                float peak = 0f;
                bool restored = true, timed = true;
                for (int i = 0; i < Frames; i++)
                {
                    clock.BeginFrame(GameClock.FixedDt);
                    rig.Tick(rigs);
                    peak = MathF.Max(peak, rig.LitFogColor is { } lit ? Luminance(lit) : 0f);
                    restored &= rig.Lightning!.Intensity > 0f == (rig.LitFogColor != null);
                    int standing = System.Linq.Enumerable.Count(rig.Bolts);
                    timed &= standing == System.Linq.Enumerable.Count(flashes, f => f.Distance < sight && rig.Lightning.Time <= f.Time + f.Duration);
                    together = Math.Max(together, standing);
                }
                ctx.Check(held, $"each flash raised is the one the lightning holds as its last");
                int near = System.Linq.Enumerable.Count(flashes, f => f.Distance < sight);
                ctx.Check(bolts > 0 && bolts == near && hung && timed,
                    $"{bolts} of {flashes.Count} flashes hang a bolt, the {near} within {sight:0} m, from over the cloud's floor at {cloud:0} m to the surface, each for its flash's length alone");
                return (flashes, peak, restored, together);
            }

            Rng.Rewind();
            int freshFlash = Rng.NewIntSeed(Rng.Lightning);
            Rng.Rewind();
            foreach (string? kind in new[] { null, "rain" })
            {
                var calm = Fly("day", kind);
                int wind = Rng.NewIntSeed(Rng.Wind);
                ctx.Check(calm.Lightning == null && Rng.NewIntSeed(Rng.Lightning) == freshFlash,
                    $"{kind ?? "no kind"}: no lightning, and the lightning stream is where a rewind leaves it");
                for (int i = 0; i < 600; i++)
                {
                    clock.BeginFrame(GameClock.FixedDt);
                    calm.Tick(rigs);
                }
                ctx.Check(!System.Linq.Enumerable.Any(calm.Bolts) && root.FindChild(LightningBolt.NodeName, true, false) == null, $"{kind ?? "no kind"}: ten seconds of frames build no bolt");
                var stormy = Fly("day", "storm");
                ctx.Check(stormy.Lightning != null && Rng.NewIntSeed(Rng.Wind) == wind,
                    $"a storm after {kind ?? "no kind"}: a lightning, and the wind's stream is where that sky left it");
            }

            var day = Fly("day", "storm");
            float rest = Luminance(day.FogGlobals.ColorLinear);
            var (flashes, peak, restored, together) = Run(day);
            int strikes = System.Linq.Enumerable.Count(flashes, f => !f.Follows);
            float rate = WeatherState.Overlay.Of(BiomeProfile.WeatherKind.Storm).Lightning;
            ctx.Check(strikes >= rate && strikes <= rate * 3f && flashes.Count > strikes && together > 1,
                $"two minutes of a storm at {rate} strikes a minute raise {strikes} strikes of {flashes.Count} flashes, up to {together} bolts at once, the first at {(flashes.Count > 0 ? flashes[0].Time : -1f):0.00} s");
            ctx.Check(peak > rest * 1.1f && peak < 1f && restored,
                $"by day a flash lifts the fog's luminance from {rest:0.000} to at most {peak:0.000}, and only while it is lit");
            var again = Run(Fly("day", "storm")).Flashes;
            ctx.Check(flashes.Count > 0 && System.Linq.Enumerable.SequenceEqual(flashes, again), $"a rewound stream repeats the {again.Count} flashes");

            var night = Fly("night", "storm");
            float dark = Luminance(night.FogGlobals.ColorLinear);
            var lifted = Run(night);
            ctx.Check(lifted.Peak > dark && lifted.Peak < 0.0508f && lifted.Restored,
                $"at night a flash lifts the fog's luminance from {dark:0.0000} to at most {lifted.Peak:0.0000}, under the shaders' night cut 0.0508");

            ReduceFlashingSetting.Lookup.ResolveFrom(ReduceFlashingSetting.On, null, context);
            var soft = Run(Fly("day", "storm"));
            ReduceFlashingSetting.Lookup.ResolveFrom(null, null, context);
            ctx.Check(soft.Flashes.Count > 0 && soft.Flashes.Count < strikes && soft.Together <= 1 && !System.Linq.Enumerable.Any(soft.Flashes, f => f.Follows),
                $"with Reduce Flashing on the same two minutes raise {soft.Flashes.Count} single flashes, {soft.Together} bolt at a time");

            // Over the deck: the sky's own fog colour, which the unnamed sky wears.
            var own = Fly("day", null).FogGlobals.ColorLinear;
            var over = Fly("day", "heavy");
            camera.Position = new Vector3(0f, 9000f, 0f);
            clock.BeginFrame(GameClock.FixedDt);
            over.Tick(rigs);
            ctx.Check(over.Lightning == null && over.LitFogColor is { } clear && clear.IsEqualApprox(own),
                $"over a heavy deck the fog colour written is the sky's own {own}, got {over.LitFogColor}");
            camera.Position = new Vector3(0f, 300f, 0f);
            clock.BeginFrame(GameClock.FixedDt);
            over.Tick(rigs);
            ctx.Check(over.LitFogColor == null, $"and under it again the zone's grey stands");
        }
        finally
        {
            ReduceFlashingSetting.Lookup.ResolveFrom(null, null, context);
            GameClock.Current = savedClock;
            RenderingServer.GlobalShaderParameterSet(WeatherRig.FlashParam, Vector4.Zero);
            FogViewTable.Clear();
            foreach (var node in owned)
            {
                node.QueueFree();
            }
        }
    }

    [Suite("cloud-march-eyes",
        "the volumetric clouds' reduced march under the --xr-sim stand-in: a flat view traces one target sized from the view "
        + "and takes no eyes, a headset's traces one that spans both of its lopsided eyes at the runtime's own detail, at full, "
        + "half and quarter as the flat game does, and the clouds let go of the eyes when they leave")]
    internal static void CloudMarchEyes(TestContext ctx)
    {
        if (XRServer.PrimaryInterface != null)
        {
            ctx.Check(false, $"no XR interface is live before the suite, found {XRServer.PrimaryInterface.GetName()}");
            return;
        }

        var spec = Spec.XrSimSpec.Default with { EyePx = new Vector2I(1600, 1760) };
        var sim = new Launch.XrSimInterface(spec);
        var viewPx = new Vector2I(640, 360);
        bool wasEnhanced = GraphicsMode.Enhanced;
        string wasClouds = VolumetricCloudsSetting.Word;
        XRServer.AddInterface(sim);
        try
        {
            sim.Initialize();
            GraphicsMode.Set(true);
            foreach (bool headset in new[] { false, true })
            {
                var view = new SubViewport { Name = "eyes-view", Size = viewPx, UseXR = headset };
                var camera = new Camera3D { Name = "eyes-camera", Current = true };
                var hud = new Node { Name = "eyes-hud" };
                var sun = new DirectionalLight3D { Name = "eyes-sun" };
                var root = new Node3D { Name = "eyes-root" };
                foreach (var node in new Node[] { camera, hud, sun, root })
                    view.AddChild(node);
                ctx.Host.AddChild(view);
                try
                {
                    var rigs = new System.Collections.Generic.List<Flight.Rigs.PlayerRig> { new() { Index = 0, Camera = camera, HudParent = hud } };
                    var rigSpec = Spec.SessionSpec.Parse(new[] { "--stage=generated:islands,1", "--sky=day", "--weather=heavy" });
                    var rig = new WeatherRig(rigSpec.World, rigSpec.Look, root, sun);
                    rig.Build(BiomeSky.Weather("islands", "day"), rigs, Array.Empty<HorizonZone>(), _ => { });
                    var clouds = VolumetricClouds.Create(root, rig, null, null, Array.Empty<FogVolumeBox>(), hasDeck: false, null);
                    root.AddChild(clouds);
                    ctx.Check(Display.StereoEyes.Wanted == headset, $"{(headset ? "a headset's clouds take the drawn eyes" : "a flat view's clouds take no eyes")}");
                    if (headset)
                    {
                        // Each eye sees further out than in, as a real headset's: 2.215 of slope each, 2.752 together.
                        var left = Projection.CreateFrustum(-0.1376f, 0.0839f, -0.1376f, 0.0966f, 0.1f, 1000f);
                        var right = Projection.CreateFrustum(-0.0839f, 0.1376f, -0.1376f, 0.0966f, 0.1f, 1000f);
                        Display.StereoEyes.Publish(new(new Transform3D(Basis.Identity, new Vector3(-0.032f, 0f, 0f)), left),
                            new(new Transform3D(Basis.Identity, new Vector3(0.032f, 0f, 0f)), right));
                    }

                    // Full and half trace a quarter of their pixels a frame, so their targets are half the word's size.
                    foreach (var (word, divisor) in new[] { (VolumetricCloudsSetting.Full, 2), (VolumetricCloudsSetting.Half, 4), (VolumetricCloudsSetting.Quarter, 4) })
                    {
                        VolumetricCloudsSetting.TakeUnsaved(word);
                        clouds.FollowCamera();
                        // 1600 px an eye times 2.752 / 2.215.
                        var of = headset ? new Vector2I(1988, spec.EyePx.Y) : viewPx;
                        // The layer's trace and the shafts' stand side by side.
                        var want = new Vector2I(of.X / divisor * 2, of.Y / divisor);
                        var marches = new System.Collections.Generic.List<Vector2I>();
                        foreach (var node in clouds.FindChildren("march*", nameof(SubViewport), true, false))
                        {
                            if (node is SubViewport { RenderTargetUpdateMode: SubViewport.UpdateMode.Always } march)
                                marches.Add(march.Size);
                        }

                        ctx.Check(marches.Count == 1 && marches[0] == want,
                            $"{(headset ? "headset" : "flat")} at {word}: {marches.Count} march target(s) of {string.Join(" and ", marches)}, wanted {want}");
                    }

                    root.RemoveChild(clouds);
                    clouds.Free();
                    ctx.Check(!Display.StereoEyes.Wanted, $"{(headset ? "headset" : "flat")}: the clouds gone, nothing takes the eyes");
                }
                finally
                {
                    ctx.Host.RemoveChild(view);
                    view.Free();
                }
            }
        }
        finally
        {
            sim.Uninitialize();
            XRServer.RemoveInterface(sim);
            GraphicsMode.Set(wasEnhanced);
            VolumetricCloudsSetting.TakeUnsaved(wasClouds);
            FogViewTable.Clear();
        }
    }

    // The graphics mode and the Volumetric Clouds word are put back in the finally.
    private static void CoverPuffsFollowTheKind(TestContext ctx)
    {
        var camera = new Camera3D { Name = "cover-eye" };
        var hud = new Node { Name = "cover-hud" };
        var sun = new DirectionalLight3D { Name = "cover-sun" };
        var root = new Node3D { Name = "cover-root" };
        var owned = new Node[] { camera, hud, sun, root };
        foreach (var node in owned)
            ctx.Host.AddChild(node);
        bool wasEnhanced = GraphicsMode.Enhanced;
        string wasClouds = VolumetricCloudsSetting.Word;
        try
        {
            var rigs = new System.Collections.Generic.List<Flight.Rigs.PlayerRig> { new() { Index = 0, Camera = camera, HudParent = hud } };
            float lastShare = 0f, lastShade = 1f;
            foreach (string? kind in new[] { null, "clear", "light", "medium", "heavy", "rain", "storm" })
            {
                var args = new System.Collections.Generic.List<string> { "--stage=generated:islands,1", "--sky=day" };
                if (kind != null)
                    args.Add($"--weather={kind}");
                var rigSpec = Spec.SessionSpec.Parse(args.ToArray());
                var rig = new WeatherRig(rigSpec.World, rigSpec.Look, root, sun);
                rig.Build(BiomeSky.Weather("islands", "day"), rigs, Array.Empty<HorizonZone>(), _ => { });
                GraphicsMode.Set(false);
                VolumetricCloudsSetting.TakeUnsaved(VolumetricCloudsSetting.Off);
                var puffs = CoverPuffs.Create(root, rig, null, null, hasDeck: false);
                root.AddChild(puffs);
                var material = puffs.Field?.MaterialOverride as ShaderMaterial;
                float share = material?.GetShaderParameter("share").AsSingle() ?? 0f, shade = material?.GetShaderParameter("shade").AsSingle() ?? 1f;
                bool adds = kind is "medium" or "heavy" or "rain" or "storm", decked = kind is "heavy" or "rain" or "storm";
                ctx.Check((puffs.Field != null) == adds && rig.HideDeck == (kind == "clear") && share >= lastShare && shade <= lastShade
                    && (share >= 1f) == decked && (shade < 1f) == decked && (!adds || share > 0f)
                    && LensFlareRig.UnderDeck(rig.Mission, 0f) == decked && !LensFlareRig.UnderDeck(rig.Mission, 1e5f),
                    $"{kind ?? "no kind"}: {(puffs.Field == null ? "no puff field" : $"a puff field on share {share:0.##} of its lattice, base shade {shade:0.##}")}, deck {(rig.HideDeck ? "hidden" : "left")}");
                (lastShare, lastShade) = (share, shade);
                if (puffs.Field is { } field)
                {
                    bool original = field.Visible;
                    GraphicsMode.Set(true);
                    puffs.Follow();
                    bool cards = field.Visible;
                    VolumetricCloudsSetting.TakeUnsaved(VolumetricCloudsSetting.Half);
                    puffs.Follow();
                    ctx.Check(original && cards && !field.Visible,
                        $"{kind}: the field draws under Original ({original}) and Enhanced with Volumetric Clouds off ({cards}), and not under the slab ({field.Visible})");
                }
                root.RemoveChild(puffs);
                puffs.Free();
            }
        }
        finally
        {
            GraphicsMode.Set(wasEnhanced);
            VolumetricCloudsSetting.TakeUnsaved(wasClouds);
            FogViewTable.Clear();
            foreach (var node in owned)
                node.QueueFree();
        }
    }
}
