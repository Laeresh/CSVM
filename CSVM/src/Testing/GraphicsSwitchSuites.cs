using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using CSVM.Effects;
using CSVM.Extraction;
using CSVM.Flight.Camera;
using CSVM.Flight.Hud;
using CSVM.Launch;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.City;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Mech3.Vegetation;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.Tooling;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The live graphics-mode switch, View Distance, Water Quality and Vegetation Quality on whole
/// flight sessions. Each runs through the one sequence the launcher runs (<see cref="EnhancedLook.Switch"/>,
/// <see cref="EnhancedLook.ApplyViewDistance"/>, <see cref="EnhancedLook.ApplyWaterQuality"/>,
/// <see cref="EnhancedLook.FollowWordSettings"/>). A world switched away and
/// back must read as a fresh session in that mode. That covers the layers only one mode builds, the
/// clutter's cells and ranges, and the shader text on every material. It covers the Environment's
/// passes and the sun's shadow too. The pixels are the montage's, not this suite's.</summary>
internal static class GraphicsSwitchSuites
{
    // Physics steps between a switch and the reading. The world lights free or grow their omni pool
    // on a commit, so a reading taken before one would show the pool the switch left.
    private const int Steps = 3;

    // The chapter these suites build the wave ocean on. Effects.Ocean.Covers lists every chapter it covers.
    private const string OceanChapter = "C1B";

    // The chapter the volumetric clouds suite flies: a deck under a cloud band, so every part of the slab draws.
    private const string CloudsChapter = "C1C";

    // CloudsState with the clouds off and on.
    private const string CloudsOff = "clouds=0 hold=False night_off=False deck_hidden=False";
    private const string CloudsOn = "clouds=1 hold=True night_off=True deck_hidden=True";

    // C1's railway: its own polygons laid over the picked grassland and fields.
    private const string RailTexture = "gantry_tracks2.tif";

    // The mission whose freighter cruises the ocean chapter trailing its wake sheets (startanims).
    private const string WakeMission = "M03";

    // How far the lifted ocean may stand below a ramp: the bilinear lift's rounding, not a gap.
    private const float RampShortfall = 0.05f;

    // The slack a hangar reach test gives up, so a piece cut along a footprint's edge is not read as on it.
    private const float HangarEdgeSlackM = 0.05f;

    // The call in the base sheet's fragment-stage discard. The include line alone never matches it.
    private const string HideCall = "csky_ocean_hides_sea(";

    // Where the hide and its mask globals are declared.
    private const string OceanIncludePath = "res://shaders/csky_ocean.gdshaderinc";

    // The retext probe's key, red under Original and green under Enhanced. The Original block is the
    // larger, so a stale compile also fails the Enhanced material's uniform buffer, as the world shaders did.
    private const string OriginalProbe = "shader_type spatial;\nrender_mode unshaded, cull_disabled;\n// graphics-retext-compiles\n"
        + "uniform vec4 probe_a = vec4(0.0);\nuniform vec4 probe_b = vec4(0.0);\nuniform vec4 probe_c = vec4(0.0);\n"
        + "void fragment() {\n    ALBEDO = vec3(1.0, 0.0, 0.0) + (probe_a.rgb + probe_b.rgb + probe_c.rgb) * 0.0;\n}\n";

    private const string EnhancedProbe = "shader_type spatial;\nrender_mode unshaded, cull_disabled;\n// graphics-retext-compiles\n"
        + "uniform vec4 probe_a = vec4(0.0);\n"
        + "void fragment() {\n    ALBEDO = vec3(0.0, 1.0, 0.0) + probe_a.rgb * 0.0;\n}\n";

    // The chapters whose base sheet rises off sea level: C2's harbour to a quay, C5's water to the
    // steinmann ship's hull.
    private static readonly string[] RampChapters = { "C2", "C5" };

    // Every shader text a reading met, by its census key, for the mismatch artifact.
    private static readonly Dictionary<string, string> TextByKey = new(StringComparer.Ordinal);

    // A 3 s switch, a fast frame, a 7.5 s variant build and the settled frames, in milliseconds.
    private static readonly double[] FastFrames = { 5.0, 5.0, 3000.0, 6.0, 7500.0, 5.0, 5.0, 5.0 };

    [Suite("graphics-live-switch",
        "a whole flight session switched Enhanced to Original to Enhanced reads as a fresh Enhanced "
        + "session, and its Original half as a fresh Original one: the enhanced-only layers (scorch "
        + "field, wind streaks, heat shimmer) are built or gone and the ground "
        + "shadow is the reverse, the clutter is one MultiMesh per kind on the faithful path and cells "
        + "with ranges under Enhanced, a crater-flattened and a hidden stamp stay down through both switches with every drawn clutter buffer holding what the world last wrote, "
        + "the map edge's clutter copies carry ranges under Enhanced alone, every world, clutter, cloud and streak material carries the "
        + "shader text a fresh build gives it, the rendered cloud puffs draw under Enhanced alone with "
        + "a fresh build's pool and tint, every alpha-plane texture, puffer atlas and painted skin holds the alpha depth a fresh build uploads (16 levels on the faithful path), the Environment's passes, tonemap and froxel fog and the "
        + "cockpit pass's copy match, the sun and the pass's light cast at the resolved shadow level "
        + "under Enhanced and not at all on the faithful path, and no omni is left lit there; at water quality waves the "
        + "switch to Original takes the ocean out of the tree with the hide's mask globals at their no-sea defaults, "
        + "and back in Enhanced exactly one ocean stands, the sheet's hide stepping aside at the coverage the ocean discards "
        + "below; the terrain shadow published again for the same sun writes no texture global; on the same flight a live View Distance move to Very Far reaches farther, Unlimited leaves no cell a range "
        + "and back at the launch distance the cells are the first build's, the map edge's clutter copies following each "
        + "move; a live Water Quality move to flat drops the ocean and back to waves builds exactly one; and closing the "
        + "session leaves no ocean in the tree")]
    internal static void LiveSwitchRoundTrip(TestContext ctx)
    {
        RequireData(ctx);
        bool wasEnhanced = GraphicsMode.Enhanced;
        string launchedWater = WaterQualitySetting.Word;
        try
        {
            ViewDistance.Set(null);
            WaterQualitySetting.Resolve(WaterQualitySetting.Waves, null, null);
            // One session at a time. The shader caches are process-wide, so a second session open
            // beside the first would read the text the first one's mode wrote.
            var original = Open(ctx, enhanced: false);
            Reading freshOriginal;
            try
            {
                if (!original.Built)
                {
                    ctx.Check(false, $"the Original session builds");
                    return;
                }
                freshOriginal = Read(original);
            }
            finally
            {
                original.Close();
            }

            var enhanced = Open(ctx, enhanced: true);
            Effects.Ocean? ocean;
            try
            {
                if (!enhanced.Built)
                {
                    ctx.Check(false, $"the Enhanced session builds");
                    return;
                }

                var freshEnhanced = Read(enhanced);
                var cells = Cells(enhanced);
                var builtFresh = FirstOcean(ctx.Host);
                HideReadsTheMask(ctx, enhanced, builtFresh);
                // A sandstorm re-applies its zone at up to 32 heights, and each write of a texture global froze 0.3 s.
                int writes = TerrainShadow.TextureWrites;
                TerrainShadow.Live?._EnterTree();
                ctx.Check(TerrainShadow.Live != null && writes > 0 && TerrainShadow.TextureWrites == writes,
                    $"the terrain shadow published again for the same sun writes no texture global (standing {TerrainShadow.Live != null}, {writes} then {TerrainShadow.TextureWrites} writes)");
                var stamps = MoveStamps(enhanced);
                string movedHeld = StampsHeld(enhanced, stamps);
                Switch(enhanced, false);
                var switchedOriginal = Read(enhanced);
                string originalHeld = StampsHeld(enhanced, stamps);
                ctx.Check(OceansUnder(ctx.Host) == 0 && enhanced.Session.Ocean?.Built != true && Effects.OceanMask.Live == null,
                    $"switched to Original the ocean leaves the tree and the hide's mask globals hold their no-sea defaults ({OceansUnder(ctx.Host)} under the host)");
                Switch(enhanced, true);
                var roundTrip = Read(enhanced);
                string roundTripHeld = StampsHeld(enhanced, stamps);
                ocean = FirstOcean(ctx.Host);
                ctx.Check(builtFresh != null && ocean != null && !ReferenceEquals(ocean, builtFresh) && OceansUnder(ctx.Host) == 1 && Effects.OceanMask.Live != null,
                    $"back in Enhanced the ocean is built again, exactly once, and hands its mask to the hide ({OceansUnder(ctx.Host)} under the host)");
                ctx.Check(stamps != null && movedHeld.Length == 0 && originalHeld.Length == 0 && roundTripHeld.Length == 0,
                    $"a crater-flattened and a hidden stamp stay down through both switches, and every drawn clutter buffer holds every stamp as the world last wrote it ({stamps?.ToString() ?? "no clutter"}; {movedHeld}{originalHeld}{roundTripHeld})");

                Same(ctx, "Original after a switch from Enhanced", freshOriginal, switchedOriginal);
                Same(ctx, "Enhanced after a round trip through Original", freshEnhanced, roundTrip);
                WriteMismatchedTexts(ctx, freshOriginal, switchedOriginal, freshEnhanced, roundTrip);
                ctx.Check(freshEnhanced.Layers != freshOriginal.Layers && freshEnhanced.Shaders != freshOriginal.Shaders,
                    $"ABLE-TO-FAIL CONTROL: the two modes' fresh readings differ ({freshEnhanced.Layers} against {freshOriginal.Layers})");
                ctx.Check(freshOriginal.AlphaLevels is > 0 and <= 16 && freshEnhanced.AlphaLevels > 16,
                    $"ABLE-TO-FAIL CONTROL: the alpha-plane textures hold 16 alpha levels at most on the faithful path and more under Enhanced ({freshOriginal.AlphaLevels} against {freshEnhanced.AlphaLevels})");
                ctx.Check(freshEnhanced.EdgeRanged > 0 && freshOriginal.EdgeRanged == 0,
                    $"the map edge's clutter copies stop at their fade under Enhanced alone ({freshEnhanced.EdgeRanged} ranged against {freshOriginal.EdgeRanged})");
                ctx.Check(freshEnhanced.Puffs.Length > 0 && freshOriginal.Puffs.Length == 0,
                    $"the rendered cloud puffs draw under Enhanced alone ({freshEnhanced.Puffs})");
                ctx.Check(freshEnhanced.SunCasts && !freshOriginal.SunCasts && !switchedOriginal.SunCasts,
                    $"the sun casts under Enhanced and not on the faithful path, switched or fresh");
                ctx.Check(switchedOriginal.Omnis == 0 && freshOriginal.Omnis == 0,
                    $"and no world omni stays lit on the faithful path ({switchedOriginal.Omnis} switched, {freshOriginal.Omnis} fresh)");
                ctx.WriteArtifact("test-graphics-live-switch.txt",
                    $"fresh original\n{freshOriginal}\nswitched original\n{switchedOriginal}\nfresh enhanced\n{freshEnhanced}\nround trip\n{roundTrip}\n");

                EnhancedLook.ApplyViewDistance("veryfar", enhanced.Session);
                var veryFar = Cells(enhanced);
                EnhancedLook.ApplyViewDistance("unlimited", enhanced.Session);
                var unlimited = Cells(enhanced);
                EnhancedLook.ApplyViewDistance(ViewDistance.Default, enhanced.Session);
                var cellsAgain = Cells(enhanced);
                ctx.Check(cells.Ranged > 0 && veryFar.MaxRange > cells.MaxRange,
                    $"a live move to Very Far reaches farther than the launch distance ({veryFar.MaxRange:0} m against {cells.MaxRange:0} m)");
                ctx.Check(unlimited.Ranged == 0 && unlimited.Cells > 0, $"Unlimited leaves no cell a range ({unlimited})");
                ctx.Check(veryFar.EdgeMax > cells.EdgeMax && cells.EdgeMax > 0f && unlimited.EdgeMax == 0f && cellsAgain.EdgeMax == cells.EdgeMax,
                    $"the map edge's clutter copies follow each move ({cells.EdgeMax:0}, {veryFar.EdgeMax:0}, {unlimited.EdgeMax:0}, {cellsAgain.EdgeMax:0} m)");
                ctx.Check(cellsAgain.Text == cells.Text, $"and back at the launch distance the cells are the first build's ({cellsAgain} against {cells})");

                ApplyWater(enhanced, WaterQualitySetting.Flat);
                string flat = OceanState(enhanced);
                ApplyWater(enhanced, WaterQualitySetting.Waves);
                ctx.Check(flat == "0 in tree" && enhanced.Session.Ocean?.Built == true && OceansUnder(ctx.Host) == 1,
                    $"a live move to flat water drops the ocean ({flat}) and back to waves builds exactly one ({OceansUnder(ctx.Host)} under the host)");
                ocean = FirstOcean(ctx.Host);
            }
            finally
            {
                enhanced.Close();
            }
            Left(ctx, ocean, "the switched Enhanced session");
            ctx.Check(Effects.OceanMask.Live == null, $"and with the ocean gone the hide's mask globals hold their no-sea defaults");
        }
        finally
        {
            WaterQualitySetting.Resolve(launchedWater, null, null);
            Restore(wasEnhanced);
        }
    }

    [Suite("spyglass-sun",
        "under Enhanced the world sun sits on the layer every pane camera draws and the spyglass disc's "
        + "camera leaves out, and one shadowless copy on the disc's own layer, which no pane draws, "
        + "matches the sun's bearing, colour and energy; each disc, and no pane, carries the flat-sea "
        + "marker, and every pane, and no disc, draws the near vegetation models' layer: in a two-pane flight with one disc per pane, "
        + "at every Shadow Quality level including Off, across a zone crossing the weather rig lights, "
        + "and after a live switch to Original (copy freed, sun back on layer 1, each disc the pane's "
        + "view less its own airframe) and back; a fresh Original flight builds no copy and moves no layer")]
    internal static void SpyglassSunLayers(TestContext ctx)
    {
        RequireData(ctx);
        ZrdrSet crossZrdr = ctx.MissionZrdr("C2", "MP2");
        ctx.RequireData(crossZrdr, $"C2/MP2 mission zrdr");
        bool wasEnhanced = GraphicsMode.Enhanced;
        try
        {
            var original = Open(ctx, enhanced: false, players: 2);
            try
            {
                if (!original.Built)
                {
                    ctx.Check(false, $"the Original two-pane session builds");
                    return;
                }
                ctx.Check(original.Session.SpyglassSun == null && Count<SpyglassSun>(original.Session) == 0,
                    $"a fresh Original flight builds no spyglass sun");
                ctx.Check(original.Sun.Layers == 1u, $"and its sun stays on layer 1 (0x{original.Sun.Layers:X5})");
                DiscMasks(ctx, original, false, "fresh Original");
            }
            finally
            {
                original.Close();
            }

            var enhanced = Open(ctx, enhanced: true, players: 2);
            try
            {
                if (!enhanced.Built)
                {
                    ctx.Check(false, $"the Enhanced two-pane session builds");
                    return;
                }
                SunCopied(ctx, enhanced, "fresh Enhanced");
                DiscMasks(ctx, enhanced, true, "fresh Enhanced");
                foreach (string word in ShadowQualitySetting.Words)
                {
                    var plan = ShadowQualitySetting.PlanFor(word);
                    ShadowQualitySetting.ApplyTo(enhanced.Sun, plan, true, false, (_, _) => { });
                    var copy = enhanced.Session.SpyglassSun;
                    copy?._Process(0.0);
                    ctx.Check(copy != null && SpyglassSun.Matches(enhanced.Sun, copy) && enhanced.Sun.ShadowEnabled == plan.Cast,
                        $"Shadow Quality {word}: the copy matches the sun with no shadow of its own while the sun casts={enhanced.Sun.ShadowEnabled} ({Light(enhanced.Sun)} against {(copy != null ? Light(copy) : "no copy")})");
                }
                ShadowQualitySetting.ApplyTo(enhanced.Sun, ShadowQualitySetting.Sun, true, false, (_, _) => { });

                Switch(enhanced, false);
                ctx.Check(enhanced.Session.SpyglassSun == null && Count<SpyglassSun>(enhanced.Session) == 0,
                    $"switched to Original, the copy is freed");
                ctx.Check(enhanced.Sun.Layers == 1u, $"and the sun is back on layer 1 (0x{enhanced.Sun.Layers:X5})");
                DiscMasks(ctx, enhanced, false, "switched to Original");
                Switch(enhanced, true);
                SunCopied(ctx, enhanced, "switched back to Enhanced");
                DiscMasks(ctx, enhanced, true, "switched back to Enhanced");
            }
            finally
            {
                enhanced.Close();
            }

            ZoneCrossing(ctx, crossZrdr);
        }
        finally
        {
            Restore(wasEnhanced);
        }
    }

