using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The client defence (phase 4 B16): phase 3's two raider waves on a client's hull, outside the
/// budget. The hull is the world's friendly or cargo record, else <c>multiplayer1zep</c>. A win pays the
/// fee; a loss pays nothing and leaves the gang's cash and cells alone.</summary>
public class CareerClientDefenceTests
{
    // The suite's --career-seed= client defences on C3, threat 3: near the mooring, five raiders then
    // three, and far from it, six then two.
    private const ulong ClientSeed = 1086;
    private const ulong FarClientSeed = 2963;

    private static readonly CareerTunes Tunes = PaidBoard.Tunes;

    private readonly ITestOutputHelper _out;

    public CareerClientDefenceTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void EveryWorldsBoard_OffersTheClientDefence_AsOftenAsEachOtherJob()
    {
        foreach (var port in CareerPorts.All)
        {
            Assert.True(CareerSorties.CanFly(port.World, JobType.ClientDefence));
        }

        var counts = BoardDays(CareerPorts.Start, 1000).GroupBy(o => o.Job).ToDictionary(g => g.Key, g => g.Count());
        int total = counts.Values.Sum();
        _out.WriteLine($"C3 over 1,000 board days: {total} offers, {string.Join(", ", counts.OrderBy(c => c.Key).Select(c => $"{c.Key} {c.Value} ({100.0 * c.Value / total:0.0} %)"))}");
        Assert.Equal(new[] { JobType.Patrol, JobType.Strike, JobType.Bounty, JobType.Duel, JobType.ClientDefence, JobType.ZeppelinAssault, JobType.CargoRaid, JobType.Escort, JobType.GroundDefence, JobType.Recon, JobType.Smuggling, JobType.AirRace, JobType.Rescue }, counts.Keys.Order());
        // About an even share each: 0.81 to 1.44 of it, the 9 to 16 % this band held over nine jobs. A smuggling run, an air race and a
        // rescue are shares converted on streams of their own, so the even share is the other jobs'.
        var drawn = counts.Where(c => c.Key is not (JobType.Smuggling or JobType.AirRace or JobType.Rescue)).Select(c => c.Value).ToList();
        double even = (double)drawn.Sum() / drawn.Count;
        Assert.All(drawn, n => Assert.InRange(n, even * 0.81, even * 1.44));
    }

    [Theory]
    [InlineData(14136UL, JobType.Patrol)]
    [InlineData(10UL, JobType.Patrol)]
    [InlineData(70UL, JobType.Strike)]
    [InlineData(3UL, JobType.Bounty)]
    [InlineData(129UL, JobType.Duel)]
    [InlineData(ClientSeed, JobType.ClientDefence)]
    public void TheSuitesSeeds_DrawTheirJobs(ulong seed, JobType job)
    {
        Assert.Equal(job, ContractBoard.FirstOffer(seed).Job);
    }

    [Fact]
    public void AClientDefencesFee_IsTheBandTimesItsFactor()
    {
        Assert.Equal(1.3, Tunes.Contracts.FeeFactor(JobType.ClientDefence));
        Assert.True(Tunes.Contracts.BonusSuits(BonusKind.NoTransportLost, JobType.ClientDefence));
        var offer = BoardDays(CareerPorts.Start, 60).First(o => o.Job == JobType.ClientDefence);
        var (min, max) = Tunes.Contracts.FeeBand(offer.Threat);
        Assert.InRange(offer.Fee, min * 1.3 - 100, max * 1.3 + 100);
    }

    [Fact]
    public void TheClient_IsAnAlly_ThenACargoHull_ThenInstantActionsZeppelin_NeverThePandora()
    {
        var pandora = Site(SiteCatalogue.PandoraNode, "M01", "ally");
        var ia = Site(SiteCatalogue.ClientFallbackNode, "IA1");
        var enemyCargo = Site("cargozep2", "M05", "enemy");
        var cargo = Site("cargozep1", "M01");
        var ally = Site("workersvoyagezep", "M02", "ally");
        var named = Site("vostokzep", "M03");

        Assert.Equal(ally, Catalogue(pandora, ia, cargo, ally).Client);
        Assert.Equal(cargo, Catalogue(pandora, enemyCargo, ia, cargo).Client);
        Assert.Equal(ia, Catalogue(pandora, named, enemyCargo, ia).Client);
        Assert.Null(Catalogue(pandora, named).Client);
    }

