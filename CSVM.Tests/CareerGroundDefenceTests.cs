using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The ground defence (phase 4 B19): a strike's cluster inside <see cref="ContractTunes.GroundDefenceRadius"/>
/// on the player's team, raided by the client defence's two waves on their stock fit. Lost past
/// <see cref="SortieTunes.GroundDefenceLossShare"/> of its buildings, won with both waves down.</summary>
public class CareerGroundDefenceTests
{
    // The suite's --career-seed= ground defence on C3: threat 3, far, three buildings and four flak, five raiders then two.
    private const ulong GroundSeed = 623;

    private static readonly CareerTunes Tunes = CareerTunes.Default;

    private readonly ITestOutputHelper _out;

    public CareerGroundDefenceTests(ITestOutputHelper output) => _out = output;

    // Offered where a strike is: every world with a target model.
    [Theory]
    [InlineData("C1", true)]
    [InlineData("C1B", false)]
    [InlineData("C1C", false)]
    [InlineData("C2", true)]
    [InlineData("C2B", false)]
    [InlineData("C3", true)]
    [InlineData("C4", true)]
    [InlineData("C5", true)]
    public void AGroundDefence_FliesWhereAStrikeDoes(string chapter, bool flies)
    {
        Assert.Equal(flies, CareerSorties.CanFly(chapter, JobType.GroundDefence));
        Assert.Equal(CareerSorties.CanFly(chapter, JobType.Strike), CareerSorties.CanFly(chapter, JobType.GroundDefence));
    }

    [Fact]
    public void ItsFee_IsTheClientDefences_AndAnOfferPaysInItsBand()
    {
        Assert.Equal(Tunes.Contracts.ClientDefenceFeeFactor, Tunes.Contracts.FeeFactor(JobType.GroundDefence));
        var board = new ContractBoard();
        var offer = Enumerable.Range(1, 80).SelectMany(day =>
        {
            board.Refresh(0xB19, day, Tunes);
            var offers = board.Offers.ToList();
            board.Accept(offers[0].Id);
            return offers;
        }).First(o => o.Job == JobType.GroundDefence);
        var (min, max) = Tunes.Contracts.FeeBand(offer.Threat);
        Assert.InRange(offer.Fee, (min * Tunes.Contracts.ClientDefenceFeeFactor) - 100, (max * Tunes.Contracts.ClientDefenceFeeFactor) + 100);
    }

    // B16's reservoir draw: the ground defence takes the slot on draw 11, so a seed changes job only into it.
    // It took the near client defence's 29, moved to 662.
    [Theory]
    [InlineData(14136UL, JobType.Patrol)]
    [InlineData(10UL, JobType.Patrol)]
    [InlineData(46UL, JobType.Patrol)]
    [InlineData(70UL, JobType.Strike)]
    [InlineData(3UL, JobType.Bounty)]
    [InlineData(129UL, JobType.Duel)]
    [InlineData(662UL, JobType.ClientDefence)]
    [InlineData(38UL, JobType.ClientDefence)]
    [InlineData(32UL, JobType.ZeppelinAssault)]
    [InlineData(47UL, JobType.CargoRaid)]
    [InlineData(9UL, JobType.Escort)]
    [InlineData(GroundSeed, JobType.GroundDefence)]
    public void ThePinnedSeeds_FlyTheirSuitesJob(ulong seed, JobType job)
    {
        Assert.Equal(job, ContractBoard.FirstOffer(seed).Job);
    }

