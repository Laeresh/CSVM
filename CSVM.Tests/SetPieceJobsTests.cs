using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Spec;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>Career jobs about a set piece: which offers are, and that the piece travels with the contract. Then the sortie each
/// makes over a world that holds it. Engine-free.</summary>
public class SetPieceJobsTests
{
    private static readonly JobType[] Jobs = { JobType.Strike, JobType.GroundDefence, JobType.Recon, JobType.Patrol };

    private readonly ITestOutputHelper _out;

    public SetPieceJobsTests(ITestOutputHelper output) => _out = output;

    public static TheoryData<string, SetPieceKind> Quick => new()
    {
        { "appalachia", SetPieceKind.Dam },
        { "islands", SetPieceKind.Harbour },
        { "desert", SetPieceKind.Harbour },
        { "plains", SetPieceKind.Fort },
        { "plains", SetPieceKind.Ruin },
    };

    /// <summary>The chance is met, only the jobs a piece fits are about one, and the port's other worlds stay as rolled.</summary>
    [Theory]
    [InlineData("bluefield")]
    [InlineData("waimea")]
    [InlineData("amarillo")]
    [InlineData("barstow")]
    public void AShareOfTheOffersIsAboutAPieceItsWorldHolds(string portId)
    {
        var (port, tunes) = (CareerPorts.All.Single(p => p.Id == portId), CareerTunes.Default);
        foreach (var job in Jobs)
        {
            var worlds = Enumerable.Range(1, 2000).Select(s => (Seed: (ulong)s, World: ContractBoard.WorldOf(port, job, (ulong)s, tunes)!)).ToList();
            var about = worlds.Where(w => w.World.Piece != null).ToList();
            Assert.InRange(about.Count / 2000.0, tunes.Contracts.SetPieceChance - 0.04, tunes.Contracts.SetPieceChance + 0.04);
            Assert.All(about, w => Assert.Contains(w.World, SetPieceWorlds.WorldsOf(w.World.Piece!.Value, port.Biome!)));
            Assert.All(worlds.Except(about), w => Assert.Equal(port.StageFor(w.Seed, tunes), w.World));
            Assert.Equal(SetPieceWorlds.KindsOf(job).Where(k => SetPieceWorlds.WorldsOf(k, port.Biome!).Count > 0).Order(), about.Select(w => w.World.Piece!.Value).Distinct().Order());
        }

        Assert.All(Enumerable.Range(1, 200), s => Assert.Null(ContractBoard.WorldOf(port, JobType.Bounty, (ulong)s, tunes)!.Piece));
    }

    /// <summary>The share changes an offer's world alone: its job, terms, fee and every other offer stay as rolled.
    /// A tip is about no piece.</summary>
    [Fact]
    public void TheShareMovesNothingOnABoardButTheWorlds()
    {
        var (tunes, without) = (CareerTunes.Default, CareerTunes.Default with { Contracts = CareerTunes.Default.Contracts with { SetPieceChance = 0 } });
        int moved = 0;
        foreach (var port in CareerPorts.All)
        {
            for (ulong seed = 1; seed <= 40; seed++)
            {
                var (now, then) = (new ContractBoard(port), new ContractBoard(port));
                for (int day = 1; day <= 9; day += 4)
                {
                    now.Refresh(seed * 7919, day, tunes);
                    then.Refresh(seed * 7919, day, without);
                    Assert.All(then.Offers.Concat(now.Offers.Where(o => o.Tip)), o => Assert.Null(o.Generated?.Piece));
                    Assert.Equal(then.Offers.Select(o => o with { Generated = null }), now.Offers.Select(o => o with { Generated = null }));
                    Assert.All(now.Offers.Zip(then.Offers).Where(o => o.First.Generated?.Piece == null), o => Assert.Equal(o.Second.Generated, o.First.Generated));
                    moved += now.Offers.Count(o => o.Generated?.Piece != null);
                }
            }
        }

        _out.WriteLine($"{moved} offers are about a piece");
        Assert.True(moved > 0);
    }

    [Fact]
    public void ThePieceIsKeptByTheSave()
    {
        var stage = new GeneratedStage("plains", 11, false, Piece: SetPieceKind.Fort);
        var state = Gang();
        state.Jobs.ActiveContract = new Contract(3, JobType.Strike, EmployerKind.Broker, 2, 0, 1, 5, 99, "C1", Generated: stage);
        Assert.Equal(stage, CareerStore.Deserialize(CareerStore.Serialize(state))!.Jobs.ActiveContract!.Generated);
    }