    [Fact]
    public void TheGenerator_PutsTwoRaiderWaves_OnTheClientsHull_OutsideTheBudget()
    {
        var client = Site("cargozep1", "M01") with { Position = new Vector3(-6288f, 300f, -7700f) };
        var contract = Contract(3, 11);
        var farPandora = Site(SiteCatalogue.PandoraNode, "M04") with { Position = new Vector3(40_000f, 130f, 0f) };

        var spec = CareerSorties.Generate("C3", contract, Catalogue(farPandora, client), 1)!;

        Assert.Equal(client, spec.Client);
        Assert.Equal(client.Position, spec.Centre);
        Assert.Null(spec.Zeppelin);
        Assert.Contains(spec.Enemies, e => e.Wave == EnemyWave.Initial);
        Assert.Contains(spec.Enemies, e => e.Wave == EnemyWave.Reserve);
        Assert.Equal(ReserveTrigger.HalfFirstWaveDown, spec.ReserveTrigger);
        Assert.Equal(new[] { EnemyWave.Initial, EnemyWave.Reserve }, spec.Objectives.Select(o => o.Wave));
        Assert.All(spec.Objectives, o => Assert.True(o.Primary && o.Kind == ObjectiveKind.DestroyWave));
        Assert.Equal(spec.Enemies.Sum(e => e.Value), spec.Spent);
        Assert.Empty(spec.Targets);

        // The same raid as a base defence on that spot, so the client adds nothing to the opposition.
        var defence = MissionGenerator.Generate(contract with { Job = JobType.Defence }, SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(),
            new[] { client with { Node = SiteCatalogue.PandoraNode, Position = client.Position with { Y = Tunes.MooringMinAltitude } } }), 1)!;
        Assert.Equal(defence.Enemies.Select(e => (e.Airframe, e.Skill, e.Wave, e.Value)), spec.Enemies.Select(e => (e.Airframe, e.Skill, e.Wave, e.Value)));
        Assert.Null(MissionGenerator.Generate(contract, Catalogue(Site(SiteCatalogue.PandoraNode, "M01")), 1));
    }

    [Fact]
    public void NearTheMooring_TheGangsZeppelinFliesToo_AndFarItStaysAway()
    {
        var client = Site("cargozep1", "M01") with { Position = new Vector3(0f, 300f, 0f) };
        // Beside the client: a raid's first wave starts its head start out (ContractTunes.RaidHeadStartSeconds), near MooringRadius.
        var near = Site(SiteCatalogue.PandoraNode, "M04") with { Position = new Vector3(100f, 130f, 0f) };
        var far = near with { Position = new Vector3(40_000f, 130f, 0f) };

        var withGang = CareerSorties.Generate("C3", Contract(3, 11), Catalogue(near, client), 1)!;
        var alone = CareerSorties.Generate("C3", Contract(3, 11), Catalogue(far, client), 1)!;

        Assert.Equal((SiteCatalogue.PandoraNode, client), (withGang.Zeppelin?.Node, withGang.Client));
        Assert.Equal(((string?)null, client), (alone.Zeppelin?.Node, alone.Client));
    }

    [Fact]
    public void AWin_PaysTheFee_AndALoss_PaysNothing_LeavingTheCashAndCellsAlone()
    {
        // The same gang twice, so the two endings differ by the fee alone.
        var (won, wonOffer) = Accepted();
        var win = won.CompleteSortie(new SortieResult { PrimaryMet = true, GasbagsLost = 2, Planes = { new PlaneReport { Plane = 0 } } });
        Assert.Equal(wonOffer.Fee, win.Paid);
        Assert.Contains(won.Ledger.Entries, e => e.Category == LedgerCategory.ContractFee && e.Cash == wonOffer.Fee);
        Assert.Equal((0, false), (win.Plunder, win.CellsWrecked));

        var (lost, _) = Accepted();
        var loss = lost.CompleteSortie(new SortieResult { PrimaryMet = false, GasbagsLost = 2, Planes = { new PlaneReport { Plane = 0 } } });
        Assert.Equal((0, 0, false), (loss.Paid, loss.Plunder, loss.CellsWrecked));
        Assert.Equal(won.Ledger.Cash - wonOffer.Fee, lost.Ledger.Cash);
        Assert.False(lost.Zeppelin.GasCellsWrecked || won.Zeppelin.GasCellsWrecked);
        Assert.DoesNotContain(lost.Ledger.Entries, e => e.Category is LedgerCategory.ContractFee or LedgerCategory.Plunder);
        Assert.Null(lost.Jobs.ActiveContract);
    }

    // Every world's client from the harvest, its record read from its own mission at its position.
    [ExtractedDataTheory]
    [InlineData("C1", "multiplayer1zep", "IA1", 5)]
    [InlineData("C1B", "multiplayer1zep", "IA1", 5)]
    [InlineData("C1C", "multiplayer1zep", "IA1", 5)]
    [InlineData("C2", "multiplayer1zep", "IA1", 5)]
    [InlineData("C2B", "multiplayer1zep", "IA1", 5)]
    [InlineData("C3", "cargozep1", "M01", 5)]
    [InlineData("C4", "cargozep2", "M05", 5)]
    [InlineData("C5", "workersvoyagezep", "M02", 9)]
    public void EachWorld_HasItsClient(string chapter, string node, string mission, int bags)
    {
        var harvested = CareerSorties.HarvestSites(chapter, TestZrdr.Root, TestZrdr.Chapter(chapter), TestZrdr.Mission);
        var client = harvested.Client!.Value;
        var record = Zeppelins.Load(TestZrdr.Mission(chapter, client.Mission)).Single(d => d.Node == client.Node);

        int near = Enumerable.Range(1, 40).Count(seed => CareerSorties.Generate(chapter, Contract(3, (ulong)seed, chapter), harvested, 1)!.Zeppelin != null);
        int required = CareerSorties.ClientRequired(record.Healthy.Count);
        _out.WriteLine($"{chapter}: client {client.Node} from {client.Mission} ({client.Team ?? "unauthored"}) at ({client.Position.X:0},{client.Position.Y:0},{client.Position.Z:0}), {record.LeftCannons.Count + record.RightCannons.Count} cannon(s), lost below {required} of {record.Healthy.Count} gas bags (record {record.NumHealthyRequired}); {near} of 40 near the mooring");
        Assert.Equal((node, mission, bags), (client.Node, client.Mission, record.Healthy.Count));
        Assert.Equal(record.Position, client.Position);
    }

    // full-board decision 13: a client hull is lost when half its gas bags, rounded up, are down.
    [Theory]
    [InlineData(5, 3)]
    [InlineData(6, 4)]
    [InlineData(9, 5)]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    public void AClientHull_IsLostAtHalfItsBagsDown_RoundedUp(int bags, int required)
    {
        Assert.Equal(required, CareerSorties.ClientRequired(bags));
        if (bags > 0)
        {
            int lostAt = (bags + 1) / 2;
            Assert.Equal((false, true), (bags - (lostAt - 1) < required, bags - lostAt < required));
        }
    }

    // The suite's seeds on C3. Near the mooring the gang's hull flies beside the client's; far from it
    // the client's flies alone.
    [ExtractedDataTheory]
    [InlineData(ClientSeed, true)]
    [InlineData(FarClientSeed, false)]
    public void TheSuitesSeeds_FlyNearAndFarOnHawaii(ulong seed, bool near)
    {
        var harvested = CareerSorties.HarvestSites("C3", TestZrdr.Root, TestZrdr.Chapter("C3"), TestZrdr.Mission);
        var offer = ContractBoard.FirstOffer(seed);
        var spec = CareerSorties.Generate("C3", offer, harvested, 1)!;
        _out.WriteLine($"seed {seed}: {offer.Job} threat {offer.Threat}, {spec.Enemies.Count(e => e.Wave == EnemyWave.Initial)} + {spec.Enemies.Count(e => e.Wave == EnemyWave.Reserve)} raiders, near {spec.Zeppelin != null}");
        Assert.Equal(("C3", JobType.ClientDefence, 3), (offer.Chapter, offer.Job, offer.Threat));
        Assert.Equal(near, spec.Zeppelin != null);
        Assert.Equal("cargozep1", spec.Client?.Node);
    }

    private static IEnumerable<Contract> BoardDays(Port port, int days)
    {
        var board = new ContractBoard(port);
        var seen = new Dictionary<int, Contract>();
        for (int day = 1; day <= days; day++)
        {
            board.Refresh(0xB16, day, Tunes);
            foreach (var offer in board.Offers)
            {
                seen.TryAdd(offer.Id, offer);
            }

            // Take one a day, so slots refill as a played board's do.
            board.Accept(board.Offers[0].Id);
        }

        return seen.Values;
    }

    private static (CareerState State, Contract Offer) Accepted()
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        var state = CareerState.New("Client Gang", 0xB16, new[] { warhawk }, PaidBoard.Tunes with { StartingCash = 10_000 });
        for (int day = 0; day < 60 && state.Voyage.Board.Offers.All(o => o.Job != JobType.ClientDefence); day++)
        {
            state.AdvanceDays(1);
        }

        var offer = state.Voyage.Board.Offers.First(o => o.Job == JobType.ClientDefence);
        Assert.NotNull(state.Jobs.Accept(offer.Id));
        return (state, offer);
    }

    private static Contract Contract(int threat, ulong seed, string chapter = "C3") =>
        new(0, JobType.ClientDefence, EmployerKind.Corporation, threat, 1000, 0, 0, seed, chapter);

    private static ZeppelinSite Site(string node, string mission, string? team = null) =>
        new(new Vector3(500f, 300f, -500f), 90f, node + "Net", node, mission, team);

    private static SiteCatalogue Catalogue(params ZeppelinSite[] zeppelins) =>
        SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), zeppelins);
}
