using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The scenario file: a written scenario reads back the same, and every fault of a hand-made file is refused by name.</summary>
[Trait("Tier", "Quick")]
public class ScenarioTests
{
    // Every field set: a biome's seed, open and fixed seats, stats with a gap, a named ace, three zeppelins, a delay, a wave's trigger.
    private static readonly Scenario Full = new(
        "Swan's \"Last\" <b>Stand</b>", "plains", 1357640977, JobType.Strike, "Line one.\nLine two.", ScenarioPlacement.Here,
        "Fury", new string?[] { null, "Brigand" },
        new[]
        {
            new ScenarioMarker(ScenarioMarkerKind.Start, -6144.5, 812, Heading: 270, Height: 600), new ScenarioMarker(ScenarioMarkerKind.Target, -5000, 1200.25),
            new ScenarioMarker(ScenarioMarkerKind.Target, -5100, 1300, MissionGenerator.FlakPrefab), new ScenarioMarker(ScenarioMarkerKind.Entry, -8000, 0, Heading: 90, Height: 900, Wave: 2),
        },
        new[]
        {
            new ScenarioFlight("Kestrel", 4, "Medusa", 1, SkillTier.Veteran, null, Ring: 500, Engage: 1500, Leash: 4000),
            new ScenarioFlight("Fury", 1, "Black Swan", 2, null, new AiSkillVector { DareDevil = 9, DeadEye = 0, Constitution = 5 }, true, "MSG_BSWAN_NAME", Net: "gen_lane_2"),
            new ScenarioFlight("Devastator", 2, null, 3, SkillTier.Rookie, null, true, Ring: 0),
        },
        ReserveTrigger.TimeElapsed, 90, new ScenarioZeppelin("stonewall", (-7000, 900), "Weiße Möwe"),
        new[] { new ScenarioFlight("Peacemaker", 2, "British", 1, SkillTier.Ace, null) }, new ScenarioZeppelin(null, null),
        new ScenarioZeppelin(null, (-6000, 800)), new[] { new ScenarioWave(3, WaveJoinWhen.WaveAllDown, AfterWave: 2) }, BiomeProfile.SkyTime.Night,
        BiomeProfile.WeatherKind.Sandstorm);

