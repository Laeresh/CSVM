using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.UI.Campaign;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The zeppelin assault (phase 4 B12): Instant Action's <c>multiplayer1zep</c> on every world,
/// flying its record's net on the enemy team with an escort. The hull down or captured (B13) is the
/// primary, its cannons a secondary.</summary>
public class CareerZeppelinAssaultTests
{
    // The suite's --career-seed= assault on C3: threat 3, five escorts and three reserves, near the mooring.
    private const ulong AssaultSeed = 32;

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    private readonly ITestOutputHelper _out;

    public CareerZeppelinAssaultTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void EveryWorldsBoard_OffersTheAssault_AtItsFee()
    {
        Assert.All(CareerPorts.All, port => Assert.True(CareerSorties.CanFly(port.World, JobType.ZeppelinAssault)));
        Assert.Equal(1.4, Tunes.Contracts.FeeFactor(JobType.ZeppelinAssault));
        var board = new ContractBoard();
        var offer = Enumerable.Range(1, 60).SelectMany(day =>
        {
            board.Refresh(0xB12, day, Tunes);
            var offers = board.Offers.ToList();
            board.Accept(offers[0].Id);
            return offers;
        }).First(o => o.Job == JobType.ZeppelinAssault);
        var (min, max) = Tunes.Contracts.FeeBand(offer.Threat);
        Assert.InRange(offer.Fee, min * 1.4 - 100, max * 1.4 + 100);
    }

    // B16's reservoir draw: appending the assault re-rolls a seed only into the assault, so every
    // pinned seed of the suites keeps its job.
    [Theory]
    [InlineData(14136UL, JobType.Patrol)]
    [InlineData(10UL, JobType.Patrol)]
    [InlineData(70UL, JobType.Strike)]
    [InlineData(3UL, JobType.Bounty)]
    [InlineData(129UL, JobType.Duel)]
    [InlineData(662UL, JobType.ClientDefence)]
    [InlineData(38UL, JobType.ClientDefence)]
    [InlineData(AssaultSeed, JobType.ZeppelinAssault)]
    public void TheSuitesSeeds_DrawTheirJobs(ulong seed, JobType job)
    {
        Assert.Equal(job, ContractBoard.FirstOffer(seed).Job);
    }

    [Fact]
    public void TheGenerator_FliesTheHullOnItsRecord_WithAnEscortBoughtFromTheRest()
    {
        var hull = Site(SiteCatalogue.ClientFallbackNode, "IA1") with { Position = new Vector3(-4078f, 1250f, -6624f) };
        var farPandora = Site(SiteCatalogue.PandoraNode, "M04") with { Position = new Vector3(40_000f, 130f, 0f) };
        var contract = Contract(3, 11);

        var spec = CareerSorties.Generate("C3", contract, Catalogue(farPandora, hull), 1)!;

        Assert.Equal(hull, spec.EnemyZeppelin);
        Assert.Equal(hull.Position, spec.Centre);
        Assert.Null(spec.Zeppelin);
        Assert.Null(spec.Client);
        Assert.Empty(spec.Targets);
        Assert.Equal(new[] { new MissionObjective(ObjectiveKind.DestroyZeppelin, true), new MissionObjective(ObjectiveKind.DestroyCannons, false) }, spec.Objectives);
        Assert.Equal(3 * Tunes.Contracts.BudgetPerSkull, spec.Budget);
        Assert.Equal(spec.Enemies.Sum(e => e.Value) + Tunes.Contracts.ZeppelinHullValue, spec.Spent);
        var escort = spec.Enemies.Where(e => e.Wave == EnemyWave.Initial).ToList();
        Assert.NotEmpty(escort);
        Assert.All(escort, e => Assert.Equal(Tunes.DefenderRing, new Vector2(e.Position.X - hull.Position.X, e.Position.Z - hull.Position.Z).Length(), 1f));
        Assert.Equal(spec.Enemies, CareerSorties.Generate("C3", contract, Catalogue(farPandora, hull), 1)!.Enemies);

        Assert.Null(MissionGenerator.Generate(contract, Catalogue(farPandora, Site("cargozep1", "M01")), 1));
    }

    [Fact]
    public void AThreatOneAssault_FliesTheEscortFloor_PastTheBudgetTheHullLeft()
    {
        var spec = MissionGenerator.Generate(Contract(1, 5), Catalogue(Site(SiteCatalogue.ClientFallbackNode, "IA1")), 1)!;

        // #433: the hull's cost leaves one plane's budget; the floor escorts it with one more than its one skull.
        Assert.Equal(1 + Tunes.Contracts.MinHullEscortOverThreat, spec.Enemies.Count(e => e.Wave == EnemyWave.Initial));
        Assert.Equal(Tunes.Contracts.ZeppelinHullValue + spec.Enemies.Sum(e => e.Value), spec.Spent);
    }

    [Fact]
    public void TheBriefingAndDebrief_NameTheAssault()
    {
        var spec = MissionGenerator.Generate(Contract(3, 11), Catalogue(Site(SiteCatalogue.ClientFallbackNode, "IA1")), 1)!;
        var lines = CareerBriefing.Lines(spec);
        _out.WriteLine(string.Join("\n", lines));

        Assert.StartsWith($"Zeppelin assault, threat 3 of 5: bring down the {spec.EnemyZeppelinName}.", lines[0]);
        Assert.Contains("Primary: bring the hull down or capture it.", lines);
        Assert.Contains("Secondary: destroy the zeppelin's cannons.", lines);
        Assert.Equal("Zeppelin assault", CareerBriefing.Title(JobType.ZeppelinAssault));
        Assert.Equal(ObjectiveKind.DestroyZeppelin, CareerBriefing.Primary(JobType.ZeppelinAssault).Kind);
        Assert.Equal((spec.EnemyZeppelin!.Value.Position.X, spec.EnemyZeppelin.Value.Position.Z), CareerSortieDraft.Marks(spec)[0]);
    }

