using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Phase 4 B17: a contract's rolled ambush becomes a wave bought on top of the budget. Its
/// draws are its own stream's, so the rest of the sortie is the one generated without it. A duel and a
/// base or client defence never roll one.</summary>
public class CareerAmbushTests
{
    // career-ambush's --career-seed=, the first board whose first offer is a patrol with an ambush.
    private const ulong SuiteAmbushSeed = 46;

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    // The gate suites' --career-seed= sorties and the contract seeds they fly the menu's way (strike 70,
    // weather patrol 3). None rolls an ambush.
    private static readonly ulong[] SuiteSeeds = { 70, 14136, 3, 9, 2963, 1086, 32, 10, 129, 47, 51 };
    private static readonly ulong[] SuiteContractSeeds = { 70, 3 };

    [Theory]
    [InlineData(JobType.Patrol)]
    [InlineData(JobType.Strike)]
    [InlineData(JobType.Bounty)]
    public void TheAmbush_IsAppended_OnTopOfTheBudget_LeavingEveryOtherEnemy(JobType job)
    {
        for (ulong seed = 1; seed <= 50; seed++)
        {
            var plain = MissionGenerator.Generate(Contract(job, 3, seed), Catalogue(), 1)!;
            var spec = MissionGenerator.WithAmbush(plain);
            var ambush = spec.Enemies.Where(e => e.Wave == EnemyWave.Ambush).ToList();

            Assert.Equal(plain.Enemies, spec.Enemies.Take(plain.Enemies.Count));
            Assert.Equal(spec.Enemies.Count - plain.Enemies.Count, ambush.Count);
            Assert.NotEmpty(ambush);
            Assert.Equal(plain.Budget + (Tunes.Contracts.AmbushThreatShift * Tunes.Contracts.BudgetPerSkull), spec.Budget);
            Assert.Equal(plain.Spent + ambush.Sum(e => e.Value), spec.Spent);
            Assert.True(ambush.Count == 1 || ambush.Sum(e => e.Value) <= Tunes.Contracts.AmbushThreatShift * Tunes.Contracts.BudgetPerSkull, $"seed {seed} overran its skull");
            Assert.Equal(plain.Objectives, spec.Objectives);
            Assert.Equal(plain.ReserveTrigger, spec.ReserveTrigger);
            Assert.Equal(MissionGenerator.WithAmbush(plain).Enemies, spec.Enemies);
            Assert.All(ambush, e =>
            {
                // Behind the flight, which starts there nosed at the centre, and above it.
                float back = new Vector2(e.Position.X - plain.PlayerStart.X, e.Position.Z - plain.PlayerStart.Z).Length();
                Assert.True(back <= 200f * ambush.Count, $"seed {seed}: {back:0} m off the flight's start");
                Assert.Equal(Mathf.Max(plain.PlayerStart.Y, plain.Centre.Y) + Tunes.Contracts.AmbushHeight, e.Position.Y, 1);
                Assert.Equal(MissionGenerator.HeadingTo(e.Position, plain.Centre), e.HeadingDeg, 2);
                Assert.Null(e.Route);
                Assert.False(e.Ace);
            });
        }
    }

    [Fact]
    public void TheGenerator_NeverBuysAnAmbush_OnItsOwn()
    {
        foreach (var job in new[] { JobType.Patrol, JobType.Strike, JobType.Bounty, JobType.Duel })
        {
            for (ulong seed = 1; seed <= 100; seed++)
            {
                Assert.DoesNotContain(MissionGenerator.Generate(Contract(job, 3, seed), Catalogue(), 1)!.Enemies, e => e.Wave == EnemyWave.Ambush);
            }
        }
    }

    [Fact]
    public void ADuelAndADefence_NeverRollAnAmbush_AndOtherJobsAtTheTunesChance()
    {
        foreach (var job in new[] { JobType.Duel, JobType.Defence, JobType.ClientDefence, JobType.Escort, JobType.GroundDefence })
        {
            Assert.False(ContractModifiers.AmbushSuits(job));
            Assert.All(Enumerable.Range(1, 2000), s => Assert.False(Roll(Contract(job, 3, (ulong)s)).Ambush));
        }

        foreach (var job in new[] { JobType.Patrol, JobType.Strike, JobType.Bounty, JobType.ZeppelinAssault })
        {
            double rate = Enumerable.Range(1, 4000).Count(s => Roll(Contract(job, 3, (ulong)s)).Ambush) / 4000.0;
            Assert.InRange(rate, Tunes.Contracts.ContractAmbushChance - 0.03, Tunes.Contracts.ContractAmbushChance + 0.03);
        }
    }

    [Fact]
    public void TheSuiteSeeds_RollNoAmbush_ButTheAmbushSuitesPatrol()
    {
        Assert.All(SuiteSeeds, s => Assert.False(Roll(ContractBoard.FirstOffer(s)).Ambush, $"seed {s}"));
        Assert.All(SuiteContractSeeds, s => Assert.False(Roll(Contract(JobType.Patrol, 3, s)).Ambush, $"contract seed {s}"));
        var first = Enumerable.Range(1, 1000).Select(s => (ulong)s)
            .First(s => ContractBoard.FirstOffer(s) is { Job: JobType.Patrol } c && Roll(c).Ambush);
        Assert.Equal(SuiteAmbushSeed, first);
    }

    private static ContractModifiers Roll(Contract contract) => ContractModifiers.Roll(contract, CareerWeather.None, Tunes);

    private static Contract Contract(JobType job, int threat, ulong seed) =>
        new(1, job, EmployerKind.Militia, threat, 1000, 0, 5, seed);

    // MissionGeneratorTests' three nets.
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
}