    public static IEnumerable<object[]> Faults() => new (string Fault, Action<JsonObject> Edit)[]
    {
        ("world.map: unknown map \"C9\"", o => o["world"] = new JsonObject { ["map"] = "C9" }),
        ("job: unknown job \"Heist\"", o => o["job"] = "Heist"),
        ("job: unknown job \"AirRace\"", o => o["job"] = "AirRace"),
        ("enemies.flights: a later wave needs a wave 1 before it", o => Flight(o)["wave"] = 2),
        ("enemies.laterWavesJoinWhen: only a smuggling run raises an alert", o => o["enemies"]!["laterWavesJoinWhen"] = "Alert"),
        ("enemies.laterWavesJoinWhen: only a strike has targets to destroy", o => (o["job"], o["enemies"]!["laterWavesJoinWhen"]) = ("Patrol", "FirstTargetDestroyed")),
        ("enemies.flights[0].plane: unknown plane \"Spitfire\", no stock plane or installed plane mod", o => Flight(o)["plane"] = "Spitfire"),
        ("gang.captainPlane: unknown plane \"Spitfire\", no stock plane or installed plane mod", o => o["gang"]!["captainPlane"] = "Spitfire"),
        ("enemies.flights[0].militia: unknown militia \"Luftwaffe\"", o => Flight(o)["militia"] = "Luftwaffe"),
        ("enemies.flights[0].plane: Medusa flies no \"Fury\"", o => Flight(o)["plane"] = "Fury"),
        ("markers[0].kind: missing", o => Marker(o).Remove("kind")),
        ("markers[0].x: missing", o => Marker(o).Remove("x")),
        ("markers[0].kind: unknown kind \"bunker\"", o => Marker(o)["kind"] = "bunker"),
        ("enemies.flights[1].stats.dareDevil: a whole number from 0 to 9 expected", o => Flight(o, 1)["stats"]!["dareDevil"] = 10),
        ("enemies.flights[1].stats.deadEye: a whole number from 0 to 9 expected", o => Flight(o, 1)["stats"]!["deadEye"] = -1),
        ("enemies.flights[0]: give one of skill and stats", o => Flight(o)["stats"] = new JsonObject()),
        ("enemies.flights[0]: give one of skill and stats", o => Flight(o).Remove("skill")),
        ("color: unknown key", o => o["color"] = "red"),
        ("enemies.flights[0].livery: unknown key", o => Flight(o)["livery"] = "red"),
        ("threat: unknown key", o => o["threat"] = 5),
        ("fee: unknown key", o => o["fee"] = 100_000),
        ("standing: unknown key", o => o["standing"] = new JsonObject { ["Medusa"] = 50 }),
        ("enemies.fee: unknown key", o => o["enemies"]!["fee"] = 1),
        ("name: 81 characters, at most 80", o => o["name"] = new string('n', 81)),
        ("briefing: 4001 characters, at most 4000", o => o["briefing"] = new string('b', 4001)),
        ("enemies.flights[1].ace: 61 characters, at most 60", o => Flight(o, 1)["ace"] = new string('a', 61)),
        ("enemies.zeppelin.name: 21 characters, at most 20", o => o["enemies"]!["zeppelin"]!["name"] = new string('z', 21)),
        ("enemies.zeppelin.name: holds a control character", o => o["enemies"]!["zeppelin"]!["name"] = "a\u0000b"),
        ("enemies.zeppelin.name: letters, digits, blanks and - ' . & expected", o => o["enemies"]!["zeppelin"]!["name"] = "Iron Heron!"),
        ("enemies.zeppelin.name: letters, digits, blanks and - ' . & expected", o => o["enemies"]!["zeppelin"]!["name"] = " "),
        ("gangZeppelin.name: unknown key", o => o["gangZeppelin"]!["name"] = "Night Heron"),
        ("name: blank", o => o["name"] = "   "),
        ("name: holds a control character", o => o["name"] = "a\nb"),
        ("enemies.flights[0].count: a whole number from 1 to 8 expected", o => Flight(o)["count"] = 9),
        ("enemies.flights[0].count: a whole number from 1 to 8 expected", o => Flight(o)["count"] = 1.5),
        ("enemies.flights[0].wave: a whole number from 1 to 20 expected", o => Flight(o)["wave"] = 21),
        ("enemies.flights: 33 entries, at most 32", o => o["enemies"]!["flights"] = new JsonArray(Enumerable.Range(0, 33).Select(_ => (JsonNode)Flight(o).DeepClone()).ToArray())),
        ("gang.wingmanSeats: 4 entries, at most 3", o => o["gang"]!["wingmanSeats"] = new JsonArray(null, null, null, null)),
        ("markers: 65 entries, at most 64", o => o["markers"] = new JsonArray(Enumerable.Range(0, 65).Select(_ => (JsonNode)new JsonObject { ["kind"] = "waypoint", ["x"] = 0, ["z"] = 0 }).ToArray())),
        ("markers[0].x: a number from -100000 to 100000 expected", o => Marker(o)["x"] = 1e6),
        ("world.seed: a generated world needs a seed", o => o["world"] = new JsonObject { ["map"] = "plains" }),
        ("world.seed: a chapter's world takes no seed", o => o["world"] = new JsonObject { ["map"] = "C2", ["seed"] = 4 }),
        ("world.time: unknown time \"noon\"", o => o["world"]!["time"] = "noon"),
        ("world.time: a chapter's world takes no time", o => o["world"] = new JsonObject { ["map"] = "C2", ["time"] = "day" }),
        ("world.weather: unknown weather \"fog\"", o => o["world"]!["weather"] = "fog"),
        ("world.weather: plains has no rain weather", o => o["world"]!["weather"] = "rain"),
        ("world.weather: plains has no authored weather", o => o["world"]!["weather"] = "authored"),
        ("world.weather: C2 has no sandstorm weather", o => o["world"] = new JsonObject { ["map"] = "C2", ["weather"] = "sandstorm" }),
        ("world.weather: C2 has no light weather", o => o["world"] = new JsonObject { ["map"] = "C2", ["weather"] = "light" }),
        ("enemies.delaySeconds: a delay only goes with TimeElapsed", o => o["enemies"]!["laterWavesJoinWhen"] = "HalfFirstWaveDown"),
        ("enemies.delaySeconds: TimeElapsed needs a delay", o => ((JsonObject)o["enemies"]!).Remove("delaySeconds")),
        ("enemies.zeppelin.type: unknown zeppelin class \"pleasure\"", o => o["enemies"]!["zeppelin"]!["type"] = "pleasure"),
        ("allies.zeppelin.type: unknown zeppelin class \"military\"", o => o["allies"]!["zeppelin"]!["type"] = "military"),
        ("name: missing", o => o.Remove("name")),
        ("job: text expected, number found", o => o["job"] = 3),
        ("gang.wingmanSeats: a duel has no wingmen", o => o["job"] = "Duel"),
        ("allies: a duel has no allies", o => o["job"] = "Duel"),
        ("gangZeppelin: a duel has no zeppelin", o => o["job"] = "Duel"),
        ("allies.flights[0].wave: allies fly from the start, wave 1", o => o["allies"]!["flights"]![0]!["wave"] = 2),
        ("allies.flights[0].ace: an allied flight has no ace", o => o["allies"]!["flights"]![0]!["ace"] = true),

        // A hostile flight's patrol ring or world net.
        ("enemies.flights[0].ring: a whole number from 0 to 5000 expected", o => Flight(o)["ring"] = 5001),
        ("enemies.flights[0].ring: 0 for none, else at least 200 m", o => Flight(o)["ring"] = 100),
        ("enemies.flights[0]: give one of ring and net", o => Flight(o)["net"] = "gen_lane_1"),
        ("enemies.flights[1].net: text expected, number found", o => Flight(o, 1)["net"] = 3),
        ("allies.flights[0]: an allied flight flies no patrol", o => o["allies"]!["flights"]![0]!["ring"] = 500),

        // A patrolling flight's engage range and leash.
        ("enemies.flights[0].engage: a whole number from 200 to 20000 expected", o => Flight(o)["engage"] = 100),
        ("enemies.flights[0].leash: longer than the engage range", o => Flight(o)["leash"] = 1500),
        ("enemies.flights[1].leash: longer than the engage range", o => Flight(o, 1)["leash"] = 2000),
        ("enemies.flights[2]: a flight with no patrol has no engage or leash", o => Flight(o, 2)["leash"] = 3000),
        ("allies.flights[0]: an allied flight flies no patrol", o => o["allies"]!["flights"]![0]!["leash"] = 3000),

        // B15: target ids, headings, heights and entry waves, and the marker kinds each job reads.
        ("markers[1].id: unknown target id \"hangar\"", o => Marker(o, 1)["id"] = "hangar"),
        ("markers[0].heading: a whole number from 0 to 359 expected", o => Marker(o)["heading"] = 360),
        ("markers[0].height: a whole number from 50 to 5000 expected", o => Marker(o)["height"] = 49),
        ("markers[3].height: a whole number from 50 to 5000 expected", o => Marker(o, 3)["height"] = 5001),
        ("markers[3].wave: a whole number from 1 to 20 expected", o => Marker(o, 3)["wave"] = 21),
        ("markers[3].wave: no enemy flight flies wave 4", o => Marker(o, 3)["wave"] = 4),
        ("markers[0].id: unknown key", o => Marker(o)["id"] = "supply_dump"),
        ("markers[0].wave: unknown key", o => Marker(o)["wave"] = 1),
        ("markers[1].heading: unknown key", o => Marker(o, 1)["heading"] = 0),
        ("markers[0]: a Strike reads no waypoint marker", o => o["markers"]![0] = new JsonObject { ["kind"] = "waypoint", ["x"] = 0, ["z"] = 0 }),
        ("markers[1]: a GroundDefence reads no target marker", o => o["job"] = "GroundDefence"),
        ("markers[3]: a Duel reads no entry marker", o => o["job"] = "Duel"),
        ("markers[1]: a second start marker", o => o["markers"]![1] = new JsonObject { ["kind"] = "start", ["x"] = 0, ["z"] = 0 }),
        ("markers[3]: a second entry for wave 2", o => o["markers"]![1] = new JsonObject { ["kind"] = "entry", ["x"] = 0, ["z"] = 0, ["wave"] = 2 }),
        ("markers: a strike's placed targets need one that is not flak", o => Marker(o, 1)["id"] = MissionGenerator.FlakPrefab),

        // A later wave's own trigger.
        ("enemies.waves[0].wave: a whole number from 2 to 20 expected", o => Wave(o)["wave"] = 1),
        ("enemies.waves[0].wave: no enemy flight flies wave 4", o => Wave(o)["wave"] = 4),
        ("enemies.waves[0].afterWave: no enemy flight flies wave 4", o => Wave(o)["afterWave"] = 4),
        ("enemies.waves[0].joinWhen: unknown joinWhen \"Dawn\"", o => Wave(o)["joinWhen"] = "Dawn"),
        ("enemies.waves[0].afterWave: WaveAllDown needs the wave it counts", o => Wave(o).Remove("afterWave")),
        ("enemies.waves[0].afterWave: a wave to count only goes with WaveHalfDown and WaveAllDown", o => Wave(o)["joinWhen"] = "MissionStart"),
        ("enemies.waves[0].delaySeconds: TimeElapsed needs a delay", o => (Wave(o)["joinWhen"], Wave(o)["afterWave"]) = ("TimeElapsed", null)),
        ("enemies.waves[0].delaySeconds: a delay only goes with TimeElapsed", o => Wave(o)["delaySeconds"] = 30),
        ("enemies.waves[0].joinWhen: only a smuggling run raises an alert", o => (Wave(o)["joinWhen"], Wave(o)["afterWave"]) = ("Alert", null)),
        ("enemies.waves[0].joinWhen: only a strike has targets to destroy", o => (o["job"], Wave(o)["joinWhen"], Wave(o)["afterWave"]) = ("Patrol", "FirstTargetDestroyed", null)),
        ("enemies.waves[1]: a second trigger for wave 3", o => o["enemies"]!["waves"]!.AsArray().Add(Wave(o).DeepClone())),
        ("enemies.waves: wave 2 waits on itself", o => o["enemies"]!["waves"]!.AsArray().Add(new JsonObject { ["wave"] = 2, ["joinWhen"] = "WaveHalfDown", ["afterWave"] = 3 })),
        ("enemies.waves: 20 entries, at most 19", o => o["enemies"]!["waves"] = new JsonArray(Enumerable.Range(0, 20).Select(_ => (JsonNode)Wave(o).DeepClone()).ToArray())),
    }.Select(f => new object[] { f.Fault, f.Edit });

