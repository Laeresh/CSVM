using System;
using System.IO;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using CSVM.Spec;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>On a career night every pilot, turret and flak gun notices a target at <see cref="SortieTunes.NightSight"/> of its
/// range. Night is the flown sky's time over a generated world and the world's own night over a chapter. Every other launch keeps
/// the decoded ranges exactly.</summary>
public class CareerNightSightTests(ITestOutputHelper output)
{
    private static readonly CareerWeather Committed = CareerWeather.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_weather.json"));

    private static readonly SessionSpec Cli = SessionSpec.Parse(Array.Empty<string>());

    [Fact]
    public void AGeneratedWorld_SeesLessAtNightOnly()
    {
        foreach (var time in Enum.GetValues<BiomeProfile.SkyTime>())
        {
            var spec = Career(Appalachia().First(c => ContractModifiers.SkyOf(c, CareerTunes.Default)?.Time == time));
            Assert.Equal(time, spec.World.SkyTime);
            Assert.Equal(time == BiomeProfile.SkyTime.Night ? 0.6f : 1f, CareerDirector.SightOf(spec.World, Committed));
        }
    }

    [Fact]
    public void LaPushAndManhattan_SeeLess_AndADayWorldDoesNot()
    {
        Assert.Equal(0.6f, CareerDirector.SightOf(Career(Chapter("C5")).World, Committed));
        Assert.Equal(0.6f, CareerDirector.SightOf(Career(Chapter("C1B")).World, Committed));
        Assert.Equal(1f, CareerDirector.SightOf(Career(Chapter("C2")).World, Committed));

        // A scenario flown from the career sees as its world does; one over a generated map flies by day.
        Assert.Equal(0.6f, CareerDirector.SightOf(Career(Chapter("C5") with { Scenario = "made-up" }).World, Committed));
        Assert.Equal(1f, CareerDirector.SightOf(Career(Appalachia().First() with { Scenario = "made-up" }).World, Committed));
    }

    [Fact]
    public void TheCampaign_InstantAction_ARace_AndAFreeNightFlight_KeepTheirRanges()
    {
        Assert.Equal(1f, CareerDirector.SightOf(SessionSpec.Parse(new[] { "--chapter=C5", "--mission=M01" }).World, Committed));
        Assert.Equal(1f, CareerDirector.SightOf(SessionSpec.Parse(new[] { "--chapter=C5", "--ia=whatever.json" }).World, Committed));
        Assert.Equal(1f, CareerDirector.SightOf(SessionSpec.Parse(new[] { "--stage=generated:appalachia,1", "--sky=night" }).World, Committed));
        Assert.Equal(1f, CareerDirector.SightOf(Career(Chapter("C5")).WithCareerRace(true).World, Committed));
    }

    [Fact]
    public void ACoopGuest_SeesAsItsHostDoes()
    {
        var build = new CustomPlaneDef { Name = "Guest Plane", Airframe = 5, Engine = 1 };
        foreach (var contract in new[] { Chapter("C5"), Chapter("C2") }.Concat(Appalachia().Take(40)))
        {
            var sortie = CareerSorties.SortieOf(contract, 1) with
            {
                Seats = new[] { new CareerSeatSpec(0, build, new int[9], 0, null), new CareerSeatSpec(1, build, new int[9], 0, null, Guest: 1) },
            };
            var host = SessionSpec.FromCareer(Cli, CareerSorties.ChapterOf(contract), sortie, new[] { "player_bhawk" });
            var guest = CareerCoop.GuestSpec(Cli, CareerCoop.Read(CareerCoop.Write(CareerCoop.Of(host.World)!))!, 1)!;
            Assert.Equal(CareerDirector.SightOf(host.World, Committed), CareerDirector.SightOf(guest.World, Committed));
        }
    }

    [Fact]
    public void ThePilotsAttackRange_ScalesAlone_AndOneLeavesItExact()
    {
        var day = new AiModeMachine(new Random(0));
        InstantActionRuntime.ApplyActorVolumes(day);
        Assert.Equal((10000f, 10000f, 10000f), (day.ActivationRange, day.AttackRange, day.ReturnRange));

        var night = new AiModeMachine(new Random(0));
        InstantActionRuntime.ApplyActorVolumes(night, 0.6f);
        Assert.Equal((10000f, 6000f, 10000f), (night.ActivationRange, night.AttackRange, night.ReturnRange));
    }

    [ExtractedDataFact]
    public void EveryGunsDetectionRange_ScalesInTheSessionsCopy()
    {
        var decoded = TurretDefs.Load(TestZrdr.Root);
        var night = TurretDefs.Load(TestZrdr.Root);
        night.ScaleDetection(0.6f);
        var kept = TurretDefs.Load(TestZrdr.Root);
        kept.ScaleDetection(1f);
        Assert.Equal(decoded.All.Select(d => d.DetectionRange * 0.6f), night.All.Select(d => d.DetectionRange));
        Assert.Equal(decoded.All.Select(d => d.DetectionRange), kept.All.Select(d => d.DetectionRange));
        Assert.Contains(decoded.All, d => d.Title == "MSG_TUR_AAA" && d.DetectionRange > 0f);
    }

