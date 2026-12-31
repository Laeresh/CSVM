using System;
using System.IO;
using System.Linq;
using CSVM.Effects;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Session.World;
using Godot;
using Xunit;
using Kind = CSVM.Mech3.Generated.BiomeProfile.WeatherKind;
using Look = CSVM.Effects.WeatherState.CloudLook;

namespace CSVM.Tests;

/// <summary>A weather kind's cloud cover: the look it picks for the volumetric clouds (<see cref="WeatherState.CloudLookOver"/>).
/// Then the coverage it lays on a sky's cloud tune (<see cref="CloudShadowPattern.Tune.Covered"/>). Engine-free: the
/// biome skies and their cloud tunes are read from the repo.</summary>
[Trait("Tier", "Quick")]
public class WeatherCloudCoverTests
{
    /// <summary>Clear is cloudless on every biome sky and picks no look, whatever the mission draws; no other kind is.</summary>
    [Fact]
    public void ClearDrawsNoLayer()
    {
        foreach (var (biome, state) in BiomeProfile.Known.SelectMany(b => BiomeProfile.Named(b)!.Sky.States.Select(s => (b, s.Name))))
        {
            var clear = Sky(biome, state, Kind.Clear);
            Assert.True(clear.Cloudless);
            Assert.Equal((Look.None, Look.None), (clear.CloudLookOver(deck: false), clear.CloudLookOver(deck: true)));
            Assert.All(BiomeProfile.Named(biome)!.Sky.Kinds.Where(k => k != Kind.Clear), k => Assert.False(Sky(biome, state, k).Cloudless));
        }
    }

    /// <summary>Light cloud picks what a sky with no kind laid picks, and leaves every biome's cloud tune as it is.</summary>
    [Fact]
    public void LightIsTheIdentity()
    {
        var none = WeatherState.Load(BiomeSky.Weather("plains", "day"))!;
        var light = Sky("plains", "day", Kind.Light);
        Assert.Equal((1f, 0f), (light.Overlaid.Cover, light.Overlaid.Deck));
        foreach (bool deck in new[] { false, true })
            Assert.Equal(none.CloudLookOver(deck), light.CloudLookOver(deck));
        Assert.Equal((Look.Scattered, Look.Deck), (light.CloudLookOver(deck: false), light.CloudLookOver(deck: true)));
        foreach (string biome in BiomeProfile.Known)
        {
            var chapters = CloudShadowChapters.Parse(File.ReadAllText(BiomeProfile.SkyFile(biome, BiomeProfile.CloudShadowFile)));
            foreach (bool clouds in new[] { false, true })
            {
                var tune = chapters.For(biome, clouds);
                Assert.Equal(tune, tune.Covered(light.Overlaid.Cover));
                Assert.Equal(tune.Edge, tune.Covered(light.Overlaid.Cover).Edge);
            }
        }
    }

    /// <summary>Each kind picks its look: medium stays scattered, heavy and rain draw the deck, the storm its own.
    /// A kind laid over the sky decides, so rain's precipitation is no storm; with none laid the mission's own is.</summary>
    [Fact]
    public void TheKindPicksTheLook()
    {
        var expected = new[]
        {
            (Kind.Clear, Look.None), (Kind.Light, Look.Scattered), (Kind.Medium, Look.Scattered), (Kind.Heavy, Look.Deck),
            (Kind.Rain, Look.Deck), (Kind.Storm, Look.Storm), (Kind.Sandstorm, Look.Scattered),
        };
        Assert.Equal(expected, expected.Select(e => (e.Item1, Sky("islands", "day", e.Item1).CloudLookOver(deck: false))));

        var rainy = Rainy();
        Assert.NotNull(rainy.Precip);
        Assert.Equal(Look.Storm, rainy.CloudLookOver(deck: true));
        foreach (var (kind, look) in new[] { (Kind.Rain, Look.Deck), (Kind.Heavy, Look.Deck), (Kind.Medium, Look.Scattered), (Kind.Storm, Look.Storm), (Kind.Clear, Look.None) })
        {
            var laid = Rainy();
            laid.ApplyOverlay(kind, Of(kind), null);
            Assert.Equal(look, laid.CloudLookOver(deck: false));
        }
    }

    /// <summary>The cover steps rise: medium's heads cover more than light's, and heavy, rain and storm each draw a deck.
    /// The step is the same on every sky, and a coverage never passes 1.</summary>
    [Fact]
    public void TheCoverStepsRise()
    {
        var (light, medium, heavy, rain, storm) = (Of(Kind.Light), Of(Kind.Medium), Of(Kind.Heavy), Of(Kind.Rain), Of(Kind.Storm));
        Assert.True(medium.Cover > light.Cover && medium.Deck < heavy.Deck);
        Assert.True(heavy.Deck > 0f && rain.Deck >= heavy.Deck && storm.Deck >= rain.Deck);
        var tune = CloudShadowPattern.Tune.Default;
        Assert.Equal(tune.Coverage + ((medium.Cover - 1f) * CloudShadowPattern.CoverStep), tune.Covered(medium.Cover).Coverage, 5);
        Assert.Equal(tune with { Coverage = tune.Covered(medium.Cover).Coverage }, tune.Covered(medium.Cover));
        Assert.Equal(1f, (tune with { Coverage = 0.95f }).Covered(9f).Coverage);
        Assert.True(tune.Covered(medium.Cover).Edge.X < tune.Edge.X);
    }

