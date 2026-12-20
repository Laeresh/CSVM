using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>A contract over a generated biome rolls a weather kind on the profile's weights. The roll is a draw of its own,
/// so every modifier rolled before it stays what it was.</summary>
public class CareerWeatherRollTests
{
    // Every modifier but the weather of the biome contracts below, hashed from the code before the weather roll was added.
    private const string BiomeModifiers = "D83BBAC6D58D73468218618D3397FCA981E7A5A8FA9102332E5DE3282BFBFF07";

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    private static readonly CareerWeather Committed = CareerWeather.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_weather.json"));

    [Fact]
    public void BiomeContracts_KeepEveryOtherModifier()
    {
        var text = new StringBuilder();
        foreach (string biome in BiomeProfile.Known.OrderBy(b => b, StringComparer.Ordinal))
        {
            foreach (var job in new[] { JobType.Patrol, JobType.Strike, JobType.Escort, JobType.AirRace, JobType.Duel })
            {
                for (ulong seed = 1; seed <= 300; seed++)
                {
                    var c = new Contract(1, job, EmployerKind.Broker, 3, 2000, 1, 5, seed * 7919UL, BiomeProfile.Named(biome)!.Chapter,
                        DoubleCross: seed % 5 == 0, Generated: new GeneratedStage(biome, 1, false));
                    var m = ContractModifiers.Roll(c, Committed, Tunes);
                    text.Append(biome).Append(job).Append(seed).Append(m.Sky?.Name).Append(m.Time).Append(m.Weather?.Mission).Append(m.Night)
                        .Append(m.Ambush).Append(m.DoubleCross).Append(m.Unpaid)
                        .Append(string.Join(",", m.Bonuses.Select(b => $"{b.Kind}/{b.Pay}/{b.Seconds}/{b.Weapon}")))
                        .Append((m with { Overlay = null }).Fee(c.Fee, Tunes)).Append(m.Threat(c.Threat, CareerTunes.RevealAll, Tunes)).Append('\n');
                }
            }
        }

        Assert.Equal(BiomeModifiers, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()))));
    }

    [Fact]
    public void TheKind_RollsAtTheProfilesWeights_AndNeverAKindTheBiomeLacks()
    {
        const int seeds = 6000;
        var biomes = BiomeProfile.Known.Where(b => BiomeProfile.Named(b)!.Sky.States.Count > 0).ToList();
        Assert.NotEmpty(biomes);
        foreach (string biome in biomes)
        {
            var sky = BiomeProfile.Named(biome)!.Sky;
            double total = sky.Weather.Values.Sum();
            var rolls = Enumerable.Range(1, seeds).Select(s => ContractModifiers.OverlayOf((ulong)s, sky)).ToList();
            Assert.All(rolls, k => Assert.Contains(k, sky.Kinds));
            foreach (var (name, weight) in sky.Weather)
            {
                var kind = BiomeProfile.KindNamed(name)!.Value;
                Assert.InRange(rolls.Count(k => k == kind) / (double)seeds, (weight / total) - 0.02, (weight / total) + 0.02);
            }
        }
    }

    [Fact]
    public void TheContractsKind_IsTheKindFlown_ByTheSoloPlayerAndACoopGuest_InASortieAndARace()
    {
        var cli = SessionSpec.Parse(Array.Empty<string>());
        var build = new CustomPlaneDef { Name = "Guest Plane", Airframe = 5, Engine = 1 };
        var seats = new[] { new CareerSeatSpec(0, build, new int[9], 0, null), new CareerSeatSpec(1, build, new int[9], 0, null, Guest: 1) };
        var kinds = new HashSet<BiomeProfile.WeatherKind>();
        using var courses = GeneratedRaceCourses.With(new[] { ("islands-1", "Ridge_Run") });
        foreach (var job in new[] { JobType.Patrol, JobType.AirRace })
        {
            foreach (var contract in Contracts("islands", job).Take(150))
            {
                var rolled = ContractModifiers.Roll(contract, Committed, Tunes).Overlay;
                Assert.NotNull(rolled);
                var sortie = CareerSorties.SortieOf(contract, 1) with { Seats = seats };
                var solo = job == JobType.AirRace
                    ? CareerSorties.RaceSpec(cli, contract, "player_bhawk", null, null, Tunes, sortie.Seats).WithCareerRace(true, sortie.Sky, sortie.Weather)
                    : SessionSpec.FromCareer(cli, CareerSorties.ChapterOf(contract), sortie, new[] { "player_bhawk" });
                var word = CareerCoop.Read(CareerCoop.Write(new CareerCoopWord(CareerSorties.ChapterOf(contract), null, sortie)))!;
                var guest = CareerCoop.GuestSpec(cli, word, 1)!;
                Assert.Equal(rolled, solo.World.Weather);
                Assert.Equal(rolled, guest.World.Weather);
                kinds.Add(rolled!.Value);
            }
        }

        Assert.Equal(BiomeProfile.Named("islands")!.Sky.Kinds.OrderBy(k => k), kinds.OrderBy(k => k));
    }

    [Fact]
    public void TheFlag_BeatsTheRoll_AndAChapterOrUniqueContractRollsNoKind()
    {
        var stormy = SessionSpec.Parse(new[] { "--weather=storm" });
        var contract = Contracts("islands", JobType.Patrol).First(c => ContractModifiers.OverlayOf(c) != BiomeProfile.WeatherKind.Storm);
        Assert.Equal(BiomeProfile.WeatherKind.Storm,
            SessionSpec.FromCareer(stormy, CareerSorties.ChapterOf(contract), CareerSorties.SortieOf(contract, 0), new[] { "player_bhawk" }).World.Weather);

        string chapter = BiomeProfile.Named("islands")!.Chapter;
        Assert.All(Contracts("islands", JobType.Patrol).Take(200), c => Assert.Null(ContractModifiers.Roll(c with { Generated = null }, Committed, Tunes).Overlay));
        Assert.All(Contracts("islands", JobType.Patrol).Take(50), c => Assert.Null(ContractModifiers.Roll(c with { Scenario = "made-up" }, Committed, Tunes).Overlay));
        Assert.All(Contracts("islands", JobType.Duel).Take(50), c => Assert.Null(ContractModifiers.Roll(c with { Event = EventSortieKind.PilotDuel }, Committed, Tunes).Overlay));
        Assert.Equal(BiomeProfile.WeatherKind.Authored,
            SessionSpec.FromCareer(SessionSpec.Parse(Array.Empty<string>()), chapter, CareerSorties.SortieOf(contract with { Generated = null }, 0), new[] { "player_bhawk" }).World.Weather);
    }

    [Fact]
    public void TheBoardNamesTheKind_TheSortieFlies()
    {
        var contract = Contracts("islands", JobType.Patrol).First(c => ContractModifiers.OverlayOf(c) == BiomeProfile.WeatherKind.Storm);
        var state = CareerState.New("Weather Gang", 7, new[] { new CustomPlaneDef { Name = "Plane", Airframe = 5, Engine = 1 } }, Tunes);
        Assert.Contains("; storm", CareerContractsContent.BoardTerms(state, contract, Committed), StringComparison.Ordinal);
        Assert.Equal(BiomeProfile.WeatherKind.Storm,
            SessionSpec.FromCareer(SessionSpec.Parse(Array.Empty<string>()), CareerSorties.ChapterOf(contract), CareerSorties.SortieOf(contract, 0), new[] { "player_bhawk" }).World.Weather);

        string Labels(BiomeProfile.WeatherKind? kind) =>
            string.Join("|", CareerContractsContent.WeatherLabels(new ContractModifiers(null, false, false, Array.Empty<BonusObjective>(), Overlay: kind)));
        Assert.Equal(
            new[] { "clear", string.Empty, "cloudy", "overcast", "rain", "storm", "sandstorm", string.Empty, string.Empty },
            new BiomeProfile.WeatherKind?[]
            {
                BiomeProfile.WeatherKind.Clear, BiomeProfile.WeatherKind.Light, BiomeProfile.WeatherKind.Medium, BiomeProfile.WeatherKind.Heavy,
                BiomeProfile.WeatherKind.Rain, BiomeProfile.WeatherKind.Storm, BiomeProfile.WeatherKind.Sandstorm, BiomeProfile.WeatherKind.Authored, null,
            }.Select(Labels));
    }

    [Theory]
    [InlineData(BiomeProfile.WeatherKind.Rain, false, false, false, 2100)]
    [InlineData(BiomeProfile.WeatherKind.Storm, false, false, false, 2200)]
    [InlineData(BiomeProfile.WeatherKind.Sandstorm, false, false, false, 2200)]
    [InlineData(BiomeProfile.WeatherKind.Heavy, false, false, false, 2000)]
    [InlineData(BiomeProfile.WeatherKind.Clear, false, false, false, 2000)]
    [InlineData(BiomeProfile.WeatherKind.Storm, true, false, false, 2500)]
    [InlineData(BiomeProfile.WeatherKind.Storm, false, true, false, 2000)]
    [InlineData(BiomeProfile.WeatherKind.Storm, true, true, false, 2300)]
    [InlineData(BiomeProfile.WeatherKind.Storm, false, false, true, 2000)]
    public void ABadWeather_PaysItsShare_OnTopOfTheNights_NoSkull(BiomeProfile.WeatherKind kind, bool night, bool overridden, bool unpaid, int fee)
    {
        var m = new ContractModifiers(null, false, false, Array.Empty<BonusObjective>(),
            Sky: night ? new BiomeProfile.SkyState { Name = "moon", Time = BiomeProfile.SkyTime.Night } : null, Unpaid: unpaid, Overlay: kind, OverlayOverridden: overridden);
        Assert.Equal(fee, m.Fee(2000, Tunes));
        Assert.Equal(night && !unpaid ? 4 : 3, m.Threat(3, 0, Tunes));
    }

    [Fact]
    public void AnAirRacesKind_PaysNothing()
    {
        var race = Contracts("islands", JobType.AirRace).Select(c => (c, m: ContractModifiers.Roll(c, Committed, Tunes))).First(r => r.m.Overlay == BiomeProfile.WeatherKind.Storm);
        Assert.True(race.m.Unpaid);
        Assert.Equal(race.c.Fee, race.m.Fee(race.c.Fee, Tunes));
    }

    [Fact]
    public void ASortieFlyingTheRolledStorm_IsPaidTheBoardsFee()
    {
        var storm = Contracts("islands", JobType.Patrol).Select(c => (c, m: ContractModifiers.Roll(c, Committed, Tunes)))
            .First(r => r.m.Overlay == BiomeProfile.WeatherKind.Storm && !r.m.RolledNight && r.m.Bonuses.Count == 0);
        int Paid(bool flown)
        {
            var state = CareerState.New("Weather Gang", 7, new[] { new CustomPlaneDef { Name = "Plane", Airframe = 5, Engine = 1 } }, Tunes);
            state.Jobs.ActiveContract = storm.c;
            return state.CompleteSortie(new SortieResult { PrimaryMet = true, OverlayFlown = flown }).Fee;
        }

        Assert.Equal(storm.m.Fee(storm.c.Fee, Tunes), Paid(true));
        Assert.Equal(storm.c.Fee, Paid(false));
    }

    private static IEnumerable<Contract> Contracts(string biome, JobType job) =>
        Enumerable.Range(1, 4000).Select(s => new Contract(1, job, EmployerKind.Broker, 3, 2000, 1, 5, (ulong)s, BiomeProfile.Named(biome)!.Chapter,
            Generated: new GeneratedStage(biome, 1, false)));
}
