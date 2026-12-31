using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.UI.Menu;
using Xunit;

namespace CSVM.Tests;

/// <summary>The twelve ports, read from the committed table: one per original chapter world, then four generated worlds'.
/// Barstow flies the desert over C2, Waimea the islands over C3, Amarillo the plains and Bluefield the ridge-and-valley over C2. Each remembers its own board, shelf and recruits while the
/// gang is elsewhere, and its board flies its world above its region's floor. Version 3 saves every
/// port; a version 2 save moors at Hawaii with its one port's stock.</summary>
public class CareerPortsTests
{
    private const ulong Seed = 0xC5_2026;

    private static CareerNations Shipped => CareerNations.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_nations.json"));

    [Fact]
    public void TheTable_HasOnePortPerOriginalWorld_ThenBarstowWaimeaAmarilloAndBluefield_AndShipyardsAtHollywoodSkyHavenAndManhattan()
    {
        Assert.Equal(new[] { "C3", "C1", "C1B", "C1C", "C2", "C2B", "C4", "C5", "C2", "C3", "C2", "C2" }, CareerPorts.All.Select(p => p.World));
        Assert.Equal(new[] { "barstow", "waimea", "amarillo", "bluefield" }, CareerPorts.All.Where(p => p.Biome != null).Select(p => p.Id));
        Assert.Equal(CareerPorts.All.Count, CareerPorts.All.Select(p => p.Id).Distinct().Count());
        Assert.Equal(new[] { "C2", "C4", "C5" }, CareerPorts.All.Where(p => p.Shipyard).Select(p => p.World));
        Assert.Equal(CareerPorts.StartWorld, CareerPorts.Start.World);
    }

