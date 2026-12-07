using System;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Modes;
using CSVM.Mech3;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>B11: a scenario flown as a career sortie. Every preset flies the spec it flew before it went through its scenario, and a
/// placed strike stands at its markers.</summary>
[Trait("Tier", "Quick")]
public class ScenarioMissionTests
{
    private static readonly CareerTunes Tunes = CareerTunes.Default;

    [Fact]
    public void EveryPreset_FliesTheSameSpec_ThroughItsScenario()
    {
        var presets = InstantAction.Presets;
        Assert.Equal(19, presets.Count);
        foreach (ulong careerSeed in new ulong[] { 77, 1234, 9 })
        {
            for (int i = 0; i < presets.Count; i++)
            {
                var port = CareerPorts.All.Single(p => p.Biome == null && p.World == presets[i].Environment);
                var contract = UniqueContracts.Offer(i, port, careerSeed, 1, Tunes);
                var generated = MissionGenerator.Generate(contract with { Preset = null }, Catalogue(), 2, Tunes)!;
                var before = PresetFly(generated, contract);
                var now = UniqueContracts.Fly(generated, contract, Tunes);
                Assert.Equal(before.Enemies, now.Enemies);
                Assert.Equal(before.Objectives, now.Objectives);
                Assert.Equal(before with { Enemies = now.Enemies, Objectives = now.Objectives }, now);
            }
        }
    }

