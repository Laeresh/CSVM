using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>C22: a trip's ambush into a region with a generated biome is flown on the way over that biome's world, with no
/// zeppelin. The world is drawn on its own stream. Its raiders, threat and budget are a mooring's. A region with no biome and a
/// Hawaii crossing keep theirs.</summary>
public class CareerOverlandTests
{
    // The borrowed chapter's zeppelin records, far off the world, so only the grid places them (as GeneratedSitesTests).
    private static readonly ZeppelinSite[] Borrowed =
    {
        new(new Vector3(1e5f, 0f, 1e5f), 0f, "M2Pandora", SiteCatalogue.PandoraNode, "M02"),
        new(new Vector3(-1e5f, 0f, 1e5f), 0f, "IAZep", SiteCatalogue.ClientFallbackNode, CareerDirector.HostMission),
    };

    // Worlds solved once by biome and seed, for this class's tests, which xunit runs one at a time.
    private static readonly Dictionary<(string, int), (GeneratedWorld.Grid Grid, SiteCatalogue Sites)> Worlds = new();

    [Fact]
    public void ARegionsBiome_IsItsFirstGeneratedPorts()
    {
        Assert.Equal("barstow", CareerPorts.BiomeOf(CareerRegion.Hollywood)?.Id);
        Assert.Equal("amarillo", CareerPorts.BiomeOf(CareerRegion.Colorado)?.Id);
        Assert.Equal("waimea", CareerPorts.BiomeOf(CareerRegion.Hawaii)?.Id);
        Assert.Equal("bluefield", CareerPorts.BiomeOf(CareerRegion.Manhattan)?.Id);
        Assert.Null(CareerPorts.BiomeOf(CareerRegion.Northwest));
    }

    [Theory]
    [InlineData("hollywood", "catalina", DefenceKind.Overland)]
    [InlineData("hollywood", "barstow", DefenceKind.Overland)]
    [InlineData("hollywood", "sky-haven", DefenceKind.Overland)]
    [InlineData("sky-haven", "amarillo", DefenceKind.Overland)]
    [InlineData("neah-bay", "hollywood", DefenceKind.Overland)]
    [InlineData("hollywood", "manhattan", DefenceKind.Overland)]
    [InlineData("amarillo", "bluefield", DefenceKind.Overland)]
    [InlineData("hollywood", "astoria", DefenceKind.Ambush)]
    [InlineData("neah-bay", "la-push", DefenceKind.Ambush)]
    [InlineData("hollywood", "kapuai", DefenceKind.Crossing)]
    [InlineData("kapuai", "sky-haven", DefenceKind.Crossing)]
    public void TheDestinationsRegion_DecidesWhereTheAmbushIsFlown(string from, string to, DefenceKind kind) =>
        Assert.Equal(kind, AmbushedOn(from, CareerPorts.Of(to)!).Jobs.PendingDefenceKind);

    [Theory]
    [InlineData("sky-haven", "plains")]
    [InlineData("amarillo", "plains")]
    [InlineData("catalina", "desert")]
    [InlineData("barstow", "desert")]
    [InlineData("manhattan", "appalachia")]
    [InlineData("bluefield", "appalachia")]
    public void AnOverlandAmbush_FliesTheRegionsBiome_OnItsOwnStream_ThroughTheSave(string to, string biome)
    {
        var port = CareerPorts.Of(to)!;
        var state = AmbushedOn("hollywood", port);
        var ground = CareerPorts.BiomeOf(port.Region)!;
        ulong seed = CareerDice.For(state.Seed, "defence", state.Day).Next(0);

        var defence = state.Jobs.TakeDefence()!;
        Assert.Equal((JobType.Defence, 0, state.Tunes.ThreatFloorOf(port.Region), seed, ground.World), (defence.Job, defence.Fee, defence.Threat, defence.Seed, defence.Chapter));
        Assert.Equal(ground.StageFor(seed, state.Tunes, CareerSorties.OverlandStream), defence.Generated);
        Assert.Equal(biome, defence.Generated!.Biome);
        Assert.Equal(CareerDice.For(seed, CareerSorties.OverlandStream).Range(0, 0, int.MaxValue), defence.Generated.Seed);
        // Never the port's own board world, which the "generated world" stream draws.
        Assert.NotEqual(ground.StageFor(seed, state.Tunes)!.Seed, defence.Generated.Seed);

        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal((DefenceKind.Overland, defence), (loaded.Jobs.PendingDefenceKind, loaded.Jobs.ActiveContract));
    }