    [Fact]
    public void TheFlagNamesThePieceOfTheLaunchesWorld()
    {
        Contract? Flown(params string[] args)
        {
            var spec = SessionSpec.Parse(new[] { "--mute", "--career-contract-seed=5" }.Concat(args).ToArray());
            return CareerSorties.ContractFor(spec.World)?.Contract;
        }

        Assert.Equal(SetPieceKind.Fort, Flown("--career-job=strike", "--stage=generated:plains,11", "--career-piece=fort")!.Generated!.Piece);
        Assert.Equal(SetPieceKind.Ruin, Flown("--career-job=recon", "--stage=generated:plains,11", "--career-piece=Ruin")!.Generated!.Piece);
        Assert.Null(SessionSpec.Parse(new[] { "--career-piece=castle" }).World.CareerPiece);
        Assert.Null(SessionSpec.Parse(new[] { "--career-piece=1" }).World.CareerPiece);

        // A job the piece has nothing for, and a world without it, fly no piece.
        Assert.Null(Flown("--career-job=strike", "--stage=generated:plains,11", "--career-piece=ruin")?.Generated?.Piece);
        Assert.Null(Flown("--career-job=strike", "--stage=generated:plains,1", "--career-piece=fort")?.Generated?.Piece);
    }

    [Theory]
    [MemberData(nameof(Quick))]
    public void EachJobFliesAtThePiece(string biome, SetPieceKind kind) => Check(biome, SetPieceWorlds.WorldsOf(kind, biome).Take(1), kind);

    /// <summary>Every world of the table, for each job its pieces fit.</summary>
    [Theory]
    [Trait("Tier", "Release")]
    [InlineData("appalachia")]
    [InlineData("islands")]
    [InlineData("desert")]
    [InlineData("plains")]
    public void EveryWorldOfTheTableFliesEveryJob(string biome)
    {
        foreach (var kind in Enum.GetValues<SetPieceKind>())
        {
            Check(biome, SetPieceWorlds.WorldsOf(kind, biome), kind);
        }
    }

    /// <summary>The pieces' stories: their slots are ones the game fills, they state no number, and a story comes out whole.</summary>
    [Fact]
    public void EachPieceHasStoriesOfItsOwnForItsJobs()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_prose.json")));
        var (slots, tails) = (new[] { "employer", "target", "target_epithet", "place", "port", "fee", "ruin" }, new[] { "direction", "target", "place", "ruin" });
        var state = Gang();
        foreach (var kind in Enum.GetValues<SetPieceKind>())
        {
            foreach (var job in Jobs.Where(j => SetPieceWorlds.KindsOf(j).Contains(kind)))
            {
                var cell = doc.RootElement.GetProperty("pieces").GetProperty(kind.ToString()).GetProperty(job.ToString());
                foreach (var (part, known) in new[] { ("story", slots), ("tail", tails) })
                {
                    var texts = cell.GetProperty(part).EnumerateArray().Select(t => t.GetString()!).ToList();
                    Assert.True(texts.Count >= 2);
                    Assert.All(texts, t => Assert.All(Regex.Matches(t, "\\{(\\w+)\\}"), m => Assert.Contains(m.Groups[1].Value, known)));
                    Assert.All(texts, t => Assert.DoesNotContain(t, char.IsDigit));
                }
            }
        }

