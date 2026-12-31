using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using CSVM.Flight.Modes;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.Session.World;
using CSVM.Spec;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's ship names (<see cref="ShipNames"/>). A contract's hull draws one of its owner's from the contract's seed, and
/// a scenario's own name beats it. The gang's ship is the Pandora until it is renamed. The story and the HUD's lines speak of a ship by
/// the name the sortie gives it.</summary>
public class ShipNamesTests
{
    [Fact]
    public void EveryShippedFaction_FindsAPoolOfItsOwn_WhoseNamesFitAndAreNobodyElses()
    {
        var names = ShipNames.Shipped;
        Assert.All(Factions.Shipped.All.Where(f => f.Kind != FactionKind.Broker), f => Assert.True(names.PoolOf(f.Id).Count >= 20, f.Id));
        Assert.All(Enum.GetValues<FactionKind>(), kind => Assert.Contains(Factions.Shipped.All, f => f.Kind == kind));
        var nations = Factions.Shipped.All.Where(f => f.Kind == FactionKind.Nation).ToList();
        Assert.Equal(nations.Count, nations.Select(f => names.PoolOf(f.Id)[0]).Distinct().Count());
        Assert.NotEmpty(names.PoolOf(null));
        Assert.NotEmpty(names.PoolOf("no-such-faction"));

        var all = Factions.Shipped.All.Select(f => names.PoolOf(f.Id)).Distinct().SelectMany(p => p).ToList();
        Assert.Equal(all.Count, all.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(all, n => Assert.Equal(n, ShipNames.Clean(n)));

        // A ship named as a zeppelin class, an airframe or the gang's own would read as one of them.
        var taken = ZeppelinCatalogue.Shipped.Classes.Values.Select(c => c.Title).Concat(InstantAction.Airframes.Select(a => a.Name)).Append(ShipNames.Gang);
        Assert.Empty(all.Intersect(taken, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void AContractsHull_TakesOneNameFromItsSeed_OutOfItsOwnersPool()
    {
        var names = ShipNames.Shipped;
        var contract = Contract(JobType.ZeppelinAssault, 42);
        Assert.Equal(names.Of(contract, enemy: true), names.Of(contract with { Id = 9, Fee = 1 }, enemy: true));
        Assert.Contains(names.Of(contract, enemy: true), names.PoolOf("german"));
        Assert.Contains(names.Of(contract, enemy: false), names.PoolOf("blake-aviation"));
        Assert.True(Enumerable.Range(1, 40).Select(s => names.Of(contract with { Seed = (ulong)s }, enemy: true)).Distinct().Count() > 10);
        Assert.Null(ShipNames.None.Of(contract, enemy: true));

        // Two companies draw from one pool, and still sail under two names.
        var feud = contract with { TargetFaction = null };
        Assert.Same(names.PoolOf(feud.EmployerFaction), names.PoolOf(feud.TargetFaction));
        Assert.All(Enumerable.Range(1, 200).Select(s => feud with { Seed = (ulong)s }), c => Assert.NotEqual(names.Of(c, enemy: false), names.Of(c, enemy: true)));
    }

    [Theory]
    [InlineData(JobType.ClientDefence, false)]
    [InlineData(JobType.Escort, false)]
    [InlineData(JobType.ZeppelinAssault, true)]
    [InlineData(JobType.CargoRaid, true)]
    public void TheBoardsStory_NamesTheShipTheSortieFlies_OnceOnThePageAndOnceInTheBriefing(JobType job, bool enemy)
    {
        var career = new UI.Menu.CareerFeature(() => new CareerStore(Path.Combine(TestData.TempDir(), "Careers")), newSeed: () => 7);
        Assert.True(career.Start("Ship Names"));
        var state = career.Current!;
        for (ulong seed = 1; seed <= 30; seed++)
        {
            var contract = Contract(job, seed);
            var flown = MissionGenerator.Generate(contract, Catalogue(), 1)!;
            string name = (enemy ? flown.EnemyZeppelinName : flown.ClientName)!;
            state.Voyage.Board.Restore(400, new[] { contract });
            string page = UI.Menu.Original.CareerContractsContent.Story(state, contract, career.Weather)!;
            Assert.Equal(2, page.Split("he " + name).Length);

            Assert.True(career.Accept(contract.Id));
            string briefing = Assert.Single(new UI.Campaign.CareerSortieDraft(career, flown, null, _ => 0).Briefing);
            Assert.StartsWith(page, briefing, StringComparison.Ordinal);
            Assert.Equal(2, briefing.Split(name).Length);
            state.Jobs.AbandonContract();
        }
    }

    [Fact]
    public void TheRadiosLines_NameTheShip_InCapitals()
    {
        var mission = MissionGenerator.Generate(Contract(JobType.ZeppelinAssault, 42), Catalogue(), 1)! with { ClientName = "Weiße Möwe", EnemyZeppelinName = "Black Swan's Kiss" };
        string Order(ObjectiveKind kind, MissionSpec of) => CareerDirector.RadioOrder(new MissionObjective(kind, true), of);
        Assert.Equal("KEEP THE WEISSE MÖWE FLYING FOR " + CareerBriefing.Clock(CareerTunes.Default.EscortSeconds) + ", OR DOWN EVERY RAIDER", Order(ObjectiveKind.EscortHull, mission));
        Assert.Equal("BRING THE BLACK SWAN'S KISS DOWN OR CAPTURE IT", Order(ObjectiveKind.DestroyZeppelin, mission));
        Assert.Equal("BOARD THE BLACK SWAN'S KISS ONCE IT STRIKES AND TAKE ITS CARGO", Order(ObjectiveKind.CaptureCargo, mission));
        Assert.Equal("DESTROY THE CANNONS OF THE BLACK SWAN'S KISS", Order(ObjectiveKind.DestroyCannons, mission));
        Assert.Equal("BRING THE ZEPPELIN DOWN OR CAPTURE IT", Order(ObjectiveKind.DestroyZeppelin, mission with { EnemyZeppelinName = null }));

        // Any other order reads as the briefing's slip does.
        var wave = new MissionObjective(ObjectiveKind.DestroyWave, true);
        Assert.Equal(CareerBriefing.Objective(wave).ToUpperInvariant(), CareerDirector.RadioOrder(wave, mission));
    }

    [Fact]
    public void TheSortie_NamesTheHullItFlies_InItsBriefing_AndAScenariosOwnNameWins()
    {
        var assault = MissionGenerator.Generate(Contract(JobType.ZeppelinAssault, 42), Catalogue(), 1)!;
        Assert.Equal((null, ShipNames.Shipped.Of(Contract(JobType.ZeppelinAssault, 42), enemy: true)), (assault.ClientName, assault.EnemyZeppelinName));
        Assert.Contains("bring down the " + assault.EnemyZeppelinName, CareerBriefing.Lines(assault)[0], StringComparison.Ordinal);
        var escort = MissionGenerator.Generate(Contract(JobType.Escort, 42), Catalogue(), 1)!;
        Assert.Equal((ShipNames.Shipped.Of(Contract(JobType.Escort, 42), enemy: false), null), (escort.ClientName, escort.EnemyZeppelinName));
        Assert.Contains("the client's " + escort.ClientName, CareerBriefing.Lines(escort)[0], StringComparison.Ordinal);

        var scenario = new Scenario("Sky Hook", "C3", null, JobType.ZeppelinAssault, string.Empty, ScenarioPlacement.Generated, null, Array.Empty<string?>(),
            Array.Empty<ScenarioMarker>(), Array.Empty<ScenarioFlight>(), ReserveTrigger.HalfFirstWaveDown, null, new ScenarioZeppelin(null, null, "Weiße Möwe"),
            Array.Empty<ScenarioFlight>(), null, null);
        string? Flown(string? name) => MissionGenerator.Generate(Contract(JobType.ZeppelinAssault, 42), Catalogue(), 1,
            scenario: scenario with { EnemyZeppelin = new ScenarioZeppelin(null, null, name) })!.EnemyZeppelinName;
        Assert.Equal("Weiße Möwe", Flown("Weiße Möwe"));
        Assert.Equal(assault.EnemyZeppelinName, Flown(null));
        Assert.Equal(assault.EnemyZeppelinName, Flown("  "));
    }

    [Theory]
    [InlineData("  Black Swan's Kiss ", "Black Swan's Kiss")]
    [InlineData("the  Black Swan", "Black Swan")]
    [InlineData("Theodora", "Theodora")]
    [InlineData("Nebelkrähe", "Nebelkrähe")]
    [InlineData("a\u0000b\nc\u202Ed\u2028e", "abcde")]
    [InlineData("[b]<x>{0}\\", "bx0")]
    [InlineData("1234567890123456789 longer", "1234567890123456789")]
    [InlineData(" \t\r\n", null)]
    [InlineData("\ud83d\ude00", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void AName_IsCleaned_OfWhatNoNameTakes(string? text, string? clean) => Assert.Equal(clean, ShipNames.Clean(text));

    [Fact]
    public void TheGangsShip_IsThePandora_UntilRenamed_ThroughASaveAndANewClass()
    {
        var state = CareerState.New("Ship Names", 3UL, new[] { new Flight.Hangar.CustomPlaneDef { Name = "Old Faithful", Airframe = 4, Engine = 0 } });
        Assert.Equal("Pandora", state.Zeppelin.Name);
        Assert.True(state.Zeppelin.Rename("Night Heron"));
        Assert.False(state.Zeppelin.Rename("Night Heron "));
        Assert.True(state.Voyage.MoorAt("hollywood"));
        state.Ledger.Earn(state.Day, LedgerCategory.Sale, 10_000_000);
        Assert.True(state.Zeppelin.BuyClass(state.Zeppelin.ClassesOnOffer.First(c => c != state.Zeppelin.Class)));
        Assert.Equal("Night Heron", state.Zeppelin.Name);
        state.Spoils.RestorePrizes(Array.Empty<System.Collections.Generic.KeyValuePair<GoodsKind, int>>(), Array.Empty<PlaneInstance>(),
            new[] { new ZeppelinPrize("multiplayer1zep", 9000, "Eismöwe"), new ZeppelinPrize("cargozep1", 9000) });

        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal("Night Heron", loaded.Zeppelin.Name);
        Assert.Equal(new[] { "Eismöwe", "cargozep1" }, loaded.Spoils.ZeppelinPrizes.Select(p => p.Title));

        // A save written before the ship had a name, and saves another hand wrote.
        string Named(JsonNode? name, bool written = true)
        {
            var json = JsonNode.Parse(text)!;
            json["zeppelin"]!.AsObject().Remove("name");
            if (written)
            {
                json["zeppelin"]!["name"] = name;
            }

            return CareerStore.Deserialize(json.ToJsonString())!.Zeppelin.Name;
        }

        Assert.Equal("Pandora", Named(null, written: false));
        Assert.Equal("Pandora", Named(null));
        Assert.Equal("Pandora", Named(7));
        Assert.Equal("Pandora", Named("\n\u202e"));
        Assert.Equal(new string('A', ShipNames.MaxLength), Named("\u0007" + new string('A', 5000)));

        Assert.True(state.Zeppelin.Rename(string.Empty));
        Assert.Equal("Pandora", state.Zeppelin.Name);
    }

    [Fact]
    public void AGuest_FliesTheHostsShipName_CleanedOffTheWire()
    {
        string? Crossed(string? name) => CareerCoop.Read(CareerCoop.Write(new CareerCoopWord("C3", 1, new CareerSortieSpec(0, 1, 2, 0, ZeppelinName: name))))!.Sortie.ZeppelinName;
        Assert.Equal("Night Heron", Crossed("Night Heron"));
        Assert.Equal("Night Heron", Crossed("Night\u0000 Heron\u202e"));
        Assert.Equal(ShipNames.MaxLength, Crossed(new string('A', 5000))!.Length);
        Assert.Null(Crossed(null));
    }

    /// <summary>Binds <see cref="ShipNames.Shipped"/> to the repository's file before any test runs.</summary>
    [ModuleInitializer]
    internal static void BindShipped() =>
        ShipNames.Shipped = ShipNames.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_ship_names.json"));

    private static Contract Contract(JobType job, ulong seed) =>
        new(1, job, EmployerKind.Corporation, 3, 1000, 0, 5, seed, "C3", EmployerFaction: "blake-aviation", TargetFaction: "german");

    // The assault's target flies as a client's hull too, as C3's own does.
    private static SiteCatalogue Catalogue() => SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), new[]
    {
        new ZeppelinSite(new Vector3(500f, 300f, -500f), 90f, "Net", SiteCatalogue.ClientFallbackNode, "IA1", null),
    });
}

/// <summary>The stories with no names file to read, and with a pool whose lines name no ship.</summary>
[Collection(nameof(SharedFactionTable))]
public class ShipNamesMissingTests
{
    [Theory]
    [InlineData(JobType.Escort, false)]
    [InlineData(JobType.CargoRaid, true)]
    public void AStoryWithNoName_ReadsTheZeppelin_AndNoOtherWordOfItMoves(JobType job, bool enemy)
    {
        var names = ShipNames.Shipped;
        string unnamed = Path.Combine(TestData.TempDir(), "career_prose.json");
        File.WriteAllText(unnamed, File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_prose.json")).Replace("{ship}", "zeppelin", StringComparison.Ordinal));
        var state = CareerState.New("Ship Names", 3UL, new[] { new Flight.Hangar.CustomPlaneDef { Name = "Old Faithful", Airframe = 4, Engine = 0 } });
        try
        {
            for (ulong seed = 1; seed <= 40; seed++)
            {
                var contract = new Contract(1, job, EmployerKind.Corporation, 3, 1000, 0, 5, seed, "C3", EmployerFaction: "blake-aviation", TargetFaction: "german");
                ShipNames.Shipped = names;
                string named = CareerProse.Shipped.Story(state, contract, contract.Fee)!;
                Assert.Contains("he " + names.Of(contract, enemy), named, StringComparison.Ordinal);
                ShipNames.Shipped = ShipNames.None;
                string missing = CareerProse.Shipped.Story(state, contract, contract.Fee)!;
                Assert.Equal(named.Replace(names.Of(contract, enemy)!, "zeppelin", StringComparison.Ordinal), missing);
                Assert.Equal(missing, CareerProse.Load(unnamed).Story(state, contract, contract.Fee));
            }
        }
        finally
        {
            ShipNames.Shipped = names;
        }
    }
}
