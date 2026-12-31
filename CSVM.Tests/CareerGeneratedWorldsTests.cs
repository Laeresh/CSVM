using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Menu.Original;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's generated worlds (generated worlds plan, decisions 2, 21 and 25 to 28). Barstow's board offers only
/// the generated desert. Hollywood's and Catalina's add a desert contract about one offer in six, moving none of their own.
/// About one desert contract in three is coastal, and a contract keeps the grid its briefing first solved. Waimea's, Amarillo's
/// and Bluefield's boards offer only their biome (never a coast), and Kapuai's, Sky Haven's and Manhattan's each add one.
/// Engine-free; the tiles come from <see cref="TileSolverTests.Desert"/>.</summary>
public class CareerGeneratedWorldsTests
{
    private static readonly string[] Neighbours = { "hollywood", "catalina" };

    private static Port Barstow => CareerPorts.Of("barstow")!;

    private static Port Waimea => CareerPorts.Of("waimea")!;

    // The chapter the desert's profile borrows.
    private static string DesertChapter => TileSolverTests.DesertProfile.Chapter;

    private static Port Amarillo => CareerPorts.Of("amarillo")!;

    // The chapter the islands' profile borrows.
    private static string IslandChapter => BiomeProfile.Named("islands")!.Chapter;

    // The chapter the plains' profile borrows.
    private static string PlainsChapter => BiomeProfile.Named("plains")!.Chapter;

    private static Port Bluefield => CareerPorts.Of("bluefield")!;

    // The chapter the ridge-and-valley's profile borrows.
    private static string AppalachiaChapter => BiomeProfile.Named("appalachia")!.Chapter;

    [Fact]
    public void Barstow_IsTheMojaveDesertsPortInHollywood_WithNoShipyard()
    {
        var b = Barstow;
        Assert.Equal(("Barstow", "C2", CareerRegion.Hollywood, 34.90, -117.02, false, "Nation of Hollywood", false, "desert", "the Mojave desert"),
            (b.Name, b.World, b.Region, b.Lat, b.Lon, b.Shipyard, b.Nation, b.Lawless, b.Biome, b.Place));
        Assert.Same(b, CareerPorts.All[^4]);
        Assert.Null(CareerPorts.Of("hollywood")!.StageFor(1, CareerTunes.Default));
    }

    // C14 of the generated biomes plan: the islands' port, appended after Barstow, so every saved port and map index stands.
    [Fact]
    public void Waimea_IsTheIslandsPortInHawaii_WithNoShipyard_AndNeverFliesACoast()
    {
        var h = Waimea;
        Assert.Equal(("Waimea", "C3", CareerRegion.Hawaii, 21.96, -159.67, false, "Kingdom of Hawaii", false, "islands", "the Garden Isles"),
            (h.Name, h.World, h.Region, h.Lat, h.Lon, h.Shipyard, h.Nation, h.Lawless, h.Biome, h.Place));
        Assert.Same(h, CareerPorts.All[^3]);
        Assert.Equal(IslandChapter, h.World);

        // The islands lay an archipelago only, so no contract rolls their coast; the desert's draw is kept.
        Assert.All(Enumerable.Range(1, 2000), s => Assert.False(h.StageFor((ulong)s, CareerTunes.Default)!.Coast));
        Assert.Contains(Enumerable.Range(1, 50), s => Barstow.StageFor((ulong)s, CareerTunes.Default)!.Coast);
    }

    [Fact]
    public void WaimeasBoard_OffersOnlyTheIslands_AndEveryJobC3Flies()
    {
        var board = new ContractBoard(Waimea);
        var jobs = new HashSet<JobType>();
        for (int day = 1; day <= 200; day++)
        {
            board.Refresh(23, day, CareerTunes.Default);
            jobs.UnionWith(board.Offers.Select(o => o.Job));
            Assert.Equal(CareerTunes.Default.Contracts.BoardSize, board.Offers.Count);
            Assert.All(board.Offers, o =>
            {
                Assert.True(o.Id > 0);
                Assert.Equal(IslandChapter, o.Chapter);
                Assert.Equal(ContractBoard.WorldOf(Waimea, o.Job, o.Seed, CareerTunes.Default), o.Generated);
                Assert.InRange(o.Threat, CareerTunes.Default.ThreatFloorOf(CareerRegion.Hawaii), 5);
            });
        }

        // A biome port offers no air race: its courses are its chapter's, not the generated world's.
        Assert.Equal(Enum.GetValues<JobType>().Where(j => j != JobType.AirRace && CareerSorties.CanFly(IslandChapter, j)), jobs.Order());
    }

