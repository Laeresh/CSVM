using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Spec;
using Xunit;

namespace CSVM.Tests;

[CollectionDefinition(nameof(ScenarioLibraryCurrent), DisableParallelization = true)]
public class ScenarioLibraryCurrent
{
}

/// <summary>Scenarios as unique contracts: their threat, the board offering them, a file changed or removed after its offer, and the
/// save. It sets <see cref="ScenarioLibrary.Current"/>, so it runs alone.</summary>
[Trait("Tier", "Quick")]
[Collection(nameof(ScenarioLibraryCurrent))]
public class ScenarioContractsTests
{
    private static readonly CareerTunes Tunes = CareerTunes.Default;

    // A board that draws a scenario on every refresh, so a test with one admitted scenario pins its offer.
    private static readonly CareerTunes Sure = Tunes with { Contracts = Tunes.Contracts with { ScenarioOfferChance = 1 } };

    // The skulls each preset rated through UniqueContracts.ThreatOf before C22 routed it through the scenario path.
    private static readonly int[] PresetSkulls = { 3, 2, 5, 4, 2, 2, 5, 5, 3, 3, 5, 3, 4, 5, 5, 4, 5, 3, 5 };

    [Fact]
    public void EveryPreset_RatesTheSameSkulls_ThroughItsScenario()
    {
        Assert.Equal(PresetSkulls.Length, InstantAction.Presets.Count);
        for (int i = 0; i < InstantAction.Presets.Count; i++)
        {
            var preset = InstantAction.Presets[i];
            Assert.Equal(PresetSkulls[i], UniqueContracts.ThreatOf(UniqueContracts.ScenarioOf(preset), Tunes));
            Assert.Equal(PresetSkulls[i], UniqueContracts.ThreatOf(preset, Tunes));
            Assert.Equal(Frozen(preset), UniqueContracts.ThreatOf(preset, Tunes));
        }
    }

    [Fact]
    public void AScenariosThreat_IsItsEnemiesValue_AlliesLowerNothing_AndAWeakOnePaysTheFloor()
    {
        var rookie = Read(Patrol("""[ { "plane": "Fury", "count": 1, "wave": 1, "skill": "Rookie" } ]"""));
        Assert.Equal(1, UniqueContracts.ThreatOf(rookie, Tunes));
        var aces = Read(Patrol("""[ { "plane": "Fury", "count": 8, "wave": 1, "skill": "Ace" }, { "plane": "Fury", "count": 8, "wave": 2, "skill": "Ace" } ]"""));
        Assert.Equal(5, UniqueContracts.ThreatOf(aces, Tunes));

        var middling = Read(Patrol("""[ { "plane": "Fury", "count": 3, "wave": 1, "skill": "Veteran" } ]"""));
        int skulls = UniqueContracts.ThreatOf(middling, Tunes);
        int value = 3 * (int)Math.Round(MissionGenerator.PlaneValue(Airframe("Fury")) * Tunes.Contracts.SkillFactors[(int)SkillTier.Veteran]);
        Assert.Equal(Math.Clamp((int)Math.Ceiling((double)value / Tunes.Contracts.BudgetPerSkull), 1, 5), skulls);
        var allies = new ScenarioFlight("Fury", 8, null, 1, SkillTier.Ace, null);
        Assert.Equal(skulls, UniqueContracts.ThreatOf(middling with { Allies = new[] { allies, allies } }, Tunes));
    }

