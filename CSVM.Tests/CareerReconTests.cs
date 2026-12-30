using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The recon job. The board converts a share of its offers on a stream of its own, so every other offer rolls as it
/// did. It converts only where the world has ground. The sortie names checkpoints spaced and reached as a strike's sites, flown nearest
/// first. The air waits in nets off the checkpoints and flak at them. Each checkpoint is a primary, then leaving.</summary>
public class CareerReconTests
{
    // Contract seeds the generator tests sweep.
    private const ulong Seeds = 400;

    // The --career-seed= whose first offer is a threat 2 C3 recon far from the mooring, two checkpoints (CareerSuites' ReconSeed).
    private const ulong ReconSeed = 63;

    // Every --career-seed= a suite, a menu aid or a unit test pins, whose first offer must keep its job.
    private static readonly ulong[] PinnedSeeds = { 0, 1, 3, 7, 8, 9, 10, 32, 1086, 46, 47, 50, 51, 70, 108, 129, 179, 284, 598, 623, 656, 2963, 1707, 7711, 14136, 41414, 51234 };

    [Fact]
    public void TheBoard_ConvertsItsReconShareOnItsOwnStream_AndEveryOtherOfferRollsAsBefore()
    {
        // No gang's hire or air race, which a recon's job would otherwise forgo.
        var tunes = CareerTunes.Default with { Contracts = CareerTunes.Default.Contracts with { PirateEmployerChance = 0, AirRaceChance = 0, TrainDefenceChance = 0, TrainAttackChance = 0 } };
        var before = tunes with { Contracts = tunes.Contracts with { ReconChance = 0 } };
        int hostable = 0, recon = 0;
        foreach (var port in CareerPorts.All)
        {
            bool hosts = CareerSorties.CanFly(port.World, JobType.Recon);
            for (ulong seed = 1; seed <= 60; seed++)
            {
                var (now, then) = (new ContractBoard(port), new ContractBoard(port));
                for (int day = 1; day <= 20; day += 4)
                {
                    now.Refresh(seed * 7919, day, tunes);
                    then.Refresh(seed * 7919, day, before);
                    Assert.Equal(then.Offers.Select(o => o.Id), now.Offers.Select(o => o.Id));
                    foreach (var (a, b) in then.Offers.Zip(now.Offers))
                    {
                        bool drawn = CareerDice.For(seed * 7919, ContractBoard.ReconStream, a.Id).Unit(0) < tunes.Contracts.ReconChance;
                        if (b.Job != JobType.Recon)
                        {
                            Assert.False(drawn && CareerSorties.CanFly(a.Chapter, JobType.Recon), $"{port.Id} offer {a.Id} drew a recon and kept its job");
                            Assert.Equal(a, b);
                            continue;
                        }

                        // Only the job and what the job picks move: the employer faction, its terms and the fee's job factor.
                        Assert.True(drawn && CareerSorties.CanFly(a.Chapter, JobType.Recon));
                        Assert.Equal((a.Id, a.Employer, a.Threat, a.OfferedOn, a.ExpiresOn, a.Seed, a.Chapter, a.Generated),
                            (b.Id, b.Employer, b.Threat, b.OfferedOn, b.ExpiresOn, b.Seed, b.Chapter, b.Generated));
                        if (tunes.Contracts.FeeFactor(a.Job) == tunes.Contracts.FeeFactor(JobType.Patrol))
                        {
                            Assert.Equal(a.Fee, b.Fee);
                        }
                    }
                }

                hostable += hosts ? now.Offers.Count : 0;
                recon += now.Offers.Count(o => o.Job == JobType.Recon);
                Assert.True(hosts || now.Offers.All(o => o.Job != JobType.Recon || o.Id < 0), $"{port.Id}'s own board offers no recon on a world with no ground");
            }
        }

        double share = (double)recon / hostable;
        Assert.InRange(share, tunes.Contracts.ReconChance - 0.03, tunes.Contracts.ReconChance + 0.03);
    }

    [Fact]
    public void AWorldWithNoGround_OffersNoRecon_AndEveryOtherWorldDoes()
    {
        foreach (var port in CareerPorts.All)
        {
            var board = new ContractBoard(port);
            var jobs = new HashSet<JobType>();
            for (int day = 1; day <= 200; day++)
            {
                board.Refresh(23, day, CareerTunes.Default);
                jobs.UnionWith(board.Offers.Where(o => o.Id > 0).Select(o => o.Job));
            }

            Assert.Equal(CareerSorties.CanFly(port.World, JobType.Recon), jobs.Contains(JobType.Recon));
        }

        Assert.Contains(CareerPorts.All, p => !CareerSorties.CanFly(p.World, JobType.Recon));
    }