    /// <summary>The career's pilots fly Instant Action's 10000 m attack radius, so at night they notice at 6000 m. Every job's
    /// enemies, a raid's aside, wait within that of a point the gang must fly to: its start, waypoints, centre, targets, hulls or pickup.
    /// A recon's nets wake on their own distance (<see cref="SortieTunes.ReconNetWake"/>), which no sight scales.</summary>
    [Fact]
    public void EveryJobsEnemies_WaitWithinNightSight_OfTheGangsWay()
    {
        float sight = InstantActionRuntime.ActorVolumeRadiusM * CareerTunes.Default.Sortie.NightSight;
        var hulls = new ZeppelinSite[]
        {
            new(new Vector3(1e5f, 0f, 1e5f), 0f, "M2Pandora", SiteCatalogue.PandoraNode, "M02"),
            new(new Vector3(-1e5f, 0f, 1e5f), 0f, "IAZep", SiteCatalogue.ClientFallbackNode, CareerDirector.HostMission),
        };
        string chapter = BiomeProfile.Named("appalachia")!.Chapter;
        var tiles = SeamTiles.Parse(System.IO.File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", "appalachia.json")), BiomeProfile.Named("appalachia"));
        var sites = GeneratedSites.From(GeneratedWorld.Solve(tiles, 1)!, hulls: hulls);
        var worst = new System.Collections.Generic.List<string>();
        int flown = 0;
        foreach (var job in Enum.GetValues<JobType>().Where(j => j != JobType.AirRace && CareerSorties.CanFly(chapter, j)))
        {
            float far = 0f;
            foreach (var defence in job == JobType.Defence ? new[] { DefenceKind.Hunt, DefenceKind.Overland, DefenceKind.Ambush } : new[] { DefenceKind.Ambush })
            {
                for (ulong seed = 1; seed <= 12; seed++)
                {
                    var contract = new Contract(0, job, EmployerKind.Broker, 4, 0, 0, 0, seed * 7919UL, chapter, Generated: new GeneratedStage("appalachia", 1, false));
                    if (CareerSorties.Generate(chapter, contract, sites, 1, defence: defence) is not { } m)
                    {
                        continue;
                    }

                    flown++;
                    var way = m.Waypoints.Prepend(m.PlayerStart).Append(m.Centre).ToList();
                    var stops = m.Targets.Select(t => new Vector3(t.X, 0f, t.Z)).Concat(new[] { m.Client?.Position, m.EnemyZeppelin?.Position, m.Pickup?.Position }
                        .Where(p => p != null).Select(p => p!.Value)).ToList();
                    foreach (var e in m.Enemies.Where(e => e.Net < 0))
                    {
                        float d = Math.Min(stops.Select(s => Flat(e.Position - s)).DefaultIfEmpty(float.MaxValue).Min(),
                            way.Zip(way.Skip(1)).Select(p => OffSegment(e.Position, p.First, p.Second)).Min());
                        far = Math.Max(far, d);
                    }
                }
            }

            worst.Add(FormattableString.Invariant($"{job} {far:0} m"));
        }

        output.WriteLine(string.Join(", ", worst));

        // A raid's raiders fly in on the centre the gang defends, so they need not start in sight.
        var waiting = worst.Where(w => !MissionGenerator.IsRaid(Enum.Parse<JobType>(w.Split(' ')[0]))).ToList();
        Assert.All(waiting, w => Assert.True(float.Parse(w.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture) < sight, $"{w} off the gang's way, past the night's {sight:0} m"));
        Assert.True(flown > 100, $"only {flown} sorties generated");
        Assert.True(worst.Count > 10, string.Join(", ", worst));
    }

    private static float Flat(Vector3 v) => new Godot.Vector2(v.X, v.Z).Length();

    private static float OffSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = new Godot.Vector2(b.X - a.X, b.Z - a.Z);
        var ap = new Godot.Vector2(p.X - a.X, p.Z - a.Z);
        float t = ab.LengthSquared() > 0f ? Math.Clamp(ap.Dot(ab) / ab.LengthSquared(), 0f, 1f) : 0f;
        return (ap - (ab * t)).Length();
    }

    private static Contract Chapter(string world) => new(1, JobType.Patrol, EmployerKind.Broker, 3, 2000, 1, 5, 17UL, world);

    private static System.Collections.Generic.IEnumerable<Contract> Appalachia() =>
        Enumerable.Range(1, 400).Select(s => new Contract(1, JobType.Patrol, EmployerKind.Broker, 3, 2000, 1, 5, (ulong)s, BiomeProfile.Named("appalachia")!.Chapter,
            Generated: new GeneratedStage("appalachia", 1, false)));

    private static SessionSpec Career(Contract contract) =>
        SessionSpec.FromCareer(Cli, CareerSorties.ChapterOf(contract), CareerSorties.SortieOf(contract, 1), new[] { "player_bhawk" });
}
