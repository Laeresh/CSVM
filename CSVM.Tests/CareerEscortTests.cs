using System;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.Spec;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The escort (phase 4 B14): the client defence's hull, flying its record's route on the player's
/// team, against the client defence's two raider waves. It is won at <see cref="CareerTunes.EscortSeconds"/>
/// or with every raider down, and lost with the hull at half its gas bags (full-board decision 13).</summary>
public class CareerEscortTests
{
    // The suite's --career-seed= escort on C3, threat 3, far from the mooring.
    private const ulong EscortSeed = 9;

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    private readonly ITestOutputHelper _out;

    public CareerEscortTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void EveryWorldsBoard_OffersTheEscort_AtTheClientDefencesFee()
    {
        Assert.All(CareerPorts.All, port => Assert.True(CareerSorties.CanFly(port.World, JobType.Escort)));
        Assert.Equal(Tunes.Contracts.ClientDefenceFeeFactor, Tunes.Contracts.FeeFactor(JobType.Escort));
        var board = new ContractBoard();
        var offer = Enumerable.Range(1, 60).SelectMany(day =>
        {
            board.Refresh(0xB14, day, Tunes);
            var offers = board.Offers.ToList();
            board.Accept(offers[0].Id);
            return offers;
        }).First(o => o.Job == JobType.Escort);
        var (min, max) = Tunes.Contracts.FeeBand(offer.Threat);
        Assert.InRange(offer.Fee, (min * Tunes.Contracts.ClientDefenceFeeFactor) - 100, (max * Tunes.Contracts.ClientDefenceFeeFactor) + 100);
    }

    // B16's reservoir draw: the escort takes the slot on draw 10, so a seed changes job only into the
    // escort. It took the patrol's 212 (moved to 14136) and the raid's 9 (moved to 47); 9 is the escort suite's.
    [Theory]
    [InlineData(14136UL, JobType.Patrol)]
    [InlineData(10UL, JobType.Patrol)]
    [InlineData(70UL, JobType.Strike)]
    [InlineData(3UL, JobType.Bounty)]
    [InlineData(129UL, JobType.Duel)]
    [InlineData(662UL, JobType.ClientDefence)]
    [InlineData(38UL, JobType.ClientDefence)]
    [InlineData(32UL, JobType.ZeppelinAssault)]
    [InlineData(47UL, JobType.CargoRaid)]
    [InlineData(EscortSeed, JobType.Escort)]
    public void ThePinnedSeeds_FlyTheirSuitesJob(ulong seed, JobType job)
    {
        Assert.Equal(job, ContractBoard.FirstOffer(seed).Job);
    }

    [Fact]
    public void TheGenerator_PutsTheClientDefencesRaid_OnTheClientsHull_WithItsKeepingAlive_TheOnePrimary()
    {
        var client = Site("cargozep1", "M01") with { Position = new Vector3(-6288f, 300f, -7700f) };
        var farPandora = Site(SiteCatalogue.PandoraNode, "M04") with { Position = new Vector3(40_000f, 130f, 0f) };
        var contract = Contract(3, 11);

        var spec = CareerSorties.Generate("C3", contract, Catalogue(farPandora, client), 1)!;

        Assert.Equal((JobType.Escort, client, client.Position), (spec.Job, spec.Client!.Value, spec.Centre));
        Assert.Null(spec.EnemyZeppelin);
        Assert.Null(spec.Zeppelin);
        Assert.Empty(spec.Targets);
        Assert.Equal(new[] { new MissionObjective(ObjectiveKind.EscortHull, true) }, spec.Objectives);
        Assert.Equal(ReserveTrigger.HalfFirstWaveDown, spec.ReserveTrigger);
        Assert.Equal(spec.Enemies.Sum(e => e.Value), spec.Spent);

        // The client defence's raid on that hull, draw for draw.
        var defence = CareerSorties.Generate("C3", contract with { Job = JobType.ClientDefence }, Catalogue(farPandora, client), 1)!;
        Assert.Equal(defence.Enemies, spec.Enemies);
        Assert.Null(MissionGenerator.Generate(contract, Catalogue(farPandora), 1));
    }

    [Fact]
    public void TheEscortsTime_WinsIt_AndNotASecondBefore()
    {
        var (state, _) = Gang();
        var director = Director(Contract(3, 7));
        director.Step(Tunes.EscortSeconds - 1f);
        Assert.Null(director.Ending);

        director.Step(1f);
        var ending = director.Ending!;
        Assert.True(ending.PrimaryMet && !ending.CaptainDown && !ending.Quit);
        Assert.True(ending.Elapsed >= Tunes.EscortSeconds);
        Assert.True(state.CompleteSortie(ending.Result).Fee > 0);
    }

    [Fact]
    public void AQuitBeforeTheTime_IsAFailure()
    {
        var director = Director(Contract(3, 7));
        director.Step(Tunes.EscortSeconds / 2f);
        director.Quit();
        Assert.False(director.Ending!.PrimaryMet);
    }

    [Fact]
    public void NoTransportLost_SuitsTheEscort_AndNoFinishTimeDoes()
    {
        Assert.True(Tunes.Contracts.BonusSuits(BonusKind.NoTransportLost, JobType.Escort));
        Assert.Equal("no gasbag lost", CareerBriefing.Bonus(new BonusObjective(BonusKind.NoTransportLost, 100)));
        Assert.False(Tunes.Contracts.BonusSuits(BonusKind.UnderTime, JobType.Escort));
        Assert.True(Tunes.Contracts.BonusSuits(BonusKind.UnderTime, JobType.ClientDefence));
        Assert.True(Tunes.Contracts.BonusSuits(BonusKind.WeaponKill, JobType.Escort));
        for (ulong seed = 1; seed <= 200; seed++)
        {
            Assert.DoesNotContain(ContractModifiers.Roll(Contract(3, seed), CareerWeather.None, Tunes).Bonuses, b => b.Kind == BonusKind.UnderTime);
        }
    }

