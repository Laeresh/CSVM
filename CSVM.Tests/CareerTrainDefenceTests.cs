using System;
using System.IO;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Spec;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The train defence: a client's train runs its route on a generated world's rail under two raider waves. A port whose
/// biome has a train world converts a share of its offers on its own stream, each over one of those worlds. The sortie is won
/// as the train arrives and lost with its locomotive.</summary>
public class CareerTrainDefenceTests
{
    // Every --career-seed= a suite, a menu aid or a unit test pins, whose first offer must keep its job (CareerAirRaceTests' list).
    internal static readonly ulong[] PinnedSeeds =
    {
        0, 1, 3, 5, 7, 8, 9, 10, 15, 32, 1086, 42, 46, 47, 50, 51, 63, 70, 108, 129, 136, 166, 179, 183, 284, 360, 399, 598, 623, 656, 2963, 1707, 2198,
        7711, 7717, 14136, 41414, 51234, 0xFAC7, 0x0B7_1095, 0x0badcafe0bad1dea, 0x1A0_3A4, 0x1E6_E2D5, 0x2E_99, 0x4A_01, 0x4A_03, 0x4A_06,
        0x57A, 0x7A_3E1, 0xA2, 0xA3, 0xA4, 0xA5, 0xA8, 0xB16, 0xC21, 0xC22, 0xC23, 0xC38, 0xC39, 0xC4A7, 0xC5_2026, 0xfeedfacecafebeef,
        0xDEF, 0xB0A2D, 0x462,
    };

    private static readonly TrainRun Run = new(1000f, 9000f, new Vector3(500f, 120f, -300f), new Vector3(6500f, 140f, 2000f));

    [Fact]
    public void ACareerJobFlag_TurnsTheSeedsFirstOffer_IntoATrainJob_OnlyOverATrainWorld()
    {
        var first = ContractBoard.FirstOffer(1);
        Contract Flown(params string[] args) => CareerSorties.ContractFor(SessionSpec.Parse(args).World)!.Value.Contract;

        var defence = Flown("--career-seed=1", "--career-job=train-defence", "--stage=generated:appalachia,1");
        Assert.Equal(first with { Job = JobType.TrainDefence, Generated = new GeneratedStage("appalachia", 1, false) }, defence);
        Assert.Equal(JobType.TrainAttack, Flown("--career-seed=1", "--career-job=train-attack", "--stage=generated:appalachia,1").Job);

        // No train world, no flag, or no such job: the plain offer.
        Assert.Equal(first, Flown("--career-seed=1", "--career-job=train-defence"));
        Assert.Equal(first, Flown("--career-seed=1", "--career-job=train-defence", "--stage=generated:islands,1"));
        Assert.Equal(first, Flown("--career-seed=1", "--career-job=nonsense", "--stage=generated:appalachia,1"));
        Assert.Equal(first, Flown("--career-seed=1", "--stage=generated:appalachia,1"));
    }

    [Fact]
    public void TheBoard_ConvertsOnItsOwnStream_OnlyWhereTheBiomeHasATrainWorld_AndEveryOtherOfferRollsAsBefore()
    {
        var tunes = CareerTunes.Default with { Contracts = CareerTunes.Default.Contracts with { PirateEmployerChance = 0, AirRaceChance = 0 } };
        var before = tunes with { Contracts = tunes.Contracts with { TrainDefenceChance = 0 } };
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
                    if (b.Job != JobType.TrainDefence)
                    {
                        Assert.Equal(a, b);
                        continue;
                    }

                    // A neighbour offer (id below 0) is rolled at the region's generated port.
                    var rolledAt = b.Id > 0 ? port : CareerPorts.All.First(p => p.Region == port.Region && p.Biome != null);
                    Assert.True(CareerDice.For(seed * 7919, ContractBoard.TrainDefenceStream, a.Id).Unit(0) < tunes.Contracts.TrainDefenceChance);
                    Assert.Equal((a.Id, a.Employer, a.Threat, a.Seed, a.Chapter), (b.Id, b.Employer, b.Threat, b.Seed, b.Chapter));
                    Assert.Contains(b.Generated, TrainWorlds.WorldsOf(rolledAt.Biome!));
                    Assert.Equal(tunes.Contracts.ClientDefenceFeeFactor, tunes.Contracts.FeeFactor(b.Job));
                }