    [Fact]
    public void TheGenerator_PutsTheSiteInsideItsRadius_WithTheRaidsTwoWavesOnItsCentre()
    {
        for (ulong seed = 1; seed <= 50; seed++)
        {
            var spec = MissionGenerator.Generate(Contract(3, seed), Catalogue(), 1)!;
            var buildings = spec.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
            var flak = spec.Targets.Where(t => t.Prefab == MissionGenerator.FlakPrefab).ToList();

            Assert.InRange(buildings.Count, Tunes.Contracts.MinStrikeTargets, Tunes.Contracts.MaxStrikeTargets);
            // The cluster's first is its anchor, and every building lies within the radius of it.
            Assert.All(buildings, b => Assert.True(Flat(b, buildings[0]) <= Tunes.Contracts.GroundDefenceRadius, $"seed {seed}: {Flat(b, buildings[0]):0} m"));
            Assert.Equal(new Vector3(buildings.Average(b => b.X), spec.Centre.Y, buildings.Average(b => b.Z)), spec.Centre);
            // Three skulls buy 30 % of $30,000 of flak, capped at four; the client's, so the raid spends nothing on it.
            Assert.Equal(4, flak.Count);
            Assert.All(spec.Targets, t => Assert.Equal(0, t.Value));
            Assert.Equal(spec.Enemies.Sum(e => e.Value), spec.Spent);

            Assert.Contains(spec.Enemies, e => e.Wave == EnemyWave.Initial);
            Assert.Contains(spec.Enemies, e => e.Wave == EnemyWave.Reserve);
            Assert.All(spec.Enemies, e => Assert.Null(e.Route));
            Assert.Equal(ReserveTrigger.HalfFirstWaveDown, spec.ReserveTrigger);
            Assert.Equal(new[] { new MissionObjective(ObjectiveKind.DestroyWave, true, EnemyWave.Initial), new MissionObjective(ObjectiveKind.DestroyWave, true, EnemyWave.Reserve) }, spec.Objectives);
            Assert.Null(spec.Client);
        }

        Assert.Null(MissionGenerator.Generate(Contract(3, 1), SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>()), 1));
    }

    [Fact]
    public void TheStrikesDraws_StayTheStrikes()
    {
        // The shared cluster draw keeps a strike's flak on its budget; MissionGeneratorTests and seed 70 hold its draws.
        var strike = MissionGenerator.Generate(Contract(3, 42) with { Job = JobType.Strike }, Catalogue(), 1)!;
        Assert.Equal(Tunes.Contracts.FlakBatteryValue, strike.Targets.First(t => t.Prefab == MissionGenerator.FlakPrefab).Value);
        Assert.Equal(ReserveTrigger.FirstTargetDestroyed, strike.ReserveTrigger);
    }

    // Lost strictly past the share: 2 of 2, 2 of 3, 3 of 4, 3 of 5. No building standing loses nothing.
    [Theory]
    [InlineData(2, 1, false)]
    [InlineData(2, 2, true)]
    [InlineData(3, 1, false)]
    [InlineData(3, 2, true)]
    [InlineData(4, 2, false)]
    [InlineData(4, 3, true)]
    [InlineData(5, 2, false)]
    [InlineData(5, 3, true)]
    [InlineData(0, 0, false)]
    public void TheSite_IsLostPastHalfItsBuildings(int buildings, int down, bool lost)
    {
        Assert.Equal(lost, CareerSorties.SiteLost(buildings, down, Tunes));
    }

    [Fact]
    public void TheOptOut_IsOffForEveryGunnerButTheRaidersTheDirectorSets()
    {
        // An AiGunner needs Godot's generator, so the suite reads the live gunners' flag; the preference stands for the rest.
        Assert.True(PickerRules.AircraftFirst);

        // What the opt-out buys: an unbiased structure outranks an aircraft once the preference is off for this gunner.
        var candidates = new List<RankedTargetCandidate>
        {
            new() { Position = new Vector3(0f, 0f, -600f), IsAircraft = true, IsPlayer = true },
            new() { Position = new Vector3(0f, -200f, -100f), IsStructureClass = true },
        };
        int withPreference = AiTargetRanking.SelectBest(Vector3.Zero, Vector3.Forward, 2000f, AiScorer.Jet, true, candidates, out _);
        int optedOut = AiTargetRanking.SelectBest(Vector3.Zero, Vector3.Forward, 2000f, AiScorer.Jet, false, candidates, out _);
        Assert.Equal((0, 1), (withPreference, optedOut));

        // The site bias the raiders carry attracts, so the preference already leaves their target site ranked.
        candidates[1] = new() { Position = new Vector3(0f, -200f, -400f), IsStructureClass = true, ObjectiveBias = Tunes.Sortie.GroundDefenceSiteBias * AiTargetRanking.BiasScale };
        Assert.Equal(1, AiTargetRanking.SelectBest(Vector3.Zero, Vector3.Forward, 2000f, AiScorer.Jet, true, candidates, out _));
    }

    [Fact]
    public void ItRefusesTheAmbush_AndTheTransportAndCaptureBonuses()
    {
        Assert.False(ContractModifiers.AmbushSuits(JobType.GroundDefence));
        Assert.False(Tunes.Contracts.BonusSuits(BonusKind.NoTransportLost, JobType.GroundDefence));
        Assert.False(Tunes.Contracts.BonusSuits(BonusKind.CaptureInsteadOfDestroy, JobType.GroundDefence));
        Assert.False(Tunes.Contracts.BonusSuits(BonusKind.HitRate, JobType.GroundDefence));
        Assert.True(Tunes.Contracts.BonusSuits(BonusKind.UnderTime, JobType.GroundDefence));
        Assert.True(Tunes.Contracts.BonusSuits(BonusKind.WeaponKill, JobType.GroundDefence));
        for (ulong seed = 1; seed <= 500; seed++)
        {
            Assert.False(ContractModifiers.Roll(Contract(3, seed), CareerWeather.None, Tunes).Ambush);
        }
    }

    [Fact]
    public void TheBriefingAndBoard_NameTheGroundDefence()
    {
        var spec = MissionGenerator.Generate(Contract(3, 11), Catalogue(), 1)!;
        var lines = CareerBriefing.Lines(spec);
        _out.WriteLine(string.Join("\n", lines));

        Assert.StartsWith("Ground defence, threat 3 of 5: raiders are coming for the client's site.", lines[0]);
        Assert.Contains(lines, l => l.StartsWith("The client's site: ", StringComparison.Ordinal) && l.EndsWith("with 4 flak batteries of its own.", StringComparison.Ordinal));
        Assert.Contains("Primary: shoot down the enemy fighters.", lines);
        Assert.Equal("Ground defence", CareerBriefing.Title(JobType.GroundDefence));
        Assert.Equal(new MissionObjective(ObjectiveKind.DestroyWave, true), CareerBriefing.Primary(JobType.GroundDefence));
    }

    // Every world a strike flies places its site inside the radius; the thin worlds refuse it.
    [ExtractedDataTheory]
    [InlineData("C1")]
    [InlineData("C1B")]
    [InlineData("C2")]
    [InlineData("C3")]
    [InlineData("C4")]
    [InlineData("C5")]
    public void EachWorld_PlacesItsSiteInsideTheRadius(string chapter)
    {
        var harvested = CareerLandSites.Load(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_land_sites.json"))
            .OnLand(chapter, CareerSorties.HarvestSites(chapter, TestZrdr.Root, TestZrdr.Chapter(chapter), TestZrdr.Mission));
        var spec = CareerSorties.Generate(chapter, Contract(3, 1, chapter), harvested, 1);
        if (!CareerSorties.CanFly(chapter, JobType.GroundDefence))
        {
            Assert.Null(spec);
            return;
        }

        var buildings = spec!.Targets.Where(t => t.Prefab != MissionGenerator.FlakPrefab).ToList();
        _out.WriteLine($"{chapter}: {buildings.Count} buildings, {spec.Targets.Count - buildings.Count} flak, {spec.Enemies.Count(e => e.Wave == EnemyWave.Initial)} + {spec.Enemies.Count(e => e.Wave == EnemyWave.Reserve)} raiders");
        Assert.NotEmpty(buildings);
        Assert.All(buildings, b => Assert.True(Flat(b, buildings[0]) <= Tunes.Contracts.GroundDefenceRadius));
        Assert.True(spec.Targets.Count > buildings.Count);
    }

    [ExtractedDataFact]
    public void TheSuitesSeed_IsAFarThreat3GroundDefence_OfThreeBuildingsOnHawaii()
    {
        var harvested = CareerLandSites.Load(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_land_sites.json"))
            .OnLand("C3", CareerSorties.HarvestSites("C3", TestZrdr.Root, TestZrdr.Chapter("C3"), TestZrdr.Mission));
        var offer = ContractBoard.FirstOffer(GroundSeed);
        var spec = CareerSorties.Generate("C3", offer, harvested, 1)!;
        Assert.Equal(("C3", JobType.GroundDefence, 3), (offer.Chapter, offer.Job, offer.Threat));
        Assert.Null(spec.Zeppelin);
        Assert.Equal((3, 4), (spec.Targets.Count(t => t.Prefab != MissionGenerator.FlakPrefab), spec.Targets.Count(t => t.Prefab == MissionGenerator.FlakPrefab)));
        Assert.Equal((5, 2), (spec.Enemies.Count(e => e.Wave == EnemyWave.Initial), spec.Enemies.Count(e => e.Wave == EnemyWave.Reserve)));
        var modifiers = ContractModifiers.Roll(offer, CareerWeather.None, Tunes);
        Assert.False(modifiers.Ambush);
        Assert.Empty(modifiers.Bonuses);
    }

    private static Contract Contract(int threat, ulong seed, string chapter = "C3") =>
        new(0, JobType.GroundDefence, EmployerKind.Corporation, threat, 1000, 0, 0, seed, chapter);

    private static float Flat(TargetPlacement a, TargetPlacement b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

    // MissionGeneratorTests' three nets on a 500 m grid, so a cluster forms anywhere.
    private static SiteCatalogue Catalogue()
    {
        var nets = new List<AiNet>();
        for (int n = 0; n < 3; n++)
        {
            nets.Add(new AiNet
            {
                Id = n + 1,
                Name = $"Route{n}",
                Nodes = Enumerable.Range(0, 6).Select(i => new AiNetNode(new Vector3((n * 3000f) + (i * 500f), 400f, -i * 500f), Array.Empty<float>())).ToList(),
                Edges = Enumerable.Range(0, 5).Select(i => (i, i + 1)).ToList(),
            });
        }

        return SiteCatalogue.Build(nets, Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>());
    }
}