    [Fact]
    public void EveryPinnedSeed_KeepsItsFirstOffersJob()
    {
        Assert.All(PinnedSeeds, seed =>
        {
            Assert.True(CareerDice.For(seed, ContractBoard.ReconStream, 1).Unit(0) >= CareerTunes.Default.Contracts.ReconChance, $"seed {seed} draws a recon");
            Assert.NotEqual(JobType.Recon, ContractBoard.FirstOffer(seed).Job);
        });
    }

    [Fact]
    public void ARecon_PaysAsAPatrol()
    {
        var tunes = CareerTunes.Default;
        Assert.Equal(tunes.Contracts.FeeFactor(JobType.Patrol), tunes.Contracts.FeeFactor(JobType.Recon));
        Assert.Equal(ObjectiveKind.LeaveArea, CareerBriefing.Primary(JobType.Recon).Kind);
    }

    [Fact]
    public void ItsCheckpoints_AreSpacedAndReachedAsAStrikesSites_AndFlownNearestFirstFromTheLaunch()
    {
        var tunes = CareerTunes.Default;
        var grid = Grid();
        float cone = MathF.Cos(Mathf.DegToRad(tunes.Contracts.TailConeDeg));
        int routes = 0;
        for (ulong seed = 1; seed <= Seeds; seed++)
        {
            var spec = MissionGenerator.Generate(Contract(3, seed), grid, 1)!;
            var route = spec.Waypoints;
            int n = route.Count;
            Assert.InRange(n, tunes.Contracts.ReconCheckpoints.Min, tunes.Contracts.ReconCheckpoints.Max);
            Assert.All(route, p => Assert.Contains(grid.GroundCandidates, c => c.X == p.X && c.Z == p.Z));
            Assert.All(route, p => Assert.True(p.Y >= tunes.MinStartAltitude));

            // The flight starts StartDistance off the first, nosed at it.
            Assert.Equal(tunes.Contracts.StartDistance, Flat(spec.PlayerStart - route[0]).Length(), 1f);
            Assert.Equal(MissionGenerator.HeadingTo(spec.PlayerStart, route[0]), spec.PlayerHeadingDeg, 2f);
            float h = Mathf.DegToRad(spec.PlayerHeadingDeg);
            var forward = new Vector3(-MathF.Sin(h), 0f, -MathF.Cos(h));
            for (int k = 1; k < n; k++)
            {
                Assert.True(Flat(route[k] - route[0]).Length() <= tunes.Contracts.SiteReach + 0.5f, $"seed {seed} checkpoint {k + 1} lies in reach of the first");
                Assert.All(route.Take(k), p => Assert.True(Flat(route[k] - p).Length() >= tunes.Contracts.SiteSpacing - 0.5f, $"seed {seed} checkpoint {k + 1} stands apart"));
                var off = Flat(route[k] - spec.PlayerStart);
                Assert.True(off.Length() >= tunes.Contracts.SpawnClearance, $"seed {seed} checkpoint {k + 1} stands clear of the launch");
                Assert.False(off.Length() < tunes.Contracts.TailConeDistance && -off.Dot(forward) > off.Length() * cone, $"seed {seed} checkpoint {k + 1} stands out of the tail cone");

                // Nearest first: no later checkpoint lies nearer the one before it.
                Assert.All(route.Skip(k + 1), p => Assert.True(Flat(p - route[k - 1]).Length() >= Flat(route[k] - route[k - 1]).Length() - 0.5f));
            }

            routes++;
        }

        Assert.Equal((int)Seeds, routes);
    }