                bool railed = port.Biome != null && TrainWorlds.WorldsOf(port.Biome).Count > 0;
                open += railed ? now.Offers.Count(o => o.Id > 0 && o.Job is not (JobType.Recon or JobType.Smuggling or JobType.Rescue)) : 0;
                trains += now.Offers.Count(o => o.Id > 0 && o.Job == JobType.TrainDefence);
            }
        }

        Assert.InRange((double)trains / open, tunes.Contracts.TrainDefenceChance - 0.03, tunes.Contracts.TrainDefenceChance + 0.03);
    }

    [Fact]
    public void EveryPinnedSeed_KeepsItsFirstOffer_SinceTheStartPortHasNoTrainWorld()
    {
        Assert.Null(CareerPorts.Start.Biome);
        var always = CareerTunes.Default with { Contracts = CareerTunes.Default.Contracts with { AirRaceChance = 0, TrainDefenceChance = 1 } };
        Assert.All(PinnedSeeds, seed =>
        {
            var board = new ContractBoard();
            board.Refresh(seed, 1, always);
            Assert.Equal(ContractBoard.FirstOffer(seed), board.Offers[0]);
        });
    }

    [Fact]
    public void OnlyAChapterARailedBiomeBorrows_FliesIt_AndTheIslandsHaveNoTrainWorld()
    {
        Assert.Empty(TrainWorlds.WorldsOf("islands"));
        Assert.False(CareerSorties.CanFly(BiomeProfile.Named("islands")!.Chapter, JobType.TrainDefence));
        foreach (string biome in new[] { "plains", "desert", "appalachia" })
        {
            Assert.NotEmpty(TrainWorlds.WorldsOf(biome));
            Assert.True(CareerSorties.CanFly(BiomeProfile.Named(biome)!.Chapter, JobType.TrainDefence));
        }

        Assert.Equal(new MissionObjective(ObjectiveKind.TrainSafe, true), CareerBriefing.Primary(JobType.TrainDefence));
        Assert.Equal("Train defence", CareerBriefing.Title(JobType.TrainDefence));
        Assert.False(ContractModifiers.AmbushSuits(JobType.TrainDefence));
        Assert.False(CareerTunes.Default.Contracts.BonusSuits(BonusKind.UnderTime, JobType.TrainDefence));
    }

    [Fact]
    public void ItsSpec_IsARaidOnTheTrainsStart_ItsSafetyTheOnePrimary()
    {
        var contract = Contract(3, 11);
        var bare = SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>());
        Assert.Null(MissionGenerator.Generate(contract, bare, 1));

        ulong asked = 0;
        var spec = MissionGenerator.Generate(contract, bare.WithTrain(seed => { asked = seed; return Run; }), 1)!;
        Assert.Equal(contract.Seed, asked);
        Assert.Equal(Run, spec.Train);
        Assert.Equal(new[] { new MissionObjective(ObjectiveKind.TrainSafe, true) }, spec.Objectives);
        Assert.Equal((Run.Start.X, Run.Start.Z), (spec.Centre.X, spec.Centre.Z));
        Assert.Contains(spec.Enemies, e => e.Wave == EnemyWave.Initial);
        Assert.Contains(spec.Enemies, e => e.Wave == EnemyWave.Reserve);
        Assert.True(MissionGenerator.IsRaid(JobType.TrainDefence));

        var lines = CareerBriefing.Lines(spec);
        Assert.StartsWith("Train defence, threat 3 of 5: raiders are after the client's train on its run of 8.0 km", lines[0], StringComparison.Ordinal);
        Assert.Contains("Primary: keep the client's locomotive running until the train reaches the end of its run or every raider is down.", lines);
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void AListedWorldsCatalogue_GivesTheContractsRoute_ItsStartClippedToTheLongestRun()
    {
        var tiles = SeamTiles.Parse(File.ReadAllText(Path.Combine(BiomeProfile.Folder, "appalachia.json")), BiomeProfile.Named("appalachia")!);
        var grid = GeneratedWorld.Solve(tiles, 1)!;
        var contract = Contract(2, 5) with { Generated = new GeneratedStage("appalachia", 1, false) };
        var spec = MissionGenerator.Generate(contract, GeneratedSites.From(grid), 1)!;
        float most = CareerTunes.Default.TrainRunMostMinutes * 60f * Train.Speed;
        Assert.Equal(Train.Run(grid, contract.Seed, most), spec.Train);

        // Every contract seed's run ends where its route does and lasts the route or the longest run, whichever is shorter.
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var (from, to) = Train.Route(grid, seed)!.Value;
            var run = Train.Run(grid, seed, most)!.Value;
            Assert.Equal(to, run.To);
            Assert.Equal(Math.Min(Math.Abs(to - from), most), Math.Abs(run.To - run.From), 2);
            Assert.Equal(Math.Sign(to - from), Math.Sign(run.To - run.From));
            Assert.True(Math.Abs(run.To - run.From) >= Train.ShortestRoute);
        }
    }

    [Fact]
    public void ARunLastsFourToEightMinutes_BarTheShortestRoutes()
    {
        var tunes = CareerTunes.Default;
        Assert.Equal((4f, 8f), (tunes.TrainRunLeastMinutes, tunes.TrainRunMostMinutes));
        Assert.InRange(Train.ShortestRoute / Train.Speed / 60f, 3f, tunes.TrainRunLeastMinutes);
    }

    [Fact]
    public void TheTrainArriving_WinsIt_AndNotAStepBefore()
    {
        bool arrived = false;
        var director = Director(() => (arrived, false));
        director.Step(60f);
        Assert.Null(director.Ending);

        arrived = true;
        director.Step(1f);
        Assert.True(director.Ending is { PrimaryMet: true, CaptainDown: false, Quit: false } ending && !ending.Result.HullLost);
    }

    [Fact]
    public void WithNoRaiderSpecced_OnlyArrivalWinsIt()
    {
        // Every raider down meets the primary only where some raider flew: an empty opposition is not a cleared one.
        var director = Director(() => (false, false));
        director.Step(600f);
        Assert.Null(director.Ending);
    }

    [Fact]
    public void ADeadLocomotive_LosesItUnpaid_AndSoDoesNoTrainAtAll()
    {
        bool stopped = false;
        var director = Director(() => (false, stopped));
        director.Step(30f);
        Assert.Null(director.Ending);

        stopped = true;
        director.Step(1f);
        Assert.True(director.Ending is { PrimaryMet: false, CaptainDown: false } ending && ending.Result.HullLost);

        var none = Director(null);
        none.Step(1f);
        Assert.True(none.Ending is { PrimaryMet: false } lost && lost.Result.HullLost);
    }

    private static Contract Contract(int threat, ulong seed) =>
        new(0, JobType.TrainDefence, EmployerKind.Corporation, threat, 1000, 0, 0, seed, "C2", Generated: new GeneratedStage("plains", 1, false));

    // A train defence stepped with no engine: its train's state is the test's, and no raider flies.
    private static CareerDirector Director(Func<(bool Arrived, bool Stopped)>? train)
    {
        var contract = Contract(3, 7);
        var director = new CareerDirector(SessionSpec.Parse(new[] { "--career-seed=7" }).World, new ProbeSpec(), contract, new MissionSpec
        {
            Job = JobType.TrainDefence,
            Threat = 3,
            Seed = contract.Seed,
            Centre = Vector3.Zero,
            PlayerStart = Vector3.Zero,
            PlayerHeadingDeg = 0f,
            WingmanSeats = 0,
            Enemies = Array.Empty<EnemyFlight>(),
            Targets = Array.Empty<TargetPlacement>(),
            Objectives = new[] { new MissionObjective(ObjectiveKind.TrainSafe, true) },
            ReserveTrigger = ReserveTrigger.HalfFirstWaveDown,
            ReserveDelaySeconds = 120,
            Budget = 0,
            Spent = 0,
            Train = Run,
        }, SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>()));
        director.Site.TrainState = train;
        return director;
    }
}
