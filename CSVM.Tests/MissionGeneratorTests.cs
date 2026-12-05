using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The mission generator over a hand-built catalogue. One contract yields one spec, and
/// the opposition stays inside its budget apart from the one plane a first wave always gets. A
/// patrol flies its route, and a strike places its targets and flak near one another. An empty
/// catalogue yields no spec. Enemies fly their target faction's planes, else the threat's unlocks.</summary>
public class MissionGeneratorTests
{
    // Strike seeds the share and spacing tests sweep.
    private const ulong Seeds = 400;

    [Fact]
    public void OneContract_YieldsOneSpec()
    {
        foreach (var job in new[] { JobType.Patrol, JobType.Strike })
        {
            var a = MissionGenerator.Generate(Contract(job, 3, 42), Catalogue(), 1)!;
            var b = MissionGenerator.Generate(Contract(job, 3, 42), Catalogue(), 1)!;
            Assert.Equal(a.Enemies, b.Enemies);
            Assert.Equal(a.Targets, b.Targets);
            Assert.Equal(a.PlayerStart, b.PlayerStart);
        }
    }

    [Theory]
    [InlineData(JobType.Patrol)]
    [InlineData(JobType.Strike)]
    public void Opposition_StaysInsideTheBudget(JobType job)
    {
        for (ulong seed = 1; seed <= 200; seed++)
        {
            for (int threat = 1; threat <= 5; threat++)
            {
                var spec = MissionGenerator.Generate(Contract(job, threat, seed), Catalogue(), 1)!;
                var initial = spec.Enemies.Where(e => e.Wave == EnemyWave.Initial).ToList();
                Assert.NotEmpty(initial);

                // Only the first wave's guaranteed plane may overrun the budget.
                int overrun = spec.Spent - spec.Budget;
                Assert.True(overrun <= 0 || initial.Count == 1, $"seed {seed} threat {threat} overran by {overrun}");
            }
        }
    }

    [Fact]
    public void HigherThreat_FieldsMoreOpposition()
    {
        double Mean(int threat) => Enumerable.Range(1, 100)
            .Average(s => MissionGenerator.Generate(Contract(JobType.Patrol, threat, (ulong)s), Catalogue(), 0)!.Enemies.Count);

        Assert.True(Mean(5) > Mean(1) * 2);
    }

    [Fact]
    public void Patrol_FliesItsRouteWithAPrimaryOnTheFirstWave()
    {
        var spec = MissionGenerator.Generate(Contract(JobType.Patrol, 4, 7), Catalogue(), 1)!;
        var route = Catalogue().Routes.Single(r => r.Net == spec.Route);

        Assert.All(spec.Enemies.Where(e => e.Wave == EnemyWave.Initial), e =>
        {
            Assert.Equal(spec.Route, e.Route);
            // On a route point, or stepped out from one along the line from the flight's start (MissionGenerator.ClearSpawns).
            var off = new Vector2(e.Position.X - spec.PlayerStart.X, e.Position.Z - spec.PlayerStart.Z);
            Assert.Contains(route.Points, p => (p.X == e.Position.X && p.Z == e.Position.Z)
                || (new Vector2(p.X - spec.PlayerStart.X, p.Z - spec.PlayerStart.Z) is var from && from.Length() < off.Length()
                    && from.Normalized().Dot(off.Normalized()) > 0.9999f));
        });
        Assert.Equal(new MissionObjective(ObjectiveKind.DestroyWave, true, EnemyWave.Initial), spec.Objectives[0]);
        Assert.Equal(ReserveTrigger.TimeElapsed, spec.ReserveTrigger);
        Assert.Empty(spec.Targets);
    }