    // The plains' port, appended after Waimea: every earlier port keeps its id and its index, so saves and the chart stand.
    [Fact]
    public void Amarillo_IsThePlainsPortInColorado_AppendedAfterEveryEarlierPort()
    {
        string[] earlier = { "kapuai", "neah-bay", "la-push", "astoria", "hollywood", "catalina", "sky-haven", "manhattan", "barstow", "waimea" };
        Assert.Equal(earlier, CareerPorts.All.Take(earlier.Length).Select(p => p.Id));
        var a = Amarillo;
        Assert.Same(a, CareerPorts.All[earlier.Length]);
        Assert.Same(a, CareerPorts.All[^2]);
        Assert.Equal(("Amarillo", "C2", CareerRegion.Colorado, 35.22, -101.83, false, "Republic of Texas", false, "plains", "the Texas Panhandle", false),
            (a.Name, a.World, a.Region, a.Lat, a.Lon, a.Shipyard, a.Nation, a.Lawless, a.Biome, a.Place, a.RegionStart));
        Assert.Equal(PlainsChapter, a.World);
        Assert.Same(CareerPorts.Of("sky-haven"), CareerPorts.StartOf(CareerRegion.Colorado));

        // The plains are landlocked, so no contract rolls a coast.
        Assert.All(Enumerable.Range(1, 500), s => Assert.Equal(new GeneratedStage("plains", a.StageFor((ulong)s, CareerTunes.Default)!.Seed, false), a.StageFor((ulong)s, CareerTunes.Default)));
        Assert.Equal("Over the Texas Panhandle", "Over " + CareerPorts.PlaceOf(a.StageFor(5, CareerTunes.Default)));
    }

    [Fact]
    public void AmarillosBoard_OffersOnlyThePlains_AndEveryJobC2Flies()
    {
        var board = new ContractBoard(Amarillo);
        var jobs = new HashSet<JobType>();
        for (int day = 1; day <= 200; day++)
        {
            board.Refresh(23, day, CareerTunes.Default);
            jobs.UnionWith(board.Offers.Select(o => o.Job));
            Assert.Equal(CareerTunes.Default.Contracts.BoardSize, board.Offers.Count);
            Assert.All(board.Offers, o =>
            {
                Assert.True(o.Id > 0);
                Assert.Equal(PlainsChapter, o.Chapter);
                Assert.Equal(ContractBoard.WorldOf(Amarillo, o.Job, o.Seed, CareerTunes.Default), o.Generated);
                Assert.InRange(o.Threat, CareerTunes.Default.ThreatFloorOf(CareerRegion.Colorado), 5);
            });
        }

        Assert.Equal(Enum.GetValues<JobType>().Where(j => j != JobType.AirRace && CareerSorties.CanFly(PlainsChapter, j)), jobs.Order());
    }

    // Sky Haven, Colorado's other board, adds a plains contract after its own as Kapuai adds an island one.
    [Fact]
    public void SkyHaven_OffersAPlainsContractAfterItsOwn()
    {
        long plains = 0;
        var board = new ContractBoard(CareerPorts.Of("sky-haven"));
        for (int day = 1; day <= 150; day++)
        {
            board.Refresh(7919, day, CareerTunes.Default);
            Assert.All(board.Offers.SkipWhile(o => o.Id > 0), o => Assert.True(o.Id < 0));
            Assert.All(board.Offers, o => Assert.Equal(o.Id < 0 ? ContractBoard.WorldOf(Amarillo, o.Job, o.Seed, CareerTunes.Default) : null, o.Generated));
            plains += board.Offers.Count(o => o.Id < 0);
        }

        Assert.True(plains > 0, "Sky Haven offered no plains contract in 150 days");
    }

