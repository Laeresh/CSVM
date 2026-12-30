using System;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>C21: a trip's ambush on a Hawaii crossing is flown over an open-sea world with no zeppelin. Its raiders,
/// threat and budget are a mooring's. An ambush into a region with no generated biome is unchanged; C22's are in CareerOverlandTests.</summary>
public class CareerCrossingTests
{
    [Theory]
    [InlineData("kapuai", "hollywood", true)]
    [InlineData("hollywood", "kapuai", true)]
    [InlineData("kapuai", "waimea", true)]
    [InlineData("waimea", "manhattan", true)]
    [InlineData("hollywood", "manhattan", false)]
    [InlineData("neah-bay", "la-push", false)]
    public void ACrossing_HasAHawaiiPortAtEitherEnd(string from, string to, bool crossing) =>
        Assert.Equal(crossing, CareerTravel.Crossing(CareerPorts.Of(from)!, CareerPorts.Of(to)!));

    [Fact]
    public void AnAmbushedCrossing_FliesAnOpenSeaWorld_OnTheAmbushesOwnSeedThreatAndPay()
    {
        var hollywood = CareerPorts.Of("hollywood")!;
        var state = AmbushedOn("kapuai", hollywood);

        Assert.Equal(DefenceKind.Crossing, state.Jobs.PendingDefenceKind);
        Assert.Same(hollywood, state.Jobs.PendingDefence);
        var defence = state.Jobs.TakeDefence()!;
        int day = state.Day;
        ulong seed = CareerDice.For(state.Seed, "defence", day).Next(0);
        Assert.Equal((JobType.Defence, 0, state.Tunes.ThreatFloorOf(CareerRegion.Hollywood), seed), (defence.Job, defence.Fee, defence.Threat, defence.Seed));
        Assert.Equal(CareerSorties.OpenSeaWorld(seed), defence.Chapter);
        Assert.Contains(defence.Chapter, CareerSorties.OpenSeaWorlds);
        Assert.Null(defence.Generated);

        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal((DefenceKind.Crossing, defence), (loaded.Jobs.PendingDefenceKind, loaded.Jobs.ActiveContract));
    }

    [Fact]
    public void ACrossingToHawaii_AndBetweenItsIslands_IsFlownAtSea()
    {
        Assert.Equal(DefenceKind.Crossing, AmbushedOn("hollywood", CareerPorts.Of("kapuai")!).Jobs.PendingDefenceKind);
        var waimea = AmbushedOn("kapuai", CareerPorts.Of("waimea")!);
        Assert.Equal(DefenceKind.Crossing, waimea.Jobs.PendingDefenceKind);
        Assert.Null(waimea.Jobs.DefenceContract!.Generated);
    }

    [Fact]
    public void AnAmbushOffTheCrossings_KeepsTheMooringsDefence_DrawForDraw()
    {
        // Astoria's Northwest flies no biome, so the ambush stays at the mooring.
        var astoria = CareerPorts.Of("astoria")!;
        var state = AmbushedOn("hollywood", astoria);

        Assert.Equal(DefenceKind.Ambush, state.Jobs.PendingDefenceKind);
        int day = state.Day;
        ulong seed = CareerDice.For(state.Seed, "defence", day).Next(0);
        var expected = new Contract(0, JobType.Defence, EmployerKind.Militia, state.Tunes.ThreatFloorOf(astoria.Region), 0, day, day, seed, astoria.World,
            Generated: astoria.StageFor(seed, state.Tunes));
        Assert.Equal(expected, state.Jobs.DefenceContract);
    }

    [Fact]
    public void TheAmbushRoll_IsTheDestinationsStream_CrossingOrNot()
    {
        var hollywood = CareerPorts.Of("hollywood")!;
        var tunes = CareerTunes.Default;
        double chance = CareerTravel.AmbushChance(tunes.ThreatFloorOf(hollywood.Region), 0, tunes);
        for (ulong seed = 0; seed < 200; seed++)
        {
            var state = Gang(seed);
            bool rolled = CareerTravel.Ambushed(seed, state.Day, hollywood, chance);
            Assert.Equal(rolled, state.Travel("hollywood").Ambush);
            Assert.Equal(rolled ? DefenceKind.Crossing : DefenceKind.Ambush, state.Jobs.PendingDefenceKind);
        }
    }