    [Fact]
    public void ItsOpposition_IsTheBudgets_InNetsOffTheCheckpoints_AndFlakAtTheCheckpoints()
    {
        var tunes = CareerTunes.Default;
        for (ulong seed = 1; seed <= Seeds; seed++)
        {
            for (int threat = 1; threat <= 5; threat++)
            {
                var spec = MissionGenerator.Generate(Contract(threat, seed), Grid(), 1)!;
                var route = spec.Waypoints;
                int n = route.Count, budget = threat * tunes.Contracts.BudgetPerSkull;
                int flak = Math.Min(tunes.Contracts.MaxFlakBatteries, (int)(budget * tunes.Contracts.FlakShare) / tunes.Contracts.FlakBatteryValue);
                Assert.Equal(budget, spec.Budget);
                Assert.Equal(spec.Enemies.Sum(e => e.Value) + spec.Targets.Sum(t => t.Value), spec.Spent);
                var initial = spec.Enemies.Where(e => e.Wave == EnemyWave.Initial).ToList();
                Assert.True(spec.Spent <= budget || initial.Count == 1, $"seed {seed} threat {threat} overran by {spec.Spent - budget}");
                Assert.All(spec.Enemies, e => Assert.Equal(EnemyWave.Initial, e.Wave));

                // The flak alone stands on the ground, dealt over the checkpoints in order, each 200 m off its own.
                Assert.All(spec.Targets, t => Assert.Equal(MissionGenerator.FlakPrefab, t.Prefab));
                Assert.Equal(flak, spec.Targets.Count);
                Assert.Equal(Enumerable.Range(0, n).Select(k => (flak / n) + (k < flak % n ? 1 : 0)), Enumerable.Range(0, n).Select(k => spec.Targets.Count(t => t.Site == k)));
                Assert.All(spec.Targets, t => Assert.Equal(200f, Flat(new Vector3(t.X, 0f, t.Z) - route[t.Site]).Length(), 0.5f));

                // The whole air in bought order over one net per checkpoint, the earlier the larger. Each net stands off its
                // checkpoint, out of a low pass's wake along the route from the launch.
                Assert.Equal(Enumerable.Range(0, n).Select(k => (initial.Count / n) + (k < initial.Count % n ? 1 : 0)), Enumerable.Range(0, n).Select(k => initial.Count(e => e.Net == k)));
                Assert.Equal(initial.Select(e => e.Net).Order(), initial.Select(e => e.Net));
                Assert.All(initial, e => Assert.Equal(-1, e.Leg));
                var path = route.Prepend(spec.PlayerStart).ToList();
                foreach (var net in initial.GroupBy(e => e.Net))
                {
                    var middle = net.Aggregate(Vector3.Zero, (sum, e) => sum + e.Position) / net.Count();
                    Assert.InRange(Flat(middle - route[net.Key]).Length(), tunes.Contracts.ReconNetOffset.Min - 1f, tunes.Contracts.ReconNetOffset.Max + 1f);
                    Assert.True(Enumerable.Range(1, path.Count - 1).All(i => OffLeg(middle, path[i - 1], path[i]) > tunes.Sortie.ReconNetWakeLow),
                        $"seed {seed} threat {threat} net {net.Key + 1} stands out of a low pass's wake");
                    Assert.True(Flat(middle - spec.PlayerStart).Length() > tunes.Sortie.ReconNetWake, $"seed {seed} threat {threat} net {net.Key + 1} sleeps on at the launch");
                }

            }
        }
    }

