using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Ai;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using Godot;
using Xunit;
using Xunit.Abstractions;

namespace CSVM.Tests;

/// <summary>The Instant Action presets as unique contracts: the board's offer gate, each preset's mission, and an
/// exhibition's pay by the danger zones flown.</summary>
public class UniqueContractsTests
{
    private static readonly CareerTunes Tunes = CareerTunes.Default;

    private readonly ITestOutputHelper _out;

    public UniqueContractsTests(ITestOutputHelper output) => _out = output;

    private static IReadOnlyList<InstantActionPreset> Presets => InstantAction.Presets;

    [Fact]
    public void TheGate_OffersAPortsWorldsPresets_FromTheFameLine_EachUntilTaken()
    {
        var hollywood = CareerPorts.Of("hollywood")!;
        int line = Tunes.Contracts.UniqueFameThreshold;
        Assert.Null(UniqueContracts.OfferAt(hollywood, line - 1, null, Tunes));
        Assert.Equal(8, UniqueContracts.OfferAt(hollywood, line, null, Tunes));
        Assert.Equal(13, UniqueContracts.OfferAt(hollywood, line, new[] { 8 }, Tunes));
        Assert.Equal(18, UniqueContracts.OfferAt(hollywood, line, new[] { 8, 13 }, Tunes));
        Assert.Null(UniqueContracts.OfferAt(hollywood, line, new[] { 8, 13, 18 }, Tunes));

        // A generated world's port offers none, though it stands over a preset's chapter.
        var barstow = CareerPorts.Of("barstow")!;
        Assert.Equal("C2", barstow.World);
        Assert.Null(UniqueContracts.OfferAt(barstow, 1000, null, Tunes));

        // Every preset's world has an original port, so each is offered somewhere.
        Assert.All(Enumerable.Range(0, Presets.Count), i => Assert.Contains(CareerPorts.All,
            p => UniqueContracts.OfferAt(p, line, Enumerable.Range(0, i).Where(j => Presets[j].Environment == Presets[i].Environment).ToArray(), Tunes) == i));
    }

    [Fact]
    public void TheBoard_HoldsOneUniqueLast_AndNoOwnOfferMoves()
    {
        var port = CareerPorts.Of("hollywood")!;
        var plain = new ContractBoard(port);
        plain.Refresh(77, 1, Tunes, fame: Tunes.Contracts.UniqueFameThreshold, taken: new[] { 8, 13, 18 });
        var board = new ContractBoard(port);
        board.Refresh(77, 1, Tunes, fame: Tunes.Contracts.UniqueFameThreshold);

        Assert.DoesNotContain(plain.Offers, c => c.Preset != null);
        Assert.Equal(plain.Offers, board.Offers.Take(plain.Offers.Count));
        var unique = board.Offers[^1];
        Assert.Equal(8, unique.Preset);
        Assert.Equal(UniqueContracts.IdBase - 8, unique.Id);
        Assert.Single(board.Offers, c => c.Preset != null);

        // A refresh keeps it; taken, the next of the world stands in its place.
        board.Refresh(77, 2, Tunes, fame: Tunes.Contracts.UniqueFameThreshold);
        Assert.Single(board.Offers, c => c.Preset != null);
        Assert.NotNull(board.Accept(unique.Id));
        board.Refresh(77, 3, Tunes, fame: Tunes.Contracts.UniqueFameThreshold, taken: new[] { 8 });
        Assert.Equal(13, board.Offers.Single(c => c.Preset != null).Preset);
    }

    [Fact]
    public void ACareer_TakesAUniqueOnce_AndSavesIt_AndAnOlderSaveLoads()
    {
        var planes = Enumerable.Range(0, 2).Select(i => new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern });
        var state = CareerState.New("Show Gang", 0x4_97, planes, Tunes);
        Assert.DoesNotContain(state.Voyage.Board.Offers, c => c.Preset != null);
        state.Notoriety.Fame = Tunes.Contracts.UniqueFameThreshold;
        state.AdvanceDays(1);
        var unique = state.Voyage.Board.Offers.Single(c => c.Preset != null);
        Assert.Equal(CareerPorts.Start.World, Presets[unique.Preset!.Value].Environment);