    [Fact]
    public void AWrittenScenario_ReadsBackTheSame()
    {
        var chapter = Full with { Map = "C1B", Seed = null, Time = BiomeProfile.SkyTime.Day, Weather = BiomeProfile.WeatherKind.Storm, Placement = ScenarioPlacement.Generated, Markers = Array.Empty<ScenarioMarker>(), DelaySeconds = null, LaterWavesJoinWhen = ReserveTrigger.Alert, Job = JobType.Smuggling };
        foreach (var scenario in new[] { Full, chapter })
        {
            string written = scenario.Write();
            var read = Scenario.Read(written);
            Assert.Empty(read.Reasons);
            Assert.Equal(written, read.Scenario!.Write());
            Assert.Equal(scenario.Name, read.Scenario.Name);
            Assert.Equal(scenario.Weather, read.Scenario.Weather);
        }
    }

    [Fact]
    public void AFileWithNoWeather_FliesTheMapsDefault_AndWritesBackTheSameBytes()
    {
        var o = Json();
        ((JsonObject)o["world"]!).Remove("weather");
        string file = o.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        var read = Scenario.Read(file);
        Assert.Empty(read.Reasons);
        Assert.Null(read.Scenario!.Weather);
        Assert.Equal(file, read.Scenario.Write());

        // The map's default named outright reads as none, so it writes back without the key.
        o["world"]!["weather"] = "light";
        Assert.Null(Scenario.Read(o.ToJsonString()).Scenario!.Weather);
        Assert.Equal(file, Scenario.Read(o.ToJsonString()).Scenario!.Write());
    }

