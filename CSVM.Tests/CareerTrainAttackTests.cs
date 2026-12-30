using System;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Spec;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The train attack: an enemy train runs its route on a generated world's rail under an assault's escort, a flak gun
/// aboard. A port whose biome has a train world converts a share of its offers on its own stream, each over one of those worlds.
/// The sortie is won as the locomotive dies and lost as the train arrives.</summary>
public class CareerTrainAttackTests
{
    private static readonly TrainRun Run = new(1000f, 7000f, new Vector3(500f, 120f, -300f), new Vector3(6500f, 140f, 2000f));

    [Fact]
    public void TheBoard_ConvertsOnItsOwnStream_OnlyWhereTheBiomeHasATrainWorld_AndEveryOtherOfferRollsAsBefore()
    {
        var tunes = CareerTunes.Default with { Contracts = CareerTunes.Default.Contracts with { PirateEmployerChance = 0, AirRaceChance = 0 } };
        var before = tunes with { Contracts = tunes.Contracts with { TrainAttackChance = 0 } };
        int open = 0, trains = 0;
        foreach (var port in CareerPorts.All)
        {
            for (ulong seed = 1; seed <= 40; seed++)
            {
                var (now, then) = (new ContractBoard(port), new ContractBoard(port));
                now.Refresh(seed * 7919, 1, tunes);
                then.Refresh(seed * 7919, 1, before);
                Assert.Equal(then.Offers.Select(o => o.Id), now.Offers.Select(o => o.Id));
                foreach (var (a, b) in then.Offers.Zip(now.Offers))
                {
                    if (b.Job != JobType.TrainAttack)
                    {
                        Assert.Equal(a, b);
                        continue;
                    }

                    // A neighbour offer (id below 0) is rolled at the region's generated port.
                    var rolledAt = b.Id > 0 ? port : CareerPorts.All.First(p => p.Region == port.Region && p.Biome != null);
                    Assert.True(CareerDice.For(seed * 7919, ContractBoard.TrainAttackStream, a.Id).Unit(0) < tunes.Contracts.TrainAttackChance);
                    Assert.Equal((a.Id, a.Employer, a.Threat, a.Seed, a.Chapter), (b.Id, b.Employer, b.Threat, b.Seed, b.Chapter));
                    Assert.Contains(b.Generated, TrainWorlds.WorldsOf(rolledAt.Biome!));
                }

                bool railed = port.Biome != null && TrainWorlds.WorldsOf(port.Biome).Count > 0;
                open += railed ? now.Offers.Count(o => o.Id > 0 && o.Job is not (JobType.Recon or JobType.Smuggling or JobType.Rescue or JobType.TrainDefence)) : 0;
                trains += now.Offers.Count(o => o.Id > 0 && o.Job == JobType.TrainAttack);
            }
        }

        Assert.InRange((double)trains / open, tunes.Contracts.TrainAttackChance - 0.03, tunes.Contracts.TrainAttackChance + 0.03);
    }

    [Fact]
    public void EveryPinnedSeed_KeepsItsFirstOffer_SinceTheStartPortHasNoTrainWorld()
    {
        Assert.Null(CareerPorts.Start.Biome);
        var always = CareerTunes.Default with { Contracts = CareerTunes.Default.Contracts with { AirRaceChance = 0, TrainDefenceChance = 0, TrainAttackChance = 1 } };
        Assert.All(CareerTrainDefenceTests.PinnedSeeds, seed =>
        {
            var board = new ContractBoard();
            board.Refresh(seed, 1, always);
            Assert.Equal(ContractBoard.FirstOffer(seed), board.Offers[0]);
        });
    }

    [Fact]
    public void OnlyAChapterARailedBiomeBorrows_FliesIt_AndItReadsAsAnAttack()
    {
        Assert.False(CareerSorties.CanFly(BiomeProfile.Named("islands")!.Chapter, JobType.TrainAttack));
        foreach (string biome in new[] { "plains", "desert", "appalachia" })
        {
            Assert.True(CareerSorties.CanFly(BiomeProfile.Named(biome)!.Chapter, JobType.TrainAttack));
        }

        Assert.Equal(new MissionObjective(ObjectiveKind.StopTrain, true), CareerBriefing.Primary(JobType.TrainAttack));
        Assert.Equal("Train attack", CareerBriefing.Title(JobType.TrainAttack));
        Assert.False(MissionGenerator.IsRaid(JobType.TrainAttack));
        Assert.Contains(JobType.TrainAttack, Factions.RivalJobs);
        Assert.All(Factions.Shipped.All.Where(f => f.Jobs.Contains(JobType.ZeppelinAssault) || f.Jobs.Contains(JobType.CargoRaid)),
            f => Assert.Contains(JobType.TrainAttack, f.Jobs));
    }