    [Fact]
    public void APortOffersItsWorldsScenarios_AfterItsPresets_EachOnceTaken()
    {
        var was = ScenarioLibrary.Current;
        try
        {
            string root = TestData.TempDir();
            Folder(root, "c1c-patrol", Patrol("""[ { "plane": "Fury", "count": 2, "wave": 1, "skill": "Veteran" } ]""", "C1C"));
            Folder(root, "c2-patrol", Patrol("""[ { "plane": "Fury", "count": 1, "wave": 1, "skill": "Rookie" } ]""", "C2"));
            Folder(root, "desert", Patrol("""[ { "plane": "Fury", "count": 1, "wave": 1, "skill": "Rookie" } ]""", "desert", 7));
            Open(root);
            int line = Tunes.Contracts.UniqueFameThreshold;
            var astoria = CareerPorts.Of("astoria")!;
            var hollywood = CareerPorts.Of("hollywood")!;
            var barstow = CareerPorts.Of("barstow")!;

            Assert.Empty(UniqueContracts.ScenariosAt(astoria, line - 1, null, Tunes));
            Assert.Equal("c1c-patrol", UniqueContracts.ScenariosAt(astoria, line, null, Tunes).Single().Id);
            Assert.Empty(UniqueContracts.ScenariosAt(astoria, line, new[] { "C1C-PATROL" }, Tunes));
            Assert.Equal("c2-patrol", UniqueContracts.ScenariosAt(hollywood, line, null, Tunes).Single().Id);
            Assert.Equal("desert", UniqueContracts.ScenariosAt(barstow, line, null, Tunes).Single().Id);

            // Hollywood's presets come first; with them taken, its scenario stands last on the board.
            var board = new ContractBoard(hollywood);
            board.Refresh(77, 1, Tunes, fame: line);
            Assert.Equal(8, board.Offers.Single(c => c.Unique).Preset);
            var plain = new ContractBoard(hollywood);
            plain.Refresh(77, 1, Tunes, fame: line - 1);
            board = new ContractBoard(hollywood);
            board.Refresh(77, 1, Sure, fame: line, taken: new[] { 8, 13, 18 });
            Assert.Equal(plain.Offers, board.Offers.Take(plain.Offers.Count));
            var offer = board.Offers[^1];
            var loaded = ScenarioLibrary.Current.Find("c2-patrol")!;
            Assert.Equal(("c2-patrol", loaded.Hash, (int?)null), (offer.Scenario, offer.ScenarioHash, offer.Preset));
            Assert.Equal(UniqueContracts.ScenarioIdBase - UniqueContracts.KeyOf("c2-patrol"), offer.Id);
            Assert.Equal((JobType.Patrol, 1, "C2", (GeneratedStage?)null), (offer.Job, offer.Threat, offer.Chapter, offer.Generated));
            Assert.Equal(Fee(JobType.Patrol, 1), offer.Fee);
            Assert.Same(loaded.Scenario, UniqueContracts.ScenarioOf(offer));
            Assert.Equal("Scenario", UniqueContracts.NameOf(offer));

            // A biome's scenario flies its own world at its seed at the biome's port.
            var desert = new ContractBoard(barstow);
            desert.Refresh(77, 1, Sure, fame: line);
            Assert.Equal(new GeneratedStage("desert", 7, false), desert.Offers.Single(c => c.Unique).Generated);

            // Taken once, it is offered no more.
            Assert.NotNull(board.Accept(offer.Id));
            board.Refresh(77, 2, Sure, fame: line, taken: new[] { 8, 13, 18 }, takenScenarios: new[] { "c2-patrol" });
            Assert.DoesNotContain(board.Offers, c => c.Unique);
        }
        finally
        {
            ScenarioLibrary.Current = was;
        }
    }

    [Fact]
    public void AScenarioChangedOrRemovedAfterItsOffer_IsWithdrawn_AndFliesNoneOfIt()
    {
        var was = ScenarioLibrary.Current;
        try
        {
            string root = TestData.TempDir();
            Folder(root, "mine", Patrol("""[ { "plane": "Fury", "count": 1, "wave": 1, "skill": "Rookie" } ]""", "C1C"));
            Open(root);
            var astoria = CareerPorts.Of("astoria")!;
            var board = new ContractBoard(astoria);
            board.Refresh(77, 1, Sure, fame: Tunes.Contracts.UniqueFameThreshold);
            var first = board.Offers.Single(c => c.Unique);
            Assert.Single(Flown(first).Enemies, e => !e.Ace);

            // A launch that read no player folder cannot tell the file gone, so the offer stands.
            ScenarioLibrary.Current = ScenarioLibrary.Open(Path.Combine(root, "no-shipped"), null, ModPlanes.Open(root));
            board.Refresh(77, 1, Sure, fame: Tunes.Contracts.UniqueFameThreshold);
            Assert.Contains(first, board.Offers);

            // Edited: the old offer is withdrawn and the new content offered at its own threat; the old contract flies as generated.
            Folder(root, "mine", Patrol("""[ { "plane": "Fury", "count": 8, "wave": 1, "skill": "Ace" } ]""", "C1C"));
            Open(root);
            Assert.Null(UniqueContracts.ScenarioOf(first));
            Assert.Equal(Flown(first with { Scenario = null, ScenarioHash = null }).Enemies, Flown(first).Enemies);
            board.Refresh(77, 2, Sure, fame: Tunes.Contracts.UniqueFameThreshold);
            var second = board.Offers.Single(c => c.Unique);
            Assert.NotEqual(first.ScenarioHash, second.ScenarioHash);
            Assert.True(second.Threat > first.Threat);

            // Removed: withdrawn, nothing in its place.
            Directory.Delete(Path.Combine(ScenarioLibrary.FolderIn(root), "mine"), true);
            Open(root);
            board.Refresh(77, 3, Sure, fame: Tunes.Contracts.UniqueFameThreshold);
            Assert.DoesNotContain(board.Offers, c => c.Unique);
        }
        finally
        {
            ScenarioLibrary.Current = was;
        }
    }