    // Every world's IA1 authors the target with three cannons a side and a broadside range, on a route
    // the chapter's nets carry. The near threat 3 seeds are counted for the plan.
    [ExtractedDataTheory]
    [InlineData("C1")]
    [InlineData("C1B")]
    [InlineData("C1C")]
    [InlineData("C2")]
    [InlineData("C2B")]
    [InlineData("C3")]
    [InlineData("C4")]
    [InlineData("C5")]
    public void EachWorld_HasItsAssaultHull(string chapter)
    {
        var harvested = CareerSorties.HarvestSites(chapter, TestZrdr.Root, TestZrdr.Chapter(chapter), TestZrdr.Mission);
        var hull = harvested.Assault!.Value;
        var record = Zeppelins.Load(TestZrdr.Mission(chapter, hull.Mission)).Single(d => d.Node == hull.Node);
        var nets = AiNets.Load(TestZrdr.Chapter(chapter));

        int near = Enumerable.Range(1, 40).Count(seed => CareerSorties.Generate(chapter, Contract(3, (ulong)seed, chapter), harvested, 1)!.Zeppelin != null);
        _out.WriteLine($"{chapter}: {hull.Node} from {hull.Mission} at ({hull.Position.X:0},{hull.Position.Y:0},{hull.Position.Z:0}) on {hull.Net}, {record.LeftCannons.Count}+{record.RightCannons.Count} cannons, range {record.CannonFireRange}, {record.Engines.Count} engines, {record.NumHealthyRequired} of {record.Healthy.Count} bags; {near} of 40 near the mooring");
        Assert.Equal((SiteCatalogue.ClientFallbackNode, "IA1"), (hull.Node, hull.Mission));
        Assert.Equal((3, 3), (record.LeftCannons.Count, record.RightCannons.Count));
        Assert.True(record.CannonFireRange > 0f);
        Assert.Empty(record.Targets);
        Assert.NotNull(AiNets.ByName(nets, record.Net));
    }

    // #433: a struck prize boards at its crane's hook point or else its cargo bay, never at the hull's origin.
    // The generated stages borrow C2's and C3's hulls.
    [ExtractedDataTheory]
    [InlineData("C1")]
    [InlineData("C1B")]
    [InlineData("C1C")]
    [InlineData("C2")]
    [InlineData("C2B")]
    [InlineData("C3")]
    [InlineData("C4")]
    [InlineData("C5")]
    public void EachWorldsPrizes_CarryADock(string chapter)
    {
        var harvested = CareerSorties.HarvestSites(chapter, TestZrdr.Root, TestZrdr.Chapter(chapter), TestZrdr.Mission);
        var gamez = GameZ.Load(SessionPaths.ChapterGamez(TestData.ExtractedRoot!, chapter));
        IEnumerable<GameZNode> Under(GameZNode node) => node.Children.SelectMany(i => Under(gamez.Nodes[i]).Prepend(gamez.Nodes[i]));
        foreach (var prize in new[] { harvested.Assault!.Value, harvested.Cargo!.Value })
        {
            var docks = Under(gamez.FindByName(prize.Node)!).Select(n => n.Name)
                .Where(n => n.Equals("hookpoint", StringComparison.OrdinalIgnoreCase) || n.Equals(SiteCatalogue.CargoBayNode, StringComparison.OrdinalIgnoreCase)).ToList();
            _out.WriteLine($"{chapter}: {prize.Node} from {prize.Mission} docks at {string.Join(", ", docks)}");
            Assert.NotEmpty(docks);
        }
    }

    [ExtractedDataFact]
    public void TheSuitesSeed_IsANearThreatThreeAssaultOnHawaii()
    {
        var harvested = CareerSorties.HarvestSites("C3", TestZrdr.Root, TestZrdr.Chapter("C3"), TestZrdr.Mission);
        var offer = ContractBoard.FirstOffer(AssaultSeed);
        var spec = CareerSorties.Generate("C3", offer, harvested, 1)!;

        Assert.Equal(("C3", JobType.ZeppelinAssault, 3), (offer.Chapter, offer.Job, offer.Threat));
        Assert.Equal(SiteCatalogue.PandoraNode, spec.Zeppelin?.Node);
        Assert.Equal(SiteCatalogue.ClientFallbackNode, spec.EnemyZeppelin?.Node);
        Assert.Contains(spec.Enemies, e => e.Wave == EnemyWave.Reserve);
    }

    private static Contract Contract(int threat, ulong seed, string chapter = "C3") =>
        new(0, JobType.ZeppelinAssault, EmployerKind.Nation, threat, 1000, 0, 0, seed, chapter);

    private static ZeppelinSite Site(string node, string mission, string? team = null) =>
        new(new Vector3(500f, 300f, -500f), 90f, node + "Net", node, mission, team);

    private static SiteCatalogue Catalogue(params ZeppelinSite[] zeppelins) =>
        SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), zeppelins);
}