    [Fact]
    public void Strike_PlacesTargetsAndFlakNearOneAnother()
    {
        var tunes = CareerTunes.Default;
        for (ulong seed = 1; seed <= 50; seed++)
        {
            var spec = MissionGenerator.Generate(Contract(JobType.Strike, 1, seed), Catalogue(), 1)!;
            var targets = spec.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
            var flak = spec.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab).ToList();

            Assert.InRange(targets.Count, tunes.MinStrikeTargets, tunes.MaxStrikeTargets);
            // One skull buys the tunes' flak share of its budget at a battery's value, within the cap.
            Assert.Equal(Math.Min(tunes.MaxFlakBatteries, (int)(tunes.BudgetPerSkull * tunes.FlakShare) / tunes.FlakBatteryValue), flak.Count);
            Assert.All(spec.Targets, t => Assert.True(MathF.Sqrt(Flat(t.X, t.Z, spec.Centre)) < (2 * tunes.StrikeRadius) + 200f));
            Assert.Equal(ObjectiveKind.DestroyTargets, spec.Objectives[0].Kind);
            Assert.True(spec.Objectives[0].Primary);
            Assert.Equal(ReserveTrigger.FirstTargetDestroyed, spec.ReserveTrigger);
        }
    }

    [Fact]
    public void Strike_FlakIsCappedAtFourBatteries()
    {
        var spec = MissionGenerator.Generate(Contract(JobType.Strike, 5, 9), Catalogue(), 1)!;
        Assert.Equal(4, spec.Targets.Count(t => t.Prefab == MissionGenerator.FlakPrefab));
    }

    [Fact]
    public void TheFlightStartsOutAndFacesTheCentre()
    {
        var spec = MissionGenerator.Generate(Contract(JobType.Patrol, 2, 11), Catalogue(), 1)!;

        Assert.Equal(CareerTunes.Default.StartDistance, MathF.Sqrt(Flat(spec.PlayerStart.X, spec.PlayerStart.Z, spec.Centre)), 1);
        var forward = new SpawnPoint(spec.PlayerStart, spec.PlayerHeadingDeg).Forward;
        var toCentre = new Vector3(spec.Centre.X - spec.PlayerStart.X, 0, spec.Centre.Z - spec.PlayerStart.Z).Normalized();
        Assert.True(forward.Dot(toCentre) > 0.999f);
    }

    [Fact]
    public void WingmanSeats_AreCappedAtThree()
    {
        Assert.Equal(3, MissionGenerator.Generate(Contract(JobType.Patrol, 1, 1), Catalogue(), 5)!.WingmanSeats);
        Assert.Equal(0, MissionGenerator.Generate(Contract(JobType.Patrol, 1, 1), Catalogue(), -1)!.WingmanSeats);
    }

    [Fact]
    public void AnEmptyCatalogue_YieldsNoSpec()
    {
        var empty = SiteCatalogue.Build(new AiNet[0], new SpawnPoint[0], new ZeppelinSite[0]);
        Assert.Null(MissionGenerator.Generate(Contract(JobType.Patrol, 1, 1), empty, 1));
        Assert.Null(MissionGenerator.Generate(Contract(JobType.Strike, 1, 1), empty, 1));
    }

    [Fact]
    public void PlaneValue_IsTheDecodedHangarPrice()
    {
        // Warhawk: $2,423 airframe, $2,550 middle engine, 120 stock armour units at $4.
        Assert.Equal(2423 + 2550 + 480, MissionGenerator.PlaneValue(10));
    }

    [Fact]
    public void ATargetsEnemies_FlyItsInstantActionGroupsAircraft_InEveryWave()
    {
        // Black Hat's group: the Hoplite (Autogyro), the Brigand and the Warhawk.
        var blackHat = new[] { 0, 4, 10 };
        Assert.Equal(blackHat, Factions.Shipped.AirframesOf("black-hat"));
        var seen = new HashSet<int>();
        for (ulong seed = 1; seed <= 60; seed++)
        {
            foreach (var job in new[] { JobType.Patrol, JobType.Strike, JobType.GroundDefence })
            {
                var spec = MissionGenerator.WithAmbush(MissionGenerator.Generate(Contract(job, 4, seed) with { TargetFaction = "black-hat" }, Catalogue(), 1)!,
                    target: "black-hat");
                Assert.Contains(spec.Enemies, e => e.Wave == EnemyWave.Ambush);
                Assert.All(spec.Enemies, e => Assert.Contains(e.Airframe, blackHat));
                seen.UnionWith(spec.Enemies.Select(e => e.Airframe));
            }
        }

        Assert.Equal(blackHat, seen.OrderBy(a => a));
    }

    [Theory]
    [InlineData("Kingdom of Hawaii")]
    [InlineData(null)]
    public void AMapNationOrNoTarget_FliesTheEarlyUnlocks_AtThreatOne(string? target)
    {
        // Thresholds up to 3: the Balmoral, the Devastator, the Kestrel and the Peacemaker.
        var early = new[] { 2, 5, 8, 9 };
        Assert.Equal(early, MissionGenerator.EnemyAirframes(target, 1, CareerTunes.Default));
        Assert.Equal(Enumerable.Range(0, 11), MissionGenerator.EnemyAirframes(target, 5, CareerTunes.Default));
        for (ulong seed = 1; seed <= 60; seed++)
        {
            var spec = MissionGenerator.Generate(Contract(JobType.Patrol, 1, seed) with { TargetFaction = target }, Catalogue(), 1)!;
            Assert.All(spec.Enemies, e => Assert.Contains(e.Airframe, early));
        }
    }

    [Fact]
    public void TheTarget_MovesNoDrawBeforeTheEnemies()
    {
        for (ulong seed = 1; seed <= 30; seed++)
        {
            var plain = MissionGenerator.Generate(Contract(JobType.Strike, 3, seed), Catalogue(), 1)!;
            var swan = MissionGenerator.Generate(Contract(JobType.Strike, 3, seed) with { TargetFaction = "black-swan" }, Catalogue(), 1)!;
            Assert.Equal(plain.Targets, swan.Targets);
            Assert.Equal(plain.PlayerStart, swan.PlayerStart);
            Assert.All(swan.Enemies, e => Assert.Equal(7, e.Airframe));
        }
    }

    [Fact]
    public void WithSites_NamesSeveralSites_AtTheTunedShare_AndLeavesEveryOtherStrikeAsGenerated()
    {
        var tunes = CareerTunes.Default;
        int rolled = 0, several = 0;
        for (ulong seed = 1; seed <= Seeds; seed++)
        {
            var one = MissionGenerator.Generate(Contract(JobType.Strike, 3, seed), Grid(), 1)!;
            var spec = MissionGenerator.WithSites(one, Grid());
            if (CareerDice.For(seed, MissionGenerator.SitesStream).Unit(0) >= tunes.MultiSiteChance)
            {
                // Not rolled: the generated spec itself, so a single-site strike keeps every draw.
                Assert.Same(one, spec);
                continue;
            }

            rolled++;
            several += spec.Objectives.Count(o => o.Kind == ObjectiveKind.DestroyTargets) > 1 ? 1 : 0;
        }

        Assert.InRange((double)rolled / Seeds, tunes.MultiSiteChance - 0.06, tunes.MultiSiteChance + 0.06);
        Assert.True(several >= rolled * 0.9, $"{several} of {rolled} rolled strikes found room for a second site on the open grid");
    }

    [Fact]
    public void WithSites_SpacesEachSite_WithinReach_AndSharesTheSameBudget()
    {
        var tunes = CareerTunes.Default;
        int checkedSites = 0;
        for (ulong seed = 1; seed <= Seeds; seed++)
        {
            var one = MissionGenerator.Generate(Contract(JobType.Strike, 4, seed), Grid(), 1)!;
            var spec = MissionGenerator.WithSites(one, Grid());
            var sites = spec.Objectives.Where(o => o.Kind == ObjectiveKind.DestroyTargets).ToList();
            if (sites.Count < 2)
            {
                continue;
            }

            // Each site its own primary, in order, the secondary kept after them.
            Assert.InRange(sites.Count, tunes.StrikeSites.Min, tunes.StrikeSites.Max);
            Assert.Equal(Enumerable.Range(0, sites.Count), sites.Select(o => o.Site));
            Assert.All(sites, o => Assert.True(o.Primary));
            Assert.Equal(new MissionObjective(ObjectiveKind.DestroyWave, false), spec.Objectives[^1]);

            // The first site and the approach stand as generated.
            var dumps = spec.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
            var flak = spec.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab).ToList();
            Assert.Equal(one.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab), dumps.Where(t => t.Site == 0));
            Assert.Equal(one.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab).Take(flak.Count(t => t.Site == 0)), flak.Where(t => t.Site == 0));
            Assert.Equal((one.Centre, one.PlayerStart, one.PlayerHeadingDeg), (spec.Centre, spec.PlayerStart, spec.PlayerHeadingDeg));
            Assert.Equal(one.Enemies.Where(e => e.Wave != EnemyWave.Initial), spec.Enemies.Where(e => e.Wave != EnemyWave.Initial));

            // The budget unchanged: the same flak and the same planes, shared over the sites.
            Assert.Equal((one.Budget, one.Spent), (spec.Budget, spec.Spent));
            Assert.Equal(one.Targets.Count(t => t.Prefab == MissionGenerator.FlakPrefab), flak.Count);
            Assert.Equal(one.Enemies.Select(e => (e.Airframe, e.Skill, e.Value, e.Wave)), spec.Enemies.Select(e => (e.Airframe, e.Skill, e.Value, e.Wave)));
            for (int k = 1; k < sites.Count; k++)
            {
                var site = dumps.Where(t => t.Site == k).ToList();
                Assert.InRange(site.Count, tunes.MinStrikeTargets, tunes.MaxStrikeTargets);
                Assert.All(site, t =>
                {
                    Assert.True(MathF.Sqrt(Flat(t.X, t.Z, spec.Centre)) <= tunes.SiteReach, $"seed {seed} site {k} lies within reach");
                    Assert.True(MathF.Sqrt(Flat(t.X, t.Z, spec.PlayerStart)) >= tunes.SpawnClearance, $"seed {seed} site {k} stands clear of the launch");
                    Assert.All(dumps.Where(d => d.Site < k), d => Assert.True(MathF.Sqrt(Flat(t.X, t.Z, new Vector3(d.X, 0f, d.Z))) >= tunes.SiteSpacing, $"seed {seed} site {k} is spaced"));
                });
                Assert.All(flak.Where(f => f.Site == k), f => Assert.Contains(site, t => MathF.Abs(MathF.Sqrt(Flat(f.X, f.Z, new Vector3(t.X, 0f, t.Z))) - 200f) < 0.5f));
                checkedSites++;
            }
        }

        Assert.True(checkedSites > 20, $"{checkedSites} further sites checked");
    }

    [Fact]
    public void WithSites_LeavesOtherJobs_AndAStrikeWithNoRoom_AsGenerated()
    {
        // One net's points within a kilometre: no second site can stand far enough from the first.
        var tight = SiteCatalogue.Build(new[]
        {
            new AiNet
            {
                Id = 1,
                Name = "Tight",
                Nodes = Enumerable.Range(0, 6).Select(i => new AiNetNode(new Vector3(i * 150f, 400f, 0f), new float[0])).ToList(),
                Edges = Enumerable.Range(0, 5).Select(i => (i, i + 1)).ToList(),
            },
        }, new SpawnPoint[0], new ZeppelinSite[0]);
        for (ulong seed = 1; seed <= 60; seed++)
        {
            var patrol = MissionGenerator.Generate(Contract(JobType.Patrol, 3, seed), Grid(), 1)!;
            Assert.Same(patrol, MissionGenerator.WithSites(patrol, Grid()));
            var strike = MissionGenerator.Generate(Contract(JobType.Strike, 3, seed), tight, 1)!;
            Assert.Same(strike, MissionGenerator.WithSites(strike, tight));
        }
    }

    [ExtractedDataFact]
    public void ThePinnedSuiteStrikes_StaySingleSite_AndTheSitesSeed_NamesTwoOnHawaii()
    {
        var harvested = CareerLandSites.Load(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_land_sites.json"))
            .OnLand("C3", CareerSorties.HarvestSites("C3", TestZrdr.Root, TestZrdr.Chapter("C3"), TestZrdr.Mission));

        // CareerSuites' strike seed and wingman strike seed.
        foreach (ulong careerSeed in new ulong[] { 70, 1707 })
        {
            var spec = CareerSorties.Generate("C3", ContractBoard.FirstOffer(careerSeed), harvested, 1)!;
            Assert.Equal(new MissionObjective(ObjectiveKind.DestroyTargets, true), Assert.Single(spec.Objectives, o => o.Kind == ObjectiveKind.DestroyTargets));
            Assert.All(spec.Targets, t => Assert.Equal(0, t.Site));
        }

        var offer = ContractBoard.FirstOffer(108);
        var sites = CareerSorties.Generate("C3", offer, harvested, 1)!;
        Assert.Equal(("C3", JobType.Strike, 2), (offer.Chapter, offer.Job, offer.Threat));
        Assert.Null(sites.Zeppelin);
        Assert.Equal(new[] { 0, 1 }, sites.Objectives.Where(o => o.Kind == ObjectiveKind.DestroyTargets).Select(o => o.Site));
        Assert.Equal(new[] { (2, 2), (2, 2) }, Enumerable.Range(0, 2).Select(k =>
            (sites.Targets.Count(t => t.Site == k && t.Prefab != MissionGenerator.FlakPrefab), sites.Targets.Count(t => t.Site == k && t.Prefab == MissionGenerator.FlakPrefab))));
    }

    private static Contract Contract(JobType job, int threat, ulong seed) =>
        new(1, job, EmployerKind.Militia, threat, 1000, 0, 5, seed);

    // Ten nets of ten points on an 800 m grid at 400 m altitude, 7.2 km square. A strike finds a further site most anywhere.
    private static SiteCatalogue Grid() => SiteCatalogue.Build(Enumerable.Range(0, 10).Select(n => new AiNet
    {
        Id = n + 1,
        Name = $"Grid{n}",
        Nodes = Enumerable.Range(0, 10).Select(i => new AiNetNode(new Vector3(i * 800f, 400f, n * -800f), new float[0])).ToList(),
        Edges = Enumerable.Range(0, 9).Select(i => (i, i + 1)).ToList(),
    }), new SpawnPoint[0], new ZeppelinSite[0]);

    // Three fixed nets on a 500 m grid at 400 m altitude, so a strike finds a cluster anywhere.
    private static SiteCatalogue Catalogue()
    {
        var nets = new List<AiNet>();
        for (int n = 0; n < 3; n++)
        {
            var nodes = Enumerable.Range(0, 6)
                .Select(i => new AiNetNode(new Vector3((n * 3000f) + (i * 500f), 400f, -i * 500f), new float[0]))
                .ToList();
            nets.Add(new AiNet
            {
                Id = n + 1,
                Name = $"Route{n}",
                Nodes = nodes,
                Edges = Enumerable.Range(0, 5).Select(i => (i, i + 1)).ToList(),
            });
        }

        return SiteCatalogue.Build(nets, new SpawnPoint[0], new ZeppelinSite[0]);
    }

    private static float Flat(float x, float z, Vector3 c) => ((x - c.X) * (x - c.X)) + ((z - c.Z) * (z - c.Z));
}
