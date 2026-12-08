using System;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Mech3;
using CSVM.Session.Career;
using CSVM.UI.Campaign;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The cargo raid (phase 4 B11): a world's cargo zeppelin, else <c>multiplayer1zep</c>, flies
/// its record's net on the enemy team with an escort. Boarding it once it strikes is the one
/// primary and takes its crates and crew; the hull is not kept, and destroying it takes nothing.</summary>
public class CareerCargoRaidTests
{
    // The suite's --career-seed= raid on C3, threat 3, near the mooring with five escorts and two reserves.
    private const ulong RaidSeed = 47;

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    private readonly ITestOutputHelper _out;

    public CareerCargoRaidTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void EveryWorldsBoard_OffersTheRaid_AtTheBandsFee()
    {
        Assert.All(CareerPorts.All, port => Assert.True(CareerSorties.CanFly(port.World, JobType.CargoRaid)));
        Assert.Equal(1.0, Tunes.FeeFactor(JobType.CargoRaid));
        var board = new ContractBoard();
        var offer = Enumerable.Range(1, 60).SelectMany(day =>
        {
            board.Refresh(0xB11, day, Tunes);
            var offers = board.Offers.ToList();
            board.Accept(offers[0].Id);
            return offers;
        }).First(o => o.Job == JobType.CargoRaid);
        var (min, max) = Tunes.FeeBand(offer.Threat);
        Assert.InRange(offer.Fee, min, max);
    }

    // B16's reservoir draw: the raid takes the slot on draw 9, so a seed changes job only into the raid.
    // B14's escort took seed 9 on draw 10, so the raid suite flies 47.
    [Theory]
    [InlineData(14136UL, JobType.Patrol)]
    [InlineData(10UL, JobType.Patrol)]
    [InlineData(70UL, JobType.Strike)]
    [InlineData(3UL, JobType.Bounty)]
    [InlineData(129UL, JobType.Duel)]
    [InlineData(RaidSeed, JobType.CargoRaid)]
    [InlineData(662UL, JobType.ClientDefence)]
    [InlineData(38UL, JobType.ClientDefence)]
    [InlineData(32UL, JobType.ZeppelinAssault)]
    public void TheSuitesSeeds_KeepTheirJobs(ulong seed, JobType job)
    {
        Assert.Equal(job, ContractBoard.FirstOffer(seed).Job);
    }

    [Fact]
    public void TheTransport_IsAnEnemyCargoHull_ThenAnUnauthoredOne_NeverAnAlly()
    {
        var mp1 = Site(SiteCatalogue.ClientFallbackNode, "IA1");
        var ally = Site("cargozep2", "M05", "ally");
        var unauthored = Site("cargozep1", "M01");
        var enemy = Site("cargozep3", "M03", "enemy");

        Assert.Equal(enemy, Catalogue(ally, unauthored, enemy, mp1).Cargo);
        Assert.Equal(unauthored, Catalogue(ally, unauthored, mp1).Cargo);
        Assert.Equal(mp1, Catalogue(ally, mp1).Cargo);
        Assert.Null(Catalogue(ally).Cargo);
    }

    [Fact]
    public void AmongEnemyTransports_TheRaidBoardsOneOffABerth_ThenTheHighestFlying()
    {
        // C5's records (G65): M03's cargozep1 skims the river at 100 m, cargozep2 starts at the terminal M02's Arcadia moors at.
        var arcadia = new ZeppelinSite(new Vector3(-10503.9f, 250f, -5859.9f), 0f, "M2Arcadia", "workersvoyagezep", "M02", "ally");
        var low = new ZeppelinSite(new Vector3(-11491.1f, 100f, -11651.1f), 180f, "M3Cargo1", "cargozep1", "M03", "enemy");
        var berthed = new ZeppelinSite(new Vector3(-10503.1f, 250f, -5858.5f), 90f, "M3Cargo2", "cargozep2", "M03", "enemy");
        var open = new ZeppelinSite(new Vector3(-3288.9f, 250f, -5116.1f), 140f, "M3Cargo3", "cargozep3", "M03", "enemy");

        Assert.Equal(open, Catalogue(arcadia, low, berthed, open).Cargo);
        Assert.Equal(low, Catalogue(arcadia, low, berthed).Cargo);
        Assert.Equal(berthed, Catalogue(berthed, low).Cargo);
    }