    [Fact]
    public void TheOpenSeaWorld_IsDrawnOnItsOwnStream_AndBothWorldsFly()
    {
        Assert.Equal(new[] { "C1C", "C2B" }, CareerSorties.OpenSeaWorlds);
        var drawn = Enumerable.Range(0, 200).Select(s => CareerSorties.OpenSeaWorld((ulong)s)).ToList();
        Assert.Equal(CareerSorties.OpenSeaWorlds, drawn.Distinct().OrderBy(w => w, StringComparer.Ordinal));
        Assert.All(Enumerable.Range(0, 200), s =>
            Assert.Equal(CareerSorties.OpenSeaWorlds[CareerDice.For((ulong)s, CareerSorties.OpenSeaStream).Range(0, 0, 1)], drawn[s]));
        Assert.Null(CareerSorties.OpenSeaCentre("C3"));
    }

    [Theory]
    [InlineData("C1C", 11UL)]
    [InlineData("C2B", 11UL)]
    [InlineData("C1C", 4242UL)]
    public void TheCrossingsFight_IsTheMooringsRaid_MovedOutToSea_WithNoZeppelin(string world, ulong seed)
    {
        var tunes = CareerTunes.Default;
        var contract = new Contract(0, JobType.Defence, EmployerKind.Militia, 3, 0, 0, 0, seed, world);
        var mooring = Catalogue();

        var atSea = CareerSorties.Generate(world, contract, mooring, 1, defence: DefenceKind.Crossing)!;
        var moored = CareerSorties.Generate(world, contract, mooring, 1)!;

        var centre = CareerSorties.OpenSeaCentre(world)!.Value with { Y = tunes.MinStartAltitude };
        Assert.Equal(centre, atSea.Centre);
        Assert.Null(atSea.Zeppelin);
        Assert.NotNull(moored.Zeppelin);
        Assert.Equal("Ambush, threat 3 of 5: raiders jump the flight over the open sea.", CareerBriefing.Lines(atSea)[0]);
        Assert.Equal("Base defence, threat 3 of 5: raiders are closing in on the zeppelin.", CareerBriefing.Lines(moored)[0]);
        Assert.Equal(centre.Y, atSea.PlayerStart.Y);
        Assert.Equal(tunes.Contracts.StartDistance, Flat(atSea.PlayerStart - atSea.Centre).Length(), 1);

        // The same raiders, budget and objectives; the start and every raider stand where the mooring's do, moved with the centre.
        Assert.Equal(moored.Enemies.Select(e => (e.Airframe, e.Skill, e.Value, e.Wave)), atSea.Enemies.Select(e => (e.Airframe, e.Skill, e.Value, e.Wave)));
        Assert.Equal((moored.Budget, moored.Spent, moored.ReserveTrigger), (atSea.Budget, atSea.Spent, atSea.ReserveTrigger));
        Assert.Equal(moored.Objectives, atSea.Objectives);
        Assert.True(Flat(moored.PlayerStart - moored.Centre).DistanceTo(Flat(atSea.PlayerStart - atSea.Centre)) < 0.5f);
        Assert.All(moored.Enemies.Zip(atSea.Enemies), p => Assert.True(Flat(p.First.Position - moored.Centre).DistanceTo(Flat(p.Second.Position - atSea.Centre)) < 0.5f));
        Assert.Null(MissionGenerator.Generate(contract with { Chapter = "C3" }, mooring, 1, defence: DefenceKind.Crossing));
    }

    private static Vector3 Flat(Vector3 v) => v with { Y = 0f };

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
        return CareerState.New("Crossing Gang", seed, new[] { warhawk }, new CareerTunes { StartingCash = 100_000 });
    }

    // A mooring on a world, as CareerDefenceTests builds it.
    private static SiteCatalogue Catalogue() => SiteCatalogue.Build(Array.Empty<AiNet>(), Array.Empty<SpawnPoint>(), new[]
    {
        new ZeppelinSite(new Vector3(1000f, 130f, -2000f), 0f, "Net", SiteCatalogue.PandoraNode, "M04"),
    });
}