    [Suite("graphics-volumetric-clouds-gi",
        "the Volumetric Clouds and Global Illumination options follow a live apply in an Enhanced C1C flight: "
        + "clouds off, quarter, full, half and off build the clouds node holding the zone, night off and the deck hidden, "
        + "keep the same node at the word's march divisor between resolutions, take every placed zeppelin hull to leave a bubble round, move a puffer's draw past the slab "
        + "and back with its Enhanced text dimmed by the slab's transmittance and its mix background rebuilt from the march's trace there alone, "
        + "swap the tracers and gun smoke to veiled twins at the puffers' priority and back to their own materials, "
        + "move the rain past them and back, give the cloud shadows the chapter's clouds layer and back, "
        + "and draw both band zones with the camera state held across the band; "
        + "then free it with the zone hold, night flag, deck hide and ground-shadow global back at their off "
        + "values, the next tick re-reading the state and narrowing the cull mask to it; GI on and off turns SDFGI and SSIL on the session Environment and off again")]
    internal static void VolumetricCloudsAndGi(TestContext ctx)
    {
        RequireData(ctx, CloudsChapter);
        bool wasEnhanced = GraphicsMode.Enhanced;
        var wasClouds = VolumetricCloudsSetting.Lookup.Current;
        var wasGi = GlobalIlluminationSetting.Lookup.Current;
        try
        {
            ApplyOption(null, VolumetricCloudsSetting.Lookup, VolumetricCloudsSetting.Off);
            ApplyOption(null, GlobalIlluminationSetting.Lookup, GlobalIlluminationSetting.Off);
            var live = Open(ctx, enhanced: true, chapter: CloudsChapter, extra: "--zeppelins");
            try
            {
                if (!live.Built || live.Session.Weather is not { } weather)
                {
                    ctx.Check(false, $"the Enhanced {CloudsChapter} session builds with weather");
                    return;
                }

                string off = CloudsState(live, weather);
                ctx.Check(off == CloudsOff && PcGround() == Vector4.Zero,
                    $"built with the option off, no clouds stand and nothing is held ({off}, csky_pc_ground {PcGround()})");
                // A puffer built before the clouds, whose layer must follow them past the slab and back.
                var image = Image.CreateEmpty(1, 1, false, Image.Format.Rgba8);
                image.Fill(Colors.White);
                var puffer = new MultiMeshEmitterRenderer(TextureUpload.Create(image), 1, new[] { false }, softParticles: false);
                var pufferOwner = new Node3D();
                ctx.Host.AddChild(pufferOwner);
                puffer.Attach(pufferOwner, 1, cullMargin: 1f);
                var pufferMaterial = (ShaderMaterial)pufferOwner.GetChild<MultiMeshInstance3D>(0).MaterialOverride;
                ctx.Check(pufferMaterial.Shader.Code.Contains("csky_pc_veil_at(", StringComparison.Ordinal)
                    && !MultiMeshEmitterRenderer.VariantCode(true, false, enhanced: false, stereo: false).Contains("csky_pc_veil", StringComparison.Ordinal),
                    $"the Enhanced puffer text dims each particle by the slab's transmittance, and the faithful text carries no such term");
                // A weapon pool built before the clouds, whose sprites must follow the puffers past the slab and back.
                var weapons = new Flight.Weapons.ProjectilePool(new TextureArchive(ctx.ChapterTextures("C1")), null, null);
                ctx.Host.AddChild(weapons);
                VolumetricClouds? standing = null;
                foreach (var (word, divisor) in new[]
                {
                    (VolumetricCloudsSetting.Off, 0), (VolumetricCloudsSetting.Quarter, 4), (VolumetricCloudsSetting.Full, 1),
                    (VolumetricCloudsSetting.Half, 2), (VolumetricCloudsSetting.Off, 0),
                })
                {
                    ApplyOption(live, VolumetricCloudsSetting.Lookup, word);
                    bool on = divisor > 0;
                    string state = CloudsState(live, weather);
                    var node = CloudsNode(live);
                    // C1C draws a layer, so on writes the ground global.
                    ctx.Check(on ? state == CloudsOn && PcGround() != Vector4.Zero : state == CloudsOff && PcGround() == Vector4.Zero,
                        $"a live move to {word} {(on ? "builds the clouds and holds the zone" : "frees them and restores the zone")} ({state}, csky_pc_ground {PcGround()})");
                    if (on)
                    {
                        // Between resolutions the same node stands and only re-marches.
                        ctx.Check(VolumetricCloudsSetting.MarchDivisor == divisor && (standing == null || node == standing),
                            $"at {word} the march divisor is {divisor} on {(standing == null ? "the clouds just built" : "the same clouds node")} (divisor {VolumetricCloudsSetting.MarchDivisor}, same node {node == standing})");
                        // C1C's zeppelins fly in the band, so each needs a bubble of clear air.
                        int zeppelins = live.Session.ZeppelinHulls?.LiveCount ?? 0;
                        ctx.Check(zeppelins > 0 && node?.HullCount == zeppelins,
                            $"at {word} the clouds take every one of {CloudsChapter}'s placed zeppelins to leave a bubble round ({node?.HullCount} of {zeppelins})");
                    }

                    puffer.Show(0);
                    int wantPriority = on ? Display.HeadLockedQuads.OverSlabPriority : 0;
                    ctx.Check(pufferMaterial.RenderPriority == wantPriority,
                        $"at {word} a puffer draws at priority {wantPriority}, {(on ? "after the slab and before the rain" : "among the world's transparents")} ({pufferMaterial.RenderPriority})");
                    // The screen copy predates the slab, so over it the mix background must answer the march's trace.
                    string wantMix = MultiMeshEmitterRenderer.VariantCode(true, false, enhanced: true, stereo: false, overSlab: on);
                    bool faithfulSame = MultiMeshEmitterRenderer.VariantCode(true, false, enhanced: false, stereo: false, overSlab: true)
                        == MultiMeshEmitterRenderer.VariantCode(true, false, enhanced: false, stereo: false);
                    ctx.Check(pufferMaterial.Shader.Code == wantMix && wantMix.Contains("dst_copy", StringComparison.Ordinal) == on && faithfulSame,
                        $"ABLE-TO-FAIL CONTROL: at {word} a puffer's mix text {(on ? "composites against the cloud rebuilt from the march's trace" : "is its text with no slab, byte for byte")}, and the faithful text is one text both ways (worn matches {pufferMaterial.Shader.Code == wantMix}, faithful same {faithfulSame})");
                    int wantRain = on ? Display.HeadLockedQuads.RainOverSlabPriority : 0;
                    ctx.Check(Precipitation.DrawPriority == wantRain,
                        $"at {word} the rain draws at priority {wantRain}, {(on ? "after the puffers over the slab" : "among the world's transparents")} ({Precipitation.DrawPriority})");
                    ctx.Check(CloudShadow.Live is { } shadows && shadows.CloudsLayer == on && shadows.Tune == shadows.Saved,
                        $"at {word} the cloud shadows take the chapter's {(on ? "clouds layer" : "base tune")} ({(CloudShadow.Live is { } s ? $"clouds layer {s.CloudsLayer}, {s.Tune.Describe()}" : "none standing")})");
                    weapons._Process(0.0);
                    var (tracer, smoke, impact) = weapons.WornMaterials();
                    bool ours = tracer is ShaderMaterial { Shader: { } ts } && smoke is ShaderMaterial { Shader: { } ss }
                        && ts.Code.Contains("blend_premul_alpha", StringComparison.Ordinal) && ss.Code.Contains("blend_mix", StringComparison.Ordinal)
                        && ts.Code.Contains("csky_pc_veil_at(", StringComparison.Ordinal) && ss.Code.Contains("csky_pc_veil_at(", StringComparison.Ordinal);
                    ctx.Check(ours && tracer.RenderPriority == wantPriority && smoke.RenderPriority == wantPriority,
                        $"at {word} the tracers and gun smoke draw Enhanced's own veiled look at priority {wantPriority}, with the puffers ({tracer.GetType().Name} {tracer.RenderPriority}, {smoke.GetType().Name} {smoke.RenderPriority})");
                    bool twin = impact is ShaderMaterial { Shader: { } hit } && hit.Code.Contains("blend_add", StringComparison.Ordinal) && hit.Code.Contains("csky_pc_veil_at(", StringComparison.Ordinal);
                    ctx.Check(on ? twin && impact.RenderPriority == wantPriority : impact is StandardMaterial3D { RenderPriority: 0 },
                        $"at {word} the impact flash draws {(on ? $"a veiled twin at priority {wantPriority}" : "its own StandardMaterial3D at 0")} ({impact.GetType().Name} {impact.RenderPriority})");
                    // The slab reads opaque depth alone, so a blended surface drawn before it is painted over against the sky.
                    var (blended, lifted, atZero, strayVeil) = BlendedCensus(live, wantPriority);
                    ctx.Check(blended > 0 && strayVeil == 0 && (on ? lifted > 0 && atZero == 0 : lifted == 0 && atZero > 0),
                        $"at {word} the world's blended surfaces draw {(on ? $"veiled at priority {wantPriority}, with the puffers" : "unveiled at 0")}, and one at another priority is never veiled ({blended} blended: {lifted} veiled at {wantPriority}, {atZero} at 0, {strayVeil} veiled elsewhere)");
                    standing = node;
                    if (weather.Mission is { HasCloudBand: true } band)
                    {
                        // Held, both band zones draw and the state stays put across the band, so C4's mountain tops show.
                        // Released, the next tick re-reads the state and the mask narrows to it.
                        var zone = ZoneAcross(live, weather, band.CloudBandCentre);
                        uint both = ZoneGate.LayerFor(1) | ZoneGate.LayerFor(2);
                        ctx.Check(on ? zone.Under == zone.Before && zone.Over == zone.Before && zone.Mask == both
                                : zone.Under == 1 && zone.Over == 2 && zone.Mask == ZoneGate.LayerFor(2),
                            $"at {word} the camera's zone band is {(on ? "both band zones, its state held" : "its own state's alone")} (state {zone.Before} -> under {zone.Under}, over {zone.Over}, band 0x{zone.Mask:X5})");
                    }
                    else
                    {
                        ctx.Check(false, $"{CloudsChapter} carries a cloud band to cross");
                    }
                    // Last while the clouds stand: the move to off that follows puts the shadows' saved tune back.
                    if (word == VolumetricCloudsSetting.Half)
                        CloudLabSavesBoth(ctx);
                }

                pufferOwner.QueueFree();
                weapons.QueueFree();

                foreach (string word in new[] { GlobalIlluminationSetting.On, GlobalIlluminationSetting.Off })
                {
                    ApplyOption(live, GlobalIlluminationSetting.Lookup, word);
                    bool on = word == GlobalIlluminationSetting.On;
                    ctx.Check(live.Env.SdfgiEnabled == on && live.Env.SsilEnabled == on,
                        $"a live move of GI to {word} leaves SDFGI {(on ? "on" : "off")} (sdfgi={live.Env.SdfgiEnabled} ssil={live.Env.SsilEnabled})");
                    ctx.Check(!live.Env.SdfgiUseOcclusion,
                        $"GI {word} keeps SDFGI's occlusion off, which an export draws as dark squares on the sea (#384)");
                }
            }
            finally
            {
                live.Close();
            }

            ctx.Check(!WeatherRig.NightOff && TerrainShadow.Strength == 1f && !GlobalIllumination.SkyLightLive
                    && GlobalIllumination.Energy == ZoneLighting.Default.SdfgiEnergy,
                $"the closed session leaves the night flag off and the shadow and GI state at their defaults (strength {TerrainShadow.Strength:0.##}, sky light {GlobalIllumination.SkyLightLive}, energy {GlobalIllumination.Energy:0.##})");
            float density = VolumetricClouds.UniformDefaults.GetValueOrDefault("density_gain", -1f);
            float accum = VolumetricClouds.UniformDefaults.GetValueOrDefault("accum", -1f);
            ctx.Check(density == 0.025f && accum == 0.75f,
                $"the slab's uniform defaults read from its shader text ({VolumetricClouds.UniformDefaults.Count} floats, density_gain {density}, accum {accum})");
        }
        finally
        {
            ApplyOption(null, VolumetricCloudsSetting.Lookup, wasClouds.Word ?? VolumetricCloudsSetting.Default);
            // Off, the --det fallback, since the shared Default is on.
            ApplyOption(null, GlobalIlluminationSetting.Lookup, wasGi.Word ?? GlobalIlluminationSetting.Off);
            Restore(wasEnhanced);
        }
    }

    [Suite("city-buildings",
        "C5's shipped Enhanced city at rich and near, against a build with no hulls: the collision shapes, attachments and "
        + "region bodies equal the bare build's and its visible clutter nodes are at most the bare build's; every stamp with "
        + "a hull stands in exactly one box cell; the near models stand outside the clutter root with no collider and neither "
        + "city shader declares an instance uniform; the stamps standing on a hand-built tile draw collapsed in the box cells "
        + "(#363); C5's squeezed cblock7 stamps draw and collide only under Faithful and the lots the city restamps in their "
        + "place only while it is drawn, through a live switch, no restamped one doubling an original and none rising out of a crater (#381); the floor's variant pick run on the GPU from the world shader's own text equals the CPU's over a lattice of "
        + "world points, and each dressing instance stands in a block of the variant that pick gives its cell, the cblock2 "
        + "tiles over cblock4's set among them, in nodes with no collider")]
    internal static void CityBuildings(TestContext ctx)
    {
        RequireData(ctx, "C5");
        bool wasEnhanced = GraphicsMode.Enhanced;
        string launched = VegetationQualitySetting.Word;
        string launchedModels = Utils.VegetationModelsSetting.Word;
        string root = CityModels.Root;
        try
        {
            VegetationQualitySetting.Resolve(VegetationQualitySetting.Rich, null, null);
            Utils.VegetationModelsSetting.Resolve(Utils.VegetationModelsSetting.Near, null, null);
            CityModels.Root = CityModels.ShippedRoot;
            var paints = Mech3.City.CityGround.Layout.Parse(FileAccess.GetFileAsString($"{CityModels.Root}/C5/ground_layout.json")).Paints;
            // A square paint's block cells and a diagonal paint's strips. Then the strips from the least corner of the
            // cblock2 tiles over cblock4's set, which stands across their street.
            var lattice = new Vector2(-14000.37f, -13000.21f);
            var acrossCblock4 = new Vector2(-9472f, -3584f);
            foreach (var (paint, origin) in new[] { ("cblock7", lattice), ("cblock2", lattice), ("cblock2", acrossCblock4) })
            {
                var (gpu, cpu) = FloorPicks(ctx, paints[paint], origin);
                int same = gpu.Zip(cpu).Count(p => p.First == p.Second);
                ctx.Check(gpu.Count == cpu.Count && cpu.Count > 0 && same == cpu.Count,
                    $"{paint} from {origin}: the world shader's pick on the GPU equals the CPU's at {same} of {cpu.Count} world points (first {gpu.FirstOrDefault():x6} against {cpu.FirstOrDefault():x6})");
            }

            CityModels.Root = System.IO.Path.Combine(ctx.ScratchDir, "no-city");
            var bare = Open(ctx, true, 1, "C5");
            CityReading? off = null;
            try
            {
                if (bare.Built && bare.Session.Vegetation?.Clutter is { ExportedKinds: { } bareKinds } bareClutter && ClutterRoot(bare.Session) is { } bareRoot)
                    off = ReadCity(bareClutter, bareKinds, bareRoot);
            }
            finally
            {
                bare.Close();
            }

            CityModels.Root = CityModels.ShippedRoot;
            var live = Open(ctx, true, 1, "C5");
            try
            {
                if (off is not { } b || !live.Built || live.Session.Vegetation?.Clutter is not { ExportedKinds: { } kinds, ModelRoot: { } models } clutter
                    || ClutterRoot(live.Session) is not { } cityRoot || live.Session.Vegetation?.Dressing is not { } dressing)
                {
                    ctx.Check(false, $"both C5 sessions build their clutter, the shipped one with a model root and its dressing");
                    return;
                }
                var on = ReadCity(clutter, kinds, cityRoot);
                ctx.Check(on.Collision == b.Collision && on.Bodies == b.Bodies && on.Colliders == b.Colliders,
                    $"collision equals the bare build's ({on.Collision}; {on.Bodies.Length} body chars)");
                ctx.Check(on.Visible <= b.Visible, $"the visible clutter nodes are at most the bare build's ({on.Visible} against {b.Visible})");

                var hulls = kinds.Where(k => k.City?.Box != null).ToList();
                var boxStamps = hulls.Select(k => k.City!.Box!).Distinct().SelectMany(m => CityCells(cityRoot, m)).SelectMany(CellStamps)
                    .OrderBy(s => s, StringComparer.Ordinal).ToList();
                var stamps = hulls.SelectMany(k => k.Placements).Select(Key).OrderBy(s => s, StringComparer.Ordinal).ToList();
                ctx.Check(hulls.Count > 0 && boxStamps.SequenceEqual(stamps), $"every stamp with a hull stands in exactly one box cell ({boxStamps.Count} of {stamps.Count})");
                var hull = CityModels.For("C5", "cb00a");
                string boxCode = hull?.BoxMaterial.Shader.Code ?? "", nearCode = hull?.NearMaterial.Shader.Code ?? "";
                ctx.Check(hull != null && !Under(models, "clutter") && !HasCollider(models)
                        && !boxCode.Contains("instance uniform", StringComparison.Ordinal) && !boxCode.Contains("csky_instance_uniforms", StringComparison.Ordinal)
                        && !nearCode.Contains("csky_instance_uniforms", StringComparison.Ordinal),
                    $"the near models stand outside the clutter root with no collider, and neither city shader declares an instance uniform");

                var solid = kinds.Where(k => k.Solid && k.Model.Length > 0).ToList();
                var onTile = solid.Where(k => k.City?.Hidden != null)
                    .SelectMany(k => Enumerable.Range(0, k.Placements.Count).Where(i => k.City!.Hidden![i]).Select(i => Key(k.Placements[i])))
                    .ToHashSet();
                var boxCollapsed = DrawnStamps(cityRoot, solid.Select(k => k.City?.Box).OfType<Mesh>(), collapsed: true);
                ctx.Check(onTile.Count > 0 && onTile.IsSubsetOf(boxCollapsed),
                    $"the stamps on a hand-built tile draw collapsed in the box cells ({onTile.Count} origins, {onTile.Count(boxCollapsed.Contains)} collapsed)");

                var placed = dressing.Placements;
                int wrong = placed.Count(p => Mech3.City.CityGround.CellOf(p.Spec, p.Transform.Origin.X, p.Transform.Origin.Z) != p.Cell
                    || p.Variant != (int)(Mech3.City.CityGround.Pick(p.Cell.I, p.Cell.J) % (uint)p.Variants));
                ctx.Check(placed.Count > 0 && wrong == 0, $"each of {placed.Count} dressing instances stands in a block of the variant its cell picks ({wrong} wrong)");
                // The two tiles run 512 m along Z.
                int across = placed.Count(p => p.Transform.Origin.X >= acrossCblock4.X && p.Transform.Origin.X < acrossCblock4.X + 256f
                    && p.Transform.Origin.Z >= acrossCblock4.Y && p.Transform.Origin.Z < acrossCblock4.Y + 512f);
                ctx.Check(across > 0, $"the cblock2 tiles over cblock4's set, which stands across their street, are floored and dressed ({across} instances)");
                ctx.Check(!HasCollider(dressing.Root), $"the dressing stands no collider");

                var squeezed = kinds.Where(k => k.Squeezed != null).SelectMany(k => k.Squeezed!.Select(i => (Kind: k, I: i))).ToList();
                var restamped = kinds.Where(k => k.Restamped).SelectMany(k => Enumerable.Range(0, k.Placements.Count).Select(i => (Kind: k, I: i))).ToList();
                var originals = kinds.Where(k => k.Solid && !k.Restamped)
                    .SelectMany(k => k.Placements.Where((_, i) => k.Squeezed?.Contains(i) != true)).Select(p => p.Origin).ToList();
                int doubled = restamped.Count(s => s.Kind.Solid && originals.Exists(o => o.DistanceTo(s.Kind.Placements[s.I].Origin) < 2f));
                ctx.Check(squeezed.Count > restamped.Count && restamped.Count > 0 && doubled == 0,
                    $"{squeezed.Count} squeezed stamps give way to {restamped.Count}, {doubled} of them within 2 m of an original building");
                foreach (bool city in new[] { true, false, true })
                {
                    if (city != GraphicsMode.Enhanced)
                        Switch(live, city);
                    int Standing(List<(Mech3.Scene.ClutterBuilder.KindExport Kind, int I)> of) =>
                        of.Count(s => s.Kind.Instances!.GetInstanceTransform(s.I).Basis.Determinant() != 0f);
                    var (band, lots) = StripHits(cityRoot, kinds);
                    ctx.Check(Standing(squeezed) == (city ? 0 : squeezed.Count) && Standing(restamped) == (city ? restamped.Count : 0),
                        $"city {city}: {Standing(squeezed)} squeezed and {Standing(restamped)} restamped stamps stand");
                    ctx.Check(city ? band == 0 && lots > 0 : band > 0 && lots == 0,
                        $"city {city}: rays down on the north strip hit {band} squeezed and {lots} restamped buildings");
                }

                // A crater over the strip's middle in the city takes the hidden band's stamps too.
                var crater = Mech3.CraterShape.At(new Vector3(-8832f, 5f, -1216f), radius: 60f);
                int swallowed = squeezed.Count(s => crater.Covers(s.Kind.Placements[s.I].Origin));
                Mech3.Scene.ClutterCull.Destroy(cityRoot, crater);
                Switch(live, false);
                int risen = squeezed.Count(s => crater.Covers(s.Kind.Placements[s.I].Origin)
                    && s.Kind.Instances!.GetInstanceTransform(s.I).Basis.Determinant() != 0f);
                ctx.Check(swallowed > 0 && risen == 0, $"of {swallowed} squeezed stamps a crater swallowed in the city, {risen} stand under Faithful");
            }
            finally
            {
                live.Close();
            }
        }
        finally
        {
            CityModels.Root = root;
            Utils.VegetationModelsSetting.Resolve(launchedModels, null, null);
            VegetationQualitySetting.Resolve(launched, null, null);
            Restore(wasEnhanced);
        }
    }

    [Suite("city-deferred",
        "C2 opened under Original at rich and near reads none of its Enhanced city: no building takes a hull, the dressing "
        + "is unplaced and the floor images unread; a live switch to Enhanced reads them, the box cells hold every stamp "
        + "with a hull, and the hull kinds, box cells, near nodes and dressing instances equal a session opened under Enhanced")]
    internal static void CityDeferred(TestContext ctx)
    {
        RequireData(ctx, "C2");
        bool wasEnhanced = GraphicsMode.Enhanced;
        string launched = VegetationQualitySetting.Word;
        string launchedModels = Utils.VegetationModelsSetting.Word;
        string root = CityModels.Root;
        try
        {
            VegetationQualitySetting.Resolve(VegetationQualitySetting.Rich, null, null);
            Utils.VegetationModelsSetting.Resolve(Utils.VegetationModelsSetting.Near, null, null);
            // Forgets every hull read before, so the switch below reads its own.
            CityModels.Root = CityModels.ShippedRoot;
            CityCount? switched = null;
            var live = Open(ctx, false, 1, "C2");
            try
            {
                if (!live.Built || live.Session.Vegetation is not { Clutter.ExportedKinds: { } kinds, Dressing: { } dressing } || ClutterRoot(live.Session) is not { } cityRoot)
                {
                    ctx.Check(false, $"the C2 session under Original builds its clutter and its dressing");
                    return;
                }
                ctx.Check(kinds.All(k => k.City == null) && dressing.Placements.Count == 0 && !dressing.Floor.Filled,
                    $"under Original no kind holds a hull ({kinds.Count(k => k.City != null)}), the dressing places none ({dressing.Placements.Count}) and the floor images are unread");
                Switch(live, true);
                switched = CountCity(kinds, cityRoot, dressing);
                ctx.Check(switched is { Hulls: > 0, Near: > 0, Placed: > 0 } c && c.BoxStamps == c.Stamps && dressing.Floor.Filled,
                    $"switched to Enhanced, the box cells hold every stamp with a hull ({switched}) and the floor images are read");
            }
            finally
            {
                live.Close();
            }

            var built = Open(ctx, true, 1, "C2");
            try
            {
                var opened = built.Built && built.Session.Vegetation is { Clutter.ExportedKinds: { } kinds, Dressing: { } dressing } && ClutterRoot(built.Session) is { } cityRoot
                    ? CountCity(kinds, cityRoot, dressing) : (CityCount?)null;
                ctx.Check(switched != null && opened == switched, $"the switched session's city {switched} equals a session opened under Enhanced {opened}");
            }
            finally
            {
                built.Close();
            }
        }
        finally
        {
            CityModels.Root = root;
            Utils.VegetationModelsSetting.Resolve(launchedModels, null, null);
            VegetationQualitySetting.Resolve(launched, null, null);
            Restore(wasEnhanced);
        }
    }

    [Suite("canopy-activation",
        "the islands C3's scripts hide carry no Enhanced vegetation in a flight at rich, CM02's by name and CM01's by area "
        + "toggle: no canopy clump, no crown model and no Rich card (the brushed palms included) stands in a canopy cell "
        + "painted only by a switched-off world node; switching those islands on builds clumps and crowns over them, and "
        + "switching them off again takes them away; the crown models stand outside the clutter root with no collider and "
        + "no instance uniform")]
    internal static void CanopyActivation(TestContext ctx)
    {
        RequireData(ctx, "C3");
        bool wasEnhanced = GraphicsMode.Enhanced;
        string launched = VegetationQualitySetting.Word;
        string launchedModels = VegetationModelsSetting.Word;
        try
        {
            VegetationQualitySetting.Resolve(VegetationQualitySetting.Rich, null, null);
            VegetationModelsSetting.Resolve(VegetationModelsSetting.Near, null, null);
            Mission("M02");
            Mission("M01");
        }
        finally
        {
            VegetationModelsSetting.Resolve(launchedModels, null, null);
            VegetationQualitySetting.Resolve(launched, null, null);
            Restore(wasEnhanced);
        }

        void Mission(string mission)
        {
            var live = Open(ctx, true, 1, "C3", $"--mission={mission}");
            try
            {
                if (!live.Built || live.Session.Vegetation?.CanopyClumpField is not { } field || live.Session.Vegetation?.Clutter is not { } clutter
                    || clutter.Vegetation is not { } entry || clutter.Gamez.FindByName("world1") is not { HasArea: true } w)
                {
                    ctx.Check(false, $"the rich C3 {mission} flight builds its clumps");
                    return;
                }
                var crownRoot = field.Models;
                int uniforms = crownRoot != null ? InstanceUniformNodes(crownRoot).All : -1;
                ctx.Check(crownRoot != null && !UnderClutter(crownRoot) && !HasCollider(crownRoot) && uniforms == 0,
                    $"C3 {mission}'s crown models stand outside the clutter root with no collider and no instance uniform ({uniforms})");

                // The switched-off nodes read off the built world, and those holding canopy ground under them: the islands.
                Func<string, bool> canopy = t => CanopyMask.IsCanopy(entry, t);
                var holders = Mech3.Vegetation.VegetationGround.Holders(clutter.Gamez, canopy);
                var off = new HashSet<int>();
                var islands = new List<Node3D>();
                Walk(live.Session, node =>
                {
                    if (node is not Node3D { Visible: false } n || !n.HasMeta(BuiltNode.IndexMeta))
                        return;
                    off.Add(n.GetMeta(BuiltNode.IndexMeta).AsInt32());
                    bool holds = false;
                    Walk(n, d => holds |= d.HasMeta(BuiltNode.IndexMeta) && holders.Contains(d.GetMeta(BuiltNode.IndexMeta).AsInt32()));
                    if (holds && n.GetParent() is Node3D parent && parent.IsVisibleInTree())
                        islands.Add(n);
                });
                // The islands' ground: the cells the picks paint only through switched-off nodes. The shown bake keeps the
                // brush's canopy on visible land, never on the sea, the ground under an island the brush must not take.
                CanopyMask Bake(Func<GameZNode, bool>? prune, bool brushed) => CanopyMask.FromPainted(
                    Mech3.Vegetation.VegetationGround.Painted(clutter.Gamez, canopy, switchedOff: prune), w.AreaLeft, w.AreaTop, w.AreaRight, w.AreaBottom,
                    clutter.Mask, !brushed || clutter.Mask is not { } brush ? Array.Empty<Vector3>()
                        : Mech3.Vegetation.VegetationGround.Painted(clutter.Gamez, t => !TextureArchive.IsSea(t) && Mech3.Vegetation.VegetationScatter.Brushed(entry, t) is { Canopy: true }, switchedOff: prune)
                            .Chunk(3).Where(t => brush.ThickenedIn(t.Min(p => p.X), t.Min(p => p.Z), t.Max(p => p.X), t.Max(p => p.Z))).SelectMany(t => t).ToArray());
                var every = Bake(null, false);
                var shown = Bake(n => off.Contains(n.Index), true);
                bool OnHidden(Vector3 at) => every.CellAt(at.X, at.Z) is int c and >= 0 && every.PaintedShare(c) > 0f && shown.PaintedShare(c) == 0f;
                (int Clumps, int Crowns) Over(Mech3.Vegetation.CanopyClumps.Field f) => (f.Clumps.Count(c => OnHidden(c.Base)), f.Crowns.Count(c => OnHidden(c.At)));
                // Every Rich card standing there, the brushed palms and their near models among them.
                int RichCards() => (clutter.ExportedKinds ?? new List<ClutterBuilder.KindExport>()).Select((k, e) => k.Rich is { } r
                    ? r.Placements.Where((p, i) => p.Basis.Determinant() != 0f && clutter.Activation?.IsHidden(e, i) != true && OnHidden(p.Origin)).Count() : 0).Sum();

                int hiddenCells = Enumerable.Range(0, every.Width * every.Height).Count(c => every.PaintedShare(c) > 0f && shown.PaintedShare(c) == 0f);
                ctx.Check(islands.Count > 0 && hiddenCells > 0,
                    $"C3 {mission}'s script switches off {islands.Count} island(s) holding canopy, {hiddenCells} canopy cells painted by them alone");
                var (clumps, crowns) = Over(field);
                int cards = RichCards();
                ctx.Check(clumps == 0 && crowns == 0 && cards == 0,
                    $"{mission} at mission start: no clump ({clumps} of {field.Clumps.Count}), no crown model ({crowns} of {field.Crowns.Count}) and no Rich card ({cards}) stands over hidden canopy alone");

                foreach (var island in islands)
                    AnimRuntime.SetSubtreeActive(island, true);
                live.Session.Vegetation?.FollowGroundSwitch();
                var on = live.Session.Vegetation?.CanopyClumpField;
                var (clumpsOn, crownsOn) = on != null ? Over(on) : (0, 0);
                ctx.Check(clumpsOn > 0 && crownsOn > 0,
                    $"{mission} switched on, the islands carry {clumpsOn} clump(s) and {crownsOn} crown model(s) over their canopy");

                foreach (var island in islands)
                    AnimRuntime.SetSubtreeActive(island, false);
                live.Session.Vegetation?.FollowGroundSwitch();
                var again = live.Session.Vegetation?.CanopyClumpField;
                var (clumpsOff, crownsOff) = again != null ? Over(again) : (-1, -1);
                ctx.Check(clumpsOff == 0 && crownsOff == 0 && again!.Clumps.Count == field.Clumps.Count && again.Crowns.Count == field.Crowns.Count,
                    $"{mission} switched off again, they carry none ({clumpsOff} clumps, {crownsOff} crowns) and the field is the first build's size ({again?.Clumps.Count} clumps)");
            }
            finally
            {
                live.Close();
            }
        }
    }

    [Suite("vegetation-hangars",
        "Enhanced flights at vegetation quality rich keep every standing hangar's floor clear: C1 MP2 and C3 MP2 (rabaset1, ctf_1, "
        + "ctf_2), C2 MP1 and C3 MP1 (rabaset1 alone), where no kept Rich or added stamp's card, ground cover card, shell piece (C1's "
        + "cover), canopy clump or crown (C3's painted canopy) reaches a footprint while stamps and cards still grow beside them; "
        + "C3's Instant Action switches every hangar off, so it keeps no footprint; on the generated islands world 813935080 the "
        + "--career-seed=70 strike's airfield keeps every object it stood and 200 m round its paving as a footprint, which no stamp, "
        + "clump or crown reaches; on generated appalachia seed 1 the tunnel's pieces are no footprint, so the hill over its bore "
        + "is not kept clear; on C1 no shell piece stands on a landing strip's cleared mask texel, no ground cover card on a "
        + "bare texel at the strip's edge, and no shell or added stamp on the railway; a crater and an activation hide collapse "
        + "a stamp's near model with its card and a show restores it; no model node declares an instance uniform and the build's "
        + "such nodes stay under a quarter of Godot's buffer; every day zone of every shipped mission and tune layer lights the "
        + "vegetation at about one")]
    internal static void VegetationHangars(TestContext ctx)
    {
        RequireData(ctx, "C1");
        RequireData(ctx, "C2");
        RequireData(ctx, "C3");
        DayZonesLit(ctx);
        bool wasEnhanced = GraphicsMode.Enhanced;
        string launched = VegetationQualitySetting.Word, launchedCover = GroundCoverSetting.Word;
        string launchedModels = VegetationModelsSetting.Word;
        var c3 = ctx.ChapterGamez("C3")!;
        var ia = Mech3.Anim.MissionSetup.Load(ctx.RequireInterp(), "C3", "IA1")!;
        ia.BindPartitions(c3);
        ctx.Check(Mech3.Vegetation.HangarFootprints.Of(c3, ia).Outlines.Count == 0, $"C3's Instant Action script switches every hangar off, so it keeps no footprint");
        try
        {
            VegetationQualitySetting.Resolve(VegetationQualitySetting.Rich, null, null);
            GroundCoverSetting.Resolve(GroundCoverSetting.Cards, null, null);
            VegetationModelsSetting.Resolve(VegetationModelsSetting.Near, null, null);
            foreach (var (chapter, mission, hangars) in new[] { ("C1", "MP2", 3), ("C2", "MP1", 1), ("C3", "MP1", 1), ("C3", "MP2", 3) })
            {
                var live = Open(ctx, true, 1, chapter, $"--mission={mission}");
                try
                {
                    // C1's strips and railway are read off the same shells the hangar check builds.
                    ClearOfHangars(ctx, live, $"{chapter} {mission}", hangars, chapter == "C1" ? shells => StripsAndRailClear(ctx, live, shells) : null);
                    if (chapter == "C1")
                        ModelsFollowStamps(ctx, live);
                }
                finally
                {
                    live.Close();
                }
            }
            var isles = Open(ctx, true, 1, "C3", "--stage=generated:islands,813935080", "--career-seed=70");
            try
            {
                AirfieldClear(ctx, isles);
            }
            finally
            {
                isles.Close();
            }
            var hills = Open(ctx, true, 1, null, "--stage=generated:appalachia,1");
            try
            {
                BoreHillKept(ctx, hills);
            }
            finally
            {
                hills.Close();
            }
        }
        finally
        {
            VegetationModelsSetting.Resolve(launchedModels, null, null);
            GroundCoverSetting.Resolve(launchedCover, null, null);
            VegetationQualitySetting.Resolve(launched, null, null);
            Restore(wasEnhanced);
        }
    }

    [Suite("ocean-harbour-ramp",
        "an Enhanced flight at water quality waves over C2's harbour ramps and C5's water rising to the "
        + "steinmann ship takes each base-sheet ramp off sea level as open sea, which the sheet's hide "
        + "clears whole, so no flat patch stands over the waves; the calm ocean rises with each ramp, never "
        + "standing below it, so no gap opens under the quay or hull it meets; every base-sheet triangle over "
        + "the sea is cleared wherever it lies, so none draws or casts a shadow onto the ocean; and a sheet "
        + "raised off a sea texel no ramp covers still draws")]
    internal static void OceanHarbourRamp(TestContext ctx)
    {
        foreach (string chapter in RampChapters)
            RequireData(ctx, chapter);
        bool wasEnhanced = GraphicsMode.Enhanced;
        string launched = WaterQualitySetting.Word;
        try
        {
            ViewDistance.Set(null);
            WaterQualitySetting.Resolve(WaterQualitySetting.Waves, null, null);
            foreach (string chapter in RampChapters)
            {
                var rig = Open(ctx, enhanced: true, chapter: chapter);
                try
                {
                    var mask = Effects.OceanMask.Live;
                    if (!rig.Built || rig.Session.Ocean?.Built != true || mask == null || rig.Session.WorldScene == null)
                    {
                        ctx.Check(false, $"the Enhanced {chapter} session builds its ocean (built={rig.Built}, ocean={rig.Session.Ocean?.Built == true})");
                        continue;
                    }
                    var sheet = SheetOverSea(rig, mask);
                    ctx.Check(sheet.Ramps > 0 && mask.RampTriangles >= sheet.Ramps && sheet.RampMissed == 0,
                        $"{chapter}: the ramps are open sea the hide clears whole ({sheet.Ramps} ramp triangle(s) drawn, {mask.RampTriangles} in the mask, {sheet.RampMissed} sample(s) on them left standing{sheet.Examples})");
                    ctx.Check(sheet.Ramps > 0 && sheet.RampShortfall < RampShortfall,
                        $"{chapter}: the calm ocean rises with each ramp, so no gap opens under what it meets (the ocean stands at most {sheet.RampShortfall.ToString("0.000", CultureInfo.InvariantCulture)} m below a ramp)");
                    ctx.Check(sheet.Sampled > 0 && sheet.Missed == 0,
                        $"{chapter}: every base-sheet triangle over the sea is cleared, so none draws or casts onto the ocean ({sheet.Sampled} sample(s) over the sea, {sheet.Missed} left standing, {sheet.Casting} in shadow-casting instances{sheet.Examples})");
                    var flat = sheet.FlatSea;
                    ctx.Check(flat is { } at && mask.ClearsSheet(at) && !mask.ClearsSheet(at + new Vector3(0f, 1f, 0f)),
                        $"ABLE-TO-FAIL CONTROL: {chapter}: off a ramp the hide clears the sheet at sea level and keeps it 1 m up (at {flat?.ToString() ?? "no flat sea sample"})");
                }
                finally
                {
                    rig.Close();
                }
            }
        }
        finally
        {
            WaterQualitySetting.Resolve(launched, null, null);
            Restore(wasEnhanced);
        }
    }

    [Suite("ocean-wake",
        "under Enhanced at water quality waves the C1B M03 freighter's wake sheets move onto the flat-sea "
        + "layer, its turbulence sheet with them, which no pane draws and a spyglass disc does, while the hull holds a wake slot on the sim "
        + "clock, and with no sim clock every sheet keeps its own drawn layers; the ocean draws the wake from "
        + "the hull's track: held still for 20 s of sim time the hull draws none, moved at 10 m/s for 20 s it "
        + "draws one, and a rebuilt ocean driven over the same sim times on a fresh clock publishes the "
        + "same wake uniforms bit for bit; a live move to flat water, a live switch to Original and a "
        + "session built under Original leave every sheet on its own drawn layers")]
    internal static void OceanWake(TestContext ctx)
    {
        RequireData(ctx, OceanChapter);
        ctx.RequireData(ctx.MissionZrdr(OceanChapter, WakeMission), $"{OceanChapter}/{WakeMission} zrdr");
        bool wasEnhanced = GraphicsMode.Enhanced;
        string launched = WaterQualitySetting.Word;
        var launchedClock = GameClock.Current;
        try
        {
            WaterQualitySetting.Resolve(WaterQualitySetting.Waves, null, null);
            var rig = Open(ctx, enhanced: true, chapter: OceanChapter, extra: new[] { "--freecam", $"--mission={WakeMission}" });
            // The session's own clock: what GameClock.Current held before the build depends on run order.
            var sessionClock = rig.Session.SimClock;
            try
            {
                var ocean = FirstOcean(rig.Session);
                var sheets = ocean?.WakeSheets.OfType<MeshInstance3D>().Where(s => GodotObject.IsInstanceValid(s) && s.IsVisibleInTree()).ToList() ?? new();
                var hull = sheets.Count > 0 ? sheets[0].GetParent()?.GetParent() as Node3D : null;
                if (!rig.Built || ocean == null || hull == null || sessionClock == null)
                {
                    ctx.Check(false, $"the Enhanced {OceanChapter}/{WakeMission} session stands an ocean over a ship with drawn wake sheets, on a sim clock (built={rig.Built}, ocean={(ocean != null)}, {sheets.Count} sheet(s), clock={(sessionClock != null)})");
                    return;
                }
                GameClock.Current = null;
                ocean._Process(0.0);
                ctx.Check(sheets.All(PaneDraws),
                    $"with no sim clock the ocean draws no wake, and every sheet keeps its own drawn layers ({SheetLayers(sheets)})");
                GameClock.Current = sessionClock;
                ocean._Process(0.0);
                ctx.Check(sheets.All(SteppedAside),
                    $"on the sim clock, with '{hull.Name}' holding a wake slot, its {sheets.Count} drawn wake sheets sit on the flat-sea layer alone, which no pane draws ({SheetLayers(sheets)})");
                var turbulence = sheets.Where(s => s.GetParent()?.Name.ToString().Contains("turb", StringComparison.OrdinalIgnoreCase) == true).ToList();
                ctx.Check(turbulence.Count > 0 && turbulence.All(SteppedAside),
                    $"…its turbulence sheet steps aside with them ({turbulence.Count} sheet(s): {SheetLayers(turbulence)})");

                var start = hull.GlobalPosition;
                var first = DriveWake(ocean, hull, start);
                ctx.Check(first.Standing == 0 && first.Moving == 1,
                    $"held still for 20 s '{hull.Name}' draws no wake ({first.Standing} drawn), moved at 10 m/s for 20 s it draws one ({first.Moving} drawn, {first.Arc.ToString("0.#", CultureInfo.InvariantCulture)} m of track)");

                ApplyWater(rig, WaterQualitySetting.Flat);
                ctx.Check(sheets.All(PaneDraws),
                    $"a live move to flat water puts every sheet back on its own drawn layers ({SheetLayers(sheets)})");
                ApplyWater(rig, WaterQualitySetting.Waves);
                var rebuilt = FirstOcean(rig.Session);
                hull.GlobalPosition = start;
                var second = rebuilt != null && !ReferenceEquals(rebuilt, ocean) ? DriveWake(rebuilt, hull, start) : null;
                ctx.Check(second != null && first.Track.Length > 0 && first.Track.SequenceEqual(second.Track) && first.Bounds.SequenceEqual(second.Bounds),
                    $"a rebuilt ocean driven over the same sim times on a fresh clock publishes the same wake uniforms bit for bit (rebuilt={(rebuilt != null && !ReferenceEquals(rebuilt, ocean))})");
                bool aside = sheets.All(SteppedAside);
                GameClock.Current = sessionClock;
                Switch(rig, false);
                ctx.Check(aside && sheets.All(PaneDraws) && OceansUnder(rig.Session) == 0,
                    $"a live switch to Original drops the ocean and puts every sheet it held aside back on its own drawn layers (aside before={aside}; {SheetLayers(sheets)})");
                hull.GlobalPosition = start;
            }
            finally
            {
                GameClock.Current = sessionClock;
                rig.Close();
            }
            var original = Open(ctx, enhanced: false, chapter: OceanChapter, extra: new[] { "--freecam", $"--mission={WakeMission}" });
            try
            {
                var sheets = new List<MeshInstance3D>();
                var names = new Dictionary<Material, string>();
                foreach (var (material, texture) in original.Session.WorldScene?.TexturedMaterials ?? Array.Empty<(ShaderMaterial, string)>())
                    names[material] = texture;
                Walk(original.Session, node =>
                {
                    if (node is MeshInstance3D mi && mi.IsVisibleInTree() && Materials(mi).Any(m => names.TryGetValue(m, out var t)
                            && (t.Contains("wakefront", StringComparison.OrdinalIgnoreCase) || t.Contains("wakeback", StringComparison.OrdinalIgnoreCase) || t.Contains("turb", StringComparison.OrdinalIgnoreCase))))
                        sheets.Add(mi);
                });
                ctx.Check(original.Built && FirstOcean(original.Session) == null && sheets.Count > 0 && sheets.Any(s => s.GetParent()?.Name.ToString().Contains("turb", StringComparison.OrdinalIgnoreCase) == true)
                        && sheets.All(PaneDraws),
                    $"ABLE-TO-FAIL CONTROL: an Original {OceanChapter}/{WakeMission} build stands no ocean and draws its {sheets.Count} wake and turbulence sheet(s) on their own layers ({SheetLayers(sheets)})");
            }
            finally
            {
                original.Close();
            }
        }
        finally
        {
            GameClock.Current = launchedClock;
            WaterQualitySetting.Resolve(launched, null, null);
            Restore(wasEnhanced);
        }
    }

    [Suite("graphics-shader-twins",
        "after the load warm-up has compiled the other mode's twin of every cache shader, a live "
        + "switch to Original and back makes no new shader and rewrites no shader's text, so Godot "
        + "compiles nothing new: it only moves each material onto the twin it already compiled, "
        + "and no drawn material is left on the other mode's twin, the cockpit gauges' own copies "
        + "and the fade twins included; under either mode the cache keys whose texts agree draw "
        + "one shader between them; a world surface's fog, scroll and edge clamp (a cutout's and a "
        + "blend's too) and an aircraft's lit flag split Original's text and not Enhanced's")]
    internal static void ShaderTwins(TestContext ctx)
    {
        CheckWorldTextsShare(ctx);
        RequireData(ctx);
        bool wasEnhanced = GraphicsMode.Enhanced;
        bool wasDrawn = Mech3.ShaderTwins.EnhancedDrawn;
        var rig = Open(ctx, enhanced: true);
        try
        {
            if (!rig.Built)
            {
                ctx.Check(false, $"the Enhanced session builds");
                return;
            }

            // What the launcher sets on the first Enhanced frame, which a suite never draws.
            Mech3.ShaderTwins.EnhancedDrawn = true;
            int warmed = Mech3.ShaderTwins.WarmOtherMode();
            ctx.Check(Mech3.ShaderTwins.OtherModeWarm,
                $"the warm-up leaves every cache shader with its Original twin ({warmed} made now)");
            int made = Mech3.ShaderTwins.Made;
            int rewrites = Mech3.ShaderTwins.TextRewrites;
            Switch(rig, false);
            int staleOriginal = StaleMaterials(rig);
            var (originalShaders, originalTexts) = DrawnKeyShaders(rig);
            Switch(rig, true);
            int staleEnhanced = StaleMaterials(rig);
            var (enhancedShaders, enhancedTexts) = DrawnKeyShaders(rig);
            ctx.Check(originalShaders == originalTexts && enhancedShaders == enhancedTexts && originalTexts > 0,
                $"keys whose texts agree draw one shader between them ({originalShaders} shaders for {originalTexts} texts under Original, {enhancedShaders} for {enhancedTexts} under Enhanced)");
            ctx.Check(Mech3.ShaderTwins.Made == made,
                $"the two switches make no new shader ({Mech3.ShaderTwins.Made - made} made)");
            ctx.Check(Mech3.ShaderTwins.TextRewrites == rewrites,
                $"and rewrite no shader's text ({Mech3.ShaderTwins.TextRewrites - rewrites} rewritten)");
            ctx.Check(staleOriginal == 0 && staleEnhanced == 0,
                $"no drawn material stays on the other mode's twin ({staleOriginal} under Original, {staleEnhanced} under Enhanced)");
        }
        finally
        {
            rig.Close();
            Mech3.ShaderTwins.EnhancedDrawn = wasDrawn;
            Restore(wasEnhanced);
        }
    }

    [Suite("graphics-retext-compiles",
        "a key whose Original shader drew red and nobody wears any more, rewritten in place by a "
        + "first switch to Enhanced before an Enhanced frame has drawn while that draw's pipeline "
        + "compiles still wait in a busy worker pool, stays pinned on a material of its own; after "
        + "one TAA frame builds Godot's advanced variants, a fresh material on the key draws the "
        + "Enhanced text, and the rewrite and draws print no engine error (no free_rid off the render "
        + "thread). Only a process that has drawn no TAA frame before can show the draw fail; the pin "
        + "check fails in any")]
    internal static void RetextCompiles(TestContext ctx)
    {
        bool wasEnhanced = GraphicsMode.Enhanced;
        bool wasDrawn = Mech3.ShaderTwins.EnhancedDrawn;
        var host = new Node { Name = "retext_probe" };
        ctx.Host.AddChild(host);
        ShaderMaterial? fresh = null;
        var busy = new List<long>();
        try
        {
            GraphicsMode.Set(false);
            Mech3.ShaderTwins.Regenerate();
            Mech3.ShaderTwins.EnhancedDrawn = false;
            RenderingServer.ForceSync();
            int? errorsBefore = TestHarness.EngineErrorsSoFar();

            var key = Mech3.ShaderTwins.Make(() => GraphicsMode.Enhanced ? EnhancedProbe : OriginalProbe,
                "retext-probe", "retext-probe");
            var (view, quad) = ProbeView(host);
            var worn = Mech3.ShaderTwins.Follow(new ShaderMaterial(), key);
            var original = worn.Shader;
            // A busy pool keeps the draw's pipeline compiles queued through the rewrite, as a loaded
            // shard's does; a plain Code assignment then prints free_rid errors.
            busy = HoldWorkerPool(150);
            quad.MaterialOverride = worn;
            var drawnOriginal = ProbePixel(view);
            // The key keeps no wearer, so the rewrite queues no material update of Godot's own.
            quad.MaterialOverride = null;
            worn.Dispose();

            GraphicsMode.Set(true);
            Mech3.ShaderTwins.Regenerate();
            bool rewritten = ReferenceEquals(key.Current, original);
            bool pinned = Mech3.ShaderTwins.IsPinned(original);
            AdvancedFrame(host);

            fresh = Mech3.ShaderTwins.Follow(new ShaderMaterial(), key);
            quad.MaterialOverride = fresh;
            var drawnEnhanced = ProbePixel(view);
            RenderingServer.ForceSync();
            int? errorsAfter = TestHarness.EngineErrorsSoFar();

            ctx.Check(rewritten, $"the first switch to Enhanced rewrites the unworn Original shader in place");
            ctx.Check(pinned, $"and pins the rewritten shader on a material of its own");
            ctx.Check(drawnOriginal.R > 0.7f && drawnOriginal.G < 0.3f,
                $"ABLE-TO-FAIL CONTROL: the Original text draws red ({drawnOriginal})");
            ctx.Check(drawnEnhanced.G > 0.7f && drawnEnhanced.R < 0.3f,
                $"after a TAA frame a fresh material on the key draws the Enhanced text, green ({drawnEnhanced})");
            ctx.Check(errorsBefore != null && errorsAfter == errorsBefore,
                $"with no engine error ({(errorsAfter ?? 0) - (errorsBefore ?? 0)} new line(s), log {(errorsBefore != null ? "read" : "missing")})");
        }
        finally
        {
            foreach (long task in busy)
                WorkerThreadPool.WaitForTaskCompletion(task);
            host.Free();
            fresh?.Dispose();
            Mech3.ShaderTwins.EnhancedDrawn = wasDrawn;
            Restore(wasEnhanced);
        }
    }

    [Suite("graphics-twins-world-release",
        "the shader cache stops following a test world's materials, a fade copy made after the build "
        + "included, once the harness destroys that world, and keeps following the cached chapter "
        + "world's, its fade copy held only from C# included, through the release a session build runs; "
        + "the harness's release between suites drops a shader no material wears and keeps a worn one")]
    internal static void TwinsWorldRelease(TestContext ctx)
    {
        ShaderMaterial? cachedSource = null, cachedFade = null, privateSource = null, privateFade = null;
        bool privateTracked = false;
        try
        {
            ctx.WithWorld(ctx.Chapter, collision: false, world =>
            {
                cachedSource = FadeSource(world.Stage);
                cachedFade = cachedSource != null ? Mech3.ShaderTwins.FadeCopy(cachedSource) : null;
            });
            ctx.WithPrivateWorld(ctx.Chapter, collision: false, world =>
            {
                privateSource = FadeSource(world.Stage);
                privateFade = privateSource != null ? Mech3.ShaderTwins.FadeCopy(privateSource) : null;
                privateTracked = privateSource != null && privateFade != null
                    && Mech3.ShaderTwins.IsTracked(privateSource) && Mech3.ShaderTwins.IsTracked(privateFade);
            });
            if (cachedSource == null || cachedFade == null || privateSource == null || privateFade == null)
            {
                ctx.Check(false, $"each {ctx.Chapter} world holds a tracked material that takes a fade copy");
                return;
            }
            int heldFromCs = cachedFade.GetReferenceCount();
            Mech3.ShaderTwins.ReleaseUnused();

            ctx.Check(privateTracked, $"ABLE-TO-FAIL CONTROL: the private world's material and its fade copy are followed while it stands");
            ctx.Check(!Mech3.ShaderTwins.IsTracked(privateSource) && !Mech3.ShaderTwins.IsTracked(privateFade),
                $"once the harness destroys that world, neither is followed");
            ctx.Check(heldFromCs <= 1, $"CONTROL: the cached world's fade copy is held only from C# (reference count {heldFromCs})");
            ctx.Check(Mech3.ShaderTwins.IsTracked(cachedSource) && Mech3.ShaderTwins.IsTracked(cachedFade),
                $"the cached world's material and its fade copy are still followed after the release a session build runs");
        }
        finally
        {
            cachedFade?.Dispose();
            privateFade?.Dispose();
        }
        ReleasesUnworn(ctx);
    }

    [Suite("world-merge",
        "an Enhanced flight session draws its static world's opaque surfaces merged by shared node frame "
        + "and material, and every material's placed-world vertices once: the same count as on the faithful "
        + "path, which draws every node itself with no merged mesh in the tree, and the same after a "
        + "switch back; a member a visibility change, a name query or a direct release reaches draws its "
        + "own whole mesh again and the count holds")]
    internal static void WorldMergeDraws(TestContext ctx)
    {
        RequireData(ctx);
        bool wasEnhanced = GraphicsMode.Enhanced;
        var rig = Open(ctx, enhanced: true);
        try
        {
            if (!rig.Built || rig.Session.WorldMerge is not { } merge)
            {
                ctx.Check(false, $"the Enhanced flight session builds with a world merge");
                return;
            }
            int groups = merge.GroupCount;
            ctx.Check(merge.Merged && groups > 0 && merge.SurfaceCount >= 2 * groups,
                $"the merge stands: {merge.SurfaceCount} surface(s) of {merge.MemberCount} node(s) in {groups} mesh(es)");
            var merged = PlacedVertices(rig);

            Switch(rig, false);
            var original = PlacedVertices(rig);
            ctx.Check(!merge.Merged && merge.GetChildCount() == 0,
                $"on the faithful path no merged mesh is in the tree ({merge.GetChildCount()} child(ren))");
            ctx.Check(merged.Text == original.Text,
                $"every material draws as many placed-world vertices merged as each node does itself ({merged} against {original})");
            ctx.Check(merged.Nodes < original.Nodes,
                $"ABLE-TO-FAIL CONTROL: the merge draws them in fewer surface draws ({merged.Nodes} against {original.Nodes})");

            Switch(rig, true);
            var back = PlacedVertices(rig);
            ctx.Check(merge.Merged && merge.GroupCount == groups && back.Text == original.Text,
                $"a switch back draws the kept merge again ({merge.GroupCount} mesh(es), {back})");

            int members = merge.MemberCount;
            var hidden = merge.MemberMeshes.First();
            var owner = (Node3D)hidden.GetParent();
            owner.Visible = false;
            owner.Visible = true;
            var claimed = merge.MemberMeshes.First();
            var claimedOwner = (Node3D)claimed.GetParent();
            int found = (merge.Claims as AnimRuntime)?.FindNodes(claimedOwner.GetMeta(Mech3.BuiltNode.NameMeta).AsString()).Count ?? 0;
            var direct = merge.MemberMeshes.First();
            Mech3.Scene.WorldMerge.Release((Node3D)direct.GetParent());
            var released = PlacedVertices(rig);
            ctx.Check(merge.MemberCount <= members - 3 && !merge.MemberMeshes.Contains(hidden)
                    && !merge.MemberMeshes.Contains(claimed) && !merge.MemberMeshes.Contains(direct),
                $"a visibility change, a name query ({found} found) and a direct release each release their node ({members} to {merge.MemberCount} member(s))");
            ctx.Check(released.Text == original.Text,
                $"and the released nodes draw their whole meshes, every vertex still once ({released})");
        }
        finally
        {
            rig.Close();
            Restore(wasEnhanced);
        }
    }

    [Suite("graphics-switch-cover",
        "a live switch under its cover runs in order: the flight is held and the cover is in the tree "
        + "before the switch runs, the switch waits for the cover's second frame, the hold stands "
        + "through a stall and a slow frame after it and drops with the cover once three frames settle, "
        + "on a machine whose ordinary frame is slow as well; "
        + "the stall reaches the sim clock's accumulator as no step; a pause the player had up stands "
        + "after the cover drops; with no pause state the clock is held and put back as it was; and the "
        + "load warm-up's hidden TAA frame is raised once by an Original process, and by an Enhanced "
        + "load before its build while no Enhanced frame has drawn")]
    internal static void SwitchCoverOrder(TestContext ctx)
    {
        var flying = CoverRun(ctx, paused: false, FastFrames);
        ctx.Check(flying.Order == "held,covered,work" && flying.WorkFrame == 2,
            $"the hold and the cover come first and the switch runs on the cover's second frame ({flying.Order} at frame {flying.WorkFrame})");
        ctx.Check(flying.HeldThroughStall && flying.Steps == 0,
            $"the clock stays held through the stall frames and takes no step from them ({flying.Steps} step(s))");
        ctx.Check(flying.Dropped && !flying.CoverInTree && !flying.HeldAfter && flying.StepsAfter == 1,
            $"the cover drops after three settled frames and the flight resumes one step at a time (dropped {flying.Dropped}, in tree {flying.CoverInTree}, held {flying.HeldAfter}, {flying.StepsAfter} step(s) next frame)");

        var paused = CoverRun(ctx, paused: true, FastFrames);
        var slow = CoverRun(ctx, paused: false, new[] { 150.0, 150.0, 4000.0, 150.0, 6000.0, 150.0, 150.0, 150.0 });
        ctx.Check(slow.Dropped && slow.HeldThroughStall && !slow.HeldAfter,
            $"on a machine whose ordinary frame takes 150 ms the cover still drops after three such frames, held through the stalls (dropped {slow.Dropped})");
        ctx.Check(paused.Order == "held,covered,work" && paused.Dropped && paused.PausedAfter && paused.HeldAfter,
            $"over the pause sheet the same order runs, and the pause still stands after the cover drops (paused {paused.PausedAfter}, held {paused.HeldAfter})");

        AdvancedVariantFrame(ctx);

        foreach (bool wasHalted in new[] { false, true })
        {
            var clock = new GameClock { Mode = GameClock.RunMode.FixedAccum, Halted = wasHalted };
            var overlay = new ColorRect();
            var cover = SwitchCover.Begin(ctx.Host, overlay, null, clock, () => { }, "graphics-switch-cover");
            bool held = clock.Halted;
            while (!cover.Tick(5.0))
            {
            }
            ctx.Check(held && clock.Halted == wasHalted,
                $"with no pause state the cover holds the clock and puts it back {(wasHalted ? "halted" : "running")} (held {held}, after {clock.Halted})");
        }
    }

    // Able to fail: a release that drops a worn shader leaves its material off its key. One that
    // drops nothing keeps the unworn key's shader alive. It releases with no sync or pool drain, as
    // freeing a drawn shader waits for its queued pipeline compiles (analysis/shard-memory/FINDINGS.md).
    private static void ReleasesUnworn(TestContext ctx)
    {
        var worn = Mech3.ShaderTwins.Make(() => OriginalProbe.Replace("retext", "release-worn", StringComparison.Ordinal),
            "release-probe", "release-worn");
        var unworn = Mech3.ShaderTwins.Make(() => OriginalProbe.Replace("retext", "release-unworn", StringComparison.Ordinal),
            "release-probe", "release-unworn");
        var material = Mech3.ShaderTwins.Follow(new ShaderMaterial(), worn);
        try
        {
            ulong unwornId = InstanceIdOf(unworn);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            int released = Mech3.ShaderTwins.ReleaseUnworn();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            bool unwornFreed = !GodotObject.IsInstanceIdValid(unwornId);
            ctx.Check(worn.Has(GraphicsMode.Enhanced) && ReferenceEquals(material.Shader, worn.Current),
                $"the release keeps a shader a material wears ({released} released)");
            ctx.Check(!unworn.Has(GraphicsMode.Enhanced) && unwornFreed,
                $"and drops one nothing wears, which the collector then frees (freed {unwornFreed})");
            int made = Mech3.ShaderTwins.Made;
            ctx.Check(unworn.Current.Code.Contains("release-unworn", StringComparison.Ordinal) && Mech3.ShaderTwins.Made == made + 1,
                $"a dropped key makes its shader again on next use");
        }
        finally
        {
            material.Dispose();
        }
    }

    // In a frame of its own, so no stack slot of the caller keeps the shader's wrapper alive.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static ulong InstanceIdOf(Mech3.ModeShader key) => key.Current.GetInstanceId();

    // A small pane of its own world, no TAA, whose quad fills the camera's view.
    private static (SubViewport View, MeshInstance3D Quad) ProbeView(Node host)
    {
        var view = new SubViewport
        {
            Size = new Vector2I(64, 64),
            OwnWorld3D = true,
            World3D = new World3D(),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            RenderTargetClearMode = SubViewport.ClearMode.Always,
        };
        view.AddChild(new Camera3D { Current = true });
        var quad = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(4f, 4f) }, Position = new Vector3(0f, 0f, -1f) };
        view.AddChild(quad);
        host.AddChild(view);
        quad.ForceUpdateTransform();
        return (view, quad);
    }

    // The pane's centre after a forced draw. Twice, so a material set this frame has its update and
    // its pipeline before the read.
    private static Color ProbePixel(SubViewport view)
    {
        RenderingServer.ForceDraw();
        RenderingServer.ForceDraw();
        var image = view.GetTexture()?.GetImage();
        return image == null || image.IsEmpty() ? new Color(0f, 0f, 0f, 0f) : image.GetPixel(32, 32);
    }

    // The pane's RGBA8 pixels after enough forced draws for a fresh material's pipeline, saved to `save`. ⚠ Push every transform
    // first: a suite never reaches the tree's flush, so a moved camera would draw from its old pose.
    private static byte[] Drawn(SubViewport pane, string save)
    {
        Walk(pane, node => (node as Node3D)?.ForceUpdateTransform());
        for (int i = 0; i < 6; i++)
            RenderingServer.ForceDraw();
        var image = pane.GetTexture()?.GetImage();
        if (image == null || image.IsEmpty())
            return Array.Empty<byte>();
        image.Convert(Image.Format.Rgba8);
        image.SavePng(save);
        return image.GetData();
    }

    // Fills Godot's worker pool with sleeps of ms each, so a pipeline compile a draw queues waits
    // behind them. The caller waits each task out once.
    private static List<long> HoldWorkerPool(int ms) => Enumerable.Range(0, 2 * OS.GetProcessorCount())
        .Select(_ => WorkerThreadPool.AddTask(Callable.From(() => System.Threading.Thread.Sleep(ms)))).ToList();

    // One drawn TAA frame, which is what has Godot build its advanced variants for every shader alive.
    private static void AdvancedFrame(Node host)
    {
        var view = new SubViewport
        {
            Size = new Vector2I(256, 256),
            OwnWorld3D = true,
            World3D = new World3D(),
            UseTaa = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        view.AddChild(new Camera3D { Current = true });
        host.AddChild(view);
        RenderingServer.ForceDraw();
        view.Free();
    }

    // The load warm-up's hidden TAA frame: raised once by an Original process with no Enhanced frame
    // drawn, and by an Enhanced load before its build. Freed before it draws, so this shard builds
    // no advanced variants.
    private static void AdvancedVariantFrame(TestContext ctx)
    {
        bool wasEnhanced = GraphicsMode.Enhanced;
        bool wasDrawn = Mech3.ShaderTwins.EnhancedDrawn;
        var host = new Node();
        ctx.Host.AddChild(host);
        try
        {
            GraphicsMode.Set(true);
            Mech3.ShaderTwins.EnhancedDrawn = false;
            bool underEnhanced = EnhancedLook.WarmAdvancedVariants(host);
            GraphicsMode.Set(false);
            bool first = EnhancedLook.WarmAdvancedVariants(host);
            var view = host.GetChildCount() == 1 ? host.GetChild(0) as SubViewport : null;
            bool again = EnhancedLook.WarmAdvancedVariants(host);
            ctx.Check(!underEnhanced && first && !again && view is { UseTaa: true } && Mech3.ShaderTwins.EnhancedDrawn,
                $"an Original process with no Enhanced frame raises one hidden TAA viewport, once (Enhanced {underEnhanced}, first {first}, again {again}, TAA {view?.UseTaa})");
            GraphicsMode.Set(true);
            bool drawnLoad = EnhancedLook.WarmAdvancedVariants(host, beforeEnhancedLoad: true);
            Mech3.ShaderTwins.EnhancedDrawn = false;
            bool freshLoad = EnhancedLook.WarmAdvancedVariants(host, beforeEnhancedLoad: true);
            ctx.Check(!drawnLoad && freshLoad && host.GetChildCount() == 2,
                $"an Enhanced load raises it before its build only while no Enhanced frame has drawn (drawn {drawnLoad}, fresh {freshLoad})");
        }
        finally
        {
            host.Free();
            GraphicsMode.Set(wasEnhanced);
            Mech3.ShaderTwins.EnhancedDrawn = wasDrawn;
        }
    }

    // One cover over a pause state and a sim clock, ticked through the frames.
    private static CoverReading CoverRun(TestContext ctx, bool paused, double[] frames)
    {
        var pause = new Flight.Modes.PauseState();
        if (paused)
            pause.TryToggle(0);
        var clock = new GameClock { Mode = GameClock.RunMode.FixedAccum, Halted = pause.ClockHeld };
        var overlay = new ColorRect();
        var order = new List<string>();
        int frame = 0, workFrame = -1;
        SwitchCover? cover = null;
        cover = SwitchCover.Begin(ctx.Host, overlay, pause, clock, () =>
        {
            if (pause.ClockHeld && clock.Halted)
                order.Add("held");
            if (overlay.IsInsideTree() && cover!.Stage == SwitchCover.Phase.Showing)
                order.Add("covered");
            order.Add("work");
            workFrame = frame;
        }, "graphics-switch-cover");
        bool heldThroughStall = true;
        long stepsBefore = clock.Frame;
        foreach (double ms in frames)
        {
            frame++;
            clock.BeginFrame(ms / 1000.0);
            bool done = cover.Tick(ms);
            heldThroughStall &= done || (pause.ClockHeld && clock.Halted);
        }
        long steps = clock.Frame - stepsBefore;
        bool dropped = cover.Stage == SwitchCover.Phase.Done;
        clock.Halted = pause.ClockHeld;
        clock.BeginFrame(1.5 * GameClock.FixedDt);
        return new CoverReading(string.Join(",", order), workFrame, heldThroughStall, (int)steps, dropped,
            overlay.IsInsideTree(), pause.ClockHeld, pause.Paused, clock.Steps);
    }

    // Flattens one stamp of the largest clutter kind with a crater. Hides another through the kind's
    // index, as the activation does in flight.
    private static MovedStamps? MoveStamps(Rig rig)
    {
        if (ClutterRoot(rig.Session) is not { } root || rig.Session.Vegetation?.Clutter?.ExportedKinds is not { } kinds)
            return null;
        var kind = kinds.Where(k => k.Instances != null).MaxBy(k => k.Instances!.InstanceCount);
        if (kind?.Instances is not { InstanceCount: > 2 } stamps)
            return null;
        int flattened = 0, hidden = stamps.InstanceCount / 2;
        var at = root.GlobalTransform * stamps.GetInstanceTransform(flattened).Origin;
        int killed = Mech3.Scene.ClutterCull.Destroy(root, Mech3.CraterShape.At(at, radius: 0.01f));
        var placed = stamps.GetInstanceTransform(hidden);
        stamps.SetInstanceTransform(hidden, new Transform3D(placed.Basis.Scaled(Vector3.Zero), placed.Origin));
        return new MovedStamps(kind, flattened, hidden, killed);
    }

    // What disagrees between the moved stamps, the kinds' indices and the drawn clutter buffers read
    // straight back from the renderer; empty when nothing does.
    private static string StampsHeld(Rig rig, MovedStamps? moved)
    {
        if (moved == null || ClutterRoot(rig.Session) is not { } root)
            return "no clutter; ";
        var problems = new StringBuilder();
        var stamps = moved.Kind.Instances!;
        if (stamps.GetInstanceTransform(moved.Flattened).Basis.Determinant() != 0f)
            problems.Append("the flattened stamp stands; ");
        if (stamps.GetInstanceTransform(moved.Hidden).Basis.Determinant() != 0f)
            problems.Append("the hidden stamp stands; ");
        int indexed = 0;
        foreach (var kind in rig.Session.Vegetation!.Clutter!.ExportedKinds!)
        {
            for (int i = 0; kind.Instances != null && i < kind.Instances.InstanceCount; i++)
                indexed += kind.Instances.GetInstanceTransform(i).Basis.Determinant() == 0f ? 1 : 0;
        }
        int drawn = 0;
        Walk(root, node =>
        {
            if (node is MultiMeshInstance3D { Multimesh: { } mm })
            {
                for (int i = 0; i < mm.InstanceCount; i++)
                    drawn += mm.GetInstanceTransform(i).Basis.Determinant() == 0f ? 1 : 0;
            }
        });
        if (indexed != drawn || indexed < 2)
            problems.Append(CultureInfo.InvariantCulture, $"the indices hold {indexed} collapsed stamp(s) and the drawn buffers {drawn}; ");
        return problems.ToString();
    }

    private static Node3D? ClutterRoot(Node session)
    {
        Node3D? found = null;
        Walk(session, node => found ??= node is Node3D { Name: var name } n && name == "clutter" ? n : null);
        return found;
    }

    // The distinct cache shaders the session draws, and their distinct texts.
    private static (int Shaders, int Texts) DrawnKeyShaders(Rig rig)
    {
        var shaders = new HashSet<Shader>();
        Walk(rig.Session, node =>
        {
            if (node is GeometryInstance3D geometry)
            {
                foreach (var material in Materials(geometry))
                {
                    if (Mech3.ShaderTwins.IsKeyShader(material.Shader))
                        shaders.Add(material.Shader);
                }
            }
        });
        return (shaders.Count, shaders.Select(s => s.Code).Distinct(StringComparer.Ordinal).Count());
    }

    // Vertices drawn per material by the placed world's mesh instances and the merged meshes, visible
    // ones only. A surface drawn twice or lost moves its material's count.
    private static VertexReading PlacedVertices(Rig rig)
    {
        var counts = new SortedDictionary<ulong, long>();
        int nodes = 0;
        Walk(rig.Session, node =>
        {
            if (node is not MeshInstance3D { Mesh: ArrayMesh mesh } mi || !mi.IsVisibleInTree())
                return;
            bool placed = mi.Name == "mesh" && mi.GetParent() is Node3D owner && owner.HasMeta(Mech3.BuiltNode.IndexMeta);
            if (!placed && mi.GetParent() is not Mech3.Scene.WorldMerge)
                return;
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                if (mesh.SurfaceGetMaterial(s) is { } material)
                {
                    nodes++;
                    ulong id = material.GetInstanceId();
                    counts[id] = counts.GetValueOrDefault(id) + mesh.SurfaceGetArrayLen(s);
                }
            }
        });
        var text = new StringBuilder();
        foreach (var (id, count) in counts)
            text.Append(CultureInfo.InvariantCulture, $"{id:x}:{count} ");
        return new VertexReading(nodes, counts.Count, counts.Values.Sum(), text.ToString());
    }

    // Each pair is two world keys one bit apart. Original's texts differ, which is the control that the bit reaches the text.
    private static void CheckWorldTextsShare(TestContext ctx)
    {
        bool wasEnhanced = GraphicsMode.Enhanced;
        static string World(bool shaded = false, bool blend = false, bool scissor = false, bool scroll = false,
            bool clampUv = false, bool lit = true, bool fogged = true) =>
            SceneShaders.WorldShaderCode(shaded, blend, scissor, scroll, clampUv, lit, fogged);
        var pairs = new (string Bit, Func<bool, string> Code)[]
        {
            ("fog on a fullbright surface", on => World(lit: false, fogged: on)),
            ("fog on an aircraft", on => World(shaded: true, fogged: on)),
            ("scroll", on => World(scroll: on)),
            ("a cutout's edge clamp", on => World(scissor: true, clampUv: on)),
            ("a blend's edge clamp", on => World(blend: true, clampUv: on)),
            ("an aircraft's lit flag", on => World(shaded: true, lit: on)),
        };
        try
        {
            foreach (var (bit, code) in pairs)
            {
                GraphicsMode.Set(false);
                bool originalSplits = code(true) != code(false);
                GraphicsMode.Set(true);
                bool enhancedShares = code(true) == code(false);
                ctx.Check(originalSplits && enhancedShares,
                    $"{bit} splits Original's world text ({originalSplits}) and Enhanced reads it as a uniform ({enhancedShares})");
            }
        }
        finally
        {
            GraphicsMode.Set(wasEnhanced);
        }
    }

    // Drawn materials whose cache shader is not the standing mode's twin.
    private static int StaleMaterials(Rig rig)
    {
        int stale = 0;
        Walk(rig.Session, node =>
        {
            if (node is not GeometryInstance3D geometry)
                return;
            foreach (var material in Materials(geometry))
            {
                // A cache shader on a material that follows no key could not follow a switch either.
                bool loose = Mech3.ShaderTwins.IsKeyShader(material.Shader) && !Mech3.ShaderTwins.IsTracked(material);
                if (loose || Mech3.ShaderTwins.IsStale(material))
                    stale++;
            }
        });
        return stale;
    }

    // The process back on the mode, fade and anti-aliasing the suite found, its shaders' text included.
    // ⚠ Keep the anti-aliasing. A switch leaves the window's viewport on TAA. The next suite to draw
    // it then has Godot build every live shader's advanced variants, 5 GB in a shard.
    private static void Restore(bool wasEnhanced)
    {
        GraphicsMode.Set(wasEnhanced);
        ViewDistance.Set(null);
        Mech3.ShaderTwins.Regenerate();
        EffectsLevel.RegisteredScaleSq = EnhancedLook.ClutterFadeScaleSq();
        RenderingServer.GlobalShaderParameterSet(EffectsLevel.ShaderParam, EffectsLevel.RegisteredScaleSq);
        EnhancedLook.ReapplyWordSettings("a suite's restore");
    }

    // One copy for the whole session, matching the session's sun after one frame of its own. The
    // sun stands on the layer the disc leaves out.
    private static void SunCopied(TestContext ctx, Rig rig, string label)
    {
        var copy = rig.Session.SpyglassSun;
        copy?._Process(0.0);
        ctx.Check(copy is { } built && built.IsInsideTree() && Count<SpyglassSun>(rig.Session) == 1,
            $"{label}: one spyglass sun serves the session's {rig.Session.Rigs.Count} panes ({Count<SpyglassSun>(rig.Session)} found)");
        ctx.Check(copy != null && ReferenceEquals(copy.Source, rig.Sun) && SpyglassSun.Matches(rig.Sun, copy),
            $"{label}: it matches the sun's bearing, colour and energy with no shadow, on the disc's layer alone ({Light(rig.Sun)} against {(copy != null ? Light(copy) : "no copy")})");
        ctx.Check(rig.Sun.Layers == CullLayers.SunLayer && rig.Sun.ShadowEnabled,
            $"{label}: the sun casts, on its own layer (0x{rig.Sun.Layers:X5})");
    }

    // Every pane draws the sun's layer and not the copy's. Each disc, aimed as a frame aims it, draws
    // its pane's view less its airframe, with the copy in place of the sun under Enhanced.
    private static void DiscMasks(TestContext ctx, Rig rig, bool enhanced, string label)
    {
        var panes = rig.Session.Rigs;
        var views = new List<SpyglassView>();
        Walk(rig.Session, node =>
        {
            if (node is SpyglassView view)
                views.Add(view);
        });
        ctx.Check(panes.Count == 2 && views.Count == panes.Count,
            $"{label}: one disc per pane ({views.Count} disc(s), {panes.Count} pane(s))");
        foreach (var pane in panes)
        {
            uint mask = pane.Camera.CullMask;
            ctx.Check((mask & CullLayers.SpyglassSunLayer) == 0 && (mask & CullLayers.SunLayer) != 0,
                $"{label}: pane {pane.Index + 1} draws the sun's layer and not the copy's (0x{mask:X5})");
            ctx.Check((mask & CullLayers.FlatSeaLayer) == 0,
                $"{label}: pane {pane.Index + 1} does not carry the flat-sea marker, so it draws the wave ocean (0x{mask:X5})");
            ctx.Check((mask & Mech3.Vegetation.VegetationModels.Layer) != 0,
                $"{label}: pane {pane.Index + 1} draws the near vegetation models' layer (0x{mask:X5})");
        }
        foreach (var view in views)
        {
            view.Aim(Transform3D.Identity, 30f, 96);
            uint disc = view.DiscCullMask;
            view.Idle();
            bool fromPane = panes.Any(p =>
                disc == SpyglassView.DiscMask(p.Camera.CullMask, Display.SplitScreen.OwnAirframeLayer(p.Index), enhanced));
            bool sun = (disc & CullLayers.SunLayer) != 0;
            bool copy = (disc & CullLayers.SpyglassSunLayer) != 0;
            bool flat = (disc & CullLayers.FlatSeaLayer) != 0;
            ctx.Check(fromPane && sun != enhanced && copy == enhanced && flat == enhanced,
                $"{label}: a disc draws its pane's view less its own airframe, with {(enhanced ? "the copy in place of the sun and the flat-sea marker" : "the sun itself and no flat-sea marker")} (0x{disc:X5}: sun {sun}, copy {copy}, flat sea {flat})");
            ctx.Check(!enhanced || (disc & Mech3.Vegetation.VegetationModels.Layer) == 0,
                $"{label}: and under Enhanced draws no near vegetation model (0x{disc:X5})");
            ctx.Check((disc & CullLayers.WorldFlareBand) == 0
                && panes.Any(p => (p.Camera.CullMask & Display.SplitScreen.WorldFlareLayer(p.Index)) != 0),
                $"{label}: and leaves out the world flare, which its pane draws (0x{disc:X6})");
        }
    }

    // A zone the weather rig lights, crossed under Enhanced. C2/MP2's two zones disagree about the
    // bearing, so a copy that took the sun once at build would be left behind.
    private static void ZoneCrossing(TestContext ctx, ZrdrSet zrdr)
    {
        GraphicsMode.Set(true);
        var root = new Node3D { Name = "spyglass-sun-zone" };
        var sun = new DirectionalLight3D { Name = "spyglass-sun-zone-sun" };
        var camera = new Camera3D { Name = "spyglass-sun-zone-camera" };
        ctx.Host.AddChild(root);
        root.AddChild(sun);
        root.AddChild(camera);
        try
        {
            EnhancedLook.ApplySun(sun, true);
            var rigs = new List<Flight.Rigs.PlayerRig> { new() { Index = 0, Camera = camera, HudParent = root } };
            var rigSpec = SessionSpec.Parse(new[] { "--chapter=C2", "--mission=MP2" });
            var weather = new WeatherRig(rigSpec.World, rigSpec.Look, root, sun);
            weather.Build(zrdr, rigs, Array.Empty<Mech3.Scene.HorizonZone>(), _ => { });
            var copy = SpyglassSun.Build(sun);
            root.AddChild(copy);
            var below = Crossed(weather, rigs, Vector3.Zero, copy, sun);
            var inside = Crossed(weather, rigs, new Vector3(0f, 25000f, 0f), copy, sun);
            ctx.Same(1, below.State, $"a camera under C2/MP2's cloud band is in weather state 1");
            ctx.Same(2, inside.State, $"and one at 25,000 m is in state 2");
            ctx.Check(below.Beam.AngleTo(inside.Beam) > 0.6f,
                $"the crossing moved the sun by {Mathf.RadToDeg(below.Beam.AngleTo(inside.Beam)):0.#} degrees");
            ctx.Check(below.Matches && inside.Matches,
                $"and the copy matched the sun in both zones (below {below.Matches}, inside {inside.Matches}: {Light(sun)} against {Light(copy)})");
        }
        finally
        {
            root.QueueFree();
        }
    }

    // One crossing as a frame makes it: the rig resolves the camera's state and lights the zone,
    // then the copy takes its own frame.
    private static (Vector3 Beam, bool Matches, int State) Crossed(WeatherRig weather,
        List<Flight.Rigs.PlayerRig> rigs, Vector3 at, SpyglassSun copy, DirectionalLight3D sun)
    {
        rigs[0].Camera.Position = at;
        weather.Tick(rigs);
        copy._Process(0.0);
        return (-copy.GlobalBasis.Z, SpyglassSun.Matches(sun, copy), rigs[0].CameraWeatherState);
    }

    private static int Count<T>(Node root)
        where T : Node
    {
        int count = 0;
        Walk(root, node =>
        {
            if (node is T)
                count++;
        });
        return count;
    }

    private static string Light(DirectionalLight3D light) => string.Create(CultureInfo.InvariantCulture,
        $"layers 0x{light.Layers:X5} casts {light.ShadowEnabled} energy {light.LightEnergy:0.###} colour {light.LightColor.ToHtml(false)} specular {light.LightSpecular:0.###} angular {light.LightAngularDistance:0.##} beam {-light.GlobalBasis.Z}");

    // No kept Rich or added stamp's card reaches a standing hangar, while some stand within 60 m of one. A card reaches
    // its half width, at the stamp's scale. The Rich bake is read off its placements, which hold where a counter reads none.
    private static void StampsClear(TestContext ctx, Mech3.Scene.ClutterBuilder clutter, string flight)
    {
        var hangars = clutter.Hangars;
        var stamps = (clutter.ExportedKinds ?? new List<Mech3.Scene.ClutterBuilder.KindExport>()).Where(k => k.Rich != null)
            .SelectMany(k => k.Rich!.Placements.Where(p => p.Basis.Determinant() != 0f).Select(p => (At: p.Origin, Reach: p.Basis.Y.Length() * k.Width / 2f))).ToList();
        int onFloor = stamps.Count(s => hangars.Covers(s.At, s.Reach - HangarEdgeSlackM)), near = stamps.Count(s => hangars.Covers(s.At, 60f));
        ctx.Check(onFloor == 0 && near > 0, $"no kept {flight} stamp's card reaches a hangar ({onFloor} of {stamps.Count}), {near} within 60 m of one");
    }

    // A generated world's airfield: each object the world stood and its clearing round the paving are footprints. No stamp,
    // clump or crown reaches one. Without them the footprints are empty, and the stamp check below has nothing to reach.
    private static void AirfieldClear(TestContext ctx, Rig live)
    {
        if (!live.Built || live.Session.Vegetation is not { Clutter: { ExportedKinds: not null } clutter } stage || clutter.Gamez.Generated() is not { } grid)
        {
            ctx.Check(false, $"the Enhanced generated islands flight builds with its clutter");
            return;
        }
        var hangars = clutter.Hangars;
        var paved = grid.PavedOutlines().Select(q => q.Aggregate(Vector2.Zero, (s, v) => s + v) / q.Length).ToList();
        // With no script and no built world every building stands, so each is read; the flight's own set drops the switched
        // off (a parked mover). Each drawn vertex of each building, where the world walk places it, lies on a footprint.
        var gamez = clutter.Gamez;
        var every = Mech3.Vegetation.HangarFootprints.Of(gamez, clearance: hangars.Clearance);
        var parent = new Dictionary<int, int>();
        foreach (var node in gamez.Nodes)
        {
            foreach (int c in node.Children)
                parent.TryAdd(c, node.Index);
        }
        int? BuildingOf(int at)
        {
            while (!grid.ObjectNodes.Contains(at))
            {
                if (!parent.TryGetValue(at, out at))
                    return null;
            }
            return at;
        }
        var read = new HashSet<int>();
        var bare = new List<string>();
        Mech3.Vegetation.VegetationGround.WalkWorld(gamez, "world1", (node, mesh, xf) =>
        {
            if (BuildingOf(node.Index) is not { } building)
                return;
            read.Add(building);
            foreach (int v in mesh.Polygons.SelectMany(p => p.VertexIndices).Distinct().Where(v => v >= 0 && v < mesh.Vertices.Count))
            {
                var p = xf * mesh.Vertices[v];
                if (!every.Covers(p.X, p.Z) && bare.Count < 8)
                    bare.Add($"{gamez.Nodes[building].Name} at ({p.X:0},{p.Z:0})");
            }
        });
        // A point less than the clearing from a paved run's middle is that close to the paving too, so it must be covered.
        float reach = Mech3.Generated.GeneratedWorld.AirfieldClearM - 1f;
        var ring = paved.SelectMany(c => new[] { c, c + new Vector2(reach, 0f), c - new Vector2(reach, 0f), c + new Vector2(0f, reach), c - new Vector2(0f, reach) });
        bare.AddRange(ring.Where(c => !hangars.Covers(c.X, c.Y)).Select(c => $"clearing at {c}"));
        ctx.Check(paved.Count > 0 && read.Count == grid.ObjectNodes.Count && bare.Count == 0 && hangars.Outlines.Count > paved.Count,
            $"{Mech3.Generated.GeneratedWorld.AirfieldClearM:0} m round the airfield's {paved.Count} paved runs and the {read.Count} of {grid.ObjectNodes.Count} buildings stood are footprints, {hangars.Outlines.Count} in the flight (uncovered: {string.Join(", ", bare)})");
        StampsClear(ctx, clutter, "islands 813935080");
        if (stage.CanopyClumpField is { } clumps)
        {
            int over = clumps.Clumps.Count(c => hangars.Covers(c.Base, (c.Width / 2f) - HangarEdgeSlackM));
            int crowns = clumps.Crowns.Count(c => hangars.Covers(c.At, clumps.CrownReachM(c) - HangarEdgeSlackM));
            ctx.Check(over == 0 && crowns == 0, $"no islands canopy clump or crown reaches a footprint ({over} of {clumps.Clumps.Count} clumps, {crowns} of {clumps.Crowns.Count} crowns)");
        }
    }

    // A line work is no footprint: Appalachia seed 1's tunnel pieces stand, yet the hill over the bore's middle, away
    // from buildings, keeps vegetation. A lining's hull plus the clearance would strip the forest off the hill.
    private static void BoreHillKept(TestContext ctx, Rig live)
    {
        if (!live.Built || live.Session.Vegetation is not { Clutter: { } clutter } || clutter.Gamez.Generated() is not { Lines.Rail: { } rail } grid)
        {
            ctx.Check(false, $"the Enhanced generated appalachia seed 1 flight builds with its clutter and rail");
            return;
        }
        var buildings = grid.ObjectNodes.Count;
        var works = grid.Objects.Count(o => Mech3.Generated.SetPieceKit.IsWork(o.Name));
        var near = grid.Objects.Where(o => !Mech3.Generated.SetPieceKit.IsWork(o.Name)).Select(o => new Vector2(o.Position.X, o.Position.Z)).ToList();
        int read = 0, kept = 0;
        foreach (var s in rail.Tunnels.Where(s => s.Pieces != null))
        {
            for (float a = s.From + 48f; a < s.To - 48f; a += 16f)
            {
                var at = Mech3.Generated.GeneratedLines.At(rail.Line, a).At;
                if (near.Any(b => b.DistanceTo(at) < 60f))
                    continue;
                read++;
                kept += clutter.Hangars.Covers(at.X, at.Y) ? 1 : 0;
            }
        }
        ctx.Check(works > 0 && buildings > 0 && read > 0 && kept == 0,
            $"no point over appalachia seed 1's bore is kept clear ({kept} of {read}), {works} line works stood among {buildings} building footprints");
    }

    // One MP flight's checks: every layer the chapter draws keeps off its hangars. C1 draws the ground cover, C3 the crowns.
    // A shells reader sees the shells this builds before they are freed.
    private static void ClearOfHangars(TestContext ctx, Rig live, string flight, int standing, Action<Node3D>? readShells = null)
    {
        if (!live.Built || live.Session.Vegetation is not { Clutter: { ExportedKinds: not null, Vegetation: { } entry } clutter } stage
            || live.Session.SessionTextures is not { } textures)
        {
            ctx.Check(false, $"the Enhanced {flight} flight builds with its clutter and vegetation entry");
            return;
        }
        var hangars = clutter.Hangars;
        bool OnFloor(Vector3 at, float reach = 0f) => hangars.Covers(at, reach - HangarEdgeSlackM);
        var areas = hangars.HangarOutlines.Select(o => Enumerable.Range(0, o.Length).Sum(i => o[i].Cross(o[(i + 1) % o.Length])) / 2f).ToList();
        ctx.Check(areas.Count == standing && areas.All(a => a > 5000f && a < 20000f), $"{flight} stands {standing} hangar(s), each a building's floor ({string.Join(", ", areas.Select(a => $"{a:0}"))} m2)");

        StampsClear(ctx, clutter, flight);

        if (entry.Cover.Count > 0)
        {
            if (stage.GroundCoverCards is not { } field)
            {
                ctx.Check(false, $"cards, the word set, builds {flight}'s ground cover");
                return;
            }
            var centres = hangars.HangarOutlines.Select(o => o.Aggregate(Vector2.Zero, (s, v) => s + v) / o.Length).ToList();
            field.Update(centres.Select(c => new Vector3(c.X, 300f, c.Y)).ToList(), int.MaxValue);
            var cards = field.Draws.SelectMany(m => Enumerable.Range(0, m.Multimesh.InstanceCount).Select(i => m.Position + m.Multimesh.GetInstanceTransform(i).Origin)).ToList();
            ctx.Check(cards.Count > 0 && cards.Count(c => OnFloor(c)) == 0, $"no {flight} card stands on a hangar ({cards.Count(c => OnFloor(c))} of the {cards.Count} built around them)");

            var shells = Mech3.Vegetation.GroundCoverShells.Build(clutter.Gamez, clutter.Mask, textures, entry, hangars: hangars);
            var pieces = new List<Vector3>();
            foreach (var m in shells?.GetChildren().OfType<MultiMeshInstance3D>() ?? Enumerable.Empty<MultiMeshInstance3D>())
            {
                var arrays = m.Multimesh.Mesh.SurfaceGetArrays(0);
                var corners = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                int[] index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                for (int t = 0; t + 2 < index.Length; t += 3)
                    pieces.Add(m.Position + ((corners[index[t]] + corners[index[t + 1]] + corners[index[t + 2]]) / 3f));
            }
            if (shells != null)
                readShells?.Invoke(shells);
            shells?.Free();
            ctx.Check(pieces.Count > 0 && pieces.Count(p => OnFloor(p)) == 0, $"no {flight} shell triangle lies on a hangar ({pieces.Count(p => OnFloor(p))} of {pieces.Count})");
        }

        if (stage.CanopyClumpField is { } clumps)
        {
            int over = clumps.Clumps.Count(c => OnFloor(c.Base, c.Width / 2f));
            int crowns = clumps.Crowns.Count(c => OnFloor(c.At, clumps.CrownReachM(c)));
            ctx.Check(over == 0 && crowns == 0, $"no {flight} canopy clump or crown reaches over a hangar ({over} of {clumps.Clumps.Count} clumps, {crowns} of {clumps.Crowns.Count} crowns)");
        }
        if (flight.StartsWith("C3", StringComparison.Ordinal))
            ctx.Check(stage.CanopyClumpField is { Crowns.Count: > 0 }, $"{flight} stands its crowns, so the crown check above ran");
    }

    // C1's landing strips and railway, where a player seldom flies low. No shell piece stands on a cleared mask texel, no
    // card on a bare one, and no shell or added stamp on the rails.
    private static void StripsAndRailClear(TestContext ctx, Rig live, Node3D shells)
    {
        if (live.Session.Vegetation is not { Clutter: { Mask: { } mask, Vegetation: { } entry, ExportedKinds: { } kinds } clutter, GroundCoverCards: { } field })
        {
            ctx.Check(false, $"the C1 flight builds its clutter, mask and ground cover cards");
            return;
        }
        var gamez = clutter.Gamez;
        var chunks = shells.GetChildren().OfType<MultiMeshInstance3D>().ToList();
        byte[] texels = mask.ToBytes();
        float texel = (mask.MaxX - mask.MinX) / mask.Side;
        byte TexelAt(Vector3 p) => texels[(Math.Clamp((int)MathF.Floor((p.Z - mask.MinZ) / texel), 0, mask.Side - 1) * mask.Side)
            + Math.Clamp((int)MathF.Floor((p.X - mask.MinX) / texel), 0, mask.Side - 1)];
        var centres = chunks.SelectMany(m => Centres(m)).ToList();
        int cleared = centres.Count(p => TexelAt(p) == 0);
        ctx.Check(centres.Count > 0 && cleared == 0, $"no C1 shell piece of {centres.Count} stands on a cleared mask texel ({cleared})");
        var picked = Mech3.Vegetation.VegetationGround.PaintedSurface(gamez, t => entry.CoverFor(t) != null);
        double bare = picked.Sum(t => Mech3.Vegetation.GroundCoverShells.Clip(new Vector2(t.A.At.X, t.A.At.Z), new Vector2(t.B.At.X, t.B.At.Z), new Vector2(t.C.At.X, t.C.At.Z),
            new Vector2(mask.MinX, mask.MinZ), texel, (i, j) => i >= 0 && j >= 0 && i < mask.Side && j < mask.Side && texels[(j * mask.Side) + i] == 0).Count);
        ctx.Check(bare > 0, $"the strip clearance holds {bare:0} pieces of picked ground the shells leave bare");

        field.Update(new[] { new Vector3(-6090f, 140f, -4494f) }, int.MaxValue);
        var cards = field.Draws.SelectMany(m => Enumerable.Range(0, m.Multimesh.InstanceCount).Select(i => m.Position + m.Multimesh.GetInstanceTransform(i).Origin)).ToList();
        int onBare = cards.Count(c => mask.TexelAt(c.X, c.Z) == 0);
        var sample = cards.Where((_, i) => i % Math.Max(1, cards.Count / 60) == 0).ToList();
        int offPick = sample.Count(c => Mech3.Vegetation.VegetationGround.Decorating(Mech3.Vegetation.VegetationGround.LayersAt(gamez, c + (Vector3.Up * 0.05f)))
            is not { } layer || entry.CoverFor(layer.Texture) == null);
        ctx.Check(cards.Count > 0 && onBare == 0 && offPick == 0 && field.Bare > 0,
            $"at the strip's edge every card stands on picked ground ({offPick} of {sample.Count} sampled off it) and none on a bare mask texel ({onBare}), {field.Bare} lattice points bare");

        // A rail's side faces have no ground shadow, and a point in line with one would read as on it.
        var rails = Mech3.Vegetation.VegetationGround.Painted(gamez, tx => tx.Equals(RailTexture, StringComparison.OrdinalIgnoreCase)).Chunk(3)
            .Where(r => MathF.Abs(new Vector2(r[1].X - r[0].X, r[1].Z - r[0].Z).Cross(new Vector2(r[2].X - r[0].X, r[2].Z - r[0].Z))) > 1e-3f).SelectMany(r => r).ToArray();
        if (rails.Length == 0)
        {
            ctx.Check(false, $"C1 lays its railway ({RailTexture})");
            return;
        }
        var railLo = rails.Aggregate(rails[0], (m, v) => m.Min(v)) - (Vector3.One * 0.5f);
        var railHi = rails.Aggregate(rails[0], (m, v) => m.Max(v)) + (Vector3.One * 0.5f);
        bool OnRail(Vector3 p) => p.X >= railLo.X && p.X <= railHi.X && p.Z >= railLo.Z && p.Z <= railHi.Z && OnTriangles(rails, p);
        int cornersOnRail = chunks.Sum(m => ((ArrayMesh)m.Multimesh.Mesh).SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array()
            .Count(v => OnRail(m.Position + v)));
        int uncutOnRail = picked.Sum(t => Mech3.Vegetation.GroundCoverShells.Clip(new Vector2(t.A.At.X, t.A.At.Z), new Vector2(t.B.At.X, t.B.At.Z), new Vector2(t.C.At.X, t.C.At.Z),
            new Vector2(mask.MinX, mask.MinZ), texel, (_, _) => true).Count(p => OnRail(p.Weights.Aggregate(Vector3.Zero, (s, w) => s + (t.A.At * w.X) + (t.B.At * w.Y) + (t.C.At * w.Z)) / p.Weights.Length)));
        ctx.Check(uncutOnRail > 0 && cornersOnRail == 0,
            $"no shell stands on C1's railway ({rails.Length / 3} triangles): {cornersOnRail} piece corners on it, where {uncutOnRail} uncut pieces stand");
        var onRails = AddedOf(kinds).SelectMany(k => k.Rich).Where(xf => OnRail(xf.Origin)).ToList();
        int standing = onRails.Count(xf => xf.Basis.Determinant() != 0f);
        ctx.Check(onRails.Count > 0 && standing == 0, $"no added stamp stands on C1's railway: {standing} of the {onRails.Count} candidates on it stand");
    }

    // A destroyed or hidden tree's near model goes with its card, and the near models stay inside Godot's instance-uniform buffer.
    private static void ModelsFollowStamps(TestContext ctx, Rig live)
    {
        if (live.Session.Vegetation?.Clutter is not { ExportedKinds: { } kinds, ModelRoot: { } models } || ClutterRoot(live.Session) is not { } root
            || kinds.FirstOrDefault(k => k.Near != null) is not { Rich: { } rich, Instances: { } stamps })
        {
            ctx.Check(false, $"the rich C1 session builds its clutter with near models");
            return;
        }
        // MP2's script may hide a stamp already; the victim must stand.
        int victim = Enumerable.Range(0, rich.Placements.Count).First(i => rich.Placements[i].Basis.Determinant() != 0f && !stamps.Moved(i));
        var at = root.GlobalTransform * rich.Placements[victim].Origin;
        int zeroBefore = ZeroModels(models);
        int killed = Mech3.Scene.ClutterCull.Destroy(root, Mech3.CraterShape.At(at, radius: 0.01f));
        int zeroCratered = ZeroModels(models);
        ctx.Check(killed >= 1 && zeroCratered == zeroBefore + killed && stamps.Moved(victim),
            $"a crater collapses its stamps' models with their cards ({killed} killed, {zeroBefore} to {zeroCratered} collapsed models)");
        stamps.Restore(victim);
        int zeroShown = ZeroModels(models);
        stamps.SetInstanceTransform(victim, new Transform3D(Basis.Identity.Scaled(Vector3.Zero), rich.Placements[victim].Origin));
        ctx.Check(zeroShown == zeroCratered - 1 && ZeroModels(models) == zeroCratered,
            $"a show restores the stamp's model and a hide collapses it again ({zeroShown}, {ZeroModels(models)})");
        stamps.Restore(victim);
        // Godot gives every node whose shader declares an instance uniform 16 slots of one global buffer.
        int capacity = ProjectSettings.GetSetting("rendering/limits/global_shader_variables/buffer_size").AsInt32() / 16;
        var (carriers, modelCarriers) = InstanceUniformNodes(live.Session);
        ctx.Check(modelCarriers == 0 && carriers < capacity / 4,
            $"no model node declares an instance uniform ({modelCarriers}), and the build's {carriers} such node(s) stay under a quarter of the buffer's {capacity}");
    }

    // Every day zone of every shipped mission under every tune layer lights the vegetation at about one. A sun or ambient
    // authored in colour may hold one channel under one, which the ground takes too.
    private static void DayZonesLit(TestContext ctx)
    {
        var tinted = new HashSet<string>();
        var dim = new List<string>();
        int zones = 0;
        var table = LightingTable.Load();
        foreach (string chapter in new[] { "C1", "C1B", "C1C", "C2", "C2B", "C3", "C4", "C5" })
        {
            foreach (string mission in new[] { "IA1", "M01", "M02", "M03", "M04", "M05", "MP1", "MP2", "MP3" })
            {
                if (WeatherState.Load(ctx.MissionZrdr(chapter, mission)) is not { } weather)
                    continue;
                foreach (string zone in weather.ZoneNames)
                {
                    var fog = weather.Zone(zone);
                    if (WeatherRig.IsNightZone(fog))
                        continue;
                    foreach (var (clouds, gi) in new[] { (false, false), (true, false), (false, true), (true, true) })
                    {
                        zones++;
                        var lit = WeatherRig.VegetationLightOf(fog, table.For(chapter, mission, zone, LightingTable.ActiveLayers(clouds, gi)));
                        float luma = (0.2126f * lit.X) + (0.7152f * lit.Y) + (0.0722f * lit.Z);
                        if (luma < 0.9f || Math.Min(lit.X, Math.Min(lit.Y, lit.Z)) < 0.75f)
                            dim.Add($"{chapter}/{mission}/{zone}{(clouds ? "+clouds" : "")}{(gi ? "+gi" : "")} {lit}");
                        else if (lit != Vector3.One)
                            tinted.Add(string.Create(CultureInfo.InvariantCulture, $"{chapter}/{mission}/{zone} {lit.X:0.00} {lit.Y:0.00} {lit.Z:0.00}"));
                    }
                }
            }
        }
        ctx.Check(zones > 0 && dim.Count == 0,
            $"every day zone under every tune layer lights its vegetation at about one, luminance 0.9 and no channel under 0.75 ({zones} read; under: {string.Join("; ", dim)}; tinted: {string.Join("; ", tinted)})");
    }

    private static void RequireData(TestContext ctx, string? chapter = null)
    {
        chapter ??= ctx.Chapter;
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.ChapterTextures(chapter), $"{chapter} textures");
        ctx.RequireData(ctx.ChapterGamez(chapter), $"{chapter} gamez");
    }

    // A Water Quality apply as the Options accept makes it, then the steps a reading waits for.
    private static void ApplyWater(Rig rig, string word)
    {
        WaterQualitySetting.Resolve(word, null, null);
        EnhancedLook.ApplyWaterQuality(rig.Session);
        Step(rig);
    }

    // A word setting's live apply as an Options accept makes it, then the steps a reading waits for. The
    // word rides the flag slot, so no saved option reaches it; a null rig only stores the word.
    private static void ApplyOption(Rig? rig, WordSetting setting, string word)
    {
        setting.ResolveFrom(word, null, new SettingContext(Det: true, Enhanced: GraphicsMode.Enhanced, Panes: 1));
        if (rig == null)
            return;
        setting.Apply?.Invoke(new LiveWorld(rig.Sun, rig.Session));
        Step(rig);
    }

    // The clouds node count under the session, the zone hold, the night flag and the deck hide.
    private static string CloudsState(Rig rig, WeatherRig weather)
    {
        int clouds = 0;
        Walk(rig.Session, node => clouds += node is VolumetricClouds ? 1 : 0);
        return $"clouds={clouds} hold={weather.HoldZone} night_off={WeatherRig.NightOff} deck_hidden={weather.HideDeck}";
    }

    // Two weather ticks, which Step's physics frames do not run: the first pane's camera 500 m under the band,
    // then 500 m over it. The states each tick leaves, and the camera's zone band after the second.
    private static (int Before, int Under, int Over, uint Mask) ZoneAcross(Rig rig, WeatherRig weather, float centre)
    {
        var pane = rig.Session.Rigs[0];
        var was = pane.Camera.Position;
        int before = pane.CameraWeatherState;
        pane.Camera.Position = new Vector3(was.X, centre - 500f, was.Z);
        weather.Tick(rig.Session.Rigs);
        int under = pane.CameraWeatherState;
        pane.Camera.Position = new Vector3(was.X, centre + 500f, was.Z);
        weather.Tick(rig.Session.Rigs);
        pane.Camera.Position = was;
        return (before, under, pane.CameraWeatherState, pane.Camera.CullMask & ZoneGate.LayerBand);
    }

    // A census of the session's blended world materials, the ones carrying the slab's veil. It counts those
    // drawn veiled at `slab`, those unveiled at 0, and those veiled at any other priority.
    private static (int Blended, int Lifted, int AtZero, int StrayVeil) BlendedCensus(Rig rig, int slab)
    {
        var seen = new HashSet<Material>();
        int lifted = 0, atZero = 0, stray = 0;
        Walk(rig.Session, node =>
        {
            // The cockpit pass draws in its own viewport, which holds no slab, and its materials stay put.
            if (node is not MeshInstance3D { Mesh: { } mesh } instance
                || instance.GetPath().ToString().Contains("/cockpit_pass/", StringComparison.Ordinal))
                return;
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                if (instance.GetActiveMaterial(s) is not ShaderMaterial { Shader: { } shader } material
                    || !shader.Code.Contains("over_slab", StringComparison.Ordinal) || !seen.Add(material))
                    continue;
                bool veiled = material.GetShaderParameter("over_slab").AsBool();
                if (material.RenderPriority == 0 && !veiled)
                    atZero++;
                else if (slab != 0 && material.RenderPriority == slab && veiled)
                    lifted++;
                else if (veiled)
                    stray++;
            }
        });
        return (seen.Count, lifted, atZero, stray);
    }

    private static VolumetricClouds? CloudsNode(Rig rig)
    {
        VolumetricClouds? found = null;
        Walk(rig.Session, node => found ??= node as VolumetricClouds);
        return found;
    }

    private static Vector4 PcGround() => VolumetricClouds.PublishedGround;

    // Each shell piece's centre in world space: its corners share it in UV2, and its height is its corners' mean.
    private static IEnumerable<Vector3> Centres(MultiMeshInstance3D chunk)
    {
        var arrays = ((ArrayMesh)chunk.Multimesh.Mesh).SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var centres = arrays[(int)Mesh.ArrayType.TexUV2].AsVector2Array();
        var seen = new Dictionary<Vector2, (float Y, int N)>();
        for (int v = 0; v < vertices.Length; v++)
        {
            var (y, n) = seen.GetValueOrDefault(centres[v]);
            seen[centres[v]] = (y + vertices[v].Y, n + 1);
        }
        return seen.Select(kv => chunk.Position + new Vector3(kv.Key.X, kv.Value.Y / kv.Value.N, kv.Key.Y));
    }

    // The near models' drawn cells under the model root, standing in the tree.
    private static List<MultiMeshInstance3D> ModelCells(Node root)
    {
        var cells = new List<MultiMeshInstance3D>();
        Walk(root, node =>
        {
            if (node is MultiMeshInstance3D m && m.IsInsideTree() && !m.IsQueuedForDeletion())
                cells.Add(m);
        });
        return cells;
    }

    // The model stamps collapsed to a zero basis: dropped by the mask, hidden or cratered.
    private static int ZeroModels(Node root) => ModelCells(root)
        .Sum(m => Enumerable.Range(0, m.Multimesh.InstanceCount).Count(i => m.Multimesh.GetInstanceTransform(i).Basis.Determinant() == 0f));

    // Where a stamp stands, to the centimetre. A hidden stamp keeps its place.
    private static string Key(Transform3D xf) => string.Create(CultureInfo.InvariantCulture,
        $"{Mathf.RoundToInt(xf.Origin.X * 100f)},{Mathf.RoundToInt(xf.Origin.Y * 100f)},{Mathf.RoundToInt(xf.Origin.Z * 100f)}");

    // The geometry nodes in the tree whose materials declare an instance uniform, and how many of them draw a near model.
    private static (int All, int Models) InstanceUniformNodes(Node root)
    {
        var declares = new Dictionary<Shader, bool>();
        bool Declares(Material? m)
        {
            for (; m != null; m = m.NextPass)
            {
                if (m is ShaderMaterial { Shader: { } s })
                {
                    if (!declares.TryGetValue(s, out bool d))
                        declares[s] = d = s.Code.Contains("instance uniform", StringComparison.Ordinal) || s.Code.Contains("csky_instance_uniforms", StringComparison.Ordinal);
                    if (d)
                        return true;
                }
            }
            return false;
        }
        int all = 0, models = 0;
        Walk(root, node =>
        {
            if (node is not GeometryInstance3D g || !g.IsInsideTree() || g.IsQueuedForDeletion())
                return;
            var mesh = g switch { MeshInstance3D mi => mi.Mesh, MultiMeshInstance3D mm => mm.Multimesh?.Mesh, _ => null };
            bool any = Declares(g.MaterialOverride) || Declares(g.MaterialOverlay);
            for (int s = 0; !any && mesh != null && s < mesh.GetSurfaceCount(); s++)
                any = Declares(mesh.SurfaceGetMaterial(s)) || (g is MeshInstance3D mi && Declares(mi.GetSurfaceOverrideMaterial(s)));
            if (!any)
                return;
            all++;
            if (node.Name.ToString().EndsWith("_model", StringComparison.Ordinal) || Under(node, "vegetation_models"))
                models++;
        });
        return (all, models);
    }

    // The floor's 24-bit variant pick at a lattice of world points, on the GPU from the world shader's own text and on
    // the CPU. Each pixel holds three bits at 0 or 1, which pass any transfer curve. The index reads off X alone, so a
    // vertical flip moves nothing. The probe pane draws a batch of eight points across.
    private static (List<uint> Gpu, List<uint> Cpu) FloorPicks(TestContext ctx, Mech3.City.CityGround.PaintLayout spec, Vector2 origin)
    {
        const int batches = 64, perBatch = 8, columns = 32, px = 8;
        const float step = 97.31f;
        var cell = new Vector4(spec.Cells[0].Axis.X, spec.Cells[0].Axis.Y, spec.Cells.Count > 1 ? spec.Cells[1].Axis.X : 0f, spec.Cells.Count > 1 ? spec.Cells[1].Axis.Y : 0f);
        var shader = new Shader
        {
            Code = "shader_type spatial;\nrender_mode unshaded;\nuniform vec4 city_floor_cell;\nuniform vec2 city_floor_origin;\nuniform vec2 probe_origin;\nuniform float probe_first;\n"
                + Mech3.City.CityGround.PickCode
                + $"\nvoid fragment() {{\n    float i = probe_first + floor(floor(FRAGCOORD.x) / {px}.0);\n    uint k = uint(mod(floor(FRAGCOORD.x), {px}.0));\n    vec2 xz = probe_origin + vec2(mod(i, {columns}.0), floor(i / {columns}.0)) * {step.ToString("0.0###", CultureInfo.InvariantCulture)};\n"
                + "    uint p = csky_city_floor_pick(xz / 256.0);\n"
                + "    uint b = (p >> (3u * k)) & 7u;\n    ALBEDO = vec3(float(b & 1u), float((b >> 1u) & 1u), float((b >> 2u) & 1u));\n}\n",
        };
        var material = new ShaderMaterial { Shader = shader };
        material.SetShaderParameter("city_floor_cell", cell);
        material.SetShaderParameter("city_floor_origin", new Vector2(spec.Cells[0].Origin, spec.Cells.Count > 1 ? spec.Cells[1].Origin : 0f));
        material.SetShaderParameter("probe_origin", origin);
        var (view, quad) = ProbeView(ctx.Host);
        quad.MaterialOverride = material;
        try
        {
            var gpu = new List<uint>();
            var cpu = new List<uint>();
            for (int batch = 0; batch < batches; batch++)
            {
                material.SetShaderParameter("probe_first", (float)(batch * perBatch));
                ProbePixel(view);
                if (view.GetTexture()?.GetImage() is not { } image || image.IsEmpty())
                    return (gpu, cpu);
                image.Convert(Image.Format.Rgba8);
                var data = image.GetData();
                int row = (image.GetHeight() / 2) * image.GetWidth() * 4;
                for (int i = 0; i < perBatch; i++)
                {
                    uint read = 0;
                    for (int b = 0; b < 3 * px; b++)
                        read |= data[row + (4 * ((i * px) + (b / 3))) + (b % 3)] > 127 ? 1u << b : 0u;
                    gpu.Add(read);
                    int at = (batch * perBatch) + i;
                    float x = origin.X + ((at % columns) * step), z = origin.Y + ((at / columns) * step);
                    var (ci, cj) = Mech3.City.CityGround.CellOf(spec, x, z);
                    cpu.Add(Mech3.City.CityGround.Pick(ci, cj) & 0xFFFFFFu);
                }
            }
            return (gpu, cpu);
        }
        finally
        {
            view.QueueFree();
        }
    }

    // Whether any collider stands under a node.
    private static bool HasCollider(Node root)
    {
        bool found = false;
        Walk(root, node => found |= node is CollisionObject3D or CollisionShape3D);
        return found;
    }

    // How many rays straight down on C5's north squeezed strip land on a squeezed stamp's shape, and how many on a
    // restamped one's.
    private static (int Squeezed, int Restamped) StripHits(Node3D root, IReadOnlyList<Mech3.Scene.ClutterBuilder.KindExport> kinds)
    {
        var slots = new Dictionary<(Rid, int), bool>();
        foreach (var kind in kinds.Where(k => k.Colliders != null && k.FollowsCity))
        {
            for (int i = 0; i < kind.Placements.Count; i++)
            {
                if ((kind.Restamped || kind.Squeezed!.Contains(i)) && kind.Colliders![i] is { } slot)
                    slots[slot] = kind.Restamped;
            }
        }
        // A shape enabled again reaches space queries at the next physics flush, which a suite never gets. Writing a body's
        // transform puts its shapes there now.
        foreach (var body in root.GetChildren().OfType<StaticBody3D>())
            PhysicsServer3D.BodySetState(body.GetRid(), PhysicsServer3D.BodyState.Transform, body.GlobalTransform);
        var space = root.GetWorld3D().DirectSpaceState;
        int squeezed = 0, restamped = 0;
        for (float x = -9468f; x < -8192f; x += 8f)
        {
            for (float z = -1276f; z < -1152f; z += 8f)
            {
                var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(new Vector3(x, 400f, z), new Vector3(x, 0f, z), Utils.CollisionLayers.World));
                if (hit.Count == 0 || !slots.TryGetValue((hit["rid"].AsRid(), hit["shape"].AsInt32()), out bool lot))
                    continue;
                squeezed += lot ? 0 : 1;
                restamped += lot ? 1 : 0;
            }
        }
        return (squeezed, restamped);
    }