    [Fact]
    public void TheGenerator_FliesTheTransportOnItsRecord_WithAnEscort_AndBoardingAsItsOnePrimary()
    {
        var hull = Site("cargozep1", "M01") with { Position = new Vector3(-6288f, 300f, -7700f) };
        var farPandora = Site(SiteCatalogue.PandoraNode, "M04") with { Position = new Vector3(40_000f, 130f, 0f) };
        var contract = Contract(3, 11);

        var spec = CareerSorties.Generate("C3", contract, Catalogue(farPandora, hull, Site(SiteCatalogue.ClientFallbackNode, "IA1")), 1)!;

        Assert.Equal(JobType.CargoRaid, spec.Job);
        Assert.Equal(hull, spec.EnemyZeppelin);
        Assert.Equal(hull.Position, spec.Centre);
        Assert.Null(spec.Zeppelin);
        Assert.Empty(spec.Targets);
        Assert.Equal(new[] { new MissionObjective(ObjectiveKind.CaptureCargo, true) }, spec.Objectives);
        Assert.Equal(spec.Enemies.Sum(e => e.Value) + Tunes.ZeppelinHullValue, spec.Spent);
        var escort = spec.Enemies.Where(e => e.Wave == EnemyWave.Initial).ToList();
        Assert.NotEmpty(escort);
        Assert.All(escort, e => Assert.Equal(Tunes.DefenderRing, new Vector2(e.Position.X - hull.Position.X, e.Position.Z - hull.Position.Z).Length(), 1f));

        // The assault keeps its own hull and draws: the raid shares the template, not the target.
        var assault = MissionGenerator.Generate(contract with { Job = JobType.ZeppelinAssault }, Catalogue(hull, Site(SiteCatalogue.ClientFallbackNode, "IA1")), 1)!;
        Assert.Equal(SiteCatalogue.ClientFallbackNode, assault.EnemyZeppelin?.Node);
        Assert.Equal(spec.Enemies.Select(e => (e.Airframe, e.Skill, e.Value, e.Wave)), assault.Enemies.Select(e => (e.Airframe, e.Skill, e.Value, e.Wave)));
    }

    // #433: the hull's cost left a one-skull assault one plane. The floor tops the escort up to its skulls plus
    // MinHullEscortOverThreat on its own stream, every plane the budget bought unchanged.
    [Fact]
    public void AHullsEscort_IsToppedUpToTheFloor_LeavingTheBoughtPlanes()
    {
        static (int, SkillTier, int)[] Planes(MissionSpec spec, EnemyWave wave) =>
            spec.Enemies.Where(e => e.Wave == wave).Select(e => (e.Airframe, e.Skill, e.Value)).ToArray();
        foreach (int threat in Enumerable.Range(1, 5))
        {
            var contract = Contract(threat, 30) with { Job = JobType.ZeppelinAssault };
            var catalogue = Catalogue(Site(SiteCatalogue.ClientFallbackNode, "IA1"));
            var floored = MissionGenerator.Generate(contract, catalogue, 1)!;
            var bare = MissionGenerator.Generate(contract, catalogue, 1, new CareerTunes { MinHullEscortOverThreat = -5 })!;
            var escort = Planes(floored, EnemyWave.Initial);
            var bought = Planes(bare, EnemyWave.Initial);
            _out.WriteLine($"threat {threat}: {bought.Length} bought, {escort.Length} escorting, {Planes(floored, EnemyWave.Reserve).Length} in reserve");
            Assert.Equal(Math.Max(bought.Length, threat + Tunes.MinHullEscortOverThreat), escort.Length);
            Assert.Equal(bought, escort.Take(bought.Length));
            Assert.Equal(Planes(bare, EnemyWave.Reserve), Planes(floored, EnemyWave.Reserve));
            Assert.Equal(floored.Enemies.Sum(e => e.Value) + Tunes.ZeppelinHullValue, floored.Spent);
        }
    }

    [Fact]
    public void TheRaidsCrates_OutnumberTheAssaults_AndArePureInTheSeed()
    {
        foreach (int threat in Enumerable.Range(1, 5))
        {
            var crates = Boarding.RaidCargo(41, threat, Tunes);
            Assert.Equal(Tunes.PrizeZeppelinCrates + (threat * Tunes.CargoRaidCratesPerThreat), crates.Values.Sum());
            Assert.True(crates.Values.Sum() > Boarding.ZeppelinCargo(41, Tunes).Values.Sum());
            Assert.Equal(crates, Boarding.RaidCargo(41, threat, Tunes));
        }
    }

    // full-board decision 12 through A4 and A5: a boarded transport's crates go to the hold, its crew to the brig.
    // No zeppelin prize is kept.
    [Fact]
    public void ABoardedTransport_FillsTheHoldAndBrig_AndKeepsNoZeppelin()
    {
        var state = CareerState.New("Raid Gang", 7, new[] { new CustomPlaneDef { Name = "Raider", Airframe = 5, Engine = 1 } }, Tunes);
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
        var crates = Boarding.RaidCargo(7, 3, Tunes);
        var result = new SortieResult
        {
            PrimaryMet = true,
            Prizes = { new CapturedPrize(PrizeKind.Transport, "cargozep1", Tunes.PrizeZeppelinCaptives) },
            Crates = crates,
        };

        var outcome = state.CompleteSortie(result);

        Assert.Empty(state.Spoils.ZeppelinPrizes);
        Assert.Equal(Math.Min(crates.Values.Sum(), state.Zeppelin.CargoHoldCap), state.Spoils.CrateCount);
        Assert.Equal(crates.Values.Sum(), outcome.Prizes!.Stowed.Values.Sum() + outcome.Prizes.SoldAtOnce.Values.Sum());
        Assert.Equal(Math.Min(Tunes.PrizeZeppelinCaptives, state.Zeppelin.BrigCap), state.Spoils.Captives.Count);
    }

