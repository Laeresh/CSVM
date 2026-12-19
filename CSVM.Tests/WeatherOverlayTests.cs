using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Effects;
using CSVM.Mech3;
using CSVM.Session.World;
using CSVM.Spec;
using Godot;
using Xunit;
using Kind = CSVM.Mech3.BiomeProfile.WeatherKind;

namespace CSVM.Tests;

/// <summary>The weather kinds table (<see cref="WeatherState.Overlay"/>), its overlay on a loaded sky, the biomes' weights and
/// <c>--weather=</c>. Engine-free: the biome skies are read from the repo.</summary>
[Trait("Tier", "Quick")]
public class WeatherOverlayTests
{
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
            Assert.Equal((b.SunOrientation, b.FogColor), (a.SunOrientation, a.FogColor));
            Assert.True(a.WorldLight <= b.WorldLight);
            Assert.Equal((before.WindStatic * o.Wind, before.WindRandomMaxSpeed * o.Wind), (after.WindStatic, after.WindRandomMaxSpeed));
            Assert.Same(o, after.Overlaid);
        }
    }

    /// <summary>A storm by day stays day under a chapter zone's fog-colour rule and the shaders' own test. A night zone
    /// stays night. A sandstorm's dust colours a day zone only.</summary>
    [Fact]
    public void ADimmingKindNeverMovesNight()
    {
        foreach (var kind in new[] { Kind.Heavy, Kind.Rain, Kind.Storm })
        {
            var day = Sky("islands", "day");
            day.ApplyOverlay(kind, Of(kind), null);
            Assert.False(WeatherRig.IsNightZone(day.Zone("zone1")));
            Assert.True(ShaderLuminance(day.Zone("zone1").FogColor) >= 0.0508f);
            var night = Sky("islands", "night");
            night.ApplyOverlay(kind, Of(kind), null);
            Assert.True(WeatherRig.IsNightZone(night.Zone("zone1")));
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
        Assert.Equal(authored, sandNight.Zone("zone1").FogColor);
        Assert.True(WeatherRig.IsNightZone(sandNight.Zone("zone1") with { Night = null }));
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
        Assert.Equal(100, storm.Precip!.Value.Particles);
        Assert.True(r.Particles < storm.Precip!.Value.Particles);
        Assert.Equal(rain.CloudLayer, rain.PrecipBand);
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

    private static string TableText() => File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "weather_kinds.json"));

    private static WeatherState.Overlay Of(Kind kind) => WeatherState.Overlay.Parse(TableText())[kind];

    private static WeatherState Sky(string biome, string state) => WeatherState.Load(BiomeSky.Weather(biome, state))!;

    private static float ShaderLuminance(Color srgb)
    {
        var l = srgb.SrgbToLinear();
        return (0.2126f * l.R) + (0.7152f * l.G) + (0.0722f * l.B);
    }
}
