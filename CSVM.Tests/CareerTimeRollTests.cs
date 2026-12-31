using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Spec;
using Xunit;

namespace CSVM.Tests;

/// <summary>A contract over a generated world rolls its time on a fixed draw, then a sky of that time on another. The board,
/// the fee and the flown sky all read that one roll. A rolled night pays the weather's share and adds its skull. Contracts
/// over the original chapters keep every modifier they had.</summary>
public class CareerTimeRollTests
{
    private const int Seeds = 4000;

    // Every modifier of the fingerprint's chapter contracts, hashed from the code before the time roll was added.
    private const string ChapterModifiers = "97BE1BB6AF0E1A4E4EE35219EBA69D7A40239F4E57177451EEC6F7C69AC0C28E";

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    private static readonly CareerWeather Committed = CareerWeather.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_weather.json"));

    [Fact]
    public void ChapterContracts_KeepEveryModifier()
    {
        var text = new StringBuilder();
        foreach (string chapter in CareerPorts.All.Where(p => p.Biome == null).Select(p => p.World).Distinct().OrderBy(w => w, StringComparer.Ordinal))
        {
            foreach (var job in Enum.GetValues<JobType>())
            {
                for (ulong seed = 1; seed <= 60; seed++)
                {
                    var c = new Contract(1, job, EmployerKind.Broker, 3, 2000, 1, 5, seed * 7919UL, chapter, DoubleCross: seed % 5 == 0);
                    var m = ContractModifiers.Roll(c, Committed, Tunes);
                    Assert.Null(m.Sky);
                    text.Append(chapter).Append(job).Append(seed).Append(m.Weather?.Mission).Append(m.Night).Append(m.Ambush).Append(m.DoubleCross)
                        .Append(string.Join(",", m.Bonuses.Select(b => $"{b.Kind}/{b.Pay}/{b.Seconds}/{b.Weapon}")))
                        .Append((m with { Overlay = null }).Fee(c.Fee, Tunes)).Append(m.Threat(c.Threat, CareerTunes.RevealAll, Tunes)).Append('\n');
                }
            }
        }

        Assert.Equal(ChapterModifiers, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()))));
    }

    [Fact]
    public void LaPushAndManhattan_StayNight_AtTheirFeeAndThreat()
    {
        foreach (string world in new[] { "C1B", "C5" })
        {
            Assert.All(Contracts(world, null).Take(400), c =>
            {
                var m = ContractModifiers.Roll(c, Committed, Tunes);
                Assert.True(m.Night);
                Assert.False(m.RolledNight);
                // The weather kind laid over the night pays its own share, apart from the night's.
                Assert.Equal(m.Weather == null ? c.Fee : c.Fee + 300, (m with { Overlay = null }).Fee(c.Fee, Tunes));
            });
            Assert.Contains(Contracts(world, null).Take(400), c => ContractModifiers.Roll(c, Committed, Tunes) is { Weather: null } m
                && m.Fee(c.Fee, Tunes) == c.Fee && m.Threat(c.Threat, 0, Tunes) == c.Threat);
        }
    }

    [Fact]
    public void TheTime_RollsAtTheTunesOdds_AndAGeneratedWorldRollsNoChapterWeather()
    {
        Assert.NotEmpty(Committed.Variants(BiomeProfile.Named("appalachia")!.Chapter));
        var rolls = Contracts(BiomeProfile.Named("appalachia")!.Chapter, "appalachia").Select(c => ContractModifiers.Roll(c, Committed, Tunes)).ToList();
        foreach (var (time, chance) in Tunes.Contracts.TimeChances)
        {
            Assert.InRange(rolls.Count(m => m.Time == time) / (double)Seeds, chance - 0.03, chance + 0.03);
        }

        Assert.All(rolls, m => Assert.True(m.Weather == null && !m.Night));
        Assert.Equal(1.0, Tunes.Contracts.TimeChances.Sum(t => t.Chance), 9);
    }

    [Fact]
    public void ARolledNight_PaysTheWeathersShare_AndAddsASkull()
    {
        var contracts = Contracts(BiomeProfile.Named("appalachia")!.Chapter, "appalachia").Take(200).ToList();
        var night = contracts.Select(c => (c, m: ContractModifiers.Roll(c, Committed, Tunes))).First(x => x.m.RolledNight && x.m.OverlayShare(Tunes) == 0);
        var dusk = contracts.Select(c => (c, m: ContractModifiers.Roll(c, Committed, Tunes))).First(x => x.m.Time == BiomeProfile.SkyTime.Dusk);
        Assert.Equal((2300, 4), (night.m.Fee(2000, Tunes), night.m.Threat(3, 0, Tunes)));
        Assert.Equal((2000, 3), (dusk.m.Fee(2000, Tunes), dusk.m.Threat(3, 0, Tunes)));

        // The debrief pays the share when the result carries the night flown.
        var flown = Gang().CompleteSortie(new SortieResult { PrimaryMet = true, NightFlown = true });
        var day = Gang();
        var plain = day.CompleteSortie(new SortieResult { PrimaryMet = true });
        Assert.Equal(plain.Fee + (int)Math.Round(plain.Fee * Tunes.Contracts.WeatherFeeShare, MidpointRounding.AwayFromZero), flown.Fee);
    }

    [Fact]
    public void ASecondSkyInATime_MovesNoContractsTime()
    {
        var four = Sky(("noon", BiomeProfile.SkyTime.Day), ("first", BiomeProfile.SkyTime.Dawn), ("red", BiomeProfile.SkyTime.Dusk), ("moon", BiomeProfile.SkyTime.Night));
        var five = four with { States = four.States.Append(new BiomeProfile.SkyState { Name = "storm", Time = BiomeProfile.SkyTime.Dusk }).ToList() };
        var before = Enumerable.Range(1, 1000).Select(s => ContractModifiers.SkyOf((ulong)s, four, Tunes)!).ToList();
        var after = Enumerable.Range(1, 1000).Select(s => ContractModifiers.SkyOf((ulong)s, five, Tunes)!).ToList();

        Assert.Equal(before.Select(s => s.Time), after.Select(s => s.Time));
        Assert.Contains(after, s => s.Name == "storm");
        Assert.Contains(after, s => s.Name == "red");
        Assert.All(before.Zip(after).Where(p => p.First.Time != BiomeProfile.SkyTime.Dusk), p => Assert.Equal(p.First.Name, p.Second.Name));
    }

    [Fact]
    public void ABiomeWithoutTheRolledTime_FliesShowsAndPaysItsDay()
    {
        var dayAndDusk = Sky(("noon", BiomeProfile.SkyTime.Day), ("red", BiomeProfile.SkyTime.Dusk));
        var rolls = Enumerable.Range(1, 400).Select(s => new ContractModifiers(null, false, false, Array.Empty<BonusObjective>(), Sky: ContractModifiers.SkyOf((ulong)s, dayAndDusk, Tunes))).ToList();
        Assert.Equal(new[] { BiomeProfile.SkyTime.Day, BiomeProfile.SkyTime.Dusk }, rolls.Select(m => m.Time!.Value).Distinct().OrderBy(t => t));
        Assert.All(rolls, m => Assert.Equal((2000, 3), (m.Fee(2000, Tunes), m.Threat(3, 0, Tunes))));

        // A biome with no sky of its own shows no time and flies its chapter's weather.
        foreach (string bare in BiomeProfile.Known.Where(b => BiomeProfile.Named(b)!.Sky.States.Count == 0))
        {
            Assert.All(Contracts(BiomeProfile.Named(bare)!.Chapter, bare).Take(200), c => Assert.Null(ContractModifiers.Roll(c, Committed, Tunes).Sky));
        }
    }

    [Fact]
    public void TheBoardsSky_IsTheSkyFlown_ByTheSoloPlayerAndACoopGuest()
    {
        var cli = SessionSpec.Parse(Array.Empty<string>());
        var build = new CustomPlaneDef { Name = "Guest Plane", Airframe = 5, Engine = 1 };
        var times = new HashSet<BiomeProfile.SkyTime?>();
        foreach (var contract in Contracts(BiomeProfile.Named("appalachia")!.Chapter, "appalachia").Take(200))
        {
            var board = ContractModifiers.Roll(contract, Committed, Tunes).Sky;
            var sortie = CareerSorties.SortieOf(contract, 1) with
            {
                Seats = new[] { new CareerSeatSpec(0, build, new int[9], 0, null), new CareerSeatSpec(1, build, new int[9], 0, null, Guest: 1) },
            };
            var solo = SessionSpec.FromCareer(cli, CareerSorties.ChapterOf(contract), sortie, new[] { "player_bhawk" });
            var word = CareerCoop.Read(CareerCoop.Write(new CareerCoopWord(CareerSorties.ChapterOf(contract), null, sortie)))!;
            var guest = CareerCoop.GuestSpec(cli, word, 1)!;
            Assert.Equal(board, solo.World.SkyState);
            Assert.Equal(board, guest.World.SkyState);
            times.Add(solo.World.SkyTime);
        }

        Assert.Equal(4, times.Count);

        // A unique contract flies the default day, a scenario's whose file is gone among them.
        var unique = Contracts(BiomeProfile.Named("appalachia")!.Chapter, "appalachia").Select(c => c with { Scenario = "made-up" }).Take(50);
        Assert.All(unique, c => Assert.Equal(BiomeProfile.SkyTime.Day, SessionSpec.FromCareer(cli, c.Chapter, CareerSorties.SortieOf(c, 0), new[] { "player_bhawk" }).World.SkyTime));
    }

    [Fact]
    public void AnAirRace_RollsTheContractsTime_AndPaysNothingForIt()
    {
        var races = Contracts(BiomeProfile.Named("appalachia")!.Chapter, "appalachia", JobType.AirRace).ToList();
        var rolls = races.Select(c => (c, m: ContractModifiers.Roll(c, Committed, Tunes))).ToList();
        foreach (var (time, chance) in Tunes.Contracts.TimeChances)
        {
            Assert.InRange(rolls.Count(r => r.m.Time == time) / (double)Seeds, chance - 0.03, chance + 0.03);
        }

        // The one roll contracts use, so a sky added to a time moves no race's time either.
        Assert.All(rolls, r => Assert.Equal(ContractModifiers.SkyOf(r.c, Tunes), r.m.Sky));
        Assert.All(rolls, r => Assert.Equal((r.c.Fee, r.c.Threat, false), (r.m.Fee(r.c.Fee, Tunes), r.m.Threat(r.c.Threat, CareerTunes.RevealAll, Tunes), r.m.RolledNight)));
        Assert.All(rolls, r => Assert.True(r.m.Weather == null && !r.m.Ambush && r.m.Bonuses.Count == 0));
    }

    [Fact]
    public void TheBoardsSky_IsTheSkyARaceFlies_ByTheSoloPlayerAndACoopGuest()
    {
        var cli = SessionSpec.Parse(Array.Empty<string>());
        var build = new CustomPlaneDef { Name = "Guest Plane", Airframe = 5, Engine = 1 };
        var times = new HashSet<BiomeProfile.SkyTime?>();
        using var courses = GeneratedRaceCourses.With(new[] { ("appalachia-1", "Ridge_Run") });
        foreach (var race in Contracts(BiomeProfile.Named("appalachia")!.Chapter, "appalachia", JobType.AirRace).Take(200))
        {
            var board = ContractModifiers.Roll(race, Committed, Tunes).Sky;
            var wing = CareerSorties.SortieOf(race, 1) with
            {
                Seats = new[] { new CareerSeatSpec(0, build, new int[9], 0, null), new CareerSeatSpec(1, build, new int[9], 0, null, Guest: 1) },
            };
            var solo = CareerSorties.RaceSpec(cli, race, "player_bhawk", null, null, Tunes, wing.Seats).WithCareerRace(true, wing.Sky);
            var word = CareerCoop.Read(CareerCoop.Write(new CareerCoopWord(CareerSorties.ChapterOf(race), null, wing)))!;
            var guest = CareerCoop.GuestSpec(cli, word, 1)!;
            Assert.Equal(board, solo.World.SkyState);
            Assert.Equal(board, guest.World.SkyState);
            times.Add(solo.World.SkyTime);
        }

        Assert.Equal(4, times.Count);

        // A race outside the career rolls nothing and flies by day.
        Assert.Equal(BiomeProfile.SkyTime.Day, SessionSpec.Parse(new[] { "--stunt", "--stage=generated:appalachia,1" }).World.SkyTime);
    }

    private static IEnumerable<Contract> Contracts(string chapter, string? biome, JobType job = JobType.Patrol) =>
        Enumerable.Range(1, Seeds).Select(s => new Contract(1, job, EmployerKind.Broker, 3, 2000, 1, 5, (ulong)s, chapter,
            Generated: biome == null ? null : new GeneratedStage(biome, 1, false)));

    private static BiomeProfile.SkyTune Sky(params (string Name, BiomeProfile.SkyTime Time)[] states) =>
        new() { States = states.Select(s => new BiomeProfile.SkyState { Name = s.Name, Time = s.Time }).ToList(), Weather = new Dictionary<string, int>(), DustColour = null };

    // A two-plane gang on its first offer, accepted.
    private static CareerState Gang()
    {
        var state = CareerState.New("Night Gang", 7, new[] { 0, 1 }.Select(i => new CustomPlaneDef { Name = "Plane " + i, Airframe = 5, Engine = 1 }), Tunes);
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        return state;
    }
}
