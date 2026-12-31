using System;
using System.IO;
using System.Linq;
using CSVM.Effects;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Session.World;
using CSVM.Spec;
using Xunit;
using Kind = CSVM.Mech3.Generated.BiomeProfile.WeatherKind;

namespace CSVM.Tests;

/// <summary>A career rain, storm or sandstorm cuts every AI notice range to its tune while the watcher or the target is below
/// the weather's ceiling. The cut multiplies with night's. Cloud covers, no weather and every launch outside the career cut nothing.</summary>
[Trait("Tier", "Quick")]
public class WeatherSightTests
{
    /// <summary>The four cases about a 2500 m ceiling: either below cuts, both above keep the range exactly.</summary>
    [Fact]
    public void EitherInsideCuts_BothAboveKeepTheRange()
    {
        Assert.Equal(1600f, WeatherSight.Cut(2000f, 500f, 800f, 0.8f, 2500f));
        Assert.Equal(1600f, WeatherSight.Cut(2000f, 500f, 3000f, 0.8f, 2500f));
        Assert.Equal(1600f, WeatherSight.Cut(2000f, 3000f, 500f, 0.8f, 2500f));
        Assert.Equal(2000f, WeatherSight.Cut(2000f, 3000f, 2600f, 0.8f, 2500f));
        Assert.Equal(2000f, WeatherSight.Cut(2000f, 500f, 500f, 1f, 2500f));
        Assert.Equal(2000f, WeatherSight.Cut(2000f, 500f, 500f, 0.5f, null));
    }

    /// <summary>Night's share is in the range already. A rainy night sees the product of both, a night storm or sandstorm the 40 % floor.</summary>
    [Fact]
    public void ANightsWeather_SeesTheProduct_ButNoLessThanTheFloor()
    {
        foreach (var (biome, sky, kind, share) in new[]
        {
            ("islands", "night", Kind.Rain, 0.48f), ("islands", "night", Kind.Storm, 0.4f), ("plains", "night", Kind.Sandstorm, 0.4f),
            ("islands", "night", Kind.Heavy, 0.6f), ("plains", "day", Kind.Sandstorm, 0.5f),
        })
        {
            var spec = Career(biome, $"--weather={BiomeProfile.NameOf(kind)}", $"--sky={sky}");
            Assert.Equal(10000f * share, WeatherSight.Cut(10000f * CareerDirector.SightOf(spec.World), 100f, 100f, CareerDirector.WeatherSightOf(spec.World), 2700f), 1e-2f);
        }

        // A chapter's night is its world's own, off the shipped weather table.
        foreach (var (chapter, share) in new[] { ("C5", 0.4f), ("C1B", 0.4f), ("C2", 0.6f) })
        {
            var spec = SessionSpec.FromCareer(SessionSpec.Parse(new[] { "--weather=storm" }), chapter,
                CareerSorties.SortieOf(new Contract(1, JobType.Patrol, EmployerKind.Broker, 3, 2000, 1, 5, 17UL, chapter), 1), new[] { "player_bhawk" });
            Assert.Equal(share, CareerDirector.SightOf(spec.World) * CareerDirector.WeatherSightOf(spec.World), 1e-6f);
        }
    }