    [Fact]
    public void TheBriefingAndDebrief_NameTheEscort()
    {
        var spec = MissionGenerator.Generate(Contract(3, 11), Catalogue(Site("cargozep1", "M01")), 1)!;
        var lines = CareerBriefing.Lines(spec);
        _out.WriteLine(string.Join("\n", lines));

        Assert.StartsWith($"Escort, threat 3 of 5: raiders are after the client's {spec.ClientName} on its route.", lines[0]);
        Assert.Contains("Primary: keep the client's zeppelin flying for 4:00, or down every raider.", lines);
        Assert.Equal("Escort", CareerBriefing.Title(JobType.Escort));
        Assert.Equal(new MissionObjective(ObjectiveKind.EscortHull, true), CareerBriefing.Primary(JobType.Escort));
    }

    // The client defence's pick per world, each record's net a chapter net, so the hull flies.
    [ExtractedDataTheory]
    [InlineData("C1", SiteCatalogue.ClientFallbackNode, "IA1")]
    [InlineData("C1B", SiteCatalogue.ClientFallbackNode, "IA1")]
    [InlineData("C1C", SiteCatalogue.ClientFallbackNode, "IA1")]
    [InlineData("C2", SiteCatalogue.ClientFallbackNode, "IA1")]
    [InlineData("C2B", SiteCatalogue.ClientFallbackNode, "IA1")]
    [InlineData("C3", "cargozep1", "M01")]
    [InlineData("C4", "cargozep2", "M05")]
    [InlineData("C5", "workersvoyagezep", "M02")]
    public void EachWorld_EscortsItsClientsHull_OnAChapterNet(string chapter, string node, string mission)
    {
        var harvested = CareerSorties.HarvestSites(chapter, TestZrdr.Root, TestZrdr.Chapter(chapter), TestZrdr.Mission);
        var spec = CareerSorties.Generate(chapter, Contract(3, 1, chapter), harvested, 1)!;
        var hull = spec.Client!.Value;
        var record = Zeppelins.Load(TestZrdr.Mission(chapter, hull.Mission)).Single(d => d.Node == hull.Node);
        _out.WriteLine($"{chapter}: {hull.Node} from {hull.Mission} ({record.Team ?? "unauthored"}{(record.Deactivated ? ", deactivated" : "")}) on {record.Net}, max speed {record.MaxSpeed} m/s, {record.LeftCannons.Count}+{record.RightCannons.Count} cannons, lost below {CareerSorties.ClientRequired(record.Healthy.Count)} of {record.Healthy.Count} bags");
        Assert.Equal((node, mission), (hull.Node, hull.Mission));
        Assert.NotNull(AiNets.ByName(AiNets.Load(TestZrdr.Chapter(chapter)), record.Net));
    }

    [ExtractedDataFact]
    public void TheSuitesSeed_IsAFarThreat3Escort_OfCargozep1OnHawaii()
    {
        var harvested = CareerLandSites.Load(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_land_sites.json"))
            .OnLand("C3", CareerSorties.HarvestSites("C3", TestZrdr.Root, TestZrdr.Chapter("C3"), TestZrdr.Mission));
        var offer = ContractBoard.FirstOffer(EscortSeed);
        var spec = CareerSorties.Generate("C3", offer, harvested, 1)!;
        Assert.Equal(("C3", JobType.Escort, 3), (offer.Chapter, offer.Job, offer.Threat));
        Assert.Null(spec.Zeppelin);
        Assert.Equal("cargozep1", spec.Client?.Node);
        Assert.Contains(spec.Enemies, e => e.Wave == EnemyWave.Reserve);
        Assert.False(ContractModifiers.Roll(offer, CareerWeather.None, Tunes).Ambush);
    }

    private static (CareerState State, Contract Offer) Gang()
    {
        var state = CareerState.New("Escort Gang", 7, new[] { new CSVM.Flight.Hangar.CustomPlaneDef { Name = "Escort", Airframe = 5, Engine = 1 } }, Tunes);
        var offer = state.Voyage.Board.Offers[0];
        state.Jobs.Accept(offer.Id);
        return (state, offer);
    }

    // An escort stepped with no engine: no hull and no raiders, so only the time can meet its primary.
    private static CareerDirector Director(Contract contract) =>
        new(SessionSpec.Parse(new[] { "--career-seed=7" }).World, new ProbeSpec(), contract, new MissionSpec
        {
            Job = JobType.Escort,
            Threat = 3,
            Seed = contract.Seed,
            Centre = Vector3.Zero,
            PlayerStart = Vector3.Zero,
            PlayerHeadingDeg = 0f,
            WingmanSeats = 0,
            Enemies = Array.Empty<EnemyFlight>(),
            Targets = Array.Empty<TargetPlacement>(),
            Objectives = new[] { new MissionObjective(ObjectiveKind.EscortHull, true) },
            ReserveTrigger = ReserveTrigger.HalfFirstWaveDown,
            ReserveDelaySeconds = 120,
            Budget = 0,
            Spent = 0,
        }, SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>()));

    private static Contract Contract(int threat, ulong seed, string chapter = "C3") =>
        new(0, JobType.Escort, EmployerKind.Corporation, threat, 1000, 0, 0, seed, chapter);

    private static ZeppelinSite Site(string node, string mission, string? team = null) =>
        new(new Vector3(500f, 300f, -500f), 90f, node + "Net", node, mission, team);

    private static SiteCatalogue Catalogue(params ZeppelinSite[] zeppelins) =>
        SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), zeppelins);
}