    [Fact]
    public void EveryShippedScenario_SavedBeforeTheWeather_ReadsWithNone_AndRoundTrips()
    {
        var files = System.IO.Directory.GetFiles(System.IO.Path.Combine(TestData.RepoRoot, "CSVM", "data", "scenarios"), "*.json");
        Assert.NotEmpty(files);
        foreach (string path in files)
        {
            var read = Scenario.Read(System.IO.File.ReadAllText(path));
            Assert.True(read.Reasons.Count == 0, $"{path}: {string.Join("; ", read.Reasons)}");
            Assert.Null(read.Scenario!.Weather);
            string written = read.Scenario.Write();
            Assert.DoesNotContain("\"weather\"", written, StringComparison.Ordinal);
            Assert.Equal(written, Scenario.Read(written).Scenario!.Write());
        }
    }

    [Fact]
    public void EachMap_OffersItsKinds_AndAKindItLacksFallsToItsDefault()
    {
        Assert.Equal(new[] { "clear", "light", "medium", "heavy", "rain", "storm" }, Scenario.WeatherKinds("appalachia").Select(BiomeProfile.NameOf));
        Assert.Equal(new[] { "clear", "light", "medium", "heavy", "sandstorm" }, Scenario.WeatherKinds("plains").Select(BiomeProfile.NameOf));
        Assert.Equal(new[] { "authored", "clear", "medium", "heavy", "rain", "storm" }, Scenario.WeatherKinds("C2").Select(BiomeProfile.NameOf));
        foreach (string map in Scenario.Maps)
        {
            Assert.Contains(Scenario.DefaultWeather(map), Scenario.WeatherKinds(map));
        }

        // The editor's map change keeps a kind the new map lists and drops one it lacks.
        Assert.Equal(BiomeProfile.WeatherKind.Rain, Scenario.WeatherOn("islands", BiomeProfile.WeatherKind.Rain));
        Assert.Equal(BiomeProfile.WeatherKind.Rain, Scenario.WeatherOn("C2", BiomeProfile.WeatherKind.Rain));
        Assert.Null(Scenario.WeatherOn("plains", BiomeProfile.WeatherKind.Rain));
        Assert.Null(Scenario.WeatherOn("C2", BiomeProfile.WeatherKind.Sandstorm));
        Assert.Null(Scenario.WeatherOn("appalachia", BiomeProfile.WeatherKind.Light));
        Assert.Null(Scenario.WeatherOn("C2", BiomeProfile.WeatherKind.Authored));
    }

