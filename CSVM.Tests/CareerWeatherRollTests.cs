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

    private static readonly string[] ChapterWorlds = CareerPorts.All.Where(p => p.Biome == null).Select(p => p.World).Distinct().Order(StringComparer.Ordinal).ToArray();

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
    public void TheFlag_BeatsTheRoll_AndAUniqueContractOrDuelRollsNoKind()
    {
        var stormy = SessionSpec.Parse(new[] { "--weather=storm" });
        var contract = Contracts("islands", JobType.Patrol).First(c => ContractModifiers.OverlayOf(c) != BiomeProfile.WeatherKind.Storm);
        Assert.Equal(BiomeProfile.WeatherKind.Storm,
            SessionSpec.FromCareer(stormy, CareerSorties.ChapterOf(contract), CareerSorties.SortieOf(contract, 0), new[] { "player_bhawk" }).World.Weather);

        Assert.All(Contracts("islands", JobType.Patrol).Take(50), c => Assert.Null(ContractModifiers.Roll(c with { Scenario = "made-up" }, Committed, Tunes).Overlay));
        Assert.All(Contracts("islands", JobType.Duel).Take(50), c => Assert.Null(ContractModifiers.Roll(c with { Event = EventSortieKind.PilotDuel }, Committed, Tunes).Overlay));
        Assert.All(Chapter("C1", JobType.Duel).Take(50), c => Assert.Null(ContractModifiers.Roll(c with { Event = EventSortieKind.Mutiny }, Committed, Tunes).Overlay));
    }

    /// <summary>Every world of the committed table weighs the chapter kinds at islands' weights, as authored in light's place.
    /// The worlds whose own weather rains or snows (C1C, C2B, C4) are wet in every sky, and no other sky is.</summary>
    [Fact]
    public void TheChapterWeights_AreIslandsWithAsAuthored_AndOnlyTheWetWorldsSkiesAreMarked()
    {
        var expected = new Dictionary<string, int> { ["clear"] = 35, ["authored"] = 20, ["medium"] = 15, ["heavy"] = 10, ["rain"] = 13, ["storm"] = 7 };
        Assert.All(ChapterWorlds, w => Assert.Equal(expected, Committed.Kinds(w)));
        Assert.All(ChapterWorlds.SelectMany(w => Committed.Kinds(w).Keys), k => Assert.Contains(BiomeProfile.KindNamed(k)!.Value, BiomeProfile.ChapterKinds));
        Assert.Equal(new[] { "C1C/M01 bright", "C2B/M04 bright", "C4/M01 fog", "C4/M05 rain, fog" },
            ChapterWorlds.SelectMany(w => Committed.Variants(w).Where(v => v.Wet).Select(v => $"{w}/{v.Mission} {v.Label}")));
        Assert.Equal(new[] { "C1C", "C2B", "C4" }, ChapterWorlds.Where(Committed.Wet));
    }

    /// <summary>A chapter job rolls a kind on its world's weights over the mission sky it rolled, and none over a wet sky.
    /// Every kind the weights list rolls.</summary>
    [Fact]
    public void AChapterJob_RollsItsKind_OverItsMissionSky_AndNoneOverAWetOne()
    {
        foreach (string world in ChapterWorlds)
        {
            var kinds = new Dictionary<BiomeProfile.WeatherKind, int>();
            var rolls = Chapter(world, JobType.Patrol).Take(6000).Select(c => ContractModifiers.Roll(c, Committed, Tunes)).ToList();
            foreach (var m in rolls)
            {
                if (m.Weather is { } sky ? sky.Wet : Committed.Wet(world))
                {
                    Assert.Null(m.Overlay);
                    continue;
                }

                var kind = m.Overlay!.Value;
                kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
            }

            if (Committed.Wet(world))
            {
                Assert.Empty(kinds);
                continue;
            }

            var weights = Committed.Kinds(world);
            double total = weights.Values.Sum(), dry = kinds.Values.Sum();
            Assert.Equal(weights.Keys.Select(k => BiomeProfile.KindNamed(k)!.Value).Order(), kinds.Keys.Order());
            Assert.All(weights, w => Assert.InRange(kinds[BiomeProfile.KindNamed(w.Key)!.Value] / dry, (w.Value / total) - 0.02, (w.Value / total) + 0.02));
        }

        Assert.All(Chapter("C4", JobType.Patrol).Take(2000).Select(c => ContractModifiers.Roll(c, Committed, Tunes)), m => Assert.Null(m.Overlay));
    }

    /// <summary>The solo player, a co-op guest and the board read one kind off a chapter job's seed, in a sortie and a race.
    /// The board names it beside the mission sky, and the fee pays its share.</summary>
    [Fact]
    public void AChapterJobsKind_IsFlownByTheSoloPlayerAndACoopGuest_AndNamedAndPaidOnTheBoard()
    {
        var cli = SessionSpec.Parse(Array.Empty<string>());
        var build = new CustomPlaneDef { Name = "Guest Plane", Airframe = 5, Engine = 1 };
        var seats = new[] { new CareerSeatSpec(0, build, new int[9], 0, null), new CareerSeatSpec(1, build, new int[9], 0, null, Guest: 1) };
        var flown = new HashSet<BiomeProfile.WeatherKind>();
        foreach (var (world, job) in new[] { ("C4", JobType.Patrol), ("C2", JobType.Patrol), ("C1B", JobType.Strike), ("C1", JobType.AirRace) })
        {
            foreach (var contract in Chapter(world, job).Take(150))
            {
                var m = ContractModifiers.Roll(contract, Committed, Tunes);
                var sortie = CareerSorties.SortieOf(contract, 1) with { Seats = seats };
                var solo = job == JobType.AirRace
                    ? CareerSorties.RaceSpec(cli, contract, "player_bhawk", null, null, Tunes, sortie.Seats).WithCareerRace(true, sortie.Sky, sortie.Weather)
                    : SessionSpec.FromCareer(cli, world, sortie, new[] { "player_bhawk" });
                var word = CareerCoop.Read(CareerCoop.Write(new CareerCoopWord(world, null, sortie)))!;
                var guest = CareerCoop.GuestSpec(cli, word, 1)!;
                var kind = m.Overlay ?? BiomeProfile.WeatherKind.Authored;
                Assert.Equal(kind, solo.World.Weather);
                Assert.Equal(kind, guest.World.Weather);
                Assert.Equal(job == JobType.AirRace ? 0.0 : kind switch { BiomeProfile.WeatherKind.Rain => 0.05, BiomeProfile.WeatherKind.Storm => 0.10, _ => 0.0 },
                    m.OverlayShare(Tunes), 6);
                flown.Add(kind);
            }
        }

        Assert.Equal(BiomeProfile.ChapterKinds.Order(), flown.Order());
        var storm = Chapter("C1", JobType.Patrol).First(c => ContractModifiers.Roll(c, Committed, Tunes) is { Overlay: BiomeProfile.WeatherKind.Storm, Weather: not null });
        var state = CareerState.New("Weather Gang", 7, new[] { new CustomPlaneDef { Name = "Plane", Airframe = 5, Engine = 1 } }, Tunes);
        string terms = CareerContractsContent.BoardTerms(state, storm, Committed);
        var rolled = ContractModifiers.Roll(storm, Committed, Tunes);
        Assert.Contains($"; {rolled.Weather!.Value.Label}; storm", terms, StringComparison.Ordinal);
        Assert.Equal(storm.Fee + (int)Math.Round(storm.Fee * (Tunes.WeatherFeeShare + Tunes.StormFeeShare), MidpointRounding.AwayFromZero), rolled.Fee(storm.Fee, Tunes));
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

        // A world's own label that says the kind is not doubled, and only a bad weather is a known threat.
        ContractModifiers Over(string? label, BiomeProfile.WeatherKind? kind) =>
            new(label == null ? null : new WeatherVariant("M02", label), false, false, Array.Empty<BonusObjective>(), Overlay: kind);
        Assert.Equal(new[] { "clear, bright" }, CareerContractsContent.WeatherLabels(Over("clear, bright", BiomeProfile.WeatherKind.Clear)));
        Assert.Equal(new[] { "bright", "clear" }, CareerContractsContent.WeatherLabels(Over("bright", BiomeProfile.WeatherKind.Clear)));
        Assert.Equal(new[] { "storm" }, CareerContractsContent.WeatherThreats(Over("clear, bright", BiomeProfile.WeatherKind.Storm)));
        Assert.Equal(new[] { "sandstorm" }, CareerContractsContent.WeatherThreats(Over(null, BiomeProfile.WeatherKind.Sandstorm)));
        Assert.Equal(new[] { "rain, fog" }, CareerContractsContent.WeatherThreats(Over("rain, fog", null)));
        Assert.Empty(CareerContractsContent.WeatherThreats(Over("clear, bright", BiomeProfile.WeatherKind.Heavy)));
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
    public void ABoardScenariosOwnKind_IsNamedAndPaid_ItsNightIsNot()
    {
        var m = ContractModifiers.Authored(null) with
        {
            Sky = new BiomeProfile.SkyState { Name = "moon", Time = BiomeProfile.SkyTime.Night },
            Overlay = BiomeProfile.WeatherKind.Storm,
        };
        Assert.True(m.Unpaid);
        Assert.False(m.RolledNight);
        Assert.Equal(2200, m.Fee(2000, Tunes));
        Assert.Equal(2000, (m with { OverlayOverridden = true }).Fee(2000, Tunes));
        Assert.Null(ContractModifiers.Authored(null).Overlay);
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

    private static IEnumerable<Contract> Chapter(string world, JobType job) =>
        Enumerable.Range(1, 6000).Select(s => new Contract(1, job, EmployerKind.Broker, 3, 2000, 1, 5, (ulong)s * 7919UL, world));

    private static IEnumerable<Contract> Contracts(string biome, JobType job) =>
        Enumerable.Range(1, 4000).Select(s => new Contract(1, job, EmployerKind.Broker, 3, 2000, 1, 5, (ulong)s, BiomeProfile.Named(biome)!.Chapter,
            Generated: new GeneratedStage(biome, 1, false)));
}
