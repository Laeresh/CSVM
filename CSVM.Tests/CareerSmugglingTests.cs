using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The smuggling run (B12). The board converts a share of the brokers' offers on a stream of its own, so every other offer
/// rolls as it did. The sortie is a recon's checkpoints, the last the drop, a hideout where one is free, flown under a ceiling inside a
/// clock. Its whole budget is a patrol held until the first alert, and each alert cuts the pay.</summary>
public class CareerSmugglingTests
{
    // Contract seeds the generator tests sweep.
    private const ulong Seeds = 400;

    // The --career-seed= whose first offer is a threat 1 C3 smuggling run over three checkpoints (CareerSuites' SmuggleSeed).
    private const ulong SmuggleSeed = 399;

    // Every --career-seed= a suite, a menu aid or a unit test pins but the smuggling run's, whose first offer must keep its job.
    private static readonly ulong[] PinnedSeeds = { 0, 1, 3, 7, 8, 9, 10, 32, 1086, 46, 47, 50, 51, 63, 70, 108, 129, 136, 179, 284, 598, 623, 656, 2963, 1707, 7711, 7717, 14136, 41414, 51234 };

    [Fact]
    public void TheBoard_ConvertsOnlyBrokersOffersOnItsOwnStream_AndEveryOtherOfferRollsAsBefore()
    {
        // No gang's hire or air race, which a smuggling run's job would otherwise forgo.
        var tunes = CareerTunes.Default with { Contracts = CareerTunes.Default.Contracts with { PirateEmployerChance = 0, AirRaceChance = 0, TrainDefenceChance = 0, TrainAttackChance = 0 } };
        var before = tunes with { Contracts = tunes.Contracts with { SmuggleChance = 0 } };
        int hostable = 0, smuggling = 0;
        foreach (var port in CareerPorts.All)
        {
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
                        bool drawn = CareerDice.For(seed * 7919, ContractBoard.SmuggleStream, a.Id).Unit(0) < tunes.Contracts.SmuggleChance;
                        bool open = a.Job != JobType.Recon && a.Employer == EmployerKind.Broker && CareerSorties.CanFly(a.Chapter, JobType.Smuggling);
                        if (b.Job != JobType.Smuggling)
                        {
                            Assert.False(drawn && open, $"{port.Id} offer {a.Id} drew a smuggling run and kept its job");
                            Assert.Equal(a, b);
                            continue;
                        }

                        // Only the job and what the job picks move: the employer faction, its terms and the fee's job factor.
                        Assert.True(drawn && open);
                        Assert.Equal((a.Id, a.Employer, a.Threat, a.OfferedOn, a.ExpiresOn, a.Seed, a.Chapter, a.Generated),
                            (b.Id, b.Employer, b.Threat, b.OfferedOn, b.ExpiresOn, b.Seed, b.Chapter, b.Generated));
                        Assert.True(b.Fee >= a.Fee, $"{port.Id} offer {a.Id} pays {b.Fee} as a smuggling run, under its {a.Job}'s {a.Fee}");
                    }
                }