    [Fact]
    public void AFileWithNoTime_FliesDay_AndWritesBackTheSameBytes()
    {
        var o = Json();
        ((JsonObject)o["world"]!).Remove("time");
        string file = o.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        var read = Scenario.Read(file);
        Assert.Empty(read.Reasons);
        Assert.Equal(BiomeProfile.SkyTime.Day, read.Scenario!.Time);
        Assert.Equal(file, read.Scenario.Write());

        // Appalachia flies its night as its default night sky; a chapter flies no biome sky.
        var night = read.Scenario with { Map = "appalachia", Time = BiomeProfile.SkyTime.Night };
        Assert.Equal(BiomeProfile.Named("appalachia")!.Sky.Default(BiomeProfile.SkyTime.Night), night.Sky);
        Assert.Equal(BiomeProfile.Named("appalachia")!.Sky.Default(BiomeProfile.SkyTime.Day), (night with { Time = BiomeProfile.SkyTime.Day }).Sky);
        Assert.Null((night with { Map = "C2", Seed = null }).Sky);
    }

    [Fact]
    public void TwentyWavesOf32Flights_Read_AndAFileWithNoWaves_KeepsTheScenarioTrigger()
    {
        var o = Json();
        ((JsonObject)o["enemies"]!).Remove("waves");
        var old = Scenario.Read(o.ToJsonString());
        Assert.Empty(old.Reasons);
        Assert.Null(old.Scenario!.Waves);
        Assert.Equal((ReserveTrigger.TimeElapsed, (int?)90), (old.Scenario.LaterWavesJoinWhen, old.Scenario.DelaySeconds));

        // Every later wave with its own trigger, so the scenario's Alert fires none and a strike may name it.
        var many = Full with
        {
            Enemies = Enumerable.Range(0, Scenario.MaxFlights).Select(i => new ScenarioFlight("Kestrel", 1, null, Math.Min(1 + i, Scenario.MaxWave), SkillTier.Rookie, null)).ToArray(),
            Waves = Enumerable.Range(2, Scenario.MaxWave - 1).Select(w => new ScenarioWave(w, WaveJoinWhen.MissionStart)).ToArray(),
            LaterWavesJoinWhen = ReserveTrigger.Alert,
            DelaySeconds = null,
        };
        var read = Scenario.Read(many.Write());
        Assert.Empty(read.Reasons);
        Assert.Equal(many.Write(), read.Scenario!.Write());
    }