    /// <summary>Rain, storm and sandstorm take their tunes in a career sortie, rolled or named with the flag; every other kind cuts nothing.</summary>
    [Fact]
    public void EachKindTakesItsTune_InTheCareer()
    {
        Assert.Equal((0.8f, 0.6f, 0.5f), (CareerTunes.Default.Sortie.RainSight, CareerTunes.Default.Sortie.StormSight, CareerTunes.Default.Sortie.SandstormSight));
        foreach (var (biome, kind, share) in new[]
        {
            ("appalachia", Kind.Rain, 0.8f), ("islands", Kind.Storm, 0.6f), ("plains", Kind.Sandstorm, 0.5f), ("desert", Kind.Sandstorm, 0.5f),
            ("appalachia", Kind.Clear, 1f), ("islands", Kind.Light, 1f), ("plains", Kind.Medium, 1f), ("desert", Kind.Heavy, 1f),
        })
        {
            var spec = Career(biome, $"--weather={BiomeProfile.NameOf(kind)}", $"--sky={BiomeProfile.Named(biome)!.Sky.States.First(s => s.Time == BiomeProfile.SkyTime.Day).Name}");
            Assert.Equal(kind, spec.World.Weather);
            Assert.Equal(share, CareerDirector.WeatherSightOf(spec.World));
        }

        var rolled = Enumerable.Range(1, 400).Select(s => Contract("islands", (ulong)s)).First(c => ContractModifiers.OverlayOf(c) == Kind.Storm
            && ContractModifiers.SkyOf(c, CareerTunes.Default)?.Time == BiomeProfile.SkyTime.Day);
        Assert.Equal(0.6f, CareerDirector.WeatherSightOf(SessionSpec.FromCareer(SessionSpec.Parse(Array.Empty<string>()), CareerSorties.ChapterOf(rolled), CareerSorties.SortieOf(rolled, 1), new[] { "player_bhawk" }).World));
    }

    /// <summary>Night's share applies in a career sortie but a race, so the weather's does too: a free flight, Instant Action and a race cut nothing.</summary>
    [Fact]
    public void OutsideTheCareer_NoKindCuts()
    {
        Assert.Equal(1f, CareerDirector.WeatherSightOf(SessionSpec.Parse(new[] { "--stage=generated:appalachia,1", "--weather=storm" }).World));
        Assert.Equal(1f, CareerDirector.WeatherSightOf(SessionSpec.Parse(new[] { "--stage=generated:plains,1", "--weather=sandstorm" }).World));
        Assert.Equal(1f, CareerDirector.WeatherSightOf(SessionSpec.Parse(new[] { "--chapter=C4", "--mission=IA1", "--weather=storm" }).World));
        Assert.Equal(1f, CareerDirector.WeatherSightOf(Career("islands", "--weather=storm").WithCareerRace(true).World));
    }

    /// <summary>The ceiling is the rain's top under rain and a storm, the dust layer's top under a sandstorm, and none under a cover.</summary>
    [Fact]
    public void TheCeilingFollowsTheKind()
    {
        var table = WeatherState.Overlay.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "weather_kinds.json")));
        foreach (var kind in new[] { Kind.Clear, Kind.Light, Kind.Medium, Kind.Heavy })
        {
            var cover = Sky("islands");
            cover.ApplyOverlay(kind, table[kind], null);
            Assert.Null(cover.WeatherCeiling);
        }

        Assert.Null(Sky("islands").WeatherCeiling);
        foreach (var kind in new[] { Kind.Rain, Kind.Storm })
        {
            var wet = Sky("islands");
            wet.ApplyOverlay(kind, table[kind], null);
            Assert.Equal(wet.RainCeiling, wet.WeatherCeiling);
            Assert.Equal(wet.CloudLayer!.Value.Top, wet.WeatherCeiling);
        }

        var before = Sky("plains");
        var dust = Sky("plains");
        dust.ApplyOverlay(Kind.Sandstorm, table[Kind.Sandstorm], null);
        Assert.Equal(before.ZoneNames.Max(z => before.Zone(z).FogHigh) * table[Kind.Sandstorm].FogAltitude, dust.WeatherCeiling!.Value, 1e-3f);
        Assert.True(dust.WeatherCeiling > 0f);
    }

    private static WeatherState Sky(string biome) => WeatherState.Load(BiomeSky.Weather(biome, "day"))!;

    private static Contract Contract(string biome, ulong seed) =>
        new(1, JobType.Patrol, EmployerKind.Broker, 3, 2000, 1, 5, seed, BiomeProfile.Named(biome)!.Chapter, Generated: new GeneratedStage(biome, 1, false));

    private static SessionSpec Career(string biome, params string[] cli)
    {
        var contract = Contract(biome, 17UL);
        return SessionSpec.FromCareer(SessionSpec.Parse(cli), CareerSorties.ChapterOf(contract), CareerSorties.SortieOf(contract, 1), new[] { "player_bhawk" });
    }
}
