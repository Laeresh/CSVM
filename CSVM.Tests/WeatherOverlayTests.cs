using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Effects;
using CSVM.Mech3.Generated;
using CSVM.Session.World;
using CSVM.Spec;
using Godot;
using Xunit;
using Kind = CSVM.Mech3.Generated.BiomeProfile.WeatherKind;

namespace CSVM.Tests;

/// <summary>The weather kinds table (<see cref="WeatherState.Overlay"/>), its overlay on a loaded sky, the biomes' weights and
/// <c>--weather=</c>. Engine-free: the biome skies are read from the repo.</summary>
[Trait("Tier", "Quick")]
public class WeatherOverlayTests
{
    // The shaders' night cut on a fog colour's linear luminance (csky_night_fog).
    private const float ShaderNightCut = 0.0508f;

    /// <summary>Grit lies along its motion past the eye, whose velocity settles on a steady flight's and
    /// ignores a camera cut. Rain, a mission's own or a kind's, keeps its authored fall.</summary>
    [Fact]
    public void GritFollowsTheEye_RainDoesNot()
    {
        Assert.DoesNotContain("eye_vel", Precipitation.CodeFor(stereo: false));
        Assert.DoesNotContain("eye_vel", Precipitation.CodeFor(stereo: false, fogLit: true));
        Assert.Contains("fall_vel - eye_vel", Precipitation.CodeFor(stereo: true, fogLit: true, grit: true));
        var flight = new Vector3(100f, 0f, 20f);
        var vel = Vector3.Zero;
        for (int i = 0; i < 60; i++)
            vel = Precipitation.EyeVelocity(vel, flight, 1f / 60f);
        Assert.True((vel - flight).Length() < 0.1f, $"settled at {vel}");
        Assert.Equal(vel, Precipitation.EyeVelocity(vel, new Vector3(0f, 0f, 30000f), 1f / 60f));
    }

    /// <summary>The committed table holds every kind but as authored, and light cloud's record is the empty one.</summary>
    [Fact]
    public void TheTableHoldsEveryKindAndLightChangesNothing()
    {
        var table = WeatherState.Overlay.Parse(TableText());
        Assert.Equal(Enum.GetValues<Kind>().Where(k => k != Kind.Authored).Order(), table.Keys.Order());
        Assert.True(table[Kind.Light].IsIdentity);
        Assert.All(table.Where(t => t.Key != Kind.Light), t => Assert.False(t.Value.IsIdentity));
        Assert.Equal(0f, table[Kind.Clear].Cover);
        Assert.True(table[Kind.Rain].Rain > 0f && table[Kind.Storm].Rain > 0f && table[Kind.Storm].Lightning > 0f);
        Assert.True(table[Kind.Sandstorm].Dust && table[Kind.Sandstorm].Grit > 0f && table[Kind.Sandstorm].FogAltitude < 1f);
        Assert.Same(WeatherState.Overlay.Identity, WeatherState.Overlay.Of(Kind.Authored));
    }