    [Fact]
    public void AFlightWithNoPatrolKeys_ReadsAsTheDefaultRing()
    {
        var o = Json();
        foreach (var flight in o["enemies"]!["flights"]!.AsArray())
        {
            flight!.AsObject().Remove("ring");
            flight.AsObject().Remove("net");
            flight.AsObject().Remove("engage");
            flight.AsObject().Remove("leash");
        }

        var read = Scenario.Read(o.ToJsonString());
        Assert.Empty(read.Reasons);
        Assert.All(read.Scenario!.Enemies, f => Assert.True(f.Ring == null && f.Net == null && f.Engage == null && f.Leash == null));
    }

    [Fact]
    public void ANewerFormat_IsTheOneReason()
    {
        var o = Json();
        o["format"] = 2;
        o["job"] = "Heist";
        Assert.Equal(new[] { "format 2 is newer than this build" }, Scenario.Read(o.ToJsonString()).Reasons);
        o["format"] = 0;
        Assert.Equal(new[] { "format 0 is unknown" }, Scenario.Read(o.ToJsonString()).Reasons);
        o.Remove("format");
        Assert.Equal(new[] { "format: missing or not a whole number" }, Scenario.Read(o.ToJsonString()).Reasons);
        Assert.StartsWith("not JSON", Scenario.Read("{").Reasons.Single(), StringComparison.Ordinal);
        Assert.Single(Scenario.Read("[]").Reasons);
    }

    [Theory]
    [MemberData(nameof(Faults))]
    public void AFault_IsRefusedByName(string fault, Action<JsonObject> edit)
    {
        var o = Json();
        edit(o);
        var read = Scenario.Read(o.ToJsonString());
        Assert.Null(read.Scenario);
        Assert.Contains(fault, read.Reasons);
    }

    [Theory]
    [InlineData("{\"format\":1,\"\\ud800\":1}")]
    [InlineData("{\"format\":1,\"name\":\"\\ud800\"}")]
    public void TextNetCannotRead_IsRefused_NotThrown(string json)
    {
        var read = Scenario.Read(json);
        Assert.Null(read.Scenario);
        Assert.StartsWith("not readable text", Assert.Single(read.Reasons));
    }

    [Fact]
    public void AFileOfManyFaults_ReportsTheFirstFew_AndCountsTheRest()
    {
        var o = Json();
        for (int i = 0; i < Scenario.MaxReasons + 10; i++)
        {
            o[$"junk{i}"] = 1;
        }

        var reasons = Scenario.Read(o.ToJsonString()).Reasons;
        Assert.Equal(Scenario.MaxReasons + 1, reasons.Count);
        Assert.Equal("and 10 more", reasons[^1]);
    }