    // The ridge-and-valley's port, appended after Amarillo, so every earlier port keeps its id and index (G19). Its nation is
    // the atlas polygon at 37.27 N 81.22 W, about 5 km south of the simplified Appalachian Territory border.
    [Fact]
    public void Bluefield_IsTheRidgeAndValleyPortInManhattan_AppendedAfterEveryEarlierPort()
    {
        string[] earlier = { "kapuai", "neah-bay", "la-push", "astoria", "hollywood", "catalina", "sky-haven", "manhattan", "barstow", "waimea", "amarillo" };
        Assert.Equal(earlier, CareerPorts.All.Take(earlier.Length).Select(p => p.Id));
        var b = Bluefield;
        Assert.Same(b, CareerPorts.All[earlier.Length]);
        Assert.Same(b, CareerPorts.All[^1]);
        Assert.Equal(("Bluefield", "C2", CareerRegion.Manhattan, 37.27, -81.22, false, "Confederation of Dixie", false, "appalachia", "the Pocahontas coalfield", false),
            (b.Name, b.World, b.Region, b.Lat, b.Lon, b.Shipyard, b.Nation, b.Lawless, b.Biome, b.Place, b.RegionStart));
        Assert.Equal(AppalachiaChapter, b.World);
        Assert.Same(CareerPorts.Of("manhattan"), CareerPorts.StartOf(CareerRegion.Manhattan));

        // The ridge-and-valley is landlocked, so no contract rolls a coast.
        Assert.All(Enumerable.Range(1, 500), s => Assert.False(b.StageFor((ulong)s, CareerTunes.Default)!.Coast));
        Assert.Equal("Over the Pocahontas coalfield", "Over " + CareerPorts.PlaceOf(b.StageFor(5, CareerTunes.Default)));
    }

    [Fact]
    public void BluefieldsBoard_OffersOnlyTheRidgeAndValley_AndEveryJobC2Flies()
    {
        var board = new ContractBoard(Bluefield);
        var jobs = new HashSet<JobType>();
        for (int day = 1; day <= 200; day++)
        {
            board.Refresh(23, day, CareerTunes.Default);
            jobs.UnionWith(board.Offers.Select(o => o.Job));
            Assert.Equal(CareerTunes.Default.Contracts.BoardSize, board.Offers.Count);
            Assert.All(board.Offers, o =>
            {
                Assert.True(o.Id > 0);
                Assert.Equal(AppalachiaChapter, o.Chapter);
                Assert.Equal(ContractBoard.WorldOf(Bluefield, o.Job, o.Seed, CareerTunes.Default), o.Generated);
                Assert.InRange(o.Threat, CareerTunes.Default.ThreatFloorOf(CareerRegion.Manhattan), 5);
            });
        }

        // A biome port's board converts no air race (ContractBoard), though C2 flies one.
        Assert.Equal(Enum.GetValues<JobType>().Where(j => j != JobType.AirRace && CareerSorties.CanFly(AppalachiaChapter, j)), jobs.Order());
    }

    // Manhattan, the region's other board, adds a ridge-and-valley contract after its own.
    [Fact]
    public void Manhattan_OffersARidgeAndValleyContractAfterItsOwn()
    {
        long ridges = 0;
        var board = new ContractBoard(CareerPorts.Of("manhattan"));
        for (int day = 1; day <= 150; day++)
        {
            board.Refresh(7919, day, CareerTunes.Default);
            Assert.All(board.Offers.SkipWhile(o => o.Id > 0), o => Assert.True(o.Id < 0));
            Assert.All(board.Offers, o => Assert.Equal(o.Id < 0 ? ContractBoard.WorldOf(Bluefield, o.Job, o.Seed, CareerTunes.Default) : null, o.Generated));
            ridges += board.Offers.Count(o => o.Id < 0);
        }

        Assert.True(ridges > 0, "Manhattan offered no ridge-and-valley contract in 150 days");
    }

    // Kapuai, Hawaii's other board, adds an island contract as Hollywood and Catalina add a desert one.
    [Fact]
    public void Kapuai_OffersAnIslandContractAboutOneInSix_AfterItsOwn()
    {
        long shown = 0, islands = 0;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var board = new ContractBoard(CareerPorts.Of("kapuai"));
            for (int day = 1; day <= 150; day++)
            {
                board.Refresh(seed * 7919, day, CareerTunes.Default);
                Assert.True(board.Offers.Count(o => o.Id < 0) <= ContractBoard.MaxNeighbourOffers);
                Assert.All(board.Offers.SkipWhile(o => o.Id > 0), o => Assert.True(o.Id < 0));
                Assert.All(board.Offers, o => Assert.Equal(o.Id < 0 ? ContractBoard.WorldOf(Waimea, o.Job, o.Seed, CareerTunes.Default) : null, o.Generated));
                shown += board.Offers.Count;
                islands += board.Offers.Count(o => o.Id < 0);
            }
        }