    [Fact]
    public void APlacedStrike_StandsAtItsMarkers_WithItsFlights()
    {
        var scenario = new Scenario("Depots", "C3", null, JobType.Strike, string.Empty, ScenarioPlacement.Here, null, new string?[] { null },
            new[]
            {
                new ScenarioMarker(ScenarioMarkerKind.Start, 6000, 2000),
                new ScenarioMarker(ScenarioMarkerKind.Target, 1000, -1000),
                new ScenarioMarker(ScenarioMarkerKind.Target, 1400, -1200),
                new ScenarioMarker(ScenarioMarkerKind.Waypoint, 0, 0),
            },
            new[]
            {
                new ScenarioFlight("Kestrel", 1, "Medusa", 2, SkillTier.Ace, null),
                new ScenarioFlight("Kestrel", 2, "Medusa", 1, SkillTier.Veteran, null),
                new ScenarioFlight("Fury", 1, null, 3, null, new AiSkillVector { DeadEye = 9 }),
            },
            ReserveTrigger.TimeElapsed, 60, null, Array.Empty<ScenarioFlight>(), null, null);
        var contract = new Contract(1, JobType.Strike, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3");
        var spec = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, scenario: scenario)!;

        Assert.Equal(new[] { (1000f, -1000f, 0), (1400f, -1200f, 0) }, spec.Targets.Select(t => (t.X, t.Z, t.Site)));
        Assert.All(spec.Targets, t => Assert.Equal(MissionGenerator.TargetPrefabs[0], t.Prefab));
        Assert.Equal((1200f, -1100f), (spec.Centre.X, spec.Centre.Z));
        Assert.Equal((6000f, 2000f), (spec.PlayerStart.X, spec.PlayerStart.Z));
        Assert.Equal(MissionGenerator.HeadingTo(spec.PlayerStart, spec.Centre), spec.PlayerHeadingDeg, 3);

        // Wave 1 first, then waves 2 and 3 as the one reserve; the stats-only flight is valued a Regular until B13.
        Assert.Equal(new[] { (EnemyWave.Initial, SkillTier.Veteran), (EnemyWave.Initial, SkillTier.Veteran), (EnemyWave.Reserve, SkillTier.Ace), (EnemyWave.Reserve, SkillTier.Regular) },
            spec.Enemies.Select(e => (e.Wave, e.Skill)));
        Assert.Equal(new[] { UniqueContracts.FactionOf("Medusa"), UniqueContracts.FactionOf("Medusa"), UniqueContracts.FactionOf("Medusa"), null }, spec.Enemies.Select(e => e.Faction));
        Assert.All(spec.Enemies.Where(e => e.Wave == EnemyWave.Initial), e => Assert.Equal(Tunes.DefenderRing, new Vector2(e.Position.X - 1200f, e.Position.Z + 1100f).Length(), 1));
        Assert.Equal((ReserveTrigger.TimeElapsed, 60), (spec.ReserveTrigger, spec.ReserveDelaySeconds));

        // A strike keeps its generated objectives, now over the placed targets.
        Assert.Contains(spec.Objectives, o => o.Kind == ObjectiveKind.DestroyTargets && o.Primary);

        // Generated, the same scenario keeps the generator's targets and start.
        var plain = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes)!;
        var loose = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, scenario: scenario with { Placement = ScenarioPlacement.Generated })!;
        Assert.Equal(plain.Targets, loose.Targets);
        Assert.Equal(plain.PlayerStart, loose.PlayerStart);
        Assert.Equal(4, loose.Enemies.Count);

        Assert.Throws<ArgumentException>(() => MissionGenerator.Generate(contract with { Job = JobType.Patrol }, Catalogue(), 1, Tunes, scenario: scenario));
    }

    // UniqueContracts.Fly as it read the preset before B11, kept to prove the scenario path flies every preset the same.
    private static MissionSpec PresetFly(MissionSpec spec, Contract contract)
    {
        if (UniqueContracts.PresetOf(contract) is not { Waves.Length: > 0 } preset)
        {
            return spec;
        }

        var hub = spec.EnemyZeppelin?.Position ?? spec.Centre;
        float bearing = MathF.Atan2(spec.PlayerStart.X - spec.Centre.X, spec.PlayerStart.Z - spec.Centre.Z);
        var flights = preset.Waves.SelectMany((w, k) => Enumerable.Repeat(w, w.Count).Select(_ =>
        {
            int airframe = Enumerable.Range(0, InstantAction.Airframes.Count).First(i => InstantAction.Airframes[i].Name == w.Aircraft);
            var skill = w.Skill switch { "novice" => SkillTier.Rookie, "ace" => SkillTier.Ace, _ => SkillTier.Veteran };
            return (Airframe: airframe, Skill: skill, Value: (int)Math.Round(MissionGenerator.PlaneValue(airframe) * Tunes.SkillFactors[(int)skill]),
                Wave: k == 0 ? EnemyWave.Initial : EnemyWave.Reserve, Faction: UniqueContracts.FactionOf(w.Militia), w.Militia);
        })).ToList();
        int first = flights.Count(f => f.Wave == EnemyWave.Initial);
        var enemies = flights.Select((f, i) =>
        {
            if (f.Wave != EnemyWave.Initial)
            {
                return MissionGenerator.Reserve(f.Airframe, f.Skill, f.Value, spec.Centre, bearing, Tunes) with { Faction = f.Faction, Livery = f.Militia };
            }

            float angle = (float)(Math.Tau * i / first);
            var at = hub + new Vector3(Tunes.DefenderRing * MathF.Sin(angle), 0f, Tunes.DefenderRing * MathF.Cos(angle));
            at.Y = Mathf.Max(hub.Y, Tunes.MinStartAltitude);
            return new EnemyFlight(f.Airframe, f.Skill, at, Mathf.RadToDeg(angle) + 90f, null, EnemyWave.Initial, f.Value, Faction: f.Faction, Livery: f.Militia);
        }).ToList();
        bool reserve = enemies.Any(e => e.Wave == EnemyWave.Reserve);
        var objectives = contract.Job switch
        {
            JobType.ZeppelinAssault => spec.Objectives,
            JobType.Patrol when reserve => new[] { new MissionObjective(ObjectiveKind.DestroyWave, true), new MissionObjective(ObjectiveKind.DestroyWave, true, EnemyWave.Reserve) },
            _ => new[] { new MissionObjective(ObjectiveKind.DestroyWave, true) },
        };
        return spec with
        {
            Enemies = enemies,
            Objectives = objectives,
            ReserveTrigger = ReserveTrigger.HalfFirstWaveDown,
            Spent = enemies.Sum(e => e.Value) + (spec.EnemyZeppelin != null ? Tunes.ZeppelinHullValue : 0),
        };
    }

    // UniqueContractsTests' catalogue: three fixed nets on a 500 m grid at 400 m altitude, and the hull every world's IA1 arms.
    private static SiteCatalogue Catalogue()
    {
        var nets = Enumerable.Range(0, 3).Select(n => new AiNet
        {
            Id = n + 1,
            Name = $"Route{n}",
            Nodes = Enumerable.Range(0, 6).Select(i => new AiNetNode(new Vector3((n * 3000f) + (i * 500f), 400f, -i * 500f), new float[0])).ToList(),
            Edges = Enumerable.Range(0, 5).Select(i => (i, i + 1)).ToList(),
        });
        var hull = new ZeppelinSite(new Vector3(500f, 300f, -500f), 90f, "HullNet", SiteCatalogue.ClientFallbackNode, "IA1", null);
        return SiteCatalogue.Build(nets, new SpawnPoint[0], new[] { hull });
    }
}
