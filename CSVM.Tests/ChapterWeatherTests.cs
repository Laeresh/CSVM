using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CSVM.Effects;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Generated;
using CSVM.Session.World;
using Godot;
using Xunit;
using Kind = CSVM.Mech3.Generated.BiomeProfile.WeatherKind;

namespace CSVM.Tests;

/// <summary>A weather kind laid over a chapter's authored weather. Every shipped mission keeps its day or night and its one
/// precipitation field. AI sight stops at the fall's top, and a mission's <c>FOG_STATE</c> takes the kind's factors.</summary>
public class ChapterWeatherTests
{
    // The shaders' night cut on a fog colour's linear luminance (csky_night_fog).
    private const float ShaderNightCut = 0.0508f;

    /// <summary>Every shipped chapter mission's weather under every kind a chapter offers. Each zone stays day or night by both
    /// night tests. A mission authoring precipitation keeps its block, and rain or a storm cuts sight to the fall's top.</summary>
    [ExtractedDataTheory]
    [InlineData("authored")]
    [InlineData("clear")]
    [InlineData("medium")]
    [InlineData("heavy")]
    [InlineData("rain")]
    [InlineData("storm")]
    public void EveryChapterMission_KeepsItsNightAndItsOnePrecipitationField(string name)
    {
        var kind = BiomeProfile.KindNamed(name)!.Value;
        Assert.Contains(kind, BiomeProfile.ChapterKinds);
        var overlay = kind == Kind.Authored ? WeatherState.Overlay.Identity : Table()[kind];
        int files = 0, nights = 0, wet = 0;
        foreach (var (chapter, mission) in Missions())
        {
            if (WeatherState.Load(TestZrdr.Mission(chapter, mission)) is not { } own)
                continue;
            var laid = WeatherState.Load(TestZrdr.Mission(chapter, mission))!;
            laid.ApplyOverlay(kind, overlay, null);
            files++;
            foreach (string zone in own.ZoneNames)
            {
                var (before, after) = (own.Zone(zone), laid.Zone(zone));
                bool night = WeatherRig.IsNightZone(before);
                nights += night ? 1 : 0;
                Assert.True(night == WeatherRig.IsNightZone(after), $"{chapter}/{mission} {zone} keeps its {(night ? "night" : "day")} under {name}");
                Assert.Equal(ShaderLuminance(before.FogColor) < ShaderNightCut, ShaderLuminance(after.FogColor) < ShaderNightCut);
            }

            // The whiteout band is the mission's own: a kind adds none and moves none.
            Assert.Equal((own.CloudBottom, own.CloudTop, own.CloudThickness), (laid.CloudBottom, laid.CloudTop, laid.CloudThickness));
            if (own.Precip is { } authored)
            {
                wet++;
                Assert.Equal(authored, laid.Precip);
                Assert.False(laid.RainLaid);
                Assert.Equal((own.CloudBottom, own.CloudTop), laid.PrecipBand);
            }

            if (kind is Kind.Rain or Kind.Storm)
            {
                var (bottom, top) = laid.PrecipBand;
                Assert.Equal(top > bottom ? top : float.PositiveInfinity, laid.WeatherCeiling);
            }
            else
            {
                Assert.Null(laid.WeatherCeiling);
            }
        }

        Assert.True(files > 40 && nights > 0 && wet > 0, $"{files} weather files, {nights} night zones, {wet} wet missions");
    }

    /// <summary>A storm over a mission authoring its own rain cuts sight to the top of that rain's band.</summary>
    [ExtractedDataFact]
    public void AStormOverAMissionsOwnRain_CutsSightToItsBand()
    {
        var weather = WeatherState.Load(TestZrdr.Mission("C4", "M05"))!;
        Assert.True(weather.HasCloudBand && weather.Precip != null);
        weather.ApplyOverlay(Kind.Storm, Table()[Kind.Storm], null);
        Assert.Equal(weather.CloudTop, weather.WeatherCeiling);
        Assert.Null(weather.RainCeiling);
    }

    /// <summary>A <c>FOG_STATE</c> under a kind takes the factors a zone takes. Its range and altitude scale, and its colour greys
    /// and dims by <see cref="WeatherState.Overlay.Clouded"/>, keeping day or night. A field the event leaves out stays out.</summary>
    [Fact]
    public void AFogState_TakesTheKindsFactors_AndKeepsDayOrNight()
    {
        var day = new AnimRuntime.FogStateChange("day", new Color(0.7f, 0.72f, 0.75f), new Vector2(100f, 900f), new Vector2(500f, 2500f));
        var dusk = day with { Color = new Color(0.1f, 0.1f, 0.12f) };
        Assert.Equal(day, WeatherState.Overlay.Identity.Over(day));
        foreach (var (kind, o) in Table().Where(t => t.Key != Kind.Sandstorm))
        {
            var after = o.Over(day);
            Assert.Equal(day.Range * o.FogRange, after.Range);
            Assert.Equal(day.Altitude * o.FogAltitude, after.Altitude);
            Assert.Equal(o.Clouded(day.Color!.Value), after.Color);
            Assert.False(WeatherRig.IsNightZone(new WeatherState.ZoneWeather { FogColor = after.Color!.Value }), $"{kind} keeps a written day fog day");
            Assert.True(WeatherRig.IsNightZone(new WeatherState.ZoneWeather { FogColor = o.Over(dusk).Color!.Value }), $"{kind} keeps a written night fog night");
            var rangeOnly = o.Over(new AnimRuntime.FogStateChange("range", null, null, new Vector2(2000f, 2500f)));
            Assert.Null(rangeOnly.Color);
            Assert.Null(rangeOnly.Altitude);
        }
    }

    // Every mission folder of every chapter in the extraction.
    private static IEnumerable<(string Chapter, string Mission)> Missions() =>
        Directory.GetDirectories(TestData.ExtractedRoot!).Select(Path.GetFileName).Where(c => Regex.IsMatch(c!, "^C[0-9]"))
            .SelectMany(c => Directory.GetDirectories(Path.Combine(TestData.ExtractedRoot!, c!)).Select(Path.GetFileName)
                .Where(m => Regex.IsMatch(m!, "^(IA|M|MP)[0-9]")).Select(m => (c!, m!)))
            .OrderBy(p => p.Item1, StringComparer.Ordinal).ThenBy(p => p.Item2, StringComparer.Ordinal);

    private static IReadOnlyDictionary<Kind, WeatherState.Overlay> Table() =>
        WeatherState.Overlay.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "weather_kinds.json")));

    private static float ShaderLuminance(Color srgb)
    {
        var l = srgb.SrgbToLinear();
        return (0.2126f * l.R) + (0.7152f * l.G) + (0.0722f * l.B);
    }
}