    /// <summary>The cover puffs where cloud cards draw: none under clear, light and a chapter's authored sky. Medium
    /// fills a share of the lattice and a deck all of it. Their bases darken through heavy, rain and storm.</summary>
    [Fact]
    public void ThePuffsFollowTheCover()
    {
        var (clear, light, medium, heavy, rain, storm) = (Of(Kind.Clear), Of(Kind.Light), Of(Kind.Medium), Of(Kind.Heavy), Of(Kind.Rain), Of(Kind.Storm));
        foreach (var same in new[] { WeatherState.Overlay.Identity, WeatherState.Overlay.Of(Kind.Authored), light })
            Assert.Equal((0f, 1f), (CoverPuffs.Share(same), CoverPuffs.Shade(same)));
        Assert.Equal(0f, CoverPuffs.Share(clear));
        Assert.True(Sky("islands", "day", Kind.Clear).Cloudless);
        Assert.InRange(CoverPuffs.Share(medium), 0.1f, 0.9f);
        Assert.Equal((1f, 1f, 1f), (CoverPuffs.Share(heavy), CoverPuffs.Share(rain), CoverPuffs.Share(storm)));
        Assert.Equal(1f, CoverPuffs.Shade(medium));
        Assert.True(CoverPuffs.Shade(heavy) < 1f && CoverPuffs.Shade(rain) <= CoverPuffs.Shade(heavy) && CoverPuffs.Shade(storm) < CoverPuffs.Shade(rain));
        // More cover never takes a puff away, with or without a deck.
        for (float cover = 0f; cover < 6f; cover += 0.25f)
            Assert.True(CoverPuffs.Share(light with { Cover = cover + 0.25f }) >= CoverPuffs.Share(light with { Cover = cover }));
    }

    /// <summary>A painted dome under a kind's deck: a texel in the fog's own colour takes the fog's clouded colour. No
    /// texel gets brighter, and a kind with no fog key leaves every texel as painted.</summary>
    [Fact]
    public void APaintedSkyGreysWithItsFog()
    {
        var fogs = new[] { new Color(0.69f, 0.69f, 0.69f), new Color(0.75f, 0.83f, 0.91f), new Color(0.95f, 0.7f, 0.45f), new Color(0.04f, 0.06f, 0.13f) };
        foreach (var kind in new[] { Kind.Heavy, Kind.Rain, Kind.Storm })
        {
            var o = Of(kind);
            foreach (var fog in fogs)
            {
                Assert.Equal(o.Clouded(fog), o.CloudedSky(fog, fog));
                Assert.InRange(o.SkyDim(fog), 0.01f, 1f);
                for (int i = 0; i < 512; i++)
                {
                    var texel = new Color((i & 7) / 7f, ((i >> 3) & 7) / 7f, ((i >> 6) & 7) / 7f);
                    var under = o.CloudedSky(texel, fog);
                    Assert.True(WeatherState.Overlay.Luminance(under) <= WeatherState.Overlay.Luminance(texel) + 1e-5f);
                    Assert.True(MathF.Max(under.R, MathF.Max(under.G, under.B)) <= MathF.Max(texel.R, MathF.Max(texel.G, texel.B)) + 1e-5f);
                }
            }
        }
        foreach (var kind in new[] { Kind.Clear, Kind.Light, Kind.Medium })
        {
            Assert.Equal((0f, 1f), (Of(kind).FogGrey, Of(kind).SkyDim(fogs[0])));
            Assert.Equal(fogs[2], Of(kind).CloudedSky(fogs[2], fogs[0]));
        }
        Assert.Equal(fogs[2], WeatherState.Overlay.Identity.CloudedSky(fogs[2], fogs[0]));
    }

    private static WeatherState.Overlay Of(Kind kind) =>
        WeatherState.Overlay.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "weather_kinds.json")))[kind];

    private static WeatherState Sky(string biome, string state, Kind kind)
    {
        var sky = WeatherState.Load(BiomeSky.Weather(biome, state))!;
        sky.ApplyOverlay(kind, Of(kind), null);
        return sky;
    }

    // The plains day sky with a mission's rain authored into it.
    private static WeatherState Rainy()
    {
        string path = BiomeSky.WeatherFile("plains", "day");
        string text = File.ReadAllText(path).Replace("\"WIND\",", "\"TYPE\", \"RAIN\", \"PARTICLES\", 100, \"WIND\",", StringComparison.Ordinal);
        return WeatherState.Load(new ZrdrSet(path, new[] { Zrdr.Parse("weather.zrd", text) }))!;
    }
}