    [Fact]
    public void ACareer_TakesAScenarioOnce_AndSavesIt_AndAnOlderSaveLoads()
    {
        var was = ScenarioLibrary.Current;
        try
        {
            string root = TestData.TempDir();
            Folder(root, "start", Patrol("""[ { "plane": "Fury", "count": 1, "wave": 1, "skill": "Rookie" } ]""", CareerPorts.Start.World));
            Folder(root, "start-copy", Patrol("""[ { "plane": "Fury", "count": 1, "wave": 1, "skill": "Rookie" } ]""", CareerPorts.Start.World));
            Open(root);
            var planes = Enumerable.Range(0, 2).Select(i => new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern });
            var state = CareerState.New("Show Gang", 0x4_97, planes, Sure);
            state.Jobs.FlownPresets = Enumerable.Range(0, InstantAction.Presets.Count).ToArray();
            state.Notoriety.Fame = Tunes.Contracts.UniqueFameThreshold;
            state.AdvanceDays(1);
            var unique = state.Voyage.Board.Offers.Single(c => c.Unique);
            Assert.Contains(unique.Scenario, new[] { "start", "start-copy" });
            Assert.Equal(unique, CareerStore.Deserialize(CareerStore.Serialize(state))!.Voyage.Board.Offers.Single(c => c.Unique));

            Assert.Equal(unique.Scenario, state.Jobs.Accept(unique.Id)!.Scenario);
            Assert.Equal(new[] { unique.Scenario!, unique.ScenarioHash! }, state.Jobs.FlownScenarios);
            string text = CareerStore.Serialize(state);
            var loaded = CareerStore.Deserialize(text)!;
            Assert.Equal(state.Jobs.FlownScenarios, loaded.Jobs.FlownScenarios);
            Assert.Equal(unique, loaded.Jobs.ActiveContract);
            // Its byte-identical copy is taken with it, by the hash.
            loaded.AdvanceDays(1);
            Assert.DoesNotContain(loaded.Voyage.Board.Offers, c => c.Unique);

            // A save from before scenario contracts holds neither key, and has taken none.
            var old = JsonNode.Parse(text)!.AsObject();
            old.Remove("flownScenarios");
            old.Remove("activeContract");
            Assert.Empty(CareerStore.Deserialize(old.ToJsonString())!.Jobs.FlownScenarios);
        }
        finally
        {
            ScenarioLibrary.Current = was;
        }
    }

    [Fact]
    public void APortsBoard_RollsItsScenarios_OnSomeRefreshes_InAnOrderEachCareerReplays()
    {
        var was = ScenarioLibrary.Current;
        try
        {
            string root = TestData.TempDir();
            var ids = new[] { "alpha", "bravo", "charlie" };
            foreach (string id in ids)
            {
                Folder(root, id, Patrol($$"""[ { "plane": "Fury", "count": {{Array.IndexOf(ids, id) + 1}}, "wave": 1, "skill": "Rookie" } ]""", "C1C"));
            }

            Open(root);
            var astoria = CareerPorts.Of("astoria")!;
            var orders = Enumerable.Range(1, 100).Select(seed => Walk(astoria, (ulong)seed)).ToList();

            // Each career offers every scenario, the first not on the first day in every career, and the order varies.
            Assert.All(orders, o => Assert.Equal(ids, o.Order.OrderBy(id => id, StringComparer.Ordinal)));
            Assert.Equal(ids, orders.Select(o => o.Order[0]).Distinct().OrderBy(id => id, StringComparer.Ordinal));
            Assert.True(orders.Select(o => string.Join(",", o.Order)).Distinct().Count() > 3);
            Assert.Contains(orders, o => o.Days[0] > 1);
            Assert.Contains(orders, o => o.Days[0] == 1);

            // A refresh with the slot empty draws one at about the tune's chance.
            double drawn = Enumerable.Range(1, 2000).Count(day => UniqueContracts.ScenarioAt(astoria, Tunes.Contracts.UniqueFameThreshold, null, 5, day, Tunes) != null) / 2000.0;
            Assert.InRange(drawn, Tunes.Contracts.ScenarioOfferChance - 0.05, Tunes.Contracts.ScenarioOfferChance + 0.05);

            // A career replays the same draws from its seed.
            var again = Walk(astoria, 42);
            Assert.Equal(orders[41].Order, again.Order);
            Assert.Equal(orders[41].Days, again.Days);
        }
        finally
        {
            ScenarioLibrary.Current = was;
        }

        // Each day a fresh board's scenario offer is taken the day it stands, until none is left: the ids in order and their days.
        static (string[] Order, int[] Days) Walk(Port port, ulong seed)
        {
            var board = new ContractBoard(port);
            var presets = Enumerable.Range(0, InstantAction.Presets.Count).ToArray();
            var taken = new List<string>();
            var days = new List<int>();
            for (int day = 1; day <= 200 && UniqueContracts.ScenariosAt(port, Tunes.Contracts.UniqueFameThreshold, taken, Tunes).Count > 0; day++)
            {
                board.Refresh(seed, day, Tunes, fame: Tunes.Contracts.UniqueFameThreshold, taken: presets, takenScenarios: taken);
                if (board.Offers.SingleOrDefault(c => c.Unique) is { } offer)
                {
                    Assert.Equal(UniqueContracts.ScenarioIdBase - UniqueContracts.KeyOf(offer.Scenario!), offer.Id);
                    board.Accept(offer.Id);
                    taken.Add(offer.Scenario!);
                    days.Add(day);
                }
            }

            return (taken.ToArray(), days.ToArray());
        }
    }

    [Fact]
    public void ABoardScenarioThatFixesSeats_SeatsByItsLoans_APresetByNone()
    {
        var was = ScenarioLibrary.Current;
        try
        {
            string root = TestData.TempDir();
            Folder(root, "loaned", Patrol("""[ { "plane": "Fury", "count": 1, "wave": 1, "skill": "Rookie" } ]""", CareerPorts.Start.World)
                .Replace("\"job\": \"Patrol\",", "\"job\": \"Patrol\", \"gang\": { \"captainPlane\": \"Fury\", \"wingmanSeats\": [null] },", StringComparison.Ordinal));
            Open(root);
            var stock = Flight.Weapons.StockLoadouts.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "stock_loadouts.json"));
            var planes = Enumerable.Range(0, 3).Select(i => new CustomPlaneDef { Name = $"Plane {i}", Airframe = 5, Engine = 1, PaintPattern = CustomPlaneDef.StockPattern });
            var state = CareerState.New("Show Gang", 0x4_97, planes, Sure);
            state.Jobs.FlownPresets = Enumerable.Range(0, InstantAction.Presets.Count).ToArray();
            state.Notoriety.Fame = Tunes.Contracts.UniqueFameThreshold;
            state.AdvanceDays(1);
            var unique = state.Voyage.Board.Offers.Single(c => c.Unique);
            Assert.Equal("loaned", unique.Scenario);
            var loans = SortieOrder.Loans(unique, stock)!;
            Assert.Equal(new[] { "Fury", null }, loans.Select(l => l?.Name));

            // A preset's or a generated contract binds no seats.
            Assert.Null(SortieOrder.Loans(unique with { Scenario = null, ScenarioHash = null, Preset = 0 }, stock));
            Assert.Null(SortieOrder.Loans(state.Voyage.Board.Offers.First(c => !c.Unique), stock));

            // The career's flight check orders exactly the two seats, the captain on the loan and the wingman in a gang plane.
            state.Jobs.Accept(unique.Id);
            var pilots = state.Hands.Crew.Where(c => c.IsPilot && c.IsFit).Select(c => c.Id).ToList();
            var three = new[] { SeatPick.Slug(SortieOrder.LoanPlane(0)), SeatPick.Slug(0) with { Pilot = pilots[0] }, SeatPick.Slug(1) with { Pilot = pilots[^1] } };
            Assert.Null(SortieOrder.Create(state, three, _ => 0, out string? refusal, loans: loans));
            Assert.Equal("This sortie flies 2 seats", refusal);
            var order = SortieOrder.Create(state, three.Take(2).ToList(), _ => 0, out refusal, loans: loans);
            Assert.True(order != null, refusal);
            Assert.Same(loans[0], order!.Seats[0].Loan);
            Assert.Equal(0, order.Seats[1].Plane);
        }
        finally
        {
            ScenarioLibrary.Current = was;
        }
    }

    [Fact]
    public void ABoardScenariosTimeAndWeather_AreNamedAndFlown_BySoloAndGuest_AndOnlyTheWeatherPays()
    {
        var was = ScenarioLibrary.Current;
        try
        {
            string root = TestData.TempDir();
            string night = Patrol("""[ { "plane": "Fury", "count": 1, "wave": 1, "skill": "Rookie" } ]""", "appalachia", 7).Replace("\"seed\": 7", "\"seed\": 7, \"time\": \"night\"", StringComparison.Ordinal);
            Folder(root, "night", night);
            Open(root);
            var board = new ContractBoard(CareerPorts.Of("bluefield")!);
            board.Refresh(77, 1, Sure, fame: Tunes.Contracts.UniqueFameThreshold);
            var offer = board.Offers.Single(c => c.Unique);
            var m = ContractModifiers.Roll(offer, CareerWeather.None, Tunes);
            Assert.Equal(BiomeProfile.SkyTime.Night, m.Time);
            Assert.False(m.RolledNight);
            Assert.Equal((offer.Fee, offer.Threat), (m.Fee(offer.Fee, Tunes), m.Threat(offer.Threat, CareerTunes.RevealAll, Tunes)));

            var cli = SessionSpec.Parse(Array.Empty<string>());
            var build = new CustomPlaneDef { Name = "Guest Plane", Airframe = 5, Engine = 1 };
            var sortie = CareerSorties.SortieOf(offer, 1) with
            {
                Seats = new[] { new CareerSeatSpec(0, build, new int[9], 0, null), new CareerSeatSpec(1, build, new int[9], 0, null, Guest: 1) },
            };
            var solo = SessionSpec.FromCareer(cli, CareerSorties.ChapterOf(offer), sortie, new[] { "player_bhawk" });
            var guest = CareerCoop.GuestSpec(cli, CareerCoop.Read(CareerCoop.Write(new CareerCoopWord(CareerSorties.ChapterOf(offer), null, sortie)))!, 1)!;
            Assert.Equal((BiomeProfile.SkyTime?)BiomeProfile.SkyTime.Night, solo.World.SkyTime);
            Assert.Equal((BiomeProfile.SkyTime?)BiomeProfile.SkyTime.Night, guest.World.SkyTime);

            // The same file with a weather: solo and guest fly it, the guest reading its own copy of the file, and cut sight alike.
            Folder(root, "night", night.Replace("\"time\": \"night\"", "\"time\": \"night\", \"weather\": \"storm\"", StringComparison.Ordinal));
            Open(root);
            board = new ContractBoard(CareerPorts.Of("bluefield")!);
            board.Refresh(77, 1, Sure, fame: Tunes.Contracts.UniqueFameThreshold);
            offer = board.Offers.Single(c => c.Unique);
            sortie = CareerSorties.SortieOf(offer, 1) with { Seats = sortie.Seats };
            solo = SessionSpec.FromCareer(cli, CareerSorties.ChapterOf(offer), sortie, new[] { "player_bhawk" });
            guest = CareerCoop.GuestSpec(cli, CareerCoop.Read(CareerCoop.Write(new CareerCoopWord(CareerSorties.ChapterOf(offer), null, sortie)))!, 1)!;
            Assert.Equal(BiomeProfile.WeatherKind.Storm, solo.World.Weather);
            Assert.Equal(BiomeProfile.WeatherKind.Storm, guest.World.Weather);
            Assert.Equal(Tunes.Sortie.MinSight, CareerDirector.SightOf(solo.World) * CareerDirector.WeatherSightOf(solo.World), 1e-6f);
            Assert.Equal(CareerDirector.WeatherSightOf(solo.World), CareerDirector.WeatherSightOf(guest.World));
            // The board names the file's storm and pays its share; the night beside it still pays nothing.
            m = ContractModifiers.Roll(offer, CareerWeather.None, Tunes);
            Assert.Equal(BiomeProfile.WeatherKind.Storm, m.Overlay);
            Assert.False(m.RolledNight);
            Assert.Equal(offer.Fee + (int)Math.Round(offer.Fee * Tunes.Contracts.StormFeeShare, MidpointRounding.AwayFromZero), m.Fee(offer.Fee, Tunes));

            // The same file with no time flies by day.
            Folder(root, "night", night.Replace(", \"time\": \"night\"", string.Empty, StringComparison.Ordinal));
            Open(root);
            board = new ContractBoard(CareerPorts.Of("bluefield")!);
            board.Refresh(77, 1, Sure, fame: Tunes.Contracts.UniqueFameThreshold);
            Assert.Equal(BiomeProfile.SkyTime.Day, ContractModifiers.Roll(board.Offers.Single(c => c.Unique), CareerWeather.None, Tunes).Time);
        }
        finally
        {
            ScenarioLibrary.Current = was;
        }
    }

    // The pre-C22 ThreatOf, from the preset's waves: each plane valued at its skill, a zeppelin run's hull added, a duel five.
    private static int Frozen(InstantActionPreset preset)
    {
        if (preset.Waves.Length == 0)
        {
            return 5;
        }

        int value = preset.Waves.Sum(w => w.Count * (int)Math.Round(MissionGenerator.PlaneValue(Airframe(w.Aircraft)) * Tunes.Contracts.SkillFactors[(int)UniqueContracts.SkillOf(w.Skill)]))
            + (preset.MissionType == "zeppelin_run" ? Tunes.Contracts.ZeppelinHullValue : 0);
        return Math.Clamp((int)Math.Ceiling((double)value / Tunes.Contracts.BudgetPerSkull), 1, 5);
    }

    private static MissionSpec Flown(Contract contract) => MissionGenerator.Generate(contract, ScenarioMissionTests.Catalogue(), 1, Tunes)!;

    private static int Fee(JobType job, int threat)
    {
        var band = Tunes.Contracts.FeeBand(threat);
        return (int)Math.Round((band.Min + band.Max) / 2.0 / 100 * Tunes.Contracts.FeeFactor(job) * Tunes.Contracts.UniqueFeeFactor * Tunes.FeeScale, MidpointRounding.AwayFromZero) * 100;
    }

    private static int Airframe(string name) => Enumerable.Range(0, InstantAction.Airframes.Count).First(i => InstantAction.Airframes[i].Name == name);

    private static string Patrol(string flights, string map = "C1", int? seed = null) =>
        $$"""{ "format": 1, "name": "Scenario", "world": { "map": "{{map}}"{{(seed is { } s ? $", \"seed\": {s}" : "")}} }, "job": "Patrol", "enemies": { "flights": {{flights}} } }""";

    private static Scenario Read(string json) => Scenario.Read(json).Scenario ?? throw new InvalidDataException(string.Join("; ", Scenario.Read(json).Reasons));

    private static void Open(string root) =>
        ScenarioLibrary.Current = ScenarioLibrary.Open(Path.Combine(root, "no-shipped"), ScenarioLibrary.FolderIn(root), ModPlanes.Open(root));

    private static void Folder(string root, string id, string json)
    {
        string dir = Path.Combine(ScenarioLibrary.FolderIn(root), id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, ScenarioLibrary.DefinitionFile), json);
    }
}