    [Fact]
    public void ItsSpec_IsAnAssaultsEscortOnTheTrainsStart_ItsGunBought_ItsStopTheOnePrimary()
    {
        var tunes = CareerTunes.Default;
        var bare = SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>());
        Assert.Null(MissionGenerator.Generate(Contract(3, 11), bare, 1));

        for (int threat = 1; threat <= 5; threat++)
        {
            var contract = Contract(threat, 11);
            ulong asked = 0;
            var spec = MissionGenerator.Generate(contract, bare.WithTrain(seed => { asked = seed; return Run; }), 1)!;
            Assert.Equal(contract.Seed, asked);
            Assert.Equal(Run, spec.Train);
            Assert.Null(spec.EnemyZeppelin);
            Assert.Equal(new[] { new MissionObjective(ObjectiveKind.StopTrain, true) }, spec.Objectives);
            Assert.Equal((Run.Start.X, Run.Start.Z), (spec.Centre.X, spec.Centre.Z));
            var escort = spec.Enemies.Where(e => e.Wave == EnemyWave.Initial).ToList();
            Assert.True(escort.Count >= threat + tunes.Contracts.MinHullEscortOverThreat, $"threat {threat}: {escort.Count} escorts");
            Assert.All(escort, e => Assert.InRange(new Vector2(e.Position.X - Run.Start.X, e.Position.Z - Run.Start.Z).Length(), 0f, tunes.DefenderRing + 1f));
            Assert.True(spec.Spent >= tunes.Contracts.FlakBatteryValue + escort.Sum(e => e.Value));
            Assert.Empty(spec.Targets);
        }

        var lines = CareerBriefing.Lines(MissionGenerator.Generate(Contract(3, 11), bare.WithTrain(_ => Run), 1)!);
        Assert.StartsWith("Train attack, threat 3 of 5: stop the enemy train on its run of 6.0 km, about 7 minutes.", lines[0], StringComparison.Ordinal);
        Assert.Contains("Primary: destroy the enemy train's locomotive before the train reaches the end of its run.", lines);
    }

    [Fact]
    public void TheLocomotiveDying_WinsIt_AndNotAStepBefore()
    {
        bool stopped = false;
        var director = Director(() => (false, stopped));
        director.Step(60f);
        Assert.Null(director.Ending);

        stopped = true;
        director.Step(1f);
        Assert.True(director.Ending is { PrimaryMet: true, CaptainDown: false, Quit: false } ending && !ending.Result.HullLost);
    }

    [Fact]
    public void TheTrainArriving_LosesIt_AndSoDoesNoTrainAtAll()
    {
        bool arrived = false;
        var director = Director(() => (arrived, false));
        director.Step(30f);
        Assert.Null(director.Ending);

        arrived = true;
        director.Step(1f);
        Assert.True(director.Ending is { PrimaryMet: false, CaptainDown: false } ending && !ending.Result.HullLost);

        var none = Director(null);
        none.Step(1f);
        Assert.True(none.Ending is { PrimaryMet: false } lost && !lost.Result.HullLost);
    }

    private static Contract Contract(int threat, ulong seed) =>
        new(0, JobType.TrainAttack, EmployerKind.Nation, threat, 1000, 0, 0, seed, "C2", Generated: new GeneratedStage("plains", 1, false));

    // A train attack stepped with no engine: its train's state is the test's, and no escort flies.
    private static CareerDirector Director(Func<(bool Arrived, bool Stopped)>? train)
    {
        var contract = Contract(3, 7);
        var director = new CareerDirector(SessionSpec.Parse(new[] { "--career-seed=7" }).World, new ProbeSpec(), contract, new MissionSpec
        {
            Job = JobType.TrainAttack,
            Threat = 3,
            Seed = contract.Seed,
            Centre = Vector3.Zero,
            PlayerStart = Vector3.Zero,
            PlayerHeadingDeg = 0f,
            WingmanSeats = 0,
            Enemies = Array.Empty<EnemyFlight>(),
            Targets = Array.Empty<TargetPlacement>(),
            Objectives = new[] { new MissionObjective(ObjectiveKind.StopTrain, true) },
            ReserveTrigger = ReserveTrigger.TimeElapsed,
            ReserveDelaySeconds = 120,
            Budget = 0,
            Spent = 0,
            Train = Run,
        }, SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>()));
        director.Site.TrainState = train;
        return director;
    }
}