    // What the city must leave as a bare build has it: the collision census, the region bodies and every solid export's
    // attachment slots. The restamped kinds' own are left out. Then the visible clutter nodes and each export's drawn cell count.
    private static CityReading ReadCity(Mech3.Scene.ClutterBuilder clutter, IReadOnlyList<Mech3.Scene.ClutterBuilder.KindExport> kinds, Node3D root)
    {
        var restamped = kinds.Where(k => k.Restamped && k.Colliders != null).SelectMany(k => k.Colliders!).OfType<(Rid Body, int Shape)>()
            .GroupBy(c => c.Body).ToDictionary(g => g.Key, g => g.Count());
        var bodies = root.GetChildren().OfType<StaticBody3D>()
            .Select(b => $"{b.Name}:{PhysicsServer3D.BodyGetShapeCount(b.GetRid()) - restamped.GetValueOrDefault(b.GetRid())}").OrderBy(s => s, StringComparer.Ordinal);
        string colliders = string.Join(";", kinds.Where(k => k.Solid && !k.Restamped)
            .Select(k => string.Join(",", (k.Colliders ?? Array.Empty<(Rid, int)?>()).Select(c => c?.Item2 ?? -1))));
        int visible = 0;
        Walk(root, node => visible += node is MultiMeshInstance3D m && m.IsVisibleInTree() ? 1 : 0);
        return new CityReading($"{clutter.SolidCollisionShapes} shapes, {clutter.SolidCollisionTriangles} triangles, {clutter.SolidCollisionInstances - restamped.Values.Sum()} attachments",
            string.Join(" ", bodies), colliders, visible, kinds.Select(k => k.Instances?.CellCount ?? 0).ToList());
    }