    [Fact]
    public void EveryFault_IsNamed_AndProseKeysAreSkipped()
    {
        var o = Json();
        o["_note"] = "prose";
        Assert.Empty(Scenario.Read(o.ToJsonString()).Reasons);
        o["job"] = "Heist";
        Flight(o)["plane"] = "Spitfire";
        o["fee"] = 1;
        Assert.Equal(3, Scenario.Read(o.ToJsonString()).Reasons.Count);
    }

    [Fact]
    public void EveryPreset_ConvertsAndReadsBackTheSame()
    {
        Assert.Equal(19, Mech3.InstantAction.Presets.Count);
        foreach (var preset in Mech3.InstantAction.Presets)
        {
            var scenario = UniqueContracts.ScenarioOf(preset);
            string written = scenario.Write();
            var read = Scenario.Read(written);
            Assert.True(read.Reasons.Count == 0, $"{preset.Name}: {string.Join("; ", read.Reasons)}");
            Assert.Equal(written, read.Scenario!.Write());
            Assert.Equal(UniqueContracts.JobOf(preset), scenario.Job);
            Assert.Equal(Math.Min(preset.NumWingmen, MissionGenerator.MaxWingmen), scenario.WingmanSeats.Count);
            Assert.Equal(preset.Waves.Sum(w => w.Count), scenario.Enemies.Sum(f => f.Count));
            Assert.Equal(scenario.Job == JobType.ZeppelinAssault, scenario.EnemyZeppelin != null);
        }

        // Four wingmen fly as the career's three open seats; a duel names no flight, so the generator rolls its ace.
        var gemini = UniqueContracts.ScenarioOf(Mech3.InstantAction.Presets.Single(p => p.Name == "Death of the Gemini"));
        Assert.Equal(new string?[] { null, null, null }, gemini.WingmanSeats);
        Assert.Empty(UniqueContracts.ScenarioOf(Mech3.InstantAction.Presets.Single(p => p.Name == "Two to Tango")).Enemies);
        Assert.Equal(new[] { 1, 2, 3 }, UniqueContracts.ScenarioOf(Mech3.InstantAction.Presets.Single(p => p.Name == "From Russia with Hate")).Enemies.Select(f => f.Wave));
    }

    [Fact]
    public void EveryMap_IsAChapterOrABiome()
    {
        Assert.Contains("C5", Scenario.Maps);
        Assert.Contains("appalachia", Scenario.Maps);
        Assert.Equal(8 + BiomeProfile.Known.Count, Scenario.Maps.Count);
    }

    [Fact]
    public void AnExhibition_IsRefusedOnAMapWithNoDangerZones()
    {
        foreach (string map in Scenario.Maps)
        {
            bool zones = CSVM.UI.Menu.MenuChapters.DangerZonesFor(map);
            var read = Scenario.Read((UniqueContracts.ScenarioOf(InstantAction.Presets[1]) with { Map = map, Seed = BiomeProfile.Known.Contains(map) ? 1 : null }).Write());
            Assert.Equal(zones, read.Scenario != null);
            Assert.Equal(zones, Scenario.CanHost(map, JobType.Exhibition));
            Assert.True(Scenario.CanHost(map, JobType.Patrol));
            if (!zones)
            {
                Assert.Equal(new[] { $"job: {map} has no danger zones for an exhibition" }, read.Reasons);
            }
        }
    }

    private static JsonObject Json() => JsonNode.Parse(Full.Write())!.AsObject();

    private static JsonObject Flight(JsonObject o, int i = 0) => o["enemies"]!["flights"]![i]!.AsObject();

    private static JsonObject Wave(JsonObject o, int i = 0) => o["enemies"]!["waves"]![i]!.AsObject();

    private static JsonObject Marker(JsonObject o, int i = 0) => o["markers"]![i]!.AsObject();
}