    [Fact]
    public void ARegionWithNoBiome_AndACrossing_KeepTheirAmbush()
    {
        var astoria = CareerPorts.Of("astoria")!;
        var state = AmbushedOn("hollywood", astoria);
        ulong seed = CareerDice.For(state.Seed, "defence", state.Day).Next(0);
        Assert.Equal(new Contract(0, JobType.Defence, EmployerKind.Militia, state.Tunes.ThreatFloorOf(astoria.Region), 0, state.Day, state.Day, seed, astoria.World),
            state.Jobs.DefenceContract);

        var crossing = AmbushedOn("hollywood", CareerPorts.Of("kapuai")!);
        ulong crossingSeed = CareerDice.For(crossing.Seed, "defence", crossing.Day).Next(0);
        Assert.Equal((CareerSorties.OpenSeaWorld(crossingSeed), (GeneratedStage?)null), (crossing.Jobs.DefenceContract!.Chapter, crossing.Jobs.DefenceContract.Generated));
    }

    [Fact]
    public void ABaseDefenceAtABiomePort_StillFliesThePortsOwnWorld()
    {
        // A defence a payday raised, or one a Legends act held, is a plain one at the mooring.
        var state = Gang(31);
        var barstow = CareerPorts.Of("barstow")!;
        Assert.True(state.Voyage.MoorAt("barstow"));
        state.Jobs.PendingDefence = barstow;
        var defence = state.Jobs.DefenceContract!;
        Assert.Equal(barstow.StageFor(defence.Seed, state.Tunes), defence.Generated);
    }

    [Fact]
    [Trait("Tier", "Release")]
    public void TheAmbushRoll_IsTheDestinationsStream_OverABiomeOrNot()
    {
        var tunes = CareerTunes.Default;
        foreach (var to in new[] { CareerPorts.Of("sky-haven")!, CareerPorts.Of("astoria")! })
        {
            double chance = CareerTravel.AmbushChance(tunes.ThreatFloorOf(to.Region), 0, tunes);
            int rolls = 0;
            for (ulong seed = 0; seed < 200; seed++)
            {
                var state = Gang(seed);
                Assert.True(state.Voyage.MoorAt("hollywood"));
                bool rolled = CareerTravel.Ambushed(seed, state.Day, to, chance);
                rolls += rolled ? 1 : 0;
                Assert.Equal(rolled, state.Travel(to.Id).Ambush);
                Assert.Equal(rolled && to.Region != CareerRegion.Northwest ? DefenceKind.Overland : DefenceKind.Ambush, state.Jobs.PendingDefenceKind);
            }

            Assert.InRange(rolls, 1, 199);
        }
    }

    [Theory]
    [InlineData("desert", 1, 11UL)]
    [InlineData("desert", 7, 4242UL)]
    [InlineData("plains", 1, 11UL)]
    [InlineData("plains", 3, 4242UL)]
    [InlineData("appalachia", 1, 11UL)]
    [InlineData("appalachia", 3, 4242UL)]
    public void TheOverlandFight_IsTheMooringsRaid_CentredOverTheGeneratedWorld(string biome, int world, ulong seed)
    {
        var tunes = CareerTunes.Default;
        var (grid, sites) = World(biome, world);
        var contract = new Contract(0, JobType.Defence, EmployerKind.Militia, 4, 0, 0, 0, seed, grid.Profile.Chapter, Generated: new GeneratedStage(biome, world, false));

        var overland = CareerSorties.Generate(grid.Profile.Chapter, contract, sites, 1, defence: DefenceKind.Overland)!;
        var centre = CareerSorties.OverlandCentre(sites, tunes)!.Value;
        Assert.Equal(centre, overland.Centre);
        Assert.Contains(sites.Routes.SelectMany(r => r.Points), p => p.X == centre.X && p.Z == centre.Z);
        Assert.Null(overland.Zeppelin);
        var atBase = CareerSorties.Generate(grid.Profile.Chapter, contract, sites, 1)!;
        Assert.NotNull(atBase.Zeppelin);

        // The briefing names an ambush over open country, the base defence still its zeppelin.
        Assert.Equal("Ambush, threat 4 of 5: raiders jump the flight over open country.", CareerBriefing.Lines(overland)[0]);
        Assert.Equal("Base defence, threat 4 of 5: raiders are closing in on the zeppelin.", CareerBriefing.Lines(atBase)[0]);

        // The mooring's raid on a hull moored at that centre: the same raiders, budget and objectives, standing where they do.
        var moored = MissionGenerator.Generate(contract, SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(),
            new[] { new ZeppelinSite(centre, 0f, "Net", SiteCatalogue.PandoraNode, "M04") }), 1)!;
        Assert.Equal(moored.Enemies.Select(e => (e.Airframe, e.Skill, e.Value, e.Wave)), overland.Enemies.Select(e => (e.Airframe, e.Skill, e.Value, e.Wave)));
        Assert.Equal((moored.Budget, moored.Spent, moored.ReserveTrigger), (overland.Budget, overland.Spent, overland.ReserveTrigger));
        Assert.Equal(moored.Objectives, overland.Objectives);
        Assert.True(Flat(moored.PlayerStart).DistanceTo(Flat(overland.PlayerStart)) < 0.5f);
        Assert.All(moored.Enemies.Zip(overland.Enemies), p => Assert.True(Flat(p.First.Position).DistanceTo(Flat(p.Second.Position)) < 0.5f));