    // The MultiMesh nodes in the tree under a node that draw a mesh.
    private static List<MultiMeshInstance3D> CityCells(Node root, Mesh mesh)
    {
        var cells = new List<MultiMeshInstance3D>();
        Walk(root, node =>
        {
            if (node is MultiMeshInstance3D { Multimesh: { } mm } m && mm.Mesh == mesh && m.IsInsideTree())
                cells.Add(m);
        });
        return cells;
    }

    // The city a session draws, counted: its hull kinds, box cells, their stamps, the stamps with a hull, near nodes and
    // dressing instances. Node and instance counts only, which a headless run keeps.
    private static CityCount CountCity(IReadOnlyList<Mech3.Scene.ClutterBuilder.KindExport> kinds, Node cityRoot, Mech3.City.CityDressing dressing)
    {
        var hulls = kinds.Where(k => k.City?.Box != null).ToList();
        var cells = hulls.Select(k => k.City!.Box!).Distinct().SelectMany(m => CityCells(cityRoot, m)).ToList();
        return new CityCount(hulls.Count, cells.Count, cells.Sum(c => c.Multimesh.InstanceCount), hulls.Sum(k => k.Placements.Count),
            hulls.Sum(k => k.Instances?.ModelCellCount ?? 0), dressing.Placements.Count);
    }