        foreach (var port in CareerPorts.All.Where(p => p.Biome != null))
        {
            foreach (var kind in Enum.GetValues<SetPieceKind>().Where(k => SetPieceWorlds.WorldsOf(k, port.Biome!).Count > 0))
            {
                foreach (var job in Jobs.Where(j => SetPieceWorlds.KindsOf(j).Contains(kind)))
                {
                    var about = Offer(port, job, kind);
                    string story = CareerProse.Shipped.Story(state, about, about.Fee)!, tail = CareerProse.Shipped.Tail(about, new Vector3(0f, 0f, -1000f), "Kid Malone")!;
                    Assert.All(new[] { story, tail }, t => Assert.True(t.Length > 20 && !t.Contains('{') && char.IsUpper(t[0]), t));
                    _out.WriteLine($"{port.Id} {kind} {job}: {story} | {tail}");
                }
            }
        }
    }

    private static CareerState Gang() =>
        CareerState.New("Set Piece Gang", 1, new[] { new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1 } });

    // The port's first offer of the job about the piece, as the board rolls it.
    private static Contract Offer(Port port, JobType job, SetPieceKind kind)
    {
        var stage = SetPieceWorlds.WorldsOf(kind, port.Biome!)[0];
        return ContractBoard.FirstOffer(7) with { Job = job, Generated = stage };
    }

    private static void Flies(MissionSpec spec, LandmarkSite mark, GeneratedWorld.Grid grid, GeneratedStage stage, string at)
    {
        var kind = stage.Piece!.Value;
        Assert.Equal(SetPieceWorlds.PlaceOf(stage), spec.Place);
        float Off(Vector3 p) => new Vector2(p.X - mark.Position.X, p.Z - mark.Position.Z).Length();
        switch (spec.Job)
        {
            case JobType.Recon:
                Assert.Contains(spec.Waypoints, w => Off(w) < 1f);
                break;
            case JobType.Patrol:
                Assert.True(Off(spec.Centre) < 1f, $"{at}: the patrol's middle lies {Off(spec.Centre):0} m off");
                var first = spec.Enemies.Where(e => e.Wave == EnemyWave.Initial).ToList();
                Assert.All(first, e => Assert.True(Off(e.Position) < 2f * GeneratedSites.ElevatorRing, $"{at}: an enemy starts {Off(e.Position):0} m off"));
                Assert.True(first.Select(e => e.Position).Distinct().Count() >= Math.Min(first.Count, 6), $"{at}: {first.Count} enemies start on one another");
                break;
            default:
                var camp = Assert.NotNull(spec.Settlement);
                Assert.Equal(GeneratedSites.KindOf(kind), camp.Kind);
                var models = grid.Objects.Where(o => o.Kind == SeamTiles.TileObject.ModelKind).Select(o => (Root: $"pm_{o.Name}_0", o.Name, o.Position)).ToList();
                var works = models.Where(o => Site.InCamp(camp, o.Root, o.Position)).ToList();
                Assert.True(works.Count >= 3, $"{at}: {works.Count} targets");
                Assert.All(works, w => Assert.False(GeneratedModels.Stands(w.Name), $"{at}: {w.Name} takes no damage"));
                Assert.Equal(works.Select(w => w.Name).Distinct().Count(), works.Select(w => Site.TargetLine(w.Root)).Distinct().Count());
                Assert.DoesNotContain(works, w => Site.TargetLine(w.Root) == "career_flight.pirate_base");
                Assert.Equal(kind == SetPieceKind.Fort ? 8 : 0, models.Count(o => Site.IsFortGun(camp, o.Root, o.Position)));

                // The placed flak is the only target of the spec, and none stands at a fort.
                Assert.All(spec.Targets, t => Assert.Equal(MissionGenerator.FlakPrefab, t.Prefab));
                Assert.Equal(kind == SetPieceKind.Fort, spec.Targets.Count == 0);
                Assert.Contains(CareerBriefing.Lines(spec), l => l.Contains(kind.ToString(), StringComparison.OrdinalIgnoreCase));
                break;
        }

        Assert.All(CareerBriefing.Lines(spec), l => Assert.DoesNotContain("career_", l, StringComparison.Ordinal));
        Assert.DoesNotContain(CareerBriefing.Lines(spec), l => l.Contains("Targets: ,", StringComparison.Ordinal) || l.Contains("  ", StringComparison.Ordinal));
    }

    private void Check(string biome, IEnumerable<GeneratedStage> stages, SetPieceKind kind)
    {
        var tiles = RailedWorlds.Tiles(biome);
        foreach (var (stage, plain) in stages.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(s => (s, GeneratedWorld.Solve(tiles, s.Seed, null, s.Coast)!)))
        {
            var sites = GeneratedSites.From(plain);
            string at = $"{biome} {stage.Seed}{(stage.Coast ? " coast" : "")} {kind}";
            var mark = Assert.Single(sites.Landmarks, l => l.Kind == GeneratedSites.KindOf(kind));
            var middle = Assert.Single(plain.SetPieces, p => p.Kind == kind).Box;
            Assert.True(middle.HasPoint(new Vector2(mark.Position.X, mark.Position.Z)), $"{at}: the landmark is off the piece");
            Assert.True(mark.Route != null, $"{at}: no circuit");

            foreach (var job in Jobs.Where(j => SetPieceWorlds.KindsOf(j).Contains(kind)))
            {
                foreach (ulong seed in new ulong[] { 1, 2, 3 })
                {
                    var contract = new Contract(0, job, EmployerKind.Broker, 3, 0, 0, 0, seed, plain.Profile.Chapter, Generated: stage);
                    Assert.Empty(GeneratedSites.PinsFor(contract, tiles, stage.Coast, stage.Seed));
                    var spec = CareerSorties.Generate(plain.Profile.Chapter, contract, sites, 1);
                    Assert.True(spec != null, $"{at}: no {job} for seed {seed}");
                    Flies(spec!, mark, plain, stage, $"{at} {job} {seed}");
                }
            }
        }
    }
}
