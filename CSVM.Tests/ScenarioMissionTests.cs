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

                // B12: From Russia with Hate, the one preset with a wave 3, flies it as the reserve's second stage; all else is as before.
                if (presets[i].Name == "From Russia with Hate")
                {
                    Assert.Equal(Enumerable.Repeat(0, 4).Concat(Enumerable.Repeat(1, 2)), now.Enemies.Where(e => e.Wave == EnemyWave.Reserve).Select(e => e.Stage));
                    now = now with { Enemies = now.Enemies.Select(e => e with { Stage = 0 }).ToList() };
                }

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

        // Wave 1 first, then waves 2 and 3 as the reserve's stages 0 and 1. The stats-only flight carries its ratings, valued an Ace (B13).
        Assert.Equal(new[] { (EnemyWave.Initial, SkillTier.Veteran, 0), (EnemyWave.Initial, SkillTier.Veteran, 0), (EnemyWave.Reserve, SkillTier.Ace, 0), (EnemyWave.Reserve, SkillTier.Ace, 1) },
            spec.Enemies.Select(e => (e.Wave, e.Skill, e.Stage)));
        Assert.Equal(new AiSkillVector?[] { null, null, null, new AiSkillVector { DeadEye = 9 } }, spec.Enemies.Select(e => e.Stats));
        Assert.Equal(new[] { "Medusa", "Medusa", "Medusa", null }, spec.Enemies.Select(e => e.Livery));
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

    [Fact]
    public void LaterWaves_AreStagesByRank_AndAMissingWaveLeavesNoGap()
    {
        var flights = new[] { new ScenarioFlight("Kestrel", 1, null, 4, SkillTier.Ace, null), new ScenarioFlight("Fury", 2, null, 1, SkillTier.Rookie, null), new ScenarioFlight("Fury", 1, null, 2, SkillTier.Rookie, null) };
        var scenario = new Scenario("Gap", "C3", null, JobType.Patrol, string.Empty, ScenarioPlacement.Generated, null, Array.Empty<string?>(), Array.Empty<ScenarioMarker>(),
            flights, ReserveTrigger.HalfFirstWaveDown, null, null, Array.Empty<ScenarioFlight>(), null, null);
        Assert.Equal(new[] { (EnemyWave.Initial, 0), (EnemyWave.Initial, 0), (EnemyWave.Reserve, 0), (EnemyWave.Reserve, 1) }, ScenarioMission.Flights(scenario, Tunes).Select(f => (f.Wave, f.Stage)));
    }

    [Fact]
    public void AStatsFlight_IsValuedAtTheTierItsMeanRatingFliesNearest()
    {
        // The tiers fly 1, 3, 7 and 9 once their difficulty shifts them; a tie takes the higher tier, and no rating set is 5.
        Assert.Equal(SkillTier.Rookie, ScenarioMission.TierOf(new AiSkillVector { DeadEye = 1, QuickDraw = 0 }));
        Assert.Equal(SkillTier.Regular, ScenarioMission.TierOf(new AiSkillVector { DeadEye = 2 }));
        Assert.Equal(SkillTier.Regular, ScenarioMission.TierOf(new AiSkillVector { DeadEye = 4, QuickDraw = 4 }));
        Assert.Equal(SkillTier.Veteran, ScenarioMission.TierOf(default));
        Assert.Equal(SkillTier.Veteran, ScenarioMission.TierOf(new AiSkillVector { DeadEye = 6, QuickDraw = 7 }));
        Assert.Equal(SkillTier.Ace, ScenarioMission.TierOf(new AiSkillVector { DeadEye = 9, QuickDraw = 8 }));
    }

    [Fact]
    public void AnAceFlight_LeadsWithItsNamedAce_InPlaceOfTheGeneratedOne()
    {
        var contract = new Contract(1, JobType.Bounty, EmployerKind.Broker, 3, 1000, 0, 5, 42, "C3");
        var scenario = new Scenario("Baron", "C3", null, JobType.Bounty, string.Empty, ScenarioPlacement.Generated, null, Array.Empty<string?>(), Array.Empty<ScenarioMarker>(),
            new[]
            {
                new ScenarioFlight("Kestrel", 2, "Medusa", 1, SkillTier.Rookie, null),
                new ScenarioFlight("Fury", 2, "Black Swan", 2, null, new AiSkillVector { DeadEye = 9 }, Ace: true, AceName: "Red Baron"),
            },
            ReserveTrigger.TimeElapsed, 30, null, Array.Empty<ScenarioFlight>(), null, null);
        var generated = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, AceNames.None)!;
        Assert.Single(generated.Enemies, e => e.Ace);

        var spec = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, AceNames.None, scenario: scenario)!;
        int fury = InstantAction.Airframes.ToList().FindIndex(a => a.Name == "Fury");
        Assert.Equal(("Red Baron", fury, "Black Swan"), (spec.Ace!.Name, spec.Ace.Airframe, spec.Ace.Militia));
        var ace = Assert.Single(spec.Enemies, e => e.Ace);
        Assert.Equal((fury, EnemyWave.Reserve, SkillTier.Ace, "Black Swan"), (ace.Airframe, ace.Wave, ace.Skill, ace.Livery));
        Assert.Equal(new AiSkillVector { DeadEye = 9 }, ace.Stats);
        Assert.Equal(4, spec.Enemies.Count);
        Assert.Contains(spec.Objectives, o => o.Kind == ObjectiveKind.DestroyAce);

        // Unnamed, the ace flies as RolledAce.Unnamed; with no ace flight the generator's ace stays.
        var unnamed = scenario with { Enemies = new[] { scenario.Enemies[0], scenario.Enemies[1] with { AceName = null } } };
        Assert.Equal(RolledAce.Unnamed, MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, AceNames.None, scenario: unnamed)!.Ace!.Name);
        var plain = scenario with { Enemies = new[] { scenario.Enemies[0] } };
        var kept = MissionGenerator.Generate(contract, Catalogue(), 1, Tunes, AceNames.None, scenario: plain)!;
        Assert.Equal(generated.Ace!.Name, kept.Ace!.Name);
        Assert.Equal(generated.Enemies.Single(e => e.Ace), kept.Enemies.Single(e => e.Ace));
    }

    [Fact]
    public void EachLaterStage_JoinsOnTheTrigger_CountedFromTheWaveBefore()
    {
        EnemyFlight Plane(EnemyWave wave, int stage = 0) => new(0, SkillTier.Regular, Vector3.Zero, 0f, null, wave, 0, Stage: stage);
        var wave1 = new[] { Plane(EnemyWave.Initial), Plane(EnemyWave.Initial) };
        var stage0 = new[] { Plane(EnemyWave.Reserve), Plane(EnemyWave.Reserve) };
        var all = wave1.Concat(stage0).Append(Plane(EnemyWave.Reserve, 1)).ToList();
        (EnemyFlight, bool)[] Downs(int first, int reserve) => all.Select((f, i) => (f, i < 2 ? i < first : i < 2 + reserve)).ToArray();
        var spec = MissionGenerator.Generate(new Contract(1, JobType.Patrol, EmployerKind.Militia, 3, 1000, 0, 5, 42, "C3"), Catalogue(), 1, Tunes)!;

        // Timed: stage 0 at the delay from the start, stage 1 at the delay from stage 0's join or with stage 0 all down.
        var timed = spec with { ReserveTrigger = ReserveTrigger.TimeElapsed, ReserveDelaySeconds = 60 };
        Assert.False(CareerSorties.StageDue(timed, 0, Downs(0, 0), default, 59f, 0, 0));
        Assert.True(CareerSorties.StageDue(timed, 0, Downs(0, 0), default, 60f, 0, 0));
        Assert.False(CareerSorties.StageDue(timed, 1, Downs(2, 0), (60f, 0, 0), 119f, 0, 0));
        Assert.True(CareerSorties.StageDue(timed, 1, Downs(2, 0), (60f, 0, 0), 120f, 0, 0));
        Assert.True(CareerSorties.StageDue(timed, 1, Downs(0, 2), (60f, 0, 0), 61f, 0, 0));

        // Half down: stage 1 counts stage 0's planes, not the first wave's.
        var half = spec with { ReserveTrigger = ReserveTrigger.HalfFirstWaveDown };
        Assert.True(CareerSorties.StageDue(half, 0, Downs(1, 0), default, 0f, 0, 0));
        Assert.False(CareerSorties.StageDue(half, 1, Downs(2, 0), (10f, 0, 0), 20f, 0, 0));
        Assert.True(CareerSorties.StageDue(half, 1, Downs(2, 1), (10f, 0, 0), 20f, 0, 0));

        // A target or an alert counts only when it comes after the stage before joined.
        var strike = spec with { ReserveTrigger = ReserveTrigger.FirstTargetDestroyed };
        Assert.False(CareerSorties.StageDue(strike, 1, Downs(2, 1), (10f, 1, 0), 20f, 1, 0));
        Assert.True(CareerSorties.StageDue(strike, 1, Downs(0, 0), (10f, 1, 0), 20f, 2, 0));
        var smuggling = spec with { ReserveTrigger = ReserveTrigger.Alert };
        Assert.False(CareerSorties.StageDue(smuggling, 1, Downs(2, 1), (10f, 0, 1), 20f, 0, 1));
        Assert.True(CareerSorties.StageDue(smuggling, 1, Downs(0, 0), (10f, 0, 1), 20f, 0, 2));

        // Past stage 0 the stage before all down releases on every trigger; stage 0 keeps the old rule.
        Assert.All(new[] { strike, smuggling, half, timed }, m => Assert.True(CareerSorties.StageDue(m, 1, Downs(0, 2), (10f, 1, 1), 11f, 1, 1)));
        Assert.False(CareerSorties.StageDue(strike, 0, Downs(2, 0), default, 1f, 0, 0));
        Assert.False(CareerSorties.StageDue(smuggling, 0, Downs(2, 0), default, 1f, 0, 0));
    }

    // UniqueContractsTests' catalogue: three fixed nets on a 500 m grid at 400 m altitude, and the hull every world's IA1 arms.
    internal static SiteCatalogue Catalogue()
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
}