    /// <summary>A kind left out, an unknown key, a light cloud record that changes anything, or a short tint fails the read.</summary>
    [Fact]
    public void AMalformedTableFails()
    {
        string text = TableText();
        Assert.Throws<JsonException>(() => WeatherState.Overlay.Parse(text.Replace("\"storm\":", "\"thunder\":", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => WeatherState.Overlay.Parse(text.Replace("\"light\": {}", "\"light\": { \"sun\": 0.9 }", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => WeatherState.Overlay.Parse(text.Replace("\"light\": {}", "\"light\": { \"fog\": 1 }", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => WeatherState.Overlay.Parse(text.Replace("[1, 0.8, 0.6]", "[1, 0.8]", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => WeatherState.Overlay.Parse(text.Replace("\"clear\":", "\"authored\":", StringComparison.Ordinal)));
    }

    /// <summary>Light cloud laid over every biome sky changes no zone value and no wind.</summary>
    [Fact]
    public void LightCloudChangesNothing()
    {
        foreach (var (biome, state) in BiomeProfile.Known.SelectMany(b => BiomeProfile.Named(b)!.Sky.States.Select(s => (b, s.Name))))
        {
            var before = Sky(biome, state);
            var after = Sky(biome, state);
            after.ApplyOverlay(Kind.Light, Of(Kind.Light), new Color(1f, 0f, 0f));
            Assert.Equal(before.ZoneNames.Select(before.Zone), after.ZoneNames.Select(after.Zone));
            Assert.Equal((before.WindStatic, before.WindRandomMaxSpeed, before.WindRandomAccel, before.WindRandomAngVel),
                (after.WindStatic, after.WindRandomMaxSpeed, after.WindRandomAccel, after.WindRandomAngVel));
            Assert.Equal(Kind.Light, after.Kind);
        }
    }

    /// <summary>A kind's factors multiply the fog range and band, the sun, the ambient and the wind; the bearing stays.</summary>
    [Fact]
    public void TheFactorsMultiplyTheSky()
    {
        foreach (var kind in new[] { Kind.Heavy, Kind.Storm, Kind.Sandstorm })
        {
            var o = Of(kind);
            var before = Sky("plains", "day");
            var after = Sky("plains", "day");
            after.ApplyOverlay(kind, o, null);
            var (b, a) = (before.Zone("zone1"), after.Zone("zone1"));
            Assert.Equal((b.FogNear * o.FogRange, b.FogFar * o.FogRange, b.FogLow * o.FogAltitude, b.FogHigh * o.FogAltitude), (a.FogNear, a.FogFar, a.FogLow, a.FogHigh));
            Assert.Equal((b.SunDiffuse * o.Sun, b.SunAmbient * o.Ambient), (a.SunDiffuse, a.SunAmbient));
            Assert.Equal(b.SunColorDiffuse * o.Tint, a.SunColorDiffuse);
            Assert.Equal((b.SunOrientation, o.Clouded(b.FogColor)), (a.SunOrientation, a.FogColor));
            Assert.True(a.WorldLight <= b.WorldLight);
            Assert.Equal((before.WindStatic * o.Wind, before.WindRandomMaxSpeed * o.Wind), (after.WindStatic, after.WindRandomMaxSpeed));
            Assert.Same(o, after.Overlaid);
        }
    }

    /// <summary>A deck's fog over every biome sky, every zone. A day sky's stays day with room to spare under the fog-colour
    /// rule and the shaders' own test, and is greyer and no brighter. A night sky's stays night and gets no brighter.
    /// A sandstorm's dust colours a day zone, and a night zone at no more than its own luminance.</summary>
    [Fact]
    public void ADimmingKindNeverMovesNight()
    {
        foreach (var kind in new[] { Kind.Heavy, Kind.Rain, Kind.Storm })
        {
            var o = Of(kind);
            Assert.True(o.FogGrey > 0f && o.FogDim < 1f);
            foreach (var (biome, state) in BiomeProfile.Known.SelectMany(b => BiomeProfile.Named(b)!.Sky.States.Select(s => (b, s.Name))))
            {
                var (own, laid) = (Sky(biome, state), Sky(biome, state));
                laid.ApplyOverlay(kind, o, null);
                foreach (string zone in own.ZoneNames)
                {
                    var (before, after) = (own.Zone(zone), laid.Zone(zone));
                    float was = WeatherState.Overlay.Luminance(before.FogColor), now = WeatherState.Overlay.Luminance(after.FogColor);
                    Assert.Equal(WeatherRig.IsNightZone(before with { Night = null }), WeatherRig.IsNightZone(after with { Night = null }));
                    Assert.Equal(ShaderLuminance(before.FogColor) < ShaderNightCut, ShaderLuminance(after.FogColor) < ShaderNightCut);
                    Assert.True(now <= was + 0.001f);
                    Assert.Equal(before.FogColor, after.ClearFog);
                    if (WeatherRig.IsNightZone(before with { Night = null }))
                        continue;
                    // A day fog keeps a luminance of 0.35 against the rule's 0.25, and 1.9 times the shaders' linear cut.
                    Assert.True(now >= WeatherState.Overlay.DayFloor - 0.001f && WeatherState.Overlay.DayFloor >= 0.35f);
                    Assert.True(ShaderLuminance(after.FogColor) >= ShaderNightCut * 1.9f);
                    Assert.True(Chroma(after.FogColor) < Chroma(before.FogColor) || Chroma(before.FogColor) == 0f);
                }
            }
        }

        // No grey flips under any deck, whatever its luminance: the cut stands between the same two greys.
        foreach (var kind in new[] { Kind.Heavy, Kind.Rain, Kind.Storm })
        {
            for (int i = 0; i <= 255; i++)
            {
                var grey = new WeatherState.ZoneWeather { FogColor = new Color(i / 255f, i / 255f, i / 255f) };
                var under = grey with { FogColor = Of(kind).Clouded(grey.FogColor) };
                Assert.Equal(WeatherRig.IsNightZone(grey), WeatherRig.IsNightZone(under));
                Assert.Equal(ShaderLuminance(grey.FogColor) < ShaderNightCut, ShaderLuminance(under.FogColor) < ShaderNightCut);
            }
        }

        // Clear, light and medium cloud carry no fog key: every zone's fog colour is the sky's own.
        foreach (var kind in new[] { Kind.Clear, Kind.Light, Kind.Medium })
        {
            var (own, laid) = (Sky("islands", "dusk"), Sky("islands", "dusk"));
            laid.ApplyOverlay(kind, Of(kind), null);
            Assert.Equal(own.ZoneNames.Select(z => own.Zone(z).FogColor), laid.ZoneNames.Select(z => laid.Zone(z).FogColor));
            Assert.All(laid.ZoneNames, z => Assert.Null(laid.Zone(z).ClearFog));
            Assert.Equal((own.Zenith, (Color?)null), (laid.Zenith, laid.ClearZenith));
            Assert.Equal(0f, Of(kind).RainLight);
        }

        var dust = new Color(176 / 255f, 150 / 255f, 112 / 255f);
        var sandDay = Sky("plains", "day");
        sandDay.SetNight(false);
        sandDay.ApplyOverlay(Kind.Sandstorm, Of(Kind.Sandstorm), dust);
        Assert.Equal(dust, sandDay.Zone("zone1").FogColor);
        Assert.False(WeatherRig.IsNightZone(sandDay.Zone("zone1") with { Night = null }));
        var sandNight = Sky("plains", "night");
        var authored = sandNight.Zone("zone1").FogColor;
        sandNight.SetNight(true);
        sandNight.ApplyOverlay(Kind.Sandstorm, Of(Kind.Sandstorm), dust);
        var murk = sandNight.Zone("zone1").FogColor;
        Assert.True(murk.R > murk.B && authored.R < authored.B);
        Assert.True(WeatherState.Overlay.Luminance(murk) <= WeatherState.Overlay.Luminance(authored) + 0.001f);
        Assert.True(ShaderLuminance(murk) <= ShaderLuminance(authored));
        Assert.True(WeatherRig.IsNightZone(sandNight.Zone("zone1") with { Night = null }));
    }

    /// <summary>A sandstorm over every plains and desert sky. The dust layer is the zone's overlaid fog band at the record's
    /// sight, and its top is the one ceiling. The grit block comes from the record. A night sky stays night and a day sky
    /// day, by the mark, by the fog colour alone and under the shaders' cut. The light runs back to the sky's own as an eye
    /// climbs out. A kind without grit lays none of it.</summary>
    [Fact]
    public void ASandstormLaysGritInItsDustLayer()
    {
        var o = Of(Kind.Sandstorm);
        foreach (string biome in new[] { "plains", "desert" })
        {
            var profile = BiomeProfile.Named(biome)!;
            var rgb = profile.Sky.DustColour!;
            var dust = new Color(rgb[0] / 255f, rgb[1] / 255f, rgb[2] / 255f);
            foreach (var state in profile.Sky.States)
            {
                bool night = state.Time == BiomeProfile.SkyTime.Night;
                var (own, laid) = (Sky(biome, state.Name), Sky(biome, state.Name));
                own.SetNight(night);
                laid.SetNight(night);
                laid.ApplyOverlay(Kind.Sandstorm, o, dust);
                var (before, after) = (own.Zone("zone1"), laid.Zone("zone1"));

                var layer = laid.DustLayer!.Value;
                Assert.Equal((before.FogLow * o.FogAltitude, before.FogHigh * o.FogAltitude, o.DustSight), layer);
                Assert.Equal(layer.Top, laid.WeatherCeiling);
                Assert.True(layer.Bottom < layer.Top && layer.Sight > 0f);

                var grit = laid.Grit!.Value;
                Assert.Equal((WeatherState.PrecipKind.Grit, (int)MathF.Round(100 * o.Grit), 0f), (grit.Kind, grit.Particles, grit.WindDir));
                // Near level: the drift along the wind is many times the sink.
                Assert.True(grit.WindVel > 0f && grit.Gravity > 0f && o.Wind > 1f && grit.WindVel / o.Wind * 2f > grit.Gravity * 5f);
                Assert.Null(laid.Precip);
                Assert.False(laid.RainLaid);

                Assert.Equal(night, WeatherRig.IsNightZone(after));
                Assert.Equal(night, WeatherRig.IsNightZone(after with { Night = null }));
                Assert.Equal(night, ShaderLuminance(after.FogColor) < ShaderNightCut);
                Assert.Equal(before.FogColor, after.ClearFog);
                if (night)
                {
                    Assert.True(WeatherState.Overlay.Luminance(after.FogColor) <= WeatherState.Overlay.Luminance(before.FogColor) + 0.001f);
                    Assert.True(ShaderLuminance(after.FogColor) <= ShaderLuminance(before.FogColor));
                }
                else
                {
                    Assert.Equal(dust, after.FogColor);
                }

                Assert.Equal(after, laid.Climbed("zone1", 0f));
                var over = laid.Climbed("zone1", 1f);
                Assert.Equal((before.SunDiffuse, before.SunAmbient, before.SunColorDiffuse, before.WorldLight), (over.SunDiffuse, over.SunAmbient, over.SunColorDiffuse, over.WorldLight));
                Assert.Equal((after.FogColor, after.FogHigh), (over.FogColor, over.FogHigh));
                var half = laid.Climbed("zone1", 0.5f);
                Assert.True(half.SunDiffuse > after.SunDiffuse && half.SunDiffuse < over.SunDiffuse);

                // The sun through the dust: whole over the layer, less the deeper the eye and the lower the sun.
                Assert.Equal(1f, laid.SunThroughDust(layer.Top, 0.5f));
                float mid = laid.SunThroughDust((layer.Bottom + layer.Top) / 2f, 0.5f), deep = laid.SunThroughDust(layer.Bottom - 100f, 0.5f);
                Assert.True(deep < mid && mid < 1f && laid.SunThroughDust(layer.Bottom - 100f, 0.1f) < deep);
            }
        }

        foreach (var kind in Enum.GetValues<Kind>().Where(k => k is not (Kind.Sandstorm or Kind.Authored)))
        {
            var sky = Sky("plains", "day");
            sky.ApplyOverlay(kind, Of(kind), new Color(1f, 0f, 0f));
            Assert.Equal(0f, Of(kind).Grit);
            Assert.Null(sky.Grit);
            Assert.Null(sky.DustLayer);
            Assert.Equal(1f, sky.SunThroughDust(0f, 0.5f));
            Assert.Equal(sky.Zone("zone1"), sky.Climbed("zone1", 1f));
        }
    }

    /// <summary>Each biome weighs its kinds with the start values. The wet biomes have rain and storm, the dry ones a
    /// sandstorm with its dust.</summary>
    [Fact]
    public void EachBiomeWeighsItsKinds()
    {
        foreach (var biome in new[] { "appalachia", "islands" })
        {
            Assert.Equal(new[] { ("clear", 35), ("light", 20), ("medium", 15), ("heavy", 10), ("rain", 13), ("storm", 7) }, BiomeProfile.Named(biome)!.Sky.Weather.Select(w => (w.Key, w.Value)));
            Assert.Null(BiomeProfile.Named(biome)!.Sky.DustColour);
        }

        foreach (var biome in new[] { "plains", "desert" })
        {
            Assert.Equal(new[] { Kind.Clear, Kind.Light, Kind.Medium, Kind.Heavy, Kind.Sandstorm }, BiomeProfile.Named(biome)!.Sky.Kinds);
            Assert.Equal(20, BiomeProfile.Named(biome)!.Sky.Weather["sandstorm"]);
            Assert.Equal(3, BiomeProfile.Named(biome)!.Sky.DustColour!.Count);
        }

        string plains = File.ReadAllText(BiomeProfile.FileOf("plains"));
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(plains.Replace("\"light\": 20, ", string.Empty, StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(plains.Replace("\"dust_colour\": [176, 150, 112]", "\"dust_colour\": null", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => BiomeProfile.Parse(plains.Replace("\"clear\": 35", "\"fog\": 35", StringComparison.Ordinal)));
    }

    /// <summary><c>--weather=</c> flies a kind its map lists, in any case. Anything else is reported and the default flies:
    /// light cloud on a biome, as authored on a chapter, and as authored always in the campaign.</summary>
    [Fact]
    public void TheFlagIsCheckedAgainstTheMap()
    {
        static (Kind Kind, bool Warned) Fly(params string[] args)
        {
            var s = SessionSpec.Parse(args);
            return (s.World.Weather, s.Warnings.Any(w => w.Message.Contains("--weather=", StringComparison.Ordinal)));
        }

        Assert.Equal((Kind.Light, false), Fly("--stage=generated:plains,1"));
        Assert.Equal((Kind.Sandstorm, false), Fly("--stage=generated:plains,1", "--weather=SandStorm"));
        Assert.Equal((Kind.Light, true), Fly("--stage=generated:plains,1", "--weather=rain"));
        Assert.Equal((Kind.Storm, false), Fly("--stage=generated:appalachia,1", "--weather=storm"));
        Assert.Equal((Kind.Light, true), Fly("--stage=generated:islands,1", "--weather=sandstorm"));
        Assert.Equal((Kind.Light, true), Fly("--stage=generated:islands,1", "--weather=authored"));
        Assert.Equal((Kind.Light, true), Fly("--stage=generated:islands,1", "--weather=2"));
        Assert.Equal((Kind.Authored, false), Fly("--chapter=C4"));
        Assert.Equal((Kind.Storm, false), Fly("--chapter=C4", "--weather=storm"));
        Assert.Equal((Kind.Authored, true), Fly("--chapter=C4", "--weather=sandstorm"));
        Assert.Equal((Kind.Authored, true), Fly("--chapter=C4", "--weather=light"));
        Assert.Equal((Kind.Authored, true), Fly("--campaign=probe:3", "--weather=storm"));
    }

    /// <summary>A kind without rain lays no precipitation. Rain and storm lay the original's rain block, its density scaled
    /// by the amount, under the biome's cloud layer, whose top is the ceiling.</summary>
    [Fact]
    public void RainIsTheOriginalBlockScaledUnderTheLayer()
    {
        foreach (var kind in new[] { Kind.Clear, Kind.Light, Kind.Heavy, Kind.Sandstorm })
        {
            var dry = Sky("islands", "day");
            dry.ApplyOverlay(kind, Of(kind), null);
            Assert.Null(dry.Precip);
            Assert.False(dry.RainLaid);
            Assert.Null(dry.RainCeiling);
            Assert.Equal((0f, 0f), dry.PrecipBand);
        }

        var rain = Sky("islands", "day");
        rain.ApplyOverlay(Kind.Rain, Of(Kind.Rain), null);
        var storm = Sky("appalachia", "night");
        storm.ApplyOverlay(Kind.Storm, Of(Kind.Storm), null);
        var r = rain.Precip!.Value;
        Assert.Equal((WeatherState.PrecipKind.Rain, 128f / 255f, 0f, 0.8f, 3f, new Vector2(0.5f, 0f)), (r.Kind, r.Color.R, r.WindDir, r.WindVel, r.Gravity, r.AlphaGradient));
        Assert.Equal((int)MathF.Round(100 * Of(Kind.Rain).Rain), r.Particles);
        Assert.Equal((int)MathF.Round(100 * Of(Kind.Storm).Rain), storm.Precip!.Value.Particles);
        // A storm's rain is at least twice a rain's and falls the same way, whatever its wind.
        Assert.True(r.Particles * 2 <= storm.Precip!.Value.Particles);
        Assert.Equal(r with { Particles = 0 }, storm.Precip!.Value with { Particles = 0 });
        // The rain ends in the deck at the layer's floor; the weather's ceiling stays the layer's top.
        Assert.Equal((rain.CloudLayer!.Value.Bottom, rain.CloudLayer!.Value.Bottom + WeatherState.RainIntoCloudM), rain.PrecipBand);
        Assert.Equal(rain.CloudLayer!.Value.Top, rain.RainCeiling);
        Assert.Equal(storm.CloudLayer!.Value.Top, storm.RainCeiling);
    }

    /// <summary>A mission that authors its own precipitation keeps its block and its band under overlay rain.</summary>
    [ExtractedDataFact]
    public void AnAuthoredBlockIsLeftAlone()
    {
        var before = WeatherState.Load(TestZrdr.Mission("C4", "M05"))!;
        var after = WeatherState.Load(TestZrdr.Mission("C4", "M05"))!;
        after.ApplyOverlay(Kind.Storm, Of(Kind.Storm), null);
        Assert.NotNull(after.Precip);
        Assert.Equal(before.Precip, after.Precip);
        Assert.False(after.RainLaid);
        Assert.Null(after.RainCeiling);
        Assert.Equal((before.CloudBottom, before.CloudTop), after.PrecipBand);
    }

    /// <summary>Only a storm names a strike rate, and only rain a kind lays takes the zone's light on its streaks.</summary>
    [Fact]
    public void OnlyAStormFlashesAndOnlyLaidRainIsLit()
    {
        var table = WeatherState.Overlay.Parse(TableText());
        Assert.Equal(new[] { Kind.Storm }, table.Where(t => t.Value.Lightning > 0f).Select(t => t.Key));
        Assert.Equal(new[] { Kind.Rain, Kind.Storm }, table.Where(t => t.Value.RainLight > 0f).Select(t => t.Key).Order());
        Assert.Equal(0f, WeatherState.Overlay.Identity.RainLight);
        // Darker than the fog by day, lighter than it at night, and a record without the key stays unlit at night too.
        var rain = Of(Kind.Rain);
        Assert.Equal(rain.RainLight, rain.RainLightUnder(night: false));
        Assert.True(rain.RainLightUnder(night: false) < 1f && rain.RainLightUnder(night: true) > 1f);
        Assert.Equal(0f, WeatherState.Overlay.Identity.RainLightUnder(night: true));
    }

    /// <summary>A fog grey or dim outside 0 to 1, or a negative dust sight, fails the read.</summary>
    [Theory]
    [InlineData("\"fog_grey\": 1.5")]
    [InlineData("\"fog_dim\": 0")]
    [InlineData("\"fog_dim\": 1.2")]
    [InlineData("\"dust_sight\": -1")]
    public void AFogKeyOutOfRangeFails(string key) =>
        Assert.Throws<JsonException>(() => WeatherState.Overlay.Parse(TableText().Replace("\"clear\": {", "\"clear\": { " + key + ",", StringComparison.Ordinal)));

    private static string TableText() => File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "weather_kinds.json"));

    private static WeatherState.Overlay Of(Kind kind) => WeatherState.Overlay.Parse(TableText())[kind];

    private static WeatherState Sky(string biome, string state) => WeatherState.Load(BiomeSky.Weather(biome, state))!;

    private static float Chroma(Color c) => MathF.Max(c.R, MathF.Max(c.G, c.B)) - MathF.Min(c.R, MathF.Min(c.G, c.B));

    private static float ShaderLuminance(Color srgb)
    {
        var l = srgb.SrgbToLinear();
        return (0.2126f * l.R) + (0.7152f * l.G) + (0.0722f * l.B);
    }
}