    [Fact]
    public void TheBriefingAndDebrief_NameTheRaid()
    {
        var spec = MissionGenerator.Generate(Contract(3, 11), Catalogue(Site("cargozep1", "M01")), 1)!;
        var lines = CareerBriefing.Lines(spec);
        _out.WriteLine(string.Join("\n", lines));

        Assert.StartsWith("Cargo raid, threat 3 of 5: the cargozep1 carries cargo.", lines[0]);
        Assert.Contains("Primary: board the transport once it strikes and take its cargo.", lines);
        Assert.Equal("Cargo raid", CareerBriefing.Title(JobType.CargoRaid));
        Assert.Equal(ObjectiveKind.CaptureCargo, CareerBriefing.Primary(JobType.CargoRaid).Kind);
        Assert.Equal((spec.EnemyZeppelin!.Value.Position.X, spec.EnemyZeppelin.Value.Position.Z), CareerSortieDraft.Marks(spec)[0]);
    }

    // C2's cargozep2 pools none of its 14 engines, so its raid briefs the escort and the boarding alone.
    // So does C5's cargozep3. C3's cargozep1, whose engines can die, still briefs the engine kill, as does cargozep2 rebuilt
    // over a generated stage, where its engines pool.
    [Fact]
    public void ATransportWithNoEngineThatCanDie_IsBriefedOnItsEscortAlone()
    {
        MissionSpec Raid(string node, string mission, string chapter) =>
            MissionGenerator.Generate(Contract(3, 11, chapter), Catalogue(Site(node, mission)), 1)!;
        string First(MissionSpec spec) => CareerBriefing.Lines(spec)[0];

        string c2 = First(Raid("cargozep2", "M05", "C2"));
        _out.WriteLine(c2);
        Assert.Equal("Cargo raid, threat 3 of 5: the cargozep2 carries cargo. Shoot down its escort until it strikes, then board it from astern. Bring it down and the cargo is lost.", c2);
        Assert.DoesNotContain("engine", First(Raid("cargozep3", "M03", "C5")));
        Assert.Contains("Kill its engines, or its escort and half its engines", First(Raid("cargozep1", "M01", "C3")));
        Assert.Contains("Kill its engines, or its escort and half its engines", First(Raid("cargozep2", "M05", "C2") with { ChapterWorld = null }));
    }

    // The provisional call per world: C2's and C5's enemy cargo hulls and C3's unauthored one. C5's is M03's cargozep3 at
    // 250 m (G65). A world with none or only an ally's (C4) flies multiplayer1zep. Each flies a chapter net.
    [ExtractedDataTheory]
    [InlineData("C1", SiteCatalogue.ClientFallbackNode, "IA1")]
    [InlineData("C1B", SiteCatalogue.ClientFallbackNode, "IA1")]
    [InlineData("C1C", SiteCatalogue.ClientFallbackNode, "IA1")]
    [InlineData("C2", "cargozep2", "M05")]
    [InlineData("C2B", SiteCatalogue.ClientFallbackNode, "IA1")]
    [InlineData("C3", "cargozep1", "M01")]
    [InlineData("C4", SiteCatalogue.ClientFallbackNode, "IA1")]
    [InlineData("C5", "cargozep3", "M03")]
    public void EachWorld_HasItsTransport(string chapter, string node, string mission)
    {
        var harvested = CareerSorties.HarvestSites(chapter, TestZrdr.Root, TestZrdr.Chapter(chapter), TestZrdr.Mission);
        var hull = harvested.Cargo!.Value;
        var record = Zeppelins.Load(TestZrdr.Mission(chapter, hull.Mission)).Single(d => d.Node == hull.Node);
        _out.WriteLine($"{chapter}: {hull.Node} from {hull.Mission} ({record.Team ?? "unauthored"}{(record.Deactivated ? ", deactivated" : "")}) at ({hull.Position.X:0},{hull.Position.Y:0},{hull.Position.Z:0}) on {hull.Net}, {record.LeftCannons.Count}+{record.RightCannons.Count} cannons, {record.Engines.Count} engines, {record.NumHealthyRequired} of {record.Healthy.Count} bags");
        Assert.Equal((node, mission), (hull.Node, hull.Mission));
        Assert.NotEqual("ally", record.Team);
        Assert.NotEmpty(record.Engines);
        Assert.NotNull(AiNets.ByName(AiNets.Load(TestZrdr.Chapter(chapter)), record.Net));
    }

    private static Contract Contract(int threat, ulong seed, string chapter = "C3") =>
        new(0, JobType.CargoRaid, EmployerKind.Nation, threat, 1000, 0, 0, seed, chapter);

    private static ZeppelinSite Site(string node, string mission, string? team = null) =>
        new(new Vector3(500f, 300f, -500f), 90f, node + "Net", node, mission, team);

    private static SiteCatalogue Catalogue(params ZeppelinSite[] zeppelins) =>
        SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), zeppelins);
}