                hostable += now.Offers.Count(o => o.Job is not JobType.Recon && o.Employer == EmployerKind.Broker && CareerSorties.CanFly(o.Chapter, JobType.Smuggling));
                smuggling += now.Offers.Count(o => o.Job == JobType.Smuggling);
            }
        }

        double share = (double)smuggling / hostable;
        Assert.InRange(share, tunes.Contracts.SmuggleChance - 0.03, tunes.Contracts.SmuggleChance + 0.03);
    }

    [Fact]
    public void EveryPinnedSeed_KeepsItsFirstOffersJob()
    {
        Assert.All(PinnedSeeds, seed =>
        {
            var offer = ContractBoard.FirstOffer(seed);
            Assert.True(offer.Employer != EmployerKind.Broker || CareerDice.For(seed, ContractBoard.SmuggleStream, 1).Unit(0) >= CareerTunes.Default.Contracts.SmuggleChance,
                $"seed {seed} draws a smuggling run");
            Assert.NotEqual(JobType.Smuggling, offer.Job);
        });
        Assert.Equal((JobType.Smuggling, EmployerKind.Broker), (ContractBoard.FirstOffer(SmuggleSeed).Job, ContractBoard.FirstOffer(SmuggleSeed).Employer));
    }

    [Fact]
    public void ASmugglingRun_PaysAboveEveryOtherJob_AndAWonOneDrawsHeat()
    {
        var tunes = CareerTunes.Default;
        Assert.Equal(1.45, tunes.Contracts.FeeFactor(JobType.Smuggling));
        Assert.All(Enum.GetValues<JobType>().Where(j => j != JobType.Smuggling), j => Assert.True(tunes.Contracts.FeeFactor(j) < tunes.Contracts.FeeFactor(JobType.Smuggling), $"{j} pays as much"));

        var run = new Contract(1, JobType.Smuggling, EmployerKind.Broker, 2, 1000, 0, 5, 1);
        int Gain(Contract c, bool won) => Heat.GainOf(c, new SortieResult { PrimaryMet = won }, tunes, Factions.None);
        Assert.Equal(tunes.Heat.HeatBrokerWork + tunes.Heat.HeatSmuggleWon, Gain(run, true));
        Assert.Equal(Gain(run with { Job = JobType.Patrol }, true) + tunes.Heat.HeatSmuggleWon, Gain(run, true));
        Assert.Equal(Gain(run with { Job = JobType.Patrol }, false), Gain(run, false));
        Assert.Equal(new MissionObjective(ObjectiveKind.ReachWaypoint, true), CareerBriefing.Primary(JobType.Smuggling));
    }

    [Fact]
    public void ItsCheckpoints_AreARecons_AndItsWholeBudgetIsAPatrolHeldForTheAlert()
    {
        var tunes = CareerTunes.Default;
        var grid = Grid();
        float cone = MathF.Cos(Mathf.DegToRad(tunes.Contracts.TailConeDeg));
        for (ulong seed = 1; seed <= Seeds; seed++)
        {
            for (int threat = 1; threat <= 5; threat += 2)
            {
                var spec = MissionGenerator.Generate(Contract(threat, seed), grid, 1)!;
                var route = spec.Waypoints;
                int n = route.Count;
                Assert.InRange(n, tunes.Contracts.SmuggleCheckpoints.Min, tunes.Contracts.SmuggleCheckpoints.Max);
                Assert.All(route, p => Assert.Contains(grid.GroundCandidates, c => c.X == p.X && c.Z == p.Z));
                Assert.Equal(tunes.Contracts.StartDistance, Flat(spec.PlayerStart - route[0]).Length(), 1f);
                float h = Mathf.DegToRad(spec.PlayerHeadingDeg);
                var forward = new Vector3(-MathF.Sin(h), 0f, -MathF.Cos(h));
                for (int k = 1; k < n; k++)
                {
                    Assert.True(Flat(route[k] - route[0]).Length() <= tunes.Contracts.SiteReach + 0.5f, $"seed {seed} checkpoint {k + 1} lies in reach of the first");
                    Assert.All(route.Take(k), p => Assert.True(Flat(route[k] - p).Length() >= tunes.Contracts.SiteSpacing - 0.5f, $"seed {seed} checkpoint {k + 1} stands apart"));
                    var off = Flat(route[k] - spec.PlayerStart);
                    Assert.True(off.Length() >= tunes.Contracts.SpawnClearance, $"seed {seed} checkpoint {k + 1} stands clear of the launch");
                    Assert.False(off.Length() < tunes.Contracts.TailConeDistance && -off.Dot(forward) > off.Length() * cone, $"seed {seed} checkpoint {k + 1} stands out of the tail cone");
                    Assert.All(route.Skip(k + 1), p => Assert.True(Flat(p - route[k - 1]).Length() >= Flat(route[k] - route[k - 1]).Length() - 0.5f));
                }

                // No flak and no first wave: every plane bought waits as the patrol for the first alert.
                Assert.Empty(spec.Targets);
                Assert.NotEmpty(spec.Enemies);
                Assert.All(spec.Enemies, e => Assert.Equal(EnemyWave.Reserve, e.Wave));
                Assert.Equal(threat * tunes.Contracts.BudgetPerSkull, spec.Budget);
                Assert.Equal(spec.Enemies.Sum(e => e.Value), spec.Spent);
                Assert.Equal(ReserveTrigger.Alert, spec.ReserveTrigger);
                Assert.Equal(Enumerable.Range(0, n).Select(k => new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: k)), spec.Objectives);
            }
        }
    }

    [Fact]
    public void ThePatrol_WaitsForTheFirstAlert_WhateverElseHappens()
    {
        var spec = MissionGenerator.Generate(Contract(3, 1), Grid(), 1)!;
        Assert.False(CareerSorties.ReserveDue(spec, 1e6f, firstWaveDown: true, targetDown: true, firstWaveHalfDown: true, alerted: false));
        Assert.True(CareerSorties.ReserveDue(spec, 0f, firstWaveDown: false, targetDown: false, firstWaveHalfDown: false, alerted: true));
    }

    [Fact]
    public void TheClock_IsTheRoutesLengthAtCruise_PlusTheSlack()
    {
        var tunes = CareerTunes.Default;
        var spec = MissionGenerator.Generate(Contract(3, 1), Grid(), 1)! with
        {
            PlayerStart = new Vector3(0f, 400f, 0f),
            Waypoints = new[] { new Vector3(3000f, 400f, 0f), new Vector3(3000f, 900f, 4000f), new Vector3(0f, 400f, 4000f) },
            Zeppelin = null,
        };
        Assert.Equal((10000f / tunes.Contracts.SmuggleCruise) + tunes.Contracts.SmuggleSlack, MissionGenerator.SmuggleClock(spec, tunes), 0.01f);
        Assert.Equal((10000f / 60f) + 60f, MissionGenerator.SmuggleClock(spec, tunes), 0.01f);
        Assert.Contains(CareerBriefing.Lines(spec), l => l.StartsWith("Smuggling run, threat 3 of 5: 3 checkpoints to the drop inside 3:46, under 120 m", StringComparison.Ordinal));
    }

    [Fact]
    public void AnAlert_ComesOnlyPastTheGrace_AndOncePerClimbOverTheCeiling()
    {
        var tunes = CareerTunes.Default;
        const float dt = 1f / 60f;
        int Over(Site.CeilingWatch watch, float seconds) => Enumerable.Range(0, (int)MathF.Round(seconds / dt)).Count(_ => watch.Step(true, dt, tunes.SmuggleGrace));

        // A plane launched over the ceiling is watched only once it has first flown under it.
        var watch = new Site.CeilingWatch(0f);
        Assert.Equal(0, Over(watch, 30f));
        Assert.False(watch.Step(false, dt, tunes.SmuggleGrace));
        Assert.Equal(0, Over(watch, 2.9f));
        Assert.False(watch.Step(false, dt, tunes.SmuggleGrace));
        Assert.Equal(0, Over(watch, 2.9f));

        watch = new Site.CeilingWatch(0f);
        Assert.False(watch.Step(false, dt, tunes.SmuggleGrace));
        Assert.Equal(1, Over(watch, 3.1f));
        Assert.Equal(0, Over(watch, 30f));
        Assert.False(watch.Step(false, dt, tunes.SmuggleGrace));
        Assert.Equal(1, Over(watch, 3.1f));
    }

    [Fact]
    public void TheLaunchGrace_HoldsTheWatch_EvenOncePassedUnderTheCeiling()
    {
        var tunes = CareerTunes.Default;
        const float dt = 1f / 60f;
        var watch = new Site.CeilingWatch(tunes.Sortie.SmuggleLaunchGrace);
        Assert.False(watch.Step(false, dt, tunes.SmuggleGrace));
        int raisedAt = Enumerable.Range(1, 60 * 30).First(_ => watch.Step(true, dt, tunes.SmuggleGrace));
        Assert.InRange(raisedAt * dt, tunes.Sortie.SmuggleLaunchGrace + tunes.SmuggleGrace - 0.1f, tunes.Sortie.SmuggleLaunchGrace + tunes.SmuggleGrace + 0.1f);
    }

    [Fact]
    public void EachAlert_CutsTheFeeByAFifth_NeverUnderTwoFifths()
    {
        var tunes = CareerTunes.Default;
        Assert.Equal(new[] { 1.0, 0.8, 0.6, 0.4, 0.4, 0.4 }, Enumerable.Range(0, 6).Select(a => Math.Round(tunes.Contracts.SmugglePay(a), 6)));

        // The career pays the cut on the fee the board offered.
        var (once, run) = Accepted();
        var (clean, _) = Accepted();
        var (many, _) = Accepted();
        int full = clean.CompleteSortie(new SortieResult { PrimaryMet = true }).Fee;
        Assert.Equal(run.Fee, full);
        Assert.Equal((int)Math.Round(full * 0.8, MidpointRounding.AwayFromZero), once.CompleteSortie(new SortieResult { PrimaryMet = true, Alerts = 1 }).Fee);
        Assert.Equal((int)Math.Round(full * 0.4, MidpointRounding.AwayFromZero), many.CompleteSortie(new SortieResult { PrimaryMet = true, Alerts = 9 }).Fee);
    }

    // Each biome a port flies hosts a run. Where a hideout (a pirate base) is free of the first checkpoint, the run ends there.
    [Theory]
    [Trait("Tier", "Release")]
    [InlineData("desert", "C2")]
    [InlineData("islands", "C3")]
    [InlineData("plains", "C2")]
    public void EveryGeneratedBiome_HostsARun_EndingAtAFreeHideout(string biome, string chapter)
    {
        var tunes = CareerTunes.Default;
        var tiles = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", biome + ".json")), BiomeProfile.Named(biome));
        var sites = GeneratedSites.From(GeneratedWorld.Solve(tiles, 1)!);
        var hideouts = MissionGenerator.Hideouts(sites);
        Assert.Equal(biome == "plains", hideouts.Count > 0);
        float cone = MathF.Cos(Mathf.DegToRad(tunes.Contracts.TailConeDeg));
        int ended = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var spec = MissionGenerator.Generate(Contract(3, seed) with { Chapter = chapter }, sites, 1);
            Assert.True(spec != null, $"{biome} seed {seed} hosts a smuggling run");
            var route = spec!.Waypoints;
            float h = Mathf.DegToRad(spec.PlayerHeadingDeg);
            var forward = new Vector3(-MathF.Sin(h), 0f, -MathF.Cos(h));
            bool Free(Vector3 p)
            {
                var off = Flat(p - spec.PlayerStart);
                float d = off.Length(), from = Flat(p - route[0]).Length();
                return from <= tunes.Contracts.SiteReach && from >= tunes.Contracts.SiteSpacing && d >= tunes.Contracts.SpawnClearance && !(d < tunes.Contracts.TailConeDistance && -off.Dot(forward) > d * cone);
            }

            bool atHideout = hideouts.Any(p => p.X == route[^1].X && p.Z == route[^1].Z);
            Assert.True(atHideout || !hideouts.Any(Free), $"{biome} seed {seed} has a free hideout but ends elsewhere");
            ended += atHideout ? 1 : 0;
        }

        Assert.Equal(hideouts.Count > 0, ended > 0);
    }

    [ExtractedDataFact]
    public void TheSmuggleSeed_FliesThreeCheckpointsOnHawaii_FromTheMooring()
    {
        var harvested = CareerLandSites.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_land_sites.json"))
            .OnLand("C3", CareerSorties.HarvestSites("C3", TestZrdr.Root, TestZrdr.Chapter("C3"), TestZrdr.Mission));
        var offer = ContractBoard.FirstOffer(SmuggleSeed);
        var spec = CareerSorties.Generate("C3", offer, harvested, 1)!;
        Assert.Equal(("C3", JobType.Smuggling, 1), (offer.Chapter, offer.Job, offer.Threat));
        Assert.NotNull(spec.Zeppelin);
        Assert.Equal(3, spec.Waypoints.Count);
        Assert.Empty(spec.Targets);
        Assert.Equal(3, spec.Enemies.Count(e => e.Wave == EnemyWave.Reserve));
        Assert.Equal(spec.Enemies.Count, spec.Enemies.Count(e => e.Wave == EnemyWave.Reserve));
    }

    private static Contract Contract(int threat, ulong seed) =>
        new(1, JobType.Smuggling, EmployerKind.Broker, threat, 1000, 0, 5, seed);

    // A fresh gang that accepted its board's first smuggling run.
    private static (CareerState State, Contract Contract) Accepted()
    {
        var starters = new[] { 0, 1 }.Select(i => new CustomPlaneDef { Name = "Plane " + i, Airframe = 5, Engine = 1 });
        for (ulong seed = 1; ; seed++)
        {
            var state = CareerState.New("Smuggling Gang", seed, starters, CareerTunes.Default);
            if (state.Voyage.Board.Offers.FirstOrDefault(o => o.Job == JobType.Smuggling) is { } run)
            {
                state.Jobs.Accept(run.Id);
                return (state, run);
            }
        }
    }

    // Ten nets of ten points on an 800 m grid at 400 m altitude, 7.2 km square, as MissionGeneratorTests'.
    private static SiteCatalogue Grid() => SiteCatalogue.Build(Enumerable.Range(0, 10).Select(n => new AiNet
    {
        Id = n + 1,
        Name = $"Grid{n}",
        Nodes = Enumerable.Range(0, 10).Select(i => new AiNetNode(new Vector3(i * 800f, 400f, n * -800f), new float[0])).ToList(),
        Edges = Enumerable.Range(0, 9).Select(i => (i, i + 1)).ToList(),
    }), new SpawnPoint[0], new ZeppelinSite[0]);

    private static Vector3 Flat(Vector3 v) => v with { Y = 0f };
}