        // The centre, the start and every raider stand over the world's own square, lifted clear of its ground at launch.
        var lifted = GeneratedSites.Lift(overland, grid);
        var points = lifted.Enemies.Select(e => e.Position).Prepend(lifted.PlayerStart).Prepend(lifted.Centre).ToList();
        float reach = points.Max(p => MathF.Max(MathF.Abs(p.X - grid.Centre.X), MathF.Abs(p.Z - grid.Centre.Y)));
        Assert.True(reach < grid.HalfExtent, $"{biome} {world}: a point {reach:0} m off the middle, past the map's {grid.HalfExtent:0}");
        Assert.All(points.Skip(1), p => Assert.True(p.Y > grid.HeightAt(p.X, p.Z), $"{biome} {world}: ({p.X:0},{p.Y:0},{p.Z:0}) under the ground"));
    }

    [Fact]
    public void AWorldWithNoLanes_HostsNoOverlandAmbush()
    {
        var empty = SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), Array.Empty<ZeppelinSite>());
        Assert.Null(CareerSorties.OverlandCentre(empty, CareerTunes.Default));
        Assert.Null(MissionGenerator.Generate(new Contract(0, JobType.Defence, EmployerKind.Militia, 3, 0, 0, 0, 5, "C2"), empty, 1, defence: DefenceKind.Overland));
    }

    private static Vector3 Flat(Vector3 v) => v with { Y = 0f };

    private static (GeneratedWorld.Grid Grid, SiteCatalogue Sites) World(string biome, int seed)
    {
        if (!Worlds.TryGetValue((biome, seed), out var world))
        {
            var tiles = SeamTiles.Parse(File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "generated_tiles", biome + ".json")), BiomeProfile.Named(biome));
            var grid = GeneratedWorld.Solve(tiles, seed)!;
            Worlds[(biome, seed)] = world = (grid, GeneratedSites.From(grid, hulls: Borrowed));
        }

        return world;
    }

    // The first career seed whose trip from fromId to `to` is ambushed, travelled.
    private static CareerState AmbushedOn(string fromId, Port to)
    {
        var tunes = CareerTunes.Default;
        double chance = CareerTravel.AmbushChance(tunes.ThreatFloorOf(to.Region), 0, tunes);
        for (ulong seed = 0; ; seed++)
        {
            var state = Gang(seed);
            Assert.True(state.Voyage.MoorAt(fromId));
            if (CareerTravel.Ambushed(seed, state.Day, to, chance))
            {
                Assert.True(state.Travel(to.Id).Ambush);
                return state;
            }
        }
    }

    private static CareerState Gang(ulong seed)
    {
        var warhawk = new CustomPlaneDef { Name = "Rusty", Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 3, ArmourLeftWing = 4, ArmourRightWing = 4 };
        warhawk.Guns[0] = new GunChoice(2, false);
        return CareerState.New("Overland Gang", seed, new[] { warhawk }, new CareerTunes { StartingCash = 100_000 });
    }
}