    [Fact]
    public void ItsObjectives_AreEachCheckpointInOrder_ThenLeaving_AndNoneAsksTheEnemyDown()
    {
        for (ulong seed = 1; seed <= 60; seed++)
        {
            var spec = MissionGenerator.Generate(Contract(3, seed), Grid(), 1)!;
            int n = spec.Waypoints.Count;
            Assert.Equal(Enumerable.Range(0, n).Select(k => new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: k)).Append(new MissionObjective(ObjectiveKind.LeaveArea, true)),
                spec.Objectives);
            Assert.Contains(CareerBriefing.Lines(spec), l => l.StartsWith("Recon, threat 3 of 5: " + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + " checkpoints", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void ACatalogueWithFewerThanTwoSites_HostsNoRecon()
    {
        // One net's points within a kilometre: no second checkpoint stands far enough from the first.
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
            Assert.Null(MissionGenerator.Generate(Contract(3, seed), tight, 1));
            Assert.Null(MissionGenerator.Generate(Contract(3, seed), Grid().WithGround(_ => false), 1));
        }
    }

    // Each biome a port flies hosts a recon, its first checkpoint on a named site where there is one. With its ground taken away,
    // the desert has no named site and the islands no spaced pair, so neither hosts one. The plains' towns and bases still do.
    [Theory]
    [Trait("Tier", "Release")]
    [InlineData("desert", "C2")]
    [InlineData("islands", "C3")]
    [InlineData("plains", "C2")]
    public void EveryGeneratedBiome_HostsARecon_OnItsNamedSitesFirst(string biome, string chapter)
    {
        var tiles = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", biome + ".json")), BiomeProfile.Named(biome));
        var grid = GeneratedWorld.Solve(tiles, 1)!;
        var sites = GeneratedSites.From(grid);
        var named = sites.Landmarks.Select(l => (l.Position.X, l.Position.Z)).Concat(sites.Settlements.Select(s => (s.Position.X, s.Position.Z))).ToList();
        var tunes = CareerTunes.Default;
        float Apart((float X, float Z) a, (float X, float Z) b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
        bool paired = named.Any(a => named.Any(b => Apart(a, b) >= tunes.Contracts.SiteSpacing && Apart(a, b) <= tunes.Contracts.SiteReach));
        Assert.Equal(biome == "plains", paired);
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var contract = Contract(3, seed) with { Chapter = chapter };
            var spec = MissionGenerator.Generate(contract, sites, 1);
            Assert.True(spec != null, $"{biome} seed {seed} hosts a recon");
            Assert.Contains(named.Count > 0 ? named : sites.GroundCandidates.Select(c => (c.X, c.Z)).ToList(), p => p.X == spec!.Waypoints[0].X && p.Z == spec.Waypoints[0].Z);

            var bare = MissionGenerator.Generate(contract, sites.WithGround(_ => false), 1);
            Assert.True(paired == (bare != null), $"{biome} seed {seed}: {named.Count} named sites, a spaced pair {paired}, a recon on them alone {bare != null}: "
                + string.Join(", ", named.Select(p => FormattableString.Invariant($"({p.X:0},{p.Z:0})"))));
        }
    }

    [ExtractedDataFact]
    public void TheReconSeed_FliesThreeCheckpointsOnHawaii_OutOfTheMooringsLeaveRing()
    {
        var harvested = CareerLandSites.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_land_sites.json"))
            .OnLand("C3", CareerSorties.HarvestSites("C3", TestZrdr.Root, TestZrdr.Chapter("C3"), TestZrdr.Mission));
        var offer = ContractBoard.FirstOffer(ReconSeed);
        var spec = CareerSorties.Generate("C3", offer, harvested, 1)!;
        Assert.Equal(("C3", JobType.Recon, 2), (offer.Chapter, offer.Job, offer.Threat));
        var hull = Assert.NotNull(spec.Zeppelin).Position;
        var tunes = CareerTunes.Default;
        Assert.All(spec.Waypoints, p => Assert.True(new Vector2(p.X - hull.X, p.Z - hull.Z).Length() >= tunes.ReconLeave + tunes.CheckpointRadius, $"checkpoint {p} near the hull at {hull}"));
        Assert.Equal(3, spec.Waypoints.Count);
        Assert.Equal(new[] { (2, 2), (1, 2), (1, 2) }, Enumerable.Range(0, 3).Select(k =>
            (spec.Targets.Count(t => t.Site == k), spec.Enemies.Count(e => e.Net == k))));
    }

    [Fact]
    public void ARecon_KeepsEveryCheckpointOutOfTheMooringsLeaveRing()
    {
        var tunes = CareerTunes.Default;
        // The mooring in the grid's middle, where a draw without the ring would land checkpoints.
        var mooring = new Vector3(3600f, 400f, -3600f);
        var catalogue = Grid(new ZeppelinSite(mooring, 0f, "zep", "piratezep", "M01"));
        Assert.Equal(mooring, catalogue.Mooring?.Position);
        int generated = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            if (MissionGenerator.Generate(Contract(3, seed), catalogue, 1) is not { } spec)
            {
                continue;
            }

            generated++;
            Assert.All(spec.Waypoints, p =>
                Assert.True(new Vector2(p.X - mooring.X, p.Z - mooring.Z).Length() >= tunes.ReconLeave + tunes.CheckpointRadius, $"seed {seed}: checkpoint {p}"));
        }

        Assert.True(generated > 0, "no seed hosts a recon on the grid");
    }

    private static Contract Contract(int threat, ulong seed) =>
        new(1, JobType.Recon, EmployerKind.Militia, threat, 1000, 0, 5, seed);

    // Ten nets of ten points on an 800 m grid at 400 m altitude, 7.2 km square, as MissionGeneratorTests'.
    private static SiteCatalogue Grid(params ZeppelinSite[] zeppelins) => SiteCatalogue.Build(Enumerable.Range(0, 10).Select(n => new AiNet
    {
        Id = n + 1,
        Name = $"Grid{n}",
        Nodes = Enumerable.Range(0, 10).Select(i => new AiNetNode(new Vector3(i * 800f, 400f, n * -800f), new float[0])).ToList(),
        Edges = Enumerable.Range(0, 9).Select(i => (i, i + 1)).ToList(),
    }), new SpawnPoint[0], zeppelins);

    private static Vector3 Flat(Vector3 v) => v with { Y = 0f };

    // The ground-plane distance from p to the leg a-b.
    private static float OffLeg(Vector3 p, Vector3 a, Vector3 b)
    {
        var leg = Flat(b - a);
        float t = Math.Clamp(Flat(p - a).Dot(leg) / Math.Max(leg.LengthSquared(), 1e-6f), 0f, 1f);
        return Flat(p - (a + (leg * t))).Length();
    }
}