        // On the board, the save keeps the preset.
        var reloaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(unique, reloaded.Voyage.Board.Offers.Single(c => c.Preset != null));

        Assert.Equal(unique.Preset, state.Jobs.Accept(unique.Id)!.Preset);
        Assert.Equal(new[] { unique.Preset!.Value }, state.Jobs.FlownPresets);
        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(state.Jobs.FlownPresets, loaded.Jobs.FlownPresets);
        Assert.Equal(unique.Preset, loaded.Jobs.ActiveContract!.Preset);
        loaded.AdvanceDays(1);
        Assert.DoesNotContain(loaded.Voyage.Board.Offers, c => c.Preset == unique.Preset);

        // A save from before the unique contracts holds neither key, and has taken none.
        var old = JsonNode.Parse(text)!.AsObject();
        old.Remove("flownPresets");
        old.Remove("activeContract");
        Assert.Empty(CareerStore.Deserialize(old.ToJsonString())!.Jobs.FlownPresets);

        // A preset off the table, as an edited save holds, loads as an ordinary contract, and a flown one is no index.
        Assert.Equal(19, Presets.Count);
        foreach (int bad in new[] { 19, -1 })
        {
            var edited = JsonNode.Parse(text)!.AsObject();
            edited["activeContract"]!["preset"] = bad;
            edited["flownPresets"] = new JsonArray(bad);
            var odd = CareerStore.Deserialize(edited.ToJsonString())!;
            Assert.Null(odd.Jobs.ActiveContract!.Preset);
            Assert.Null(UniqueContracts.PresetOf(bad));
            odd.AdvanceDays(1);
        }
    }

    [Fact]
    public void EveryPreset_MapsToItsJob_AndFliesItsWaves()
    {
        var jobs = Presets.Select(UniqueContracts.JobOf).ToList();
        Assert.Equal(5, jobs.Count(j => j == JobType.Duel));
        Assert.Equal(5, jobs.Count(j => j == JobType.Patrol));
        Assert.Equal(5, jobs.Count(j => j == JobType.ZeppelinAssault));
        Assert.Equal(new[] { 1, 5, 9, 17 }, Enumerable.Range(0, Presets.Count).Where(i => jobs[i] == JobType.Exhibition));

        for (int i = 0; i < Presets.Count; i++)
        {
            var preset = Presets[i];
            var port = CareerPorts.All.Single(p => p.Biome == null && p.World == preset.Environment);
            var contract = UniqueContracts.Offer(i, port, 77, 1, Tunes);
            var spec = MissionGenerator.Generate(contract, Catalogue(), 2, Tunes)!;

            // Flown as set up: no rolled weather, night, ambush, bonus or third party.
            var rolled = ContractModifiers.Roll(contract, CareerWeather.Load(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_weather.json")), Tunes);
            Assert.True(rolled is { Weather: null, Night: false, Ambush: false, DoubleCross: false, Bonuses.Count: 0 });
            Assert.Same(spec, MissionGenerator.WithThirdParties(spec, contract, heat: 100, fame: 100, tunes: Tunes));
            _out.WriteLine($"{i} {preset.Name}: {contract.Job}, threat {contract.Threat}, fee {contract.Fee}, against {contract.TargetFaction ?? "none"}, {spec.Enemies.Count} enemies");

            Assert.Equal((jobs[i], i, preset.Environment), (contract.Job, contract.Preset!.Value, contract.Chapter));
            Assert.InRange(contract.Threat, 1, 5);
            Assert.True(contract.Fee > 0 && contract.Fee % 100 == 0);
            Assert.Equal(contract.Job, spec.Job);
            if (jobs[i] == JobType.Duel)
            {
                // Priced from the middle of the threat band, not its top.
                var band = Tunes.Contracts.FeeBand(contract.Threat);
                Assert.Equal((int)Math.Round((band.Min + band.Max) / 2.0 / 100 * Tunes.Contracts.DuelFeeFactor * Tunes.Contracts.UniqueFeeFactor * Tunes.FeeScale, MidpointRounding.AwayFromZero) * 100, contract.Fee);
                Assert.True(contract.Fee < band.Max * Tunes.Contracts.DuelFeeFactor * Tunes.Contracts.UniqueFeeFactor * Tunes.FeeScale);
                Assert.Single(spec.Enemies, e => e.Ace);
                continue;
            }

            // Each wave's count, airframe and skill, the first the initial wave and the rest the reserve.
            Assert.Equal(preset.Waves.SelectMany((w, k) => Enumerable.Repeat((w.Aircraft, k == 0), w.Count)),
                spec.Enemies.Select(e => (InstantAction.Airframes[e.Airframe].Name, e.Wave == EnemyWave.Initial)));
            Assert.Equal(preset.Waves.SelectMany(w => Enumerable.Repeat(w.Skill switch { "novice" => SkillTier.Rookie, "ace" => SkillTier.Ace, _ => SkillTier.Veteran }, w.Count)),
                spec.Enemies.Select(e => e.Skill));
            Assert.Equal(preset.Waves.SelectMany(w => Enumerable.Repeat(UniqueContracts.FactionOf(w.Militia), w.Count)), spec.Enemies.Select(e => e.Faction));
            Assert.Equal(preset.Waves.SelectMany(w => Enumerable.Repeat(w.Militia, w.Count)), spec.Enemies.Select(e => e.Livery));

            // The briefing names the preset and every wave as it is set up.
            var lines = CareerBriefing.Lines(spec);
            Assert.Contains($"Unique: {preset.Name}.", lines);
            Assert.All(preset.Waves, w => Assert.Contains(lines, l => l.Contains($"{w.Count} {w.Militia} {w.Aircraft}, {w.Skill}", StringComparison.Ordinal)));
            Assert.Equal(ReserveTrigger.HalfFirstWaveDown, spec.ReserveTrigger);
            switch (jobs[i])
            {
                case JobType.ZeppelinAssault:
                    Assert.NotNull(spec.EnemyZeppelin);
                    Assert.Contains(spec.Objectives, o => o.Kind == ObjectiveKind.DestroyZeppelin && o.Primary);
                    break;
                case JobType.Patrol:
                    Assert.Equal(preset.Waves.Length > 1 ? 2 : 1, spec.Objectives.Count(o => o.Kind == ObjectiveKind.DestroyWave && o.Primary));
                    break;
                default:
                    var zones = new[] { new Vector3(0f, 300f, 0f), new Vector3(1000f, 300f, 0f), new Vector3(2000f, 300f, 0f) };
                    var show = UniqueContracts.WithZones(UniqueContracts.WithCameras(spec, Tunes), zones);
                    Assert.Equal(zones, show.Waypoints);
                    Assert.Equal(new[] { new MissionObjective(ObjectiveKind.FlyZones, true) }, show.Objectives);
                    Assert.Equal(spec.Objectives, show.Objectives);
                    Assert.Equal(2, show.ThirdParties.Count(t => t.Camera && t.Team == AimAssist.PlayerTeam && t.Airframe == Tunes.Contracts.CameraPlaneAirframe));
                    break;
            }
        }

        // The factions are the career's by the militia's livery; the player's own militia is none.
        Assert.Equal("russian", UniqueContracts.FactionOf("Russian"));
        Assert.Null(UniqueContracts.FactionOf(InstantAction.PlayerMilitia));
    }

    [Fact]
    public void AContractOfNoPreset_IsGeneratedAsBefore()
    {
        var contract = new Contract(1, JobType.Patrol, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3");
        var before = MissionGenerator.Generate(contract, Catalogue(), 2, Tunes)!;
        Assert.Same(before, UniqueContracts.Fly(before, contract, Tunes));
        Assert.Same(before, UniqueContracts.WithZones(before, new[] { Vector3.Zero }));
        Assert.Same(before, UniqueContracts.WithCameras(before, Tunes));
    }

    [Theory]
    [InlineData(0, 4, true, 0)]
    [InlineData(1, 4, false, 25)]
    [InlineData(2, 4, false, 50)]
    [InlineData(4, 4, true, 100)]
    [InlineData(0, 0, true, 100)]
    [InlineData(0, 0, false, 0)]
    public void AnExhibition_PaysItsFeeAndFame_ByTheZonesFlown(int flown, int zones, bool primary, int percent)
    {
        var result = new SortieResult { PrimaryMet = primary, Zones = zones, ZonesFlown = flown };
        Assert.Equal(percent / 100.0, CareerTunes.ExhibitionPay(result), 6);

        var planes = new[] { new CustomPlaneDef { Name = "Show Plane", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern } };
        var state = CareerState.New("Show Gang", 0x4_97, planes, CareerTunes.Quiet);
        var show = UniqueContracts.Offer(1, CareerPorts.Of("manhattan")!, 77, state.Day, state.Tunes);
        state.Jobs.ActiveContract = show;
        int cash = state.Ledger.Cash;
        state.CompleteSortie(result);

        int fee = (int)Math.Round(show.Fee * percent / 100.0, MidpointRounding.AwayFromZero);
        Assert.Equal(fee, state.Ledger.Entries.Where(e => e.Category == LedgerCategory.ContractFee).Sum(e => e.Cash));
        int fame = (primary ? state.Tunes.Heat.FamePerContract : 0) + (int)Math.Round(state.Tunes.Heat.ExhibitionFame * percent / 100.0, MidpointRounding.AwayFromZero);
        Assert.Equal(fame, Heat.FameOf(show, result, state.Tunes));
        _out.WriteLine($"{flown} of {zones}: fee {fee} of {show.Fee}, fame {fame}, cash {cash} -> {state.Ledger.Cash}");
    }

    [Fact]
    public void AUniqueWon_CostsEveryWavesMilitiaItsStanding()
    {
        var standing = new Standing();
        var gemini = UniqueContracts.Offer(7, CareerPorts.Of("catalina")!, 77, 1, Tunes);
        standing.Weigh(gemini, true, Factions.Shipped, Tunes);
        Assert.Equal(new[] { "hughes-aviation", "blake-aviation" }, UniqueContracts.TargetsOf(UniqueContracts.PresetOf(gemini)!));
        Assert.All(UniqueContracts.TargetsOf(UniqueContracts.PresetOf(gemini)!), f => Assert.Equal(-Tunes.Heat.StandingTargetLoss, standing.Of(f)));
    }

    // Three fixed nets on a 500 m grid at 400 m altitude, and the hull every world's IA1 arms.
    private static SiteCatalogue Catalogue()
    {
        var nets = new List<AiNet>();
        for (int n = 0; n < 3; n++)
        {
            nets.Add(new AiNet
            {
                Id = n + 1,
                Name = $"Route{n}",
                Nodes = Enumerable.Range(0, 6).Select(i => new AiNetNode(new Vector3((n * 3000f) + (i * 500f), 400f, -i * 500f), new float[0])).ToList(),
                Edges = Enumerable.Range(0, 5).Select(i => (i, i + 1)).ToList(),
            });
        }

        var hull = new ZeppelinSite(new Vector3(500f, 300f, -500f), 90f, "HullNet", SiteCatalogue.ClientFallbackNode, "IA1", null);
        return SiteCatalogue.Build(nets, new SpawnPoint[0], new[] { hull });
    }
}
