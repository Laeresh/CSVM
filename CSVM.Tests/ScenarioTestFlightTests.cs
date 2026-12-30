using System;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Spec;
using Xunit;

namespace CSVM.Tests;

/// <summary>C21: a scenario's test flight with no career behind it. Every seat is a loan, a fixed plane the scenario's and an
/// open seat the player's pick. The scenario's text rides in the spec for the director to read back.</summary>
[Trait("Tier", "Quick")]
public class ScenarioTestFlightTests
{
    private static readonly ModPlanes NoMods = ModPlanes.Open(TestData.TempDir());

    [Fact]
    public void EverySeatIsALoan_AFixedPlaneTheScenarios_AnOpenSeatThePick()
    {
        var scenario = Seated("C3", null, null, "Fury");
        var planes = ScenarioTestFlight.Planes(NoMods);
        Assert.Equal(InstantAction.Airframes.Select(a => a.Name), planes);
        Assert.Equal(new[] { "Fury", "Fury", "Fury" }, ScenarioTestFlight.Picks(scenario, NoMods));
        Assert.Contains(ScenarioTestFlight.OpenSeatPlane, planes);
        Assert.Equal(new[] { "Brigand", "Brigand", "Fury" }, ScenarioTestFlight.Picks(Seated("C3", "Brigand", null, "Fury"), NoMods));

        var spec = ScenarioTestFlight.SpecOf(Cli(), scenario, new[] { "Warhawk", "Bloodhawk", "Warhawk" }, null, out string? refusal)!;
        Assert.Null(refusal);
        var sortie = spec.World.CareerSortie!.Value;
        Assert.Equal("C3", spec.World.Chapter);
        Assert.Null(sortie.Generated);
        Assert.Equal(2, sortie.Wingmen);
        Assert.Equal((int)scenario.Job, sortie.Job);
        Assert.Equal(UniqueContracts.ThreatOf(scenario, CareerTunes.Default), sortie.Threat);
        Assert.Equal(new[] { -1, -2, -3 }, sortie.Seats!.Select(s => s.Plane));
        Assert.Equal(new[] { "Warhawk", "Bloodhawk", "Fury" }, sortie.Seats!.Select(s => s.Build.Name));
        Assert.All(sortie.Seats!, s => Assert.Null(s.Pilot));

        // The director reads the same scenario back, and the same file flies the same contract seed.
        Assert.Equal(scenario.Write(), Scenario.Read(sortie.ScenarioText!, NoMods).Scenario!.Write());
        var again = ScenarioTestFlight.SpecOf(Cli(), scenario, new[] { "Warhawk", "Bloodhawk", "Warhawk" }, null, out _)!;
        Assert.Equal(sortie.Seed, again.World.CareerSortie!.Value.Seed);
    }

    [Fact]
    public void ABiomeScenario_FliesItsBorrowedChapter_AtItsSeed()
    {
        var scenario = Seated("desert", null) with { Seed = 42 };
        var spec = ScenarioTestFlight.SpecOf(Cli(), scenario, new[] { "Warhawk" }, null, out _)!;
        Assert.Equal(BiomeProfile.Named("desert")!.Chapter, spec.World.Chapter);
        Assert.Equal(("desert", 42), (spec.World.CareerSortie!.Value.Generated!.Biome, spec.World.CareerSortie!.Value.Generated!.Seed));
    }

    [Fact]
    public void ABiomeScenario_FliesItsTime_AndAChapterOrAMissingSkyItsDay()
    {
        var night = Seated("appalachia", null) with { Seed = 3, Time = BiomeProfile.SkyTime.Night };
        Assert.Equal((BiomeProfile.SkyTime?)BiomeProfile.SkyTime.Night, ScenarioTestFlight.SpecOf(Cli(), night, new[] { "Warhawk" }, null, out _)!.World.SkyTime);
        Assert.Equal((BiomeProfile.SkyTime?)BiomeProfile.SkyTime.Day, ScenarioTestFlight.SpecOf(Cli(), night with { Time = BiomeProfile.SkyTime.Day }, new[] { "Warhawk" }, null, out _)!.World.SkyTime);

        // A biome with no sky of the time flies its day; one with no sky at all flies its chapter's.
        foreach (string biome in BiomeProfile.Known.Where(b => BiomeProfile.Named(b)!.Sky.Default(BiomeProfile.SkyTime.Night) == null))
        {
            var world = ScenarioTestFlight.SpecOf(Cli(), night with { Map = biome }, new[] { "Warhawk" }, null, out _)!.World;
            Assert.Equal(BiomeProfile.Named(biome)!.Sky.Default(BiomeProfile.SkyTime.Day)?.Time, world.SkyTime);
        }
    }

    [Fact]
    public void AScenario_FliesItsWeather_AndTheFlagBeatsIt()
    {
        var storm = Seated("appalachia", null) with { Seed = 3, Weather = BiomeProfile.WeatherKind.Storm };
        Assert.Equal(BiomeProfile.WeatherKind.Storm, ScenarioTestFlight.SpecOf(Cli(), storm, new[] { "Warhawk" }, null, out _)!.World.Weather);
        Assert.Equal(BiomeProfile.WeatherKind.Light, ScenarioTestFlight.SpecOf(Cli(), storm with { Weather = null }, new[] { "Warhawk" }, null, out _)!.World.Weather);
        var flagged = SessionSpec.Parse(new[] { "--weather=clear" });
        Assert.Equal(BiomeProfile.WeatherKind.Clear, ScenarioTestFlight.SpecOf(flagged, storm, new[] { "Warhawk" }, null, out _)!.World.Weather);

        // A chapter flies its overlay on the authored sky, and as authored when it names none.
        var rain = Seated("C2", null) with { Weather = BiomeProfile.WeatherKind.Rain };
        Assert.Equal(BiomeProfile.WeatherKind.Rain, ScenarioTestFlight.SpecOf(Cli(), rain, new[] { "Warhawk" }, null, out _)!.World.Weather);
        Assert.Equal(BiomeProfile.WeatherKind.Authored, ScenarioTestFlight.SpecOf(Cli(), rain with { Weather = null }, new[] { "Warhawk" }, null, out _)!.World.Weather);
    }

    [Fact]
    public void AWrongSeatCount_OrAnUnknownPlane_IsRefused()
    {
        var scenario = Seated("C1", null, new string?[] { null });
        Assert.Null(ScenarioTestFlight.SpecOf(Cli(), scenario, new[] { "Warhawk" }, null, out string? count));
        Assert.Equal("This scenario flies 2 seats", count);
        Assert.Null(ScenarioTestFlight.SpecOf(Cli(), scenario, new[] { "Warhawk", "Zeppelin" }, null, out string? plane));
        Assert.Equal("No plane Zeppelin", plane);
    }

    private static SessionSpec Cli() => SessionSpec.Parse(Array.Empty<string>());

    private static Scenario Seated(string map, string? captain, params string?[] wingmen) => new(
        "Seats", map, null, JobType.Patrol, string.Empty, ScenarioPlacement.Generated, captain, wingmen, Array.Empty<ScenarioMarker>(),
        Array.Empty<ScenarioFlight>(), ReserveTrigger.HalfFirstWaveDown, null, null, Array.Empty<ScenarioFlight>(), null, null);
}