        double share = (double)islands / shown;
        Assert.True(share is > 0.15 and < 0.185, $"island offers are {share:0.000} of Kapuai's board ({islands} of {shown})");
    }

    // C13's fallback still names a biome no port flies after the port flying its borrowed chapter.
    [Fact]
    public void AnIslandWorld_IsNamedAfterWaimea_OrAfterKapuaiWithoutAnIslandPort()
    {
        var islands = new GeneratedStage("islands", 1, false);
        Assert.Equal("the Garden Isles", CareerPorts.PlaceOf(islands));
        Assert.Equal("Over the Garden Isles", "Over " + CareerPorts.PlaceOf(Waimea.StageFor(5, CareerTunes.Default)));
        var without = CareerPorts.All.Where(p => p.Id != "waimea").ToList();
        Assert.Equal("Kapuai Islands", CareerPorts.PlaceOf(islands, without));
        Assert.Equal("the Mojave desert", CareerPorts.PlaceOf(new GeneratedStage("desert", 1, false), without));
    }

    [Fact]
    public void BarstowsBoard_OffersOnlyTheDesert_AndEveryJobC2Flies()
    {
        var board = new ContractBoard(Barstow);
        var jobs = new HashSet<JobType>();
        for (int day = 1; day <= 200; day++)
        {
            board.Refresh(23, day, CareerTunes.Default);
            jobs.UnionWith(board.Offers.Select(o => o.Job));
            Assert.Equal(CareerTunes.Default.Contracts.BoardSize, board.Offers.Count);
            Assert.All(board.Offers, o =>
            {
                Assert.True(o.Id > 0);
                Assert.Equal(DesertChapter, o.Chapter);
                Assert.Equal(ContractBoard.WorldOf(Barstow, o.Job, o.Seed, CareerTunes.Default), o.Generated);
            });
        }

        Assert.Equal(Enum.GetValues<JobType>().Where(j => j != JobType.AirRace && CareerSorties.CanFly(DesertChapter, j)), jobs.Order());
    }

    // Shares over 40 seeds and 150 days a board. The desert share is of the neighbours' boards as the captain sees them
    // each day; the coast share is of every desert contract rolled.
    [Fact]
    public void TheNeighbours_OfferADesertContractAboutOneInSix_AndAboutOneInThreeIsCoastal()
    {
        long shown = 0, desert = 0;
        var rolled = new HashSet<(string Port, ulong Seed, int Id)>();
        var coastal = new HashSet<(string Port, ulong Seed, int Id)>();
        foreach (string id in Neighbours.Append("barstow"))
        {
            for (ulong seed = 1; seed <= 40; seed++)
            {
                var board = new ContractBoard(CareerPorts.Of(id));
                for (int day = 1; day <= 150; day++)
                {
                    board.Refresh(seed * 7919, day, CareerTunes.Default);
                    Assert.True(board.Offers.Count(o => o.Id < 0) <= ContractBoard.MaxNeighbourOffers);
                    if (id != "barstow")
                    {
                        shown += board.Offers.Count;
                        desert += board.Offers.Count(o => o.Generated != null);
                        Assert.All(board.Offers, o => Assert.Equal(o.Id < 0, o.Generated != null));
                    }

                    foreach (var o in board.Offers.Where(o => o.Generated != null))
                    {
                        rolled.Add((id, seed, o.Id));
                        if (o.Generated!.Coast)
                        {
                            coastal.Add((id, seed, o.Id));
                        }
                    }
                }
            }
        }

        double share = (double)desert / shown, coast = (double)coastal.Count / rolled.Count;
        Assert.True(share is > 0.15 and < 0.185, $"desert offers are {share:0.000} of the neighbours' boards ({desert} of {shown})");
        Assert.True(coast is > 0.30 and < 0.37, $"coastal are {coast:0.000} of {rolled.Count} desert contracts");
    }

    // The coordinator's guard: the desert draw takes no slot, id or draw of a board's own, so the pinned seeds stand.
    [Fact]
    public void TheDesertDraw_MovesNoOwnOffer_OnAnyBoard_OverManySeedsAndDays()
    {
        var without = new CareerTunes { StartingCash = 1_000_000, Contracts = new() { NeighbourGeneratedChance = 0 } };
        var with = new CareerTunes { StartingCash = 1_000_000 };
        int seen = 0, islands = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var a = Gang(seed * 104729, with);
            var b = Gang(seed * 104729, without);
            for (int day = 0; day < 100; day++)
            {
                foreach (var (port, plain) in a.Voyage.Ports.Zip(b.Voyage.Ports))
                {
                    Assert.Equal(plain.Board.Offers, port.Board.Offers.Where(o => o.Id > 0));
                    Assert.Equal(plain.Board.NextId, port.Board.NextId);
                    Assert.DoesNotContain(plain.Board.Offers, o => o.Id < 0);
                    seen += Neighbours.Contains(port.Port.Id) ? port.Board.Offers.Count(o => o.Id < 0) : 0;
                    islands += port.Port.Id == "kapuai" ? port.Board.Offers.Count(o => o.Id < 0) : 0;
                }

                // Days stop under an event, so each is dropped in both.
                (a.Jobs.PendingEvent, b.Jobs.PendingEvent) = (null, null);
                a.AdvanceDays(1);
                b.AdvanceDays(1);
            }
        }

        Assert.True(seen > 1000, $"the neighbours showed {seen} desert offers");
        Assert.True(islands > 500, $"Kapuai showed {islands} island offers");
    }

    [Fact]
    public void AContractsWorld_IsDrawnFromItsSeed_AtTheBoardAndForADefenceOrEventSortie()
    {
        var tunes = CareerTunes.Default;
        Assert.Equal(Barstow.StageFor(42, tunes), Barstow.StageFor(42, tunes));
        Assert.NotEqual(Barstow.StageFor(42, tunes)!.Seed, Barstow.StageFor(43, tunes)!.Seed);
        Assert.Equal("desert", Barstow.StageFor(42, tunes)!.Biome);
        Assert.Null(Barstow.StageFor(42, tunes)!.Grid);

        var a = new ContractBoard(Barstow);
        var b = new ContractBoard(Barstow);
        a.Refresh(5, 1, tunes);
        b.Refresh(5, 1, tunes);
        Assert.Equal(a.Offers, b.Offers);

        var state = Gang(31, tunes);
        Assert.True(state.Voyage.MoorAt("barstow"));
        state.Jobs.PendingDefence = Barstow;
        var defence = state.Jobs.DefenceContract!;
        Assert.Equal((DesertChapter, Barstow.StageFor(defence.Seed, tunes)), (defence.Chapter, defence.Generated));
        state.Jobs.PendingDefence = null;
        state.Jobs.PendingEventSortie = EventSortieKind.MerchantDefence;
        var merchant = state.Jobs.EventSortieContract!;
        Assert.Equal(Barstow.StageFor(merchant.Seed, tunes), merchant.Generated);
    }

    [Fact]
    public void TheBoardAndBriefing_NameThePlace()
    {
        Assert.Equal("the Mojave desert", CareerPorts.PlaceOf(new GeneratedStage("desert", 1, false)));
        Assert.Equal("the Mojave desert coast", CareerPorts.PlaceOf(new GeneratedStage("desert", 1, true)));
        Assert.Null(CareerPorts.PlaceOf(null));

        var state = Gang(31, CareerTunes.Default);
        Assert.True(state.Voyage.MoorAt("barstow"));
        var offer = state.Voyage.Board.Offers[0];
        Assert.EndsWith("; Over " + CareerPorts.PlaceOf(offer.Generated), CareerContractsContent.BoardTerms(state, offer, CareerWeather.None), StringComparison.Ordinal);
        Assert.DoesNotContain("Over", CareerContractsContent.BoardTerms(state, state.Voyage.PortAt("kapuai")!.Board.Offers[0], CareerWeather.None), StringComparison.Ordinal);
    }

    [Fact]
    public void ASave_KeepsTheGridItsBriefingSolved_AndLoadingLaysThatGrid()
    {
        var tiles = TileSolverTests.Desert;
        var state = Gang(9, CareerTunes.Default);
        Assert.True(state.Voyage.MoorAt("barstow"));
        var strike = state.Voyage.Board.Offers.FirstOrDefault(o => o.Job == JobType.Strike) ?? state.Voyage.Board.Offers[0];
        Assert.NotNull(state.Jobs.Accept(strike.Id));
        var contract = state.Jobs.ActiveContract!;
        var stage = contract.Generated!;
        var grid = GeneratedWorld.Solve(tiles, stage.Seed, GeneratedSites.PinsFor(contract, tiles, stage.Coast), stage.Coast)!;

        // Kept once: a later briefing lays it rather than solving again.
        Assert.True(state.Jobs.KeepGrid(grid.Saved));
        Assert.False(state.Jobs.KeepGrid(grid.Saved));
        Assert.Equal(grid.Saved, state.Jobs.ActiveContract!.Generated!.Grid);

        string text = CareerStore.Serialize(state);
        var loaded = CareerStore.Deserialize(text)!;
        Assert.Equal(state.Jobs.ActiveContract, loaded.Jobs.ActiveContract);
        Assert.Equal(text, CareerStore.Serialize(loaded));

        // Laid from the save even under another seed: the same tiles, turns and pins in every one of the 256 cells.
        var laid = GeneratedWorld.Solve(tiles, stage.Seed + 1, null, stage.Coast, loaded.Jobs.ActiveContract!.Generated!.Grid)!;
        Assert.Equal(GeneratedWorld.ChunksPerSide * GeneratedWorld.ChunksPerSide, laid.Placements.Count);
        Assert.Equal(grid.Placements, laid.Placements);
        Assert.Equal(grid.Solved.Pins, laid.Solved.Pins);
        Assert.Equal(grid.Pinned, laid.Pinned);

        // The menu's launch carries the kept grid to the flight's world build and catalogue.
        var spec = SessionSpec.FromCareer(SessionSpec.Parse(Array.Empty<string>()), CareerSorties.ChapterOf(loaded.Jobs.ActiveContract), CareerSorties.SortieOf(loaded.Jobs.ActiveContract, 1), new[] { "player_bhawk" });
        Assert.Equal(grid.Saved, CareerSorties.ContractFor(spec.World)!.Value.Contract.Generated!.Grid);
    }

    [Fact]
    public void ASavedGridNamingAMissingTile_IsSolvedAgainFromTheSeed()
    {
        var tiles = TileSolverTests.Desert;
        var solved = GeneratedWorld.Solve(tiles, 7)!;
        var saved = solved.Saved;
        Assert.Equal(solved.Placements, saved.In(tiles, GeneratedWorld.ChunksPerSide)!.Cells);

        var missing = saved with { Cells = saved.Cells.Select((c, i) => i == 40 ? "no-such-tile 0 0 0" : c).ToArray() };
        var again = GeneratedWorld.Solve(tiles, 7, null, false, missing)!;
        Assert.Equal(GeneratedWorld.ChunksPerSide * GeneratedWorld.ChunksPerSide, again.Placements.Count);
        Assert.Equal(solved.Placements, again.Placements);

        // A turn past 3, a cell outside the turned box, a short grid or a pin naming no tile read as missing too.
        string[] parts = saved.Cells[3].Split(' ');
        Assert.Null((saved with { Cells = saved.Cells.Select((c, i) => i == 3 ? $"{parts[0]} 4 0 0" : c).ToArray() }).In(tiles, 16));
        Assert.Null((saved with { Cells = saved.Cells.Select((c, i) => i == 3 ? $"{parts[0]} 0 5 5" : c).ToArray() }).In(tiles, 16));
        Assert.Null((saved with { Cells = saved.Cells.Take(255).ToArray() }).In(tiles, 16));
        Assert.Null((saved with { Pins = new[] { "no-such-tile 0 2 2" } }).In(tiles, 16));
    }

    [Fact]
    public void AnOlderSave_WithoutBarstowNeighbourOffersOrAGrid_Loads()
    {
        var state = Gang(11, CareerTunes.Default);
        state.AdvanceDays(3);
        Assert.True(state.Voyage.MoorAt("barstow"));
        Assert.NotNull(state.Jobs.Accept(state.Voyage.Board.Offers[0].Id));
        Assert.True(state.Voyage.MoorAt("hollywood"));

        // The shape before generated worlds: no Barstow, no neighbour offer, a contract without its world's grid.
        var json = JsonNode.Parse(CareerStore.Serialize(state))!.AsObject();
        json["ports"]!.AsObject().Remove("barstow");
        json["ports"]!.AsObject().Remove("waimea");
        json["ports"]!.AsObject().Remove("amarillo");
        json["ports"]!.AsObject().Remove("bluefield");
        foreach (var (_, port) in json["ports"]!.AsObject())
        {
            var offers = port!["board"]!["offers"]!.AsArray();
            foreach (var neighbour in offers.Where(o => (int)o!["id"]! < 0).ToList())
            {
                offers.Remove(neighbour);
            }
        }

        var active = json["activeContract"]!["generated"]!.AsObject();
        Assert.False(active.ContainsKey("cells"));
        var loaded = CareerStore.Deserialize(json.ToJsonString())!;

        Assert.Equal(state.Jobs.ActiveContract, loaded.Jobs.ActiveContract);
        Assert.Null(loaded.Jobs.ActiveContract!.Generated!.Grid);
        var barstow = loaded.Voyage.PortAt("barstow")!;
        Assert.Equal(loaded.Tunes.Contracts.BoardSize, barstow.Board.Offers.Count);
        Assert.All(barstow.Board.Offers, o => Assert.NotNull(o.Generated));
        Assert.Equal(state.Voyage.PortAt("hollywood")!.Board.Offers.Where(o => o.Id > 0), loaded.Voyage.PortAt("hollywood")!.Board.Offers);
        Assert.All(loaded.Voyage.PortAt("waimea")!.Board.Offers, o => Assert.Equal("islands", o.Generated!.Biome));
        Assert.All(loaded.Voyage.PortAt("amarillo")!.Board.Offers, o => Assert.Equal("plains", o.Generated!.Biome));
        Assert.All(loaded.Voyage.PortAt("bluefield")!.Board.Offers, o => Assert.Equal("appalachia", o.Generated!.Biome));

        // A contract written before the field flies its chapter.
        json["activeContract"]!.AsObject().Remove("generated");
        Assert.Null(CareerStore.Deserialize(json.ToJsonString())!.Jobs.ActiveContract!.Generated);
    }

    [Fact]
    public void AMenuSortie_StagesItsContractsWorld_AndACareerSeedLaunchKeepsItsFlag()
    {
        var stage = new GeneratedStage("desert", 1234, true);
        var contract = new Contract(3, JobType.Patrol, EmployerKind.Broker, 2, 0, 1, 5, 99, DesertChapter, Generated: stage);
        var spec = SessionSpec.FromCareer(SessionSpec.Parse(Array.Empty<string>()), CareerSorties.ChapterOf(contract), CareerSorties.SortieOf(contract, 1), new[] { "player_bhawk" });
        Assert.Equal(("desert", 1234, true, DesertChapter), (spec.World.GeneratedBiome, spec.World.GeneratedSeed, spec.World.GeneratedCoast, spec.World.Chapter));
        Assert.Equal(stage, CareerSorties.ContractFor(spec.World)!.Value.Contract.Generated);
        Assert.Same(spec, CareerSorties.ResolveSpec(spec));

        // A contract over its chapter stages none, whatever the command line asked.
        var plain = SessionSpec.FromCareer(SessionSpec.Parse(new[] { "--stage=generated:desert,5" }), "C3", CareerSorties.SortieOf(contract with { Chapter = "C3", Generated = null }, 1), new[] { "player_bhawk" });
        Assert.Null(plain.World.GeneratedSeed);
        Assert.Null(plain.World.GeneratedBiome);

        var seeded = SessionSpec.Parse(new[] { "--career-seed=70", "--stage=generated:desert,1" });
        Assert.Equal(("desert", 1, false), (seeded.World.GeneratedBiome, seeded.World.GeneratedSeed, seeded.World.GeneratedCoast));
        Assert.Equal(DesertChapter, CareerSorties.ResolveSpec(seeded).World.Chapter);
        Assert.Null(CareerSorties.ContractFor(seeded.World)!.Value.Contract.Generated);
    }

    private static CareerState Gang(ulong seed, CareerTunes tunes)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        var brigand = new CustomPlaneDef { Name = "Old Faithful", Airframe = 4, Engine = 0, ArmourNose = 2, ArmourTail = 2 };
        brigand.Guns[0] = new GunChoice(3, false);
        return CareerState.New("Desert Gang", seed, new[] { warhawk, brigand }, tunes);
    }
}