    // The stamps the cells drawing any of the meshes hold collapsed (a zero basis), or whole, by Key in world space.
    private static HashSet<string> DrawnStamps(Node root, IEnumerable<Mesh> meshes, bool collapsed)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cell in meshes.Distinct().SelectMany(m => CityCells(root, m)))
        {
            for (int i = 0; i < cell.Multimesh.InstanceCount; i++)
            {
                var xf = cell.Multimesh.GetInstanceTransform(i);
                if ((xf.Basis.Determinant() == 0f) == collapsed)
                    found.Add(Key(new Transform3D(xf.Basis, cell.Position + xf.Origin)));
            }
        }
        return found;
    }

    // Every stamp one cell draws, by Key in world space.
    private static IEnumerable<string> CellStamps(MultiMeshInstance3D cell) => Enumerable.Range(0, cell.Multimesh.InstanceCount)
        .Select(i => cell.Multimesh.GetInstanceTransform(i)).Select(xf => Key(new Transform3D(xf.Basis, cell.Position + xf.Origin)));

    // The ocean nodes standing in the session's tree. Entering and leaving the tree sets the sheet's
    // switch. The server's getter for that errors outside the editor, so the tree is read instead.
    private static string OceanState(Rig rig) =>
        string.Create(CultureInfo.InvariantCulture, $"{OceansUnder(rig.Session)} in tree");

    // The ocean nodes standing in the tree under root. Read under the host, it also counts one
    // parented outside the session.
    private static int OceansUnder(Node root)
    {
        int count = 0;
        Walk(root, node =>
        {
            if (node is Effects.Ocean { } ocean && ocean.IsInsideTree())
                count++;
        });
        return count;
    }

    private static Effects.Ocean? FirstOcean(Node root)
    {
        Effects.Ocean? found = null;
        Walk(root, node => found ??= node as Effects.Ocean);
        return found;
    }

    // Each export's Rich transforms and colours as baked now, null for a kind with no variant.
    private static List<(Transform3D[] Xf, Color[] Colors)?> RichOf(IReadOnlyList<Mech3.Scene.ClutterBuilder.KindExport> kinds) =>
        kinds.Select(k => k.Rich is { } r
            ? ((Transform3D[], Color[])?)(r.Placements.ToArray(), r.Colors?.ToArray() ?? Array.Empty<Color>())
            : null).ToList();

    // The added kinds' Rich transforms as baked now, each with its index among the exports.
    private static List<(int Index, string Model, Transform3D[] Rich)> AddedOf(IReadOnlyList<Mech3.Scene.ClutterBuilder.KindExport> kinds) =>
        kinds.Select((k, i) => (k, i)).Where(p => p.k.Added).Select(p => (p.i, p.k.Model, p.k.Rich!.Placements.ToArray())).ToList();

    // Whether a point's XZ falls in any of the triangles' XZ shadows, three corners each.
    private static bool OnTriangles(Vector3[] corners, Vector3 p)
    {
        for (int t = 0; t + 2 < corners.Length; t += 3)
        {
            Vector2 a = new(corners[t].X, corners[t].Z), b = new(corners[t + 1].X, corners[t + 1].Z), c = new(corners[t + 2].X, corners[t + 2].Z), q = new(p.X, p.Z);
            float d0 = (b - a).Cross(q - a), d1 = (c - b).Cross(q - b), d2 = (a - c).Cross(q - c);
            if ((d0 >= -0.01f && d1 >= -0.01f && d2 >= -0.01f) || (d0 <= 0.01f && d1 <= 0.01f && d2 <= 0.01f))
                return true;
        }
        return false;
    }

    private static bool SameRich((Transform3D[] Xf, Color[] Colors)? a, (Transform3D[] Xf, Color[] Colors)? b) =>
        a is not { } x ? b is null : b is { } y && x.Xf.SequenceEqual(y.Xf) && x.Colors.SequenceEqual(y.Colors);

    private static bool SameRich(List<(Transform3D[] Xf, Color[] Colors)?> a, List<(Transform3D[] Xf, Color[] Colors)?> b) =>
        a.Count == b.Count && a.Zip(b).All(p => SameRich(p.First, p.Second));

    private static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

    // A stamp the mask dropped, inside the cleared disk and not hidden by its node: (export, placement), or null.
    private static (int K, int I)? DroppedStamp(IReadOnlyList<Mech3.Scene.ClutterBuilder.KindExport> kinds,
        Mech3.Scene.ClutterActivation? activation, Vector3 at, float inner, Func<int, bool> wanted)
    {
        for (int k = 0; k < kinds.Count; k++)
        {
            if (kinds[k].Rich is not { } rich || kinds[k].Instances == null)
                continue;
            for (int i = 0; i < rich.Placements.Count; i++)
            {
                if (rich.Placements[i].Basis.Determinant() == 0f && Flat(rich.Placements[i].Origin, at) < inner
                    && activation?.IsHidden(k, i) != true && wanted(kinds[k].Owners[i]))
                    return (k, i);
            }
        }
        return null;
    }

    // Either Save button of the cloud lab writes the tunes and the look, into a temp copy here.
    // Able to fail: the tunes' Save alone leaves a look edit out of the file.
    private static void CloudLabSavesBoth(TestContext ctx)
    {
        // Read through res:// as the game does: an export keeps the file in the pck, not on disk.
        string text = FileAccess.GetFileAsString(CloudShadowChapters.DefaultPath);
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"csvm-cloud-lab-{System.Environment.ProcessId}");
        string copy = System.IO.Path.Combine(dir, "cloud_shadows.json");
        System.IO.Directory.CreateDirectory(dir);
        System.IO.File.WriteAllText(copy, text);
        var lab = new UI.Labs.CloudLab(() => CloudShadow.Live, CloudsChapter, copy);
        try
        {
            VolumetricClouds.LabSet("deck_cover", 0.5f);
            string? written = lab.SaveBoth();
            var back = CloudShadowChapters.Parse(System.IO.File.ReadAllText(copy));
            bool look = back.Look(CloudsChapter).TryGetValue("deck_cover", out float cover) && Mathf.IsEqualApprox(cover, 0.5f);
            bool kept = back.Look(CloudsChapter).Count == CloudShadowChapters.Parse(text).Look(CloudsChapter).Count + 1;
            ctx.Check(written == copy && look && kept && FileAccess.GetFileAsString(CloudShadowChapters.DefaultPath) == text,
                $"the cloud lab's Save writes a look edit beside the tunes into the temp copy and leaves the shipped file alone (written {written ?? "nothing"}, deck_cover saved {look}, the look's other options kept {kept})");
        }
        finally
        {
            CloudShadow.Live?.Reload(CloudShadowChapters.Parse(text));
            VolumetricClouds.LabClear();
            lab.Free();
            System.IO.Directory.Delete(dir, recursive: true);
        }
    }

    // The material every grid of the ocean shares.
    private static ShaderMaterial? Grid(Effects.Ocean ocean) =>
        ocean.GetNodeOrNull<MeshInstance3D>("OceanGrid")?.Mesh?.SurfaceGetMaterial(0) as ShaderMaterial;

    // A closed session's ocean has left the tree, which is what puts the sheet's switch back.
    private static void Left(TestContext ctx, Effects.Ocean? ocean, string what)
    {
        bool gone = ocean == null || !GodotObject.IsInstanceValid(ocean) || !ocean.IsInsideTree();
        ctx.Check(ocean != null && gone && OceansUnder(ctx.Host) == 0,
            $"closing {what} leaves no ocean in the tree (held ocean {(ocean == null ? "never built" : gone ? "gone" : "still in the tree")}, {OceansUnder(ctx.Host)} under the host)");
    }

    // The sheet's hide steps aside only where this ocean draws. Its mask is the one the hide reads,
    // and the include gates on the coverage below which the ocean's own fragment discards. Neither
    // the grid nor the hide acts for a spyglass disc's camera.
    private static void HideReadsTheMask(TestContext ctx, Rig rig, Effects.Ocean? ocean)
    {
        string sheet = "";
        foreach (var (material, texture) in rig.Session.WorldScene?.TexturedMaterials ?? Array.Empty<(ShaderMaterial, string)>())
        {
            if (SurfaceClass.IsOceanBaseTexture(texture) && material.Shader?.Code is { } code
                && code.Contains(HideCall, StringComparison.Ordinal))
            {
                sheet = code;
                break;
            }
        }
        string threshold = Effects.OceanMask.SeaThreshold.ToString("0.0#", CultureInfo.InvariantCulture);
        string include = ResourceLoader.Load<ShaderInclude>(OceanIncludePath)?.Code ?? "";
        string grid = ocean?.GetNodeOrNull<MeshInstance3D>("OceanGrid")?.Mesh?.SurfaceGetMaterial(0) is ShaderMaterial { Shader: { } shader }
            ? shader.Code : "";
        ctx.Check(ocean != null && Effects.OceanMask.Live != null,
            $"the standing ocean hands its mask to the sheet's hide");
        ctx.Check(include.Contains($"csky_ocean_sea(world.xz) < {threshold}", StringComparison.Ordinal)
                && grid.Contains($"m.r < {threshold}", StringComparison.Ordinal),
            $"the sheet's hide steps aside at the coverage the ocean discards below, {threshold} (include {(include.Length > 0 ? "read" : "missing")}, grid shader {(grid.Length > 0 ? "read" : "missing")})");
        ctx.Check(include.Contains($"abs(zone - {Effects.OceanMaskRaster.SeamZone}.0)", StringComparison.Ordinal),
            $"and leaves a zone seam texel, which no grid draws, to the sheet");
        string hide = Effects.OceanMask.HideHeight.ToString("0.0#", CultureInfo.InvariantCulture);
        string top = Effects.OceanMask.RampTop.ToString("0.0#", CultureInfo.InvariantCulture);
        ctx.Check(include.Contains($"world.y <= -{hide} || world.y >= {top})", StringComparison.Ordinal)
                && include.Contains($"world.y >= {hide} && !csky_ocean_ramp(", StringComparison.Ordinal)
                && include.Contains($"r * 255.0 - {Effects.OceanMaskRaster.RampSea}.0", StringComparison.Ordinal),
            $"and clears the sheet within {hide} m of sea level, and a ramp's up to {top} m where its filter reads the ramp byte {Effects.OceanMaskRaster.RampSea}");
        ctx.Check(grid.Contains($"if ({Mech3.ShaderText.FlatSeaEye}) {{", StringComparison.Ordinal)
                && sheet.Length > 0 && sheet.Contains($"!{Mech3.ShaderText.FlatSeaEye} && {HideCall}", StringComparison.Ordinal),
            $"a spyglass disc's camera collapses the grid before its wave sum and keeps the sheet whole ({Mech3.ShaderText.FlatSeaEye}; sheet {(sheet.Length > 0 ? "read" : "missing")})");
    }

    // A hull held at start for 20 s of sim time, then moved along its own -Z at 10 m/s for 20 s.
    // A fresh clock runs at 30 frames a second, the ocean publishing each frame. Reads the wake
    // slots drawn after each half, and the uniforms the second half ends on.
    private static WakeDrive DriveWake(Effects.Ocean ocean, Node3D hull, Vector3 start)
    {
        var clock = new GameClock();
        GameClock.Current = clock;
        var heading = -hull.GlobalBasis.Z with { Y = 0f };
        heading = heading.Normalized();
        int standing = Run(t => start, 0.0);
        int moving = Run(t => start + (heading * (float)(10.0 * (t - 20.0))), 20.0);
        var material = Grid(ocean);
        var bounds = material?.GetShaderParameter("wake_bounds").AsVector4Array() ?? Array.Empty<Vector4>();
        var track = material?.GetShaderParameter("wake_track").AsVector4Array() ?? Array.Empty<Vector4>();
        return new WakeDrive(standing, moving, bounds.Sum(b => b.W), bounds, track);

        int Run(Func<double, Vector3> path, double from)
        {
            for (int i = 0; i < 600; i++)
            {
                clock.BeginFrame(1.0 / 30.0);
                hull.GlobalPosition = path(Math.Max(clock.Time, from));
                ocean._Process(1.0 / 30.0);
            }
            var drawn = Grid(ocean)?.GetShaderParameter("wake_bounds").AsVector4Array() ?? Array.Empty<Vector4>();
            return drawn.Count(b => b.Z > 0f);
        }
    }

    // Whether a pane camera draws the instance. A wake sheet that steps aside sits on the flat-sea layer alone.
    private static bool PaneDraws(VisualInstance3D instance) =>
        (instance.Layers & Display.SplitScreen.PaneCullMask(uint.MaxValue)) != 0;

    private static bool SteppedAside(VisualInstance3D instance) =>
        instance.Layers == CullLayers.FlatSeaLayer && !PaneDraws(instance);

    private static string SheetLayers(IEnumerable<MeshInstance3D> sheets) =>
        string.Join(", ", sheets.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.GetParent()?.Name}=0x{s.Layers:X}")));

    // Every drawn base-sheet triangle read at its centroid and near each corner. A sample over a sea
    // texel must be one the hide clears. A ramp rises off sea level to under OceanMask.RampTop, and
    // its shortfall is how far the lifted ocean stands below it.
    private static SheetReading SheetOverSea(Rig rig, Effects.OceanMask mask)
    {
        var scene = rig.Session.WorldScene!;
        var names = new Dictionary<Material, string>();
        foreach (var (material, texture) in scene.TexturedMaterials)
            names[material] = texture;
        int sampled = 0, missed = 0, casting = 0, ramps = 0, rampMissed = 0;
        float gap = 0f;
        Vector3? flat = null;
        var examples = new StringBuilder();
        Walk(rig.Session, node =>
        {
            if (node is not MeshInstance3D { Mesh: ArrayMesh mesh } mi || !mi.IsVisibleInTree() || UnderOcean(mi))
                return;
            var xf = mi.GlobalTransform;
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var material = mi.GetSurfaceOverrideMaterial(s) ?? mesh.SurfaceGetMaterial(s);
                if (material == null || !names.TryGetValue(material, out var texture) || !SurfaceClass.IsOceanBaseTexture(texture))
                    continue;
                var arrays = scene.SurfaceArrays(mesh, s);
                var v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var ix = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil
                    ? Enumerable.Range(0, v.Length).ToArray() : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                for (int t = 0; t + 2 < ix.Length; t += 3)
                {
                    var a = xf * v[ix[t]];
                    var b = xf * v[ix[t + 1]];
                    var c = xf * v[ix[t + 2]];
                    float minY = Math.Min(a.Y, Math.Min(b.Y, c.Y)), maxY = Math.Max(a.Y, Math.Max(b.Y, c.Y));
                    bool ramp = minY > -0.5f && minY < 0.5f && maxY >= Effects.OceanMask.HideHeight && maxY < Effects.OceanMask.RampTop;
                    ramps += ramp && (b - a).Cross(c - a).Length() > 1e-3f ? 1 : 0;
                    var centre = (a + b + c) / 3f;
                    var samples = new[] { centre, a.Lerp(centre, 0.15f), b.Lerp(centre, 0.15f), c.Lerp(centre, 0.15f) };
                    if (ramp)
                        samples = samples.Concat(new[] { a.Lerp(centre, 0.02f), b.Lerp(centre, 0.02f), c.Lerp(centre, 0.02f) }).ToArray();
                    foreach (var p in samples)
                    {
                        if (ramp)
                            gap = Math.Max(gap, p.Y - mask.LiftAt(p));
                        if (!mask.IsSea(p))
                            continue;
                        sampled++;
                        if (!ramp && maxY < 0.5f)
                            flat ??= p;
                        if (mask.ClearsSheet(p))
                            continue;
                        missed++;
                        rampMissed += ramp ? 1 : 0;
                        casting += mi.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off ? 1 : 0;
                        if (missed <= 4)
                            examples.Append(string.Create(CultureInfo.InvariantCulture, $"; {mi.GetParent()?.Name}/{mi.Name} at ({p.X:0.0},{p.Y:0.00},{p.Z:0.0})"));
                    }
                }
            }
        });
        return new SheetReading(sampled, missed, casting, ramps, rampMissed, gap, flat, examples.ToString());
    }

    private static bool UnderOcean(Node node)
    {
        for (Node? n = node; n != null; n = n.GetParent())
        {
            if (n is Effects.Ocean)
                return true;
        }
        return false;
    }

    // The switch as the launcher makes it, then the steps a reading waits for.
    private static void Switch(Rig rig, bool enhanced)
    {
        EnhancedLook.Switch(enhanced, rig.Sun, rig.Env, EnhancedPasses.None, rig.Session, "graphics-live-switch");
        Step(rig);
    }

    private static void Step(Rig rig)
    {
        for (int i = 0; i < Steps; i++)
            rig.Session._PhysicsProcess(GameClock.FixedDt);
    }

    // One flight session in its own pane, lit as the launcher lights one. The sun and the
    // Environment are the launcher's, dressed by EnhancedLook when the session opens under Enhanced.
    private static Rig Open(TestContext ctx, bool enhanced, int players = 1, string? chapter = null, params string[] extra)
    {
        GraphicsMode.Set(enhanced);
        Mech3.ShaderTwins.Regenerate();
        EffectsLevel.RegisteredScaleSq = EnhancedLook.ClutterFadeScaleSq();
        RenderingServer.GlobalShaderParameterSet(EffectsLevel.ShaderParam, EffectsLevel.RegisteredScaleSq);
        var spec = SessionSpec.Parse(new[] { $"--chapter={chapter ?? ctx.Chapter}", $"--players={players}", "--mute", "--no-pads" }.Concat(extra));
        var pane = new SubViewport
        {
            Size = new Vector2I(640, 480),
            OwnWorld3D = true,
            World3D = new World3D(),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        var camera = new Camera3D { Fov = 60f, Far = 20000f };
        var sun = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-45, 150, 0),
            LightEnergy = WeatherRig.DefaultEnergies.Sun,
            ShadowEnabled = false,
        };
        if (enhanced)
            EnhancedLook.ApplySun(sun, true);
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial() },
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = Colors.White,
            AmbientLightEnergy = WeatherRig.DefaultEnergies.Ambient,
        };
        if (enhanced)
            EnhancedLook.ApplyEnvironment(env, true, EnhancedPasses.None);
        pane.AddChild(camera);
        pane.AddChild(sun);
        ctx.Host.AddChild(pane);
        var paths = new BasePaths(
            RepoRoot: ctx.RepoRoot,
            DataRoot: ctx.DataRoot)
        { Game = ctx.Game, Data = ctx.Data };
        var session = new GameSession(spec, new LauncherContext
        {
            Decode = ctx.Decode,
            Paths = paths,
            ProbeRunner = new ProbeRunner(paths),
            CaptureDirector = new CaptureDirector(spec),
            MasterSeed = 1,
            Camera = camera,
            Orbit = new Flight.Camera.OrbitCamera(camera),
            Sun = sun,
            Env = env,
            MenuDriven = false,
            MenuPads = null,
            ExitSession = () => { },
            RestartSession = () => { },
        });
        pane.AddChild(session);
        // Restore the ambient: the session reseeds the master stream, which a later suite in the
        // shard would otherwise draw from. Close restores it; a throw before the caller holds the
        // rig restores it here.
        var ambient = NetCombatSuites.Ambient.Save();
        try
        {
            var rig = new Rig(pane, session, sun, env, session.StartSession(), ambient);
            if (rig.Built)
                Step(rig);
            return rig;
        }
        catch
        {
            ambient.Restore();
            throw;
        }
    }

    // What one session reads as, each field a sorted, printable census so a mismatch names itself.
    private static Reading Read(Rig rig)
    {
        // The map edge's copies past the first corner, a window every reading of a session shares.
        // Built before the walk, so every reading's shader census meets the same nodes.
        rig.Session.EdgeExtender?.Update(rig.Session.EdgeExtender.BeyondCorner, int.MaxValue);
        var layers = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var shaders = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var puffs = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var ranges = new List<string>();
        int omnis = 0, fogVolumes = 0, clutterMeshes = 0;
        CockpitOverlay? pass = null;
        Walk(rig.Session, node =>
        {
            string name = node.Name.ToString();
            if (name is "scorch_field" or "wind_streaks" or "heat_shimmer" or "ground_shadows")
                layers[name] = layers.GetValueOrDefault(name) + 1;
            switch (node)
            {
                case OmniLight3D { Visible: true } omni when omni.IsInsideTree():
                    omnis++;
                    break;
                case FogVolume:
                    fogVolumes++;
                    break;
                case CockpitOverlay overlay:
                    pass = overlay;
                    break;
            }
            if (node is GeometryInstance3D geometry)
            {
                foreach (var material in Materials(geometry))
                {
                    string key = material.Shader.Code.GetHashCode().ToString("x8", CultureInfo.InvariantCulture) + ":" + (Mech3.ShaderTwins.FamilyOf(material.Shader) ?? geometry.GetType().Name);
                    Count(shaders, key);
                    TextByKey[key] = material.Shader.Code;
                    if (material.Shader.Code.Contains("csky_cloud_puffs", StringComparison.Ordinal))
                        Count(puffs, PuffFlags(material));
                }
            }
            if (node is MultiMeshInstance3D mmi && UnderClutter(mmi))
            {
                clutterMeshes++;
                ranges.Add(mmi.VisibilityRangeEnd.ToString("0.##", CultureInfo.InvariantCulture));
            }
        });
        ranges.Sort(StringComparer.Ordinal);
        var edgeRanges = new List<float>();
        if (rig.Session.EdgeExtender is { } edge)
            edgeRanges.AddRange(edge.ClutterRanges());
        edgeRanges.Sort();
        string alpha = AlphaDepth(rig, out int alphaLevels);
        return new Reading(
            Print(layers),
            $"{fogVolumes} fog volume(s), {clutterMeshes} clutter node(s), ranges {string.Join(",", ranges)}; "
                + $"{edgeRanges.Count} edge clutter node(s), ranges {string.Join(",", edgeRanges.Select(r => r.ToString("0.##", CultureInfo.InvariantCulture)))}",
            edgeRanges.Count(r => r > 0f),
            Print(shaders),
            Print(puffs),
            alpha,
            alphaLevels,
            EnvFlags(rig.Env),
            SunFlags(rig.Sun),
            pass is { Env: { } passEnv } ? EnvFlags(passEnv) + " / " + (pass.Sun is { } light ? SunFlags(light) : "no light") : "no pass",
            rig.Sun.ShadowEnabled,
            omnis);
    }

    private static CellReading Cells(Rig rig)
    {
        var ranges = new List<float>();
        Walk(rig.Session, node =>
        {
            if (node is MultiMeshInstance3D mmi && UnderClutter(mmi))
                ranges.Add(mmi.VisibilityRangeEnd);
        });
        ranges.Sort();
        string text = string.Join(",", ranges.Select(r => r.ToString("0.##", CultureInfo.InvariantCulture)));
        float edgeMax = 0f;
        if (rig.Session.EdgeExtender is { } edge)
        {
            edge.Update(edge.BeyondCorner, int.MaxValue);
            edgeMax = edge.ClutterRanges().DefaultIfEmpty(0f).Max();
        }
        return new CellReading(ranges.Count, ranges.Count(r => r > 0f), ranges.Count > 0 ? ranges.Max() : 0f, text, edgeMax);
    }

    private static bool Under(Node node, string name)
    {
        for (var at = node.GetParent(); at != null; at = at.GetParent())
        {
            if (at.Name == name)
                return true;
        }
        return false;
    }

    private static bool UnderClutter(Node node)
    {
        for (var at = node.GetParent(); at != null; at = at.GetParent())
        {
            if (at.Name == "clutter")
                return true;
        }
        return false;
    }

    // Every shader material a drawn instance reaches. Two readings agree on the shader census only
    // where every material carries the text a fresh build writes.
    private static IEnumerable<ShaderMaterial> Materials(GeometryInstance3D geometry)
    {
        var found = new List<Material?> { geometry.MaterialOverride };
        if (geometry is MeshInstance3D mi && mi.Mesh is { } mesh)
        {
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                found.Add(mi.GetSurfaceOverrideMaterial(s) ?? mesh.SurfaceGetMaterial(s));
        }
        else if (geometry is MultiMeshInstance3D { Multimesh.Mesh: { } shared })
        {
            for (int s = 0; s < shared.GetSurfaceCount(); s++)
                found.Add(shared.SurfaceGetMaterial(s));
        }
        return found.OfType<ShaderMaterial>().Where(m => m.Shader != null);
    }

    // The first followed material under root whose text takes a fade line, or null.
    private static ShaderMaterial? FadeSource(Node root)
    {
        ShaderMaterial? found = null;
        Walk(root, node =>
        {
            if (found == null && node is GeometryInstance3D geometry)
                found = Materials(geometry).FirstOrDefault(m => Mech3.ShaderTwins.IsTracked(m)
                    && Mech3.ShaderTwins.FadeCode(m.Shader.Code) != null);
        });
        return found;
    }

    private static void Count(SortedDictionary<string, int> into, string key) =>
        into[key] = into.GetValueOrDefault(key) + 1;

    // A pooled cloud material's pool and tint, what DrawPool and CloudPuffs.Apply write on it.
    private static string PuffFlags(ShaderMaterial material) => string.Create(CultureInfo.InvariantCulture,
        $"{(material.GetShaderParameter("puff_tex").AsGodotObject() as Texture2DArray)?.GetLayers() ?? 0} layers tint {material.GetShaderParameter("puff_tint").AsColor().ToHtml()}");

    // Every alpha-plane texture's alpha histogram over its whole chain, read back from the GPU, and
    // each painted skin's and decal's alpha bytes. Both are what the renderer samples.
    private static string AlphaDepth(Rig rig, out int levels)
    {
        levels = 0;
        if (rig.Session.SessionTextures is not { } textures)
            return "no archive";
        var histogram = new long[256];
        foreach (var tex in textures.AlphaDepthFollowers)
            AddAlpha(tex.GetImage(), histogram, null);
        levels = histogram.Count(c => c > 0);
        var painted = new List<string>();
        var atlases = new List<string>();
        foreach (var atlas in Effects.Puffer.AtlasesOf(textures))
            atlases.Add(AlphaHash(atlas));
        atlases.Sort(StringComparer.Ordinal);
        foreach (var tex in Mech3.Paint.PlanePainter.LiveOver(textures).SelectMany(p => p.Painted))
            painted.Add(AlphaHash(tex));
        ulong histogramHash = 14695981039346656037UL;
        foreach (long count in histogram)
            histogramHash = (histogramHash ^ (ulong)count) * 1099511628211UL;
        return string.Create(CultureInfo.InvariantCulture,
            $"{textures.AlphaDepthFollowers.Count} texture(s) at {levels} alpha level(s), histogram {histogramHash:x16}; {atlases.Count} atlas(es): {string.Join(",", atlases)}; {painted.Count} painted: {string.Join(",", painted)}");
    }

    private static string AlphaHash(Texture2D texture)
    {
        ulong hash = 14695981039346656037UL;
        AddAlpha(texture.GetImage(), null, b => hash = (hash ^ b) * 1099511628211UL);
        return hash.ToString("x16", CultureInfo.InvariantCulture);
    }

    private static void AddAlpha(Image? image, long[]? histogram, Action<byte>? each)
    {
        if (image == null)
            return;
        int stride = image.GetFormat() switch { Image.Format.Rgba8 => 4, Image.Format.La8 => 2, _ => 0 };
        if (stride == 0)
            return;
        var data = image.GetData();
        for (int i = stride - 1; i < data.Length; i += stride)
        {
            if (histogram != null)
                histogram[data[i]]++;
            each?.Invoke(data[i]);
        }
    }

    private static string EnvFlags(Godot.Environment env) => string.Create(CultureInfo.InvariantCulture,
        $"ssao {env.SsaoEnabled} {env.SsaoRadius:0.##}, ssr {env.SsrEnabled} {env.SsrMaxSteps}, glow {env.GlowEnabled} {env.GlowIntensity:0.##}, tonemap {env.TonemapMode} {env.TonemapAgxWhite:0.##}, froxel {env.VolumetricFogEnabled}, sky {env.Sky?.SkyMaterial?.GetType().Name}, reflected {env.ReflectedLightSource}");

    private static string SunFlags(DirectionalLight3D sun) => string.Create(CultureInfo.InvariantCulture,
        $"casts {sun.ShadowEnabled}, splits {sun.DirectionalShadowSplit1:0.###}/{sun.DirectionalShadowSplit2:0.###}/{sun.DirectionalShadowSplit3:0.###}, angular {sun.LightAngularDistance:0.##}, blur {sun.ShadowBlur:0.##}, bias {sun.ShadowBias:0.###}/{sun.ShadowNormalBias:0.###}, max {sun.DirectionalShadowMaxDistance:0}, specular {sun.LightSpecular:0.###}");

    private static string Print(SortedDictionary<string, int> counts) =>
        string.Join(" ", counts.Select(kv => $"{kv.Key}x{kv.Value}"));

    private static void Walk(Node node, Action<Node> visit)
    {
        visit(node);
        for (int i = 0, count = node.GetChildCount(); i < count; i++)
            Walk(node.GetChild(i), visit);
    }

    // The text of every shader one reading of a pair holds and the other does not. A failure then
    // shows what differs rather than two hashes.
    private static void WriteMismatchedTexts(TestContext ctx, params Reading[] pairs)
    {
        var text = new StringBuilder();
        for (int i = 0; i + 1 < pairs.Length; i += 2)
        {
            var a = pairs[i].Shaders.Split(' ').ToHashSet(StringComparer.Ordinal);
            var b = pairs[i + 1].Shaders.Split(' ').ToHashSet(StringComparer.Ordinal);
            foreach (var entry in a.Except(b).Concat(b.Except(a)))
            {
                string key = entry[..entry.LastIndexOf('x')];
                text.AppendLine($"==== {entry} ({(a.Contains(entry) ? "fresh" : "switched")})").AppendLine(TextByKey.GetValueOrDefault(key, "?"));
            }
        }
        if (text.Length > 0)
            ctx.WriteArtifact("test-graphics-live-switch-shaders.txt", text.ToString());
    }

    // Field by field, so a failure names the half that moved rather than one long line.
    private static void Same(TestContext ctx, string what, Reading fresh, Reading switched)
    {
        ctx.Check(fresh.Layers == switched.Layers, $"{what}: the mode's layers ({switched.Layers} against fresh {fresh.Layers})");
        ctx.Check(fresh.Clutter == switched.Clutter, $"{what}: the clutter's nodes and ranges ({switched.Clutter} against fresh {fresh.Clutter})");
        ctx.Check(fresh.Shaders == switched.Shaders, $"{what}: the shader text on every material");
        ctx.Check(fresh.Alpha == switched.Alpha, $"{what}: the alpha depth of every alpha-plane texture and painted skin ({switched.Alpha} against fresh {fresh.Alpha})");
        ctx.Check(fresh.Puffs == switched.Puffs, $"{what}: the rendered cloud puffs ({switched.Puffs} against fresh {fresh.Puffs})");
        ctx.Check(fresh.Env == switched.Env, $"{what}: the Environment ({switched.Env} against fresh {fresh.Env})");
        ctx.Check(fresh.Sun == switched.Sun, $"{what}: the sun ({switched.Sun} against fresh {fresh.Sun})");
        ctx.Check(fresh.Cockpit == switched.Cockpit, $"{what}: the cockpit pass ({switched.Cockpit} against fresh {fresh.Cockpit})");
    }

    private sealed record CityCount(int Hulls, int BoxCells, int BoxStamps, int Stamps, int Near, int Placed);

    private sealed record Reading(string Layers, string Clutter, int EdgeRanged, string Shaders, string Puffs, string Alpha, int AlphaLevels, string Env, string Sun,
        string Cockpit, bool SunCasts, int Omnis)
    {
        public override string ToString()
        {
            var text = new StringBuilder();
            text.AppendLine($"  layers  {Layers}");
            text.AppendLine($"  clutter {Clutter}");
            text.AppendLine($"  env     {Env}");
            text.AppendLine($"  sun     {Sun}");
            text.AppendLine($"  cockpit {Cockpit}");
            text.AppendLine($"  omnis   {Omnis}");
            text.AppendLine($"  puffs   {Puffs}");
            text.AppendLine($"  alpha   {Alpha}");
            text.Append($"  shaders {Shaders}");
            return text.ToString();
        }
    }

    private sealed record SheetReading(int Sampled, int Missed, int Casting, int Ramps, int RampMissed, float RampShortfall, Vector3? FlatSea, string Examples);

    private sealed record CoverReading(string Order, int WorkFrame, bool HeldThroughStall, int Steps, bool Dropped,
        bool CoverInTree, bool HeldAfter, bool PausedAfter, int StepsAfter);

    private sealed record MovedStamps(Mech3.Scene.ClutterBuilder.KindExport Kind, int Flattened, int Hidden, int Killed)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"{Kind.Texture} stamp {Flattened} flattened with {Killed} killed, stamp {Hidden} hidden");
    }

    private sealed record CellReading(int Cells, int Ranged, float MaxRange, string Text, float EdgeMax)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"{Cells} cell(s), {Ranged} ranged, farthest {MaxRange:0} m, edge farthest {EdgeMax:0} m");
    }

    private sealed record VertexReading(int Nodes, int Materials, long Vertices, string Text)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"{Vertices} vertices of {Materials} material(s) in {Nodes} surface draw(s)");
    }

    // A C5 build's city census (ReadCity).
    private sealed record CityReading(string Collision, string Bodies, string Colliders, int Visible, List<int> Cells);

    // The wake slots drawn after a hull stood still and after it moved, the track length, and the
    // uniforms published last.
    private sealed record WakeDrive(int Standing, int Moving, float Arc, Vector4[] Bounds, Vector4[] Track);

    private sealed record Rig(SubViewport Pane, GameSession Session, DirectionalLight3D Sun,
        Godot.Environment Env, bool Built, NetCombatSuites.Ambient Was)
    {
        public void Close()
        {
            Session.Free();
            Pane.Free();
            Was.Restore();
            // Open's Enhanced apply set the process-wide SSR trace size; later suites must not inherit it.
            RenderingServer.EnvironmentSetSsrHalfSize(EnhancedLook.SsrHalfSizeDefault);
        }
    }
}