    // The user's rule, widened: a port flies an original chapter's world, one port per world, or a generated world
    // over the chapter its biome borrows. Barstow is the first of the second kind.
    [Fact]
    public void TheTable_HasOnePortPerOriginalChapterWorld_AndGeneratedWorldsOverTheirBorrowedChapter()
    {
        var chapters = MenuChapters.All.Select(c => c.Code).ToHashSet();
        var original = CareerPorts.All.Where(p => p.Biome == null).ToList();
        Assert.All(original, p => Assert.Contains(p.World, chapters));
        Assert.All(original.GroupBy(p => p.World), g => Assert.Single(g));
        Assert.All(CareerPorts.All.Where(p => p.Biome != null), p => Assert.Equal((p.Biome, BiomeProfile.Named(p.Biome!)?.Chapter), (BiomeProfile.Named(p.Biome!)?.Biome, p.World)));
        Assert.Equal(CareerPorts.All.Count, CareerPorts.All.Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void TheFile_RefusesAnUnknownKeyOrRegionAndARowWithoutAWorld()
    {
        const string Row = "\"id\": \"x\", \"name\": \"X\", \"region\": \"Hawaii\", \"lat\": 0, \"lon\": 0, \"shipyard\": false, \"nation\": \"N\"";
        Assert.Single(CareerPorts.Parse("{ \"ports\": [ { " + Row + ", \"world\": \"C3\" } ] }"));
        Assert.Throws<JsonException>(() => CareerPorts.Parse("{ \"ports\": [ { " + Row + ", \"world\": \"C3\", \"dock\": 1 } ] }"));
        Assert.Throws<JsonException>(() => CareerPorts.Parse("{ \"ports\": [ { " + Row.Replace("Hawaii", "Atlantis", System.StringComparison.Ordinal) + ", \"world\": \"C3\" } ] }"));
        Assert.Throws<JsonException>(() => CareerPorts.Parse("{ \"ports\": [ { " + Row + " } ] }"));

        // A biome is the desert over its borrowed chapter, with a place to name.
        Assert.Equal("desert", CareerPorts.Parse("{ \"ports\": [ { " + Row + ", \"world\": \"C2\", \"biome\": \"desert\", \"place\": \"P\" } ] }")[0].Biome);
        Assert.Throws<JsonException>(() => CareerPorts.Parse("{ \"ports\": [ { " + Row + ", \"world\": \"C3\", \"biome\": \"desert\", \"place\": \"P\" } ] }"));
        Assert.Throws<JsonException>(() => CareerPorts.Parse("{ \"ports\": [ { " + Row + ", \"world\": \"C2\", \"biome\": \"tundra\", \"place\": \"P\" } ] }"));
        Assert.Throws<JsonException>(() => CareerPorts.Parse("{ \"ports\": [ { " + Row + ", \"world\": \"C2\", \"biome\": \"desert\" } ] }"));
    }

    [Theory]
    [InlineData("kapuai", "Kingdom of Hawaii", true)]
    [InlineData("neah-bay", "Pacifica", false)]
    [InlineData("la-push", "Pacifica", true)] // just off the simplified coast
    [InlineData("astoria", "Pacifica", false)]
    [InlineData("hollywood", "Nation of Hollywood", false)]
    [InlineData("catalina", "Nation of Hollywood", true)] // an island off the polygon
    [InlineData("sky-haven", "Colorado Free State", false)]
    [InlineData("manhattan", "Empire State", false)]
    [InlineData("barstow", "Nation of Hollywood", false)]
    [InlineData("waimea", "Kingdom of Hawaii", false)]
    [InlineData("amarillo", "Republic of Texas", false)]
    [InlineData("bluefield", "Confederation of Dixie", false)]
    public void EachPort_LiesInItsNation(string id, string nation, bool atSea)
    {
        var port = CareerPorts.Of(id)!;
        Assert.Equal(nation, port.Nation);
        Assert.Equal(atSea ? null : nation, Shipped.NationAt(port.Lat, port.Lon));
    }

    [Fact]
    public void ANewCareer_StartsInHawaii_ItsStockRolledOnTheCareersOwnSeed()
    {
        var state = Gang();
        Assert.Equal(CareerPorts.Start, state.Voyage.Moored);

        var shelf = new PortShelf();
        shelf.Restock(Seed, 0, state.Tunes);
        var board = new ContractBoard();
        board.Refresh(Seed, 0, state.Tunes, rivals: state.Rivals);
        Assert.Equal(shelf.SpecialistStock, state.Voyage.Shelf.SpecialistStock);
        Assert.Equal(shelf.Airframes, state.Voyage.Shelf.Airframes);
        Assert.Equal(board.Offers, state.Voyage.Board.Offers);

        // Every other port rolls on a seed of its own.
        Assert.Equal(CareerPorts.All.Count, state.Voyage.Ports.Select(p => p.Board.Offers[0].Seed).Distinct().Count());
    }

    [Fact]
    public void EveryBoard_OffersItsOwnWorld_FromItsRegionsFloor()
    {
        // Cash for every instalment, so no collectors refuse the Accept below.
        var state = Gang(cash: 1_000_000);
        state.AdvanceDays(40);

        Assert.Equal(new[] { 1, 1, 1, 1, 2, 2, 2, 3, 2, 1, 2, 3 }, state.Voyage.Ports.Select(p => state.Tunes.ThreatFloorOf(p.Port.Region)));
        foreach (var port in state.Voyage.Ports)
        {
            int floor = state.Tunes.ThreatFloorOf(port.Port.Region);
            Assert.Equal(state.Tunes.Contracts.BoardSize - state.Rivals.HeldAt(port.Port.Id, state.Day), port.Board.Offers.Count(c => c.Id > 0));
            Assert.All(port.Board.Offers, c =>
            {
                // A neighbour offer (id below 0) flies its region's generated world over that world's borrowed chapter.
                Assert.Equal(c.Id > 0 ? port.Port.World : Neighbour(port.Port).World, c.Chapter);
                Assert.Equal(c.Id < 0 || port.Port.Biome != null, c.Generated != null);
                // A commission's danger is its employer's (CareerTipTests).
                Assert.InRange(c.Threat, c.Tip || c.Job == JobType.AirRace ? floor : 1, 5);
            });
        }

        Assert.True(state.Voyage.MoorAt("manhattan"));
        Assert.Equal("C5", state.Jobs.Accept(state.Voyage.Board.Offers[0].Id)!.Chapter);
        Assert.False(state.Voyage.MoorAt("atlantis"));
        Assert.Equal("manhattan", state.Voyage.Moored.Id);
    }

    [Fact]
    public void APortsBoughtOutStock_StaysBoughtUntilItsRestock_WhileTheGangIsElsewhere()
    {
        var state = Gang(cash: 1_000_000);
        var hawaii = state.Voyage.Shelf.Airframes.ToList();
        Assert.True(state.Voyage.MoorAt("hollywood"));
        var (airframe, count) = state.Voyage.Shelf.Airframes.First();
        for (int i = 0; i < count; i++)
        {
            Assert.NotNull(state.Market.BuyAirframe(airframe, "Bought"));
        }

        Assert.NotNull(state.Hands.Hire(state.Voyage.Recruits.Candidates[0]));
        int candidates = state.Voyage.Recruits.Candidates.Count;
        Assert.Equal(hawaii, state.Voyage.PortAt(CareerPorts.Start.Id)!.Shelf.Airframes);

        // A day short of payday, moored in Hawaii, through a save: Hollywood is still bought out.
        Assert.True(state.Voyage.MoorAt(CareerPorts.Start.Id));
        state.AdvanceDays(CareerTunes.DaysPerWeek - 1);
        state = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        var hollywood = state.Voyage.PortAt("hollywood")!;
        Assert.Equal(0, hollywood.Shelf.AirframesOf(airframe));
        Assert.Equal(candidates, hollywood.Recruits.Candidates.Count);

        state.AdvanceDays(1);

        var restocked = new PortShelf();
        restocked.Restock(hollywood.Seed, state.Week, state.Tunes);
        Assert.Equal(restocked.Airframes, hollywood.Shelf.Airframes);
        Assert.Equal(state.Tunes.Crew.RecruitPoolSize, hollywood.Recruits.Candidates.Count);
    }

    [Fact]
    public void AVersionThreeSave_RoundTripsEveryPortAndTheMooring()
    {
        var state = Gang(cash: 1_000_000);
        Assert.True(state.Voyage.MoorAt("sky-haven"));
        Assert.True(state.Market.BuyRounds(state.Voyage.Shelf.SpecialistStock.First().Key, 1));
        Assert.NotNull(state.Hands.Hire(state.Voyage.Recruits.Candidates[0]));
        state.Jobs.Accept(state.Voyage.Board.Offers[1].Id);
        state.AdvanceDays(9);
        string text = CareerStore.Serialize(state);

        var loaded = CareerStore.Deserialize(text)!;

        Assert.Equal(text, CareerStore.Serialize(loaded));
        Assert.Equal("sky-haven", loaded.Voyage.Moored.Id);
        Assert.Equal("C4", loaded.Jobs.ActiveContract!.Chapter);
        Assert.Equal(3, (int)JsonNode.Parse(text)!["version"]!);
        Assert.Null(CareerStore.Deserialize(text.Replace("\"port\": \"sky-haven\"", "\"port\": \"atlantis\"", System.StringComparison.Ordinal)));
    }

    [Fact]
    public void AVersionTwoSave_MoorsAtHawaii_WithItsBoardShelfAndPool()
    {
        var state = Gang(cash: 1_000_000);
        state.AdvanceDays(3);
        Assert.True(state.Market.BuyRounds(state.Voyage.Shelf.SpecialistStock.First().Key, 1));
        Assert.NotNull(state.Hands.Hire(state.Voyage.Recruits.Candidates[1]));
        state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);

        // The version 2 shape: one port's shelf, recruits and board at the root, contracts without a world.
        var json = JsonNode.Parse(CareerStore.Serialize(state))!.AsObject();
        var start = json["ports"]![CareerPorts.Start.Id]!.AsObject();
        foreach (string key in new[] { "shelf", "recruits", "board" })
        {
            json[key] = start[key]!.DeepClone();
        }

        json.Remove("ports");
        json.Remove("port");
        json["version"] = 2;
        foreach (var offer in json["board"]!["offers"]!.AsArray())
        {
            offer!.AsObject().Remove("chapter");
        }

        json["activeContract"]!.AsObject().Remove("chapter");

        var loaded = CareerStore.Deserialize(json.ToJsonString())!;

        Assert.Equal(CareerPorts.Start, loaded.Voyage.Moored);
        Assert.Equal(state.Voyage.Board.Offers, loaded.Voyage.Board.Offers);
        Assert.Equal(state.Voyage.Board.NextId, loaded.Voyage.Board.NextId);
        Assert.Equal(state.Voyage.Shelf.SpecialistStock, loaded.Voyage.Shelf.SpecialistStock);
        Assert.Equal(state.Voyage.Shelf.Airframes, loaded.Voyage.Shelf.Airframes);
        Assert.Equal(state.Voyage.Recruits.HiredSlots, loaded.Voyage.Recruits.HiredSlots);
        Assert.Equal(state.Jobs.ActiveContract, loaded.Jobs.ActiveContract);
        Assert.All(loaded.Voyage.Board.Offers, c => Assert.Equal(CareerPorts.StartWorld, c.Chapter));

        // The other ports roll this week's stock and a full board on their own worlds, a neighbour offer on its region's generated port's.
        Assert.Equal(state.Voyage.PortAt("manhattan")!.Shelf.Airframes, loaded.Voyage.PortAt("manhattan")!.Shelf.Airframes);
        Assert.All(loaded.Voyage.Ports.Skip(1), p => Assert.Equal(loaded.Tunes.Contracts.BoardSize, p.Board.Offers.Count(c => c.Id > 0)));
        Assert.All(loaded.Voyage.Ports.Skip(1), p => Assert.All(p.Board.Offers, c => Assert.Equal(c.Id > 0 ? p.Port.World : Neighbour(p.Port).World, c.Chapter)));
    }

    /// <summary>Binds <see cref="CareerPorts.All"/> to the repository's file before any test runs.</summary>
    [ModuleInitializer]
    internal static void BindShipped() =>
        CareerPorts.All = CareerPorts.Load(Path.Combine(TestData.RepoRoot, "CSVM", "data", "career_ports.json"));

    private static CareerState Gang(int cash = 6000)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        var brigand = new CustomPlaneDef { Name = "Old Faithful", Airframe = 4, Engine = 0, ArmourNose = 2, ArmourTail = 2 };
        brigand.Guns[0] = new GunChoice(3, false);
        return CareerState.New("Port Gang", Seed, new[] { warhawk, brigand }, new CareerTunes { StartingCash = cash, Heat = new() { LegendsOn = false } });
    }

    // The generated world's port in the region of a board offering neighbour contracts.
    private static Port Neighbour(Port port) => CareerPorts.All.Single(p => p.Region == port.Region && p.Biome != null);
}
